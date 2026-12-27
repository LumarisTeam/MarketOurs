using System.Net;
using System.Net.Http.Headers;
using System.Reflection;
using System.Security.Claims;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;
using Amazon.S3;
using Amazon.S3.Model;
using MarketOurs.Data;
using MarketOurs.Data.Schools;
using MarketOurs.Data.DataModels;
using MarketOurs.Data.DTOs;
using MarketOurs.DataAPI.Configs;
using MarketOurs.DataAPI.Exceptions;
using MarketOurs.DataAPI.Repos;
using MarketOurs.DataAPI.Services;
using MarketOurs.DataAPI.Services.Background;
using MarketOurs.WebAPI.Controllers;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Moq;
using ParadeDB.EntityFrameworkCore.Extensions;
using SixLabors.ImageSharp;
using SixLabors.ImageSharp.PixelFormats;
using StackExchange.Redis;

namespace MarketOurs.Test.Integration;

/// <summary>
/// 附件清理、审核拒绝与流式上传。真实临时 PostgreSQL/Redis、临时本地文件盒；
/// S3 与 Vercel 仅为进程内替身，不产生任何外部请求。
/// </summary>
[TestFixture]
[Category("Integration")]
[NonParallelizable]
public class FullPlanFindingUploadTests : IntegrationTestBase
{
    private static readonly JsonSerializerOptions WebJson = new(JsonSerializerDefaults.Web);

    private string _webRoot = null!;
    private ServiceProvider _services = null!;
    private IConnectionMultiplexer _redis = null!;
    private Mock<IAmazonS3> _s3 = null!;
    private List<(string? ContentType, byte[] Body)> _s3Puts = null!;
    private RecordingHandler _vercel = null!;
    private UserModel _userA = null!;
    private UserModel _userB = null!;

    protected override bool RequireIntegrationGate => true;

    [TearDown]
    public async Task TearDown()
    {
        if (_services != null) await _services.DisposeAsync();
        _redis?.Dispose();
        _vercel?.Dispose();
        if (_webRoot != null && Directory.Exists(_webRoot)) Directory.Delete(_webRoot, true);
    }

    #region Finding 01

    [Test]
    public async Task FullPlanFinding01_CommentWithUploadKey_CreateAndUpdate_SurviveRepeatedCleanup()
    {
        await Build("Local");
        var post = await SeedPost(_userA);
        var (createKey, createUrl) = await Upload();
        var created = await Scoped<ICommentService, CommentDto>(s => s.CreateAsync(Dto<CommentCreateDto>(new
            { content = "c", images = new[] { createUrl }, userId = _userA.Id, postId = post.Id, uploadKey = createKey })));

        var (updateKey, updateUrl) = await Upload();
        await Scoped<ICommentService, CommentDto>(s => s.UpdateAsync(created.Id, Dto<CommentUpdateDto>(new
            { content = "u", images = new[] { createUrl, updateUrl }, uploadKey = updateKey })));

        await Cleanup();
        await Expire(createUrl, updateUrl);
        await Cleanup();
        Assert.Multiple(() =>
        {
            Assert.That(Exists(createUrl), Is.True);
            Assert.That(Exists(updateUrl), Is.True);
        });
    }

    [Test]
    public async Task FullPlanFinding01_CommentUploadKey_MergesTrackedImages_AndRejectsOversizedKey()
    {
        await Build("Local");
        var post = await SeedPost(_userA);
        var (key, url) = await Upload();
        var created = await Scoped<ICommentService, CommentDto>(s => s.CreateAsync(Dto<CommentCreateDto>(new
            { content = "c", userId = _userA.Id, postId = post.Id, uploadKey = key })));
        Assert.That(created.Images, Is.EqualTo(new[] { url }));

        foreach (var type in new[] { typeof(CommentCreateDto), typeof(CommentUpdateDto) })
            Assert.That(type.GetProperty("UploadKey")?.GetCustomAttribute<System.ComponentModel.DataAnnotations.MaxLengthAttribute>()?.Length,
                Is.EqualTo(64), type.Name);
    }

