using System.Text.Json.Nodes;
using MarketOurs.Data.DataModels;
using MarketOurs.Data.Schools;
using MarketOurs.DataAPI.Services;
using MarketOurs.DataAPI.Services.Schools;
using MarketOurs.Test.Integration.MultiSchoolM1;
using MarketOurs.Test.Integration.MultiSchoolM2;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace MarketOurs.Test.Integration.UnifiedReview;

[TestFixture(Provider.Sqlite)]
[TestFixture(Provider.Postgres)]
[Category("Integration")]
public class UnifiedReviewF04LegacyEmailTests(Provider provider) : UnifiedReviewBase(provider)
{
    [Test]
    public async Task F04_LegacyRegistration_WithUppercaseEmail_Succeeds_AndEverySpellingSignsIn()
    {
        const string account = "Foo@Example.invalid";
        var registered = await Host.PostAsync("/Auth/register", new { account, password = AccountTestHost.Password, name = "Foo" });
        var regToken = registered.Json!["data"]!.GetValue<string>();
        Assert.That((await Host.PostAsync("/Auth/send-registration-code", new { regToken, captchaToken = Captcha })).Status, Is.EqualTo(200));
        var body = new { registrationToken = regToken, code = Host.Delivery.LastCode(account) };
        var results = await RaceAsync(() => Host.PostAsync("/Auth/verify-registration", body), () => Host.PostAsync("/Auth/verify-registration", body));
        Assert.That(results.Select(r => r.Status), Has.Some.EqualTo(200), string.Join("\n", results.Select(r => r.Text)));
        Assert.That(results.Where(r => r.Status == 200).Select(r => r.Str("id")).Distinct().Count(), Is.EqualTo(1));
        Assert.That(await Host.Database.QueryAsync("SELECT \"Email\" FROM \"users\" WHERE lower(\"Email\") = 'foo@example.invalid'"), Is.EqualTo(new[] { "foo@example.invalid" }));

        // 历史上以大写保存的邮箱。
        await Host.Database.ExecuteAsync($"UPDATE \"users\" SET \"Email\" = 'Old.User@Synthetic.invalid' WHERE \"id\" = '{A1}'");
        foreach (var spelling in new[] { account, account.ToLowerInvariant(), "Old.User@Synthetic.invalid", "old.user@synthetic.invalid" })
        {
            Assert.That((await LoginRawAsync("/Auth/login", spelling)).Status, Is.EqualTo(200), spelling);
            Assert.That((await LoginRawAsync($"/v2/s/{A}/Auth/login", spelling)).Str("status"), Is.EqualTo("Authenticated"), spelling);
            await Host.PostAsync("/Auth/send-login-code", new { account = spelling, captchaToken = Captcha });
            Assert.That((await Host.PostAsync("/Auth/login-by-code", new { account = spelling.ToLowerInvariant(), code = Host.Delivery.LastCode(spelling) })).Status, Is.EqualTo(200), spelling);
        }

        Assert.That((await Host.PostAsync("/Auth/register", new { account = account.ToUpperInvariant(), password = AccountTestHost.Password, name = "again" })).Status, Is.EqualTo(409));
    }
}

[TestFixture(Provider.Sqlite)]
[TestFixture(Provider.Postgres)]
[Category("Integration")]
public class UnifiedReviewF05LegacyAdministrationTests(Provider provider) : UnifiedReviewBase(provider)
{
    private Task<List<string>> AuditAsync(string action) => Host.Database.QueryAsync($"SELECT \"ActorAccountId\", \"TargetId\", \"Reason\", \"Result\" FROM \"audit_events\" WHERE \"Action\" = '{action}'");

