using System.Text;
using System.Text.Json.Nodes;
using MarketOurs.Data.DataModels;
using MarketOurs.Data.Schools;
using MarketOurs.DataAPI.Services;
using MarketOurs.DataAPI.Services.Background;
using MarketOurs.Test.Integration.MultiSchoolM1;
using MarketOurs.Test.Integration.MultiSchoolM2;
using MarketOurs.Test.MultiSchool;
using MarketOurs.WebAPI.Schools.Rollout;
using Microsoft.Extensions.DependencyInjection;
using Prometheus;

namespace MarketOurs.Test.Integration.MultiSchoolM5M6;

/// <summary>V02：迁移前门禁。旧库只被读取；备份恢复、停写、清单任何一项缺失或不实都阻止。</summary>
[TestFixture(Provider.Sqlite)]
[TestFixture(Provider.Postgres)]
[Category("Integration")]
public class MultiSchoolM5M6V02PrepareGateTests(Provider provider) : RolloutTestBase(provider)
{
    protected override Task<SchoolDatabase?> CreateDatabaseAsync() => Task.FromResult<SchoolDatabase?>(null);

    private static Dictionary<string, string> Parameters() => new() { ["platformAdmins"] = Admin, ["rollbackVersion"] = RollbackVersion, ["maintenanceWindow"] = "参数化停写窗口" };

    [Test]
    public async Task V02_Prepare_FailsClosed_OnEveryMissingOrUntrustworthyRecord()
    {
        await using var database = await SchoolDatabase.CreateLegacyAsync(Provider);
        var columns = await database.LegacyColumnsAsync();
        var before = await database.DumpAsync(columns);

        // 空白清单必然被阻止；齐备时也只是可交人工决定。
        var blank = await ManifestAsync(database, "prepare", "Production", Parameters());
        foreach (var item in blank["evidence"]!.AsArray()) item!["result"] = "Pending";
        foreach (var item in blank["approvals"]!.AsArray()) item!["decision"] = "Pending";
        var pending = await CheckAsync(database, "prepare", blank);
        Assert.That((pending.Code, pending.Report["verdict"]!.GetValue<string>()), Is.EqualTo((2, "BLOCKED")));
        Assert.That(States(pending.Report, "PENDING_REAL_ENVIRONMENT"), Does.Contain("evidence:full-acceptance-V01-V35").And.Contain("evidence:backup-restored"));
        Assert.That(States(pending.Report, "PENDING_APPROVAL"), Is.EquivalentTo(new[] { "approval:data-owner", "approval:release-owner" }));
        var complete = await CheckAsync(database, "prepare", await ManifestAsync(database, "prepare", "Production", Parameters()));
        Assert.That((complete.Code, complete.Report["verdict"]!.GetValue<string>()), Is.EqualTo((0, "READY_FOR_HUMAN_DECISION")), complete.Report.ToJsonString());

        foreach (var (name, change, expected) in new (string, Action<JsonObject>, string)[]
                 {
                     ("failed", m => Item(m, "backup-restored")["result"] = "Failed", "evidence:backup-restored"),
                     ("altered artifact", m => Item(m, "backup-restored")["sha256"] = new string('0', 64), "evidence:backup-restored"),
                     ("missing artifact", m => Item(m, "backup-restored")["artifact"] = "absent.txt", "evidence:backup-restored"),
                     ("escaping artifact", m => Item(m, "backup-restored")["artifact"] = "../backup-restored.txt", "evidence:backup-restored"),
                     ("stale", m => Item(m, "writers-stopped")["performedAt"] = DateTimeOffset.UtcNow.AddDays(-8), "evidence:writers-stopped"),
                     ("future", m => Item(m, "writers-stopped")["performedAt"] = DateTimeOffset.UtcNow.AddHours(1), "evidence:writers-stopped"),
                     ("other build", m => Item(m, "writers-stopped")["candidateDigest"] = RollbackVersion, "evidence:writers-stopped"),
                     ("removed", m => m["evidence"]!.AsArray().Remove(Item(m, "rehearsal-report")), "evidence:rehearsal-report"),
                     ("duplicate", m => m["evidence"]!.AsArray().Add(Item(m, "rehearsal-report").DeepClone()), "evidence:rehearsal-report"),
                     ("unknown", m => { var extra = Item(m, "rehearsal-report").DeepClone(); extra["id"] = "invented"; m["evidence"]!.AsArray().Add(extra); }, "evidence:invented"),
                     ("other database", m => m["database"] = "another", "database"),
                     ("blank parameter", m => m["parameters"]!["maintenanceWindow"] = " ", "parameter:maintenanceWindow"),
                     ("rollback equals candidate", m => m["parameters"]!["rollbackVersion"] = Candidate, "rollback-version")
                 })
        {
            var manifest = await ManifestAsync(database, "prepare", "Production", Parameters());
            change(manifest);
            var result = await CheckAsync(database, "prepare", manifest);
            Assert.That((result.Code, result.Failed), Is.EqualTo((2, new List<string> { expected })), name);
        }

        var synthetic = await ManifestAsync(database, "prepare", "Production", Parameters());
        Item(synthetic, "backup-restored")["source"] = "Synthetic";
        var only = await CheckAsync(database, "prepare", synthetic);
        Assert.That((only.Code, States(only.Report, "PENDING_REAL_ENVIRONMENT")), Is.EqualTo((2, new List<string> { "evidence:backup-restored" })), "synthetic evidence never satisfies production");

        // 结构不明的清单直接失败，不做宽松解析。
        var malformed = await ManifestAsync(database, "prepare", "Production", Parameters());
        malformed["override"] = true;
        Assert.ThrowsAsync<AssertionException>(() => CheckAsync(database, "prepare", malformed));

        Assert.That(SchoolDatabase.Difference(before, await database.DumpAsync(columns)), Is.Empty);
        Assert.That(await database.CountAsync("SELECT COUNT(*) FROM \"__EFMigrationsHistory\""), Is.EqualTo(24), "checks never migrate");
        using var target = new CommandTarget(Provider, database.ConnectionString);
        var readOnly = Provider == Provider.Sqlite ? RolloutDatabase.Sqlite(target.Args[1], true) : RolloutDatabase.Postgres(database.ConnectionString, true);
        Assert.CatchAsync(() => readOnly.ExecuteAsync("DELETE FROM \"posts\""), "the database itself refuses writes from a check");
        Assert.That((await CheckAsync("prepare", await ManifestAsync("prepare", "Production", Parameters()))).Failed, Does.Contain("fact:schema").And.Contain("fact:single-school"));
    }