    [Test]
    public async Task FullPlanFinding01_UnexpiredUnclaimedUpload_IsKept_ExpiredOneIsDeleted()
    {
        await Build("Local");
        var (_, fresh) = await Upload();
        var (_, stale) = await Upload();
        await Cleanup();
        await Cleanup();
        Assert.That(Exists(fresh) && Exists(stale), Is.True, "uploads within their lifetime must be kept");

        // 超过有效期后上传密钥本身已从 Redis 消失，清理仍须依靠独立过期索引找到文件。
        await _redis.GetDatabase().KeyDeleteAsync((await Keys("*upload_key:*")).ToArray());
        await Expire(stale);
        await Cleanup();
        Assert.Multiple(() =>
        {
            Assert.That(Exists(stale), Is.False);
            Assert.That(Exists(fresh), Is.True);
        });
    }

    [Test]
    public async Task FullPlanFinding01_LegacyClientWithoutKeyInRequest_KeepsPublishedImages()
    {
        await Build("Local");
        var post = await SeedPost(_userA);
        var (_, commentUrl) = await Upload();
        var (_, postUrl) = await Upload();
        await Scoped<ICommentService, CommentDto>(s => s.CreateAsync(new CommentCreateDto
            { Content = "legacy", Images = [commentUrl], UserId = _userA.Id, PostId = post.Id }));
        await Scoped<IPostService, PostDto>(s => s.CreateAsync(new PostCreateDto
            { Title = "legacy", Content = "legacy", Images = [postUrl], UserId = _userA.Id }));
        await Expire(commentUrl, postUrl);
        await Cleanup();
        await Cleanup();
        Assert.That(Exists(commentUrl) && Exists(postUrl), Is.True);
    }

    [Test]
    public async Task FullPlanFinding01_ExpiredEntryStillReferencedInDatabase_IsNeverDeleted()
    {
        await Build("Local");
        var post = await SeedPost(_userA);
        var urls = new List<string>();
        for (var i = 0; i < 3; i++) urls.Add((await Upload()).Url);
        await using (var context = CreateContext())
        {
            // 数据库已提交、确认步骤丢失（进程崩溃）的等价状态。
            await context.Posts.Where(p => p.Id == post.Id)
                .ExecuteUpdateAsync(s => s.SetProperty(p => p.Images, new List<string> { urls[0] }));
            context.Commits.Add(new CommentModel
                { Id = Guid.NewGuid().ToString("N"), Content = "x", Images = [urls[1]], PostId = post.Id, UserId = _userA.Id });
            await context.Users.Where(u => u.Id == _userA.Id)
                .ExecuteUpdateAsync(s => s.SetProperty(u => u.Avatar, urls[2]));
            await context.SaveChangesAsync();
        }

        await Expire([.. urls]);
        await Cleanup();
        Assert.That(urls.All(Exists), Is.True);
    }

    [Test]
    public async Task FullPlanFinding01_PublishRacingCleanup_NeverPublishesDeletedImages()
    {
        await Build("Local");
        var published = 0;
        for (var i = 0; i < 40; i++)
        {
            var (key, url) = await Upload();
            await Expire(url);
            var create = Task.Run(() => Scoped<IPostService, PostDto>(s => s.CreateAsync(new PostCreateDto
            {
                Title = "race", Content = "race", Images = [url], UserId = _userA.Id, UploadKey = i % 2 == 0 ? key : null
            })));
            // 逐步错开起点（0–39ms），使清理落在认领之前、认领与提交之间、提交之后。
            var delay = i;
            var cleanup = Task.Run(async () =>
            {
                await Task.Delay(delay);
                await Cleanup();
            });
            try
            {
                await create;
                published++;
                await cleanup;
                Assert.That(Exists(url), Is.True, $"iteration {i}: published image was deleted");
            }
            catch (CustomException ex)
            {
                await cleanup;
                await using var context = CreateContext();
                Assert.Multiple(() =>
                {
                    Assert.That(ex.HttpStatusCode, Is.InRange(400, 499));
                    Assert.That(context.Posts.Count(p => p.Images.Contains(url)), Is.Zero);
                });
            }
        }

        await TestContext.Out.WriteLineAsync($"published={published}/40");
        Assert.That(published, Is.InRange(1, 39), "both the publisher and the cleanup must win at least once");
    }

