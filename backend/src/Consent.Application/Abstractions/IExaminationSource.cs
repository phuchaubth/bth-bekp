namespace Consent.Application.Abstractions;

/// <summary>Lượt tiếp nhận đã bắt đầu khám trên HIS (quyết định 181). Thời gian là giờ của bệnh viện (UTC+7).</summary>
public sealed record ExternalExamination(string EncounterNo, DateTime StartedAt, string DoctorCode, string? DoctorName);

/// <summary>Giờ khám và bác sĩ khám của các lượt tiếp nhận trên HIS: chỉ đọc, chỉ hỏi đúng các lượt đang cần.</summary>
public interface IExaminationSource
{
    /// <summary>Số lượt nhiều nhất hỏi một lần.</summary>
    const int MaxEncounters = 100;

    /// <summary>Đã cấu hình nguồn thông tin người bệnh nên bật được.</summary>
    bool IsAvailable { get; }

    /// <summary>Các lượt đã bắt đầu khám; <c>null</c> khi không lấy được (HIS lỗi, quá thời gian, chưa đặt câu truy vấn).</summary>
    Task<IReadOnlyList<ExternalExamination>?> FindAsync(IReadOnlyCollection<string> encounterNos, CancellationToken cancellationToken);
}
