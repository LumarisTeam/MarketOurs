using MarketOurs.DataAPI.Services.Background;
using MarketOurs.Test.Integration.MultiSchoolM1;
using MarketOurs.Test.Integration.MultiSchoolM2;
using Microsoft.Extensions.DependencyInjection;

namespace MarketOurs.Test.Integration.MultiSchoolM3;

/// <summary>V27：旧公开文件保留，清理只删除本校到期且无引用的附件，并与发布互斥。</summary>
[TestFixture(Provider.Sqlite)]
[TestFixture(Provider.Postgres)]
[Category("Integration")]
public class MultiSchoolM3V27FileRetentionTests(Provider provider) : BusinessTestBase(provider)
{
    private const string Expired = "UPDATE \"attachments\" SET \"ExpiresAt\" = \"CreatedAt\" WHERE \"Status\" = 'Temporary'";

    private async Task<int> CleanupAsync()
    {
        using var service = ActivatorUtilities.CreateInstance<SchoolAttachmentCleanupService>(Host.Services);
        return await service.RunOnceAsync();
    }

    private bool Exists(string schoolId, string id) => File.Exists(Path.Combine(Host.ContentRoot, "private-storage", "schools", schoolId, "images", id + ".png"));

    [Test]
    public async Task V27_LegacyPublicFilesStay_AndCleanupDeletesOnlyExpiredUnreferencedUploads()
    {
        // 甲校旧分享图片、头像与被两处共用的文件。
        var uploads = Directory.CreateDirectory(Path.Combine(Host.ContentRoot, "wwwroot", "uploads", "legacy")).FullName;
        foreach (var name in new[] { "xauat-a2.jpg", "avatar.jpg", "shared.jpg" }) await File.WriteAllTextAsync(Path.Combine(uploads, name), name);
        await Host.Database.ExecuteAsync($"UPDATE \"school_members\" SET \"Avatar\" = '/uploads/legacy/avatar.jpg' WHERE \"Id\" = '{A1}'");
        await Host.Database.ExecuteAsync("INSERT INTO \"attachments\" (\"Id\", \"SchoolId\", \"MemberId\", \"ObjectKeyHash\", \"ObjectKey\", \"Status\", \"IsLegacyPublic\", \"IsExternal\", \"CreatedAt\", \"Size\") " +
                                         $"VALUES ('legacy-shared', '{AId}', NULL, 'h', '/uploads/legacy/shared.jpg', 'Published', (1 = 1), (1 = 0), CURRENT_TIMESTAMP, 0)");

        var (a1, b1) = (await TokenAsync(A, A1), await TokenAsync(B, B1));
        var (staleA, staleB, freshB, usedB, removed) = (await UploadOneAsync(A, a1), await UploadOneAsync(B, b1), await UploadOneAsync(B, b1), await UploadOneAsync(B, b1), await UploadOneAsync(B, b1));
        var post = (await Host.PostAsync($"/v2/s/{B}/Post", new { title = "t", content = "c", images = new[] { usedB, removed } }, b1)).Str("id");
        await Host.Database.ExecuteAsync($"{Expired} AND \"Id\" IN ('{staleA}', '{staleB}')");
        // 乙校停校期间不清理乙校；甲校照常。
        var platform = await Host.PlatformAsync();
        await TransitionAsync(platform, BId, "suspend");
        Assert.That(await CleanupAsync(), Is.EqualTo(1));
        Assert.That((Exists(AId, staleA), Exists(BId, staleB)), Is.EqualTo((false, true)));
        await TransitionAsync(platform, BId, "resume");
        Assert.That(await CleanupAsync(), Is.EqualTo(1));
        Assert.That(new[] { staleB, freshB, usedB, removed }.Select(id => Exists(BId, id)), Is.EqualTo(new[] { false, true, true, true }));

        // 从帖子移除后保留宽限期，到期才删除；仍被引用的图片始终保留。
        b1 = await TokenAsync(B, B1);
        Assert.That((await Host.PutAsync($"/v2/s/{B}/Post/{post}", new { title = "t", content = "c", images = new[] { usedB } }, b1)).Status, Is.EqualTo(200));
        Assert.That(await CleanupAsync(), Is.Zero);
        await Host.Database.ExecuteAsync(Expired);
        await CleanupAsync();
        Assert.That((Exists(BId, removed), Exists(BId, usedB)), Is.EqualTo((false, true)));
        Assert.That((await FileAsync($"/v2/s/{B}/File/{usedB}", b1)).Status, Is.EqualTo(200));

        // 删除帖子后转为待清理。
        Assert.That((await DeleteAsync($"/v2/s/{B}/Post/{post}", b1)).Status, Is.EqualTo(200));
        await Host.Database.ExecuteAsync(Expired);
        await CleanupAsync();
        Assert.That(Exists(BId, usedB), Is.False);

        foreach (var name in new[] { "xauat-a2.jpg", "avatar.jpg", "shared.jpg" })
            Assert.That((await FileAsync("/uploads/legacy/" + name)).Status, Is.EqualTo(200), name);
        Assert.That(await CountAsync("\"attachments\" WHERE \"Id\" = 'legacy-shared' AND \"Status\" = 'Published'"), Is.EqualTo(1));
        Assert.That((await Host.GetAsync($"/v2/s/{A}/Post/fx-a-post-2")).Text, Does.Contain("/uploads/legacy/xauat-a2.jpg"), "old links keep their addresses");
    }

    [Test]
    public async Task V27_CleanupRacingPublication_NeverPublishesADeletedFile()
    {
        var b1 = await TokenAsync(B, B1);
        var (published, refused) = (0, 0);
        for (var i = 0; i < 12; i++)
        {
            var id = await UploadOneAsync(B, b1);
            // 有效期在两者竞争的瞬间到期。
            var soon = DateTime.UtcNow.AddMilliseconds(30 + i * 5);
            await using (var context = Host.Database.Bound(DualSchoolDatabase.B))
            {
                var row = context.Attachments.Single(a => a.Id == id);
                row.ExpiresAt = soon;
                await context.SaveChangesAsync();
            }

            await Task.Delay(25);
            var post = Task.Run(() => Host.PostAsync($"/v2/s/{B}/Post", new { title = "race", content = "c", images = new[] { id } }, b1));
            var cleanup = Task.Run(async () => { for (var n = 0; n < 6; n++) { await CleanupAsync(); await Task.Delay(8); } });
            await Task.WhenAll(post, cleanup);
            var status = (await post).Status;
            Assert.That(status, Is.AnyOf(200, 400), (await post).Text);
            if (status == 200)
            {
                published++;
                Assert.That(Exists(BId, id), Is.True, "a published file was deleted");
                Assert.That((await FileAsync($"/v2/s/{B}/File/{id}", b1)).Status, Is.EqualTo(200));
            }
            else refused++;
        }

        TestContext.Out.WriteLine($"published {published}, refused {refused}");
        Assert.That(await CountAsync("\"posts\" WHERE \"Title\" = 'race'"), Is.EqualTo(published));
    }
}