    [Test]
    public async Task FullPlanFinding01_ImagesAlreadyCleaned_AreRejectedInsteadOfPublishedBroken()
    {
        await Build("Local");
        var post = await SeedPost(_userA);
        var (key, url) = await Upload();
        await Expire(url);
        await Cleanup();
        Assert.That(Exists(url), Is.False);
        var error = Assert.ThrowsAsync<BusinessException>(() => Scoped<ICommentService, CommentDto>(s => s.CreateAsync(
            Dto<CommentCreateDto>(new { content = "late", images = new[] { url }, userId = _userA.Id, postId = post.Id, uploadKey = key }))));
        Assert.That(error!.HttpStatusCode, Is.EqualTo(400));
        await using var context = CreateContext();
        Assert.That(await context.Commits.CountAsync(), Is.Zero);
    }

    [Test]
    public async Task FullPlanFinding01_FailedPublish_KeepsUploadForRetry()
    {
        await Build("Local");
        var (key, url) = await Upload();
        var dto = new PostCreateDto
            { Title = new string('x', 500), Content = "c", Images = [url], UserId = _userA.Id, UploadKey = key };
        Assert.CatchAsync(() => Scoped<IPostService, PostDto>(s => s.CreateAsync(dto)));
        Assert.That(Exists(url), Is.True, "a failed database write must not destroy the upload");
        dto.Title = "retry";
        var created = await Scoped<IPostService, PostDto>(s => s.CreateAsync(dto));
        await Expire(url);
        await Cleanup();
        Assert.That(created.Images, Is.EqualTo(new[] { url }));
        Assert.That(Exists(url), Is.True);
    }

    [Test]
    public async Task FullPlanFinding01_StorageFailureDuringCleanup_IsRetriedLater()
    {
        await Build("Local");
        var (_, url) = await Upload();
        await Expire(url);
        var failing = new Mock<IStorageService>();
        failing.Setup(s => s.DeleteFileAsync(It.IsAny<string>())).ThrowsAsync(new IOException("synthetic"));
        failing.Setup(s => s.DeleteFilesAsync(It.IsAny<IEnumerable<string>>())).ThrowsAsync(new IOException("synthetic"));
        await Cleanup(failing.Object);
        Assert.That(Exists(url), Is.True);
        await Expire(url);
        await Cleanup();
        Assert.That(Exists(url), Is.False, "index entry must survive a storage failure");
    }

    #endregion

    #region Finding 02

    [TestCase("Local", false)]
    [TestCase("Local", true)]
    [TestCase("S3", false)]
    [TestCase("S3", true)]
    [TestCase("Vercel", false)]
    [TestCase("Vercel", true)]
    public async Task FullPlanFinding02_RejectedPostReferencingForeignImage_NeverDeletesIt(string storage, bool viaUpdate)
    {
        await Build(storage, reject: true);
        var url = storage switch
        {
            "Local" => await WriteLocalFile(),
            "S3" => "https://synthetic-bucket.s3.us-east-1.amazonaws.com/uploads/images/" + Guid.NewGuid().ToString("N") + ".png",
            _ => "https://synthetic.public.blob.vercel-storage.com/uploads/images/" + Guid.NewGuid().ToString("N") + ".png"
        };
        var victim = await SeedPost(_userA, url);
        var worker = _services.GetServices<Microsoft.Extensions.Hosting.IHostedService>().OfType<ReviewBackgroundService>().Single();
        await worker.StartAsync(CancellationToken.None);
        try
        {
            string attackId;
            if (viaUpdate)
            {
                attackId = (await SeedPost(_userB)).Id;
                await Scoped<IPostService, PostDto>(s => s.UpdateAsync(attackId, new PostUpdateDto
                    { Title = "attack", Content = "synthetic-rejected", Images = [url] }));
            }
            else
            {
                attackId = (await Scoped<IPostService, PostDto>(s => s.CreateAsync(new PostCreateDto
                    { Title = "attack", Content = "synthetic-rejected", Images = [url], UserId = _userB.Id }))).Id;
            }

            // 审核结果通知在全部审核副作用之后入队，可作为确定的完成信号。
            var notifications = _services.GetRequiredService<NotificationMessageQueue>();
            for (var i = 0; i < 100 && !notifications.TryDequeue(out _); i++) await Task.Delay(50);

            await using var context = CreateContext();
            var rejected = await context.Posts.AsNoTracking().SingleAsync(p => p.Id == attackId);
            var untouched = await context.Posts.AsNoTracking().SingleAsync(p => p.Id == victim.Id);
            Assert.Multiple(() =>
            {
                Assert.That(rejected.IsReview, Is.False);
                Assert.That(rejected.AiReason, Is.EqualTo("synthetic rejection"));
                Assert.That(untouched.Images, Is.EqualTo(new[] { url }));
                Assert.That(storage != "Local" || Exists(url), Is.True, "victim file was deleted");
                Assert.That(_s3.Invocations.Count(i => i.Method.Name.StartsWith("DeleteObject")), Is.Zero);
                Assert.That(_vercel.Requests, Is.Empty);
            });
        }
        finally
        {
            await worker.StopAsync(CancellationToken.None);
        }
    }

