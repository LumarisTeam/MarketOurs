using System.Reflection;
using System.Text.RegularExpressions;
using MarketOurs.Data;
using MarketOurs.Data.DataModels;
using MarketOurs.Data.Schools;
using MarketOurs.DataAPI.Repos;
using MarketOurs.DataAPI.Services;
using MarketOurs.DataAPI.Services.Background;
using MarketOurs.Test.MultiSchool;
using MarketOurs.WebAPI.Controllers;
using MarketOurs.WebAPI.Extensions;
using Microsoft.AspNetCore.Authentication;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.Extensions.Caching.Distributed;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;

namespace MarketOurs.Test.Integration.MultiSchoolM1;

/// <summary>V07：上下文池复用、并发、异常退出、后台作用域与写入守卫。</summary>
[TestFixture(Provider.Sqlite)]
[TestFixture(Provider.Postgres)]
[Category("Integration")]
public class MultiSchoolM1V07ContextIsolationTests(Provider provider) : IntegrationTestBase
{
    private static readonly SchoolContext A = DualSchoolDatabase.A;
    private static readonly SchoolContext B = DualSchoolDatabase.B;
    private SchoolDatabase _database = null!;

    protected override bool RequireIntegrationGate => true;

    [SetUp]
    public async Task CreateDatabase()
    {
        _database = await SchoolDatabase.CreateCurrentAsync(provider);
        await DualSchoolDatabase.SeedAsync(_database);
    }

    [TearDown]
    public async Task DropDatabase()
    {
        if (_database != null) await _database.DisposeAsync();
    }

    [Test]
    public async Task V07_PoolSizeOne_ReusesTheSameContext_WithoutCarryingTheSchool()
    {
        var sql = new SqlRecorder();
        var builder = new DbContextOptionsBuilder<MarketContext>();
        _database.Configure(builder);
        builder.AddInterceptors(sql);
        var pool = new MarketContextPool(builder.Options, 1);
        MarketContext instance;
        await using (var a = pool.Lease(A))
        {
            instance = a;
            Assert.That(await a.Posts.Select(p => p.Id).ToListAsync(), Has.Count.EqualTo(3).And.All.StartsWith("fx-a"));
            a.Posts.Add(new PostModel { Id = "abandoned", Title = "t", Content = "c", UserId = DualSchoolFixtureFactory.A1LegacyId });
        }

        Assert.That(instance.SchoolContext, Is.Null);
        await using (var b = pool.Lease(B))
        {
            Assert.That(b, Is.SameAs(instance));
            Assert.That(b.ChangeTracker.Entries(), Is.Empty);
            Assert.That(await b.Posts.Select(p => p.Id).ToListAsync(), Has.Count.EqualTo(4).And.All.StartsWith("fx-b"));
        }

        Assert.Throws<SchoolContextMissingException>(() => pool.Lease(null));
        Assert.Throws<SchoolContextMissingException>(() => pool.Lease(SchoolContext.PlatformRead));
        await using (var unbound = pool.LeaseUnbound())
        {
            Assert.That(unbound, Is.SameAs(instance));
            Assert.CatchAsync<InvalidOperationException>(() => unbound.Posts.CountAsync());
            Assert.CatchAsync<InvalidOperationException>(() => unbound.Posts.ExecuteDeleteAsync());
            unbound.Users.Add(new UserModel { Id = "unbound", Name = "s", Password = "x" });
            Assert.ThrowsAsync<SchoolContextMissingException>(() => unbound.SaveChangesAsync());
        }

        // 异常退出后同一实例仍能安全复用。
        Assert.ThrowsAsync<ApplicationException>(async () =>
        {
            await using var b = pool.Lease(B);
            await b.Posts.LoadAsync();
            throw new ApplicationException("synthetic");
        });
        sql.Commands.Clear();
        await using (var a = pool.Lease(A))
        {
            Assert.That(a, Is.SameAs(instance));
            Assert.That(await a.Posts.CountAsync(), Is.EqualTo(3));
            Assert.That(await a.Posts.Where(p => p.Id == "fx-b-post-1").ExecuteUpdateAsync(s => s.SetProperty(p => p.Watch, 99)), Is.Zero);
            Assert.That(await a.Posts.Where(p => p.Id == "fx-b-post-1").ExecuteDeleteAsync(), Is.Zero);
        }

        Assert.That(sql.Commands, Has.Count.EqualTo(3).And.All.Contains("SchoolId").And.All.Contains(XauatSchool.Id));
        TestContext.Out.WriteLine(string.Join("\n\n", sql.Commands));
        Assert.That(await _database.CountAsync("SELECT COUNT(*) FROM \"posts\" WHERE \"Id\" = 'abandoned'"), Is.Zero);
    }

