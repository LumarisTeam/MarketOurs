using System.Data.Common;
using MarketOurs.Data.DataModels;
using MarketOurs.Data.Schools;
using MarketOurs.DataAPI.Repos;
using MarketOurs.Test.MultiSchool;
using Microsoft.EntityFrameworkCore;

namespace MarketOurs.Test.Integration.MultiSchoolM1;

/// <summary>V06：绕过应用直接写库，由数据库约束拒绝非法关系；合法操作不受影响。</summary>
[TestFixture(Provider.Sqlite)]
[TestFixture(Provider.Postgres)]
[Category("Integration")]
public class MultiSchoolM1V06ConstraintTests(Provider provider) : IntegrationTestBase
{
    private const string A = XauatSchool.Id;
    private const string B = DualSchoolFixtureFactory.SchoolBId;
    private const string A1 = DualSchoolFixtureFactory.A1LegacyId;
    private const string B1 = DualSchoolFixtureFactory.B1MemberId;
    private const string Now = "CURRENT_TIMESTAMP";

    protected override bool RequireIntegrationGate => true;

    [Test]
    public async Task V06_DatabaseRejectsEveryCrossSchoolOrCrossPostRelation()
    {
        await using var database = await SchoolDatabase.CreateCurrentAsync(provider);
        await DualSchoolDatabase.SeedAsync(database);
        var tagA = MarketOurs.Data.DataTool.ToMd5Hash(DualSchoolFixtureDataset.SharedTagName);
        const string tagB = "tag-pilot-b-secondhand";

        // 同一语句的合法形式先成功，再证明仅替换学校或成员就被拒绝。
        await Accept(Post("ok-post", A, A1, tagA));
        await Reject("cross-school author", Post("x1", A, B1, tagA));
        await Reject("author exists only in A", Post("x2", B, A1, tagB));
        await Reject("cross-school tag", Post("x3", A, A1, tagB));
        await Reject("unknown school", Post("x4", "missing", A1, null));
        await Reject("null school", Post("x5", null, A1, null));

        await Accept(Comment("ok-comment", A, "fx-a-post-1", A1, "fx-a-c-root"));
        await Reject("cross-school post", Comment("c1", A, "fx-b-post-1", A1, null));
        await Reject("cross-school commenter", Comment("c2", A, "fx-a-post-1", B1, null));
        await Reject("cross-post parent", Comment("c3", A, "fx-a-post-2", A1, "fx-a-c-root"));
        await Reject("cross-school parent", Comment("c4", A, "fx-a-post-1", A1, "fx-b-c-root"));

        foreach (var (table, first, second, ownFirst, ownSecond, foreignFirst, foreignSecond) in new[]
                 {
                     ("PostModelUserModel", "LikePostsId", "LikeUsersId", "fx-a-post-1", A1, "fx-b-post-1", B1),
                     ("PostModelUserModel1", "DislikesPostsId", "DislikeUsersId", "fx-a-post-1", A1, "fx-b-post-1", B1),
                     ("CommentModelUserModel", "LikeCommentsId", "LikeUsersId", "fx-a-c-root", A1, "fx-b-c-root", B1),
                     ("CommentModelUserModel1", "DislikesCommentsId", "DislikeUsersId", "fx-a-c-root", A1, "fx-b-c-root", B1),
                     ("user_follows", "FollowersId", "FollowingId", "legacy-xauat-u-a2", A1, B1, "mbr-pilot-b-2"),
                     ("user_blocks", "BlockedById", "BlockedUsersId", "legacy-xauat-u-a2", A1, B1, "mbr-pilot-b-2")
                 })
        {
            await Accept(Relation(A, ownFirst, ownSecond));
            await Reject($"{table} foreign first", Relation(A, foreignFirst, "legacy-xauat-u-mod"));
            await Reject($"{table} foreign second", Relation(A, ownFirst, foreignSecond));
            await Reject($"{table} wrong school", Relation(B, ownFirst, "legacy-xauat-u-mod"));

            string Relation(string school, string x, string y) =>
                $"INSERT INTO \"{table}\" (\"SchoolId\", \"{first}\", \"{second}\") VALUES ('{school}', '{x}', '{y}')";
        }

        await Reject("cross-school recipient",
            $"INSERT INTO \"notifications\" (\"Id\", \"SchoolId\", \"UserId\", \"Title\", \"Content\", \"Type\", \"IsRead\", \"CreatedAt\") SELECT 'n1', '{A}', '{B1}', 't', 'c', 0, \"IsRead\", {Now} FROM \"notifications\" WHERE \"Id\" = 'fx-a-notif-1'");
        await Reject("cross-school teacher comment",
            $"INSERT INTO \"teacher_comments\" (\"Key\", \"SchoolId\", \"UserId\", \"TeacherName\", \"CourseName\") VALUES ('t1', '{A}', '{B1}', 't', 'c')");
        await Reject("cross-school reporter", $"UPDATE \"reports\" SET \"ReporterMemberId\" = '{B1}' WHERE \"Id\" = 'fx-a-rep-1'");
        await Reject("moving a post between schools", $"UPDATE \"posts\" SET \"SchoolId\" = '{B}' WHERE \"Id\" = 'fx-a-post-1'");

        async Task Accept(string sql) => Assert.That(await database.ExecuteAsync(sql), Is.EqualTo(1), sql);
        async Task Reject(string reason, string sql)
        {
            try { await database.ExecuteAsync(sql); }
            catch (DbException) { return; }
            Assert.Fail($"database accepted {reason}: {sql}");
        }

        static string Quote(string? value) => value == null ? "NULL" : $"'{value}'";
        string Post(string id, string? school, string author, string? tag) =>
            $"INSERT INTO \"posts\" (\"Id\", \"SchoolId\", \"UserId\", \"TagId\", \"Title\", \"Content\", \"Images\", \"CreatedAt\", \"UpdatedAt\", \"Likes\", \"Dislikes\", \"Watch\", \"IsReview\") " +
            $"SELECT '{id}', {Quote(school)}, '{author}', {Quote(tag)}, 't', 'c', \"Images\", {Now}, {Now}, 0, 0, 0, \"IsReview\" FROM \"posts\" WHERE \"Id\" = 'fx-a-post-2'";
        string Comment(string id, string school, string post, string author, string? parent) =>
            $"INSERT INTO \"comments\" (\"Id\", \"SchoolId\", \"PostId\", \"UserId\", \"ParentCommentId\", \"Content\", \"Images\", \"CreatedAt\", \"UpdatedAt\", \"Likes\", \"Dislikes\", \"IsReview\") " +
            $"SELECT '{id}', '{school}', '{post}', '{author}', {Quote(parent)}, 'c', \"Images\", {Now}, {Now}, 0, 0, \"IsReview\" FROM \"comments\" WHERE \"Id\" = 'fx-a-c-root'";
    }

