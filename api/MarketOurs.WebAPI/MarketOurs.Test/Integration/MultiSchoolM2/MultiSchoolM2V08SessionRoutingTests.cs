using MarketOurs.Data.Schools;
using MarketOurs.Test.Integration.MultiSchoolM1;

namespace MarketOurs.Test.Integration.MultiSchoolM2;

/// <summary>V08：以真实签发的会话令牌复核路由选校、身份来源与旧入口白名单。</summary>
[TestFixture(Provider.Sqlite)]
[TestFixture(Provider.Postgres)]
[Category("Integration")]
public class MultiSchoolM2V08SessionRoutingTests(Provider provider) : AccountTestBase(provider)
{
    [Test]
    public async Task V08_RealSessions_AreBoundToTheirSchool_AndForgedFieldsAreIgnored()
    {
        var a = await Host.SchoolSessionAsync(A, A1);
        var b = await Host.SchoolSessionAsync(B, B1);
        var post = await Host.PostAsync($"/v2/s/{B}/Post", new { title = "real", content = "c", schoolId = XauatSchool.Id, userId = A1, memberId = A1, role = "SchoolAdmin" }, b.Access);
        Assert.That((post.Status, post.Data["author"]!["id"]!.GetValue<string>()), Is.EqualTo((200, B1Member)), post.Text);
        Assert.That(await Host.Database.QueryAsync("SELECT \"SchoolId\", \"UserId\" FROM \"posts\" WHERE \"Title\" = 'real'"), Is.EqualTo(new[] { $"{BId} | {B1Member}" }));

        Assert.That((await Host.PostAsync($"/v2/s/{B}/Post", new { title = "x", content = "x" }, a.Access)).Status, Is.EqualTo(403));
        Assert.That((await Host.PostAsync($"/v2/s/{A}/Post", new { title = "x", content = "x" }, b.Access)).Status, Is.EqualTo(403));
        foreach (var path in new[] { "/v2/s/unknown/Auth/login", "/v2/Auth/login", "/v2/s//Auth/login" })
            Assert.That((await Host.PostAsync(path, new { account = AccountTestHost.Email(A1), password = AccountTestHost.Password })).Status, Is.EqualTo(404), path);

        // 篡改载荷或伪造签名的令牌不被接受。
        var parts = a.Access.Split('.');
        var payload = System.Text.Encoding.UTF8.GetString(Convert.FromBase64String(parts[1].Replace('-', '+').Replace('_', '/').PadRight((parts[1].Length + 3) / 4 * 4, '=')));
        var forged = payload.Replace(XauatSchool.Id, BId).Replace(A1, B1);
        var token = $"{parts[0]}.{Convert.ToBase64String(System.Text.Encoding.UTF8.GetBytes(forged)).TrimEnd('=').Replace('+', '-').Replace('/', '_')}.{parts[2]}";
        Assert.That((await Host.PostAsync($"/v2/s/{B}/Post", new { title = "x", content = "x" }, token)).Status, Is.EqualTo(401));
        // 同一账号的登录不能跨校取得会话，只在验证身份后提示原学校。
        var elsewhere = await Host.LoginAsync(B, A1);
        Assert.That((elsewhere.Status, elsewhere.Str("status"), elsewhere.HasSession, elsewhere.Data["currentSchool"]!["slug"]!.GetValue<string>()),
            Is.EqualTo((200, "BoundElsewhere", false, A)));
        var wrong = await Host.PostAsync($"/v2/s/{B}/Auth/login", new { account = AccountTestHost.Email(A1), password = "wrong-value" });
        var missing = await Host.PostAsync($"/v2/s/{B}/Auth/login", new { account = "nobody@synthetic.invalid", password = "wrong-value" });
        Assert.That((wrong.Status, wrong.Json!["message"]!.GetValue<string>()), Is.EqualTo((missing.Status, missing.Json!["message"]!.GetValue<string>())));
        Assert.That(wrong.Text, Does.Not.Contain("xauat"));
    }

    [Test]
    public async Task V08_LegacyRoutes_AcceptOnlyXauatMemberSessions()
    {
        var login = await Host.PostAsync("/Auth/login", new { account = AccountTestHost.Email(A1), password = AccountTestHost.Password });
        Assert.That(login.Status, Is.EqualTo(200), login.Text);
        Assert.That((await Host.PostAsync("/Post", new { title = "legacy-real", content = "c", userId = "forged" }, login.Pair.Access)).Status, Is.EqualTo(200));
        Assert.That(await Host.Database.QueryAsync("SELECT \"SchoolId\", \"UserId\" FROM \"posts\" WHERE \"Title\" = 'legacy-real'"), Is.EqualTo(new[] { $"{XauatSchool.Id} | {A1}" }));
        // 旧入口签发的会话就是 xauat 会话，可用于 xauat 新路由，不能用于 B。
        Assert.That((await Host.GetAsync($"/v2/s/{A}/Auth/me", login.Pair.Access)).Status, Is.EqualTo(200));
        Assert.That((await Host.GetAsync($"/v2/s/{B}/Auth/me", login.Pair.Access)).Status, Is.EqualTo(403));

        var body = new { title = "x", content = "x", userId = "x" };
        Assert.That((await Host.PostAsync("/Post", body, (await Host.SchoolSessionAsync(B, B1)).Access)).Status, Is.EqualTo(401), "school B session");
        Assert.That((await Host.PostAsync("/Post", body, await Host.AccountSessionAsync(A1))).Status, Is.EqualTo(401), "account session");
        Assert.That((await Host.PostAsync("/Post", body, await Host.PlatformAsync())).Status, Is.EqualTo(401), "platform session");
        Assert.That((await Host.PostAsync("/Auth/login", new { account = AccountTestHost.Email(B1), password = AccountTestHost.Password })).Status, Is.EqualTo(401), "B accounts do not exist on legacy routes");
        Assert.That((await Host.GetAsync("/Post/fx-b-post-1", login.Pair.Access)).Status, Is.EqualTo(404));

        // 独立成员 Id：新加入者在旧入口看到的 userId 与其帖子作者一致，且都不是账号 Id。
        var ticket = await Host.RegisterTicketAsync(A, "separate@synthetic.invalid");
        var joined = await Host.ConfirmAsync(A, ticket);
        Assert.That(joined.Status, Is.EqualTo(200), joined.Text);
        var info = await Host.GetAsync("/Auth/info", joined.Tokens.Access);
        Assert.That(info.Str("id"), Is.EqualTo(joined.Str("memberId")), info.Text);
        Assert.That(info.Text, Does.Not.Contain("accountId").IgnoreCase);
        var post = await Host.PostAsync("/Post", new { title = "separate", content = "c", userId = "x" }, joined.Tokens.Access);
        Assert.That(post.Str("userId"), Is.EqualTo(joined.Str("memberId")), post.Text);
        Assert.That(await CountAsync($"\"users\" WHERE \"id\" = '{joined.Str("memberId")}'"), Is.Zero);
        Assert.That((await Host.PutAsync("/User/profile", new { name = "renamed", info = "i", avatar = "" }, joined.Tokens.Access)).Str("id"), Is.EqualTo(joined.Str("memberId")));
        Assert.That(await CountAsync($"\"school_members\" WHERE \"Id\" = '{joined.Str("memberId")}' AND \"Name\" = 'renamed'"), Is.EqualTo(1));
        Assert.That((await Host.GetAsync("/Auth/info", joined.Tokens.Access)).Status, Is.EqualTo(200), "profile edits do not revoke the session");
    }
}
