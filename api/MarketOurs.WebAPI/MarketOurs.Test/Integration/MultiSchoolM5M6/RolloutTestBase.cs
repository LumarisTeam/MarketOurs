using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Nodes;
using MarketOurs.DataAPI.Services.Schools;
using MarketOurs.Test.Integration.MultiSchoolM1;
using MarketOurs.Test.Integration.MultiSchoolM2;
using MarketOurs.Test.Integration.MultiSchoolM3;
using MarketOurs.Test.MultiSchool;
using MarketOurs.WebAPI.Schools;
using MarketOurs.WebAPI.Schools.Rollout;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Npgsql;

namespace MarketOurs.Test.Integration.MultiSchoolM5M6;

/// <summary>命令行目标：SQLite 文件，或经临时环境变量传递的测试容器数据库。</summary>
public sealed class CommandTarget : IDisposable
{
    private readonly string? _variable;
    public string Name { get; }
    public string[] Args { get; }

    public CommandTarget(Provider provider, string connection)
    {
        if (provider == Provider.Sqlite)
        {
            var file = new SqliteConnectionStringBuilder(connection).DataSource;
            Name = Path.GetFileName(file);
            Args = ["--sqlite", file, "--confirm", Name];
            return;
        }

        _variable = "MARKETOURS_SYNTHETIC_" + Guid.NewGuid().ToString("N");
        Environment.SetEnvironmentVariable(_variable, connection);
        Name = new NpgsqlConnectionStringBuilder(connection).Database!;
        Args = ["--postgres-env", _variable, "--confirm", Name];
    }

    public async Task<(int Code, string Output)> MigrateAsync(string command, params string[] args)
    {
        var output = new StringWriter();
        return (await SchoolMigrateCommand.RunAsync([command, .. Args, .. args], output), output.ToString());
    }

    public async Task<(int Code, string Output)> RolloutAsync(string[] command, params string[] args)
    {
        var output = new StringWriter();
        return (await SchoolRolloutCommand.RunAsync([.. command, .. Args, .. args], output), output.ToString());
    }

    /// <summary>结束测试容器内本用例自有数据库的全部会话，相当于停止旧实例。EF 的连接池不受 ClearAllPools 控制。</summary>
    public static async Task StopInstancesAsync(SchoolDatabase database)
    {
        if (database.Provider == Provider.Sqlite) return;
        await using var connection = new NpgsqlConnection(TestAssemblySetup.DbConnectionString);
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand("SELECT pg_terminate_backend(pid) FROM pg_stat_activity WHERE datname = @name AND pid <> pg_backend_pid()", connection);
        command.Parameters.AddWithValue("name", new NpgsqlConnectionStringBuilder(database.ConnectionString).Database!);
        await command.ExecuteNonQueryAsync();
        NpgsqlConnection.ClearAllPools();
    }

    public void Dispose()
    {
        if (_variable != null) Environment.SetEnvironmentVariable(_variable, null);
    }
}

/// <summary>
/// 发布门禁用例的共同宿主：合成旧库经真实迁移命令升级为仅有 xauat 的新架构，再在其上运行真实 Kestrel、Redis 与事件消费者。
/// 清单中的“Production/Real”只用于验证判定逻辑，全部写在临时目录，不代表任何真实证据或签收。
/// </summary>
public abstract class RolloutTestBase(Provider provider) : BusinessTestBase(provider)
{
    protected const string Admin = SyntheticLegacyBaseline.UserAdminId;
    protected const string Member = SyntheticLegacyBaseline.UserA1Id;
    protected static readonly string Candidate = new('a', 64);
    protected static readonly string RollbackVersion = new('b', 64);

    protected bool CreationLocked;
    private string _directory = null!;

    [SetUp]
    public void CreateEvidenceDirectory() => _directory = Directory.CreateTempSubdirectory("marketours-m5m6-evidence-").FullName;

    [TearDown]
    public void DeleteEvidenceDirectory() => Directory.Delete(_directory, recursive: true);

