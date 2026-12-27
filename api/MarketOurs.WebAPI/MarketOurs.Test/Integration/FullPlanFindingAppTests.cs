using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Text.Json.Nodes;
using MarketOurs.Data;
using MarketOurs.Data.DataModels;
using Microsoft.EntityFrameworkCore;
using Microsoft.IdentityModel.Tokens;

namespace MarketOurs.Test.Integration;

/// <summary>对真实 Program 进程的端到端用例；全部账号、口令、令牌均为合成值。</summary>
[TestFixture]
[Category("Integration")]
[NonParallelizable]
public class FullPlanFindingAppTests : IntegrationTestBase
{
    private const string SeedName = "synthetic-admin";
    private const string SeedPassword = "SynthSeedValue7f3a";
    private const string OAuthCode = "SYNTHOAUTHCODE91";
    private const string OAuthState = "SYNTHOAUTHSTATE92";

    private FullPlanFindingAppHost _app = null!;

    protected override bool RequireIntegrationGate => true;

    [OneTimeSetUp]
    public async Task StartApp()
    {
        CheckDocker();
        _app = await FullPlanFindingAppHost.StartAsync(new Dictionary<string, string>
        {
            ["USER"] = $"{SeedName},{SeedPassword}",
            ["GITHUB_CLIENTID"] = "synthetic-client",
            ["GITHUB_CLIENTSECRET"] = "synthetic-client-value"
        });
    }

    [OneTimeTearDown]
    public async Task StopApp()
    {
        if (_app != null) await _app.DisposeAsync();
    }

    [Test, Order(1)]
    public async Task FullPlanFinding03_Profile_OnlyContactFieldsMasked_AndVerbatimPutLosesNothing()
    {
        var user = NewUser("a13812345678bcdef0123456789abcde");
        user.Avatar = "https://cdn.synthetic.invalid/images/13912345678abcdef0123456789abcde.webp";
        user.Info = "电话 13712345678 邮箱 bio@synthetic.invalid 编号 6222020202020202020";
        user.IsEmailVerified = user.IsPhoneVerified = true;
        await Save(user);
        var token = await _app.SignInAsync(user.Id);

        var (status, json) = await _app.SendAsync(HttpMethod.Get, "/User/profile", token);
        var data = json!["data"]!;
        Assert.Multiple(() =>
        {
            Assert.That(status, Is.EqualTo(200));
            Assert.That(data["id"]!.GetValue<string>(), Is.EqualTo(user.Id));
            Assert.That(data["avatar"]!.GetValue<string>(), Is.EqualTo(user.Avatar));
            Assert.That(data["info"]!.GetValue<string>(), Is.EqualTo(user.Info));
            Assert.That(data["email"]!.GetValue<string>(), Is.EqualTo("pr****@synthetic.invalid"));
            Assert.That(data["phone"]!.GetValue<string>(), Is.EqualTo("136****0003"));
        });

        // 原样 PUT 整个 GET 结果，包括已脱敏的联系方式。
        var (putStatus, putJson) = await _app.SendAsync(HttpMethod.Put, "/User/profile", token, data);
        await using var context = _app.CreateContext();
        var stored = await context.Users.AsNoTracking().SingleAsync(u => u.Id == user.Id);
        Assert.Multiple(() =>
        {
            Assert.That(putStatus, Is.EqualTo(200), putJson?.ToJsonString());
            Assert.That(stored.Avatar, Is.EqualTo(user.Avatar));
            Assert.That(stored.Info, Is.EqualTo(user.Info));
            Assert.That(stored.Email, Is.EqualTo(user.Email));
            Assert.That(stored.Phone, Is.EqualTo(user.Phone));
            Assert.That(stored.IsEmailVerified && stored.IsPhoneVerified, Is.True);
        });
    }

