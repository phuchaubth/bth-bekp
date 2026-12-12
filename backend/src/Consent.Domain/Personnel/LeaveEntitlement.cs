using Consent.Domain.Common;

namespace Consent.Domain.Personnel;

/// <summary>
/// Số phép năm Phòng TCCB chốt cho một người trong một năm (quyết định 78), thay cho số tạm tính theo hồ sơ (<see cref="LeavePolicy"/>):
/// ví dụ cộng phép năm trước chuyển sang, trừ ngày nghỉ không lương dài. Không có dòng này thì dùng số tạm tính.
/// </summary>
public sealed class LeaveEntitlement : Entity, IAuditableEntity
{
    public const int NoteMaxLength = 200;
    public const decimal MaxDays = 99.5m;

    private LeaveEntitlement(Guid id)
        : base(id)
    {
    }

    public Guid UserId { get; private set; }

    public int Year { get; private set; }

    public decimal Days { get; private set; }

    public string? Note { get; private set; }

    public DateTimeOffset UpdatedAtUtc { get; private set; }

    public static LeaveEntitlement Create(Guid userId, int year, decimal days, string? note, DateTimeOffset nowUtc)
    {
        if (userId == Guid.Empty)
        {
            throw new DomainException("Tài khoản không hợp lệ.");
        }

        LeavePolicy.CheckYear(year);
        var entitlement = new LeaveEntitlement(Guid.CreateVersion7()) { UserId = userId, Year = year };
        entitlement.Update(days, note, nowUtc);
        return entitlement;
    }

    public void Update(decimal days, string? note, DateTimeOffset nowUtc)
    {
        if (days < 0 || days > MaxDays || decimal.Remainder(days * 2, 1) != 0)
        {
            throw new DomainException($"Số phép năm tính theo nửa ngày (0,5), từ 0 đến {PersonnelText.Days(MaxDays)} ngày.");
        }

        Note = PersonnelText.Optional(note, NoteMaxLength, "Ghi chú");
        Days = days;
        UpdatedAtUtc = nowUtc;
    }
}

/// <summary>
/// Số phép năm tạm tính (Bộ luật Lao động 2019 điều 113, 114; Nghị định 145/2020/NĐ-CP điều 66): số ngày phép cơ bản cộng 1 ngày cho mỗi
/// đủ 5 năm làm việc (tính đến 31/12 của năm); năm vào làm tính theo số tháng làm việc (tháng vào làm từ ngày 15 trở về trước được tính
/// cả tháng), làm tròn 0,5 lên 1 ngày. Phòng TCCB chốt số khác bằng <see cref="LeaveEntitlement"/>.
/// </summary>
public static class LeavePolicy
{
    public const int MinYear = 2000;
    public const int MaxYear = 2100;

    public static decimal SuggestedDays(int year, DateOnly? hireDate, int annualLeaveDays)
    {
        if (hireDate is not { } hired)
        {
            return annualLeaveDays;
        }

        if (hired.Year > year)
        {
            return 0;
        }

        var full = annualLeaveDays + SeniorityDays(year, hired);
        if (hired.Year < year)
        {
            return full;
        }

        var months = 12 - hired.Month + (hired.Day <= 15 ? 1 : 0);
        return Math.Round(full * months / 12m, MidpointRounding.AwayFromZero);
    }

    /// <summary>Số ngày cộng thêm theo thâm niên: 1 ngày cho mỗi đủ 5 năm làm việc tính đến 31/12 của năm.</summary>
    public static int SeniorityDays(int year, DateOnly hireDate) => hireDate.Year >= year ? 0 : (year - hireDate.Year) / 5;

    /// <summary>Số ngày thứ Hai đến thứ Sáu trong khoảng (gợi ý số ngày nghỉ; người làm theo ca sửa lại theo lịch của mình).</summary>
    public static int Weekdays(DateOnly fromDate, DateOnly toDate)
    {
        var count = 0;
        for (var day = fromDate; day <= toDate; day = day.AddDays(1))
        {
            if (day.DayOfWeek is not (DayOfWeek.Saturday or DayOfWeek.Sunday))
            {
                count++;
            }
        }

        return count;
    }

    public static void CheckYear(int year)
    {
        if (year is < MinYear or > MaxYear)
        {
            throw new DomainException("Năm không hợp lệ.");
        }
    }
}
