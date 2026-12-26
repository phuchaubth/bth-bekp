namespace Consent.Domain.Attendance;

/// <summary>
/// Giờ đổi ca trực của bệnh viện (quyết định 152), để biết ai đang trực lúc này từ ký hiệu trên lịch trực đã duyệt. Giờ địa phương.
/// </summary>
/// <param name="DayStart">Giờ bắt đầu ca ngày, cũng là giờ đổi người trực 24 giờ.</param>
/// <param name="NightStart">Giờ bắt đầu ca đêm.</param>
public sealed record DutyShiftHours(TimeOnly DayStart, TimeOnly NightStart)
{
    public static DutyShiftHours Default { get; } = new(new TimeOnly(7, 0), new TimeOnly(19, 0));

    /// <summary>Trực hành chánh cuối tuần, ngày lễ (HC) hết lúc này.</summary>
    private static readonly TimeOnly OfficeEnd = new(17, 0);

    /// <summary>
    /// Ký hiệu này của ngày <paramref name="date"/> trực từ lúc nào tới lúc nào. <c>null</c> khi là ngày nghỉ bù, hoặc ký hiệu bệnh viện
    /// tự thêm mà phần mềm không biết giờ: không đoán.
    /// </summary>
    public (DateTime Start, DateTime End)? Window(AttendanceSymbol symbol, DateOnly date)
    {
        ArgumentNullException.ThrowIfNull(symbol);
        var day = date.ToDateTime(DayStart);
        var night = date.ToDateTime(NightStart);
        return symbol switch
        {
            { Category: AttendanceCategory.Duty24 } => (day, day.AddDays(1)),
            { Category: not AttendanceCategory.DutyShift } => null,
            { Family: "N" } => (day, night),
            { Family: "Đ" } => (night, day.AddDays(1)),
            { Family: "HC" } => (day, date.ToDateTime(OfficeEnd)),
            { Code: "T16" } => (date.ToDateTime(new TimeOnly(16, 0)), date.AddDays(1).ToDateTime(new TimeOnly(8, 0))),
            _ => null,
        };
    }
}
