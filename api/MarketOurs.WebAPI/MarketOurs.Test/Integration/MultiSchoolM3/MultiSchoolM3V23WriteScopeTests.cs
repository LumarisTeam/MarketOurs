using MarketOurs.Test.Integration.MultiSchoolM1;
using MarketOurs.Test.Integration.MultiSchoolM2;

namespace MarketOurs.Test.Integration.MultiSchoolM3;

/// <summary>V23：每种写入先证明本校成功，再证明替换为外校对象后外校行、计数、关系、事件与收件人零变化。</summary>
[TestFixture(Provider.Sqlite)]
[TestFixture(Provider.Postgres)]
[Category("Integration")]
public class MultiSchoolM3V23WriteScopeTests(Provider provider) : BusinessTestBase(provider)
{
    [Test]
    public async Task V23_OwnSchoolWritesSucceed_ForeignTargetsNeverChange()
    {
        var (b1, b2, mod, admin) = (await TokenAsync(B, B1), await TokenAsync(B, B2), await TokenAsync(B, BMod), await TokenAsync(B, BAdmin));
        const string root = "/v2/s/" + B;
        async Task Ok(Task<Reply> request) { var r = await request; Assert.That(r.Status, Is.EqualTo(200), r.Text); }

        // 本校正向
        var liked = await Host.PostAsync(root + "/Post/fx-b-post-2/like", null, b1);
        Assert.That((liked.Data["isLiked"]!.GetValue<bool>(), liked.Data["likeCount"]!.GetValue<int>()), Is.EqualTo((true, 1)), liked.Text);
        await Ok(Host.PostAsync(root + "/Post/fx-b-post-2/dislike", null, b1));
        await Ok(Host.PostAsync(root + "/Comment/fx-b-c-root/like", null, b1));
        await RunEventsAsync();
        Assert.That(await Host.Database.QueryAsync("SELECT \"Likes\", \"Dislikes\" FROM \"posts\" WHERE \"Id\" = 'fx-b-post-2'"), Is.EqualTo(new[] { "0 | 1" }));
        Assert.That(await Host.Database.QueryAsync("SELECT \"DislikeUsersId\", \"SchoolId\" FROM \"PostModelUserModel1\""), Is.EqualTo(new[] { $"{B1Member} | {BId}" }));
        Assert.That(await CountAsync("\"comments\" WHERE \"Id\" = 'fx-b-c-root' AND \"Likes\" = 1"), Is.EqualTo(1));
        var state = await Host.GetAsync(root + "/Post/fx-b-post-2", b1);
        Assert.That((state.Data["isLiked"]!.GetValue<bool>(), state.Data["isDisliked"]!.GetValue<bool>()), Is.EqualTo((false, true)));
        Assert.That((await Host.GetAsync(root + "/Post/fx-b-post-2", b2)).Data["isDisliked"]!.GetValue<bool>(), Is.False);

        Assert.That((await Host.PostAsync($"{root}/members/{B1Member}/follow", null, b2)).Data["isFollowing"]!.GetValue<bool>(), Is.True);
        await Ok(Host.PutAsync($"{root}/members/{B1Member}/block", null, b2));
        Assert.That(await CountAsync($"\"user_follows\" WHERE \"SchoolId\" = '{BId}'"), Is.Zero, "blocking removes follows in both directions");
        Assert.That(Ids(await Host.GetAsync(root + "/Post", b2)), Is.EqualTo(new[] { "fx-b-post-2" }), "blocked authors are not listed");
        Assert.That((await Host.PostAsync($"{root}/members/{B1Member}/follow", null, b2)).Status, Is.EqualTo(400));
        foreach (var token in new[] { b1, b2 })
            foreach (var action in new[] { "like", "dislike" })
                Assert.That((await Host.PostAsync($"{root}/Comment/fx-b-c-root/{action}", null, token)).Status, Is.EqualTo(404));
        await Ok(DeleteAsync($"{root}/members/{B1Member}/block", b2));
        await Ok(Host.PostAsync(root + "/Report", new { targetType = 0, targetId = "fx-b-post-2", reason = 0 }, b1));
        Assert.That((await Host.PostAsync(root + "/Report", new { targetType = 0, targetId = "fx-b-post-2", reason = 0 }, b1)).Status, Is.EqualTo(409));
        Assert.That((await Host.PostAsync(root + "/Report", new { targetType = 2, targetId = B1Member, reason = 0 }, b1)).Status, Is.EqualTo(400), "self report");
        var decided = await RaceAsync(() => Host.PutAsync(root + "/Report/fx-b-rep-1/status", new { status = 1 }, mod), () => Host.PutAsync(root + "/Report/fx-b-rep-1/status", new { status = 2 }, admin));
        Assert.That(decided.Select(r => r.Status).Order(), Is.EqualTo(new[] { 200, 400 }), string.Join("\n", decided.Select(d => d.Text)));
        await RunEventsAsync();
        Assert.That(await CountAsync($"\"notifications\" WHERE \"UserId\" = '{B2Member}' AND \"Title\" = '举报处理结果'"), Is.EqualTo(1));
        var tag = await Host.PostAsync(root + "/PostTag", new { name = "新标签" }, admin);
        await Ok(Task.FromResult(tag));
        await Ok(Host.PutAsync(root + "/Post/fx-b-post-3/tag", new { tagId = tag.Str("id") }, mod));
        await Ok(DeleteAsync(root + "/PostTag/" + tag.Str("id"), admin));
        Assert.That(await Host.Database.QueryAsync("SELECT \"TagId\", \"SchoolId\" FROM \"posts\" WHERE \"Id\" = 'fx-b-post-3'"), Is.EqualTo(new[] { $"<null> | {BId}" }));
        Assert.That((await Host.PostAsync(root + "/Notification/read", new { ids = new[] { "fx-b-notif-1" } }, b1)).Data.GetValue<int>(), Is.EqualTo(1));
        Assert.That((await Host.PostAsync(root + "/TeacherComment", new { teacherName = (string?)null, courseName = "c" }, b1)).Status, Is.EqualTo(400));
        Assert.That((await Host.PostAsync(root + "/TeacherComment", new { teacherName = "t", courseName = (string?)null }, b1)).Status, Is.EqualTo(400));
        var review = await Host.PostAsync(root + "/TeacherComment", new { teacherName = "t", courseName = "c", comment = "x", star = 4 }, b1);
        Assert.That((review.Status, review.Data["isReview"]!.GetValue<bool>()), Is.EqualTo((200, false)), review.Text);
        await RunEventsAsync();
        Assert.That(Ids(await Host.GetAsync(root + "/TeacherComment/search?keyword=t", b2)), Does.Contain(review.Str("id")));
        Assert.That((await Host.PutAsync($"{root}/TeacherComment/{review.Str("id")}", new { teacherName = "t", courseName = "c", star = 1 }, b2)).Status, Is.EqualTo(403));
        var profile = await Host.PutAsync(root + "/members/me", new { name = "新昵称", info = "i" }, b1);
        Assert.That(profile.Str("name"), Is.EqualTo("新昵称"));
        Assert.That(await CountAsync($"\"users\" WHERE \"id\" = '{B1}' AND \"Name\" = '新昵称'"), Is.Zero, "the platform account is not modified");
        foreach (var path in new[] { "PostTag", "admin/sensitive-words" })
            Assert.That((await Host.PostAsync($"{root}/{path}", new { name = "x", word = "x" }, mod)).Status, Is.EqualTo(403));

        // 外校目标：甲校对象的每一行与互动集合保持不变。
        var before = await SchoolSnapshotAsync(AId);
        foreach (var token in new[] { b1, admin })
        {
            foreach (var (method, path, body, expected) in new (HttpMethod, string, object?, int)[]
                     {
                         (HttpMethod.Post, "Post/fx-a-post-1/like", null, 404), (HttpMethod.Post, "Post/fx-a-post-1/dislike", null, 404),
                         (HttpMethod.Post, "Comment/fx-a-c-root/like", null, 404), (HttpMethod.Post, "Comment/fx-a-c-root/dislike", null, 404),
                         (HttpMethod.Post, $"members/{A1}/follow", null, 404), (HttpMethod.Put, $"members/{A1}/block", null, 404), (HttpMethod.Delete, $"members/{A1}/block", null, 404),
                         (HttpMethod.Post, "Report", new { targetType = 0, targetId = "fx-a-post-1", reason = 0 }, 404), (HttpMethod.Post, "Report", new { targetType = 1, targetId = "fx-a-c-root", reason = 0 }, 404),
                         (HttpMethod.Post, "Report", new { targetType = 2, targetId = A1, reason = 0 }, 404), (HttpMethod.Post, "Comment", new { postId = "fx-a-post-1", content = "x" }, 404),
                         (HttpMethod.Post, "Comment", new { postId = "fx-b-post-1", parentCommentId = "fx-a-c-root", content = "x" }, 404),
                         (HttpMethod.Post, "Post", new { title = "x", content = "x", tagId = MarketOurs.Data.DataTool.ToMd5Hash("二手闲置") }, 400),
                         (HttpMethod.Post, "Notification/read", new { ids = new[] { "fx-a-notif-1" } }, 404), (HttpMethod.Post, "Notification/read-all", null, 200),
                         (HttpMethod.Put, "TeacherComment/fx-a-tc-1", new { teacherName = "x", courseName = "x", star = 1 }, 404), (HttpMethod.Delete, "TeacherComment/fx-a-tc-1", null, 404)
                     })
            {
                var reply = await Host.SendAsync(method, $"{root}/{path}", token, body);
                Assert.That(reply.Status, Is.EqualTo(expected), path + reply.Text);
            }
        }

        var tagA = MarketOurs.Data.DataTool.ToMd5Hash("二手闲置");
        foreach (var (method, path, body) in new (HttpMethod, string, object?)[]
                 {
                     (HttpMethod.Put, "Post/fx-a-post-1/tag", new { tagId = (string?)null }), (HttpMethod.Put, "Report/fx-a-rep-1/status", new { status = 1 }),
                     (HttpMethod.Put, "PostTag/" + tagA, new { name = "x" }), (HttpMethod.Delete, "PostTag/" + tagA, null), (HttpMethod.Put, "TeacherComment/fx-a-tc-1/review", new { approved = false })
                 })
            Assert.That((await Host.SendAsync(method, $"{root}/{path}", admin, body)).Status, Is.EqualTo(404), path);
        Assert.That((await Host.PutAsync(root + "/Post/fx-b-post-3/tag", new { tagId = tagA }, admin)).Status, Is.EqualTo(400));
        // 用乙校会话直接请求甲校写接口。
        foreach (var path in new[] { "Post/fx-a-post-1/like", $"members/{A1}/follow", "Notification/read-all" })
            Assert.That((await Host.PostAsync($"/v2/s/{A}/{path}", null, admin)).Status, Is.EqualTo(403), path);
        foreach (var path in new[] { "/Post/fx-a-post-1/like", "/Follow/users/" + A1, "/Notification/read-all" })
            Assert.That((await Host.PostAsync(path, null, admin)).Status, Is.EqualTo(404), path);
        await RunEventsAsync();
        Assert.That(await SchoolSnapshotAsync(AId), Is.EqualTo(before));

        // 混合批量已读整体拒绝。
        var a1 = await TokenAsync(A, A1);
        Assert.That((await Host.PostAsync($"/v2/s/{A}/Notification/read", new { ids = new[] { "fx-a-notif-1", "fx-b-notif-1" } }, a1)).Status, Is.EqualTo(404));
        Assert.That(await CountAsync("\"notifications\" WHERE \"Id\" = 'fx-a-notif-1' AND NOT \"IsRead\""), Is.EqualTo(1));
    }

