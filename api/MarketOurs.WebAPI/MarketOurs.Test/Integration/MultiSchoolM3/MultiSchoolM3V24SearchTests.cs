using MarketOurs.Test.Integration.MultiSchoolM1;
using MarketOurs.Test.Integration.MultiSchoolM2;

namespace MarketOurs.Test.Integration.MultiSchoolM3;

/// <summary>V24：SQLite、ParadeDB 与 PostgreSQL 降级查询下的分页、总数、热榜与课程聚合。</summary>
[TestFixture(Provider.Sqlite)]
[TestFixture(Provider.Postgres)]
[Category("Integration")]
public class MultiSchoolM3V24SearchTests(Provider provider) : BusinessTestBase(provider)
{
    private const string Keyword = "%E9%AB%98%E7%AD%89%E6%95%B0%E5%AD%A6"; // 高等数学

    [Test]
    public async Task V24_PageSizeOne_ReturnsExactlyEachSchoolsApprovedData_InEveryQueryMode()
    {
        await AssertBothSchoolsAsync("native");
        if (Provider == Provider.Postgres)
        {
            Assert.That(await CountAsync("pg_indexes WHERE indexname IN ('posts_search_idx', 'teacher_comments_search_idx')"), Is.EqualTo(2));
            // 仓储会在任何错误后静默降级，因此以实际执行的语句证明第一轮确实使用了全文检索。
            Assert.That(Logs.Lines.Any(l => l.Contains("pdb.score", StringComparison.OrdinalIgnoreCase)), Is.True, "BM25 ranking was executed");
            Assert.That(Logs.Lines.Any(l => l.Contains("ILIKE")), Is.False, "no fallback happened in the native pass");
            await Host.Database.ExecuteAsync("DROP INDEX \"posts_search_idx\"; DROP INDEX \"teacher_comments_search_idx\"");
            await AssertBothSchoolsAsync("without BM25 indexes");
            await Host.Database.ExecuteAsync("DROP EXTENSION pg_search CASCADE");
            await AssertBothSchoolsAsync("without the extension");
            Assert.That(Logs.Lines.Any(l => l.Contains("ILIKE")), Is.True, "the degraded passes used the fallback");
        }
    }

    private async Task AssertBothSchoolsAsync(string mode)
    {
        foreach (var (slug, account, prefix, total, average) in new[] { (A, A1, "fx-a", 2, 4.0), (B, B1, "fx-b", 3, 2.0) })
        {
            var token = await TokenAsync(slug, account);
            var root = "/v2/s/" + slug;
            var expected = Enumerable.Range(1, total).Select(i => $"{prefix}-post-{i}").ToList();
            foreach (var path in new[] { $"{root}/Post?", $"{root}/Post/search?keyword={Keyword}&" })
                Assert.That(await WalkAsync(path, token, total, mode), Is.EquivalentTo(expected), $"{mode} {path}");
            Assert.That(await WalkAsync($"{root}/TeacherComment/search?keyword={Keyword}&", token, 2, mode), Is.EquivalentTo(new[] { prefix + "-tc-1", prefix + "-tc-2" }), mode);
            Assert.That(await WalkAsync($"{root}/TeacherComment/course/comments?courseName={Keyword}&", token, 2, mode), Is.EquivalentTo(new[] { prefix + "-tc-1", prefix + "-tc-2" }), mode);
            var courses = await Host.GetAsync($"{root}/TeacherComment/courses?keyword={Keyword}&page=1&pageSize=1", token);
            Assert.That((courses.Data["total"]!.GetValue<int>(), Items(courses).Single()["averageStar"]!.GetValue<double>(), Items(courses).Single()["totalCount"]!.GetValue<int>()), Is.EqualTo((1, average, 2)), mode);
            Assert.That(Items(await Host.GetAsync($"{root}/TeacherComment/courses?page=2&pageSize=1", token)), Is.Empty);
            Assert.That((await Host.GetAsync($"{root}/TeacherComment/course/summary?courseName={Keyword}", token)).Data["averageStar"]!.GetValue<double>(), Is.EqualTo(average));
            Assert.That((await Host.GetAsync($"{root}/TeacherComment/teacher/summary?teacherName=%E5%BC%A0%E6%95%99%E6%8E%88", token)).Data["averageStar"]!.GetValue<double>(), Is.EqualTo(average));
            Assert.That((await Host.GetAsync($"{root}/Post/search?keyword=%25", token)).Data["total"]!.GetValue<int>(), Is.Zero, "wildcards are literal: " + mode);
        }

        // 旧入口只有甲校数据。
        var ids = new List<string>();
        for (var page = 1; page <= 3; page++)
        {
            var reply = await Host.GetAsync($"/Post/search?keyword={Keyword}&pageIndex={page}&pageSize=1");
            Assert.That(reply.Data["totalCount"]!.GetValue<int>(), Is.EqualTo(2), mode + reply.Text);
            ids.AddRange(Ids(reply));
        }

        Assert.That(ids, Is.EquivalentTo(new[] { "fx-a-post-1", "fx-a-post-2" }), mode);
    }