    [Test]
    public async Task V07_ConcurrentScopes_OnlyReadAndWriteTheirOwnSchool()
    {
        await using var services = BuildServices(poolSize: 4);
        await Parallel.ForEachAsync(Enumerable.Range(0, 120), new ParallelOptions { MaxDegreeOfParallelism = provider == Provider.Sqlite ? 4 : 16 },
            async (i, ct) =>
            {
                await using var scope = services.CreateAsyncScope();
                if (i % 6 == 0)
                {
                    Assert.ThrowsAsync<SchoolContextMissingException>(() =>
                        scope.ServiceProvider.GetRequiredService<IPostRepo>().CountAsync());
                    return;
                }

                var school = i % 2 == 0 ? A : B;
                scope.ServiceProvider.GetRequiredService<ISchoolContextAccessor>().Bind(school);
                var posts = scope.ServiceProvider.GetRequiredService<IPostRepo>();
                await posts.CreateAsync(new PostModel
                {
                    Title = "concurrent", Content = school.Slug!, IsReview = true,
                    UserId = school == A ? DualSchoolFixtureFactory.A1LegacyId : DualSchoolFixtureFactory.B1MemberId
                });
                var visible = await posts.GetAllAsync(1, 500);
                Assert.That(visible.Select(p => p.SchoolId).Distinct(), Is.EqualTo(new[] { school.SchoolId }));
                Assert.That(visible.Where(p => p.Title == "concurrent").Select(p => p.Content).Distinct(), Is.EqualTo(new[] { school.Slug }));
                if (i % 5 == 0) return;
                await using var context = await scope.ServiceProvider.GetRequiredService<IDbContextFactory<MarketContext>>().CreateDbContextAsync(ct);
                await context.Posts.Where(p => p.Title == "concurrent").Select(p => p.Id).FirstAsync(ct);
            });
        Assert.That(await _database.QueryAsync("SELECT DISTINCT \"SchoolId\", \"Content\" FROM \"posts\" WHERE \"Title\" = 'concurrent' ORDER BY \"Content\""),
            Is.EqualTo(new[] { $"{B.SchoolId} | pilot-b", $"{A.SchoolId} | xauat" }));
        Assert.That(await _database.CountAsync("SELECT COUNT(*) FROM \"posts\" WHERE \"Title\" = 'concurrent'"), Is.EqualTo(100));
    }

