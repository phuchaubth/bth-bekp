namespace Consent.Application.Abstractions;

/// <summary>Một y lệnh điều trị của người bệnh trên HIS (quyết định 135). Thời gian là giờ của bệnh viện (UTC+7).</summary>
public sealed record ExternalTreatmentOrder(string OrderId, DateTime OrderedAt, string Content, string? OrderedBy);

public enum TreatmentOrderSourceStatus
{
    Found,

    /// <summary>Không lấy được (lỗi mạng, quá thời gian, CSDL bệnh viện lỗi, chưa cấu hình câu truy vấn y lệnh).</summary>
    Unavailable,

    /// <summary>Chưa cấu hình nguồn thông tin người bệnh (<c>PatientSource:Provider</c> = <c>None</c>).</summary>
    Disabled,
}

public sealed record TreatmentOrderSourceResult(TreatmentOrderSourceStatus Status, IReadOnlyList<ExternalTreatmentOrder> Orders)
{
    public static TreatmentOrderSourceResult Unavailable { get; } = new(TreatmentOrderSourceStatus.Unavailable, []);

    public static TreatmentOrderSourceResult Disabled { get; } = new(TreatmentOrderSourceStatus.Disabled, []);
}

/// <summary>
/// Y lệnh điều trị của người bệnh trên HIS theo mã người bệnh, từ ngày đến ngày (quyết định 135): chỉ đọc, để bác sĩ chọn làm
/// hướng xử trí của hồ sơ kết quả nguy cấp.
/// </summary>
public interface ITreatmentOrderSource
{
    Task<TreatmentOrderSourceResult> FindAsync(string patientCode, DateOnly from, DateOnly to, CancellationToken cancellationToken);
}
