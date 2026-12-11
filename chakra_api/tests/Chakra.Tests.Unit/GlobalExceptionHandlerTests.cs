using System.Text.Json;
using Chakra.BuildingBlocks.Core.Abstractions;
using Chakra.BuildingBlocks.Core.Application.Results;
using Chakra.BuildingBlocks.Core.Exceptions;
using Chakra.BuildingBlocks.Web.Identity;
using Chakra.BuildingBlocks.Web.Middleware;
using FluentAssertions;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace Chakra.Tests.Unit;

public class GlobalExceptionHandlerTests
{
    private sealed class StubHostEnvironment(string environmentName) : IHostEnvironment
    {
        public string EnvironmentName { get; set; } = environmentName;

        public string ApplicationName { get; set; } = "Chakra.Tests";

        public string ContentRootPath { get; set; } = string.Empty;

        public IFileProvider ContentRootFileProvider { get; set; } = new NullFileProvider();
    }

    private sealed class RecordingAuditLogQueue : IAuditLogQueue
    {
        public List<AuditLogEntry> Entries { get; } = [];

        public bool TryEnqueue(AuditLogEntry entry)
        {
            Entries.Add(entry);
            return true;
        }
    }

    [Fact]
    public async Task ValidationException_ShouldReturn422WithErrorsPayload()
    {
        var handler = new GlobalExceptionHandler(
            new StubHostEnvironment(Environments.Production),
            TimeProvider.System,
            NullLogger<GlobalExceptionHandler>.Instance);

        var httpContext = new DefaultHttpContext();
        httpContext.Response.Body = new MemoryStream();
        httpContext.Items[TraceContextMiddleware.TraceIdItemKey] = "trace-422";

        var errors = new Dictionary<string, string[]> { ["Username"] = ["Username is required."] };
        var handled = await handler.TryHandleAsync(
            httpContext,
            new ValidationException(errors),
            CancellationToken.None);

        handled.Should().BeTrue();
        httpContext.Response.StatusCode.Should().Be(422);

        httpContext.Response.Body.Position = 0;
        var payload = await JsonSerializer.DeserializeAsync<ApiResult<Dictionary<string, string[]>>>(
            httpContext.Response.Body,
            new JsonSerializerOptions(JsonSerializerDefaults.Web));

        payload.Should().NotBeNull();
        payload!.Code.Should().Be(422);
        payload.ErrorCode.Should().Be("SYSTEM.VALIDATION_FAILED");
        payload.TraceId.Should().Be("trace-422");
        payload.Data.Should().ContainKey("Username");
    }

    [Fact]
    public async Task UnhandledException_InProduction_ShouldHideInternalMessageAndQueueAuditLog()
    {
        var auditQueue = new RecordingAuditLogQueue();
        var services = new ServiceCollection()
            .AddSingleton<IAuditLogQueue>(auditQueue)
            .BuildServiceProvider();

        var handler = new GlobalExceptionHandler(
            new StubHostEnvironment(Environments.Production),
            TimeProvider.System,
            NullLogger<GlobalExceptionHandler>.Instance);

        var httpContext = new DefaultHttpContext
        {
            RequestServices = services,
        };
        httpContext.Request.Method = HttpMethods.Post;
        httpContext.Request.Path = "/api/test/crash";
        httpContext.Response.Body = new MemoryStream();
        httpContext.Items[TraceContextMiddleware.TraceIdItemKey] = "trace-500";

        var handled = await handler.TryHandleAsync(
            httpContext,
            new InvalidOperationException("sensitive connection string leaked"),
            CancellationToken.None);

        handled.Should().BeTrue();
        httpContext.Response.StatusCode.Should().Be(500);

        httpContext.Response.Body.Position = 0;
        var payload = await JsonSerializer.DeserializeAsync<ApiResult<object?>>(
            httpContext.Response.Body,
            new JsonSerializerOptions(JsonSerializerDefaults.Web));

        payload.Should().NotBeNull();
        payload!.Message.Should().NotContain("sensitive connection string");
        payload.ErrorCode.Should().Be("SYSTEM.INTERNAL_ERROR");

        auditQueue.Entries.Should().ContainSingle();
        auditQueue.Entries[0].TraceId.Should().Be("trace-500");
        auditQueue.Entries[0].ErrorCode.Should().Be("SYSTEM.INTERNAL_ERROR");
        auditQueue.Entries[0].ErrorMessage.Should().Be(nameof(InvalidOperationException));
        auditQueue.Entries[0].Details.Should().Contain(typeof(InvalidOperationException).FullName!);
        auditQueue.Entries[0].Details.Should().NotContain("sensitive connection string leaked");
    }

    [Fact]
    public async Task ConflictException_ShouldReturn409Conflict()
    {
        var handler = new GlobalExceptionHandler(
            new StubHostEnvironment(Environments.Production),
            TimeProvider.System,
            NullLogger<GlobalExceptionHandler>.Instance);

        var httpContext = new DefaultHttpContext();
        httpContext.Response.Body = new MemoryStream();
        httpContext.Items[TraceContextMiddleware.TraceIdItemKey] = "trace-409";

        var handled = await handler.TryHandleAsync(
            httpContext,
            new ConflictException("Duplicate configuration key."),
            CancellationToken.None);

        handled.Should().BeTrue();
        httpContext.Response.StatusCode.Should().Be(409);

        httpContext.Response.Body.Position = 0;
        var payload = await JsonSerializer.DeserializeAsync<ApiResult<object?>>(
            httpContext.Response.Body,
            new JsonSerializerOptions(JsonSerializerDefaults.Web));

        payload.Should().NotBeNull();
        payload!.Code.Should().Be(409);
        payload.ErrorCode.Should().Be("SYSTEM.CONFLICT");
    }

    [Fact]
    public async Task UnhandledException_WhenAlreadyAuditedByBehavior_ShouldNotEnqueueDuplicateAuditLog()
    {
        var auditQueue = new RecordingAuditLogQueue();
        var services = new ServiceCollection()
            .AddSingleton<IAuditLogQueue>(auditQueue)
            .BuildServiceProvider();

        var handler = new GlobalExceptionHandler(
            new StubHostEnvironment(Environments.Production),
            TimeProvider.System,
            NullLogger<GlobalExceptionHandler>.Instance);

        var httpContext = new DefaultHttpContext
        {
            RequestServices = services,
        };
        httpContext.Response.Body = new MemoryStream();
        httpContext.Items[HttpRequestContext.AuditLogRecordedItemKey] = true;

        await handler.TryHandleAsync(
            httpContext,
            new InvalidOperationException("boom"),
            CancellationToken.None);

        httpContext.Response.StatusCode.Should().Be(500);
        auditQueue.Entries.Should().BeEmpty();
    }
}
