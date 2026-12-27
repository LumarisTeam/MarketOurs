namespace MarketOurs.Test.Integration;

/// <summary>
/// 集成测试环境初始化失败原因分类（明确区分 Docker 不可用、数据库迁移失败、ParadeDB 扩展缺失与 Redis 连接失败）。
/// </summary>
public enum IntegrationSetupFailureKind
{
    None = 0,
    NotInitialized = 1,
    DockerUnavailable = 2,
    DatabaseMigrationFailed = 3,
    RedisUnavailable = 4,
    ParadeDbExtensionMissing = 5
}

/// <summary>
/// 集成测试门禁裁决动作。
/// </summary>
public enum IntegrationGateAction
{
    Allow = 0,
    Ignore = 1,
    Fail = 2
}

/// <summary>
/// 必测用例执行状态（用于 V01 发布门禁校验：缺失、跳过、失败、未知状态、重复或零执行均不得放行）。
/// </summary>
public enum TestExecutionOutcome
{
    Passed = 0,
    Failed = 1,
    Skipped = 2,
    Inconclusive = 3
}

/// <summary>
/// Testcontainers 临时容器镜像、扩展版本与随机端口元数据。
/// </summary>
public sealed record IntegrationContainerMetadata(
    string PostgresImage,
    string RedisImage,
    string PostgresServerVersion,
    string ParadeDbExtensionVersion,
    string RedisServerVersion,
    int PostgresHostPort,
    int RedisHostPort,
    IReadOnlyList<string> AppliedMigrations);

/// <summary>
/// 集成测试环境快照（支持单元测试直接注入，无需破坏本机 Docker）。
/// </summary>
public sealed record IntegrationEnvironmentState(
    bool IsReady,
    IntegrationSetupFailureKind FailureKind,
    string? FailureMessage = null,
    string? FailureExceptionType = null,
    IntegrationContainerMetadata? ContainerMetadata = null)
{
    public static IntegrationEnvironmentState Ready(IntegrationContainerMetadata metadata) =>
        new(true, IntegrationSetupFailureKind.None, null, null, metadata);

    public static IntegrationEnvironmentState DockerUnavailable(string message, string? exceptionType = null) =>
        new(false, IntegrationSetupFailureKind.DockerUnavailable, message, exceptionType, null);

    public static IntegrationEnvironmentState DatabaseMigrationFailed(string message, string? exceptionType = null) =>
        new(false, IntegrationSetupFailureKind.DatabaseMigrationFailed, message, exceptionType, null);

    public static IntegrationEnvironmentState RedisUnavailable(string message, string? exceptionType = null) =>
        new(false, IntegrationSetupFailureKind.RedisUnavailable, message, exceptionType, null);

    public static IntegrationEnvironmentState ParadeDbExtensionMissing(string message, string? exceptionType = null) =>
        new(false, IntegrationSetupFailureKind.ParadeDbExtensionMissing, message, exceptionType, null);

    public static IntegrationEnvironmentState NotInitialized() =>
        new(false, IntegrationSetupFailureKind.NotInitialized, "TestAssemblySetup has not been initialized.", null, null);
}

public sealed record IntegrationGateDecision(
    IntegrationGateAction Action,
    string DiagnosticCode,
    string Message);

public sealed record RequiredTestGateResult(
    bool Passed,
    bool ZeroExecuted,
    IReadOnlyList<string> MissingTests,
    IReadOnlyList<string> SkippedTests,
    IReadOnlyList<string> FailedTests,
    string Summary,
    IReadOnlyList<string>? UnknownOutcomeTests = null,
    IReadOnlyList<string>? DuplicateTests = null)
{
    public IReadOnlyList<string> UnknownTests => UnknownOutcomeTests ?? [];
    public IReadOnlyList<string> Duplicates => DuplicateTests ?? [];
}