    [TestCase("https://evil-s3.synthetic.invalid/uploads/images/victim.png")]
    [TestCase("https://other-bucket.s3.us-east-1.amazonaws.com/uploads/images/victim.png")]
    [TestCase("https://synthetic-bucket.s3.us-east-1.amazonaws.com.synthetic.invalid/uploads/images/victim.png")]
    [TestCase("https://synthetic-bucket.s3.us-east-1.amazonaws.com/private/victim.png")]
    public async Task FullPlanFinding02_S3_ForeignUrl_IsNotMappedToOwnBucketKey(string url)
    {
        await Build("S3");
        using var scope = _services.CreateScope();
        var storage = scope.ServiceProvider.GetRequiredService<IStorageService>();
        Assert.That(await storage.DeleteFileAsync(url), Is.False);
        Assert.That(await storage.DeleteFilesAsync([url]), Is.Zero);
        Assert.That(_s3.Invocations.Count(i => i.Method.Name.StartsWith("DeleteObject")), Is.Zero);
    }

    #endregion

    #region Finding 06

    [TestCase("Local")]
    [TestCase("S3")]
    public async Task FullPlanFinding06_Stream_InvalidContent_IsRejectedWithoutResidue(string storage)
    {
        await using var app = await StartUploadApp(storage);
        var png = Picture("png");
        var oversized = new byte[10 * 1024 * 1024 + 1];
        png.CopyTo(oversized, 0);
        var html = "<html><script>synthetic</script></html>"u8.ToArray();
        (string Name, string Type, byte[] Body)[][] requests =
        [
            [("page.png", "text/html", html)],
            [("renamed.png", "image/png", Picture("jpg"))],
            [("empty.png", "image/png", [])],
            [("short.png", "image/png", png[..8])],
            [("huge.png", "image/png", oversized)],
            [("page.html", "text/html", html)],
            [("bad.gif", "image/gif", html)],
            // 前一张合法、后一张非法：整个请求失败，不留下第一张。
            [("good.png", "image/png", png), ("page.png", "image/png", html)]
        ];
        Assert.Multiple(async () =>
        {
            foreach (var parts in requests)
            {
                var (status, json) = await PostStream(app, parts);
                var label = string.Join("+", parts.Select(p => p.Name));
                Assert.That(json["code"]!.GetValue<int>(), Is.EqualTo(400), label);
                Assert.That(status, Is.EqualTo(400), label);
                Assert.That(json["errorCode"]!.GetValue<int>(),
                    Is.EqualTo(label == "huge.png" ? ErrorCode.FileSizeExceeded : ErrorCode.UnsupportedFileType), label);
                Assert.That(StoredFiles(), Is.Empty, label);
                Assert.That(_s3Puts, Is.Empty, label);
            }
        });
    }

