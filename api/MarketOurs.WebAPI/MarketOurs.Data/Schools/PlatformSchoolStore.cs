using System.Text.Json;
using System.Text.RegularExpressions;
using MarketOurs.Data.DataModels;
using Microsoft.EntityFrameworkCore;
using static MarketOurs.Data.Schools.SchoolStoreSupport;

namespace MarketOurs.Data.Schools;

/// <summary>平台命令的操作者与幂等信息。</summary>
public sealed record PlatformCommand(string ActorAccountId, string IdempotencyKey, string? RequestId = null);

public sealed record CreateSchoolRequest(string Name, string Slug, string Template, SchoolReadPolicy ReadPolicy, SchoolJoinPolicy JoinPolicy)
{
    /// <summary>创建时生效的部署批准记录号，写入审计。真伪由批准人核对原件，程序不作证明。</summary>
    [System.Text.Json.Serialization.JsonIgnore] public string? ApprovalReference { get; init; }
}

/// <summary>可修改字段；为空表示不变。学校状态、初始化状态只能由对应流程修改。</summary>
public sealed record UpdateSchoolRequest
{
    public int ExpectedVersion { get; init; }
    public string? Name { get; init; }
    public string? Description { get; init; }
    public string? Region { get; init; }
    public string? LogoUrl { get; init; }
    public SchoolReadPolicy? ReadPolicy { get; init; }
    public SchoolJoinPolicy? JoinPolicy { get; init; }
    public List<string>? VerifiedDomains { get; init; }
    public List<string>? CampusNamespaces { get; init; }
    public int? MemberLimit { get; init; }
    public bool? TeacherReviewEnabled { get; init; }
    public bool? PostReviewRequired { get; init; }
    public bool? HotListEnabled { get; init; }

    /// <summary>每分钟请求数与每日上传数；0 恢复部署默认值。</summary>
    public int? RequestLimitPerMinute { get; init; }
    public int? UploadLimitPerDay { get; init; }
}

public sealed record PlatformSchoolView(
    string Id, string Slug, string Name, string Description, string Region, string? LogoUrl,
    SchoolStatus Status, SchoolReadPolicy ReadPolicy, SchoolJoinPolicy JoinPolicy,
    IReadOnlyList<string> VerifiedDomains, IReadOnlyList<string> CampusNamespaces, int? MemberLimit, SchoolFeatures Features,
    SchoolProvisioningStatus ProvisioningStatus, string? ProvisioningStep, string? ProvisioningError,
    string? TemplateId, int? TemplateVersion, int PolicyVersion, int Version,
    int MemberCount, int PostCount, int AdminCount, IReadOnlyList<string> MissingRequirements,
    bool DeliveryPaused, int? RequestLimitPerMinute, int? UploadLimitPerDay);

/// <summary>单校运行状况，仅含聚合数字。LastDay 为最近 24 小时。</summary>
public sealed record SchoolOperationsView(string SchoolId, string Slug, SchoolStatus Status, bool DeliveryPaused,
    int MembersJoinedLastDay, int PostsLastDay, int PendingReviews,
    IReadOnlyDictionary<string, int> Events, DateTime? OldestPendingEventAt, IReadOnlyDictionary<string, int> FailedByType);

public sealed record ProvisioningView(string OperationId, string SchoolId, string TemplateId, int TemplateVersion,
    SchoolProvisioningStatus Status, string? Step, string? Error, DateTime CreatedAt, DateTime UpdatedAt);

public sealed record AuditView(string Id, string OperationId, string? SchoolId, string? ActorAccountId, string? ActorMemberId,
    string Action, string TargetType, string TargetId, string? BeforeState, string? AfterState, AuditResult Result,
    string? Reason, string? RequestId, DateTime CreatedAt);

public sealed record InvitationView(string Id, SchoolInvitePurpose Purpose, bool HasRecipient, int MaxUses, int UsedCount,
    DateTime CreatedAt, DateTime ExpiresAt, DateTime? RevokedAt);

/// <summary>平台学校目录、生命周期与初始化。所有写入都核对平台权限、预期版本与幂等键，并写审计。</summary>
public interface IPlatformSchoolStore
{
    Task<IReadOnlyList<PlatformSchoolView>> ListAsync(SchoolStatus? status, int page, int pageSize, CancellationToken ct = default);
    Task<PlatformSchoolView> GetAsync(string id, CancellationToken ct = default);
    Task<PlatformSchoolView> CreateAsync(PlatformCommand command, CreateSchoolRequest request, CancellationToken ct = default);
    Task<PlatformSchoolView> UpdateAsync(PlatformCommand command, string id, UpdateSchoolRequest request, CancellationToken ct = default);
    Task<PlatformSchoolView> TransitionAsync(PlatformCommand command, string id, SchoolStatus target, int expectedVersion,
        string reason, bool resume, PrivateStorageReadiness? storage, CancellationToken ct = default);