    [Test]
    public async Task V07_WriteGuard_RejectsForeignOwnership_AndPlatformDataFromSchoolContexts()
    {
        await using (var context = _database.Bound(A))
        {
            context.Posts.Add(new PostModel { Id = "forged", SchoolId = B.SchoolId!, Title = "t", Content = "c", UserId = DualSchoolFixtureFactory.B1MemberId });
            Assert.ThrowsAsync<SchoolIsolationException>(() => context.SaveChangesAsync());
        }

        // 从 B 读出的实体不能在 A 中更新或删除。
        PostModel foreign;
        await using (var b = _database.Bound(B)) foreign = await b.Posts.AsNoTracking().SingleAsync(p => p.Id == "fx-b-post-1");
        foreach (var state in new[] { EntityState.Modified, EntityState.Deleted })
        {
            await using var context = _database.Bound(A);
            context.Entry(foreign).State = state;
            Assert.ThrowsAsync<SchoolIsolationException>(() => context.SaveChangesAsync());
        }

        // 伪称属于 A 的 B 校主键：语句的 WHERE 同时匹配 SchoolId，影响 0 行。
        await using (var context = _database.Bound(A))
        {
            foreign.SchoolId = A.SchoolId!;
            foreign.UserId = DualSchoolFixtureFactory.A1LegacyId;
            foreign.TagId = null;
            foreign.Title = "hijacked";
            context.Entry(foreign).State = EntityState.Modified;
            Assert.ThrowsAsync<DbUpdateConcurrencyException>(() => context.SaveChangesAsync());
        }

        await using (var context = _database.Bound(A))
        {
            var post = await context.Posts.SingleAsync(p => p.Id == "fx-a-post-1");
            post.SchoolId = B.SchoolId!;
            Assert.CatchAsync<InvalidOperationException>(() => context.SaveChangesAsync());
        }

        await RejectPlatformWriteAsync(c => c.Users.Add(new UserModel { Id = "x", Name = "x", Password = "x" }));
        await RejectPlatformWriteAsync(c => c.Schools.Add(new SchoolModel { Id = "x", Slug = "x", Name = "x" }));
        await RejectPlatformWriteAsync(c => c.PlatformRoles.Add(new PlatformRoleModel { AccountId = DualSchoolFixtureFactory.A1LegacyId, GrantedBy = "x", Reason = "x" }));
        await RejectPlatformWriteAsync(c => c.AuditEvents.Add(new AuditEventModel { OperationId = "x", SchoolId = B.SchoolId, Action = "x", TargetType = "x", TargetId = "x" }));

        await using (var read = new MarketContext(_database.Options).Bind(SchoolContext.PlatformRead))
        {
            Assert.That(await read.Schools.CountAsync(), Is.EqualTo(2));
            Assert.CatchAsync<InvalidOperationException>(() => read.Posts.AnyAsync());
            read.Schools.Add(new SchoolModel { Id = "x", Slug = "x", Name = "x" });
            Assert.ThrowsAsync<SchoolIsolationException>(() => read.SaveChangesAsync());
        }

        await using (var platform = _database.Platform())
        {
            platform.Posts.Add(new PostModel { Id = "x", SchoolId = B.SchoolId!, Title = "t", Content = "c", UserId = DualSchoolFixtureFactory.B1MemberId });
            Assert.ThrowsAsync<SchoolContextMissingException>(() => platform.SaveChangesAsync());
        }

        var accessor = new SchoolContextAccessor();
        accessor.Bind(A);
        Assert.Throws<SchoolIsolationException>(() => accessor.Bind(B));
        Assert.That(await _database.QueryAsync("SELECT \"Title\", \"SchoolId\" FROM \"posts\" WHERE \"Id\" = 'fx-b-post-1'"),
            Is.EqualTo(new[] { $"高等数学二手教材 B1 | {B.SchoolId}" }));

        async Task RejectPlatformWriteAsync(Action<MarketContext> change)
        {
            await using var context = _database.Bound(A);
            change(context);
            Assert.ThrowsAsync<SchoolIsolationException>(() => context.SaveChangesAsync());
        }
    }

