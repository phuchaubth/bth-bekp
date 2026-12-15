using Consent.Domain.Meetings;

namespace Consent.Application.Abstractions;

/// <summary>
/// Dịch vụ ký số PDF bằng chứng thư số của người ký (quyết định 96). Tầng Infrastructure cài đặt theo nhà cung cấp (hiện là EasySign), địa
/// chỉ dịch vụ và tài khoản kết nối nằm trong cấu hình máy chủ: chuyển từ bản demo sang chính thức chỉ đổi cấu hình. Mã PIN chỉ dùng cho lần
/// ký, không lưu, không ghi nhật ký.
/// </summary>
public interface IDigitalSigner
{
    /// <summary>Đã cấu hình ký số: gửi duyệt, duyệt biên bản họp phải ký số.</summary>
    bool IsEnabled { get; }

    Task<DigitalSignResult> SignPdfAsync(DigitalSignRequest request, CancellationToken cancellationToken);
}

/// <summary>Ký <paramref name="Pdf"/> vào ô <paramref name="Box"/> bằng chứng thư số <paramref name="Serial"/>, mã PIN <paramref name="Pin"/>.</summary>
public sealed record DigitalSignRequest(byte[] Pdf, string DocumentName, string Serial, string Pin, SignatureBox Box)
{
    /// <summary>Không in mã PIN khi ghi nhật ký hay báo lỗi.</summary>
    public override string ToString() => $"{nameof(DigitalSignRequest)} {{ DocumentName = {DocumentName}, Serial = {Serial}, Box = {Box} }}";
}

public enum DigitalSignStatus
{
    Signed,

    /// <summary>Sai mã PIN.</summary>
    WrongPin,

    /// <summary>Không tìm thấy chứng thư số, chứng thư hết hạn hoặc bị thu hồi, sai số serial.</summary>
    CertificateInvalid,

    /// <summary>Dịch vụ ký số báo lỗi khi ký.</summary>
    Failed,

    /// <summary>Không kết nối được dịch vụ ký số (mạng, hết thời gian chờ, sai tài khoản kết nối).</summary>
    Unavailable,
}

public sealed record DigitalSignResult(DigitalSignStatus Status, byte[]? SignedPdf)
{
    public static DigitalSignResult Of(DigitalSignStatus status) => new(status, null);
}
