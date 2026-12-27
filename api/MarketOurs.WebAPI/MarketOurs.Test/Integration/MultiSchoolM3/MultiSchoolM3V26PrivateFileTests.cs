using System.Net;
using System.Text;
using Amazon.S3;
using Amazon.S3.Model;
using MarketOurs.DataAPI.Configs;
using MarketOurs.DataAPI.Services.Accounts;
using MarketOurs.DataAPI.Services.Storage;
using MarketOurs.Test.Integration.MultiSchoolM1;
using MarketOurs.Test.Integration.MultiSchoolM2;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;

namespace MarketOurs.Test.Integration.MultiSchoolM3;

/// <summary>V26：私有附件的读取、直链、凭证与归属。</summary>
[TestFixture(Provider.Sqlite)]
[TestFixture(Provider.Postgres)]
[Category("Integration")]
public class MultiSchoolM3V26PrivateFileTests(Provider provider) : BusinessTestBase(provider)
{
    [Test]
    public async Task V26_OnlyAuthorizedViewersCanReadOriginalsThumbnailsAndDirectPaths()
    {
        var (b1, b2, mod, foreign) = (await TokenAsync(B, B1), await TokenAsync(B, B2), await TokenAsync(B, BMod), await TokenAsync(A, AAdmin));
        var image = Png(7);
        var upload = await UploadAsync(B, b1, content: image);
        Assert.That(upload.Status, Is.EqualTo(200), upload.Text);
        var (id, url) = (Ids(upload).Single(), Items(upload).Single()["url"]!.GetValue<string>());
        Assert.That(url, Is.EqualTo($"/v2/s/{B}/File/{id}"));
        Assert.That(upload.Text, Does.Not.Contain("schools/").And.Not.Contain("private-storage"), "storage locations are not disclosed");

        // 未发布：只有上传者本人。
        foreach (var (token, expected) in new[] { (b1, 200), (b2, 404), (mod, 404), (foreign, 404), (null, 404) })
            Assert.That((await FileAsync(url, token)).Status, Is.EqualTo(expected));
        var post = (await Host.PostAsync($"/v2/s/{B}/Post", new { title = "t", content = "c", images = new[] { url } }, b1)).Str("id")!;
        // 待审帖子的图片与帖子同样只对作者和审核员可见。
        foreach (var (token, expected) in new[] { (b1, 200), (b2, 404), (mod, 200), (foreign, 404), (null, 404) })
            Assert.That((await FileAsync(url, token)).Status, Is.EqualTo(expected));
        await RunEventsAsync();
        foreach (var suffix in new[] { "", "?variant=thumbnail" })
        {
            foreach (var (token, expected) in new[] { (b1, 200), (b2, 200), (mod, 200), (foreign, 404), (null, 404) })
            {
                var file = await FileAsync(url + suffix, token);
                Assert.That(file.Status, Is.EqualTo(expected));
                if (expected != 200) continue;
                Assert.That(file.Headers.CacheControl!.ToString(), Does.Contain("no-store").And.Contain("private").And.Not.Contain("public"));
                Assert.That(file.Headers.Vary, Does.Contain("Authorization"));
                Assert.That(file.Headers.GetValues("X-Content-Type-Options"), Is.EqualTo(new[] { "nosniff" }));
                Assert.That(file.Type, Is.EqualTo(suffix == "" ? "image/png" : "image/webp"));
                if (suffix == "") Assert.That(file.Body, Is.EqualTo(image));
            }
        }

        // 学校、入口与静态路径替换。
        var key = (await Host.Database.QueryAsync($"SELECT \"ObjectKey\" FROM \"attachments\" WHERE \"Id\" = '{id}'")).Single();
        Assert.That(key, Is.EqualTo($"schools/{BId}/images/{id}.png"));
        Assert.That(File.Exists(Path.Combine(Host.ContentRoot, "private-storage", key)), Is.True, "the object really exists on disk");
        Directory.CreateDirectory(Path.Combine(Host.ContentRoot, "wwwroot", "uploads"));
        await File.WriteAllTextAsync(Path.Combine(Host.ContentRoot, "wwwroot", "uploads", "public.txt"), "public");
        Assert.That((await FileAsync("/uploads/public.txt")).Status, Is.EqualTo(200), "static files are being served in this host");
        foreach (var path in new[] { "/" + key, "/uploads/" + key, "/private-storage/" + key, "/uploads/../../private-storage/" + key, "/uploads/%2e%2e/%2e%2e/private-storage/" + key, $"/v2/s/{A}/File/{id}", $"/File/{id}" })
            foreach (var token in new[] { null, foreign, b1 })
                Assert.That((await FileAsync(path, token)).Status, Is.AnyOf(400, 401, 403, 404), path);

        // 撤审后其他成员立即失去访问；停校后全部拒绝。
        await Host.PutAsync($"/v2/s/{B}/Post/{post}/review", new { approved = false }, mod);
        Assert.That((await FileAsync(url, b2)).Status, Is.EqualTo(404));
        await TransitionAsync(await Host.PlatformAsync(), BId, "suspend");
        Assert.That((await FileAsync(url, b1)).Status, Is.EqualTo(403));
    }

