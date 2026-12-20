using Consent.Application.Abstractions;
using Consent.Domain.ConsentForms;
using Consent.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Consent.Api.IntegrationTests;

/// <summary>
/// Mô hình EF của chữ ký, không cần SQL Server (chuỗi kết nối giả, không bao giờ mở): ảnh chữ ký tay và ảnh điểm chỉ (quyết định
/// 130) là dữ liệu cá nhân, lưu ở cột <c>ImagePngEncrypted</c> dạng bản mã do <see cref="IFieldEncryptor"/> tạo (AES-256-GCM trên
/// máy chủ), không bao giờ là ảnh PNG thô. Bỏ mất bộ chuyển đổi mã hóa thì test này báo ngay, không đợi các test chạy SQL Server.
/// </summary>
public sealed class ConsentSignatureModelTests
{
    private const string NeverOpened = "Server=127.0.0.1,1;Database=ConsentModelTest;Encrypt=True;TrustServerCertificate=True;Connect Timeout=1";

    [Fact]
    public void SignatureImage_IsStoredInImagePngEncrypted_AsTheEncryptorsCiphertext()
    {
        // EF lưu đệm mô hình theo kiểu DbContext, cùng bộ mã hóa của DbContext dựng mô hình đầu tiên (của test khác): tắt lưu đệm để
        // mô hình này dùng bộ mã hóa của test.
        var options = new DbContextOptionsBuilder<ConsentDbContext>()
            .UseSqlServer(NeverOpened)
            .EnableServiceProviderCaching(false)
            .Options;
        using var db = new ConsentDbContext(options, new MarkingEncryptor());
        byte[] png = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 0x01, 0x02];

        var image = db.Model.FindEntityType(typeof(ConsentSignature))!.FindProperty(nameof(ConsentSignature.ImagePng))!;
        var converter = image.GetValueConverter();

        Assert.Equal("ImagePngEncrypted", image.GetColumnName());
        Assert.NotNull(converter);
        Assert.Equal(typeof(string), converter.ProviderClrType);
        var stored = Assert.IsType<string>(converter.ConvertToProvider(png));
        Assert.Equal(MarkingEncryptor.Prefix + Convert.ToBase64String(png), stored);
        Assert.Equal(png, Assert.IsType<byte[]>(converter.ConvertFromProvider(stored)));
    }

    /// <summary>Bộ mã hóa thử: đánh dấu bản mã bằng tiền tố để thấy giá trị ghi vào cột đã đi qua bộ mã hóa.</summary>
    private sealed class MarkingEncryptor : IFieldEncryptor
    {
        public const string Prefix = "ban-ma(gia-lap):";

        public string Encrypt(string plaintext) => Prefix + plaintext;

        public string Decrypt(string ciphertext) =>
            ciphertext.StartsWith(Prefix, StringComparison.Ordinal)
                ? ciphertext[Prefix.Length..]
                : throw new InvalidOperationException("Không phải bản mã của bộ mã hóa thử.");
    }
}