    [Test]
    public async Task F05_LegacyAccountOperations_AreProtected_Reasoned_AndAuditedOnce()
    {
        var platform = await Host.PlatformAsync();
        var before = await IdentitySnapshotAsync();
        Assert.That((await DeleteAsync("/User/" + AAdmin + "?reason=x", platform)).Status, Is.EqualTo(409), "the last school administrator");
        Assert.That((await DeleteAsync("/User/" + A2, platform)).Status, Is.EqualTo(400), "deletion needs a reason");
        // 平台管理员本人的成员 ID 与账号 ID 不同。
        var columns = string.Join(", ", (await Host.Database.ColumnsAsync("school_members")).Select(c => $"\"{c}\""));
        await Host.Database.ExecuteAsync($"INSERT INTO \"school_members\" ({columns}) SELECT {columns.Replace("\"Id\"", "'mbr-self'").Replace("\"AccountId\"", $"'{PlatformAccount}'")} FROM \"school_members\" WHERE \"Id\" = '{A1}'");
        foreach (var reply in new[]
                 {
                     await DeleteAsync("/User/mbr-self?reason=x", platform), await Host.PutAsync("/User/mbr-self/password", new { newPassword = "Another-1" }, platform)
                 })
            Assert.That(reply.Status, Is.EqualTo(400).Or.EqualTo(409), reply.Text);
        await Host.Database.ExecuteAsync("DELETE FROM \"school_members\" WHERE \"Id\" = 'mbr-self'");
        Assert.That(await IdentitySnapshotAsync(), Is.EqualTo(before));
        Assert.That(await CountAsync("\"audit_events\" WHERE \"Action\" LIKE 'account.%'"), Is.Zero, "refusals change and record nothing");
        foreach (var token in new[] { await TokenAsync(A, AAdmin), await TokenAsync(A, AMod) })
            Assert.That((await DeleteAsync("/User/" + A2 + "?reason=x", token)).Status, Is.EqualTo(403));

        Assert.That((await Host.PutAsync($"/User/{A2}?reason=profile", new { name = "updated", info = "i" }, platform)).Status, Is.EqualTo(200));
        Assert.That((await Host.PutAsync($"/User/{A2}/password?reason=lost", new { newPassword = AccountTestHost.Password }, platform)).Status, Is.EqualTo(200));
        Assert.That(await AuditAsync("account.update"), Is.EqualTo(new[] { $"{PlatformAccount} | {A2} | profile | Succeeded" }));
        Assert.That(await AuditAsync("account.reset-password"), Is.EqualTo(new[] { $"{PlatformAccount} | {A2} | lost | Succeeded" }));
        // 审计写入失败时业务一并回滚。
        await Host.Database.ExecuteAsync("ALTER TABLE \"audit_events\" RENAME TO \"audit_events_away\"");
        Assert.That((await DeleteAsync("/User/" + A2 + "?reason=gone", platform)).Status, Is.GreaterThanOrEqualTo(400));
        Assert.That((await Host.PutAsync($"/User/{A2}?reason=x", new { name = "lost", info = "i" }, platform)).Status, Is.GreaterThanOrEqualTo(400));
        await Host.Database.ExecuteAsync("ALTER TABLE \"audit_events_away\" RENAME TO \"audit_events\"");
        Assert.That(await CountAsync($"\"users\" WHERE \"id\" = '{A2}' AND \"Name\" = 'updated'"), Is.EqualTo(1));
        Assert.That((await DeleteAsync("/User/" + A2 + "?reason=gone", platform)).Status, Is.EqualTo(200));
        Assert.That(await CountAsync($"\"users\" WHERE \"id\" = '{A2}'"), Is.Zero);
        Assert.That(await AuditAsync("account.delete"), Is.EqualTo(new[] { $"{PlatformAccount} | {A2} | gone | Succeeded" }));
    }

    [Test]
    public async Task F05_LegacyReviews_AreAuditedOnce()
    {
        var admin = await TokenAsync(A, AAdmin);
        Assert.That((await Host.PutAsync("/Post/fx-a-post-pending/review", new { isReview = true }, admin)).Status, Is.EqualTo(200));
        Assert.That(await Host.Database.QueryAsync("SELECT \"ActorAccountId\", \"TargetId\", \"BeforeState\", \"AfterState\" FROM \"audit_events\" WHERE \"Action\" = 'post.review'"), Is.EqualTo(new[] { $"{AAdmin} | fx-a-post-pending | Pending | Approved" }));
        Assert.That((await Host.PutAsync("/Comment/fx-a-c-root/review", new { isReview = false }, admin)).Status, Is.EqualTo(200));
        Assert.That(await Host.Database.QueryAsync("SELECT \"ActorAccountId\", \"AfterState\" FROM \"audit_events\" WHERE \"Action\" = 'comment.review'"), Is.EqualTo(new[] { $"{AAdmin} | Pending" }));
    }
}

