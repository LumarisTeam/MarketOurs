using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using MarketOurs.Data.DataModels;
using MarketOurs.Data.DTOs;
using MarketOurs.Data.Schools;
using MarketOurs.DataAPI.Configs;
using MarketOurs.DataAPI.Exceptions;
using Microsoft.Extensions.Logging;
using StackExchange.Redis;

namespace MarketOurs.DataAPI.Services.Accounts;

/// <summary>会话种类互不继承：学校会话只在本校有效，平台会话不含任何校内权限，账号会话只能办理本人账号事务。</summary>
public enum SessionKind { School, Account, Platform }

public static class SessionClaims
{
    public const string Kind = "session_kind";
    public const string SessionId = "sid";
    public const string SchoolId = "school_id";
    public const string MemberId = "member_id";
    public const string AccountVersion = "acv";
    public const string AccessVersion = "mbv";
    public const string SchoolEpoch = "sce";
    public const string Device = "device";
}

/// <summary>签发访问令牌所需的会话快照。</summary>
public sealed record SessionDescriptor(string SessionId, SessionKind Kind, string AccountId, int AccountVersion,
    string? SchoolId, string? MemberId, int AccessVersion, int SchoolEpoch, string Device);

/// <summary>核对数据库后的有效会话。</summary>
public sealed record ValidSession(SessionDescriptor Descriptor, SessionState State)
{
    public SchoolActor? Actor => Descriptor.Kind == SessionKind.School
        ? new SchoolActor(Descriptor.AccountId, Descriptor.AccountVersion, Descriptor.MemberId!, Descriptor.AccessVersion, Descriptor.SchoolEpoch)
        : null;
}

public interface ISessionService
{
    /// <summary>accountVersion 为核对凭据时的账号代次；签发前已改密、认领或停用时拒绝，旧凭据不能赶在撤销之后取得会话。</summary>
    Task<TokenDto> IssueSchoolAsync(string accountId, string schoolId, string device, CancellationToken ct = default, int? accountVersion = null);
    Task<TokenDto> IssueAccountAsync(string accountId, string device, CancellationToken ct = default, int? accountVersion = null);
    Task<TokenDto> IssuePlatformAsync(string accountId, string device, CancellationToken ct = default, int? accountVersion = null);

    /// <summary>原子轮换。会话种类、学校与设备必须与签发时一致；同一刷新令牌最多成功一次。</summary>
    Task<TokenDto> RefreshAsync(string refreshToken, string device, SessionKind kind, string? schoolId, CancellationToken ct = default);

    /// <summary>核对会话仍存在且账号、学校、成员状态与各代次一致。无法确认时一律视为无效。</summary>
    Task<ValidSession?> ValidateAsync(ClaimsPrincipal principal, CancellationToken ct = default);

    /// <summary>会话是否仍有效且属于该账号；用于第三方绑定回调复核发起会话。</summary>
    Task<bool> IsActiveAsync(string sessionId, string accountId, CancellationToken ct = default);

    Task KeepAfterPasswordChangeAsync(string sessionId, string accountId, int version);
    Task RevokeAsync(string sessionId);
}

