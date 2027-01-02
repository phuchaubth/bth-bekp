using System.Collections.Concurrent;
using System.Runtime.InteropServices;
using KioskFingerprint.Helper.Readers.SecuGen;

namespace KioskFingerprint.Helper.Tests.Support;

/// <summary>
/// SDK SecuGen giả (không có file nào của SecuGen): ghi lại từng lời gọi, trả mã do test đặt; lấy ảnh thì chép một ảnh tổng hợp
/// vào vùng nhớ của máy đọc như SDK thật. Kích thước ảnh mặc định như máy đọc giả lập (300 × 400, 500 dpi).
/// </summary>
internal sealed class FakeSecuGenApi : ISecuGenApi
{
    public const nint Handle = 0x5EC0;

    private readonly ConcurrentQueue<string> _calls = new();
    private bool _loaded;

    /// <summary>Lỗi ném ra ở các lần nạp thư viện tiếp theo, lần lượt; hết thì nạp được.</summary>
    public Queue<Exception> LoadErrors { get; } = new();

    public uint EnumerateCode { get; set; }

    public uint DeviceCount { get; set; } = 1;

    public uint? FirstDeviceName { get; set; } = 0x0A;

    public uint InitCode { get; set; }

    public uint OpenCode { get; set; }

    public uint Width { get; set; } = 300;

    public uint Height { get; set; } = 400;

    public uint Dpi { get; set; } = 500;

    /// <summary>Mã của các lần lấy ảnh tiếp theo, lần lượt; hết thì lấy được ảnh (mã 0).</summary>
    public Queue<uint> ImageCodes { get; } = new();

    /// <summary>Số byte SDK ghi quá vùng ảnh (giả lập sai bố cục cấu trúc).</summary>
    public int Overrun { get; set; }

    /// <summary>Lỗi ném ra khi lấy ảnh (ví dụ bản SDK thiếu hàm).</summary>
    public Exception? ImageException { get; set; }

    public uint Quality { get; set; } = 80;

    /// <summary>Mã trả về của SGFPM_SetFakeDetectionLevel; null là bản SDK không có hàm này.</summary>
    public uint? FakeDetectionCode { get; set; }

    public IReadOnlyList<string> Calls => [.. _calls];

    /// <summary>Ảnh SDK chép vào vùng nhớ của máy đọc: không có điểm ảnh 0 nào, để thấy rõ vùng nhớ đã bị xóa trắng hay chưa.</summary>
    public byte[] Image() => [.. Enumerable.Range(0, (int)(Width * Height)).Select(index => (byte)(1 + (index % 251)))];

    public bool EnsureLoaded()
    {
        _calls.Enqueue("EnsureLoaded");
        if (LoadErrors.TryDequeue(out var error))
        {
            throw error;
        }

        if (_loaded)
        {
            return false;
        }

        _loaded = true;
        return true;
    }

    public uint Create(out nint handle)
    {
        _calls.Enqueue("Create");
        handle = Handle;
        return SecuGenCodes.ErrorNone;
    }

    public uint Terminate(nint handle) => Record($"Terminate({handle})", SecuGenCodes.ErrorNone);

    public uint EnumerateDevice(nint handle, out uint count, out uint? firstDeviceName)
    {
        _calls.Enqueue("EnumerateDevice");
        count = EnumerateCode == SecuGenCodes.ErrorNone ? DeviceCount : 0;
        firstDeviceName = EnumerateCode == SecuGenCodes.ErrorNone && DeviceCount > 0 ? FirstDeviceName : null;
        return EnumerateCode;
    }

    public uint Init(nint handle, uint deviceName) => Record($"Init({deviceName})", InitCode);

    public uint OpenDevice(nint handle, uint deviceId) => Record($"OpenDevice({deviceId})", OpenCode);

    public uint CloseDevice(nint handle) => Record($"CloseDevice({handle})", SecuGenCodes.ErrorNone);

    public uint GetDeviceInfo(nint handle, nint info)
    {
        _calls.Enqueue("GetDeviceInfo");
        Marshal.WriteInt32(info, SecuGenCodes.DeviceInfoImageWidthOffset, (int)Width);
        Marshal.WriteInt32(info, SecuGenCodes.DeviceInfoImageHeightOffset, (int)Height);
        Marshal.WriteInt32(info, SecuGenCodes.DeviceInfoImageDpiOffset, (int)Dpi);
        return SecuGenCodes.ErrorNone;
    }

    public uint GetImageEx(nint handle, nint buffer, uint timeout, nint window, uint quality)
    {
        _calls.Enqueue("GetImageEx");
        if (ImageException is { } exception)
        {
            throw exception;
        }

        if (ImageCodes.TryDequeue(out var code) && code != SecuGenCodes.ErrorNone)
        {
            return code;
        }

        var image = Image();
        Marshal.Copy(image, 0, buffer, image.Length);
        for (var index = 0; index < Overrun; index++)
        {
            Marshal.WriteByte(buffer, image.Length + index, 0x11);
        }

        return SecuGenCodes.ErrorNone;
    }

    public uint GetImageQuality(nint handle, uint width, uint height, nint image, out uint quality)
    {
        _calls.Enqueue("GetImageQuality");
        quality = Quality;
        return SecuGenCodes.ErrorNone;
    }

    public uint? SetFakeDetectionLevel(nint handle, int level)
    {
        _calls.Enqueue($"SetFakeDetectionLevel({level})");
        return FakeDetectionCode;
    }

    private uint Record(string call, uint code)
    {
        _calls.Enqueue(call);
        return code;
    }
}