[TestFixture(Provider.Sqlite)]
[TestFixture(Provider.Postgres)]
[Category("Integration")]
public class UnifiedReviewF06PilotVisibilityTests(Provider provider) : UnifiedReviewBase(provider)
{
    [Test]
    public async Task F06_PilotIsAlwaysMembersOnly_AndActivationNeverWidens()
    {
        var platform = await Host.PlatformAsync();
        var id = (await Host.PostAsync("/v2/platform/schools", new { name = "第三校", slug = "campus-c", template = "campus-v1", readPolicy = "Public", joinPolicy = "Open" }, platform, "create")).Str("id")!;
        Assert.That((await Host.PostAsync($"/v2/platform/schools/{id}/initialize", new { template = "campus-v1", expectedVersion = 1 }, platform, "init")).Str("status"), Is.EqualTo("Ready"));
        await Host.PostAsync($"/v2/platform/schools/{id}/admin-invitations", new { email = "principal@synthetic.invalid", expiresAt = DateTime.UtcNow.AddDays(1) }, platform, "invite");
        var inviteCode = Host.Delivery.LastInvite("principal@synthetic.invalid");
        var flow = await Host.PostAsync("/v2/s/campus-c/admin-invitations/send-code", new { inviteCode, email = "principal@synthetic.invalid" });
        Assert.That((await Host.PostAsync("/v2/s/campus-c/admin-invitations/accept", new { flowId = flow.Str("flowId"), inviteCode, email = "principal@synthetic.invalid", code = Host.Delivery.LastCode("principal@synthetic.invalid"), password = AccountTestHost.Password })).Status, Is.EqualTo(200));
        var school = await Host.GetAsync("/v2/platform/schools/" + id, platform);
        Assert.That(school.Data["missingRequirements"]!.AsArray().Select(n => n!.GetValue<string>()), Is.EqualTo(new[] { "members-only" }));
        var refused = await TransitionAsync(platform, id, "pilot");
        Assert.That((refused.Status, refused.Text.Contains("members-only")), Is.EqualTo((409, true)), refused.Text);

        await ConfigureAsync(platform, id, new JsonObject { ["readPolicy"] = "MembersOnly" });
        Assert.That((await TransitionAsync(platform, id, "pilot")).Str("status"), Is.EqualTo("Pilot"));
        async Task PublishAsync(int expected)
        {
            var version = (await Host.GetAsync("/v2/platform/schools/" + id, platform)).Data["version"]!.GetValue<int>();
            Assert.That((await Host.SendAsync(HttpMethod.Patch, "/v2/platform/schools/" + id, platform, new { expectedVersion = version, readPolicy = "Public" }, Guid.NewGuid().ToString("N"))).Status, Is.EqualTo(expected));
        }

        await PublishAsync(409);
        Assert.That((await TransitionAsync(platform, id, "suspend")).Status, Is.EqualTo(200));
        await PublishAsync(409);
        Assert.That((await TransitionAsync(platform, id, "resume")).Str("status"), Is.EqualTo("Pilot"));

        var admin = (await LoginRawAsync("/v2/s/campus-c/Auth/login", "principal@synthetic.invalid")).Tokens.Access;
        var image = await UploadOneAsync("campus-c", admin);
        var post = (await Host.PostAsync("/v2/s/campus-c/Post", new { title = "t", content = "c", images = new[] { image } }, admin)).Str("id");
        await RunEventsAsync();
        foreach (var path in new[] { "Post", "Post/" + post, "File/" + image })
            Assert.That((await FileAsync("/v2/s/campus-c/" + path)).Status, Is.AnyOf(401, 404), path);
        // 加入策略为 Open 时，内测仍只凭邀请。
        Assert.That((await Host.ConfirmAsync("campus-c", await Host.RegisterTicketAsync("campus-c", "walk-in@synthetic.invalid"))).Status, Is.EqualTo(403));
        var active = await TransitionAsync(platform, id, "activate");
        Assert.That((active.Str("status"), active.Str("readPolicy")), Is.EqualTo(("Active", "MembersOnly")));
    }
}