/// <summary>
/// M0 / T02 集成测试门禁评估器（fail-closed）：
/// - 保留非发布普通开发运行兼容策略（仅明确已知的 Docker 不可用或未初始化在非严格模式下 Ignore）；
/// - 启用 MARKETOURS_REQUIRE_INTEGRATION=1/true/yes 或任意未知非空值时进入严格门禁（不得静默降级）；
/// - 仅空值、0、false、no 进入明确普通模式；
/// - 数据库迁移失败、Redis 不可用、ParadeDB 扩展缺失在任何模式下都直接 Fail，并产出独立诊断码；
/// - 任何未知枚举值、IsReady 与 FailureKind 矛盾状态、Ready 但缺元数据或元数据版本/端口/迁移非法均直接 Fail。
/// </summary>
public static class IntegrationGateEvaluator
{
    public const string RequireIntegrationEnvVar = "MARKETOURS_REQUIRE_INTEGRATION";

    public static bool IsStrictGateEnabled(string? rawEnvValue = null)
    {
        var value = rawEnvValue ?? Environment.GetEnvironmentVariable(RequireIntegrationEnvVar);
        if (string.IsNullOrWhiteSpace(value))
        {
            return false;
        }

        var normalized = value.Trim();
        if (normalized.Equals("0", StringComparison.OrdinalIgnoreCase) ||
            normalized.Equals("false", StringComparison.OrdinalIgnoreCase) ||
            normalized.Equals("no", StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        if (normalized.Equals("1", StringComparison.OrdinalIgnoreCase) ||
            normalized.Equals("true", StringComparison.OrdinalIgnoreCase) ||
            normalized.Equals("yes", StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        // Fail-closed: 未知非空值不得静默降级为非严格模式
        return true;
    }

    public static IntegrationGateDecision Evaluate(IntegrationEnvironmentState? state, bool requireIntegration)
    {
        if (state is null)
        {
            return new IntegrationGateDecision(
                IntegrationGateAction.Fail,
                "INVALID_STATE_NULL",
                "[INVALID_STATE] Integration environment state is null.");
        }

        if (!Enum.IsDefined(typeof(IntegrationSetupFailureKind), state.FailureKind))
        {
            return new IntegrationGateDecision(
                IntegrationGateAction.Fail,
                "INVALID_STATE_UNKNOWN_FAILURE_KIND",
                $"[INVALID_STATE] Unknown IntegrationSetupFailureKind '{state.FailureKind}' ({(int)state.FailureKind}).");
        }

        // 矛盾状态检查：IsReady 与 FailureKind 必须严格一致
        if (state.IsReady && state.FailureKind != IntegrationSetupFailureKind.None)
        {
            return new IntegrationGateDecision(
                IntegrationGateAction.Fail,
                "INVALID_STATE_CONTRADICTORY",
                $"[INVALID_STATE] Contradictory environment state: IsReady=true but FailureKind={state.FailureKind}.");
        }

        if (!state.IsReady && state.FailureKind == IntegrationSetupFailureKind.None)
        {
            return new IntegrationGateDecision(
                IntegrationGateAction.Fail,
                "INVALID_STATE_CONTRADICTORY",
                "[INVALID_STATE] Contradictory environment state: IsReady=false but FailureKind=None.");
        }

        if (state.IsReady && state.FailureKind == IntegrationSetupFailureKind.None)
        {
            var metadataError = ValidateContainerMetadata(state.ContainerMetadata);
            if (metadataError is not null)
            {
                return metadataError;
            }

            return new IntegrationGateDecision(
                IntegrationGateAction.Allow,
                "INTEGRATION_READY",
                "Integration environment is ready.");
        }

        var detail = string.IsNullOrWhiteSpace(state.FailureMessage)
            ? "No failure details recorded."
            : state.FailureMessage;
        var exceptionSuffix = string.IsNullOrWhiteSpace(state.FailureExceptionType)
            ? string.Empty
            : $" ({state.FailureExceptionType})";

        return state.FailureKind switch
        {
            // 数据库迁移失败始终失败，严禁静默跳过或伪装成 Docker 不可用
            IntegrationSetupFailureKind.DatabaseMigrationFailed => new IntegrationGateDecision(
                IntegrationGateAction.Fail,
                "MIGRATION_FAILED",
                $"[MIGRATION_FAILED] Test database migration failed{exceptionSuffix}: {detail}"),

            // Redis 连接或版本探测失败独立诊断，严禁归类为数据库迁移失败
            IntegrationSetupFailureKind.RedisUnavailable => new IntegrationGateDecision(
                IntegrationGateAction.Fail,
                "REDIS_UNAVAILABLE",
                $"[REDIS_UNAVAILABLE] Ephemeral Redis container check failed{exceptionSuffix}: {detail}"),

            // ParadeDB 扩展未安装或版本未知始终失败
            IntegrationSetupFailureKind.ParadeDbExtensionMissing => new IntegrationGateDecision(
                IntegrationGateAction.Fail,
                "PARADEDB_EXTENSION_MISSING",
                $"[PARADEDB_EXTENSION_MISSING] Required ParadeDB extension (pg_search/paradedb) is missing or invalid{exceptionSuffix}: {detail}"),

            IntegrationSetupFailureKind.DockerUnavailable when requireIntegration => new IntegrationGateDecision(
                IntegrationGateAction.Fail,
                "STRICT_GATE_DOCKER_UNAVAILABLE",
                $"[STRICT_GATE][DOCKER_UNAVAILABLE] {RequireIntegrationEnvVar}=1 is set, but Docker/Testcontainers is unavailable{exceptionSuffix}: {detail}"),

            IntegrationSetupFailureKind.DockerUnavailable => new IntegrationGateDecision(
                IntegrationGateAction.Ignore,
                "DEV_COMPAT_DOCKER_UNAVAILABLE",
                $"[DOCKER_UNAVAILABLE] Docker is not available; integration tests are skipped in development mode (set {RequireIntegrationEnvVar}=1 to enforce strict gate){exceptionSuffix}: {detail}"),

            IntegrationSetupFailureKind.NotInitialized when requireIntegration => new IntegrationGateDecision(
                IntegrationGateAction.Fail,
                "STRICT_GATE_NOT_INITIALIZED",
                $"[STRICT_GATE][NOT_INITIALIZED] {RequireIntegrationEnvVar}=1 is set, but TestAssemblySetup was not initialized."),

            IntegrationSetupFailureKind.NotInitialized => new IntegrationGateDecision(
                IntegrationGateAction.Ignore,
                "DEV_COMPAT_NOT_INITIALIZED",
                $"[NOT_INITIALIZED] Integration environment is not initialized: {detail}"),

            _ => new IntegrationGateDecision(
                IntegrationGateAction.Fail,
                "INVALID_STATE_UNKNOWN_FAILURE_KIND",
                $"[INVALID_STATE] Unhandled IntegrationSetupFailureKind '{state.FailureKind}' ({(int)state.FailureKind}): {detail}")
        };
    }

    public static void Enforce(IntegrationEnvironmentState? state, bool requireIntegration)
    {
        var decision = Evaluate(state, requireIntegration);
        EnforceDecision(decision);
    }

    public static void EnforceDecision(IntegrationGateDecision? decision)
    {
        if (decision is null)
        {
            Assert.Fail("[INVALID_DECISION] Integration gate decision is null.");
            return;
        }

        switch (decision.Action)
        {
            case IntegrationGateAction.Allow:
                return;
            case IntegrationGateAction.Ignore:
                Assert.Ignore(decision.Message);
                return;
            case IntegrationGateAction.Fail:
                Assert.Fail(decision.Message);
                return;
            default:
                Assert.Fail(
                    $"[UNKNOWN_GATE_ACTION] Unsupported IntegrationGateAction '{decision.Action}' ({(int)decision.Action}): {decision.Message}");
                return;
        }
    }

    private static IntegrationGateDecision? ValidateContainerMetadata(IntegrationContainerMetadata? metadata)
    {
        if (metadata is null)
        {
            return new IntegrationGateDecision(
                IntegrationGateAction.Fail,
                "INVALID_METADATA_MISSING",
                "[INVALID_METADATA] Environment marked Ready but ContainerMetadata is null.");
        }

        if (string.IsNullOrWhiteSpace(metadata.PostgresImage) || string.IsNullOrWhiteSpace(metadata.RedisImage))
        {
            return new IntegrationGateDecision(
                IntegrationGateAction.Fail,
                "INVALID_METADATA_IMAGE",
                "[INVALID_METADATA] ContainerMetadata must specify non-empty PostgresImage and RedisImage.");
        }

        if (!IsValidPostgresVersion(metadata.PostgresServerVersion))
        {
            return new IntegrationGateDecision(
                IntegrationGateAction.Fail,
                "INVALID_METADATA_POSTGRES_VERSION",
                $"[INVALID_METADATA] Invalid PostgresServerVersion: '{metadata.PostgresServerVersion}'.");
        }

        if (!IsValidParadeDbVersion(metadata.ParadeDbExtensionVersion))
        {
            return new IntegrationGateDecision(
                IntegrationGateAction.Fail,
                "INVALID_METADATA_PARADEDB_VERSION",
                $"[INVALID_METADATA] Invalid or missing ParadeDbExtensionVersion: '{metadata.ParadeDbExtensionVersion}'.");
        }

        if (!IsValidRedisVersion(metadata.RedisServerVersion))
        {
            return new IntegrationGateDecision(
                IntegrationGateAction.Fail,
                "INVALID_METADATA_REDIS_VERSION",
                $"[INVALID_METADATA] Invalid RedisServerVersion: '{metadata.RedisServerVersion}'.");
        }

        if (metadata.PostgresHostPort is <= 0 or > 65535 || metadata.RedisHostPort is <= 0 or > 65535)
        {
            return new IntegrationGateDecision(
                IntegrationGateAction.Fail,
                "INVALID_METADATA_PORT",
                $"[INVALID_METADATA] Invalid container host ports: Postgres={metadata.PostgresHostPort}, Redis={metadata.RedisHostPort}.");
        }

        if (metadata.AppliedMigrations is null ||
            metadata.AppliedMigrations.Count == 0 ||
            metadata.AppliedMigrations.Any(string.IsNullOrWhiteSpace))
        {
            return new IntegrationGateDecision(
                IntegrationGateAction.Fail,
                "INVALID_METADATA_MIGRATIONS",
                "[INVALID_METADATA] ContainerMetadata.AppliedMigrations must be non-empty and contain valid migration IDs.");
        }

        return null;
    }

    private static bool IsValidPostgresVersion(string? version)
    {
        if (string.IsNullOrWhiteSpace(version) || IsPlaceholderVersion(version))
        {
            return false;
        }

        var trimmed = version.Trim();
        return trimmed.Contains("PostgreSQL", StringComparison.OrdinalIgnoreCase) &&
               trimmed.Any(char.IsDigit);
    }

    private static bool IsValidParadeDbVersion(string? version)
    {
        if (string.IsNullOrWhiteSpace(version) || IsPlaceholderVersion(version))
        {
            return false;
        }

        var entries = version.Split(',', StringSplitOptions.TrimEntries);
        if (entries.Length == 0)
        {
            return false;
        }

        foreach (var entry in entries)
        {
            var parts = entry.Split('=', 2, StringSplitOptions.TrimEntries);
            if (parts.Length != 2)
            {
                return false;
            }

            var extName = parts[0];
            var extVer = parts[1];
            if (!extName.Equals("pg_search", StringComparison.OrdinalIgnoreCase) &&
                !extName.Equals("paradedb", StringComparison.OrdinalIgnoreCase))
            {
                return false;
            }

            if (string.IsNullOrWhiteSpace(extVer) || IsPlaceholderVersion(extVer) || !extVer.Any(char.IsDigit))
            {
                return false;
            }
        }

        return true;
    }

    private static bool IsValidRedisVersion(string? version)
    {
        if (string.IsNullOrWhiteSpace(version) || IsPlaceholderVersion(version))
        {
            return false;
        }

        return Version.TryParse(version.Trim(), out var parsed) && parsed.Major > 0;
    }

    private static bool IsPlaceholderVersion(string value)
    {
        var trimmed = value.Trim();
        return trimmed.Equals("unknown", StringComparison.OrdinalIgnoreCase) ||
               trimmed.Equals("not-installed", StringComparison.OrdinalIgnoreCase) ||
               trimmed.Equals("n/a", StringComparison.OrdinalIgnoreCase) ||
               trimmed.Equals("none", StringComparison.OrdinalIgnoreCase);
    }
}

/// <summary>
/// V01 必测用例执行门禁评估器（fail-closed）：必测测试缺失、跳过、不确定、失败、未知状态、重复或零执行均不能算通过。
/// </summary>
public static class RequiredTestExecutionGate
{
    public static RequiredTestGateResult Evaluate(
        IReadOnlyCollection<string> requiredTests,
        IReadOnlyDictionary<string, TestExecutionOutcome> observedOutcomes)
    {
        if (observedOutcomes is null)
        {
            return new RequiredTestGateResult(
                Passed: false,
                ZeroExecuted: true,
                MissingTests: requiredTests?.ToList() ?? [],
                SkippedTests: [],
                FailedTests: [],
                Summary: "[REQUIRED_GATE_FAILED] Observed outcomes dictionary is null.");
        }

        return Evaluate(requiredTests, observedOutcomes.ToList());
    }

    public static RequiredTestGateResult Evaluate(
        IReadOnlyCollection<string> requiredTests,
        IReadOnlyCollection<KeyValuePair<string, TestExecutionOutcome>> observedOutcomes)
    {
        if (requiredTests is null || requiredTests.Count == 0)
        {
            return new RequiredTestGateResult(
                Passed: false,
                ZeroExecuted: true,
                MissingTests: [],
                SkippedTests: [],
                FailedTests: [],
                Summary: "[REQUIRED_GATE_FAILED] Required test list is empty.");
        }

        if (observedOutcomes is null)
        {
            return new RequiredTestGateResult(
                Passed: false,
                ZeroExecuted: true,
                MissingTests: requiredTests.ToList(),
                SkippedTests: [],
                FailedTests: [],
                Summary: "[REQUIRED_GATE_FAILED] Observed outcomes collection is null.");
        }

        var missing = new List<string>();
        var skipped = new List<string>();
        var failed = new List<string>();
        var unknown = new List<string>();
        var duplicates = new List<string>();

        // 检查必测清单自身是否存在空白项或重复项
        var requiredSet = new HashSet<string>(StringComparer.Ordinal);
        foreach (var req in requiredTests)
        {
            if (string.IsNullOrWhiteSpace(req))
            {
                failed.Add("<empty-required-test-name>");
                continue;
            }

            if (!requiredSet.Add(req))
            {
                duplicates.Add($"required:{req}");
            }
        }

        // 检查观测结果是否存在重复记录或空白键
        var observedMap = new Dictionary<string, TestExecutionOutcome>(StringComparer.Ordinal);
        foreach (var entry in observedOutcomes)
        {
            if (string.IsNullOrWhiteSpace(entry.Key))
            {
                unknown.Add("<empty-observed-test-name>");
                continue;
            }

            if (!observedMap.TryAdd(entry.Key, entry.Value))
            {
                duplicates.Add($"observed:{entry.Key}");
            }
        }

        var executedCount = 0;

        foreach (var testName in requiredSet.OrderBy(x => x, StringComparer.Ordinal))
        {
            if (!observedMap.TryGetValue(testName, out var outcome))
            {
                missing.Add(testName);
                continue;
            }

            switch (outcome)
            {
                case TestExecutionOutcome.Passed:
                    executedCount++;
                    break;
                case TestExecutionOutcome.Skipped:
                case TestExecutionOutcome.Inconclusive:
                    skipped.Add(testName);
                    break;
                case TestExecutionOutcome.Failed:
                    executedCount++;
                    failed.Add(testName);
                    break;
                default:
                    unknown.Add($"{testName}={(int)outcome}");
                    break;
            }
        }

        var zeroExecuted = executedCount == 0;
        var passed = !zeroExecuted &&
                     missing.Count == 0 &&
                     skipped.Count == 0 &&
                     failed.Count == 0 &&
                     unknown.Count == 0 &&
                     duplicates.Count == 0;

        var summary = passed
            ? $"[REQUIRED_GATE_PASSED] All {requiredSet.Count} required tests executed and passed."
            : $"[REQUIRED_GATE_FAILED] zeroExecuted={zeroExecuted}, missing={missing.Count}, skipped={skipped.Count}, failed={failed.Count}, unknown={unknown.Count}, duplicates={duplicates.Count}.";

        return new RequiredTestGateResult(
            Passed: passed,
            ZeroExecuted: zeroExecuted,
            MissingTests: missing,
            SkippedTests: skipped,
            FailedTests: failed,
            Summary: summary,
            UnknownOutcomeTests: unknown,
            DuplicateTests: duplicates);
    }
}
