using System.Text.Json.Nodes;
using Consent.Application.ConsentTemplates;
using Consent.Domain.ConsentForms;
using Consent.Domain.Meetings;
using Consent.Domain.Patients;

namespace Consent.Application.ConsentForms;

/// <summary>Thông tin in ở đầu phiếu (mục <c>Hospital</c>). Mặc định là chỗ trống để bệnh viện cấu hình.</summary>
public sealed class HospitalOptions
{
    public const string SectionName = "Hospital";

    /// <summary>Cơ quan chủ quản, ví dụ "SỞ Y TẾ ...".</summary>
    public string ParentAgency { get; set; } = "SỞ Y TẾ [TỈNH/THÀNH PHỐ]";

    public string Name { get; set; } = "BỆNH VIỆN [TÊN BỆNH VIỆN]";

    /// <summary>Địa danh ghi ở dòng ngày tháng, ví dụ "Hà Nội".</summary>
    public string Place { get; set; } = "[Địa danh]";
}

/// <summary>Mọi dữ liệu cần để dựng PDF một phiếu (chỉ gồm trường đang hiển thị).</summary>
public sealed record ConsentPdfDocument(
    HospitalOptions Hospital,
    string DepartmentName,
    string TemplateCode,
    int TemplateVersionNo,
    string FormNo,
    TemplateDefinition Definition,
    JsonObject Data,
    IReadOnlyDictionary<string, ScoreResult> Scores,
    ConsentPatientInfo Patient,
    ConsentRepresentativeInfo? Representative,
    DateOnly DocumentDate,
    bool IsFinal,
    ConsentDecision? Decision = null,
    ConsentPdfSignature? PatientSignature = null,
    ConsentPdfConfirmation? HospitalConfirmation = null,
    IReadOnlyList<ConsentPdfConfirmation?>? StepConfirmations = null)
{
    /// <summary>Logo bệnh viện in ở góc trên bên trái (PNG/JPEG); không có thì in như cũ.</summary>
    public Settings.LogoImage? Logo { get; init; }

    /// <summary>Lượt tiếp nhận gắn với phiếu (quyết định 25): in ở chân mỗi trang để đối soát.</summary>
    public ConsentEncounter? Encounter { get; init; }

    /// <summary>
    /// Khung chữ ký của bệnh viện (quyết định 26): mỗi chỗ ký in khung này, chữ ký nằm giữa khung, chỗ chưa ký là khung trống.
    /// Không có, hoặc ảnh không in được (JPG), thì chỗ ký in như cũ.
    /// </summary>
    public Settings.LogoImage? SignatureFrame { get; init; }

    /// <summary>
    /// Phiếu chỉ nhân viên ký (phiếu nhận định ban đầu ngoại trú của điều dưỡng, quyết định 137): không in ô ký của người
    /// bệnh/người đại diện.
    /// </summary>
    public bool StaffOnly { get; init; }

    /// <summary>Loại phiếu nhận định khi <see cref="StaffOnly"/>: của điều dưỡng hay của bác sĩ (quyết định 165).</summary>
    public Consent.Domain.OutpatientAssessments.OutpatientAssessmentKind AssessmentKind { get; init; }

    /// <summary>Số tuổi ghi ở phần bệnh nhi của phiếu nhận định ngoại trú ("&lt; 16 tuổi"), theo tham số (quyết định 141).</summary>
    public int PediatricYears { get; init; } = OutpatientAssessments.OutpatientAssessmentDefinitions.PaperPediatricYears;
}

/// <summary>
/// Chữ ký tay (hoặc ảnh điểm chỉ) của người bệnh/người đại diện: ảnh PNG đã chuẩn hóa, thời điểm ký (giờ Việt Nam).
/// </summary>
public sealed record ConsentPdfSignature(byte[] ImagePng, DateTimeOffset SignedAt, string? Statement = null)
{
    /// <summary>Ký chung một lần cho cả bộ phiếu: dòng ghi số phiếu được ký cùng (in dưới chữ ký).</summary>
    public string? SignedTogether { get; init; }

    /// <summary>
    /// Ngón tay khi người bệnh điểm chỉ thay chữ ký (quyết định 130): ảnh in nguyên màu xám, không tô màu, không ghép khung
    /// chữ ký; dưới tên in "Điểm chỉ (ngón …)" và "Lúc …" thay cho "Ký lúc …". Null với chữ ký tay.
    /// </summary>
    public FingerPosition? Finger { get; init; }
}

/// <summary>
/// Xác nhận bằng tài khoản phía bệnh viện: họ tên, chức danh, thời điểm (giờ Việt Nam). Với các bước trung gian,
/// <see cref="ConsentPdfDocument.StepConfirmations"/> theo đúng thứ tự <c>signatures.steps</c> (bước chưa làm là <c>null</c>).
/// </summary>
public sealed record ConsentPdfConfirmation(string Name, string? Title, DateTimeOffset ConfirmedAt, byte[]? ImagePng = null)
{
    /// <summary><see cref="ConfirmedAt"/> là giờ được duyệt, không phải giờ ký thực tế (quyết định 176): bản in ghi rõ "giờ được duyệt".</summary>
    public bool IsApprovedTime { get; init; }
}

public sealed record ConsentPdfFile(byte[] Content, string FileName);

/// <summary>Dựng PDF khổ A4 của phiếu (phông có đủ dấu tiếng Việt được nhúng vào file).</summary>
public interface IConsentPdfRenderer
{
    byte[] Render(ConsentPdfDocument document);
}

