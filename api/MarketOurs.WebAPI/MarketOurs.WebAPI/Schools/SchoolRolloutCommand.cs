using System.Globalization;
using System.Text.Json;
using MarketOurs.WebAPI.Schools.Rollout;

namespace MarketOurs.WebAPI.Schools;

/// <summary>
/// school-rollout 命令：切换、观察、开校与启用前的只读检查，以及带标记临时副本上的合成演练。
/// 不提供任何改变生产状态的操作；检查通过也只表示可以交由人工决定。数据库必须显式给出并复述名称，不读取 .env 或应用配置。
/// </summary>
public static class SchoolRolloutCommand
{
    private const string Usage = """
        school-rollout template <prepare|cutover|observe|pilot|activate|activated>
        school-rollout check <gate> (--sqlite <file> | --postgres-env <VARIABLE>) --confirm <name> --evidence <manifest.json> --candidate <sha256> [--max-age-hours <1-336>]
        school-rollout rollback (--sqlite <file> | --postgres-env <VARIABLE>) --confirm <name> --target <single|isolated>
        school-rollout rehearse (--sqlite <file> | --postgres-env <VARIABLE>) --confirm <name> --report <new file>
        退出码：0 证据齐备，可交人工决定（rehearse 为演练通过）；2 阻止；3 仅合成通过；1 命令失败
        """;

    public static async Task<int> RunAsync(string[] args, TextWriter output, TimeProvider? clock = null)
    {
        try
        {
            switch (args)
            {
                case ["template", var name]:
                    await output.WriteLineAsync(JsonSerializer.Serialize(RolloutGate.Find(name).Template(), EvidenceManifest.Json));
                    return 0;
                case ["check", var name, .. var rest]:
                {
                    var gate = RolloutGate.Find(name);
                    var values = Parse(rest, "evidence", "candidate", "max-age-hours");
                    var hours = int.Parse(values.GetValueOrDefault("max-age-hours", "168"), NumberStyles.None, CultureInfo.InvariantCulture);
                    if (hours is < 1 or > 336) throw new ArgumentException("--max-age-hours 须在 1 到 336 之间");
                    var (path, candidate) = (Required(values, "evidence"), Required(values, "candidate"));
                    var manifest = JsonSerializer.Deserialize<EvidenceManifest>(await File.ReadAllTextAsync(path), EvidenceManifest.Json) ?? throw new ArgumentException("证据清单为空");
                    var database = Database(values, readOnly: true);
                    var now = (clock ?? TimeProvider.System).GetUtcNow();
                    var facts = await RolloutFacts.CollectAsync(gate, database, manifest, now);
                    var report = RolloutEvaluator.Evaluate(gate, manifest, Path.GetDirectoryName(Path.GetFullPath(path))!, database.Name, candidate, TimeSpan.FromHours(hours), now, facts);
                    await output.WriteLineAsync(JsonSerializer.Serialize(report, EvidenceManifest.Json));
                    return report.Verdict switch
                    {
                        RolloutVerdict.READY_FOR_HUMAN_DECISION => 0, RolloutVerdict.SYNTHETIC_ONLY_PENDING_REAL_ENVIRONMENT => 3, _ => 2
                    };
                }
                case ["rollback", .. var rest]:
                {
                    var values = Parse(rest, "target");
                    var checks = await RolloutFacts.RollbackAsync(Database(values, readOnly: true), Required(values, "target"));
                    var allowed = checks.All(c => c.State == CheckState.PASSED);
                    await output.WriteLineAsync(JsonSerializer.Serialize(new { target = values["target"], allowed, execution = CheckState.PENDING_APPROVAL, checks }, EvidenceManifest.Json));
                    return allowed ? 0 : 2;
                }
                case ["rehearse", .. var rest]:
                {
                    var values = Parse(rest, "report");
                    var file = Path.GetFullPath(Required(values, "report"));
                    if (File.Exists(file)) throw new ArgumentException("报告文件已存在");
                    var report = await SchoolRehearsal.RunAsync(Database(values, readOnly: false), output);
                    await File.WriteAllTextAsync(file, JsonSerializer.Serialize(report, EvidenceManifest.Json));
                    await output.WriteLineAsync($"{(report.Passed ? "passed" : "FAILED")}: {file}");
                    return report.Passed ? 0 : 2;
                }
                default:
                    throw new ArgumentException(Usage);
            }
        }
        catch (Exception ex)
        {
            // 只输出类型与消息；连接串不会出现在消息中。
            await output.WriteLineAsync($"FAILED {ex.GetType().Name}: {ex.Message}");
            return 1;
        }
    }

    private static RolloutDatabase Database(Dictionary<string, string> values, bool readOnly) =>
        RolloutDatabase.Open(values.GetValueOrDefault("sqlite"), values.GetValueOrDefault("postgres-env"), values.GetValueOrDefault("confirm"), readOnly);

    private static string Required(Dictionary<string, string> values, string name) => values.GetValueOrDefault(name) ?? throw new ArgumentException($"--{name} 必填");

    private static Dictionary<string, string> Parse(string[] args, params string[] names)
    {
        if (args.Length % 2 != 0) throw new ArgumentException(Usage);
        var values = new Dictionary<string, string>();
        for (var i = 0; i < args.Length; i += 2)
            if (!args[i].StartsWith("--") || !names.Append("sqlite").Append("postgres-env").Append("confirm").Contains(args[i][2..]) || !values.TryAdd(args[i][2..], args[i + 1]))
                throw new ArgumentException(Usage);
        return values;
    }
}