    [Test]
    public async Task V23_SensitiveWords_ApplyOnlyToTheirSchool()
    {
        var adminA = await TokenAsync(A, AAdmin);
        Assert.That((await Host.PostAsync($"/v2/s/{A}/admin/sensitive-words", new { word = "青苹果" }, adminA)).Status, Is.EqualTo(200));
        var results = new Dictionary<string, Reply>();
        foreach (var (slug, account) in new[] { (A, A1), (B, B1) })
        {
            var token = await TokenAsync(slug, account);
            var id = (await Host.PostAsync($"/v2/s/{slug}/Post", new { title = "出售青苹果", content = "x" }, token)).Str("id");
            await RunEventsAsync();
            results[slug] = await Host.GetAsync($"/v2/s/{slug}/Post/{id}", token);
        }

        Assert.That((results[A].Data["isReview"]!.GetValue<bool>(), results[A].Str("rejectionReason")), Is.EqualTo((false, "出现敏感词")));
        Assert.That(results[B].Data["isReview"]!.GetValue<bool>(), Is.True);
        var words = await Host.GetAsync($"/v2/s/{B}/admin/sensitive-words", await TokenAsync(B, BAdmin));
        Assert.That(words.Text, Does.Not.Contain("青苹果"));
        var word = Items(await Host.GetAsync($"/v2/s/{A}/admin/sensitive-words", adminA)).Single(w => w["word"]!.GetValue<string>() == "青苹果")["id"]!.GetValue<string>();
        Assert.That((await DeleteAsync($"/v2/s/{B}/admin/sensitive-words/{word}", await TokenAsync(B, BAdmin))).Status, Is.EqualTo(404));
    }
}
