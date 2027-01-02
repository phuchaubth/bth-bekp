using System.Buffers.Binary;
using System.IO.Compression;
using System.Security.Cryptography;

namespace KioskFingerprint.Helper;

/// <summary>
/// Ghi ảnh PNG xám 8 bit (kiểu màu 0, không xen kẽ) từ ảnh thô của máy đọc: chỉ có IHDR, IDAT, IEND, mỗi dòng dùng bộ lọc
/// None. Tự tính CRC-32 (System.IO.Hashing là gói NuGet, không có sẵn trong .NET). Ảnh không bao giờ ghi ra đĩa.
/// <para>
/// Xóa trắng: mảng dòng ảnh và mảng dữ liệu nén (mảng ghim của <see cref="ImageBufferAllocator"/>, MemoryStream không được
/// nới nên không có bản sao) bị xóa trắng trước khi trả về, kể cả khi lỗi. File PNG trả về thuộc về bên gọi
/// (<see cref="CaptureResult.TakeBase64"/> xóa trắng). Không xóa được, chấp nhận: vùng đệm 8 KB mà ZLibStream mượn của
/// ArrayPool&lt;byte&gt;.Shared (trả lại không xóa, còn dữ liệu nén tới khi bị dùng lại) và vùng nhớ của zlib bên trong .NET
/// (giải phóng không xóa).
/// </para>
/// </summary>
internal static class GrayPng
{
    /// <summary>Cạnh lớn nhất nhận để mã hóa (máy chủ chỉ nhận 100–1000 điểm ảnh mỗi cạnh).</summary>
    public const int MaxSide = 4096;

    private static readonly uint[] CrcTable = CreateCrcTable();

    private static ReadOnlySpan<byte> Signature => [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A];

    /// <summary>Mã hóa <paramref name="pixels"/> (mỗi điểm ảnh một byte, từng dòng liền nhau) thành file PNG.</summary>
    public static byte[] Encode(ReadOnlySpan<byte> pixels, int width, int height) => Encode(pixels, width, height, ImageBuffers.Pinned);

    /// <summary>Như trên; mọi mảng (dòng ảnh, dữ liệu nén, file PNG) lấy từ <paramref name="allocate"/>.</summary>
    internal static byte[] Encode(ReadOnlySpan<byte> pixels, int width, int height, ImageBufferAllocator allocate)
    {
        ArgumentNullException.ThrowIfNull(allocate);
        ArgumentOutOfRangeException.ThrowIfLessThan(width, 1);
        ArgumentOutOfRangeException.ThrowIfLessThan(height, 1);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(width, MaxSide);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(height, MaxSide);
        if (pixels.Length != width * height)
        {
            throw new ArgumentException("Số điểm ảnh không khớp kích thước ảnh.", nameof(pixels));
        }

        var stride = width + 1;
        var scanlines = allocate(stride * height);
        byte[]? compressed = null;
        try
        {
            for (var y = 0; y < height; y++)
            {
                scanlines[y * stride] = 0;
                pixels.Slice(y * width, width).CopyTo(scanlines.AsSpan((y * stride) + 1, width));
            }

            // Dữ liệu nén ghi thẳng vào một mảng ghim đủ chỗ cho trường hợp xấu nhất (MemoryStream trên mảng có sẵn không nới
            // được, nên không bao giờ cấp lại vùng nhớ và để lại bản sao không xóa được).
            compressed = allocate(CompressedCapacity(scanlines.Length));
            int compressedLength;
            using (var buffer = new MemoryStream(compressed, 0, compressed.Length, writable: true, publiclyVisible: true))
            {
                using (var zlib = new ZLibStream(buffer, CompressionLevel.Optimal, leaveOpen: true))
                {
                    zlib.Write(scanlines);
                }

                compressedLength = (int)buffer.Position;
            }

            var idat = compressed.AsSpan(0, compressedLength);
            var png = allocate(Signature.Length + ChunkLength(13) + ChunkLength(idat.Length) + ChunkLength(0));
            Signature.CopyTo(png);
            Span<byte> header = stackalloc byte[13];
            BinaryPrimitives.WriteInt32BigEndian(header, width);
            BinaryPrimitives.WriteInt32BigEndian(header[4..], height);
            header[8] = 8; // 8 bit mỗi điểm ảnh
            header[9] = 0; // xám, không bảng màu, không độ trong
            header[10] = 0; // nén deflate
            header[11] = 0; // bộ lọc chuẩn
            header[12] = 0; // không xen kẽ
            var offset = WriteChunk(png, Signature.Length, "IHDR"u8, header);
            offset = WriteChunk(png, offset, "IDAT"u8, idat);
            WriteChunk(png, offset, "IEND"u8, []);
            return png;
        }
        finally
        {
            CryptographicOperations.ZeroMemory(scanlines);
            if (compressed is not null)
            {
                CryptographicOperations.ZeroMemory(compressed);
            }
        }
    }

    /// <summary>
    /// Chỗ cho dữ liệu nén: deflate dài thêm nhiều nhất khoảng 1/8 (khối mã Huffman cố định) cộng phần đầu, đuôi zlib; lấy dư
    /// hơn giới hạn deflateBound của zlib và zlib-ng.
    /// </summary>
    internal static int CompressedCapacity(int length) => length + (length >> 3) + (length >> 8) + (length >> 9) + 64;

    /// <summary>CRC-32 (đa thức 0xEDB88320, như zlib) của tên chunk nối với dữ liệu chunk.</summary>
    internal static uint Crc(ReadOnlySpan<byte> type, ReadOnlySpan<byte> data) => Update(Update(0xFFFFFFFFu, type), data) ^ 0xFFFFFFFFu;

    private static int ChunkLength(int dataLength) => 4 + 4 + dataLength + 4;

    private static int WriteChunk(byte[] png, int offset, ReadOnlySpan<byte> type, ReadOnlySpan<byte> data)
    {
        var target = png.AsSpan(offset);
        BinaryPrimitives.WriteInt32BigEndian(target, data.Length);
        type.CopyTo(target[4..]);
        data.CopyTo(target[8..]);
        BinaryPrimitives.WriteUInt32BigEndian(target[(8 + data.Length)..], Crc(type, data));
        return offset + ChunkLength(data.Length);
    }

    private static uint Update(uint crc, ReadOnlySpan<byte> bytes)
    {
        foreach (var value in bytes)
        {
            crc = CrcTable[(crc ^ value) & 0xFF] ^ (crc >> 8);
        }

        return crc;
    }

    private static uint[] CreateCrcTable()
    {
        var table = new uint[256];
        for (var n = 0u; n < 256; n++)
        {
            var c = n;
            for (var k = 0; k < 8; k++)
            {
                c = (c & 1) != 0 ? 0xEDB88320u ^ (c >> 1) : c >> 1;
            }

            table[n] = c;
        }

        return table;
    }
}
