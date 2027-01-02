using System.Buffers.Binary;
using System.IO.Compression;
using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;

namespace KioskFingerprint.Helper.Tests.Support;

/// <summary>Đọc và kiểm tra trả lời HTTP của chương trình điểm chỉ.</summary>
internal static class HttpAssert
{
    public static StringContent JsonBody(string body = "{}") => new(body, Encoding.UTF8, "application/json");

    public static async Task<JsonElement> JsonAsync(HttpResponseMessage response)
    {
        var text = await response.Content.ReadAsStringAsync();
        using var document = JsonDocument.Parse(text);
        return document.RootElement.Clone();
    }

    /// <summary>Giá trị header (cả header của phần thân), nhiều giá trị nối bằng dấu phẩy; không có thì null.</summary>
    public static string? Header(HttpResponseMessage response, string name)
    {
        if (response.Headers.TryGetValues(name, out var values) || response.Content.Headers.TryGetValues(name, out values))
        {
            return string.Join(", ", values);
        }

        return null;
    }

    public static void NoCors(HttpResponseMessage response)
    {
        var names = response.Headers.Concat(response.Content.Headers).Select(header => header.Key);
        Assert.DoesNotContain(names, name => name.StartsWith("Access-Control-", StringComparison.OrdinalIgnoreCase));
    }

    public static void NoStore(HttpResponseMessage response)
    {
        Assert.True(response.Headers.CacheControl?.NoStore, "Thiếu Cache-Control: no-store.");
        Assert.Equal("nosniff", Header(response, "X-Content-Type-Options"));
    }

    /// <summary>Trả lời lỗi đúng mã HTTP, thân chỉ có <c>{"error": code}</c>.</summary>
    public static async Task ErrorAsync(HttpResponseMessage response, HttpStatusCode status, string code)
    {
        Assert.Equal(status, response.StatusCode);
        Assert.Equal("application/json", response.Content.Headers.ContentType?.MediaType);
        var body = await JsonAsync(response);
        var property = Assert.Single(body.EnumerateObject());
        Assert.Equal("error", property.Name);
        Assert.Equal(code, property.Value.GetString());
    }

    /// <summary>Header CORS của trả lời thường (không phải preflight): đúng Origin của trang, không bao giờ cho gửi cookie.</summary>
    public static void CorsForKioskOrigin(HttpResponseMessage response)
    {
        Assert.Equal(HelperHost.Origin, Header(response, "Access-Control-Allow-Origin"));
        Assert.Equal("Origin", Header(response, "Vary"));
        Assert.Null(Header(response, "Access-Control-Allow-Credentials"));
    }
}

/// <summary>Đọc file PNG xám 8 bit độc lập với bộ ghi của chương trình (CRC tính từng bit).</summary>
internal static class PngFile
{
    public static ReadOnlySpan<byte> Signature => [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A];

    public static IReadOnlyList<(string Type, byte[] Data, uint Crc)> Chunks(byte[] png)
    {
        Assert.True(png.AsSpan(0, 8).SequenceEqual(Signature), "Sai chữ ký PNG.");
        var chunks = new List<(string, byte[], uint)>();
        var offset = 8;
        while (offset < png.Length)
        {
            var length = BinaryPrimitives.ReadInt32BigEndian(png.AsSpan(offset));
            var type = Encoding.ASCII.GetString(png, offset + 4, 4);
            var data = png.AsSpan(offset + 8, length).ToArray();
            var crc = BinaryPrimitives.ReadUInt32BigEndian(png.AsSpan(offset + 8 + length));
            chunks.Add((type, data, crc));
            offset += 12 + length;
        }

        Assert.Equal(png.Length, offset);
        return chunks;
    }

