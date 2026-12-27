using MarketOurs.DataAPI.Services;

namespace MarketOurs.Test.MultiSchool;

/// <summary>
/// M0 / T02 / V03 本地双校夹具契约与可重置测试。
/// 明确声明 M1 多校数据库装载尚未实施（M1DatabaseSeedingImplemented == false），不伪造 M1 完成。
/// </summary>
[TestFixture]
[Category("MultiSchoolFixture")]
public class DualSchoolFixtureTests
{
    [Test]
    public void V03_DualSchoolFixture_DefinesCanonicalSchoolPoliciesAndHonestM1Boundary()
    {
        var fx = DualSchoolFixtureFactory.CreateDefault();

        Assert.Multiple(() =>
        {
            Assert.That(fx.M1DatabaseSeedingImplemented, Is.False,
                "M0 阶段尚未引入多校数据表，不得伪造 M1 数据库装载完成");
            Assert.That(fx.DatabasePersistenceStatus, Is.EqualTo(DualSchoolFixtureDataset.PendingM1PersistenceStatus));

            Assert.That(fx.SchoolA.Slug, Is.EqualTo("xauat"));
            Assert.That(fx.SchoolA.Status, Is.EqualTo(FixtureSchoolStatus.Active));
            Assert.That(fx.SchoolA.ReadPolicy, Is.EqualTo(FixtureReadPolicy.Public));
            Assert.That(fx.SchoolA.JoinPolicy, Is.EqualTo(FixtureJoinPolicy.Open));

            Assert.That(fx.SchoolB.Slug, Is.EqualTo("pilot-b"));
            Assert.That(fx.SchoolB.Status, Is.EqualTo(FixtureSchoolStatus.Pilot));
            Assert.That(fx.SchoolB.ReadPolicy, Is.EqualTo(FixtureReadPolicy.MembersOnly));
            Assert.That(fx.SchoolB.JoinPolicy, Is.EqualTo(FixtureJoinPolicy.Invite));
            Assert.That(fx.SchoolA.SchoolId, Is.Not.EqualTo(fx.SchoolB.SchoolId));
        });
    }

    [Test]
    public void V03_DualSchoolFixture_EnforcesIdentityMappingAndTestMdDataCounts()
    {
        var fx = DualSchoolFixtureFactory.CreateDefault();

        var a1 = fx.Members.Single(m => m.MemberId == DualSchoolFixtureFactory.A1LegacyId);
        var b1 = fx.Members.Single(m => m.MemberId == DualSchoolFixtureFactory.B1MemberId);
        var bMembers = fx.Members.Where(m => m.SchoolId == fx.SchoolB.SchoolId).ToList();

        var aApprovedPosts = fx.Posts.Where(p => p.SchoolId == fx.SchoolA.SchoolId && p.IsReview).ToList();
        var aPendingPosts = fx.Posts.Where(p => p.SchoolId == fx.SchoolA.SchoolId && !p.IsReview).ToList();
        var bApprovedPosts = fx.Posts.Where(p => p.SchoolId == fx.SchoolB.SchoolId && p.IsReview).ToList();
        var bPendingPosts = fx.Posts.Where(p => p.SchoolId == fx.SchoolB.SchoolId && !p.IsReview).ToList();

        var aApprovedCourse = fx.TeacherComments
            .Where(tc => tc.SchoolId == fx.SchoolA.SchoolId && tc.IsReview && tc.CourseName == DualSchoolFixtureDataset.SharedCourseName)
            .ToList();
        var bApprovedCourse = fx.TeacherComments
            .Where(tc => tc.SchoolId == fx.SchoolB.SchoolId && tc.IsReview && tc.CourseName == DualSchoolFixtureDataset.SharedCourseName)
            .ToList();

        var tagA = fx.Tags.Single(t => t.SchoolId == fx.SchoolA.SchoolId && t.Name == DualSchoolFixtureDataset.SharedTagName);
        var tagB = fx.Tags.Single(t => t.SchoolId == fx.SchoolB.SchoolId && t.Name == DualSchoolFixtureDataset.SharedTagName);

        var hotSubs = fx.BuildHotListSubscriptionsForSchoolA();

        Assert.Multiple(() =>
        {
            // A1 账号与成员 ID 相同；B1 及 B 校成员账号与成员 ID 刻意不同
            Assert.That(a1.AccountId, Is.EqualTo(a1.MemberId));
            Assert.That(a1.JoinSource, Is.EqualTo(FixtureJoinSource.Legacy));
            Assert.That(b1.AccountId, Is.Not.EqualTo(b1.MemberId));
            Assert.That(bMembers.All(m => m.AccountId != m.MemberId), Is.True);

            // 必需角色与跨校身份全覆盖
            Assert.That(fx.PlatformPersonas.Any(p => p.IsPlatformAdmin && p.IsUnbound), Is.True);
            Assert.That(fx.PlatformPersonas.Any(p => !p.IsPlatformAdmin && p.IsUnbound && !p.IsGuest), Is.True);
            Assert.That(fx.PlatformPersonas.Any(p => p.IsGuest), Is.True);

            // 同名标签不同 ID
            Assert.That(tagA.TagId, Is.Not.EqualTo(tagB.TagId));

            // 帖子数量：A 2 条已审核 + 1 待审；B 3 条已审核 + 1 待审
            Assert.That(aApprovedPosts, Has.Count.EqualTo(2));
            Assert.That(aPendingPosts, Has.Count.EqualTo(1));
            Assert.That(bApprovedPosts, Has.Count.EqualTo(3));
            Assert.That(bPendingPosts, Has.Count.EqualTo(1));

            // 同名课程评分：A 均分 4.0（5,3），B 均分 2.0（2,2）
            Assert.That(aApprovedCourse.Average(x => x.Star), Is.EqualTo(4.0));
            Assert.That(bApprovedCourse.Average(x => x.Star), Is.EqualTo(2.0));

            // 热榜 1001 有效订阅 + 无效订阅
            Assert.That(hotSubs.Count(s => s.IsValid), Is.EqualTo(1001));
            Assert.That(hotSubs.Count(s => !s.IsValid), Is.GreaterThanOrEqualTo(1));
        });
    }

