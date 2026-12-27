using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using MarketOurs.DataAPI.Configs;
using MarketOurs.DataAPI.Exceptions;
using Microsoft.Extensions.Logging;
using StackExchange.Redis;

namespace MarketOurs.DataAPI.Services;

public static class VerificationScenes
{
    public const string Register = "register";
    public const string Login = "login";
    public const string PasswordReset = "password_reset";

    public static bool IsSupported(string scene) => scene is Register or Login or PasswordReset;
}

public sealed class LuckyVerifyOptions
{
    public Uri? BaseAddress { get; private init; }
    public string AppId { get; private init; } = "";
    public string AppSecret { get; private init; } = "";
    public IReadOnlySet<string> Scenes { get; private init; } = new HashSet<string>();

    public static LuckyVerifyOptions FromEnvironment(bool isDevelopment)
    {
        var scenes = (Environment.GetEnvironmentVariable("LUCKYVERIFY_SCENES") ?? "")
            .Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries)
            .ToHashSet(StringComparer.Ordinal);

        if (scenes.Count == 0) return new LuckyVerifyOptions();

        var appId = Environment.GetEnvironmentVariable("LUCKYVERIFY_APP_ID");
        var appSecret = Environment.GetEnvironmentVariable("LUCKYVERIFY_APP_SECRET");
        var url = Environment.GetEnvironmentVariable("LUCKYVERIFY_BASE_URL");
        if (scenes.Any(scene => !VerificationScenes.IsSupported(scene)) ||
            string.IsNullOrWhiteSpace(appId) || string.IsNullOrWhiteSpace(appSecret) ||
            !Uri.TryCreate(url, UriKind.Absolute, out var address) ||
            (address.Scheme != Uri.UriSchemeHttps &&
             !(isDevelopment && address.Scheme == Uri.UriSchemeHttp && address.IsLoopback)) ||
            address.AbsolutePath != "/" || address.UserInfo.Length != 0 ||
            address.Query.Length != 0 || address.Fragment.Length != 0)
        {
            throw new InvalidOperationException("LuckyVerify requires valid scenes, an application ID and secret, and an HTTPS origin.");
        }

        return new LuckyVerifyOptions { BaseAddress = address, AppId = appId, AppSecret = appSecret, Scenes = scenes };
    }
}

