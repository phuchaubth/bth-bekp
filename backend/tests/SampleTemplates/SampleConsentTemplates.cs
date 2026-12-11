using Consent.Application.ConsentTemplates;
using Consent.Domain.Identity;

namespace Consent.Tests.Samples;

/// <summary>
/// Mẫu phiếu minh họa, chỉ dùng cho kiểm thử: ba mẫu đề xuất ban đầu (xem <c>docs/mau-phieu-de-xuat.md</c>; đủ các kiểu
/// khối, điều kiện hiển thị, câu hỏi tính điểm) và bốn mẫu bản giấy trước đây của bệnh viện (song ngữ, đầu phiếu có mã tài
/// liệu, dòng thông tin người bệnh, ô ký cuối phần…; thay bằng QT-KNGT-BM03 ở quyết định 104). Ứng dụng không tạo các mẫu
/// này; mẫu thật của bệnh viện nằm trong <see cref="DefaultConsentTemplates"/>.
/// </summary>
internal static class SampleConsentTemplates
{
    public static IReadOnlyList<DefaultConsentTemplate> All { get; } =
    [
        new("CK-01", "Giấy cam kết sử dụng dịch vụ khám bệnh, chữa bệnh", SystemRoles.Receptionist, Load("CK-01")),
        new("TT-01", "Phiếu cung cấp thông tin và cam kết chung", SystemRoles.Nurse, Load("TT-01")),
        new("TN-01", "Phiếu đánh giá nguy cơ té ngã và cam kết phối hợp phòng ngừa", SystemRoles.Nurse, Load("TN-01")),
        new(
            "QT-KNGT-BM02",
            "Giấy đồng thuận về chế độ thanh toán và quyền lợi khám chữa bệnh BHYT",
            SystemRoles.Receptionist,
            Load("QT-KNGT-BM02")),
        new("TTNB-NGOAITRU", "Phiếu thông tin người bệnh ngoại trú", SystemRoles.Receptionist, Load("TTNB-NGOAITRU")),
        new(
            "QT-KNGT-BM10",
            "Phiếu nhận định ban đầu và nhu cầu giáo dục sức khỏe người bệnh ngoại trú",
            SystemRoles.Doctor,
            Load("QT-KNGT-BM10")),
        new(
            "TUVAN-CONGTT",
            "Phiếu tư vấn tham gia và sử dụng cổng thông tin chính thức của bệnh viện",
            SystemRoles.Nurse,
            Load("TUVAN-CONGTT")),
    ];

    /// <summary>Mẫu minh họa, hoặc mẫu thật của bệnh viện (<see cref="DefaultConsentTemplates"/>), theo mã.</summary>
    public static DefaultConsentTemplate Get(string code) => All.Concat(DefaultConsentTemplates.All).Single(t => t.Code == code);

    private static string Load(string code)
    {
        var name = $"SampleTemplates.{code}.json";
        using var stream = typeof(SampleConsentTemplates).Assembly.GetManifestResourceStream(name)
            ?? throw new InvalidOperationException($"Thiếu tài nguyên mẫu minh họa {name}.");
        using var reader = new StreamReader(stream);
        return reader.ReadToEnd();
    }
}
