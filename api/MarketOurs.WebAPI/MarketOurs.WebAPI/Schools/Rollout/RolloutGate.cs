using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;

namespace MarketOurs.WebAPI.Schools.Rollout;

[JsonConverter(typeof(JsonStringEnumConverter<RolloutEnvironment>))]
public enum RolloutEnvironment { Synthetic, Production }

[JsonConverter(typeof(JsonStringEnumConverter<EvidenceResult>))]
public enum EvidenceResult { Pending, Passed, Failed }

[JsonConverter(typeof(JsonStringEnumConverter<EvidenceSource>))]
public enum EvidenceSource { Synthetic, Real }

[JsonConverter(typeof(JsonStringEnumConverter<ApprovalDecision>))]
public enum ApprovalDecision { Pending, Approved, Rejected }

/// <summary>一项检查证据。Artifact 为相对证据清单所在目录的文件，内容须与 Sha256 一致。</summary>
public sealed record EvidenceItem(string Id, EvidenceResult Result, EvidenceSource Source, DateTimeOffset? PerformedAt, string? CandidateDigest, string? Artifact, string? Sha256);

/// <summary>人工结论。工具只核对填写是否完整，不能证明签署人身份；Reference 指向可追溯的签收记录。</summary>
public sealed record EvidenceApproval(string Role, ApprovalDecision Decision, EvidenceSource Source, string? SignedBy, DateTimeOffset? SignedAt, string? CandidateDigest, string? Reference);

/// <summary>实际运行的实例。所有实例都必须是候选版本，才能证明旧写入实例已经退出。</summary>
public sealed record RunningInstance(string Name, string Kind, string Digest, DateTimeOffset ObservedAt);

public sealed record EvidenceManifest(int Format, string Gate, RolloutEnvironment Environment, string Database, string CandidateDigest,
    IReadOnlyDictionary<string, string> Parameters, IReadOnlyList<RunningInstance> Instances, IReadOnlyList<EvidenceItem> Evidence, IReadOnlyList<EvidenceApproval> Approvals)
{
    public static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        WriteIndented = true, UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow, AllowDuplicateProperties = false,
        RespectNullableAnnotations = true, RespectRequiredConstructorParameters = true, Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping
    };
}

[JsonConverter(typeof(JsonStringEnumConverter<CheckState>))]
public enum CheckState { PASSED, FAILED, PENDING_REAL_ENVIRONMENT, PENDING_APPROVAL }

public sealed record RolloutCheck(string Id, CheckState State, string Detail);

[JsonConverter(typeof(JsonStringEnumConverter<RolloutVerdict>))]
public enum RolloutVerdict
{
    BLOCKED,

    /// <summary>合成副本上的检查通过；真实环境与人工批准仍未完成，不能据此操作生产。</summary>
    SYNTHETIC_ONLY_PENDING_REAL_ENVIRONMENT,

    /// <summary>证据齐备，可交人工决定。工具不执行任何切换、开校或启用。</summary>
    READY_FOR_HUMAN_DECISION
}

public sealed record RolloutReport(string Gate, RolloutEnvironment Environment, string Database, string CandidateDigest, DateTimeOffset EvaluatedAt,
    RolloutVerdict Verdict, IReadOnlyList<RolloutCheck> Checks);

/// <summary>一道门禁所需的证据、参数与签收角色。数据库事实由 <see cref="RolloutFacts"/> 直接查询，不接受填写。</summary>
public sealed record RolloutGate(string Name, string Purpose, IReadOnlyList<string> Evidence, IReadOnlyList<string> Parameters, IReadOnlyList<string> Approvals, bool RequiresInstances)
{
    public static readonly IReadOnlyList<RolloutGate> All =
    [
        new("prepare", "预发通过后，生产迁移开始前",
            ["full-acceptance-V01-V35", "backup-restored", "rehearsal-report", "writers-stopped", "producers-paused", "school-creation-locked", "legacy-client-window"],
            ["platformAdmins", "rollbackVersion", "maintenanceWindow"], ["data-owner", "release-owner"], false),
        new("cutover", "收紧完成后，恢复 xauat 写入前",
            ["V02", "V04", "V05", "V34", "V35", "old-queues-drained", "redis-reconciled", "isolated-rollback-verified", "school-creation-locked"],
            ["platformAdmins", "rollbackVersion"], ["data-owner", "release-owner"], true),
        new("observe", "首校观察完成后，解除开校锁前",
            ["V02", "V04", "V05", "V28", "V30", "V34", "V35", "legacy-links", "login", "approval", "error-metrics", "legacy-api-traffic", "isolated-rollback-verified", "full-backfill-revoked"],
            ["cutoverAt", "hotListDate", "rollbackVersion", "legacyRequestCount"], ["operations-owner", "release-owner"], true),
        new("pilot", "第二校 Draft 转 Pilot 前",
            ["V15", "V16", "V17", "V18", "V19", "V26", "private-storage-verified", "legacy-entry-isolated"],
            ["schoolName", "schoolSlug", "principalEmail", "memberLimit", "pilotStart", "pilotEnd", "supportChannel"], ["platform-operator"], true),
        new("activate", "Pilot 转 Active 前", ActivationEvidence, ActivationParameters, ActivationApprovals, true),
        new("activated", "正式启用后核对配置未被放宽", ActivationEvidence, ActivationParameters, ActivationApprovals, true)
    ];

