using System.Text.Json;
using Chakra.BuildingBlocks.Web.Json;
using FluentAssertions;
using Xunit;

namespace Chakra.Tests.Unit;

public class SnowflakeIdJsonConverterTests
{
    private sealed record SamplePayload
    {
        public long Id { get; init; }

        public long? ParentId { get; init; }

        public List<long>? ItemIds { get; init; }
    }

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true,
        Converters =
        {
            new LongToStringJsonConverter(),
            new NullableLongToStringJsonConverter(),
        },
    };

    [Fact]
    public void Deserialize_WithLargeStringSnowflakeIds_ShouldPreserveFullPrecision()
    {
        const string largeId1 = "9007199254740999";
        const string largeId2 = "184628391029384756";
        var json = $$"""
            {
                "id": "{{largeId1}}",
                "parentId": "{{largeId2}}",
                "itemIds": ["{{largeId1}}", "{{largeId2}}"]
            }
            """;

        var result = JsonSerializer.Deserialize<SamplePayload>(json, JsonOptions);

        result.Should().NotBeNull();
        result!.Id.ToString().Should().Be(largeId1);
        result.ParentId!.Value.ToString().Should().Be(largeId2);
        result.ItemIds.Should().HaveCount(2);
        result.ItemIds![0].ToString().Should().Be(largeId1);
        result.ItemIds![1].ToString().Should().Be(largeId2);
    }

    [Fact]
    public void Serialize_ShouldEmitSnowflakeIdsAsStrings()
    {
        var payload = new SamplePayload
        {
            Id = 184628391029384756L,
            ParentId = null,
        };

        var json = JsonSerializer.Serialize(payload, JsonOptions);

        json.Should().Contain("\"Id\":\"184628391029384756\"");
        json.Should().Contain("\"ParentId\":null");
    }
}
