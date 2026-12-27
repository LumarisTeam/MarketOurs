using MarketOurs.Data.Schools;
using MarketOurs.Test.Integration.MultiSchoolM1;
using MarketOurs.Test.MultiSchool;
using MarketOurs.WebAPI.Schools;

namespace MarketOurs.Test.Integration.MultiSchoolM2;

/// <summary>V08（升级）：合成旧库经真实迁移得到可用的会话版本与处分记录；平台管理员只来自明确清单；有第二校时拒绝回退。</summary>
[TestFixture(Provider.Sqlite)]
[TestFixture(Provider.Postgres)]
[Category("Integration")]
public class MultiSchoolM2V08UpgradeTests(Provider provider) : IntegrationTestBase
{
    protected override bool RequireIntegrationGate => true;

    [Test]
    public async Task V08_UpgradedLegacyDatabase_HasVersions_ExplicitPlatformAdmins_AndRefusesRollbackWithTwoSchools()
    {
        await using var database = await SchoolDatabase.CreateLegacyAsync(provider);
        await SchoolSchema.ExpandAsync(database.Options);
        var run = new SchoolBackfillOptions("m2-upgrade") { Reviewer = "synthetic-reviewer" };
        await database.Backfill().RunAsync(run);
        Assert.That((await database.Backfill().ReconcileAsync(run)).Passed, Is.True);
        await SchoolSchema.TightenAsync(database.Options);

        Assert.That(await database.QueryAsync("SELECT DISTINCT \"SessionVersion\" FROM \"users\""), Is.EqualTo(new[] { "1" }));
        Assert.That(await database.QueryAsync("SELECT DISTINCT \"AccessVersion\" FROM \"school_members\""), Is.EqualTo(new[] { "1" }));
        Assert.That(await database.QueryAsync("SELECT \"Slug\", \"Status\", \"SessionEpoch\" FROM \"schools\""), Is.EqualTo(new[] { "xauat | Active | 1" }));
        Assert.That(await database.QueryAsync("SELECT \"Id\", \"SuspensionReason\" FROM \"school_members\" WHERE \"SuspendedAt\" IS NOT NULL"),
            Is.EqualTo(new[] { SyntheticLegacyBaseline.UserDisabledId + " | legacy-disabled" }));

        // 旧 Admin 不自动成为平台管理员；真实命令只授权清单内的账号，并可重复执行。
        Assert.That(await database.CountAsync("SELECT COUNT(*) FROM \"platform_roles\""), Is.Zero);
        var variable = "MARKETOURS_SYNTHETIC_" + Guid.NewGuid().ToString("N");
        string[] target;
        if (provider == Provider.Postgres)
        {
            Environment.SetEnvironmentVariable(variable, database.ConnectionString);
            target = ["--postgres-env", variable, "--confirm", new Npgsql.NpgsqlConnectionStringBuilder(database.ConnectionString).Database!];
        }
        else
        {
            var file = new Microsoft.Data.Sqlite.SqliteConnectionStringBuilder(database.ConnectionString).DataSource;
            target = ["--sqlite", file, "--confirm", Path.GetFileName(file)];
        }

        try
        {
            for (var i = 0; i < 2; i++)
            {
                var output = new StringWriter();
                Assert.That(await SchoolMigrateCommand.RunAsync(["grant-platform-admins", .. target, "--reviewer", "synthetic-reviewer",
                    "--platform-admins", SyntheticLegacyBaseline.UserAdminId], output), Is.Zero, output.ToString());
            }

            Assert.That(await SchoolMigrateCommand.RunAsync(["grant-platform-admins", .. target, "--reviewer", "r", "--platform-admins", "missing"], new StringWriter()), Is.Not.Zero);
        }
        finally
        {
            Environment.SetEnvironmentVariable(variable, null);
        }

        Assert.That(await database.QueryAsync("SELECT \"AccountId\", \"Role\" FROM \"platform_roles\""), Is.EqualTo(new[] { SyntheticLegacyBaseline.UserAdminId + " | PlatformAdmin" }));

        // 第二校存在（含筹备）时任何回退都被拒绝，数据不变。
        await using (var platform = database.Platform())
        {
            platform.Schools.Add(new MarketOurs.Data.DataModels.SchoolModel { Id = "sch_synthetic_second", Name = "第二校", Slug = "second" });
            await platform.SaveChangesAsync();
        }

        Assert.CatchAsync(() => database.MigrateToAsync(SchoolSchema.TightenMigration));
        Assert.That(await database.CountAsync("SELECT COUNT(*) FROM \"schools\""), Is.EqualTo(2));
        Assert.That(await database.QueryAsync("SELECT DISTINCT \"SessionVersion\" FROM \"users\""), Is.EqualTo(new[] { "1" }));
    }
}
