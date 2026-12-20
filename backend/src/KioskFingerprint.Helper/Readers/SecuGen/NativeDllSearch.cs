using System.Runtime.InteropServices;
using System.Runtime.Versioning;

namespace KioskFingerprint.Helper.Readers.SecuGen;

/// <summary>
/// Nạp thư viện của hãng từ đúng đường dẫn đầy đủ, không theo thứ tự tìm DLL mặc định của Windows (thư mục làm việc, PATH):
/// trước lần nạp đầu, đặt thứ tự tìm của cả chương trình về thư mục hệ thống (System32) và thư mục SDK
/// (SetDefaultDllDirectories, AddDllDirectory mỗi thư mục một lần, <see cref="DllDirectoryList"/>), rồi nạp bằng LoadLibraryExW
/// với cờ tìm thư viện phụ thuộc trong thư mục của chính DLL và System32. Đường dẫn phải theo quy tắc D5
/// (<see cref="SecuGenLibraryPath"/>, kiểm lại ở đây dù cấu hình đã kiểm). Script cài từ chối thư mục SDK mà người dùng thường
/// ghi được.
/// </summary>
[SupportedOSPlatform("windows")]
internal static partial class NativeDllSearch
{
    /// <summary>LOAD_LIBRARY_SEARCH_DLL_LOAD_DIR: thư viện phụ thuộc tìm trong thư mục của DLL đang nạp.</summary>
    private const uint SearchDllLoadDirectory = 0x00000100;

    /// <summary>LOAD_LIBRARY_SEARCH_SYSTEM32.</summary>
    private const uint SearchSystem32 = 0x00000800;

    /// <summary>LOAD_LIBRARY_SEARCH_DEFAULT_DIRS: thư mục chương trình, System32, các thư mục đã thêm bằng AddDllDirectory.</summary>
    private const uint SearchDefaultDirectories = 0x00001000;

    private static readonly Lock Gate = new();
    private static readonly DllDirectoryList Directories = new();
    private static bool s_defaultDirectoriesSet;

    /// <summary>Nạp <paramref name="libraryPath"/>; lỗi thì ném <see cref="DllNotFoundException"/> kèm mã lỗi Windows.</summary>
    public static nint Load(string libraryPath)
    {
        if (!SecuGenLibraryPath.IsValid(libraryPath) || !File.Exists(libraryPath))
        {
            throw new DllNotFoundException($"Không thấy {libraryPath}.");
        }

        var folder = Path.GetDirectoryName(libraryPath)
            ?? throw new DllNotFoundException($"Đường dẫn không có thư mục: {libraryPath}.");
        lock (Gate)
        {
            if (!s_defaultDirectoriesSet)
            {
                if (!SetDefaultDllDirectories(SearchDefaultDirectories))
                {
                    throw new DllNotFoundException($"SetDefaultDllDirectories lỗi {Marshal.GetLastPInvokeError()}.");
                }

                s_defaultDirectoriesSet = true;
            }

            // Thư mục SDK ở lại trong danh sách tới khi chương trình dừng (thư viện cũng không bao giờ được gỡ); nạp lỗi rồi thử
            // lại thì không thêm lần nữa.
            if (Directories.GetOrAdd(folder, AddDllDirectory) == 0)
            {
                throw new DllNotFoundException($"AddDllDirectory lỗi {Marshal.GetLastPInvokeError()} với {folder}.");
            }
        }

        var handle = LoadLibraryEx(libraryPath, 0, SearchDllLoadDirectory | SearchSystem32);
        return handle != 0
            ? handle
            : throw new DllNotFoundException($"LoadLibraryExW lỗi {Marshal.GetLastPInvokeError()} với {libraryPath}.");
    }

    [LibraryImport("kernel32.dll", SetLastError = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool SetDefaultDllDirectories(uint directoryFlags);

    [LibraryImport("kernel32.dll", SetLastError = true, StringMarshalling = StringMarshalling.Utf16)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static partial nint AddDllDirectory(string newDirectory);

    [LibraryImport("kernel32.dll", EntryPoint = "LoadLibraryExW", SetLastError = true, StringMarshalling = StringMarshalling.Utf16)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static partial nint LoadLibraryEx(string fileName, nint file, uint flags);
}
