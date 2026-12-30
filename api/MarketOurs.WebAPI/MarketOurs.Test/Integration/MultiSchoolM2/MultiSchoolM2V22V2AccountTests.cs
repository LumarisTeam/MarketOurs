using MarketOurs.Test.Integration.MultiSchoolM1;

namespace MarketOurs.Test.Integration.MultiSchoolM2;

/// <summary>V22：登录态改密、账号脱敏联系方式、资料局部更新与旧版 V1 入口下线。</summary>
[TestFixture(Provider.Sqlite)]
[TestFixture(Provider.Postgres)]
[Category("Integration")]
public class MultiSchoolM2V22V2AccountTests(Provider provider) : AccountTestBase(provider)
{
    [Test]
    public async Task V22_ChangePassword_RequiresCurrentPassword_ValidatesLength_AndKeepsCurrentSession()
    {
        var session = await Host.SchoolSessionAsync(B, B1);
        var other = await Host.SchoolSessionAsync(B, B1);
        Assert.That((await Host.PutAsync("/v2/account/password", new { oldPassword = AccountTestHost.Password, newPassword = "abcdefgh" }, session.Access)).Status, Is.EqualTo(400));
        var email = AccountTestHost.Email(B1);

        Assert.That((await Host.PutAsync("/v2/account/password", new { oldPassword = "Wrong-Pass-1", newPassword = "Changed-Pass-2" }, session.Access)).Status,
            Is.EqualTo(400), "wrong current password");
        Assert.That((await Host.PutAsync("/v2/account/password", new { oldPassword = AccountTestHost.Password, newPassword = "12345" }, session.Access)).Status,
            Is.EqualTo(400), "new password too short");
        Assert.That((await Host.PutAsync("/v2/account/password", new { oldPassword = AccountTestHost.Password, newPassword = new string('x', 129) }, session.Access)).Status,
            Is.EqualTo(400), "new password too long");
        Assert.That((await Host.PostAsync("/v2/account/password", new { oldPassword = AccountTestHost.Password, newPassword = "Changed-Pass-2" }, session.Access)).Status,
            Is.Not.EqualTo(200), "wrong method");

        var changed = await Host.PutAsync("/v2/account/password", new { oldPassword = AccountTestHost.Password, newPassword = "Changed-Pass-2" }, session.Access);
        Assert.That(changed.Status, Is.EqualTo(200), changed.Text);

        Assert.That((await Host.GetAsync("/v2/account", other.Access)).Status, Is.EqualTo(401));
        Assert.That((await Host.PostAsync($"/v2/s/{B}/Auth/refresh", new { refreshToken = other.Refresh, deviceType = "Web" })).Status, Is.EqualTo(401));
        Assert.That((await Host.PostAsync($"/v2/s/{B}/Auth/refresh", new { refreshToken = session.Refresh, deviceType = "Web" })).Status, Is.EqualTo(200));
        Assert.That((await Host.GetAsync($"/v2/s/{B}/Auth/me", session.Access)).Status, Is.EqualTo(200));
        Assert.That((await Host.GetAsync("/v2/account", session.Access)).Status, Is.EqualTo(200));
        Assert.That((await Host.LoginAsync(B, B1)).Status, Is.EqualTo(401), "old password");
        Assert.That((await Host.PostAsync($"/v2/s/{B}/Auth/login", new { account = email, password = "Changed-Pass-2" })).Status, Is.EqualTo(200));
    }

