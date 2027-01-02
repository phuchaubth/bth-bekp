using System.Security.Cryptography;
using System.Text;
using Consent.Domain.Common;

namespace Consent.Domain.OutpatientAssessments;

public enum ExaminationAlertOutcome
{
    /// <summary>Đã nhắn bác sĩ khám.</summary>
    Sent,

    /// <summary>Mã HIS của bác sĩ chưa khai ở tài khoản BTH-DOP nào, hoặc tài khoản đó không lập được phiếu bác sĩ.</summary>
    NoDoctor,

    /// <summary>Phát hiện khi đã quá lâu (vừa bật chức năng, HIS vừa có lại): không nhắn dồn dập.</summary>
    TooLate,
}

/// <summary>
/// Một lượt tiếp nhận đã khám quá số phút quy định mà chưa có phiếu nhận định của bác sĩ (quyết định 181). Mỗi lượt một dòng: có dòng này
/// thì không hỏi HIS về lượt đó nữa và không báo lại.
/// </summary>
public sealed class ExaminationAlert : Entity
{
    public const int CodeMaxLength = 100;
    public const int NameMaxLength = 200;

    private ExaminationAlert(Guid id, string encounterNo, Guid patientId, DateTimeOffset startedAt, string doctorCode, DateTimeOffset createdAtUtc)
        : base(id)
    {
        EncounterNo = encounterNo;
        PatientId = patientId;
        StartedAt = startedAt;
        DoctorCode = doctorCode;
        CreatedAtUtc = createdAtUtc;
    }

    public string EncounterNo { get; private set; }

    public Guid PatientId { get; private set; }

    /// <summary>Giờ bắt đầu khám trên HIS.</summary>
    public DateTimeOffset StartedAt { get; private set; }

    /// <summary>Mã HIS của bác sĩ khám.</summary>
    public string DoctorCode { get; private set; }

    public string? DoctorName { get; private set; }

    public Guid? DoctorUserId { get; private set; }

    public ExaminationAlertOutcome Outcome { get; private set; }

    public DateTimeOffset CreatedAtUtc { get; private set; }

    /// <summary>Mã cố định theo số tiếp nhận: dịch vụ dừng giữa chừng rồi làm lại thì tin không gửi trùng.</summary>
    public static Guid IdOf(string encounterNo) =>
        new(SHA256.HashData(Encoding.UTF8.GetBytes($"examination-alert:{encounterNo}")).AsSpan(0, 16));

    public static ExaminationAlert Create(
        string encounterNo, Guid patientId, DateTimeOffset startedAt, string doctorCode, string? doctorName, Guid? doctorUserId,
        ExaminationAlertOutcome outcome, DateTimeOffset nowUtc)
    {
        if (string.IsNullOrWhiteSpace(encounterNo) || string.IsNullOrWhiteSpace(doctorCode))
        {
            throw new DomainException("Thiếu số tiếp nhận hoặc bác sĩ khám.");
        }

        return new ExaminationAlert(IdOf(encounterNo), encounterNo, patientId, startedAt, Cut(doctorCode, CodeMaxLength), nowUtc)
        {
            DoctorName = doctorName is null ? null : Cut(doctorName, NameMaxLength),
            DoctorUserId = doctorUserId,
            Outcome = outcome,
        };
    }

    private static string Cut(string text, int length) => text.Length <= length ? text : text[..length];
}