    /// <summary>命令在加载 .env 与构建 Web 应用之前分派并返回；帮助与错误参数不接触数据库。</summary>
    [Test]
    public async Task V02_Command_IsDispatchedBeforeAnyConfiguration_AndRejectsUnclearTargets()
    {
        var root = new DirectoryInfo(TestContext.CurrentContext.TestDirectory);
        while (!Directory.Exists(Path.Combine(root!.FullName, "MarketOurs.DataAPI"))) root = root.Parent;
        var program = await File.ReadAllTextAsync(Path.Combine(root.FullName, "MarketOurs.WebAPI", "Program.cs"));
        var dispatch = program.IndexOf("SchoolRolloutCommand.RunAsync", StringComparison.Ordinal);
        Assert.That(dispatch, Is.Positive.And.LessThan(program.IndexOf("DotNetEnv.Env.Load", StringComparison.Ordinal)).And.LessThan(program.IndexOf("WebApplication.CreateBuilder", StringComparison.Ordinal)));

        using var target = Target();
        foreach (var args in new string[][]
                 {
                     [], ["activate"], ["check"], ["check", "unknown", .. target.Args], ["check", "cutover", .. target.Args], ["rollback", "--target", "isolated"],
                     ["rollback", .. target.Args[..2], "--target", "isolated"], ["rollback", .. target.Args[..2], "--confirm", "other", "--target", "isolated"],
                     ["rollback", .. target.Args, "--target", "isolated", "--force", "true"]
                 })
        {
            var output = new StringWriter();
            Assert.That(await MarketOurs.WebAPI.Schools.SchoolRolloutCommand.RunAsync(args, output), Is.EqualTo(1), string.Join(' ', args));
            Assert.That(output.ToString(), Does.StartWith("FAILED ").And.Not.Contain("Password="));
        }
    }
}

