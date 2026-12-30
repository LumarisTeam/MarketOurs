using System.Collections.Concurrent;
using System.Data.Common;
using MarketOurs.Data;
using MarketOurs.Data.Schools;
using MarketOurs.Data.DataModels;
using MarketOurs.DataAPI.Configs;
using MarketOurs.DataAPI.Exceptions;
using MarketOurs.DataAPI.Repos;
using MarketOurs.DataAPI.Services;
using MarketOurs.DataAPI.Services.Background;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using StackExchange.Redis;

namespace MarketOurs.Test.Integration;

/// <summary>
/// 真实 PostgreSQL + Redis + 仓储 + 同步后台服务；只在 EF 命令层对指定的那一次冷读注入故障。
/// </summary>
[TestFixture]
[Category("Integration")]
public class ReviewFindingLikeColdReadTests : IntegrationTestBase
{
    public enum Fault { Error, Cancelled, NoRow }

    private readonly ColdReadFault _fault = new();
    private ServiceProvider _services = null!;
    private IConnectionMultiplexer _redis = null!;
    private RecordingQueue _queue = null!;
    private LikeSyncBackgroundService _sync = null!;
    private ILikeManager _likes = null!;
    private IPostRepo _posts = null!;
    private IUserRepo _users = null!;

    [SetUp]
    public async Task Setup()
    {
        _fault.Disarm();
        _redis = CreateRedisConnection();
        await _redis.GetDatabase().ExecuteAsync("FLUSHDB");
        _queue = new RecordingQueue();
        var options = new DbContextOptionsBuilder<MarketContext>()
            .UseNpgsql(TestAssemblySetup.DbConnectionString)
            .AddInterceptors(_fault)
            .Options;
        var services = new ServiceCollection();
        services.AddSingleton<IDbContextFactory<MarketContext>>(new ContextFactory(options));
        services.AddSingleton(new HotListConfig { MaxPostAge = TimeSpan.FromDays(30) });
        services.AddScoped<IUserRepo, UserRepo>();
        services.AddScoped<IPostRepo, PostRepo>();
        services.AddScoped<ICommentRepo, CommentRepo>();
        services.AddSingleton(_redis);
        services.AddScoped<ILockService, RedisLockService>();
        services.AddSingleton<LikeMessageQueue>(_queue);
        services.AddScoped<ILikeManager, LikeManager>();
        services.AddScoped<ISchoolContextAccessor>(_ =>
        {
            var school = new SchoolContextAccessor();
            school.Bind(SchoolContext.LegacyXauat);
            return school;
        });
        services.AddSingleton<LikeSyncBackgroundService>();
        services.AddSingleton<ILoggerFactory, NullLoggerFactory>();
        services.AddSingleton(typeof(ILogger<>), typeof(NullLogger<>));
        _services = services.BuildServiceProvider();
        _likes = _services.GetRequiredService<ILikeManager>();
        _posts = _services.GetRequiredService<IPostRepo>();
        _users = _services.GetRequiredService<IUserRepo>();
        await using (var context = new MarketContext(options).Bind(SchoolContext.LegacyXauat))
        {
            await context.Database.ExecuteSqlRawAsync("TRUNCATE TABLE \"users\" CASCADE");
            await context.Database.ExecuteSqlRawAsync("TRUNCATE TABLE \"posts\" CASCADE");
        }
        _sync = _services.GetRequiredService<LikeSyncBackgroundService>();
        await _sync.StartAsync(CancellationToken.None);
    }

    [TearDown]
    public async Task TearDown()
    {
        _fault.Disarm();
        if (_sync != null)
        {
            await _sync.StopAsync(CancellationToken.None);
            _sync.Dispose();
        }
        if (_services != null) await _services.DisposeAsync();
        _redis?.Dispose();
    }

