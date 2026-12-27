using MarketOurs.Test.Integration;

namespace MarketOurs.Test.MultiSchool;

/// <summary>
/// M0 / T02 / V01 本地门禁测试：
/// 通过注入 IntegrationEnvironmentState 验证 Docker 不可用、数据库迁移失败、Redis 不可用、ParadeDB 扩展缺失的独立区分，
/// 非发布兼容模式 vs 严格门禁模式（MARKETOURS_REQUIRE_INTEGRATION=1），未知/矛盾状态 fail-closed，
/// 以及必测用例缺失/跳过/不确定/未知状态/重复/零执行拦截。
/// 不破坏或依赖本机 Docker 状态。
/// </summary>
[TestFixture]
[Category("MultiSchoolGate")]
public class IntegrationGateTests
{
    private static IntegrationContainerMetadata CreateValidSyntheticMetadata() =>
        new(
            PostgresImage: TestAssemblySetup.DefaultPostgresImage,
            RedisImage: TestAssemblySetup.DefaultRedisImage,
            PostgresServerVersion: "PostgreSQL 17.0 (synthetic)",
            ParadeDbExtensionVersion: "pg_search=0.15.0",
            RedisServerVersion: "7.4.0",
            PostgresHostPort: 54321,
            RedisHostPort: 56379,
            AppliedMigrations: ["20260404144605_Initial"]);

    [Test]
    public void V01_DockerUnavailable_InDevelopmentMode_IgnoresWithDistinctDiagnostic()
    {
        var state = IntegrationEnvironmentState.DockerUnavailable(
            "Cannot connect to Docker daemon",
            "System.TimeoutException");

        var decision = IntegrationGateEvaluator.Evaluate(state, requireIntegration: false);

        Assert.Multiple(() =>
        {
            Assert.That(decision.Action, Is.EqualTo(IntegrationGateAction.Ignore));
            Assert.That(decision.DiagnosticCode, Is.EqualTo("DEV_COMPAT_DOCKER_UNAVAILABLE"));
            Assert.That(decision.Message, Does.Contain("[DOCKER_UNAVAILABLE]"));
            Assert.That(decision.Message, Does.Not.Contain("[MIGRATION_FAILED]"));
        });
    }

    [Test]
    public void V01_DockerUnavailable_InStrictMode_FailsWithDistinctDiagnostic()
    {
        var state = IntegrationEnvironmentState.DockerUnavailable(
            "Docker socket not found",
            "Docker.DotNet.DockerApiException");

        var decision = IntegrationGateEvaluator.Evaluate(state, requireIntegration: true);

        Assert.Multiple(() =>
        {
            Assert.That(decision.Action, Is.EqualTo(IntegrationGateAction.Fail));
            Assert.That(decision.DiagnosticCode, Is.EqualTo("STRICT_GATE_DOCKER_UNAVAILABLE"));
            Assert.That(decision.Message, Does.Contain("[STRICT_GATE][DOCKER_UNAVAILABLE]"));
            Assert.That(decision.Message, Does.Contain(IntegrationGateEvaluator.RequireIntegrationEnvVar));
        });
    }

    [Test]
    public void V01_DatabaseMigrationFailed_InBothModes_AlwaysFailsDistinctFromDockerUnavailable()
    {
        var state = IntegrationEnvironmentState.DatabaseMigrationFailed(
            "relation \"posts\" already exists",
            "Npgsql.PostgresException");

        var devDecision = IntegrationGateEvaluator.Evaluate(state, requireIntegration: false);
        var strictDecision = IntegrationGateEvaluator.Evaluate(state, requireIntegration: true);

        Assert.Multiple(() =>
        {
            Assert.That(devDecision.Action, Is.EqualTo(IntegrationGateAction.Fail),
                "数据库迁移失败即使在普通开发模式也不得伪装成 Docker 不可用而跳过");
            Assert.That(strictDecision.Action, Is.EqualTo(IntegrationGateAction.Fail));
            Assert.That(devDecision.DiagnosticCode, Is.EqualTo("MIGRATION_FAILED"));
            Assert.That(strictDecision.DiagnosticCode, Is.EqualTo("MIGRATION_FAILED"));
            Assert.That(devDecision.Message, Does.Contain("[MIGRATION_FAILED]"));
            Assert.That(devDecision.Message, Does.Not.Contain("[DOCKER_UNAVAILABLE]"));
            Assert.That(devDecision.Message, Does.Not.Contain("[REDIS_UNAVAILABLE]"));
        });
    }