[TestFixture(Provider.Sqlite)]
[TestFixture(Provider.Postgres)]
[Category("Integration")]
public class UnifiedReviewF07DeliveryOutcomeTests(Provider provider) : UnifiedReviewBase(provider)
{
    private sealed class FaultyMail : IEmailService
    {
        public int Received;
        public Func<int, bool> Result = _ => true;
        public Task<bool> SendEmailAsync(string to, string subject, string body, bool isHtml = false) => Task.FromResult(Result(Interlocked.Increment(ref Received)));
        public Task<bool> SendEmailWithTemplateAsync(string to, string subject, string templateContent, object model, bool isHtml = true) => Task.FromResult(true);
    }

    private readonly FaultyMail _mail = new();

    protected override void Configure(IServiceCollection services)
    {
        base.Configure(services);
        services.Replace(ServiceDescriptor.Singleton<IEmailService>(_mail));
    }

    private async Task DrainAsync(int rounds)
    {
        for (var i = 0; i < rounds; i++)
        {
            await RunEventsAsync();
            await Host.Database.ExecuteAsync("UPDATE \"school_events\" SET \"NextAttemptAt\" = NULL WHERE \"Status\" = 'Pending'");
        }
    }

    [Test]
    public async Task F07_UnknownOutcomes_AreNeverResent_AndExplicitRefusalsAre()
    {
        var platform = await Host.PlatformAsync();
        var b1 = await TokenAsync(B, B1);
        await Host.PutAsync($"/v2/s/{B}/Notification/device", new { provider = "jpush", token = "phone" }, b1);
        foreach (var fault in new Exception[]
                 {
                     new TaskCanceledException("synthetic"), new HttpRequestException("synthetic"), new PushSendException("5xx", false) { OutcomeUnknown = true }
                 })
        {
            await Host.Database.ExecuteAsync("DELETE FROM \"school_events\"");
            var (received, mails) = (0, _mail.Received);
            Push.Fault = _ => { received++; return fault; }; // 先接收，再断连
            _mail.Result = _ => throw fault;
            await Host.PostAsync($"/v2/s/{B}/Post", new { title = "t", content = "c" }, b1);
            await DrainAsync(5);
            Assert.That((received, _mail.Received - mails), Is.EqualTo((1, 1)), fault.GetType().Name);
            Assert.That(await Host.Database.QueryAsync("SELECT \"Type\", \"Status\", \"Error\" FROM \"school_events\" WHERE \"Type\" LIKE 'delivery.%' ORDER BY \"Type\""),
                Is.EqualTo(new[] { "delivery.email | Failed | handoff-outcome-unknown", "delivery.push | Failed | handoff-outcome-unknown" }));
            var requeued = await Host.PostAsync($"/v2/platform/schools/{BId}/events/requeue", new { reason = "x" }, platform, Guid.NewGuid().ToString("N"));
            Assert.That(requeued.Status, Is.EqualTo(200), requeued.Text);
            await DrainAsync(3);
            Assert.That((received, _mail.Received - mails), Is.EqualTo((1, 1)), "a manual requeue does not resend either");
        }

        await Host.Database.ExecuteAsync("DELETE FROM \"school_events\"");
        var (attempts, start) = (0, _mail.Received);
        Push.Fault = _ => ++attempts < 3 ? new PushSendException("429", false) : null;
        _mail.Result = n => n - start >= 3;
        await Host.PostAsync($"/v2/s/{B}/Post", new { title = "t", content = "c" }, b1);
        await RunEventsAsync();
        Assert.That(await CountAsync("\"school_events\" WHERE \"Type\" LIKE 'delivery.%' AND \"Status\" = 'Pending' AND \"NextAttemptAt\" IS NOT NULL"), Is.EqualTo(2), "refusals back off");
        await DrainAsync(5);
        Assert.That((attempts, _mail.Received - start), Is.EqualTo((3, 3)));
        Assert.That(await CountAsync("\"school_events\" WHERE \"Status\" <> 'Delivered'"), Is.Zero);
    }

