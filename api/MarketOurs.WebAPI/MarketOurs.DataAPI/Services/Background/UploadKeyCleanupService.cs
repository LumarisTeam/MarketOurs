using MarketOurs.Data;
using MarketOurs.Data.Schools;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace MarketOurs.DataAPI.Services.Background;

/// <summary>
/// 定期删除超过有效期且从未发布的临时上传文件。
/// 只处理过期索引中到期的 URL（均由上传接口写入），删除前再次核对数据库引用。
/// </summary>
public class UploadKeyCleanupService(
    IServiceScopeFactory scopeFactory,
    ILogger<UploadKeyCleanupService> logger) : BackgroundService
{
    private static readonly TimeSpan CleanupInterval = TimeSpan.FromMinutes(5);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        logger.LogInformation("UploadKeyCleanupService started, interval: {Interval}min",
            CleanupInterval.TotalMinutes);

        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await Task.Delay(CleanupInterval, stoppingToken);
                await CleanupExpiredKeysAsync(stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception ex)
            {
                logger.LogError(ex, "Error during upload key cleanup cycle");
            }
        }

        logger.LogInformation("UploadKeyCleanupService stopped");
    }

    private async Task CleanupExpiredKeysAsync(CancellationToken ct)
    {
        // 文件在分校存储完成前为全局共享，引用核对覆盖所有学校；作用域仍显式绑定 xauat。
        using var scope = scopeFactory.CreateSchoolScope(XauatSchool.Id);
        var uploads = scope.ServiceProvider.GetRequiredService<UploadKeyService>();
        var storage = scope.ServiceProvider.GetRequiredService<IStorageService>();
        var contexts = scope.ServiceProvider.GetRequiredService<IDbContextFactory<MarketContext>>();

        // 取走的条目会被推迟到租约之后，因此循环必然结束。
        while (await uploads.TakeExpiredAsync() is { Count: > 0 } batch)
        {
            foreach (var url in batch)
            {
                ct.ThrowIfCancellationRequested();
                await CleanupFileAsync(uploads, storage, contexts, url, ct);
            }
        }
    }

    private async Task CleanupFileAsync(UploadKeyService uploads, IStorageService storage,
        IDbContextFactory<MarketContext> contexts, string url, CancellationToken ct)
    {
        try
        {
            if (await IsReferencedAsync(contexts, url, ct))
            {
                await uploads.KeepAsync(url);
                return;
            }
        }
        catch (Exception ex)
        {
            // 无法证明文件未被引用时绝不删除。
            logger.LogError(ex, "Failed to check references of an expired upload; it will be retried");
            await uploads.RetryLaterAsync(url);
            return;
        }

        try
        {
            if (await storage.DeleteFileAsync(url))
            {
                await uploads.MarkDeletedAsync(url);
                logger.LogInformation("Deleted expired unpublished upload {Url}", url);
            }
            else
            {
                logger.LogWarning("Expired upload was not deleted and will be retried: {Url}", url);
            }
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Failed to delete expired upload; it will be retried: {Url}", url);
        }
    }

    /// <summary>按对象文件名（上传时生成的 GUID）匹配，兼容客户端以其他域名或参数保存同一对象。</summary>
    private static async Task<bool> IsReferencedAsync(IDbContextFactory<MarketContext> contexts, string url,
        CancellationToken ct)
    {
        var name = url[(url.LastIndexOf('/') + 1)..];
        if (name.Length == 0) name = url;

        await using var context = await contexts.CreateDbContextAsync(ct);
        return await MediaReferenceQueries.IsReferencedByAnySchoolAsync(context, name, ct);
    }
}
