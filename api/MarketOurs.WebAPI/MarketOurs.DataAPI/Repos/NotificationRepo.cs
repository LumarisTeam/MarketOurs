using MarketOurs.Data;
using MarketOurs.Data.DataModels;
using Microsoft.EntityFrameworkCore;

namespace MarketOurs.DataAPI.Repos;

public interface INotificationRepo
{
    Task<List<NotificationModel>> GetUserNotificationsAsync(string userId, int pageIndex, int pageSize);
    Task<int> GetUserUnreadCountAsync(string userId);
    Task<int> CountAsync(string userId);
    Task<NotificationModel?> GetByIdAsync(string id);
    Task CreateAsync(NotificationModel notification);
    Task UpdateAsync(NotificationModel notification);

    /// <summary>将属于指定用户的通知标记为已读；不存在或不属于该用户时返回 false</summary>
    Task<bool> MarkAsReadAsync(string id, string userId);
    Task MarkAllAsReadAsync(string userId);
    Task DeleteAsync(string id);
}

public class NotificationRepo(IDbContextFactory<MarketContext> factory) : INotificationRepo
{
    public async Task<List<NotificationModel>> GetUserNotificationsAsync(string userId, int pageIndex, int pageSize)
    {
        await using var context = await factory.CreateDbContextAsync();
        return await context.Notifications
            .Where(x => x.UserId == userId)
            .OrderByDescending(x => x.CreatedAt).ThenBy(x => x.Id)
            .Skip((pageIndex - 1) * pageSize)
            .Take(pageSize)
            .ToListAsync();
    }

    public async Task<int> GetUserUnreadCountAsync(string userId)
    {
        await using var context = await factory.CreateDbContextAsync();
        return await context.Notifications.CountAsync(x => x.UserId == userId && !x.IsRead);
    }

    public async Task<int> CountAsync(string userId)
    {
        await using var context = await factory.CreateDbContextAsync();
        return await context.Notifications.CountAsync(x => x.UserId == userId);
    }

    public async Task<NotificationModel?> GetByIdAsync(string id)
    {
        await using var context = await factory.CreateDbContextAsync();
        return await context.Notifications.AsNoTracking().FirstOrDefaultAsync(x => x.Id == id);
    }

    public async Task CreateAsync(NotificationModel notification)
    {
        await using var context = await factory.CreateDbContextAsync();
        context.Notifications.Add(notification);
        await context.SaveChangesAsync();
    }

    public async Task UpdateAsync(NotificationModel notification)
    {
        await using var context = await factory.CreateDbContextAsync();
        var entity = await context.Notifications.FirstOrDefaultAsync(x => x.Id == notification.Id);
        if (entity == null) return;

        entity.Update(notification);
        await context.SaveChangesAsync();
    }

    public async Task<bool> MarkAsReadAsync(string id, string userId)
    {
        await using var context = await factory.CreateDbContextAsync();
        await using var write = await context.BeginGuardedWriteAsync();
        var updated = await context.Notifications
            .Where(x => x.Id == id && x.UserId == userId)
            .ExecuteUpdateAsync(s => s.SetProperty(b => b.IsRead, true)) > 0;
        await write!.CommitAsync();
        return updated;
    }

    public async Task MarkAllAsReadAsync(string userId)
    {
        await using var context = await factory.CreateDbContextAsync();
        await using var write = await context.BeginGuardedWriteAsync();
        await context.Notifications
            .Where(x => x.UserId == userId && !x.IsRead)
            .ExecuteUpdateAsync(s => s.SetProperty(b => b.IsRead, true));
        await write!.CommitAsync();
    }

    public async Task DeleteAsync(string id)
    {
        await using var context = await factory.CreateDbContextAsync();
        await using var write = await context.BeginGuardedWriteAsync();
        await context.Notifications
            .Where(x => x.Id == id)
            .ExecuteDeleteAsync();
        await write!.CommitAsync();
    }
}
