using Identity.Application.Common;
using Identity.Domain.Events;
using Identity.Infrastructure.Data;
using MediatR;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Identity.Application.Users.Events;

/// <summary>
/// 用户安全属性变化后撤销其全部活动刷新令牌并立即失效访问校验缓存
/// </summary>
public sealed class UserSessionInvalidatedDomainEventHandler(
    IdentityDbContext dbContext,
    ILogger<UserSessionInvalidatedDomainEventHandler> logger,
    IMemoryCache? cache = null,
    IOptions<JwtSettings>? jwtOptions = null)
    : INotificationHandler<UserSessionInvalidatedDomainEvent>
{
    /// <inheritdoc />
    public async Task Handle(UserSessionInvalidatedDomainEvent notification, CancellationToken cancellationToken)
    {
        var now = DateTime.UtcNow;
        var affectedRows = await RefreshTokenRevocationHelper.RevokeAllActiveTokensAsync(
            dbContext,
            notification.UserId,
            now,
            cancellationToken);

        if (cache is not null)
        {
            var accessMinutes = jwtOptions?.Value.AccessTokenExpirationMinutes > 0
                ? jwtOptions.Value.AccessTokenExpirationMinutes
                : 120;
            UserAccessCacheKeys.InvalidateUserSession(
                cache,
                notification.UserId,
                TimeSpan.FromMinutes(accessMinutes + 5));
        }

        logger.LogInformation(
            "用户 {UserId} 因 {Reason} 失效 {SessionCount} 个刷新令牌会话",
            notification.UserId,
            notification.Reason,
            affectedRows);
    }
}