/// <summary>V04：切换完成门禁。归属、对账、平台管理员、实例版本与唯一学校。</summary>
[TestFixture(Provider.Sqlite)]
[TestFixture(Provider.Postgres)]
[Category("Integration")]
public class MultiSchoolM5M6V04CutoverGateTests(Provider provider) : RolloutTestBase(provider)
{
    [Test]
    public async Task V04_Cutover_PassesOnlyForAReconciledSingleSchool_WithEveryInstanceUpgraded()
    {
        var database = Host.Database;
        foreach (var table in SyntheticLegacyBaseline.ExpectedLegacyTables.Where(t => t != "users"))
            Assert.That(await database.QueryAsync($"SELECT DISTINCT \"SchoolId\" FROM \"{table}\""), Is.EqualTo(new[] { XauatSchool.Id }), table);
        Assert.That(await CountAsync("\"school_members\""), Is.EqualTo(6));

        foreach (var (name, change, expected) in new (string, Action<JsonObject>, string)[]
                 {
                     ("old instance", m => m["instances"]![1]!["digest"] = RollbackVersion, "instance:worker-1"),
                     ("no worker", m => m["instances"]!.AsArray().RemoveAt(1), "instances"),
                     ("stale observation", m => m["instances"]![0]!["observedAt"] = DateTimeOffset.UtcNow.AddDays(-8), "instance:api-1"),
                     ("extra administrator", m => m["parameters"]!["platformAdmins"] = Admin + "," + Member, "fact:platform-admins"),
                     ("undeclared administrator", m => m["parameters"]!["platformAdmins"] = Member, "fact:platform-admins"),
                     ("marked as production", m => m["environment"] = "Production", "fact:environment"),
                     ("claims real evidence", m => Item(m, "V04")["source"] = "Real", "evidence:V04")
                 })
        {
            var manifest = await ManifestAsync("cutover", "Synthetic", CutoverParameters());
            change(manifest);
            Assert.That((await CheckAsync("cutover", manifest)).Failed, Does.Contain(expected), name);
        }

        // 已连接的旧实例会被发现（SQLite 无法列出其他进程的连接，依赖实例清单）。
        if (Provider == Provider.Postgres)
        {
            await using var writer = await database.OpenAsync();
            Assert.That((await CheckAsync("cutover", await ManifestAsync("cutover", "Synthetic", CutoverParameters()))).Failed, Does.Contain("fact:writers"));
        }

        await database.ExecuteAsync("UPDATE \"school_reconciliation_reports\" SET \"Passed\" = (1 = 0)");
        Assert.That((await CheckAsync("cutover", await ManifestAsync("cutover", "Synthetic", CutoverParameters()))).Failed, Does.Contain("fact:reconciled"));
        await database.ExecuteAsync("UPDATE \"school_reconciliation_reports\" SET \"Passed\" = (1 = 1)");
        // 只要出现第二校（含 Draft），单校切换检查即不再成立。
        var columns = string.Join(", ", (await database.ColumnsAsync("schools")).Select(c => $"\"{c}\""));
        await database.ExecuteAsync($"INSERT INTO \"schools\" ({columns}) SELECT {columns.Replace("\"Id\"", "'sch_second'").Replace("\"Slug\"", "'second'").Replace("\"Status\"", "'Draft'")} FROM \"schools\"");
        Assert.That((await CheckAsync("cutover", await ManifestAsync("cutover", "Synthetic", CutoverParameters()))).Failed, Does.Contain("fact:single-school"));
        await database.ExecuteAsync("DELETE FROM \"schools\" WHERE \"Id\" = 'sch_second'");

        var complete = await ManifestAsync("cutover", "Synthetic", CutoverParameters());
        await CommandTarget.StopInstancesAsync(database);
        var synthetic = await CheckAsync("cutover", complete);
        Assert.That((synthetic.Code, synthetic.Failed, synthetic.Report["verdict"]!.GetValue<string>()), Is.EqualTo((3, new List<string>(), "SYNTHETIC_ONLY_PENDING_REAL_ENVIRONMENT")), synthetic.Report.ToJsonString());
        Assert.That(States(synthetic.Report, "PENDING_REAL_ENVIRONMENT"), Does.Contain("evidence:V04").And.Contain("evidence:V35"));
        Assert.That(States(synthetic.Report, "PENDING_APPROVAL"), Has.Count.EqualTo(2));
    }
}