    [Test]
    public void V03_DualSchoolFixture_ResetAndPublicPilotBCopy_LeaveZeroCrossTestResidue()
    {
        var fx1 = DualSchoolFixtureFactory.CreateDefault();
        fx1.Posts.Clear();
        fx1.Members.Clear();

        var fx2 = DualSchoolFixtureFactory.Reset();
        var publicCopy = fx2.CreatePublicPilotBOverrideCopy();

        Assert.Multiple(() =>
        {
            Assert.That(fx2.Posts, Has.Count.EqualTo(7));
            Assert.That(fx2.Members, Has.Count.EqualTo(12));
            Assert.That(fx2.SchoolB.ReadPolicy, Is.EqualTo(FixtureReadPolicy.MembersOnly),
                "生成公开 B 校副本不得篡改标准 pilot-b 试点策略");
            Assert.That(publicCopy.SchoolB.ReadPolicy, Is.EqualTo(FixtureReadPolicy.Public));
        });
    }

    [Test]
    public async Task V03_SimulatedExternalServices_HandleEmailPushOAuthAndReviewOffline()
    {
        var external = new SimulatedExternalServices();

        var sent = await external.Email.SendEmailAsync("synth@example.invalid", "Invite", "Synthetic body");
        await external.Push.SendPushNotificationAsync(new PushSendRequest
        {
            Provider = PushProviderType.Mock,
            PushToken = "mock-token-b1",
            Title = "New notification",
            Body = "Generic private notification"
        });
        var oauth = external.OAuth.EmitCallback("GitHub", "gh-synth-1", "synth@example.invalid", "Synth", "pilot-b");
        var review = external.ReviewCallback.EmitDecision("pilot-b", "Post", "fx-b-post-pending", approved: true);

        Assert.Multiple(() =>
        {
            Assert.That(sent, Is.True);
            Assert.That(external.Email.SentMessages, Has.Count.EqualTo(1));
            Assert.That(external.Push.Deliveries, Has.Count.EqualTo(1));
            Assert.That(oauth.BoundSchoolSlug, Is.EqualTo("pilot-b"));
            Assert.That(external.OAuth.ReceivedCallbacks, Has.Count.EqualTo(1));
            Assert.That(review.Approved, Is.True);
            Assert.That(external.ReviewCallback.ReceivedCallbacks, Has.Count.EqualTo(1));
        });

        external.Reset();
        Assert.Multiple(() =>
        {
            Assert.That(external.Email.SentMessages, Is.Empty);
            Assert.That(external.Push.Deliveries, Is.Empty);
            Assert.That(external.OAuth.ReceivedCallbacks, Is.Empty);
            Assert.That(external.ReviewCallback.ReceivedCallbacks, Is.Empty);
        });
    }
}
