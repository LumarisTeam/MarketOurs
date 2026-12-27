using MarketOurs.Data;
using MarketOurs.Data.DataModels;
using MarketOurs.Data.Schools;
using Microsoft.EntityFrameworkCore;

namespace MarketOurs.DataAPI.Repos;

/// <summary>
/// 账号与当前学校成员之间的唯一换算处。SchoolMembers 已受学校过滤器约束，
/// 因此其他学校的账号在当前学校中等同于不存在。
/// </summary>
internal static class CurrentMember
{
    /// <summary>在当前学校有成员记录的账号</summary>
    public static IQueryable<UserModel> Accounts(MarketContext context) =>
        context.Users.Where(u => context.SchoolMembers.Any(m => m.AccountId == u.Id));

    /// <summary>按校内成员 ID 定位账号。旧 DTO 的 userId 表示校内作者，不等同于平台账号 ID。</summary>
    public static IQueryable<UserModel> Accounts(MarketContext context, string memberId) =>
        context.Users.Where(u => context.SchoolMembers.Any(m => m.Id == memberId && m.AccountId == u.Id));

    public static Task<SchoolMemberModel?> FindByAccountAsync(MarketContext context, string accountId) =>
        context.SchoolMembers.FirstOrDefaultAsync(m => m.AccountId == accountId);

    public static async Task RequireAccountAsync(MarketContext context, string accountId)
    {
        if (!await context.SchoolMembers.AnyAsync(m => m.AccountId == accountId))
            throw new SchoolIsolationException("账号不属于当前学校，拒绝修改");
    }

    /// <summary>
    /// 旧版删除账号会级联清除其校内数据。仅当账号只属于当前学校时允许，
    /// 并先解除举报与附件的成员外键，使举报原始记录和文件登记得以保留。
    /// </summary>
    public static async Task PrepareAccountDeletionAsync(MarketContext context, string accountId)
    {
        if (await AccountMembershipQueries.ExistsElsewhereAsync(context, accountId))
            throw new SchoolIsolationException("账号在其他学校留有成员记录，不能由当前学校删除");

        await context.Reports.Where(r => context.SchoolMembers.Any(m => m.AccountId == accountId && m.Id == r.ReporterMemberId))
            .ExecuteUpdateAsync(s => s.SetProperty(r => r.ReporterMemberId, (string?)null));
        await context.Reports.Where(r => context.SchoolMembers.Any(m => m.AccountId == accountId && m.Id == r.ReviewerMemberId))
            .ExecuteUpdateAsync(s => s.SetProperty(r => r.ReviewerMemberId, (string?)null));
        await context.Attachments.Where(a => context.SchoolMembers.Any(m => m.AccountId == accountId && m.Id == a.MemberId))
            .ExecuteUpdateAsync(s => s.SetProperty(a => a.MemberId, (string?)null));
    }
}