    [Test]
    public void V01_RedisUnavailable_And_ParadeDbExtensionMissing_AlwaysFailWithDistinctDiagnostics()
    {
        var redisState = IntegrationEnvironmentState.RedisUnavailable(
            "Unable to connect to ephemeral Redis",
            "StackExchange.Redis.RedisConnectionException");
        var paradeState = IntegrationEnvironmentState.ParadeDbExtensionMissing(
            "ParadeDB extension observed 'not-installed'");

        var redisDev = IntegrationGateEvaluator.Evaluate(redisState, requireIntegration: false);
        var redisStrict = IntegrationGateEvaluator.Evaluate(redisState, requireIntegration: true);
        var paradeDev = IntegrationGateEvaluator.Evaluate(paradeState, requireIntegration: false);
        var paradeStrict = IntegrationGateEvaluator.Evaluate(paradeState, requireIntegration: true);

        Assert.Multiple(() =>
        {
            Assert.That(redisDev.Action, Is.EqualTo(IntegrationGateAction.Fail));
            Assert.That(redisStrict.Action, Is.EqualTo(IntegrationGateAction.Fail));
            Assert.That(redisDev.DiagnosticCode, Is.EqualTo("REDIS_UNAVAILABLE"));
            Assert.That(redisDev.Message, Does.Contain("[REDIS_UNAVAILABLE]"));
            Assert.That(redisDev.Message, Does.Not.Contain("[MIGRATION_FAILED]"));
            Assert.That(redisDev.Message, Does.Not.Contain("[DOCKER_UNAVAILABLE]"));

            Assert.That(paradeDev.Action, Is.EqualTo(IntegrationGateAction.Fail));
            Assert.That(paradeStrict.Action, Is.EqualTo(IntegrationGateAction.Fail));
            Assert.That(paradeDev.DiagnosticCode, Is.EqualTo("PARADEDB_EXTENSION_MISSING"));
            Assert.That(paradeDev.Message, Does.Contain("[PARADEDB_EXTENSION_MISSING]"));
            Assert.That(paradeDev.Message, Does.Not.Contain("[MIGRATION_FAILED]"));
        });
    }

    [Test]
    public void V01_ReadyEnvironment_AllowsExecutionAndPreservesContainerMetadata()
    {
        var metadata = CreateValidSyntheticMetadata();

        var state = IntegrationEnvironmentState.Ready(metadata);
        var decision = IntegrationGateEvaluator.Evaluate(state, requireIntegration: true);

        Assert.Multiple(() =>
        {
            Assert.That(decision.Action, Is.EqualTo(IntegrationGateAction.Allow));
            Assert.That(decision.DiagnosticCode, Is.EqualTo("INTEGRATION_READY"));
            Assert.That(state.ContainerMetadata!.PostgresHostPort, Is.Not.EqualTo(5432));
            Assert.That(state.ContainerMetadata.RedisHostPort, Is.Not.EqualTo(6379));
        });
    }

