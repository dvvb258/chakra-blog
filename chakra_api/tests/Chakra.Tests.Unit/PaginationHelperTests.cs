using FluentAssertions;
using SharedKernel.Application;
using Xunit;

namespace ChakraCore.Tests.Unit;

public class PaginationHelperTests
{
    [Fact]
    public void CalculateOffset_ShouldNotOverflowInt32()
    {
        var offset = PaginationHelper.CalculateOffset(300_000_000, 10);
        offset.Should().Be(2_999_999_990L);
        offset.Should().BeGreaterThan(0L);
    }
}
