using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Chakra.BuildingBlocks.Core.Abstractions;
using Chakra.BuildingBlocks.Data.Dapper;
using Dapper;
using FluentAssertions;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace Chakra.Tests.Integration;

/// <summary>
/// End-to-end PostgreSQL integration tests verifying migrations, RBAC, token revocation,
/// unique constraints, outbox dispatching, distributed locks, and audit persistence.
/// </summary>
[Trait("Category", "Integration")]
public sealed class EndToEndPostgresTests(PostgresApiWebApplicationFactory factory)
    : IClassFixture<PostgresApiWebApplicationFactory>
{
    [Fact]
    public async Task AuthMenuAuthorizationDisableAndAudit_EndToEndFlow_ShouldWorkAgainstPostgres()
    {
        using var client = factory.CreateClient();

        // 1. Unauthenticated request to protected endpoint must return 401 (FallbackPolicy).
        var unauthResponse = await client.GetAsync("/api/admin/identity/users");
        unauthResponse.StatusCode.Should().Be(HttpStatusCode.Unauthorized);

        // 2. Super-admin login with explicitly configured Production seed password.
        var loginResp = await client.PostAsJsonAsync(
            "/api/auth/login",
            new { username = "admin", password = "IntTest#Admin2026!" });
        loginResp.StatusCode.Should().Be(HttpStatusCode.OK);

        using var loginDoc = JsonDocument.Parse(await loginResp.Content.ReadAsStringAsync());
        var adminAccessToken = loginDoc.RootElement.GetProperty("data").GetProperty("accessToken").GetString()!;
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", adminAccessToken);

        // 3. Query /api/auth/me to verify aggregated menus & permissions.
        var meResp = await client.GetAsync("/api/auth/me");
        meResp.StatusCode.Should().Be(HttpStatusCode.OK);

        // 4. Create role + user, assign permission, verify user login & authorization.
        var createRoleResp = await client.PostAsJsonAsync(
            "/api/admin/identity/roles",
            new { code = "auditor", name = "Auditor" });
        createRoleResp.StatusCode.Should().Be(HttpStatusCode.OK);
        using var roleDoc = JsonDocument.Parse(await createRoleResp.Content.ReadAsStringAsync());
        var roleId = roleDoc.RootElement.GetProperty("data").GetProperty("id").GetInt64();

        var assignPermsResp = await client.PutAsJsonAsync(
            $"/api/admin/identity/roles/{roleId}/permissions",
            new { permissionCodes = new[] { "logging:audit:view" } });
        assignPermsResp.StatusCode.Should().Be(HttpStatusCode.OK);

        var createUserResp = await client.PostAsJsonAsync(
            "/api/admin/identity/users",
            new
            {
                username = "auditor1",
                password = "Auditor#2026!",
                nickname = "Auditor One",
                isSuperAdmin = false,
                roleIds = new[] { roleId },
            });
        createUserResp.StatusCode.Should().Be(HttpStatusCode.OK);
        using var userDoc = JsonDocument.Parse(await createUserResp.Content.ReadAsStringAsync());
        var auditorUserId = userDoc.RootElement.GetProperty("data").GetProperty("id").GetInt64();

        // Duplicate username must hit PostgreSQL partial unique index / handler conflict -> 409.
        var dupUserResp = await client.PostAsJsonAsync(
            "/api/admin/identity/users",
            new
            {
                username = "auditor1",
                password = "Auditor#2026!",
                nickname = "Duplicate",
            });
        dupUserResp.StatusCode.Should().Be(HttpStatusCode.Conflict);

        // 5. Auditor logs in and accesses permitted endpoint; forbidden endpoint returns 403.
        using var auditorClient = factory.CreateClient();
        var auditorLoginResp = await auditorClient.PostAsJsonAsync(
            "/api/auth/login",
            new { username = "auditor1", password = "Auditor#2026!" });
        auditorLoginResp.StatusCode.Should().Be(HttpStatusCode.OK);
        using var auditorLoginDoc = JsonDocument.Parse(await auditorLoginResp.Content.ReadAsStringAsync());
        var auditorToken = auditorLoginDoc.RootElement.GetProperty("data").GetProperty("accessToken").GetString()!;
        var auditorRefresh = auditorLoginDoc.RootElement.GetProperty("data").GetProperty("refreshToken").GetString()!;

        auditorClient.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", auditorToken);
        (await auditorClient.GetAsync("/api/admin/logging/audit-logs")).StatusCode.Should().Be(HttpStatusCode.OK);
        (await auditorClient.GetAsync("/api/admin/identity/users")).StatusCode.Should().Be(HttpStatusCode.Forbidden);

        // Concurrent refresh race with the same token: exactly 1 wins without revoking the winning session.
        var refreshTasks = new[]
        {
            auditorClient.PostAsJsonAsync("/api/auth/refresh", new { refreshToken = auditorRefresh }),
            auditorClient.PostAsJsonAsync("/api/auth/refresh", new { refreshToken = auditorRefresh }),
        };
        var refreshResponses = await Task.WhenAll(refreshTasks);
        refreshResponses.Count(r => r.StatusCode == HttpStatusCode.OK).Should().Be(1);
        refreshResponses.Count(r => r.StatusCode == HttpStatusCode.Unauthorized).Should().Be(1);

        var winningRefresh = refreshResponses.Single(r => r.StatusCode == HttpStatusCode.OK);
        using var winningDoc = JsonDocument.Parse(await winningRefresh.Content.ReadAsStringAsync());
        var winningAccessToken = winningDoc.RootElement.GetProperty("data").GetProperty("accessToken").GetString()!;
        auditorClient.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", winningAccessToken);
        (await auditorClient.GetAsync("/api/admin/logging/audit-logs")).StatusCode.Should().Be(HttpStatusCode.OK);

        // Dapper paged query with keyword filter returns the newly created auditor user.
        var usersPageResp = await client.GetAsync("/api/admin/identity/users?keyword=auditor1&pageIndex=1&pageSize=10");
        usersPageResp.StatusCode.Should().Be(HttpStatusCode.OK);
        using var usersPageDoc = JsonDocument.Parse(await usersPageResp.Content.ReadAsStringAsync());
        usersPageDoc.RootElement.GetProperty("data").GetProperty("total").GetInt64().Should().Be(1);

        // Omitting required PUT fields must return 400 Bad Request rather than silently mutating flags.
        var partialPutResp = await client.PutAsJsonAsync(
            $"/api/admin/identity/users/{auditorUserId}",
            new { nickname = "Partial" });
        partialPutResp.StatusCode.Should().Be(HttpStatusCode.BadRequest);

        // 6. Admin disables auditor via full PUT -> auditor's existing JWT must immediately return 401.
        var disableResp = await client.PutAsJsonAsync(
            $"/api/admin/identity/users/{auditorUserId}",
            new
            {
                nickname = "Auditor One",
                email = (string?)null,
                avatar = (string?)null,
                isActive = false,
                isSuperAdmin = false,
            });
        disableResp.StatusCode.Should().Be(HttpStatusCode.OK);

        var afterDisableResp = await auditorClient.GetAsync("/api/admin/logging/audit-logs");
        afterDisableResp.StatusCode.Should().Be(HttpStatusCode.Unauthorized);

        // 7. Verify Outbox processed UserCreated/UserDisabled events and PgDistributedLock works.
        using var scope = factory.Services.CreateScope();
        var distributedLock = scope.ServiceProvider.GetRequiredService<IDistributedLock>();
        await using (var lockHandle = await distributedLock.TryAcquireAsync("integration:test:lock"))
        {
            lockHandle.Should().NotBeNull();
        }

        var connectionFactory = scope.ServiceProvider.GetRequiredService<IDbConnectionFactory>();
        await using var conn = (System.Data.Common.DbConnection)connectionFactory.CreateConnection();
        var deadline = DateTimeOffset.UtcNow.AddSeconds(15);
        int pendingCount;
        do
        {
            pendingCount = await conn.ExecuteScalarAsync<int>(
                "SELECT COUNT(1) FROM system.outbox_messages WHERE status IN ('Pending', 'Processing');");
            if (pendingCount == 0)
            {
                break;
            }

            await Task.Delay(250);
        }
        while (DateTimeOffset.UtcNow < deadline);

        pendingCount.Should().Be(0);
        var processedCount = await conn.ExecuteScalarAsync<int>(
            "SELECT COUNT(1) FROM system.outbox_messages WHERE status = 'Processed';");
        processedCount.Should().BeGreaterThanOrEqualTo(2);

        // 8. Verify AuditLogWriterHostedService persisted command audit logs in logging.audit_logs.
        var auditDeadline = DateTimeOffset.UtcNow.AddSeconds(10);
        int auditCount;
        do
        {
            auditCount = await conn.ExecuteScalarAsync<int>("SELECT COUNT(1) FROM logging.audit_logs;");
            if (auditCount > 0)
            {
                break;
            }

            await Task.Delay(250);
        }
        while (DateTimeOffset.UtcNow < auditDeadline);

        auditCount.Should().BeGreaterThan(0);
    }
}
