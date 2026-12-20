using System.Buffers.Binary;
using Consent.Application.ConsentForms;
using Consent.Application.Tests.Fakes;
using Consent.Shared;

namespace Consent.Application.Tests;

/// <summary>Quyết định 130: kiểm tra ảnh điểm chỉ (chỉ dùng ảnh tổng hợp, không có vân tay thật).</summary>
public sealed class FingerprintImageTests
{
    private const string Invalid = "Ảnh điểm chỉ không hợp lệ.";

    [Fact]
    public void GrayFingerprint_IsKeptPixelForPixel_WithOnlyIhdrIdatIend()
    {
        var original = TestPng.Fingerprint();

        var result = FingerprintImage.Normalize(original);

        Assert.True(result.IsSuccess, result.Error?.Message);
        Assert.Equal((300, 400, (byte)0), TestPng.ReadHeader(result.Value));
        // Không cắt, không tô màu: từng điểm ảnh giữ nguyên.
        var expected = new byte[300 * 400];
        for (var y = 0; y < 400; y++)
        {
            for (var x = 0; x < 300; x++)
            {
                expected[(y * 300) + x] = TestPng.FingerprintShade(x, y, 300, 400);
            }
        }

        Assert.Equal(expected, TestPng.ReadGray(result.Value, 300, 400));
        // Dữ liệu kèm theo (chunk tEXt trong file gốc) bị bỏ.
        Assert.Equal(["IHDR", "IDAT", "IEND"], TestPng.Chunks(result.Value));
        Assert.Contains("tEXt", TestPng.Chunks(original));
        // Ảnh đã chuẩn hóa vẫn hợp lệ khi kiểm tra lại.
        Assert.True(FingerprintImage.Normalize(result.Value).IsSuccess);
    }

    [Theory]
    [InlineData(100, 100)]
    [InlineData(100, 1000)]
    [InlineData(1000, 100)]
    [InlineData(1000, 1000)]
    public void SidesFrom100To1000Pixels_AreAccepted(int width, int height)
    {
        var result = FingerprintImage.Normalize(Stripes(width, height));

        Assert.True(result.IsSuccess, result.Error?.Message);
        Assert.Equal((width, height, (byte)0), TestPng.ReadHeader(result.Value));
    }

    [Theory]
    [InlineData(99, 400)]
    [InlineData(300, 99)]
    [InlineData(1001, 400)]
    [InlineData(300, 1001)]
    public void SidesOutside100To1000Pixels_AreRejected(int width, int height) =>
        AssertInvalid(FingerprintImage.Normalize(Stripes(width, height)));

    public static TheoryData<string, byte[]> UnsupportedPngs()
    {
        var data = new TheoryData<string, byte[]>
        {
            { "RGB", TestPng.Build(300, 400, 8, 2, Raw(300, 400, 3)) },
            { "RGBA", TestPng.Build(300, 400, 8, 6, Raw(300, 400, 4)) },
            { "xám + độ trong", TestPng.Build(300, 400, 8, 4, Raw(300, 400, 2)) },
            { "bảng màu", TestPng.Build(300, 400, 8, 3, Raw(300, 400, 1), palette: [0, 0, 0, 255, 255, 255]) },
            { "xám 16 bit", TestPng.Build(300, 400, 16, 0, Raw(300, 400, 2)) },
            { "xen kẽ", TestPng.Gray(300, 400, (x, y) => TestPng.FingerprintShade(x, y, 300, 400), interlace: 1) },
            { "sai mã kiểm tra", TestPng.Gray(300, 400, (x, y) => TestPng.FingerprintShade(x, y, 300, 400), corruptCrc: true) },
            { "dữ liệu nén hỏng", CorruptIdat(TestPng.Fingerprint()) },
            { "thiếu dữ liệu", TestPng.Build(300, 400, 8, 0, Raw(300, 200, 1)) },
            { "cắt cụt", TestPng.Fingerprint()[..120] },
            { "không phải PNG", "%PDF-1.7 giả lập"u8.ToArray() },
        };
        return data;
    }