    [Test]
    public async Task V22_AccountOverview_ReturnsMaskedContactsOnly()
    {
        await Host.Database.ExecuteAsync($"UPDATE \"users\" SET \"Phone\" = '13800138000' WHERE \"id\" = '{B1}'");
        var session = await Host.SchoolSessionAsync(B, B1);
        var overview = await Host.GetAsync("/v2/account", session.Access);
        Assert.That(overview.Status, Is.EqualTo(200), overview.Text);
        var maskedEmail = overview.Str("maskedEmail");
        var maskedPhone = overview.Str("maskedPhone");
        Assert.Multiple(() =>
        {
            Assert.That(maskedEmail, Does.Contain("****@synthetic.invalid"));
            Assert.That(maskedEmail, Is.Not.EqualTo(AccountTestHost.Email(B1)));
            Assert.That(overview.Text, Does.Not.Contain(AccountTestHost.Email(B1)));
            Assert.That(maskedPhone, Is.EqualTo("138****8000"));
            Assert.That(overview.Text, Does.Not.Contain("13800138000"));
        });

        foreach (var (local, prefix) in new[] { ("ab", "a"), ("a", "") })
        {
            await Host.Database.ExecuteAsync($"UPDATE \"users\" SET \"Email\" = '{local}@x.test' WHERE \"id\" = '{B1}'");
            Assert.That((await Host.GetAsync("/v2/account", session.Access)).Str("maskedEmail"), Is.EqualTo($"{prefix}****@x.test"));
        }
    }

    [Test]
    public async Task V22_ProfileUpdate_NameIsOptional_AndPreservesExistingName()
    {
        var session = await Host.SchoolSessionAsync(B, B1);
        var before = await Host.PutAsync($"/v2/s/{B}/members/me", new { name = "新昵称", info = "i" }, session.Access);
        Assert.That(before.Status, Is.EqualTo(200), before.Text);
        var nameOnly = await Host.PutAsync($"/v2/s/{B}/members/me", new { name = "新昵称" }, session.Access);
        Assert.That(nameOnly.Str("info"), Is.EqualTo("i"));
        Assert.That((await Host.PutAsync($"/v2/s/{B}/members/me", new { name = "  " }, session.Access)).Status, Is.EqualTo(400));
        var partial = await Host.PutAsync($"/v2/s/{B}/members/me", new { info = "只改简介" }, session.Access);
        Assert.That(partial.Status, Is.EqualTo(200), partial.Text);
        Assert.That(partial.Str("name"), Is.EqualTo("新昵称"));
        Assert.That(partial.Str("info"), Is.EqualTo("只改简介"));
    }

    [Test]
    public async Task V22_LegacyV1RoutesAreRemoved_AndReturn404()
    {
        var session = await Host.SchoolSessionAsync(A, A1);
        foreach (var path in new[] { "/File/upload/image", "/Report" })
            Assert.That((await Host.PostAsync(path, new { }, session.Access)).Status, Is.EqualTo(404), path);
        foreach (var path in new[] { "/Logs", "/IpBlacklist/stats", "/clean", "/v2/platform/clean",
                     "/v2/platform/ipblacklist/stats", "/Post", "/Post/fx-a-post-1", "/Auth/info", "/User/profile", "/Admin/overview",
                     "/Comment/fx-a-comment-1", "/Follow/block", "/Notification", "/PostTag",
                     "/TeacherComment/mine" })
            Assert.That((await Host.GetAsync(path, session.Access)).Status, Is.EqualTo(404), path);
    }

    [Test]
    public async Task V22_PasswordAttemptsAreLimitedAcrossSessions()
    {
        var first = await Host.SchoolSessionAsync(B, B1);
        var second = await Host.SchoolSessionAsync(B, B1);
        var body = new { oldPassword = "Incorrect", newPassword = "NewPassword1" };
        for (var i = 0; i < 5; i++)
            Assert.That((await Host.PutAsync("/v2/account/password", body, first.Access)).Status, Is.EqualTo(400));
        Assert.That((await Host.PutAsync("/v2/account/password", body, second.Access)).Status, Is.EqualTo(429));
    }

    [Test]
    public async Task V22_DeviceTokenRespectsColumnWidth()
    {
        var session = await Host.SchoolSessionAsync(B, B1);
        var path = $"/v2/s/{B}/Notification/device";
        Assert.That((await Host.PutAsync(path, new { provider = "firebase", token = new string('x', 512) }, session.Access)).Status, Is.EqualTo(200));
        Assert.That((await Host.PutAsync(path, new { provider = "firebase", token = new string('x', 513) }, session.Access)).Status, Is.EqualTo(400));
    }
}
