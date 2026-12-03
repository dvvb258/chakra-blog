using Content.Domain.Entities;
using Content.Domain.Enums;
using Content.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using Npgsql;
using SharedKernel.Application.CQRS;
using SharedKernel.Application.Exceptions;

namespace Content.Application.Stats.Commands;

/// <summary>
/// 文章点赞数 +1 命令处理器
/// </summary>
public sealed class IncrementArticleLikeCommandHandler : ICommandHandler<IncrementArticleLikeCommand>
{
    private readonly BlogDbContext _dbContext;
    private readonly IMemoryCache? _cache;

    /// <summary>
    /// Initializes a new instance of the <see cref="IncrementArticleLikeCommandHandler"/> class.
    /// </summary>
    /// <param name="dbContext">数据库上下文</param>
    /// <param name="cache">可选内存缓存（用于限制单 IP 伪造大量访客标识）</param>
    public IncrementArticleLikeCommandHandler(BlogDbContext dbContext, IMemoryCache? cache = null)
    {
        _dbContext = dbContext;
        _cache = cache;
    }

    /// <inheritdoc />
    public async Task Handle(IncrementArticleLikeCommand request, CancellationToken cancellationToken)
    {
        var visitorKey = VisitorIdentity.Resolve(request.VisitorId, request.ClientIp);

        // 1. 持久化幂等：同一访客对同一文章只允许一条点赞关系
        if (await _dbContext.ArticleLikes.AnyAsync(
                like => like.ArticleId == request.ArticleId && like.VisitorId == visitorKey,
                cancellationToken))
        {
            return;
        }

        // 2. 更新点赞关系与文章计数（仅限已发布且未软删除的文章）
        if (_dbContext.Database.ProviderName == "Microsoft.EntityFrameworkCore.InMemory")
        {
            var article = await _dbContext.Articles.FirstOrDefaultAsync(
                a => a.Id == request.ArticleId && !a.IsDeleted && a.Status == ArticleStatus.Published,
                cancellationToken);
            if (article == null)
            {
                throw new NotFoundException("Article", request.ArticleId);
            }

            if (!VisitorIdentity.TryAcquirePerIpVisitorSlot(_cache, "like", request.ArticleId, request.ClientIp, visitorKey))
            {
                throw new BusinessException("当前网络点赞操作过于频繁，请稍后再试", 429);
            }

            article.IncrementLikes();
            _dbContext.ArticleLikes.Add(new ArticleLike(request.ArticleId, visitorKey));
            await _dbContext.SaveChangesAsync(cancellationToken);
            return;
        }

        var articleExists = await _dbContext.Articles
            .AnyAsync(a => a.Id == request.ArticleId && !a.IsDeleted && a.Status == ArticleStatus.Published, cancellationToken);
        if (!articleExists)
        {
            throw new NotFoundException("Article", request.ArticleId);
        }

        if (!VisitorIdentity.TryAcquirePerIpVisitorSlot(_cache, "like", request.ArticleId, request.ClientIp, visitorKey))
        {
            throw new BusinessException("当前网络点赞操作过于频繁，请稍后再试", 429);
        }

        await using var transaction = await _dbContext.Database.BeginTransactionAsync(cancellationToken);
        _dbContext.ArticleLikes.Add(new ArticleLike(request.ArticleId, visitorKey));

        try
        {
            await _dbContext.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException exception) when (IsDuplicateLike(exception))
        {
            return;
        }

        var rowsAffected = await _dbContext.Articles
            .Where(a => a.Id == request.ArticleId && !a.IsDeleted && a.Status == ArticleStatus.Published)
            .ExecuteUpdateAsync(
                setters => setters.SetProperty(a => a.Likes, a => a.Likes + 1),
                cancellationToken);

        if (rowsAffected == 0)
        {
            throw new NotFoundException("Article", request.ArticleId);
        }

        await transaction.CommitAsync(cancellationToken);
    }

    private static bool IsDuplicateLike(DbUpdateException exception)
    {
        return exception.InnerException is PostgresException
        {
            SqlState: PostgresErrorCodes.UniqueViolation,
        };
    }
}
