using Microsoft.AspNetCore.OpenApi;
using Microsoft.OpenApi;

namespace Chakra.BuildingBlocks.Web.OpenApi;

/// <summary>
/// Registers a JWT Bearer security scheme in the generated OpenAPI document
/// so interactive API explorers (such as Scalar) expose an authorization input.
/// </summary>
public sealed class BearerSecurityDocumentTransformer : IOpenApiDocumentTransformer
{
    /// <inheritdoc />
    public Task TransformAsync(
        OpenApiDocument document,
        OpenApiDocumentTransformerContext context,
        CancellationToken cancellationToken)
    {
        document.Components ??= new OpenApiComponents();
        document.Components.SecuritySchemes ??= new Dictionary<string, IOpenApiSecurityScheme>();

        document.Components.SecuritySchemes["Bearer"] = new OpenApiSecurityScheme
        {
            Type = SecuritySchemeType.Http,
            Scheme = "bearer",
            BearerFormat = "JWT",
            In = ParameterLocation.Header,
            Description = "Enter JWT Bearer token.",
        };

        return Task.CompletedTask;
    }
}
