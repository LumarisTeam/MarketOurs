using System.Net;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using MarketOurs.Data.DataModels;
using MarketOurs.DataAPI.Configs;
using MarketOurs.DataAPI.Repos;
using MarketOurs.DataAPI.Services;
using MarketOurs.Test.MultiSchool;
using MarketOurs.WebAPI.Controllers;
using MarketOurs.WebAPI.Middlewares;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using StackExchange.Redis;

namespace MarketOurs.Test.Controllers;

/// <summary>Real loopback HTTP/MVC and exception middleware, offline repositories and delivery.</summary>
[TestFixture]
public class AnonymousAccountRecoveryHttpTests
{
    [TestCase("forgot-password")]
    [TestCase("resend-verification")]
    public async Task PublicRecovery_UnknownAndKnownHaveSameResponse_NoUnknownDelivery(string route)
    {
        const string known = "known@synthetic.invalid";
        const string missing = "missing@synthetic.invalid";
        const string active = "active@synthetic.invalid";
        var user = new UserModel { Id = "synthetic-known", Name = "Synthetic", Email = known, IsActive = false };
        var activeUser = new UserModel { Id = "synthetic-active", Name = "Synthetic", Email = active, IsActive = true };
        var repo = new Mock<IUserRepo>();
        repo.Setup(r => r.GetByAccountAsync(known)).ReturnsAsync(user);
        repo.Setup(r => r.GetByAccountAsync(missing)).ReturnsAsync((UserModel?)null);
        repo.Setup(r => r.GetByAccountAsync(active)).ReturnsAsync(activeUser);
        repo.Setup(r => r.GetByIdAsync(user.Id)).ReturnsAsync(user);
        var db = new Mock<IDatabase>();
        var redis = new Mock<IConnectionMultiplexer>();
        redis.Setup(r => r.GetDatabase(It.IsAny<int>(), It.IsAny<object>())).Returns(db.Object);
        var email = new FakeEmailService();
        var sms = new Mock<ISmsService>(MockBehavior.Strict);
        var users = new UserService(repo.Object, email, sms.Object, new SmsConfig(), [redis.Object],
            NullLogger<UserService>.Instance);
        var captcha = new Mock<ICaptchaService>(MockBehavior.Strict);
        captcha.Setup(c => c.ValidateCaptchaTokenAsync("synthetic-proof")).ReturnsAsync(true);
        using var outbound = new HttpClient(new RejectOutbound());
        var lucky = new LuckyVerifyClient(outbound, new LuckyVerifyOptions(), [redis.Object],
            NullLogger<LuckyVerifyClient>.Instance);
        var builder = WebApplication.CreateBuilder(new WebApplicationOptions { EnvironmentName = "Testing" });
        builder.WebHost.UseUrls("http://127.0.0.1:0");
        builder.Services.AddControllers().AddApplicationPart(typeof(AuthController).Assembly);
        builder.Services.AddAuthorization();
        builder.Services.AddSingleton<IUserService>(users);
        builder.Services.AddSingleton(new Mock<ILoginService>(MockBehavior.Strict).Object);
        builder.Services.AddSingleton(captcha.Object);
        builder.Services.AddSingleton(lucky);
        await using var app = builder.Build();
        app.UseMiddleware<GlobalExceptionMiddleware>();
        app.MapControllers();
        await app.StartAsync();
        using var client = new HttpClient { BaseAddress = new Uri(app.Urls.Single()) };

        using var unknown = await client.PostAsJsonAsync("/Auth/" + route,
            new { Account = missing, CaptchaToken = "synthetic-proof" });
        var unknownBody = await PublicBody(unknown);
        Assert.That(email.SentMessages, Is.Empty, "Unknown account must not receive delivery");
        Assert.That(db.Invocations.Any(i => i.Method.Name == nameof(IDatabase.StringSetAsync)), Is.False,
            "Unknown account must not create a reset or verification token");
        using var found = await client.PostAsJsonAsync("/Auth/" + route,
            new { Account = known, CaptchaToken = "synthetic-proof" });
        var foundBody = await PublicBody(found);

        Assert.Multiple(() =>
        {
            Assert.That(unknown.StatusCode, Is.EqualTo(HttpStatusCode.OK));
            Assert.That(found.StatusCode, Is.EqualTo(HttpStatusCode.OK));
            Assert.That(unknownBody, Is.EqualTo(foundBody));
            Assert.That(email.SentMessages.Count, Is.EqualTo(1));
            Assert.That(email.SentMessages.SingleOrDefault()?.To, Is.EqualTo(known));
        });
        if (route == "resend-verification")
        {
            using var alreadyActive = await client.PostAsJsonAsync("/Auth/" + route,
                new { Account = active, CaptchaToken = "synthetic-proof" });
            Assert.That(alreadyActive.StatusCode, Is.EqualTo(HttpStatusCode.OK));
            Assert.That(await PublicBody(alreadyActive), Is.EqualTo(foundBody));
            Assert.That(email.SentMessages.Count, Is.EqualTo(1));
        }
        else
        {
            captcha.Verify(c => c.ValidateCaptchaTokenAsync("synthetic-proof"), Times.Exactly(2));
        }
    }

