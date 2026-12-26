namespace KioskFingerprint.Helper.Readers.SecuGen;

/// <summary>
/// Hằng số và bố cục cấu trúc của FDx SDK Pro for Windows (SecuGen), tự viết theo tài liệu lập trình công khai của SecuGen:
/// kho mã và gói cài không có file nào của SecuGen.
/// <para>
/// CẦN ĐỐI CHIẾU TRÊN KIOSK CHẠY THỬ (H1): mọi giá trị dưới đây phải so với sgfplib.h của bản SDK đã cài trên kiosk trước khi
/// dùng thật. Chỗ nào khác thì sửa ở đây và trong <see cref="SecuGenNative"/>, không đoán.
/// </para>
/// Lớp này không gọi thư viện nào nên kiểm thử được trên Linux.
/// </summary>
internal static class SecuGenCodes
{
    // --- SGFDxDeviceName (cần đối chiếu trên kiosk chạy thử) ---

    /// <summary>SG_DEV_AUTO: SDK tự nhận loại máy đọc SecuGen đã chọn trong kế hoạch đang cắm, truyền cho SGFPM_Init.</summary>
    public const uint DeviceAuto = 0xFF;

    // --- SGPPPortAddr (cần đối chiếu trên kiosk chạy thử) ---

    /// <summary>USB_AUTO_DETECT (0x3BC + 1): SGFPM_OpenDevice mở máy đọc USB đầu tiên tìm thấy.</summary>
    public const uint UsbAutoDetect = 0x3BC + 1;

    // --- SGFDxErrorCode (cần đối chiếu trên kiosk chạy thử) ---

    public const uint ErrorNone = 0;

    public const uint ErrorCreationFailed = 1;

    public const uint ErrorDllLoadFailed = 5;

    public const uint ErrorDriverDllLoadFailed = 6;

    public const uint ErrorAlgorithmDllLoadFailed = 7;

    public const uint ErrorSystemLoadFailed = 51;

    /// <summary>SGFDX_ERROR_TIME_OUT: hết thời gian chờ mà chưa có ảnh (chưa đặt ngón tay).</summary>
    public const uint ErrorTimeout = 54;

    /// <summary>SGFDX_ERROR_DEVICE_NOT_FOUND: chưa cắm hoặc vừa rút máy đọc.</summary>
    public const uint ErrorDeviceNotFound = 55;

    public const uint ErrorDriverLoadFailed = 56;

    /// <summary>SGFDX_ERROR_FAKE_FINGER: máy đọc nghi ngón giả (khi đã bật chống ngón giả).</summary>
    public const uint ErrorFakeFinger = 62;

    /// <summary>Không phải mã của SDK: SDK ghi quá vùng ảnh (sai bố cục hay kích thước), coi như máy đọc lỗi.</summary>
    public const uint HelperBufferOverrun = 0xFFFF0001;

    // --- SGDeviceInfoParam (cần đối chiếu trên kiosk chạy thử) ---
    // DWORD DeviceID; BYTE DeviceSN[16]; DWORD ComPort; DWORD ComSpeed; DWORD ImageWidth; DWORD ImageHeight; DWORD Contrast;
    // DWORD Brightness; DWORD Gain; DWORD ImageDPI; DWORD FWVersion; → 56 byte, các trường DWORD căn 4 byte.

    /// <summary>Vùng nhớ truyền cho SGFPM_GetDeviceInfo: lớn hơn hẳn 56 byte để SDK bản khác có thêm trường cũng không ghi tràn.</summary>
    public const int DeviceInfoBufferSize = 256;

    public const int DeviceInfoImageWidthOffset = 28;

    public const int DeviceInfoImageHeightOffset = 32;

    public const int DeviceInfoImageDpiOffset = 48;

    // --- SGDeviceList (cần đối chiếu trên kiosk chạy thử) ---
    // DWORD DevName; DWORD DevID; WORD DevType; BYTE DevSN[16]. Chỉ đọc DevName của máy đầu tiên.

    public const int DeviceListNameOffset = 0;

    /// <summary>
    /// Ngưỡng chất lượng truyền cho SGFPM_GetImageEx: SDK trả ảnh ngay khi có ngón tay (chất lượng từ 1); chương trình tự đo
    /// chất lượng (SGFPM_GetImageQuality) và so với SecuGen:QualityMinimum để phân biệt "không thấy ngón tay" với "ảnh chưa rõ".
    /// Chỉnh khi chạy thử nếu máy đọc báo có ngón tay khi mặt kính chỉ bẩn.
    /// </summary>
    public const uint PresenceQuality = 1;

    /// <summary>Hàm chống ngón giả: không phải bản SDK nào cũng có, nên tìm lúc chạy (NativeLibrary.TryGetExport).</summary>
    public const string SetFakeDetectionLevelEntryPoint = "SGFPM_SetFakeDetectionLevel";

    /// <summary>Tên hiển thị khi chưa biết mã loại máy.</summary>
    public const string UnknownModel = "SecuGen";

    /// <summary>
    /// Mã loại máy (DevName của SGFPM_EnumerateDevice) → tên mẫu máy hiện trong hộp "Dành cho nhân viên". Để trống tới khi chạy
    /// thử (H2): nhật ký sự kiện ghi mã loại máy đọc thấy được, CNTT gửi lại để điền tên mẫu máy đọc SecuGen đã chọn trong kế
    /// hoạch. Chưa có thì hiện "SecuGen", máy đọc vẫn dùng được.
    /// </summary>
    private static readonly Dictionary<uint, string> KnownModels = [];

    /// <summary>Kích thước ảnh hợp lý (máy chủ nhận 100–1000 điểm ảnh mỗi cạnh); ngoài khoảng này coi như đọc sai bố cục.</summary>
    public static bool IsPlausible(uint width, uint height, uint dpi) =>
        width is >= 100 and <= 1000 && height is >= 100 and <= 1000 && dpi is >= 200 and <= 1200;

    public static string ModelName(uint? deviceName) =>
        deviceName is { } name && KnownModels.TryGetValue(name, out var model) ? model : UnknownModel;

    /// <summary>Mã lỗi của SDK khi mở, kiểm tra máy đọc → lý do báo trang kiosk.</summary>
    public static ReaderProblem ProblemFor(uint code) => code switch
    {
        ErrorDeviceNotFound => ReaderProblem.ReaderMissing,
        ErrorCreationFailed or ErrorDllLoadFailed or ErrorDriverDllLoadFailed or ErrorAlgorithmDllLoadFailed
            or ErrorSystemLoadFailed or ErrorDriverLoadFailed => ReaderProblem.SdkMissing,
        _ => ReaderProblem.ReaderError,
    };

    /// <summary>Mã lỗi của SDK khi đang lấy dấu → lỗi báo trang kiosk.</summary>
    public static CaptureError CaptureErrorFor(uint code) => code == ErrorFakeFinger
        ? CaptureError.FakeFinger
        : ReaderProblems.ToCaptureError(ProblemFor(code));
}