    [Test]
    public async Task V07_Repositories_TreatForeignObjectsAsMissing()
    {
        await using var services = BuildServices(poolSize: 1);
        await InSchoolAsync(services, A, async p =>
        {
            var posts = p.GetRequiredService<IPostRepo>();
            var comments = p.GetRequiredService<ICommentRepo>();
            var users = p.GetRequiredService<IUserRepo>();
            var reviews = p.GetRequiredService<ITeacherCommentRepo>();
            var foreign = new UserModel { Id = DualSchoolFixtureFactory.B1AccountId };
            Assert.That(await posts.GetByIdAsync("fx-b-post-1"), Is.Null);
            Assert.That(await posts.CountAsync(), Is.EqualTo(2));
            Assert.That(await posts.SearchCountAsync("高等数学"), Is.EqualTo(2));
            Assert.That((await posts.SearchAsync("高等数学", 1, 10)).Select(x => x.SchoolId).Distinct(), Is.EqualTo(new[] { A.SchoolId }));
            Assert.That(await users.GetByIdAsync(DualSchoolFixtureFactory.B1MemberId), Is.Null);
            Assert.That(await users.GetByAccountAsync($"{DualSchoolFixtureFactory.B1AccountId}@synthetic.invalid"), Is.Null);
            Assert.That((await reviews.GetCourseSummaryAsync("高等数学")).AverageStar, Is.EqualTo(4));
            await posts.SetReviewStatusAsync("fx-b-post-pending", true);
            await posts.SetLikesAsync(foreign, "fx-b-post-1");
            await posts.SetLikesAsync(foreign, "fx-a-post-1");
            await posts.AddWatchCountAsync("fx-b-post-1", 10);
            await posts.DeleteAsync("fx-b-post-1");
            await comments.DeleteAsync("fx-b-c-root");
            await comments.SetReviewStatusAsync("fx-b-c-root", false);
            await p.GetRequiredService<INotificationRepo>().MarkAllAsReadAsync(DualSchoolFixtureFactory.B1MemberId);
            await p.GetRequiredService<INotificationRepo>().DeleteAsync("fx-b-notif-1");
            Assert.ThrowsAsync<SchoolIsolationException>(() => users.UpdateAsync(new UserModel { Id = DualSchoolFixtureFactory.B1AccountId, Name = "x", Password = "x" }));
        });
        Assert.That(await _database.QueryAsync("SELECT COUNT(*), SUM(\"Likes\"), SUM(\"Watch\") FROM \"posts\" WHERE \"Id\" LIKE 'fx-b%' AND NOT \"IsReview\" OR \"Id\" = 'fx-b-post-1'"),
            Is.EqualTo(new[] { "2 | 0 | 0" }));
        Assert.That(await _database.CountAsync("SELECT COUNT(*) FROM \"PostModelUserModel\""), Is.Zero);
        Assert.That(await _database.CountAsync("SELECT COUNT(*) FROM \"comments\" WHERE \"Id\" LIKE 'fx-b%' AND \"IsReview\""), Is.EqualTo(2));
        Assert.That(await _database.CountAsync("SELECT COUNT(*) FROM \"notifications\" WHERE \"Id\" = 'fx-b-notif-1' AND NOT \"IsRead\""), Is.EqualTo(1));

        // B 校账号 ID 与成员 ID 不同，互动记录必须落在成员上。
        await InSchoolAsync(services, B, async p =>
        {
            var posts = p.GetRequiredService<IPostRepo>();
            await posts.SetLikesAsync(new UserModel { Id = DualSchoolFixtureFactory.B1AccountId }, "fx-b-post-2");
            Assert.That((await posts.GetLikeUsersAsync("fx-b-post-2"))!.Select(u => u.Id), Is.EqualTo(new[] { DualSchoolFixtureFactory.B1MemberId }));
            Assert.That(await posts.SearchCountAsync("高等数学"), Is.EqualTo(3));
            Assert.That((await p.GetRequiredService<ITeacherCommentRepo>().GetCourseSummaryAsync("高等数学")).AverageStar, Is.EqualTo(2));
            Assert.That((await p.GetRequiredService<IUserRepo>().GetByIdAsync(DualSchoolFixtureFactory.B1MemberId))!.Id, Is.EqualTo(DualSchoolFixtureFactory.B1AccountId));
        });
    }