    /// <summary>真实邮件实现对本机合成 SMTP：提交正文后断连为不明，明确 5xx 为拒绝。</summary>
    [TestCase("drop", EmailOutcome.Unknown)]
    [TestCase("reject", EmailOutcome.Rejected)]
    [TestCase("accept", EmailOutcome.Accepted)]
    public async Task F07_RealMailClient_ClassifiesTheServersAnswer(string mode, EmailOutcome expected)
    {
        using var listener = new System.Net.Sockets.TcpListener(System.Net.IPAddress.Loopback, 0);
        listener.Start();
        var bodies = 0;
        var server = Task.Run(async () =>
        {
            using var client = await listener.AcceptTcpClientAsync();
            using var reader = new StreamReader(client.GetStream());
            await using var writer = new StreamWriter(client.GetStream()) { NewLine = "\r\n", AutoFlush = true };
            await writer.WriteLineAsync("220 synthetic");
            while (await reader.ReadLineAsync() is { } line)
            {
                if (line.StartsWith("EHLO")) { await writer.WriteLineAsync("250-synthetic"); await writer.WriteLineAsync("250 AUTH PLAIN"); }
                else if (line.StartsWith("AUTH")) await writer.WriteLineAsync("235 ok");
                else if (line.StartsWith("DATA"))
                {
                    await writer.WriteLineAsync("354 go");
                    while (await reader.ReadLineAsync() is { } text && text != ".") { }
                    bodies++;
                    if (mode == "drop") return;
                    await writer.WriteLineAsync(mode == "reject" ? "554 refused" : "250 ok");
                }
                else if (line.StartsWith("QUIT")) { await writer.WriteLineAsync("221 bye"); return; }
                else await writer.WriteLineAsync("250 ok");
            }
        });
        var service = new EmailService(new MarketOurs.DataAPI.Configs.EmailConfig
        {
            Host = "127.0.0.1", Port = ((System.Net.IPEndPoint)listener.LocalEndpoint).Port, Username = "u", Password = "synthetic", Email = "from@synthetic.invalid"
        }, Microsoft.Extensions.Logging.Abstractions.NullLogger<EmailService>.Instance, null!);
        Assert.That(await ((IEmailService)service).DeliverAsync("to@synthetic.invalid", "s", "b"), Is.EqualTo(expected));
        await server.WaitAsync(TimeSpan.FromSeconds(10));
        Assert.That(bodies, Is.EqualTo(1));
    }
}

