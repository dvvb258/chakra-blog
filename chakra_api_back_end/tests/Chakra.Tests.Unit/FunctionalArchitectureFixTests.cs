using System.Text.Json;
using ApiHost.JsonConverters;
using Content.Application.Articles.Commands;
using Content.Application.Articles.DTOs;
using Content.Application.Categories.Commands;
using Content.Application.Series.Commands;
using Content.Application.Series.DTOs;
using Content.Application.Series.Queries;
using Content.Domain.Entities;
using Content.Domain.Enums;
using Content.Infrastructure.Data;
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

    private static BlogDbContext CreateBlogDb()
    {
        var options = new DbContextOptionsBuilder<BlogDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .ConfigureWarnings(w => w.Ignore(InMemoryEventId.TransactionIgnoredWarning))
            .Options;
        return new BlogDbContext(options, new FakePublisher());
    }

    [Fact]
    public void PaginationHelper_CalculateOffset_ShouldNotOverflowInt32()
    {
        var offset = PaginationHelper.CalculateOffset(300_000_000, 10);
        offset.Should().Be(2_999_999_990L);
        offset.Should().BeGreaterThan(0L);
    }

    [Fact]
    public void ArticleNormalizeTags_ShouldTrimDeduplicateAndFilterEmpty()
    {
        var normalized = Article.NormalizeTags(["  .NET ", "", "   ", ".net", "C# ", "c#"]);
        normalized.Should().Equal(".NET", "C#");
    }

    [Fact]
    public async Task UpdateUserRole_ShouldAllowCustomActiveRole()
    {
        await using var db = CreateIdentityDb();
        var role = new Role("Reviewer", "审稿员", "审核技术文章", isSystem: false);
        var user = new User("editor_u", "编辑者", "Editor");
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

        // 变更用户角色后再删除，应同时清理 RoleMenus
        assignedUser.UpdateRole("Editor");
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
    public async Task UpdateSeries_NegativeVersion_ShouldThrowConcurrency409()
    {
        await using var db = CreateBlogDb();
        var series = new Series("专栏", "描述");
        db.Series.Add(series);
        await db.SaveChangesAsync();

        var handler = new UpdateSeriesCommandHandler(db);
        var act = async () => await handler.Handle(
            new UpdateSeriesCommand(series.Id, new UpdateSeriesRequest
            {
                Name = "专栏新名称",
                Version = -1,
            }),
            CancellationToken.None);

        var ex = await act.Should().ThrowAsync<BusinessException>();
        ex.Which.Code.Should().Be(409);
    }

    [Fact]
    public async Task NonAdmin_UpdatingPendingReviewWithoutResubmit_ShouldResetToDraft()
    {
        await using var db = CreateBlogDb();
        var cat = new Category("架构");
        db.Categories.Add(cat);
        var article = new Article("标题", "正文内容", categoryId: cat.Id, createdByUserId: 100, status: ArticleStatus.PendingReview);
        db.Articles.Add(article);
        await db.SaveChangesAsync();

        var handler = new UpdateArticleCommandHandler(db);
        await handler.Handle(
            new UpdateArticleCommand(
                article.Id,
                new UpdateArticleRequest
                {
                    Title = "修改后标题",
                    Content = "修改后正文",
                    CategoryId = cat.Id,
                    Version = article.Version,
                },
                CurrentUserId: 100,
                IsAdmin: false),
            CancellationToken.None);

        var updated = await db.Articles.FindAsync(article.Id);
        updated!.Status.Should().Be(ArticleStatus.Draft);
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
        new CreateArticleCommandValidator().Validate(new CreateArticleCommand(null!, 1, "u", false)).IsValid.Should().BeFalse();
        new UpdateArticleCommandValidator().Validate(new UpdateArticleCommand(1, null!, 1, false)).IsValid.Should().BeFalse();
        new CreateCategoryCommandValidator().Validate(new CreateCategoryCommand(null!)).IsValid.Should().BeFalse();
        new UpdateCategoryCommandValidator().Validate(new UpdateCategoryCommand(1, null!)).IsValid.Should().BeFalse();
        new CreateSeriesCommandValidator().Validate(new CreateSeriesCommand(null!, "u")).IsValid.Should().BeFalse();
        new UpdateSeriesCommandValidator().Validate(new UpdateSeriesCommand(1, null!)).IsValid.Should().BeFalse();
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

    [Fact]
    public void GetSeriesByIdQuery_ShouldDefaultOnlyPublishedToTrue()
    {
        new GetSeriesByIdQuery(1).OnlyPublished.Should().BeTrue();
        new GetSeriesByIdQuery(1, OnlyPublished: false).OnlyPublished.Should().BeFalse();
    }
}
