using System.Text.Json.Nodes;
using MarketOurs.Data.Schools;
using MarketOurs.DataAPI.Services.Accounts;
using MarketOurs.DataAPI.Services.Schools;
using MarketOurs.DataAPI.Services.Storage;
using MarketOurs.Test.Integration.MultiSchoolM1;
using MarketOurs.Test.Integration.MultiSchoolM2;
using MarketOurs.WebAPI.Schools.Rollout;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;

namespace MarketOurs.Test.Integration.MultiSchoolM5M6;

/// <summary>V15–V19、V26、V31、V36 共用：从升级后的单校库参数化开校。</summary>
public abstract class PilotTestBase(Provider provider) : RolloutTestBase(provider)
{
    protected async Task<(int Code, List<string> Failed, JsonNode Report)> PilotCheckAsync(Pilot pilot, Action<JsonObject>? change = null, string environment = "Synthetic")
    {
        var manifest = await ManifestAsync("pilot", environment, PilotParameters(pilot));
        change?.Invoke(manifest);
        return await CheckAsync("pilot", manifest);
    }

    protected async Task<(int Code, List<string> Failed, JsonNode Report)> ActivationCheckAsync(Pilot pilot, string environment = "Synthetic", string gate = "activate",
        Dictionary<string, string>? parameters = null, Action<JsonObject>? change = null)
    {
        var manifest = await ManifestAsync(gate, environment, parameters ?? await ActivationParametersAsync(pilot));
        change?.Invoke(manifest);
        return await CheckAsync(gate, manifest);
    }
}

/// <summary>V15：开校锁默认关闭，解锁后才能创建 Draft；测试标识不能进入生产清单。</summary>
[TestFixture(Provider.Sqlite)]
[TestFixture(Provider.Postgres)]
[Category("Integration")]
public class MultiSchoolM5M6V15CreationLockTests(Provider provider) : PilotTestBase(provider)
{
    [Test]
    public async Task V15_CreationIsLockedByDefault_AndADraftAloneNeverPasses()
    {
        Assert.That(Environment.GetEnvironmentVariable(SchoolCreationGate.Variable), Is.Null);
        foreach (var reference in new[] { null, "", "   ", "short", "  a     " }) Assert.That(new SchoolCreationGate(reference).IsOpen, Is.False);
        Assert.That(SchoolCreationGate.FromEnvironment().IsOpen, Is.False, "a deployment without an approval reference stays locked");

        var platform = await Host.PlatformAsync(Admin);
        CreationLocked = true;
        await using (var locked = await Host.StartPeerAsync())
        {
            using var http = new HttpClient { BaseAddress = new Uri(AccountTestHost.Address(locked)) };
            var body = new { name = "参数化校区", slug = "campus-locked", template = "campus-v1", readPolicy = "MembersOnly", joinPolicy = "Invite" };
            var refused = await AccountTestHost.SendAsync(http, HttpMethod.Post, "/v2/platform/schools", platform, body, "locked");
            Assert.That(refused.Status, Is.EqualTo(409), refused.Text);
            Assert.That(refused.Json!.ToJsonString(new System.Text.Json.JsonSerializerOptions { Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping }), Does.Contain("开校尚未解锁"));
            Assert.That((await AccountTestHost.SendAsync(http, HttpMethod.Post, "/v2/platform/schools", await TokenAsync(A, Admin), body, "locked")).Status, Is.EqualTo(403), "authorization still comes first");
        }

        Assert.That(await CountAsync("\"schools\""), Is.EqualTo(1));
        Assert.That(await CountAsync("\"platform_operations\" WHERE \"IdempotencyKey\" = 'locked'"), Is.Zero);

        var pilot = await CreateDraftAsync();
        Assert.That((await Host.GetAsync("/v2/schools")).Text, Does.Not.Contain(pilot.Slug));
        Assert.That((await PilotCheckAsync(pilot)).Failed, Does.Contain("fact:provisioned").And.Contain("fact:six-tags").And.Contain("fact:principal"));
        Assert.That((await PilotCheckAsync(pilot, m => m["parameters"]!["schoolSlug"] = "campus-unknown")).Failed, Does.Contain("fact:school"));
        Assert.That((await PilotCheckAsync(pilot, m => m["parameters"]!["memberLimit"] = "51")).Failed, Does.Contain("fact:member-limit"));
        Assert.That((await PilotCheckAsync(pilot, m => m["parameters"]!["pilotEnd"] = DateTimeOffset.UtcNow.AddMinutes(-1).ToString("O"))).Failed, Does.Contain("fact:pilot-window"));
        Assert.That((await PilotCheckAsync(pilot, m => m["parameters"]!["supportChannel"] = "test@example.invalid", "Production")).Failed, Does.Contain("fact:real-parameters"));
    }
}

