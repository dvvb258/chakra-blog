using FluentAssertions;
using Identity.Application.Common.Interfaces;
using Identity.Application.Common.Models;
using Identity.Application.Users.Commands;
using Identity.Application.Users.DTOs;
using Identity.Domain.Entities;
using Identity.Domain.Enums;
using Identity.Infrastructure.Data;
using MediatR;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Xunit;

namespace Chakra.Tests.Unit;

public class ProfileAndGithubAuthDtoTests
{
    private sealed class FakePublisher : IPublisher
    {
        public Task Publish(object notification, CancellationToken cancellationToken = default) => Task.CompletedTask;

        public Task Publish<TNotification>(TNotification notification, CancellationToken cancellationToken = default)
            where TNotification : INotification => Task.CompletedTask;
    }

    private sealed class FakeReadStore : IIdentityReadStore
    {
        public List<MenuRow> ActiveMenus { get; } = [];

        public Dictionary<string, List<MenuRow>> RoleMenus { get; } = new(StringComparer.OrdinalIgnoreCase);

        public Task<bool> HasPermissionAsync(string roleCode, string permissionCode, CancellationToken cancellationToken = default)
            => Task.FromResult(false);

        public Task<bool> IsAccessAllowedAsync(long userId, string roleCode, CancellationToken cancellationToken = default)
            => Task.FromResult(true);

        public Task<string?> GetActiveUserRoleAsync(long userId, CancellationToken cancellationToken = default)
            => Task.FromResult<string?>(null);

        public Task<IReadOnlyList<MenuRow>> GetActiveMenusAsync(CancellationToken cancellationToken = default)
            => Task.FromResult<IReadOnlyList<MenuRow>>(ActiveMenus);

        public Task<IReadOnlyList<MenuRow>> GetMenusByRoleCodeAsync(string roleCode, CancellationToken cancellationToken = default)
        {
            IReadOnlyList<MenuRow> menus = RoleMenus.TryGetValue(roleCode, out var value) ? value : [];
            return Task.FromResult(menus);
        }
    }

    private sealed class FakeGitHubOAuthService : IGitHubOAuthService
    {
        public bool IsEnabled => true;

        public GitHubUserInfo UserInfoToReturn { get; set; } = new()
        {
            Id = "gh-987654",
            Login = "editor-octocat",
            Name = "Octocat",
            AvatarUrl = "https://avatars.githubusercontent.com/u/1?v=4",
        };

        public string GetAuthorizationUrl(string state) => $"https://github.com/login/oauth/authorize?state={state}";

        public Task<GitHubUserInfo> GetUserInfoByCodeAsync(string code, CancellationToken cancellationToken = default)
            => Task.FromResult(UserInfoToReturn);
    }

    private static IdentityDbContext CreateInMemoryIdentityDb()
    {
        var options = new DbContextOptionsBuilder<IdentityDbContext>()
            .UseInMemoryDatabase(databaseName: Guid.NewGuid().ToString())
            .ConfigureWarnings(w => w.Ignore(InMemoryEventId.TransactionIgnoredWarning))
            .Options;

        return new IdentityDbContext(options, new FakePublisher());
    }

    private static FakeReadStore CreateEditorReadStore()
    {
        var readStore = new FakeReadStore();
        readStore.RoleMenus["Editor"] =
        [
            new MenuRow
            {
                Id = 1,
                Name = "文章管理",
                Path = "/articles",
                PermissionCode = "article:manage",
                Type = 2,
                Sort = 1,
            },
            new MenuRow
            {
                Id = 2,
                Name = "创建文章",
                Path = string.Empty,
                PermissionCode = "content:article:create",
                Type = (int)MenuType.Button,
                Sort = 2,
            },
        ];
        return readStore;
    }

    [Fact]
    public async Task UpdateProfile_NonAdminUser_ShouldPreserveAuthorizedMenusAndPermissions()
    {
        await using var db = CreateInMemoryIdentityDb();
        var user = new User("editor_alice", "Alice", "Editor", "alice@example.com");
        db.Users.Add(user);
        await db.SaveChangesAsync();

        var handler = new UpdateProfileCommandHandler(db, CreateEditorReadStore());

        var result = await handler.Handle(
            new UpdateProfileCommand(
                user.Id,
                new UpdateProfileRequest
                {
                    Nickname = "Alice Updated",
                    Email = "alice.updated@example.com",
                    AvatarUrl = "/uploads/avatars/alice.png",
                }),
            CancellationToken.None);

        result.Nickname.Should().Be("Alice Updated");
        result.Email.Should().Be("alice.updated@example.com");
        result.AvatarUrl.Should().Be("/uploads/avatars/alice.png");
        result.Menus.Should().BeEquivalentTo(["/articles"]);
        result.Permissions.Should().BeEquivalentTo(["article:manage", "content:article:create"]);
    }

    [Fact]
    public async Task BindGithub_And_UnbindGithub_NonAdminUser_ShouldPreserveAuthorizedMenusAndPermissions()
    {
        await using var db = CreateInMemoryIdentityDb();
        var user = new User("editor_bob", "Bob", "Editor", "bob@example.com");
        user.SetPassword("StrongPass123!", new PasswordHasher<User>());
        db.Users.Add(user);
        await db.SaveChangesAsync();

        var readStore = CreateEditorReadStore();
        var githubService = new FakeGitHubOAuthService();
        var bindHandler = new BindGithubCommandHandler(db, githubService, readStore);

        var bound = await bindHandler.Handle(new BindGithubCommand(user.Id, "oauth-code-123"), CancellationToken.None);

        bound.GithubId.Should().Be("gh-987654");
        bound.Menus.Should().BeEquivalentTo(["/articles"]);
        bound.Permissions.Should().BeEquivalentTo(["article:manage", "content:article:create"]);

        var unbindHandler = new UnbindGithubCommandHandler(db, readStore);
        var unbound = await unbindHandler.Handle(new UnbindGithubCommand(user.Id), CancellationToken.None);

        unbound.GithubId.Should().BeNull();
        unbound.Menus.Should().BeEquivalentTo(["/articles"]);
        unbound.Permissions.Should().BeEquivalentTo(["article:manage", "content:article:create"]);
    }
}