    /// <summary>独立暂停或恢复一校的后台消费与外发，不影响校内业务与其他学校。</summary>
    Task<PlatformSchoolView> SetDeliveryPausedAsync(PlatformCommand command, string id, bool paused, int expectedVersion, string reason, CancellationToken ct = default);

    /// <summary>把失败或隔离的事件重新排队；交接结果不明的外发不会重排。返回重排数量。</summary>
    Task<int> RequeueEventsAsync(PlatformCommand command, string id, string reason, CancellationToken ct = default);
    Task<SchoolOperationsView> GetOperationsAsync(string id, CancellationToken ct = default);
    Task<IReadOnlyList<AuditView>> ListAuditAsync(string? schoolId, int page, int pageSize, CancellationToken ct = default);

    Task<ProvisioningView> BeginProvisioningAsync(PlatformCommand command, string id, SchoolTemplate template, int expectedVersion, CancellationToken ct = default);
    Task ApplyTemplateAsync(string operationId, SchoolTemplate template, CancellationToken ct = default);
    Task<ProvisioningView> FinishProvisioningAsync(string operationId, string? failedStep, string? error, CancellationToken ct = default);
    Task<ProvisioningView> GetProvisioningAsync(string schoolId, string operationId, CancellationToken ct = default);

    /// <summary>Created 为 false 表示幂等重放：没有生成新邀请，调用方不得再次发送邮件。</summary>
    Task<(InvitationView Invitation, bool Created)> CreateAdminInvitationAsync(PlatformCommand command, string id, string email, DateTime expiresAt, string code, CancellationToken ct = default);
}

/// <summary>私有文件链路是否满足开放第二校的前提。</summary>
public sealed record PrivateStorageReadiness(bool Ready, string Detail);

/// <summary>开校模板。Version 随内容变化，已初始化的学校记录所用版本。</summary>
public sealed record SchoolTemplate(string Id, int Version, IReadOnlyList<(string Key, string Name)> Tags)
{
    public static readonly SchoolTemplate CampusV1 = new("campus-v1", 1,
    [
        ("digital", "数码科技"), ("life", "生活闲聊"), ("gossip", "八卦吐槽"),
        ("dating", "恋爱交友"), ("second-hand", "二手闲置"), ("campus", "校园生活")
    ]);

    public static SchoolTemplate? Find(string? id) => id == CampusV1.Id ? CampusV1 : null;
}

public sealed partial class PlatformSchoolStore(MarketContextPool pool) : IPlatformSchoolStore
{
    private static readonly TimeSpan StaleRun = TimeSpan.FromMinutes(5);

    // 与路由、旧入口和系统名称冲突的 slug。
    private static readonly HashSet<string> ReservedSlugs =
        ["admin", "api", "app", "auth", "account", "platform", "schools", "school", "system", "static", "uploads", "www", "health", "metrics", "public"];

    [GeneratedRegex("^[a-z0-9](?:[a-z0-9-]{0,61}[a-z0-9])$")]
    private static partial Regex SlugPattern();

    [GeneratedRegex(@"^(?=.{1,253}$)(?:[a-z0-9](?:[a-z0-9-]{0,61}[a-z0-9])?\.)+[a-z]{2,63}$")]
    private static partial Regex DomainPattern();

    public async Task<IReadOnlyList<PlatformSchoolView>> ListAsync(SchoolStatus? status, int page, int pageSize, CancellationToken ct = default)
    {
        await using var context = pool.LeasePlatformRead();
        var schools = await context.Schools.AsNoTracking().Where(s => status == null || s.Status == status)
            .OrderBy(s => s.CreatedAt).ThenBy(s => s.Id)
            .Skip((Math.Max(page, 1) - 1) * pageSize).Take(pageSize).ToListAsync(ct);
        var views = new List<PlatformSchoolView>();
        foreach (var school in schools) views.Add(await ViewAsync(context, school, ct));
        return views;
    }

    public async Task<PlatformSchoolView> GetAsync(string id, CancellationToken ct = default)
    {
        await using var context = pool.LeasePlatformRead();
        var school = await context.Schools.AsNoTracking().SingleOrDefaultAsync(s => s.Id == id, ct)
                     ?? throw Fail(SchoolFailure.SchoolNotFound, "学校不存在");
        return await ViewAsync(context, school, ct);
    }