/// <summary>V16：存储中断保留 Draft 与重试位置；恢复后恰好六个独立标签且没有业务数据。</summary>
[TestFixture(Provider.Sqlite)]
[TestFixture(Provider.Postgres)]
[Category("Integration")]
public class MultiSchoolM5M6V16ProvisioningGateTests(Provider provider) : PilotTestBase(provider)
{
    [Test]
    public async Task V16_InterruptedInitialization_IsRetried_AndAnyBusinessRowBlocksThePilot()
    {
        var pilot = await CreateDraftAsync();
        var xauat = (await SchoolSnapshotAsync(AId)).Where(r => !r.StartsWith("audit_events")).ToList();
        Host.Storage.Broken = true;
        var failed = await InitializeAsync(pilot);
        Assert.That((failed.Str("status"), failed.Str("step")), Is.EqualTo(("Failed", "storage")), failed.Text);
        Assert.That((await PilotCheckAsync(pilot)).Failed, Does.Contain("fact:provisioned"));
        Host.Storage.Broken = false;
        Assert.That((await InitializeAsync(pilot)).Str("status"), Is.EqualTo("Ready"));
        Assert.That((await PilotCheckAsync(pilot)).Failed, Is.EqualTo(new[] { "fact:principal" }), "six tags and no business data, waiting for the administrator");
        Assert.That((await SchoolSnapshotAsync(AId)).Where(r => !r.StartsWith("audit_events")), Is.EqualTo(xauat));

        Assert.That((await AcceptAsync(pilot, await InvitePrincipalAsync(pilot), pilot.Principal)).Status, Is.EqualTo(200));
        var ready = await PilotCheckAsync(pilot);
        Assert.That((ready.Code, ready.Failed), Is.EqualTo((3, new List<string>())), ready.Report.ToJsonString());

        await Host.Database.ExecuteAsync($"UPDATE \"post_tags\" SET \"Name\" = 'x', \"NormalizedName\" = 'x' WHERE \"SchoolId\" = '{pilot.Id}' AND \"TemplateKey\" = 'life'");
        Assert.That((await PilotCheckAsync(pilot)).Failed, Is.EqualTo(new[] { "fact:six-tags" }));
        await Host.Database.ExecuteAsync($"UPDATE \"post_tags\" SET \"Name\" = '生活闲聊', \"NormalizedName\" = '生活闲聊' WHERE \"SchoolId\" = '{pilot.Id}' AND \"TemplateKey\" = 'life'");
        var columns = string.Join(", ", (await Host.Database.ColumnsAsync("sensitive_words")).Select(c => $"\"{c}\""));
        await Host.Database.ExecuteAsync($"INSERT INTO \"sensitive_words\" ({columns}) SELECT {columns.Replace("\"Id\"", Provider == Provider.Postgres ? "gen_random_uuid()" : "'22222222-2222-2222-2222-222222222222'").Replace("\"SchoolId\"", $"'{pilot.Id}'")} FROM \"sensitive_words\" LIMIT 1");
        Assert.That((await PilotCheckAsync(pilot)).Failed, Is.EqualTo(new[] { "fact:empty:sensitive_words" }), "copied xauat data is found");
    }
}

