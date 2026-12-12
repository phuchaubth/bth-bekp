using System.Globalization;
using System.Text.Json;
using Consent.Application.Abstractions;
using Consent.Application.Common;
using Consent.Domain.Attendance;
using Consent.Domain.Authorization;
using Consent.Domain.Common;
using Consent.Domain.Settings;
using Consent.Shared;

namespace Consent.Application.Attendance;

/// <summary>
/// Bảng chấm công của khoa (quyết định 81, phần 81a). Người chấm công của khoa/phòng (<see cref="Permissions.AttendanceDepartment"/>)
/// tạo bảng của tháng cho các khoa/phòng của mình, ghi ô, sửa danh sách nhân viên, gửi Phòng TCCB; Phòng TCCB
/// (<see cref="Permissions.AttendanceManage"/>) xem bảng mọi khoa, duyệt (khóa, lưu ảnh chụp lưới) hoặc trả lại kèm lý do, khai báo danh
/// mục ký hiệu, ngày lễ, tham số. Ngày đã được duyệt nghỉ phép không chấm công được (ô P khóa).
/// </summary>
public sealed partial class AttendanceService(
    IAttendanceRepository attendance,
    IAttendancePunchRepository punches,
    IDepartmentRepository departments,
    IUserRepository users,
    IRoleRepository roles,
    ISystemSettingRepository settings,
    IUnitOfWork unitOfWork,
    ICurrentUser currentUser,
    IClock clock)
{
    /// <summary>Ký hiệu điền sẵn: ngày làm việc, ngày lễ, ngày nghỉ phép năm đã duyệt.</summary>
    public static readonly AttendanceDefaultCodes DefaultCodes = new("X", "L", "P");

    private static readonly JsonSerializerOptions GridJson = new(JsonSerializerDefaults.Web);

    private bool Self => currentUser.HasPermission(Permissions.AttendanceSelf);

    private bool Keeper => currentUser.HasPermission(Permissions.AttendanceDepartment);

    private bool Manager => currentUser.HasPermission(Permissions.AttendanceManage);

    private bool CanUse => Self || Keeper || Manager;

    private bool Keeps(Guid departmentId) => Keeper && currentUser.DepartmentIds.Contains(departmentId);

    private bool Sees(Guid departmentId) => Manager || Keeps(departmentId);

    // ----- Danh mục ký hiệu, ngày lễ, tham số -----

    public async Task<Result<IReadOnlyList<AttendanceSymbolDto>>> ListSymbolsAsync(CancellationToken cancellationToken)
    {
        if (!CanUse)
        {
            return Forbidden();
        }

        var symbols = await attendance.ListSymbolsAsync(cancellationToken).ConfigureAwait(false);
        return Result.Success<IReadOnlyList<AttendanceSymbolDto>>([.. symbols.Select(ToDto)]);
    }

    public async Task<Result<AttendanceSymbolDto>> CreateSymbolAsync(AttendanceSymbolRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (!Manager)
        {
            return Forbidden();
        }

        var symbols = await attendance.ListSymbolsAsync(cancellationToken).ConfigureAwait(false);
        if (symbols.Any(s => AttendanceSymbol.SameCode(s.Code, AttendanceSymbol.NormalizeCode(request.Code))))
        {
            return Error.ValidationField("code", "Mã ký hiệu đã có (không phân biệt chữ hoa, chữ thường).");
        }

        AttendanceSymbol symbol;
        try
        {
            symbol = AttendanceSymbol.Create(
                request.Code,
                request.Name,
                request.Category,
                request.Hazard,
                request.Family,
                request.DayKind,
                request.SortOrder,
                clock.UtcNow,
                fullPeriodBonusRate: request.FullPeriodBonusRate);
            if (!request.IsActive)
            {
                symbol.Update(request.Name, request.Category, request.Hazard, request.Family, request.DayKind, request.SortOrder, false, clock.UtcNow);
            }
        }
        catch (DomainException exception)
        {
            return SymbolError(exception);
        }

        attendance.AddSymbol(symbol);
        return await SaveAsync(() => ToDto(symbol), "Mã ký hiệu đã có.", cancellationToken).ConfigureAwait(false);
    }

    public async Task<Result<AttendanceSymbolDto>> UpdateSymbolAsync(Guid id, AttendanceSymbolRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (!Manager)
        {
            return Forbidden();
        }

        var symbol = (await attendance.ListSymbolsAsync(cancellationToken).ConfigureAwait(false)).FirstOrDefault(s => s.Id == id);
        if (symbol is null)
        {
            return Error.NotFound("attendance.symbol.not_found", "Không tìm thấy ký hiệu.");
        }

        try
        {
            symbol.Update(request.Name, request.Category, request.Hazard, request.Family, request.DayKind, request.SortOrder, request.IsActive, clock.UtcNow);
            symbol.SetFullPeriodBonusRate(request.FullPeriodBonusRate, clock.UtcNow);
        }
        catch (DomainException exception)
        {
            return SymbolError(exception);
        }

        return await SaveAsync(() => ToDto(symbol), "Ký hiệu vừa được người khác sửa: tải lại.", cancellationToken).ConfigureAwait(false);
    }

    public async Task<Result<IReadOnlyList<AttendanceHolidayDto>>> ListHolidaysAsync(int year, CancellationToken cancellationToken)
    {
        if (!CanUse)
        {
            return Forbidden();
        }

        if (year is < 2000 or > 2100)
        {
            return Error.ValidationField("year", "Năm không hợp lệ.");
        }

        var holidays = await attendance.ListHolidaysAsync(new DateOnly(year, 1, 1), new DateOnly(year, 12, 31), cancellationToken).ConfigureAwait(false);
        return Result.Success<IReadOnlyList<AttendanceHolidayDto>>([.. holidays.Select(h => new AttendanceHolidayDto(h.Id, h.Date, h.Name))]);
    }

    public async Task<Result<AttendanceHolidayDto>> AddHolidayAsync(AttendanceHolidayRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (!Manager)
        {
            return Forbidden();
        }

        if ((await attendance.ListHolidaysAsync(request.Date, request.Date, cancellationToken).ConfigureAwait(false)).Count > 0)
        {
            return Error.ValidationField("date", "Ngày này đã là ngày lễ.");
        }

        AttendanceHoliday holiday;
        try
        {
            holiday = AttendanceHoliday.Create(request.Date, request.Name, clock.UtcNow);
        }
        catch (DomainException exception)
        {
            return Error.ValidationField(exception.Message.StartsWith("Ngày lễ", StringComparison.Ordinal) ? "date" : "name", exception.Message);
        }

        attendance.AddHoliday(holiday);
        return await SaveAsync(() => new AttendanceHolidayDto(holiday.Id, holiday.Date, holiday.Name), "Ngày này đã là ngày lễ.", cancellationToken)
            .ConfigureAwait(false);
    }

    public async Task<Result> DeleteHolidayAsync(Guid id, CancellationToken cancellationToken)
    {
        if (!Manager)
        {
            return Result.Failure(Forbidden());
        }

        var holiday = await attendance.GetHolidayAsync(id, cancellationToken).ConfigureAwait(false);
        if (holiday is null)
        {
            return Result.Failure(Error.NotFound("attendance.holiday.not_found", "Không tìm thấy ngày lễ."));
        }

        attendance.RemoveHoliday(holiday);
        await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return Result.Success();
    }

    public async Task<Result<AttendanceSettingsDto>> GetSettingsAsync(CancellationToken cancellationToken)
    {
        if (!CanUse)
        {
            return Forbidden();
        }

        var current = await ReadSettingsAsync(cancellationToken).ConfigureAwait(false);
        return new AttendanceSettingsDto(current.PeriodStartDay);
    }

    public async Task<Result<AttendanceSettingsDto>> UpdateSettingsAsync(AttendanceSettingsDto request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (!Manager)
        {
            return Forbidden();
        }

        if (request.PeriodStartDay is < AttendanceCalendar.MinPeriodStartDay or > AttendanceCalendar.MaxPeriodStartDay)
        {
            return Error.ValidationField(
                "periodStartDay",
                $"Ngày bắt đầu kỳ chấm công từ {AttendanceCalendar.MinPeriodStartDay} đến {AttendanceCalendar.MaxPeriodStartDay}.");
        }

        var stored = await settings.GetAllAsync(cancellationToken).ConfigureAwait(false);
        var now = clock.UtcNow;
        Upsert(stored, AttendanceSettings.PeriodStartDayKey, request.PeriodStartDay.ToString(CultureInfo.InvariantCulture), now);
        Upsert(stored, AttendanceSettings.UpdatedByKey, currentUser.UserName ?? string.Empty, now);
        await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return new AttendanceSettingsDto(request.PeriodStartDay);
    }

    // ----- Bảng chấm công của khoa -----

    /// <summary>
    /// Bảng chấm công của tháng theo khoa/phòng: Phòng TCCB thấy mọi khoa/phòng đang sử dụng, người chấm công thấy các khoa/phòng của
    /// mình; khoa chưa có bảng vẫn có dòng (để tạo bảng, theo dõi khoa chưa gửi).
    /// </summary>
    public async Task<Result<AttendanceSheetListDto>> ListSheetsAsync(int year, int month, CancellationToken cancellationToken)
    {
        if (!Keeper && !Manager)
        {
            return Forbidden();
        }

        var period = await PeriodAsync(year, month, cancellationToken).ConfigureAwait(false);
        if (period.IsFailure)
        {
            return period.Error!;
        }

        var sheets = (await attendance.ListSheetsAsync(year, month, cancellationToken).ConfigureAwait(false)).ToDictionary(s => s.DepartmentId);
        var list = (await departments.ListAsync(includeInactive: true, cancellationToken).ConfigureAwait(false))
            .Where(d => Sees(d.Id) && (d.IsActive || sheets.ContainsKey(d.Id)))
            .OrderBy(d => d.Name, VietnameseComparer.Instance)
            .Select(d => sheets.TryGetValue(d.Id, out var s)
                ? new AttendanceSheetListItemDto(d.Id, d.Name, s.Id, s.Status, s.MemberCount, s.SubmittedAtUtc, s.ApprovedAtUtc, s.ReturnReason)
                : new AttendanceSheetListItemDto(d.Id, d.Name, null, null, 0, null, null, null))
            .ToList();
        return new AttendanceSheetListDto(year, month, period.Value.From, period.Value.To, list);
    }

    public async Task<Result<AttendanceSheetDto>> GetSheetAsync(Guid departmentId, int year, int month, CancellationToken cancellationToken)
    {
        if (!Sees(departmentId))
        {
            return Forbidden();
        }

        var sheet = await attendance.GetSheetAsync(departmentId, year, month, cancellationToken).ConfigureAwait(false);
        if (sheet is null)
        {
            return Error.NotFound("attendance.sheet.not_found", "Khoa/phòng chưa tạo bảng chấm công tháng này.");
        }

        return await ToDtoAsync(sheet, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Tạo bảng chấm công của tháng với nhân viên mặc định của khoa/phòng (tài khoản có khoa/phòng chính là khoa này).</summary>
    public async Task<Result<AttendanceSheetDto>> CreateSheetAsync(AttendanceCreateSheetRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (!Keeps(request.DepartmentId))
        {
            return Forbidden();
        }

        var department = await departments.GetByIdAsync(request.DepartmentId, cancellationToken).ConfigureAwait(false);
        if (department is null)
        {
            return Error.ValidationField("departmentId", "Không tìm thấy khoa/phòng.");
        }

        if (await attendance.GetSheetAsync(request.DepartmentId, request.Year, request.Month, cancellationToken).ConfigureAwait(false) is not null)
        {
            return Error.Conflict("attendance.sheet.exists", "Khoa/phòng đã có bảng chấm công tháng này.");
        }

        var current = await ReadSettingsAsync(cancellationToken).ConfigureAwait(false);
        var staff = await attendance.ListDepartmentStaffAsync(request.DepartmentId, cancellationToken).ConfigureAwait(false);
        AttendanceSheet sheet;
        try
        {
            sheet = AttendanceSheet.Create(request.DepartmentId, request.Year, request.Month, current.PeriodStartDay, staff.Select(s => s.UserId), clock.UtcNow);
        }
        catch (DomainException exception)
        {
            return Error.ValidationField("month", exception.Message);
        }

        attendance.AddSheet(sheet);
        try
        {
            await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        }
        catch (ConflictException)
        {
            return Error.Conflict("attendance.sheet.exists", "Khoa/phòng đã có bảng chấm công tháng này.");
        }

        return await ToDtoAsync(sheet, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// Ghi nhiều ô một lần (tất cả hoặc không ô nào): ký hiệu phải có trong danh mục và đang dùng, ký hiệu trực tự đổi sang biến thể đúng
    /// loại ngày; ô của ngày đã được duyệt nghỉ phép không ghi được.
    /// </summary>
    public async Task<Result<AttendanceSheetDto>> SetMarksAsync(Guid sheetId, AttendanceMarksRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (request.Cells is not { Count: > 0 } cells || cells.Count > 5000)
        {
            return Error.ValidationField("cells", "Chọn từ 1 đến 5.000 ô.");
        }

        var loaded = await EditableSheetAsync(sheetId, cancellationToken).ConfigureAwait(false);
        if (loaded.IsFailure)
        {
            return loaded.Error!;
        }

        var sheet = loaded.Value;
        var calendar = await CalendarAsync(sheet.FromDate, sheet.ToDate, cancellationToken).ConfigureAwait(false);
        var catalog = new AttendanceSymbolCatalog(await attendance.ListSymbolsAsync(cancellationToken).ConfigureAwait(false));
        var leaves = await attendance.ListApprovedLeavesAsync(sheet.MemberIds, sheet.FromDate, sheet.ToDate, cancellationToken).ConfigureAwait(false);
        var locked = leaves
            .SelectMany(l => AttendanceGrid.LeaveHalves(l, calendar).Where(h => h.Locked).Select(h => (l.UserId, h.Date, h.Half)))
            .ToHashSet();

        var changes = new List<(AttendanceMarkRequest Cell, string? Code)>();
        foreach (var cell in cells)
        {
            if (!sheet.HasMember(cell.UserId))
            {
                return Error.ValidationField("cells", "Nhân viên không có trên bảng chấm công.");
            }

            if (!sheet.Contains(cell.Date) || !Enum.IsDefined(cell.Half))
            {
                return Error.ValidationField("cells", $"Ngày {Text(cell.Date)} không thuộc kỳ chấm công {Text(sheet.FromDate)}–{Text(sheet.ToDate)}.");
            }

            if (locked.Contains((cell.UserId, cell.Date, cell.Half)))
            {
                return Error.BusinessRule("attendance.on_leave", $"{AttendanceGrid.LockedByLeaveMessage} ({Text(cell.Date)})");
            }

            string? code = null;
            if (!cell.Clear && !string.IsNullOrWhiteSpace(cell.Code))
            {
                code = catalog.ResolveForDay(cell.Code, calendar.DayKind(cell.Date));
                if (code is null)
                {
                    return Error.ValidationField("cells", $"Ký hiệu {cell.Code.Trim()} không có trong danh mục hoặc đã ngưng dùng.");
                }
            }

            changes.Add((cell, code));
        }

        var actor = await ActorAsync(cancellationToken).ConfigureAwait(false);
        var now = clock.UtcNow;
        foreach (var (cell, code) in changes)
        {
            if (cell.Clear)
            {
                sheet.ClearMark(cell.UserId, cell.Date, cell.Half, now);
            }
            else
            {
                sheet.SetMark(cell.UserId, cell.Date, cell.Half, code, actor, now);
            }
        }

        return await SaveSheetAsync(sheet, cancellationToken).ConfigureAwait(false);
    }

    public Task<Result<AttendanceSheetDto>> AddMemberAsync(Guid sheetId, Guid userId, CancellationToken cancellationToken) =>
        ChangeMembersAsync(sheetId, async sheet =>
        {
            if ((await attendance.ListStaffAsync([userId], cancellationToken).ConfigureAwait(false)).Count == 0)
            {
                return Error.ValidationField("userId", "Không tìm thấy nhân viên.");
            }

            sheet.AddMember(userId, clock.UtcNow);
            return null;
        }, cancellationToken);

    public Task<Result<AttendanceSheetDto>> RemoveMemberAsync(Guid sheetId, Guid userId, CancellationToken cancellationToken) =>
        ChangeMembersAsync(sheetId, sheet =>
        {
            sheet.RemoveMember(userId, clock.UtcNow);
            return Task.FromResult<Error?>(null);
        }, cancellationToken);

    public Task<Result<AttendanceSheetDto>> ReorderMembersAsync(Guid sheetId, AttendanceReorderRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        return ChangeMembersAsync(sheetId, sheet =>
        {
            sheet.Reorder(request.UserIds ?? [], clock.UtcNow);
            return Task.FromResult<Error?>(null);
        }, cancellationToken);
    }

    /// <summary>Thêm vào cuối bảng các nhân viên mới của khoa/phòng (người đã bỏ ra không thêm lại).</summary>
    public Task<Result<AttendanceSheetDto>> RefreshMembersAsync(Guid sheetId, CancellationToken cancellationToken) =>
        ChangeMembersAsync(sheetId, async sheet =>
        {
            var staff = await attendance.ListDepartmentStaffAsync(sheet.DepartmentId, cancellationToken).ConfigureAwait(false);
            sheet.AddNewMembers(staff.Select(s => s.UserId), clock.UtcNow);
            return null;
        }, cancellationToken);

    public async Task<Result<AttendanceSheetDto>> SubmitAsync(Guid sheetId, CancellationToken cancellationToken)
    {
        var sheet = await attendance.GetSheetAsync(sheetId, cancellationToken).ConfigureAwait(false);
        if (sheet is null || !Sees(sheet.DepartmentId))
        {
            return NotFoundSheet();
        }

        if (!Keeps(sheet.DepartmentId))
        {
            return Forbidden();
        }

        var actor = await ActorAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            sheet.Submit(actor, clock.UtcNow);
        }
        catch (DomainException exception)
        {
            return Error.BusinessRule("attendance.sheet.state", exception.Message);
        }

        return await SaveSheetAsync(sheet, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Phòng TCCB duyệt bảng khoa đã gửi: khóa bảng, lưu ảnh chụp lưới (bảng đã duyệt hiển thị, xuất theo ảnh chụp).</summary>
    public async Task<Result<AttendanceSheetDto>> ApproveAsync(Guid sheetId, CancellationToken cancellationToken)
    {
        if (!Manager)
        {
            return Forbidden();
        }

        var sheet = await attendance.GetSheetAsync(sheetId, cancellationToken).ConfigureAwait(false);
        if (sheet is null)
        {
            return NotFoundSheet();
        }

        var rows = await RowsAsync(sheet, cancellationToken).ConfigureAwait(false);
        var actor = await ActorAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            sheet.Approve(actor, JsonSerializer.Serialize(rows, GridJson), clock.UtcNow);
        }
        catch (DomainException exception)
        {
            return Error.BusinessRule("attendance.sheet.state", exception.Message);
        }

        return await SaveSheetAsync(sheet, cancellationToken).ConfigureAwait(false);
    }

    public async Task<Result<AttendanceSheetDto>> ReturnAsync(Guid sheetId, AttendanceReturnRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (!Manager)
        {
            return Forbidden();
        }

        var sheet = await attendance.GetSheetAsync(sheetId, cancellationToken).ConfigureAwait(false);
        if (sheet is null)
        {
            return NotFoundSheet();
        }

        var actor = await ActorAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            sheet.Return(actor, request.Reason, clock.UtcNow);
        }
        catch (DomainException exception)
        {
            return sheet.Status == AttendanceSheetStatus.Draft
                ? Error.BusinessRule("attendance.sheet.state", exception.Message)
                : Error.ValidationField("reason", exception.Message);
        }

        return await SaveSheetAsync(sheet, cancellationToken).ConfigureAwait(false);
    }

    // ----- Dựng bảng -----

    private async Task<Result<AttendanceSheetDto>> ChangeMembersAsync(
        Guid sheetId, Func<AttendanceSheet, Task<Error?>> change, CancellationToken cancellationToken)
    {
        var loaded = await EditableSheetAsync(sheetId, cancellationToken).ConfigureAwait(false);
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

        return await SaveSheetAsync(loaded.Value, cancellationToken).ConfigureAwait(false);
    }

    private async Task<Result<AttendanceSheet>> EditableSheetAsync(Guid sheetId, CancellationToken cancellationToken)
    {
        var sheet = await attendance.GetSheetAsync(sheetId, cancellationToken).ConfigureAwait(false);
        if (sheet is null || !Sees(sheet.DepartmentId))
        {
            return NotFoundSheet();
        }

        if (!Keeps(sheet.DepartmentId))
        {
            return Forbidden();
        }

        if (!sheet.IsEditable)
        {
            return Error.BusinessRule("attendance.sheet.locked", AttendanceSheet.NotEditableMessage);
        }

        return sheet;
    }

    private async Task<Result<AttendanceSheetDto>> SaveSheetAsync(AttendanceSheet sheet, CancellationToken cancellationToken)
    {
        try
        {
            await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        }
        catch (ConflictException)
        {
            return Error.Conflict("attendance.sheet.changed", "Bảng chấm công vừa được người khác sửa: tải lại rồi làm lại.");
        }

        return await ToDtoAsync(sheet, cancellationToken).ConfigureAwait(false);
    }

    private async Task<AttendanceSheetDto> ToDtoAsync(AttendanceSheet sheet, CancellationToken cancellationToken)
    {
        var department = await departments.GetByIdAsync(sheet.DepartmentId, cancellationToken).ConfigureAwait(false);
        var calendar = await CalendarAsync(sheet.FromDate, sheet.ToDate, cancellationToken).ConfigureAwait(false);
        var staff = await attendance.ListStaffAsync(sheet.MemberIds, cancellationToken).ConfigureAwait(false);
        var book = await PunchBookAsync(staff, sheet.FromDate, sheet.ToDate, cancellationToken).ConfigureAwait(false);
        IReadOnlyList<AttendanceRowDto> rows = sheet.Status == AttendanceSheetStatus.Approved && sheet.LockedGrid is { } locked
            ? JsonSerializer.Deserialize<List<AttendanceRowDto>>(locked, GridJson) ?? []
            : await RowsAsync(sheet, staff, book, cancellationToken).ConfigureAwait(false);
        var keeps = Keeps(sheet.DepartmentId);
        return new AttendanceSheetDto(
            sheet.Id,
            sheet.DepartmentId,
            department?.Name ?? string.Empty,
            sheet.Year,
            sheet.Month,
            sheet.FromDate,
            sheet.ToDate,
            sheet.Status,
            sheet.SubmittedByName,
            sheet.SubmittedAtUtc,
            sheet.ApprovedByName,
            sheet.ApprovedAtUtc,
            sheet.ReturnedByName,
            sheet.ReturnedAtUtc,
            sheet.ReturnReason,
            [.. AttendanceCalendar.Days(sheet.FromDate, sheet.ToDate).Select(d => new AttendanceDayDto(d, calendar.DayKind(d)))],
            rows,
            await ConfirmationSummariesAsync(sheet, rows, calendar, cancellationToken).ConfigureAwait(false),
            CanEdit: keeps && sheet.IsEditable,
            CanSubmit: keeps && sheet.Status == AttendanceSheetStatus.Draft,
            CanApprove: Manager && sheet.Status == AttendanceSheetStatus.Submitted,
            CanReturn: Manager && sheet.Status != AttendanceSheetStatus.Draft,
            book.FromDate,
            await PunchSummariesAsync(sheet, rows, book, calendar, cancellationToken).ConfigureAwait(false));
    }

    /// <summary>
    /// Ô lịch trực đã duyệt (quyết định 81c) điền sẵn vào bảng: ký hiệu có biến thể theo ngày đổi sang biến thể đúng loại ngày theo danh
    /// mục ngày nghỉ hiện tại (ngày lễ thêm sau khi duyệt lịch vẫn ra đúng ký hiệu ngày lễ).
    /// </summary>
    private async Task<IReadOnlyList<AttendanceDutyDay>> DutiesAsync(
        IReadOnlyCollection<Guid> userIds,
        DateOnly from,
        DateOnly to,
        AttendanceCalendar calendar,
        AttendanceSymbolCatalog catalog,
        CancellationToken cancellationToken) =>
    [
        .. (await attendance.ListApprovedDutiesAsync(userIds, from, to, cancellationToken).ConfigureAwait(false))
            .Select(d => d with { Code = catalog.ResolveForDay(d.Code, calendar.DayKind(d.Date)) ?? d.Code }),
    ];

    private async Task<IReadOnlyList<AttendanceRowDto>> RowsAsync(AttendanceSheet sheet, CancellationToken cancellationToken)
    {
        var staff = await attendance.ListStaffAsync(sheet.MemberIds, cancellationToken).ConfigureAwait(false);
        var book = await PunchBookAsync(staff, sheet.FromDate, sheet.ToDate, cancellationToken).ConfigureAwait(false);
        return await RowsAsync(sheet, staff, book, cancellationToken).ConfigureAwait(false);
    }

    private async Task<IReadOnlyList<AttendanceRowDto>> RowsAsync(
        AttendanceSheet sheet, IReadOnlyList<AttendanceStaff> staffList, AttendancePunchBook book, CancellationToken cancellationToken)
    {
        var members = sheet.MemberIds;
        var calendar = await CalendarAsync(sheet.FromDate, sheet.ToDate, cancellationToken).ConfigureAwait(false);
        var catalog = new AttendanceSymbolCatalog(await attendance.ListSymbolsAsync(cancellationToken).ConfigureAwait(false));
        var leaves = await attendance.ListApprovedLeavesAsync(members, sheet.FromDate, sheet.ToDate, cancellationToken).ConfigureAwait(false);
        var duties = await DutiesAsync(members, sheet.FromDate, sheet.ToDate, calendar, catalog, cancellationToken).ConfigureAwait(false);
        var staff = staffList.ToDictionary(s => s.UserId);
        var grid = AttendanceGrid.Build(sheet.FromDate, sheet.ToDate, members, sheet.Marks, calendar, leaves, DefaultCodes, book, duties);
        return
        [
            .. members.Select(userId =>
            {
                var cells = grid[userId];
                var person = staff.GetValueOrDefault(userId);
                return new AttendanceRowDto(
                    userId,
                    person?.FullName ?? "(tài khoản đã xóa)",
                    person?.Title,
                    [.. cells.Select(c => new AttendanceCellDto(c.Code, c.Source, c.Locked))],
                    catalog.Totals(cells.Select(c => c.Code)));
            }),
        ];
    }

    private async Task<AttendanceCalendar> CalendarAsync(DateOnly from, DateOnly to, CancellationToken cancellationToken) =>
        new((await attendance.ListHolidaysAsync(from, to, cancellationToken).ConfigureAwait(false)).Select(h => h.Date));

    /// <summary>Điểm danh vào/ra (quyết định 81b) của các nhân viên trong khoảng ngày, theo tham số đang lưu.</summary>
    private async Task<AttendancePunchBook> PunchBookAsync(
        IReadOnlyCollection<AttendanceStaff> staff, DateOnly from, DateOnly to, CancellationToken cancellationToken)
    {
        var current = await ReadSettingsAsync(cancellationToken).ConfigureAwait(false);
        return await AttendancePunchPlans.BookAsync(punches, current.PunchFromDate, staff, from, to, Today, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// Điểm danh trong kỳ của từng người trên bảng (từ ngày tính công theo điểm danh đến hôm nay): ngày đi trễ, về sớm quá số phút cho
    /// phép, số lần chưa được chấp nhận giải trình, số ngày thiếu điểm danh mà ô vẫn tính theo điểm danh (chưa được sửa công, không nghỉ
    /// phép).
    /// </summary>
    private async Task<IReadOnlyList<AttendancePunchSummaryDto>> PunchSummariesAsync(
        AttendanceSheet sheet, IReadOnlyList<AttendanceRowDto> rows, AttendancePunchBook book, AttendanceCalendar calendar, CancellationToken cancellationToken)
    {
        var to = Today < sheet.ToDate ? Today : sheet.ToDate;
        var from = book.FromDate is { } start && start > sheet.FromDate ? start : sheet.FromDate;
        if (book.FromDate is null || to < from || rows.Count == 0)
        {
            return [.. rows.Select(r => new AttendancePunchSummaryDto(r.UserId, 0, 0, 0, 0))];
        }

        var accepted = (await punches.ListExplanationsAsync(
                new AttendanceExplanationSearch([.. rows.Select(r => r.UserId)], Status: AttendanceExplanationStatus.Accepted, From: from, To: to),
                cancellationToken).ConfigureAwait(false))
            .Select(e => (e.UserId, e.Date, e.Kind))
            .ToHashSet();
        return
        [
            .. rows.Select(row =>
            {
                int late = 0, early = 0, unaccepted = 0, incomplete = 0;
                foreach (var date in AttendanceCalendar.Days(from, to))
                {
                    if (!book.Applies(row.UserId, date))
                    {
                        continue;
                    }

                    var day = book.Day(row.UserId, date, calendar);
                    var index = AttendanceGrid.Index(sheet.FromDate, date, AttendanceHalf.Morning);
                    var byPunch = index + 1 < row.Cells.Count
                        && (row.Cells[index].Source == AttendanceCellSource.Punch || row.Cells[index + 1].Source == AttendanceCellSource.Punch);
                    if (byPunch && day.Status is AttendancePunchDayStatus.NoPunch or AttendancePunchDayStatus.MissingIn or AttendancePunchDayStatus.MissingOut)
                    {
                        incomplete++;
                    }

                    if (day.LateBeyondGrace)
                    {
                        late++;
                        unaccepted += accepted.Contains((row.UserId, date, AttendanceExplanationKind.Late)) ? 0 : 1;
                    }

                    if (day.EarlyBeyondGrace)
                    {
                        early++;
                        unaccepted += accepted.Contains((row.UserId, date, AttendanceExplanationKind.Early)) ? 0 : 1;
                    }
                }

                return new AttendancePunchSummaryDto(row.UserId, late, early, unaccepted, incomplete);
            }),
        ];
    }

    private async Task<Result<(DateOnly From, DateOnly To)>> PeriodAsync(int year, int month, CancellationToken cancellationToken)
    {
        var current = await ReadSettingsAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            return AttendanceCalendar.Period(year, month, current.PeriodStartDay);
        }
        catch (DomainException exception)
        {
            return Error.ValidationField("month", exception.Message);
        }
    }

    private async Task<AttendanceSettings> ReadSettingsAsync(CancellationToken cancellationToken) =>
        AttendanceSettings.Read(await settings.GetAllAsync(cancellationToken).ConfigureAwait(false));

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

    private async Task<Result<T>> SaveAsync<T>(Func<T> map, string conflictMessage, CancellationToken cancellationToken)
    {
        try
        {
            await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        }
        catch (ConflictException)
        {
            return Error.Conflict("attendance.conflict", conflictMessage);
        }

        return map();
    }

    private async Task<AttendanceActor> ActorAsync(CancellationToken cancellationToken)
    {
        var id = currentUser.UserId ?? throw new InvalidOperationException("Chưa đăng nhập.");
        var user = await users.GetByIdAsync(id, cancellationToken).ConfigureAwait(false);
        return new AttendanceActor(id, user?.FullName ?? currentUser.UserName ?? "Không rõ");
    }

    private static AttendanceSymbolDto ToDto(AttendanceSymbol s) =>
        new(s.Id, s.Code, s.Name, s.Category, s.Hazard, s.Family, s.DayKind, s.SortOrder, s.IsActive, s.FullPeriodBonusRate);

    private static Error SymbolError(DomainException exception) =>
        Error.ValidationField(
            exception.Message == AttendanceSymbol.FullPeriodRateCategoryMessage
                || exception.Message.StartsWith("Mức hưởng khi nghỉ cả kỳ", StringComparison.Ordinal)
                ? "fullPeriodBonusRate"
                : exception.Message.StartsWith("Mã gốc", StringComparison.Ordinal) || exception.Message.StartsWith("Chọn loại ngày", StringComparison.Ordinal)
                ? "family"
                : exception.Message.StartsWith("Mã", StringComparison.Ordinal) ? "code"
                : exception.Message.Contains("tên", StringComparison.OrdinalIgnoreCase) ? "name"
                : "category",
            exception.Message);

    private static string Text(DateOnly date) => date.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture);

    private static Error NotFoundSheet() => Error.NotFound("attendance.sheet.not_found", "Không tìm thấy bảng chấm công.");

    private static Error Forbidden() => Error.Forbidden("attendance.forbidden", "Bạn không có quyền với chấm công của khoa/phòng này.");
}
