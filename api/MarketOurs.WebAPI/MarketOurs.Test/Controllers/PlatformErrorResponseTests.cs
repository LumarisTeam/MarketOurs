using System.Text.Json.Nodes;
using MarketOurs.DataAPI.Configs;
using MarketOurs.DataAPI.Exceptions;
using MarketOurs.WebAPI.Controllers;
using MarketOurs.WebAPI.Middlewares;
using MarketOurs.WebAPI.Services;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using StackExchange.Redis;

namespace MarketOurs.Test.Controllers;

public class PlatformErrorResponseTests
{
    [Test]
    public async Task Blacklist_ReturnsJson429()
    {
        using var limits = new RateLimitService(new RateLimitConfig(), NullLogger<RateLimitService>.Instance, []);
        var blacklist = new Mock<IIpBlacklistCacheService>();
        blacklist.Setup(b => b.IsIpBlacklistedAsync(It.IsAny<string>())).ReturnsAsync(true);
        var middleware = new RateLimitMiddleware(_ => throw new AssertionException("blocked request continued"),
            NullLogger<RateLimitMiddleware>.Instance, limits, blacklist.Object);
        var context = new DefaultHttpContext();
        using var body = new MemoryStream();
        context.Response.Body = body;
        await middleware.InvokeAsync(context);
        var json = JsonNode.Parse(body.ToArray())!;
        Assert.That(context.Response.StatusCode, Is.EqualTo(429));
        Assert.That(json["code"]!.GetValue<int>(), Is.EqualTo(429));
        Assert.That(json["errorCode"]!.GetValue<int>(), Is.EqualTo(ErrorCode.IpBlacklisted));
    }

    [Test]
    public async Task CacheFailure_Returns500WithoutExceptionDetails()
    {
        var redis = new Mock<IConnectionMultiplexer>();
        redis.Setup(r => r.GetDatabase(It.IsAny<int>(), It.IsAny<object>())).Throws(new InvalidOperationException("internal details"));
        var controller = new CacheController([redis.Object], NullLogger<CacheController>.Instance)
        {
            ControllerContext = new ControllerContext { HttpContext = new DefaultHttpContext() }
        };
        var result = (ObjectResult)(await controller.CleanData(default)).Result!;
        var body = (ApiResponse<string>)result.Value!;
        Assert.That(result.StatusCode, Is.EqualTo(500));
        Assert.That(body.Code, Is.EqualTo(500));
        Assert.That(body.Message, Does.Not.Contain("internal details"));
    }
}