[TestFixture(Provider.Sqlite)]
[TestFixture(Provider.Postgres)]
[Category("Integration")]
public class UnifiedReviewF08MemberLimitTests(Provider provider) : UnifiedReviewBase(provider)
{
    [Test]
    public async Task F08_RejoiningUsesTheSameLimit_AndConsumesNothingWhenFull()
    {
        var platform = await Host.PlatformAsync();
        var members = await CountAsync($"\"school_members\" WHERE \"SchoolId\" = '{BId}' AND \"Status\" <> 'Left'");
        var (inviteOld, inviteNew, spare) = (await Host.InviteAsync(B, BAdmin), await Host.InviteAsync(B, BAdmin), await Host.InviteAsync(B, BAdmin));
        await ConfigureAsync(platform, BId, new JsonObject { ["memberLimit"] = members });
        Assert.That((await Host.PostAsync("/v2/account/leave", new { reason = "x", confirmed = true }, await TokenAsync(B, B1))).Status, Is.EqualTo(200));
        // 离校者与新人同时争用唯一空位。
        var old = (await LoginRawAsync($"/v2/s/{B}/Auth/login", AccountTestHost.Email(B1))).Str("ticket")!;
        var fresh = await Host.RegisterTicketAsync(B, "fresh@synthetic.invalid");
        var race = await RaceAsync(() => Host.ConfirmAsync(B, old, inviteOld), () => Host.ConfirmAsync(B, fresh, inviteNew));
        Assert.That(race.Select(r => r.Status).Order(), Is.EqualTo(new[] { 200, 403 }), string.Join("\n", race.Select(r => r.Text)));
        Assert.That(await CountAsync($"\"school_members\" WHERE \"SchoolId\" = '{BId}' AND \"Status\" <> 'Left'"), Is.EqualTo(members));
        Assert.That(await CountAsync("\"school_invites\" WHERE \"UsedCount\" > 0"), Is.EqualTo(1), "the refused invitation is not consumed");

        // 满员后离校者重入：明确拒绝；放宽一位后可用同一邀请。
        if (race[0].Status == 200)
        {
            Assert.That((await Host.PostAsync("/v2/account/leave", new { reason = "x", confirmed = true }, race[0].Tokens.Access)).Status, Is.EqualTo(200));
            Assert.That((await Host.ConfirmAsync(B, await Host.RegisterTicketAsync(B, "third@synthetic.invalid"), inviteNew)).Status, Is.EqualTo(200));
            inviteOld = spare;
        }

        var used = await CountAsync("\"school_invites\" WHERE \"UsedCount\" > 0");
        old = (await LoginRawAsync($"/v2/s/{B}/Auth/login", AccountTestHost.Email(B1))).Str("ticket")!;
        Assert.That((await Host.ConfirmAsync(B, old, inviteOld)).Status, Is.EqualTo(403));
        Assert.That(await CountAsync("\"school_invites\" WHERE \"UsedCount\" > 0"), Is.EqualTo(used));
        await ConfigureAsync(platform, BId, new JsonObject { ["memberLimit"] = members + 1 });
        Assert.That((await Host.ConfirmAsync(B, old, inviteOld)).Str("memberId"), Is.EqualTo(B1Member));
    }
}

[TestFixture(Provider.Sqlite)]
[TestFixture(Provider.Postgres)]
[Category("Integration")]
public class UnifiedReviewF09CreationApprovalTests(Provider provider) : UnifiedReviewBase(provider)
{
    private string? _reference = "approval-2026-synthetic";

    protected override void Configure(IServiceCollection services)
    {
        base.Configure(services);
        services.Replace(ServiceDescriptor.Singleton(new SchoolCreationGate(_reference)));
    }

    [Test]
    public async Task F09_CreationAudit_CarriesTheApprovalInForce_AndALockedDeploymentWritesNothing()
    {
        var platform = await Host.PlatformAsync();
        object Body(string slug) => new { name = "第三校", slug, template = "campus-v1", readPolicy = "MembersOnly", joinPolicy = "Invite", approvalReference = "forged-by-client" };
        var created = await Host.PostAsync("/v2/platform/schools", Body("campus-c"), platform, "create");
        Assert.That(created.Status, Is.EqualTo(201), created.Text);
        var audit = (await Host.GetAsync($"/v2/platform/schools/{created.Str("id")}/audit", platform)).Json!["data"]!.AsArray().Single()!;
        Assert.That((audit["action"]!.GetValue<string>(), audit["reason"]!.GetValue<string>(), audit["actorAccountId"]!.GetValue<string>()), Is.EqualTo(("school.create", _reference, PlatformAccount)));
        Assert.That(DateTime.UtcNow - DateTime.SpecifyKind(DateTime.Parse(audit["createdAt"]!.GetValue<string>(), null, System.Globalization.DateTimeStyles.RoundtripKind), DateTimeKind.Utc), Is.LessThan(TimeSpan.FromMinutes(5)));

        _reference = null;
        var count = await CountAsync("\"schools\"");
        await using var locked = await Host.StartPeerAsync();
        using var http = new HttpClient { BaseAddress = new Uri(AccountTestHost.Address(locked)) };
        Assert.That((await AccountTestHost.SendAsync(http, HttpMethod.Post, "/v2/platform/schools", platform, Body("campus-d"), "locked")).Status, Is.EqualTo(409));
        Assert.That(await CountAsync("\"schools\""), Is.EqualTo(count));
        Assert.That(await CountAsync("\"audit_events\" WHERE \"Action\" = 'school.create'"), Is.EqualTo(1));
    }
}

