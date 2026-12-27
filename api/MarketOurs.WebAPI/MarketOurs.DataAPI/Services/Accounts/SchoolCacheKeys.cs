namespace MarketOurs.DataAPI.Services.Accounts;

/// <summary>多校账号流程的 Redis 键。统一使用 mo:v2 前缀，不与旧键混用；流程键按学校区分。</summary>
internal static class SchoolCacheKeys
{
    public static string Session(string sessionId) => $"mo:v2:session:{sessionId}";
    public static string Flow(string scope, string flowId) => $"mo:v2:flow:{scope}:{flowId}";
    public static string FlowThrottle(string scope, string contactDigest) => $"mo:v2:flow-throttle:{scope}:{contactDigest}";
    public static string OAuthState(string stateId) => $"mo:v2:oauth-state:{stateId}";
    public static string OAuthResult(string schoolId, string code) => $"mo:v2:oauth-result:{schoolId}:{code}";
}
