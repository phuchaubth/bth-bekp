namespace KioskFingerprint.Helper.Readers.SecuGen;

/// <summary>
/// Các thư mục đã thêm vào danh sách tìm DLL của chương trình (AddDllDirectory), mỗi thư mục chỉ thêm một lần: nạp thư viện lỗi
/// (bản x86, thiếu thư viện phụ thuộc) thì mỗi lần kiểm tra sau thử nạp lại mà không thêm trùng thư mục. Giữ cookie trả về;
/// thư mục ở lại tới khi chương trình dừng. Tách khỏi lời gọi Windows (<see cref="NativeDllSearch"/>) để kiểm thử được trên
/// Linux.
/// </summary>
internal sealed class DllDirectoryList
{
    private readonly Dictionary<string, nint> _cookies = new(StringComparer.OrdinalIgnoreCase);
    private readonly Lock _gate = new();

    /// <summary>
    /// Cookie của <paramref name="folder"/>; chưa thêm thì gọi <paramref name="add"/> (AddDllDirectory). Thêm lỗi (cookie 0)
    /// thì không ghi nhớ, lần sau thêm lại.
    /// </summary>
    public nint GetOrAdd(string folder, Func<string, nint> add)
    {
        ArgumentNullException.ThrowIfNull(folder);
        ArgumentNullException.ThrowIfNull(add);
        lock (_gate)
        {
            if (_cookies.TryGetValue(folder, out var cookie))
            {
                return cookie;
            }

            cookie = add(folder);
            if (cookie != 0)
            {
                _cookies.Add(folder, cookie);
            }

            return cookie;
        }
    }
}