    private async Task<List<string>> WalkAsync(string path, string token, int total, string mode)
    {
        var ids = new List<string>();
        for (var page = 1; page <= total + 1; page++)
        {
            var reply = await Host.GetAsync($"{path}page={page}&pageSize=1", token);
            Assert.That((reply.Status, reply.Data["total"]!.GetValue<int>()), Is.EqualTo((200, total)), $"{mode} {path} {reply.Text}");
            Assert.That(Items(reply), Has.Count.EqualTo(page <= total ? 1 : 0), $"{mode} {path} page {page}");
            ids.AddRange(Ids(reply));
        }

        return ids;
    }

    /// <summary>M2 记录的 SQLite 400 在此转为成功，且两种数据库排名一致。</summary>
    [Test]
    public async Task V24_HotList_RanksWithinTheSchool_OnBothDatabases()
    {
        await Host.Database.ExecuteAsync("UPDATE \"posts\" SET \"CreatedAt\" = CURRENT_TIMESTAMP");
        await Host.Database.ExecuteAsync("UPDATE \"posts\" SET \"Watch\" = 100000 WHERE \"Id\" IN ('fx-b-post-2', 'fx-a-post-2', 'fx-a-post-pending')");
        await Host.Database.ExecuteAsync("UPDATE \"posts\" SET \"Watch\" = 50000 WHERE \"Id\" IN ('fx-b-post-3')");
        var old = Provider == Provider.Postgres ? "CURRENT_TIMESTAMP - INTERVAL '40 days'" : "datetime('now', '-40 days')";
        foreach (var path in new[] { "/Post/hot?count=10", $"/v2/s/{A}/Post/hot" })
        {
            var reply = await Host.GetAsync(path);
            Assert.That(reply.Status, Is.EqualTo(200), reply.Text);
            Assert.That(Ids(reply), Is.EqualTo(new[] { "fx-a-post-2", "fx-a-post-1" }), path);
        }

        var token = await TokenAsync(B, B1);
        Assert.That(Ids(await Host.GetAsync($"/v2/s/{B}/Post/hot", token)), Is.EqualTo(new[] { "fx-b-post-2", "fx-b-post-3", "fx-b-post-1" }));
        Assert.That(Ids(await Host.GetAsync($"/v2/s/{B}/Post/hot?count=1", token)), Is.EqualTo(new[] { "fx-b-post-2" }));
        await Host.Database.ExecuteAsync($"UPDATE \"posts\" SET \"CreatedAt\" = {old}, \"UpdatedAt\" = CURRENT_TIMESTAMP WHERE \"Id\" = 'fx-b-post-2'");
        Assert.That(Ids(await Host.GetAsync($"/v2/s/{B}/Post/hot", token)), Is.EqualTo(new[] { "fx-b-post-3", "fx-b-post-1" }), "outside the hot window");
    }
}