    [TestCase("upload/stream", "file", "png", "image/png")]
    [TestCase("upload/stream", "file", "jpg", "image/jpeg")]
    [TestCase("upload/stream", "file", "jpeg", "image/jpeg")]
    [TestCase("upload/stream", "file", "webp", "image/webp")]
    [TestCase("upload/stream", "file", "gif", "image/webp")] // 现有行为：GIF 转为 WebP
    [TestCase("upload/image", "file", "png", "image/png")]
    [TestCase("upload/images", "files", "jpg", "image/jpeg")]
    [TestCase("upload/avatar", "file", "webp", "image/webp")]
    public async Task FullPlanFinding06_StoredContentType_ComesFromContent_NotFromClient(
        string endpoint, string field, string format, string expected)
    {
        await using var app = await StartUploadApp("S3");
        var bytes = Picture(format);
        var (status, json) = await PostStream(app, [("photo." + format, "text/html", bytes)], endpoint, field);
        Assert.Multiple(() =>
        {
            Assert.That(status, Is.EqualTo(200), json.ToJsonString());
            Assert.That(json["code"]!.GetValue<int>(), Is.EqualTo(200), json.ToJsonString());
            Assert.That(_s3Puts, Has.Count.EqualTo(1));
        });
        Assert.That(_s3Puts[0].ContentType, Is.EqualTo(expected));
        if (format != "gif") Assert.That(_s3Puts[0].Body, Is.EqualTo(bytes));
        else Assert.That(Encoding.ASCII.GetString(_s3Puts[0].Body, 8, 4), Is.EqualTo("WEBP"));
    }

    [Test]
    public async Task FullPlanFinding06_Stream_StorageFailureMidway_RemovesFilesOfThisRequest()
    {
        await using var app = await StartUploadApp("Local", failAfter: 1);
        var (status, json) = await PostStream(app,
            [("one.png", "image/png", Picture("png")), ("two.png", "image/png", Picture("png"))]);
        Assert.Multiple(() =>
        {
            Assert.That(status, Is.GreaterThanOrEqualTo(400));
            Assert.That(json["code"]!.GetValue<int>(), Is.EqualTo(500));
            Assert.That(StoredFiles(), Is.Empty);
        });
    }

    #endregion

    #region Finding 07 (queue level)

    [Test]
    public async Task FullPlanFinding07_CrossPostParent_EnqueuesNoReviewAndNoNotification()
    {
        await Build("Local");
        var first = await SeedPost(_userA);
        var second = await SeedPost(_userA);
        var parent = new CommentModel
            { Id = Guid.NewGuid().ToString("N"), Content = "p", PostId = second.Id, UserId = _userA.Id, IsReview = true };
        await using (var context = CreateContext())
        {
            context.Commits.Add(parent);
            await context.SaveChangesAsync();
        }

        CustomException? error = null;
        try
        {
            await Scoped<ICommentService, CommentDto>(s => s.CreateAsync(new CommentCreateDto
                { Content = "cross", UserId = _userB.Id, PostId = first.Id, ParentCommentId = parent.Id }));
        }
        catch (CustomException ex) { error = ex; }

        var reviews = 0;
        using var timeout = new CancellationTokenSource(TimeSpan.FromMilliseconds(500));
        try
        {
            await foreach (var _ in _services.GetRequiredService<ReviewMessageQueue>().DequeueAllAsync(timeout.Token)) reviews++;
        }
        catch (OperationCanceledException) { /* queue drained */ }

        await using var check = CreateContext();
        Assert.Multiple(() =>
        {
            Assert.That(error?.HttpStatusCode, Is.InRange(400, 499));
            Assert.That(reviews, Is.Zero);
            Assert.That(_services.GetRequiredService<NotificationMessageQueue>().TryDequeue(out _), Is.False);
            Assert.That(check.Commits.Count(), Is.EqualTo(1));
        });
    }

    #endregion

