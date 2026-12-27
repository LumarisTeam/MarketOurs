using MarketOurs.Test.Integration.MultiSchoolM1;
using MarketOurs.Test.Integration.MultiSchoolM2;

namespace MarketOurs.Test.Integration.MultiSchoolM3;

/// <summary>V09：真实会话下两校完整业务流程；双向替换 ID 后对象、计数与事件都不变。</summary>
[TestFixture(Provider.Sqlite)]
[TestFixture(Provider.Postgres)]
[Category("Integration")]
public class MultiSchoolM3V09BusinessFlowTests(Provider provider) : BusinessTestBase(provider)
{
    [Test]
    public async Task V09_FullFlowInBothSchools_ThenSwappedIds_HaveNoEffect()
    {
        foreach (var (slug, id, author, authorMember, other, moderator) in new[] { (A, AId, A1, A1, A2, AMod), (B, BId, B1, B1Member, B2, BMod) })
        {
            var root = "/v2/s/" + slug;
            var (mine, theirs, mod) = (await TokenAsync(slug, author), await TokenAsync(slug, other), await TokenAsync(slug, moderator));
            var image = await UploadOneAsync(slug, mine);
            var created = await Host.PostAsync(root + "/Post", new { title = "flow", content = "c", images = new[] { image }, schoolId = "forged", userId = "forged" }, mine);
            Assert.That(created.Status, Is.EqualTo(200), created.Text);
            var post = created.Str("id")!;
            Assert.That(created.Data["author"]!["id"]!.GetValue<string>(), Is.EqualTo(authorMember));
            Assert.That((await Host.GetAsync($"{root}/Post/{post}", theirs)).Status, Is.EqualTo(404), "pending");
            await RunEventsAsync();
            var read = await Host.GetAsync($"{root}/Post/{post}", theirs);
            Assert.That((read.Status, read.Data["isReview"]!.GetValue<bool>(), read.Data["watch"]!.GetValue<int>()), Is.EqualTo((200, true, 1)), read.Text);

            var comment = (await Host.PostAsync(root + "/Comment", new { postId = post, content = "hello" }, theirs)).Str("id")!;
            Assert.That(Ids(await Host.GetAsync(root + "/Comment/pending", mod)), Does.Contain(comment));
            Assert.That((await Host.PutAsync($"{root}/Comment/{comment}/review", new { approved = true }, mod)).Status, Is.EqualTo(200));
            Assert.That(Ids(await Host.GetAsync($"{root}/Post/{post}/comments", mine)), Is.EqualTo(new[] { comment }));
            await RunEventsAsync();
            var notifications = await Host.GetAsync(root + "/Notification", mine);
            Assert.That(Items(notifications).Count(n => n["targetId"]?.GetValue<string>() == post), Is.EqualTo(2), "review result and new comment: " + notifications.Text);
            Assert.That(Items(notifications).Select(n => n["params"]?["$type"]?.GetValue<string>()), Is.SupersetOf(new[] { "review", "postReply" }), notifications.Text);
            Assert.That(await CountAsync($"\"posts\" WHERE \"Id\" = '{post}' AND \"SchoolId\" = '{id}'"), Is.EqualTo(1));
            Assert.That((await Host.GetAsync(root + "/Post/mine", mine)).Data["total"]!.GetValue<int>(), Is.GreaterThanOrEqualTo(3));
        }

        await RunEventsAsync();
        foreach (var (slug, foreign, prefix, account, moderator) in new[] { (A, BId, "fx-b", A1, AAdmin), (B, AId, "fx-a", B1, BAdmin) })
        {
            var root = "/v2/s/" + slug;
            var (member, admin) = (await TokenAsync(slug, account), await TokenAsync(slug, moderator));
            var before = await SchoolSnapshotAsync(foreign);
            foreach (var token in new[] { member, admin })
            {
                Assert.That((await Host.GetAsync($"{root}/Post/{prefix}-post-1", token)).Status, Is.EqualTo(404));
                Assert.That((await Host.GetAsync($"{root}/Post/{prefix}-post-1/comments", token)).Status, Is.EqualTo(404));
                Assert.That((await Host.GetAsync($"{root}/Comment/{prefix}-c-root", token)).Status, Is.EqualTo(404));
                Assert.That((await Host.PutAsync($"{root}/Post/{prefix}-post-1", new { title = "x", content = "x" }, token)).Status, Is.EqualTo(404));
                Assert.That((await DeleteAsync($"{root}/Post/{prefix}-post-1", token)).Status, Is.EqualTo(404));
                Assert.That((await DeleteAsync($"{root}/Comment/{prefix}-c-root", token)).Status, Is.EqualTo(404));
                Assert.That((await Host.PostAsync($"{root}/Comment", new { postId = $"{prefix}-post-1", content = "x" }, token)).Status, Is.EqualTo(404));
            }

            foreach (var path in new[] { $"Post/{prefix}-post-pending", $"Comment/{prefix}-c-root", $"TeacherComment/{prefix}-tc-pending" })
                Assert.That((await Host.PutAsync($"{root}/{path}/review", new { approved = true }, admin)).Status, Is.EqualTo(404), path);
            Assert.That(await SchoolSnapshotAsync(foreign), Is.EqualTo(before));
        }
    }
}
