using System.Reflection;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;

namespace KioskFingerprint.Helper.Readers.SecuGen;

/// <summary>
/// Lời gọi thật tới sgfplib.dll (FDx SDK Pro for Windows, bản x64) đã cài trên kiosk, qua <see cref="SecuGenNative"/>. Thư viện
/// nạp một lần cho cả chương trình, từ đúng đường dẫn đầy đủ trong cấu hình (<see cref="NativeDllSearch"/>); nạp lỗi thì lần
/// gọi sau thử lại (CNTT cài SDK sau). Tên "sgfplib" chỉ trỏ tới thư viện đã nạp, không bao giờ tìm theo PATH.
/// </summary>
[SupportedOSPlatform("windows")]
internal sealed unsafe class SecuGenNativeApi(string libraryPath) : ISecuGenApi
{
    private static readonly Lock LibraryGate = new();
    private static nint s_library;
    private static bool s_resolverInstalled;

    public bool EnsureLoaded()
    {
        lock (LibraryGate)
        {
            if (s_library != 0)
            {
                return false;
            }

            if (!s_resolverInstalled)
            {
                NativeLibrary.SetDllImportResolver(typeof(SecuGenNative).Assembly, Resolve);
                s_resolverInstalled = true;
            }

            Volatile.Write(ref s_library, NativeDllSearch.Load(libraryPath));
            return true;
        }
    }

    public uint Create(out nint handle) => SecuGenNative.Create(out handle);

    public uint Terminate(nint handle) => SecuGenNative.Terminate(handle);

    public uint EnumerateDevice(nint handle, out uint count, out uint? firstDeviceName)
    {
        var code = SecuGenNative.EnumerateDevice(handle, out count, out var list);
        firstDeviceName = code == SecuGenCodes.ErrorNone && count > 0 && list != 0
            ? (uint)Marshal.ReadInt32(list, SecuGenCodes.DeviceListNameOffset)
            : null;
        return code;
    }

    public uint Init(nint handle, uint deviceName) => SecuGenNative.Init(handle, deviceName);

    public uint OpenDevice(nint handle, uint deviceId) => SecuGenNative.OpenDevice(handle, deviceId);

    public uint CloseDevice(nint handle) => SecuGenNative.CloseDevice(handle);

    public uint GetDeviceInfo(nint handle, nint info) => SecuGenNative.GetDeviceInfo(handle, (byte*)info);

    public uint GetImageEx(nint handle, nint buffer, uint timeout, nint window, uint quality) =>
        SecuGenNative.GetImageEx(handle, (byte*)buffer, timeout, window, quality);

    public uint GetImageQuality(nint handle, uint width, uint height, nint image, out uint quality) =>
        SecuGenNative.GetImageQuality(handle, width, height, (byte*)image, out quality);

    public uint? SetFakeDetectionLevel(nint handle, int level)
    {
        if (!NativeLibrary.TryGetExport(Volatile.Read(ref s_library), SecuGenCodes.SetFakeDetectionLevelEntryPoint, out var export))
        {
            return null;
        }

        var setLevel = (delegate* unmanaged<nint, int, uint>)export;
        return setLevel(handle, level);
    }

    /// <summary>Chỉ trỏ "sgfplib" tới thư viện đã nạp từ đường dẫn đầy đủ; tên khác (kernel32) để .NET tự tìm như thường.</summary>
    private static nint Resolve(string name, Assembly assembly, DllImportSearchPath? searchPath)
    {
        if (!string.Equals(name, SecuGenNative.LibraryName, StringComparison.Ordinal))
        {
            return 0;
        }

        var library = Volatile.Read(ref s_library);
        return library != 0 ? library : throw new DllNotFoundException("Chưa nạp thư viện SecuGen (SecuGen:LibraryPath).");
    }
}