/// <summary>V17：只有批准清单中的负责人以定向邀请接任才满足门禁。</summary>
[TestFixture(Provider.Sqlite)]
[TestFixture(Provider.Postgres)]
[Category("Integration")]
public class MultiSchoolM5M6V17PrincipalGateTests(Provider provider) : PilotTestBase(provider)
{
    [Test]
    public async Task V17_OnlyTheApprovedPrincipal_SatisfiesTheGate()
    {
        var pilot = await CreateDraftAsync();
        Assert.That((await InitializeAsync(pilot)).Str("status"), Is.EqualTo("Ready"));
        var code = await InvitePrincipalAsync(pilot);
        Assert.That((await AcceptAsync(pilot, code, "someone-else@campus.localhost")).Status, Is.EqualTo(403));
        Assert.That((await AcceptAsync(pilot, code, AccountTestHost.Email(Member))).Status, Is.EqualTo(409), "a xauat account cannot take someone else's invitation");
        Assert.That((await PilotCheckAsync(pilot)).Failed, Is.EqualTo(new[] { "fact:principal" }), "sent is not accepted");
        Assert.That(await CountAsync("\"school_invites\" WHERE \"UsedCount\" > 0"), Is.Zero);

        Assert.That((await AcceptAsync(pilot, code, pilot.Principal)).Status, Is.EqualTo(200));
        var passed = await PilotCheckAsync(pilot);
        Assert.That((passed.Code, passed.Failed), Is.EqualTo((3, new List<string>())), passed.Report.ToJsonString());
        Assert.That(passed.Report.ToJsonString(), Does.Not.Contain(pilot.Principal), "the report does not repeat contact details");
        Assert.That((await PilotCheckAsync(pilot, m => m["parameters"]!["principalEmail"] = "another@campus.localhost")).Failed, Is.EqualTo(new[] { "fact:principal" }));
        Assert.That((await Host.PostAsync(pilot.Root + "/Auth/login", new { account = pilot.Principal, password = AccountTestHost.Password })).Status, Is.EqualTo(404), "ordinary sign-in stays closed in Draft");
        await Host.Database.ExecuteAsync($"UPDATE \"school_members\" SET \"Role\" = 'Member' WHERE \"SchoolId\" = '{pilot.Id}'");
        Assert.That((await PilotCheckAsync(pilot)).Failed, Is.EqualTo(new[] { "fact:principal", "fact:only-administrators" }));
    }
}

/// <summary>V18：门禁与状态机一致；检查本身不改变状态，私有存储未证明时不能开通。</summary>
[TestFixture(Provider.Sqlite)]
[TestFixture(Provider.Postgres)]
[Category("Integration")]
public class MultiSchoolM5M6V18LifecycleGateTests(Provider provider) : PilotTestBase(provider)
{
    [Test]
    public async Task V18_GatesFollowTheLifecycle_AndNeverChangeIt()
    {
        var pilot = await ReadyDraftAsync();
        Host.Storage.PrivateReady = false;
        Assert.That((await TransitionAsync(Platform, pilot.Id, "pilot")).Status, Is.EqualTo(409));
        Host.Storage.PrivateReady = true;
        Assert.That((await PilotCheckAsync(pilot)).Code, Is.EqualTo(3));
        await ExpectAsync("Draft", false, false);
        Assert.That((await TransitionAsync(Platform, pilot.Id, "pilot")).Status, Is.EqualTo(200));
        Assert.That((await PilotCheckAsync(pilot)).Failed, Is.EqualTo(new[] { "fact:status" }), "the pilot gate is only for a Draft");
        await ExpectAsync("Pilot", true, false);
        Assert.That((await TransitionAsync(Platform, pilot.Id, "suspend")).Status, Is.EqualTo(200));
        await ExpectAsync("Suspended", false, false);
        Assert.That((await TransitionAsync(Platform, pilot.Id, "resume")).Str("status"), Is.EqualTo("Pilot"));
        Assert.That((await TransitionAsync(Platform, pilot.Id, "activate", "synthetic-acceptance")).Str("status"), Is.EqualTo("Active"));
        await ExpectAsync("Active", false, true);

        async Task ExpectAsync(string status, bool activate, bool activated)
        {
            foreach (var (gate, allowed) in new[] { ("activate", activate), ("activated", activated) })
            {
                var result = await ActivationCheckAsync(pilot, gate: gate);
                Assert.That((result.Code, result.Failed), Is.EqualTo(allowed ? (3, new List<string>()) : (2, new List<string> { "fact:status" })), $"{status} {gate}");
            }

            Assert.That((await Host.GetAsync(pilot.Path, Platform)).Str("status"), Is.EqualTo(status), "a check never changes the school");
        }
    }
}