    [Theory]
    [MemberData(nameof(UnsupportedPngs))]
    public void UnsupportedOrDamagedPngs_AreRejected_WithTheFingerprintMessage(string kind, byte[] png)
    {
        Assert.False(string.IsNullOrEmpty(kind));
        AssertInvalid(FingerprintImage.Normalize(png));
        AssertInvalid(FingerprintImage.Normalize(Convert.ToBase64String(png)));
    }

    [Fact]
    public void FilesOver512KB_AreRejected()
    {
        // Nhiễu ngẫu nhiên (hạt cố định) nén rất kém: file lớn hơn 512 KB dù kích thước ảnh hợp lệ.
        var random = new Random(130);
        var noise = TestPng.Gray(1000, 1000, (_, _) => (byte)random.Next(256));
        Assert.True(noise.Length > FingerprintImage.MaxBytes);

        AssertInvalid(FingerprintImage.Normalize(noise));
        AssertInvalid(FingerprintImage.Normalize(Convert.ToBase64String(noise)));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("data:image/png;base64,")]
    public void MissingImage_AsksToTakeThePrintAgain(string? image)
    {
        var result = FingerprintImage.Normalize(image);

        Assert.Equal(ErrorType.Validation, result.Error?.Type);
        Assert.Equal(["Chưa có ảnh điểm chỉ. Vui lòng lấy dấu lại."], result.Error!.FieldErrors![FingerprintImage.Field]);
    }

    [Theory]
    [InlineData("không phải base64!")]
    [InlineData("AAAA")]
    public void UndecodableBase64_IsRejected(string image) => AssertInvalid(FingerprintImage.Normalize(image));

    [Fact]
    public void Base64_IsAccepted_WithOrWithoutTheDataUrlPrefix()
    {
        var png = TestPng.Fingerprint();

        Assert.True(FingerprintImage.Normalize(Convert.ToBase64String(png)).IsSuccess);
        Assert.True(FingerprintImage.Normalize("data:image/png;base64," + Convert.ToBase64String(png)).IsSuccess);
    }

    /// <summary>
    /// Chuỗi dài hơn giới hạn Base64 của ảnh chữ ký bị từ chối trước khi giải mã, dù giải mã ra ảnh hợp lệ: dấu cách đệm thêm
    /// được bỏ qua khi giải mã, nên cùng ảnh đó đệm vừa đúng giới hạn thì vẫn được nhận.
    /// </summary>
    [Fact]
    public void Base64LongerThanTheSignatureLimit_IsRejectedBeforeDecoding()
    {
        var base64 = Convert.ToBase64String(TestPng.Fingerprint());
        var padding = PatientSignatureRequestValidator.MaxImageLength - base64.Length;

        Assert.True(FingerprintImage.Normalize(base64 + new string(' ', padding)).IsSuccess);
        AssertInvalid(FingerprintImage.Normalize(base64 + new string(' ', padding + 1)));
        AssertInvalid(FingerprintImage.Normalize(new string('A', PatientSignatureRequestValidator.MaxImageLength + 4)));
    }

    public static TheoryData<string, byte[]> BlankPrints() => new()
    {
        { "trắng", TestPng.Gray(300, 400, (_, _) => 255) },
        { "đen", TestPng.Gray(300, 400, (_, _) => 0) },
        { "xám đều sáng", TestPng.Gray(300, 400, (_, _) => 128) },
        { "xám đều tối", TestPng.Gray(300, 400, (_, _) => 127) },
        { "0,9% điểm tối", WithDarkPixels(1080) },
        { "95,1% điểm tối", WithDarkPixels(114_120) },
    };

    [Theory]
    [MemberData(nameof(BlankPrints))]
    public void BlankOrSolidPrints_AskToTakeThePrintAgain(string kind, byte[] png)
    {
        var result = FingerprintImage.Normalize(png);

        Assert.False(string.IsNullOrEmpty(kind));
        Assert.Equal(ErrorType.BusinessRule, result.Error?.Type);
        Assert.Equal("consent_forms.fingerprint_blank", result.Error!.Code);
        Assert.Equal("Dấu vân tay chưa rõ. Vui lòng lấy dấu lại.", result.Error.Message);
    }

