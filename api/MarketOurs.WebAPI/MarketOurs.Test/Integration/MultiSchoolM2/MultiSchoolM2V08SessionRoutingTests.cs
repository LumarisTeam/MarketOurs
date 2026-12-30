using MarketOurs.Data.Schools;
using MarketOurs.Test.Integration.MultiSchoolM1;

namespace MarketOurs.Test.Integration.MultiSchoolM2;

/// <summary>V08：以真实签发的会话令牌复核路由选校与身份来源。</summary>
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

}