/// <summary>V19：内测前策略必须收紧；功能开关只影响本校，策略变化使原验收失效。</summary>
[TestFixture(Provider.Sqlite)]
[TestFixture(Provider.Postgres)]
[Category("Integration")]
public class MultiSchoolM5M6V19PolicyGateTests(Provider provider) : PilotTestBase(provider)
{
    [Test]
    public async Task V19_WidenedPolicies_BlockBothGates_AndSwitchesStayWithinTheSchool()
    {
        var pilot = await ReadyDraftAsync();
        await ConfigureAsync(Platform, pilot.Id, new JsonObject { ["joinPolicy"] = "Open" });
        Assert.That((await PilotCheckAsync(pilot)).Failed, Is.EqualTo(new[] { "fact:policy" }));
        await ConfigureAsync(Platform, pilot.Id, new JsonObject { ["joinPolicy"] = "Invite" });
        Assert.That((await TransitionAsync(Platform, pilot.Id, "pilot")).Status, Is.EqualTo(200));
        var accepted = await ActivationParametersAsync(pilot);
        Assert.That((await ActivationCheckAsync(pilot, parameters: accepted)).Code, Is.EqualTo(3));

        await ConfigureAsync(Platform, pilot.Id, new JsonObject { ["teacherReviewEnabled"] = false, ["hotListEnabled"] = false });
        var principal = await LoginAsync(pilot, pilot.Principal);
        Assert.That((await Host.GetAsync(pilot.Root + "/TeacherComment/courses", principal)).Status, Is.EqualTo(404));
        Assert.That((await Host.GetAsync(pilot.Root + "/Post/hot", principal)).Status, Is.EqualTo(404));
        Assert.That((await Host.GetAsync($"/v2/s/{A}/TeacherComment/courses")).Status, Is.EqualTo(200), "xauat is unaffected");
        Assert.That((await Host.GetAsync($"/v2/s/{A}/Post/hot")).Status, Is.EqualTo(200));
        Assert.That((await ActivationCheckAsync(pilot, parameters: accepted)).Failed, Is.EqualTo(new[] { "fact:policy-unchanged" }), "accepted settings no longer apply");

        await ConfigureAsync(Platform, pilot.Id, new JsonObject { ["joinPolicy"] = "Closed" });
        Assert.That((await Host.GetAsync(pilot.Root + "/Post", principal)).Status, Is.EqualTo(200), "existing members stay");
        Assert.That((await Host.PostAsync(pilot.Root + "/invitations", new { maxUses = 1, validDays = 1 }, principal)).Status, Is.EqualTo(403));
    }
}

