using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using MarketOurs.DataAPI.Attributes;
using MarketOurs.DataAPI.Exceptions;
using MarketOurs.WebAPI.Controllers;
using MarketOurs.WebAPI.Filters;
using MarketOurs.WebAPI.Services;
using Microsoft.Net.Http.Headers;

namespace MarketOurs.WebAPI.Middlewares;

/// <summary>对显式标记的 JSON 响应进行脱敏，失败时不发送未脱敏内容。</summary>
public class DataMaskingMiddleware(
    RequestDelegate next,
    ILogger<DataMaskingMiddleware> logger,
    DataMaskingService maskingService)
{
    // Fixed response: do not interpolate potentially sensitive exception text or response data.
    private static readonly byte[] FailureBody = Encoding.UTF8.GetBytes(
        "{\"code\":500,\"message\":\"Response masking failed\",\"error\":\"Response masking failed\"}");

    // Same wire format as GlobalExceptionMiddleware.
    private static readonly JsonSerializerOptions BusinessErrorJson = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping
    };

    /// <summary>中间件执行方法。</summary>
    public async Task InvokeAsync(HttpContext context)
    {
        var endpoint = context.GetEndpoint();
        var dataMaskingAttr = endpoint?.Metadata.GetMetadata<DataMaskingAttribute>();
        var ignoreMaskingAttr = endpoint?.Metadata.GetMetadata<IgnoreDataMaskingAttribute>();

        if (ignoreMaskingAttr != null || dataMaskingAttr == null || IsExcludedPath(context))
        {
            await next(context);
            return;
        }

        var response = context.Response;
        var originalResponseStream = response.Body;
        using var memoryStream = new MemoryStream();
        byte[]? output = null;
        var endpointCompleted = false;
        try
        {
            response.Body = memoryStream;
            await next(context);
            endpointCompleted = true;

            // The opted-in endpoint is JSON-only; an empty response is safe to preserve.
            if (memoryStream.Length == 0)
            {
                if (!HttpMethods.IsHead(context.Request.Method) &&
                    response.StatusCode is not (StatusCodes.Status204NoContent or StatusCodes.Status304NotModified))
                    response.ContentLength = 0;
                return;
            }

            if (HttpMethods.IsHead(context.Request.Method) ||
                response.StatusCode is StatusCodes.Status204NoContent or StatusCodes.Status304NotModified)
            {
                response.ContentLength = null;
                return;
            }

            if (!MediaTypeHeaderValue.TryParse(response.ContentType, out var contentType) ||
                !IsJson(contentType.MediaType.Value) ||
                response.Headers.ContainsKey(HeaderNames.ContentEncoding))
                throw new InvalidOperationException("Unsupported response representation");

            memoryStream.Position = 0;
            // Throw for malformed UTF-8 rather than silently replacing bytes.
            using var reader = new StreamReader(memoryStream, new UTF8Encoding(false, true), false, leaveOpen: true);
            var responseBody = await reader.ReadToEndAsync(context.RequestAborted);
            output = Encoding.UTF8.GetBytes(maskingService.MaskJson(responseBody));
            // Old validators/length describe the unmasked entity. Compression may clear the new length.
            ClearEntityHeaders(response);
            response.ContentLength = output.Length;
        }
        catch (OperationCanceledException) when (context.RequestAborted.IsCancellationRequested)
        {
            context.Abort();
            return;
        }
        catch (CustomException ex) when (!endpointCompleted && !response.HasStarted &&
                                         ex.HttpStatusCode is >= 400 and <= 599)
        {
            // Keep the endpoint's business status and code, but discard the buffer and the exception's
            // own message and detail: either may carry PII. The code's default message is fixed text.
            logger.LogWarning("Masked endpoint business error ({ExceptionType}, {StatusCode}, {ErrorCode})",
                ex.GetType().Name, ex.HttpStatusCode, ex.ErrorCode);
            output = JsonSerializer.SerializeToUtf8Bytes(ApiResponse<object>.Fail(
                ex.HttpStatusCode, ex.ErrorCode, requestId: context.TraceIdentifier), BusinessErrorJson);
            ClearEntityHeaders(response);
            response.Headers.Remove(HeaderNames.ContentEncoding);
            response.StatusCode = ex.HttpStatusCode;
            response.ContentType = "application/json; charset=utf-8";
            response.ContentLength = output.Length;
        }
        catch (Exception ex)
        {
            // Exception messages and JSON can contain PII; deliberately never attach ex or raw body.
            logger.LogError("Response masking failed ({ExceptionType})", ex.GetType().Name);
            if (response.HasStarted)
            {
                context.Abort();
                return;
            }

            ClearEntityHeaders(response);
            response.Headers.Remove(HeaderNames.ContentEncoding);
            response.StatusCode = StatusCodes.Status500InternalServerError;
            response.ContentType = "application/json; charset=utf-8";
            response.ContentLength = FailureBody.Length;
            output = FailureBody;
        }
        finally
        {
            response.Body = originalResponseStream;
        }

        // Only safe, fully transformed bytes (or a fixed error) reach the actual response stream.
        if (output != null)
        {
            try
            {
                await originalResponseStream.WriteAsync(output, context.RequestAborted);
            }
            catch (Exception ex)
            {
                logger.LogError("Masked response delivery failed ({ExceptionType})", ex.GetType().Name);
                context.Abort();
            }
        }
    }

    private static bool IsJson(string? mediaType) =>
        string.Equals(mediaType, "application/json", StringComparison.OrdinalIgnoreCase) ||
        (mediaType?.StartsWith("application/", StringComparison.OrdinalIgnoreCase) == true &&
         mediaType.EndsWith("+json", StringComparison.OrdinalIgnoreCase));

    private static void ClearEntityHeaders(HttpResponse response)
    {
        response.ContentLength = null;
        response.Headers.Remove(HeaderNames.ETag);
        response.Headers.Remove(HeaderNames.ContentMD5);
        response.Headers.Remove(HeaderNames.ContentRange);
        response.Headers.Remove(HeaderNames.LastModified);
    }

    private static bool IsExcludedPath(HttpContext context)
    {
        var excludedPaths = new[] { "/api/health", "/api/metrics" };
        return excludedPaths.Any(path => context.Request.Path.StartsWithSegments(path));
    }
}