    /// <summary>Kích thước, độ sâu màu, kiểu màu, kiểu xen kẽ và điểm ảnh (đã bỏ byte bộ lọc, mọi dòng phải dùng bộ lọc None).</summary>
    public static (int Width, int Height, byte BitDepth, byte ColorType, byte Interlace, byte[] Pixels) ReadGray(byte[] png)
    {
        var chunks = Chunks(png);
        foreach (var (type, data, crc) in chunks)
        {
            Assert.Equal(BitwiseCrc(Encoding.ASCII.GetBytes(type).Concat(data).ToArray()), crc);
        }

        Assert.Equal(["IHDR", "IDAT", "IEND"], chunks.Select(chunk => chunk.Type));
        var header = chunks[0].Data;
        Assert.Equal(13, header.Length);
        var width = BinaryPrimitives.ReadInt32BigEndian(header);
        var height = BinaryPrimitives.ReadInt32BigEndian(header.AsSpan(4));
        Assert.Equal(0, header[10]);
        Assert.Equal(0, header[11]);
        Assert.Empty(chunks[2].Data);

        using var inflated = new MemoryStream();
        using (var zlib = new ZLibStream(new MemoryStream(chunks[1].Data), CompressionMode.Decompress))
        {
            zlib.CopyTo(inflated);
        }

        var scanlines = inflated.ToArray();
        Assert.Equal((width + 1) * height, scanlines.Length);
        var pixels = new byte[width * height];
        for (var y = 0; y < height; y++)
        {
            Assert.Equal(0, scanlines[y * (width + 1)]);
            scanlines.AsSpan((y * (width + 1)) + 1, width).CopyTo(pixels.AsSpan(y * width));
        }

        return (width, height, header[8], header[9], header[12], pixels);
    }

    /// <summary>CRC-32 (đa thức 0xEDB88320) tính từng bit, không dùng bảng.</summary>
    public static uint BitwiseCrc(byte[] bytes)
    {
        var crc = 0xFFFFFFFFu;
        foreach (var value in bytes)
        {
            crc ^= value;
            for (var bit = 0; bit < 8; bit++)
            {
                crc = (crc & 1) != 0 ? (crc >> 1) ^ 0xEDB88320u : crc >> 1;
            }
        }

        return crc ^ 0xFFFFFFFFu;
    }

    /// <summary>Tỉ lệ điểm ảnh tối (dưới 128), như máy chủ kiểm tra (1–95%).</summary>
    public static double DarkRatio(byte[] pixels) => pixels.Count(value => value < 128) / (double)pixels.Length;
}

/// <summary>Tiện ích nhỏ cho yêu cầu HTTP trong test.</summary>
internal static class Requests
{
    public static HttpRequestMessage Preflight(string path, string? method, string? headers)
    {
        var request = new HttpRequestMessage(HttpMethod.Options, path);
        if (method is not null)
        {
            request.Headers.TryAddWithoutValidation("Access-Control-Request-Method", method);
        }

        if (headers is not null)
        {
            request.Headers.TryAddWithoutValidation("Access-Control-Request-Headers", headers);
        }

        return request;
    }

    /// <summary>"GET /v1/status", "POST /v1/capture" (thân {}), "OPTIONS /v1/capture" (preflight hợp lệ).</summary>
    public static HttpRequestMessage Parse(string line)
    {
        var parts = line.Split(' ');
        var path = parts[1];
        return parts[0] switch
        {
            "GET" => new HttpRequestMessage(HttpMethod.Get, path),
            "POST" => new HttpRequestMessage(HttpMethod.Post, path) { Content = HttpAssert.JsonBody() },
            "OPTIONS" => Preflight(path, "POST", "content-type"),
            _ => throw new ArgumentOutOfRangeException(nameof(line), line, null),
        };
    }

    public static ByteArrayContent Body(int length, string? contentType = "application/json")
    {
        var bytes = new byte[length];
        bytes.AsSpan().Fill((byte)' ');
        bytes[0] = (byte)'{';
        bytes[^1] = (byte)'}';
        var content = new ByteArrayContent(bytes);
        if (contentType is not null)
        {
            content.Headers.ContentType = MediaTypeHeaderValue.Parse(contentType);
        }

        return content;
    }
}
