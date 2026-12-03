using System.IdentityModel.Tokens.Jwt;
using System.Net;
using System.Runtime.CompilerServices;
using Content.Application.Settings.Commands;
using Content.Application.Stats.Commands;
using Content.Domain.Entities;
using Content.Domain.Enums;
using Content.Infrastructure.Data;
using FluentAssertions;
using Identity.Application.Common;
using Identity.Application.Common.Interfaces;
using Identity.Application.Common.Models;
using Identity.Application.Users.Commands;
using Identity.Application.Users.DTOs;
using Identity.Application.Users.Events;
using Identity.Controllers;
using Identity.Domain.Entities;
using Identity.Domain.Events;
using Identity.Infrastructure.Data;
using Identity.Infrastructure.Services;
using MediatR;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using SharedKernel.Application;
using SharedKernel.Application.Behaviors;
using SharedKernel.Application.Exceptions;
using SharedKernel.Common;
using Xunit;

namespace Chakra.Tests.Unit;

public class SecurityHardeningTests
{
    private sealed class FakePublisher : IPublisher
    {
        public Task Publish(object notification, CancellationToken cancellationToken = default) => Task.CompletedTask;

        public Task Publish<TNotification>(TNotification notification, CancellationToken cancellationToken = default)
            where TNotification : INotification => Task.CompletedTask;
    }

    private sealed class FakeIdentityReadStore : IIdentityReadStore
    {
        public bool AccessAllowed { get; set; } = true;

        public Task<bool> HasPermissionAsync(string roleCode, string permissionCode, CancellationToken cancellationToken = default)
            => Task.FromResult(false);

        public Task<bool> IsAccessAllowedAsync(long userId, string roleCode, CancellationToken cancellationToken = default)
            => Task.FromResult(AccessAllowed);

        public Task<string?> GetActiveUserRoleAsync(long userId, CancellationToken cancellationToken = default)
            => Task.FromResult<string?>("Editor");

        public Task<IReadOnlyList<MenuRow>> GetActiveMenusAsync(CancellationToken cancellationToken = default)
            => Task.FromResult<IReadOnlyList<MenuRow>>([]);

        public Task<IReadOnlyList<MenuRow>> GetMenusByRoleCodeAsync(string roleCode, CancellationToken cancellationToken = default)
            => Task.FromResult<IReadOnlyList<MenuRow>>([]);
    }

    private sealed class FakeGitHubOAuthService : IGitHubOAuthService
    {
        public bool IsEnabled => true;

        public GitHubUserInfo UserInfo { get; set; } = new()
        {
            Id = "gh-12345",
            Login = "octo-dev",
            Name = "Octo Dev",
            Email = "octo@example.com",
            AvatarUrl = "https://avatars.githubusercontent.com/u/1",
        };

        public string GetAuthorizationUrl(string state) => $"https://github.com/login/oauth/authorize?state={state}";

        public Task<GitHubUserInfo> GetUserInfoByCodeAsync(string code, CancellationToken cancellationToken = default)
            => Task.FromResult(UserInfo);
    }

    private sealed class FakeAuditLogQueue : IAuditLogQueue
    {
        public List<AuditLogEntry> Entries { get; } = [];

        public long DroppedAuditLogCount => 0;

        public long DroppedExceptionLogCount => 0;

        public bool EnqueueAuditLog(AuditLogEntry entry)
        {
            Entries.Add(entry);
            return true;
        }

        public bool EnqueueExceptionLog(ExceptionLogEntry entry) => true;

        public async IAsyncEnumerable<AuditLogEntry> ReadAuditLogsAsync(
            [EnumeratorCancellation] CancellationToken cancellationToken = default)
        {
            await Task.CompletedTask;
            yield break;
        }

        public async IAsyncEnumerable<ExceptionLogEntry> ReadExceptionLogsAsync(
            [EnumeratorCancellation] CancellationToken cancellationToken = default)
        {
            await Task.CompletedTask;
            yield break;
        }

        public void Complete()
        {
        }
    }

    private sealed class AnonymousCurrentUser : ICurrentUser
    {
        public long UserId => 0;

        public string Username => string.Empty;

        public bool IsAuthenticated => false;

        public bool IsInRole(string role) => false;
    }

    private sealed class FakeMediator : IMediator
    {
        public Task Publish(object notification, CancellationToken cancellationToken = default) => Task.CompletedTask;

        public Task Publish<TNotification>(TNotification notification, CancellationToken cancellationToken = default)
            where TNotification : INotification => Task.CompletedTask;

