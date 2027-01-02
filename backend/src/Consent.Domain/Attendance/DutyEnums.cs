namespace Consent.Domain.Attendance;

/// <summary>Loại lịch trực (quyết định 81c): lịch của một khoa/phòng, hoặc lịch toàn viện do Phòng KHTH lập (trực lãnh đạo…).</summary>
public enum DutyRosterKind
{
    Department,

    Hospital,
}

/// <summary>Lịch trực tháng: khoa lập (Nháp), gửi Phòng KHTH (Đã gửi), Phòng KHTH duyệt (Đã duyệt) hoặc trả lại kèm lý do.</summary>
public enum DutyRosterStatus
{
    Draft,

    Submitted,

    Approved,
}

/// <summary>
/// Đề nghị đổi trực: chờ người được đề nghị đồng ý, rồi chờ người duyệt lịch (Phòng KHTH) duyệt; người được đề nghị không đồng ý, người
/// duyệt không duyệt, người đề nghị rút (hoặc phần mềm hủy khi lịch bị trả lại khoa).
/// </summary>
public enum DutySwapStatus
{
    PendingCounterpart,

    PendingApproval,

    Approved,

    Declined,

    Rejected,

    Cancelled,
}
