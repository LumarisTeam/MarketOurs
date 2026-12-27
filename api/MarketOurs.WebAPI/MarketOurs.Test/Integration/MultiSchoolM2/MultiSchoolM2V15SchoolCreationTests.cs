using MarketOurs.Data.Schools;
using MarketOurs.Test.Integration.MultiSchoolM1;

namespace MarketOurs.Test.Integration.MultiSchoolM2;

/// <summary>V15：平台建校、幂等、冲突、越权、目录可见性与审计。</summary>
[TestFixture(Provider.Sqlite)]
[TestFixture(Provider.Postgres)]
[Category("Integration")]
public class MultiSchoolM2V15SchoolCreationTests(Provider provider) : AccountTestBase(provider)
{
    private static object Body(string slug = "campus-c", string name = "第三校") => new { name, slug, template = "campus-v1", readPolicy = "MembersOnly", joinPolicy = "Invite" };

    [Test]
    public async Task V15_CreateDraft_IsIdempotent_Audited_AndHiddenFromTheDirectory()
    {
        var platform = await Host.PlatformAsync();
        var results = await RaceAsync(Enumerable.Range(0, 5).Select(_ => (Func<Task<Reply>>)(() => Host.PostAsync("/v2/platform/schools", Body(), platform, "create-1"))).ToArray());
        Assert.That(results.Select(r => r.Status), Is.All.EqualTo(201), string.Join("\n", results.Select(r => r.Text)));
        Assert.That(results.Select(r => r.Data.ToJsonString()).Distinct().Count(), Is.EqualTo(1), "identical requests return the original result");
        var id = results[0].Str("id")!;
        Assert.That((results[0].Str("status"), results[0].Str("provisioningStatus"), results[0].Data["version"]!.GetValue<int>()), Is.EqualTo(("Draft", "Pending", 1)));
        Assert.That(results[0].Data["missingRequirements"]!.AsArray().Select(n => n!.GetValue<string>()), Is.EqualTo(new[] { "provisioning", "school-admin" }));
        Assert.That(await CountAsync("\"schools\" WHERE \"Slug\" = 'campus-c'"), Is.EqualTo(1));

        Assert.That((await Host.PostAsync("/v2/platform/schools", Body(name: "改名"), platform, "create-1")).Status, Is.EqualTo(409), "same key, different payload");
        Assert.That((await Host.PostAsync("/v2/platform/schools", Body(), platform, "create-2")).Status, Is.EqualTo(409), "slug taken");
        Assert.That((await Host.PostAsync("/v2/platform/schools", Body("xauat"), platform, "create-3")).Status, Is.EqualTo(409));
        Assert.That((await Host.PostAsync("/v2/platform/schools", Body("another"), platform)).Status, Is.EqualTo(400), "idempotency key is mandatory");
        foreach (var slug in new[] { "Upper", "a", "-bad", "bad-", "platform", "a_b", "中文" })
            Assert.That((await Host.PostAsync("/v2/platform/schools", Body(slug), platform, "invalid-" + slug.GetHashCode())).Status, Is.EqualTo(400), slug);
        Assert.That((await Host.PostAsync("/v2/platform/schools", new { name = "x", slug = "x-school", template = "unknown", readPolicy = "Public", joinPolicy = "Open" }, platform, "template")).Status, Is.EqualTo(400));

        // 相同 slug 的并发建校只有一个成功。
        var race = await RaceAsync(Enumerable.Range(0, 4).Select(i => (Func<Task<Reply>>)(() => Host.PostAsync("/v2/platform/schools", Body("race-d"), platform, "race-" + i))).ToArray());
        Assert.That(race.Select(r => r.Status).Order(), Is.EqualTo(new[] { 201, 409, 409, 409 }));

        // 越权：校管理员、普通成员、账号会话与游客。
        foreach (var (token, expected) in new (string?, int)[]
                 {
                     ((await Host.SchoolSessionAsync(A, AAdmin)).Access, 403), ((await Host.SchoolSessionAsync(B, BAdmin)).Access, 403),
                     (await Host.AccountSessionAsync(AAdmin), 403), (null, 401)
                 })
        {
            Assert.That((await Host.PostAsync("/v2/platform/schools", Body("denied"), token, "denied")).Status, Is.EqualTo(expected));
            Assert.That((await Host.GetAsync("/v2/platform/schools/" + id, token)).Status, Is.EqualTo(expected));
        }

        // 筹备与内测学校都不出现在公共目录，也不能从业务路径探知。
        var directory = await Host.GetAsync("/v2/schools");
        Assert.That(directory.Json!["data"]!.AsArray().Select(s => s!["slug"]!.GetValue<string>()), Is.EqualTo(new[] { A }));
        Assert.That(directory.Text, Does.Not.Contain(XauatSchool.Id).And.Not.Contain("version"));
        Assert.That((await Host.LoginAsync("campus-c", A1)).Status, Is.EqualTo(404));
        Assert.That((await Host.GetAsync("/v2/s/campus-c/Post")).Status, Is.EqualTo(404));

        var audit = await Host.GetAsync($"/v2/platform/schools/{id}/audit", platform);
        Assert.That(audit.Json!["data"]!.AsArray().Select(a => (a!["action"]!.GetValue<string>(), a["actorAccountId"]!.GetValue<string>(), a["targetId"]!.GetValue<string>())),
            Is.EqualTo(new[] { ("school.create", "acct-platform-only-admin", id) }));
    }