        public Task<TResponse> Send<TResponse>(IRequest<TResponse> request, CancellationToken cancellationToken = default)
            => Task.FromResult<TResponse>(default!);

        public Task Send<TRequest>(TRequest request, CancellationToken cancellationToken = default)
            where TRequest : IRequest => Task.CompletedTask;

        public Task<object?> Send(object request, CancellationToken cancellationToken = default) => Task.FromResult<object?>(null);

        public IAsyncEnumerable<TResponse> CreateStream<TResponse>(IStreamRequest<TResponse> request, CancellationToken cancellationToken = default)
            => throw new NotImplementedException();

        public IAsyncEnumerable<object?> CreateStream(object request, CancellationToken cancellationToken = default)
            => throw new NotImplementedException();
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

    [Theory]
    [InlineData("127.0.0.1", true)]
    [InlineData("::1", true)]
    [InlineData("10.0.0.5", true)]
    [InlineData("172.16.8.1", true)]
    [InlineData("192.168.1.10", true)]
    [InlineData("169.254.169.254", true)]
    [InlineData("100.64.0.1", true)]
    [InlineData("::ffff:127.0.0.1", true)]
    [InlineData("fe80::1", true)]
    [InlineData("fc00::1", true)]
    [InlineData("8.8.8.8", false)]
    [InlineData("2606:4700:4700::1111", false)]
    public void UrlSafety_IsPrivateOrReservedIpAddress_ShouldDetectInternalRanges(string ip, bool expectedPrivate)
    {
        UrlSafety.IsPrivateOrReservedIpAddress(IPAddress.Parse(ip)).Should().Be(expectedPrivate);
    }

    [Theory]
    [InlineData("http://127.0.0.1/feed", false)]
    [InlineData("http://localhost:8080/api", false)]
    [InlineData("http://169.254.169.254/latest/meta-data/", false)]
    [InlineData("http://metadata.internal/token", false)]
    [InlineData("ftp://example.com/file", false)]
    [InlineData("https://devblogs.microsoft.com/dotnet/feed/", true)]
    public void UrlSafety_TryValidatePublicHttpUrl_ShouldBlockInternalAndInvalidUrls(string rawUrl, bool expectedValid)
    {
        UrlSafety.TryValidatePublicHttpUrl(rawUrl, out _).Should().Be(expectedValid);
    }

    [Fact]
    public void Validators_ShouldRejectDangerousUrlsAndEmails()
    {
        var siteValidator = new UpdateSiteSettingsCommandValidator();
        siteValidator.Validate(new UpdateSiteSettingsCommand("""{"socials":{"github":"javascript:alert(1)"}}""")).IsValid.Should().BeFalse();
        siteValidator.Validate(new UpdateSiteSettingsCommand("""{"socials":{"email":"mailto:evil@example.com"}}""")).IsValid.Should().BeFalse();
        siteValidator.Validate(new UpdateSiteSettingsCommand("""{"avatar":"//evil.example.com/a.png"}""")).IsValid.Should().BeFalse();
        siteValidator.Validate(new UpdateSiteSettingsCommand("""{"notFound":{"image":"javascript:alert(1)"}}""")).IsValid.Should().BeFalse();
        siteValidator.Validate(new UpdateSiteSettingsCommand("""{"avatar":"/images/tech/default-avatar.svg","socials":{"github":"https://github.com/dvvb258/chakra-blog","email":"hi@example.com"}}""")).IsValid.Should().BeTrue();

        var profileValidator = new UpdateProfileCommandValidator();
        profileValidator.Validate(new UpdateProfileCommand(1, new UpdateProfileRequest { Nickname = "Bob", AvatarUrl = "javascript:alert(1)" })).IsValid.Should().BeFalse();
        profileValidator.Validate(new UpdateProfileCommand(1, new UpdateProfileRequest { Nickname = "Bob", AvatarUrl = "//evil.com/a.png" })).IsValid.Should().BeFalse();
        profileValidator.Validate(new UpdateProfileCommand(1, new UpdateProfileRequest { Nickname = "Bob", AvatarUrl = "/uploads/2026/12/a.png" })).IsValid.Should().BeTrue();
    }

