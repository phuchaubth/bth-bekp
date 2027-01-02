namespace KioskFingerprint.Helper.Readers.SecuGen;

/// <summary>
/// Các lời gọi FDx SDK Pro mà <see cref="SecuGenFingerprintReader"/> dùng. Tách ra để kiểm thử phần đọc (mở, đóng máy đọc, vòng
/// lấy ảnh, xóa trắng vùng nhớ, ghi nhật ký) trên Linux bằng SDK giả; bản thật là <see cref="SecuGenNativeApi"/> (chỉ chạy trên
/// Windows). Vùng nhớ truyền dạng địa chỉ (nint) của mảng ghim do bên gọi cấp. Mã trả về là mã lỗi của SDK (0 là được).
/// </summary>
internal interface ISecuGenApi
{
    /// <summary>
    /// Nạp thư viện nếu chưa nạp; true nếu vừa nạp ở lần gọi này. Nạp không được thì ném <see cref="DllNotFoundException"/>
    /// hoặc <see cref="BadImageFormatException"/>, lần gọi sau thử lại.
    /// </summary>
    bool EnsureLoaded();

    /// <summary>SGFPM_Create.</summary>
    uint Create(out nint handle);

    /// <summary>SGFPM_Terminate.</summary>
    uint Terminate(nint handle);

    /// <summary>
    /// SGFPM_EnumerateDevice: số máy đọc SDK thấy và mã loại (DevName) của máy đầu tiên, null nếu SDK không trả danh sách.
    /// </summary>
    uint EnumerateDevice(nint handle, out uint count, out uint? firstDeviceName);

    /// <summary>SGFPM_Init.</summary>
    uint Init(nint handle, uint deviceName);

    /// <summary>SGFPM_OpenDevice.</summary>
    uint OpenDevice(nint handle, uint deviceId);

    /// <summary>SGFPM_CloseDevice.</summary>
    uint CloseDevice(nint handle);

    /// <summary>SGFPM_GetDeviceInfo, ghi vào <see cref="SecuGenCodes.DeviceInfoBufferSize"/> byte tại <paramref name="info"/>.</summary>
    uint GetDeviceInfo(nint handle, nint info);

    /// <summary>SGFPM_GetImageEx, ghi ảnh vào <paramref name="buffer"/>.</summary>
    uint GetImageEx(nint handle, nint buffer, uint timeout, nint window, uint quality);

    /// <summary>SGFPM_GetImageQuality của ảnh tại <paramref name="image"/>.</summary>
    uint GetImageQuality(nint handle, uint width, uint height, nint image, out uint quality);

    /// <summary>SGFPM_SetFakeDetectionLevel; null nếu bản SDK đã cài không có hàm này.</summary>
    uint? SetFakeDetectionLevel(nint handle, int level);
}
