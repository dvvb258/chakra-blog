using Chakra.BuildingBlocks.Core.Abstractions;
using Chakra.BuildingBlocks.Web.Authorization;
using Chakra.BuildingBlocks.Web.Identity;
using Chakra.BuildingBlocks.Web.Middleware;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Chakra.BuildingBlocks.Web.Extensions;

/// <summary>
/// Dependency injection extensions for the ChakraCore web adaptation layer.
/// </summary>
public static class ServiceCollectionExtensions
{
    /// <summary>
    /// Registers <see cref="ICurrentUser"/>, <see cref="TimeProvider"/>, global exception handling,
    /// unified model-binding error formatting, and dynamic <see cref="RequirePermissionAttribute"/> authorization providers.
    /// </summary>
    /// <param name="services">Service collection.</param>
    /// <returns>The updated service collection.</returns>
    public static IServiceCollection AddBuildingBlocksWeb(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);

        services.TryAddSingleton(TimeProvider.System);
        services.AddHttpContextAccessor();
        services.TryAddScoped<ICurrentUser, CurrentUser>();
        services.TryAddScoped<IRequestContext, HttpRequestContext>();

        services.AddProblemDetails();
        services.AddExceptionHandler<GlobalExceptionHandler>();

        services.Configure<ApiBehaviorOptions>(options =>
        {
            options.InvalidModelStateResponseFactory = actionContext =>
            {
                var errors = actionContext.ModelState
                    .Where(kvp => kvp.Value?.Errors.Count > 0)
                    .ToDictionary(
                        kvp => string.IsNullOrEmpty(kvp.Key) ? "$" : kvp.Key,
                        kvp => kvp.Value!.Errors
                            .Select(e => string.IsNullOrWhiteSpace(e.ErrorMessage) ? "Invalid input value." : e.ErrorMessage)
                            .ToArray());

                var payload = actionContext.HttpContext.CreateApiError(
                    Microsoft.AspNetCore.Http.StatusCodes.Status400BadRequest,
                    "Invalid request payload or parameters.",
                    "SYSTEM.INVALID_REQUEST",
                    errors);

                return new BadRequestObjectResult(payload);
            };
        });

        services.AddSingleton<IAuthorizationPolicyProvider, PermissionPolicyProvider>();
        services.AddScoped<IAuthorizationHandler, PermissionAuthorizationHandler>();

        return services;
    }
}
