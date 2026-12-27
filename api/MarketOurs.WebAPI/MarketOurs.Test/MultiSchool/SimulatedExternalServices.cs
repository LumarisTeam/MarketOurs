using System.Collections.Concurrent;
using MarketOurs.DataAPI.Services;

namespace MarketOurs.Test.MultiSchool;

/// <summary>
/// M0 / T02 外部依赖纯内存模拟器集合（SMTP 邮箱、移动端推送、OAuth 回调、审核回调）。
/// 确保多校测试零真实外发、零真实外部凭据依赖。
/// </summary>
public sealed class SimulatedExternalServices
{
    public FakeEmailService Email { get; } = new();
    public FakePushService Push { get; } = new();
    public FakeOAuthCallbackSimulator OAuth { get; } = new();
    public FakeReviewCallbackSimulator ReviewCallback { get; } = new();

    public void Reset()
    {
        Email.Reset();
        Push.Reset();
        OAuth.Reset();
        ReviewCallback.Reset();
    }
}

public sealed record SentEmailRecord(
    string To,
    string Subject,
    string Body,
    bool IsHtml,
    DateTime SentAtUtc);

public sealed class FakeEmailService : IEmailService
{
    private readonly ConcurrentQueue<SentEmailRecord> _sent = new();

    public IReadOnlyList<SentEmailRecord> SentMessages => _sent.ToArray();

    public Task<bool> SendEmailAsync(string to, string subject, string body, bool isHtml = false)
    {
        _sent.Enqueue(new SentEmailRecord(to, subject, body, isHtml, DateTime.UtcNow));
        return Task.FromResult(true);
    }

    public Task<bool> SendEmailWithTemplateAsync(string to, string subject, string templateContent, object model, bool isHtml = true)
    {
        var rendered = $"{templateContent}::{model}";
        _sent.Enqueue(new SentEmailRecord(to, subject, rendered, isHtml, DateTime.UtcNow));
        return Task.FromResult(true);
    }

    public void Reset()
    {
        while (_sent.TryDequeue(out _)) { }
    }
}

public sealed class FakePushService : IPushService
{
    private readonly ConcurrentQueue<PushSendRequest> _deliveries = new();

    public IReadOnlyList<PushSendRequest> Deliveries => _deliveries.ToArray();

    public Task SendPushNotificationAsync(PushSendRequest request)
    {
        _deliveries.Enqueue(request);
        return Task.CompletedTask;
    }

    public void Reset()
    {
        while (_deliveries.TryDequeue(out _)) { }
    }
}

public sealed record SimulatedOAuthCallbackPayload(
    string Provider,
    string SubjectId,
    string? Email,
    string DisplayName,
    string BoundSchoolSlug,
    string Purpose,
    string StateNonce);

public sealed class FakeOAuthCallbackSimulator
{
    private readonly ConcurrentQueue<SimulatedOAuthCallbackPayload> _callbacks = new();

    public IReadOnlyList<SimulatedOAuthCallbackPayload> ReceivedCallbacks => _callbacks.ToArray();

    public SimulatedOAuthCallbackPayload EmitCallback(
        string provider,
        string subjectId,
        string? email,
        string displayName,
        string boundSchoolSlug,
        string purpose = "login")
    {
        var payload = new SimulatedOAuthCallbackPayload(
            provider,
            subjectId,
            email,
            displayName,
            boundSchoolSlug,
            purpose,
            Guid.NewGuid().ToString("N"));
        _callbacks.Enqueue(payload);
        return payload;
    }

    public void Reset()
    {
        while (_callbacks.TryDequeue(out _)) { }
    }
}

public sealed record SimulatedReviewCallbackPayload(
    string SchoolSlug,
    string TargetType,
    string TargetId,
    bool Approved,
    string? Reason,
    string EventId);

public sealed class FakeReviewCallbackSimulator
{
    private readonly ConcurrentQueue<SimulatedReviewCallbackPayload> _callbacks = new();

    public IReadOnlyList<SimulatedReviewCallbackPayload> ReceivedCallbacks => _callbacks.ToArray();

    public SimulatedReviewCallbackPayload EmitDecision(
        string schoolSlug,
        string targetType,
        string targetId,
        bool approved,
        string? reason = null)
    {
        var payload = new SimulatedReviewCallbackPayload(
            schoolSlug,
            targetType,
            targetId,
            approved,
            reason,
            Guid.NewGuid().ToString("N"));
        _callbacks.Enqueue(payload);
        return payload;
    }

    public void Reset()
    {
        while (_callbacks.TryDequeue(out _)) { }
    }
}