/// <summary>V05：中断的回填、未排空的旧队列与晚到写入都不能放行；切换后全量回填永久关闭。</summary>
[TestFixture(Provider.Sqlite)]
[TestFixture(Provider.Postgres)]
[Category("Integration")]
public class MultiSchoolM5M6V05DrainTests(Provider provider) : RolloutTestBase(provider)
{
    [Test]
    public async Task V05_InterruptedBackfill_AndLateWrites_BlockTheCutover()
    {
        await using var database = await SchoolDatabase.CreateLegacyAsync(Provider);
        using var target = new CommandTarget(Provider, database.ConnectionString);
        Assert.That((await target.MigrateAsync("expand")).Code, Is.Zero);
        Assert.ThrowsAsync<OperationCanceledException>(() => database.Backfill().RunAsync(new SchoolBackfillOptions("v05", 1)
        {
            AfterChunk = (step, _) => step == "posts" ? throw new OperationCanceledException("synthetic") : Task.CompletedTask
        }));
        Assert.That((await CheckAsync(database, "cutover", await ManifestAsync(database, "cutover", "Synthetic", CutoverParameters()))).Failed, Does.Contain("fact:schema"));
        Assert.That((await target.MigrateAsync("tighten")).Code, Is.EqualTo(1));

        // 续跑、对账后又有写入：收紧拒绝；补差并重新对账后才完成，两份报告都保留。
        Assert.That((await target.MigrateAsync("backfill", "--batch", "v05")).Code, Is.Zero);
        Assert.That((await target.MigrateAsync("reconcile", "--batch", "v05")).Code, Is.Zero);
        await database.ExecuteAsync($"UPDATE \"posts\" SET \"Title\" = 'late' WHERE \"Id\" = '{SyntheticLegacyBaseline.PostApproved1Id}'");
        Assert.That((await target.MigrateAsync("tighten")).Code, Is.EqualTo(1));
        Assert.That((await target.MigrateAsync("backfill", "--batch", "v05")).Code, Is.Zero);
        Assert.That((await target.MigrateAsync("reconcile", "--batch", "v05")).Code, Is.Zero);
        Assert.That((await target.MigrateAsync("tighten")).Code, Is.Zero);
        Assert.That(await database.QueryAsync("SELECT \"RunNumber\" FROM \"school_reconciliation_reports\" ORDER BY \"RunNumber\""), Is.EqualTo(new[] { "1", "2" }));
        Assert.That(await database.QueryAsync($"SELECT \"Title\", \"SchoolId\" FROM \"posts\" WHERE \"Id\" = '{SyntheticLegacyBaseline.PostApproved1Id}'"), Is.EqualTo(new[] { "late | " + XauatSchool.Id }));
        Assert.That((await target.MigrateAsync("backfill", "--batch", "v05")).Code, Is.EqualTo(1), "the full backfill is closed for good");
    }

    [Test]
    public async Task V05_PendingWork_MustBeDrainedBeforeTheCutoverCompletes()
    {
        var token = await TokenAsync(A, Member);
        var post = await Host.PostAsync($"/v2/s/{A}/Post", new { title = "queued", content = "c" }, token);
        Assert.That(post.Status, Is.EqualTo(200), post.Text);
        Assert.That((await CheckAsync("cutover", await ManifestAsync("cutover", "Synthetic", CutoverParameters()))).Failed, Does.Contain("fact:events-drained"));
        await DrainAsync();
        Assert.That(await CountAsync($"\"posts\" WHERE \"Id\" = '{post.Str("id")}' AND \"IsReview\""), Is.EqualTo(1));
        var manifest = await ManifestAsync("cutover", "Synthetic", CutoverParameters());
        await CommandTarget.StopInstancesAsync(Host.Database);
        Assert.That((await CheckAsync("cutover", manifest)).Code, Is.EqualTo(3));
    }
}

/// <summary>首校观察共用：在升级后的单校库上生成一次真实热榜，日期由用例给出，不等待真实时间。</summary>
public abstract class ObservationTestBase(Provider provider) : RolloutTestBase(provider)
{
    protected static Dictionary<string, string> ObserveParameters(string? day = null, string count = "0", double hours = 25) => new()
    {
        ["cutoverAt"] = DateTimeOffset.UtcNow.AddHours(-hours).ToString("O"), ["hotListDate"] = day ?? DateTime.UtcNow.ToString("yyyyMMdd"),
        ["rollbackVersion"] = RollbackVersion, ["legacyRequestCount"] = count
    };

    protected async Task HotListAsync()
    {
        await Host.Database.ExecuteAsync("UPDATE \"posts\" SET \"CreatedAt\" = CURRENT_TIMESTAMP");
        using var scheduler = ActivatorUtilities.CreateInstance<SchoolHotListScheduler>(Host.Services);
        await scheduler.ScheduleAsync(DateOnly.FromDateTime(DateTime.UtcNow));
    }

    protected async Task<(int Code, List<string> Failed, JsonNode Report)> ObserveAsync(Dictionary<string, string>? parameters = null) =>
        await CheckAsync("observe", await ManifestAsync("observe", "Synthetic", parameters ?? ObserveParameters()));
}