    [Test, Order(1)]
    public async Task FullPlanFinding05_ExplicitSeedAndOAuthFailure_NeverLogCredentials()
    {
        await using (var context = _app.CreateContext())
            Assert.That(await context.Users.CountAsync(u => u.Name == SeedName && u.Role == "Admin"), Is.EqualTo(1));

        using var response = await _app.Http.GetAsync($"/Auth/signin-github?code={OAuthCode}&state={OAuthState}");
        Assert.That((int)response.StatusCode, Is.InRange(300, 499));

        // Serilog 文件与控制台为异步写出：等到失败日志本身出现后再断言。
        var logs = "";
        for (var i = 0; i < 50 && !logs.Contains("第三方登录远程认证失败"); i++)
        {
            await Task.Delay(100);
            logs = _app.AllLogs();
        }

        await Task.Delay(500);
        logs = _app.AllLogs();
        // 泄漏时直接给出产生日志的那一行（仅含合成值），便于定位类别。
        foreach (var line in logs.Split('\n').Where(l => l.Contains(OAuthCode) || l.Contains(OAuthState)).Take(5))
            await TestContext.Out.WriteLineAsync("LEAK " + line[..Math.Min(line.Length, 600)]);
        Assert.Multiple(() =>
        {
            Assert.That(logs, Does.Contain("第三方登录远程认证失败"));
            Assert.That(logs.Contains(SeedPassword), Is.False, "initial admin credential was logged");
            Assert.That(logs.Contains(OAuthCode), Is.False, "OAuth code was logged");
            Assert.That(logs.Contains(OAuthState), Is.False, "OAuth state was logged");
        });
    }

    [TestCase(null)]
    [TestCase("synthetic-os-user")]
    [TestCase("synthetic-admin,")]
    [Order(1)]
    public async Task FullPlanFinding05_NonDevelopmentWithoutExplicitCredentials_CreatesNoAccount(string? user)
    {
        await using var app = await FullPlanFindingAppHost.StartAsync(
            user == null ? new Dictionary<string, string>() : new Dictionary<string, string> { ["USER"] = user });
        await using var context = app.CreateContext();
        Assert.Multiple(() =>
        {
            Assert.That(context.PostTags.Count(), Is.GreaterThan(0), "other seed data must still be created");
            Assert.That(context.Users.Count(), Is.Zero);
        });
    }

    [Test, Order(1)]
    public async Task FullPlanFinding07_CrossPostParent_Returns4xxWithoutSideEffects_SamePostStillWorks()
    {
        var author = NewUser();
        var parentAuthor = NewUser();
        var replier = NewUser();
        await Save(author, parentAuthor, replier);
        var first = NewPost(author);
        var second = NewPost(author);
        var parent = new CommentModel
        {
            Id = Guid.NewGuid().ToString("N"), Content = "parent", PostId = second.Id, UserId = parentAuthor.Id, IsReview = true
        };
        await Save(first, second, parent);
        var token = await _app.SignInAsync(replier.Id);

        var cross = await _app.SendAsync(HttpMethod.Post, "/Comment", token,
            new { content = "cross", userId = replier.Id, postId = first.Id, parentCommentId = parent.Id });
        await Task.Delay(1000); // 审核与通知后台消费者的处理窗口
        await using (var context = _app.CreateContext())
        {
            Assert.Multiple(() =>
            {
                Assert.That(cross.Status, Is.InRange(400, 499));
                Assert.That(context.Commits.Count(c => c.UserId == replier.Id), Is.Zero);
                Assert.That(context.Notifications.Count(n => n.UserId == parentAuthor.Id || n.UserId == replier.Id), Is.Zero);
            });
        }

        var same = await _app.SendAsync(HttpMethod.Post, "/Comment", token,
            new { content = "same", userId = replier.Id, postId = second.Id, parentCommentId = parent.Id });
        await using (var context = _app.CreateContext())
        {
            Assert.That(same.Status, Is.EqualTo(200), same.Json?.ToJsonString());
            Assert.That(await context.Commits.CountAsync(c => c.UserId == replier.Id && c.ParentCommentId == parent.Id),
                Is.EqualTo(1));
        }
    }