    [Test]
    public async Task V07_BackgroundConsumer_BindsEachMessageToItsSchool_AndQuarantinesTheRest()
    {
        await using var services = BuildServices(poolSize: 1);
        var reviewed = new List<string>();
        var review = new Mock<IReviewService>();
        review.Setup(r => r.Review(It.IsAny<string>())).ReturnsAsync((string text) => { reviewed.Add(text); return ""; });
        var scopes = new Mock<IServiceScopeFactory>();
        scopes.Setup(f => f.CreateScope()).Returns(() => new ReviewScope(services.CreateScope(), review.Object));
        var queue = new ReviewMessageQueue();
        var notifications = new NotificationMessageQueue();
        using var cache = new MemoryCache(new MemoryCacheOptions { SizeLimit = 10 });
        using var consumer = new ReviewBackgroundService(queue, scopes.Object, notifications, cache,
            new Mock<IDistributedCache>().Object, NullLogger<ReviewBackgroundService>.Instance);
        await queue.EnqueueAsync(new ReviewMessage("fx-b-post-pending", ReviewType.Post)); // 缺校
        await queue.EnqueueAsync(new ReviewMessage("fx-b-post-pending", ReviewType.Post, A.SchoolId!)); // 错校
        await queue.EnqueueAsync(new ReviewMessage("fx-b-post-pending", ReviewType.Post, "missing"));
        await queue.EnqueueAsync(new ReviewMessage("fx-a-post-pending", ReviewType.Post, A.SchoolId!));
        await consumer.StartAsync(CancellationToken.None);
        await Until(() => notifications.Count == 1);
        Assert.That(reviewed, Has.Count.EqualTo(1).And.All.Contains("A待审"));
        Assert.That(await _database.CountAsync("SELECT COUNT(*) FROM \"posts\" WHERE \"Id\" = 'fx-b-post-pending' AND NOT \"IsReview\""), Is.EqualTo(1));
        await queue.EnqueueAsync(new ReviewMessage("fx-b-post-pending", ReviewType.Post, B.SchoolId!));
        await Until(() => notifications.Count == 2);
        await consumer.StopAsync(CancellationToken.None);
        notifications.TryDequeue(out var first);
        notifications.TryDequeue(out var second);
        Assert.That((first!.SchoolId, first.UserId), Is.EqualTo((A.SchoolId, DualSchoolFixtureFactory.A1LegacyId)));
        Assert.That((second!.SchoolId, second.UserId), Is.EqualTo((B.SchoolId, DualSchoolFixtureFactory.B1MemberId)));
        Assert.That(await _database.CountAsync("SELECT COUNT(*) FROM \"posts\" WHERE \"Id\" LIKE 'fx-%-pending' AND \"IsReview\""), Is.EqualTo(2));

        static async Task Until(Func<bool> condition)
        {
            for (var i = 0; i < 200 && !condition(); i++) await Task.Delay(25);
            Assert.That(condition(), Is.True, "background message was not processed in time");
        }
    }

    [Test]
    public async Task V07_LegacyAccountWrites_MaintainTheXauatMemberInTheSameTransaction()
    {
        await using var services = BuildServices(poolSize: 1);
        string id = "";
        await InSchoolAsync(services, SchoolContext.LegacyXauat, async p =>
        {
            var users = p.GetRequiredService<IUserRepo>();
            var user = new UserModel { Name = "legacy-new", Email = "legacy-new@synthetic.invalid", Password = "x", Role = "Admin" };
            await users.CreateAsync(user);
            id = user.Id;
            user = (await users.GetByIdAsync(id))!;
            user.Name = "renamed";
            user.IsActive = false;
            await users.UpdateAsync(user);
            Assert.That((await users.GetPublicProfileByIdAsync(id))!.Name, Is.EqualTo("renamed"));
        });
        Assert.That(await _database.QueryAsync($"SELECT \"SchoolId\", \"AccountId\", \"Name\", \"Role\", \"Status\", \"Version\" FROM \"school_members\" WHERE \"Id\" = '{id}'"),
            Is.EqualTo(new[] { $"{XauatSchool.Id} | {id} | renamed | SchoolAdmin | Suspended | 2" }));
        Assert.That(await _database.CountAsync($"SELECT COUNT(*) FROM \"platform_roles\" WHERE \"AccountId\" = '{id}'"), Is.Zero);

        // 删除账号保留举报原始记录；在其他学校留有记录的账号不能由旧入口删除。
        await using (var b = _database.Bound(B))
        {
            b.SchoolMembers.Add(new SchoolMemberModel { Id = "moved-to-b", AccountId = "legacy-xauat-u-left", Name = "s" });
            await b.SaveChangesAsync();
        }

        await InSchoolAsync(services, SchoolContext.LegacyXauat, async p =>
        {
            var users = p.GetRequiredService<IUserRepo>();
            Assert.ThrowsAsync<SchoolIsolationException>(() => users.DeleteAsync("legacy-xauat-u-left"));
            await users.DeleteAsync("legacy-xauat-u-a2");
            await users.DeleteAsync(DualSchoolFixtureFactory.B1MemberId);
        });
        Assert.That(await _database.QueryAsync("SELECT \"ReporterUserId\", \"ReporterMemberId\", \"SchoolId\" FROM \"reports\" WHERE \"Id\" = 'fx-a-rep-1'"),
            Is.EqualTo(new[] { $"legacy-xauat-u-a2 | <null> | {XauatSchool.Id}" }));
        Assert.That(await _database.CountAsync("SELECT COUNT(*) FROM \"users\" WHERE \"id\" IN ('legacy-xauat-u-a2', 'legacy-xauat-u-left', 'acct-pilot-b-1')"), Is.EqualTo(2));
    }