    [Test]
    public async Task UnsentLuckyVerifyProof_IsConsumedExactlyOnce_WithoutBindingOrProviderCall()
    {
        const string scene = VerificationScenes.PasswordReset;
        const string address = "missing@synthetic.invalid";
        const string proof = "synthetic-local-proof";
        // 原子脚本的真实 Redis 语义由 ReviewFindingAnonymousConcurrencyTests 验证。
        var db = new Mock<IDatabase>();
        db.SetupSequence(value => value.ScriptEvaluateAsync(It.IsAny<string>(), It.IsAny<RedisKey[]>(),
                It.IsAny<RedisValue[]>(), It.IsAny<CommandFlags>()))
            .ReturnsAsync(RedisResult.Create((RedisValue)1)).ReturnsAsync(RedisResult.Create((RedisValue)0));
        var redis = new Mock<IConnectionMultiplexer>();
        redis.Setup(value => value.GetDatabase(It.IsAny<int>(), It.IsAny<object>())).Returns(db.Object);
        using var outbound = new HttpClient(new RejectOutbound());
        var lucky = new LuckyVerifyClient(outbound, new LuckyVerifyOptions(), [redis.Object],
            NullLogger<LuckyVerifyClient>.Instance);
        await lucky.AcceptAnonymousRecoveryAsync(scene, address, proof);
        var error = Assert.ThrowsAsync<MarketOurs.DataAPI.Exceptions.BusinessException>(() =>
            lucky.AcceptAnonymousRecoveryAsync(scene, address, proof));
        Assert.That(error!.ErrorCode, Is.EqualTo(MarketOurs.DataAPI.Exceptions.ErrorCode.VerificationCodeInvalid));
        db.Verify(value => value.ScriptEvaluateAsync(It.IsAny<string>(),
            It.Is<RedisKey[]>(keys => keys[0] == CacheKeys.LuckyVerifyProof(scene, proof)),
            It.IsAny<RedisValue[]>(), It.IsAny<CommandFlags>()), Times.Exactly(2));
        Assert.That(db.Invocations, Has.Count.EqualTo(2), "no other storage access, binding or token");
    }

    private static async Task<string> PublicBody(HttpResponseMessage message)
    {
        var json = JsonNode.Parse(await message.Content.ReadAsStringAsync())!.AsObject();
        // These vary per request even for identical accounts; all semantic fields
        // must match and are retained.
        json.Remove("requestId");
        json.Remove("timestamp");
        return json.ToJsonString();
    }

    private sealed class RejectOutbound : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
            throw new InvalidOperationException("External requests are prohibited by this test.");
    }
}
