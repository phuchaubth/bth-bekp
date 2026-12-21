namespace Consent.Application.ConsentForms;

/// <summary>
/// Công tắc điểm chỉ thay chữ ký ở chế độ ký trên máy của nhân viên (quyết định 132), đọc từ mục cấu hình
/// <c>SigningMode:Fingerprint</c> (trên IIS là biến môi trường <c>SigningMode__Fingerprint__Enabled</c> của Application Pool).
/// Mặc định tắt: phiên ký chỉ ký tay, câu trả lời mở phiên ký không có khối điểm chỉ và máy chủ từ chối điểm chỉ gửi lên.
/// Độc lập với công tắc của kiosk (<c>Kiosk:Fingerprint</c>): bật công tắc này không bật công tắc kia. Không phải tham số hệ
/// thống (không có màn hình quản trị): CNTT chỉ bật ở PROD khi pháp chế bệnh viện đã duyệt câu đồng ý.
/// </summary>
public sealed class SigningModeFingerprintOptions
{
    public const string SectionName = "SigningMode:Fingerprint";

    public bool Enabled { get; set; }
}