    [Test]
    public async Task V26_TicketsAndClaims_AreSingleUse_AndBoundToMemberAndSchool()
    {
        var (b1, b2, a1) = (await TokenAsync(B, B1), await TokenAsync(B, B2), await TokenAsync(A, A1));
        async Task<string> Ticket(string slug, string token) => (await Host.PostAsync($"/v2/s/{slug}/File/upload/ticket", null, token)).Str("ticket")!;
        Assert.That((await Host.PostAsync($"/v2/s/{B}/File/upload/ticket", null, a1)).Status, Is.EqualTo(403));
        Assert.That((await Host.PostAsync($"/v2/s/{B}/File/upload/ticket")).Status, Is.EqualTo(401));

        var ticket = await Ticket(B, b1);
        Assert.That((await UploadAsync(B, b2, ticket)).Status, Is.EqualTo(403), "another member");
        Assert.That((await UploadAsync(A, a1, ticket)).Status, Is.EqualTo(403), "another school");
        Assert.That((await UploadAsync(B, b1, ticket, "<svg onload=alert(1)>"u8.ToArray())).Status, Is.EqualTo(400), "content is inspected");
        var race = await RaceAsync(Enumerable.Range(0, 4).Select(_ => (Func<Task<Reply>>)(() => UploadAsync(B, b1, ticket))).ToArray());
        Assert.That(race.Select(r => r.Status).Order(), Is.EqualTo(new[] { 200, 403, 403, 403 }), string.Join("\n", race.Select(r => r.Text)));
        Assert.That(await CountAsync("\"attachments\""), Is.EqualTo(1));
        Assert.That(Directory.GetFiles(Path.Combine(Host.ContentRoot, "private-storage"), "*", SearchOption.AllDirectories), Has.Length.EqualTo(2), "original and thumbnail only");

        var mine = Ids(race.Single(r => r.Status == 200)).Single();
        var foreignFile = await UploadOneAsync(A, a1);
        Task<Reply> Post(string slug, string token, params string[] images) => Host.PostAsync($"/v2/s/{slug}/Post", new { title = "t", content = "c", images }, token);
        foreach (var image in new[] { foreignFile, $"/v2/s/{A}/File/{foreignFile}", "https://evil.invalid/x.png", "/uploads/x.png", $"schools/{BId}/images/{mine}.png", new string('0', 32) })
            Assert.That((await Post(B, b1, image)).Status, Is.EqualTo(400), image);
        Assert.That((await Post(B, b2, mine)).Status, Is.EqualTo(400), "another member's upload");
        Assert.That((await Post(A, a1, mine)).Status, Is.EqualTo(400));
        var claims = await RaceAsync(() => Post(B, b1, mine), () => Post(B, b1, mine));
        Assert.That(claims.Select(r => r.Status).Order(), Is.EqualTo(new[] { 200, 400 }), "one attachment is claimed once");
        Assert.That(await CountAsync($"\"posts\" WHERE \"SchoolId\" = '{BId}' AND \"Title\" = 't'"), Is.EqualTo(1), "refused posts leave nothing behind");
        Assert.That(await CountAsync("\"attachments\" WHERE \"Status\" = 'Temporary'"), Is.EqualTo(1), "the foreign upload is untouched");

        // 评论、头像使用同一规则。
        var avatar = await UploadOneAsync(B, b1);
        var profile = await Host.PutAsync($"/v2/s/{B}/members/me", new { name = "n", info = "", avatar }, b1);
        Assert.That(profile.Str("avatar"), Is.EqualTo($"/v2/s/{B}/File/{avatar}"), profile.Text);
        Assert.That((await FileAsync(profile.Str("avatar")!, b2)).Status, Is.EqualTo(200));
        Assert.That((await FileAsync(profile.Str("avatar")!, a1)).Status, Is.EqualTo(404));
    }

    [Test]
    public async Task V26_PublicSchool_AllowsGuestsOnlyWhileTheContentIsPublic()
    {
        var a1 = await TokenAsync(A, A1);
        var id = await UploadOneAsync(A, a1);
        var post = (await Host.PostAsync($"/v2/s/{A}/Post", new { title = "t", content = "c", images = new[] { id } }, a1)).Str("id");
        Assert.That((await FileAsync($"/v2/s/{A}/File/{id}")).Status, Is.EqualTo(404));
        await RunEventsAsync();
        var file = await FileAsync($"/v2/s/{A}/File/{id}");
        Assert.That((file.Status, file.Headers.CacheControl!.Private, file.Headers.CacheControl.Public), Is.EqualTo((200, true, false)), "shared caches never store it");
        await ConfigureAsync(await Host.PlatformAsync(), AId, new System.Text.Json.Nodes.JsonObject { ["readPolicy"] = "MembersOnly" });
        Assert.That((await FileAsync($"/v2/s/{A}/File/{id}")).Status, Is.EqualTo(404));
        Assert.That((await FileAsync($"/v2/s/{A}/File/{id}", a1)).Status, Is.EqualTo(200));
        Assert.That(post, Is.Not.Null);
    }

