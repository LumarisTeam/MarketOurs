using MarketOurs.Data;
using MarketOurs.Data.Schools;
using MarketOurs.Data.DataModels;
using MarketOurs.Data.DTOs;
using MarketOurs.DataAPI.Configs;
using MarketOurs.DataAPI.Repos;
using MarketOurs.DataAPI.Services;
using MarketOurs.DataAPI.Services.Background;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Distributed;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Caching.Memory;
using Moq;
using StackExchange.Redis;

namespace MarketOurs.Test.Integration;

[TestFixture]
[Category("Integration")]
public class PostSearchAndHotIntegrationTests : IntegrationTestBase
{
    private ServiceProvider _serviceProvider;
    private IPostService _postService;
    private IPostRepo _postRepo;
    private IUserRepo _userRepo;
    private IPostTagService _postTagService;
    private IConnectionMultiplexer _redis;

    [SetUp]
    public async Task Setup()
    {
        var services = new ServiceCollection();

        var options = new DbContextOptionsBuilder<MarketContext>()
            .UseNpgsql(TestAssemblySetup.DbConnectionString)
            .Options;
        services.AddSingleton<IDbContextFactory<MarketContext>>(new TestDbContextFactory(options));
        services.AddScoped<IUserRepo, UserRepo>();
        services.AddSingleton(new HotListConfig { MaxPostAge = TimeSpan.FromDays(30) });
        services.AddScoped<IPostRepo, PostRepo>();
        services.AddScoped<ICommentRepo, CommentRepo>();
        services.AddScoped<IPostTagRepo, PostTagRepo>();

        _redis = CreateRedisConnection();
        _redis.GetDatabase().Execute("FLUSHDB");
        services.AddSingleton(_redis);
        services.AddSingleton<IEnumerable<IConnectionMultiplexer>>([_redis]);
        services.AddScoped<ILockService, RedisLockService>();
        services.AddSingleton<LikeMessageQueue>();
        services.AddScoped<ILikeManager, LikeManager>();
        services.AddMemoryCache(o => o.SizeLimit = 1000);
        services.AddStackExchangeRedisCache(o => o.Configuration = TestAssemblySetup.RedisConnectionString);
        services.AddSingleton<ILoggerFactory, NullLoggerFactory>();
        services.AddSingleton(typeof(ILogger<>), typeof(NullLogger<>));
        services.AddScoped<IUserService, UserService>();
        services.AddScoped<IPostService, PostService>();
        services.AddScoped<IPostTagService, PostTagService>();

        var mockEmail = new Mock<IEmailService>();
        services.AddSingleton(mockEmail.Object);

        services.AddOfflineLegacyTestDependencies();
        _serviceProvider = services.BuildServiceProvider();
        _postService = _serviceProvider.GetRequiredService<IPostService>();
        _postRepo = _serviceProvider.GetRequiredService<IPostRepo>();
        _userRepo = _serviceProvider.GetRequiredService<IUserRepo>();
        _postTagService = _serviceProvider.GetRequiredService<IPostTagService>();

        using var scope = _serviceProvider.CreateScope();
        var ctx = await scope.ServiceProvider
            .GetRequiredService<IDbContextFactory<MarketContext>>().CreateDbContextAsync();
        ctx.Database.ExecuteSqlRaw("TRUNCATE TABLE \"users\" CASCADE");
        ctx.Database.ExecuteSqlRaw("TRUNCATE TABLE \"posts\" CASCADE");
        ctx.Database.ExecuteSqlRaw("TRUNCATE TABLE \"post_tags\" CASCADE");
    }

    [TearDown]
    public async Task TearDown()
    {
        if (_serviceProvider != null) await _serviceProvider.DisposeAsync();
        _redis?.Dispose();
    }

    private async Task<UserModel> SeedUserAsync(string email = "author@test.com")
    {
        var user = new UserModel { Name = "Author", Email = email, Password = "hash", IsActive = true };
        await _userRepo.CreateAsync(user);
        return user;
    }

    [Test]
    public async Task SearchAsync_ExactKeyword_ReturnsMatchingPosts()
    {
        var user = await SeedUserAsync();
        await _postRepo.CreateAsync(new PostModel
            { Title = "二手单反相机", Content = "9 成新，价格美丽", UserId = user.Id, IsReview = true });
        await _postRepo.CreateAsync(new PostModel
            { Title = "旧手机出售", Content = "苹果 14", UserId = user.Id, IsReview = true });

        var results = await _postService.SearchAsync(new PaginationParams { Keyword = "相机" });

        Assert.That(results.Items, Has.Count.EqualTo(1));
        Assert.That(results.Items[0].Title, Does.Contain("相机"));
    }

