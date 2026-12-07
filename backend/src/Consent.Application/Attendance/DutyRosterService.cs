using System.Globalization;
using Consent.Application.Abstractions;
using Consent.Application.Common;
using Consent.Application.Settings;
using Consent.Domain.Attendance;
using Consent.Domain.Authorization;
using Consent.Domain.Common;
using Consent.Shared;

namespace Consent.Application.Attendance;

/// <summary>
/// Lịch trực (quyết định 81c). Người lập lịch của khoa/phòng (<see cref="Permissions.DutyPlan"/>, trưởng khoa hoặc người được giao) lập
/// lịch tháng cho khoa/phòng của mình, gửi Phòng KHTH; Phòng KHTH (<see cref="Permissions.DutyApprove"/>) duyệt hoặc trả lại có lý do,
/// lập lịch trực toàn viện có tên (trực lãnh đạo…), xem và in lịch trực toàn viện để Giám đốc ký, duyệt đổi trực. Nhân viên
/// (<see cref="Permissions.AttendanceSelf"/>) xem lịch đã duyệt của khoa/phòng mình và lịch toàn viện đã duyệt, lịch trực của mình, đề
/// nghị và trả lời đổi trực (xem <c>DutyRosterService.Swaps.cs</c>). Lịch đã duyệt điền sẵn vào bảng chấm công (ô chưa ghi tay).
/// </summary>
public sealed partial class DutyRosterService(
    IDutyRosterRepository rosters,
    IAttendanceRepository attendance,
    IDepartmentRepository departments,
    IUserRepository users,
    SettingsService hospital,
    IDutyRosterPdfRenderer pdf,
    IEnumerable<ITabularFileWriter> writers,
    IUnitOfWork unitOfWork,
    ICurrentUser currentUser,
    IClock clock,
    Notifications.PushNotifier push)
{
    /// <summary>Số ô tối đa mỗi lần ghi.</summary>
    public const int MaxCellsPerSave = 5000;

    /// <summary>Số người tối đa mỗi lần tìm nhân viên.</summary>
    public const int StaffSearchLimit = 30;

    /// <summary>Lịch trực chỉ ghi ký hiệu trực (24/24, ca, hành chính) và nghỉ bù.</summary>
    private static readonly AttendanceCategory[] RosterCategories =
        [AttendanceCategory.Duty24, AttendanceCategory.DutyShift, AttendanceCategory.CompensatoryRest];

    private bool Self => currentUser.HasPermission(Permissions.AttendanceSelf);

    private bool Planner => currentUser.HasPermission(Permissions.DutyPlan);

    private bool Approver => currentUser.HasPermission(Permissions.DutyApprove);

    private bool CanUse => Self || Planner || Approver;

    private bool Plans(Guid departmentId) => Planner && currentUser.DepartmentIds.Contains(departmentId);

    /// <summary>
    /// Ai xem được lịch: Phòng KHTH mọi lịch; người lập lịch các lịch của khoa/phòng mình; nhân viên lịch đã duyệt của khoa/phòng mình,
    /// lịch đã duyệt có mình trên lịch và lịch toàn viện đã duyệt.
    /// </summary>
    private bool Sees(DutyRoster roster) =>
        Approver
        || (roster.DepartmentId is { } departmentId && Plans(departmentId))
        || (roster.Status == DutyRosterStatus.Approved && CanUse
            && (roster.Kind == DutyRosterKind.Hospital
                || (roster.DepartmentId is { } own && currentUser.DepartmentIds.Contains(own))
                || (currentUser.UserId is { } me && roster.HasMember(me))));

    /// <summary>Ai sửa được lịch (khi còn nháp): lịch khoa do người lập lịch của khoa, lịch toàn viện do Phòng KHTH.</summary>
    private bool Edits(DutyRoster roster) => roster.DepartmentId is { } departmentId ? Plans(departmentId) : Approver;

    // ----- Danh sách, xem, lập lịch -----

    /// <summary>
    /// Lịch trực của tháng: các khoa/phòng người dùng được xem (Phòng KHTH: mọi khoa/phòng đang sử dụng; người lập lịch, nhân viên: các
    /// khoa/phòng của mình; khoa chưa lập lịch vẫn có dòng) và các lịch toàn viện (người không phải Phòng KHTH chỉ thấy lịch đã duyệt).
    /// </summary>
    public async Task<Result<DutyRosterListDto>> ListAsync(int year, int month, CancellationToken cancellationToken)
    {
        if (!CanUse)
        {
            return Forbidden();
        }

        var range = MonthOf(year, month);
        if (range.IsFailure)
        {
            return range.Error!;
        }

        var summaries = await rosters.ListAsync(year, month, cancellationToken).ConfigureAwait(false);
        var byDepartment = summaries.Where(s => s.DepartmentId is not null).ToDictionary(s => s.DepartmentId!.Value);
        var departmentItems = (await departments.ListAsync(includeInactive: true, cancellationToken).ConfigureAwait(false))
            .Where(d => (Approver || currentUser.DepartmentIds.Contains(d.Id)) && (d.IsActive || byDepartment.ContainsKey(d.Id)))
            .OrderBy(d => d.Name, VietnameseComparer.Instance)
            .Select(d =>
            {
                var summary = byDepartment.GetValueOrDefault(d.Id);
                var visible = summary is not null && (Approver || Plans(d.Id) || summary.Status == DutyRosterStatus.Approved);
                return visible
                    ? ToListItem(summary!, d.Name, canCreate: false)
                    : new DutyRosterListItemDto(null, DutyRosterKind.Department, d.Id, d.Name, null, 0, 0, null, null, null,
                        CanCreate: summary is null && d.IsActive && Plans(d.Id));
            })
            .ToList();
        var hospitalItems = summaries
            .Where(s => s.Kind == DutyRosterKind.Hospital && (Approver || s.Status == DutyRosterStatus.Approved))
            .OrderBy(s => s.Title, VietnameseComparer.Instance)
            .Select(s => ToListItem(s, s.Title ?? string.Empty, canCreate: false))
            .ToList();
        return new DutyRosterListDto(year, month, range.Value.From, range.Value.To, departmentItems, hospitalItems, CanCreateHospital: Approver);
    }

    public async Task<Result<DutyRosterDto>> GetAsync(Guid id, CancellationToken cancellationToken)
    {
        var roster = await rosters.GetAsync(id, cancellationToken).ConfigureAwait(false);
        if (roster is null || !Sees(roster))
        {
            return NotFoundRoster();
        }

        return await ToDtoAsync(roster, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// Lập lịch trực của tháng: lịch khoa/phòng (người lập lịch của khoa; nhân viên mặc định là tài khoản có khoa/phòng chính là khoa
    /// này) hoặc lịch toàn viện có tên (Phòng KHTH; thêm từng người ở mọi khoa).
    /// </summary>
    public async Task<Result<DutyRosterDto>> CreateAsync(DutyCreateRosterRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var range = MonthOf(request.Year, request.Month);
        DutyRoster roster;
        if (request.DepartmentId is { } departmentId)
        {
            if (!Plans(departmentId))
            {
                return Forbidden();
            }

            if (await departments.GetByIdAsync(departmentId, cancellationToken).ConfigureAwait(false) is null)
            {
                return Error.ValidationField("departmentId", "Không tìm thấy khoa/phòng.");
            }

            if (range.IsFailure)
            {
                return range.Error!;
            }

            if (await rosters.FindAsync(DutyRoster.DepartmentScope(departmentId), request.Year, request.Month, cancellationToken).ConfigureAwait(false)
                is not null)
            {
                return RosterExists();
            }

            var staff = await attendance.ListDepartmentStaffAsync(departmentId, cancellationToken).ConfigureAwait(false);
            roster = DutyRoster.CreateForDepartment(departmentId, request.Year, request.Month, staff.Select(s => s.UserId), clock.UtcNow);
        }
        else
        {
            if (!Approver)
            {
                return Forbidden();
            }

            if (range.IsFailure)
            {
                return range.Error!;
            }

            string title;
            try
            {
                title = DutyRoster.NormalizeTitle(request.Title);
            }
            catch (DomainException exception)
            {
                return Error.ValidationField("title", exception.Message);
            }

            if (await rosters.FindAsync(DutyRoster.HospitalScope(title), request.Year, request.Month, cancellationToken).ConfigureAwait(false)
                is not null)
            {
                return TitleExists();
            }

            roster = DutyRoster.CreateHospitalWide(title, request.Year, request.Month, clock.UtcNow);
        }

        rosters.Add(roster);
        try
        {
            await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        }
        catch (ConflictException)
        {
            return roster.Kind == DutyRosterKind.Department ? RosterExists() : TitleExists();
        }

        return await ToDtoAsync(roster, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// Ghi nhiều ô một lần (tất cả hoặc không ô nào; cùng ô ghi nhiều lần thì lấy lần sau): ký hiệu trực hoặc nghỉ bù đang dùng trong danh
    /// mục chấm công, ký hiệu có biến thể theo ngày tự đổi sang biến thể đúng ngày (T ghi vào thứ Bảy thành T1); để trống là xóa ô.
    /// </summary>
    public async Task<Result<DutyRosterDto>> SetEntriesAsync(Guid id, DutyEntriesRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (request.Cells is not { Count: > 0 and <= MaxCellsPerSave } cells)
        {
            return Error.ValidationField("cells", "Chọn từ 1 đến 5.000 ô.");
        }

        var loaded = await EditableAsync(id, cancellationToken).ConfigureAwait(false);
        if (loaded.IsFailure)
        {
            return loaded.Error!;
        }

        var roster = loaded.Value;
        var calendar = await CalendarAsync(roster.FromDate, roster.ToDate, cancellationToken).ConfigureAwait(false);
        var catalog = new AttendanceSymbolCatalog(await attendance.ListSymbolsAsync(cancellationToken).ConfigureAwait(false));
        var changes = new Dictionary<(Guid UserId, DateOnly Date), string?>();
        foreach (var cell in cells)
        {
            if (!roster.HasMember(cell.UserId))
            {
                return Error.ValidationField("cells", "Người này không có trên lịch trực.");
            }

            if (!roster.Contains(cell.Date))
            {
                return Error.ValidationField("cells", $"Ngày {Text(cell.Date)} không thuộc tháng {roster.Month:D2}/{roster.Year} của lịch trực.");
            }

            string? code = null;
            if (!string.IsNullOrWhiteSpace(cell.Code))
            {
                code = RosterCode(catalog, cell.Code, calendar.DayKind(cell.Date));
                if (code is null)
                {
                    return Error.ValidationField(
                        "cells", $"Ký hiệu {cell.Code.Trim()} không phải ký hiệu trực, nghỉ bù đang dùng trong danh mục ký hiệu chấm công.");
                }
            }

            changes[(cell.UserId, cell.Date)] = code;
        }

        var actor = await ActorAsync(cancellationToken).ConfigureAwait(false);
        var now = clock.UtcNow;
        foreach (var ((userId, date), code) in changes)
        {
            roster.SetEntry(userId, date, code, actor, now);
        }

        return await SaveAsync(roster, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Thêm một người vào cuối lịch (mọi khoa/phòng: người khoa khác trực tăng cường, lịch toàn viện).</summary>
    public Task<Result<DutyRosterDto>> AddMemberAsync(Guid id, Guid userId, CancellationToken cancellationToken) =>
        ChangeAsync(id, async roster =>
        {
            if ((await attendance.ListStaffAsync([userId], cancellationToken).ConfigureAwait(false)).Count == 0)
            {
                return Error.ValidationField("userId", "Không tìm thấy nhân viên.");
            }

            roster.AddMember(userId, clock.UtcNow);
            return null;
        }, cancellationToken);

    /// <summary>Bỏ một người khỏi lịch (xóa luôn các ngày đã xếp của người đó).</summary>
    public Task<Result<DutyRosterDto>> RemoveMemberAsync(Guid id, Guid userId, CancellationToken cancellationToken) =>
        ChangeAsync(id, roster =>
        {
            roster.RemoveMember(userId, clock.UtcNow);
            return Task.FromResult<Error?>(null);
        }, cancellationToken);

    public Task<Result<DutyRosterDto>> ReorderAsync(Guid id, DutyReorderRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        return ChangeAsync(id, roster =>
        {
            roster.Reorder(request.UserIds ?? [], clock.UtcNow);
            return Task.FromResult<Error?>(null);
        }, cancellationToken);
    }

    /// <summary>Thêm vào cuối lịch khoa các nhân viên mới của khoa/phòng (người đã bỏ ra không thêm lại).</summary>
    public Task<Result<DutyRosterDto>> RefreshMembersAsync(Guid id, CancellationToken cancellationToken) =>
        ChangeAsync(id, async roster =>
        {
            if (roster.DepartmentId is not { } departmentId)
            {
                return Error.BusinessRule("duty.roster.hospital", "Lịch trực toàn viện không có nhân viên mặc định: thêm từng người.");
            }

            var staff = await attendance.ListDepartmentStaffAsync(departmentId, cancellationToken).ConfigureAwait(false);
            roster.AddNewMembers(staff.Select(s => s.UserId), clock.UtcNow);
            return null;
        }, cancellationToken);

    /// <summary>Đổi tên lịch trực toàn viện (còn nháp); tên không trùng lịch toàn viện khác trong tháng.</summary>
    public async Task<Result<DutyRosterDto>> RenameAsync(Guid id, DutyTitleRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var loaded = await EditableAsync(id, cancellationToken).ConfigureAwait(false);
        if (loaded.IsFailure)
        {
            return loaded.Error!;
        }

        var roster = loaded.Value;
        if (roster.Kind != DutyRosterKind.Hospital)
        {
            return Error.BusinessRule("duty.roster.department", "Chỉ đổi tên được lịch trực toàn viện.");
        }

        string title;
        try
        {
            title = DutyRoster.NormalizeTitle(request.Title);
        }
        catch (DomainException exception)
        {
            return Error.ValidationField("title", exception.Message);
        }

        var existing = await rosters.FindAsync(DutyRoster.HospitalScope(title), roster.Year, roster.Month, cancellationToken).ConfigureAwait(false);
        if (existing is not null && existing.Id != roster.Id)
        {
            return TitleExists();
        }

        roster.Rename(title, clock.UtcNow);
        try
        {
            await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        }
        catch (ConflictException)
        {
            return TitleExists();
        }

        return await ToDtoAsync(roster, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Xóa lịch còn nháp chưa từng có đề nghị đổi trực (lập nhầm tháng, nhầm tên).</summary>
    public async Task<Result> DeleteAsync(Guid id, CancellationToken cancellationToken)
    {
        var loaded = await EditableAsync(id, cancellationToken).ConfigureAwait(false);
        if (loaded.IsFailure)
        {
            return Result.Failure(loaded.Error!);
        }

        if (await rosters.HasSwapsAsync(id, cancellationToken).ConfigureAwait(false))
        {
            return Result.Failure(
                Error.BusinessRule("duty.roster.history", "Lịch trực đã có đề nghị đổi trực: không xóa được (giữ lịch sử). Sửa lịch rồi gửi lại."));
        }

        rosters.Remove(loaded.Value);
        try
        {
            await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        }
        catch (ConflictException)
        {
            return Result.Failure(Changed());
        }

        return Result.Success();
    }

    /// <summary>Người lập lịch gửi lịch khoa cho Phòng KHTH duyệt.</summary>
    public async Task<Result<DutyRosterDto>> SubmitAsync(Guid id, CancellationToken cancellationToken)
    {
        var roster = await rosters.GetAsync(id, cancellationToken).ConfigureAwait(false);
        if (roster is null || !Sees(roster))
        {
            return NotFoundRoster();
        }

        if (roster.DepartmentId is not { } departmentId || !Plans(departmentId))
        {
            return Forbidden();
        }

        var actor = await ActorAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            roster.Submit(actor, clock.UtcNow);
        }
        catch (DomainException exception)
        {
            return Error.BusinessRule("duty.roster.state", exception.Message);
        }

        return await SaveAsync(roster, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// Phòng KHTH duyệt lịch khoa đã gửi, hoặc lịch toàn viện: không duyệt được khi một người trên lịch có ô trùng ngày với lịch trực
    /// khác đã duyệt (mỗi ngày công chỉ một ký hiệu).
    /// </summary>
    public async Task<Result<DutyRosterDto>> ApproveAsync(Guid id, CancellationToken cancellationToken)
    {
        if (!Approver)
        {
            return Forbidden();
        }

        var roster = await rosters.GetAsync(id, cancellationToken).ConfigureAwait(false);
        if (roster is null)
        {
            return NotFoundRoster();
        }

        var conflicts = await ConflictsAsync(roster, cancellationToken).ConfigureAwait(false);
        if (conflicts.Count > 0)
        {
            return ConflictError(conflicts);
        }

        var actor = await ActorAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            roster.Approve(actor, clock.UtcNow);
        }
        catch (DomainException exception)
        {
            return Error.BusinessRule("duty.roster.state", exception.Message);
        }

        return await SaveAsync(roster, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// Phòng KHTH trả lại lịch (đã gửi hoặc đã duyệt) để sửa, ghi lý do: lịch về nháp, thôi điền vào bảng chấm công; các đề nghị đổi trực
    /// còn chờ của lịch tự hủy.
    /// </summary>
    public async Task<Result<DutyRosterDto>> ReturnAsync(Guid id, DutyReturnRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (!Approver)
        {
            return Forbidden();
        }

        var roster = await rosters.GetAsync(id, cancellationToken).ConfigureAwait(false);
        if (roster is null)
        {
            return NotFoundRoster();
        }

        var actor = await ActorAsync(cancellationToken).ConfigureAwait(false);
        var now = clock.UtcNow;
        try
        {
            roster.Return(actor, request.Reason, now);
        }
        catch (DomainException exception)
        {
            return roster.Status == DutyRosterStatus.Draft
                ? Error.BusinessRule("duty.roster.state", exception.Message)
                : Error.ValidationField("reason", exception.Message);
        }

        foreach (var swap in await rosters.ListPendingSwapsAsync(roster.Id, cancellationToken).ConfigureAwait(false))
        {
            swap.Void(VoidedByReturnNote, now);
        }

        return await SaveAsync(roster, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Tìm nhân viên ở mọi khoa/phòng để thêm vào lịch trực (người lập lịch, Phòng KHTH).</summary>
    public async Task<Result<IReadOnlyList<DutyStaffDto>>> SearchStaffAsync(string? text, CancellationToken cancellationToken)
    {
        if (!Planner && !Approver)
        {
            return Forbidden();
        }

        var staff = await attendance.SearchStaffAsync(text, StaffSearchLimit, cancellationToken).ConfigureAwait(false);
        var names = await DepartmentNamesAsync(cancellationToken).ConfigureAwait(false);
        return Result.Success<IReadOnlyList<DutyStaffDto>>(
            [.. staff.Select(s => new DutyStaffDto(s.UserId, s.FullName, s.Title, s.DepartmentId is { } d ? names.GetValueOrDefault(d) : null))]);
    }

    /// <summary>Lý do ghi vào đề nghị đổi trực còn chờ khi lịch bị trả lại.</summary>
    public const string VoidedByReturnNote = "Lịch trực bị Phòng KHTH trả lại để sửa: đề nghị đổi trực tự hủy, đề nghị lại khi lịch được duyệt.";

    // ----- Dựng lịch -----

    private async Task<Result<DutyRosterDto>> ChangeAsync(Guid id, Func<DutyRoster, Task<Error?>> change, CancellationToken cancellationToken)
    {
        var loaded = await EditableAsync(id, cancellationToken).ConfigureAwait(false);
        if (loaded.IsFailure)
        {
            return loaded.Error!;
        }

        try
        {
            if (await change(loaded.Value).ConfigureAwait(false) is { } error)
            {
                return error;
            }
        }
        catch (DomainException exception)
        {
            return Error.ValidationField("userId", exception.Message);
        }

        return await SaveAsync(loaded.Value, cancellationToken).ConfigureAwait(false);
    }

    private async Task<Result<DutyRoster>> EditableAsync(Guid id, CancellationToken cancellationToken)
    {
        var roster = await rosters.GetAsync(id, cancellationToken).ConfigureAwait(false);
        if (roster is null || !Sees(roster))
        {
            return NotFoundRoster();
        }

        if (!Edits(roster))
        {
            return Forbidden();
        }

        if (!roster.IsEditable)
        {
            return Error.BusinessRule("duty.roster.locked", DutyRoster.NotEditableMessage);
        }

        return roster;
    }

    private async Task<Result<DutyRosterDto>> SaveAsync(DutyRoster roster, CancellationToken cancellationToken)
    {
        try
        {
            await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        }
        catch (ConflictException)
        {
            return Changed();
        }

        return await ToDtoAsync(roster, cancellationToken).ConfigureAwait(false);
    }

    private async Task<DutyRosterDto> ToDtoAsync(DutyRoster roster, CancellationToken cancellationToken)
    {
        var names = await DepartmentNamesAsync(cancellationToken).ConfigureAwait(false);
        var calendar = await CalendarAsync(roster.FromDate, roster.ToDate, cancellationToken).ConfigureAwait(false);
        var members = roster.MemberIds;
        var staff = (await attendance.ListStaffAsync(members, cancellationToken).ConfigureAwait(false)).ToDictionary(s => s.UserId);
        var days = AttendanceCalendar.Days(roster.FromDate, roster.ToDate).ToList();
        var codes = roster.Entries.ToDictionary(e => (e.UserId, e.Date), e => e.Code);
        var rows = members
            .Select(userId =>
            {
                var person = staff.GetValueOrDefault(userId);
                return new DutyRosterRowDto(
                    userId,
                    person?.FullName ?? DeletedAccount,
                    person?.Title,
                    person?.DepartmentId is { } d ? names.GetValueOrDefault(d) : null,
                    [.. days.Select(day => codes.GetValueOrDefault((userId, day)))]);
            })
            .ToList();
        var edits = Edits(roster);
        IReadOnlyList<DutyConflictDto> conflicts = edits || Approver ? await ConflictsAsync(roster, cancellationToken).ConfigureAwait(false) : [];
        var me = currentUser.UserId;
        return new DutyRosterDto(
            roster.Id,
            roster.Kind,
            roster.DepartmentId,
            RosterName(roster.Kind, roster.DepartmentId, roster.Title, names),
            roster.Year,
            roster.Month,
            roster.FromDate,
            roster.ToDate,
            roster.Status,
            roster.SubmittedByName,
            roster.SubmittedAtUtc,
            roster.ApprovedByName,
            roster.ApprovedAtUtc,
            roster.ReturnedByName,
            roster.ReturnedAtUtc,
            roster.ReturnReason,
            [.. days.Select(d => new AttendanceDayDto(d, calendar.DayKind(d)))],
            rows,
            conflicts,
            CanEdit: edits && roster.IsEditable,
            CanSubmit: edits && roster.Kind == DutyRosterKind.Department && roster.Status == DutyRosterStatus.Draft,
            CanApprove: Approver
                && (roster.Status == DutyRosterStatus.Submitted || (roster.Kind == DutyRosterKind.Hospital && roster.Status == DutyRosterStatus.Draft)),
            CanReturn: Approver && roster.Status != DutyRosterStatus.Draft,
            CanDelete: edits && roster.IsEditable,
            CanRename: edits && roster.IsEditable && roster.Kind == DutyRosterKind.Hospital,
            CanRequestSwap: roster.Status == DutyRosterStatus.Approved && CanUse && me is { } self && roster.HasMember(self) && members.Count > 1);
    }

    /// <summary>
    /// Ô của lịch trùng ngày, trùng người với lịch trực khác đã duyệt (mỗi người mỗi ngày chỉ một ký hiệu trên bảng chấm công), theo ngày
    /// rồi theo tên.
    /// </summary>
    private async Task<IReadOnlyList<DutyConflictDto>> ConflictsAsync(DutyRoster roster, CancellationToken cancellationToken)
    {
        var mine = roster.Entries.Where(e => roster.HasMember(e.UserId)).ToDictionary(e => (e.UserId, e.Date), e => e.Code);
        if (mine.Count == 0)
        {
            return [];
        }

        var others = (await rosters.ListApprovedDaysAsync([.. mine.Keys.Select(k => k.UserId).Distinct()], roster.FromDate, roster.ToDate, cancellationToken)
                .ConfigureAwait(false))
            .Where(o => o.RosterId != roster.Id && mine.ContainsKey((o.UserId, o.Date)))
            .ToList();
        if (others.Count == 0)
        {
            return [];
        }

        var names = await DepartmentNamesAsync(cancellationToken).ConfigureAwait(false);
        var staff = (await attendance.ListStaffAsync([.. others.Select(o => o.UserId).Distinct()], cancellationToken).ConfigureAwait(false))
            .ToDictionary(s => s.UserId, s => s.FullName);
        return
        [
            .. others
                .Select(o => new DutyConflictDto(
                    o.UserId,
                    staff.GetValueOrDefault(o.UserId) ?? DeletedAccount,
                    o.Date,
                    mine[(o.UserId, o.Date)],
                    RosterName(o.Kind, o.DepartmentId, o.Title, names),
                    o.Code))
                .OrderBy(c => c.Date)
                .ThenBy(c => c.FullName, VietnameseComparer.Instance),
        ];
    }

    private static Error ConflictError(IReadOnlyList<DutyConflictDto> conflicts)
    {
        const int Shown = 5;
        var text = string.Join("; ", conflicts.Take(Shown).Select(c =>
            $"{c.FullName} ngày {c.Date.ToString("dd/MM", CultureInfo.InvariantCulture)} đã có {c.OtherCode} ở lịch {c.OtherRosterName}"));
        var more = conflicts.Count > Shown ? $" và {conflicts.Count - Shown} ô khác" : string.Empty;
        return Error.BusinessRule("duty.roster.conflict", $"Trùng ngày với lịch trực khác đã duyệt: {text}{more}. Sửa lịch cho hết trùng rồi duyệt.");
    }

    /// <summary>Ký hiệu ghi vào lịch: biến thể đúng ngày của ký hiệu trực hoặc nghỉ bù đang dùng; null khi không phải ký hiệu của lịch trực.</summary>
    internal static string? RosterCode(AttendanceSymbolCatalog catalog, string? code, AttendanceDayKind dayKind)
    {
        var resolved = catalog.ResolveForDay(code, dayKind);
        return resolved is not null && catalog.Find(resolved) is { } symbol && RosterCategories.Contains(symbol.Category) ? resolved : null;
    }

    private static DutyRosterListItemDto ToListItem(DutyRosterSummary s, string name, bool canCreate) =>
        new(s.Id, s.Kind, s.DepartmentId, name, s.Status, s.MemberCount, s.EntryCount, s.SubmittedAtUtc, s.ApprovedAtUtc, s.ReturnReason, canCreate);

    /// <summary>Tên lịch: tên khoa/phòng của lịch khoa, tên lịch toàn viện.</summary>
    private static string RosterName(DutyRosterKind kind, Guid? departmentId, string? title, IReadOnlyDictionary<Guid, string> departmentNames) =>
        kind == DutyRosterKind.Hospital
            ? title ?? string.Empty
            : departmentId is { } d ? departmentNames.GetValueOrDefault(d) ?? "(khoa/phòng đã xóa)" : string.Empty;

    private async Task<IReadOnlyDictionary<Guid, string>> DepartmentNamesAsync(CancellationToken cancellationToken) =>
        (await departments.ListAsync(includeInactive: true, cancellationToken).ConfigureAwait(false)).ToDictionary(d => d.Id, d => d.Name);

    private async Task<AttendanceCalendar> CalendarAsync(DateOnly from, DateOnly to, CancellationToken cancellationToken) =>
        new((await attendance.ListHolidaysAsync(from, to, cancellationToken).ConfigureAwait(false)).Select(h => h.Date));

    private static Result<(DateOnly From, DateOnly To)> MonthOf(int year, int month)
    {
        try
        {
            return DutyRoster.MonthRange(year, month);
        }
        catch (DomainException exception)
        {
            return Error.ValidationField("month", exception.Message);
        }
    }

    private async Task<AttendanceActor> ActorAsync(CancellationToken cancellationToken)
    {
        var id = currentUser.UserId ?? throw new InvalidOperationException("Chưa đăng nhập.");
        var user = await users.GetByIdAsync(id, cancellationToken).ConfigureAwait(false);
        return new AttendanceActor(id, user?.FullName ?? currentUser.UserName ?? "Không rõ");
    }

    private const string DeletedAccount = "(tài khoản đã xóa)";

    private static string Text(DateOnly date) => date.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture);

    private static Error NotFoundRoster() => Error.NotFound("duty.roster.not_found", "Không tìm thấy lịch trực.");

    private static Error RosterExists() => Error.Conflict("duty.roster.exists", "Khoa/phòng đã có lịch trực tháng này.");

    private static Error TitleExists() => Error.Conflict("duty.roster.title_exists", "Tháng này đã có lịch trực toàn viện cùng tên.");

    private static Error Changed() => Error.Conflict("duty.roster.changed", "Lịch trực vừa được người khác sửa: tải lại rồi làm lại.");

    private static Error Forbidden() => Error.Forbidden("duty.forbidden", "Bạn không có quyền với lịch trực này.");
}
