using System.Collections.Concurrent;
using System.Diagnostics;
using MarketOurs.DataAPI.Exceptions;
using MarketOurs.DataAPI.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.Net.Http.Headers;

namespace MarketOurs.WebAPI.Controllers;

/// <summary>
/// 文件控制器，处理图片等媒体文件的上传与存储
/// </summary>
[ApiController]
[Route("[controller]")]
public class FileController(
    IStorageService storageService,
    ImageProcessingService imageProcessingService,
    UploadKeyService uploadKeyService,
    ILogger<FileController> logger) : ControllerBase
{
    private static readonly string[] AllowedExtensions = [".jpg", ".jpeg", ".png", ".gif", ".webp"];
    private const int MaxBatchUploadFiles = 20;
    private const long MaxSingleImageBytes = 10 * 1024 * 1024;

    /// <summary>
    /// 校验文件头魔数，防止伪造图片后缀上传任意恶意文件（如 HTML/脚本/可执行文件）。
    /// </summary>
    private static bool HasValidImageMagicBytes(IFormFile file, string extension)
    {
        using var stream = file.OpenReadStream();
        return DetectContentType(stream, extension) != null;
    }

    /// <summary>读取文件头识别真实类型，并把流恢复到起始位置</summary>
    private static string? DetectContentType(Stream stream, string extension)
    {
        Span<byte> header = stackalloc byte[ImageContentType.HeaderLength];
        var read = stream.ReadAtLeast(header, header.Length, throwOnEndOfStream: false);
        stream.Position = 0;
        return ImageContentType.Detect(header[..read], extension);
    }

    /// <summary>转换（仅 GIF）并保存，存储的 Content-Type 取自真实内容而不是客户端声明</summary>
    private async Task<string> SaveImageAsync(IFormFile file, string subFolder)
    {
        var target = await imageProcessingService.ProcessAsync(file) ?? file;
        await using var stream = target.OpenReadStream();
        var contentType = DetectContentType(stream, Path.GetExtension(target.FileName))
                          ?? throw new InvalidDataException("图片内容与格式不符");
        return await storageService.SaveStreamAsync(stream, target.FileName, contentType, subFolder);
    }

    /// <summary>
    /// 生成上传密钥，用于关联后续上传的图片与创建操作
    /// </summary>
    /// <returns>上传密钥及有效期</returns>
    [HttpPost("upload/key")]
    [Authorize]
    public async Task<ApiResponse<object>> GenerateUploadKey()
    {
        var sw = Stopwatch.StartNew();
        var (key, expiresIn) = await uploadKeyService.GenerateKeyAsync();
        logger.LogInformation("[Perf] GenerateUploadKey 总耗时: {Elapsed}ms", sw.ElapsedMilliseconds);
        return ApiResponse<object>.Success(new { key, expiresIn }, "上传密钥已生成");
    }

    /// <summary>
    /// 上传单张图片 (限制为 jpg, png, gif, webp)
    /// </summary>
    /// <param name="file">上传的文件流</param>
    /// <param name="key">可选的上传密钥，用于关联到后续的创建操作</param>
    /// <returns>上传成功后的文件访问 URL</returns>
    [HttpPost("upload/image")]
    [Authorize]
    public async Task<ApiResponse<string>> UploadImage(IFormFile? file, [FromQuery] string? key = null)
    {
        if (file == null || file.Length == 0)
        {
            return ApiResponse<string>.Fail(ErrorCode.FileNotFound);
        }

        var extension = Path.GetExtension(file.FileName).ToLower();
        if (!AllowedExtensions.Contains(extension) || !HasValidImageMagicBytes(file, extension))
        {
            return ApiResponse<string>.Fail(ErrorCode.UnsupportedFileType);
        }

        if (file.Length > MaxSingleImageBytes)
        {
            return ApiResponse<string>.Fail(ErrorCode.FileSizeExceeded);
        }

        var totalSw = Stopwatch.StartNew();

        try
        {
            var url = await SaveImageAsync(file, "images");

            if (!string.IsNullOrWhiteSpace(key))
            {
                var trackSw = Stopwatch.StartNew();
                await uploadKeyService.TrackFileAsync(key, url);
                logger.LogInformation("[Perf] TrackFileAsync 耗时: {Elapsed}ms", trackSw.ElapsedMilliseconds);
            }

            logger.LogInformation("[Perf] UploadImage 总耗时: {Elapsed}ms, ext={Ext}, size={Size}KB, url={Url}",
                totalSw.ElapsedMilliseconds, extension, file.Length / 1024, url);
            return ApiResponse<string>.Success(url, "上传成功");
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "[Perf] UploadImage 失败, 已耗时: {Elapsed}ms", totalSw.ElapsedMilliseconds);
            return ApiResponse<string>.Fail(ErrorCode.FileUploadFailed);
        }
    }

    /// <summary>
    /// 匿名上传头像（注册时使用），限制 2MB
    /// </summary>
    /// <param name="file">上传的文件流</param>
    /// <returns>上传成功后的文件访问 URL</returns>
    [HttpPost("upload/avatar")]
    [AllowAnonymous]
    [RequestSizeLimit(2 * 1024 * 1024)]
    public async Task<ApiResponse<string>> UploadAvatar(IFormFile? file)
    {
        if (file == null || file.Length == 0)
        {
            return ApiResponse<string>.Fail(ErrorCode.FileNotFound);
        }

        var extension = Path.GetExtension(file.FileName).ToLower();
        if (!AllowedExtensions.Contains(extension) || !HasValidImageMagicBytes(file, extension))
        {
            return ApiResponse<string>.Fail(ErrorCode.UnsupportedFileType);
        }

        if (file.Length > MaxSingleImageBytes)
        {
            return ApiResponse<string>.Fail(ErrorCode.FileSizeExceeded);
        }

        var totalSw = Stopwatch.StartNew();

        try
        {
            var url = await SaveImageAsync(file, "avatars");
            // 注册未完成的头像没有任何引用，登记到过期索引由清理任务核对后删除。
            await uploadKeyService.TrackFileAsync(Guid.NewGuid().ToString("N"), url);

            logger.LogInformation("[Perf] UploadAvatar 总耗时: {Elapsed}ms, size={Size}KB, url={Url}",
                totalSw.ElapsedMilliseconds, file.Length / 1024, url);
            return ApiResponse<string>.Success(url, "上传成功");
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "[Perf] UploadAvatar 失败, 已耗时: {Elapsed}ms", totalSw.ElapsedMilliseconds);
            return ApiResponse<string>.Fail(ErrorCode.FileUploadFailed);
        }
    }

    /// <summary>
    /// 批量上传图片
    /// </summary>
    /// <param name="files">上传的文件列表</param>
    /// <param name="key">可选的上传密钥，用于关联到后续的创建操作</param>
    /// <returns>成功上传的文件访问 URL 列表</returns>
    [HttpPost("upload/images")]
    [Authorize]
    public async Task<ApiResponse<List<string>>> UploadImages(List<IFormFile>? files, [FromQuery] string? key = null)
    {
        if (files == null || files.Count == 0)
        {
            return ApiResponse<List<string>>.Fail(ErrorCode.FileNotFound);
        }

        if (files.Count > MaxBatchUploadFiles)
        {
            return ApiResponse<List<string>>.Fail(ErrorCode.ParameterOutOfRange, $"单次最多上传 {MaxBatchUploadFiles} 张图片");
        }

        // 并行处理所有图片：校验扩展名、魔数与单文件大小上限，再进行 GIF 转换 + 存储保存
        var validFiles = (from file in files
            let extension = Path.GetExtension(file.FileName).ToLower()
            where file.Length > 0 && file.Length <= MaxSingleImageBytes &&
                  AllowedExtensions.Contains(extension) &&
                  HasValidImageMagicBytes(file, extension)
            select file).ToList();

        if (validFiles.Count == 0)
        {
            return ApiResponse<List<string>>.Fail(ErrorCode.UnsupportedFileType);
        }

        var totalSw = Stopwatch.StartNew();

        var uploadTasks = validFiles.Select(async file =>
        {
            var ext = Path.GetExtension(file.FileName).ToLower();
            var fileSw = Stopwatch.StartNew();

            var url = await SaveImageAsync(file, "images");
            logger.LogInformation("[Perf] 批量上传单文件 总={TotalMs}ms ext={Ext} size={Size}KB",
                fileSw.ElapsedMilliseconds, ext, file.Length / 1024);
            return url;
        });

        var urls = (await Task.WhenAll(uploadTasks)).ToList();

        if (!string.IsNullOrWhiteSpace(key))
        {
            var trackSw = Stopwatch.StartNew();
            await uploadKeyService.TrackFilesAsync(key, urls);
            logger.LogInformation("[Perf] 批量TrackFilesAsync 耗时: {Elapsed}ms, count={Count}",
                trackSw.ElapsedMilliseconds, urls.Count);
        }

        logger.LogInformation("[Perf] UploadImages 总耗时: {Elapsed}ms, count={Count}",
            totalSw.ElapsedMilliseconds, urls.Count);
        return ApiResponse<List<string>>.Success(urls, $"成功上传 {urls.Count} 张图片");
    }

    /// <summary>
    /// 流式上传图片 — 绕过 IFormFile 与临时文件。
    /// 请求内全部文件先在内存中完成大小与文件头校验再写入存储：任一文件不合格则整个请求失败且不留下对象。
    /// Content-Type 必须是 multipart/form-data，文件字段名统一为 "file"。
    /// </summary>
    /// <remarks>失败时同时返回对应的 HTTP 状态码，避免客户端把缺图当作上传成功。</remarks>
    [HttpPost("upload/stream")]
    [Authorize]
    [DisableFormModelBinding]
    public async Task<ApiResponse<List<string>>> UploadStream([FromQuery] string? key = null)
    {
        var contentType = Request.ContentType;
        if (string.IsNullOrWhiteSpace(contentType) ||
            !contentType.StartsWith("multipart/", StringComparison.OrdinalIgnoreCase))
        {
            return StreamFail(ErrorCode.UnsupportedFileType, "需要 multipart/form-data");
        }

        if (!MediaTypeHeaderValue.TryParse(contentType, out var mediaType) ||
            HeaderUtilities.RemoveQuotes(mediaType.Boundary).Value is not { Length: > 0 } boundary)
        {
            return StreamFail(ErrorCode.UnsupportedFileType, "无法获取 multipart boundary");
        }

        var totalSw = Stopwatch.StartNew();
        var files = new List<(string Name, string ContentType, MemoryStream Content)>();
        var uploaded = new ConcurrentBag<string>();
        var urls = new List<string>();

        try
        {
            var reader = new MultipartReader(boundary, Request.Body);
            while (await reader.ReadNextSectionAsync() is { } section)
            {
                if (!ContentDispositionHeaderValue.TryParse(section.ContentDisposition, out var disposition) ||
                    !disposition.DispositionType.Equals("form-data") ||
                    string.IsNullOrWhiteSpace(disposition.FileName.Value))
                    continue;

                if (files.Count >= MaxBatchUploadFiles)
                {
                    return StreamFail(ErrorCode.ParameterOutOfRange, $"单次最多上传 {MaxBatchUploadFiles} 张图片");
                }

                var fileName = Path.GetFileName(disposition.FileName.Value.Trim('"'));
                var content = await ReadLimitedAsync(section.Body);
                if (content == null) return StreamFail(ErrorCode.FileSizeExceeded);

                var detected = DetectContentType(content, Path.GetExtension(fileName));
                if (detected == null) return StreamFail(ErrorCode.UnsupportedFileType);
                files.Add((fileName, detected, content));
            }

            if (files.Count > 0)
            {
                var orderedUrls = new string[files.Count];
                using var gate = new SemaphoreSlim(4);
                await Task.WhenAll(files.Select(async (file, index) =>
                {
                    await gate.WaitAsync();
                    try
                    {
                        // GIF 转为 WebP；其他格式原样返回。声明的类型来自真实内容。
                        var (stream, name, type) = await imageProcessingService.ProcessStreamAsync(
                            file.Content, file.Name, file.ContentType);
                        await using (stream)
                        {
                            var url = await storageService.SaveStreamAsync(stream, name, type, "images");
                            uploaded.Add(url);
                            orderedUrls[index] = url;
                        }
                    }
                    finally { gate.Release(); }
                }));
                urls.AddRange(orderedUrls);
            }

            if (!string.IsNullOrWhiteSpace(key) && urls.Count > 0)
            {
                await uploadKeyService.TrackFilesAsync(key, urls);
            }

            logger.LogInformation("[Perf] UploadStream 总耗时: {Elapsed}ms, count={Count}",
                totalSw.ElapsedMilliseconds, urls.Count);
            return ApiResponse<List<string>>.Success(urls, $"成功上传 {urls.Count} 张图片");
        }
        catch (BadHttpRequestException ex) when (ex.StatusCode == StatusCodes.Status413PayloadTooLarge)
        {
            return StreamFail(ErrorCode.FileSizeExceeded);
        }
        catch (Exception ex)
        {
            var written = uploaded.ToList();
            logger.LogError(ex, "[Perf] UploadStream 失败, 已耗时: {Elapsed}ms, 已上传: {Count}",
                totalSw.ElapsedMilliseconds, written.Count);
            await DeleteOwnUploadsAsync(written);
            return StreamFail(ErrorCode.FileUploadFailed);
        }
    }

    private ApiResponse<List<string>> StreamFail(int errorCode, string message = "")
    {
        var response = ApiResponse<List<string>>.Fail(errorCode, message);
        Response.StatusCode = response.Code;
        return response;
    }

    /// <summary>读取到内存，超过单文件上限返回 null</summary>
    private static async Task<MemoryStream?> ReadLimitedAsync(Stream source)
    {
        var content = new MemoryStream();
        var buffer = new byte[81920];
        int read;
        while ((read = await source.ReadAsync(buffer)) > 0)
        {
            if (content.Length + read > MaxSingleImageBytes) return null;
            content.Write(buffer, 0, read);
        }

        content.Position = 0;
        return content;
    }

    /// <summary>只删除本次请求刚写入、URL 尚未返回给任何人的对象</summary>
    private async Task DeleteOwnUploadsAsync(List<string> urls)
    {
        if (urls.Count == 0) return;
        try
        {
            await storageService.DeleteFilesAsync(urls);
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "清理失败请求已写入的 {Count} 个文件时出错", urls.Count);
        }
    }
}

/// <summary>
/// [DisableFormModelBinding] 属性 — 阻止 ASP.NET Core 自动解析 multipart/form-data，
/// 从而绕开 IFormFile 缓冲。
/// </summary>
[AttributeUsage(AttributeTargets.Class | AttributeTargets.Method)]
internal sealed class DisableFormModelBindingAttribute : Attribute, IResourceFilter
{
    public void OnResourceExecuting(ResourceExecutingContext context)
    {
        var factories = context.ValueProviderFactories;
        factories.RemoveType<FormValueProviderFactory>();
        factories.RemoveType<FormFileValueProviderFactory>();
        factories.RemoveType<JQueryFormValueProviderFactory>();
    }

    public void OnResourceExecuted(ResourceExecutedContext context) { }
}