    [Test]
    public void V01_ContradictoryAndUnknownStates_FailClosedInBothModes()
    {
        var cases = new (string Label, IntegrationEnvironmentState? State)[]
        {
            ("null-state", null),
            ("not-ready-with-none", new IntegrationEnvironmentState(IsReady: false, FailureKind: IntegrationSetupFailureKind.None)),
            ("ready-with-docker-unavailable", new IntegrationEnvironmentState(IsReady: true, FailureKind: IntegrationSetupFailureKind.DockerUnavailable, ContainerMetadata: CreateValidSyntheticMetadata())),
            ("ready-with-not-initialized", new IntegrationEnvironmentState(IsReady: true, FailureKind: IntegrationSetupFailureKind.NotInitialized, ContainerMetadata: CreateValidSyntheticMetadata())),
            ("ready-with-migration-failed", new IntegrationEnvironmentState(IsReady: true, FailureKind: IntegrationSetupFailureKind.DatabaseMigrationFailed, ContainerMetadata: CreateValidSyntheticMetadata())),
            ("unknown-enum-not-ready", new IntegrationEnvironmentState(IsReady: false, FailureKind: (IntegrationSetupFailureKind)99)),
            ("unknown-enum-ready", new IntegrationEnvironmentState(IsReady: true, FailureKind: (IntegrationSetupFailureKind)99, ContainerMetadata: CreateValidSyntheticMetadata()))
        };

        Assert.Multiple(() =>
        {
            foreach (var (label, state) in cases)
            {
                var devDecision = IntegrationGateEvaluator.Evaluate(state, requireIntegration: false);
                var strictDecision = IntegrationGateEvaluator.Evaluate(state, requireIntegration: true);

                Assert.That(devDecision.Action, Is.EqualTo(IntegrationGateAction.Fail),
                    $"[{label}] 开发模式下矛盾/未知状态不得静默 Ignore 或 Allow");
                Assert.That(strictDecision.Action, Is.EqualTo(IntegrationGateAction.Fail),
                    $"[{label}] 严格模式下矛盾/未知状态必须 Fail");
            }
        });
    }

    [Test]
    public void V01_ReadyWithMissingOrInvalidMetadata_FailsClosedInBothModes()
    {
        var valid = CreateValidSyntheticMetadata();

        var invalidStates = new (string Label, IntegrationEnvironmentState State)[]
        {
            ("null-metadata", new IntegrationEnvironmentState(IsReady: true, FailureKind: IntegrationSetupFailureKind.None, ContainerMetadata: null)),
            ("empty-postgres-image", IntegrationEnvironmentState.Ready(valid with { PostgresImage = "" })),
            ("unknown-postgres-version", IntegrationEnvironmentState.Ready(valid with { PostgresServerVersion = "unknown" })),
            ("paradedb-not-installed", IntegrationEnvironmentState.Ready(valid with { ParadeDbExtensionVersion = "not-installed" })),
            ("paradedb-unknown", IntegrationEnvironmentState.Ready(valid with { ParadeDbExtensionVersion = "unknown" })),
            ("paradedb-invalid-format", IntegrationEnvironmentState.Ready(valid with { ParadeDbExtensionVersion = "pg_search" })),
            ("redis-unknown", IntegrationEnvironmentState.Ready(valid with { RedisServerVersion = "unknown" })),
            ("redis-zero-version", IntegrationEnvironmentState.Ready(valid with { RedisServerVersion = "0.0.0" })),
            ("invalid-pg-port", IntegrationEnvironmentState.Ready(valid with { PostgresHostPort = 0 })),
            ("invalid-redis-port", IntegrationEnvironmentState.Ready(valid with { RedisHostPort = 70000 })),
            ("empty-migrations", IntegrationEnvironmentState.Ready(valid with { AppliedMigrations = [] }))
        };

        Assert.Multiple(() =>
        {
            foreach (var (label, state) in invalidStates)
            {
                var devDecision = IntegrationGateEvaluator.Evaluate(state, requireIntegration: false);
                var strictDecision = IntegrationGateEvaluator.Evaluate(state, requireIntegration: true);

                Assert.That(devDecision.Action, Is.EqualTo(IntegrationGateAction.Fail),
                    $"[{label}] 缺失或非法 metadata 在开发模式也必须 Fail");
                Assert.That(strictDecision.Action, Is.EqualTo(IntegrationGateAction.Fail),
                    $"[{label}] 缺失或非法 metadata 在严格模式必须 Fail");
            }
        });
    }