    protected override void Configure(IServiceCollection services)
    {
        base.Configure(services);
        if (CreationLocked) services.Replace(ServiceDescriptor.Singleton(new SchoolCreationGate(null)));
    }

    protected override async Task<SchoolDatabase?> CreateDatabaseAsync() => await UpgradeAsync(Provider);

    protected static async Task<SchoolDatabase> UpgradeAsync(Provider provider, Func<SchoolDatabase, Task>? history = null)
    {
        var database = await SchoolDatabase.CreateLegacyAsync(provider);
        if (history != null) await history(database);
        using var target = new CommandTarget(provider, database.ConnectionString);
        foreach (var (command, args) in new (string, string[])[]
                 {
                     ("expand", []), ("backfill", ["--batch", "cutover"]), ("reconcile", ["--batch", "cutover"]), ("tighten", []),
                     ("grant-platform-admins", ["--reviewer", "synthetic", "--platform-admins", Admin])
                 })
        {
            var (code, output) = await target.MigrateAsync(command, args);
            Assert.That(code, Is.Zero, output);
        }

        await database.ExecuteAsync("UPDATE \"users\" SET \"Email\" = \"id\" || '@synthetic.invalid' WHERE \"Email\" LIKE '%example.invalid'");
        return database;
    }

    protected CommandTarget Target() => new(Provider, Host.Database.ConnectionString);

    protected static Dictionary<string, string> CutoverParameters() => new() { ["platformAdmins"] = Admin, ["rollbackVersion"] = RollbackVersion };

    /// <summary>填写完整的清单。Synthetic 只登记合成证据，签收保持待办；Production 仅用于判定逻辑。</summary>
    protected async Task<JsonObject> ManifestAsync(SchoolDatabase database, string gate, string environment, Dictionary<string, string> parameters)
    {
        await database.ExecuteAsync(environment == "Synthetic"
            ? $"CREATE TABLE IF NOT EXISTS \"{RolloutDatabase.MarkerTable}\" (\"Token\" TEXT NOT NULL)"
            : $"DROP TABLE IF EXISTS \"{RolloutDatabase.MarkerTable}\"");
        using var target = new CommandTarget(Provider, database.ConnectionString);
        var output = new StringWriter();
        Assert.That(await SchoolRolloutCommand.RunAsync(["template", gate], output), Is.Zero);
        var manifest = JsonNode.Parse(output.ToString())!.AsObject();
        (manifest["environment"], manifest["database"], manifest["candidateDigest"]) = (environment, target.Name, Candidate);
        foreach (var (name, value) in parameters) manifest["parameters"]![name] = value;
        var now = DateTimeOffset.UtcNow.AddMinutes(-5);
        if (gate != "prepare")
            manifest["instances"] = new JsonArray(new[] { "api", "worker" }.Select(kind => (JsonNode)new JsonObject { ["name"] = kind + "-1", ["kind"] = kind, ["digest"] = Candidate, ["observedAt"] = now }).ToArray());
        foreach (var item in manifest["evidence"]!.AsArray())
        {
            var id = item!["id"]!.GetValue<string>();
            var content = System.Text.Encoding.UTF8.GetBytes($"synthetic record for {gate}/{id}");
            await File.WriteAllBytesAsync(Path.Combine(_directory, id + ".txt"), content);
            (item["result"], item["source"], item["performedAt"], item["candidateDigest"], item["artifact"], item["sha256"]) =
                ("Passed", environment == "Synthetic" ? "Synthetic" : "Real", now, Candidate, id + ".txt", Convert.ToHexStringLower(SHA256.HashData(content)));
        }

        if (environment == "Production")
            foreach (var approval in manifest["approvals"]!.AsArray())
                (approval!["decision"], approval["signedBy"], approval["signedAt"], approval["candidateDigest"], approval["reference"]) =
                    ("Approved", "logic-check-only", now.AddMinutes(1), Candidate, "logic-check-only");
        return manifest;
    }

    protected Task<JsonObject> ManifestAsync(string gate, string environment, Dictionary<string, string> parameters) => ManifestAsync(Host.Database, gate, environment, parameters);