    private static IReadOnlyList<string> ActivationEvidence =>
        ["V15", "V16", "V17", "V18", "V19", "V26", "V30", "V31", "V34", "V35", "V36", "web-flow", "flutter-flow", "xauat-regression", "no-cross-school-access", "no-misdelivery"];

    private static IReadOnlyList<string> ActivationParameters =>
    [
        "schoolName", "schoolSlug", "principalEmail", "memberLimit", "pilotStart", "pilotEnd", "supportChannel",
        "readPolicy", "joinPolicy", "policyVersion", "incidentOwner", "supportWindow", "rollbackVersion", "legacyRequestCount", "legacyFieldCleanup"
    ];

    private static IReadOnlyList<string> ActivationApprovals => ["xauat-principal", "school-principal", "platform-operator", "incident-owner"];

    public static RolloutGate Find(string name) => All.SingleOrDefault(g => g.Name == name) ?? throw new ArgumentException($"未知检查 {name}");

    /// <summary>空白清单：全部为待办，直接提交必然被阻止。</summary>
    public EvidenceManifest Template() => new(1, Name, RolloutEnvironment.Production, "", "", Parameters.ToDictionary(p => p, _ => ""), [],
        Evidence.Select(id => new EvidenceItem(id, EvidenceResult.Pending, EvidenceSource.Real, null, null, null, null)).ToList(),
        Approvals.Select(role => new EvidenceApproval(role, ApprovalDecision.Pending, EvidenceSource.Real, null, null, null, null)).ToList());
}

/// <summary>证据清单核对。任何缺失、重复、未知、过期、失败、版本不符或仅合成的内容都不能得到可交付结论。</summary>
public static partial class RolloutEvaluator
{
    [GeneratedRegex("^[0-9a-f]{64}$")]
    private static partial Regex Digest();

