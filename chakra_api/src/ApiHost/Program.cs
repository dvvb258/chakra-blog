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
/// Application entry point.
/// </summary>
public class Program
{
    /// <summary>
    /// Main entry point.
    /// </summary>
    /// <param name="args">Command-line arguments.</param>
    public static async Task Main(string[] args)
    {
        var builder = WebApplication.CreateBuilder(args);

        IChakraModule[] modules =
        [
            new PlatformModule(),
        ];

        builder.Host.UseSerilog((context, _, configuration) =>
        {
            configuration
                .ReadFrom.Configuration(context.Configuration)
                .Enrich.FromLogContext()
                .Enrich.WithEnvironmentName()
                .WriteTo.Console();
        });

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

        var workerIdStr = builder.Configuration.GetSection("SnowflakeId:WorkerId").Value;
        var workerId = string.IsNullOrEmpty(workerIdStr) ? (ushort)1 : ushort.Parse(workerIdStr);
        SnowflakeIdGenerator.Initialize(workerId);

        builder.Services.AddHttpContextAccessor();
        builder.Services.AddScoped<ICurrentUser, CurrentUser>();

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

        builder.Services.AddCors(options =>
        {
            var allowedOriginsConfig = builder.Configuration.GetSection("Cors:AllowedOrigins").Get<string[]>() ?? [];
            var originsSet = new HashSet<string>(allowedOriginsConfig, StringComparer.OrdinalIgnoreCase);

            var rawOriginsEnv = builder.Configuration["Cors:AllowedOriginsStr"] ?? builder.Configuration["CORS_ALLOWED_ORIGINS"];
            if (!string.IsNullOrWhiteSpace(rawOriginsEnv))
            {
                foreach (var origin in rawOriginsEnv.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
                {
                    originsSet.Add(origin);
                }
            }

            if (originsSet.Count == 0)
            {
                originsSet.Add("http://localhost:3101");
                originsSet.Add("http://127.0.0.1:3101");
            }

            options.AddDefaultPolicy(policy =>
            {
                policy.WithOrigins([.. originsSet])
                      .AllowCredentials()
                      .AllowAnyMethod()
                      .AllowAnyHeader()
                      .WithExposedHeaders("Authorization", "X-Trace-Id");
            });
        });

        builder.Services.Configure<ForwardedHeadersOptions>(options =>
            ForwardedHeadersSetup.Configure(options, builder.Configuration));

        await using var app = builder.Build();

        app.UseForwardedHeaders();
        app.UseCors();

        var uploadDir = builder.Configuration["Storage:Local:UploadDir"] ?? "uploads";
        var physicalUploadsPath = Path.IsPathRooted(uploadDir)
            ? uploadDir
            : Path.Combine(app.Environment.ContentRootPath, uploadDir);

        if (!Directory.Exists(physicalUploadsPath))
        {
            Directory.CreateDirectory(physicalUploadsPath);
        }

        var requestPath = builder.Configuration["Storage:Local:RequestPath"] ?? "/uploads";
        if (!requestPath.StartsWith('/'))
        {
            requestPath = "/" + requestPath;
        }

        app.UseStaticFiles(new StaticFileOptions
        {
            FileProvider = new Microsoft.Extensions.FileProviders.PhysicalFileProvider(physicalUploadsPath),
            RequestPath = new PathString(requestPath),
            OnPrepareResponse = ctx =>
            {
                ctx.Context.Response.Headers["X-Content-Type-Options"] = "nosniff";
            },
        });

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