    private async Task Build(string storage, bool reject = false)
    {
        _webRoot = Directory.CreateTempSubdirectory("marketours-upload-").FullName;
        _redis = CreateRedisConnection();
        await _redis.GetDatabase().ExecuteAsync("FLUSHDB");

        var services = new ServiceCollection();
        services.AddSingleton<ILoggerFactory, NullLoggerFactory>();
        services.AddSingleton(typeof(ILogger<>), typeof(NullLogger<>));
        services.AddSingleton<IDbContextFactory<MarketContext>>(new ContextFactory(new DbContextOptionsBuilder<MarketContext>()
            .UseNpgsql(TestAssemblySetup.DbConnectionString, o => o.UseParadeDb()).Options));
        services.AddSingleton(new HotListConfig());
        services.AddScoped<IUserRepo, UserRepo>();
        services.AddScoped<IPostRepo, PostRepo>();
        services.AddScoped<ICommentRepo, CommentRepo>();
        services.AddSingleton(_redis);
        services.AddMemoryCache(o => o.SizeLimit = 1000);
        services.AddStackExchangeRedisCache(o => o.Configuration = TestAssemblySetup.RedisConnectionString);
        services.AddSingleton<LikeMessageQueue>();
        services.AddSingleton<ReviewMessageQueue>();
        services.AddSingleton<NotificationMessageQueue>();
        services.AddScoped<ILockService, RedisLockService>();
        services.AddScoped<ILikeManager, LikeManager>();
        services.AddScoped<IPostService, PostService>();
        services.AddScoped<ICommentService, CommentService>();
        var review = new Mock<IReviewService>();
        review.Setup(r => r.Review(It.IsAny<string>())).ReturnsAsync(reject ? "synthetic rejection" : string.Empty);
        services.AddSingleton(review.Object);
        services.AddHostedService<ReviewBackgroundService>();
        AddStorage(services, storage);
        services.AddOfflineLegacyTestDependencies();
        _services = services.BuildServiceProvider();

        await using var context = CreateContext();
        await context.Database.ExecuteSqlRawAsync("TRUNCATE TABLE \"users\" CASCADE");
        _userA = new UserModel { Id = Guid.NewGuid().ToString("N"), Name = "A", Password = "x", Email = "a@synthetic.invalid" };
        _userB = new UserModel { Id = Guid.NewGuid().ToString("N"), Name = "B", Password = "x", Email = "b@synthetic.invalid" };
        context.Users.AddRange(_userA, _userB);
        await context.SaveChangesAsync();
    }