    public static RolloutReport Evaluate(RolloutGate gate, EvidenceManifest manifest, string directory, string database, string candidate, TimeSpan maximumAge,
        DateTimeOffset now, IReadOnlyList<RolloutCheck> facts)
    {
        var checks = new List<RolloutCheck>();
        var synthetic = manifest.Environment == RolloutEnvironment.Synthetic;
        Require("manifest", manifest.Format == 1 && manifest.Gate == gate.Name, "格式或检查名称不符");
        Require("database", manifest.Database == database, "清单对应另一个数据库");
        Require("candidate", Digest().IsMatch(candidate) && manifest.CandidateDigest == candidate, "候选版本摘要缺失或不一致");

        Names("evidence", gate.Evidence, manifest.Evidence.Select(e => e.Id));
        Names("approval", gate.Approvals, manifest.Approvals.Select(a => a.Role));
        Names("parameter", gate.Parameters, manifest.Parameters.Keys);
        foreach (var name in gate.Parameters)
            if (string.IsNullOrWhiteSpace(manifest.Parameters.GetValueOrDefault(name))) checks.Add(new("parameter:" + name, CheckState.FAILED, "未填写"));
        if (manifest.Parameters.TryGetValue("rollbackVersion", out var rollback))
            Require("rollback-version", Digest().IsMatch(rollback) && rollback != candidate, "回滚版本须为另一份可隔离多校的构建摘要");

        if (gate.RequiresInstances)
        {
            Require("instances", manifest.Instances.Any(i => i.Kind == "api") && manifest.Instances.Any(i => i.Kind == "worker"), "实例清单须包含 api 与 worker");
            foreach (var instance in manifest.Instances)
                Require("instance:" + instance.Name, instance.Digest == candidate && Fresh(instance.ObservedAt), "版本不是候选版本或观察已过期");
            Require("instance-names", manifest.Instances.Select(i => i.Name).Distinct().Count() == manifest.Instances.Count, "实例重复");
        }

        foreach (var item in manifest.Evidence.Where(e => gate.Evidence.Contains(e.Id)).DistinctBy(e => e.Id))
            checks.Add(new("evidence:" + item.Id, State(item, out var detail), detail));
        foreach (var approval in manifest.Approvals.Where(a => gate.Approvals.Contains(a.Role)).DistinctBy(a => a.Role))
            checks.Add(new("approval:" + approval.Role, Signed(approval, out var detail), detail));
        checks.AddRange(facts);

        // 合成演练也必须真正执行每一项；未执行的项不能只算作“待真实环境”。
        var verdict = checks.Any(c => c.State == CheckState.FAILED) || synthetic && manifest.Evidence.Any(e => e.Result == EvidenceResult.Pending) ? RolloutVerdict.BLOCKED
            : synthetic ? RolloutVerdict.SYNTHETIC_ONLY_PENDING_REAL_ENVIRONMENT
            : checks.All(c => c.State == CheckState.PASSED) ? RolloutVerdict.READY_FOR_HUMAN_DECISION
            : RolloutVerdict.BLOCKED;
        return new RolloutReport(gate.Name, manifest.Environment, database, candidate, now, verdict, checks);

        void Require(string id, bool condition, string problem) => checks.Add(new(id, condition ? CheckState.PASSED : CheckState.FAILED, condition ? "" : problem));

        void Names(string kind, IReadOnlyList<string> expected, IEnumerable<string> actual)
        {
            var list = actual.ToList();
            foreach (var name in expected.Except(list)) checks.Add(new($"{kind}:{name}", CheckState.FAILED, "清单缺少该项"));
            foreach (var name in list.Except(expected)) checks.Add(new($"{kind}:{name}", CheckState.FAILED, "清单包含未知项"));
            foreach (var name in list.GroupBy(n => n).Where(g => g.Count() > 1)) checks.Add(new($"{kind}:{name.Key}", CheckState.FAILED, "清单重复该项"));
        }

        bool Fresh(DateTimeOffset at) => at <= now && now - at <= maximumAge;

        CheckState State(EvidenceItem item, out string detail)
        {
            detail = "";
            if (item.Result == EvidenceResult.Failed) { detail = "检查失败"; return CheckState.FAILED; }
            if (item.Result == EvidenceResult.Pending) { detail = "尚未执行"; return CheckState.PENDING_REAL_ENVIRONMENT; }
            if (item.CandidateDigest != candidate) { detail = "证据来自其他版本"; return CheckState.FAILED; }
            if (item.PerformedAt is not { } at || !Fresh(at)) { detail = "证据时间缺失、过期或在未来"; return CheckState.FAILED; }
            if (!Artifact(item, out detail)) return CheckState.FAILED;
            if (item.Source == EvidenceSource.Real && synthetic) { detail = "合成演练不能登记真实证据"; return CheckState.FAILED; }
            if (item.Source == EvidenceSource.Real) return CheckState.PASSED;
            detail = "仅有合成证据";
            return CheckState.PENDING_REAL_ENVIRONMENT;
        }

        CheckState Signed(EvidenceApproval approval, out string detail)
        {
            detail = "";
            if (approval.Decision == ApprovalDecision.Rejected) { detail = "负责人未同意"; return CheckState.FAILED; }
            if (approval.Decision == ApprovalDecision.Pending) { detail = "尚未签收"; return CheckState.PENDING_APPROVAL; }
            // 合成签收永远不能满足签收要求。
            if (approval.Source != EvidenceSource.Real) { detail = "合成签收不作数"; return CheckState.PENDING_APPROVAL; }
            if (synthetic) { detail = "合成演练不能登记真实签收"; return CheckState.FAILED; }
            if (approval.CandidateDigest != candidate) { detail = "签收对应其他版本"; return CheckState.FAILED; }
            if (approval.SignedAt is not { } at || !Fresh(at)) { detail = "签收时间缺失、过期或在未来"; return CheckState.FAILED; }
            if (string.IsNullOrWhiteSpace(approval.SignedBy) || string.IsNullOrWhiteSpace(approval.Reference)) { detail = "缺少签收人或记录号"; return CheckState.FAILED; }
            var latest = manifest.Evidence.Max(e => e.PerformedAt);
            if (latest > at) { detail = "签收早于最新证据，须重新签收"; return CheckState.PENDING_APPROVAL; }
            return CheckState.PASSED;
        }

        bool Artifact(EvidenceItem item, out string detail)
        {
            detail = "证据文件缺失、越界或内容不符";
            if (string.IsNullOrWhiteSpace(item.Artifact) || Path.IsPathRooted(item.Artifact) || item.Sha256 == null) return false;
            var root = Path.GetFullPath(directory) + Path.DirectorySeparatorChar;
            var file = Path.GetFullPath(Path.Combine(root, item.Artifact));
            if (!file.StartsWith(root, StringComparison.Ordinal) || !File.Exists(file) || SafePath.HasLink(file, root)) return false;
            using var stream = File.OpenRead(file);
            if (stream.Length == 0 || Convert.ToHexStringLower(SHA256.HashData(stream)) != item.Sha256) return false;
            detail = "";
            return true;
        }
    }
}

internal static class SafePath
{
    /// <summary>root 之下的任一层是符号链接。</summary>
    public static bool HasLink(string file, string root)
    {
        root = Path.TrimEndingDirectorySeparator(Path.GetFullPath(root));
        for (var path = Path.GetFullPath(file); path != null && path.Length > root.Length; path = Path.GetDirectoryName(path))
            if (new FileInfo(path).LinkTarget != null || new DirectoryInfo(path).LinkTarget != null) return true;
        return false;
    }
}
