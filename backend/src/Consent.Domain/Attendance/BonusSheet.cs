using Consent.Domain.Common;

namespace Consent.Domain.Attendance;

/// <summary>
/// Một dòng tính sẵn khi lập bảng thu nhập tăng thêm: người, khoa/phòng hiển thị, mã nhân viên, Mã TCKT, nhóm (tên, trang, thứ tự lúc
/// lập), kết quả tính tự động. Thứ tự trong danh sách là thứ tự dòng.
/// </summary>
public sealed record BonusRowDraft(
    Guid UserId,
    Guid DepartmentId,
    string DepartmentName,
    string FullName,
    string? EmployeeCode,
    string? FinanceCode,
    Guid? GroupId,
    string GroupName,
    BonusPage Page,
    int GroupOrder,
    BonusComputation Computed);

/// <summary>
/// Bảng thu nhập tăng thêm của một tháng (quyết định 81e), mỗi tháng một bảng. Phòng TCCB lập khi mọi khoa/phòng đã có bảng chấm công
/// được duyệt; sửa mức hưởng (ghi lý do), số ngày không tính TNTT (bắt buộc ghi lý do), ghi chú; lập lại khi bảng chấm công đổi (giữ các
/// chỗ đã sửa tay); chốt thì khóa; mở chốt phải ghi lý do. Dòng lưu tên, khoa/phòng, nhóm lúc lập nên bảng đã chốt không đổi theo danh
/// mục.
/// </summary>
public sealed class BonusSheet : Entity, IAuditableEntity
{
    public const int ActorNameMaxLength = 200;
    public const int MaxRows = 5000;

    public const string LockedMessage = "Bảng thu nhập tăng thêm đã chốt: mở chốt (ghi lý do) rồi mới sửa, lập lại được.";

    private readonly List<BonusRow> _rows = [];

    private BonusSheet(Guid id)
        : base(id)
    {
    }

    public int Year { get; private set; }

    public int Month { get; private set; }

    public DateOnly FromDate { get; private set; }

    public DateOnly ToDate { get; private set; }

    public BonusSheetStatus Status { get; private set; }

    public string CreatedByName { get; private set; } = string.Empty;

    public DateTimeOffset CreatedAtUtc { get; private set; }

    /// <summary>Người, giờ lập (hoặc lập lại) gần nhất: bảng chấm công duyệt sau giờ này là đã đổi sau khi lập.</summary>
    public string BuiltByName { get; private set; } = string.Empty;

    public DateTimeOffset BuiltAtUtc { get; private set; }

    public DateTimeOffset UpdatedAtUtc { get; private set; }

    public string? LockedByName { get; private set; }

    public DateTimeOffset? LockedAtUtc { get; private set; }

    public string? UnlockedByName { get; private set; }

    public DateTimeOffset? UnlockedAtUtc { get; private set; }

    public string? UnlockReason { get; private set; }

    public IReadOnlyList<BonusRow> Rows => _rows;

    public bool IsEditable => Status == BonusSheetStatus.Draft;

    /// <summary>Số ngày của kỳ: số ngày không tính TNTT không quá số này.</summary>
    public int PeriodDays => ToDate.DayNumber - FromDate.DayNumber + 1;

    public static BonusSheet Create(
        int year, int month, DateOnly from, DateOnly to, IReadOnlyList<BonusRowDraft> rows, AttendanceActor actor, DateTimeOffset nowUtc)
    {
        ArgumentNullException.ThrowIfNull(actor);
        if (year is < 2000 or > 2100 || month is < 1 or > 12 || to < from)
        {
            throw new DomainException("Tháng chấm công không hợp lệ.");
        }

        var sheet = new BonusSheet(Guid.CreateVersion7())
        {
            Year = year,
            Month = month,
            FromDate = from,
            ToDate = to,
            Status = BonusSheetStatus.Draft,
            CreatedByName = Name(actor),
            CreatedAtUtc = nowUtc,
        };
        sheet.Apply(rows, actor, nowUtc);
        return sheet;
    }

    /// <summary>
    /// Lập lại từ bảng chấm công, hồ sơ hiện tại: người còn trên bảng giữ mức hưởng, số ngày không tính, ghi chú đã sửa tay; người không
    /// còn thì bỏ dòng; người mới thêm dòng.
    /// </summary>
    public void Rebuild(IReadOnlyList<BonusRowDraft> rows, AttendanceActor actor, DateTimeOffset nowUtc)
    {
        ArgumentNullException.ThrowIfNull(actor);
        EnsureEditable();
        Apply(rows, actor, nowUtc);
    }

