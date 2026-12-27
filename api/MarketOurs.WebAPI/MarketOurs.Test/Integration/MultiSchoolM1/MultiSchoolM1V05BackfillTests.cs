using System.Text.Json;
using MarketOurs.Data.DataModels;
using MarketOurs.Data.Schools;
using MarketOurs.Test.MultiSchool;
using Microsoft.EntityFrameworkCore;
using LegacyComment = MarketOurs.Test.MultiSchool.LegacyV24.CommentModel;
using LegacyPost = MarketOurs.Test.MultiSchool.LegacyV24.PostModel;
using LegacyUser = MarketOurs.Test.MultiSchool.LegacyV24.UserModel;

namespace MarketOurs.Test.Integration.MultiSchoolM1;

/// <summary>V05：回填中断、续跑、并发增改删、前置主键、重放与第二校拒绝。</summary>
[TestFixture(Provider.Sqlite)]
[TestFixture(Provider.Postgres)]
[Category("Integration")]
public class MultiSchoolM1V05BackfillTests(Provider provider) : IntegrationTestBase
{
    protected override bool RequireIntegrationGate => true;

    [Test]
    public async Task V05_StopResumeReplay_WithInterleavedLegacyWrites_LosesAndRevivesNothing()
    {
        await using var database = await SchoolDatabase.CreateLegacyAsync(provider);
        await SchoolSchema.ExpandAsync(database.Options);

        // 帖子步骤提交两个批次后中断：已提交的检查点保留，未处理的行仍为空归属。
        var stopped = Assert.ThrowsAsync<OperationCanceledException>(() => database.Backfill().RunAsync(
            new SchoolBackfillOptions("v05", 1)
            {
                AfterChunk = (step, count) => step == "posts" && count == 2
                    ? throw new OperationCanceledException("synthetic interruption")
                    : Task.CompletedTask
            }));
        Assert.That(stopped!.Message, Is.EqualTo("synthetic interruption"));
        Assert.That(await database.CountAsync("SELECT COUNT(*) FROM \"posts\" WHERE \"SchoolId\" IS NOT NULL"), Is.EqualTo(2));
        Assert.That(await database.CountAsync("SELECT \"Processed\" FROM \"school_backfill_checkpoints\" WHERE \"Step\" = 'posts'"), Is.EqualTo(2));
        Assert.CatchAsync(() => SchoolSchema.TightenAsync(database.Options));

        // 中断期间旧版应用继续读写：前置主键新增、已回填行的修改与删除、账号级联删除。
        await using (var legacy = database.Legacy())
        {
            legacy.Users.Add(new LegacyUser { Id = "000-front", Name = "front", Password = "x", GoogleId = "gg-front", Avatar = "/uploads/front.png" });
            legacy.Posts.Add(new LegacyPost { Id = "000-front-post", Title = "t", Content = "c", UserId = "000-front", Images = ["/uploads/a.jpg", "/uploads/posts/synth-p1.jpg"] });
            legacy.Commits.Add(new LegacyComment { Id = "000-front-comment", Content = "c", UserId = "000-front", PostId = SyntheticLegacyBaseline.PostApproved1Id, ParentCommentId = SyntheticLegacyBaseline.CommentRootId });
            await legacy.SaveChangesAsync();
            var user = await legacy.Users.SingleAsync(u => u.Id == SyntheticLegacyBaseline.UserA1Id);
            (user.Name, user.Role, user.WeixinId) = ("renamed", "Admin", "wx-new");
            var post = await legacy.Posts.SingleAsync(p => p.Id == SyntheticLegacyBaseline.PostApproved1Id);
            (post.Title, post.IsReview, post.Images) = ("newer title", false, ["/uploads/newer.jpg"]);
            await legacy.SaveChangesAsync();
            // 级联删除其帖子（已归属）、评论与屏蔽关系
            await legacy.Users.Where(u => u.Id == SyntheticLegacyBaseline.UserDisabledId).ExecuteDeleteAsync();
            await legacy.Posts.Where(p => p.Id == SyntheticLegacyBaseline.PostApproved2Id).ExecuteDeleteAsync();
        }

        var columns = await database.LegacyColumnsAsync();
        foreach (var names in columns.Values) names.RemoveAll(c => c is "SchoolId" or "NormalizedName" or "ReporterMemberId" or "ReviewerMemberId");
        var before = await database.DumpAsync(columns);
        var run = new SchoolBackfillOptions("v05", 1);
        await database.Backfill().RunAsync(run);
        var first = await database.Backfill().ReconcileAsync(run);
        TestContext.Out.WriteLine(JsonSerializer.Serialize(first));
        Assert.That(first.Passed, Is.True, JsonSerializer.Serialize(first));
        Assert.That(SchoolDatabase.Difference(before, await database.DumpAsync(columns)), Is.Empty, "backfill must not touch legacy values");
        Assert.That(first.Tables.Single(t => t.Table == "users").Actual, Is.EqualTo(6));
        Assert.That(first.Tables.Single(t => t.Table == "posts").Actual, Is.EqualTo(3));
        Assert.That(await database.QueryAsync($"SELECT \"Name\", \"Role\" FROM \"school_members\" WHERE \"Id\" = '{SyntheticLegacyBaseline.UserA1Id}'"),
            Is.EqualTo(new[] { "renamed | SchoolAdmin" }));
        Assert.That(await database.QueryAsync("SELECT \"AccountId\", \"SchoolId\" FROM \"school_members\" WHERE \"Id\" = '000-front'"),
            Is.EqualTo(new[] { $"000-front | {XauatSchool.Id}" }));
        Assert.That(await database.CountAsync($"SELECT COUNT(*) FROM \"school_members\" WHERE \"Id\" = '{SyntheticLegacyBaseline.UserDisabledId}'"), Is.Zero);
        Assert.That(await database.QueryAsync($"SELECT a.\"ObjectKey\" FROM \"attachment_references\" r JOIN \"attachments\" a ON a.\"Id\" = r.\"AttachmentId\" WHERE r.\"OwnerId\" = '{SyntheticLegacyBaseline.PostApproved1Id}'"),
            Is.EqualTo(new[] { "/uploads/newer.jpg" }));
        Assert.That(await database.CountAsync($"SELECT COUNT(*) FROM \"attachment_references\" WHERE \"OwnerId\" = '{SyntheticLegacyBaseline.PostApproved2Id}'"), Is.Zero);

        // 重放同一批次没有任何写入；另起批次被拒绝。
        var derived = await SnapshotDerivedAsync(database);
        await database.Backfill().RunAsync(run);
        Assert.That(await SnapshotDerivedAsync(database), Is.EqualTo(derived));
        Assert.ThrowsAsync<SchoolBackfillRefusedException>(() => database.Backfill().RunAsync(new SchoolBackfillOptions("other")));

        // 对账之后又有写入：收紧拒绝，补差并再次对账后才允许。
        await using (var legacy = database.Legacy())
        {
            legacy.Posts.Add(new LegacyPost { Id = "000-late", Title = "t", Content = "c", UserId = "000-front" });
            await legacy.SaveChangesAsync();
        }

        var refused = Assert.CatchAsync(() => SchoolSchema.TightenAsync(database.Options));
        Assert.That(refused!.ToString(), Does.Contain("changes were committed after reconciliation"));
        await database.Backfill().RunAsync(run);
        var second = await database.Backfill().ReconcileAsync(run);
        Assert.That(second.Passed, Is.True, JsonSerializer.Serialize(second));
        TestContext.Out.WriteLine(JsonSerializer.Serialize(second));
        Assert.That(await database.QueryAsync("SELECT \"RunNumber\" FROM \"school_reconciliation_reports\" ORDER BY \"RunNumber\""),
            Is.EqualTo(new[] { "1", "2" }));

        // 试建 B 后，回填、对账与收紧全部拒绝，且不产生写入。
        await database.ExecuteAsync("""
            INSERT INTO "schools" ("Id", "Slug", "Name", "Status", "ReadPolicy", "JoinPolicy", "ProvisioningStatus", "PolicyVersion", "Version", "CreatedAt", "UpdatedAt")
            SELECT 'school-pilot-b', 'pilot-b', 'B', 'Draft', 'MembersOnly', 'Invite', 'Pending', 1, 1, "CreatedAt", "UpdatedAt" FROM "schools"
            """);
        derived = await SnapshotDerivedAsync(database);
        Assert.ThrowsAsync<SchoolBackfillRefusedException>(() => database.Backfill().RunAsync(run));
        Assert.ThrowsAsync<SchoolBackfillRefusedException>(() => database.Backfill().ReconcileAsync(run));
        Assert.That(Assert.CatchAsync(() => SchoolSchema.TightenAsync(database.Options))!.ToString(), Does.Contain("another school exists"));
        Assert.That(await SnapshotDerivedAsync(database), Is.EqualTo(derived));

        await database.ExecuteAsync("DELETE FROM \"schools\" WHERE \"Id\" = 'school-pilot-b'");
        await SchoolSchema.TightenAsync(database.Options);
        Assert.ThrowsAsync<SchoolBackfillRefusedException>(() => database.Backfill().RunAsync(run), "entry is disabled after tightening");
        await using (var platform = database.Platform())
        {
            platform.Schools.Add(new SchoolModel { Id = "school-pilot-b", Slug = "pilot-b", Name = "B" });
            await platform.SaveChangesAsync();
        }

        Assert.That(Assert.CatchAsync(() => database.MigrateToAsync(SchoolSchema.ExpansionMigration))!.ToString(),
            Does.Contain("rollback refused"), "a dual-school database can never return to the single-school structure");
    }