    [Test]
    public void V07_BusinessCode_HasNoWayAroundTheGuard()
    {
        var root = new DirectoryInfo(TestContext.CurrentContext.TestDirectory);
        while (!Directory.Exists(Path.Combine(root!.FullName, "MarketOurs.DataAPI"))) root = root.Parent;
        var bypass = new Regex(@"IgnoreQueryFilters|PooledDbContextFactory|new MarketContext\(|FromSql|ExecuteSql|SqlQueryRaw|LeaseUnbound|LeasePlatform|PlatformWrite");
        var offenders = new[] { "MarketOurs.DataAPI", "MarketOurs.WebAPI" }
            .SelectMany(p => Directory.EnumerateFiles(Path.Combine(root.FullName, p), "*.cs", SearchOption.AllDirectories))
            .Where(f => !f.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}"))
            .Where(f => bypass.IsMatch(File.ReadAllText(f))).Select(Path.GetFileName).ToList();
        Assert.That(offenders, Is.Empty);

        // 每个校内实体都有过滤器，且 SchoolId 参与更新/删除匹配。
        using var context = new MarketContext(_database.Options);
        var owned = context.Model.GetEntityTypes().Where(t => typeof(ISchoolOwned).IsAssignableFrom(t.ClrType)).ToList();
        Assert.That(owned, Has.Count.EqualTo(21));
        Assert.That(owned.Where(t => t.GetDeclaredQueryFilters().Count == 0 || !t.FindProperty("SchoolId")!.IsConcurrencyToken), Is.Empty);

        // 合成认证方案只存在于测试程序集。
        foreach (var assembly in new[] { typeof(SchoolsController).Assembly, typeof(PostRepo).Assembly, typeof(MarketContext).Assembly })
        {
            Assert.That(assembly.GetTypes().Where(t => typeof(IAuthenticationHandler).IsAssignableFrom(t)), Is.Empty);
            Assert.That(assembly.GetReferencedAssemblies().Select(a => a.Name), Has.None.Contains("Test"));
        }
    }

    private ServiceProvider BuildServices(int poolSize)
    {
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddSingleton(new MarketOurs.DataAPI.Configs.HotListConfig());
        services.AddSchoolIsolation((_, options) => _database.Configure(options), poolSize);
        services.AddScoped<IPostRepo, PostRepo>();
        services.AddScoped<ICommentRepo, CommentRepo>();
        services.AddScoped<IUserRepo, UserRepo>();
        services.AddScoped<INotificationRepo, NotificationRepo>();
        services.AddScoped<ITeacherCommentRepo, TeacherCommentRepo>();
        return services.BuildServiceProvider(new ServiceProviderOptions { ValidateScopes = true });
    }

    private static async Task InSchoolAsync(IServiceProvider services, SchoolContext school, Func<IServiceProvider, Task> action)
    {
        await using var scope = services.CreateAsyncScope();
        scope.ServiceProvider.GetRequiredService<ISchoolContextAccessor>().Bind(school);
        await action(scope.ServiceProvider);
    }

    private sealed class ReviewScope(IServiceScope inner, IReviewService review) : IServiceScope, IServiceProvider
    {
        public IServiceProvider ServiceProvider => this;
        public object? GetService(Type type) => type == typeof(IReviewService) ? review : inner.ServiceProvider.GetService(type);
        public void Dispose() => inner.Dispose();
    }
}
