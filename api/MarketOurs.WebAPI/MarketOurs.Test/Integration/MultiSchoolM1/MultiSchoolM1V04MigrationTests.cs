using System.Data.Common;
using System.Text.Json;
using MarketOurs.Data;
using MarketOurs.Data.Schools;
using MarketOurs.Test.MultiSchool;
using Microsoft.EntityFrameworkCore;
using LegacyComment = MarketOurs.Test.MultiSchool.LegacyV24.CommentModel;
using LegacyTag = MarketOurs.Test.MultiSchool.LegacyV24.PostTagModel;
using LegacyUser = MarketOurs.Test.MultiSchool.LegacyV24.UserModel;

namespace MarketOurs.Test.Integration.MultiSchoolM1;

/// <summary>V04：旧库扩展 → 回填 → 对账 → 收紧 → 回退，全部旧表双向差集。</summary>
[TestFixture(Provider.Sqlite)]
[TestFixture(Provider.Postgres)]
[Category("Integration")]
public class MultiSchoolM1V04MigrationTests(Provider provider) : IntegrationTestBase
{
    protected override bool RequireIntegrationGate => true;

    [Test]
    public async Task V04_LegacyDatabase_AllHistoryBelongsToXauat_AndNothingElseChanges()
    {
        await using var database = await SchoolDatabase.CreateLegacyAsync(provider);
        var columns = await database.LegacyColumnsAsync();
        var before = await database.DumpAsync(columns);
        Assert.That(before.Values.All(rows => rows.Count > 0), Is.True, "every legacy table must hold synthetic rows");

        await SchoolSchema.ExpandAsync(database.Options);
        Assert.That(SchoolDatabase.Difference(before, await database.DumpAsync(columns)), Is.Empty);
        var early = Assert.CatchAsync(() => SchoolSchema.TightenAsync(database.Options));
        Assert.That(early!.ToString(), Does.Contain("backfill has not been reconciled"));
        await using (var context = new MarketContext(database.Options))
            Assert.That((await context.Database.GetAppliedMigrationsAsync()).Last(), Is.EqualTo(SchoolSchema.ExpansionMigration));

        var run = new SchoolBackfillOptions("v04", 2) { Reviewer = "synthetic-reviewer" };
        await database.Backfill().RunAsync(run);
        var report = await database.Backfill().ReconcileAsync(run);
        TestContext.Out.WriteLine(JsonSerializer.Serialize(report));
        Assert.That(report.Passed, Is.True, JsonSerializer.Serialize(report.Blockers));
        Assert.That(report.KnownAnomalies["report-target-missing"], Is.EqualTo(new[] { "legacy-rep-002-orphan" }));

        await SchoolSchema.TightenAsync(database.Options);
        Assert.That(SchoolDatabase.Difference(before, await database.DumpAsync(columns)), Is.Empty);
        foreach (var table in SyntheticLegacyBaseline.ExpectedLegacyTables.Where(t => t != "users"))
            Assert.That(await database.QueryAsync($"SELECT DISTINCT \"SchoolId\" FROM \"{table}\""),
                Is.EqualTo(new[] { XauatSchool.Id }), table);

        Assert.That(await database.QueryAsync(
                "SELECT \"Id\", \"AccountId\", \"Status\", \"Role\", \"JoinSource\" FROM \"school_members\" ORDER BY \"Id\""),
            Is.EqualTo(new[]
            {
                Member(SyntheticLegacyBaseline.UserA1Id), Member(SyntheticLegacyBaseline.UserAdminId, role: "SchoolAdmin"),
                Member(SyntheticLegacyBaseline.UserDisabledId, "Suspended"), Member(SyntheticLegacyBaseline.UserNoEmailId),
                Member(SyntheticLegacyBaseline.UserOAuthId), Member(SyntheticLegacyBaseline.UserSchoolRoleId)
            }));
        Assert.That(await database.CountAsync("SELECT COUNT(*) FROM \"school_members\" WHERE \"VerifiedAt\" IS NOT NULL"), Is.Zero);
        Assert.That(await database.CountAsync("SELECT COUNT(*) FROM \"platform_roles\""), Is.Zero);
        Assert.That(await database.QueryAsync("SELECT \"AccountId\", \"Subject\" FROM \"external_identities\" ORDER BY \"Subject\""),
            Has.Count.EqualTo(4).And.All.StartsWith(SyntheticLegacyBaseline.UserOAuthId));
        Assert.That(await database.CountAsync("SELECT COUNT(*) FROM \"attachment_references\""), Is.EqualTo(6));

        await AssertTightenedColumnsAsync(database);
        await using (var context = database.Bound(SchoolContext.LegacyXauat))
        {
            Assert.That(await context.Posts.Include(p => p.Member).Include(p => p.LikeUsers).CountAsync(), Is.EqualTo(4));
            Assert.That(await context.Commits.CountAsync(c => c.ParentComment!.PostId == c.PostId), Is.EqualTo(1));
        }

        // 仅 xauat 时可以逐级回退，旧版应用继续可用；回退后旧批次失效，必须以新批次重新对账才能再次收紧。
        await database.MigrateToAsync(SchoolSchema.ExpansionMigration);
        Assert.That(SchoolDatabase.Difference(before, await database.DumpAsync(columns)), Is.Empty);
        Assert.CatchAsync(() => SchoolSchema.TightenAsync(database.Options));
        Assert.ThrowsAsync<SchoolBackfillRefusedException>(() => database.Backfill().RunAsync(run));
        run = new SchoolBackfillOptions("v04-second");
        await database.Backfill().RunAsync(run);
        Assert.That((await database.Backfill().ReconcileAsync(run)).Passed, Is.True);
        await SchoolSchema.TightenAsync(database.Options);

        await database.MigrateToAsync(SchoolSchema.ExpansionMigration);
        await database.MigrateToAsync(SchoolSchema.LegacyBaselineMigration);
        Assert.That(SchoolDatabase.Difference(before, await database.DumpAsync(columns)), Is.Empty);
        foreach (var (table, names) in await database.LegacyColumnsAsync())
            Assert.That(names, Is.EquivalentTo(columns[table]), table);
        await using var legacy = database.Legacy();
        legacy.Users.Add(new LegacyUser { Id = "after-rollback", Name = "s", Password = "x" });
        Assert.That(await legacy.SaveChangesAsync(), Is.EqualTo(1));

        static string Member(string id, string status = "Active", string role = "Member") => $"{id} | {id} | {status} | {role} | Legacy";
    }

