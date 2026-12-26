namespace KioskFingerprint.Helper;

/// <summary>
/// Cấp một mảng đúng <paramref name="length"/> byte cho dữ liệu ảnh vân tay (vùng nhớ lấy ảnh của máy đọc, ảnh thô, dòng ảnh
/// và dữ liệu nén của bộ ghi PNG, file PNG). Mảng phải là mảng ghim (pinned): bộ dọn rác không dời chỗ nên không để lại bản
/// sao, và máy đọc ghi thẳng vào được. Bên nhận mảng xóa trắng sau khi dùng.
/// </summary>
internal delegate byte[] ImageBufferAllocator(int length);

/// <summary>Bộ cấp vùng nhớ ảnh mặc định; kiểm thử thay bằng bộ ghi lại từng mảng để kiểm tra đã xóa trắng.</summary>
internal static class ImageBuffers
{
    /// <summary>Mảng ghim, chưa xóa sẵn (bên dùng ghi đè hết trước khi đọc).</summary>
    public static ImageBufferAllocator Pinned { get; } = static length => GC.AllocateUninitializedArray<byte>(length, pinned: true);
}