    [Test, Order(1)]
    public async Task FullPlanFinding08_MarkAsRead_OnlyRecipient_UniformNotFound()
    {
        var owner = NewUser();
        var other = NewUser();
        await Save(owner, other);
        var first = NewNotification(owner);
        var second = NewNotification(owner);
        var foreign = NewNotification(other);
        await Save(first, second, foreign);
        var ownerToken = await _app.SignInAsync(owner.Id);
        var otherToken = await _app.SignInAsync(other.Id);

        var theirs = await _app.SendAsync(HttpMethod.Post, $"/Notification/{first.Id}/read", otherToken);
        var missing = await _app.SendAsync(HttpMethod.Post, $"/Notification/{Guid.NewGuid()}/read", otherToken);
        Assert.Multiple(() =>
        {
            Assert.That(theirs.Status, Is.EqualTo(404));
            Assert.That(missing.Status, Is.EqualTo(404));
            Assert.That(Stable(theirs.Json), Is.EqualTo(Stable(missing.Json)));
        });
        Assert.That(await IsRead(first), Is.False);

        var own = await _app.SendAsync(HttpMethod.Post, $"/Notification/{first.Id}/read", ownerToken);
        Assert.That(own.Status, Is.EqualTo(200));
        Assert.That(await IsRead(first), Is.True);
        Assert.That(await IsRead(second), Is.False);

        var all = await _app.SendAsync(HttpMethod.Post, "/Notification/read-all", ownerToken);
        Assert.That(all.Status, Is.EqualTo(200));
        Assert.That(await IsRead(second), Is.True);
        Assert.That(await IsRead(foreign), Is.False);
    }

    [TestCase("203.0.113.7", "203.0.113.7", "203.0.113.8")]
    [TestCase("198.51.100.0/24", "198.51.100.9", "198.51.101.9")]
    [Order(1)]
    public async Task FullPlanFinding09_BlacklistAddRemoveCheck_WithSizeLimitedCache(string entry, string inside, string outside)
    {
        var admin = NewUser();
        admin.Role = "Admin";
        admin.Password = SeedPassword.StringToHash();
        await Save(admin);

        // 旧 Admin 只是 xauat 校管理员，不能操作全平台黑名单；须由部署清单授予平台角色并使用平台会话。
        var schoolAdmin = await _app.SignInAsync(admin.Id);
        Assert.That((await _app.SendAsync(HttpMethod.Post, "/IpBlacklist/add", schoolAdmin, new { ip = entry, reason = "synthetic" })).Status, Is.EqualTo(403));
        await using (var context = _app.CreateContext())
            await context.Database.ExecuteSqlAsync($"""
                INSERT INTO "platform_roles" ("Id", "AccountId", "Role", "GrantedBy", "Reason", "GrantedAt")
                VALUES ({Guid.NewGuid().ToString("N")}, {admin.Id}, 'PlatformAdmin', 'synthetic', 'synthetic', CURRENT_TIMESTAMP)
                """);
        var login = await _app.SendAsync(HttpMethod.Post, "/v2/platform/auth/login", null, new { account = admin.Email, password = SeedPassword });
        Assert.That(login.Status, Is.EqualTo(200), login.Json?.ToJsonString());
        var token = login.Json!["data"]!["accessToken"]!.GetValue<string>();

        var add = await _app.SendAsync(HttpMethod.Post, "/IpBlacklist/add", token, new { ip = entry, reason = "synthetic" });
        Assert.That(add.Status, Is.EqualTo(200), add.Json?.ToJsonString());
        Assert.That(await Check(inside), Is.True);
        Assert.That(await Check(outside), Is.False);

        var remove = await _app.SendAsync(HttpMethod.Post, "/IpBlacklist/remove", token, new { ip = entry });
        Assert.That(remove.Status, Is.EqualTo(200), remove.Json?.ToJsonString());
        Assert.That(await Check(inside), Is.False);

        async Task<bool> Check(string ip)
        {
            var result = await _app.SendAsync(HttpMethod.Get, $"/IpBlacklist/check/{ip}", token);
            Assert.That(result.Status, Is.EqualTo(200));
            return result.Json!["data"]!["isBlacklisted"]!.GetValue<bool>();
        }
    }