    [Fact]
    public async Task SessionInvalidation_ShouldEvictAccessCache_AndRejectPriorAccessTokensImmediately()
    {
        await using var db = CreateIdentityDb();
        using var cache = new MemoryCache(new MemoryCacheOptions());
        var readStore = new FakeIdentityReadStore { AccessAllowed = true };
        var jwtOptions = Options.Create(new JwtSettings());
        var tokenService = new JwtTokenService(jwtOptions);
        var validator = new UserAccessValidator(readStore, cache);

        var user = new User("editor_s", "Editor S", "Editor");
        db.Users.Add(user);
        await db.SaveChangesAsync();

        var handler = new JwtSecurityTokenHandler();
        var token1 = handler.ReadJwtToken(tokenService.GenerateAccessToken(user));
        var ts1 = long.Parse(token1.Claims.First(c => c.Type == UserAccessCacheKeys.IssuedTimestampClaim).Value);

        // 先写入缓存，确认首次校验通过
        (await validator.IsAccessAllowedAsync(user.Id, "Editor", ts1)).Should().BeTrue();

        // 触发安全变更领域事件（改密/角色变更/停用）
        var eventHandler = new UserSessionInvalidatedDomainEventHandler(
            db,
            NullLogger<UserSessionInvalidatedDomainEventHandler>.Instance,
            cache,
            jwtOptions);
        await eventHandler.Handle(new UserSessionInvalidatedDomainEvent(user.Id, "PasswordChanged"), CancellationToken.None);

        // 旧 AccessToken 即使在同一毫秒内也必须被立刻拒绝，不可等待 60 秒缓存过期
        (await validator.IsAccessAllowedAsync(user.Id, "Editor", ts1)).Should().BeFalse();

        // 重新签发的新 AccessToken 必须可以立即通过
        var token2 = handler.ReadJwtToken(tokenService.GenerateAccessToken(user));
        var ts2 = long.Parse(token2.Claims.First(c => c.Type == UserAccessCacheKeys.IssuedTimestampClaim).Value);
        (await validator.IsAccessAllowedAsync(user.Id, "Editor", ts2)).Should().BeTrue();
    }

    [Fact]
    public async Task RefreshTokenReplay_ShouldRevokeAllActiveTokens_AndInvalidateAccessSession()
    {
        await using var db = CreateIdentityDb();
        using var cache = new MemoryCache(new MemoryCacheOptions());
        var readStore = new FakeIdentityReadStore { AccessAllowed = true };
        var jwtOptions = Options.Create(new JwtSettings());
        var tokenService = new JwtTokenService(jwtOptions);
        var validator = new UserAccessValidator(readStore, cache);

        var user = new User("editor_r", "Editor R", "Editor");
        db.Users.Add(user);

        const string oldRawToken = "revoked-old-refresh-token";
        const string activeRawToken = "current-active-refresh-token";
        var oldToken = new RefreshToken(user.Id, tokenService.HashRefreshToken(oldRawToken), DateTime.UtcNow.AddDays(7));
        oldToken.Revoke(tokenService.HashRefreshToken(activeRawToken));
        var activeToken = new RefreshToken(user.Id, tokenService.HashRefreshToken(activeRawToken), DateTime.UtcNow.AddDays(7));

        db.RefreshTokens.AddRange(oldToken, activeToken);
        await db.SaveChangesAsync();

        var jwt = new JwtSecurityTokenHandler().ReadJwtToken(tokenService.GenerateAccessToken(user));
        var preReplayTs = long.Parse(jwt.Claims.First(c => c.Type == UserAccessCacheKeys.IssuedTimestampClaim).Value);
        (await validator.IsAccessAllowedAsync(user.Id, "Editor", preReplayTs)).Should().BeTrue();

        var handler = new RefreshTokenCommandHandler(db, readStore, tokenService, cache, jwtOptions);
        var act = async () => await handler.Handle(new RefreshTokenCommand(oldRawToken, "127.0.0.1"), CancellationToken.None);

        var ex = await act.Should().ThrowAsync<BusinessException>();
        ex.Which.Code.Should().Be(401);

        var reloadedActive = await db.RefreshTokens.FindAsync(activeToken.Id);
        reloadedActive!.IsRevoked.Should().BeTrue();
        (await validator.IsAccessAllowedAsync(user.Id, "Editor", preReplayTs)).Should().BeFalse();
    }

