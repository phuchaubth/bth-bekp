namespace Consent.Domain.ConsentForms;

/// <summary>
/// Thông tin đi kèm ảnh điểm chỉ (quyết định 130, 132): ngón tay đã dùng và phiên bản câu đồng ý lấy dấu vân tay người
/// bệnh đã đọc và bấm đồng ý trên kiosk hoặc trên màn hình ký.
/// </summary>
public sealed record FingerprintMark(FingerPosition Finger, string ConsentVersion);
