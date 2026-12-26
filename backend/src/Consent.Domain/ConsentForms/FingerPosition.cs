namespace Consent.Domain.ConsentForms;

/// <summary>
/// Ngón tay người bệnh dùng để điểm chỉ (quyết định 130). Giá trị là mã vị trí ngón theo ISO/IEC 19794-4 (1–10);
/// cơ sở dữ liệu và API lưu, gửi dạng chuỗi (ví dụ <c>RightIndex</c>).
/// </summary>
public enum FingerPosition
{
    RightThumb = 1,
    RightIndex = 2,
    RightMiddle = 3,
    RightRing = 4,
    RightLittle = 5,
    LeftThumb = 6,
    LeftIndex = 7,
    LeftMiddle = 8,
    LeftRing = 9,
    LeftLittle = 10,
}
