using MarketOurs.DataAPI.Configs;
using MarketOurs.Data.DataModels;
using MarketOurs.DataAPI.Exceptions;
using MarketOurs.DataAPI.Repos;
using MarketOurs.DataAPI.Services;
using MarketOurs.DataAPI.Services.Background;
using Microsoft.Extensions.Logging;
using Moq;
using StackExchange.Redis;

namespace MarketOurs.Test.Integration;

[TestFixture]
[Category("Integration")]
public class LikeManagerIntegrationTests : IntegrationTestBase
{
    private IConnectionMultiplexer _redis;
    private LikeMessageQueue _queue;
    private Mock<IPostRepo> _mockPostRepo;
    private Mock<ICommentRepo> _mockCommentRepo;
    private Mock<ILockService> _mockLockService;
    private Mock<ILogger<LikeManager>> _mockLogger;
    private LikeManager _likeManager;

    [SetUp]
    public void Setup()
    {
        _redis = CreateRedisConnection();
        // Clear redis database before each test
        _redis.GetDatabase().Execute("FLUSHDB");

        _queue = new LikeMessageQueue();
        _mockPostRepo = new Mock<IPostRepo>();
        _mockCommentRepo = new Mock<ICommentRepo>();
        _mockLockService = new Mock<ILockService>();
        _mockLogger = new Mock<ILogger<LikeManager>>();

        // 默认是真实存在但尚无互动的目标（空列表）；null 表示冷读未得到权威结果。
        _mockPostRepo.Setup(r => r.GetLikeUsersAsync(It.IsAny<string>())).ReturnsAsync(() => new List<UserModel>());
        _mockPostRepo.Setup(r => r.GetDislikeUsersAsync(It.IsAny<string>())).ReturnsAsync(() => new List<UserModel>());
        _mockCommentRepo.Setup(r => r.GetLikeUsersAsync(It.IsAny<string>())).ReturnsAsync(() => new List<UserModel>());
        _mockCommentRepo.Setup(r => r.GetDislikeUsersAsync(It.IsAny<string>())).ReturnsAsync(() => new List<UserModel>());

        _mockLockService.Setup(l => l.AcquireAsync(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<TimeSpan>()))
            .ReturnsAsync(true);

        _likeManager = new LikeManager(
            new List<IConnectionMultiplexer> { _redis },
            _queue,
            _mockPostRepo.Object,
            _mockCommentRepo.Object,
            _mockLockService.Object,
            _mockLogger.Object
        );
    }

    [TearDown]
    public void TearDown()
    {
        _redis?.Dispose();
    }

    [Test]
    public async Task SetPostLikeAsync_Integration_ShouldToggleRedisAndEnqueue()
    {
        // Arrange
        var postId = "post123";
        var userId = "user456";
        var key = CacheKeys.PostLikes(postId);

        // Act 1: Initial Like
        await _likeManager.SetPostLikeAsync(postId, userId);

        // Assert 1: Redis should have the user
        var db = _redis.GetDatabase();
        var exists = await db.SetContainsAsync(key, userId);
        Assert.That(exists, Is.True);
        
        var length = await db.SetLengthAsync(key);
        Assert.That(length, Is.EqualTo(1));

        // Act 2: Toggle off (Unlike)
        await _likeManager.SetPostLikeAsync(postId, userId);

        // Assert 2: Redis should be empty
        exists = await db.SetContainsAsync(key, userId);
        Assert.That(exists, Is.False);
        
        length = await db.SetLengthAsync(key);
        Assert.That(length, Is.EqualTo(0));
    }

    [Test]
    public async Task SetPostLikeAsync_Integration_MutualExclusion_LikeThenDislike()
    {
        // Arrange
        var postId = "post123";
        var userId = "user456";
        var likeKey = CacheKeys.PostLikes(postId);
        var dislikeKey = CacheKeys.PostDislikes(postId);
        var db = _redis.GetDatabase();

        // Act 1: Like
        await _likeManager.SetPostLikeAsync(postId, userId);
        Assert.That(await db.SetContainsAsync(likeKey, userId), Is.True);

        // Act 2: Dislike (should remove like)
        await _likeManager.SetPostDislikeAsync(postId, userId);

        // Assert 2
        Assert.That(await db.SetContainsAsync(likeKey, userId), Is.False);
        Assert.That(await db.SetContainsAsync(dislikeKey, userId), Is.True);
    }

