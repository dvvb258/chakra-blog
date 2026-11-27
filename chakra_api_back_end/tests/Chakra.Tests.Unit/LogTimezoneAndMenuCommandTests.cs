using Content.Application.Series.Queries;
using FluentAssertions;
using Identity.Application.Users.Commands;
using Identity.Application.Users.DTOs;
using Identity.Domain.Enums;
using Identity.Infrastructure.Data;
using MediatR;
using Microsoft.EntityFrameworkCore;
using SharedKernel.Application.Exceptions;
using SharedKernel.Common;
using Xunit;

namespace Chakra.Tests.Unit;

public class LogTimezoneAndMenuCommandTests
{
    private sealed class FakePublisher : IPublisher
    {
        public Task Publish(object notification, CancellationToken cancellationToken = default) => Task.CompletedTask;

        public Task Publish<TNotification>(TNotification notification, CancellationToken cancellationToken = default)
            where TNotification : INotification => Task.CompletedTask;
    }

    private static IdentityDbContext CreateInMemoryIdentityDb()
    {
        var options = new DbContextOptionsBuilder<IdentityDbContext>()
            .UseInMemoryDatabase(databaseName: Guid.NewGuid().ToString())
            .Options;

        return new IdentityDbContext(options, new FakePublisher());
    }

    [Fact]
    public void NormalizeToUtc_ShouldConvertLocalAndUnspecifiedToUtc()
    {
        var utcInput = new DateTime(2026, 11, 27, 6, 0, 0, DateTimeKind.Utc);
        var localInput = new DateTime(2026, 11, 27, 14, 0, 0, DateTimeKind.Local);
        var unspecifiedBeijing = new DateTime(2026, 11, 27, 14, 0, 0, DateTimeKind.Unspecified);

        var normalizedUtc = TimeZoneHelper.NormalizeToUtc(utcInput);
        var normalizedLocal = TimeZoneHelper.NormalizeToUtc(localInput);
        var normalizedUnspecified = TimeZoneHelper.NormalizeToUtc(unspecifiedBeijing);

        normalizedUtc.Kind.Should().Be(DateTimeKind.Utc);
        normalizedUtc.Should().Be(utcInput);

        normalizedLocal.Kind.Should().Be(DateTimeKind.Utc);
        normalizedLocal.Should().Be(localInput.ToUniversalTime());

        // 北京时间 14:00 (Unspecified) 应规范为 UTC 06:00
        normalizedUnspecified.Kind.Should().Be(DateTimeKind.Utc);
        normalizedUnspecified.Should().Be(new DateTime(2026, 11, 27, 6, 0, 0, DateTimeKind.Utc));
        TimeZoneHelper.NormalizeToUtc((DateTime?)null).Should().BeNull();
    }

    [Fact]
    public async Task CreateAndUpdateMenu_ButtonWithoutPathWithPermissionCode_ShouldNotThrowNullReference()
    {
        await using var db = CreateInMemoryIdentityDb();
        var createHandler = new CreateMenuCommandHandler(db);

        var created = await createHandler.Handle(
            new CreateMenuCommand(new CreateMenuRequest
            {
                Name = "导出文章",
                Path = null!,
                PermissionCode = "content:article:export",
                Type = (int)MenuType.Button,
            }),
            CancellationToken.None);

        created.Path.Should().BeEmpty();
        created.PermissionCode.Should().Be("content:article:export");

        var updateHandler = new UpdateMenuCommandHandler(db);
        var updated = await updateHandler.Handle(
            new UpdateMenuCommand(
                created.Id,
                new UpdateMenuRequest
                {
                    Name = "导出文章按钮",
                    Path = null!,
                    PermissionCode = "content:article:export",
                    Type = (int)MenuType.Button,
                }),
            CancellationToken.None);

        updated.Name.Should().Be("导出文章按钮");
        updated.Path.Should().BeEmpty();
        updated.PermissionCode.Should().Be("content:article:export");
    }

    [Fact]
    public async Task CreateMenu_ButtonWithoutPathAndPermissionCode_ShouldThrowBusinessException400()
    {
        await using var db = CreateInMemoryIdentityDb();
        var createHandler = new CreateMenuCommandHandler(db);

        var act = async () => await createHandler.Handle(
            new CreateMenuCommand(new CreateMenuRequest
            {
                Name = "无权限码按钮",
                Path = null!,
                PermissionCode = null!,
                Type = (int)MenuType.Button,
            }),
            CancellationToken.None);

        await act.Should().ThrowAsync<BusinessException>();
    }

    [Fact]
    public async Task CreateRole_AfterSoftDeletingSameCode_ShouldSucceed()
    {
        await using var db = CreateInMemoryIdentityDb();
        var createHandler = new CreateRoleCommandHandler(db);
        var deleteHandler = new DeleteRoleCommandHandler(db);

        var first = await createHandler.Handle(
            new CreateRoleCommand(new CreateRoleRequest
            {
                Code = "Reviewer",
                Name = "审稿员",
            }),
            CancellationToken.None);

        await deleteHandler.Handle(new DeleteRoleCommand(first.Id), CancellationToken.None);

        var recreated = await createHandler.Handle(
            new CreateRoleCommand(new CreateRoleRequest
            {
                Code = "Reviewer",
                Name = "新审稿员",
            }),
            CancellationToken.None);

        recreated.Code.Should().Be("Reviewer");
        recreated.Id.Should().NotBe(first.Id);
    }

    [Fact]
    public void GetSeriesListQuery_ShouldDefaultOnlyPublishedToTrue()
    {
        var query = new GetSeriesListQuery();
        query.OnlyPublished.Should().BeTrue();
    }
}
