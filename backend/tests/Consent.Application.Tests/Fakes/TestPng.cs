using System.Buffers.Binary;
using System.IO.Compression;
using System.Text;

namespace Consent.Application.Tests.Fakes;

/// <summary>Tạo ảnh PNG nhỏ cho test (giống ảnh khung ký trình duyệt xuất ra), không cần thư viện ảnh.</summary>
internal static class TestPng
{
    /// <summary>Ảnh RGBA: nền trong suốt (hoặc trắng), điểm có <paramref name="ink"/> = true là nét đen.</summary>
    public static byte[] Rgba(int width, int height, Func<int, int, bool> ink, bool whiteBackground = false)
    {
        var raw = new byte[height * ((width * 4) + 1)];
        var i = 0;
        for (var y = 0; y < height; y++)
        {
            raw[i++] = 0;
            for (var x = 0; x < width; x++)
            {
                var (r, g, b, a) = ink(x, y) ? ((byte)20, (byte)20, (byte)40, (byte)255)
                    : whiteBackground ? ((byte)255, (byte)255, (byte)255, (byte)255) : ((byte)0, (byte)0, (byte)0, (byte)0);
                raw[i++] = r;
                raw[i++] = g;
                raw[i++] = b;
                raw[i++] = a;
            }
        }

        return Build(width, height, bitDepth: 8, colorType: 6, raw);
    }

    /// <summary>Một nét ký hình sóng ở giữa khung.</summary>
    public static byte[] Signature(int width = 600, int height = 200, bool whiteBackground = false) =>
        Rgba(width, height, (x, y) => x is > 60 and < 540 && Math.Abs(y - (100 + (int)(40 * Math.Sin(x / 30.0)))) < 3, whiteBackground);

    public static byte[] Blank(int width = 600, int height = 200) => Rgba(width, height, (_, _) => false);

    /// <summary>Ảnh xám 8 bit (kiểu màu 0, như máy đọc vân tay trả về); <paramref name="shade"/> cho độ sáng từng điểm.</summary>
    public static byte[] Gray(int width, int height, Func<int, int, byte> shade, byte interlace = 0, bool corruptCrc = false)
    {
        var raw = new byte[height * (width + 1)];
        var i = 0;
        for (var y = 0; y < height; y++)
        {
            raw[i++] = 0;
            for (var x = 0; x < width; x++)
            {
                raw[i++] = shade(x, y);
            }
        }

        return Build(width, height, bitDepth: 8, colorType: 0, raw, corruptCrc, interlace);
    }

    /// <summary>
    /// Ảnh điểm chỉ tổng hợp (giả lập, không phải vân tay thật): các đường vân cong đồng tâm trong hình bầu dục trên nền
    /// trắng, như ảnh xám máy đọc 500 dpi trả về (mặc định 300 × 400).
    /// </summary>
    public static byte[] Fingerprint(int width = 300, int height = 400) => Gray(width, height, (x, y) => FingerprintShade(x, y, width, height));

    /// <summary>Độ sáng một điểm của ảnh điểm chỉ tổng hợp: vân tối, rãnh sáng, ngoài vùng ngón tay trắng.</summary>
    public static byte FingerprintShade(int x, int y, int width, int height)
    {
        var dx = (x - (width / 2.0)) / (width * 0.42);
        var dy = (y - (height / 2.0)) / (height * 0.45);
        var r = Math.Sqrt((dx * dx) + (dy * dy));
        if (r > 1)
        {
            return 255;
        }

        var ridge = Math.Sin((r * 2 * Math.PI * 14) + (0.6 * Math.Sin(Math.Atan2(dy, dx) * 3)));
        return ridge > 0.2 ? (byte)45 : (byte)225;
    }

    /// <summary>Đọc điểm ảnh xám của PNG do máy chủ tạo (mọi dòng không dùng bộ lọc).</summary>
    public static byte[] ReadGray(byte[] png, int width, int height) => ReadPixels(png, width, height, bytesPerPixel: 1);

    /// <summary>Tên các chunk của file PNG theo thứ tự.</summary>
    public static IReadOnlyList<string> Chunks(byte[] png)
    {
        var chunks = new List<string>();
        for (var offset = 8; offset + 8 <= png.Length;)
        {
            var length = BinaryPrimitives.ReadInt32BigEndian(png.AsSpan(offset));
            chunks.Add(Encoding.ASCII.GetString(png, offset + 4, 4));
            offset += 12 + length;
        }

        return chunks;
    }

