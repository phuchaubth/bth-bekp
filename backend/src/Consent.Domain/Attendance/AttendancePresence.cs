namespace Consent.Domain.Attendance;

/// <summary>Nhóm của một nhân viên trên dashboard chấm công trong một ngày (quyết định 89).</summary>
public enum AttendancePresenceGroup
{
    /// <summary>Không phải điểm danh: ngày không phải làm (Chủ nhật, ngày lễ, thứ Bảy khoa/phòng không làm) hoặc được miễn điểm danh.</summary>
    NotRequired,

    /// <summary>Đã vào: có ít nhất một lần điểm danh trong ngày.</summary>
    Present,

    /// <summary>Vắng có lý do: chưa điểm danh và mọi buổi phải làm đều có lý do.</summary>
    Excused,

    /// <summary>Chưa điểm danh: chưa điểm danh lần nào, còn buổi phải làm không có lý do.</summary>
    Missing,
}

/// <summary>
/// Lý do vắng một buổi (quyết định 89): ký hiệu không phải đi làm hành chính trên bảng chấm công của buổi đó, từ đơn nghỉ phép đã duyệt
/// (<see cref="AttendanceCellSource.Leave"/>), lịch trực đã duyệt (trực, nghỉ bù: <see cref="AttendanceCellSource.Duty"/>) hoặc ô
/// người chấm công đã ghi (ốm, công tác, học…: <see cref="AttendanceCellSource.Manual"/>).
/// </summary>
public sealed record AttendanceAbsenceReason(AttendanceHalf Half, string Code, string Name, AttendanceCellSource Source);

/// <summary>
/// Một nhân viên trong một ngày trên dashboard chấm công (quyết định 89). Đã vào khi có ít nhất một lần điểm danh; đi trễ, về sớm là
/// trễ, sớm quá số phút cho phép (cách tính như trang Theo dõi điểm danh). Chưa điểm danh lần nào thì vắng có lý do khi mọi buổi phải
/// làm đều có lý do, còn lại là chưa điểm danh; <see cref="NotDueYet"/> là hôm nay chưa đến giờ bắt đầu buổi phải làm đầu tiên không có
/// lý do (ví dụ nghỉ phép buổi sáng, buổi chiều chưa đến giờ).
/// </summary>
public sealed record AttendancePresence(
    AttendancePresenceGroup Group,
    AttendancePunchDay Day,
    IReadOnlyList<AttendanceAbsenceReason> Reasons,
    bool NotDueYet)
{
    /// <summary>Đã vào và đi trễ quá số phút cho phép.</summary>
    public bool Late => Group == AttendancePresenceGroup.Present && Day.LateBeyondGrace;

    /// <summary>Đã vào và về sớm quá số phút cho phép.</summary>
    public bool Early => Group == AttendancePresenceGroup.Present && Day.EarlyBeyondGrace;

    /// <summary>
    /// Lý do vắng của hai buổi trong ngày theo ô bảng chấm công (dựng bằng <see cref="AttendanceGrid.Build"/>, không kèm điểm danh): ô
    /// từ đơn nghỉ phép, lịch trực hoặc người chấm công ghi, có ký hiệu trong danh mục và không phải nhóm đi làm hành chính (X, ĐH).
    /// </summary>
    public static IReadOnlyList<AttendanceAbsenceReason> ReasonsOf(AttendanceCell morning, AttendanceCell afternoon, AttendanceSymbolCatalog catalog)
    {
        ArgumentNullException.ThrowIfNull(morning);
        ArgumentNullException.ThrowIfNull(afternoon);
        ArgumentNullException.ThrowIfNull(catalog);
        List<AttendanceAbsenceReason> reasons = [];
        foreach (var (half, cell) in new[] { (AttendanceHalf.Morning, morning), (AttendanceHalf.Afternoon, afternoon) })
        {
            if (cell.Source is AttendanceCellSource.Leave or AttendanceCellSource.Duty or AttendanceCellSource.Manual
                && catalog.Find(cell.Code) is { } symbol
                && symbol.Category != AttendanceCategory.TimeWork)
            {
                reasons.Add(new AttendanceAbsenceReason(half, symbol.Code, symbol.Name, cell.Source));
            }
        }

        return reasons;
    }

    /// <param name="day">Điểm danh trong ngày, tính với <c>applies</c> là người này không được miễn điểm danh.</param>
    /// <param name="reasons">Lý do vắng các buổi (<see cref="ReasonsOf"/>).</param>
    /// <param name="hours">Giờ làm việc của người này.</param>
    /// <param name="now">Giờ hiện tại (giờ bệnh viện) khi <paramref name="day"/> là hôm nay; null với ngày đã qua.</param>
    public static AttendancePresence Classify(
        AttendancePunchDay day, IReadOnlyList<AttendanceAbsenceReason> reasons, AttendanceWorkHours hours, TimeOnly? now)
    {
        ArgumentNullException.ThrowIfNull(day);
        ArgumentNullException.ThrowIfNull(reasons);
        ArgumentNullException.ThrowIfNull(hours);
        if (day.Status == AttendancePunchDayStatus.NotRequired)
        {
            return new AttendancePresence(AttendancePresenceGroup.NotRequired, day, [], false);
        }

        var own = reasons.Where(r => day.RequiredHalves.Contains(r.Half)).ToList();
        if (day.In is not null || day.Out is not null)
        {
            return new AttendancePresence(AttendancePresenceGroup.Present, day, own, false);
        }

        var remaining = day.RequiredHalves.Where(half => own.TrueForAll(r => r.Half != half)).ToList();
        if (remaining.Count == 0)
        {
            return new AttendancePresence(AttendancePresenceGroup.Excused, day, own, false);
        }

        var notDueYet = now is { } time && time < hours.Half(remaining[0]).Start;
        return new AttendancePresence(AttendancePresenceGroup.Missing, day, own, notDueYet);
    }
}
