using System.Net;
using System.Security.Claims;
using System.Text;
using Chakra.BuildingBlocks.Core.Abstractions;
using Chakra.BuildingBlocks.Core.Application.Attributes;
using Chakra.BuildingBlocks.Core.Application.Behaviors;
using Chakra.BuildingBlocks.Core.Application.CQRS;
using Chakra.BuildingBlocks.Core.Application.Results;
using Chakra.BuildingBlocks.Core.Common;
using Chakra.BuildingBlocks.Core.Constants;
using Chakra.BuildingBlocks.Core.Exceptions;
using Chakra.BuildingBlocks.Infrastructure.Caching;
using Chakra.BuildingBlocks.Infrastructure.Storage;
using Chakra.BuildingBlocks.Web.Authorization;
using FluentAssertions;
using Microsoft.AspNetCore.Authorization;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;
using Xunit;

namespace Chakra.Tests.Unit;

public class InfrastructureAndSecurityTests
{
    private sealed class FixedTimeProvider(DateTimeOffset utcNow) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => utcNow;
    }

    private sealed class StubHostEnvironment(string rootPath) : IHostEnvironment
    {
        public string EnvironmentName { get; set; } = Environments.Development;

        public string ApplicationName { get; set; } = "Chakra.Tests";

        public string ContentRootPath { get; set; } = rootPath;

        public IFileProvider ContentRootFileProvider { get; set; } = new NullFileProvider();
    }

    private sealed class StubCurrentUser : ICurrentUser
    {
        public long UserId => 42L;

        public string Username => "alice";

        public bool IsAuthenticated => true;

        public bool IsInRole(string role) => false;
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

    private sealed class StubRequestContext : IRequestContext
    {
        public string? TraceId => "trace-req-9";

        public string? Resource => "/api/admin/platform/configs/site.name";

        public string? IpAddress => "10.0.0.5";
    }

    private sealed record RegularCommand : ICommand<Result>;

    [SkipAuditLog]
    private sealed record HighFrequencyCommand : ICommand<Result>;

    [Fact]
    public async Task MemoryCacheService_GetOrSet_ShouldInvokeFactoryOnceAndSupportRemove()
    {
        using var memoryCache = new MemoryCache(new MemoryCacheOptions());
        var cacheService = new MemoryCacheService(memoryCache, Options.Create(new RedisOptions()));

        var calls = 0;
        var first = await cacheService.GetOrSetAsync("k1", _ =>
        {
            Interlocked.Increment(ref calls);
            return Task.FromResult("cached-val");
        });

        var second = await cacheService.GetOrSetAsync("k1", _ =>
        {
            Interlocked.Increment(ref calls);
            return Task.FromResult("other-val");
        });

        first.Should().Be("cached-val");
        second.Should().Be("cached-val");
        calls.Should().Be(1);

        await cacheService.RemoveAsync("k1");
        (await cacheService.GetAsync<string>("k1")).Should().BeNull();
    }

    [Fact]
    public async Task MemoryCacheService_ShouldCacheNullValues_AndEnforceAtomicTrySet()
    {
        using var memoryCache = new MemoryCache(new MemoryCacheOptions());
        var cacheService = new MemoryCacheService(memoryCache, Options.Create(new RedisOptions()));

        var nullFactoryCalls = 0;
        var first = await cacheService.GetOrSetAsync<string?>("null-key", _ =>
        {
            Interlocked.Increment(ref nullFactoryCalls);
            return Task.FromResult<string?>(null);
        });
        var second = await cacheService.GetOrSetAsync<string?>("null-key", _ =>
        {
            Interlocked.Increment(ref nullFactoryCalls);
            return Task.FromResult<string?>("unexpected");
        });

        first.Should().BeNull();
        second.Should().BeNull();
        nullFactoryCalls.Should().Be(1);

        var attempts = await Task.WhenAll(
            Enumerable.Range(0, 16)
                .Select(_ => cacheService.TrySetAsync("idempotent-key", "1", TimeSpan.FromSeconds(10))));

        attempts.Count(x => x).Should().Be(1);
    }

    [Fact]
    public async Task PermissionAuthorizationHandler_ShouldFailClosedWithoutChecker_AndRespectWildcard()
    {
        var currentUser = new StubCurrentUser();
        var requirement = new PermissionRequirement(["platform:config:view"]);
        var principal = new ClaimsPrincipal(new ClaimsIdentity(
            [
                new Claim(ClaimTypes.Role, "super_admin"),
                new Claim("permission", "platform:config:view"),
            ],
            "Bearer"));

        // Without IPermissionChecker, static claims must NOT authorize access.
        var failClosedHandler = new PermissionAuthorizationHandler(currentUser, permissionChecker: null);
        var failClosedContext = new AuthorizationHandlerContext([requirement], principal, resource: null);
        await failClosedHandler.HandleAsync(failClosedContext);
        failClosedContext.HasSucceeded.Should().BeFalse();

        // With IPermissionChecker returning wildcard, access succeeds.
        var wildcardHandler = new PermissionAuthorizationHandler(
            currentUser,
            new StubPermissionChecker(new HashSet<string>([PermissionMetadata.SuperAdminWildcard])));
        var wildcardContext = new AuthorizationHandlerContext([requirement], principal, resource: null);
        await wildcardHandler.HandleAsync(wildcardContext);
        wildcardContext.HasSucceeded.Should().BeTrue();

        var emptyAttrAct = () => new RequirePermissionAttribute();
        emptyAttrAct.Should().Throw<ArgumentException>();
    }

    private sealed class StubPermissionChecker(IReadOnlySet<string> permissions) : IPermissionChecker
    {
        public Task<IReadOnlySet<string>> GetUserPermissionsAsync(long userId, CancellationToken cancellationToken = default)
            => Task.FromResult(permissions);
    }

    [Fact]
    public async Task LocalFileStorageService_ShouldSaveReadDelete_AndBlockPathTraversal()
    {
        var tempDir = Path.Combine(Path.GetTempPath(), $"chakra-storage-test-{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempDir);

        try
        {
            var storage = new LocalFileStorageService(
                new StubHostEnvironment(tempDir),
                Options.Create(new StorageOptions { LocalBasePath = "uploads", MaxFileSizeBytes = 1024 }),
                new FixedTimeProvider(new DateTimeOffset(2026, 12, 10, 2, 0, 0, TimeSpan.Zero)));

            await using var input = new MemoryStream(Encoding.UTF8.GetBytes("hello-chakra"));
            var key = await storage.SaveAsync(input, "Avatar.PNG", "image/png", "avatars");

            key.Should().StartWith("avatars/2026/12/10/");
            key.Should().EndWith(".png");

            await using (var readStream = await storage.OpenReadAsync(key))
            {
                readStream.Should().NotBeNull();
                using var reader = new StreamReader(readStream!);
                (await reader.ReadToEndAsync()).Should().Be("hello-chakra");
            }

            var traversal = async () => await storage.OpenReadAsync("../../etc/passwd");
            await traversal.Should().ThrowAsync<DomainException>()
                .Where(ex => ex.ErrorCode == "STORAGE.INVALID_KEY");

            await storage.DeleteAsync(key);
            (await storage.OpenReadAsync(key)).Should().BeNull();
        }
        finally
        {
            if (Directory.Exists(tempDir))
            {
                Directory.Delete(tempDir, recursive: true);
            }
        }
    }

    [Theory]
    [InlineData("https://example.com/hook", true)]
    [InlineData("http://localhost:5000/hook", false)]
    [InlineData("http://127.0.0.1/admin", false)]
    [InlineData("http://169.254.169.254/latest/meta-data", false)]
    [InlineData("http://10.0.0.8/internal", false)]
    [InlineData("http://service.internal/api", false)]
    [InlineData("http://[fc00::1]/secret", false)]
    public void TryValidatePublicHttpUrl_ShouldBlockSsrfTargets(string url, bool expectedValid)
    {
        var isValid = UrlSafety.TryValidatePublicHttpUrl(url, out _);

        isValid.Should().Be(expectedValid);
    }

    [Theory]
    [InlineData("fc00::1", true)]
    [InlineData("::ffff:172.16.0.1", true)]
    [InlineData("100.64.0.1", true)]
    [InlineData("8.8.8.8", false)]
    public void IsPrivateOrReservedIpAddress_ShouldDetectInternalRanges(string ip, bool expectedPrivate)
    {
        var address = IPAddress.Parse(ip);

        UrlSafety.IsPrivateOrReservedIpAddress(address).Should().Be(expectedPrivate);
    }

    [Fact]
    public async Task AuditLogBehavior_ShouldRespectSkipAuditLogAttribute()
    {
        var queue = new RecordingAuditLogQueue();
        var timeProvider = new FixedTimeProvider(new DateTimeOffset(2026, 12, 10, 2, 0, 0, TimeSpan.Zero));
        var currentUser = new StubCurrentUser();

        var regularBehavior = new AuditLogBehavior<RegularCommand, Result>(
            currentUser,
            timeProvider,
            queue,
            new StubRequestContext());
        await regularBehavior.Handle(new RegularCommand(), _ => Task.FromResult(Result.Success()), CancellationToken.None);

        var skipBehavior = new AuditLogBehavior<HighFrequencyCommand, Result>(currentUser, timeProvider, queue);
        await skipBehavior.Handle(new HighFrequencyCommand(), _ => Task.FromResult(Result.Success()), CancellationToken.None);

        queue.Entries.Should().ContainSingle();
        queue.Entries[0].ActionName.Should().Be(nameof(RegularCommand));
        queue.Entries[0].Username.Should().Be("alice");
        queue.Entries[0].TraceId.Should().Be("trace-req-9");
        queue.Entries[0].Resource.Should().Be("/api/admin/platform/configs/site.name");
        queue.Entries[0].IpAddress.Should().Be("10.0.0.5");
    }
}
