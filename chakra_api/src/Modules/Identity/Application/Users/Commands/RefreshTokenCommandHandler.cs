using Identity.Application.Common;
using Identity.Application.Common.Interfaces;
using Identity.Application.Users.DTOs;
using Identity.Domain.Entities;
using Identity.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Options;
using SharedKernel.Application.CQRS;
using SharedKernel.Application.Exceptions;

namespace Identity.Application.Users.Commands;

/// <summary>
/// 刷新令牌命令处理器（支持令牌轮换与重放族级联吊销）
/// </summary>
public sealed class RefreshTokenCommandHandler : ICommandHandler<RefreshTokenCommand, AuthTokenDto>
{
    private readonly IdentityDbContext _dbContext;
    private readonly IIdentityReadStore _readStore;
    private readonly IJwtTokenService _jwtTokenService;
    private readonly IMemoryCache? _cache;
    private readonly IOptions<JwtSettings>? _jwtOptions;

    /// <summary>
    /// Initializes a new instance of the <see cref="RefreshTokenCommandHandler"/> class.
    /// </summary>
    /// <param name="dbContext">身份认证数据库上下文</param>
    /// <param name="readStore">Identity 读模型存储</param>
    /// <param name="jwtTokenService">JWT 服务</param>
    /// <param name="cache">可选内存缓存（用于触发重放时立即失效 AccessToken）</param>
    /// <param name="jwtOptions">可选 JWT 配置</param>
    public RefreshTokenCommandHandler(
        IdentityDbContext dbContext,
        IIdentityReadStore readStore,
        IJwtTokenService jwtTokenService,
        IMemoryCache? cache = null,
        IOptions<JwtSettings>? jwtOptions = null)
    {
        _dbContext = dbContext;
        _readStore = readStore;
        _jwtTokenService = jwtTokenService;
        _cache = cache;
        _jwtOptions = jwtOptions;
    }

    /// <inheritdoc />
    public async Task<AuthTokenDto> Handle(RefreshTokenCommand request, CancellationToken cancellationToken)
    {
        var rawToken = request.RefreshToken.Trim();
        var tokenHash = _jwtTokenService.HashRefreshToken(rawToken);
        var now = DateTime.UtcNow;

        // 1. 先按哈希查询令牌元数据，区分“不存在/已过期”与“已吊销令牌重放”
        var existingToken = await _dbContext.RefreshTokens
            .AsNoTracking()
            .Where(t => t.TokenHash == tokenHash)
            .Select(t => new { t.Id, t.UserId, t.IsRevoked, t.ExpiresAt })
            .FirstOrDefaultAsync(cancellationToken);

        if (existingToken is null)
        {
            throw new BusinessException("刷新令牌无效或已过期，请重新登录", 401);
        }

        if (existingToken.IsRevoked)
        {
            await RevokeUserSessionFamilyAsync(existingToken.UserId, now, cancellationToken);
            throw new BusinessException("检测到刷新令牌重复使用，关联会话已全部吊销，请重新登录", 401);
        }

        if (existingToken.ExpiresAt <= now)
        {
            throw new BusinessException("刷新令牌无效或已过期，请重新登录", 401);
        }

        // 2. 验证关联用户
        var user = await _dbContext.Users
            .FirstOrDefaultAsync(u => u.Id == existingToken.UserId, cancellationToken);

        if (user is null || !user.IsActive)
        {
            throw new BusinessException("账号不存在或已被停用", 403);
        }

        // 3. 执行令牌轮换：条件更新保证同一旧令牌并发请求中只有一个成功
        var newRefreshTokenStr = _jwtTokenService.GenerateRefreshTokenString();
        var newRefreshTokenHash = _jwtTokenService.HashRefreshToken(newRefreshTokenStr);

        await using var transaction = await _dbContext.Database.BeginTransactionAsync(cancellationToken);

        var isInMemory = _dbContext.Database.ProviderName == "Microsoft.EntityFrameworkCore.InMemory";
        if (isInMemory)
        {
            var tokenEntity = await _dbContext.RefreshTokens
                .FirstOrDefaultAsync(t => t.Id == existingToken.Id && !t.IsRevoked && t.ExpiresAt > now, cancellationToken);
            if (tokenEntity is null)
            {
                await transaction.RollbackAsync(cancellationToken);
                await RevokeUserSessionFamilyAsync(existingToken.UserId, now, cancellationToken);
                throw new BusinessException("刷新令牌已被使用，关联会话已吊销，请重新登录", 401);
            }

            tokenEntity.Revoke(newRefreshTokenHash);
        }
        else
        {
            var affectedRows = await _dbContext.RefreshTokens
                .Where(t => t.Id == existingToken.Id && !t.IsRevoked && t.ExpiresAt > now)
                .ExecuteUpdateAsync(
                    setters => setters
                        .SetProperty(t => t.IsRevoked, true)
                        .SetProperty(t => t.RevokedAt, now)
                        .SetProperty(t => t.ReplacedByTokenHash, newRefreshTokenHash)
                        .SetProperty(t => t.UpdatedAt, now),
                    cancellationToken);

            if (affectedRows != 1)
            {
                await transaction.RollbackAsync(cancellationToken);
                await RevokeUserSessionFamilyAsync(existingToken.UserId, now, cancellationToken);
                throw new BusinessException("刷新令牌已被使用，关联会话已吊销，请重新登录", 401);
            }
        }

        var newRefreshToken = new RefreshToken(
            user.Id,
            newRefreshTokenHash,
            _jwtTokenService.GetRefreshTokenExpiration(),
            request.IpAddress);

        _dbContext.RefreshTokens.Add(newRefreshToken);
        await _dbContext.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);

        // 4. 生成新 AccessToken
        var newAccessToken = _jwtTokenService.GenerateAccessToken(user);

        var (menus, permissions) = await _readStore.GetUserMenusAndPermissionsAsync(user.Role, cancellationToken);

        return new AuthTokenDto
        {
            AccessToken = newAccessToken,
            RefreshToken = newRefreshTokenStr,
            TokenType = "Bearer",
            ExpiresIn = _jwtTokenService.GetAccessTokenExpirationSeconds(),
            User = CurrentUserDto.FromUser(user, menus, permissions)
        };
    }

    private async Task RevokeUserSessionFamilyAsync(long userId, DateTime now, CancellationToken cancellationToken)
    {
        await RefreshTokenRevocationHelper.RevokeAllActiveTokensAsync(_dbContext, userId, now, cancellationToken);

        if (_cache is not null)
        {
            var accessMinutes = _jwtOptions?.Value.AccessTokenExpirationMinutes > 0
                ? _jwtOptions.Value.AccessTokenExpirationMinutes
                : 120;
            UserAccessCacheKeys.InvalidateUserSession(_cache, userId, TimeSpan.FromMinutes(accessMinutes + 5));
        }
    }
}