    /// <summary>最后执行：轮换会使此前签发的令牌全部失效。</summary>
    [Test, Order(100)]
    public async Task FullPlanFinding04_RotationWhileRunning_NewKidWorksImmediately_OldAndUnknownRejected()
    {
        var user = NewUser();
        await Save(user);
        var before = await _app.SignInAsync(user.Id);
        Assert.That(await ProfileStatus(before), Is.EqualTo(200));

        // 让私钥达到轮换年龄，由应用自身在下一次签发时轮换；全程不重启。
        File.SetLastWriteTimeUtc(_app.PrivateKeyPath, DateTime.UtcNow.AddDays(-91));
        var after = await _app.SignInAsync(user.Id);
        Assert.That(Kid(after), Is.Not.EqualTo(Kid(before)), "rotation must have happened in the running process");

        using var foreign = RSA.Create(2048);
        var source = new JwtSecurityTokenHandler().ReadJwtToken(after);
        string Forge(string? kid) => new JwtSecurityTokenHandler().WriteToken(new JwtSecurityToken(
            source.Issuer, source.Audiences.Single(),
            [new Claim(ClaimTypes.NameIdentifier, user.Id), new Claim("usage", "access")],
            DateTime.UtcNow.AddMinutes(-1), DateTime.UtcNow.AddMinutes(5),
            new SigningCredentials(new RsaSecurityKey(foreign) { KeyId = kid }, SecurityAlgorithms.RsaSha256)));

        Assert.Multiple(async () =>
        {
            Assert.That(await ProfileStatus(after), Is.EqualTo(200), "new kid must be usable immediately");
            Assert.That(await ProfileStatus(before), Is.EqualTo(401), "existing rule: one current key only");
            Assert.That(await ProfileStatus(Forge("unknown-kid")), Is.EqualTo(401));
            Assert.That(await ProfileStatus(Forge(null)), Is.EqualTo(401));
            Assert.That(await ProfileStatus(Forge(Kid(after))), Is.EqualTo(401), "known kid with a foreign key");
        });

        static string Kid(string token) => new JwtSecurityTokenHandler().ReadJwtToken(token).Header.Kid;
        async Task<int> ProfileStatus(string token)
        {
            using var request = new HttpRequestMessage(HttpMethod.Get, "/User/profile");
            request.Headers.Authorization = new("Bearer", token);
            using var response = await _app.Http.SendAsync(request);
            return (int)response.StatusCode;
        }
    }

    private static int _sequence;

    private static UserModel NewUser(string? id = null)
    {
        var n = id == null ? Interlocked.Increment(ref _sequence) + 10 : 3;
        return new UserModel
        {
            Id = id ?? Guid.NewGuid().ToString("N"), Name = $"synthetic-{n}", Password = "synthetic-hash",
            Email = $"profile{n}@synthetic.invalid", Phone = $"1360000{n:0000}", IsActive = true
        };
    }

    private static PostModel NewPost(UserModel author) => new()
        { Id = Guid.NewGuid().ToString("N"), Title = "synthetic", Content = "synthetic", UserId = author.Id, IsReview = true };

    private static NotificationModel NewNotification(UserModel owner) => new()
        { UserId = owner.Id, Title = "synthetic", Content = "synthetic", Type = NotificationType.Review };

    private async Task Save(params object[] entities)
    {
        await using var context = _app.CreateContext();
        foreach (var entity in entities) context.Add(entity);
        await context.SaveChangesAsync();
    }

    private async Task<bool> IsRead(NotificationModel notification)
    {
        await using var context = _app.CreateContext();
        return await context.Notifications.Where(n => n.Id == notification.Id).Select(n => n.IsRead).SingleAsync();
    }

    private static string? Stable(JsonNode? json)
    {
        if (json?.DeepClone() is not JsonObject copy) return null;
        copy.Remove("requestId");
        copy.Remove("timestamp");
        return copy.ToJsonString();
    }
}
