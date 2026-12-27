using MarketOurs.Test.Integration.MultiSchoolM1;

namespace MarketOurs.Test.Integration.MultiSchoolM2;

/// <summary>V16：模板初始化、存储中断、续跑与隔离。</summary>
[TestFixture(Provider.Sqlite)]
[TestFixture(Provider.Postgres)]
[Category("Integration")]
public class MultiSchoolM2V16ProvisioningTests(Provider provider) : AccountTestBase(provider)
{
    private static readonly string[] TemplateTags = ["数码科技", "生活闲聊", "八卦吐槽", "恋爱交友", "二手闲置", "校园生活"];

    [Test]
    public async Task V16_StorageOutage_KeepsDraftAndRetryPosition_ThenCompletesExactlySixTags()
    {
        var platform = await Host.PlatformAsync();
        var xauat = await SchoolSnapshotAsync(MarketOurs.Data.Schools.XauatSchool.Id);
        var other = await SchoolSnapshotAsync(BId);
        var id = (await Host.PostAsync("/v2/platform/schools", new { name = "第三校", slug = "campus-c", template = "campus-v1", readPolicy = "MembersOnly", joinPolicy = "Invite" }, platform, "create")).Str("id")!;
        var path = $"/v2/platform/schools/{id}";

        Host.Storage.Broken = true;
        var failed = await Host.PostAsync(path + "/initialize", new { template = "campus-v1", expectedVersion = 1 }, platform, "init-1");
        Assert.That((failed.Status, failed.Str("status"), failed.Str("step"), failed.Str("error")), Is.EqualTo((202, "Failed", "storage", "storage: IOException")), failed.Text);
        var school = await Host.GetAsync(path, platform);
        Assert.That((school.Str("status"), school.Str("provisioningStatus"), school.Str("provisioningStep"), school.Data["templateVersion"]!.GetValue<int>()), Is.EqualTo(("Draft", "Failed", "storage", 1)));
        Assert.That((await Host.PostAsync(path + "/pilot", new { expectedVersion = Version(school), reason = "acceptance" }, platform, "early-pilot")).Status, Is.EqualTo(409));

        // 失败期间的人工配置在重试后保留；同键重放返回原操作，不重新执行。
        await Host.Database.ExecuteAsync($"UPDATE \"post_tags\" SET \"Name\" = '校园二手', \"NormalizedName\" = '校园二手' WHERE \"SchoolId\" = '{id}' AND \"TemplateKey\" = 'second-hand'");
        Host.Storage.Broken = false;
        var replay = await Host.PostAsync(path + "/initialize", new { template = "campus-v1", expectedVersion = 1 }, platform, "init-1");
        Assert.That((replay.Str("operationId"), replay.Str("status")), Is.EqualTo((failed.Str("operationId"), "Failed")));
        var retried = await Host.PostAsync(path + "/initialize", new { template = "campus-v1", expectedVersion = Version(school) }, platform, "init-2");
        Assert.That((retried.Status, retried.Str("status"), retried.Data["step"]), Is.EqualTo((202, "Ready", (object?)null)), retried.Text);
        Assert.That(await Host.Database.QueryAsync($"SELECT \"Name\" FROM \"post_tags\" WHERE \"SchoolId\" = '{id}'"),
            Is.EquivalentTo(TemplateTags.Select(t => t == "二手闲置" ? "校园二手" : t)));
        Assert.That(await CountAsync($"\"post_tags\" t WHERE t.\"SchoolId\" = '{id}' AND EXISTS (SELECT 1 FROM \"post_tags\" o WHERE o.\"Id\" = t.\"Id\" AND o.\"SchoolId\" <> t.\"SchoolId\")"), Is.Zero);
        Assert.That(Host.Storage.Prepared, Is.EqualTo(new[] { id }));

        // 业务为空，初始化不复制用户、帖子、敏感词或审核记录。
        foreach (var table in new[] { "school_members", "posts", "comments", "sensitive_words", "teacher_comments", "notifications", "reports", "attachments", "school_events" })
            Assert.That(await CountAsync($"\"{table}\" WHERE \"SchoolId\" = '{id}'"), Is.Zero, table);
        Assert.That(await SchoolSnapshotAsync(MarketOurs.Data.Schools.XauatSchool.Id), Is.EqualTo(xauat));
        Assert.That(await SchoolSnapshotAsync(BId), Is.EqualTo(other));

        // 已就绪的学校与 xauat 都不能重复初始化。
        school = await Host.GetAsync(path, platform);
        Assert.That((await Host.PostAsync(path + "/initialize", new { template = "campus-v1", expectedVersion = Version(school) }, platform, "init-3")).Status, Is.EqualTo(409));
        Assert.That((await Host.PostAsync($"/v2/platform/schools/{MarketOurs.Data.Schools.XauatSchool.Id}/initialize", new { template = "campus-v1", expectedVersion = 1 }, platform, "init-a")).Status, Is.EqualTo(409));
        Assert.That(await Host.Database.QueryAsync($"SELECT \"TemplateId\", \"TemplateVersion\", \"Status\" FROM \"school_provisioning_operations\" WHERE \"SchoolId\" = '{id}' ORDER BY \"CreatedAt\""),
            Is.EqualTo(new[] { "campus-v1 | 1 | Failed", "campus-v1 | 1 | Ready" }));
        Assert.That(await CountAsync($"\"audit_events\" WHERE \"SchoolId\" = '{id}' AND \"Action\" LIKE 'school.initialize%'"), Is.EqualTo(4));
    }

    [Test]
    public async Task V16_ConcurrentInitialization_RunsOnce()
    {
        var platform = await Host.PlatformAsync();
        var id = (await Host.PostAsync("/v2/platform/schools", new { name = "并发校", slug = "campus-c", template = "campus-v1", readPolicy = "MembersOnly", joinPolicy = "Invite" }, platform, "create")).Str("id")!;
        var results = await RaceAsync(Enumerable.Range(0, 4).Select(i => (Func<Task<Reply>>)(() => Host.PostAsync($"/v2/platform/schools/{id}/initialize", new { template = "campus-v1", expectedVersion = 1 }, platform, "init-" + i))).ToArray());
        Assert.That(results.Select(r => r.Status).Order(), Is.EqualTo(new[] { 202, 409, 409, 409 }), string.Join("\n", results.Select(r => r.Text)));
        Assert.That(await CountAsync($"\"post_tags\" WHERE \"SchoolId\" = '{id}'"), Is.EqualTo(6));
        // 两校同名标签使用各自的 Id。
        Assert.That(await CountAsync("(SELECT DISTINCT \"Id\" FROM \"post_tags\" WHERE \"Name\" = '二手闲置') x"), Is.EqualTo(3));
    }

    private static int Version(Reply school) => school.Data["version"]!.GetValue<int>();

    private async Task<List<string>> SchoolSnapshotAsync(string id)
    {
        var rows = await Host.Database.QueryAsync($"SELECT * FROM \"schools\" WHERE \"Id\" = '{id}'");
        foreach (var table in new[] { "post_tags", "posts", "comments", "school_members", "sensitive_words" })
            rows.AddRange((await Host.Database.QueryAsync($"SELECT * FROM \"{table}\" WHERE \"SchoolId\" = '{id}'")).Order(StringComparer.Ordinal));
        return rows;
    }
}
