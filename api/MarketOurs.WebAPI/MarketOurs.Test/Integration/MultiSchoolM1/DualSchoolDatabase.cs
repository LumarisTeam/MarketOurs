using MarketOurs.Test.MultiSchool;
using MarketOurs.Data;
using MarketOurs.Data.DataModels;
using MarketOurs.Data.Schools;
using Microsoft.EntityFrameworkCore;

namespace MarketOurs.Test.Integration.MultiSchoolM1;

/// <summary>
/// 把 M0 双校夹具目录装入真实数据库。A 校使用固定 xauat 标识；B 校保持 Pilot + Invite + MembersOnly，
/// 公开 B 校只用于独立副本。账号由平台上下文写入，校内数据由各自学校的上下文写入。
/// </summary>
public static class DualSchoolDatabase
{
    public static readonly SchoolContext A = SchoolContext.FromDirectory(new SchoolDirectoryEntry(
        XauatSchool.Id, XauatSchool.Slug, XauatSchool.Name, SchoolStatus.Active, SchoolReadPolicy.Public,
        SchoolJoinPolicy.Open, 1));

    public static readonly SchoolContext B = SchoolContext.FromDirectory(new SchoolDirectoryEntry(
        DualSchoolFixtureFactory.SchoolBId, DualSchoolFixtureFactory.SchoolBSlug, "第二校测试环境", SchoolStatus.Pilot,
        SchoolReadPolicy.MembersOnly, SchoolJoinPolicy.Invite, 1));

    public static async Task<DualSchoolFixtureDataset> SeedAsync(SchoolDatabase database, bool publicB = false)
    {
        var fixture = DualSchoolFixtureFactory.CreateDefault();
        if (publicB) fixture = fixture.CreatePublicPilotBOverrideCopy();
        await using (var platform = database.Platform())
        {
            var b = fixture.SchoolB;
            platform.Schools.Add(new SchoolModel
            {
                Id = b.SchoolId, Slug = b.Slug, Name = b.Name,
                Status = Enum.Parse<SchoolStatus>(b.Status.ToString()),
                ReadPolicy = Enum.Parse<SchoolReadPolicy>(b.ReadPolicy.ToString()),
                JoinPolicy = Enum.Parse<SchoolJoinPolicy>(b.JoinPolicy.ToString()),
                ProvisioningStatus = Enum.Parse<SchoolProvisioningStatus>(b.ProvisioningStatus.ToString())
            });
            foreach (var member in fixture.Members)
                platform.Users.Add(Account(member.AccountId, member.DisplayName, member.IsAccountActive));
            foreach (var persona in fixture.PlatformPersonas.Where(p => !p.IsGuest))
            {
                platform.Users.Add(Account(persona.AccountId, persona.DisplayName, true));
                if (persona.IsPlatformAdmin)
                    platform.PlatformRoles.Add(new PlatformRoleModel
                    {
                        AccountId = persona.AccountId, Role = PlatformRole.PlatformAdmin,
                        GrantedBy = "synthetic-fixture", Reason = "synthetic-fixture"
                    });
            }

            await platform.SaveChangesAsync();
        }

        await SeedSchoolAsync(database, A, fixture, fixture.SchoolA.SchoolId);
        await SeedSchoolAsync(database, B, fixture, fixture.SchoolB.SchoolId);
        return fixture;
    }

    private static UserModel Account(string id, string name, bool active) => new()
    {
        Id = id, Name = name, Password = "synthetic", IsActive = active, Email = $"{id}@synthetic.invalid"
    };

    private static async Task SeedSchoolAsync(SchoolDatabase database, SchoolContext school,
        DualSchoolFixtureDataset fixture, string id)
    {
        await using var context = database.Bound(school);
        foreach (var m in fixture.Members.Where(m => m.SchoolId == id))
            context.SchoolMembers.Add(new SchoolMemberModel
            {
                Id = m.MemberId, AccountId = m.AccountId, Name = m.DisplayName,
                Status = Enum.Parse<SchoolMemberStatus>(m.Status.ToString()),
                Role = Enum.Parse<SchoolMemberRole>(m.Role.ToString()),
                JoinSource = Enum.Parse<SchoolJoinSource>(m.JoinSource.ToString())
            });
        foreach (var t in fixture.Tags.Where(t => t.SchoolId == id))
            context.PostTags.Add(new PostTagModel { Id = t.TagId, Name = t.Name, IsActive = t.IsActive });
        await context.SaveChangesAsync();

        var created = new DateTime(2026, 12, 1, 0, 0, 0, DateTimeKind.Utc);
        foreach (var p in fixture.Posts.Where(p => p.SchoolId == id))
            context.Posts.Add(new PostModel
            {
                Id = p.PostId, UserId = p.AuthorMemberId, TagId = p.TagId, Title = p.Title, Content = p.Content,
                IsReview = p.IsReview, Images = p.Images.ToList(), CreatedAt = created = created.AddMinutes(1), UpdatedAt = created
            });
        foreach (var c in fixture.TeacherComments.Where(c => c.SchoolId == id))
            context.TeacherComments.Add(new TeacherCommentModel
            {
                Key = c.Key, UserId = c.AuthorMemberId, TeacherName = c.TeacherName, CourseName = c.CourseName,
                Star = c.Star, IsReview = c.IsReview
            });
        await context.SaveChangesAsync();

        foreach (var c in fixture.Comments.Where(c => c.SchoolId == id))
            context.Commits.Add(new CommentModel
            {
                Id = c.CommentId, PostId = c.PostId, ParentCommentId = c.ParentCommentId, UserId = c.AuthorMemberId,
                Content = c.Content, IsReview = c.IsReview
            });
        foreach (var f in fixture.Follows.Where(f => f.SchoolId == id))
            context.MemberFollows.Add(new MemberFollowModel { FromMemberId = f.FromMemberId, ToMemberId = f.ToMemberId });
        foreach (var b in fixture.Blocks.Where(b => b.SchoolId == id))
            context.MemberBlocks.Add(new MemberBlockModel { FromMemberId = b.FromMemberId, ToMemberId = b.ToMemberId });
        foreach (var n in fixture.Notifications.Where(n => n.SchoolId == id))
            context.Notifications.Add(new NotificationModel
            {
                Id = n.NotificationId, UserId = n.RecipientMemberId, TargetId = n.TargetId, IsRead = n.IsRead,
                Title = "synthetic", Content = "synthetic"
            });
        foreach (var r in fixture.Reports.Where(r => r.SchoolId == id))
            context.Reports.Add(new ReportModel
            {
                Id = r.ReportId, ReporterUserId = r.ReporterMemberId, ReporterMemberId = r.ReporterMemberId,
                ReporterName = "synthetic", TargetSummary = "synthetic", TargetType = Enum.Parse<ReportTargetType>(r.TargetType),
                TargetId = r.TargetId
            });
        await context.SaveChangesAsync();
    }
}
