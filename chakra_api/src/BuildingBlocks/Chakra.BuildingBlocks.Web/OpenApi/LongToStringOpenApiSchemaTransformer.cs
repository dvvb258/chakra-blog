using Microsoft.AspNetCore.OpenApi;
using Microsoft.OpenApi;

namespace Chakra.BuildingBlocks.Web.OpenApi;

/// <summary>
/// Transforms OpenAPI schemas for <see cref="long"/> and <see cref="Nullable{Int64}"/> into string representations
/// to match <see cref="Json.LongToStringJsonConverter"/> and prevent JavaScript precision loss.
/// </summary>
public sealed class LongToStringOpenApiSchemaTransformer : IOpenApiSchemaTransformer
{
    /// <inheritdoc />
    public Task TransformAsync(
        OpenApiSchema schema,
        OpenApiSchemaTransformerContext context,
        CancellationToken cancellationToken)
    {
        var type = context.JsonTypeInfo.Type;
        if (type == typeof(long))
        {
            schema.Type = JsonSchemaType.String;
            schema.Format = "int64";
        }
        else if (type == typeof(long?))
        {
            schema.Type = JsonSchemaType.String | JsonSchemaType.Null;
            schema.Format = "int64";
        }

        return Task.CompletedTask;
    }
}