/// <summary>
/// 会话存于 Redis，权限状态以数据库为准。两者任一无法确认都拒绝，不降级为只验签名。
/// 撤权、停校、改密和转校只需在数据库递增对应代次，旧会话在下一次请求即失效。
/// </summary>
public sealed class SessionService(
    IEnumerable<IConnectionMultiplexer> redisConnections,
    ISessionStateStore states,
    IJwtService jwt,
    JwtConfig config,
    ILogger<SessionService> logger) : ISessionService
{
    private const string RotateScript = """
        local raw = redis.call('GET', KEYS[1])
        if not raw then return 0 end
        local session = cjson.decode(raw)
        if session.RefreshHash ~= ARGV[1] or session.Session.AccountVersion ~= tonumber(ARGV[4]) then return 0 end
        redis.call('SET', KEYS[1], ARGV[2], 'EX', ARGV[3])
        return 1
        """;

    private sealed record StoredSession(SessionDescriptor Session, string RefreshHash);

    public async Task<TokenDto> IssueSchoolAsync(string accountId, string schoolId, string device, CancellationToken ct = default, int? accountVersion = null)
    {
        var state = await states.LoadSchoolAsync(accountId, schoolId, ct);
        RequireSchoolAccess(state);
        RequireUnchanged(state!, accountVersion);
        return await StoreAsync(Describe(SessionKind.School, NewId(), state!, NormalizeDevice(device)));
    }

    public async Task<TokenDto> IssueAccountAsync(string accountId, string device, CancellationToken ct = default, int? accountVersion = null)
    {
        var state = await states.LoadAccountAsync(accountId, ct);
        if (state is not { AccountActive: true }) throw new AuthException(ErrorCode.AccountDisabled, "账号已被停用", 403);
        RequireUnchanged(state, accountVersion);
        return await StoreAsync(Describe(SessionKind.Account, NewId(), state, NormalizeDevice(device)));
    }

    public async Task<TokenDto> IssuePlatformAsync(string accountId, string device, CancellationToken ct = default, int? accountVersion = null)
    {
        var state = await states.LoadAccountAsync(accountId, ct);
        if (state is not { AccountActive: true }) throw new AuthException(ErrorCode.AccountDisabled, "账号已被停用", 403);
        if (state.PlatformRole == null) throw new AuthException(ErrorCode.InsufficientPermission, "没有平台权限", 403);
        RequireUnchanged(state, accountVersion);
        return await StoreAsync(Describe(SessionKind.Platform, NewId(), state, NormalizeDevice(device)));
    }

    private static void RequireUnchanged(SessionState state, int? accountVersion)
    {
        if (accountVersion is { } version && state.AccountVersion != version) throw new AuthException(ErrorCode.InvalidCredentials, "账号凭据已变更，请重新登录");
    }

    public async Task<TokenDto> RefreshAsync(string refreshToken, string device, SessionKind kind, string? schoolId, CancellationToken ct = default)
    {
        var dot = refreshToken.IndexOf('.');
        if (dot <= 0) throw InvalidRefresh();
        var sessionId = refreshToken[..dot];
        var hash = Hash(refreshToken);
        try
        {
            var db = Database();
            var raw = await db.StringGetAsync(SchoolCacheKeys.Session(sessionId));
            if (!raw.HasValue || Parse(raw!) is not { } stored || stored.RefreshHash != hash || stored.Session.Kind != kind ||
                stored.Session.SchoolId != schoolId || stored.Session.Device != NormalizeDevice(device) ||
                await LoadCurrentAsync(stored.Session, ct) == null)
                throw InvalidRefresh();

            // 代次不变才能轮换，刷新不会吸收撤权后的新状态，也不能改变学校。
            var next = NewRefreshToken(sessionId);
            var rotated = (int)await db.ScriptEvaluateAsync(RotateScript, [SchoolCacheKeys.Session(sessionId)],
                [hash, Serialize(new StoredSession(stored.Session, Hash(next))), (long)Lifetime(stored.Session.Device).TotalSeconds, stored.Session.AccountVersion]);
            if (rotated != 1) throw InvalidRefresh();
            return new TokenDto { AccessToken = await jwt.CreateSessionToken(stored.Session), RefreshToken = next };
        }
        catch (Exception ex) when (ex is RedisException or TimeoutException)
        {
            throw Unavailable(ex);
        }
    }

    public async Task<ValidSession?> ValidateAsync(ClaimsPrincipal principal, CancellationToken ct = default)
    {
        if (Read(principal) is not { } claimed) return null;
        try
        {
            var raw = await Database().StringGetAsync(SchoolCacheKeys.Session(claimed.SessionId));
            if (!raw.HasValue || Parse(raw!) is not { } stored || claimed.AccountVersion > stored.Session.AccountVersion ||
                stored.Session != (claimed with { AccountVersion = stored.Session.AccountVersion })) return null;
            // 同一 sid 改密后，已签发的访问令牌仍携带旧代次。只信任服务端保存的代次。
            claimed = stored.Session;
        }
        catch (Exception ex) when (ex is RedisException or TimeoutException or BusinessException)
        {
            logger.LogError("Session could not be confirmed ({ErrorType}); request treated as unauthenticated", ex.GetType().Name);
            return null;
        }

        var state = await LoadCurrentAsync(claimed, ct);
        return state == null ? null : new ValidSession(claimed, state);
    }

    public async Task<bool> IsActiveAsync(string sessionId, string accountId, CancellationToken ct = default)
    {
        try
        {
            var raw = await Database().StringGetAsync(SchoolCacheKeys.Session(sessionId));
            return raw.HasValue && Parse(raw!) is { } stored && stored.Session.AccountId == accountId &&
                   await LoadCurrentAsync(stored.Session, ct) != null;
        }
        catch (Exception ex) when (ex is RedisException or TimeoutException)
        {
            throw Unavailable(ex);
        }
    }

    public async Task KeepAfterPasswordChangeAsync(string sessionId, string accountId, int version)
    {
        // 只推进发起改密的会话，保留原有过期时间和并发轮换后的刷新凭据，绝不重建已注销的会话。
        const string script = """
            local raw = redis.call('GET', KEYS[1])
            if not raw then return 0 end
            local stored = cjson.decode(raw)
            local session = stored.Session
            if session.AccountId ~= ARGV[1] or session.AccountVersion ~= tonumber(ARGV[2]) then return 0 end
            session.AccountVersion = session.AccountVersion + 1
            redis.call('SET', KEYS[1], cjson.encode(stored), 'KEEPTTL')
            return 1
            """;
        try
        {
            await Database().ScriptEvaluateAsync(script, [SchoolCacheKeys.Session(sessionId)], [accountId, version]);
        }
        catch (Exception ex) when (ex is RedisException or TimeoutException)
        {
            // 数据库已提交，旧代次已失效，不能向客户端报告改密失败。
            logger.LogWarning(ex, "Password changed but the current session could not be retained");
        }
    }

    public async Task RevokeAsync(string sessionId)
    {
        try
        {
            await Database().KeyDeleteAsync(SchoolCacheKeys.Session(sessionId));
        }
        catch (Exception ex) when (ex is RedisException or TimeoutException)
        {
            // 未能确认删除时不能报告已注销。
            throw Unavailable(ex);
        }
    }

    private async Task<SessionState?> LoadCurrentAsync(SessionDescriptor session, CancellationToken ct)
    {
        if (session.Kind == SessionKind.School)
        {
            var school = await states.LoadSchoolAsync(session.AccountId, session.SchoolId!, ct);
            return school is { AccountActive: true, SchoolStatus: SchoolStatus.Active or SchoolStatus.Pilot, MemberStatus: SchoolMemberStatus.Active } &&
                   school.MemberId == session.MemberId && school.AccountVersion == session.AccountVersion &&
                   school.AccessVersion == session.AccessVersion && school.SchoolEpoch == session.SchoolEpoch
                ? school
                : null;
        }

        var account = await states.LoadAccountAsync(session.AccountId, ct);
        return account is { AccountActive: true } && account.AccountVersion == session.AccountVersion &&
               (session.Kind != SessionKind.Platform || account.PlatformRole != null)
            ? account
            : null;
    }

    private static void RequireSchoolAccess(SessionState? state)
    {
        if (state is not { AccountActive: true }) throw new AuthException(ErrorCode.AccountDisabled, "账号已被停用", 403);
        if (state.SchoolStatus is not (SchoolStatus.Active or SchoolStatus.Pilot))
            throw new AuthException(ErrorCode.SchoolSuspended, "学校未开放登录", 403);
        if (state.MemberStatus == SchoolMemberStatus.Suspended) throw new AuthException(ErrorCode.MemberSuspended, "成员身份已被本校冻结", 403);
        if (state.MemberStatus != SchoolMemberStatus.Active)
            throw new AuthException(ErrorCode.SchoolMembershipRequired, "账号不是本校成员", 403);
    }

    private static SessionDescriptor Describe(SessionKind kind, string id, SessionState state, string device) => new(id, kind,
        state.AccountId, state.AccountVersion, state.SchoolId, state.MemberId, state.AccessVersion, state.SchoolEpoch, device);

    private async Task<TokenDto> StoreAsync(SessionDescriptor session)
    {
        var refresh = NewRefreshToken(session.SessionId);
        try
        {
            if (!await Database().StringSetAsync(SchoolCacheKeys.Session(session.SessionId),
                    Serialize(new StoredSession(session, Hash(refresh))), Lifetime(session.Device), When.NotExists))
                throw new BusinessException(ErrorCode.CacheOperationFailed, "会话建立失败", 503, null);
        }
        catch (Exception ex) when (ex is RedisException or TimeoutException)
        {
            throw Unavailable(ex);
        }

        return new TokenDto { AccessToken = await jwt.CreateSessionToken(session), RefreshToken = refresh };
    }

    private static SessionDescriptor? Read(ClaimsPrincipal principal)
    {
        var id = principal.FindFirstValue(SessionClaims.SessionId);
        var account = principal.FindFirstValue("sub");
        if (string.IsNullOrEmpty(id) || string.IsNullOrEmpty(account) ||
            principal.FindFirstValue("usage") != "access" ||
            !Enum.TryParse<SessionKind>(principal.FindFirstValue(SessionClaims.Kind), out var kind) ||
            !int.TryParse(principal.FindFirstValue(SessionClaims.AccountVersion), out var accountVersion) ||
            !int.TryParse(principal.FindFirstValue(SessionClaims.AccessVersion), out var accessVersion) ||
            !int.TryParse(principal.FindFirstValue(SessionClaims.SchoolEpoch), out var epoch))
            return null;
        return new SessionDescriptor(id, kind, account, accountVersion, principal.FindFirstValue(SessionClaims.SchoolId),
            principal.FindFirstValue(SessionClaims.MemberId), accessVersion, epoch, principal.FindFirstValue(SessionClaims.Device) ?? "");
    }

    private static string Serialize(StoredSession stored) => JsonSerializer.Serialize(stored);

    private static StoredSession? Parse(string raw)
    {
        try { return JsonSerializer.Deserialize<StoredSession>(raw); }
        catch (JsonException) { return null; }
    }

    private IDatabase Database() => redisConnections.FirstOrDefault()?.GetDatabase()
                                    ?? throw new BusinessException(ErrorCode.CacheUnavailable, "会话服务不可用", 503, null);

    private TimeSpan Lifetime(string device) => TimeSpan.FromHours(device switch
    {
        nameof(DeviceType.Mobile) => config.MobileRefreshTokenExpiryHours,
        nameof(DeviceType.Desktop) => config.DesktopRefreshTokenExpiryHours,
        _ => config.WebRefreshTokenExpiryHours
    });

    private static string NormalizeDevice(string? device) => (device ?? "").GetDeviceTypeEnum().ToString();
    private static string NewId() => Guid.NewGuid().ToString("N");
    private static string NewRefreshToken(string sessionId) => $"{sessionId}.{Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(32))}";
    private static string Hash(string value) => Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(value)));
    private static AuthException InvalidRefresh() => new(ErrorCode.RefreshTokenInvalid, "刷新令牌无效或已过期");

    private BusinessException Unavailable(Exception ex)
    {
        logger.LogError("Session store is unavailable ({ErrorType})", ex.GetType().Name);
        return new BusinessException(ErrorCode.CacheUnavailable, "会话服务暂时不可用，请稍后重试", 503, null);
    }
}
