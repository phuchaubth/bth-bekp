using Consent.Domain.Common;

namespace Consent.Domain.Attendance;

/// <summary>
/// Lịch trực tháng (quyết định 81c): lịch của một khoa/phòng do khoa lập (trưởng khoa hoặc người được giao), gửi Phòng KHTH duyệt hoặc
/// trả lại kèm lý do; hoặc lịch trực toàn viện có tên (trực lãnh đạo, trực hành chính toàn viện…) do Phòng KHTH lập và duyệt. Lịch theo
/// tháng dương lịch (ngày 1 đến cuối tháng); mỗi người một dòng, mỗi ngày một ô ghi ký hiệu trực (T, N, Đ, HC, T16 và biến thể theo
/// ngày) hoặc nghỉ bù (B, B1, BL), cả ngày. Lịch đã duyệt điền sẵn vào bảng chấm công (ô chưa ghi tay); sau khi duyệt chỉ đổi được bằng
/// đề nghị đổi trực đã duyệt (<see cref="Swap"/>), hoặc Phòng KHTH trả lại để sửa.
/// </summary>
public sealed class DutyRoster : Entity, IAuditableEntity
{
    public const int TitleMaxLength = 100;
    public const int ReasonMaxLength = 500;
    public const int ActorNameMaxLength = 200;
    public const int MaxMembers = 500;

    /// <summary>Khóa duy nhất theo tháng: mã khoa/phòng (36 ký tự) hoặc tiền tố lịch toàn viện cộng tên lịch.</summary>
    public const int ScopeKeyMaxLength = 3 + TitleMaxLength;

    public const string HospitalScopePrefix = "TV:";

    public const string NotEditableMessage = "Lịch trực đã gửi Phòng KHTH hoặc đã duyệt: không sửa được. Phòng KHTH trả lại thì sửa tiếp.";

    private readonly List<DutyRosterMember> _members = [];
    private readonly List<DutyRosterEntry> _entries = [];

    private DutyRoster(Guid id)
        : base(id)
    {
    }

    public DutyRosterKind Kind { get; private set; }

    /// <summary>Khoa/phòng của lịch khoa; trống với lịch toàn viện.</summary>
    public Guid? DepartmentId { get; private set; }

    /// <summary>Tên lịch toàn viện (ví dụ: Trực lãnh đạo); trống với lịch khoa.</summary>
    public string? Title { get; private set; }

    /// <summary>Khóa không trùng trong tháng: mỗi khoa một lịch, mỗi tên lịch toàn viện một lịch.</summary>
    public string ScopeKey { get; private set; } = string.Empty;

    public int Year { get; private set; }

    public int Month { get; private set; }

    public DateOnly FromDate { get; private set; }

    public DateOnly ToDate { get; private set; }

    public DutyRosterStatus Status { get; private set; }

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

    public IReadOnlyList<DutyRosterMember> Members => _members;

    public IReadOnlyList<DutyRosterEntry> Entries => _entries;

    public bool IsEditable => Status == DutyRosterStatus.Draft;

    /// <summary>Người trên lịch theo thứ tự dòng (không gồm người đã bỏ ra).</summary>
    public IReadOnlyList<Guid> MemberIds =>
        [.. _members.Where(m => !m.Excluded).OrderBy(m => m.SortOrder).Select(m => m.UserId)];

    /// <summary>Ngày đầu, ngày cuối của tháng dương lịch.</summary>
    public static (DateOnly From, DateOnly To) MonthRange(int year, int month)
    {
        if (year is < 2000 or > 2100 || month is < 1 or > 12)
        {
            throw new DomainException("Tháng của lịch trực không hợp lệ.");
        }

        var first = new DateOnly(year, month, 1);
        return (first, first.AddMonths(1).AddDays(-1));
    }

    public static string DepartmentScope(Guid departmentId) => departmentId.ToString("D");

    public static string HospitalScope(string title) => HospitalScopePrefix + title;

    /// <summary>Tên lịch toàn viện đã cắt khoảng trắng; sai thì báo lỗi.</summary>
    public static string NormalizeTitle(string? title)
    {
        var trimmed = title?.Trim();
        if (string.IsNullOrEmpty(trimmed))
        {
            throw new DomainException("Nhập tên lịch trực toàn viện (ví dụ: Trực lãnh đạo).");
        }

        if (trimmed.Length > TitleMaxLength)
        {
            throw new DomainException($"Tên lịch trực tối đa {TitleMaxLength} ký tự.");
        }

        return trimmed;
    }

