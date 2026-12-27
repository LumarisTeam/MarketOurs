using MarketOurs.Data.Schools;

namespace MarketOurs.DataAPI.Configs;

/// <summary>
/// 校内缓存、计数与锁的键。所有键以 mo:v2:s:{SchoolId}: 开头，旧的无校键不会被读取。
/// 只有不经过学校上下文、直接构造服务的场合才使用无前缀形式；有上下文访问器而未绑定学校时抛出，不回退。
/// </summary>
public sealed class SchoolKeys
{
    private static readonly SchoolKeys Unscoped = new("");
    private readonly string _prefix;

    private SchoolKeys(string prefix) => _prefix = prefix;

    public static SchoolKeys For(ISchoolContextAccessor? school) => school == null
        ? Unscoped
        : For(school.Current?.SchoolId ?? throw new SchoolContextMissingException("没有学校上下文，拒绝访问校内缓存"));

    public static SchoolKeys For(string schoolId) => string.IsNullOrWhiteSpace(schoolId)
        ? throw new SchoolContextMissingException("缺少学校上下文，拒绝访问校内缓存")
        : new SchoolKeys($"mo:v2:s:{schoolId}:");

    public string PostMem(string id) => _prefix + CacheKeys.PostMem(id);
    public string PostDist(string id) => _prefix + CacheKeys.PostDist(id);
    public string HotPostsMem(int count) => _prefix + CacheKeys.HotPostsMem(count);
    public string HotPostsDist(int count) => _prefix + CacheKeys.HotPostsDist(count);
    public string PostComments(string postId) => _prefix + CacheKeys.PostComments(postId);
    public string PostWatch(string id) => _prefix + CacheKeys.PostWatch(id);
    public string CommentMem(string id) => _prefix + CacheKeys.CommentMem(id);
    public string CommentDist(string id) => _prefix + CacheKeys.CommentDist(id);
    public string PostLikes(string id) => _prefix + CacheKeys.PostLikes(id);
    public string PostDislikes(string id) => _prefix + CacheKeys.PostDislikes(id);
    public string CommentLikes(string id) => _prefix + CacheKeys.CommentLikes(id);
    public string CommentDislikes(string id) => _prefix + CacheKeys.CommentDislikes(id);
    public string UserFollowing(string memberId) => _prefix + CacheKeys.UserFollowing(memberId);
    public string UserFollowers(string memberId) => _prefix + CacheKeys.UserFollowers(memberId);
    public string UserBlocked(string memberId) => _prefix + CacheKeys.UserBlocked(memberId);
    public string FollowStats(string memberId) => _prefix + CacheKeys.FollowStats(memberId);
    public string UploadKey(string key) => _prefix + CacheKeys.UploadKey(key);
    public string UploadPending() => _prefix + CacheKeys.UploadPending();
    public string UploadCleaned() => _prefix + CacheKeys.UploadCleaned();
    public string LikeLock(string targetId, string memberId) => _prefix + $"lock:like:{targetId}:{memberId}";
    public string FollowLock(string from, string to) => _prefix + $"lock:follow:{from}:{to}";
    public string BlockLock(string from, string to) => _prefix + $"lock:block:{from}:{to}";
    public string TagsActive() => _prefix + "post_tags_active";
    public string TagsAll() => _prefix + "post_tags_all";
    public string SensitiveWords() => _prefix + "ai_sensitive_word_filter";

    /// <summary>一次性私有上传凭证，只存摘要。</summary>
    public string UploadTicket(string digest) => _prefix + $"upload-ticket:{digest}";
    public string Quota(string name, string window) => _prefix + $"quota:{name}:{window}";
    public string Statistic(string name, string hour) => _prefix + $"stat:{name}:{hour}";

    /// <summary>热榜可缓存的数量档位；请求数量向上取档，因此失效时可以逐档清除。</summary>
    public static readonly int[] HotSizes = [5, 10, 15, 20, 50];
}