    [Fact]
    public async Task Login_DisabledUserWithWrongPassword_ShouldReturn401WithoutEnumeratingAccountState()
    {
        await using var db = CreateIdentityDb();
        var hasher = new PasswordHasher<User>();
        var user = new User("inactive_u", "Inactive", "Editor");
        user.SetPassword("RightPass123!", hasher);
        user.Deactivate();
        db.Users.Add(user);
        await db.SaveChangesAsync();

        var handler = new LoginCommandHandler(
            db,
            new FakeIdentityReadStore(),
            hasher,
            new JwtTokenService(Options.Create(new JwtSettings())));

        var wrongAct = async () => await handler.Handle(new LoginCommand("inactive_u", "WrongPass!"), CancellationToken.None);
        var wrongEx = await wrongAct.Should().ThrowAsync<BusinessException>();
        wrongEx.Which.Code.Should().Be(401);

        var rightAct = async () => await handler.Handle(new LoginCommand("inactive_u", "RightPass123!"), CancellationToken.None);
        var rightEx = await rightAct.Should().ThrowAsync<BusinessException>();
        rightEx.Which.Code.Should().Be(403);
    }

    [Fact]
    public async Task PromotedAdminRole_ShouldBeBlockedFromGithubBindAndLogin_AndDuplicateBindShouldNotLeakUsername()
    {
        await using var db = CreateIdentityDb();
        var readStore = new FakeIdentityReadStore();
        var oauthService = new FakeGitHubOAuthService();

        var promotedUser = new User("custom_boss", "Custom Boss", "Editor", "boss@example.com");
        promotedUser.BindGithub("gh-boss");
        promotedUser.UpdateRole("Admin");

        var editorOwner = new User("secret_owner_name", "Owner", "Editor", "owner@example.com");
        editorOwner.BindGithub("gh-taken");

        var editorRequester = new User("requester", "Requester", "Editor", "req@example.com");
        db.Users.AddRange(promotedUser, editorOwner, editorRequester);
        await db.SaveChangesAsync();

        // 1. 已绑过 GitHub 的账号升级为 Admin 后，严禁再通过 GitHub 登录
        oauthService.UserInfo = new GitHubUserInfo
        {
            Id = "gh-boss",
            Login = "boss-gh",
            Email = "boss@example.com",
        };
        var loginHandler = new GitHubLoginCommandHandler(
            db,
            readStore,
            oauthService,
            new JwtTokenService(Options.Create(new JwtSettings())),
            NullLogger<GitHubLoginCommandHandler>.Instance);

        var loginAct = async () => await loginHandler.Handle(new GitHubLoginCommand("code-1"), CancellationToken.None);
        var loginEx = await loginAct.Should().ThrowAsync<BusinessException>();
        loginEx.Which.Code.Should().Be(403);

        // 2. 拥有 Admin 角色的非默认用户名账号同样禁止绑定 GitHub
        var bindHandler = new BindGithubCommandHandler(db, oauthService, readStore);
        var bindAdminAct = async () => await bindHandler.Handle(new BindGithubCommand(promotedUser.Id, "code-2"), CancellationToken.None);
        var bindAdminEx = await bindAdminAct.Should().ThrowAsync<BusinessException>();
        bindAdminEx.Which.Code.Should().Be(403);

        // 3. 普通用户尝试绑定已被占用的 GitHub 时，错误消息不得泄露占用者的 Username
        oauthService.UserInfo = new GitHubUserInfo
        {
            Id = "gh-taken",
            Login = "taken-gh",
            Email = "taken@example.com",
        };
        var dupAct = async () => await bindHandler.Handle(new BindGithubCommand(editorRequester.Id, "code-3"), CancellationToken.None);
        var dupEx = await dupAct.Should().ThrowAsync<BusinessException>();
        dupEx.Which.Code.Should().Be(400);
        dupEx.Which.Message.Should().NotContain("secret_owner_name");
    }

    [Fact]
    public async Task AuditLogBehavior_ShouldPopulateUserInfoOnLoginSuccessAndAccountOnLoginFailure()
    {
        var queue = new FakeAuditLogQueue();
        var httpAccessor = new HttpContextAccessor { HttpContext = new DefaultHttpContext() };
        var behavior = new AuditLogBehavior<LoginCommand, AuthTokenDto>(queue, new AnonymousCurrentUser(), httpAccessor);

        var successCmd = new LoginCommand("alice", "Secret123!", "127.0.0.1");
        await behavior.Handle(
            successCmd,
            _ => Task.FromResult(new AuthTokenDto
            {
                AccessToken = "at",
                RefreshToken = "rt",
                ExpiresIn = 3600,
                User = new CurrentUserDto { Id = 42, Username = "alice" },
            }),
            CancellationToken.None);

        queue.Entries.Should().ContainSingle();
        queue.Entries[0].UserId.Should().Be(42);
        queue.Entries[0].Username.Should().Be("alice");
        queue.Entries[0].IsSuccess.Should().BeTrue();

        var failAct = async () => await behavior.Handle(
            new LoginCommand("alice", "WrongPass", "127.0.0.1"),
            _ => throw new BusinessException("账号或密码错误", 401),
            CancellationToken.None);
        await failAct.Should().ThrowAsync<BusinessException>();

        queue.Entries.Should().HaveCount(2);
        queue.Entries[1].UserId.Should().BeNull();
        queue.Entries[1].Username.Should().Be("alice");
        queue.Entries[1].IsSuccess.Should().BeFalse();
    }