    public async Task<PlatformSchoolView> CreateAsync(PlatformCommand command, CreateSchoolRequest request, CancellationToken ct = default)
    {
        var name = request.Name.Trim();
        if (name.Length is 0 or > 128) throw Fail(SchoolFailure.Validation, "学校名称不能为空或过长");
        if (!SlugPattern().IsMatch(request.Slug) || ReservedSlugs.Contains(request.Slug))
            throw Fail(SchoolFailure.Validation, "slug 只能使用小写字母、数字与中划线，且不能是系统保留名");
        if (SchoolTemplate.Find(request.Template) == null) throw Fail(SchoolFailure.Validation, "未知模板");
        RequireDefined(request.ReadPolicy, request.JoinPolicy);

        await using var context = pool.LeasePlatformWrite();
        return await RunAsync(context, command, "school.create", "", request, async operationId =>
        {
            await LockKeyAsync(context, "slug:" + request.Slug, ct);
            // 归档学校同样占用 slug，永不复用。
            if (await context.Schools.AnyAsync(s => s.Slug == request.Slug, ct))
                throw Fail(SchoolFailure.SlugTaken, "slug 已被使用");
            var school = new SchoolModel
            {
                Id = "sch_" + Guid.NewGuid().ToString("N"), Slug = request.Slug, Name = name,
                ReadPolicy = request.ReadPolicy, JoinPolicy = request.JoinPolicy, TemplateId = request.Template
            };
            context.Schools.Add(school);
            Audit(context, operationId, "school.create", school.Id, command.ActorAccountId, null, "School", school.Id, null,
                $"{school.Status}:{school.ReadPolicy}:{school.JoinPolicy}", request.ApprovalReference, command.RequestId);
            await context.SaveChangesAsync(ct);
            return await ViewAsync(context, school, ct);
        }, ct);
    }

    public async Task<PlatformSchoolView> UpdateAsync(PlatformCommand command, string id, UpdateSchoolRequest request, CancellationToken ct = default)
    {
        if (request.ReadPolicy is { } read) RequireDefined(read, request.JoinPolicy ?? SchoolJoinPolicy.Closed);
        if (request.JoinPolicy is { } join) RequireDefined(SchoolReadPolicy.Public, join);
        if (request.Name is { } requested && requested.Trim().Length is 0 or > 128) throw Fail(SchoolFailure.Validation, "学校名称不能为空或过长");
        if (request.Description?.Length > 1024 || request.Region?.Length > 128) throw Fail(SchoolFailure.Validation, "字段过长");
        if (request.LogoUrl is { Length: > 0 } logo && (logo.Length > 512 || !Uri.TryCreate(logo, UriKind.Absolute, out var uri) || uri.Scheme != Uri.UriSchemeHttps))
            throw Fail(SchoolFailure.Validation, "Logo 须为 https 地址");
        if (request.MemberLimit is < 0) throw Fail(SchoolFailure.Validation, "名额不能为负数");
        if (request.RequestLimitPerMinute is < 0 || request.UploadLimitPerDay is < 0) throw Fail(SchoolFailure.Validation, "配额不能为负数");
        var domains = request.VerifiedDomains?.Select(d => d.Trim().ToLowerInvariant()).Distinct().ToList();
        if (domains?.Any(d => !DomainPattern().IsMatch(d)) == true) throw Fail(SchoolFailure.Validation, "邮箱域格式无效");
        string[] known = [ExternalIdentityModel.GitHub, ExternalIdentityModel.Google, ExternalIdentityModel.Weixin, ExternalIdentityModel.Ours];
        if (request.CampusNamespaces?.Any(n => !known.Contains(n)) == true) throw Fail(SchoolFailure.Validation, "身份源未在服务端配置");

        await using var context = pool.LeasePlatformWrite();
        return await RunAsync(context, command, "school.update", id, request, async operationId =>
        {
            var school = await LockSchoolAsync(context, id, exclusive: true, ct);
            RequireVersion(school, request.ExpectedVersion);
            if (school.Status == SchoolStatus.Archived) throw Fail(SchoolFailure.InvalidTransition, "归档学校不能修改");
            // 内测期间（含内测中暂停）始终仅成员可见；公开只能在正式启用后另行决定。
            var pilot = school.Status == SchoolStatus.Pilot || school is { Status: SchoolStatus.Suspended, StatusBeforeSuspension: SchoolStatus.Pilot };
            if (pilot && request.ReadPolicy == SchoolReadPolicy.Public) throw Fail(SchoolFailure.PreconditionFailed, "内测学校仅成员可见，不能改为公开");
            if (school.ReadPolicy == SchoolReadPolicy.MembersOnly && request.ReadPolicy == SchoolReadPolicy.Public &&
                await context.Posts.IgnoreQueryFilters().AnyAsync(p => p.SchoolId == id, ct))
                throw Fail(SchoolFailure.PreconditionFailed, "已有内容按仅成员可见发布，不能直接改为公开");
            var before = Policy(school);
            school.Name = request.Name?.Trim() ?? school.Name;
            school.Description = request.Description ?? school.Description;
            school.Region = request.Region ?? school.Region;
            school.LogoUrl = request.LogoUrl == "" ? null : request.LogoUrl ?? school.LogoUrl;
            school.ReadPolicy = request.ReadPolicy ?? school.ReadPolicy;
            school.JoinPolicy = request.JoinPolicy ?? school.JoinPolicy;
            school.VerifiedDomains = domains == null ? school.VerifiedDomains : string.Join(',', domains);
            school.CampusNamespaces = request.CampusNamespaces == null ? school.CampusNamespaces : string.Join(',', request.CampusNamespaces.Distinct());
            // 0 表示取消限制。
            school.MemberLimit = request.MemberLimit == 0 ? null : request.MemberLimit ?? school.MemberLimit;
            school.TeacherReviewEnabled = request.TeacherReviewEnabled ?? school.TeacherReviewEnabled;
            school.PostReviewRequired = request.PostReviewRequired ?? school.PostReviewRequired;
            school.HotListEnabled = request.HotListEnabled ?? school.HotListEnabled;
            school.RequestLimitPerMinute = request.RequestLimitPerMinute == 0 ? null : request.RequestLimitPerMinute ?? school.RequestLimitPerMinute;
            school.UploadLimitPerDay = request.UploadLimitPerDay == 0 ? null : request.UploadLimitPerDay ?? school.UploadLimitPerDay;
            if (Policy(school) != before) school.PolicyVersion++;
            Touch(school);
            Audit(context, operationId, "school.update", id, command.ActorAccountId, null, "School", id, before, Policy(school), null, command.RequestId);
            await context.SaveChangesAsync(ct);
            return await ViewAsync(context, school, ct);
        }, ct);
    }

