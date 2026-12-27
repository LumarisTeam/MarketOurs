using Microsoft.EntityFrameworkCore;

namespace MarketOurs.Data.Schools;

/// <summary>平台级只读核对：账号是否在当前学校之外留有成员记录。只返回是否存在，不返回学校或成员信息。</summary>
public static class AccountMembershipQueries
{
    public static Task<bool> ExistsElsewhereAsync(MarketContext context, string accountId,
        CancellationToken cancellationToken = default)
    {
        var schoolId = context.RequiredSchoolId;
        return context.SchoolMembers.IgnoreQueryFilters()
            .AnyAsync(m => m.AccountId == accountId && m.SchoolId != schoolId, cancellationToken);
    }
}