    [Theory]
    [InlineData(1200)] // đúng 1%
    [InlineData(114_000)] // đúng 95%
    public void DarkShareAtTheLimits_IsAccepted(int darkPixels) =>
        Assert.True(FingerprintImage.Normalize(WithDarkPixels(darkPixels)).IsSuccess);

    /// <summary>
    /// Chỉ điểm ảnh tối hơn 128 mới tính là vân tay: ảnh nền trắng có 10% điểm ở mức 127 được nhận; cùng ảnh đó ở mức 128
    /// (không còn điểm nào tính là vân) là ảnh trắng; nền xám 128 không tính là vân.
    /// </summary>
    [Fact]
    public void OnlyPixelsDarkerThan128_CountAsRidges()
    {
        Assert.True(FingerprintImage.Normalize(WithDarkPixels(12_000, shade: 127)).IsSuccess);

        var pale = FingerprintImage.Normalize(WithDarkPixels(12_000, shade: 128));
        Assert.Equal(ErrorType.BusinessRule, pale.Error?.Type);
        Assert.Equal("consent_forms.fingerprint_blank", pale.Error!.Code);

        Assert.True(FingerprintImage.Normalize(WithDarkPixels(12_000, background: 128)).IsSuccess);
    }

    /// <summary>
    /// Ảnh 300 × 400 (120 000 điểm) có đúng <paramref name="count"/> điểm độ sáng <paramref name="shade"/> (mặc định đen), còn
    /// lại độ sáng <paramref name="background"/> (mặc định trắng).
    /// </summary>
    private static byte[] WithDarkPixels(int count, byte shade = 0, byte background = 255) =>
        TestPng.Gray(300, 400, (x, y) => (y * 300) + x < count ? shade : background);

    /// <summary>Sọc dọc đen trắng (nén tốt, khoảng 50% điểm tối) để thử kích thước ảnh.</summary>
    private static byte[] Stripes(int width, int height) => TestPng.Gray(width, height, (x, _) => x % 8 < 4 ? (byte)30 : (byte)230);

    /// <summary>Dữ liệu thô (kèm byte bộ lọc 0 mỗi dòng), mọi điểm có giá trị 100.</summary>
    private static byte[] Raw(int width, int height, int bytesPerPixel)
    {
        var raw = new byte[height * ((width * bytesPerPixel) + 1)];
        for (var y = 0; y < height; y++)
        {
            Array.Fill(raw, (byte)100, (y * ((width * bytesPerPixel) + 1)) + 1, width * bytesPerPixel);
        }

        return raw;
    }

    /// <summary>Thay dữ liệu nén của chunk IDAT bằng byte rác (mã kiểm tra tính lại cho đúng) để thử dữ liệu nén hỏng.</summary>
    private static byte[] CorruptIdat(byte[] png)
    {
        var copy = png.ToArray();
        for (var offset = 8; offset + 8 <= copy.Length;)
        {
            var length = BinaryPrimitives.ReadInt32BigEndian(copy.AsSpan(offset));
            if (copy.AsSpan(offset + 4, 4).SequenceEqual("IDAT"u8))
            {
                copy.AsSpan(offset + 8 + 2, length - 2).Fill(0xFF);
                BinaryPrimitives.WriteUInt32BigEndian(copy.AsSpan(offset + 8 + length), Crc(copy.AsSpan(offset + 4, length + 4)));
            }

            offset += 12 + length;
        }

        return copy;
    }

    private static uint Crc(ReadOnlySpan<byte> data)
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

    private static void AssertInvalid(Result<byte[]> result)
    {
        Assert.True(result.IsFailure);
        Assert.Equal(ErrorType.Validation, result.Error!.Type);
        var message = Assert.Single(result.Error.FieldErrors![FingerprintImage.Field]);
        Assert.Equal(Invalid, message);
        // Không lộ thông báo viết cho ảnh chữ ký (ISS-14).
        Assert.DoesNotContain("chữ ký", message, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("chữ ký", result.Error.Message, StringComparison.OrdinalIgnoreCase);
    }
}
