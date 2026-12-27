using Microsoft.Data.Sqlite;

namespace MarketOurs.Test.MultiSchool;

/// <summary>
/// M0 / T01 / V02 本地合成变体测试：
/// 验证纯合成 SQLite 旧库通过真实 EF 迁移构建（非 EnsureCreated），并完成备份、恢复及全表/主键/关系/异常对账。
/// 注意：纯合成基线仅用于 M0 工程验证，不能代替正式生产脱敏副本与正式上线验收。
/// </summary>
[TestFixture]
[Category("MultiSchoolBaseline")]
public class LegacyBaselineTests
{
    private string _workDir = null!;

    [SetUp]
    public void SetUp()
    {
        _workDir = Path.Combine(Path.GetTempPath(), "marketours-m0-baseline-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_workDir);
    }

    [TearDown]
    public void TearDown()
    {
        SqliteConnection.ClearAllPools();
        if (Directory.Exists(_workDir))
        {
            Directory.Delete(_workDir, recursive: true);
        }
    }

    [Test]
    public async Task V02_SyntheticLegacySqlite_UsesRealMigrations_NotEnsureCreated()
    {
        var dbPath = Path.Combine(_workDir, "legacy-source.db");

        var buildResult = await SyntheticLegacyBaseline.CreateMigratedDatabaseAsync(dbPath);
        var snapshot = await SyntheticLegacyBaseline.CaptureReconciliationSnapshotAsync(dbPath);

        Assert.Multiple(() =>
        {
            Assert.That(buildResult.AllDefinedMigrations, Is.Not.Empty);
            Assert.That(buildResult.PendingMigrations, Is.Empty, "迁移后不应残留未应用的迁移");
            Assert.That(buildResult.AppliedMigrations, Is.EqualTo(buildResult.AllDefinedMigrations));
            Assert.That(snapshot.AppliedMigrations, Is.EqualTo(buildResult.AllDefinedMigrations),
                "__EFMigrationsHistory 必须包含全部已定义迁移（禁止 EnsureCreated 假装迁移）");
            Assert.That(snapshot.ExistingTables, Does.Contain("__EFMigrationsHistory"));
            foreach (var table in SyntheticLegacyBaseline.ExpectedLegacyTables)
            {
                Assert.That(snapshot.ExistingTables, Does.Contain(table), $"缺少旧表: {table}");
            }
        });
    }

    [Test]
    public async Task V02_SyntheticLegacySqlite_BackupAndRestore_ReconcilesAllTablesKeysAndRelationships()
    {
        var sourcePath = Path.Combine(_workDir, "legacy-source.db");
        var backupPath = Path.Combine(_workDir, "legacy-backup.db");
        var restoredPath = Path.Combine(_workDir, "legacy-restored.db");

        await SyntheticLegacyBaseline.CreateMigratedDatabaseAsync(sourcePath);
        var beforeSnapshot = await SyntheticLegacyBaseline.CaptureReconciliationSnapshotAsync(sourcePath);

        var restoreResult = await SyntheticLegacyBaseline.BackupAndRestoreAsync(sourcePath, backupPath, restoredPath);
        var afterSnapshot = await SyntheticLegacyBaseline.CaptureReconciliationSnapshotAsync(restoredPath);
        var diff = SyntheticLegacyBaseline.CompareSnapshots(beforeSnapshot, afterSnapshot);

        Assert.Multiple(() =>
        {
            Assert.That(restoreResult.IntegrityCheckStatus, Is.EqualTo("ok"));
            Assert.That(restoreResult.ForeignKeyViolations, Is.Empty);
            Assert.That(diff.IsZeroDiff, Is.True,
                () => "备份恢复前后对账存在差异:\n" + string.Join("\n", diff.Differences));

            // 覆盖必需的合成账号变体（禁用/旧管理员/旧 School 角色/无邮箱/OAuth）
            Assert.That(afterSnapshot.UserVariants.TotalUsers, Is.EqualTo(6));
            Assert.That(afterSnapshot.UserVariants.DisabledUsers, Is.GreaterThanOrEqualTo(1));
            Assert.That(afterSnapshot.UserVariants.LegacyAdminUsers, Is.GreaterThanOrEqualTo(1));
            Assert.That(afterSnapshot.UserVariants.LegacySchoolRoleUsers, Is.GreaterThanOrEqualTo(1));
            Assert.That(afterSnapshot.UserVariants.NoEmailUsers, Is.GreaterThanOrEqualTo(1));
            Assert.That(afterSnapshot.UserVariants.OAuthUsers, Is.GreaterThanOrEqualTo(1));

            // 6 张关系表均有确定性数据且赞踩方向独立
            Assert.That(afterSnapshot.RelationshipKeys["PostModelUserModel"], Has.Count.EqualTo(2));
            Assert.That(afterSnapshot.RelationshipKeys["PostModelUserModel1"], Has.Count.EqualTo(1));
            Assert.That(afterSnapshot.RelationshipKeys["CommentModelUserModel"], Has.Count.EqualTo(1));
            Assert.That(afterSnapshot.RelationshipKeys["CommentModelUserModel1"], Has.Count.EqualTo(1));
            Assert.That(afterSnapshot.RelationshipKeys["user_follows"], Has.Count.EqualTo(2));
            Assert.That(afterSnapshot.RelationshipKeys["user_blocks"], Has.Count.EqualTo(1));

            // 父子评论同帖一致性
            Assert.That(afterSnapshot.CrossPostReplyCount, Is.Zero);

            // 附件清单与已知孤立举报异常均被登记
            Assert.That(afterSnapshot.AttachmentManifest, Is.Not.Empty);
            Assert.That(afterSnapshot.KnownAnomalies,
                Does.Contain($"report:legacy-rep-002-orphan:missing-Post:{SyntheticLegacyBaseline.DeletedTargetAnomalyId}"));
        });
    }

    [Test]
    public async Task V02_SyntheticLegacySqlite_IsDeterministicAcrossRepeatedGenerations()
    {
        var dbPath1 = Path.Combine(_workDir, "legacy-run-1.db");
        var dbPath2 = Path.Combine(_workDir, "legacy-run-2.db");

        await SyntheticLegacyBaseline.CreateMigratedDatabaseAsync(dbPath1);
        await SyntheticLegacyBaseline.CreateMigratedDatabaseAsync(dbPath2);

        var snapshot1 = await SyntheticLegacyBaseline.CaptureReconciliationSnapshotAsync(dbPath1);
        var snapshot2 = await SyntheticLegacyBaseline.CaptureReconciliationSnapshotAsync(dbPath2);
        var diff = SyntheticLegacyBaseline.CompareSnapshots(snapshot1, snapshot2);

        Assert.That(diff.IsZeroDiff, Is.True,
            () => "重复生成的纯合成旧库基线不一致:\n" + string.Join("\n", diff.Differences));
    }
}