/// <summary>V28：观察门禁要求切换后有一次完整结束的热榜，且同日只投递一次。</summary>
[TestFixture(Provider.Sqlite)]
[TestFixture(Provider.Postgres)]
[Category("Integration")]
public class MultiSchoolM5M6V28ObservationTests(Provider provider) : ObservationTestBase(provider)
{
    [Test]
    public async Task V28_Observation_RequiresOneCompletedHotListCycle()
    {
        var token = await TokenAsync(A, Member);
        Assert.That((await Host.PutAsync($"/v2/s/{A}/Notification/device", new { provider = "jpush", token = "phone-a" }, token)).Status, Is.EqualTo(200));
        Assert.That((await ObserveAsync()).Failed, Is.EqualTo(new[] { "fact:hot-list-cycle" }));
        await HotListAsync();
        Assert.That((await ObserveAsync()).Failed, Is.EqualTo(new[] { "fact:hot-list-cycle" }), "scheduled but not delivered");
        await DrainAsync();
        await HotListAsync(); // 同日重复触发
        await DrainAsync();
        var hot = Push.Sent.Where(p => p.Data!["type"] == "HotList").ToList();
        Assert.That(hot.Select(p => (p.PushToken, p.Data!["schoolSlug"])), Is.EqualTo(new[] { ("phone-a", A) }));

        var observed = await ObserveAsync();
        Assert.That((observed.Code, observed.Failed), Is.EqualTo((3, new List<string>())), observed.Report.ToJsonString());
        Assert.That((await ObserveAsync(ObserveParameters(DateTime.UtcNow.AddDays(-3).ToString("yyyyMMdd")))).Failed, Is.EqualTo(new[] { "fact:hot-list-cycle" }), "a list from before the cutover does not count");
        Assert.That((await ObserveAsync(ObserveParameters(hours: 2))).Failed, Does.Contain("fact:observation-window"));
    }
}

/// <summary>V30：首校观察期间的失败事件与告警阻止解锁，处置后才放行。</summary>
[TestFixture(Provider.Sqlite)]
[TestFixture(Provider.Postgres)]
[Category("Integration")]
public class MultiSchoolM5M6V30ObservationTests(Provider provider) : ObservationTestBase(provider)
{
    [Test]
    public async Task V30_DeliveryFailures_BlockObservationAndActivation_UntilHandled()
    {
        Platform = await Host.PlatformAsync(Admin);
        var token = await TokenAsync(A, Member);
        await Host.PutAsync($"/v2/s/{A}/Notification/device", new { provider = "jpush", token = "phone-a" }, token);
        Push.Fault = _ => new PushSendException("synthetic", false);
        await HotListAsync();
        await DrainAsync();
        var report = await Host.GetAsync($"/v2/platform/schools/{AId}/status-report", Platform);
        Assert.That(report.Data["alerts"]!.AsArray().Select(a => a!["kind"]!.GetValue<string>()), Is.EqualTo(new[] { "events-failed" }), report.Text);
        Assert.That((await ObserveAsync()).Failed, Is.EqualTo(new[] { "fact:events:" + AId }));
        Assert.That((await ObserveAsync(ObserveParameters(count: "-1"))).Failed, Does.Contain("fact:legacy-traffic"));

        // 确认未交接后重排，恢复通道，告警消失。
        Push.Fault = _ => null;
        await Host.Database.ExecuteAsync("UPDATE \"school_events\" SET \"HandedOffAt\" = NULL WHERE \"Status\" = 'Failed'");
        Assert.That((await Host.PostAsync($"/v2/platform/schools/{AId}/events/requeue", new { reason = "synthetic" }, Platform, "requeue")).Status, Is.EqualTo(200));
        await DrainAsync();
        Assert.That((await Host.GetAsync($"/v2/platform/schools/{AId}/status-report", Platform)).Data["alerts"]!.AsArray(), Is.Empty);
        Assert.That((await ObserveAsync()).Code, Is.EqualTo(3));

        // 第二校内测中的失败只计在该校，同样阻止正式启用。
        var pilot = await OpenPilotAsync();
        var principal = await LoginAsync(pilot, pilot.Principal);
        await Host.PutAsync(pilot.Root + "/Notification/device", new { provider = "jpush", token = "phone-b" }, principal);
        Push.Fault = _ => new PushSendException("synthetic", false);
        Assert.That((await Host.PostAsync(pilot.Root + "/Post", new { title = "t", content = "c" }, principal)).Status, Is.EqualTo(200));
        await DrainAsync();
        var parameters = await ActivationParametersAsync(pilot);
        Assert.That((await CheckAsync("activate", await ManifestAsync("activate", "Synthetic", parameters))).Failed, Is.EqualTo(new[] { "fact:events:" + pilot.Id }));
        Assert.That((await Host.GetAsync($"/v2/platform/schools/{AId}/status-report", Platform)).Data["alerts"]!.AsArray(), Is.Empty);
    }
}

