using MarketOurs.Test.Integration.MultiSchoolM1;
using MarketOurs.Test.Integration.MultiSchoolM2;

namespace MarketOurs.Test.Integration.MultiSchoolM3;

/// <summary>V22：游客、外校管理员、本校成员与审核员的读取矩阵，以及旧接口使用同一 ID。</summary>
[TestFixture(Provider.Sqlite)]
[TestFixture(Provider.Postgres)]
[Category("Integration")]
public class MultiSchoolM3V22ReadScopeTests(Provider provider) : BusinessTestBase(provider)
{
    private static readonly string[] Private = ["@synthetic", "accountId", "acct-", "\"reviewedBy\"", "aiReason", "password", "pushToken", "\"email\"", "\"phone\""];

    private static void NoPrivateFields(Reply reply)
    {
        foreach (var word in Private) Assert.That(reply.Text, Does.Not.Contain(word).IgnoreCase, reply.Text);
    }

    private async Task MatrixAsync(string slug, (string Path, int Guest, int Foreign, int Member, int Moderator)[] cases, string foreign, string member, string moderator)
    {
        foreach (var c in cases)
        {
            var path = $"/v2/s/{slug}/{c.Path}";
            var replies = new[] { await Host.GetAsync(path), await Host.GetAsync(path, foreign), await Host.GetAsync(path, member), await Host.GetAsync(path, moderator) };
            Assert.That(replies.Select(r => r.Status), Is.EqualTo(new[] { c.Guest, c.Foreign, c.Member, c.Moderator }), c.Path + "\n" + string.Join("\n", replies.Select(r => r.Text[..Math.Min(200, r.Text.Length)])));
            foreach (var reply in replies) NoPrivateFields(reply);
        }
    }

    [Test]
    public async Task V22_MembersOnlySchool_RevealsNothingToOutsiders_IncludingThroughOldRoutes()
    {
        var (foreign, member, moderator) = (await TokenAsync(A, AAdmin), await TokenAsync(B, B2), await TokenAsync(B, BMod));
        await MatrixAsync(B,
        [
            ("Post", 401, 403, 200, 200), ("Post/hot", 401, 403, 200, 200), ("Post/search?keyword=x", 401, 403, 200, 200), ("Post/mine", 401, 403, 200, 200),
            ("Post/pending", 401, 403, 403, 200), ("Comment/pending", 401, 403, 403, 200), ("Post/fx-b-post-1", 404, 404, 200, 200),
            ("Post/fx-b-post-pending", 404, 404, 404, 200), ("Post/fx-b-post-1/comments", 404, 404, 200, 200), ("Comment/fx-b-c-root", 404, 404, 200, 200),
            ("members/" + B1Member, 404, 404, 200, 200), ("members/" + B1Member + "/posts", 401, 403, 200, 200), ("members/" + B1Member + "/followers", 401, 403, 200, 200),
            ("members/me/blocks", 401, 403, 200, 200), ("PostTag", 401, 403, 200, 200), ("PostTag/all", 401, 403, 403, 200), ("admin/sensitive-words", 401, 403, 403, 200),
            ("Notification", 401, 403, 200, 200), ("Notification/unread-count", 401, 403, 200, 200), ("Notification/settings", 401, 403, 200, 200),
            ("Report", 401, 403, 403, 200), ("TeacherComment/search", 401, 403, 200, 200), ("TeacherComment/courses", 401, 403, 200, 200),
            ("TeacherComment/member/" + B1Member, 401, 403, 200, 200), ("TeacherComment/pending", 401, 403, 403, 200), ("admin/members", 401, 403, 403, 403)
        ], foreign, member, moderator);

        var info = await Host.GetAsync($"/v2/s/{B}/info");
        Assert.That((info.Str("status"), info.Str("joinPolicy"), info.Data["features"]!["hotList"]!.GetValue<bool>()), Is.EqualTo(("Pilot", "Invite", true)), info.Text);
        Assert.That(info.Text, Does.Not.Contain(BId), "internal identifiers stay private");
        Assert.That((await Host.GetAsync("/v2/s/no-such/info")).Status, Is.EqualTo(404));

        // 与完全不存在的 ID 响应一致，不能据此探知存在性。
        foreach (var path in new[] { "Post", "Comment", "members", "File" })
        {
            var known = path switch { "Post" => "fx-b-post-1", "Comment" => "fx-b-c-root", "members" => B1Member, _ => await UploadOneAsync(B, await TokenAsync(B, B1)) };
            var (real, fake) = (await Host.GetAsync($"/v2/s/{B}/{path}/{known}", foreign), await Host.GetAsync($"/v2/s/{B}/{path}/no-such-id", foreign));
            Assert.That((real.Status, real.Json!["errorCode"]!.ToString(), real.Json["message"]!.ToString()), Is.EqualTo((fake.Status, fake.Json!["errorCode"]!.ToString(), fake.Json["message"]!.ToString())), path);
        }

        // 同一 ID 查旧接口：旧路由只认 xauat。
        foreach (var token in new[] { null, foreign })
        {
            foreach (var path in new[] { "/Post/fx-b-post-1", "/Post/fx-b-post-1/comments", "/Comment/fx-b-c-root", "/User/public/" + B1Member })
                Assert.That((await Host.GetAsync(path, token)).Status, Is.EqualTo(404), path);
            foreach (var path in new[] { "/TeacherComment/user/" + B1Member, "/Post/user/" + B1Member, $"/Follow/users/{B1Member}/followers", $"/Follow/users/{B1Member}/following" })
            {
                var reply = await Host.GetAsync(path, token);
                Assert.That(Items(reply), Is.Empty, path + reply.Text);
            }
        }

        // 旧接口不接受乙校会话：需要登录的返回 401，公开列表只按游客给出甲校内容。
        foreach (var path in new[] { "/Notification", "/User/profile", "/TeacherComment/mine", "/Follow/block" })
            Assert.That((await Host.GetAsync(path, member)).Status, Is.EqualTo(401), path);
        Assert.That(Ids(await Host.GetAsync("/Post", member)), Is.EquivalentTo(new[] { "fx-a-post-1", "fx-a-post-2" }));
        // 列表与总数不含待审。
        Assert.That((await Host.GetAsync($"/v2/s/{B}/Post", member)).Data["total"]!.GetValue<int>(), Is.EqualTo(3));
        // 通知只属于本人。
        Assert.That(Ids(await Host.GetAsync($"/v2/s/{B}/Notification", member)), Is.Empty);
        Assert.That(Ids(await Host.GetAsync($"/v2/s/{B}/Notification", await TokenAsync(B, B1))), Is.EqualTo(new[] { "fx-b-notif-1" }));
    }