    protected async Task<(int Code, List<string> Failed, JsonNode Report)> CheckAsync(SchoolDatabase database, string gate, JsonNode manifest)
    {
        var path = Path.Combine(_directory, "manifest.json");
        await File.WriteAllTextAsync(path, manifest.ToJsonString());
        using var target = new CommandTarget(Provider, database.ConnectionString);
        var (code, output) = await target.RolloutAsync(["check", gate], "--evidence", path, "--candidate", Candidate);
        if (code == 1) throw new AssertionException(output);
        var report = JsonNode.Parse(output)!;
        return (code, report["checks"]!.AsArray().Where(c => c!["state"]!.GetValue<string>() == "FAILED").Select(c => c!["id"]!.GetValue<string>()).ToList(), report);
    }

    protected Task<(int Code, List<string> Failed, JsonNode Report)> CheckAsync(string gate, JsonNode manifest) => CheckAsync(Host.Database, gate, manifest);

    protected static JsonNode Item(JsonObject manifest, string id) => manifest["evidence"]!.AsArray().Single(e => e!["id"]!.GetValue<string>() == id)!;
    protected static JsonNode Approval(JsonObject manifest, string role) => manifest["approvals"]!.AsArray().Single(e => e!["role"]!.GetValue<string>() == role)!;
    protected static List<string> States(JsonNode report, string state) => report["checks"]!.AsArray().Where(c => c!["state"]!.GetValue<string>() == state).Select(c => c!["id"]!.GetValue<string>()).ToList();

    /// <summary>消费到没有待处理事件为止；失败事件保持原状。</summary>
    protected async Task DrainAsync()
    {
        for (var i = 0; i < 20 && await CountAsync("\"school_events\" WHERE \"Status\" IN ('Pending', 'Processing')") > 0; i++)
        {
            await Host.Database.ExecuteAsync("UPDATE \"school_events\" SET \"NextAttemptAt\" = NULL WHERE \"Status\" = 'Pending'");
            await RunEventsAsync();
        }

        Assert.That(await CountAsync("\"school_events\" WHERE \"Status\" IN ('Pending', 'Processing')"), Is.Zero);
    }

    // ---- 第二校：资料全部由参数生成，不含任何真实学校。 ----

    protected sealed record Pilot(string Id, string Slug, string Name, string Principal, int Limit)
    {
        public string Path => "/v2/platform/schools/" + Id;
        public string Root => "/v2/s/" + Slug;
    }

    protected string Platform = null!;

    protected async Task<Pilot> CreateDraftAsync()
    {
        Platform = await Host.PlatformAsync(Admin);
        var suffix = Guid.NewGuid().ToString("N")[..10];
        var (name, slug) = ("参数化校区 " + suffix, "campus-" + suffix);
        var created = await Host.PostAsync("/v2/platform/schools", new { name, slug, template = "campus-v1", readPolicy = "MembersOnly", joinPolicy = "Invite" }, Platform, "create-" + suffix);
        Assert.That((created.Status, created.Data["status"]!.GetValue<string>()), Is.EqualTo((201, "Draft")), created.Text);
        var pilot = new Pilot(created.Str("id")!, slug, name, $"principal-{suffix}@campus.localhost", 50);
        await ConfigureAsync(Platform, pilot.Id, new JsonObject { ["memberLimit"] = pilot.Limit });
        return pilot;
    }

    protected async Task<Reply> InitializeAsync(Pilot pilot) => await Host.PostAsync(pilot.Path + "/initialize",
        new { template = "campus-v1", expectedVersion = await VersionAsync(pilot) }, Platform, Guid.NewGuid().ToString("N"));

    protected async Task<int> VersionAsync(Pilot pilot) => (await Host.GetAsync(pilot.Path, Platform)).Data["version"]!.GetValue<int>();

