using System.Collections.Concurrent;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.RegularExpressions;
using MarketOurs.Data;
using MarketOurs.Data.DataModels;
using MarketOurs.Data.Schools;
using MarketOurs.DataAPI.Configs;
using MarketOurs.DataAPI.Exceptions;
using MarketOurs.DataAPI.Services.Schools;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using SixLabors.ImageSharp;
using SixLabors.ImageSharp.Formats.Webp;
using SixLabors.ImageSharp.Processing;
using StackExchange.Redis;

namespace MarketOurs.DataAPI.Services.Storage;

/// <summary>附件。Url 是经鉴权的应用地址，不是存储地址。</summary>
public sealed record AttachmentDto(string Id, string Url, string ThumbnailUrl, string ContentType, long Size, DateTime? ExpiresAt);

public sealed record UploadTicketDto(string Ticket, int ExpiresIn, int MaxFiles);

public sealed record PresignUploadFileRequest(string FileName, string ContentType, long Size);

public sealed record PresignUploadRequest(IReadOnlyList<PresignUploadFileRequest> Files);

public sealed record PresignedUploadItemDto(string Id, string UploadUrl, string ContentType);

public sealed record PresignedUploadResponseDto(bool Supported, string? ConfirmToken, IReadOnlyList<PresignedUploadItemDto> Items);

public sealed record ConfirmPresignedUploadRequest(string ConfirmToken);

/// <summary>一次授权读取的结果。GuestVisible 决定响应能否被客户端短时缓存。</summary>
public sealed record AttachmentContent(Stream Stream, string ContentType, bool GuestVisible);

public interface IAttachmentService
{
    Task<UploadTicketDto> IssueTicketAsync(SchoolViewer viewer, CancellationToken ct);

    /// <summary>凭一次性凭证上传。凭证在写入任何对象之前即被消耗，重复使用被拒绝。</summary>
    Task<IReadOnlyList<AttachmentDto>> UploadAsync(SchoolViewer viewer, string ticket, IReadOnlyList<(string Name, MemoryStream Content)> files, CancellationToken ct);

    /// <summary>申请 S3 预签名直传地址；存储不支持直传或含需服务端转码的格式（如 GIF）时返回 Supported=false 且不消耗凭证。</summary>
    Task<PresignedUploadResponseDto> PresignUploadAsync(SchoolViewer viewer, string ticket, PresignUploadRequest request, CancellationToken ct);

    /// <summary>校验客户端直传到对象存储的文件、生成缩略图并登记为临时附件。</summary>
    Task<IReadOnlyList<AttachmentDto>> ConfirmPresignedUploadAsync(SchoolViewer viewer, string confirmToken, CancellationToken ct);

    /// <summary>读取原图或缩略图。没有权限与不存在返回相同结果。</summary>
    Task<AttachmentContent> OpenAsync(SchoolViewer viewer, string id, bool thumbnail, CancellationToken ct);

    Task DeleteAsync(SchoolViewer viewer, string id, CancellationToken ct);

    /// <summary>
    /// 在调用方的写入事务内把附件挂到内容上，返回规范化的地址列表。只接受本人在本校上传且未使用的附件，
    /// 或该内容已经引用的附件；其余一律拒绝。解除引用后不再被使用的附件转为待清理。
    /// </summary>
    Task<List<string>> AttachAsync(MarketContext context, string ownerType, string ownerId, string memberId, IReadOnlyList<string>? images, int maximum, CancellationToken ct);

    Task ReleaseAsync(MarketContext context, string ownerType, IReadOnlyCollection<string> ownerIds, CancellationToken ct);

    /// <summary>清理本校到期且无引用的附件，返回删除数量。</summary>
    Task<int> CleanupAsync(CancellationToken ct);
}