    [Test]
    public async Task V22_PublicSchool_GuestsSeeOnlyPublicFields()
    {
        var (b1, foreign, member) = (await TokenAsync(B, B1), await TokenAsync(A, AAdmin), await TokenAsync(A, A1));
        foreach (var token in new[] { null, b1 })
        {
            var post = await Host.GetAsync($"/v2/s/{A}/Post/fx-a-post-1", token);
            Assert.That(post.Status, Is.EqualTo(200));
            Assert.That((post.Data["isLiked"], post.Data["isDisliked"], post.Data["rejectionReason"]), Is.EqualTo(((object?)null, (object?)null, (object?)null)));
            Assert.That(post.Data["author"]!.AsObject().Select(p => p.Key), Is.EqualTo(new[] { "id", "name", "avatar" }));
            NoPrivateFields(post);
            Assert.That((await Host.GetAsync($"/v2/s/{A}/Post/fx-a-post-pending", token)).Status, Is.EqualTo(404));
            var profile = await Host.GetAsync($"/v2/s/{A}/members/{A1}", token);
            Assert.That(profile.Data.AsObject().Where(p => p.Value != null).Select(p => p.Key), Is.EqualTo(new[] { "id", "name", "avatar" }), profile.Text);
            Assert.That((await Host.GetAsync($"/v2/s/{A}/members/{A1}/followers", token)).Status, Is.EqualTo(token == null ? 401 : 403));
            Assert.That((await Host.GetAsync($"/v2/s/{A}/TeacherComment/search", token)).Status, Is.EqualTo(200), "xauat keeps its published reviews");
            Assert.That((await Host.GetAsync($"/v2/s/{A}/Notification", token)).Status, Is.EqualTo(token == null ? 401 : 403));
        }

        Assert.That((await Host.GetAsync($"/v2/s/{A}/members/{A2}", member)).Data["isFollowing"]!.GetValue<bool>(), Is.True);

        // 旧接口：审核后游客看不到审核人，管理员仍可见。
        Assert.That((await Host.PutAsync("/Post/fx-a-post-1/review", new { isReview = true }, foreign)).Status, Is.EqualTo(200));
        Assert.That((await Host.PutAsync("/Comment/fx-a-c-root/review", new { isReview = true }, foreign)).Status, Is.EqualTo(200));
        foreach (var path in new[] { "/Post/fx-a-post-1", "/Post", "/Post/hot", "/Post/search?keyword=A1", "/Post/user/" + A1, "/Post/fx-a-post-1/comments", "/Comment", "/Comment/fx-a-c-root", "/TeacherComment/search" })
        {
            var guest = await Host.GetAsync(path);
            Assert.That(guest.Status, Is.EqualTo(200), path + guest.Text);
            Assert.That(guest.Text, Does.Not.Contain(AAdmin).And.Not.Contain("@synthetic"), path);
        }

        Assert.That((await Host.GetAsync("/Post/fx-a-post-1", foreign)).Str("reviewedBy"), Is.EqualTo(AAdmin));
    }

    /// <summary>乙校改为公开后，外校管理员按游客读取；评价与成员资料仍仅限校内。</summary>
    [Test]
    public async Task V22_PublicPilotCopy_TreatsForeignAdministratorsAsGuests()
    {
        await Host.Database.ExecuteAsync($"UPDATE \"schools\" SET \"ReadPolicy\" = 'Public' WHERE \"Id\" = '{BId}'");
        var (foreign, member, moderator) = (await TokenAsync(A, AAdmin), await TokenAsync(B, B2), await TokenAsync(B, BMod));
        await MatrixAsync(B,
        [
            ("Post", 200, 200, 200, 200), ("Post/fx-b-post-1", 200, 200, 200, 200), ("Post/fx-b-post-pending", 404, 404, 404, 200), ("Post/pending", 401, 403, 403, 200),
            ("Post/fx-b-post-1/comments", 200, 200, 200, 200), ("PostTag", 200, 200, 200, 200), ("members/" + B1Member, 200, 200, 200, 200),
            ("members/" + B1Member + "/following", 401, 403, 200, 200), ("TeacherComment/search", 401, 403, 200, 200), ("TeacherComment/course/summary?courseName=x", 401, 403, 200, 200)
        ], foreign, member, moderator);
        var profile = await Host.GetAsync($"/v2/s/{B}/members/{B1Member}", foreign);
        Assert.That(profile.Data.AsObject().Where(p => p.Value != null).Select(p => p.Key), Is.EqualTo(new[] { "id", "name", "avatar" }));
    }
}
