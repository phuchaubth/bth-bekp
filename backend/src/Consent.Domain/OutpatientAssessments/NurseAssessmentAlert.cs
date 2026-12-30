using System.Security.Cryptography;
using System.Text;
using Consent.Domain.Common;

namespace Consent.Domain.OutpatientAssessments;

public enum NurseAssessmentAlertKind
{
    /// <summary>Phiếu đăng ký khám bệnh đã ký xong mà lượt chưa có phiếu nhận định của điều dưỡng.</summary>
    Missing,

    /// <summary>Phiếu nhận định của điều dưỡng đã lập mà chưa ký hoàn tất.</summary>
    Unsigned,
}

/// <summary>Một lần đã nhắc điều dưỡng về phiếu nhận định (quyết định 184): mỗi lượt, mỗi phiếu nhắc một lần.</summary>
public sealed class NurseAssessmentAlert : Entity
{
    private NurseAssessmentAlert(Guid id, NurseAssessmentAlertKind kind, Guid patientId, int recipients, DateTimeOffset createdAtUtc)
        : base(id)
    {
        Kind = kind;
        PatientId = patientId;
        Recipients = recipients;
        CreatedAtUtc = createdAtUtc;
    }

    public NurseAssessmentAlertKind Kind { get; private set; }

    public Guid PatientId { get; private set; }

    /// <summary>Lượt chưa có phiếu.</summary>
    public string? EncounterNo { get; private set; }

    /// <summary>Phiếu chưa ký.</summary>
    public Guid? AssessmentId { get; private set; }

    /// <summary>Số người đã báo.</summary>
    public int Recipients { get; private set; }

    public DateTimeOffset CreatedAtUtc { get; private set; }

    /// <summary>Mã cố định theo lượt hoặc phiếu: dịch vụ dừng giữa chừng rồi làm lại thì không nhắc trùng.</summary>
    public static Guid IdOf(NurseAssessmentAlertKind kind, string subject) => Hash($"nurse-assessment-alert:{kind}:{subject}");

    /// <summary>Mã tin gửi cho một người, để gửi lại không thành hai tin.</summary>
    public static Guid MessageIdOf(Guid alertId, Guid recipientId) => Hash($"nurse-assessment-alert:{alertId:N}:{recipientId:N}");

    public static NurseAssessmentAlert ForMissing(Guid patientId, string encounterNo, int recipients, DateTimeOffset nowUtc) =>
        new(IdOf(NurseAssessmentAlertKind.Missing, encounterNo), NurseAssessmentAlertKind.Missing, patientId, recipients, nowUtc) { EncounterNo = encounterNo };

    public static NurseAssessmentAlert ForUnsigned(Guid patientId, Guid assessmentId, int recipients, DateTimeOffset nowUtc) =>
        new(IdOf(NurseAssessmentAlertKind.Unsigned, assessmentId.ToString("N")), NurseAssessmentAlertKind.Unsigned, patientId, recipients, nowUtc)
        {
            AssessmentId = assessmentId,
        };

    private static Guid Hash(string text) => new(SHA256.HashData(Encoding.UTF8.GetBytes(text)).AsSpan(0, 16));
}