    [Test]
    public void V01_Enforce_HandlesKnownActionsAndFailsClosedOnUnknownAction()
    {
        Assert.DoesNotThrow(() =>
            IntegrationGateEvaluator.EnforceDecision(new IntegrationGateDecision(
                IntegrationGateAction.Allow, "INTEGRATION_READY", "ready")));

        Assert.Throws<IgnoreException>(() =>
            IntegrationGateEvaluator.EnforceDecision(new IntegrationGateDecision(
                IntegrationGateAction.Ignore, "DEV_COMPAT_DOCKER_UNAVAILABLE", "ignore in dev")));

        Assert.Throws<AssertionException>(() =>
            IntegrationGateEvaluator.EnforceDecision(new IntegrationGateDecision(
                IntegrationGateAction.Fail, "MIGRATION_FAILED", "fail")));

        Assert.Throws<AssertionException>(() =>
            IntegrationGateEvaluator.EnforceDecision(new IntegrationGateDecision(
                (IntegrationGateAction)99, "UNKNOWN_ACTION", "unexpected action")));

        Assert.Throws<AssertionException>(() =>
            IntegrationGateEvaluator.EnforceDecision(null));
    }

    [Test]
    public void V01_RequiredTestExecutionGate_RejectsMissingSkippedFailedAndZeroExecuted()
    {
        var required = new[] { "V01_Gate", "V02_Baseline", "V03_Fixture" };

        var zeroExecuted = RequiredTestExecutionGate.Evaluate(
            required,
            new Dictionary<string, TestExecutionOutcome>());

        var withSkipped = RequiredTestExecutionGate.Evaluate(
            required,
            new Dictionary<string, TestExecutionOutcome>
            {
                ["V01_Gate"] = TestExecutionOutcome.Passed,
                ["V02_Baseline"] = TestExecutionOutcome.Skipped,
                ["V03_Fixture"] = TestExecutionOutcome.Passed
            });

        var withMissing = RequiredTestExecutionGate.Evaluate(
            required,
            new Dictionary<string, TestExecutionOutcome>
            {
                ["V01_Gate"] = TestExecutionOutcome.Passed,
                ["V03_Fixture"] = TestExecutionOutcome.Passed
            });

        var withFailed = RequiredTestExecutionGate.Evaluate(
            required,
            new Dictionary<string, TestExecutionOutcome>
            {
                ["V01_Gate"] = TestExecutionOutcome.Passed,
                ["V02_Baseline"] = TestExecutionOutcome.Failed,
                ["V03_Fixture"] = TestExecutionOutcome.Passed
            });

        var allPassed = RequiredTestExecutionGate.Evaluate(
            required,
            new Dictionary<string, TestExecutionOutcome>
            {
                ["V01_Gate"] = TestExecutionOutcome.Passed,
                ["V02_Baseline"] = TestExecutionOutcome.Passed,
                ["V03_Fixture"] = TestExecutionOutcome.Passed
            });

        Assert.Multiple(() =>
        {
            Assert.That(zeroExecuted.Passed, Is.False);
            Assert.That(zeroExecuted.ZeroExecuted, Is.True);
            Assert.That(zeroExecuted.MissingTests, Has.Count.EqualTo(3));

            Assert.That(withSkipped.Passed, Is.False);
            Assert.That(withSkipped.SkippedTests, Is.EqualTo(new[] { "V02_Baseline" }));

            Assert.That(withMissing.Passed, Is.False);
            Assert.That(withMissing.MissingTests, Is.EqualTo(new[] { "V02_Baseline" }));

            Assert.That(withFailed.Passed, Is.False);
            Assert.That(withFailed.FailedTests, Is.EqualTo(new[] { "V02_Baseline" }));

            Assert.That(allPassed.Passed, Is.True);
            Assert.That(allPassed.ZeroExecuted, Is.False);
            Assert.That(allPassed.MissingTests, Is.Empty);
            Assert.That(allPassed.SkippedTests, Is.Empty);
            Assert.That(allPassed.FailedTests, Is.Empty);
            Assert.That(allPassed.UnknownTests, Is.Empty);
            Assert.That(allPassed.Duplicates, Is.Empty);
        });
    }

