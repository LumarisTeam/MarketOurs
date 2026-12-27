using MarketOurs.Data;

namespace MarketOurs.Test.MultiSchool;

/// <summary>
/// M0 / T02 双校夹具定义与可重复种子工厂（遵循 docs/multi-school/test.md 第 1 节）。
/// 注意：当前处于 M0 阶段，尚未引入多校数据库表（Schools/SchoolMembers/SchoolId 属 M1 T03–T05）；
/// 本夹具提供确定性合成模型描述、内存可重置种子与契约校验，明确标注 M1 数据库装载待实现，绝不伪造完成。
/// </summary>
public enum FixtureSchoolStatus { Draft, Pilot, Active, Suspended, Archived }
public enum FixtureReadPolicy { Public, MembersOnly }
public enum FixtureJoinPolicy { Closed, Open, Invite, VerifiedDomain, CampusSSO }
public enum FixtureProvisioningStatus { Pending, Running, Ready, Failed }
public enum FixtureMemberStatus { Active, Suspended, Left }
public enum FixtureMemberRole { Member, Moderator, SchoolAdmin }
public enum FixtureJoinSource { Legacy, Open, Invite, AdminInvite, Transfer }

public sealed record FixtureSchoolSpec(
    string SchoolId,
    string Slug,
    string Name,
    FixtureSchoolStatus Status,
    FixtureReadPolicy ReadPolicy,
    FixtureJoinPolicy JoinPolicy,
    FixtureProvisioningStatus ProvisioningStatus);

public sealed record FixtureMemberSpec(
    string AccountId,
    string MemberId,
    string SchoolId,
    string DisplayName,
    FixtureMemberStatus Status,
    FixtureMemberRole Role,
    FixtureJoinSource JoinSource,
    bool IsAccountActive = true);

public sealed record FixturePlatformPersonaSpec(
    string AccountId,
    string DisplayName,
    bool IsPlatformAdmin,
    bool IsUnbound,
    bool IsGuest);

public sealed record FixtureTagSpec(string TagId, string SchoolId, string Name, bool IsActive);

public sealed record FixturePostSpec(
    string PostId,
    string SchoolId,
    string AuthorMemberId,
    string TagId,
    string Title,
    string Content,
    bool IsReview,
    IReadOnlyList<string> Images);

public sealed record FixtureCommentSpec(
    string CommentId,
    string SchoolId,
    string PostId,
    string? ParentCommentId,
    string AuthorMemberId,
    string Content,
    bool IsReview);

public sealed record FixtureTeacherCommentSpec(
    string Key,
    string SchoolId,
    string AuthorMemberId,
    string TeacherName,
    string CourseName,
    int Star,
    bool IsReview);

public sealed record FixtureDirectedEdgeSpec(string SchoolId, string FromMemberId, string ToMemberId);

public sealed record FixtureNotificationSpec(
    string NotificationId,
    string SchoolId,
    string RecipientMemberId,
    string TargetId,
    bool IsRead);

public sealed record FixtureReportSpec(
    string ReportId,
    string SchoolId,
    string ReporterMemberId,
    string TargetType,
    string TargetId);

public sealed record FixtureDeviceBindingSpec(
    string DeviceId,
    string AccountId,
    string SchoolId,
    string MemberId,
    string PushToken,
    bool IsValid);

public sealed class DualSchoolFixtureDataset
{
    public const string PendingM1PersistenceStatus = "PendingM1Schema";
    public const string SharedTagName = "二手闲置";
    public const string SharedCourseName = "高等数学";
    public const string SharedTeacherName = "张教授";
    public const string SharedSearchKeyword = "高等数学二手教材";

    public string DatabasePersistenceStatus => PendingM1PersistenceStatus;
    public bool M1DatabaseSeedingImplemented => false;

    public required FixtureSchoolSpec SchoolA { get; init; }
    public required FixtureSchoolSpec SchoolB { get; init; }

    public required List<FixtureMemberSpec> Members { get; init; }
    public required List<FixturePlatformPersonaSpec> PlatformPersonas { get; init; }
    public required List<FixtureTagSpec> Tags { get; init; }
    public required List<FixturePostSpec> Posts { get; init; }
    public required List<FixtureCommentSpec> Comments { get; init; }
    public required List<FixtureTeacherCommentSpec> TeacherComments { get; init; }
    public required List<FixtureDirectedEdgeSpec> Follows { get; init; }
    public required List<FixtureDirectedEdgeSpec> Blocks { get; init; }
    public required List<FixtureNotificationSpec> Notifications { get; init; }
    public required List<FixtureReportSpec> Reports { get; init; }
    public required List<FixtureDeviceBindingSpec> Devices { get; init; }