    [TestCase(false)]
    [TestCase(true)]
    public async Task LastMemberRemoved_WhileDbSyncDelayed_TogglesRemainEven(bool comment)
    {
        const string id = "gated-target";
        const string userId = "gated-user";
        var cacheKey = comment ? CacheKeys.CommentLikes(id) : CacheKeys.PostLikes(id);
        var firstPersisted = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var deleteEntered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var releaseDelete = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var actions = new List<ActionType>();
        int databaseLiked = 0;
        List<UserModel> ReadDb() => Volatile.Read(ref databaseLiked) == 1
            ? [new UserModel { Id = userId }]
            : [];
        _mockPostRepo.Setup(r => r.GetLikeUsersAsync(id)).ReturnsAsync(() => ReadDb());
        _mockPostRepo.Setup(r => r.GetDislikeUsersAsync(id)).ReturnsAsync(new List<UserModel>());
        _mockCommentRepo.Setup(r => r.GetLikeUsersAsync(id)).ReturnsAsync(() => ReadDb());
        _mockCommentRepo.Setup(r => r.GetDislikeUsersAsync(id)).ReturnsAsync(new List<UserModel>());
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(15));
        var consumer = Task.Run(async () =>
        {
            await foreach (var message in _queue.DequeueAllAsync(timeout.Token))
            {
                actions.Add(message.Action);
                if (actions.Count == 2)
                {
                    deleteEntered.TrySetResult();
                    await releaseDelete.Task.WaitAsync(timeout.Token);
                }
                Volatile.Write(ref databaseLiked, message.Action == ActionType.Like ? 1 : 0);
                if (actions.Count == 1) firstPersisted.TrySetResult();
                if (actions.Count == 4) break;
            }
        });
        Task<LikeToggleResult> Toggle() => comment
            ? _likeManager.SetCommentLikeAsync(id, userId)
            : _likeManager.SetPostLikeAsync(id, userId);
        var db = _redis.GetDatabase();
        LikeToggleResult[] results;
        long finalCount;
        try
        {
            var first = await Toggle();
            await firstPersisted.Task.WaitAsync(timeout.Token);
            var second = await Toggle();
            await deleteEntered.Task.WaitAsync(timeout.Token);
            Assert.That(await db.SetLengthAsync(cacheKey), Is.Zero, "Redis was toggled off before delayed DB deletion");
            Assert.That(Volatile.Read(ref databaseLiked), Is.EqualTo(1), "fake DB remains stale under the gate");
            var third = await Toggle();
            var fourth = await Toggle();
            results = [first, second, third, fourth];
            finalCount = await db.SetLengthAsync(cacheKey);
        }
        finally
        {
            releaseDelete.TrySetResult();
            await consumer.WaitAsync(timeout.Token);
        }
        Assert.Multiple(() =>
        {
            Assert.That(results.Select(r => r.IsLiked), Is.EqualTo(new[] { true, false, true, false }), "gated stale DB refill changed toggle parity");
            Assert.That(results.Select(r => r.LikeCount), Is.EqualTo(new[] { 1, 0, 1, 0 }));
            Assert.That(finalCount, Is.Zero, "even toggles must leave empty Redis set");
            Assert.That(actions, Is.EqualTo(new[] { ActionType.Like, ActionType.Unlike, ActionType.Like, ActionType.Unlike }));
            Assert.That(Volatile.Read(ref databaseLiked), Is.Zero);
        });
    }

    [Test]
    public async Task KnownEmptySet_WithStaleDb_ReadsDoNotRepopulate()
    {
        const string id = "known-empty";
        const string userId = "known-empty-user";
        var stale = new List<UserModel>();
        _mockPostRepo.Setup(r => r.GetLikeUsersAsync(id)).ReturnsAsync(() => stale.ToList());
        _mockPostRepo.Setup(r => r.GetDislikeUsersAsync(id)).ReturnsAsync(new List<UserModel>());
        await _likeManager.SetPostLikeAsync(id, userId);
        stale.Add(new UserModel { Id = userId });
        await _likeManager.SetPostLikeAsync(id, userId);
        var count = await _likeManager.GetPostLikesAsync(id, 1);
        var batch = await _likeManager.GetPostCountsBatchAsync([id], CacheKeys.PostLikes, new Dictionary<string, int> { [id] = 1 });
        var member = await _likeManager.IsPostLikedAsync(id, userId);
        Assert.Multiple(() =>
        {
            Assert.That(count, Is.Zero);
            Assert.That(batch[id], Is.Zero);
            Assert.That(member, Is.False);
        });
        Assert.That(await _redis.GetDatabase().SetLengthAsync(CacheKeys.PostLikes(id)), Is.Zero);
    }

    [Test]
    public async Task LateColdRefill_CannotRestoreUserRemovedByEarlierToggle()
    {
        const string id = "cold-race";
        const string priorUser = "prior-user";
        const string newUser = "new-user";
        var lateStarted = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var releaseLate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(15));
        int reads = 0;
        _mockPostRepo.Setup(r => r.GetLikeUsersAsync(id)).Returns(async () =>
        {
            if (Interlocked.Increment(ref reads) == 1)
            {
                lateStarted.TrySetResult();
                await releaseLate.Task.WaitAsync(timeout.Token);
            }
            return new List<UserModel> { new() { Id = priorUser } };
        });
        _mockPostRepo.Setup(r => r.GetDislikeUsersAsync(id)).ReturnsAsync(new List<UserModel>());
        var late = _likeManager.SetPostLikeAsync(id, newUser);
        try
        {
            await lateStarted.Task.WaitAsync(timeout.Token);
            var first = await _likeManager.SetPostLikeAsync(id, priorUser);
            Assert.That(first.IsLiked, Is.False);
        }
        finally
        {
            releaseLate.TrySetResult();
        }
        var later = await late.WaitAsync(timeout.Token);
        var db = _redis.GetDatabase();
        Assert.That(later.IsLiked, Is.True);
        Assert.That(await db.SetContainsAsync(CacheKeys.PostLikes(id), priorUser), Is.False);
        Assert.That(await db.SetContainsAsync(CacheKeys.PostLikes(id), newUser), Is.True);
        Assert.That(await db.SetLengthAsync(CacheKeys.PostLikes(id)), Is.EqualTo(1));
    }

    [Test]
    public async Task LockRejection_Reports429WithoutMutation()
    {
        const string id = "held-target";
        const string userId = "held-user";
        _mockLockService.Setup(l => l.AcquireAsync(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<TimeSpan>()))
            .ReturnsAsync(false);
        var ex = Assert.ThrowsAsync<ResourceAccessException>(() => _likeManager.SetPostLikeAsync(id, userId));
        Assert.That(ex!.ErrorCode, Is.EqualTo(ErrorCode.LikeTooFrequent));
        Assert.That(ex.HttpStatusCode, Is.EqualTo(429));
        Assert.That(await _redis.GetDatabase().SetLengthAsync(CacheKeys.PostLikes(id)), Is.Zero);
        _mockPostRepo.Verify(r => r.GetLikeUsersAsync(It.IsAny<string>()), Times.Never);
    }

    [Test]
    public async Task EmptyMarker_TtlAndColdRecovery_DoNotMaskEvictedNonemptySet()
    {
        const string id = "ttl-target";
        const string user = "ttl-user";
        var db = _redis.GetDatabase();
        var key = CacheKeys.PostLikes(id);
        var marker = key + ":known-empty";
        var databaseUsers = new List<UserModel>();
        _mockPostRepo.Setup(r => r.GetLikeUsersAsync(id)).ReturnsAsync(() => databaseUsers.ToList());
        _mockPostRepo.Setup(r => r.GetDislikeUsersAsync(id)).ReturnsAsync(new List<UserModel>());

        await _likeManager.SetPostLikeAsync(id, user);
        Assert.That(await db.SetLengthAsync(key), Is.EqualTo(1));
        Assert.That(await db.KeyExistsAsync(marker), Is.False);
        Assert.That(await db.KeyTimeToLiveAsync(key), Is.GreaterThan(TimeSpan.Zero).And.LessThanOrEqualTo(TimeSpan.FromDays(7)));

        await _likeManager.SetPostLikeAsync(id, user);
        Assert.That(await db.KeyExistsAsync(key), Is.False);
        Assert.That(await db.KeyTimeToLiveAsync(marker), Is.GreaterThan(TimeSpan.Zero).And.LessThanOrEqualTo(TimeSpan.FromDays(7)));
        Assert.That(await _likeManager.GetPostLikesAsync(id, 1), Is.Zero);

        // Simulate actual cache eviction/expiration after the database has become authoritative.
        await db.KeyDeleteAsync(marker);
        databaseUsers.Add(new UserModel { Id = user });
        Assert.That(await _likeManager.IsPostLikedAsync(id, user), Is.True);
        Assert.That(await db.SetLengthAsync(key), Is.EqualTo(1));
        Assert.That(await db.KeyExistsAsync(marker), Is.False);

        await db.KeyDeleteAsync(key);
        Assert.That(await _likeManager.GetPostLikesAsync(id, 1), Is.EqualTo(1));
        Assert.That(await _likeManager.IsPostLikedAsync(id, user), Is.True);
        Assert.That(await db.SetLengthAsync(key), Is.EqualTo(1));
    }

    [TestCase(false)]
    [TestCase(true)]
    public async Task OppositeLastMemberRemoved_StaleDbDoesNotReturnMutuallyExclusiveReaction(bool comment)
    {
        const string id = "opposite-target";
        const string user = "opposite-user";
        var db = _redis.GetDatabase();
        var primary = comment ? CacheKeys.CommentLikes(id) : CacheKeys.PostLikes(id);
        var opposite = comment ? CacheKeys.CommentDislikes(id) : CacheKeys.PostDislikes(id);
        var stale = new List<UserModel>();
        _mockPostRepo.Setup(r => r.GetLikeUsersAsync(id)).ReturnsAsync(() => stale.ToList());
        _mockPostRepo.Setup(r => r.GetDislikeUsersAsync(id)).ReturnsAsync(new List<UserModel>());
        _mockCommentRepo.Setup(r => r.GetLikeUsersAsync(id)).ReturnsAsync(() => stale.ToList());
        _mockCommentRepo.Setup(r => r.GetDislikeUsersAsync(id)).ReturnsAsync(new List<UserModel>());
        if (comment)
        {
            await _likeManager.SetCommentLikeAsync(id, user);
            stale.Add(new UserModel { Id = user });
            await _likeManager.SetCommentDislikeAsync(id, user);
            Assert.That(await _likeManager.IsCommentLikedAsync(id, user), Is.False);
        }
        else
        {
            await _likeManager.SetPostLikeAsync(id, user);
            stale.Add(new UserModel { Id = user });
            await _likeManager.SetPostDislikeAsync(id, user);
            Assert.That(await _likeManager.IsPostLikedAsync(id, user), Is.False);
        }
        Assert.That(await db.SetLengthAsync(primary), Is.Zero);
        Assert.That(await db.SetLengthAsync(opposite), Is.EqualTo(1));
        Assert.That(await db.KeyExistsAsync(primary + ":known-empty"), Is.True);
        Assert.That(await db.KeyExistsAsync(opposite + ":known-empty"), Is.False);
    }

    [Test]
    public async Task ActualRedisLockAdmission_RejectionDoesNotWriteAndReleaseAllowsSuccess()
    {
        const string id = "actual-held-target";
        const string user = "actual-held-user";
        var realLock = new RedisLockService([_redis]);
        var messages = new Mock<LikeMessageQueue>();
        var manager = new LikeManager([_redis], messages.Object, _mockPostRepo.Object,
            _mockCommentRepo.Object, realLock, _mockLogger.Object);
        var lockKey = $"lock:like:{id}:{user}";
        const string owner = "test-owner";
        Assert.That(await realLock.AcquireAsync(lockKey, owner, TimeSpan.FromSeconds(10)), Is.True);
        try
        {
            var ex = Assert.ThrowsAsync<ResourceAccessException>(() => manager.SetPostLikeAsync(id, user));
            Assert.That(ex!.ErrorCode, Is.EqualTo(ErrorCode.LikeTooFrequent));
            Assert.That(ex.HttpStatusCode, Is.EqualTo(429));
            Assert.That(await _redis.GetDatabase().SetLengthAsync(CacheKeys.PostLikes(id)), Is.Zero);
            messages.Verify(q => q.EnqueueAsync(It.IsAny<LikeMessage>()), Times.Never);
        }
        finally
        {
            Assert.That(await realLock.ReleaseAsync(lockKey, owner), Is.True);
        }
        var accepted = await manager.SetPostLikeAsync(id, user);
        Assert.That(accepted.IsLiked, Is.True);
        Assert.That(await _redis.GetDatabase().SetLengthAsync(CacheKeys.PostLikes(id)), Is.EqualTo(1));
        messages.Verify(q => q.EnqueueAsync(It.Is<LikeMessage>(msg => msg.Action == ActionType.Like)), Times.Once);
        var unrelated = new ResourceAccessException(ErrorCode.FileNotFound, "not found");
        Assert.That(unrelated.HttpStatusCode, Is.EqualTo(404));
    }
}
