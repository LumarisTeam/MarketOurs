using System.Collections.Concurrent;
using System.Diagnostics;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using MarketOurs.Data;
using MarketOurs.Data.Schools;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using ParadeDB.EntityFrameworkCore.Extensions;
using StackExchange.Redis;

namespace MarketOurs.Test.Integration;

/// <summary>
/// 以独立进程启动真实的 Program（Kestrel + JwtBearer + 全部中间件）。
/// 环境变量从空集开始，工作目录是全新临时目录，因此不会读到任何真实 .env、密钥或数据库；
/// 数据库与 Redis 只使用本测试程序集的临时容器。
/// </summary>
internal sealed class FullPlanFindingAppHost : IAsyncDisposable
{
    private readonly Process _process;
    private readonly ConcurrentQueue<string> _output = new();
    private readonly TaskCompletionSource<Uri> _listening = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private readonly IConnectionMultiplexer _redis;
    private readonly string _dbConnection;

    public string WorkDir { get; }
    public string PrivateKeyPath => Path.Combine(WorkDir, "jwt", "private.pem");
    public HttpClient Http { get; private set; } = null!;

    private FullPlanFindingAppHost(Process process, string workDir, string dbConnection)
    {
        _process = process;
        WorkDir = workDir;
        _dbConnection = dbConnection;
        _redis = ConnectionMultiplexer.Connect(TestAssemblySetup.RedisConnectionString!);
    }

    public static async Task<FullPlanFindingAppHost> StartAsync(IReadOnlyDictionary<string, string> settings)
    {
        var database = "fullplan_" + Guid.NewGuid().ToString("N");
        await using (var admin = new NpgsqlConnection(TestAssemblySetup.DbConnectionString))
        {
            await admin.OpenAsync();
            await using var create = admin.CreateCommand();
            create.CommandText = $"CREATE DATABASE {database}";
            await create.ExecuteNonQueryAsync();
        }

        var connection = new NpgsqlConnectionStringBuilder(TestAssemblySetup.DbConnectionString)
            { Database = database, IncludeErrorDetail = false }.ConnectionString;
        var workDir = Directory.CreateTempSubdirectory("marketours-fullplan-").FullName;

        // .../MarketOurs.Test/bin/{Configuration}/{Tfm} → .../MarketOurs.WebAPI/bin/{Configuration}/{Tfm}
        var testDir = new DirectoryInfo(TestContext.CurrentContext.TestDirectory);
        var app = Path.Combine(testDir.Parent!.Parent!.Parent!.Parent!.FullName, "MarketOurs.WebAPI", "bin",
            testDir.Parent.Name, testDir.Name, "MarketOurs.WebAPI.dll");
        Assert.That(File.Exists(app), Is.True, app);

        var start = new ProcessStartInfo("dotnet")
        {
            WorkingDirectory = workDir,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            StandardOutputEncoding = Encoding.UTF8,
            StandardErrorEncoding = Encoding.UTF8
        };
        start.ArgumentList.Add(app);
        var path = Environment.GetEnvironmentVariable("PATH");
        var dotnetRoot = Environment.GetEnvironmentVariable("DOTNET_ROOT");
        start.Environment.Clear();
        start.Environment["PATH"] = path;
        if (dotnetRoot != null) start.Environment["DOTNET_ROOT"] = dotnetRoot;
        start.Environment["HOME"] = workDir;
        start.Environment["LANG"] = "en_US.UTF-8";
        start.Environment["ASPNETCORE_ENVIRONMENT"] = "Production";
        start.Environment["ASPNETCORE_URLS"] = "http://127.0.0.1:0";
        start.Environment["SQL"] = connection;
        start.Environment["REDIS"] = TestAssemblySetup.RedisConnectionString;
        start.Environment["STORAGE_PROVIDER"] = "Local";
        start.Environment["JWT_RSA_PRIVATE_KEY_PATH"] = Path.Combine(workDir, "jwt", "private.pem");
        start.Environment["JWT_RSA_PUBLIC_KEY_PATH"] = Path.Combine(workDir, "jwt", "public.pem");
        foreach (var (key, value) in settings) start.Environment[key] = value;

        var host = new FullPlanFindingAppHost(new Process { StartInfo = start }, workDir, connection);
        host._process.OutputDataReceived += (_, e) => host.OnLine(e.Data);
        host._process.ErrorDataReceived += (_, e) => host.OnLine(e.Data);
        host._process.Start();
        host._process.BeginOutputReadLine();
        host._process.BeginErrorReadLine();
        try
        {
            var address = await host._listening.Task.WaitAsync(TimeSpan.FromSeconds(90));
            host.Http = new HttpClient(new HttpClientHandler { AllowAutoRedirect = false, UseProxy = false })
                { BaseAddress = address, Timeout = TimeSpan.FromSeconds(30) };
            return host;
        }
        catch
        {
            var tail = string.Join('\n', host._output.TakeLast(40));
            await host.DisposeAsync();
            Assert.Fail("Isolated application did not start:\n" + tail);
            throw;
        }
    }