    /// <summary>Sửa một dòng: đổi khác số tự tính thì phải ghi lý do; trở về đúng số tự tính thì bỏ lý do.</summary>
    public BonusRow EditRow(
        Guid rowId,
        decimal rate,
        string? rateNote,
        decimal excludedDays,
        string? excludedReason,
        string? note,
        AttendanceActor actor,
        DateTimeOffset nowUtc)
    {
        ArgumentNullException.ThrowIfNull(actor);
        EnsureEditable();
        var row = _rows.Find(r => r.Id == rowId) ?? throw new DomainException("Không tìm thấy dòng của bảng thu nhập tăng thêm.");
        row.Edit(rate, rateNote, excludedDays, excludedReason, note, PeriodDays, Name(actor), nowUtc);
        UpdatedAtUtc = nowUtc;
        return row;
    }

    public void Lock(AttendanceActor actor, DateTimeOffset nowUtc)
    {
        ArgumentNullException.ThrowIfNull(actor);
        EnsureEditable();
        Status = BonusSheetStatus.Locked;
        LockedByName = Name(actor);
        LockedAtUtc = nowUtc;
        UpdatedAtUtc = nowUtc;
    }

    public void Unlock(AttendanceActor actor, string? reason, DateTimeOffset nowUtc)
    {
        ArgumentNullException.ThrowIfNull(actor);
        if (Status != BonusSheetStatus.Locked)
        {
            throw new DomainException("Bảng thu nhập tăng thêm chưa chốt.");
        }

        var text = IncomeBonus.Optional(reason, IncomeBonus.ReasonMaxLength, "Lý do mở chốt")
            ?? throw new DomainException("Ghi lý do mở chốt.");
        Status = BonusSheetStatus.Draft;
        UnlockedByName = Name(actor);
        UnlockedAtUtc = nowUtc;
        UnlockReason = text;
        UpdatedAtUtc = nowUtc;
    }

    private void Apply(IReadOnlyList<BonusRowDraft> rows, AttendanceActor actor, DateTimeOffset nowUtc)
    {
        ArgumentNullException.ThrowIfNull(rows);
        if (rows.Count > MaxRows)
        {
            throw new DomainException($"Bảng thu nhập tăng thêm tối đa {MaxRows} dòng.");
        }

        if (rows.Select(r => r.UserId).Distinct().Count() != rows.Count)
        {
            throw new DomainException("Mỗi người chỉ một dòng trên bảng thu nhập tăng thêm.");
        }

        var keep = rows.Select(r => r.UserId).ToHashSet();
        _rows.RemoveAll(r => !keep.Contains(r.UserId));
        for (var i = 0; i < rows.Count; i++)
        {
            var draft = rows[i];
            if (_rows.Find(r => r.UserId == draft.UserId) is { } existing)
            {
                existing.Refresh(draft, i + 1);
            }
            else
            {
                _rows.Add(BonusRow.Create(Id, draft, i + 1));
            }
        }

        _rows.Sort((a, b) => a.SortOrder.CompareTo(b.SortOrder));
        BuiltByName = Name(actor);
        BuiltAtUtc = nowUtc;
        UpdatedAtUtc = nowUtc;
    }

    private void EnsureEditable()
    {
        if (!IsEditable)
        {
            throw new DomainException(LockedMessage);
        }
    }

    private static string Name(AttendanceActor actor)
    {
        var name = actor.Name.Trim();
        return name.Length > ActorNameMaxLength ? name[..ActorNameMaxLength] : name;
    }
}

/// <summary>
/// Một người trên bảng thu nhập tăng thêm: số tự tính lúc lập (<see cref="AutoRate"/>, <see cref="AutoExcludedDays"/>,
/// <see cref="AutoNote"/>) và số Phòng TCCB dùng; sửa khác số tự tính thì có lý do (<see cref="RateNote"/>,
/// <see cref="ExcludedReason"/>).
/// </summary>
public sealed class BonusRow : IAuditableEntity
{
    public const int NameMaxLength = 200;

    private BonusRow()
    {
    }

    public Guid Id { get; private set; }

    public Guid SheetId { get; private set; }

    public Guid UserId { get; private set; }

    /// <summary>Khoa/phòng hiển thị (khoa/phòng chính nếu có trên bảng chấm công của khoa đó).</summary>
    public Guid DepartmentId { get; private set; }

    public string DepartmentName { get; private set; } = string.Empty;

    public string FullName { get; private set; } = string.Empty;

    public string? EmployeeCode { get; private set; }

    public string? FinanceCode { get; private set; }

    /// <summary>Nhóm lúc lập; null là chưa xếp nhóm.</summary>
    public Guid? GroupId { get; private set; }

    public string GroupName { get; private set; } = string.Empty;

    public BonusPage Page { get; private set; }

    public int GroupOrder { get; private set; }

    public int SortOrder { get; private set; }

    public decimal AutoRate { get; private set; }

    public decimal Rate { get; private set; }

    /// <summary>Lý do đổi mức hưởng khác số tự tính; null là dùng số tự tính.</summary>
    public string? RateNote { get; private set; }

    public decimal AutoExcludedDays { get; private set; }

    public decimal ExcludedDays { get; private set; }

