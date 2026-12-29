using System.Net;
using Amazon.S3;
using Amazon.S3.Model;
using MarketOurs.Data.Schools;
using MarketOurs.DataAPI.Configs;
using MarketOurs.DataAPI.Exceptions;
using Microsoft.AspNetCore.Hosting;

namespace MarketOurs.DataAPI.Services.Storage;

/// <summary>私有存储部署配置。未明确配置时不启用，不会退回公开存储。</summary>
public sealed class PrivateStorageConfig
{
    /// <summary>Local 或 S3；其他取值与空值都视为未启用。</summary>
    public string Provider { get; init; } = "";

    /// <summary>本地私有目录，须在 Web 根目录之外。</summary>
    public string? LocalPath { get; init; }

    /// <summary>私有桶，须与公开桶不同且关闭匿名读取。</summary>
    public string? Bucket { get; init; }

    public static PrivateStorageConfig FromEnvironment() => new()
    {
        Provider = Read("PRIVATE_STORAGE_PROVIDER") ?? "",
        LocalPath = Read("PRIVATE_STORAGE_PATH"),
        Bucket = Read("S3_PRIVATE_BUCKET")
    };

    private static string? Read(string name) => Environment.GetEnvironmentVariable(name, EnvironmentVariableTarget.Process) is { Length: > 0 } value ? value : null;
}

/// <summary>私有对象存储。只按服务端生成的键读写，从不返回可直接访问的地址。</summary>
public interface IPrivateObjectStore
{
    Task SaveAsync(string key, Stream content, string contentType, CancellationToken ct = default);

    /// <summary>对象不存在时返回空。</summary>
    Task<Stream?> OpenAsync(string key, CancellationToken ct = default);

    /// <summary>删除后确认不存在时返回 true，可重复执行。</summary>
    Task<bool> DeleteAsync(string key, CancellationToken ct = default);

    /// <summary>以匿名身份尝试直接读取该对象；返回空表示已确认不可直达，否则为原因。</summary>
    Task<string?> FindPublicExposureAsync(string key, CancellationToken ct = default);

    /// <summary>生成客户端直传 PUT 预签名地址；不支持直传的存储返回 null。</summary>
    Task<string?> TryCreatePresignedPutUrlAsync(string key, string contentType, TimeSpan expires, CancellationToken ct = default) =>
        Task.FromResult<string?>(null);
}

internal static class PrivateObjectKey
{
    /// <summary>键只允许 schools/{SchoolId}/ 前缀下的普通路径段。</summary>
    public static string Require(string key)
    {
        var parts = key.Split('/');
        if (parts.Length < 3 || parts[0] != "schools" || parts.Any(p => p.Length == 0 || p.StartsWith('.') || p.Any(c => !char.IsAsciiLetterOrDigit(c) && c is not ('_' or '-' or '.'))))
            throw new ArgumentException("非法的私有对象键", nameof(key));
        return key;
    }
}

public sealed class LocalPrivateObjectStore : IPrivateObjectStore
{
    private readonly string _root;
    private readonly string? _webRoot;

    public LocalPrivateObjectStore(PrivateStorageConfig config, IWebHostEnvironment environment)
    {
        _root = Path.GetFullPath(config.LocalPath ?? Path.Combine(environment.ContentRootPath, "private-storage"));
        _webRoot = Path.GetFullPath(string.IsNullOrEmpty(environment.WebRootPath) ? Path.Combine(environment.ContentRootPath, "wwwroot") : environment.WebRootPath);
    }

    private string Resolve(string key) => Path.Combine(_root, PrivateObjectKey.Require(key).Replace('/', Path.DirectorySeparatorChar));

    public async Task SaveAsync(string key, Stream content, string contentType, CancellationToken ct = default)
    {
        var path = Resolve(key);
        if (Exposed(path)) throw new InvalidOperationException("私有存储目录位于 Web 根目录内，拒绝写入");
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        await using var file = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None, 81920, useAsync: true);
        await content.CopyToAsync(file, ct);
    }

    public Task<Stream?> OpenAsync(string key, CancellationToken ct = default)
    {
        try
        {
            return Task.FromResult<Stream?>(new FileStream(Resolve(key), FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete, 81920, useAsync: true));
        }
        catch (Exception ex) when (ex is FileNotFoundException or DirectoryNotFoundException)
        {
            return Task.FromResult<Stream?>(null);
        }
    }

    public Task<bool> DeleteAsync(string key, CancellationToken ct = default)
    {
        var path = Resolve(key);
        if (File.Exists(path)) File.Delete(path);
        return Task.FromResult(!File.Exists(path));
    }

    public Task<string?> FindPublicExposureAsync(string key, CancellationToken ct = default) =>
        Task.FromResult(Exposed(Resolve(key)) ? "本地私有目录位于 Web 根目录内" : null);

    // 目录链接也按真实位置判断，避免把 wwwroot 下的目录链接到私有目录外。
    private bool Exposed(string path) => IsInside(path, _webRoot!) || IsInside(Real(_root), Real(_webRoot!));

    private static bool IsInside(string path, string folder) =>
        (path + Path.DirectorySeparatorChar).StartsWith(folder.TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase);

    private static string Real(string folder)
    {
        var directory = new DirectoryInfo(folder);
        return directory.Exists ? directory.ResolveLinkTarget(returnFinalTarget: true)?.FullName ?? directory.FullName : directory.FullName;
    }
}

