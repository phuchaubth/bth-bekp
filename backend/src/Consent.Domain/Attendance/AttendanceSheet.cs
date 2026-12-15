using Consent.Domain.Common;

namespace Consent.Domain.Attendance;

/// <summary>Người thao tác trên bảng chấm công (lưu tên lúc thao tác để nhật ký không đổi khi tài khoản đổi tên).</summary>
public sealed record AttendanceActor(Guid UserId, string Name);

/// <summary>
/// Bảng chấm công của một khoa/phòng trong một kỳ (quyết định 81, theo mẫu bảng chấm công bệnh viện): danh sách nhân viên (dòng) và
/// các ô người chấm công đã ghi; ô chưa ghi lấy giá trị mặc định (X ngày làm việc, L ngày lễ, P ngày nghỉ phép đã duyệt, trống cuối
/// tuần, xem <see cref="AttendanceGrid"/>). Khoa ghi khi bảng ở trạng thái Nháp, gửi Phòng TCCB; Phòng TCCB duyệt (khóa, lưu ảnh chụp
/// lưới) hoặc trả lại kèm lý do. Kỳ (từ ngày, đến ngày) chốt lúc tạo bảng.
/// </summary>
public sealed class AttendanceSheet : Entity, IAuditableEntity
{
    public const int ReasonMaxLength = 500;
    public const int ActorNameMaxLength = 200;
    public const int MaxMembers = 500;

    public const string NotEditableMessage = "Bảng chấm công đã gửi Phòng TCCB hoặc đã duyệt: không sửa được. Phòng TCCB trả lại thì khoa sửa tiếp.";

    private readonly List<AttendanceSheetMember> _members = [];
    private readonly List<AttendanceMark> _marks = [];

    private AttendanceSheet(Guid id)
        : base(id)
    {
    }

    public Guid DepartmentId { get; private set; }

    public int Year { get; private set; }

    public int Month { get; private set; }

    public DateOnly FromDate { get; private set; }

    public DateOnly ToDate { get; private set; }

    public AttendanceSheetStatus Status { get; private set; }

    public DateTimeOffset CreatedAtUtc { get; private set; }

    public DateTimeOffset UpdatedAtUtc { get; private set; }

    public Guid? SubmittedByUserId { get; private set; }

    public string? SubmittedByName { get; private set; }

    public DateTimeOffset? SubmittedAtUtc { get; private set; }

    public Guid? ApprovedByUserId { get; private set; }

    public string? ApprovedByName { get; private set; }

    public DateTimeOffset? ApprovedAtUtc { get; private set; }

    public string? ReturnedByName { get; private set; }

    public DateTimeOffset? ReturnedAtUtc { get; private set; }

    public string? ReturnReason { get; private set; }

    /// <summary>Ảnh chụp lưới (JSON) lúc Phòng TCCB duyệt: bảng đã duyệt hiển thị, xuất theo ảnh chụp này, không tính lại.</summary>
    public string? LockedGrid { get; private set; }

    public IReadOnlyList<AttendanceSheetMember> Members => _members;

    public IReadOnlyList<AttendanceMark> Marks => _marks;

    public bool IsEditable => Status == AttendanceSheetStatus.Draft;

    /// <summary>Nhân viên trên bảng theo thứ tự dòng (không gồm người đã bỏ ra).</summary>
    public IReadOnlyList<Guid> MemberIds =>
        [.. _members.Where(m => !m.Excluded).OrderBy(m => m.SortOrder).Select(m => m.UserId)];

    public static AttendanceSheet Create(
        Guid departmentId,
        int year,
        int month,
        int periodStartDay,
        IEnumerable<Guid> memberIds,
        DateTimeOffset nowUtc)
    {
        if (departmentId == Guid.Empty)
        {
            throw new DomainException("Chọn khoa/phòng của bảng chấm công.");
        }

        var (from, to) = AttendanceCalendar.Period(year, month, periodStartDay);
        var sheet = new AttendanceSheet(Guid.CreateVersion7())
        {
            DepartmentId = departmentId,
            Year = year,
            Month = month,
            FromDate = from,
            ToDate = to,
            Status = AttendanceSheetStatus.Draft,
            CreatedAtUtc = nowUtc,
            UpdatedAtUtc = nowUtc,
        };
        foreach (var userId in memberIds.Distinct())
        {
            sheet.Append(userId);
        }

        return sheet;
    }

    public bool Contains(DateOnly date) => FromDate <= date && date <= ToDate;

    public bool HasMember(Guid userId) => _members.Exists(m => m.UserId == userId && !m.Excluded);

    /// <summary>Thêm một nhân viên vào cuối bảng (người đã bỏ ra thì đưa lại).</summary>
    public void AddMember(Guid userId, DateTimeOffset nowUtc)
    {
        EnsureEditable();
        var existing = _members.Find(m => m.UserId == userId);
        if (existing is { Excluded: false })
        {
            throw new DomainException("Nhân viên đã có trên bảng chấm công.");
        }

        if (existing is not null)
        {
            existing.Include(NextSortOrder());
        }
        else
        {
            Append(userId);
        }

        UpdatedAtUtc = nowUtc;
    }

