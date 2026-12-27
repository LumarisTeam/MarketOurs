using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using MarketOurs.Data.DataModels;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace MarketOurs.Data.Schools;

/// <summary>
/// 受控流程共用的加锁、摘要与审计工具。所有流程按“联系方式 → 学校（按 Id）→ 账号 → 成员 → 申请”的顺序加锁。
/// SQLite 的写事务以 BEGIN IMMEDIATE 开始，全库串行，不需要行锁。
/// </summary>
internal static class SchoolStoreSupport
{
    public static string Hash(string value) => Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(value)));
    public static string HashPayload(object payload) => Hash(JsonSerializer.Serialize(payload));

    public static SchoolOperationException Fail(SchoolFailure failure, string message) => new(failure, message);

    public static async Task LockKeyAsync(MarketContext context, string key, CancellationToken ct)
    {
        if (context.Database.IsNpgsql())
            await context.Database.ExecuteSqlRawAsync("SELECT pg_advisory_xact_lock(hashtextextended({0}, 5571))", [key], ct);
    }

    /// <summary>按规范化值查找联系方式的全部持有人。</summary>
    public static IQueryable<UserModel> Holders(MarketContext context, string normalized) => normalized.Contains('@')
        ? context.Users.Where(u => u.Email.ToLower() == normalized)
        : context.Users.Where(u => u.Phone == normalized);

    public static System.Linq.Expressions.Expression<Func<UserModel, bool>> VerifiedHolder(string normalized) =>
        normalized.Contains('@') ? u => u.IsEmailVerified : u => u.IsPhoneVerified;

    public static SchoolOperationException Unclaimed() => Fail(SchoolFailure.ContactUnclaimed,
        "该联系方式属于尚未验证的原有账号。请用原密码登录，或通过找回密码认领；对应多个账号时请联系平台处理");

    public static async Task<SchoolModel> LockSchoolAsync(MarketContext context, string schoolId, bool exclusive,
        CancellationToken ct)
    {
        const string byId = "SELECT * FROM \"schools\" WHERE \"Id\" = {0}";
        var locked = exclusive ? byId + " FOR UPDATE" : byId + " FOR SHARE";
        var query = context.Database.IsNpgsql()
            ? context.Schools.FromSqlRaw(locked, schoolId)
            : context.Schools.Where(s => s.Id == schoolId);
        return (await query.ToListAsync(ct)).SingleOrDefault()
               ?? throw Fail(SchoolFailure.SchoolNotFound, "学校不存在");
    }

    public static async Task<UserModel?> LockAccountAsync(MarketContext context, string accountId, CancellationToken ct)
    {
        var query = context.Database.IsNpgsql()
            ? context.Users.FromSqlRaw("SELECT * FROM \"users\" WHERE \"id\" = {0} FOR UPDATE", accountId)
            : context.Users.Where(u => u.Id == accountId);
        return (await query.ToListAsync(ct)).SingleOrDefault();
    }

    public static async Task<TransferRequestModel> LockTransferAsync(MarketContext context, string id, CancellationToken ct)
    {
        var query = context.Database.IsNpgsql()
            ? context.TransferRequests.FromSqlRaw("SELECT * FROM \"transfer_requests\" WHERE \"Id\" = {0} FOR UPDATE", id)
            : context.TransferRequests.Where(t => t.Id == id);
        return (await query.ToListAsync(ct)).SingleOrDefault() ?? throw Fail(SchoolFailure.NotFound, "申请不存在");
    }

    /// <summary>账号当前的有效校籍（Active 或 Suspended），跨校查询仅限流程内部使用。</summary>
    public static Task<SchoolMemberModel?> CurrentMembershipAsync(MarketContext context, string accountId, CancellationToken ct) =>
        context.SchoolMembers.IgnoreQueryFilters().AsNoTracking()
            .SingleOrDefaultAsync(m => m.AccountId == accountId && m.Status != SchoolMemberStatus.Left, ct);

    /// <summary>有效校管理员：成员为 Active、角色为 SchoolAdmin 且平台账号未停用。</summary>
    public static Task<int> CountAdminsAsync(MarketContext context, string schoolId, string? exceptMemberId, CancellationToken ct) =>
        context.SchoolMembers.IgnoreQueryFilters().CountAsync(m =>
            m.SchoolId == schoolId && m.Id != exceptMemberId && m.Role == SchoolMemberRole.SchoolAdmin &&
            m.Status == SchoolMemberStatus.Active && m.Account!.IsActive, ct);

    /// <summary>调用前须已独占锁定学校，使并发撤销管理员串行裁决。</summary>
    public static async Task RequireAnotherAdminAsync(MarketContext context, SchoolMemberModel member, CancellationToken ct)
    {
        if (member is { Role: SchoolMemberRole.SchoolAdmin, Status: SchoolMemberStatus.Active } &&
            await CountAdminsAsync(context, member.SchoolId, member.Id, ct) == 0)
            throw Fail(SchoolFailure.LastAdmin, "最后一位有效校管理员须先完成移交");
    }

    public static async Task RequirePlatformAsync(MarketContext context, string accountId, CancellationToken ct)
    {
        if (!await context.PlatformRoles.AnyAsync(r => r.AccountId == accountId && r.RevokedAt == null &&
                                                       r.Role == PlatformRole.PlatformAdmin, ct) ||
            !await context.Users.AnyAsync(u => u.Id == accountId && u.IsActive, ct))
            throw Fail(SchoolFailure.Forbidden, "没有平台管理权限");
    }

    public static void Audit(MarketContext context, string operationId, string action, string? schoolId, string? actorAccountId,
        string? actorMemberId, string targetType, string targetId, string? before, string? after, string? reason,
        string? requestId) => context.AuditEvents.Add(new AuditEventModel
    {
        OperationId = operationId,
        SchoolId = schoolId,
        ActorAccountId = actorAccountId,
        ActorMemberId = actorMemberId,
        Action = action,
        TargetType = targetType,
        TargetId = targetId,
        BeforeState = Trim(before, 256),
        AfterState = Trim(after, 256),
        Reason = Trim(reason, 512),
        RequestId = Trim(requestId, 128),
        Result = AuditResult.Succeeded
    });

    public static string? Trim(string? value, int length) => value?.Length > length ? value[..length] : value;

    /// <summary>唯一约束冲突：并发竞争由数据库裁决后的失败方。</summary>
    public static bool IsUniqueViolation(DbUpdateException ex) => ex.InnerException switch
    {
        PostgresException postgres => postgres.SqlState == PostgresErrorCodes.UniqueViolation,
        Microsoft.Data.Sqlite.SqliteException sqlite => sqlite.SqliteExtendedErrorCode is 2067 or 1555,
        _ => false
    };
}

/// <summary>联系方式与邀请码的规范化和摘要。邀请明文、收件人原文都不落库。</summary>
public static class SchoolDigests
{
    public static string NormalizeContact(string contact) =>
        contact.Contains('@') ? contact.Trim().ToLowerInvariant() : contact.Trim();

    /// <summary>邮箱域名：最后一个 @ 之后的完整部分，调用方须做精确比较。</summary>
    public static string Domain(string email)
    {
        var normalized = NormalizeContact(email);
        return normalized[(normalized.LastIndexOf('@') + 1)..];
    }

    public static string Recipient(string contact) => SchoolStoreSupport.Hash("recipient:" + NormalizeContact(contact));
    public static string InviteCode(string code) => SchoolStoreSupport.Hash("invite:" + code.Trim());
}
