using System.Text.Json;
using ApiHost.JsonConverters;
using FluentAssertions;
using Identity.Application.Users.Commands;
using Identity.Application.Users.DTOs;
using Identity.Domain.Entities;
using Identity.Domain.Enums;
using Identity.Infrastructure.Data;
using MediatR;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using SharedKernel.Application;
using SharedKernel.Application.Exceptions;
using Xunit;

namespace Chakra.Tests.Unit;

public class FunctionalArchitectureFixTests
{
    private sealed class FakePublisher : IPublisher
    {
        public Task Publish(object notification, CancellationToken cancellationToken = default) => Task.CompletedTask;

        public Task Publish<TNotification>(TNotification notification, CancellationToken cancellationToken = default)
            where TNotification : INotification => Task.CompletedTask;
    }

    private static IdentityDbContext CreateIdentityDb()
    {
        var options = new DbContextOptionsBuilder<IdentityDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .ConfigureWarnings(w => w.Ignore(InMemoryEventId.TransactionIgnoredWarning))
            .Options;
        return new IdentityDbContext(options, new FakePublisher());
    }

    [Fact]
    public void PaginationHelper_CalculateOffset_ShouldNotOverflowInt32()
    {
        var offset = PaginationHelper.CalculateOffset(300_000_000, 10);
        offset.Should().Be(2_999_999_990L);
        offset.Should().BeGreaterThan(0L);
    }

    [Fact]
    public async Task UpdateUserRole_ShouldAllowCustomActiveRole()
    {
        await using var db = CreateIdentityDb();
        var role = new Role("Reviewer", "审稿员", "审核业务数据", isSystem: false);
        var user = new User("member_u", "成员", "Member");
        db.Roles.Add(role);
        db.Users.Add(user);
        await db.SaveChangesAsync();

        var handler = new UpdateUserRoleCommandHandler(db);
        await handler.Handle(new UpdateUserRoleCommand(user.Id, "reviewer"), CancellationToken.None);

        var updated = await db.Users.FindAsync(user.Id);
        updated!.Role.Should().Be("Reviewer");
    }

    [Fact]
    public async Task DeleteRole_ShouldBlockCaseInsensitiveAssignedUser_AndCleanRoleMenus()
    {
        await using var db = CreateIdentityDb();
        var role = new Role("Reviewer", "审稿员", "审核", isSystem: false);
        var assignedUser = new User("u1", "U1", "reviewer");
        var menu = new Menu("测试菜单", "/test", "test:view", type: MenuType.Menu);
        db.Roles.Add(role);
        db.Users.Add(assignedUser);
        db.Menus.Add(menu);
        db.RoleMenus.Add(new RoleMenu(role.Id, menu.Id));
        await db.SaveChangesAsync();

        var handler = new DeleteRoleCommandHandler(db);
        var actBlocked = async () => await handler.Handle(new DeleteRoleCommand(role.Id), CancellationToken.None);
        await actBlocked.Should().ThrowAsync<BusinessException>();

        assignedUser.UpdateRole("Member");
        await db.SaveChangesAsync();

        await handler.Handle(new DeleteRoleCommand(role.Id), CancellationToken.None);
        var remainingMappings = await db.RoleMenus.IgnoreQueryFilters().Where(rm => rm.RoleId == role.Id).ToListAsync();
        remainingMappings.Should().BeEmpty();
    }

    [Fact]
    public async Task UpdateMenu_MultiHopCircularParent_ShouldThrowBusinessException()
    {
        await using var db = CreateIdentityDb();
        var parent = new Menu("目录A", "/a", "a:view", type: MenuType.Directory);
        db.Menus.Add(parent);
        await db.SaveChangesAsync();

        var child = new Menu("菜单B", "/b", "b:view", parentId: parent.Id, type: MenuType.Menu);
        db.Menus.Add(child);
        await db.SaveChangesAsync();

        var handler = new UpdateMenuCommandHandler(db);
        var act = async () => await handler.Handle(
            new UpdateMenuCommand(parent.Id, new UpdateMenuRequest
            {
                ParentId = child.Id,
                Name = "目录A",
                Path = "/a",
                PermissionCode = "a:view",
                Type = (int)MenuType.Directory,
            }),
            CancellationToken.None);

        await act.Should().ThrowAsync<BusinessException>()
            .WithMessage("*循环*");
    }

    [Fact]
    public void Validators_WithNullRequest_ShouldFailValidationGracefullyWithoutThrowing()
    {
        new ChangePasswordCommandValidator().Validate(new ChangePasswordCommand(1, null!)).IsValid.Should().BeFalse();
        new UpdateProfileCommandValidator().Validate(new UpdateProfileCommand(1, null!)).IsValid.Should().BeFalse();
        new CreateRoleCommandValidator().Validate(new CreateRoleCommand(null!)).IsValid.Should().BeFalse();
        new UpdateRoleCommandValidator().Validate(new UpdateRoleCommand(1, null!)).IsValid.Should().BeFalse();
        new CreateMenuCommandValidator().Validate(new CreateMenuCommand(null!)).IsValid.Should().BeFalse();
        new UpdateMenuCommandValidator().Validate(new UpdateMenuCommand(1, null!)).IsValid.Should().BeFalse();
    }

    [Fact]
    public void BeijingDateTimeConverters_MaxAndMinDateTime_ShouldNotOverflow()
    {
        var options = new JsonSerializerOptions();
        options.Converters.Add(new BeijingDateTimeConverter());
        options.Converters.Add(new BeijingNullableDateTimeConverter());

        var actMax = () => JsonSerializer.Serialize(DateTime.MaxValue, options);
        var actMin = () => JsonSerializer.Serialize(DateTime.MinValue, options);
        DateTime? nullableMax = DateTime.MaxValue;
        var actNullableMax = () => JsonSerializer.Serialize(nullableMax, options);

        actMax.Should().NotThrow();
        actMin.Should().NotThrow();
        actNullableMax.Should().NotThrow();
    }
}