    /// <summary>上线门禁使用实际存储核验。S3 与匿名直链均为本机替身，不代表真实云服务已验收。</summary>
    [Test]
    public async Task V26_ReadinessGate_AcceptsOnlyProvenPrivateStorage()
    {
        async Task<bool> Ready(IPrivateObjectStore store) =>
            (await new PrivateStorageProvisioner(store, NullLogger<PrivateStorageProvisioner>.Instance).VerifyPrivateAccessAsync("sch_probe", default)).Ready;
        var environment = Host.Services.GetRequiredService<IWebHostEnvironment>();
        Assert.That(await Ready(new UnavailablePrivateObjectStore()), Is.False);
        Assert.That(await Ready(new LocalPrivateObjectStore(new PrivateStorageConfig(), environment)), Is.True);
        Assert.That(await Ready(new LocalPrivateObjectStore(new PrivateStorageConfig { LocalPath = Path.Combine(Host.ContentRoot, "wwwroot", "inside") }, environment)), Is.False);

        var objects = new Dictionary<string, byte[]>();
        var s3 = new Mock<IAmazonS3>();
        s3.Setup(c => c.PutObjectAsync(It.IsAny<PutObjectRequest>(), It.IsAny<CancellationToken>())).ReturnsAsync((PutObjectRequest r, CancellationToken _) =>
        {
            Assert.That(r.CannedACL, Is.Null, "no public ACL is requested");
            using var copy = new MemoryStream();
            r.InputStream.CopyTo(copy);
            objects[r.BucketName + "/" + r.Key] = copy.ToArray();
            return new PutObjectResponse { HttpStatusCode = HttpStatusCode.OK };
        });
        s3.Setup(c => c.GetObjectAsync(It.IsAny<GetObjectRequest>(), It.IsAny<CancellationToken>())).ReturnsAsync((GetObjectRequest r, CancellationToken _) =>
            new GetObjectResponse { ResponseStream = new MemoryStream(objects[r.BucketName + "/" + r.Key]) });
        s3.Setup(c => c.DeleteObjectAsync(It.IsAny<DeleteObjectRequest>(), It.IsAny<CancellationToken>())).ReturnsAsync((DeleteObjectRequest r, CancellationToken _) =>
        {
            objects.Remove(r.BucketName + "/" + r.Key);
            return new DeleteObjectResponse { HttpStatusCode = HttpStatusCode.NoContent };
        });
        var bucket = new S3StorageConfig { BucketName = "public", Region = "synthetic", CdnBaseUrl = "https://cdn.invalid" };
        foreach (var (name, status, cdn, ready) in new[]
                 {
                     ("private", HttpStatusCode.Forbidden, HttpStatusCode.NotFound, true), ("private", HttpStatusCode.OK, HttpStatusCode.NotFound, false),
                     ("private", HttpStatusCode.Forbidden, HttpStatusCode.OK, false), ("private", HttpStatusCode.InternalServerError, HttpStatusCode.NotFound, false),
                     ("public", HttpStatusCode.Forbidden, HttpStatusCode.NotFound, false)
                 })
        {
            var http = new Mock<IHttpClientFactory>();
            http.Setup(f => f.CreateClient(It.IsAny<string>())).Returns(() => new HttpClient(new Answer(r => r.RequestUri!.Host == "cdn.invalid" ? cdn : status)));
            Assert.That(await Ready(new S3PrivateObjectStore(s3.Object, bucket, new PrivateStorageConfig { Bucket = name }, http.Object)), Is.EqualTo(ready), $"{name} {status} {cdn}");
        }

        Assert.That(objects, Is.Empty, "probes are removed");
        // 默认部署没有配置私有存储：不能开校，也不会退回公开存储。
        Assert.That(PrivateStorageConfig.FromEnvironment().Provider, Is.Empty);
        Assert.ThrowsAsync<MarketOurs.DataAPI.Exceptions.BusinessException>(() => new UnavailablePrivateObjectStore().SaveAsync("schools/a/b", new MemoryStream(Encoding.UTF8.GetBytes("x")), "x"));
    }

    private sealed class Answer(Func<HttpRequestMessage, HttpStatusCode> status) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct) => Task.FromResult(new HttpResponseMessage(status(request)));
    }
}