    [Test]
    public async Task V04_DirtyHistory_IsReportedAsBlockingEvidence_AndNeverRepairedAutomatically()
    {
        await using var database = await SchoolDatabase.CreateLegacyAsync(provider);
        await using (var legacy = database.Legacy())
        {
            legacy.Commits.Add(new LegacyComment
            {
                Id = "dirty-cross-post", Content = "x", PostId = SyntheticLegacyBaseline.PostApproved2Id,
                ParentCommentId = SyntheticLegacyBaseline.CommentRootId, UserId = SyntheticLegacyBaseline.UserA1Id
            });
            legacy.PostTags.Add(new LegacyTag { Id = "dirty-tag", Name = " 二手闲置 " });
            legacy.Users.Add(new LegacyUser { Id = "dirty-identity", Name = "d", Password = "x", GithubId = "gh-synth-1001" });
            await legacy.SaveChangesAsync();
        }

        var columns = await database.LegacyColumnsAsync();
        var before = await database.DumpAsync(columns);
        await SchoolSchema.ExpandAsync(database.Options);
        var run = new SchoolBackfillOptions("dirty");
        await database.Backfill().RunAsync(run);
        var report = await database.Backfill().ReconcileAsync(run);
        Assert.Multiple(() =>
        {
            Assert.That(report.Passed, Is.False);
            Assert.That(report.Blockers.Keys, Is.EquivalentTo(new[]
                { "comment-parent-cross-post", "duplicate-normalized-tag", "duplicate-external-identity:GithubId" }));
            Assert.That(report.Blockers["comment-parent-cross-post"], Is.EqualTo(new[] { "dirty-cross-post" }));
            Assert.That(report.Blockers["duplicate-external-identity:GithubId"],
                Is.EquivalentTo(new[] { "dirty-identity", SyntheticLegacyBaseline.UserOAuthId }));
        });
        Assert.That(SchoolDatabase.Difference(before, await database.DumpAsync(columns)), Is.Empty);
        Assert.CatchAsync(() => SchoolSchema.TightenAsync(database.Options));

        // 人工处置后以同一批次续跑并重新对账。
        await using (var legacy = database.Legacy())
        {
            await legacy.Commits.Where(c => c.Id == "dirty-cross-post").ExecuteUpdateAsync(s => s.SetProperty(c => c.ParentCommentId, (string?)null));
            await legacy.PostTags.Where(t => t.Id == "dirty-tag").ExecuteUpdateAsync(s => s.SetProperty(t => t.Name, "二手闲置-旧"));
            await legacy.Users.Where(u => u.Id == "dirty-identity").ExecuteUpdateAsync(s => s.SetProperty(u => u.GithubId, (string?)null));
        }

        await database.Backfill().RunAsync(run);
        report = await database.Backfill().ReconcileAsync(run);
        Assert.That(report.Passed, Is.True, JsonSerializer.Serialize(report));
        Assert.That(report.RunNumber, Is.EqualTo(2));
        await SchoolSchema.TightenAsync(database.Options);
        Assert.That(await database.CountAsync("SELECT COUNT(*) FROM \"external_identities\" WHERE \"Subject\" = 'gh-synth-1001'"), Is.EqualTo(1));
    }