/// <summary>V26：试点校私有文件只对本校可见；生产实现未配置私有存储时不能开通。</summary>
[TestFixture(Provider.Sqlite)]
[TestFixture(Provider.Postgres)]
[Category("Integration")]
public class MultiSchoolM5M6V26PrivateStorageGateTests(Provider provider) : PilotTestBase(provider)
{
    [Test]
    public async Task V26_PrivateFilesStayInside_AndUnprovenStorageBlocksThePilot()
    {
        async Task<PrivateStorageReadiness> VerifyAsync(IPrivateObjectStore store) => await new PrivateStorageProvisioner(store, NullLogger<PrivateStorageProvisioner>.Instance).VerifyPrivateAccessAsync("sch_probe", default);
        Assert.That((await VerifyAsync(new UnavailablePrivateObjectStore())).Ready, Is.False, "the default deployment cannot open a pilot");
        var environment = Host.Services.GetRequiredService<IWebHostEnvironment>();
        Assert.That((await VerifyAsync(new LocalPrivateObjectStore(new PrivateStorageConfig { LocalPath = Path.Combine(Host.ContentRoot, "wwwroot", "inside") }, environment))).Ready, Is.False);
        Assert.That((await VerifyAsync(Host.Services.GetRequiredService<IPrivateObjectStore>())).Ready, Is.True, "the synthetic local store is really probed");

        var pilot = await ReadyDraftAsync();
        var missing = await PilotCheckAsync(pilot, m => Item(m, "private-storage-verified")["result"] = "Pending");
        Assert.That((missing.Code, missing.Report["verdict"]!.GetValue<string>()), Is.EqualTo((2, "BLOCKED")), "an unexecuted check is not a synthetic pass");
        Assert.That(States(missing.Report, "PENDING_REAL_ENVIRONMENT"), Does.Contain("evidence:private-storage-verified"));

        Assert.That((await TransitionAsync(Platform, pilot.Id, "pilot")).Status, Is.EqualTo(200));
        var principal = await LoginAsync(pilot, pilot.Principal);
        var file = await UploadOneAsync(pilot.Slug, principal);
        var post = await Host.PostAsync(pilot.Root + "/Post", new { title = "t", content = "c", images = new[] { file } }, principal);
        Assert.That(post.Status, Is.EqualTo(200), post.Text);
        await DrainAsync();
        var xauat = await TokenAsync(A, Admin);
        foreach (var suffix in new[] { "", "?variant=thumbnail" })
        {
            var own = await FileAsync($"{pilot.Root}/File/{file}{suffix}", principal);
            Assert.That((own.Status, own.Headers.CacheControl!.NoStore, own.Headers.CacheControl.Public), Is.EqualTo((200, true, false)));
            foreach (var token in new[] { null, xauat }) Assert.That((await FileAsync($"{pilot.Root}/File/{file}{suffix}", token)).Status, Is.AnyOf(401, 403, 404));
        }

        foreach (var path in new[] { $"/v2/s/{A}/File/{file}", $"/File/{file}", $"/schools/{pilot.Id}/images/{file}.png", $"/private-storage/schools/{pilot.Id}/images/{file}.png" })
            foreach (var token in new[] { null, xauat, principal }) Assert.That((await FileAsync(path, token)).Status, Is.AnyOf(401, 403, 404), path);
    }
}