    /// <summary>Ghép file PNG từ dữ liệu thô (đã thêm byte bộ lọc mỗi dòng).</summary>
    public static byte[] Build(
        int width, int height, byte bitDepth, byte colorType, byte[] raw, bool corruptCrc = false, byte interlace = 0, byte[]? palette = null)
    {
        var header = new byte[13];
        BinaryPrimitives.WriteInt32BigEndian(header, width);
        BinaryPrimitives.WriteInt32BigEndian(header.AsSpan(4), height);
        header[8] = bitDepth;
        header[9] = colorType;
        header[12] = interlace;

        using var compressed = new MemoryStream();
        using (var zlib = new ZLibStream(compressed, CompressionLevel.Fastest, leaveOpen: true))
        {
            zlib.Write(raw);
        }

        using var png = new MemoryStream();
        png.Write([0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A]);
        WriteChunk(png, "IHDR", header, corruptCrc);
        WriteChunk(png, "tEXt", Encoding.ASCII.GetBytes("Comment\0du lieu kem theo"), false);
        if (palette is not null)
        {
            WriteChunk(png, "PLTE", palette, false);
        }

        WriteChunk(png, "IDAT", compressed.ToArray(), false);
        WriteChunk(png, "IEND", [], false);
        return png.ToArray();
    }

    /// <summary>Đọc điểm ảnh RGB của PNG do máy chủ tạo (mọi dòng không dùng bộ lọc).</summary>
    public static byte[] ReadRgb(byte[] png, int width, int height) => ReadPixels(png, width, height, bytesPerPixel: 3);

    private static byte[] ReadPixels(byte[] png, int width, int height, int bytesPerPixel)
    {
        using var idat = new MemoryStream();
        for (var offset = 8; offset + 8 <= png.Length;)
        {
            var length = BinaryPrimitives.ReadInt32BigEndian(png.AsSpan(offset));
            if (Encoding.ASCII.GetString(png, offset + 4, 4) == "IDAT")
            {
                idat.Write(png, offset + 8, length);
            }

            offset += 12 + length;
        }

        idat.Position = 0;
        var stride = width * bytesPerPixel;
        var raw = new byte[height * (stride + 1)];
        using (var zlib = new ZLibStream(idat, CompressionMode.Decompress))
        {
            zlib.ReadExactly(raw);
        }

        var pixels = new byte[height * stride];
        for (var row = 0; row < height; row++)
        {
            if (raw[row * (stride + 1)] != 0)
            {
                throw new InvalidDataException("Dòng ảnh có bộ lọc.");
            }

            Array.Copy(raw, (row * (stride + 1)) + 1, pixels, row * stride, stride);
        }

        return pixels;
    }

    public static (byte R, byte G, byte B) Pixel(byte[] rgb, int width, int x, int y)
    {
        var i = ((y * width) + x) * 3;
        return (rgb[i], rgb[i + 1], rgb[i + 2]);
    }

    public static (int Width, int Height, byte ColorType) ReadHeader(byte[] png) =>
        (BinaryPrimitives.ReadInt32BigEndian(png.AsSpan(16)), BinaryPrimitives.ReadInt32BigEndian(png.AsSpan(20)), png[25]);

    private static void WriteChunk(Stream output, string type, byte[] data, bool corruptCrc)
    {
        var length = new byte[4];
        BinaryPrimitives.WriteInt32BigEndian(length, data.Length);
        output.Write(length);
        var typeAndData = new byte[4 + data.Length];
        Encoding.ASCII.GetBytes(type, typeAndData);
        data.CopyTo(typeAndData, 4);
        output.Write(typeAndData);
        var crc = new byte[4];
        BinaryPrimitives.WriteUInt32BigEndian(crc, Crc32(typeAndData) ^ (corruptCrc ? 1u : 0u));
        output.Write(crc);
    }

    private static uint Crc32(byte[] data)
    {
        var crc = 0xFFFFFFFFu;
        foreach (var b in data)
        {
            crc ^= b;
            for (var k = 0; k < 8; k++)
            {
                crc = (crc & 1) != 0 ? 0xEDB88320u ^ (crc >> 1) : crc >> 1;
            }
        }

        return crc ^ 0xFFFFFFFFu;
    }
}