/// <summary>V34：升级后的旧入口保持原 ID 与字段，只到达 xauat；旧入口用量可从指标读取。</summary>
[TestFixture(Provider.Sqlite)]
[TestFixture(Provider.Postgres)]
[Category("Integration")]
public class MultiSchoolM5M6V34LegacyEntryTests(Provider provider) : ObservationTestBase(provider)
{
    [Test]
    public async Task V34_LegacyClients_KeepWorkingForXauat_AndNeverReachTheSecondSchool()
    {
        var before = await LegacyRequestsAsync();
        var login = await Host.PostAsync("/Auth/login", new { account = AccountTestHost.Email(Member), password = AccountTestHost.Password });
        Assert.That(login.Status, Is.EqualTo(200), login.Text);
        var shared = await Host.GetAsync("/Post/" + SyntheticLegacyBaseline.PostApproved1Id);
        Assert.That((shared.Status, shared.Str("id"), shared.Str("userId")), Is.EqualTo((200, SyntheticLegacyBaseline.PostApproved1Id, Member)), shared.Text);
        Assert.That((await Host.GetAsync($"/Post/{SyntheticLegacyBaseline.PostApproved1Id}/comments")).Status, Is.EqualTo(200));
        Assert.That((await Host.GetAsync("/User/public/" + Member)).Str("id"), Is.EqualTo(Member), "public profiles keep the original id");
        Assert.That(await LegacyRequestsAsync() - before, Is.GreaterThanOrEqualTo(3), "legacy usage is measurable per school");

        var pilot = await OpenPilotAsync();
        var principal = await LoginAsync(pilot, pilot.Principal);
        var post = await Host.PostAsync(pilot.Root + "/Post", new { title = "secret of the second school", content = "c" }, principal);
        await DrainAsync();
        Assert.That((await Host.GetAsync(pilot.Root + "/Post/" + post.Str("id"), principal)).Status, Is.EqualTo(200));
        foreach (var token in new[] { null, login.Pair.Access, principal })
        {
            Assert.That((await Host.GetAsync("/Post/" + post.Str("id"), token)).Status, Is.AnyOf(401, 403, 404));
            Assert.That((await Host.GetAsync("/Post?pageIndex=1&pageSize=50&slug=" + pilot.Slug, token)).Text, Does.Not.Contain("secret of the second school"));
        }

        // 旧登录入口不为第二校账号签发会话；旧校令牌不能用于新校。
        var foreign = await Host.PostAsync("/Auth/login", new { account = pilot.Principal, password = AccountTestHost.Password });
        Assert.That(foreign.Status, Is.Not.EqualTo(200), foreign.Text);
        Assert.That((await Host.GetAsync(pilot.Root + "/Post", login.Pair.Access)).Status, Is.AnyOf(401, 403));
        // 旧字段清理不得随启用执行。
        var parameters = await ActivationParametersAsync(pilot);
        parameters["legacyRequestCount"] = "3";
        parameters["legacyFieldCleanup"] = "with-activation";
        Assert.That((await CheckAsync("activate", await ManifestAsync("activate", "Synthetic", parameters))).Failed, Is.EqualTo(new[] { "fact:legacy-cleanup" }));
        // 第二校出现后，首校门禁不能再用来证明单校状态。
        Assert.That((await ObserveAsync()).Failed, Does.Contain("fact:single-school"));
    }

    /// <summary>旧控制器名称不带 School 前缀，按动作标签即可统计。</summary>
    private static async Task<double> LegacyRequestsAsync()
    {
        using var stream = new MemoryStream();
        await Metrics.DefaultRegistry.CollectAndExportAsTextAsync(stream);
        return Encoding.UTF8.GetString(stream.ToArray()).Split('\n')
            .Where(l => l.StartsWith("marketours_school_requests_total{") && l.Contains($"school=\"{XauatSchool.Id}\"") && !l.Contains("action=\"School"))
            .Sum(l => double.Parse(l[(l.LastIndexOf(' ') + 1)..], System.Globalization.CultureInfo.InvariantCulture));
    }
}
