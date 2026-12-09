using FluentAssertions;
using MediatR;
using Microsoft.EntityFrameworkCore;
using Platform.Application.Settings.Commands;
using Platform.Infrastructure.Data;
using Xunit;

namespace Chakra.Tests.Unit;

public class SystemSettingsTests
{
    private sealed class FakePublisher : IPublisher
    {
        public Task Publish(object notification, CancellationToken cancellationToken = default) => Task.CompletedTask;

        public Task Publish<TNotification>(TNotification notification, CancellationToken cancellationToken = default)
            where TNotification : INotification => Task.CompletedTask;
    }

    private static PlatformDbContext CreateInMemoryDbContext()
    {
        var options = new DbContextOptionsBuilder<PlatformDbContext>()
            .UseInMemoryDatabase(databaseName: Guid.NewGuid().ToString())
            .Options;

        return new PlatformDbContext(options, new FakePublisher());
    }

    [Fact]
    public void Validator_ShouldAccept_JsonObject()
    {
        var validator = new UpdateSystemSettingsCommandValidator();
        var command = new UpdateSystemSettingsCommand("""{"name":"ChakraCore","contactEmail":"admin@example.com"}""");

        validator.Validate(command).IsValid.Should().BeTrue();
    }

    [Fact]
    public void Validator_ShouldReject_InvalidJson()
    {
        var validator = new UpdateSystemSettingsCommandValidator();

        validator.Validate(new UpdateSystemSettingsCommand("{name:}")).IsValid.Should().BeFalse();
    }

    [Fact]
    public void Validator_ShouldReject_NonObjectRoot()
    {
        var validator = new UpdateSystemSettingsCommandValidator();

        validator.Validate(new UpdateSystemSettingsCommand("[1,2,3]")).IsValid.Should().BeFalse();
    }

    [Fact]
    public void Validator_ShouldReject_ForbiddenKeys()
    {
        var validator = new UpdateSystemSettingsCommandValidator();

        validator.Validate(new UpdateSystemSettingsCommand("""{"__proto__":{"polluted":true}}""")).IsValid.Should().BeFalse();
        validator.Validate(new UpdateSystemSettingsCommand("""{"nested":{"constructor":"x"}}""")).IsValid.Should().BeFalse();
    }

    [Fact]
    public void Validator_ShouldReject_InvalidSystemUrl()
    {
        var validator = new UpdateSystemSettingsCommandValidator();

        validator.Validate(new UpdateSystemSettingsCommand("""{"url":"not-a-url"}""")).IsValid.Should().BeFalse();
        validator.Validate(new UpdateSystemSettingsCommand("""{"url":"javascript:alert(1)"}""")).IsValid.Should().BeFalse();
        validator.Validate(new UpdateSystemSettingsCommand("""{"url":"https://admin.example.com"}""")).IsValid.Should().BeTrue();
    }

    [Fact]
    public void Validator_ShouldReject_NullConfig()
    {
        var validator = new UpdateSystemSettingsCommandValidator();

        validator.Validate(new UpdateSystemSettingsCommand("null")).IsValid.Should().BeFalse();
    }

    [Fact]
    public void Validator_ShouldReject_OversizedConfig()
    {
        var validator = new UpdateSystemSettingsCommandValidator();
        var payload = "{\"description\":\"" + new string('a', 70 * 1024) + "\"}";

        validator.Validate(new UpdateSystemSettingsCommand(payload)).IsValid.Should().BeFalse();
    }

    [Fact]
    public async Task Handler_ShouldCreateSingleton_ThenUpdateInPlace()
    {
        await using var db = CreateInMemoryDbContext();
        var handler = new UpdateSystemSettingsCommandHandler(db);

        await handler.Handle(new UpdateSystemSettingsCommand("""{"name":"第一版"}"""), CancellationToken.None);
        await handler.Handle(new UpdateSystemSettingsCommand("""{"name":"第二版"}"""), CancellationToken.None);

        var rows = await db.SystemSettings.ToListAsync();
        rows.Should().HaveCount(1);
        rows[0].Id.Should().Be(1);
        rows[0].ConfigJson.Should().Be("""{"name":"第二版"}""");
    }
}