    [Test]
    public async Task V05_ConcurrentLegacyWriters_ConvergeToAnExactExpectedSet()
    {
        await using var database = await SchoolDatabase.CreateLegacyAsync(provider);
        await SchoolSchema.ExpandAsync(database.Options);
        const int rounds = 40;
        using var started = new SemaphoreSlim(0, 1);
        var writer = Task.Run(async () =>
        {
            await started.WaitAsync();
            for (var i = 0; i < rounds; i++)
            {
                await using var legacy = database.Legacy();
                var id = $"{(char)('0' + i % 10)}{i:D3}-concurrent"; // 主键散布在已处理与未处理区间
                legacy.Users.Add(new LegacyUser { Id = id, Name = "v1", Password = "x" });
                legacy.Posts.Add(new LegacyPost { Id = id, Title = "v1", Content = "c", UserId = id, Images = [$"/uploads/{id}.png"] });
                await legacy.SaveChangesAsync();
                if (i % 4 == 0) await legacy.Users.Where(u => u.Id == id).ExecuteDeleteAsync();
                else await legacy.Users.Where(u => u.Id == id).ExecuteUpdateAsync(s => s.SetProperty(u => u.Name, "v2"));
            }
        });
        var released = 0;
        var run = new SchoolBackfillOptions("concurrent", 1)
        {
            AfterChunk = async (_, _) =>
            {
                if (Interlocked.Exchange(ref released, 1) == 0) started.Release();
                await Task.Delay(2);
            }
        };
        await database.Backfill().RunAsync(run);
        await writer;
        // 停写后的最终补差
        await database.Backfill().RunAsync(run);
        var report = await database.Backfill().ReconcileAsync(run);
        Assert.That(report.Passed, Is.True, JsonSerializer.Serialize(report));
        Assert.That(report.Tables.Single(t => t.Table == "users").Actual, Is.EqualTo(6 + rounds - rounds / 4));
        Assert.That(await database.CountAsync("SELECT COUNT(*) FROM \"school_members\" WHERE \"Name\" = 'v1'"), Is.Zero);
        Assert.That(await database.CountAsync("SELECT COUNT(*) FROM \"school_members\" WHERE \"Name\" = 'v2'"), Is.EqualTo(rounds - rounds / 4));
        Assert.That(await database.CountAsync("SELECT COUNT(*) FROM \"attachment_references\" WHERE \"OwnerId\" LIKE '%-concurrent'"), Is.EqualTo(rounds - rounds / 4));
        await SchoolSchema.TightenAsync(database.Options);
    }

    private static async Task<List<string>> SnapshotDerivedAsync(SchoolDatabase database)
    {
        var rows = new List<string>();
        foreach (var table in new[] { "school_members", "external_identities", "attachments", "attachment_references", "school_backfill_batches", "school_backfill_checkpoints", "school_change_log" }
                     .Concat(SyntheticLegacyBaseline.ExpectedLegacyTables))
            rows.AddRange((await database.QueryAsync($"SELECT * FROM \"{table}\"")).Select(r => table + ": " + r).Order(StringComparer.Ordinal));
        return rows;
    }
}