    /// <summary>
    /// 按 test.md 约定生成独立公开 B 校测试副本，绝不修改标准 pilot-b 试点策略。
    /// </summary>
    public DualSchoolFixtureDataset CreatePublicPilotBOverrideCopy()
    {
        var copy = DualSchoolFixtureFactory.CreateDefault();
        return new DualSchoolFixtureDataset
        {
            SchoolA = copy.SchoolA,
            SchoolB = copy.SchoolB with { ReadPolicy = FixtureReadPolicy.Public },
            Members = copy.Members,
            PlatformPersonas = copy.PlatformPersonas,
            Tags = copy.Tags,
            Posts = copy.Posts,
            Comments = copy.Comments,
            TeacherComments = copy.TeacherComments,
            Follows = copy.Follows,
            Blocks = copy.Blocks,
            Notifications = copy.Notifications,
            Reports = copy.Reports,
            Devices = copy.Devices
        };
    }

    /// <summary>
    /// 生成热榜推送分页测试订阅集（1001 个有效订阅 + 5 个无效订阅，覆盖 V28 超过 1000 人分页边界）。
    /// </summary>
    public IReadOnlyList<FixtureDeviceBindingSpec> BuildHotListSubscriptionsForSchoolA(
        int validCount = 1001,
        int invalidCount = 5)
    {
        var list = new List<FixtureDeviceBindingSpec>(validCount + invalidCount);
        for (var i = 1; i <= validCount; i++)
        {
            var id = $"xauat-hot-sub-{i:D4}";
            list.Add(new FixtureDeviceBindingSpec(
                DeviceId: $"dev-{id}",
                AccountId: id,
                SchoolId: SchoolA.SchoolId,
                MemberId: id,
                PushToken: $"mock-token-valid-{i:D4}",
                IsValid: true));
        }

        for (var i = 1; i <= invalidCount; i++)
        {
            var id = $"xauat-hot-invalid-{i:D4}";
            list.Add(new FixtureDeviceBindingSpec(
                DeviceId: $"dev-{id}",
                AccountId: id,
                SchoolId: SchoolA.SchoolId,
                MemberId: id,
                PushToken: string.Empty,
                IsValid: false));
        }

        return list;
    }
}

/// <summary>
/// 可重复生成并重置的双校夹具工厂。每次调用返回全新深拷贝，保证用例间零残留状态。
/// </summary>
public static class DualSchoolFixtureFactory
{
    public const string SchoolAId = "school-xauat-a";
    public const string SchoolASlug = "xauat";
    public const string SchoolBId = "school-pilot-b";
    public const string SchoolBSlug = "pilot-b";

    public const string A1LegacyId = "legacy-xauat-u-a1";
    public const string B1AccountId = "acct-pilot-b-1";
    public const string B1MemberId = "mbr-pilot-b-1";

