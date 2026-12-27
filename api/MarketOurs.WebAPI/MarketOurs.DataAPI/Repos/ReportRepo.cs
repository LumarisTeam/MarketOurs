using MarketOurs.Data;
using MarketOurs.Data.DataModels;
using MarketOurs.DataAPI.Exceptions;
using MarketOurs.DataAPI.Services;
using Microsoft.EntityFrameworkCore;

namespace MarketOurs.DataAPI.Repos;

public interface IReportRepo
{
    Task CreateAsync(ReportModel report);
    Task<bool> ExistsAsync(string reporterUserId, ReportTargetType targetType, string targetId);
    Task<ReportModel?> GetByIdAsync(string id);
    Task<List<ReportModel>> GetAllAsync(ReportStatus? status, ReportTargetType? targetType, int pageIndex, int pageSize);
    Task<int> CountAsync(ReportStatus? status, ReportTargetType? targetType);
    Task UpdateAsync(ReportModel report);
}

public class ReportRepo(IDbContextFactory<MarketContext> factory) : IReportRepo
{
    public async Task CreateAsync(ReportModel report) { await using var db = await factory.CreateDbContextAsync(); report.ReporterMemberId ??= report.ReporterUserId; db.Reports.Add(report); try { await db.SaveChangesAsync(); } catch (DbUpdateException) when (db.Reports.Any(x => x.ReporterUserId == report.ReporterUserId && x.TargetType == report.TargetType && x.TargetId == report.TargetId)) { throw new BusinessException(ErrorCode.ReportAlreadySubmitted, "您已举报过该内容", 409, null); } }
    public async Task<bool> ExistsAsync(string reporterUserId, ReportTargetType targetType, string targetId) { await using var db = await factory.CreateDbContextAsync(); return await db.Reports.AnyAsync(x => x.ReporterUserId == reporterUserId && x.TargetType == targetType && x.TargetId == targetId); }
    public async Task<ReportModel?> GetByIdAsync(string id) { await using var db = await factory.CreateDbContextAsync(); return await db.Reports.AsNoTracking().FirstOrDefaultAsync(x => x.Id == id); }
    public async Task<List<ReportModel>> GetAllAsync(ReportStatus? status, ReportTargetType? targetType, int pageIndex, int pageSize) { await using var db = await factory.CreateDbContextAsync(); return await Query(db, status, targetType).OrderByDescending(x => x.CreatedAt).ThenBy(x => x.Id).Skip((pageIndex - 1) * pageSize).Take(pageSize).ToListAsync(); }
    public async Task<int> CountAsync(ReportStatus? status, ReportTargetType? targetType) { await using var db = await factory.CreateDbContextAsync(); return await Query(db, status, targetType).CountAsync(); }
    public async Task UpdateAsync(ReportModel report)
    {
        await using var db = await factory.CreateDbContextAsync();
        await using var write = await db.BeginGuardedWriteAsync();
        report.ReviewerMemberId ??= report.ReviewedByUserId;
        // 条件更新裁决并发处理：只有仍待处理的举报能被改变，结果通知与审计随之各产生一次。
        if (await db.Reports.Where(x => x.Id == report.Id && x.Status == ReportStatus.Pending)
                .ExecuteUpdateAsync(s => s.SetProperty(x => x.Status, report.Status).SetProperty(x => x.ReviewedAt, report.ReviewedAt)
                    .SetProperty(x => x.ReviewedByUserId, report.ReviewedByUserId).SetProperty(x => x.ReviewerMemberId, report.ReviewerMemberId)
                    .SetProperty(x => x.ResolutionNote, report.ResolutionNote)) != 1)
            throw new BusinessException(ErrorCode.InvalidStatusForOperation, "举报已处理");
        if (await db.Reports.Where(x => x.Id == report.Id).Select(x => x.ReporterMemberId).SingleAsync() is { } reporter)
            SchoolEvents.Add(db, SchoolEvents.Notify, report.TargetId, reporter, $"{SchoolEvents.Notify}:report:{report.Id}",
                new NotifyPayload(reporter, NotificationType.System, "举报处理结果",
                    report.Status == ReportStatus.Resolved ? "您提交的举报已处理。" : "您提交的举报已驳回。", report.TargetId, null));
        if (db.Actor is { } actor)
            db.AuditEvents.Add(new AuditEventModel
            {
                OperationId = Guid.NewGuid().ToString("N"), SchoolId = db.RequiredSchoolId, ActorAccountId = actor.AccountId, ActorMemberId = actor.MemberId,
                Action = "report.decide", TargetType = "Report", TargetId = report.Id, BeforeState = "Pending", AfterState = report.Status.ToString(),
                Result = AuditResult.Succeeded
            });
        await db.SaveChangesAsync();
        await write!.CommitAsync();
    }
    private static IQueryable<ReportModel> Query(MarketContext db, ReportStatus? status, ReportTargetType? targetType) => db.Reports.AsNoTracking().Where(x => (!status.HasValue || x.Status == status) && (!targetType.HasValue || x.TargetType == targetType));
}
