namespace MarketOurs.DataAPI.Services;

/// <summary>按文件头识别图片真实格式。客户端声明的扩展名与 Content-Type 都不可信。</summary>
public static class ImageContentType
{
    /// <summary>识别所需的最少字节数</summary>
    public const int HeaderLength = 12;

    /// <summary>返回内容的真实 MIME 类型；不是受支持的图片，或与扩展名不符时返回 null。</summary>
    public static string? Detect(ReadOnlySpan<byte> header, string extension)
    {
        if (header.Length < HeaderLength) return null;

        var contentType =
            header.StartsWith((ReadOnlySpan<byte>)[0xFF, 0xD8, 0xFF]) ? "image/jpeg"
            : header.StartsWith((ReadOnlySpan<byte>)[0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A]) ? "image/png"
            : header.StartsWith("GIF87a"u8) || header.StartsWith("GIF89a"u8) ? "image/gif"
            : header.StartsWith("RIFF"u8) && header[8..].StartsWith("WEBP"u8) ? "image/webp"
            : null;

        var expected = extension.ToLowerInvariant() switch
        {
            ".jpg" or ".jpeg" => "image/jpeg",
            ".png" => "image/png",
            ".gif" => "image/gif",
            ".webp" => "image/webp",
            _ => null
        };
        return contentType == expected ? contentType : null;
    }
}
