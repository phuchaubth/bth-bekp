using System.Buffers.Binary;
using System.Text;
using KioskFingerprint.Helper.Readers;
using KioskFingerprint.Helper.Tests.Support;

namespace KioskFingerprint.Helper.Tests;

/// <summary>
/// Bộ ghi PNG xám 8 bit: đúng cấu trúc, đúng CRC (so với CRC tính từng bit), giải nén ra đúng từng điểm ảnh; mảng dòng ảnh và
/// dữ liệu nén bị xóa trắng trước khi trả về, kể cả khi lỗi.
/// </summary>
public sealed class GrayPngTests
{
    [Fact]
    public void Encode_SmallImage_HasIhdrIdatIendWithValidCrcAndExactPixels()
    {
        byte[] pixels = [0, 64, 128, 255, 1, 2];

        var png = GrayPng.Encode(pixels, 3, 2);

        var chunks = PngFile.Chunks(png);
        Assert.Equal(["IHDR", "IDAT", "IEND"], chunks.Select(chunk => chunk.Type));
        foreach (var (type, data, crc) in chunks)
        {
            Assert.Equal(PngFile.BitwiseCrc(Encoding.ASCII.GetBytes(type).Concat(data).ToArray()), crc);
        }

        var header = chunks[0].Data;
        Assert.Equal(3, BinaryPrimitives.ReadInt32BigEndian(header));
        Assert.Equal(2, BinaryPrimitives.ReadInt32BigEndian(header.AsSpan(4)));
        // 8 bit, xám (kiểu màu 0), nén deflate, bộ lọc chuẩn, không xen kẽ.
        Assert.Equal([8, 0, 0, 0, 0], header[8..]);
        Assert.Equal(0xAE426082u, chunks[2].Crc);

        var decoded = PngFile.ReadGray(png);
        Assert.Equal(pixels, decoded.Pixels);
    }

    [Fact]
    public void Encode_SimulatedFingerprint_RoundTripsPixelForPixel()
    {
        var pixels = SimulatedFingerprintReader.CreateImage();

        var decoded = PngFile.ReadGray(GrayPng.Encode(pixels, 300, 400));

        Assert.Equal((300, 400, (byte)8, (byte)0, (byte)0), (decoded.Width, decoded.Height, decoded.BitDepth, decoded.ColorType, decoded.Interlace));
        Assert.Equal(pixels, decoded.Pixels);
    }

    [Fact]
    public void Encode_ZeroesScanlinesAndCompressedDataAndReturnsOnlyThePng()
    {
        var allocator = new RecordingAllocator();
        var pixels = SimulatedFingerprintReader.CreateImage();

        var png = GrayPng.Encode(pixels, 300, 400, allocator.Allocate);

        Assert.Equal(3, allocator.Buffers.Count);
        Assert.Equal(301 * 400, allocator.Buffers[0].Length);
        Assert.Equal(GrayPng.CompressedCapacity(301 * 400), allocator.Buffers[1].Length);
        Assert.True(RecordingAllocator.IsZero(allocator.Buffers[0]), "Mảng dòng ảnh chưa bị xóa trắng.");
        Assert.True(RecordingAllocator.IsZero(allocator.Buffers[1]), "Mảng dữ liệu nén chưa bị xóa trắng.");
        Assert.Same(allocator.Buffers[2], png);
        Assert.Equal(pixels, PngFile.ReadGray(png).Pixels);
    }

    [Theory]
    [InlineData(2)]
    [InlineData(3)]
    public void Encode_AllocationFails_StillZeroesEveryEarlierBuffer(int failAt)
    {
        var allocator = new RecordingAllocator { FailAt = failAt };

        Assert.Throws<InsufficientMemoryException>(() => GrayPng.Encode(SimulatedFingerprintReader.CreateImage(), 300, 400, allocator.Allocate));

        Assert.Equal(failAt - 1, allocator.Buffers.Count);
        Assert.All(allocator.Buffers, buffer => Assert.True(RecordingAllocator.IsZero(buffer), $"Mảng {buffer.Length} byte chưa bị xóa trắng."));
    }

    [Fact]
    public void Encode_IncompressibleImage_FitsTheCompressedBufferWithoutGrowing()
    {
        // Nhiễu (không nén được): dữ liệu nén dài hơn ảnh; mảng dữ liệu nén không nới được nên phải đủ chỗ ngay từ đầu.
        var pixels = new byte[1000 * 1000];
        var noise = 130u;
        for (var index = 0; index < pixels.Length; index++)
        {
            noise ^= noise << 13;
            noise ^= noise >> 17;
            noise ^= noise << 5;
            pixels[index] = (byte)noise;
        }

        var png = GrayPng.Encode(pixels, 1000, 1000);

        Assert.Equal(pixels, PngFile.ReadGray(png).Pixels);
        Assert.True(png.Length > pixels.Length, "Ảnh nhiễu lẽ ra không nén được.");
    }

    [Fact]
    public void Crc_MatchesKnownValues()
    {
        // CRC-32 của "123456789" là 0xCBF43926; CRC của chunk tính trên tên chunk nối với dữ liệu.
        Assert.Equal(0xCBF43926u, GrayPng.Crc("1234"u8, "56789"u8));
        Assert.Equal(0xAE426082u, GrayPng.Crc("IEND"u8, []));
        Assert.Equal(PngFile.BitwiseCrc([.. "IDAT"u8, 1, 2, 3, 250]), GrayPng.Crc("IDAT"u8, [1, 2, 3, 250]));
    }

    [Theory]
    [InlineData(5, 3, 3)]
    [InlineData(6, 3, 3)]
    [InlineData(0, 0, 0)]
    public void Encode_PixelCountNotMatchingSize_Throws(int length, int width, int height)
    {
        var pixels = new byte[length];

        Assert.ThrowsAny<ArgumentException>(() => GrayPng.Encode(pixels, width, height));
    }

    [Theory]
    [InlineData(GrayPng.MaxSide + 1, 1)]
    [InlineData(1, GrayPng.MaxSide + 1)]
    [InlineData(-1, 1)]
    public void Encode_SideOutOfRange_Throws(int width, int height)
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => GrayPng.Encode(new byte[Math.Max(1, width * height)], width, height));
    }
}
