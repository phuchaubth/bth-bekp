using System.Globalization;
using Consent.Application.Abstractions;
using Consent.Application.Auth;
using Consent.Application.Common;
using Consent.Application.ConsentForms;
using Consent.Application.Personnel;
using Consent.Application.Settings;
using Consent.Domain.Attendance;
using Consent.Domain.Authorization;
using Consent.Domain.Common;
using Consent.Domain.Settings;
using Consent.Shared;

namespace Consent.Application.Attendance;

/// <summary>
/// Làm thêm giờ (quyết định 81d). Người chấm công khoa/phòng, Trưởng khoa (<see cref="Permissions.AttendanceDepartment"/>) lập đề nghị
/// cho một hay nhiều nhân viên của khoa/phòng mình cùng một khoảng giờ, thường trước khi làm; việc đột xuất lập sau (lập bù) đến khi
/// khoa gửi bảng chấm công của kỳ cho Phòng TCCB. Trưởng khoa (<see cref="Permissions.OvertimeApprove"/>) duyệt đề nghị của nhân viên
/// khoa/phòng mình; làm thêm giờ của Trưởng khoa, của khoa/phòng chưa có Trưởng khoa trên phần mềm do Ban Giám đốc
/// (<see cref="Permissions.OvertimeDirector"/>) duyệt; không ai duyệt làm thêm giờ của chính mình. Duyệt được đến khi Phòng TCCB duyệt
/// bảng chấm công của kỳ; Phòng TCCB trả lại bảng thì mở lại. Giờ được tính lấy từ điểm danh (<see cref="OvertimeHours"/>). Vượt mức
/// cảnh báo (Phòng TCCB đặt) hoặc trùng lịch trực vẫn duyệt được; vượt mức thì phải ghi lý do. Phòng TCCB
/// (<see cref="Permissions.AttendanceManage"/>), Ban Giám đốc xem và in bảng tổng hợp mọi khoa/phòng; nhân viên
/// (<see cref="Permissions.AttendanceSelf"/>) xem làm thêm giờ của mình.
/// </summary>
public sealed partial class OvertimeService(
    IOvertimeRepository overtime,
    IAttendanceRepository attendance,
    IAttendancePunchRepository punches,
    IDepartmentRepository departments,
    IUserRepository users,
    IRoleRepository roles,
    ISystemSettingRepository settings,
    SettingsService hospital,
    IOvertimeSummaryPdfRenderer pdf,
    IOvertimeSummaryWorkbookWriter workbook,
    IEnumerable<ITabularFileWriter> writers,
    IUnitOfWork unitOfWork,
    ICurrentUser currentUser,
    IClock clock,
    Notifications.PushNotifier push)
{
    /// <summary>Số người tối đa mỗi lần lập.</summary>
    public const int MaxPeoplePerBatch = 300;

    /// <summary>Số đề nghị tối đa mỗi lần duyệt.</summary>
    public const int MaxDecisionsPerCall = 300;

    /// <summary>Lập trước tối đa bao nhiêu ngày.</summary>
    public const int MaxDaysAhead = 366;

    private static readonly OvertimeStatus[] ActiveStatuses = [OvertimeStatus.Pending, OvertimeStatus.Approved];

    private bool Self => currentUser.HasPermission(Permissions.AttendanceSelf);

    private bool Keeper => currentUser.HasPermission(Permissions.AttendanceDepartment);

    private bool HeadApprover => currentUser.HasPermission(Permissions.OvertimeApprove);

    private bool Director => currentUser.HasPermission(Permissions.OvertimeDirector);

    private bool Manager => currentUser.HasPermission(Permissions.AttendanceManage);

    private bool Overview => currentUser.HasPermission(Permissions.AttendanceOverview);

    /// <summary>Xem làm thêm giờ mọi khoa/phòng: Phòng TCCB, Ban Giám đốc.</summary>
    private bool SeesAll => Manager || Overview || Director;

    private bool CanUse => Self || Keeper || HeadApprover || SeesAll;

    private Guid Me => currentUser.UserId ?? Guid.Empty;

    /// <summary>Lập, hủy được đề nghị của khoa/phòng này.</summary>
    private bool Keeps(Guid departmentId) => Keeper && currentUser.DepartmentIds.Contains(departmentId);

    private bool Sees(Guid departmentId) =>
        SeesAll || ((Keeper || HeadApprover) && currentUser.DepartmentIds.Contains(departmentId));

    private DateTime VietnamNow => clock.UtcNow.ToOffset(ConsentFormService.VietnamOffset).DateTime;

    private DateOnly Today => LeaveDtos.VietnamDate(clock.UtcNow);

    /// <summary>Dữ liệu mở trang: khoa/phòng xem được (lập được ở khoa/phòng nào), mức cảnh báo, kỳ chấm công hiện tại, quyền.</summary>
    public async Task<Result<OvertimeOptionsDto>> OptionsAsync(CancellationToken cancellationToken)
    {
        if (!CanUse)
        {
            return Forbidden();
        }

        var context = await ContextAsync(cancellationToken).ConfigureAwait(false);
        var (year, month) = AttendanceCalendar.MonthOf(Today, context.StartDay);
        var list = (await departments.ListAsync(includeInactive: false, cancellationToken).ConfigureAwait(false))
            .Where(d => Sees(d.Id))
            .OrderBy(d => d.Name, VietnameseComparer.Instance)
            .Select(d => new OvertimeDepartmentDto(d.Id, d.Name, Keeps(d.Id)))
            .ToList();
        return new OvertimeOptionsDto(
            list, LimitsDto(context.Limits), year, month, context.StartDay, HeadApprover, Director, Manager, SeesAll);
    }

    /// <summary>
    /// Người chọn được khi lập đề nghị ngày <paramref name="date"/>: nhân viên có khoa/phòng chính là khoa này và người có trên bảng chấm
    /// công của khoa trong kỳ của ngày đó; kèm cấp duyệt của từng người.
    /// </summary>
    public async Task<Result<IReadOnlyList<OvertimeStaffDto>>> StaffAsync(Guid departmentId, DateOnly date, CancellationToken cancellationToken)
    {
        if (!Keeps(departmentId))
        {
            return Forbidden();
        }

        if (await departments.GetByIdAsync(departmentId, cancellationToken).ConfigureAwait(false) is null)
        {
            return NotFoundDepartment();
        }

        var context = await ContextAsync(cancellationToken).ConfigureAwait(false);
        var staff = await PickableAsync(departmentId, date, context.StartDay, cancellationToken).ConfigureAwait(false);
        var heads = await HeadsAsync(cancellationToken).ConfigureAwait(false);
        return Result.Success<IReadOnlyList<OvertimeStaffDto>>(
            [.. staff.Select(s => new OvertimeStaffDto(s.UserId, s.FullName, s.Title, heads.LevelOf(s.UserId, departmentId)))]);
    }

    /// <summary>
    /// Kiểm tra trước khi lập (giao diện gọi khi chọn ngày, giờ, người): lập sau hay không, số phút, trùng giờ hành chính; từng người: cấp
    /// duyệt, mức cảnh báo bị vượt, lịch trực đã duyệt, đề nghị trùng giờ.
    /// </summary>
    public async Task<Result<OvertimeCheckDto>> CheckAsync(OvertimeCreateRequest request, CancellationToken cancellationToken)
    {
        var prepared = await PrepareAsync(request, cancellationToken).ConfigureAwait(false);
        if (prepared.IsFailure)
        {
            return prepared.Error!;
        }

        var draft = prepared.Value;
        var book = draft.Book;
        return new OvertimeCheckDto(
            draft.IsLate,
            draft.PlannedMinutes,
            RegularOverlapDto(book.RegularOverlap(request.DepartmentId, request.Date, request.StartTime, request.EndTime)),
            [
                .. draft.People.Select(p => new OvertimeCheckPersonDto(
                    p.UserId,
                    p.FullName,
                    book.Heads.LevelOf(p.UserId, request.DepartmentId),
                    book.Excesses(p.UserId, request.DepartmentId, request.Date, draft.PlannedMinutes, requestId: null),
                    book.Duties(p.UserId, request.Date, request.StartTime, request.EndTime),
                    draft.Conflicts.TryGetValue(p.UserId, out var other) ? ConflictText(other, book) : null)),
            ]);
    }

    /// <summary>Lập đề nghị cho các người được chọn (tất cả hoặc không ai); người đã có đề nghị trùng giờ thì không lập được.</summary>
    public async Task<Result<IReadOnlyList<OvertimeRequestDto>>> CreateAsync(OvertimeCreateRequest request, CancellationToken cancellationToken)
    {
        var prepared = await PrepareAsync(request, cancellationToken).ConfigureAwait(false);
        if (prepared.IsFailure)
        {
            return prepared.Error!;
        }

        var draft = prepared.Value;
        if (draft.Conflicts.Count > 0)
        {
            var names = draft.People
                .Where(p => draft.Conflicts.ContainsKey(p.UserId))
                .Select(p => $"{p.FullName} ({ConflictText(draft.Conflicts[p.UserId], draft.Book)})");
            return Error.BusinessRule(
                "overtime.overlap",
                $"Đã có đề nghị làm thêm giờ trùng khoảng giờ này: {string.Join("; ", names)}. Bỏ chọn những người này hoặc đổi giờ.");
        }

        var actor = await ActorAsync(cancellationToken).ConfigureAwait(false);
        var now = clock.UtcNow;
        var batchId = Guid.CreateVersion7();
        List<OvertimeRequest> created = [];
        try
        {
            foreach (var person in draft.People)
            {
                created.Add(OvertimeRequest.Create(
                    batchId,
                    request.DepartmentId,
                    person.UserId,
                    request.Date,
                    request.StartTime,
                    request.EndTime,
                    request.Content,
                    request.Compensation,
                    draft.IsLate,
                    actor,
                    now));
            }
        }
        catch (DomainException exception)
        {
            return Error.ValidationField(
                exception.Message.Contains("hình thức", StringComparison.Ordinal) ? "compensation" : "content", exception.Message);
        }

        created.ForEach(overtime.Add);
        return await SaveAsync<IReadOnlyList<OvertimeRequestDto>>(
                () => [.. created.Select(r => ToDto(r, draft.Book))],
                "Dữ liệu vừa được người khác thay đổi, tải lại trang rồi lập lại.",
                cancellationToken,
                () => PushCreatedAsync(created, draft.Book, cancellationToken))
            .ConfigureAwait(false);
    }

    /// <summary>Đề nghị của khoa/phòng trong kỳ chấm công (mọi trạng thái), kèm giờ được tính và cảnh báo.</summary>
    public async Task<Result<OvertimeListDto>> ListAsync(Guid departmentId, int year, int month, CancellationToken cancellationToken)
    {
        if (!Sees(departmentId))
        {
            return Forbidden();
        }

        var department = await departments.GetByIdAsync(departmentId, cancellationToken).ConfigureAwait(false);
        if (department is null)
        {
            return NotFoundDepartment();
        }

        var context = await ContextAsync(cancellationToken).ConfigureAwait(false);
        var period = Period(year, month, context.StartDay);
        if (period.IsFailure)
        {
            return period.Error!;
        }

        var (from, to) = period.Value;
        var list = await overtime.ListAsync(new OvertimeSearch(DepartmentIds: [departmentId], From: from, To: to), cancellationToken)
            .ConfigureAwait(false);
        var book = await BookAsync(context, list, [(year, month)], warnings: true, cancellationToken).ConfigureAwait(false);
        var sheet = book.SheetStatus(departmentId, year, month);
        return new OvertimeListDto(
            departmentId,
            department.Name,
            year,
            month,
            from,
            to,
            sheet,
            Keeps(departmentId) && sheet is null or AttendanceSheetStatus.Draft,
            [.. Ordered(list, book).Select(r => ToDto(r, book))]);
    }

    /// <summary>Đề nghị chờ người đang đăng nhập duyệt (Trưởng khoa: nhân viên khoa/phòng mình; Ban Giám đốc: cấp Ban Giám đốc).</summary>
    public async Task<Result<IReadOnlyList<OvertimeRequestDto>>> PendingAsync(CancellationToken cancellationToken)
    {
        if (!HeadApprover && !Director)
        {
            return Forbidden();
        }

        if (!Director && currentUser.DepartmentIds.Count == 0)
        {
            return Result.Success<IReadOnlyList<OvertimeRequestDto>>([]);
        }

        var search = Director
            ? new OvertimeSearch(Statuses: [OvertimeStatus.Pending])
            : new OvertimeSearch(DepartmentIds: [.. currentUser.DepartmentIds], Statuses: [OvertimeStatus.Pending]);
        var list = await overtime.ListAsync(search, cancellationToken).ConfigureAwait(false);
        var context = await ContextAsync(cancellationToken).ConfigureAwait(false);
        var book = await BookAsync(context, list, [], warnings: true, cancellationToken).ConfigureAwait(false);
        return Result.Success<IReadOnlyList<OvertimeRequestDto>>(
            [.. Ordered(list.Where(r => DecideError(r, book) is null), book).Select(r => ToDto(r, book))]);
    }

    /// <summary>
    /// Duyệt hoặc không duyệt một hay nhiều đề nghị (tất cả hoặc không đề nghị nào). Không duyệt phải ghi lý do; duyệt đề nghị của người
    /// đang vượt mức cảnh báo phải ghi lý do duyệt.
    /// </summary>
    public async Task<Result<IReadOnlyList<OvertimeRequestDto>>> DecideAsync(OvertimeDecisionRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (!HeadApprover && !Director)
        {
            return Forbidden();
        }

        var ids = request.Ids?.Distinct().ToList() ?? [];
        if (ids.Count == 0)
        {
            return Error.ValidationField("ids", "Chọn đề nghị làm thêm giờ cần xử lý.");
        }

        if (ids.Count > MaxDecisionsPerCall)
        {
            return Error.ValidationField("ids", $"Mỗi lần xử lý tối đa {MaxDecisionsPerCall} đề nghị.");
        }

        var list = await overtime.ListAsync(new OvertimeSearch(Ids: ids), cancellationToken).ConfigureAwait(false);
        if (list.Count != ids.Count)
        {
            return NotFoundRequest();
        }

        var context = await ContextAsync(cancellationToken).ConfigureAwait(false);
        var book = await BookAsync(context, list, [], warnings: true, cancellationToken).ConfigureAwait(false);
        foreach (var item in list)
        {
            if (DecideError(item, book) is { } error)
            {
                return error;
            }
        }

        var overLimit = request.Approve
            ? list.Where(r => book.Excesses(r.UserId, r.DepartmentId, r.Date, r.PlannedMinutes, r.Id).Count > 0).Select(r => r.Id).ToHashSet()
            : [];
        if (overLimit.Count > 0 && string.IsNullOrWhiteSpace(request.Note))
        {
            return Error.ValidationField(
                "note",
                overLimit.Count == 1
                    ? $"Làm thêm giờ của {book.FullName(list.First(r => overLimit.Contains(r.Id)).UserId)} vượt mức cảnh báo: nhập lý do duyệt."
                    : $"Có {overLimit.Count} đề nghị vượt mức cảnh báo làm thêm giờ: nhập lý do duyệt.");
        }

        var actor = await ActorAsync(cancellationToken).ConfigureAwait(false);
        var now = clock.UtcNow;
        try
        {
            foreach (var item in list)
            {
                if (request.Approve)
                {
                    item.Approve(actor, request.Note, overLimit.Contains(item.Id), now);
                }
                else
                {
                    item.Reject(actor, request.Note, now);
                }
            }
        }
        catch (DomainException exception)
        {
            return Error.ValidationField("note", exception.Message);
        }

        return await SaveAsync<IReadOnlyList<OvertimeRequestDto>>(
                () => [.. Ordered(list, book).Select(r => ToDto(r, book))],
                "Đề nghị vừa được người khác xử lý, tải lại trang.",
                cancellationToken,
                () =>
                {
                    PushDecided(list, request.Approve);
                    return Task.CompletedTask;
                })
            .ConfigureAwait(false);
    }

    /// <summary>Hủy đề nghị chờ duyệt hoặc đã duyệt (người chấm công của khoa/phòng hoặc người lập), khi bảng chấm công của kỳ còn ở khoa.</summary>
    public async Task<Result<OvertimeRequestDto>> CancelAsync(Guid id, CancellationToken cancellationToken)
    {
        var request = await overtime.GetAsync(id, cancellationToken).ConfigureAwait(false);
        if (request is null || !(Sees(request.DepartmentId) || request.UserId == Me || request.CreatedByUserId == Me))
        {
            return NotFoundRequest();
        }

        var context = await ContextAsync(cancellationToken).ConfigureAwait(false);
        var book = await BookAsync(context, [request], [], warnings: false, cancellationToken).ConfigureAwait(false);
        if (CancelError(request, book) is { } error)
        {
            return error;
        }

        request.Cancel(await ActorAsync(cancellationToken).ConfigureAwait(false), clock.UtcNow);
        return await SaveAsync(() => ToDto(request, book), "Đề nghị vừa được người khác thay đổi, tải lại trang.", cancellationToken)
            .ConfigureAwait(false);
    }

    /// <summary>Làm thêm giờ của người đang đăng nhập trong kỳ chấm công (mọi khoa/phòng lập cho mình), kèm giờ được tính.</summary>
    public async Task<Result<OvertimeListDto>> MineAsync(int year, int month, CancellationToken cancellationToken)
    {
        if (!CanUse || currentUser.UserId is not { } me)
        {
            return Forbidden();
        }

        var context = await ContextAsync(cancellationToken).ConfigureAwait(false);
        var period = Period(year, month, context.StartDay);
        if (period.IsFailure)
        {
            return period.Error!;
        }

        var (from, to) = period.Value;
        var list = await overtime.ListAsync(new OvertimeSearch(UserIds: [me], From: from, To: to), cancellationToken).ConfigureAwait(false);
        var book = await BookAsync(context, list, [], warnings: false, cancellationToken).ConfigureAwait(false);
        return new OvertimeListDto(null, null, year, month, from, to, null, false, [.. Ordered(list, book).Select(r => ToDto(r, book))]);
    }

    /// <summary>Mức cảnh báo làm thêm giờ.</summary>
    public async Task<Result<OvertimeLimitsDto>> GetLimitsAsync(CancellationToken cancellationToken)
    {
        if (!CanUse)
        {
            return Forbidden();
        }

        var context = await ContextAsync(cancellationToken).ConfigureAwait(false);
        return LimitsDto(context.Limits);
    }

    /// <summary>Phòng TCCB đặt mức cảnh báo làm thêm giờ.</summary>
    public async Task<Result<OvertimeLimitsDto>> UpdateLimitsAsync(OvertimeLimitsDto request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (!Manager)
        {
            return Forbidden();
        }

        var limits = new OvertimeLimits(request.WorkdayHours, request.RestDayHours, request.MonthHours, request.YearHours);
        try
        {
            limits.Validated();
        }
        catch (DomainException exception)
        {
            return Error.ValidationField(LimitField(request), exception.Message);
        }

        var stored = await settings.GetAllAsync(cancellationToken).ConfigureAwait(false);
        var now = clock.UtcNow;
        foreach (var (key, value) in OvertimeSettings.Values(limits))
        {
            Upsert(stored, key, value, now);
        }

        Upsert(stored, AttendanceSettings.UpdatedByKey, currentUser.UserName ?? string.Empty, now);
        await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return LimitsDto(limits);
    }

    // ----- Kiểm tra khi lập -----

    /// <summary>Đề nghị đang lập đã kiểm tra: người được chọn, dữ liệu đã đọc, lập sau, số phút, đề nghị trùng giờ của từng người.</summary>
    private sealed record Draft(
        IReadOnlyList<AttendanceStaff> People,
        OvertimeBook Book,
        bool IsLate,
        int PlannedMinutes,
        IReadOnlyDictionary<Guid, OvertimeRequest> Conflicts);

    private async Task<Result<Draft>> PrepareAsync(OvertimeCreateRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (!Keeps(request.DepartmentId))
        {
            return Forbidden();
        }

        if (await departments.GetByIdAsync(request.DepartmentId, cancellationToken).ConfigureAwait(false) is null)
        {
            return NotFoundDepartment();
        }

        try
        {
            OvertimeRequest.ValidateWindow(request.StartTime, request.EndTime);
        }
        catch (DomainException exception)
        {
            return Error.ValidationField("endTime", exception.Message);
        }

        var ids = request.UserIds?.Distinct().ToList() ?? [];
        if (ids.Count == 0)
        {
            return Error.ValidationField("userIds", "Chọn người làm thêm giờ.");
        }

        if (ids.Count > MaxPeoplePerBatch)
        {
            return Error.ValidationField("userIds", $"Mỗi lần lập tối đa {MaxPeoplePerBatch} người.");
        }

        var context = await ContextAsync(cancellationToken).ConfigureAwait(false);
        if (DateError(request.Date, context.StartDay) is { } dateError)
        {
            return dateError;
        }

        var staff = (await PickableAsync(request.DepartmentId, request.Date, context.StartDay, cancellationToken).ConfigureAwait(false))
            .ToDictionary(s => s.UserId);
        if (ids.Any(id => !staff.ContainsKey(id)))
        {
            return Error.ValidationField(
                "userIds",
                "Có người không thuộc khoa/phòng và không có trên bảng chấm công của khoa/phòng trong kỳ: tải lại danh sách rồi chọn lại.");
        }

        List<OvertimeBookItem> items = [.. ids.Select(id => new OvertimeBookItem(id, request.DepartmentId, request.Date))];
        var book = await BookAsync(context, items, [], warnings: true, cancellationToken).ConfigureAwait(false);
        if (LockError(request.DepartmentId, request.Date, book, decide: false) is { } lockError)
        {
            return lockError;
        }

        Dictionary<Guid, OvertimeRequest> conflicts = [];
        foreach (var id in ids)
        {
            if (book.ActiveOf(id).FirstOrDefault(a => a.Overlaps(request.Date, request.StartTime, request.EndTime)) is { } other)
            {
                conflicts[id] = other;
            }
        }

        var (windowStart, _) = OvertimeHours.Window(request.Date, request.StartTime, request.EndTime);
        return new Draft(
            [.. ids.Select(id => staff[id])],
            book,
            windowStart < VietnamNow,
            OvertimeHours.PlannedMinutes(request.Date, request.StartTime, request.EndTime),
            conflicts);
    }

    /// <summary>Ngày lập được: từ đầu kỳ chấm công trước (lập bù) đến <see cref="MaxDaysAhead"/> ngày sau hôm nay.</summary>
    private Error? DateError(DateOnly date, int startDay)
    {
        var today = Today;
        var (year, month) = AttendanceCalendar.MonthOf(today, startDay);
        var previous = new DateOnly(year, month, 1).AddMonths(-1);
        var (earliest, _) = AttendanceCalendar.Period(previous.Year, previous.Month, startDay);
        if (date < earliest)
        {
            return Error.ValidationField(
                "date",
                $"Chỉ lập bù được làm thêm giờ của kỳ chấm công hiện tại và kỳ trước (từ ngày {Text(earliest)}).");
        }

        return date > today.AddDays(MaxDaysAhead)
            ? Error.ValidationField("date", $"Chỉ lập trước được tối đa {MaxDaysAhead} ngày.")
            : null;
    }

    /// <summary>
    /// Người chọn được: nhân viên có khoa/phòng chính là khoa này và người có trên bảng chấm công của khoa trong kỳ của
    /// <paramref name="date"/>, theo họ tên.
    /// </summary>
    private async Task<IReadOnlyList<AttendanceStaff>> PickableAsync(Guid departmentId, DateOnly date, int startDay, CancellationToken cancellationToken)
    {
        var primary = await attendance.ListDepartmentStaffAsync(departmentId, cancellationToken).ConfigureAwait(false);
        var (year, month) = AttendanceCalendar.MonthOf(date, startDay);
        var sheet = await attendance.GetSheetAsync(departmentId, year, month, cancellationToken).ConfigureAwait(false);
        var known = primary.Select(s => s.UserId).ToHashSet();
        var extra = sheet is null ? [] : sheet.MemberIds.Where(id => !known.Contains(id)).ToList();
        var others = extra.Count == 0 ? [] : await attendance.ListStaffAsync(extra, cancellationToken).ConfigureAwait(false);
        return [.. primary.Concat(others).OrderBy(s => s.FullName, VietnameseComparer.Instance)];
    }

    // ----- Quyền duyệt, hủy, khóa theo bảng chấm công -----

    /// <summary>Vì sao người đang đăng nhập không duyệt được đề nghị này; null là duyệt được.</summary>
    private Error? DecideError(OvertimeRequest request, OvertimeBook book)
    {
        if (book.Heads.LevelOf(request.UserId, request.DepartmentId) == OvertimeApprovalLevel.Director)
        {
            if (!Director)
            {
                return Error.Forbidden(
                    "overtime.director_only",
                    $"Làm thêm giờ của {book.FullName(request.UserId)} do Ban Giám đốc duyệt (làm thêm giờ của Trưởng khoa, hoặc khoa/phòng chưa có Trưởng khoa trên phần mềm).");
            }
        }
        else if (!HeadApprover || !currentUser.DepartmentIds.Contains(request.DepartmentId))
        {
            return Error.Forbidden(
                "overtime.head_only",
                $"Làm thêm giờ của {book.FullName(request.UserId)} do Trưởng khoa của {book.DepartmentName(request.DepartmentId)} duyệt.");
        }

        if (request.UserId == Me)
        {
            return Error.Forbidden("overtime.own", "Không tự duyệt được làm thêm giờ của mình.");
        }

        if (request.Status != OvertimeStatus.Pending)
        {
            return Error.BusinessRule(
                "overtime.decided",
                $"Đề nghị làm thêm giờ của {book.FullName(request.UserId)} ngày {Text(request.Date)} đã được xử lý hoặc đã hủy: tải lại trang.");
        }

        return LockError(request.DepartmentId, request.Date, book, decide: true);
    }

    /// <summary>Vì sao người đang đăng nhập không hủy được đề nghị này; null là hủy được.</summary>
    private Error? CancelError(OvertimeRequest request, OvertimeBook book)
    {
        if (!Keeps(request.DepartmentId) && request.CreatedByUserId != Me)
        {
            return Error.Forbidden("overtime.cancel_forbidden", "Chỉ người chấm công của khoa/phòng hoặc người lập hủy được đề nghị làm thêm giờ.");
        }

        if (!request.IsActive)
        {
            return Error.BusinessRule("overtime.inactive", "Đề nghị làm thêm giờ đã không duyệt hoặc đã hủy.");
        }

        return LockError(request.DepartmentId, request.Date, book, decide: false);
    }

    /// <summary>
    /// Khóa theo bảng chấm công của khoa/phòng trong kỳ của ngày làm thêm: lập, hủy khi chưa có bảng hoặc bảng còn ở khoa
    /// (<paramref name="decide"/> false); duyệt khi Phòng TCCB chưa duyệt bảng.
    /// </summary>
    private static Error? LockError(Guid departmentId, DateOnly date, OvertimeBook book, bool decide)
    {
        var (year, month) = AttendanceCalendar.MonthOf(date, book.StartDay);
        var status = book.SheetStatus(departmentId, year, month);
        var period = $"{month:D2}/{year}";
        var department = book.DepartmentName(departmentId);
        if (status == AttendanceSheetStatus.Approved)
        {
            return Error.BusinessRule(
                "overtime.locked",
                $"Bảng chấm công kỳ {period} của {department} đã được Phòng TCCB duyệt: không lập, không duyệt, không hủy được làm thêm giờ của kỳ này. Cần sửa thì nhờ Phòng TCCB trả lại bảng chấm công.");
        }

        if (!decide && status == AttendanceSheetStatus.Submitted)
        {
            return Error.BusinessRule(
                "overtime.locked",
                $"Bảng chấm công kỳ {period} của {department} đã gửi Phòng TCCB: không lập, không hủy được làm thêm giờ của kỳ này (vẫn duyệt được đề nghị đang chờ). Cần lập thêm thì nhờ Phòng TCCB trả lại bảng chấm công.");
        }

        return null;
    }

    // ----- Chuyển dữ liệu -----

    private OvertimeRequestDto ToDto(OvertimeRequest request, OvertimeBook book)
    {
        var staff = book.Staff(request.UserId);
        var active = request.IsActive;
        return new OvertimeRequestDto(
            request.Id,
            request.BatchId,
            request.DepartmentId,
            book.DepartmentName(request.DepartmentId),
            request.UserId,
            staff?.FullName ?? UnknownName,
            staff?.Title,
            request.Date,
            request.StartTime,
            request.EndTime,
            request.PlannedMinutes,
            request.Content,
            request.Compensation,
            request.IsLate,
            request.Status,
            book.Heads.LevelOf(request.UserId, request.DepartmentId),
            request.CreatedByName,
            request.CreatedAtUtc,
            request.DecidedByName,
            request.DecisionNote,
            request.DecidedAtUtc,
            request.DecidedOverLimit,
            request.CancelledByName,
            request.CancelledAtUtc,
            active ? CountDto(book.Count(request)) : null,
            active && book.HasWarnings ? WarningsDto(request, book) : null,
            DecideError(request, book) is null,
            CancelError(request, book) is null);
    }

    private static OvertimeCountDto CountDto(OvertimeCount count) =>
        new(count.State, count.From, count.To, OvertimeMinutesDto.From(count.Minutes), count.Final);

    private static OvertimeWarningsDto WarningsDto(OvertimeRequest request, OvertimeBook book) =>
        new(
            book.Excesses(request.UserId, request.DepartmentId, request.Date, request.PlannedMinutes, request.Id),
            book.Duties(request.UserId, request.Date, request.StartTime, request.EndTime),
            RegularOverlapDto(book.RegularOverlap(request.DepartmentId, request.Date, request.StartTime, request.EndTime)));

    private static OvertimeRegularOverlapDto? RegularOverlapDto(OvertimeRegularOverlap? overlap) =>
        overlap is null ? null : new OvertimeRegularOverlapDto(overlap.Date, overlap.Half, overlap.Start, overlap.End);

    private static OvertimeLimitsDto LimitsDto(OvertimeLimits limits) =>
        new(limits.WorkdayHours, limits.RestDayHours, limits.MonthHours, limits.YearHours);

    /// <summary>Theo ngày, giờ bắt đầu, họ tên.</summary>
    private static IEnumerable<OvertimeRequest> Ordered(IEnumerable<OvertimeRequest> list, OvertimeBook book) =>
        list.OrderBy(r => r.Date)
            .ThenBy(r => r.StartTime)
            .ThenBy(r => book.FullName(r.UserId), VietnameseComparer.Instance)
            .ThenBy(r => r.CreatedAtUtc);

    /// <summary>Đề nghị trùng giờ: "03/12 17:00–20:00, Khoa A, chờ duyệt".</summary>
    private static string ConflictText(OvertimeRequest other, OvertimeBook book) =>
        $"{other.Date.ToString("dd/MM", CultureInfo.InvariantCulture)} {Clock(other.StartTime)}–{Clock(other.EndTime)}, "
        + $"{book.DepartmentName(other.DepartmentId)}, {(other.Status == OvertimeStatus.Approved ? "đã duyệt" : "chờ duyệt")}";

    private static string LimitField(OvertimeLimitsDto request) =>
        request.WorkdayHours is < 1 or > OvertimeLimits.MaxDayHours ? "workdayHours"
        : request.RestDayHours is < 1 or > OvertimeLimits.MaxDayHours ? "restDayHours"
        : request.MonthHours is < 1 or > OvertimeLimits.MaxMonthHours ? "monthHours"
        : "yearHours";

    // ----- Dùng chung -----

    /// <summary>Tham số chấm công (ngày bắt đầu kỳ) và mức cảnh báo làm thêm giờ.</summary>
    private sealed record OvertimeContext(int StartDay, OvertimeLimits Limits);

    private async Task<OvertimeContext> ContextAsync(CancellationToken cancellationToken)
    {
        var stored = await settings.GetAllAsync(cancellationToken).ConfigureAwait(false);
        return new OvertimeContext(AttendanceSettings.Read(stored).PeriodStartDay, OvertimeSettings.Read(stored));
    }

    private static Result<(DateOnly From, DateOnly To)> Period(int year, int month, int startDay)
    {
        try
        {
            return AttendanceCalendar.Period(year, month, startDay);
        }
        catch (DomainException exception)
        {
            return Error.ValidationField("month", exception.Message);
        }
    }

    /// <summary>
    /// Trưởng khoa của từng khoa/phòng: tài khoản đang sử dụng có quyền <see cref="Permissions.OvertimeApprove"/> (kể cả vai trò Quản trị
    /// hệ thống) với các khoa/phòng của tài khoản.
    /// </summary>
    private async Task<OvertimeHeads> HeadsAsync(CancellationToken cancellationToken)
    {
        var roleIds = (await roles.ListAsync(cancellationToken).ConfigureAwait(false))
            .Where(r => PermissionResolver.Resolve([r]).Contains(Permissions.OvertimeApprove))
            .Select(r => r.Id)
            .ToList();
        if (roleIds.Count == 0)
        {
            return new OvertimeHeads([]);
        }

        var heads = await users.ListActiveInRolesAsync(roleIds, cancellationToken).ConfigureAwait(false);
        return new OvertimeHeads(heads.SelectMany(u => u.DepartmentIds.Select(d => (u.Id, d))));
    }

    private void Upsert(IReadOnlyList<SystemSetting> stored, string key, string value, DateTimeOffset now)
    {
        if (stored.FirstOrDefault(s => s.Key == key) is { } existing)
        {
            existing.Update(value, now);
        }
        else
        {
            settings.Add(SystemSetting.Create(key, value, now));
        }
    }

    private async Task<Result<T>> SaveAsync<T>(Func<T> map, string conflictMessage, CancellationToken cancellationToken, Func<Task>? saved = null)
    {
        try
        {
            await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        }
        catch (ConflictException)
        {
            return Error.Conflict("overtime.conflict", conflictMessage);
        }

        if (saved is not null)
        {
            await saved().ConfigureAwait(false);
        }

        return map();
    }

    private async Task<AttendanceActor> ActorAsync(CancellationToken cancellationToken)
    {
        var id = currentUser.UserId ?? throw new InvalidOperationException("Chưa đăng nhập.");
        var user = await users.GetByIdAsync(id, cancellationToken).ConfigureAwait(false);
        return new AttendanceActor(id, user?.FullName ?? currentUser.UserName ?? UnknownName);
    }

    private const string UnknownName = "Không rõ";

    private static string Text(DateOnly date) => date.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture);

    private static string Clock(TimeOnly time) => time.ToString("HH:mm", CultureInfo.InvariantCulture);

    private static Error NotFoundDepartment() => Error.NotFound("overtime.department.not_found", "Không tìm thấy khoa/phòng.");

    private static Error NotFoundRequest() => Error.NotFound("overtime.not_found", "Không tìm thấy đề nghị làm thêm giờ.");

    private static Error Forbidden() => Error.Forbidden("overtime.forbidden", "Bạn không có quyền với làm thêm giờ của khoa/phòng này.");
}
