using FluentAssertions;
using SharedKernel.Application;
using Xunit;

namespace ChakraCore.Tests.Unit;

public class ApiResultTests
{
    [Fact]
    public void Success_ShouldSetCode200AndData()
    {
        var result = ApiResult<string>.Success("ok_data", "Success", "trace-123");

        result.Code.Should().Be(200);
        result.ErrorCode.Should().BeNull();
        result.Message.Should().Be("Success");
        result.Data.Should().Be("ok_data");
        result.TraceId.Should().Be("trace-123");
    }

    [Fact]
    public void Fail_ShouldSetErrorCodeAndStatus()
    {
        var result = ApiResult<object?>.Fail("Invalid argument", 400, "trace-fail", "SYSTEM.INVALID_ARGUMENT");

        result.Code.Should().Be(400);
        result.ErrorCode.Should().Be("SYSTEM.INVALID_ARGUMENT");
        result.Message.Should().Be("Invalid argument");
        result.Data.Should().BeNull();
        result.TraceId.Should().Be("trace-fail");
    }
}