[TestFixture(Provider.Sqlite)]
[TestFixture(Provider.Postgres)]
[Category("Integration")]
public class UnifiedReviewF10QuotaTests(Provider provider) : UnifiedReviewBase(provider)
{
    [Test]
    public async Task F10_UnsetQuotas_AreNull_StayUnsetWhenOmitted_AndZeroRestoresTheDefault()
    {
        var platform = await Host.PlatformAsync();
        var id = (await Host.PostAsync("/v2/platform/schools", new { name = "第三校", slug = "campus-c", template = "campus-v1", readPolicy = "MembersOnly", joinPolicy = "Invite" }, platform, "create")).Str("id")!;
        async Task<string> QuotasAsync()
        {
            var data = (await Host.GetAsync("/v2/platform/schools/" + id, platform)).Data;
            return string.Join('|', new[] { "memberLimit", "requestLimitPerMinute", "uploadLimitPerDay" }.Select(n => data[n]?.ToJsonString() ?? "null"));
        }

        Assert.That(await QuotasAsync(), Is.EqualTo("null|null|null"));
        await ConfigureAsync(platform, id, new JsonObject { ["description"] = "only this", ["memberLimit"] = null, ["requestLimitPerMinute"] = null, ["uploadLimitPerDay"] = null });
        Assert.That(await QuotasAsync(), Is.EqualTo("null|null|null"));
        await ConfigureAsync(platform, id, new JsonObject { ["memberLimit"] = 5, ["requestLimitPerMinute"] = 6, ["uploadLimitPerDay"] = 7 });
        Assert.That(await QuotasAsync(), Is.EqualTo("5|6|7"));
        await ConfigureAsync(platform, id, new JsonObject { ["memberLimit"] = 0, ["requestLimitPerMinute"] = 0, ["uploadLimitPerDay"] = 0 });
        Assert.That(await QuotasAsync(), Is.EqualTo("null|null|null"));
    }
}

[TestFixture(Provider.Sqlite)]
[TestFixture(Provider.Postgres)]
[Category("Integration")]
public class UnifiedReviewF11ManualReviewNoticeTests(Provider provider) : UnifiedReviewBase(provider)
{
    private Task<List<string>> NoticesAsync(string target) => Host.Database.QueryAsync($"SELECT \"UserId\", \"Content\" FROM \"notifications\" WHERE \"TargetId\" = '{target}' AND \"Title\" = '审核信息' ORDER BY \"CreatedAt\"");