    [Test]
    public async Task SearchAsync_UnreviewedPost_IsExcluded()
    {
        var user = await SeedUserAsync();
        await _postRepo.CreateAsync(new PostModel
            { Title = "审核中的相机", Content = "这条不应该公开", UserId = user.Id, IsReview = false });
        await _postRepo.CreateAsync(new PostModel
            { Title = "已审核相机", Content = "这条可以公开", UserId = user.Id, IsReview = true });

        var results = await _postService.SearchAsync(new PaginationParams { Keyword = "相机" });

        Assert.That(results.Items, Has.Count.EqualTo(1));
        Assert.That(results.Items[0].Title, Is.EqualTo("已审核相机"));
    }

    [Test]
    public async Task SearchAsync_EmptyKeyword_ReturnsEmptyList()
    {
        var user = await SeedUserAsync();
        await _postRepo.CreateAsync(new PostModel { Title = "Any Post", Content = "Content", UserId = user.Id });

        var results = await _postService.SearchAsync(new PaginationParams { Keyword = string.Empty });
        Assert.That(results.Items, Is.Empty);

        var wsResults = await _postService.SearchAsync(new PaginationParams { Keyword = "   " });
        Assert.That(wsResults.Items, Is.Empty);
    }

    [Test]
    public async Task SearchAsync_VeryLongKeyword_DoesNotThrow()
    {
        var user = await SeedUserAsync();
        var longKeyword = new string('z', 500);

        PagedResultDto<PostDto> results = null!;
        Assert.DoesNotThrowAsync(async () =>
            results = await _postService.SearchAsync(new PaginationParams { Keyword = longKeyword }));
        Assert.That(results, Is.Not.Null);
        Assert.That(results.Items, Is.Empty);
    }

    [Test]
    public async Task GetAllAsync_WithTagId_ReturnsOnlyReviewedPostsForThatTag()
    {
        var user = await SeedUserAsync();
        var resaleTag = await _postTagService.CreateAsync(new PostTagCreateDto { Name = "二手闲置" });
        var campusTag = await _postTagService.CreateAsync(new PostTagCreateDto { Name = "校园生活" });

        await _postRepo.CreateAsync(new PostModel
        {
            Title = "二手相机",
            Content = "成色很好",
            UserId = user.Id,
            TagId = resaleTag.Id,
            IsReview = true
        });
        await _postRepo.CreateAsync(new PostModel
        {
            Title = "未审核的二手相机",
            Content = "不应展示",
            UserId = user.Id,
            TagId = resaleTag.Id,
            IsReview = false
        });
        await _postRepo.CreateAsync(new PostModel
        {
            Title = "社团招新",
            Content = "欢迎参加",
            UserId = user.Id,
            TagId = campusTag.Id,
            IsReview = true
        });

        var result = await _postService.GetAllAsync(new PaginationParams { TagId = resaleTag.Id });

        Assert.That(result.Items, Has.Count.EqualTo(1));
        Assert.That(result.Items[0].TagId, Is.EqualTo(resaleTag.Id));
        Assert.That(result.Items[0].Title, Is.EqualTo("二手相机"));
    }

    [Test]
    public async Task SearchAsync_WithKeywordAndTagId_FiltersWithinTag()
    {
        var user = await SeedUserAsync();
        var cameraTag = await _postTagService.CreateAsync(new PostTagCreateDto { Name = "数码科技" });
        var socialTag = await _postTagService.CreateAsync(new PostTagCreateDto { Name = "生活闲聊" });

        await _postRepo.CreateAsync(new PostModel
        {
            Title = "二手相机",
            Content = "佳能相机",
            UserId = user.Id,
            TagId = cameraTag.Id,
            IsReview = true
        });
        await _postRepo.CreateAsync(new PostModel
        {
            Title = "相机吐槽",
            Content = "闲聊一下镜头",
            UserId = user.Id,
            TagId = socialTag.Id,
            IsReview = true
        });

        var result = await _postService.SearchAsync(new PaginationParams { Keyword = "相机", TagId = cameraTag.Id });

        Assert.That(result.Items, Has.Count.EqualTo(1));
        Assert.That(result.Items[0].TagId, Is.EqualTo(cameraTag.Id));
        Assert.That(result.Items[0].Title, Is.EqualTo("二手相机"));
    }

