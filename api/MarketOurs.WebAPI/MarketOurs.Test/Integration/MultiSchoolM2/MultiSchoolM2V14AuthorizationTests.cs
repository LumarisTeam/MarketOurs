using MarketOurs.Test.Integration.MultiSchoolM1;

namespace MarketOurs.Test.Integration.MultiSchoolM2;

/// <summary>V14：角色 × 能力矩阵，全部经真实登录、签发与授权策略。</summary>
[TestFixture(Provider.Sqlite)]
[TestFixture(Provider.Postgres)]
[Category("Integration")]
public class MultiSchoolM2V14AuthorizationTests(Provider provider) : AccountTestBase(provider)
{
    [Test]
    public async Task V14_EachRole_ReachesOnlyItsOwnCapabilities()
    {
        // 旧 Admin 字段不产生任何平台权限。
        await Host.Database.ExecuteAsync($"UPDATE \"users\" SET \"Role\" = 'Admin' WHERE \"id\" IN ('{AAdmin}', '{BAdmin}')");
        var tokens = new Dictionary<string, string?>
        {
            ["guest"] = null,
            ["a-member"] = (await Host.SchoolSessionAsync(A, A1)).Access,
            ["a-moderator"] = (await Host.SchoolSessionAsync(A, AMod)).Access,
            ["a-admin"] = (await Host.SchoolSessionAsync(A, AAdmin)).Access,
            ["b-admin"] = (await Host.SchoolSessionAsync(B, BAdmin)).Access,
            ["platform"] = await Host.PlatformAsync()
        };
        string[] roles = ["guest", "a-member", "a-moderator", "a-admin", "b-admin", "platform"];
        var victim = A2;
        var cases = new (string Name, HttpMethod Method, string Path, object? Body, int[] Expected)[]
        {
            // 顺序：游客、A 成员、A 审核员、A 管理员、B 管理员、平台
            ("A review queue", HttpMethod.Get, $"/v2/s/{A}/Post/pending", null, [401, 403, 200, 200, 403, 401]),
            ("A review", HttpMethod.Put, $"/v2/s/{A}/Post/fx-a-post-pending/review", new { approved = false }, [401, 403, 200, 200, 403, 401]),
            ("A members", HttpMethod.Get, $"/v2/s/{A}/admin/members", null, [401, 403, 403, 200, 403, 401]),
            ("A statistics", HttpMethod.Get, $"/v2/s/{A}/admin/statistics", null, [401, 403, 403, 200, 403, 401]),
            ("A invitations", HttpMethod.Get, $"/v2/s/{A}/invitations", null, [401, 403, 403, 200, 403, 401]),
            ("legacy A overview", HttpMethod.Get, "/Admin/overview", null, [401, 403, 403, 200, 401, 401]),
            ("legacy A review", HttpMethod.Put, "/Post/fx-a-post-pending/review", new { isReview = false }, [401, 403, 403, 200, 401, 401]),
            ("account list", HttpMethod.Get, "/User", null, [401, 403, 403, 403, 401, 200]),
            ("account detail", HttpMethod.Get, "/User/" + A1, null, [401, 403, 403, 403, 401, 200]),
            ("legacy reset", HttpMethod.Put, $"/User/{victim}/password", new { newPassword = "Matrix-Pass-1" }, [401, 403, 403, 403, 401, 200]),
            ("legacy delete", HttpMethod.Delete, "/User/no-such-user", null, [401, 403, 403, 403, 401, 404]),
            ("logs", HttpMethod.Get, "/Logs", null, [401, 403, 403, 403, 403, 0]),
            ("cache", HttpMethod.Get, "/clean", null, [401, 403, 403, 403, 403, 200]),
            ("ip blacklist", HttpMethod.Get, "/IpBlacklist/stats", null, [401, 403, 403, 403, 403, 200]),
            ("ip blacklist add", HttpMethod.Post, "/IpBlacklist/add", new { ip = "203.0.113.9", reason = "synthetic" }, [401, 403, 403, 403, 403, 200]),
            ("cross-school statistics", HttpMethod.Get, "/v2/platform/schools", null, [401, 403, 403, 403, 403, 200]),
            ("platform audit", HttpMethod.Get, "/v2/platform/audit", null, [401, 403, 403, 403, 403, 200]),
            ("platform transfers", HttpMethod.Get, "/v2/platform/transfers", null, [401, 403, 403, 403, 403, 200]),
            ("platform reset", HttpMethod.Put, $"/v2/platform/accounts/{victim}/password", new { newPassword = "Matrix-Pass-2", reason = "synthetic" }, [401, 403, 403, 403, 403, 200]),
            ("platform disable", HttpMethod.Put, $"/v2/platform/accounts/{victim}/status", new { isActive = false, reason = "synthetic" }, [401, 403, 403, 403, 403, 200])
        };
        foreach (var (name, method, path, body, expected) in cases)
            for (var i = 0; i < roles.Length; i++)
            {
                var reply = await Host.SendAsync(method, path, tokens[roles[i]], body);
                if (expected[i] == 0) Assert.That(reply.Status, Is.Not.AnyOf(401, 403), $"{name} / {roles[i]}");
                else Assert.That(reply.Status, Is.EqualTo(expected[i]), $"{name} / {roles[i]}: {reply.Text}");
            }

        // 平台身份不隐含私帖读取权；列表与详情都按无本校会话处理。
        Assert.That((await Host.GetAsync($"/v2/s/{B}/Post/fx-b-post-1", tokens["platform"])).Status, Is.EqualTo(404));
        Assert.That((await Host.GetAsync($"/v2/s/{B}/Post", tokens["platform"])).Status, Is.EqualTo(401));
        Assert.That((await Host.GetAsync($"/v2/s/{A}/Post/fx-a-post-pending", tokens["platform"])).Status, Is.EqualTo(404));
        Assert.That((await Host.GetAsync("/v2/platform/schools", tokens["platform"])).Text, Does.Contain("\"postCount\":4").And.Not.Contain("高等数学"));

        // 校管理员看到成员资料，但看不到全局登录标识；旧概览不含全平台日志与命中统计。
        var members = await Host.GetAsync($"/v2/s/{A}/admin/members", tokens["a-admin"]);
        Assert.That(members.Text, Does.Contain(A1).And.Not.Contain("@synthetic.invalid").And.Not.Contain("accountId").And.Not.Contain("pilot-b"));
        var overview = await Host.GetAsync("/Admin/overview", tokens["a-admin"]);
        Assert.That((overview.Data["totalLogs"]!.GetValue<int>(), overview.Data["blacklistHits"]!.GetValue<int>()), Is.EqualTo((0, 0)));
        // 没有平台角色的账号不能取得平台会话。
        Assert.That((await Host.PostAsync("/v2/platform/auth/login", new { account = AccountTestHost.Email(AAdmin), password = AccountTestHost.Password })).Status, Is.EqualTo(403));
    }

