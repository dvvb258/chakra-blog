using Chakra.ApiHost;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Configuration;
using Testcontainers.PostgreSql;
using Xunit;

namespace Chakra.Tests.Integration;

/// <summary>
/// Real PostgreSQL-backed <see cref="WebApplicationFactory{TEntryPoint}"/> powered by Testcontainers.
/// </summary>
public sealed class PostgresApiWebApplicationFactory : WebApplicationFactory<Program>, IAsyncLifetime
{
    private readonly PostgreSqlContainer _postgres = new PostgreSqlBuilder("postgres:17-alpine")
        .WithDatabase("chakracore_test")
        .WithUsername("postgres")
        .WithPassword("postgres")
        .Build();

    /// <summary>Gets the connection string of the disposable PostgreSQL test container.</summary>
    public string ConnectionString => _postgres.GetConnectionString();

    /// <inheritdoc />
    public async Task InitializeAsync()
    {
        await _postgres.StartAsync();
    }

    /// <inheritdoc />
    public new async Task DisposeAsync()
    {
        await base.DisposeAsync();
        await _postgres.DisposeAsync();
    }

    /// <inheritdoc />
    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Production");
        builder.ConfigureAppConfiguration((_, config) =>
        {
            config.AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["ConnectionStrings:DefaultConnection"] = ConnectionString,
                ["Database:AutoMigrate"] = "true",
                ["Redis:Enabled"] = "false",
                ["Deployment:MultiReplica"] = "false",
                ["JwtSettings:Issuer"] = "ChakraCore",
                ["JwtSettings:Audience"] = "ChakraCore.Clients",
                ["JwtSettings:Secret"] = "IntegrationTest-Super-Secret-Signing-Key-32-Chars",
                ["JwtSettings:AccessTokenMinutes"] = "15",
                ["JwtSettings:RefreshTokenDays"] = "7",
                ["Identity:SeedAdmin:Username"] = "admin",
                ["Identity:SeedAdmin:Password"] = "IntTest#Admin2026!",
            });
        });
    }
}