    /// <summary>Thêm những người chưa từng có trên bảng (cập nhật danh sách theo khoa); người đã bỏ ra không thêm lại.</summary>
    public int AddNewMembers(IEnumerable<Guid> userIds, DateTimeOffset nowUtc)
    {
        EnsureEditable();
        var added = 0;
        foreach (var userId in userIds.Distinct())
        {
            if (!_members.Exists(m => m.UserId == userId))
            {
                Append(userId);
                added++;
            }
        }

        if (added > 0)
        {
            UpdatedAtUtc = nowUtc;
        }

        return added;
    }

    /// <summary>Bỏ nhân viên khỏi bảng (các ô đã ghi giữ lại nếu thêm lại).</summary>
    public void RemoveMember(Guid userId, DateTimeOffset nowUtc)
    {
        EnsureEditable();
        var member = _members.Find(m => m.UserId == userId && !m.Excluded)
            ?? throw new DomainException("Nhân viên không có trên bảng chấm công.");
        member.Exclude();
        UpdatedAtUtc = nowUtc;
    }

    /// <summary>Sắp lại thứ tự dòng: phải gồm đúng các nhân viên đang có trên bảng.</summary>
    public void Reorder(IReadOnlyList<Guid> userIds, DateTimeOffset nowUtc)
    {
        EnsureEditable();
        var current = MemberIds;
        if (userIds.Count != current.Count || userIds.Distinct().Count() != userIds.Count || !userIds.All(current.Contains))
        {
            throw new DomainException("Thứ tự phải gồm đúng các nhân viên đang có trên bảng chấm công.");
        }

        for (var i = 0; i < userIds.Count; i++)
        {
            _members.Find(m => m.UserId == userIds[i])!.MoveTo(i + 1);
        }

        UpdatedAtUtc = nowUtc;
    }

    /// <summary>
    /// Ghi một ô (nửa ngày): <paramref name="code"/> là ký hiệu đã kiểm tra với danh mục (đã đổi sang biến thể đúng ngày), null là
    /// để trống ô. Ô đã ghi thay giá trị mặc định.
    /// </summary>
    public void SetMark(Guid userId, DateOnly date, AttendanceHalf half, string? code, AttendanceActor actor, DateTimeOffset nowUtc)
    {
        ArgumentNullException.ThrowIfNull(actor);
        EnsureEditable();
        EnsureCell(userId, date, half);
        string? normalized = null;
        if (code is not null)
        {
            normalized = AttendanceSymbol.NormalizeCode(code) ?? throw new DomainException(AttendanceSymbol.CodeInvalidMessage);
        }

        var existing = _marks.Find(m => m.UserId == userId && m.Date == date && m.Half == half);
        if (existing is not null)
        {
            existing.Change(normalized, actor.UserId, nowUtc);
        }
        else
        {
            _marks.Add(new AttendanceMark(Id, userId, date, half, normalized, actor.UserId, nowUtc));
        }

        UpdatedAtUtc = nowUtc;
    }

    /// <summary>Bỏ ô đã ghi: ô trở lại giá trị mặc định.</summary>
    public bool ClearMark(Guid userId, DateOnly date, AttendanceHalf half, DateTimeOffset nowUtc)
    {
        EnsureEditable();
        EnsureCell(userId, date, half);
        var removed = _marks.RemoveAll(m => m.UserId == userId && m.Date == date && m.Half == half) > 0;
        if (removed)
        {
            UpdatedAtUtc = nowUtc;
        }

        return removed;
    }

    public void Submit(AttendanceActor actor, DateTimeOffset nowUtc)
    {
        ArgumentNullException.ThrowIfNull(actor);
        if (Status != AttendanceSheetStatus.Draft)
        {
            throw new DomainException("Bảng chấm công đã gửi Phòng TCCB.");
        }

        if (MemberIds.Count == 0)
        {
            throw new DomainException("Bảng chấm công chưa có nhân viên.");
        }

        Status = AttendanceSheetStatus.Submitted;
        SubmittedByUserId = actor.UserId;
        SubmittedByName = Truncate(actor.Name);
        SubmittedAtUtc = nowUtc;
        UpdatedAtUtc = nowUtc;
    }

    /// <summary>Phòng TCCB duyệt bảng đã gửi: khóa bảng, lưu ảnh chụp lưới <paramref name="lockedGrid"/>.</summary>
    public void Approve(AttendanceActor actor, string lockedGrid, DateTimeOffset nowUtc)
    {
        ArgumentNullException.ThrowIfNull(actor);
        if (Status != AttendanceSheetStatus.Submitted)
        {
            throw new DomainException("Chỉ duyệt bảng chấm công khoa đã gửi.");
        }

        if (string.IsNullOrWhiteSpace(lockedGrid))
        {
            throw new DomainException("Thiếu ảnh chụp bảng chấm công khi duyệt.");
        }

        Status = AttendanceSheetStatus.Approved;
        ApprovedByUserId = actor.UserId;
        ApprovedByName = Truncate(actor.Name);
        ApprovedAtUtc = nowUtc;
        LockedGrid = lockedGrid;
        UpdatedAtUtc = nowUtc;
    }