    [Test]
    public void V01_RequiredTestExecutionGate_RejectsUnknownOutcomeInconclusiveAndDuplicates()
    {
        var required = new[] { "V01_Gate", "V02_Baseline" };

        var withUnknown = RequiredTestExecutionGate.Evaluate(
            required,
            new Dictionary<string, TestExecutionOutcome>
            {
                ["V01_Gate"] = TestExecutionOutcome.Passed,
                ["V02_Baseline"] = (TestExecutionOutcome)99
            });

        var withInconclusive = RequiredTestExecutionGate.Evaluate(
            required,
            new Dictionary<string, TestExecutionOutcome>
            {
                ["V01_Gate"] = TestExecutionOutcome.Passed,
                ["V02_Baseline"] = TestExecutionOutcome.Inconclusive
            });

        var withDuplicateObserved = RequiredTestExecutionGate.Evaluate(
            required,
            new List<KeyValuePair<string, TestExecutionOutcome>>
            {
                new("V01_Gate", TestExecutionOutcome.Passed),
                new("V01_Gate", TestExecutionOutcome.Passed),
                new("V02_Baseline", TestExecutionOutcome.Passed)
            });

        var withDuplicateRequired = RequiredTestExecutionGate.Evaluate(
            new[] { "V01_Gate", "V01_Gate" },
            new Dictionary<string, TestExecutionOutcome>
            {
                ["V01_Gate"] = TestExecutionOutcome.Passed
            });

        var withEmptyRequired = RequiredTestExecutionGate.Evaluate(
            Array.Empty<string>(),
            new Dictionary<string, TestExecutionOutcome>
            {
                ["V01_Gate"] = TestExecutionOutcome.Passed
            });

        Assert.Multiple(() =>
        {
            Assert.That(withUnknown.Passed, Is.False);
            Assert.That(withUnknown.UnknownTests, Does.Contain("V02_Baseline=99"));

            Assert.That(withInconclusive.Passed, Is.False);
            Assert.That(withInconclusive.SkippedTests, Is.EqualTo(new[] { "V02_Baseline" }));

            Assert.That(withDuplicateObserved.Passed, Is.False);
            Assert.That(withDuplicateObserved.Duplicates, Does.Contain("observed:V01_Gate"));

            Assert.That(withDuplicateRequired.Passed, Is.False);
            Assert.That(withDuplicateRequired.Duplicates, Does.Contain("required:V01_Gate"));

            Assert.That(withEmptyRequired.Passed, Is.False);
            Assert.That(withEmptyRequired.ZeroExecuted, Is.True);
        });
    }

    [TestCase("1", true)]
    [TestCase("true", true)]
    [TestCase("TRUE", true)]
    [TestCase("yes", true)]
    [TestCase("0", false)]
    [TestCase("false", false)]
    [TestCase("no", false)]
    [TestCase("NO", false)]
    [TestCase("", false)]
    [TestCase("   ", false)]
    [TestCase("on", true)]
    [TestCase("strict", true)]
    [TestCase("invalid-value", true)]
    public void V01_StrictGateFlagParser_HandlesExpectedValues(string raw, bool expected)
    {
        Assert.That(IntegrationGateEvaluator.IsStrictGateEnabled(raw), Is.EqualTo(expected));
    }
}