    /// <summary>Lịch trực của khoa/phòng trong tháng, với các nhân viên mặc định của khoa.</summary>
    public static DutyRoster CreateForDepartment(Guid departmentId, int year, int month, IEnumerable<Guid> memberIds, DateTimeOffset nowUtc)
    {
        ArgumentNullException.ThrowIfNull(memberIds);
        if (departmentId == Guid.Empty)
        {
            throw new DomainException("Chọn khoa/phòng của lịch trực.");
        }

        var roster = New(DutyRosterKind.Department, year, month, nowUtc);
        roster.DepartmentId = departmentId;
        roster.ScopeKey = DepartmentScope(departmentId);
        foreach (var userId in memberIds.Distinct())
        {
            roster.Append(userId);
        }

        return roster;
    }

    /// <summary>Lịch trực toàn viện có tên trong tháng (Phòng KHTH chọn người ở mọi khoa).</summary>
    public static DutyRoster CreateHospitalWide(string? title, int year, int month, DateTimeOffset nowUtc)
    {
        var roster = New(DutyRosterKind.Hospital, year, month, nowUtc);
        roster.Title = NormalizeTitle(title);
        roster.ScopeKey = HospitalScope(roster.Title);
        return roster;
    }

    public bool Contains(DateOnly date) => FromDate <= date && date <= ToDate;

    public bool HasMember(Guid userId) => _members.Exists(m => m.UserId == userId && !m.Excluded);

    /// <summary>Ký hiệu của một người trong một ngày; trống là không có lịch.</summary>
    public string? CodeOf(Guid userId, DateOnly date) => _entries.Find(e => e.UserId == userId && e.Date == date)?.Code;

    /// <summary>Đổi tên lịch trực toàn viện (lịch còn nháp).</summary>
    public void Rename(string? title, DateTimeOffset nowUtc)
    {
        if (Kind != DutyRosterKind.Hospital)
        {
            throw new DomainException("Chỉ đổi tên được lịch trực toàn viện.");
        }

        EnsureEditable();
        Title = NormalizeTitle(title);
        ScopeKey = HospitalScope(Title);
        UpdatedAtUtc = nowUtc;
    }

    /// <summary>Thêm một người vào cuối lịch (người đã bỏ ra thì đưa lại).</summary>
    public void AddMember(Guid userId, DateTimeOffset nowUtc)
    {
        EnsureEditable();
        var existing = _members.Find(m => m.UserId == userId);
        if (existing is { Excluded: false })
        {
            throw new DomainException("Người này đã có trên lịch trực.");
        }

        if (existing is not null)
        {
            EnsureRoom();
            existing.Include(NextSortOrder());
        }
        else
        {
            Append(userId);
        }

        UpdatedAtUtc = nowUtc;
    }