/// <summary>Nhãn tiếng Anh khi in bản tiếng Anh của mẫu (quyết định 104).</summary>
public static class EnglishLabels
{
    public static string Gender(Gender gender) => gender == Domain.Patients.Gender.Male ? "Male" : "Female";

    /// <summary>Tên ngón tay điểm chỉ (quyết định 130), ví dụ "right index finger".</summary>
    public static string Finger(FingerPosition finger) => finger switch
    {
        FingerPosition.RightThumb => "right thumb",
        FingerPosition.RightIndex => "right index finger",
        FingerPosition.RightMiddle => "right middle finger",
        FingerPosition.RightRing => "right ring finger",
        FingerPosition.RightLittle => "right little finger",
        FingerPosition.LeftThumb => "left thumb",
        FingerPosition.LeftIndex => "left index finger",
        FingerPosition.LeftMiddle => "left middle finger",
        FingerPosition.LeftRing => "left ring finger",
        FingerPosition.LeftLittle => "left little finger",
        _ => finger.ToString(),
    };

    /// <summary>Dòng dưới tên người bệnh khi điểm chỉ, ví dụ "Fingerprint (right index finger)".</summary>
    public static string FingerprintLine(FingerPosition finger) => $"Fingerprint ({Finger(finger)})";

    /// <summary>Thời điểm điểm chỉ (giờ Việt Nam), ví dụ "At 08:30, 16/12/2026".</summary>
    public static string FingerprintTime(DateTimeOffset at) => $"At {at:HH:mm}, {at:dd/MM/yyyy}";

    public static string Relationship(RepresentativeRelationship relationship) => relationship switch
    {
        RepresentativeRelationship.Father => "Father",
        RepresentativeRelationship.Mother => "Mother",
        RepresentativeRelationship.Spouse => "Spouse",
        RepresentativeRelationship.Child => "Child",
        RepresentativeRelationship.Sibling => "Sibling",
        RepresentativeRelationship.Guardian => "Guardian",
        RepresentativeRelationship.Relative => "Other relative",
        _ => "Other",
    };
}

/// <summary>Nhãn tiếng Việt dùng khi in phiếu, xuất dữ liệu và báo cáo (khớp với nhãn trên giao diện).</summary>
public static class VietnameseLabels
{
    public static string Gender(Gender gender) => gender == Domain.Patients.Gender.Male ? "Nam" : "Nữ";

    public static string Status(ConsentFormStatus status) => status switch
    {
        ConsentFormStatus.Draft => "Nháp",
        ConsentFormStatus.PendingSignature => "Chờ ký",
        ConsentFormStatus.Completed => "Hoàn tất",
        ConsentFormStatus.Cancelled => "Đã hủy",
        ConsentFormStatus.Revoked => "Đã thu hồi",
        _ => status.ToString(),
    };

    public static string Decision(ConsentDecision decision) => decision == ConsentDecision.Agreed ? "Đồng ý" : "Từ chối";

    public static string SignerKind(ConsentSignerKind kind) => kind == ConsentSignerKind.Patient ? "Người bệnh" : "Người đại diện";

    /// <summary>Tên ngón tay điểm chỉ (quyết định 130), ví dụ "ngón trỏ phải".</summary>
    public static string Finger(FingerPosition finger) => finger switch
    {
        FingerPosition.RightThumb => "ngón cái phải",
        FingerPosition.RightIndex => "ngón trỏ phải",
        FingerPosition.RightMiddle => "ngón giữa phải",
        FingerPosition.RightRing => "ngón áp út phải",
        FingerPosition.RightLittle => "ngón út phải",
        FingerPosition.LeftThumb => "ngón cái trái",
        FingerPosition.LeftIndex => "ngón trỏ trái",
        FingerPosition.LeftMiddle => "ngón giữa trái",
        FingerPosition.LeftRing => "ngón áp út trái",
        FingerPosition.LeftLittle => "ngón út trái",
        _ => finger.ToString(),
    };

    /// <summary>Dòng dưới tên người bệnh khi điểm chỉ, ví dụ "Điểm chỉ (ngón trỏ phải)".</summary>
    public static string FingerprintLine(FingerPosition finger) => $"Điểm chỉ ({Finger(finger)})";

    /// <summary>Thời điểm điểm chỉ (giờ Việt Nam), ví dụ "Lúc 08:30, 16/12/2026".</summary>
    public static string FingerprintTime(DateTimeOffset at) => $"Lúc {at:HH:mm}, {at:dd/MM/yyyy}";

    public static string Relationship(RepresentativeRelationship relationship) => relationship switch
    {
        RepresentativeRelationship.Father => "Cha",
        RepresentativeRelationship.Mother => "Mẹ",
        RepresentativeRelationship.Spouse => "Vợ/Chồng",
        RepresentativeRelationship.Child => "Con",
        RepresentativeRelationship.Sibling => "Anh/chị/em ruột",
        RepresentativeRelationship.Guardian => "Người giám hộ",
        RepresentativeRelationship.Relative => "Người thân khác",
        _ => "Khác",
    };

    /// <summary>Tuổi tròn tại ngày <paramref name="onDate"/>.</summary>
    public static int Age(DateOnly dateOfBirth, DateOnly onDate)
    {
        var age = onDate.Year - dateOfBirth.Year;
        return onDate < dateOfBirth.AddYears(age) ? age - 1 : age;
    }
}