    // coldRead 1 = 点赞集合，2 = 点踩集合。
    [TestCase(Fault.Error, 1)]
    [TestCase(Fault.Cancelled, 1)]
    [TestCase(Fault.NoRow, 1)]
    [TestCase(Fault.Error, 2)]
    [TestCase(Fault.NoRow, 2)]
    public async Task ReviewFindingLikeColdRead_FailureHasNoSideEffect_AndRecoveryKeepsExistingLikes(Fault fault, int coldRead)
    {
        var a = await CreateUser("a");
        var b = await CreateUser("b");
        var c = await CreateUser("c");
        var post = new PostModel { Title = "synthetic", Content = "synthetic", UserId = a.Id };
        await _posts.CreateAsync(post);
        await _posts.SetLikesAsync(a, post.Id);
        await _posts.SetLikesAsync(b, post.Id);
        var existing = new[] { a.Id, b.Id };
        Assert.That(await DatabaseLikes(post.Id), Is.EquivalentTo(existing));

        var db = _redis.GetDatabase();
        var likeKey = SchoolKeys.For(MarketOurs.Data.Schools.XauatSchool.Id).PostLikes(post.Id);
        var dislikeKey = SchoolKeys.For(MarketOurs.Data.Schools.XauatSchool.Id).PostDislikes(post.Id);

        _fault.Arm(fault, coldRead);
        Exception? failure = null;
        try
        {
            await _likes.SetPostLikeAsync(post.Id, c.Id);
        }
        catch (Exception ex)
        {
            failure = ex;
        }
        Assert.That(_fault.Fired, Is.True, "the targeted cold read must really have been faulted");
        _fault.Disarm();

        var cached = (await db.SetMembersAsync(likeKey)).Select(v => v.ToString()).ToArray();
        var likeMarker = await db.KeyExistsAsync(likeKey + ":known-empty");
        var dislikeKeyExists = await db.KeyExistsAsync(dislikeKey);
        var dislikeMarker = await db.KeyExistsAsync(dislikeKey + ":known-empty");
        var persisted = await DatabaseLikes(post.Id);
        Assert.Multiple(() =>
        {
            Assert.That(failure, Is.InstanceOf<CustomException>(), "an unknown state must not be reported as a successful toggle");
            Assert.That((failure as CustomException)?.HttpStatusCode, Is.EqualTo(503));
            Assert.That(_queue.Messages, Is.Empty, "nothing may be queued for persistence");
            // 第一次冷读成功时允许发布权威的 A/B；绝不允许残缺集合。
            if (coldRead == 1) Assert.That(cached, Is.Empty);
            else Assert.That(cached, Is.EquivalentTo(existing));
            Assert.That(likeMarker, Is.False);
            Assert.That(dislikeMarker, Is.False, "a failed or missing read is not a known-empty set");
            Assert.That(dislikeKeyExists, Is.False);
            Assert.That(persisted, Is.EquivalentTo(existing));
        });

        // 故障恢复：同一用户立即重试（锁已释放），A/B 必须保留。
        var liked = await _likes.SetPostLikeAsync(post.Id, c.Id);
        Assert.Multiple(() =>
        {
            Assert.That(liked.IsLiked, Is.True);
            Assert.That(liked.LikeCount, Is.EqualTo(3));
        });
        Assert.That(await _likes.IsPostLikedAsync(post.Id, a.Id), Is.True);
        Assert.That(await _likes.IsPostLikedAsync(post.Id, b.Id), Is.True);
        Assert.That(await db.KeyTimeToLiveAsync(likeKey),
            Is.GreaterThan(TimeSpan.Zero).And.LessThanOrEqualTo(TimeSpan.FromDays(7)));
        await WaitForDatabaseLikes(post.Id, [a.Id, b.Id, c.Id]);

        var unliked = await _likes.SetPostLikeAsync(post.Id, c.Id);
        Assert.Multiple(() =>
        {
            Assert.That(unliked.IsLiked, Is.False);
            Assert.That(unliked.LikeCount, Is.EqualTo(2));
        });
        Assert.That(await db.KeyExistsAsync(likeKey + ":known-empty"), Is.False);
        await WaitForDatabaseLikes(post.Id, existing);
        Assert.That(_queue.Messages.Select(m => m.Action), Is.EqualTo(new[] { ActionType.Like, ActionType.Unlike }));
    }

    private async Task<UserModel> CreateUser(string name)
    {
        var user = new UserModel { Name = name, Email = name + "@synthetic.invalid", Password = "synthetic", IsActive = true };
        await _users.CreateAsync(user);
        return user;
    }

    private async Task<string[]> DatabaseLikes(string postId) =>
        (await _posts.GetLikeUsersAsync(postId))!.Select(u => u.Id).ToArray();

    private async Task WaitForDatabaseLikes(string postId, string[] expected)
    {
        var deadline = DateTime.UtcNow.AddSeconds(15);
        string[] actual;
        do
        {
            actual = await DatabaseLikes(postId);
            if (actual.ToHashSet().SetEquals(expected)) return;
            await Task.Delay(50);
        } while (DateTime.UtcNow < deadline);
        Assert.That(actual, Is.EquivalentTo(expected));
    }

    private sealed class RecordingQueue : LikeMessageQueue
    {
        public ConcurrentQueue<LikeMessage> Messages { get; } = new();

        public override ValueTask EnqueueAsync(LikeMessage message)
        {
            Messages.Enqueue(message);
            return base.EnqueueAsync(message);
        }
    }

    private sealed class ColdReadFault : DbCommandInterceptor
    {
        private readonly Lock _gate = new();
        private Fault? _kind;
        private int _remaining;

        public bool Fired { get; private set; }

        public void Arm(Fault kind, int read)
        {
            lock (_gate)
            {
                _kind = kind;
                _remaining = read;
                Fired = false;
            }
        }

        public void Disarm()
        {
            lock (_gate) _kind = null;
        }

        public override ValueTask<InterceptionResult<DbDataReader>> ReaderExecutingAsync(DbCommand command,
            CommandEventData eventData, InterceptionResult<DbDataReader> result, CancellationToken cancellationToken = default)
        {
            Fault kind;
            lock (_gate)
            {
                if (_kind is null || Fired || --_remaining > 0) return ValueTask.FromResult(result);
                kind = _kind.Value;
                Fired = true;
            }
            switch (kind)
            {
                case Fault.Error:
                    throw new Npgsql.NpgsqlException("synthetic cold read failure");
                case Fault.Cancelled:
                    throw new OperationCanceledException("synthetic cold read cancellation");
                default:
                    // PostgreSQL 真实执行查询，但找不到目标行，仓储因此返回 null。
                    // 语句必须恰有学校条件与目标行两个参数；只替换目标行。
                    var target = command.Parameters.Cast<DbParameter>()
                        .Where(p => !Equals(p.Value, XauatSchool.Id)).ToList();
                    Assert.That(command.Parameters.Count, Is.EqualTo(2));
                    Assert.That(target, Has.Count.EqualTo(1));
                    target[0].Value = "synthetic-missing-row";
                    return ValueTask.FromResult(result);
            }
        }
    }

    private sealed class ContextFactory(DbContextOptions<MarketContext> options) : IDbContextFactory<MarketContext>
    {
        public MarketContext CreateDbContext() => new MarketContext(options).Bind(SchoolContext.LegacyXauat);
    }
}
