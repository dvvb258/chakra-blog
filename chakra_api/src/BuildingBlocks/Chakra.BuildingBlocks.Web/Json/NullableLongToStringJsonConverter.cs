using System.Text.Json;
using System.Text.Json.Serialization;

namespace Chakra.BuildingBlocks.Web.Json;

/// <summary>
/// Serializes nullable 64-bit integers (<see cref="Nullable{Int64}"/>) as JSON strings to prevent precision loss in JavaScript.
/// Deserialization accepts null, string, and numeric JSON tokens.
/// </summary>
public sealed class NullableLongToStringJsonConverter : JsonConverter<long?>
{
    /// <inheritdoc />
    public override long? Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        if (reader.TokenType == JsonTokenType.Null)
        {
            return null;
        }

        if (reader.TokenType == JsonTokenType.String)
        {
            var str = reader.GetString();
            if (string.IsNullOrWhiteSpace(str))
            {
                return null;
            }

            if (long.TryParse(str, out var value))
            {
                return value;
            }

            throw new JsonException($"Unable to parse \"{str}\" as a nullable 64-bit integer (Int64).");
        }

        if (reader.TokenType == JsonTokenType.Number)
        {
            return reader.GetInt64();
        }

        throw new JsonException($"Unexpected JSON token \"{reader.TokenType}\"; expected null, string, or number.");
    }

    /// <inheritdoc />
    public override void Write(Utf8JsonWriter writer, long? value, JsonSerializerOptions options)
    {
        if (!value.HasValue)
        {
            writer.WriteNullValue();
            return;
        }

        writer.WriteStringValue(value.Value.ToString());
    }
}
