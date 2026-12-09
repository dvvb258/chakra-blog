using System.Text.Json;
using Dapper;
using Npgsql;
using Platform.Application.Common;
using Platform.Domain.Entities;
using SharedKernel.Application.CQRS;

namespace Platform.Application.Settings.Queries;

/// <summary>
/// 获取系统设置覆盖项查询处理器
/// </summary>
public sealed class GetSystemSettingsQueryHandler : IQueryHandler<GetSystemSettingsQuery, JsonElement>
{
    private readonly IPlatformDbConnectionFactory _connectionFactory;

    /// <summary>
    /// 初始化查询处理器
    /// </summary>
    /// <param name="connectionFactory">数据库连接工厂</param>
    public GetSystemSettingsQueryHandler(IPlatformDbConnectionFactory connectionFactory)
    {
        _connectionFactory = connectionFactory;
    }

    /// <inheritdoc />
    public async Task<JsonElement> Handle(GetSystemSettingsQuery request, CancellationToken cancellationToken)
    {
        using var connection = _connectionFactory.CreateConnection();

        const string sql = """
            SELECT config::text AS ConfigJson
            FROM system_settings
            WHERE id = @Id AND is_del = false
            LIMIT 1
            """;

        try
        {
            var json = await connection.QueryFirstOrDefaultAsync<string>(
                new CommandDefinition(sql, new { Id = SystemSetting.SingletonId }, cancellationToken: cancellationToken));

            return ParseConfig(json);
        }
        catch (PostgresException ex) when (ex.SqlState == PostgresErrorCodes.UndefinedTable)
        {
            return EmptyObject();
        }
    }

    private static JsonElement ParseConfig(string? json)
    {
        if (string.IsNullOrWhiteSpace(json))
        {
            return EmptyObject();
        }

        try
        {
            using var document = JsonDocument.Parse(json);
            return document.RootElement.ValueKind == JsonValueKind.Object
                ? document.RootElement.Clone()
                : EmptyObject();
        }
        catch (JsonException)
        {
            return EmptyObject();
        }
    }

    private static JsonElement EmptyObject()
    {
        using var document = JsonDocument.Parse("{}");
        return document.RootElement.Clone();
    }
}