    /// <summary>Thêm những người chưa từng có trên lịch (cập nhật theo khoa); người đã bỏ ra không thêm lại.</summary>
    public int AddNewMembers(IEnumerable<Guid> userIds, DateTimeOffset nowUtc)
    {
        ArgumentNullException.ThrowIfNull(userIds);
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

    /// <summary>Bỏ một người khỏi lịch: xóa luôn các ngày đã xếp của người đó (không để lịch ẩn điền vào bảng chấm công).</summary>
    public void RemoveMember(Guid userId, DateTimeOffset nowUtc)
    {
        EnsureEditable();
        var member = _members.Find(m => m.UserId == userId && !m.Excluded)
            ?? throw new DomainException("Người này không có trên lịch trực.");
        member.Exclude();
        _entries.RemoveAll(e => e.UserId == userId);
        UpdatedAtUtc = nowUtc;
    }

    /// <summary>Sắp lại thứ tự dòng: phải gồm đúng những người đang có trên lịch.</summary>
    public void Reorder(IReadOnlyList<Guid> userIds, DateTimeOffset nowUtc)
    {
        ArgumentNullException.ThrowIfNull(userIds);
        EnsureEditable();
        var current = MemberIds;
        if (userIds.Count != current.Count || userIds.Distinct().Count() != userIds.Count || !userIds.All(current.Contains))
        {
            throw new DomainException("Thứ tự phải gồm đúng những người đang có trên lịch trực.");
        }

        for (var i = 0; i < userIds.Count; i++)
        {
            _members.Find(m => m.UserId == userIds[i])!.MoveTo(i + 1);
        }

        UpdatedAtUtc = nowUtc;
    }

    /// <summary>
    /// Ghi một ô (cả ngày): <paramref name="code"/> là ký hiệu trực hoặc nghỉ bù đã kiểm tra với danh mục (đã đổi sang biến thể đúng
    /// ngày); null là xóa ô.
    /// </summary>
    public void SetEntry(Guid userId, DateOnly date, string? code, AttendanceActor actor, DateTimeOffset nowUtc)
    {
        ArgumentNullException.ThrowIfNull(actor);
        EnsureEditable();
        EnsureCell(userId, date);
        Put(userId, date, code, actor.UserId, nowUtc);
        UpdatedAtUtc = nowUtc;
    }

    /// <summary>Khoa gửi lịch đã xếp cho Phòng KHTH duyệt.</summary>
    public void Submit(AttendanceActor actor, DateTimeOffset nowUtc)
    {
        ArgumentNullException.ThrowIfNull(actor);
        if (Kind != DutyRosterKind.Department)
        {
            throw new DomainException("Lịch trực toàn viện do Phòng KHTH duyệt luôn, không gửi.");
        }

        if (Status != DutyRosterStatus.Draft)
        {
            throw new DomainException("Lịch trực đã gửi Phòng KHTH.");
        }

        EnsureHasEntries();
        Status = DutyRosterStatus.Submitted;
        SubmittedByUserId = actor.UserId;
        SubmittedByName = Truncate(actor.Name);
        SubmittedAtUtc = nowUtc;
        UpdatedAtUtc = nowUtc;
    }

    /// <summary>Phòng KHTH duyệt: lịch khoa đã gửi; lịch toàn viện duyệt luôn từ nháp.</summary>
    public void Approve(AttendanceActor actor, DateTimeOffset nowUtc)
    {
        ArgumentNullException.ThrowIfNull(actor);
        if (Status == DutyRosterStatus.Approved)
        {
            throw new DomainException("Lịch trực đã duyệt.");
        }

        if (Kind == DutyRosterKind.Department && Status != DutyRosterStatus.Submitted)
        {
            throw new DomainException("Chỉ duyệt lịch trực khoa đã gửi.");
        }

        EnsureHasEntries();
        Status = DutyRosterStatus.Approved;
        ApprovedByUserId = actor.UserId;
        ApprovedByName = Truncate(actor.Name);
        ApprovedAtUtc = nowUtc;
        UpdatedAtUtc = nowUtc;
    }

    /// <summary>Phòng KHTH trả lại lịch (đã gửi hoặc đã duyệt) để sửa: phải ghi lý do; lịch về nháp, thôi điền vào bảng chấm công.</summary>
    public void Return(AttendanceActor actor, string? reason, DateTimeOffset nowUtc)
    {
        ArgumentNullException.ThrowIfNull(actor);
        if (Status == DutyRosterStatus.Draft)
        {
            throw new DomainException("Lịch trực đang ở nháp, chưa gửi hoặc chưa duyệt.");
        }

        var trimmed = reason?.Trim();
        if (string.IsNullOrEmpty(trimmed))
        {
            throw new DomainException("Nhập lý do trả lại lịch trực.");
        }

        if (trimmed.Length > ReasonMaxLength)
        {
            throw new DomainException($"Lý do tối đa {ReasonMaxLength} ký tự.");
        }

        Status = DutyRosterStatus.Draft;
        ApprovedByUserId = null;
        ApprovedByName = null;
        ApprovedAtUtc = null;
        ReturnedByName = Truncate(actor.Name);
        ReturnedAtUtc = nowUtc;
        ReturnReason = trimmed;
        UpdatedAtUtc = nowUtc;
    }

    /// <summary>
    /// Đổi trực đã duyệt: hai người đổi cho nhau toàn bộ ô của các ngày <paramref name="dates"/> (ngày một người trực, người kia không,
    /// thì chuyển ô sang người kia). Chỉ trên lịch đã duyệt.
    /// </summary>
    public void Swap(Guid firstUserId, Guid secondUserId, IReadOnlyCollection<DateOnly> dates, Guid byUserId, DateTimeOffset nowUtc)
    {
        ArgumentNullException.ThrowIfNull(dates);
        if (Status != DutyRosterStatus.Approved)
        {
            throw new DomainException("Chỉ đổi trực trên lịch trực đã duyệt.");
        }

        if (firstUserId == secondUserId)
        {
            throw new DomainException("Chọn người khác để đổi trực.");
        }

        if (!HasMember(firstUserId) || !HasMember(secondUserId))
        {
            throw new DomainException("Người đổi trực không có trên lịch trực.");
        }

        if (dates.Count == 0 || dates.Any(d => !Contains(d)))
        {
            throw new DomainException("Ngày đổi trực phải thuộc tháng của lịch trực.");
        }

        foreach (var date in dates.Distinct())
        {
            var first = CodeOf(firstUserId, date);
            var second = CodeOf(secondUserId, date);
            Put(firstUserId, date, second, byUserId, nowUtc);
            Put(secondUserId, date, first, byUserId, nowUtc);
        }

        UpdatedAtUtc = nowUtc;
    }

    private static DutyRoster New(DutyRosterKind kind, int year, int month, DateTimeOffset nowUtc)
    {
        var (from, to) = MonthRange(year, month);
        return new DutyRoster(Guid.CreateVersion7())
        {
            Kind = kind,
            Year = year,
            Month = month,
            FromDate = from,
            ToDate = to,
            Status = DutyRosterStatus.Draft,
            CreatedAtUtc = nowUtc,
            UpdatedAtUtc = nowUtc,
        };
    }

    private void Put(Guid userId, DateOnly date, string? code, Guid byUserId, DateTimeOffset nowUtc)
    {
        var existing = _entries.Find(e => e.UserId == userId && e.Date == date);
        if (code is null)
        {
            if (existing is not null)
            {
                _entries.Remove(existing);
            }

            return;
        }

        var normalized = AttendanceSymbol.NormalizeCode(code) ?? throw new DomainException(AttendanceSymbol.CodeInvalidMessage);
        if (existing is not null)
        {
            existing.Change(normalized, byUserId, nowUtc);
        }
        else
        {
            _entries.Add(new DutyRosterEntry(Id, userId, date, normalized, byUserId, nowUtc));
        }
    }

    private void EnsureEditable()
    {
        if (!IsEditable)
        {
            throw new DomainException(NotEditableMessage);
        }
    }

    private void EnsureHasEntries()
    {
        if (!_entries.Exists(e => HasMember(e.UserId)))
        {
            throw new DomainException("Lịch trực chưa xếp ngày trực nào.");
        }
    }

    private void EnsureCell(Guid userId, DateOnly date)
    {
        if (!Contains(date))
        {
            throw new DomainException($"Ngày {date:dd/MM/yyyy} không thuộc tháng {Month:D2}/{Year} của lịch trực.");
        }

        if (!HasMember(userId))
        {
            throw new DomainException("Người này không có trên lịch trực.");
        }
    }

    private void Append(Guid userId)
    {
        if (userId == Guid.Empty)
        {
            throw new DomainException("Nhân viên không hợp lệ.");
        }

        EnsureRoom();
        _members.Add(new DutyRosterMember(Id, userId, NextSortOrder()));
    }

    private void EnsureRoom()
    {
        if (_members.Count(m => !m.Excluded) >= MaxMembers)
        {
            throw new DomainException($"Một lịch trực tối đa {MaxMembers} người.");
        }
    }

    private int NextSortOrder() => _members.Count == 0 ? 1 : _members.Max(m => m.SortOrder) + 1;

    private static string Truncate(string name)
    {
        var trimmed = name.Trim();
        return trimmed.Length > ActorNameMaxLength ? trimmed[..ActorNameMaxLength] : trimmed;
    }
}

/// <summary>Một dòng người trên lịch trực: thứ tự dòng, đã bỏ ra khỏi lịch hay chưa.</summary>
public sealed class DutyRosterMember
{
    internal DutyRosterMember(Guid rosterId, Guid userId, int sortOrder)
    {
        RosterId = rosterId;
        UserId = userId;
        SortOrder = sortOrder;
    }

    public Guid RosterId { get; private set; }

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

/// <summary>Một ô của lịch trực: một người, một ngày, một ký hiệu trực hoặc nghỉ bù (cả ngày).</summary>
public sealed class DutyRosterEntry
{
    internal DutyRosterEntry(Guid rosterId, Guid userId, DateOnly date, string code, Guid updatedByUserId, DateTimeOffset updatedAtUtc)
    {
        RosterId = rosterId;
        UserId = userId;
        Date = date;
        Code = code;
        UpdatedByUserId = updatedByUserId;
        UpdatedAtUtc = updatedAtUtc;
    }

    public Guid RosterId { get; private set; }

    public Guid UserId { get; private set; }

    public DateOnly Date { get; private set; }

    public string Code { get; private set; }

    public Guid UpdatedByUserId { get; private set; }

    public DateTimeOffset UpdatedAtUtc { get; private set; }

    internal void Change(string code, Guid updatedByUserId, DateTimeOffset updatedAtUtc)
    {
        Code = code;
        UpdatedByUserId = updatedByUserId;
        UpdatedAtUtc = updatedAtUtc;
    }
}