    [Test]
    public async Task V06_OneCurrentMembershipPerAccount_IsDecidedByTheDatabase()
    {
        await using var database = await SchoolDatabase.CreateCurrentAsync(provider);
        await DualSchoolDatabase.SeedAsync(database);

        Assert.ThrowsAsync<DbUpdateException>(() => Join(A1, DualSchoolDatabase.B, "second-active"));
        Assert.ThrowsAsync<DbUpdateException>(() => Join("legacy-xauat-u-suspended", DualSchoolDatabase.B, "after-freeze"));
        Assert.ThrowsAsync<DbUpdateException>(() => Join(A1, DualSchoolDatabase.A, "duplicate-in-school"));
        await Join("legacy-xauat-u-left", DualSchoolDatabase.B, "left-then-joined");
        Assert.That(await database.QueryAsync("SELECT \"SchoolId\", \"Status\" FROM \"school_members\" WHERE \"AccountId\" = 'legacy-xauat-u-left' ORDER BY \"Status\""),
            Is.EqualTo(new[] { $"{B} | Active", $"{A} | Left" }));

        // 两个并发入校请求最多一个提交。
        var results = await Task.WhenAll(new[] { DualSchoolDatabase.A, DualSchoolDatabase.B }.Select(async (school, i) =>
        {
            try { await Join("acct-unbound-user", school, "race-" + i); return true; }
            catch (DbUpdateException) { return false; }
        }));
        Assert.That(results.Count(won => won), Is.EqualTo(1));

        async Task Join(string account, SchoolContext school, string member)
        {
            await using var context = database.Bound(school);
            context.SchoolMembers.Add(new SchoolMemberModel { Id = member, AccountId = account, Name = "s" });
            await context.SaveChangesAsync();
        }
    }

    [Test]
    public async Task V06_TagsAndSensitiveWords_AreUniquePerSchool_AndDeletionKeepsSchool()
    {
        await using var database = await SchoolDatabase.CreateCurrentAsync(provider);
        await DualSchoolDatabase.SeedAsync(database);
        foreach (var school in new[] { DualSchoolDatabase.A, DualSchoolDatabase.B })
        {
            await using var context = database.Bound(school);
            context.PostTags.Add(new PostTagModel { Id = "new-" + school.Slug, Name = "同名标签", IsActive = false });
            context.SensitiveWords.Add(new SensitiveWordModel { Word = "synthetic" });
            await context.SaveChangesAsync();
        }

        await using (var context = database.Bound(DualSchoolDatabase.A))
        {
            context.PostTags.Add(new PostTagModel { Id = "dup", Name = "  同名标签 " });
            Assert.ThrowsAsync<DbUpdateException>(() => context.SaveChangesAsync(), "soft-deleted tags still own their name");
        }

        await using (var context = database.Bound(DualSchoolDatabase.A))
        {
            context.SensitiveWords.Add(new SensitiveWordModel { Word = "synthetic" });
            Assert.ThrowsAsync<DbUpdateException>(() => context.SaveChangesAsync());
        }

        // 直接删除仍被引用的标签由数据库拒绝；仓储先解除标签再删除，帖子保留归属，另一校同名标签不变。
        const string tagB = "tag-pilot-b-secondhand";
        Assert.CatchAsync<DbException>(() => database.ExecuteAsync($"DELETE FROM \"post_tags\" WHERE \"Id\" = '{tagB}'"));
        Assert.That(await Tags(DualSchoolDatabase.A).DeleteAsync(tagB), Is.False);
        Assert.That(await Tags(DualSchoolDatabase.B).DeleteAsync(tagB), Is.True);
        Assert.That(await database.QueryAsync($"SELECT DISTINCT \"SchoolId\", \"TagId\" FROM \"posts\" WHERE \"Id\" LIKE 'fx-b%'"),
            Is.EqualTo(new[] { $"{B} | <null>" }));
        Assert.That(await database.CountAsync("SELECT COUNT(*) FROM \"posts\" WHERE \"Id\" LIKE 'fx-a%' AND \"TagId\" IS NOT NULL"), Is.EqualTo(3));

        PostTagRepo Tags(SchoolContext school) => new(new BoundFactory(database, school));
    }
}

/// <summary>以固定学校借出会话的测试工厂。</summary>
public sealed class BoundFactory(SchoolDatabase database, SchoolContext school) : IDbContextFactory<MarketOurs.Data.MarketContext>
{
    public MarketOurs.Data.MarketContext CreateDbContext() => database.Bound(school);
}
