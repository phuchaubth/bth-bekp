using System.Runtime.InteropServices;
using System.Runtime.Versioning;

namespace KioskFingerprint.Helper.Readers.SecuGen;

/// <summary>
/// Khai báo lời gọi sgfplib.dll (FDx SDK Pro for Windows, bản x64), tự viết theo tài liệu lập trình công khai của SecuGen; kho
/// mã không có file nào của SecuGen. CẦN ĐỐI CHIẾU TRÊN KIOSK CHẠY THỬ (H1): kiểu và thứ tự tham số so với sgfplib.h của bản SDK
/// đã cài. Trên x64 chỉ có một quy ước gọi hàm nên không ghi __stdcall.
/// <para>
/// Chỉ có các hàm mở máy đọc, đọc thông tin máy, lấy ảnh, đo chất lượng ảnh, đóng máy. KHÔNG khai báo hàm trích mẫu vân tay
/// (template, minutiae), đối chiếu, nhận dạng hay nén WSQ: chương trình chỉ lấy một ảnh để in lên phiếu. Kiểm thử
/// (SecuGenAllowlistTests) giữ danh sách này. Hàm chống ngón giả không phải bản SDK nào cũng có nên tìm lúc chạy
/// (<see cref="SecuGenCodes.SetFakeDetectionLevelEntryPoint"/>).
/// </para>
/// Tên thư viện "sgfplib" chỉ là tên để <see cref="SecuGenNativeApi"/> trỏ tới đúng đường dẫn đầy đủ trong cấu hình
/// (SecuGen:LibraryPath); không bao giờ tìm theo PATH hay thư mục làm việc.
/// </summary>
[SupportedOSPlatform("windows")]
internal static unsafe partial class SecuGenNative
{
    public const string LibraryName = "sgfplib";

    /// <summary>DWORD SGFPM_Create(HSGFPM* phFPM).</summary>
    [LibraryImport(LibraryName, EntryPoint = "SGFPM_Create")]
    public static partial uint Create(out nint handle);

    /// <summary>DWORD SGFPM_Terminate(HSGFPM hFPM).</summary>
    [LibraryImport(LibraryName, EntryPoint = "SGFPM_Terminate")]
    public static partial uint Terminate(nint handle);

    /// <summary>
    /// DWORD SGFPM_EnumerateDevice(HSGFPM hFPM, DWORD* ndevs, SGDeviceList** devList). H1: đối chiếu cả số tham số (bản SDK
    /// có thể thêm tham số lọc loại máy); kết quả chỉ dùng để biết mã loại máy, không thấy máy nào vẫn mở máy đọc.
    /// </summary>
    [LibraryImport(LibraryName, EntryPoint = "SGFPM_EnumerateDevice")]
    public static partial uint EnumerateDevice(nint handle, out uint count, out nint list);

    /// <summary>DWORD SGFPM_Init(HSGFPM hFPM, DWORD devName): truyền SG_DEV_AUTO.</summary>
    [LibraryImport(LibraryName, EntryPoint = "SGFPM_Init")]
    public static partial uint Init(nint handle, uint deviceName);

    /// <summary>DWORD SGFPM_OpenDevice(HSGFPM hFPM, DWORD devId): truyền USB_AUTO_DETECT.</summary>
    [LibraryImport(LibraryName, EntryPoint = "SGFPM_OpenDevice")]
    public static partial uint OpenDevice(nint handle, uint deviceId);

    /// <summary>DWORD SGFPM_CloseDevice(HSGFPM hFPM).</summary>
    [LibraryImport(LibraryName, EntryPoint = "SGFPM_CloseDevice")]
    public static partial uint CloseDevice(nint handle);

    /// <summary>DWORD SGFPM_GetDeviceInfo(HSGFPM hFPM, SGDeviceInfoParam* pInfo): ghi vào vùng nhớ 256 byte đã xóa trắng.</summary>
    [LibraryImport(LibraryName, EntryPoint = "SGFPM_GetDeviceInfo")]
    public static partial uint GetDeviceInfo(nint handle, byte* info);

    /// <summary>DWORD SGFPM_GetImageEx(HSGFPM hFPM, BYTE* buffer, DWORD timeout, HWND dispWnd, DWORD quality).</summary>
    [LibraryImport(LibraryName, EntryPoint = "SGFPM_GetImageEx")]
    public static partial uint GetImageEx(nint handle, byte* buffer, uint timeout, nint window, uint quality);

    /// <summary>DWORD SGFPM_GetImageQuality(HSGFPM hFPM, DWORD width, DWORD height, BYTE* imgBuf, DWORD* quality).</summary>
    [LibraryImport(LibraryName, EntryPoint = "SGFPM_GetImageQuality")]
    public static partial uint GetImageQuality(nint handle, uint width, uint height, byte* image, out uint quality);
}