public sealed partial class AttachmentService(
    IDbContextFactory<MarketContext> factory,
    ISchoolContextAccessor school,
    ISchoolDirectory directory,
    IPrivateObjectStore storage,
    ImageProcessingService images,
    SchoolQuotaService quota,
    IEnumerable<IConnectionMultiplexer> redisConnections,
    ILogger<AttachmentService> logger) : IAttachmentService
{
    public const string PostOwner = "Post";
    public const string CommentOwner = "Comment";
    public const string AvatarOwner = "Avatar";
    public const int MaxFiles = 9;
    public const long MaxBytes = 10 * 1024 * 1024;
    private const int ThumbnailSize = 480;
    private const long MaxPixels = 50_000_000;
    private static readonly TimeSpan TicketLifetime = TimeSpan.FromMinutes(10);
    private static readonly TimeSpan PresignLifetime = TimeSpan.FromMinutes(10);
    private static readonly TimeSpan PresignConfirmLifetime = TimeSpan.FromMinutes(15);
    private static readonly TimeSpan UnclaimedLifetime = TimeSpan.FromHours(2);
    private static readonly TimeSpan OrphanLifetime = TimeSpan.FromHours(24);
    private const int MaxPrepareConcurrency = 4;
    private const int MaxStorageConcurrency = 6;

    private static readonly Dictionary<string, string> PresignAllowedTypes = new(StringComparer.OrdinalIgnoreCase)
    {
        [".jpg"] = "image/jpeg",
        [".jpeg"] = "image/jpeg",
        [".png"] = "image/png",
        [".webp"] = "image/webp"
    };

    private sealed record PresignedManifestItem(string Id, string ObjectKey, string FileName, string ContentType);
    private sealed record PresignedManifest(string MemberId, List<PresignedManifestItem> Items);

    [GeneratedRegex("^(?:/v2/s/(?<slug>[a-z0-9-]+)/File/)?(?<id>[0-9a-f]{32})$")]
    private static partial Regex Reference();

    private SchoolContext School => school.Current ?? throw new SchoolContextMissingException("没有学校上下文");

    private async Task<string> SlugAsync(CancellationToken ct) => School.Slug ?? (await directory.FindByIdAsync(School.SchoolId!, ct))?.Slug
        ?? throw new SchoolContextMissingException("学校不存在");

    public static string UrlOf(string slug, string id) => $"/v2/s/{slug}/File/{id}";

    public async Task<UploadTicketDto> IssueTicketAsync(SchoolViewer viewer, CancellationToken ct)
    {
        SchoolAccess.RequireMember(viewer);
        var ticket = Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(24));
        await GuardAsync(db => db.StringSetAsync(SchoolKeys.For(school).UploadTicket(Digest(ticket)), viewer.MemberId, TicketLifetime));
        return new UploadTicketDto(ticket, (int)TicketLifetime.TotalSeconds, MaxFiles);
    }

    public async Task<IReadOnlyList<AttachmentDto>> UploadAsync(SchoolViewer viewer, string ticket,
        IReadOnlyList<(string Name, MemoryStream Content)> files, CancellationToken ct)
    {
        SchoolAccess.RequireMember(viewer);
        if (files.Count is 0 or > MaxFiles) throw new BusinessException(ErrorCode.ParameterOutOfRange, $"单次上传 1 至 {MaxFiles} 张图片", 400, null);

        // 并行校验与生成缩略图（受控并发，保持原始顺序）
        var prepared = new (string Id, byte[] Original, string ContentType, string Extension, byte[] Thumbnail)[files.Count];
        using (var prepareGate = new SemaphoreSlim(MaxPrepareConcurrency))
        {
            await Task.WhenAll(files.Select(async (file, index) =>
            {
                await prepareGate.WaitAsync(ct);
                try { prepared[index] = await PrepareAsync(file.Name, file.Content, ct); }
                finally { prepareGate.Release(); }
            }));
        }

        // 校验通过后才消耗凭证；凭证绑定学校与成员，其他人或其他学校取不到。
        var key = SchoolKeys.For(school).UploadTicket(Digest(ticket));
        var consumed = await GuardAsync(db => db.ScriptEvaluateAsync(
            "if redis.call('GET', KEYS[1]) == ARGV[1] then return redis.call('DEL', KEYS[1]) else return 0 end", [key], [viewer.MemberId]));
        if ((int)consumed != 1) throw new BusinessException(ErrorCode.ResourceExpired, "上传凭证无效、已使用或已过期", 403, null);
        await quota.RequireUploadAsync(viewer.MemberId!, prepared.Length, ct);

        var slug = await SlugAsync(ct);
        var written = new ConcurrentBag<string>();
        try
        {
            var objectKeys = prepared.Select(file => $"schools/{School.SchoolId}/images/{file.Id}{file.Extension}").ToArray();
            var uploadJobs = prepared.SelectMany((file, idx) => new[]
            {
                (Target: objectKeys[idx], Bytes: file.Original, Type: file.ContentType),
                (Target: ThumbnailKey(objectKeys[idx]), Bytes: file.Thumbnail, Type: "image/webp")
            });

            // 并行写入对象存储（原图 + 缩略图），大幅降低多图串行往返耗时
            using (var storageGate = new SemaphoreSlim(MaxStorageConcurrency))
            {
                await Task.WhenAll(uploadJobs.Select(async job =>
                {
                    await storageGate.WaitAsync(ct);
                    try
                    {
                        written.Add(job.Target);
                        await using var stream = new MemoryStream(job.Bytes, writable: false);
                        await storage.SaveAsync(job.Target, stream, job.Type, ct);
                    }
                    finally { storageGate.Release(); }
                }));
            }

            await using var context = await factory.CreateDbContextAsync(ct);
            var result = new List<AttachmentDto>(prepared.Length);
            var expires = DateTime.UtcNow + UnclaimedLifetime;
            for (var i = 0; i < prepared.Length; i++)
            {
                var file = prepared[i];
                var objectKey = objectKeys[i];
                context.Attachments.Add(new AttachmentModel
                {
                    Id = file.Id, MemberId = viewer.MemberId, ObjectKey = objectKey, ObjectKeyHash = Digest(objectKey), Status = AttachmentStatus.Temporary,
                    ContentType = file.ContentType, Size = file.Original.Length, ExpiresAt = expires
                });
                result.Add(new AttachmentDto(file.Id, UrlOf(slug, file.Id), UrlOf(slug, file.Id) + "?variant=thumbnail", file.ContentType, file.Original.Length, expires));
            }

            await context.SaveChangesAsync(ct);
            return result;
        }
        catch
        {
            // 归属未能登记的对象没有任何人可以引用，立即删除。
            foreach (var target in written)
                try { await storage.DeleteAsync(target, CancellationToken.None); }
                catch (Exception ex) { logger.LogError(ex, "Failed to remove an unregistered upload in school {SchoolId}", School.SchoolId); }
            throw;
        }
    }

    public async Task<PresignedUploadResponseDto> PresignUploadAsync(SchoolViewer viewer, string ticket, PresignUploadRequest request, CancellationToken ct)
    {
        SchoolAccess.RequireMember(viewer);
        var files = request.Files ?? [];
        if (files.Count is 0 or > MaxFiles) throw new BusinessException(ErrorCode.ParameterOutOfRange, $"单次上传 1 至 {MaxFiles} 张图片", 400, null);

        // 含 GIF 时交由服务端上传路径做 GIF→WebP 转换；不支持的扩展名先拒绝
        var normalized = new List<(string Id, string ObjectKey, string FileName, string ContentType)>(files.Count);
        foreach (var file in files)
        {
            if (file.Size is <= 0 or > MaxBytes) throw new BusinessException(ErrorCode.FileSizeExceeded, "图片为空或超过 10MB", 400, null);
            var ext = Path.GetExtension(file.FileName ?? "").ToLowerInvariant();
            if (ext == ".gif") return new PresignedUploadResponseDto(false, null, []);
            if (!PresignAllowedTypes.TryGetValue(ext, out var expectedType))
                throw new BusinessException(ErrorCode.UnsupportedFileType, "图片格式不受支持", 400, null);
            var id = Guid.NewGuid().ToString("N");
            var objectKey = $"schools/{School.SchoolId}/images/{id}{ext}";
            normalized.Add((id, objectKey, Path.GetFileName(file.FileName ?? $"{id}{ext}"), expectedType));
        }

        // 在消耗凭证前先探测存储是否支持预签名直传，不支持则原样返回让客户端复用凭证回退到服务端上传
        var firstUrl = await storage.TryCreatePresignedPutUrlAsync(normalized[0].ObjectKey, normalized[0].ContentType, PresignLifetime, ct);
        if (string.IsNullOrWhiteSpace(firstUrl)) return new PresignedUploadResponseDto(false, null, []);

        // 消耗上传凭证并校验配额
        var key = SchoolKeys.For(school).UploadTicket(Digest(ticket));
        var consumed = await GuardAsync(db => db.ScriptEvaluateAsync(
            "if redis.call('GET', KEYS[1]) == ARGV[1] then return redis.call('DEL', KEYS[1]) else return 0 end", [key], [viewer.MemberId]));
        if ((int)consumed != 1) throw new BusinessException(ErrorCode.ResourceExpired, "上传凭证无效、已使用或已过期", 403, null);
        await quota.RequireUploadAsync(viewer.MemberId!, normalized.Count, ct);

        var items = new List<PresignedUploadItemDto>(normalized.Count)
        {
            new(normalized[0].Id, firstUrl, normalized[0].ContentType)
        };
        for (var i = 1; i < normalized.Count; i++)
        {
            var url = await storage.TryCreatePresignedPutUrlAsync(normalized[i].ObjectKey, normalized[i].ContentType, PresignLifetime, ct)
                ?? throw new BusinessException(ErrorCode.FileUploadFailed, "生成直传地址失败", 500, null);
            items.Add(new PresignedUploadItemDto(normalized[i].Id, url, normalized[i].ContentType));
        }

        var confirmToken = Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(24));
        var manifest = new PresignedManifest(
            viewer.MemberId!,
            normalized.Select(n => new PresignedManifestItem(n.Id, n.ObjectKey, n.FileName, n.ContentType)).ToList());
        await GuardAsync(db => db.StringSetAsync(
            SchoolKeys.For(school).UploadTicket(Digest("presign:" + confirmToken)),
            JsonSerializer.Serialize(manifest),
            PresignConfirmLifetime));

        return new PresignedUploadResponseDto(true, confirmToken, items);
    }

    public async Task<IReadOnlyList<AttachmentDto>> ConfirmPresignedUploadAsync(SchoolViewer viewer, string confirmToken, CancellationToken ct)
    {
        SchoolAccess.RequireMember(viewer);
        if (string.IsNullOrWhiteSpace(confirmToken))
            throw new BusinessException(ErrorCode.ResourceExpired, "直传确认凭证无效或已过期", 403, null);

        var redisKey = SchoolKeys.For(school).UploadTicket(Digest("presign:" + confirmToken));
        var raw = await GuardAsync(db => db.StringGetDeleteAsync(redisKey));
        if (raw.IsNullOrEmpty)
            throw new BusinessException(ErrorCode.ResourceExpired, "直传确认凭证无效、已使用或已过期", 403, null);

        var manifest = JsonSerializer.Deserialize<PresignedManifest>(raw.ToString());
        if (manifest == null || manifest.MemberId != viewer.MemberId || manifest.Items.Count == 0)
            throw new BusinessException(ErrorCode.ResourceExpired, "直传确认凭证与当前用户不匹配", 403, null);

        var slug = await SlugAsync(ct);
        var createdThumbnails = new ConcurrentBag<string>();
        var verified = new (PresignedManifestItem Item, string DetectedType, long Size)[manifest.Items.Count];

        try
        {
            using (var gate = new SemaphoreSlim(MaxPrepareConcurrency))
            {
                await Task.WhenAll(manifest.Items.Select(async (item, index) =>
                {
                    await gate.WaitAsync(ct);
                    try
                    {
                        await using var remoteStream = await storage.OpenAsync(item.ObjectKey, ct)
                            ?? throw new BusinessException(ErrorCode.FileNotFound, "直传图片尚未上传完成", 400, null);
                        using var memory = new MemoryStream();
                        var buffer = new byte[81920];
                        int read;
                        while ((read = await remoteStream.ReadAsync(buffer, ct)) > 0)
                        {
                            if (memory.Length + read > MaxBytes)
                                throw new BusinessException(ErrorCode.FileSizeExceeded, "图片超过 10MB", 400, null);
                            memory.Write(buffer, 0, read);
                        }

                        if (memory.Length == 0)
                            throw new BusinessException(ErrorCode.FileSizeExceeded, "图片为空", 400, null);

                        var detectedType = Detect(memory, Path.GetExtension(item.FileName))
                            ?? throw new BusinessException(ErrorCode.UnsupportedFileType, "图片格式不受支持或内容损坏", 400, null);

                        byte[] thumbBytes;
                        try
                        {
                            var info = await Image.IdentifyAsync(memory, ct);
                            if ((long)info.Width * info.Height * Math.Max(1, info.FrameMetadataCollection.Count) > MaxPixels)
                                throw new BusinessException(ErrorCode.UnsupportedFileType, "图片尺寸过大", 400, null);
                            memory.Position = 0;
                            using var image = await Image.LoadAsync(new SixLabors.ImageSharp.Formats.DecoderOptions { MaxFrames = 1 }, memory, ct);
                            image.Mutate(x => x.AutoOrient().Resize(new ResizeOptions { Mode = ResizeMode.Max, Size = new Size(ThumbnailSize, ThumbnailSize) }));
                            image.Metadata.ExifProfile = null;
                            using var thumbStream = new MemoryStream();
                            await image.SaveAsWebpAsync(thumbStream, new WebpEncoder { Quality = 75 }, ct);
                            thumbBytes = thumbStream.ToArray();
                        }
                        catch (Exception ex) when (ex is ImageFormatException or NotSupportedException)
                        {
                            throw new BusinessException(ErrorCode.UnsupportedFileType, "图片格式不受支持或内容损坏", 400, null);
                        }

                        var thumbKey = ThumbnailKey(item.ObjectKey);
                        createdThumbnails.Add(thumbKey);
                        await using var uploadThumb = new MemoryStream(thumbBytes, writable: false);
                        await storage.SaveAsync(thumbKey, uploadThumb, "image/webp", ct);

                        verified[index] = (item, detectedType, memory.Length);
                    }
                    finally { gate.Release(); }
                }));
            }

            await using var context = await factory.CreateDbContextAsync(ct);
            var expires = DateTime.UtcNow + UnclaimedLifetime;
            var result = new List<AttachmentDto>(verified.Length);
            foreach (var entry in verified)
            {
                context.Attachments.Add(new AttachmentModel
                {
                    Id = entry.Item.Id,
                    MemberId = viewer.MemberId,
                    ObjectKey = entry.Item.ObjectKey,
                    ObjectKeyHash = Digest(entry.Item.ObjectKey),
                    Status = AttachmentStatus.Temporary,
                    ContentType = entry.DetectedType,
                    Size = entry.Size,
                    ExpiresAt = expires
                });
                result.Add(new AttachmentDto(entry.Item.Id, UrlOf(slug, entry.Item.Id), UrlOf(slug, entry.Item.Id) + "?variant=thumbnail", entry.DetectedType, entry.Size, expires));
            }

            await context.SaveChangesAsync(ct);
            return result;
        }
        catch
        {
            foreach (var item in manifest.Items)
                try { await storage.DeleteAsync(item.ObjectKey, CancellationToken.None); }
                catch (Exception ex) { logger.LogError(ex, "Failed to remove unconfirmed presigned object {Key}", item.ObjectKey); }
            foreach (var thumb in createdThumbnails)
                try { await storage.DeleteAsync(thumb, CancellationToken.None); }
                catch (Exception ex) { logger.LogError(ex, "Failed to remove unconfirmed thumbnail {Key}", thumb); }
            throw;
        }
    }

    private async Task<(string, byte[], string, string, byte[])> PrepareAsync(string name, MemoryStream content, CancellationToken ct)
    {
        if (content.Length is 0 or > MaxBytes) throw new BusinessException(ErrorCode.FileSizeExceeded, "图片为空或超过 10MB", 400, null);
        var type = Detect(content, Path.GetExtension(name)) ?? throw Unsupported();
        try
        {
            // 只解析尺寸，先拒绝解压后过大的图片。
            var info = await Image.IdentifyAsync(content, ct);
            if ((long)info.Width * info.Height * Math.Max(1, info.FrameMetadataCollection.Count) > MaxPixels) throw Unsupported();
            content.Position = 0;
            var (stream, newName, newType) = await images.ProcessStreamAsync(content, name, type);
            var original = stream is MemoryStream memory ? memory.ToArray() : throw Unsupported();
            using var image = Image.Load(new SixLabors.ImageSharp.Formats.DecoderOptions { MaxFrames = 1 }, original);
            image.Mutate(x => x.AutoOrient().Resize(new ResizeOptions { Mode = ResizeMode.Max, Size = new Size(ThumbnailSize, ThumbnailSize) }));
            image.Metadata.ExifProfile = null;
            using var thumbnail = new MemoryStream();
            await image.SaveAsWebpAsync(thumbnail, new WebpEncoder { Quality = 75 }, ct);
            return (Guid.NewGuid().ToString("N"), original, newType, Path.GetExtension(newName).ToLowerInvariant(), thumbnail.ToArray());
        }
        catch (Exception ex) when (ex is ImageFormatException or NotSupportedException)
        {
            throw Unsupported();
        }

        static BusinessException Unsupported() => new(ErrorCode.UnsupportedFileType, "图片格式不受支持或内容损坏", 400, null);
    }

    private static string? Detect(MemoryStream content, string extension)
    {
        content.Position = 0;
        Span<byte> header = stackalloc byte[ImageContentType.HeaderLength];
        var read = content.ReadAtLeast(header, header.Length, throwOnEndOfStream: false);
        content.Position = 0;
        return ImageContentType.Detect(header[..read], extension);
    }

    public async Task<AttachmentContent> OpenAsync(SchoolViewer viewer, string id, bool thumbnail, CancellationToken ct)
    {
        await using var context = await factory.CreateDbContextAsync(ct);
        var attachment = await context.Attachments.AsNoTracking().SingleOrDefaultAsync(a => a.Id == id && !a.IsLegacyPublic && !a.IsExternal, ct);
        if (attachment == null || attachment.Status == AttachmentStatus.Deleting) throw NotFound();
        var guest = attachment.Status == AttachmentStatus.Published && await IsReferencedAsync(context, SchoolViewer.Guest, id, ct);
        if (!guest && attachment.MemberId != (viewer.MemberId ?? "") &&
            !(attachment.Status == AttachmentStatus.Published && await IsReferencedAsync(context, viewer, id, ct))) throw NotFound();
        var stream = await storage.OpenAsync(thumbnail ? ThumbnailKey(attachment.ObjectKey) : attachment.ObjectKey, ct) ?? throw NotFound();
        return new AttachmentContent(stream, thumbnail ? "image/webp" : attachment.ContentType ?? "application/octet-stream", guest);
    }

    /// <summary>附件的可见性完全取决于引用它的内容对当前访问者是否可见。</summary>
    private async Task<bool> IsReferencedAsync(MarketContext context, SchoolViewer viewer, string id, CancellationToken ct)
    {
        if (!SchoolAccess.CanRead(School, viewer)) return false;
        var references = context.AttachmentReferences.AsNoTracking().Where(r => r.AttachmentId == id);
        var posts = SchoolAccess.VisiblePosts(context, School, viewer);
        var comments = SchoolAccess.VisibleComments(context, School, viewer);
        return await references.AnyAsync(r =>
            (r.OwnerType == PostOwner && posts.Any(p => p.Id == r.OwnerId)) ||
            (r.OwnerType == CommentOwner && comments.Any(c => c.Id == r.OwnerId)) ||
            r.OwnerType == AvatarOwner, ct);
    }

    public async Task DeleteAsync(SchoolViewer viewer, string id, CancellationToken ct)
    {
        SchoolAccess.RequireMember(viewer);
        await using var context = await factory.CreateDbContextAsync(ct);
        await using var write = await context.BeginGuardedWriteAsync(ct);
        // 只能放弃自己尚未使用的上传；已发布的附件随内容删除。
        if (await context.Attachments.Where(a => a.Id == id && a.MemberId == viewer.MemberId && a.Status == AttachmentStatus.Temporary)
                .ExecuteUpdateAsync(s => s.SetProperty(a => a.ExpiresAt, DateTime.UtcNow), ct) != 1) throw NotFound();
        await write!.CommitAsync(ct);
    }

    public async Task<List<string>> AttachAsync(MarketContext context, string ownerType, string ownerId, string memberId,
        IReadOnlyList<string>? requested, int maximum, CancellationToken ct)
    {
        var slug = await SlugAsync(ct);
        var ids = new List<string>();
        foreach (var value in requested ?? [])
        {
            var match = Reference().Match(value?.Trim() ?? "");
            if (!match.Success || (match.Groups["slug"].Success && match.Groups["slug"].Value != slug)) throw Invalid();
            if (!ids.Contains(match.Groups["id"].Value)) ids.Add(match.Groups["id"].Value);
        }

        if (ids.Count > maximum) throw new BusinessException(ErrorCode.ParameterOutOfRange, $"最多 {maximum} 张图片", 400, null);
        var current = await context.AttachmentReferences.Where(r => r.OwnerType == ownerType && r.OwnerId == ownerId).ToListAsync(ct);
        var added = ids.Where(id => current.All(r => r.AttachmentId != id)).ToList();
        // 条件更新与清理任务争用同一行：先提交者生效，已进入删除的附件不能再被认领。
        if (added.Count > 0 && await context.Attachments
                .Where(a => added.Contains(a.Id) && a.MemberId == memberId && a.Status == AttachmentStatus.Temporary && a.ExpiresAt > DateTime.UtcNow)
                .ExecuteUpdateAsync(s => s.SetProperty(a => a.Status, AttachmentStatus.Published).SetProperty(a => a.ExpiresAt, (DateTime?)null), ct) != added.Count)
            throw Invalid();
        context.AttachmentReferences.RemoveRange(current.Where(r => !ids.Contains(r.AttachmentId)));
        for (var i = 0; i < ids.Count; i++)
            if (added.Contains(ids[i]))
                context.AttachmentReferences.Add(new AttachmentReferenceModel { AttachmentId = ids[i], OwnerType = ownerType, OwnerId = ownerId, Position = i });
        await OrphanAsync(context, current.Where(r => !ids.Contains(r.AttachmentId)).Select(r => r.AttachmentId).ToList(), ownerType, [ownerId], ct);
        return ids.Select(id => UrlOf(slug, id)).ToList();

        static BusinessException Invalid() => new(ErrorCode.ParameterValidationFailed, "图片不存在、已使用或不属于当前成员", 400, null);
    }

    public async Task ReleaseAsync(MarketContext context, string ownerType, IReadOnlyCollection<string> ownerIds, CancellationToken ct)
    {
        var references = await context.AttachmentReferences.Where(r => r.OwnerType == ownerType && ownerIds.Contains(r.OwnerId)).ToListAsync(ct);
        if (references.Count == 0) return;
        context.AttachmentReferences.RemoveRange(references);
        await OrphanAsync(context, references.Select(r => r.AttachmentId).Distinct().ToList(), ownerType, ownerIds, ct);
    }

    private static async Task OrphanAsync(MarketContext context, List<string> ids, string ownerType, IReadOnlyCollection<string> ownerIds, CancellationToken ct)
    {
        if (ids.Count == 0) return;
        var expires = DateTime.UtcNow + OrphanLifetime;
        await context.Attachments.Where(a => ids.Contains(a.Id) && !a.IsLegacyPublic && !context.AttachmentReferences.Any(r =>
                r.AttachmentId == a.Id && !(r.OwnerType == ownerType && ownerIds.Contains(r.OwnerId))))
            .ExecuteUpdateAsync(s => s.SetProperty(a => a.Status, AttachmentStatus.Temporary).SetProperty(a => a.ExpiresAt, expires), ct);
    }

    public async Task<int> CleanupAsync(CancellationToken ct)
    {
        var deleted = 0;
        await using var context = await factory.CreateDbContextAsync(ct);
        var now = DateTime.UtcNow;
        var retry = now.AddMinutes(-10);
        // 经旧入口删除的内容不会主动解除引用：先移除失去归属的引用，再把无引用的已发布附件转为待清理。
        await using (var write = await context.BeginGuardedWriteAsync(ct))
        {
            await context.AttachmentReferences.Where(r =>
                    (r.OwnerType == PostOwner && !context.Posts.Any(p => p.Id == r.OwnerId)) ||
                    (r.OwnerType == CommentOwner && !context.Commits.Any(c => c.Id == r.OwnerId)) ||
                    (r.OwnerType == AvatarOwner && !context.SchoolMembers.Any(m => m.Id == r.OwnerId)))
                .Where(r => context.Attachments.Any(a => a.Id == r.AttachmentId && !a.IsLegacyPublic)).ExecuteDeleteAsync(ct);
            await context.Attachments.Where(a => a.Status == AttachmentStatus.Published && !a.IsLegacyPublic && !a.IsExternal &&
                    !context.AttachmentReferences.Any(r => r.AttachmentId == a.Id))
                .ExecuteUpdateAsync(s => s.SetProperty(a => a.Status, AttachmentStatus.Temporary).SetProperty(a => a.ExpiresAt, now + OrphanLifetime), ct);
            await write!.CommitAsync(ct);
        }

        var expired = await context.Attachments.AsNoTracking().Where(a => !a.IsLegacyPublic && !a.IsExternal &&
                ((a.Status == AttachmentStatus.Temporary && a.ExpiresAt < now) || (a.Status == AttachmentStatus.Deleting && a.ExpiresAt < retry)))
            .OrderBy(a => a.ExpiresAt).Take(200).ToListAsync(ct);
        foreach (var item in expired)
        {
            ct.ThrowIfCancellationRequested();
            await using (var write = await context.BeginGuardedWriteAsync(ct))
            {
                // 取得删除权的同时确认仍无引用；认领方已提交时影响 0 行。
                var taken = await context.Attachments.Where(a => a.Id == item.Id && a.Status == item.Status && a.ExpiresAt == item.ExpiresAt &&
                        !context.AttachmentReferences.Any(r => r.AttachmentId == a.Id))
                    .ExecuteUpdateAsync(s => s.SetProperty(a => a.Status, AttachmentStatus.Deleting).SetProperty(a => a.ExpiresAt, now), ct);
                await write!.CommitAsync(ct);
                if (taken != 1) continue;
            }

            try
            {
                if (!item.ObjectKey.StartsWith($"schools/{School.SchoolId}/", StringComparison.Ordinal))
                    throw new SchoolIsolationException("附件对象不在本校前缀内，拒绝删除");
                if (!await storage.DeleteAsync(ThumbnailKey(item.ObjectKey), ct) || !await storage.DeleteAsync(item.ObjectKey, ct)) continue;
                await context.Attachments.Where(a => a.Id == item.Id && a.Status == AttachmentStatus.Deleting).ExecuteDeleteAsync(ct);
                deleted++;
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                logger.LogError(ex, "Failed to delete expired attachment {AttachmentId} of school {SchoolId}; it will be retried", item.Id, School.SchoolId);
            }
        }

        return deleted;
    }

    private static string ThumbnailKey(string objectKey) => objectKey[..objectKey.LastIndexOf('.')] + "_thumb.webp";
    private static string Digest(string value) => Convert.ToHexStringLower(SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(value)));
    private static ResourceAccessException NotFound() => new(ErrorCode.FileNotFound, "文件不存在");

    private async Task<T> GuardAsync<T>(Func<IDatabase, Task<T>> action)
    {
        try
        {
            return await action((redisConnections.FirstOrDefault() ?? throw new BusinessException(ErrorCode.CacheUnavailable, "上传服务不可用", 503, null)).GetDatabase());
        }
        catch (Exception ex) when (ex is RedisException or TimeoutException)
        {
            throw new BusinessException(ErrorCode.CacheUnavailable, "上传服务暂时不可用，请稍后重试", 503, null, ex);
        }
    }
}
