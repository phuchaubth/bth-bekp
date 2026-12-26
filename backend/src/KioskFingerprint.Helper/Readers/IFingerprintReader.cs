namespace KioskFingerprint.Helper.Readers;

/// <summary>
/// Máy đọc vân tay. Mỗi lần gọi tự mở máy đọc và đóng lại khi xong; <see cref="CaptureCoordinator"/> bảo đảm mỗi lúc chỉ một
/// lời gọi và chạy trên luồng riêng. Không trích mẫu vân tay, không đối chiếu: chỉ lấy một ảnh xám.
/// </summary>
internal interface IFingerprintReader
{
    /// <summary>Mô tả ngắn cho nhật ký (loại máy đọc, đường dẫn thư viện); không có dữ liệu người bệnh.</summary>
    string Description { get; }

    /// <summary>Máy đọc có sẵn sàng không (mở, đọc thông tin rồi đóng). Không lấy dấu.</summary>
    ReaderProbe Probe();

    /// <summary>
    /// Chờ ngón tay tối đa <paramref name="timeout"/> rồi lấy một ảnh xám 8 bit. Hủy <paramref name="cancellationToken"/> (trang
    /// kiosk thôi chờ) thì dừng trong khoảng một giây. Ảnh trả về là mảng ghim (<see cref="ImageBufferAllocator"/>), thuộc về
    /// bên gọi; bên gọi xóa trắng sau khi dùng (<see cref="CaptureCoordinator.Encode"/>).
    /// </summary>
    CaptureOutcome Capture(TimeSpan timeout, CancellationToken cancellationToken);
}

/// <summary>Lý do máy đọc chưa dùng được (mã <c>problem</c> của GET /v1/status).</summary>
internal enum ReaderProblem
{
    ReaderMissing,
    SdkMissing,
    ReaderError,
}

/// <summary>Lý do lấy dấu không được (mã <c>error</c> của POST /v1/capture).</summary>
internal enum CaptureError
{
    Busy,
    NoFinger,
    PoorQuality,
    FakeFinger,
    ReaderMissing,
    SdkMissing,
    ReaderError,

    /// <summary>Trang kiosk đã thôi chờ (rời màn hình, người bệnh bấm "Ký tay thay"...).</summary>
    Cancelled,
}

/// <summary>Thông tin máy đọc trả cho trang kiosk: tên mẫu máy, kích thước ảnh, độ phân giải. Không có số sê-ri.</summary>
internal sealed record ReaderInfo(string Model, int Width, int Height, int Dpi);

/// <summary>Kết quả kiểm tra máy đọc: sẵn sàng (có <see cref="Reader"/>) hoặc một <see cref="Problem"/>.</summary>
internal sealed record ReaderProbe(ReaderInfo? Reader, ReaderProblem? Problem)
{
    public static ReaderProbe Ready(ReaderInfo reader) => new(reader, null);

    public static ReaderProbe Failed(ReaderProblem problem) => new(null, problem);
}

/// <summary>
/// Kết quả lấy dấu: ảnh xám thô (mỗi điểm ảnh một byte, từng dòng liền nhau) kèm kích thước, độ phân giải, chất lượng; hoặc
/// một <see cref="Error"/>.
/// </summary>
internal sealed class CaptureOutcome
{
    private CaptureOutcome(byte[]? pixels, int width, int height, int dpi, int quality, CaptureError? error)
    {
        Pixels = pixels;
        Width = width;
        Height = height;
        Dpi = dpi;
        Quality = quality;
        Error = error;
    }

    public byte[]? Pixels { get; }

    public int Width { get; }

    public int Height { get; }

    public int Dpi { get; }

    /// <summary>Chất lượng ảnh 0–100 theo máy đọc.</summary>
    public int Quality { get; }

    public CaptureError? Error { get; }

    public static CaptureOutcome Captured(byte[] pixels, int width, int height, int dpi, int quality)
    {
        ArgumentNullException.ThrowIfNull(pixels);
        return new(pixels, width, height, dpi, quality, null);
    }

    /// <summary>Lấy dấu không được: không bao giờ mang điểm ảnh.</summary>
    public static CaptureOutcome Failed(CaptureError error) => new(null, 0, 0, 0, 0, error);
}

/// <summary>Máy đọc không dùng được trên máy này (SecuGen khi chạy ngoài Windows): luôn báo một lỗi, không gọi gì.</summary>
internal sealed class UnavailableFingerprintReader(string description, ReaderProblem problem) : IFingerprintReader
{
    public string Description => description;

    public ReaderProbe Probe() => ReaderProbe.Failed(problem);

    public CaptureOutcome Capture(TimeSpan timeout, CancellationToken cancellationToken) =>
        CaptureOutcome.Failed(ReaderProblems.ToCaptureError(problem));
}

internal static class ReaderProblems
{
    public static CaptureError ToCaptureError(ReaderProblem problem) => problem switch
    {
        ReaderProblem.ReaderMissing => CaptureError.ReaderMissing,
        ReaderProblem.SdkMissing => CaptureError.SdkMissing,
        _ => CaptureError.ReaderError,
    };
}