public sealed class LuckyVerifyClient(
    HttpClient http,
    LuckyVerifyOptions options,
    IEnumerable<IConnectionMultiplexer> redisConnections,
    ILogger<LuckyVerifyClient> logger)
{
    // LuckyVerify allows scene OTPs to live for at most one hour.
    private static readonly TimeSpan BindingLifetime = TimeSpan.FromHours(1);
    private static readonly TimeSpan ProofLifetime = TimeSpan.FromMinutes(3);
    private static readonly TimeSpan LockLifetime = TimeSpan.FromSeconds(30);
    // Outlives the 15-second provider timeout. Fixed, and never released early.
    private static readonly TimeSpan RecoveryGateLifetime = TimeSpan.FromSeconds(20);

    // Atomic, so an invalid proof never takes the gate and a gated request keeps its proof.
    // 0 = invalid proof, 1 = accepted (proof consumed, gate taken), 2 = gated.
    private const string AcceptRecoveryScript = """
        if redis.call('EXISTS', KEYS[1]) == 0 then return 0 end
        if not redis.call('SET', KEYS[2], '1', 'NX', 'PX', ARGV[1]) then return 2 end
        redis.call('DEL', KEYS[1])
        return 1
        """;

    public bool UsesEmailCode(string scene, string? account) =>
        account?.Contains('@') == true && options.Scenes.Contains(scene);

    public bool UsesCaptcha(string? scene, string? channel) =>
        channel == "email" && scene != null && options.Scenes.Contains(scene);

    public async Task<CaptchaChallengeDto> GenerateChallengeAsync(string scene)
    {
        var challenge = await PostAsync<Challenge>(
            "/api/public/challenge", new { appId = options.AppId, scene });

        if (challenge is not { Width: > 0, Height: > 0, PuzzleWidth: > 0, PuzzleHeight: > 0 } ||
            string.IsNullOrEmpty(challenge.Token))
            throw Unavailable();

        // Re-encode the opaque background as lightweight JPEG (~10KB vs ~120KB PNG)
        // so clients on slow or direct cross-border networks load the captcha reliably.
        return new CaptchaChallengeDto
        {
            Token = challenge.Token,
            BackgroundImage = CaptchaService.CompressBackgroundImageBase64(GetPngBase64(challenge.BackgroundImage)),
            PuzzleImage = GetPngBase64(challenge.PuzzleImage),
            PuzzleY = challenge.PuzzleY,
            PuzzleWidth = challenge.PuzzleWidth,
            PuzzleHeight = challenge.PuzzleHeight,
            Width = challenge.Width,
            Height = challenge.Height
        };
    }

    public async Task<string?> VerifyChallengeAsync(string scene, string token, int x)
    {
        var response = await PostAsync<ProofResponse>(
            "/api/public/challenge/verify", new { appId = options.AppId, scene, token, x },
            invalidError: "invalid_challenge");
        if (response == null) return null;
        if (string.IsNullOrEmpty(response.Proof)) throw Unavailable();

        await GetDatabase().StringSetAsync(CacheKeys.LuckyVerifyProof(scene, response.Proof), "1", ProofLifetime);
        return response.Proof;
    }

    public async Task SendEmailCodeAsync(string scene, string email, string? proof, string binding)
    {
        RequireCaptcha(proof);
        await SendEmailCodeCoreAsync(scene, email, proof!, binding, proofConsumed: false);
    }

    /// <summary>Accept an anonymous recovery request before the account is looked up. Consumes the
    /// local one-time proof and takes a fixed-lifetime per-account gate, so every public outcome
    /// is the same for known and unknown accounts. No provider request or binding is made.</summary>
    public async Task AcceptAnonymousRecoveryAsync(string scene, string email, string? proof)
    {
        RequireCaptcha(proof);
        var result = (int)await GetDatabase().ScriptEvaluateAsync(AcceptRecoveryScript,
            [
                CacheKeys.LuckyVerifyProof(scene, proof!),
                CacheKeys.LuckyVerifyBinding(scene, NormalizeEmail(email)) + ":recovery-gate"
            ],
            [(long)RecoveryGateLifetime.TotalMilliseconds]);
        if (result == 0) throw InvalidProof();
        if (result != 1) throw Busy();
    }

    /// <summary>Send an OTP for a request already accepted by <see cref="AcceptAnonymousRecoveryAsync"/>,
    /// whose proof is spent locally but still required upstream. Any failure here can only occur for a
    /// real recipient, so the caller must not expose it.</summary>
    public Task SendAcceptedRecoveryCodeAsync(string scene, string email, string proof, string binding) =>
        SendEmailCodeCoreAsync(scene, email, proof, binding, proofConsumed: true);

    private async Task SendEmailCodeCoreAsync(
        string scene, string email, string proof, string binding, bool proofConsumed)
    {
        var db = GetDatabase();
        var key = CacheKeys.LuckyVerifyBinding(scene, NormalizeEmail(email));
        var lease = await AcquireBindingLockAsync(db, key);
        try
        {
            // Require a MarketOurs-verified proof before using the upstream send quota.
            if (!proofConsumed && !await db.KeyDeleteAsync(CacheKeys.LuckyVerifyProof(scene, proof)))
                throw InvalidProof();

            // Clear the old binding before the provider may replace its OTP.
            var previousBinding = await db.StringGetDeleteAsync(key);
            try
            {
                var response = await PostAsync<SentResponse>(
                    "/api/server/email/send", new { appId = options.AppId, scene, email, proof },
                    authenticated: true, invalidError: "invalid_proof");
                if (response == null)
                    throw new BusinessException(ErrorCode.VerificationCodeInvalid, "滑块验证已过期，请重新验证");
                if (!response.Sent)
                    throw Unavailable();
            }
            catch (BusinessException ex)
            {
                // 400/429 responses occur before the upstream OTP is changed.
                if (ex.HttpStatusCode is 400 or 429 && previousBinding.HasValue)
                    await db.StringSetAsync(key, previousBinding, BindingLifetime);
                throw;
            }

            await db.StringSetAsync(key, binding, BindingLifetime);
        }
        finally
        {
            await db.LockReleaseAsync(key + ":lock", lease);
        }
    }

    public async Task<bool> VerifyEmailCodeAsync(string scene, string email, string code, string binding)
    {
        var db = GetDatabase();
        var key = CacheKeys.LuckyVerifyBinding(scene, NormalizeEmail(email));
        var lease = await AcquireBindingLockAsync(db, key);
        try
        {
            if (await db.StringGetAsync(key) != binding) return false;

            var response = await PostAsync<ValidResponse>(
                "/api/server/email/verify", new { appId = options.AppId, scene, email, code },
                authenticated: true, invalidError: "invalid_code");
            if (response?.Valid != true) return false;

            await db.KeyDeleteAsync(key);
            return true;
        }
        finally
        {
            await db.LockReleaseAsync(key + ":lock", lease);
        }
    }

    public static void RequireCaptcha(string? proof)
    {
        if (string.IsNullOrWhiteSpace(proof))
            throw new BusinessException(ErrorCode.ParameterEmpty, "请先完成滑块验证");
    }

    private IDatabase GetDatabase() =>
        redisConnections.FirstOrDefault()?.GetDatabase() ??
        throw new BusinessException(ErrorCode.CacheOperationFailed, "Redis 服务不可用");

    private static async Task<string> AcquireBindingLockAsync(IDatabase db, string key)
    {
        var lease = Guid.NewGuid().ToString("N");
        if (!await db.LockTakeAsync(key + ":lock", lease, LockLifetime))
            throw Busy();
        return lease;
    }

    private async Task<T?> PostAsync<T>(
        string path, object data, bool authenticated = false, string? invalidError = null) where T : class
    {
        try
        {
            using var request = new HttpRequestMessage(HttpMethod.Post, path) { Content = JsonContent.Create(data) };
            if (authenticated) request.Headers.Add("X-App-Secret", options.AppSecret);

            using var response = await http.SendAsync(request);
            if (response.IsSuccessStatusCode)
                return await response.Content.ReadFromJsonAsync<T>() ?? throw Unavailable();
            if (response.StatusCode == HttpStatusCode.TooManyRequests)
                throw new BusinessException(ErrorCode.TooManyRequests, "验证请求过于频繁，请稍后重试", 429, null);
            if (response.StatusCode == HttpStatusCode.BadRequest && invalidError != null)
            {
                var error = await response.Content.ReadFromJsonAsync<UpstreamError>();
                if (error?.Error == invalidError) return null;
                if (error?.Error == "invalid_email")
                    throw new BusinessException(ErrorCode.ParameterFormatError, "邮箱地址无效");
            }

            logger.LogWarning("LuckyVerify {Path} returned HTTP {Status}", path, (int)response.StatusCode);
            throw Unavailable();
        }
        catch (Exception ex) when (ex is HttpRequestException or OperationCanceledException or JsonException or NotSupportedException)
        {
            logger.LogWarning("LuckyVerify {Path} request failed ({ErrorType})", path, ex.GetType().Name);
            throw Unavailable();
        }
    }

    private static string NormalizeEmail(string email) => email.Trim().ToLowerInvariant();

    private static BusinessException InvalidProof() =>
        new(ErrorCode.VerificationCodeInvalid, "滑块验证已过期，请重新验证");

    private static BusinessException Busy() =>
        new(ErrorCode.TooManyRequests, "验证请求正在处理，请稍后重试", 429, null);

    private static BusinessException Unavailable() =>
        new(ErrorCode.ExternalServiceFailed, "验证服务暂时不可用，请稍后重试", 503, null);

    private static string GetPngBase64(string? image)
    {
        const string prefix = "data:image/png;base64,";
        return image?.StartsWith(prefix, StringComparison.Ordinal) == true && image.Length > prefix.Length
            ? image[prefix.Length..]
            : throw Unavailable();
    }

    private sealed record Challenge(
        string Token, string BackgroundImage, string PuzzleImage, int PuzzleY,
        int PuzzleWidth, int PuzzleHeight, int Width, int Height);

    private sealed record ProofResponse(string Proof);
    private sealed record SentResponse(bool Sent);
    private sealed record ValidResponse(bool Valid);
    private sealed record UpstreamError(string Error);
}
