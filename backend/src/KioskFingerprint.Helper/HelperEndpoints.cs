using System.Reflection;
using KioskFingerprint.Helper.Readers;
using Microsoft.AspNetCore.Http;
using Microsoft.Net.Http.Headers;

namespace KioskFingerprint.Helper;

/// <summary>Trả lời GET /v1/status (giao kèo 1).</summary>
internal sealed record StatusResponse(int Contract, string HelperVersion, bool Ready, bool Busy, ReaderResponse? Reader, string? Problem);

/// <summary>Máy đọc đang cắm: tên mẫu máy, kích thước ảnh, độ phân giải.</summary>
internal sealed record ReaderResponse(string Model, int Width, int Height, int Dpi);

/// <summary>Trả lời POST /v1/capture thành công: ảnh PNG xám 8 bit dạng Base64 (không có tiền tố <c>data:</c>).</summary>
internal sealed record CaptureResponse(int Contract, string Image, int Width, int Height, int Dpi, int Quality);

/// <summary>Trả lời lỗi: <c>{ "error": "mã" }</c>.</summary>
internal sealed record HelperErrorResponse(string Error);

/// <summary>
/// Giao kèo 1 giữa trang kiosk và chương trình điểm chỉ (docs/api.md §6g1). Chỉ hai đường dẫn: GET /v1/status và
/// POST /v1/capture; đường dẫn khác 404, phương thức khác 405 (do bộ định tuyến trả).
/// </summary>
internal static class HelperEndpoints
{
    public const int Contract = 1;

    /// <summary>Thân yêu cầu lấy dấu tối đa 1 KB (trang gửi <c>{}</c>, nội dung không dùng).</summary>
    public const int MaxRequestBodyBytes = 1024;

    public static readonly string HelperVersion =
        typeof(HelperEndpoints).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion
        ?? typeof(HelperEndpoints).Assembly.GetName().Version?.ToString()
        ?? "0";

    public static async Task<IResult> StatusAsync(CaptureCoordinator coordinator)
    {
        ArgumentNullException.ThrowIfNull(coordinator);
        var status = await coordinator.ProbeAsync().ConfigureAwait(false);
        var reader = status.Reader is { } info ? new ReaderResponse(info.Model, info.Width, info.Height, info.Dpi) : null;
        return TypedResults.Json(new StatusResponse(
            Contract,
            HelperVersion,
            status.Ready,
            status.Busy,
            status.Ready ? reader : null,
            status.Problem is { } problem ? ProblemCode(problem) : null));
    }

    public static async Task<IResult> CaptureAsync(HttpContext context, CaptureCoordinator coordinator)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(coordinator);
        var request = context.Request;
        if (!MediaTypeHeaderValue.TryParse(request.ContentType, out var mediaType)
            || !mediaType.MediaType.Equals("application/json", StringComparison.OrdinalIgnoreCase))
        {
            return Error(StatusCodes.Status415UnsupportedMediaType, "content_type");
        }

        if (request.ContentLength > MaxRequestBodyBytes || !await BodyWithinLimitAsync(request, context.RequestAborted).ConfigureAwait(false))
        {
            return Error(StatusCodes.Status413PayloadTooLarge, "too_large");
        }

        var result = await coordinator.CaptureAsync(context.RequestAborted).ConfigureAwait(false);
        if (result.Error is { } error)
        {
            return Error(ErrorStatus(error), ErrorCode(error));
        }

        // Mảng PNG bị xóa trắng ngay khi đổi sang Base64; chuỗi Base64 của .NET không xóa được (chấp nhận).
        var image = result.TakeBase64();
        return TypedResults.Json(new CaptureResponse(Contract, image, result.Width, result.Height, result.Dpi, result.Quality));
    }

    public static string ErrorCode(CaptureError error) => error switch
    {
        CaptureError.Busy => "busy",
        CaptureError.NoFinger => "no_finger",
        CaptureError.PoorQuality => "poor_quality",
        CaptureError.FakeFinger => "fake_finger",
        CaptureError.ReaderMissing => "reader_missing",
        CaptureError.SdkMissing => "sdk_missing",
        CaptureError.ReaderError => "reader_error",
        CaptureError.Cancelled => "cancelled",
        _ => throw new ArgumentOutOfRangeException(nameof(error), error, null),
    };

    public static int ErrorStatus(CaptureError error) => error switch
    {
        CaptureError.Busy => StatusCodes.Status409Conflict,
        CaptureError.NoFinger or CaptureError.PoorQuality or CaptureError.FakeFinger => StatusCodes.Status422UnprocessableEntity,
        CaptureError.ReaderMissing or CaptureError.SdkMissing => StatusCodes.Status503ServiceUnavailable,
        CaptureError.ReaderError => StatusCodes.Status500InternalServerError,
        CaptureError.Cancelled => StatusCodes.Status499ClientClosedRequest,
        _ => throw new ArgumentOutOfRangeException(nameof(error), error, null),
    };

    public static string ProblemCode(ReaderProblem problem) => problem switch
    {
        ReaderProblem.ReaderMissing => "reader_missing",
        ReaderProblem.SdkMissing => "sdk_missing",
        ReaderProblem.ReaderError => "reader_error",
        _ => throw new ArgumentOutOfRangeException(nameof(problem), problem, null),
    };

    private static IResult Error(int status, string code) => TypedResults.Json(new HelperErrorResponse(code), statusCode: status);

    /// <summary>Đọc hết thân yêu cầu (không giữ lại), báo false khi dài quá 1 KB (kể cả khi gửi không có Content-Length).</summary>
    private static async Task<bool> BodyWithinLimitAsync(HttpRequest request, CancellationToken cancellationToken)
    {
        var buffer = new byte[MaxRequestBodyBytes + 1];
        var total = 0;
        try
        {
            while (true)
            {
                var read = await request.Body.ReadAsync(buffer.AsMemory(Math.Min(total, MaxRequestBodyBytes)), cancellationToken).ConfigureAwait(false);
                if (read == 0)
                {
                    return true;
                }

                total += read;
                if (total > MaxRequestBodyBytes)
                {
                    return false;
                }
            }
        }
        catch (BadHttpRequestException ex) when (ex.StatusCode == StatusCodes.Status413PayloadTooLarge)
        {
            // Kestrel đã chặn ở MaxRequestBodySize.
            return false;
        }
    }
}
