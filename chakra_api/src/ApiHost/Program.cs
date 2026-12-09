using ApiHost.Extensions;
using ApiHost.Infrastructure;
using ApiHost.JsonConverters;
using MediatR;
using Platform.Infrastructure;
using Serilog;
using SharedKernel.Api;
using SharedKernel.Application;
using SharedKernel.Application.Behaviors;
using SharedKernel.Domain;
using SharedKernel.Modularity;

namespace ApiHost;

/// <summary>
/// Application composition root and HTTP request pipeline entry point.
/// </summary>
public class Program
{
    /// <summary>
    /// Bootstraps DI containers, modular assemblies, and the ASP.NET Core middleware pipeline.
    /// </summary>
    /// <param name="args">Command-line arguments.</param>
    public static async Task Main(string[] args)
    {
        var builder = WebApplication.CreateBuilder(args);

        // =========================================================================
        // 1. Module Registry (Modular Monolith Composition)
        // Each module registers its own controllers, MediatR handlers, validators, and services.
        // =========================================================================
        IChakraModule[] modules =
        [
            new PlatformModule(),
        ];

        // =========================================================================
        // 2. Logging & Observability
        // Configure Serilog structured logging from appsettings before building host services.
        // =========================================================================
        builder.Host.UseSerilog((context, _, configuration) =>
        {
            configuration
                .ReadFrom.Configuration(context.Configuration)
                .Enrich.FromLogContext()
                .Enrich.WithEnvironmentName()
                .WriteTo.Console();
        });

        // =========================================================================
        // 3. Global Primitives (Snowflake ID, Current User, Reverse Proxy Headers)
        // Must initialize SnowflakeIdGenerator explicitly at startup to avoid silent workerId collisions.
        // =========================================================================
        var workerId = builder.Configuration.GetValue<ushort>("SnowflakeId:WorkerId", 1);
        SnowflakeIdGenerator.Initialize(workerId);

        builder.Services.AddHttpContextAccessor();
        builder.Services.AddScoped<ICurrentUser, CurrentUser>();
        builder.Services.Configure<ForwardedHeadersOptions>(options =>
            ForwardedHeadersSetup.Configure(options, builder.Configuration));

        // =========================================================================
        // 4. Web API Controllers, JSON Serialization & Routing Conventions
        // - LongToStringJsonConverter prevents 64-bit Snowflake ID precision loss in JS clients.
        // - LowercaseUrls enforces consistent lowercase REST route generation.
        // - Each module's assembly is mounted as an MVC ApplicationPart.
        // =========================================================================
        var mvcBuilder = builder.Services.AddControllers()
            .AddJsonOptions(options =>
            {
                options.JsonSerializerOptions.Converters.Add(new LongToStringJsonConverter());
                options.JsonSerializerOptions.Converters.Add(new NullableLongToStringJsonConverter());
            });

        foreach (var module in modules)
        {
            mvcBuilder.AddApplicationPart(module.ControllerAssembly);
        }

        builder.Services.Configure<RouteOptions>(options =>
        {
            options.LowercaseUrls = true;
            options.LowercaseQueryStrings = false;
        });

        // =========================================================================
        // 5. OpenAPI / Swagger & Cross-Origin Resource Sharing (CORS)
        // =========================================================================
        builder.Services.AddEndpointsApiExplorer();
        builder.Services.AddSwaggerGen(c =>
        {
            c.SwaggerDoc("v1", new Microsoft.OpenApi.OpenApiInfo
            {
                Title = "ChakraCore WebAPI",
                Version = "v1.0.0",
                Description = "ChakraCore modular platform foundation (.NET 10)",
            });
        });
        builder.Services.AddAppCors(builder.Configuration);

        // =========================================================================
        // 6. CQRS Dispatching & Module Service Registration
        // Registers MediatR handlers across all loaded modules plus shared validation pipeline.
        // =========================================================================
        var applicationAssemblies = modules.Select(m => m.ApplicationAssembly).Distinct().ToArray();
        builder.Services.AddMediatR(cfg =>
        {
            cfg.RegisterServicesFromAssemblies(applicationAssemblies);
            cfg.AddBehavior(typeof(IPipelineBehavior<,>), typeof(ValidationBehavior<,>));
        });

        foreach (var module in modules)
        {
            module.ConfigureServices(builder.Services, builder.Configuration);
        }

        await using var app = builder.Build();

        // =========================================================================
        // HTTP Request Pipeline (Order matters!)
        // =========================================================================

        // 1) Resolve real client IP and HTTPS scheme from reverse-proxy headers first,
        //    so downstream CORS, rate limiting, and logging see accurate client metadata.
        app.UseForwardedHeaders();

        // 2) Apply CORS policy before static files and endpoint routing so preflight OPTIONS
        //    requests and error responses include proper Access-Control-* headers.
        app.UseCors();

        // 3) Serve local uploaded static files (only active when Storage:Provider == "Local")
        //    before authentication/controller routing to avoid unnecessary controller overhead.
        app.UsePlatformStorage();

        // 4) Expose Swagger UI in development or when explicitly enabled via Swagger:Enabled.
        var swaggerEnabled = app.Environment.IsDevelopment() ||
            app.Configuration.GetValue<bool>("Swagger:Enabled", false);
        if (swaggerEnabled)
        {
            app.UseSwagger();
            app.UseSwaggerUI(c =>
            {
                c.SwaggerEndpoint("/swagger/v1/swagger.json", "ChakraCore WebAPI v1.0.0");
                c.DocumentTitle = "ChakraCore WebAPI Documentation";
            });
        }

        // 5) Map module attribute-routed controllers and lightweight liveness health check.
        app.MapControllers();
        app.MapGet("/health", () => Results.Ok(new
        {
            status = "Healthy",
            service = "ChakraCore.WebAPI",
            timestamp = DateTime.UtcNow,
        })).AllowAnonymous();

        await app.RunAsync();
    }
}