    public async Task<PlatformSchoolView> TransitionAsync(PlatformCommand command, string id, SchoolStatus target, int expectedVersion,
        string reason, bool resume, PrivateStorageReadiness? storage, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(reason)) throw Fail(SchoolFailure.Validation, "须填写原因或验收记录号");
        await using var context = pool.LeasePlatformWrite();
        var name = resume ? "school.resume" : "school." + target.ToString().ToLowerInvariant();
        return await RunAsync(context, command, name, id, new { target, expectedVersion, reason, resume }, async operationId =>
        {
            // 与业务写入争用同一行：本事务提交后，持旧代次的写入都会被拒绝。
            var school = await LockSchoolAsync(context, id, exclusive: true, ct);
            RequireVersion(school, expectedVersion);
            var from = school.Status;
            var next = resume
                ? from == SchoolStatus.Suspended ? school.StatusBeforeSuspension ?? throw Fail(SchoolFailure.InvalidTransition, "缺少暂停前状态") : throw Invalid(from, "resume")
                : (from, target) switch
                {
                    (SchoolStatus.Draft, SchoolStatus.Pilot) => target,
                    (SchoolStatus.Pilot, SchoolStatus.Active) => target,
                    (SchoolStatus.Pilot or SchoolStatus.Active, SchoolStatus.Suspended) => target,
                    (SchoolStatus.Suspended, SchoolStatus.Archived) => target,
                    _ => throw Invalid(from, target.ToString())
                };
            if (!resume && target is SchoolStatus.Pilot or SchoolStatus.Active)
            {
                var missing = await MissingAsync(context, school, ct);
                if (storage is not { Ready: true }) missing.Add("private-storage: " + (storage?.Detail ?? "未核验"));
                if (missing.Count > 0) throw Fail(SchoolFailure.PreconditionFailed, "上线条件未满足：" + string.Join("；", missing));
            }

            if (next == SchoolStatus.Suspended) school.StatusBeforeSuspension = from;
            else if (resume) school.StatusBeforeSuspension = null;
            if (next is SchoolStatus.Suspended or SchoolStatus.Archived) school.SessionEpoch++;
            school.Status = next;
            Touch(school);
            Audit(context, operationId, name, id, command.ActorAccountId, null, "School", id, from.ToString(), next.ToString(), reason, command.RequestId);
            await context.SaveChangesAsync(ct);
            return await ViewAsync(context, school, ct);
        }, ct);