    [Test]
    public async Task V04_FreshInstall_And_ModelSnapshot_AreConsistent()
    {
        Assert.That(XauatSchool.Derive(XauatSchool.Slug), Is.EqualTo(XauatSchool.Id));
        await using var database = await SchoolDatabase.CreateCurrentAsync(provider);
        await using var context = new MarketContext(database.Options);
        var applied = (await context.Database.GetAppliedMigrationsAsync()).ToList();
        Assert.That(applied, Has.Count.EqualTo(29));
        Assert.That(applied.Skip(24), Is.EqualTo(new[] { SchoolSchema.ExpansionMigration, SchoolSchema.TightenMigration, SchoolSchema.AccountsMigration, SchoolSchema.BusinessMigration, SchoolSchema.JoinRequestsMigration }));
        // 快照由 PostgreSQL 提供程序生成。
        if (provider == Provider.Postgres) Assert.That(context.Database.HasPendingModelChanges(), Is.False);
        Assert.That(await database.QueryAsync("SELECT \"Id\", \"Slug\" FROM \"schools\""),
            Is.EqualTo(new[] { $"{XauatSchool.Id} | xauat" }));
        await AssertTightenedColumnsAsync(database);
    }

    /// <summary>归属列非空、没有任何默认值；变更触发器已移除。</summary>
    private async Task AssertTightenedColumnsAsync(SchoolDatabase database)
    {
        foreach (var table in SyntheticLegacyBaseline.ExpectedLegacyTables.Where(t => t != "users"))
        {
            var column = provider == Provider.Postgres
                ? await database.QueryAsync($"SELECT is_nullable, column_default FROM information_schema.columns WHERE table_name = '{table}' AND column_name = 'SchoolId'")
                : await database.QueryAsync($"SELECT CASE \"notnull\" WHEN 1 THEN 'NO' ELSE 'YES' END, dflt_value FROM pragma_table_info('{table}') WHERE name = 'SchoolId'");
            Assert.That(column, Is.EqualTo(new[] { "NO | <null>" }), table);
        }

        Assert.That(await database.CountAsync(provider == Provider.Postgres
            ? "SELECT COUNT(*) FROM pg_trigger WHERE tgname LIKE 'school_capture%'"
            : "SELECT COUNT(*) FROM sqlite_master WHERE type = 'trigger'"), Is.Zero);
        if (provider == Provider.Sqlite)
        {
            Assert.That(await database.QueryAsync("PRAGMA foreign_key_check"), Is.Empty);
            Assert.That(await database.CountAsync("SELECT COUNT(*) FROM sqlite_master WHERE name LIKE 'ef_temp%'"), Is.Zero);
        }
        else
        {
            Assert.That(await database.CountAsync("SELECT COUNT(*) FROM pg_indexes WHERE indexname IN ('posts_search_idx', 'teacher_comments_search_idx') AND indexdef LIKE '%SchoolId%'"), Is.EqualTo(2));
        }
    }
}
