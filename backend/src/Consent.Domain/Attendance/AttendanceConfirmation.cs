using Consent.Domain.Common;

namespace Consent.Domain.Attendance;

/// <summary>
/// Nhân viên tự xác nhận công của mình một ngày (quyết định 81): lưu ký hiệu hai buổi lúc xác nhận. Hạn xác nhận là hết ngày làm
/// việc tiếp theo (thứ Hai–thứ Sáu, trừ ngày lễ); quá hạn vẫn xác nhận được nhưng ghi muộn để khoa theo dõi. Ngày không có ký hiệu
/// nào (cuối tuần không trực) không cần xác nhận. Mỗi người xác nhận mỗi ngày một lần.
/// </summary>
public sealed class AttendanceConfirmation : Entity, IAuditableEntity
{
    /// <summary>Hai mã tối đa 10 ký tự và dấu "/".</summary>
    public const int CodesMaxLength = (AttendanceSymbol.CodeMaxLength * 2) + 1;

    private AttendanceConfirmation(Guid id)
        : base(id)
    {
    }

    public Guid UserId { get; private set; }

    public DateOnly Date { get; private set; }

    /// <summary>Ký hiệu hai buổi lúc xác nhận, dạng "Sáng/Chiều" (ví dụ "X/X", "T1/", "P/X").</summary>
    public string Codes { get; private set; } = string.Empty;

    /// <summary>Ngày cuối được xác nhận đúng hạn (ngày làm việc tiếp theo).</summary>
    public DateOnly Deadline { get; private set; }

    public bool Late { get; private set; }

    public DateTimeOffset ConfirmedAtUtc { get; private set; }

    /// <param name="morning">Ký hiệu buổi sáng của ngày theo bảng chấm công (null là ô trống).</param>
    /// <param name="afternoon">Ký hiệu buổi chiều.</param>
    /// <param name="today">Ngày hôm nay theo giờ bệnh viện.</param>
    public static AttendanceConfirmation Create(
        Guid userId,
        DateOnly date,
        string? morning,
        string? afternoon,
        AttendanceCalendar calendar,
        DateOnly today,
        DateTimeOffset nowUtc)
    {
        ArgumentNullException.ThrowIfNull(calendar);
        if (userId == Guid.Empty)
        {
            throw new DomainException("Nhân viên không hợp lệ.");
        }

        if (date > today)
        {
            throw new DomainException("Chỉ xác nhận công của hôm nay hoặc ngày đã qua.");
        }

        if (morning is null && afternoon is null)
        {
            throw new DomainException("Ngày này không có công để xác nhận.");
        }

        var deadline = calendar.NextWorkingDay(date);
        return new AttendanceConfirmation(Guid.CreateVersion7())
        {
            UserId = userId,
            Date = date,
            Codes = $"{Code(morning)}/{Code(afternoon)}",
            Deadline = deadline,
            Late = today > deadline,
            ConfirmedAtUtc = nowUtc,
        };
    }

    private static string Code(string? code) =>
        code is null ? string.Empty : AttendanceSymbol.NormalizeCode(code) ?? throw new DomainException(AttendanceSymbol.CodeInvalidMessage);
}
