using Chakra.ApiHost.Extensions;
using Chakra.BuildingBlocks.Core.Abstractions;
using Chakra.BuildingBlocks.Core.Application.Behaviors;
using Chakra.BuildingBlocks.Core.Domain;
using Chakra.BuildingBlocks.Data.Extensions;
using Chakra.BuildingBlocks.Data.Migrations;
using Chakra.BuildingBlocks.Data.Outbox;
using Chakra.BuildingBlocks.Web.Extensions;
using Chakra.BuildingBlocks.Web.Json;
using Chakra.BuildingBlocks.Web.Middleware;
using Chakra.BuildingBlocks.Web.Modularity;
using Chakra.BuildingBlocks.Web.OpenApi;
using FluentValidation;
using MediatR;
using Microsoft.AspNetCore.Diagnostics.HealthChecks;
using Scalar.AspNetCore;
using Serilog;
using Serilog.Events;

namespace Chakra.ApiHost;

/// <summary>
/// Application composition root and HTTP request pipeline entry point.
/// </summary>
public class Program
{
    private const long DefaultMaxRequestBodySizeBytes = 10 * 1024 * 1024;

    /// <summary>
    /// Bootstraps DI containers, modular assemblies, and the ASP.NET Core middleware pipeline.
    /// </summary>
    /// <param name="args">Command-line arguments.</param>
    public static async Task Main(string[] args)
    {
        Log.Logger = new LoggerConfiguration()
            .MinimumLevel.Override("Microsoft", LogEventLevel.Warning)
            .Enrich.FromLogContext()
            .WriteTo.Console()
            .CreateBootstrapLogger();

        try
        {
            var builder = WebApplication.CreateBuilder(args);

            // =========================================================================
            // 1. Host Limits, Graceful Shutdown & Serilog
            // =========================================================================
            builder.WebHost.ConfigureKestrel(options =>
            {
                options.Limits.MaxRequestBodySize = DefaultMaxRequestBodySizeBytes;
            });

            builder.Services.Configure<HostOptions>(options =>
            {
                options.ShutdownTimeout = TimeSpan.FromSeconds(15);
            });

            builder.Host.UseSerilog((context, services, configuration) =>
            {
                configuration
                    .ReadFrom.Configuration(context.Configuration)
                    .ReadFrom.Services(services)
                    .Enrich.FromLogContext()
                    .Enrich.WithEnvironmentName()
                    .WriteTo.Console();
            });

            // =========================================================================
            // 2. Module Registry (Modular Monolith Composition)
            // =========================================================================
            IChakraModule[] modules = [];
            var orderedModules = modules.OrderBy(m => m.Order).ToArray();

            // =========================================================================
            // 3. Foundation Services & Fail-Fast Options Validation
            // =========================================================================
            builder.Services.AddHostOptions(builder.Configuration);

            var workerId = builder.Configuration.GetValue<ushort>("Snowflake:WorkerId", 1);
            SnowflakeIdGenerator.Initialize(workerId);

            builder.Services.AddBuildingBlocksData(builder.Configuration);
            builder.Services.AddBuildingBlocksWeb();

            builder.Services.Configure<ForwardedHeadersOptions>(options =>
                ForwardedHeadersSetup.Configure(options, builder.Configuration));

            var corsEnabled = builder.Services.AddHostCors(builder.Configuration);
            builder.Services.AddHostRateLimiting();
            builder.Services.AddHostAuthentication(builder.Configuration);
            builder.Services.AddHostHealthChecks();

            // =========================================================================
            // 4. MVC Controllers, JSON Converters & Native OpenAPI
            // =========================================================================
            var mvcBuilder = builder.Services.AddControllers()
                .AddJsonOptions(options =>
                {
                    options.JsonSerializerOptions.Converters.Add(new LongToStringJsonConverter());
                    options.JsonSerializerOptions.Converters.Add(new NullableLongToStringJsonConverter());
                });

            foreach (var module in orderedModules)
            {
                if (module is IWebChakraModule webModule && webModule.ControllerAssembly is not null)
                {
                    mvcBuilder.AddApplicationPart(webModule.ControllerAssembly);
                }
            }

            builder.Services.Configure<RouteOptions>(options =>
            {
                options.LowercaseUrls = true;
                options.LowercaseQueryStrings = false;
            });

            builder.Services.AddOpenApi(options =>
            {
                options.AddSchemaTransformer<LongToStringOpenApiSchemaTransformer>();
            });

            // =========================================================================
            // 5. CQRS Pipeline (MediatR 12.5.0) & Module Registration
            // =========================================================================
            var applicationAssemblies = orderedModules
                .SelectMany(m => m.ApplicationAssemblies)
                .Append(typeof(Program).Assembly)
                .Distinct()
                .ToArray();

            builder.Services.AddValidatorsFromAssemblies(applicationAssemblies, includeInternalTypes: true);
            builder.Services.AddMediatR(cfg =>
            {
                cfg.RegisterServicesFromAssemblies(applicationAssemblies);
                cfg.AddBehavior(typeof(IPipelineBehavior<,>), typeof(ValidationBehavior<,>));
                cfg.AddBehavior(typeof(IPipelineBehavior<,>), typeof(AuditLogBehavior<,>));
            });

            foreach (var module in orderedModules)
            {
                module.ConfigureServices(builder.Services, builder.Configuration);
            }

            await using var app = builder.Build();

            // Scan and validate [EventName] contracts across loaded module assemblies at startup.
            var eventRegistry = app.Services.GetRequiredService<IntegrationEventRegistry>();
            eventRegistry.RegisterFromAssemblies(applicationAssemblies);

            if (app.Configuration.GetValue<bool>("Database:AutoMigrate"))
            {
                await app.Services.GetRequiredService<ModuleMigrator>().MigrateAndSeedAsync();
            }

            // =========================================================================
            // 6. HTTP Request Pipeline (Strict Security & Observability Ordering)
            // =========================================================================
            app.UseForwardedHeaders();
            app.UseMiddleware<TraceContextMiddleware>();

            if (corsEnabled)
            {
                app.UseCors();
            }

            app.UseMiddleware<SecurityHeadersMiddleware>();

            app.UseSerilogRequestLogging(options =>
            {
                options.GetLevel = (httpContext, _, ex) =>
                {
                    if (ex is not null || httpContext.Response.StatusCode >= 500)
                    {
                        return LogEventLevel.Error;
                    }

                    if (httpContext.Request.Path.StartsWithSegments("/health", StringComparison.OrdinalIgnoreCase))
                    {
                        return LogEventLevel.Verbose;
                    }

                    return LogEventLevel.Information;
                };
            });

            app.UseExceptionHandler();
            app.UseRateLimiter();
            app.UseAuthentication();
            app.UseAuthorization();

            foreach (var module in orderedModules)
            {
                if (module is IWebChakraModule webModule)
                {
                    webModule.ConfigureApp(app);
                }
            }

            var openApiEnabled = app.Environment.IsDevelopment() ||
                app.Configuration.GetValue<bool>("OpenApi:Enabled", false);
            if (openApiEnabled)
            {
                app.MapOpenApi().AllowAnonymous();
                app.MapScalarApiReference(options =>
                {
                    options.Title = "ChakraCore API Reference";
                }).AllowAnonymous();
            }

            app.MapControllers();

            foreach (var module in orderedModules)
            {
                if (module is IWebChakraModule webModule)
                {
                    webModule.MapEndpoints(app);
                }
            }

            app.MapHealthChecks("/health/live", new HealthCheckOptions
            {
                Predicate = registration => registration.Tags.Contains("live"),
            }).AllowAnonymous();

            app.MapHealthChecks("/health/ready", new HealthCheckOptions
            {
                Predicate = registration => registration.Tags.Contains("ready"),
            }).AllowAnonymous();

            await app.RunAsync();
        }
        catch (Exception ex) when (ex is not HostAbortedException)
        {
            Log.Fatal(ex, "ChakraCore ApiHost terminated unexpectedly during startup.");
            throw;
        }
        finally
        {
            await Log.CloseAndFlushAsync();
        }
    }
}
