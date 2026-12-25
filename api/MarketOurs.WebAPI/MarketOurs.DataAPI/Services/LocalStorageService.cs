using System.Diagnostics;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging;

namespace MarketOurs.DataAPI.Services;

public class LocalStorageService(IWebHostEnvironment environment, ILogger<LocalStorageService> logger) : IStorageService
{
    private readonly string _uploadRoot = Path.GetFullPath(Path.Combine(environment.WebRootPath ?? "wwwroot", "uploads"));

    private string ResolveSafeFolder(string subFolder)
    {
        var sanitized = (subFolder ?? "uploads").Replace('\\', '/').Trim('/');
        if (string.IsNullOrWhiteSpace(sanitized) || sanitized.Contains(".."))
        {
            throw new ArgumentException("非法的存储目录");
        }

        var targetFolder = Path.GetFullPath(Path.Combine(_uploadRoot, sanitized));
        var rootWithSep = _uploadRoot.EndsWith(Path.DirectorySeparatorChar)
            ? _uploadRoot
            : _uploadRoot + Path.DirectorySeparatorChar;
        if (!targetFolder.Equals(_uploadRoot, StringComparison.Ordinal) &&
            !targetFolder.StartsWith(rootWithSep, StringComparison.Ordinal))
        {
            throw new ArgumentException("非法的存储目录");
        }

        return targetFolder;
    }

    public async Task<string> SaveFileAsync(IFormFile file, string subFolder = "uploads")
    {
        if (file == null || file.Length == 0)
            throw new ArgumentException("文件为空");

        var sw = Stopwatch.StartNew();

        EnsureDirectory(_uploadRoot);

        var targetFolder = ResolveSafeFolder(subFolder);
        EnsureDirectory(targetFolder);

        var extension = Path.GetExtension(file.FileName).ToLowerInvariant();
        var fileName = $"{Guid.NewGuid():N}{extension}";
        var filePath = Path.Combine(targetFolder, fileName);

        await using var stream = file.OpenReadStream();
        await WriteToFileAsync(stream, filePath);

        logger.LogInformation("[Perf] LocalStorage SaveFile 总={TotalMs}ms path={Path}",
            sw.ElapsedMilliseconds, filePath);
        return $"/uploads/{subFolder.Trim('/')}/{fileName}".Replace("\\", "/");
    }

    public async Task<string> SaveStreamAsync(Stream stream, string fileName, string contentType, string subFolder = "uploads")
    {
        if (stream == null)
            throw new ArgumentException("流为空");

        var sw = Stopwatch.StartNew();

        EnsureDirectory(_uploadRoot);
        var targetFolder = ResolveSafeFolder(subFolder);
        EnsureDirectory(targetFolder);

        var extension = Path.GetExtension(fileName).ToLowerInvariant();
        var diskFileName = $"{Guid.NewGuid():N}{extension}";
        var filePath = Path.Combine(targetFolder, diskFileName);

        await WriteToFileAsync(stream, filePath);

        logger.LogInformation("[Perf] LocalStorage SaveStream 总={TotalMs}ms path={Path}",
            sw.ElapsedMilliseconds, filePath);
        return $"/uploads/{subFolder.Trim('/')}/{diskFileName}".Replace("\\", "/");
    }

    private static void EnsureDirectory(string path)
    {
        if (!Directory.Exists(path))
            Directory.CreateDirectory(path);
    }

    private static async Task WriteToFileAsync(Stream stream, string filePath)
    {
        await using var fs = new FileStream(filePath, FileMode.Create);
        await stream.CopyToAsync(fs);
    }

    public Task<bool> DeleteFileAsync(string fileUrl)
    {
        if (string.IsNullOrEmpty(fileUrl)) return Task.FromResult(false);

        try
        {
            var webRoot = Path.GetFullPath(environment.WebRootPath ?? "wwwroot");
            var relativePath = fileUrl.Replace('\\', '/').TrimStart('/');
            var candidatePath = Path.GetFullPath(Path.Combine(webRoot, relativePath));
            var uploadRootWithSep = _uploadRoot.EndsWith(Path.DirectorySeparatorChar)
                ? _uploadRoot
                : _uploadRoot + Path.DirectorySeparatorChar;

            // 严格限制仅允许删除 uploads 目录内的文件，防止目录穿越删除系统/密钥/数据库文件
            if (!candidatePath.StartsWith(uploadRootWithSep, StringComparison.Ordinal))
            {
                logger.LogWarning("拒绝删除越界路径文件: {FileUrl}", fileUrl);
                return Task.FromResult(false);
            }

            if (File.Exists(candidatePath))
            {
                File.Delete(candidatePath);
                logger.LogInformation("文件已删除: {FilePath}", candidatePath);
                return Task.FromResult(true);
            }
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "删除文件失败: {FileUrl}", fileUrl);
        }

        return Task.FromResult(false);
    }

    public async Task<int> DeleteFilesAsync(IEnumerable<string> fileUrls)
    {
        var count = 0;
        foreach (var url in fileUrls)
        {
            if (await DeleteFileAsync(url)) count++;
        }
        logger.LogInformation("批量删除完成: {Count}/{Total}", count, fileUrls.Count());
        return count;
    }
}