    [Test]
    public async Task V14_SchoolAdminCannotActAcrossSchools_AndLegacySuspensionOnlyAffectsTheMember()
    {
        var admin = await Host.SchoolSessionAsync(A, AAdmin);
        var victim = await Host.SchoolSessionAsync(A, A1);
        foreach (var (path, body) in new (string, object)[]
                 {
                     ($"/v2/s/{A}/admin/members/{B1Member}/role", new { role = "SchoolAdmin" }),
                     ($"/v2/s/{A}/admin/members/{B1Member}/status", new { suspended = true, reason = "x" }),
                     ($"/Admin/users/{B1Member}/status", new { isActive = false })
                 })
            Assert.That((await Host.PutAsync(path, body, admin.Access)).Status, Is.EqualTo(404), path);
        Assert.That((await Host.PutAsync($"/v2/s/{B}/admin/members/{B1Member}/role", new { role = "SchoolAdmin" }, admin.Access)).Status, Is.EqualTo(403));

        // 旧入口的停用只冻结本校成员：账号仍有效，可从平台入口申诉。
        var suspended = await Host.PutAsync($"/Admin/users/{A1}/status", new { isActive = false }, admin.Access);
        Assert.That((suspended.Status, suspended.Data["isActive"]!.GetValue<bool>()), Is.EqualTo((200, false)), suspended.Text);
        Assert.That((await Host.GetAsync($"/v2/s/{A}/Auth/me", victim.Access)).Status, Is.EqualTo(401));
        Assert.That(await CountAsync($"\"users\" WHERE \"id\" = '{A1}' AND \"IsActive\""), Is.EqualTo(1));
        await Host.AccountSessionAsync(A1);
        Assert.That(await Host.Database.QueryAsync($"SELECT \"ActorMemberId\", \"BeforeState\", \"AfterState\" FROM \"audit_events\" WHERE \"Action\" = 'member.suspend'"),
            Is.EqualTo(new[] { $"{AAdmin} | Active:Member | Suspended:Member" }));

        // 校管理员撤权后，旧令牌的下一次管理操作即被拒绝。
        Assert.That((await Host.PutAsync($"/v2/s/{A}/admin/members/{AMod}/role", new { role = "SchoolAdmin" }, admin.Access)).Status, Is.EqualTo(200));
        var second = await Host.SchoolSessionAsync(A, AMod);
        Assert.That((await Host.PutAsync($"/v2/s/{A}/admin/members/{AAdmin}/role", new { role = "Member" }, second.Access)).Status, Is.EqualTo(200));
        Assert.That((await Host.PutAsync($"/v2/s/{A}/admin/members/{A2}/role", new { role = "SchoolAdmin" }, admin.Access)).Status, Is.EqualTo(401));
        Assert.That((await Host.PutAsync("/Post/fx-a-post-pending/review", new { isReview = true }, admin.Access)).Status, Is.EqualTo(401));
        Assert.That(await CountAsync("\"platform_roles\""), Is.EqualTo(1));
    }
}