/// <summary>V31（服务端部分）：以 Web 与 Mobile 两种会话完成参数化开校到校内审核通知。客户端界面证据来自 M4，不在此重复。</summary>
[TestFixture(Provider.Sqlite)]
[TestFixture(Provider.Postgres)]
[Category("Integration")]
public class MultiSchoolM5M6V31SchoolFlowTests(Provider provider) : PilotTestBase(provider)
{
    [Test]
    public async Task V31_WebAndMobileSessions_CompleteTheSchoolFlow_WithinOneSchool()
    {
        var pilot = await OpenPilotAsync();
        var principal = await LoginAsync(pilot, pilot.Principal);
        var before = await SchoolSnapshotAsync(AId);
        var readerEmail = "reader@campus.localhost";
        await JoinAsync(pilot, principal, readerEmail);
        foreach (var device in new[] { "Web", "Mobile" })
        {
            var email = device.ToLowerInvariant() + "@campus.localhost";
            await JoinAsync(pilot, principal, email);
            var author = await LoginAsync(pilot, email, device);
            var reader = await LoginAsync(pilot, readerEmail, device);
            Assert.That((await Host.PutAsync(pilot.Root + "/Notification/device", new { provider = "jpush", token = "phone-" + device }, author)).Status, Is.EqualTo(200));
            foreach (var path in new[] { "/Report", "/Post/pending", "/admin/members" })
                Assert.That((await Host.GetAsync(pilot.Root + path, author)).Status, Is.EqualTo(403), path);
            Assert.That((await Host.GetAsync("/v2/platform/schools", principal)).Status, Is.EqualTo(403), "a school administrator has no platform access");

            var post = (await Host.PostAsync(pilot.Root + "/Post", new { title = "from " + device, content = "c" }, author)).Str("id")!;
            Assert.That((await Host.GetAsync($"{pilot.Root}/Post/{post}", reader)).Status, Is.EqualTo(404), "pending");
            Assert.That(Ids(await Host.GetAsync(pilot.Root + "/Post/pending", principal)), Does.Contain(post));
            await DrainAsync(); // 自动审核通过并通知作者
            Assert.That((await Host.GetAsync($"{pilot.Root}/Post/{post}", reader)).Status, Is.EqualTo(200));
            var comment = await Host.PostAsync(pilot.Root + "/Comment", new { postId = post, content = "hello" }, reader);
            Assert.That(comment.Status, Is.EqualTo(200), comment.Text);
            var report = await Host.PostAsync(pilot.Root + "/Report", new { targetType = 0, targetId = post, reason = 0 }, reader);
            Assert.That(report.Status, Is.EqualTo(200), report.Text);
            Assert.That(Ids(await Host.GetAsync(pilot.Root + "/Report", principal)), Does.Contain(report.Str("id")));
            Assert.That((await Host.PutAsync($"{pilot.Root}/Report/{report.Str("id")}/status", new { status = 1 }, principal)).Status, Is.EqualTo(200));
            // 审核员撤审与恢复立即生效；人工审核沿用原行为，不另发通知。
            foreach (var (approved, status) in new[] { (false, 404), (true, 200) })
            {
                Assert.That((await Host.PutAsync($"{pilot.Root}/Post/{post}/review", new { approved }, principal)).Status, Is.EqualTo(200));
                Assert.That((await Host.GetAsync($"{pilot.Root}/Post/{post}", reader)).Status, Is.EqualTo(status));
            }

            await DrainAsync();
            var mine = Items(await Host.GetAsync(pilot.Root + "/Notification", author)).Where(n => n["targetId"]?.GetValue<string>() == post).ToList();
            Assert.That(mine.Select(n => n["params"]?["$type"]?.GetValue<string>()), Does.Contain("review").And.Contain("postReply"));
            Assert.That(Push.Sent.Where(p => p.PushToken == "phone-" + device).Select(p => p.Data!["schoolSlug"]).Distinct(), Is.EqualTo(new[] { pilot.Slug }));
        }

        Assert.That(await SchoolSnapshotAsync(AId), Is.EqualTo(before), "xauat is untouched");
        Assert.That(Push.Sent.Select(p => p.Data!["schoolSlug"]).Distinct(), Is.EqualTo(new[] { pilot.Slug }));
        Assert.That((await ActivationCheckAsync(pilot)).Code, Is.EqualTo(3));
    }
}

/// <summary>
/// V36：缺少任何一方签收都不能启用；合成签收永远不作数。用例中的“真实”签收只为验证判定逻辑，
/// 写在临时目录并随用例删除，不是任何负责人的实际确认。
/// </summary>
[TestFixture(Provider.Sqlite)]
[TestFixture(Provider.Postgres)]
[Category("Integration")]
public class MultiSchoolM5M6V36AcceptanceTests(Provider provider) : PilotTestBase(provider)
{
    private static readonly string[] Roles = ["xauat-principal", "school-principal", "platform-operator", "incident-owner"];

