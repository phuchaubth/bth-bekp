namespace Consent.Application.Kiosk;

/// <summary>
/// Công tắc điểm chỉ thay chữ ký trên kiosk (quyết định 130), đọc từ mục cấu hình <c>Kiosk:Fingerprint</c> (trên IIS là
/// biến môi trường <c>Kiosk__Fingerprint__Enabled</c> của Application Pool). Mặc định tắt: kiosk chỉ ký tay, cấu hình kiosk
/// không có khối điểm chỉ và máy chủ từ chối phiếu điểm chỉ. Không phải tham số hệ thống (không có màn hình quản trị):
/// CNTT chỉ bật ở PROD khi pháp chế bệnh viện đã duyệt câu đồng ý.
/// </summary>
public sealed class KioskFingerprintOptions
{
    public const string SectionName = "Kiosk:Fingerprint";

    public bool Enabled { get; set; }
}
