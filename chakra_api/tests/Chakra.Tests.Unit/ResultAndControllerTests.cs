using Chakra.BuildingBlocks.Core.Application.Results;
using Chakra.BuildingBlocks.Web.Controllers;
using FluentAssertions;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace Chakra.Tests.Unit;

public class ResultAndControllerTests
{
    [AllowAnonymous]
    private sealed class TestProbeController : BaseApiController
    {
        public IActionResult InvokeFromResult(Result result) => FromResult(result);

        public IActionResult InvokeFromTypedResult<T>(Result<T> result) => FromResult(result);
    }

    private static TestProbeController CreateController()
    {
        var services = new ServiceCollection()
            .AddSingleton<TimeProvider>(TimeProvider.System)
            .BuildServiceProvider();

        var httpContext = new DefaultHttpContext
        {
            RequestServices = services,
        };
        httpContext.Items["TraceId"] = "trace-unit-1";

        return new TestProbeController
        {
            ControllerContext = new ControllerContext
            {
                HttpContext = httpContext,
            },
        };
    }

    [Fact]
    public void TypedSuccess_ShouldReturnOkWithApiResultEnvelope()
    {
        var controller = CreateController();

        var actionResult = controller.InvokeFromTypedResult(Result.Success("ok-payload"));

        var okResult = actionResult.Should().BeOfType<OkObjectResult>().Subject;
        var envelope = okResult.Value.Should().BeOfType<ApiResult<string>>().Subject;
        envelope.Code.Should().Be(200);
        envelope.Data.Should().Be("ok-payload");
        envelope.TraceId.Should().Be("trace-unit-1");
        envelope.ErrorCode.Should().BeNull();
    }

    [Theory]
    [InlineData(ErrorType.NotFound, 404)]
    [InlineData(ErrorType.Conflict, 409)]
    [InlineData(ErrorType.Forbidden, 403)]
    [InlineData(ErrorType.Unauthorized, 401)]
    [InlineData(ErrorType.Validation, 422)]
    [InlineData(ErrorType.Failure, 400)]
    public void FailureResult_ShouldMapErrorTypeToExpectedHttpStatus(ErrorType errorType, int expectedStatusCode)
    {
        var controller = CreateController();
        var result = errorType switch
        {
            ErrorType.NotFound => Result.NotFound("ERR.NOT_FOUND", "missing"),
            ErrorType.Conflict => Result.Conflict("ERR.CONFLICT", "conflict"),
            ErrorType.Forbidden => Result.Forbidden("ERR.FORBIDDEN", "forbidden"),
            ErrorType.Unauthorized => Result.Unauthorized("ERR.UNAUTHORIZED", "unauthorized"),
            ErrorType.Validation => Result.Validation("ERR.VALIDATION", "invalid"),
            _ => Result.Failure("ERR.FAILURE", "failed"),
        };

        var actionResult = controller.InvokeFromResult(result);

        var objectResult = actionResult.Should().BeOfType<ObjectResult>().Subject;
        objectResult.StatusCode.Should().Be(expectedStatusCode);

        var envelope = objectResult.Value.Should().BeOfType<ApiResult<object?>>().Subject;
        envelope.Code.Should().Be(expectedStatusCode);
        envelope.ErrorCode.Should().StartWith("ERR.");
        envelope.Message.Should().NotBeNullOrWhiteSpace();
        envelope.TraceId.Should().Be("trace-unit-1");
    }

    [Fact]
    public void FailedResultValueAccess_ShouldThrowInvalidOperationException()
    {
        var failed = Result<int>.NotFound("ITEM.MISSING", "Item missing.");

        var act = () => _ = failed.Value;

        act.Should().Throw<InvalidOperationException>();
    }
}
