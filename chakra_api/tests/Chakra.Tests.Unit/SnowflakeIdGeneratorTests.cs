using Chakra.BuildingBlocks.Core.Domain;
using FluentAssertions;
using Xunit;

namespace Chakra.Tests.Unit;

public class SnowflakeIdGeneratorTests
{
    [Fact]
    public void NextId_ConcurrentExecution_ShouldNotGenerateDuplicates()
    {
        const int count = 1000;
        var ids = new long[count];

        Parallel.For(0, count, i =>
        {
            ids[i] = SnowflakeIdGenerator.NextId();
        });

        ids.Should().OnlyContain(id => id > 0);
        ids.Distinct().Count().Should().Be(count);
    }
}