/// <summary>使用独立的 S3 兼容私有桶。对象不设置任何公开权限，读取全部经由应用代理。</summary>
public sealed class S3PrivateObjectStore(IAmazonS3 client, S3StorageConfig publicConfig, PrivateStorageConfig config, IHttpClientFactory http) : IPrivateObjectStore
{
    private string Bucket => config.Bucket is { Length: > 0 } bucket && bucket != publicConfig.BucketName
        ? bucket
        : throw new InvalidOperationException("私有桶未配置或与公开桶相同");

    public async Task SaveAsync(string key, Stream content, string contentType, CancellationToken ct = default) =>
        await client.PutObjectAsync(new PutObjectRequest
        {
            BucketName = Bucket, Key = PrivateObjectKey.Require(key), InputStream = content, ContentType = contentType, AutoCloseStream = false,
            Headers = { CacheControl = "private, no-store" }
        }, ct);

    public async Task<Stream?> OpenAsync(string key, CancellationToken ct = default)
    {
        try
        {
            return (await client.GetObjectAsync(new GetObjectRequest { BucketName = Bucket, Key = PrivateObjectKey.Require(key) }, ct)).ResponseStream;
        }
        catch (AmazonS3Exception ex) when (ex.StatusCode == HttpStatusCode.NotFound)
        {
            return null;
        }
    }

    public async Task<bool> DeleteAsync(string key, CancellationToken ct = default) =>
        (int)(await client.DeleteObjectAsync(new DeleteObjectRequest { BucketName = Bucket, Key = PrivateObjectKey.Require(key) }, ct)).HttpStatusCode is >= 200 and < 300;

    public async Task<string?> TryCreatePresignedPutUrlAsync(string key, string contentType, TimeSpan expires, CancellationToken ct = default)
    {
        var url = await client.GetPreSignedURLAsync(new GetPreSignedUrlRequest
        {
            BucketName = Bucket,
            Key = PrivateObjectKey.Require(key),
            Verb = HttpVerb.PUT,
            ContentType = contentType,
            Expires = DateTime.UtcNow.Add(expires)
        });
        return url;
    }

    public async Task<string?> FindPublicExposureAsync(string key, CancellationToken ct = default)
    {
        using var anonymous = http.CreateClient(nameof(S3PrivateObjectStore));
        foreach (var url in DirectUrls(PrivateObjectKey.Require(key)))
        {
            using var response = await anonymous.GetAsync(url, HttpCompletionOption.ResponseHeadersRead, ct);
            // 只有明确拒绝才算私有；重定向、成功和服务错误都不能证明。
            if (response.StatusCode is not (HttpStatusCode.Forbidden or HttpStatusCode.Unauthorized or HttpStatusCode.NotFound))
                return $"匿名直链返回 {(int)response.StatusCode}";
        }

        return null;
    }

    private IEnumerable<string> DirectUrls(string key)
    {
        yield return string.IsNullOrWhiteSpace(publicConfig.Endpoint)
            ? $"https://{Bucket}.s3.{publicConfig.Region}.amazonaws.com/{key}"
            : $"{publicConfig.Endpoint.TrimEnd('/')}/{Bucket}/{key}";
        // 公开桶的 CDN 域名不得能取到私有对象。
        if (!string.IsNullOrWhiteSpace(publicConfig.CdnBaseUrl)) yield return $"{publicConfig.CdnBaseUrl.TrimEnd('/')}/{key}";
    }
}

/// <summary>没有可用的私有存储（含当前的 Vercel Blob 公开存储）。上传被拒绝，学校不能进入内测。</summary>
public sealed class UnavailablePrivateObjectStore : IPrivateObjectStore
{
    public const string Reason = "未配置支持私有访问的存储（PRIVATE_STORAGE_PROVIDER）";

    private static BusinessException Unavailable() => new(ErrorCode.FileUploadFailed, Reason, 503, null);

    public Task SaveAsync(string key, Stream content, string contentType, CancellationToken ct = default) => throw Unavailable();
    public Task<Stream?> OpenAsync(string key, CancellationToken ct = default) => throw Unavailable();
    public Task<bool> DeleteAsync(string key, CancellationToken ct = default) => throw Unavailable();
    public Task<string?> FindPublicExposureAsync(string key, CancellationToken ct = default) => Task.FromResult<string?>(Reason);
}
