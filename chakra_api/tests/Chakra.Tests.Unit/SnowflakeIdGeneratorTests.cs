using System.Text.Json;
using Chakra.BuildingBlocks.Core.Domain;
using FluentAssertions;
using Xunit;

namespace Chakra.Tests.Unit;

public class SnowflakeIdGeneratorTests
{
    private sealed record NumericPayload(long Id, long? ParentId);

    [Fact]
    public void NextId_ConcurrentExecution_ShouldNotGenerateDuplicates_AndStayJsSafe()
    {
        const int count = 1000;
        var ids = new long[count];

        Parallel.For(0, count, i =>
        {
            ids[i] = SnowflakeIdGenerator.NextId();
        });

        ids.Should().OnlyContain(id => id > 0 && id <= SnowflakeIdGenerator.MaxJsSafeInteger);
        ids.Distinct().Count().Should().Be(count);
    }

    [Fact]
    public void Initialize_WhenReinitializedWithDifferentWorkerId_ShouldThrow()
    {
        var act = () => SnowflakeIdGenerator.Initialize(2);

        act.Should().Throw<InvalidOperationException>()
            .WithMessage("*already initialized with WorkerId 1*");
    }

    [Fact]
    public void GeneratedIds_ShouldRoundTripAsJsonNumbersWithoutPrecisionLoss()
    {
        var id = SnowflakeIdGenerator.NextId();
        var parentId = SnowflakeIdGenerator.NextId();
        var options = new JsonSerializerOptions(JsonSerializerDefaults.Web);

        var json = JsonSerializer.Serialize(new NumericPayload(id, parentId), options);
        var parsed = JsonSerializer.Deserialize<NumericPayload>(json, options);

        json.Should().Contain($"\"id\":{id}");
        parsed.Should().NotBeNull();
        parsed!.Id.Should().Be(id);
        parsed.ParentId.Should().Be(parentId);
    }
}