    protected async Task<Reply> AcceptAsync(Pilot pilot, string inviteCode, string email)
    {
        var started = await Host.PostAsync(pilot.Root + "/admin-invitations/send-code", new { inviteCode, email });
        return started.Status != 200 ? started : await Host.PostAsync(pilot.Root + "/admin-invitations/accept",
            new { flowId = started.Str("flowId"), inviteCode, email, code = Host.Delivery.LastCode(email), name = "负责人", password = AccountTestHost.Password });
    }

    protected async Task<string> InvitePrincipalAsync(Pilot pilot)
    {
        var reply = await Host.PostAsync(pilot.Path + "/admin-invitations", new { email = pilot.Principal, expiresAt = DateTime.UtcNow.AddDays(3) }, Platform, Guid.NewGuid().ToString("N"));
        Assert.That(reply.Status, Is.EqualTo(200), reply.Text);
        return Host.Delivery.LastInvite(pilot.Principal);
    }

    /// <summary>创建、初始化并由指定负责人接任，仍为 Draft。</summary>
    protected async Task<Pilot> ReadyDraftAsync()
    {
        var pilot = await CreateDraftAsync();
        Assert.That((await InitializeAsync(pilot)).Str("status"), Is.EqualTo("Ready"));
        var accepted = await AcceptAsync(pilot, await InvitePrincipalAsync(pilot), pilot.Principal);
        Assert.That((accepted.Status, accepted.Str("role")), Is.EqualTo((200, "SchoolAdmin")), accepted.Text);
        return pilot;
    }

    protected async Task<Pilot> OpenPilotAsync()
    {
        var pilot = await ReadyDraftAsync();
        Assert.That((await TransitionAsync(Platform, pilot.Id, "pilot", "synthetic-acceptance")).Str("status"), Is.EqualTo("Pilot"));
        return pilot;
    }

    protected async Task<string> LoginAsync(Pilot pilot, string email, string device = "Web")
    {
        var reply = await Host.PostAsync(pilot.Root + "/Auth/login", new { account = email, password = AccountTestHost.Password, deviceType = device });
        Assert.That((reply.Status, reply.Str("status")), Is.EqualTo((200, "Authenticated")), reply.Text);
        return reply.Tokens.Access;
    }

    /// <summary>由校管理员发放一次性邀请，新用户注册并入校。</summary>
    protected async Task<string> JoinAsync(Pilot pilot, string principal, string email)
    {
        var invite = await Host.PostAsync(pilot.Root + "/invitations", new { maxUses = 1, validDays = 1 }, principal);
        Assert.That(invite.Status, Is.EqualTo(200), invite.Text);
        var joined = await Host.ConfirmAsync(pilot.Slug, await Host.RegisterTicketAsync(pilot.Slug, email), invite.Str("code"));
        Assert.That(joined.Status, Is.EqualTo(200), joined.Text);
        return joined.Tokens.Access;
    }

    protected static Dictionary<string, string> PilotParameters(Pilot pilot) => new()
    {
        ["schoolName"] = pilot.Name, ["schoolSlug"] = pilot.Slug, ["principalEmail"] = pilot.Principal, ["memberLimit"] = pilot.Limit.ToString(),
        ["pilotStart"] = DateTimeOffset.UtcNow.AddHours(-1).ToString("O"), ["pilotEnd"] = DateTimeOffset.UtcNow.AddDays(14).ToString("O"), ["supportChannel"] = "参数化支持渠道"
    };

    protected async Task<Dictionary<string, string>> ActivationParametersAsync(Pilot pilot)
    {
        var school = await Host.GetAsync(pilot.Path, Platform);
        var parameters = PilotParameters(pilot);
        foreach (var (name, value) in new[]
                 {
                     ("readPolicy", school.Str("readPolicy")!), ("joinPolicy", school.Str("joinPolicy")!), ("policyVersion", school.Data["policyVersion"]!.GetValue<int>().ToString()),
                     ("incidentOwner", "参数化处置人"), ("supportWindow", "参数化窗口"), ("rollbackVersion", RollbackVersion), ("legacyRequestCount", "0"), ("legacyFieldCleanup", "separate-review")
                 })
            parameters[name] = value;
        return parameters;
    }
}