    private void AddStorage(IServiceCollection services, string storage)
    {
        var environment = new Mock<IWebHostEnvironment>();
        environment.SetupGet(e => e.WebRootPath).Returns(_webRoot);
        services.AddScoped(sp => new LocalStorageService(environment.Object,
            sp.GetRequiredService<ILogger<LocalStorageService>>()));

        _s3Puts = [];
        _s3 = new Mock<IAmazonS3>();
        _s3.Setup(c => c.PutObjectAsync(It.IsAny<PutObjectRequest>(), It.IsAny<CancellationToken>()))
            .Returns(async (PutObjectRequest request, CancellationToken token) =>
            {
                using var copy = new MemoryStream();
                await request.InputStream.CopyToAsync(copy, token);
                lock (_s3Puts) _s3Puts.Add((request.ContentType, copy.ToArray()));
                return new PutObjectResponse { HttpStatusCode = HttpStatusCode.OK };
            });
        _s3.Setup(c => c.DeleteObjectAsync(It.IsAny<DeleteObjectRequest>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new DeleteObjectResponse { HttpStatusCode = HttpStatusCode.NoContent });
        _s3.Setup(c => c.DeleteObjectsAsync(It.IsAny<DeleteObjectsRequest>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((DeleteObjectsRequest request, CancellationToken _) => new DeleteObjectsResponse
                { DeletedObjects = request.Objects.Select(o => new DeletedObject { Key = o.Key }).ToList(), DeleteErrors = [] });
        _vercel = new RecordingHandler();

        switch (storage)
        {
            case "Local":
                services.AddScoped<IStorageService>(sp => sp.GetRequiredService<LocalStorageService>());
                break;
            case "S3":
                services.AddScoped<IStorageService>(sp => new S3StorageService(_s3.Object,
                    sp.GetRequiredService<LocalStorageService>(), sp.GetRequiredService<ILogger<S3StorageService>>(),
                    new S3StorageConfig { BucketName = "synthetic-bucket", Region = "us-east-1" }));
                break;
            default:
                services.AddScoped<IStorageService>(sp => new VercelBlobStorageService(new HttpClient(_vercel),
                    sp.GetRequiredService<LocalStorageService>(), sp.GetRequiredService<ILogger<VercelBlobStorageService>>(),
                    new VercelBlobConfig { Token = "synthetic", StoreId = "synthetic", Access = "public", BaseUrl = "uploads" }));
                break;
        }
    }

    private async Task<WebApplication> StartUploadApp(string storage, int failAfter = int.MaxValue)
    {
        _webRoot = Directory.CreateTempSubdirectory("marketours-upload-").FullName;
        var builder = WebApplication.CreateBuilder(new WebApplicationOptions
            { EnvironmentName = "Testing", ContentRootPath = _webRoot });
        builder.WebHost.UseUrls("http://127.0.0.1:0");
        builder.Logging.ClearProviders();
        builder.Services.AddControllers().AddApplicationPart(typeof(FileController).Assembly);
        builder.Services.AddDistributedMemoryCache();
        builder.Services.AddScoped<UploadKeyService>();
        builder.Services.AddScoped<ImageProcessingService>();
        AddStorage(builder.Services, storage);
        if (failAfter != int.MaxValue)
        {
            var saved = 0;
            builder.Services.AddScoped(sp =>
            {
                var inner = sp.GetRequiredService<LocalStorageService>();
                var mock = new Mock<IStorageService>();
                mock.Setup(s => s.SaveStreamAsync(It.IsAny<Stream>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>()))
                    .Returns((Stream a, string b, string c, string d) => ++saved > failAfter
                        ? Task.FromException<string>(new IOException("synthetic"))
                        : inner.SaveStreamAsync(a, b, c, d));
                mock.Setup(s => s.DeleteFileAsync(It.IsAny<string>())).Returns((string u) => inner.DeleteFileAsync(u));
                mock.Setup(s => s.DeleteFilesAsync(It.IsAny<IEnumerable<string>>()))
                    .Returns((IEnumerable<string> u) => inner.DeleteFilesAsync(u));
                return mock.Object;
            });
        }

        builder.Services.AddAuthentication("Synthetic")
            .AddScheme<AuthenticationSchemeOptions, SyntheticAuth>("Synthetic", null);
        builder.Services.AddAuthorization();
        var app = builder.Build();
        app.UseAuthentication();
        app.UseAuthorization();
        app.MapControllers();
        await app.StartAsync();
        return app;
    }

    private static async Task<(int Status, JsonNode Json)> PostStream(WebApplication app,
        (string Name, string Type, byte[] Body)[] parts, string endpoint = "upload/stream", string field = "file")
    {
        using var client = new HttpClient(new HttpClientHandler { UseProxy = false })
            { BaseAddress = new Uri(app.Urls.Single()), Timeout = TimeSpan.FromSeconds(30) };
        using var form = new MultipartFormDataContent();
        foreach (var part in parts)
        {
            var content = new ByteArrayContent(part.Body);
            content.Headers.ContentType = new MediaTypeHeaderValue(part.Type);
            form.Add(content, field, part.Name);
        }

        using var response = await client.PostAsync("/File/" + endpoint, form);
        var text = await response.Content.ReadAsStringAsync();
        Assert.That(text, Is.Not.Empty, $"{endpoint}: HTTP {(int)response.StatusCode}");
        return ((int)response.StatusCode, JsonNode.Parse(text)!);
    }

    private static byte[] Picture(string format)
    {
        using var image = new Image<Rgba32>(8, 8, new Rgba32(10, 200, 30));
        using var stream = new MemoryStream();
        switch (format)
        {
            case "png": image.SaveAsPng(stream); break;
            case "gif": image.SaveAsGif(stream); break;
            case "webp": image.SaveAsWebp(stream); break;
            default: image.SaveAsJpeg(stream); break;
        }

        return stream.ToArray();
    }

    private string[] StoredFiles() => Directory.GetFiles(_webRoot, "*", SearchOption.AllDirectories);

    private async Task<string> WriteLocalFile()
    {
        using var scope = _services.CreateScope();
        using var body = new MemoryStream(Picture("png"));
        return await scope.ServiceProvider.GetRequiredService<LocalStorageService>()
            .SaveStreamAsync(body, "a.png", "image/png", "images");
    }

    private async Task<(string Key, string Url)> Upload()
    {
        var url = await WriteLocalFile();
        using var scope = _services.CreateScope();
        var keys = scope.ServiceProvider.GetRequiredService<UploadKeyService>();
        var (key, _) = await keys.GenerateKeyAsync();
        await keys.TrackFileAsync(key, url);
        return (key, url);
    }

    /// <summary>把仍在过期索引中的条目改为已到期；已确认（不在索引中）的条目不受影响。</summary>
    private async Task Expire(params string[] urls)
    {
        foreach (var url in urls) await _redis.GetDatabase().SortedSetAddAsync(SchoolKeys.For(MarketOurs.Data.Schools.XauatSchool.Id).UploadPending(), url, 1, When.Exists);
    }

    private async Task Cleanup() => await Cleanup(null);

    private async Task Cleanup(IStorageService? storage)
    {
        IServiceScopeFactory scopes = _services.GetRequiredService<IServiceScopeFactory>();
        if (storage != null)
        {
            var provider = new Mock<IServiceProvider>();
            provider.Setup(p => p.GetService(It.IsAny<Type>())).Returns((Type t) =>
                t == typeof(IStorageService) ? storage : _services.GetService(t));
            var scope = new Mock<IServiceScope>();
            scope.SetupGet(s => s.ServiceProvider).Returns(provider.Object);
            var factory = new Mock<IServiceScopeFactory>();
            factory.Setup(f => f.CreateScope()).Returns(scope.Object);
            scopes = factory.Object;
        }

        var service = new UploadKeyCleanupService(scopes, NullLogger<UploadKeyCleanupService>.Instance);
        var run = typeof(UploadKeyCleanupService).GetMethod("CleanupExpiredKeysAsync",
            BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public)!;
        await (Task)run.Invoke(service, [CancellationToken.None])!;
    }

    private async Task<List<RedisKey>> Keys(string pattern)
    {
        var result = new List<RedisKey>();
        await foreach (var key in _redis.GetServer(_redis.GetEndPoints().Single()).KeysAsync(pattern: pattern)) result.Add(key);
        return result;
    }

    private bool Exists(string url) => File.Exists(Path.Combine(_webRoot, url.TrimStart('/')));

    private async Task<PostModel> SeedPost(UserModel author, params string[] images)
    {
        var post = new PostModel
        {
            Id = Guid.NewGuid().ToString("N"), Title = "synthetic", Content = "synthetic", Images = [.. images],
            UserId = author.Id, IsReview = true
        };
        await using var context = CreateContext();
        context.Posts.Add(post);
        await context.SaveChangesAsync();
        return post;
    }

    private async Task<TResult> Scoped<TService, TResult>(Func<TService, Task<TResult>> action) where TService : notnull
    {
        using var scope = _services.CreateScope();
        return await action(scope.ServiceProvider.GetRequiredService<TService>());
    }

    /// <summary>按线上 JSON 契约构造 DTO。</summary>
    private static T Dto<T>(object value) =>
        JsonSerializer.Deserialize<T>(JsonSerializer.Serialize(value, WebJson), WebJson)!;

    private sealed class ContextFactory(DbContextOptions<MarketContext> options) : IDbContextFactory<MarketContext>
    {
        public MarketContext CreateDbContext() => new MarketContext(options).Bind(SchoolContext.LegacyXauat);
    }

    private sealed class RecordingHandler : HttpMessageHandler
    {
        public List<string> Requests { get; } = [];

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Requests.Add($"{request.Method} {request.RequestUri}");
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent("{}") });
        }
    }

    private sealed class SyntheticAuth(IOptionsMonitor<AuthenticationSchemeOptions> options, ILoggerFactory logger, UrlEncoder encoder)
        : AuthenticationHandler<AuthenticationSchemeOptions>(options, logger, encoder)
    {
        protected override Task<AuthenticateResult> HandleAuthenticateAsync() =>
            Task.FromResult(AuthenticateResult.Success(new AuthenticationTicket(new ClaimsPrincipal(
                new ClaimsIdentity([new Claim(ClaimTypes.NameIdentifier, "synthetic")], "Synthetic")), "Synthetic")));
    }
}