    [Fact]
    public async Task StatsHandlers_ShouldRejectNonPublishedArticles_AndCapForgedVisitorsPerIp()
    {
        await using var db = CreateBlogDb();
        using var cache = new MemoryCache(new MemoryCacheOptions());
        var category = new Category("安全");
        db.Categories.Add(category);

        var draft = new Article("草稿文章", "正文", categoryId: category.Id, status: ArticleStatus.Draft);
        var published = new Article("已发布文章", "正文", categoryId: category.Id, status: ArticleStatus.Published);
        db.Articles.AddRange(draft, published);
        await db.SaveChangesAsync();

        var viewHandler = new IncrementArticleViewCommandHandler(db, cache);
        var likeHandler = new IncrementArticleLikeCommandHandler(db, cache);
        var unlikeHandler = new DecrementArticleLikeCommandHandler(db);

        // 非公开文章在阅读/点赞/取消点赞接口一律返回 404，防止探测
        await FluentActions.Awaiting(() => viewHandler.Handle(new IncrementArticleViewCommand(draft.Id, "127.0.0.1", "v_1"), CancellationToken.None))
            .Should().ThrowAsync<NotFoundException>();
        await FluentActions.Awaiting(() => likeHandler.Handle(new IncrementArticleLikeCommand(draft.Id, "127.0.0.1", "v_1"), CancellationToken.None))
            .Should().ThrowAsync<NotFoundException>();
        await FluentActions.Awaiting(() => unlikeHandler.Handle(new DecrementArticleLikeCommand(draft.Id, "127.0.0.1", "v_1"), CancellationToken.None))
            .Should().ThrowAsync<NotFoundException>();

        // 同一 IP 轮换大量 X-Visitor-Id 伪造刷赞，第 11 个起触发 429 拦截
        for (var i = 1; i <= 10; i++)
        {
            await likeHandler.Handle(new IncrementArticleLikeCommand(published.Id, "203.0.113.9", $"vid_{i}"), CancellationToken.None);
        }

        var ex = await FluentActions.Awaiting(() =>
            likeHandler.Handle(new IncrementArticleLikeCommand(published.Id, "203.0.113.9", "vid_11"), CancellationToken.None))
            .Should().ThrowAsync<BusinessException>();
        ex.Which.Code.Should().Be(429);
    }

    [Fact]
    public void AuthController_ShouldEnforceRateLimitingAndHandleWhitespaceOAuthSecretFallback()
    {
        var methods = new[]
        {
            nameof(AuthController.LoginAsync),
            nameof(AuthController.RefreshAsync),
            nameof(AuthController.RevokeAsync),
            nameof(AuthController.GetGitHubAuthorizeUrl),
            nameof(AuthController.GitHubLoginAsync),
        };

        foreach (var methodName in methods)
        {
            var method = typeof(AuthController).GetMethod(methodName);
            method.Should().NotBeNull();
            method!.GetCustomAttributes(typeof(EnableRateLimitingAttribute), inherit: false)
                .Should().NotBeEmpty($"{methodName} 必须配置速率限制");
        }

        var config = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Identity:OAuthStateSecret"] = "   ",
                ["JwtSettings:Secret"] = "fallback-default-jwt-secret-key-for-local-start",
            })
            .Build();

        var controller = new AuthController(
            new FakeMediator(),
            new AnonymousCurrentUser(),
            new FakeGitHubOAuthService(),
            config);
        controller.ControllerContext = new ControllerContext
        {
            HttpContext = new DefaultHttpContext(),
        };

        var result = controller.GetGitHubAuthorizeUrl().Should().BeOfType<OkObjectResult>().Subject;
        var payload = result.Value.Should().BeOfType<ApiResult<GitHubAuthorizeDto>>().Subject;
        payload.Data!.State.Should().NotBeNullOrWhiteSpace();
        payload.Data.State.Split('_').Should().HaveCount(3);
    }
}