    /// <summary>Lý do sửa số ngày không tính khác số tự tính; null là dùng số tự tính.</summary>
    public string? ExcludedReason { get; private set; }

    public string? AutoNote { get; private set; }

    public string? Note { get; private set; }

    /// <summary>Phòng TCCB đã sửa ghi chú (lập lại giữ ghi chú đã sửa).</summary>
    public bool NoteEdited { get; private set; }

    /// <summary>Nghỉ cả kỳ: mức hưởng theo ký hiệu, không trừ ngày.</summary>
    public bool FullPeriod { get; private set; }

    /// <summary>Ngày mới vào làm (sau ngày đầu kỳ).</summary>
    public DateOnly? HiredOn { get; private set; }

    /// <summary>Ngày nghỉ việc nằm trong kỳ.</summary>
    public DateOnly? LeftOn { get; private set; }

    public string? EditedByName { get; private set; }

    public DateTimeOffset? EditedAtUtc { get; private set; }

    internal static BonusRow Create(Guid sheetId, BonusRowDraft draft, int sortOrder)
    {
        var row = new BonusRow { Id = Guid.CreateVersion7(), SheetId = sheetId, UserId = draft.UserId };
        row.Refresh(draft, sortOrder);
        return row;
    }

    /// <summary>Ghi số tự tính mới; số đã sửa tay (có lý do), ghi chú đã sửa thì giữ.</summary>
    internal void Refresh(BonusRowDraft draft, int sortOrder)
    {
        ArgumentNullException.ThrowIfNull(draft);
        if (draft.UserId == Guid.Empty || draft.DepartmentId == Guid.Empty || !Enum.IsDefined(draft.Page))
        {
            throw new DomainException("Dòng của bảng thu nhập tăng thêm không hợp lệ.");
        }

        var computed = draft.Computed;
        IncomeBonus.EnsureRate(computed.Rate, "Mức hưởng");
        DepartmentId = draft.DepartmentId;
        DepartmentName = Cut(draft.DepartmentName);
        FullName = Cut(draft.FullName);
        EmployeeCode = draft.EmployeeCode;
        FinanceCode = draft.FinanceCode;
        GroupId = draft.GroupId;
        GroupName = Cut(draft.GroupName);
        Page = draft.Page;
        GroupOrder = draft.GroupOrder;
        SortOrder = sortOrder;
        AutoRate = computed.Rate;
        if (RateNote is null)
        {
            Rate = computed.Rate;
        }

        AutoExcludedDays = computed.ExcludedDays;
        if (ExcludedReason is null)
        {
            ExcludedDays = computed.ExcludedDays;
        }

        AutoNote = computed.Note;
        if (!NoteEdited)
        {
            Note = computed.Note;
        }

        FullPeriod = computed.FullPeriod;
        HiredOn = computed.HiredOn;
        LeftOn = computed.LeftOn;
    }

    internal void Edit(
        decimal rate,
        string? rateNote,
        decimal excludedDays,
        string? excludedReason,
        string? note,
        int periodDays,
        string actorName,
        DateTimeOffset nowUtc)
    {
        IncomeBonus.EnsureRate(rate, "Mức hưởng");
        var rateText = IncomeBonus.Optional(rateNote, IncomeBonus.ReasonMaxLength, "Lý do đổi mức hưởng");
        if (rate != AutoRate && rateText is null)
        {
            throw new DomainException(RateNoteRequiredMessage);
        }

        if (excludedDays < 0 || excludedDays > periodDays || excludedDays * 2 != decimal.Truncate(excludedDays * 2))
        {
            throw new DomainException($"Số ngày không tính TNTT từ 0 đến {periodDays}, theo nửa ngày (ví dụ 1,5).");
        }

        var reasonText = IncomeBonus.Optional(excludedReason, IncomeBonus.ReasonMaxLength, "Lý do sửa số ngày không tính TNTT");
        if (excludedDays != AutoExcludedDays && reasonText is null)
        {
            throw new DomainException(ExcludedReasonRequiredMessage);
        }

        var noteText = IncomeBonus.Optional(note, IncomeBonus.NoteMaxLength, "Ghi chú");
        Rate = rate;
        RateNote = rate == AutoRate ? null : rateText;
        ExcludedDays = excludedDays;
        ExcludedReason = excludedDays == AutoExcludedDays ? null : reasonText;
        NoteEdited = !string.Equals(noteText, AutoNote, StringComparison.Ordinal);
        Note = noteText;
        EditedByName = actorName;
        EditedAtUtc = nowUtc;
    }

    public const string RateNoteRequiredMessage = "Ghi lý do đổi mức hưởng khác số tự tính.";

    public const string ExcludedReasonRequiredMessage = "Ghi lý do sửa số ngày không tính TNTT khác số tự tính.";

    private static string Cut(string value)
    {
        var text = value.Trim();
        return text.Length > NameMaxLength ? text[..NameMaxLength] : text;
    }
}