    public static DualSchoolFixtureDataset CreateDefault()
    {
        var schoolA = new FixtureSchoolSpec(
            SchoolId: SchoolAId,
            Slug: SchoolASlug,
            Name: "西安建筑科技大学",
            Status: FixtureSchoolStatus.Active,
            ReadPolicy: FixtureReadPolicy.Public,
            JoinPolicy: FixtureJoinPolicy.Open,
            ProvisioningStatus: FixtureProvisioningStatus.Ready);

        var schoolB = new FixtureSchoolSpec(
            SchoolId: SchoolBId,
            Slug: SchoolBSlug,
            Name: "第二校测试环境",
            Status: FixtureSchoolStatus.Pilot,
            ReadPolicy: FixtureReadPolicy.MembersOnly,
            JoinPolicy: FixtureJoinPolicy.Invite,
            ProvisioningStatus: FixtureProvisioningStatus.Ready);

        var tagAId = DataTool.ToMd5Hash(DualSchoolFixtureDataset.SharedTagName);
        const string tagBId = "tag-pilot-b-secondhand";

        var members = new List<FixtureMemberSpec>
        {
            // School A (xauat): A1 旧账号与成员 ID 相同
            new(A1LegacyId, A1LegacyId, SchoolAId, "A1_Legacy", FixtureMemberStatus.Active, FixtureMemberRole.Member, FixtureJoinSource.Legacy),
            new("legacy-xauat-u-a2", "legacy-xauat-u-a2", SchoolAId, "A2_Member", FixtureMemberStatus.Active, FixtureMemberRole.Member, FixtureJoinSource.Legacy),
            new("legacy-xauat-u-mod", "legacy-xauat-u-mod", SchoolAId, "A_Moderator", FixtureMemberStatus.Active, FixtureMemberRole.Moderator, FixtureJoinSource.Legacy),
            new("legacy-xauat-u-admin", "legacy-xauat-u-admin", SchoolAId, "A_SchoolAdmin", FixtureMemberStatus.Active, FixtureMemberRole.SchoolAdmin, FixtureJoinSource.Legacy),
            new("legacy-xauat-u-left", "legacy-xauat-u-left", SchoolAId, "A_LeftMember", FixtureMemberStatus.Left, FixtureMemberRole.Member, FixtureJoinSource.Legacy),
            new("legacy-xauat-u-suspended", "legacy-xauat-u-suspended", SchoolAId, "A_SuspendedMember", FixtureMemberStatus.Suspended, FixtureMemberRole.Member, FixtureJoinSource.Legacy),

            // School B (pilot-b): AccountId 与 MemberId 刻意不同
            new(B1AccountId, B1MemberId, SchoolBId, "B1_PilotMember", FixtureMemberStatus.Active, FixtureMemberRole.Member, FixtureJoinSource.Invite),
            new("acct-pilot-b-2", "mbr-pilot-b-2", SchoolBId, "B2_Member", FixtureMemberStatus.Active, FixtureMemberRole.Member, FixtureJoinSource.Invite),
            new("acct-pilot-b-mod", "mbr-pilot-b-mod", SchoolBId, "B_Moderator", FixtureMemberStatus.Active, FixtureMemberRole.Moderator, FixtureJoinSource.Invite),
            new("acct-pilot-b-admin", "mbr-pilot-b-admin", SchoolBId, "B_SchoolAdmin", FixtureMemberStatus.Active, FixtureMemberRole.SchoolAdmin, FixtureJoinSource.AdminInvite),
            new("acct-pilot-b-left", "mbr-pilot-b-left", SchoolBId, "B_LeftMember", FixtureMemberStatus.Left, FixtureMemberRole.Member, FixtureJoinSource.Invite),
            new("acct-pilot-b-suspended", "mbr-pilot-b-suspended", SchoolBId, "B_SuspendedMember", FixtureMemberStatus.Suspended, FixtureMemberRole.Member, FixtureJoinSource.Invite)
        };

        var platformPersonas = new List<FixturePlatformPersonaSpec>
        {
            new("acct-platform-only-admin", "PlatformOnlyAdmin", IsPlatformAdmin: true, IsUnbound: true, IsGuest: false),
            new("acct-unbound-user", "UnboundUser", IsPlatformAdmin: false, IsUnbound: true, IsGuest: false),
            new("guest-anonymous", "AnonymousGuest", IsPlatformAdmin: false, IsUnbound: true, IsGuest: true)
        };

        var tags = new List<FixtureTagSpec>
        {
            new(tagAId, SchoolAId, DualSchoolFixtureDataset.SharedTagName, true),
            new(tagBId, SchoolBId, DualSchoolFixtureDataset.SharedTagName, true)
        };

        // A 有 2 条已审核匹配帖子 + 1 条待审；B 有 3 条已审核匹配帖子 + 1 条待审
        var posts = new List<FixturePostSpec>
        {
            new("fx-a-post-1", SchoolAId, A1LegacyId, tagAId, $"{DualSchoolFixtureDataset.SharedSearchKeyword} A1", "A 校已审核帖 1", true, [$"schools/{SchoolAId}/posts/a1.webp"]),
            new("fx-a-post-2", SchoolAId, "legacy-xauat-u-a2", tagAId, $"{DualSchoolFixtureDataset.SharedSearchKeyword} A2", "A 校已审核帖 2", true, ["/uploads/legacy/xauat-a2.jpg"]),
            new("fx-a-post-pending", SchoolAId, A1LegacyId, tagAId, $"{DualSchoolFixtureDataset.SharedSearchKeyword} A待审", "A 校待审帖", false, [$"schools/{SchoolAId}/posts/a-pending.webp"]),

            new("fx-b-post-1", SchoolBId, B1MemberId, tagBId, $"{DualSchoolFixtureDataset.SharedSearchKeyword} B1", "B 校已审核帖 1", true, [$"schools/{SchoolBId}/posts/b1.webp"]),
            new("fx-b-post-2", SchoolBId, "mbr-pilot-b-2", tagBId, $"{DualSchoolFixtureDataset.SharedSearchKeyword} B2", "B 校已审核帖 2", true, [$"schools/{SchoolBId}/posts/b2.webp"]),
            new("fx-b-post-3", SchoolBId, B1MemberId, tagBId, $"{DualSchoolFixtureDataset.SharedSearchKeyword} B3", "B 校已审核帖 3", true, [$"schools/{SchoolBId}/posts/b3.webp"]),
            new("fx-b-post-pending", SchoolBId, B1MemberId, tagBId, $"{DualSchoolFixtureDataset.SharedSearchKeyword} B待审", "B 校待审帖", false, [$"schools/{SchoolBId}/posts/b-pending.webp"])
        };

        var comments = new List<FixtureCommentSpec>
        {
            new("fx-a-c-root", SchoolAId, "fx-a-post-1", null, "legacy-xauat-u-a2", "A 校父评论", true),
            new("fx-a-c-child", SchoolAId, "fx-a-post-1", "fx-a-c-root", A1LegacyId, "A 校子评论", true),
            new("fx-b-c-root", SchoolBId, "fx-b-post-1", null, "mbr-pilot-b-2", "B 校父评论", true),
            new("fx-b-c-child", SchoolBId, "fx-b-post-1", "fx-b-c-root", B1MemberId, "B 校子评论", true)
        };

        // 同名课程 高等数学、同名教师 张教授：A 评分 5 和 3（均分 4.0），B 评分 2 和 2（均分 2.0）
        var teacherComments = new List<FixtureTeacherCommentSpec>
        {
            new("fx-a-tc-1", SchoolAId, A1LegacyId, DualSchoolFixtureDataset.SharedTeacherName, DualSchoolFixtureDataset.SharedCourseName, 5, true),
            new("fx-a-tc-2", SchoolAId, "legacy-xauat-u-a2", DualSchoolFixtureDataset.SharedTeacherName, DualSchoolFixtureDataset.SharedCourseName, 3, true),
            new("fx-a-tc-pending", SchoolAId, A1LegacyId, DualSchoolFixtureDataset.SharedTeacherName, DualSchoolFixtureDataset.SharedCourseName, 1, false),

            new("fx-b-tc-1", SchoolBId, B1MemberId, DualSchoolFixtureDataset.SharedTeacherName, DualSchoolFixtureDataset.SharedCourseName, 2, true),
            new("fx-b-tc-2", SchoolBId, "mbr-pilot-b-2", DualSchoolFixtureDataset.SharedTeacherName, DualSchoolFixtureDataset.SharedCourseName, 2, true),
            new("fx-b-tc-pending", SchoolBId, B1MemberId, DualSchoolFixtureDataset.SharedTeacherName, DualSchoolFixtureDataset.SharedCourseName, 5, false)
        };

        var follows = new List<FixtureDirectedEdgeSpec>
        {
            new(SchoolAId, A1LegacyId, "legacy-xauat-u-a2"),
            new(SchoolBId, B1MemberId, "mbr-pilot-b-2")
        };

        var blocks = new List<FixtureDirectedEdgeSpec>
        {
            new(SchoolAId, A1LegacyId, "legacy-xauat-u-suspended"),
            new(SchoolBId, B1MemberId, "mbr-pilot-b-suspended")
        };

        var notifications = new List<FixtureNotificationSpec>
        {
            new("fx-a-notif-1", SchoolAId, A1LegacyId, "fx-a-post-1", false),
            new("fx-b-notif-1", SchoolBId, B1MemberId, "fx-b-post-1", false)
        };

        var reports = new List<FixtureReportSpec>
        {
            new("fx-a-rep-1", SchoolAId, "legacy-xauat-u-a2", "Post", "fx-a-post-1"),
            new("fx-b-rep-1", SchoolBId, "mbr-pilot-b-2", "Post", "fx-b-post-1")
        };

        var devices = new List<FixtureDeviceBindingSpec>
        {
            new("dev-a1", A1LegacyId, SchoolAId, A1LegacyId, "mock-token-a1", true),
            new("dev-b1", B1AccountId, SchoolBId, B1MemberId, "mock-token-b1", true)
        };

        return new DualSchoolFixtureDataset
        {
            SchoolA = schoolA,
            SchoolB = schoolB,
            Members = members,
            PlatformPersonas = platformPersonas,
            Tags = tags,
            Posts = posts,
            Comments = comments,
            TeacherComments = teacherComments,
            Follows = follows,
            Blocks = blocks,
            Notifications = notifications,
            Reports = reports,
            Devices = devices
        };
    }

    public static DualSchoolFixtureDataset Reset() => CreateDefault();
}