    private void OnLine(string? line)
    {
        if (line == null) return;
        _output.Enqueue(line);
        var match = Regex.Match(line, @"Now listening on: (http://127\.0\.0\.1:\d+)");
        if (match.Success) _listening.TrySetResult(new Uri(match.Groups[1].Value));
    }

    public MarketContext CreateContext() => new MarketContext(new DbContextOptionsBuilder<MarketContext>()
        .UseNpgsql(_dbConnection, o => o.UseParadeDb()).Options).Bind(SchoolContext.LegacyXauat);

    /// <summary>应用全部日志出口：标准输出/错误、滚动文件与 SQLite 日志库。</summary>
    public string AllLogs()
    {
        var text = new StringBuilder(string.Join('\n', _output));
        var logs = Path.Combine(WorkDir, "logs");
        if (Directory.Exists(logs))
            foreach (var file in Directory.EnumerateFiles(logs))
            {
                using var stream = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
                using var reader = new StreamReader(stream, Encoding.UTF8);
                text.Append('\n').Append(reader.ReadToEnd());
            }

        return text.ToString();
    }

    /// <summary>经真实 /Auth/refresh 由应用进程自身签发访问令牌。</summary>
    public async Task<string> SignInAsync(string userId)
    {
        // 升级前格式：值只含账号，设备写在令牌后缀；应用据此仅换发 xauat 会话。
        var refresh = "synthetic-" + Guid.NewGuid().ToString("N") + "_Web";
        await _redis.GetDatabase().StringSetAsync($"refresh_token:{refresh}", userId, TimeSpan.FromMinutes(5));
        using var response = await Http.PostAsJsonAsync("/Auth/refresh", new { refreshToken = refresh, deviceType = "Web" });
        var body = await response.Content.ReadAsStringAsync();
        Assert.That(response.IsSuccessStatusCode, Is.True, body);
        return JsonNode.Parse(body)!["data"]!["accessToken"]!.GetValue<string>();
    }

    public async Task<(int Status, JsonNode? Json)> SendAsync(HttpMethod method, string path, string? token, object? body = null)
    {
        using var request = new HttpRequestMessage(method, path);
        if (token != null) request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        if (body != null) request.Content = JsonContent.Create(body);
        using var response = await Http.SendAsync(request);
        var text = await response.Content.ReadAsStringAsync();
        return ((int)response.StatusCode, string.IsNullOrWhiteSpace(text) ? null : JsonNode.Parse(text));
    }

    public async ValueTask DisposeAsync()
    {
        try
        {
            if (!_process.HasExited) _process.Kill(entireProcessTree: true);
            await _process.WaitForExitAsync();
        }
        catch (InvalidOperationException) { /* never started */ }
        _process.Dispose();
        Http?.Dispose();
        await _redis.DisposeAsync();
        NpgsqlConnection.ClearAllPools();
        Directory.Delete(WorkDir, recursive: true);
    }
}
