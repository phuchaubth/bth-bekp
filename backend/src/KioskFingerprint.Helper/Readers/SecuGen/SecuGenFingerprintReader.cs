using System.Buffers.Binary;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using Microsoft.Extensions.Logging;

namespace KioskFingerprint.Helper.Readers.SecuGen;

/// <summary>
/// Máy đọc SecuGen đã chọn trong kế hoạch, qua FDx SDK Pro for Windows đã cài trên kiosk (<see cref="SecuGenNativeApi"/>). Mỗi lần kiểm
/// tra hay lấy dấu: tạo đối tượng SDK, mở máy đọc (SG_DEV_AUTO, USB_AUTO_DETECT), đọc kích thước ảnh, rồi luôn đóng máy và hủy
/// đối tượng trong finally, nên rút cắm máy đọc giữa chừng không làm treo lần sau. Tất cả các bước của một lần chạy trên cùng
/// một luồng (<see cref="CaptureCoordinator"/>). Hằng số và bố cục cấu trúc ở <see cref="SecuGenCodes"/>: CẦN ĐỐI CHIẾU TRÊN
/// KIOSK CHẠY THỬ (H1). Lớp này không gọi thẳng thư viện nào (qua <see cref="ISecuGenApi"/>) nên kiểm thử được trên Linux.
/// </summary>
internal sealed class SecuGenFingerprintReader(
    ISecuGenApi sdk,
    string libraryPath,
    int qualityMinimum,
    int fakeDetectionLevel,
    TimeProvider time,
    ImageBufferAllocator allocate,
    ILogger<SecuGenFingerprintReader> logger) : IFingerprintReader
{
    /// <summary>Mỗi lần gọi SGFPM_GetImageEx chờ tối đa chừng này, để hủy từ trang kiosk có tác dụng trong khoảng 1 giây.</summary>
    public static readonly TimeSpan Slice = TimeSpan.FromSeconds(1);

    /// <summary>Vùng đệm sau ảnh, tô sẵn một giá trị: SDK ghi đè vào đây nghĩa là kích thước ảnh đọc sai, coi như máy đọc lỗi.</summary>
    internal const int CanarySize = 4096;

    internal const byte CanaryValue = 0xA5;

    private readonly Lock _logGate = new();
    private string? _lastLibraryError;
    private string? _lastSdkError;
    private string? _lastDeviceList;
    private bool _oddSizeLogged;
    private bool _fakeDetectionLogged;

    public string Description => $"SecuGen ({libraryPath})";

    public ReaderProbe Probe()
    {
        if (!EnsureLibrary())
        {
            return ReaderProbe.Failed(ReaderProblem.SdkMissing);
        }

        var session = new Session();
        try
        {
            var code = Open(session);
            if (code != SecuGenCodes.ErrorNone)
            {
                NoteSdkError("mở máy đọc", code);
                return ReaderProbe.Failed(SecuGenCodes.ProblemFor(code));
            }

            return Plausible(session)
                ? ReaderProbe.Ready(new ReaderInfo(SecuGenCodes.ModelName(session.DeviceName), (int)session.Width, (int)session.Height, (int)session.Dpi))
                : ReaderProbe.Failed(ReaderProblem.ReaderError);
        }
        catch (Exception ex) when (IsSdkProblem(ex))
        {
            NoteLibraryError(ex);
            return ReaderProbe.Failed(ReaderProblem.SdkMissing);
        }
        finally
        {
            Close(session);
        }
    }

    public CaptureOutcome Capture(TimeSpan timeout, CancellationToken cancellationToken)
    {
        if (!EnsureLibrary())
        {
            return CaptureOutcome.Failed(CaptureError.SdkMissing);
        }

        var session = new Session();
        byte[]? buffer = null;
        try
        {
            var code = Open(session);
            if (code != SecuGenCodes.ErrorNone)
            {
                NoteSdkError("mở máy đọc", code);
                return CaptureOutcome.Failed(SecuGenCodes.CaptureErrorFor(code));
            }

            if (!Plausible(session))
            {
                return CaptureOutcome.Failed(CaptureError.ReaderError);
            }

            ApplyFakeDetection(session.Handle);

            var size = (int)(session.Width * session.Height);
            buffer = allocate(size + CanarySize);
            buffer.AsSpan(0, size).Clear();
            buffer.AsSpan(size).Fill(CanaryValue);
            var image = Marshal.UnsafeAddrOfPinnedArrayElement(buffer, 0);
            var handle = session.Handle;
            var width = session.Width;
            var height = session.Height;
            var guarded = buffer;
            var result = SecuGenCaptureLoop.Run(
                timeout,
                Slice,
                qualityMinimum,
                time,
                cancellationToken,
                milliseconds =>
                {
                    var status = sdk.GetImageEx(handle, image, milliseconds, 0, SecuGenCodes.PresenceQuality);
                    return guarded.AsSpan(size).IndexOfAnyExcept(CanaryValue) < 0 ? status : SecuGenCodes.HelperBufferOverrun;
                },
                (out uint quality) => sdk.GetImageQuality(handle, width, height, image, out quality));
            if (result.Error is { } error)
            {
                if (result.SdkCode != SecuGenCodes.ErrorNone)
                {
                    NoteSdkError("lấy ảnh", result.SdkCode);
                }

                return CaptureOutcome.Failed(error);
            }

            var pixels = allocate(size);
            buffer.AsSpan(0, size).CopyTo(pixels);
            return CaptureOutcome.Captured(pixels, (int)width, (int)height, (int)session.Dpi, (int)result.Quality);
        }
        catch (Exception ex) when (IsSdkProblem(ex))
        {
            NoteLibraryError(ex);
            return CaptureOutcome.Failed(CaptureError.SdkMissing);
        }
        finally
        {
            if (buffer is not null)
            {
                CryptographicOperations.ZeroMemory(buffer);
            }

            Close(session);
        }
    }

    private static bool IsSdkProblem(Exception exception) =>
        exception is DllNotFoundException or EntryPointNotFoundException or BadImageFormatException;

    private void Close(Session session)
    {
        if (session.Handle == 0)
        {
            return;
        }

        if (session.Opened)
        {
            _ = sdk.CloseDevice(session.Handle);
        }

        _ = sdk.Terminate(session.Handle);
    }

    /// <summary>Nạp thư viện một lần cho cả chương trình; lỗi thì báo sdk_missing và thử lại ở lần gọi sau (CNTT cài SDK sau).</summary>
    private bool EnsureLibrary()
    {
        try
        {
            if (sdk.EnsureLoaded())
            {
                logger.LogInformation("BTH-DOP DiemChi: đã nạp thư viện SecuGen {Path}.", libraryPath);
            }

            return true;
        }
        catch (Exception ex) when (ex is DllNotFoundException or BadImageFormatException)
        {
            NoteLibraryError(ex);
            return false;
        }
    }

    /// <summary>Mở máy đọc; trả mã của SDK (0 là mở được). Dù lỗi, <see cref="Close"/> vẫn phải được gọi.</summary>
    private uint Open(Session session)
    {
        var code = sdk.Create(out var handle);
        session.Handle = handle;
        if (code != SecuGenCodes.ErrorNone)
        {
            return code;
        }

        if (handle == 0)
        {
            return SecuGenCodes.ErrorCreationFailed;
        }

        // Liệt kê chỉ để biết mã loại máy (ghi nhật ký, tên mẫu máy), không quyết định gì: liệt kê lỗi hay không thấy máy nào
        // thì vẫn mở máy đọc (SG_DEV_AUTO); SGFPM_OpenDevice mới là bước báo thiếu máy đọc.
        code = sdk.EnumerateDevice(handle, out var count, out var firstDeviceName);
        if (code == SecuGenCodes.ErrorNone && count > 0)
        {
            session.DeviceName = firstDeviceName;
        }

        NoteDeviceList(code, count, firstDeviceName);

        code = sdk.Init(handle, SecuGenCodes.DeviceAuto);
        if (code != SecuGenCodes.ErrorNone)
        {
            return code;
        }

        code = sdk.OpenDevice(handle, SecuGenCodes.UsbAutoDetect);
        if (code != SecuGenCodes.ErrorNone)
        {
            return code;
        }

        session.Opened = true;
        var info = GC.AllocateArray<byte>(SecuGenCodes.DeviceInfoBufferSize, pinned: true);
        code = sdk.GetDeviceInfo(handle, Marshal.UnsafeAddrOfPinnedArrayElement(info, 0));
        if (code != SecuGenCodes.ErrorNone)
        {
            return code;
        }

        session.Width = BinaryPrimitives.ReadUInt32LittleEndian(info.AsSpan(SecuGenCodes.DeviceInfoImageWidthOffset));
        session.Height = BinaryPrimitives.ReadUInt32LittleEndian(info.AsSpan(SecuGenCodes.DeviceInfoImageHeightOffset));
        session.Dpi = BinaryPrimitives.ReadUInt32LittleEndian(info.AsSpan(SecuGenCodes.DeviceInfoImageDpiOffset));
        lock (_logGate)
        {
            _lastSdkError = null;
        }

        return SecuGenCodes.ErrorNone;
    }

    private bool Plausible(Session session)
    {
        if (SecuGenCodes.IsPlausible(session.Width, session.Height, session.Dpi))
        {
            return true;
        }

        lock (_logGate)
        {
            if (_oddSizeLogged)
            {
                return false;
            }

            _oddSizeLogged = true;
        }

        logger.LogWarning(
            "BTH-DOP DiemChi: máy đọc SecuGen báo kích thước ảnh lạ ({Width} × {Height}, {Dpi} dpi); kiểm lại bố cục SGDeviceInfoParam với bản SDK đã cài.",
            session.Width,
            session.Height,
            session.Dpi);
        return false;
    }

    /// <summary>Bật chống ngón giả nếu cấu hình yêu cầu; bản SDK không có hàm này thì ghi nhật ký một lần và lấy dấu như thường.</summary>
    private void ApplyFakeDetection(nint handle)
    {
        if (fakeDetectionLevel <= 0)
        {
            return;
        }

        if (sdk.SetFakeDetectionLevel(handle, fakeDetectionLevel) is not { } code)
        {
            lock (_logGate)
            {
                if (_fakeDetectionLogged)
                {
                    return;
                }

                _fakeDetectionLogged = true;
            }

            logger.LogWarning(
                "BTH-DOP DiemChi: bản SDK SecuGen đã cài không có {Function}; lấy dấu không có chống ngón giả.",
                SecuGenCodes.SetFakeDetectionLevelEntryPoint);
            return;
        }

        if (code != SecuGenCodes.ErrorNone)
        {
            NoteSdkError("đặt mức chống ngón giả", code);
        }
    }

    /// <summary>
    /// Ghi kết quả liệt kê máy đọc khi đổi (lần đầu, cắm máy khác, SDK thôi thấy máy): mã loại máy để điền bảng tên mẫu máy khi
    /// chạy thử (H2); không thấy máy nào hay liệt kê lỗi để biết vì sao, nhưng chương trình vẫn thử mở máy đọc.
    /// </summary>
    private void NoteDeviceList(uint code, uint count, uint? firstDeviceName)
    {
        var state = code != SecuGenCodes.ErrorNone ? $"lỗi {code}"
            : count == 0 ? "không có máy"
            : firstDeviceName is { } seen ? $"máy {seen}" : "không rõ";
        lock (_logGate)
        {
            if (state == _lastDeviceList)
            {
                return;
            }

            _lastDeviceList = state;
        }

        if (code != SecuGenCodes.ErrorNone)
        {
            logger.LogWarning("BTH-DOP DiemChi: SDK SecuGen trả mã {Code} khi liệt kê máy đọc; vẫn thử mở máy đọc (SG_DEV_AUTO).", code);
        }
        else if (count == 0)
        {
            logger.LogInformation("BTH-DOP DiemChi: SDK SecuGen không liệt kê được máy đọc nào; vẫn thử mở máy đọc (SG_DEV_AUTO).");
        }
        else if (firstDeviceName is { } deviceName)
        {
            logger.LogInformation(
                "BTH-DOP DiemChi: máy đọc SecuGen mã loại {DeviceName} (0x{DeviceNameHex:X2}), tên hiển thị {Model}.",
                deviceName,
                deviceName,
                SecuGenCodes.ModelName(deviceName));
        }
    }

    private void NoteSdkError(string step, uint code)
    {
        var text = $"{step}:{code}";
        lock (_logGate)
        {
            if (text == _lastSdkError)
            {
                return;
            }

            _lastSdkError = text;
        }

        logger.LogWarning("BTH-DOP DiemChi: SDK SecuGen trả mã {Code} khi {Step}.", code, step);
    }

    private void NoteLibraryError(Exception exception)
    {
        var text = $"{exception.GetType().Name}: {exception.Message}";
        lock (_logGate)
        {
            if (text == _lastLibraryError)
            {
                return;
            }

            _lastLibraryError = text;
        }

        logger.LogWarning("BTH-DOP DiemChi: không dùng được thư viện SecuGen {Path} ({Error}).", libraryPath, text);
    }

    /// <summary>Một lần mở máy đọc: đối tượng SDK, đã mở chưa, thông tin máy.</summary>
    private sealed class Session
    {
        public nint Handle { get; set; }

        public bool Opened { get; set; }

        public uint? DeviceName { get; set; }

        public uint Width { get; set; }

        public uint Height { get; set; }

        public uint Dpi { get; set; }
    }
}