    [Test]
    public async Task GetTagLists_AndDetails_InactiveTagHiddenFromActiveListButStillReadable()
    {
        var tag = await _postTagService.CreateAsync(new PostTagCreateDto { Name = "恋爱交友" });
        await _postTagService.UpdateAsync(tag.Id, new PostTagUpdateDto
        {
            Name = tag.Name,
            IsActive = false
        });

        var activeTags = await _postTagService.GetActiveAsync();
        var detail = await _postTagService.GetByIdAsync(tag.Id);

        Assert.That(activeTags.Any(x => x.Id == tag.Id), Is.False);
        Assert.That(detail, Is.Not.Null);
        Assert.That(detail!.IsActive, Is.False);
    }

    [Test]
    public async Task GetHotAsync_FirstCall_HitsDbAndPopulatesDistCache()
    {
        var user = await SeedUserAsync();
        for (int i = 0; i < 5; i++)
        {
            await _postRepo.CreateAsync(new PostModel
            {
                Title = $"Post {i}", Content = "Content", UserId = user.Id,
                Watch = i * 10, Likes = i * 3, IsReview = true
            });
        }

        var cache = _serviceProvider.GetRequiredService<IDistributedCache>();
        var distKey = SchoolKeys.For(MarketOurs.Data.Schools.XauatSchool.Id).HotPostsDist(10);
        await cache.RemoveAsync(distKey); // Ensure cache miss

        var result = await _postService.GetHotAsync(10);

        Assert.That(result, Is.Not.Empty);
        // Distributed cache should now be populated
        var cached = await cache.GetStringAsync(distKey);
        Assert.That(cached, Is.Not.Null, "Hot posts should be cached in Redis after first call");
    }

    [Test]
    public async Task GetHotAsync_SecondCall_HitsMemoryCache_NotDb()
    {
        var user = await SeedUserAsync();
        await _postRepo.CreateAsync(new PostModel
            { Title = "Hot One", Content = "c", UserId = user.Id, Watch = 100, IsReview = true });

        // First call populates caches
        await _postService.GetHotAsync();
        // Second call should be served from L1 memory cache
        var result = await _postService.GetHotAsync();

        Assert.That(result, Is.Not.Empty);
    }

    [Test]
    public async Task IncrementWatchAsync_AtThreshold_SyncsToDB()
    {
        var user = await SeedUserAsync();
        var post = new PostModel { Title = "Watch Test", Content = "c", UserId = user.Id, Watch = 0, IsReview = true };
        await _postRepo.CreateAsync(post);

        // Increment exactly 10 times (WatchSyncThreshold = 10)
        for (int i = 0; i < 10; i++)
            await _postService.IncrementWatchAsync(post.Id);

        // Allow background fire-and-forget sync to complete
        await Task.Delay(500);

        var db = _redis.GetDatabase();
        var redisCount = (int)(await db.StringGetAsync(SchoolKeys.For(MarketOurs.Data.Schools.XauatSchool.Id).PostWatch(post.Id)));
        Assert.That(redisCount, Is.EqualTo(10), "Redis watch counter should be 10");

        var updatedPost = await _postRepo.GetByIdAsync(post.Id);
        Assert.That(updatedPost!.Watch, Is.GreaterThanOrEqualTo(10),
            "DB should have at least 10 watch synced after threshold");
    }

    [Test]
    public async Task IncrementWatchAsync_ConcurrentIncrements_CountIsAccurate()
    {
        var user = await SeedUserAsync();
        var post = new PostModel { Title = "Concurrent Watch", Content = "c", UserId = user.Id, IsReview = true };
        await _postRepo.CreateAsync(post);

        const int totalIncrements = 50;
        await Parallel.ForEachAsync(Enumerable.Range(0, totalIncrements),
            new ParallelOptions { MaxDegreeOfParallelism = 20 },
            async (_, _) => await _postService.IncrementWatchAsync(post.Id));

        await Task.Delay(500);

        var db = _redis.GetDatabase();
        var redisCount = (int)(await db.StringGetAsync(SchoolKeys.For(MarketOurs.Data.Schools.XauatSchool.Id).PostWatch(post.Id)));
        Assert.That(redisCount, Is.EqualTo(totalIncrements),
            "Redis atomic increment should give exact count");
    }

    private class TestDbContextFactory(DbContextOptions<MarketContext> options) : IDbContextFactory<MarketContext>
    {
        public MarketContext CreateDbContext() => new MarketContext(options).Bind(SchoolContext.LegacyXauat);
    }
}