        static SchoolOperationException Invalid(SchoolStatus from, string to) =>
            Fail(SchoolFailure.InvalidTransition, $"不允许从 {from} 执行 {to}");
    }

    public async Task<PlatformSchoolView> SetDeliveryPausedAsync(PlatformCommand command, string id, bool paused, int expectedVersion,
        string reason, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(reason)) throw Fail(SchoolFailure.Validation, "须填写原因");
        await using var context = pool.LeasePlatformWrite();
        var name = paused ? "school.delivery-pause" : "school.delivery-resume";
        return await RunAsync(context, command, name, id, new { expectedVersion, reason }, async operationId =>
        {
            var school = await LockSchoolAsync(context, id, exclusive: true, ct);
            RequireVersion(school, expectedVersion);
            if (school.DeliveryPaused == paused) throw Fail(SchoolFailure.InvalidTransition, paused ? "该校投递已暂停" : "该校投递未暂停");
            school.DeliveryPaused = paused;
            Touch(school);
            Audit(context, operationId, name, id, command.ActorAccountId, null, "School", id, paused ? "Running" : "Paused", paused ? "Paused" : "Running", reason, command.RequestId);
            await context.SaveChangesAsync(ct);
            return await ViewAsync(context, school, ct);
        }, ct);
    }

    public async Task<int> RequeueEventsAsync(PlatformCommand command, string id, string reason, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(reason)) throw Fail(SchoolFailure.Validation, "须填写原因");
        await using var context = pool.LeasePlatformWrite();
        return await RunAsync(context, command, "school.events-requeue", id, new { reason }, async operationId =>
        {
            await LockSchoolAsync(context, id, exclusive: false, ct);
            var count = await context.SchoolEvents.IgnoreQueryFilters()
                .Where(e => e.SchoolId == id && e.HandedOffAt == null &&
                            (e.Status == SchoolEventStatus.Failed || e.Status == SchoolEventStatus.Quarantined))
                .ExecuteUpdateAsync(s => s.SetProperty(e => e.Status, SchoolEventStatus.Pending).SetProperty(e => e.Attempts, 0)
                    .SetProperty(e => e.NextAttemptAt, (DateTime?)null).SetProperty(e => e.ProcessedAt, (DateTime?)null)
                    .SetProperty(e => e.Version, e => e.Version + 1), ct);
            Audit(context, operationId, "school.events-requeue", id, command.ActorAccountId, null, "School", id, null, $"requeued:{count}", reason, command.RequestId);
            await context.SaveChangesAsync(ct);
            return count;
        }, ct);
    }

    public async Task<SchoolOperationsView> GetOperationsAsync(string id, CancellationToken ct = default)
    {
        await using var context = pool.LeasePlatformRead();
        var school = await context.Schools.AsNoTracking().SingleOrDefaultAsync(s => s.Id == id, ct) ?? throw Fail(SchoolFailure.SchoolNotFound, "学校不存在");
        var since = DateTime.UtcNow.AddDays(-1);
        var events = context.SchoolEvents.IgnoreQueryFilters().AsNoTracking().Where(e => e.SchoolId == id);
        var counts = await events.GroupBy(e => e.Status).Select(g => new { g.Key, Count = g.Count() }).ToListAsync(ct);
        var failed = await events.Where(e => e.Status == SchoolEventStatus.Failed || e.Status == SchoolEventStatus.Quarantined)
            .GroupBy(e => e.Type).Select(g => new { g.Key, Count = g.Count() }).ToListAsync(ct);
        return new SchoolOperationsView(school.Id, school.Slug, school.Status, school.DeliveryPaused,
            await context.SchoolMembers.IgnoreQueryFilters().CountAsync(m => m.SchoolId == id && m.JoinedAt >= since, ct),
            await context.Posts.IgnoreQueryFilters().CountAsync(p => p.SchoolId == id && p.CreatedAt >= since, ct),
            await context.Posts.IgnoreQueryFilters().CountAsync(p => p.SchoolId == id && !p.IsReview, ct) +
            await context.Commits.IgnoreQueryFilters().CountAsync(c => c.SchoolId == id && !c.IsReview, ct) +
            await context.TeacherComments.IgnoreQueryFilters().CountAsync(c => c.SchoolId == id && !c.IsReview, ct),
            Enum.GetValues<SchoolEventStatus>().ToDictionary(s => s.ToString(), s => counts.FirstOrDefault(c => c.Key == s)?.Count ?? 0),
            await events.Where(e => e.Status == SchoolEventStatus.Pending || e.Status == SchoolEventStatus.Processing).MinAsync(e => (DateTime?)e.CreatedAt, ct),
            failed.ToDictionary(f => f.Key, f => f.Count));
    }

    public async Task<IReadOnlyList<AuditView>> ListAuditAsync(string? schoolId, int page, int pageSize, CancellationToken ct = default)
    {
        await using var context = pool.LeasePlatformRead();
        return await context.AuditEvents.AsNoTracking().Where(a => schoolId == null || a.SchoolId == schoolId)
            .OrderByDescending(a => a.CreatedAt).ThenBy(a => a.Id)
            .Skip((Math.Max(page, 1) - 1) * pageSize).Take(pageSize)
            .Select(a => new AuditView(a.Id, a.OperationId, a.SchoolId, a.ActorAccountId, a.ActorMemberId, a.Action, a.TargetType,
                a.TargetId, a.BeforeState, a.AfterState, a.Result, a.Reason, a.RequestId, a.CreatedAt)).ToListAsync(ct);
    }

    public async Task<ProvisioningView> BeginProvisioningAsync(PlatformCommand command, string id, SchoolTemplate template,
        int expectedVersion, CancellationToken ct = default)
    {
        await using var context = pool.LeasePlatformWrite();
        var view = await RunAsync(context, command, "school.initialize", id, new { template.Id, template.Version, expectedVersion }, async operationId =>
        {
            var school = await LockSchoolAsync(context, id, exclusive: true, ct);
            RequireVersion(school, expectedVersion);
            if (school.Status != SchoolStatus.Draft || school.ProvisioningStatus == SchoolProvisioningStatus.Ready)
                throw Fail(SchoolFailure.InvalidTransition, "只有未初始化的筹备学校可以执行模板");
            if (school.TemplateVersion != null && (school.TemplateId, school.TemplateVersion) != (template.Id, template.Version))
                throw Fail(SchoolFailure.InvalidTransition, "重试须使用首次执行的模板版本");
            var stale = DateTime.UtcNow - StaleRun;
            if (school.ProvisioningStatus == SchoolProvisioningStatus.Running && school.UpdatedAt > stale)
                throw Fail(SchoolFailure.VersionConflict, "初始化正在进行");
            await context.ProvisioningOperations.Where(o => o.SchoolId == id && o.Status == SchoolProvisioningStatus.Running)
                .ExecuteUpdateAsync(s => s.SetProperty(o => o.Status, SchoolProvisioningStatus.Failed)
                    .SetProperty(o => o.Error, "执行进程中断，由后续操作接管"), ct);
            var operation = new SchoolProvisioningOperationModel
            {
                Id = operationId, SchoolId = id, TemplateId = template.Id, TemplateVersion = template.Version,
                ActorAccountId = command.ActorAccountId, Step = school.ProvisioningStep ?? "template"
            };
            operation.UpdatedAt = operation.CreatedAt;
            context.ProvisioningOperations.Add(operation);
            (school.TemplateId, school.TemplateVersion) = (template.Id, template.Version);
            (school.ProvisioningStatus, school.ProvisioningStep, school.ProvisioningError) = (SchoolProvisioningStatus.Running, operation.Step, null);
            Touch(school);
            Audit(context, operationId, "school.initialize", id, command.ActorAccountId, null, "School", id, null,
                $"{template.Id}@{template.Version}:{operation.Step}", null, command.RequestId);
            await context.SaveChangesAsync(ct);
            return ToView(operation);
        }, ct);
        // 幂等重放返回同一操作的当前进度。
        return await GetProvisioningAsync(id, view.OperationId, ct);
    }

    public async Task ApplyTemplateAsync(string operationId, SchoolTemplate template, CancellationToken ct = default)
    {
        var schoolId = await SchoolOfAsync(operationId, ct);
        await using var context = pool.LeaseLifecycle(schoolId);
        await using var transaction = await context.Database.BeginTransactionAsync(ct);
        var school = await LockSchoolAsync(context, schoolId, exclusive: true, ct);
        var operation = await context.ProvisioningOperations.SingleAsync(o => o.Id == operationId, ct);
        if (operation.Status != SchoolProvisioningStatus.Running) throw Fail(SchoolFailure.VersionConflict, "初始化操作已被接管");
        if (operation.Step != "template") return;
        var tags = await context.PostTags.ToListAsync(ct);
        foreach (var (key, tagName) in template.Tags)
        {
            if (tags.Any(t => t.TemplateKey == key)) continue; // 已建立的标签保留人工配置
            var sameName = tags.SingleOrDefault(t => t.NormalizedName == PostTagModel.Normalize(tagName));
            if (sameName != null) sameName.TemplateKey = key;
            else context.PostTags.Add(new PostTagModel { Id = Guid.NewGuid().ToString("N"), Name = tagName, TemplateKey = key });
        }

        operation.Step = school.ProvisioningStep = "storage";
        operation.UpdatedAt = DateTime.UtcNow;
        Touch(school);
        await context.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);
    }

    public async Task<ProvisioningView> FinishProvisioningAsync(string operationId, string? failedStep, string? error, CancellationToken ct = default)
    {
        var schoolId = await SchoolOfAsync(operationId, ct);
        await using var context = pool.LeasePlatformWrite();
        await using var transaction = await context.Database.BeginTransactionAsync(ct);
        var school = await LockSchoolAsync(context, schoolId, exclusive: true, ct);
        var operation = await context.ProvisioningOperations.SingleAsync(o => o.Id == operationId, ct);
        if (operation.Status == SchoolProvisioningStatus.Running)
        {
            operation.Status = school.ProvisioningStatus = failedStep == null ? SchoolProvisioningStatus.Ready : SchoolProvisioningStatus.Failed;
            operation.Step = school.ProvisioningStep = failedStep;
            operation.Error = school.ProvisioningError = Trim(error, 512);
            operation.UpdatedAt = DateTime.UtcNow;
            Touch(school);
            Audit(context, operationId, "school.initialize.finish", schoolId, operation.ActorAccountId, null, "School", schoolId,
                "Running", operation.Status.ToString(), error, null);
            await context.SaveChangesAsync(ct);
        }

        await transaction.CommitAsync(ct);
        return ToView(operation);
    }

    public async Task<ProvisioningView> GetProvisioningAsync(string schoolId, string operationId, CancellationToken ct = default)
    {
        await using var context = pool.LeasePlatformRead();
        return ToView(await context.ProvisioningOperations.AsNoTracking()
                          .SingleOrDefaultAsync(o => o.Id == operationId && o.SchoolId == schoolId, ct)
                      ?? throw Fail(SchoolFailure.NotFound, "初始化操作不存在"));
    }

    public async Task<(InvitationView Invitation, bool Created)> CreateAdminInvitationAsync(PlatformCommand command, string id, string email, DateTime expiresAt,
        string code, CancellationToken ct = default)
    {
        var now = DateTime.UtcNow;
        if (expiresAt <= now || expiresAt > now.AddDays(30)) throw Fail(SchoolFailure.Validation, "有效期须在 30 天以内");
        await using var context = pool.LeaseLifecycle(id);
        // 幂等载荷只含收件人摘要；明文邀请码仅交给邮件通道，不写入记录、审计或响应。
        var created = false;
        var view = await RunAsync(context, command, "school.admin-invitation", id, new { Recipient = SchoolDigests.Recipient(email), expiresAt }, async operationId =>
        {
            var school = await LockSchoolAsync(context, id, exclusive: false, ct);
            if (school.Status is SchoolStatus.Suspended or SchoolStatus.Archived) throw Fail(SchoolFailure.InvalidTransition, "学校当前不能发出邀请");
            var invite = new SchoolInviteModel
            {
                Purpose = SchoolInvitePurpose.SchoolAdmin, CodeDigest = SchoolDigests.InviteCode(code),
                RecipientDigest = SchoolDigests.Recipient(email), IssuedByAccountId = command.ActorAccountId, ExpiresAt = expiresAt
            };
            context.SchoolInvites.Add(invite);
            Audit(context, operationId, "school.admin-invitation", id, command.ActorAccountId, null, "Invite", invite.Id, null, "Issued", null, command.RequestId);
            await context.SaveChangesAsync(ct);
            created = true;
            return SchoolMembershipStore.ToView(invite);
        }, ct);
        return (view, created);
    }

    /// <summary>
    /// 平台写命令的公共外壳：核对平台权限，按（操作者、命令、目标、幂等键）返回原结果或拒绝不同载荷，
    /// 业务写入与幂等记录同事务提交，失败不留下记录，可用同一键重试。
    /// </summary>
    private static async Task<T> RunAsync<T>(MarketContext context, PlatformCommand command, string name, string target,
        object payload, Func<string, Task<T>> action, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(command.IdempotencyKey) || command.IdempotencyKey.Length > 128)
            throw Fail(SchoolFailure.Validation, "缺少有效的 Idempotency-Key");
        await using var transaction = await context.Database.BeginTransactionAsync(ct);
        await LockKeyAsync(context, $"operation:{command.ActorAccountId}:{name}:{target}:{command.IdempotencyKey}", ct);
        await RequirePlatformAsync(context, command.ActorAccountId, ct);
        var hash = HashPayload(payload);
        var previous = await context.PlatformOperations.AsNoTracking().SingleOrDefaultAsync(o =>
            o.ActorAccountId == command.ActorAccountId && o.Command == name && o.TargetId == target &&
            o.IdempotencyKey == command.IdempotencyKey, ct);
        if (previous != null)
            return previous.PayloadHash == hash
                ? JsonSerializer.Deserialize<T>(previous.Result)!
                : throw Fail(SchoolFailure.IdempotencyConflict, "幂等键已用于不同的请求内容");

        var operationId = Guid.NewGuid().ToString("N");
        try
        {
            var result = await action(operationId);
            context.PlatformOperations.Add(new PlatformOperationModel
            {
                Id = operationId, ActorAccountId = command.ActorAccountId, Command = name, TargetId = target,
                IdempotencyKey = command.IdempotencyKey, PayloadHash = hash, Result = JsonSerializer.Serialize(result)
            });
            await context.SaveChangesAsync(ct);
            await transaction.CommitAsync(ct);
            return result;
        }
        catch (DbUpdateException ex) when (IsUniqueViolation(ex))
        {
            throw Fail(SchoolFailure.IdempotencyConflict, "并发请求冲突，请使用原幂等键重试");
        }
    }

    private async Task<string> SchoolOfAsync(string operationId, CancellationToken ct)
    {
        await using var context = pool.LeasePlatformRead();
        return await context.ProvisioningOperations.Where(o => o.Id == operationId).Select(o => o.SchoolId).SingleAsync(ct);
    }

    private static async Task<PlatformSchoolView> ViewAsync(MarketContext context, SchoolModel s, CancellationToken ct)
    {
        // 平台只取聚合数字，不读取任何帖子内容。
        var members = await context.SchoolMembers.IgnoreQueryFilters().CountAsync(m => m.SchoolId == s.Id && m.Status == SchoolMemberStatus.Active, ct);
        var posts = await context.Posts.IgnoreQueryFilters().CountAsync(p => p.SchoolId == s.Id, ct);
        var admins = await CountAdminsAsync(context, s.Id, null, ct);
        return new PlatformSchoolView(s.Id, s.Slug, s.Name, s.Description, s.Region, s.LogoUrl, s.Status, s.ReadPolicy, s.JoinPolicy,
            s.SplitDomains(), s.SplitCampusNamespaces(), s.MemberLimit,
            new SchoolFeatures(s.TeacherReviewEnabled, s.PostReviewRequired, s.HotListEnabled), s.ProvisioningStatus,
            s.ProvisioningStep, s.ProvisioningError, s.TemplateId, s.TemplateVersion, s.PolicyVersion, s.Version,
            members, posts, admins, await MissingAsync(context, s, ct), s.DeliveryPaused, s.RequestLimitPerMinute, s.UploadLimitPerDay);
    }

    private static async Task<List<string>> MissingAsync(MarketContext context, SchoolModel school, CancellationToken ct)
    {
        var missing = new List<string>();
        if (school.ProvisioningStatus != SchoolProvisioningStatus.Ready) missing.Add("provisioning");
        if (await CountAdminsAsync(context, school.Id, null, ct) == 0) missing.Add("school-admin");
        // 内测仅成员可见；草稿设为公开时不能开启内测。
        if (school is { Status: SchoolStatus.Draft or SchoolStatus.Pilot, ReadPolicy: not SchoolReadPolicy.MembersOnly }) missing.Add("members-only");
        return missing;
    }

    private static ProvisioningView ToView(SchoolProvisioningOperationModel o) =>
        new(o.Id, o.SchoolId, o.TemplateId, o.TemplateVersion, o.Status, o.Step, o.Error, o.CreatedAt, o.UpdatedAt);

    private static string Policy(SchoolModel s) =>
        $"{s.ReadPolicy}|{s.JoinPolicy}|{s.VerifiedDomains}|{s.CampusNamespaces}|{s.MemberLimit}|{s.TeacherReviewEnabled}|{s.PostReviewRequired}|{s.HotListEnabled}|{s.RequestLimitPerMinute}|{s.UploadLimitPerDay}";

    private static void Touch(SchoolModel school)
    {
        school.Version++;
        school.UpdatedAt = DateTime.UtcNow;
    }

    private static void RequireVersion(SchoolModel school, int expected)
    {
        if (school.Version != expected) throw Fail(SchoolFailure.VersionConflict, $"学校已被修改，当前版本 {school.Version}");
    }

    private static void RequireDefined(SchoolReadPolicy read, SchoolJoinPolicy join)
    {
        if (!Enum.IsDefined(read) || !Enum.IsDefined(join)) throw Fail(SchoolFailure.Validation, "策略取值无效");
    }
}