    [Test]
    public async Task V36_Activation_RequiresEverySignature_AndKeepsTheAcceptedPolicies()
    {
        var pilot = await OpenPilotAsync();
        var accepted = await ActivationParametersAsync(pilot);
        var synthetic = await ActivationCheckAsync(pilot, parameters: accepted, change: m =>
        {
            foreach (var role in Roles)
            {
                var approval = Approval(m, role);
                (approval["decision"], approval["source"], approval["signedBy"], approval["signedAt"], approval["candidateDigest"], approval["reference"]) =
                    ("Approved", "Synthetic", "synthetic", DateTimeOffset.UtcNow, Candidate, "synthetic");
            }
        });
        Assert.That((synthetic.Code, synthetic.Report["verdict"]!.GetValue<string>()), Is.EqualTo((3, "SYNTHETIC_ONLY_PENDING_REAL_ENVIRONMENT")));
        Assert.That(States(synthetic.Report, "PENDING_APPROVAL"), Is.EquivalentTo(Roles.Select(r => "approval:" + r)), "a synthetic signature is never accepted");

        foreach (var (name, change, state) in new (string, Action<JsonNode>, string)[]
                 {
                     ("pending", a => a["decision"] = "Pending", "PENDING_APPROVAL"), ("synthetic", a => a["source"] = "Synthetic", "PENDING_APPROVAL"),
                     ("rejected", a => a["decision"] = "Rejected", "FAILED"), ("anonymous", a => a["signedBy"] = "", "FAILED"), ("no record", a => a["reference"] = null, "FAILED"),
                     ("other build", a => a["candidateDigest"] = RollbackVersion, "FAILED"), ("future", a => a["signedAt"] = DateTimeOffset.UtcNow.AddDays(1), "FAILED"),
                     ("signed before the evidence", a => a["signedAt"] = DateTimeOffset.UtcNow.AddHours(-1), "PENDING_APPROVAL")
                 })
            foreach (var role in name == "pending" ? Roles : ["school-principal"])
            {
                var result = await ActivationCheckAsync(pilot, "Production", parameters: accepted, change: m => change(Approval(m, role)));
                Assert.That((result.Code, States(result.Report, state)), Is.EqualTo((2, new List<string> { "approval:" + role })), $"{name} {role}");
            }

        foreach (var id in new[] { "V36", "web-flow", "flutter-flow", "xauat-regression", "no-cross-school-access", "no-misdelivery" })
            Assert.That((await ActivationCheckAsync(pilot, "Production", parameters: accepted, change: m => Item(m, id)["result"] = "Pending")).Code, Is.EqualTo(2), id);

        // 齐备时也只交人工决定，学校仍是 Pilot。
        var complete = await ActivationCheckAsync(pilot, "Production", parameters: accepted);
        Assert.That((complete.Code, complete.Report["verdict"]!.GetValue<string>()), Is.EqualTo((0, "READY_FOR_HUMAN_DECISION")), complete.Report.ToJsonString());
        Assert.That((await Host.GetAsync(pilot.Path, Platform)).Str("status"), Is.EqualTo("Pilot"));

        // 正式启用只由平台流程执行，且不放宽可见范围与邀请策略；之后若被放宽，核对会失败。
        var active = await TransitionAsync(Platform, pilot.Id, "activate", "synthetic-acceptance");
        Assert.That((active.Str("status"), active.Str("readPolicy"), active.Str("joinPolicy")), Is.EqualTo(("Active", "MembersOnly", "Invite")));
        Assert.That((await Host.GetAsync(pilot.Root + "/Post")).Status, Is.EqualTo(401));
        Assert.That((await ActivationCheckAsync(pilot, gate: "activated", parameters: accepted)).Code, Is.EqualTo(3));
        await ConfigureAsync(Platform, pilot.Id, new JsonObject { ["readPolicy"] = "Public" });
        Assert.That((await ActivationCheckAsync(pilot, gate: "activated", parameters: accepted)).Failed, Is.EqualTo(new[] { "fact:policy-unchanged" }));
    }
}