    /// <summary>Phòng TCCB trả lại bảng (đã gửi hoặc đã duyệt) để khoa sửa: phải ghi lý do; bỏ khóa và ảnh chụp.</summary>
    public void Return(AttendanceActor actor, string? reason, DateTimeOffset nowUtc)
    {
        ArgumentNullException.ThrowIfNull(actor);
        if (Status == AttendanceSheetStatus.Draft)
        {
            throw new DomainException("Bảng chấm công đang ở khoa, chưa gửi.");
        }

        var trimmed = reason?.Trim();
        if (string.IsNullOrEmpty(trimmed))
        {
            throw new DomainException("Nhập lý do trả lại bảng chấm công.");
        }

        if (trimmed.Length > ReasonMaxLength)
        {
            throw new DomainException($"Lý do tối đa {ReasonMaxLength} ký tự.");
        }

        Status = AttendanceSheetStatus.Draft;
        ApprovedByUserId = null;
        ApprovedByName = null;
        ApprovedAtUtc = null;
        LockedGrid = null;
        ReturnedByName = Truncate(actor.Name);
        ReturnedAtUtc = nowUtc;
        ReturnReason = trimmed;
        UpdatedAtUtc = nowUtc;
    }

    private void EnsureEditable()
    {
        if (!IsEditable)
        {
            throw new DomainException(NotEditableMessage);
        }
    }

    private void EnsureCell(Guid userId, DateOnly date, AttendanceHalf half)
    {
        if (!Enum.IsDefined(half))
        {
            throw new DomainException("Buổi không hợp lệ.");
        }

        if (!Contains(date))
        {
            throw new DomainException($"Ngày {date:dd/MM/yyyy} không thuộc kỳ chấm công {FromDate:dd/MM/yyyy}–{ToDate:dd/MM/yyyy}.");
        }

        if (!HasMember(userId))
        {
            throw new DomainException("Nhân viên không có trên bảng chấm công.");
        }
    }

    private void Append(Guid userId)
    {
        if (userId == Guid.Empty)
        {
            throw new DomainException("Nhân viên không hợp lệ.");
        }

        if (_members.Count(m => !m.Excluded) >= MaxMembers)
        {
            throw new DomainException($"Một bảng chấm công tối đa {MaxMembers} nhân viên.");
        }

        _members.Add(new AttendanceSheetMember(Id, userId, NextSortOrder()));
    }

    private int NextSortOrder() => _members.Count == 0 ? 1 : _members.Max(m => m.SortOrder) + 1;

    private static string Truncate(string name)
    {
        var trimmed = name.Trim();
        return trimmed.Length > ActorNameMaxLength ? trimmed[..ActorNameMaxLength] : trimmed;
    }
}

/// <summary>Một dòng nhân viên của bảng chấm công: thứ tự dòng, đã bỏ ra khỏi bảng hay chưa.</summary>
public sealed class AttendanceSheetMember
{
    internal AttendanceSheetMember(Guid sheetId, Guid userId, int sortOrder)
    {
        SheetId = sheetId;
        UserId = userId;
        SortOrder = sortOrder;
    }

    public Guid SheetId { get; private set; }

    public Guid UserId { get; private set; }

    public int SortOrder { get; private set; }

    public bool Excluded { get; private set; }

    internal void Exclude() => Excluded = true;

    internal void Include(int sortOrder)
    {
        Excluded = false;
        SortOrder = sortOrder;
    }

    internal void MoveTo(int sortOrder) => SortOrder = sortOrder;
}

/// <summary>Một ô nửa ngày người chấm công đã ghi (thay giá trị mặc định); <see cref="Code"/> null là ô để trống.</summary>
public sealed class AttendanceMark
{
    internal AttendanceMark(Guid sheetId, Guid userId, DateOnly date, AttendanceHalf half, string? code, Guid updatedByUserId, DateTimeOffset updatedAtUtc)
    {
        SheetId = sheetId;
        UserId = userId;
        Date = date;
        Half = half;
        Code = code;
        UpdatedByUserId = updatedByUserId;
        UpdatedAtUtc = updatedAtUtc;
    }

    public Guid SheetId { get; private set; }

    public Guid UserId { get; private set; }

    public DateOnly Date { get; private set; }

    public AttendanceHalf Half { get; private set; }

    public string? Code { get; private set; }

    public Guid UpdatedByUserId { get; private set; }

    public DateTimeOffset UpdatedAtUtc { get; private set; }

    internal void Change(string? code, Guid updatedByUserId, DateTimeOffset updatedAtUtc)
    {
        Code = code;
        UpdatedByUserId = updatedByUserId;
        UpdatedAtUtc = updatedAtUtc;
    }
}
