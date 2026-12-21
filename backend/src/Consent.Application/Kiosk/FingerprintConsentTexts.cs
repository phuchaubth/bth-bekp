namespace Consent.Application.Kiosk;

/// <summary>Một phiên bản câu đồng ý lấy dấu vân tay để điểm chỉ (quyết định 130).</summary>
public sealed record FingerprintConsentText(string Version, string Title, IReadOnlyList<string> Paragraphs);

/// <summary>
/// Các phiên bản câu đồng ý lấy dấu vân tay để điểm chỉ (quyết định 130), theo thứ tự phát hành. Kiosk, và màn hình ký
/// trên máy của nhân viên (quyết định 132), hiện <see cref="Current"/> trên màn hình đồng ý riêng trước khi lấy dấu và gửi
/// lại số phiên bản khi lưu; máy chủ từ chối số phiên bản cũ, rồi lưu số phiên bản cùng chữ ký để tra lại đúng nội dung
/// người bệnh đã đọc.
/// Phiên bản đã phát hành không bao giờ sửa (test ghim mã băm SHA-256 từng phiên bản): đổi câu chữ thì thêm phiên bản mới
/// ở cuối <see cref="All"/>. Số phiên bản tối đa 20 ký tự ASCII (cột varchar(20)).
/// </summary>
public static class FingerprintConsentTexts
{
    /// <summary>
    /// Phiên bản 1: bản lập trình viên soạn (Phụ lục A, kế hoạch quyết định 130), chờ pháp chế bệnh viện duyệt trước khi bật
    /// điểm chỉ ở PROD.
    /// </summary>
    public static readonly FingerprintConsentText Version1 = new(
        "1",
        "Đồng ý lấy dấu vân tay để điểm chỉ",
        [
            "Ông/bà có thể điểm chỉ thay cho chữ ký: đặt một ngón tay lên máy đọc để máy chụp một ảnh dấu vân tay. Ảnh này được in vào ô ký của các phiếu ông/bà làm hôm nay, như điểm chỉ bằng mực trên giấy.",
            "Ảnh dấu vân tay là dữ liệu cá nhân nhạy cảm. Bệnh viện chỉ dùng ảnh này để xác nhận các phiếu trên. Bệnh viện không dùng ảnh để nhận dạng, không so khớp với dấu vân tay khác và không cung cấp cho bên ngoài, trừ trường hợp pháp luật quy định.",
            "Ảnh được lưu mã hóa cùng phiếu, theo thời hạn lưu hồ sơ của bệnh viện. Chỉ nhân viên được phân quyền mới xem được.",
            "Điểm chỉ là tự nguyện. Ông/bà có thể bấm “Ký tay thay” để ký tên như thường. Việc khám, chữa bệnh không bị ảnh hưởng.",
            "Ông/bà có quyền rút lại sự đồng ý. Khi đó bệnh viện làm lại phiếu bằng chữ ký tay; phiếu cũ vẫn được lưu theo quy định về hồ sơ.",
            "Bấm “Tôi đồng ý” nghĩa là ông/bà đồng ý cho bệnh viện chụp, lưu và in ảnh dấu vân tay như trên.",
        ]);

    /// <summary>Mọi phiên bản đã phát hành, cũ trước mới sau.</summary>
    public static IReadOnlyList<FingerprintConsentText> All { get; } = [Version1];

    /// <summary>Phiên bản đang hiện (kiosk và màn hình ký): phiên bản phát hành sau cùng.</summary>
    public static FingerprintConsentText Current => All[^1];
}