    [Test]
    public async Task F11_EveryManualDecision_NotifiesTheAuthorExactlyOnce_WithTheReasonOnly()
    {
        var (b1, b2, mod) = (await TokenAsync(B, B1), await TokenAsync(B, B2), await TokenAsync(B, BMod));
        var root = "/v2/s/" + B;
        await Host.Database.ExecuteAsync($"UPDATE \"posts\" SET \"UserId\" = '{B1Member}' WHERE \"Id\" = 'fx-b-post-pending'");
        await Host.Database.ExecuteAsync($"UPDATE \"comments\" SET \"UserId\" = '{B1Member}' WHERE \"Id\" = 'fx-b-c-root'");
        await Host.Database.ExecuteAsync($"UPDATE \"teacher_comments\" SET \"UserId\" = '{B1Member}' WHERE \"Key\" = 'fx-b-tc-pending'");
        var commentApproved = await CountAsync("\"comments\" WHERE \"Id\" = 'fx-b-c-root' AND \"IsReview\"") == 1;
        foreach (var (kind, id, approvedBefore) in new[] { ("Post", "fx-b-post-pending", false), ("Comment", "fx-b-c-root", commentApproved), ("TeacherComment", "fx-b-tc-pending", false) })
        {
            Task<Reply> Review(bool approved, string? reason = null) => Host.PutAsync($"{root}/{kind}/{id}/review", new { approved, reason }, mod);
            var expected = 0;
            async Task ExpectAsync(string text, string? reason)
            {
                await RunEventsAsync();
                var notices = await NoticesAsync(id);
                Assert.That(notices, Has.Count.EqualTo(++expected), kind + text);
                Assert.That(notices.Last(), Does.StartWith(B1Member).And.Contain(text));
                if (reason != null) Assert.That(notices.Last(), Does.Contain(reason));
                Assert.That(string.Join('\n', notices), Does.Not.Contain(BMod).And.Not.Contain("mbr-pilot-b-mod").And.Not.Contain("synthetic.invalid"));
            }

            if (!approvedBefore)
            {
                var both = await RaceAsync(() => Review(false, "缺少出处"), () => Review(false, "缺少出处"));
                Assert.That(both.Select(r => r.Status), Is.All.EqualTo(200), string.Join("\n", both.Select(r => r.Text)));
                await ExpectAsync("未通过审核", "缺少出处");
                Assert.That((await Review(true)).Status, Is.EqualTo(200));
                await ExpectAsync("已通过", null);
            }

            Assert.That((await RaceAsync(() => Review(false, "收到举报"), () => Review(false, "收到举报"))).Select(r => r.Status), Is.All.EqualTo(200));
            await ExpectAsync("已被撤回", "收到举报");
            await Review(false, "收到举报");
            await RunEventsAsync();
            Assert.That(await NoticesAsync(id), Has.Count.EqualTo(expected), "repeating a decision sends nothing");
            // 作者在内容中可见理由；普通成员不能审核。
            if (kind != "TeacherComment")
                Assert.That((await Host.GetAsync($"{root}/{kind}/{id}", b1)).Str("rejectionReason"), Is.EqualTo("收到举报"));
            Assert.That((await Host.PutAsync($"{root}/{kind}/{id}/review", new { approved = true }, b2)).Status, Is.EqualTo(403));
            Assert.That((await Review(true)).Status, Is.EqualTo(200));
            await ExpectAsync("已通过", null);
        }

        Assert.That(await CountAsync($"\"notifications\" WHERE \"Title\" = '审核信息' AND \"SchoolId\" <> '{BId}'"), Is.Zero);
    }

    [Test]
    public async Task F11_LegacyEntrances_NotifyOnce_AndAutomaticReviewStillDoes()
    {
        var admin = await TokenAsync(A, AAdmin);
        for (var i = 0; i < 2; i++) Assert.That((await Host.PutAsync("/Post/fx-a-post-pending/review", new { isReview = true }, admin)).Status, Is.EqualTo(200));
        for (var i = 0; i < 2; i++) Assert.That((await Host.PutAsync("/TeacherComment/admin/review/fx-a-tc-pending", new { isReview = false, reviewNote = "不实内容" }, admin)).Status, Is.EqualTo(200));
        await RunEventsAsync();
        Assert.That(await NoticesAsync("fx-a-post-pending"), Has.Count.EqualTo(1));
        Assert.That(await NoticesAsync("fx-a-tc-pending"), Has.Count.EqualTo(1).And.One.Contains("不实内容"));

        var post = (await Host.PostAsync($"/v2/s/{A}/Post", new { title = "auto", content = "c" }, await TokenAsync(A, A1))).Str("id")!;
        await RunEventsAsync();
        Assert.That(await NoticesAsync(post), Has.Count.EqualTo(1));
    }
}