    [Test]
    public async Task V15_Updates_RequireTheCurrentVersion_AndValidateFields()
    {
        var platform = await Host.PlatformAsync();
        var school = await Host.PostAsync("/v2/platform/schools", Body(), platform, "create");
        var path = "/v2/platform/schools/" + school.Str("id");
        Task<Reply> Patch(object body, string key) => Host.SendAsync(HttpMethod.Patch, path, platform, body, key);

        var updated = await Patch(new { expectedVersion = 1, name = "新名称", joinPolicy = "VerifiedDomain", verifiedDomains = new[] { "a.edu.invalid" }, hotListEnabled = false }, "u1");
        Assert.That((updated.Status, updated.Str("name"), updated.Data["version"]!.GetValue<int>(), updated.Data["policyVersion"]!.GetValue<int>()), Is.EqualTo((200, "新名称", 2, 2)), updated.Text);
        Assert.That((await Patch(new { expectedVersion = 1, name = "过期" }, "u2")).Status, Is.EqualTo(409));
        Assert.That((await Patch(new { expectedVersion = 1, name = "新名称", joinPolicy = "VerifiedDomain", verifiedDomains = new[] { "a.edu.invalid" }, hotListEnabled = false }, "u1")).Data["version"]!.GetValue<int>(), Is.EqualTo(2), "replay");
        foreach (var (key, body) in new (string, object)[]
                 {
                     ("domain", new { expectedVersion = 2, verifiedDomains = new[] { "*.edu.invalid" } }), ("logo", new { expectedVersion = 2, logoUrl = "javascript:alert(1)" }),
                     ("source", new { expectedVersion = 2, campusNamespaces = new[] { "https://unknown.invalid" } }), ("limit", new { expectedVersion = 2, memberLimit = -1 }),
                     ("policy", new { expectedVersion = 2, readPolicy = "Everything" })
                 })
            Assert.That((await Patch(body, key)).Status, Is.EqualTo(400), key);
        var race = await RaceAsync(Enumerable.Range(0, 4).Select(i => (Func<Task<Reply>>)(() => Patch(new { expectedVersion = 2, name = "竞争" + i }, "race" + i))).ToArray());
        Assert.That(race.Select(r => r.Status).Order(), Is.EqualTo(new[] { 200, 409, 409, 409 }));
        Assert.That((await Host.SendAsync(HttpMethod.Patch, "/v2/platform/schools/missing", platform, new { expectedVersion = 1 }, "m")).Status, Is.EqualTo(404));

        // 已按仅成员可见发布的内容不能被直接改为公开。
        Assert.That((await Host.SendAsync(HttpMethod.Patch, "/v2/platform/schools/" + BId, platform, new { expectedVersion = 1, readPolicy = "Public" }, "public")).Status, Is.EqualTo(409));
        Assert.That(await CountAsync($"\"schools\" WHERE \"Id\" = '{BId}' AND \"ReadPolicy\" = 'MembersOnly' AND \"Version\" = 1"), Is.EqualTo(1));
    }
}
