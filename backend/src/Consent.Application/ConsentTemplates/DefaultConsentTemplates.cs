using Consent.Domain.Identity;

namespace Consent.Application.ConsentTemplates;

/// <summary>Một mẫu phiếu khởi tạo sẵn: mã, tên, vai trò xác nhận phía bệnh viện và định nghĩa (JSON).</summary>
public sealed record DefaultConsentTemplate(string Code, string Name, string HospitalSignerRoleCode, string ContentJson);

/// <summary>
/// Mẫu phiếu thật của bệnh viện (chuyển từ bản Word; xem <c>docs/mau-phieu.md</c>). Quyết định 104: "Phiếu đăng ký
/// khám bệnh ngoại trú" (QT-KNGT/BM03 lần ban hành 08, bản tiếng Việt kèm bản tiếng Anh), thay bốn mẫu trước (các mẫu đó
/// chuyển sang mẫu minh họa của kiểm thử). Được tạo khi khởi tạo dữ liệu nếu chưa có mã; bệnh viện chỉnh nội dung bằng cách
/// phát hành phiên bản mới, không cần sửa code. Mẫu cũ đã có trên máy chủ không bị xóa (giữ phiếu đã ký); quản trị đánh dấu
/// "Ngưng sử dụng". Quyết định 202: thêm "Giấy cung cấp thông tin và cam kết chung về nhập viện nội trú" (mã số 40/BV2, song ngữ)
/// của Khoa Cấp cứu; cách ký như phiếu đăng ký khám bệnh.
/// </summary>
public static class DefaultConsentTemplates
{
    /// <summary>Mã mẫu "Phiếu đăng ký khám bệnh ngoại trú".</summary>
    public const string OutpatientRegistrationCode = "QT-KNGT-BM03";

    /// <summary>
    /// Mã mẫu "Giấy cung cấp thông tin và cam kết chung về nhập viện nội trú" (quyết định 202): có mục menu "Nội trú" và danh sách
    /// riêng, không nằm chung danh sách phiếu ngoại trú.
    /// </summary>
    public const string InpatientAdmissionCode = "40-BV2";

    public static IReadOnlyList<DefaultConsentTemplate> All { get; } =
    [
        new(OutpatientRegistrationCode, "Phiếu đăng ký khám bệnh ngoại trú", SystemRoles.Receptionist, Load(OutpatientRegistrationCode)),
        new(
            InpatientAdmissionCode,
            "Giấy cung cấp thông tin và cam kết chung về nhập viện nội trú",
            SystemRoles.Nurse,
            Load(InpatientAdmissionCode)),
    ];

    private static string Load(string code)
    {
        var name = $"ConsentTemplates.Defaults.{code}.json";
        using var stream = typeof(DefaultConsentTemplates).Assembly.GetManifestResourceStream(name)
            ?? throw new InvalidOperationException($"Thiếu tài nguyên mẫu phiếu {name}.");
        using var reader = new StreamReader(stream);
        return reader.ReadToEnd();
    }
}
