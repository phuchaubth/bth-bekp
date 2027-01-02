using System.Text.Json;
using Consent.Application.Abstractions;
using Consent.Application.Auth;
using Consent.Application.Common;
using Consent.Application.Personnel;
using Consent.Application.Settings;
using Consent.Domain.Attendance;
using Consent.Domain.Authorization;
using Consent.Domain.Common;
using Consent.Shared;

namespace Consent.Application.Attendance;

/// <summary>
/// Thu nhập tăng thêm (TNTT), trang TH1, TH2 của mẫu bảng chấm công (quyết định 81e). Phòng TCCB
/// (<see cref="Permissions.AttendanceManage"/>) lập bảng của tháng khi mọi khoa/phòng đã có bảng chấm công được duyệt: mỗi người một dòng,
/// số ngày không tính TNTT, ghi chú, mức hưởng tính từ bảng chấm công đã duyệt và hồ sơ (<see cref="IncomeBonusCalculator"/>); sửa mức hưởng
/// (ghi lý do), số ngày không tính (bắt buộc ghi lý do), ghi chú; lập lại khi bảng chấm công đổi (giữ chỗ đã sửa tay); chốt thì khóa; mở chốt
/// phải ghi lý do. Phòng TCCB đặt nhóm (tên, trang TH1/TH2, thứ tự, khoa/phòng mặc định), phần TNTT của hồ sơ (Mã TCKT, mức hưởng, ngày nghỉ
/// việc, nhóm riêng), nhập Mã TCKT từ Excel. Ban Giám đốc (<see cref="Permissions.AttendanceOverview"/>) chỉ xem.
/// </summary>
public sealed partial class BonusService(
    IBonusRepository bonus,
    IAttendanceRepository attendance,
    IPersonnelRepository personnel,
    IDepartmentRepository departments,
    IUserRepository users,
    ISystemSettingRepository settings,
    SettingsService hospital,
    ITabularFileReader reader,
    IBonusWorkbookWriter workbook,
    IBonusPdfRenderer pdf,
    IUnitOfWork unitOfWork,
    ICurrentUser currentUser,
    IClock clock)
{
    /// <summary>Tên nhóm của người chưa xếp nhóm (khoa/phòng chưa thuộc nhóm nào, không có nhóm riêng): cuối trang TH1.</summary>
    public const string UngroupedName = "Chưa xếp nhóm";

    /// <summary>Thứ tự của nhóm "Chưa xếp nhóm": sau mọi nhóm.</summary>
    public const int UngroupedOrder = BonusGroup.MaxSortOrder + 1;

    /// <summary>Số khoa/phòng nêu tên trong câu báo chưa lập, chưa chốt được.</summary>
    private const int NamedDepartments = 10;

    private const string DeletedDepartmentName = "Khoa/phòng đã xóa";

    private static readonly JsonSerializerOptions GridJson = new(JsonSerializerDefaults.Web);

    private bool Manager => currentUser.HasPermission(Permissions.AttendanceManage);

    private bool Overview => currentUser.HasPermission(Permissions.AttendanceOverview);

    private bool CanView => Manager || Overview;

    private DateOnly Today => LeaveDtos.VietnamDate(clock.UtcNow);

    /// <summary>Dữ liệu mở trang: kỳ chấm công hiện tại, quyền lập, sửa.</summary>
    public async Task<Result<BonusOptionsDto>> OptionsAsync(CancellationToken cancellationToken)
    {
        if (!CanView)
        {
            return Forbidden();
        }

        var startDay = await StartDayAsync(cancellationToken).ConfigureAwait(false);
        var (year, month) = AttendanceCalendar.MonthOf(Today, startDay);
        return new BonusOptionsDto(year, month, startDay, Manager);
    }

    /// <summary>
    /// Thu nhập tăng thêm của tháng: bảng (chưa lập là null), khoa/phòng chưa có bảng chấm công được duyệt, khoa/phòng có bảng chấm công
    /// được duyệt sau lần lập gần nhất.
    /// </summary>
    public async Task<Result<BonusMonthDto>> MonthAsync(int year, int month, CancellationToken cancellationToken)
    {
        if (!CanView)
        {
            return Forbidden();
        }

        var period = await PeriodAsync(year, month, cancellationToken).ConfigureAwait(false);
        if (period.IsFailure)
        {
            return period.Error!;
        }

        var sheet = await bonus.GetSheetAsync(year, month, cancellationToken).ConfigureAwait(false);
        return await MonthDtoAsync(year, month, period.Value, sheet, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// Lập (hoặc lập lại) bảng của tháng từ các bảng chấm công đã duyệt và hồ sơ hiện tại. Chỉ lập được khi mọi khoa/phòng cần chấm công đã
    /// có bảng chấm công được duyệt; bảng đã chốt thì phải mở chốt trước. Lập lại giữ mức hưởng, số ngày không tính, ghi chú đã sửa tay.
    /// </summary>
    public async Task<Result<BonusMonthDto>> BuildAsync(BonusBuildRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (!Manager)
        {
            return ManageOnly();
        }

        var period = await PeriodAsync(request.Year, request.Month, cancellationToken).ConfigureAwait(false);
        if (period.IsFailure)
        {
            return period.Error!;
        }

        var sheet = await bonus.GetSheetAsync(request.Year, request.Month, cancellationToken).ConfigureAwait(false);
        if (sheet is { IsEditable: false })
        {
            return Locked();
        }

        var state = await StateAsync(request.Year, request.Month, null, cancellationToken).ConfigureAwait(false);
        if (state.Pending.Count > 0)
        {
            return Error.BusinessRule("bonus.pending", PendingMessage("Chưa lập được", state.Pending));
        }

        var (from, to) = sheet is null ? period.Value : (sheet.FromDate, sheet.ToDate);
        var drafts = await DraftsAsync(request.Year, request.Month, from, to, cancellationToken).ConfigureAwait(false);
        if (drafts.Count == 0)
        {
            return Error.BusinessRule("bonus.empty", "Tháng này chưa có ai trên bảng chấm công đã được Phòng TCCB duyệt.");
        }

        var actor = await ActorAsync(cancellationToken).ConfigureAwait(false);
        var now = clock.UtcNow;
        try
        {
            if (sheet is null)
            {
                sheet = BonusSheet.Create(request.Year, request.Month, from, to, drafts, actor, now);
                bonus.AddSheet(sheet);
            }
            else
            {
                sheet.Rebuild(drafts, actor, now);
            }
        }
        catch (DomainException exception)
        {
            return Error.BusinessRule("bonus.invalid", exception.Message);
        }

        return await SaveMonthAsync(sheet, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Sửa một dòng: mức hưởng (khác số tự tính thì ghi lý do), số ngày không tính TNTT (khác số tự tính thì ghi lý do), ghi chú.</summary>
    public async Task<Result<BonusMonthDto>> UpdateRowAsync(
        int year, int month, Guid rowId, BonusRowUpdateRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (!Manager)
        {
            return ManageOnly();
        }

        var sheet = await bonus.GetSheetAsync(year, month, cancellationToken).ConfigureAwait(false);
        if (sheet is null || !sheet.Rows.Any(r => r.Id == rowId))
        {
            return Error.NotFound("bonus.row.not_found", "Không tìm thấy dòng của bảng thu nhập tăng thêm.");
        }

        if (!sheet.IsEditable)
        {
            return Locked();
        }

        var actor = await ActorAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            sheet.EditRow(rowId, request.Rate, request.RateNote, request.ExcludedDays, request.ExcludedReason, request.Note, actor, clock.UtcNow);
        }
        catch (DomainException exception)
        {
            return RowError(exception.Message);
        }

        return await SaveMonthAsync(sheet, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// Chốt bảng: không sửa, không lập lại được. Không chốt được khi còn khoa/phòng chưa có bảng chấm công được duyệt hoặc có bảng chấm công
    /// được duyệt sau lần lập gần nhất (phải lập lại trước).
    /// </summary>
    public async Task<Result<BonusMonthDto>> LockAsync(int year, int month, CancellationToken cancellationToken)
    {
        if (!Manager)
        {
            return ManageOnly();
        }

        var sheet = await bonus.GetSheetAsync(year, month, cancellationToken).ConfigureAwait(false);
        if (sheet is null)
        {
            return NotFoundSheet();
        }

        if (!sheet.IsEditable)
        {
            return Error.BusinessRule("bonus.locked", "Bảng thu nhập tăng thêm đã chốt.");
        }

        var state = await StateAsync(year, month, sheet.BuiltAtUtc, cancellationToken).ConfigureAwait(false);
        if (state.Pending.Count > 0)
        {
            return Error.BusinessRule("bonus.pending", PendingMessage("Chưa chốt được", state.Pending));
        }

        if (state.Changed.Count > 0)
        {
            return Error.BusinessRule(
                "bonus.changed",
                $"Chưa chốt được: bảng chấm công của {Names(state.Changed)} được duyệt sau lần lập gần nhất. Bấm Lập lại rồi chốt.");
        }

        sheet.Lock(await ActorAsync(cancellationToken).ConfigureAwait(false), clock.UtcNow);
        return await SaveMonthAsync(sheet, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Mở chốt (bắt buộc ghi lý do) để sửa, lập lại.</summary>
    public async Task<Result<BonusMonthDto>> UnlockAsync(int year, int month, BonusUnlockRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (!Manager)
        {
            return ManageOnly();
        }

        var sheet = await bonus.GetSheetAsync(year, month, cancellationToken).ConfigureAwait(false);
        if (sheet is null)
        {
            return NotFoundSheet();
        }

        if (sheet.IsEditable)
        {
            return Error.BusinessRule("bonus.not_locked", "Bảng thu nhập tăng thêm chưa chốt.");
        }

        var actor = await ActorAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            sheet.Unlock(actor, request.Reason, clock.UtcNow);
        }
        catch (DomainException exception)
        {
            return Error.ValidationField("reason", exception.Message);
        }

        return await SaveMonthAsync(sheet, cancellationToken).ConfigureAwait(false);
    }

    // ----- Lập bảng -----

    /// <summary>Một người trên một bảng chấm công đã duyệt: khoa/phòng của bảng, thứ tự dòng trên bảng, họ tên lúc duyệt, ô theo kỳ.</summary>
    private sealed record GridEntry(Guid DepartmentId, int RowIndex, string FullName, IReadOnlyList<string?> Cells);

    /// <summary>
    /// Dòng tính sẵn của tháng, theo thứ tự in: trang, thứ tự nhóm, tên nhóm, tên khoa/phòng, thứ tự trên bảng chấm công, họ tên. Mỗi
    /// người một dòng ở khoa/phòng chính (nếu có trên bảng chấm công của khoa đó), không thì ở bảng có nhiều ô nhất. Nhóm: nhóm riêng của
    /// hồ sơ (đang dùng), không có thì nhóm của khoa/phòng (đang dùng), không có nữa thì "Chưa xếp nhóm" (cuối trang TH1). Người nghỉ việc
    /// từ ngày đầu kỳ trở về trước không có dòng.
    /// </summary>
    private async Task<List<BonusRowDraft>> DraftsAsync(int year, int month, DateOnly from, DateOnly to, CancellationToken cancellationToken)
    {
        var entries = new Dictionary<Guid, List<GridEntry>>();
        foreach (var grid in await bonus.ListLockedGridsAsync(year, month, cancellationToken).ConfigureAwait(false))
        {
            var rows = JsonSerializer.Deserialize<List<AttendanceRowDto>>(grid.LockedGrid, GridJson) ?? [];
            for (var i = 0; i < rows.Count; i++)
            {
                var row = rows[i];
                if (!entries.TryGetValue(row.UserId, out var list))
                {
                    entries[row.UserId] = list = [];
                }

                list.Add(new GridEntry(grid.DepartmentId, i, row.FullName, Align(grid.FromDate, row.Cells, from, to)));
            }
        }

        if (entries.Count == 0)
        {
            return [];
        }

        var staff = (await bonus.ListStaffAsync(cancellationToken).ConfigureAwait(false)).ToDictionary(s => s.UserId);
        var names = await DepartmentNamesAsync(cancellationToken).ConfigureAwait(false);
        var groups = (await bonus.ListGroupsAsync(cancellationToken).ConfigureAwait(false)).Where(g => g.IsActive).ToList();
        var ownGroups = groups.ToDictionary(g => g.Id);
        var departmentGroups = groups
            .SelectMany(g => g.DepartmentIds.Select(d => (DepartmentId: d, Group: g)))
            .GroupBy(x => x.DepartmentId)
            .ToDictionary(x => x.Key, x => x.First().Group);
        var catalog = new AttendanceSymbolCatalog(await attendance.ListSymbolsAsync(cancellationToken).ConfigureAwait(false));
        var calendar = new AttendanceCalendar(
            (await attendance.ListHolidaysAsync(from, to, cancellationToken).ConfigureAwait(false)).Select(h => h.Date));
        var drafts = new List<(BonusRowDraft Draft, int RowIndex)>();
        foreach (var (userId, list) in entries)
        {
            var person = staff.GetValueOrDefault(userId);
            var profile = person is { BonusRate: { } rate } ? new BonusProfile(rate, person.HireDate, person.TerminationDate) : BonusProfile.Default;
            if (!IncomeBonusCalculator.IsListed(profile, from))
            {
                continue;
            }

            var ordered = list
                .OrderBy(e => e.DepartmentId == person?.DepartmentId ? 0 : 1)
                .ThenByDescending(e => e.Cells.Count(c => c is not null))
                .ThenBy(e => NameOf(names, e.DepartmentId), VietnameseComparer.Instance)
                .ToList();
            var shown = ordered[0];
            var computed = IncomeBonusCalculator.Compute(
                from, to, [.. ordered.Select(e => new BonusTimesheetCells(e.DepartmentId, e.Cells))], profile, catalog, calendar);
            var group = person?.BonusGroupId is { } own && ownGroups.TryGetValue(own, out var mine)
                ? mine
                : departmentGroups.GetValueOrDefault(shown.DepartmentId);
            drafts.Add((new BonusRowDraft(
                userId,
                shown.DepartmentId,
                NameOf(names, shown.DepartmentId),
                person?.FullName ?? shown.FullName,
                person?.EmployeeCode,
                person?.FinanceCode,
                group?.Id,
                group?.Name ?? UngroupedName,
                group?.Page ?? BonusPage.Th1,
                group?.SortOrder ?? UngroupedOrder,
                computed), shown.RowIndex));
        }

        return [.. drafts
            .OrderBy(d => d.Draft.Page)
            .ThenBy(d => d.Draft.GroupOrder)
            .ThenBy(d => d.Draft.GroupName, VietnameseComparer.Instance)
            .ThenBy(d => d.Draft.GroupId)
            .ThenBy(d => d.Draft.DepartmentName, VietnameseComparer.Instance)
            .ThenBy(d => d.Draft.DepartmentId)
            .ThenBy(d => d.RowIndex)
            .ThenBy(d => d.Draft.FullName, VietnameseComparer.Instance)
            .Select(d => d.Draft)];
    }

    /// <summary>
    /// Ô của kỳ <paramref name="from"/>–<paramref name="to"/> lấy theo ngày từ lưới bắt đầu ngày <paramref name="gridFrom"/> (bảng chấm công
    /// lập theo ngày bắt đầu kỳ lúc tạo bảng; ngày ngoài lưới là ô trống).
    /// </summary>
    private static string?[] Align(DateOnly gridFrom, IReadOnlyList<AttendanceCellDto> cells, DateOnly from, DateOnly to)
    {
        var result = new string?[AttendanceGrid.CellCount(from, to)];
        var shift = (from.DayNumber - gridFrom.DayNumber) * 2;
        for (var i = 0; i < result.Length; i++)
        {
            var source = i + shift;
            result[i] = source >= 0 && source < cells.Count ? cells[source].Code : null;
        }

        return result;
    }

    // ----- Trạng thái bảng chấm công -----

    private sealed record BonusState(IReadOnlyList<BonusDepartmentStateDto> Pending, IReadOnlyList<BonusDepartmentStateDto> Changed);

    /// <summary>
    /// Khoa/phòng cần có bảng chấm công được duyệt (khoa/phòng đã tạo bảng của tháng; khoa/phòng đang sử dụng có nhân viên nhận làm khoa/phòng
    /// chính) mà chưa được duyệt; khoa/phòng có bảng được duyệt sau <paramref name="builtAtUtc"/> (lần lập gần nhất).
    /// </summary>
    private async Task<BonusState> StateAsync(int year, int month, DateTimeOffset? builtAtUtc, CancellationToken cancellationToken)
    {
        var sheets = (await attendance.ListSheetsAsync(year, month, cancellationToken).ConfigureAwait(false)).ToDictionary(s => s.DepartmentId);
        var staffed = (await attendance.ListAllStaffAsync(cancellationToken).ConfigureAwait(false))
            .Where(s => s.DepartmentId is not null)
            .Select(s => s.DepartmentId!.Value)
            .ToHashSet();
        var pending = new List<BonusDepartmentStateDto>();
        var changed = new List<BonusDepartmentStateDto>();
        var list = (await departments.ListAsync(includeInactive: true, cancellationToken).ConfigureAwait(false))
            .OrderBy(d => d.Name, VietnameseComparer.Instance);
        foreach (var department in list)
        {
            if (!sheets.TryGetValue(department.Id, out var sheet))
            {
                if (department.IsActive && staffed.Contains(department.Id))
                {
                    pending.Add(new BonusDepartmentStateDto(department.Id, department.Name, null));
                }
            }
            else if (sheet.Status != AttendanceSheetStatus.Approved)
            {
                pending.Add(new BonusDepartmentStateDto(department.Id, department.Name, sheet.Status));
            }
            else if (builtAtUtc is { } built && sheet.ApprovedAtUtc > built)
            {
                changed.Add(new BonusDepartmentStateDto(department.Id, department.Name, sheet.Status));
            }
        }

        return new BonusState(pending, changed);
    }

    private static string PendingMessage(string action, IReadOnlyList<BonusDepartmentStateDto> pending) =>
        $"{action}: còn {pending.Count} khoa/phòng chưa có bảng chấm công được Phòng TCCB duyệt ({Names(pending)}). "
        + "Duyệt đủ bảng chấm công của các khoa/phòng này rồi làm lại.";

    private static string Names(IReadOnlyList<BonusDepartmentStateDto> list)
    {
        var names = string.Join(", ", list.Take(NamedDepartments).Select(d => d.DepartmentName));
        return list.Count > NamedDepartments ? $"{names} và {list.Count - NamedDepartments} khoa/phòng khác" : names;
    }

    // ----- Dữ liệu trả về -----

    private async Task<BonusMonthDto> MonthDtoAsync(
        int year, int month, (DateOnly From, DateOnly To) period, BonusSheet? sheet, CancellationToken cancellationToken)
    {
        var state = await StateAsync(year, month, sheet?.BuiltAtUtc, cancellationToken).ConfigureAwait(false);
        return new BonusMonthDto(
            year,
            month,
            sheet?.FromDate ?? period.From,
            sheet?.ToDate ?? period.To,
            Manager,
            state.Pending,
            state.Changed,
            sheet is null ? null : ToDto(sheet));
    }

    /// <summary>Bảng theo trang (TH1, TH2), mỗi trang các nhóm theo thứ tự dòng; STT đánh lại từ 1 ở mỗi nhóm.</summary>
    internal static BonusSheetDto ToDto(BonusSheet sheet)
    {
        var ordered = sheet.Rows.OrderBy(r => r.SortOrder).ToList();
        var pages = Enum.GetValues<BonusPage>()
            .Select(page =>
            {
                var rows = ordered.Where(r => r.Page == page).ToList();
                var blocks = rows
                    .GroupBy(r => (r.GroupId, r.GroupName))
                    .Select(g => new BonusGroupBlockDto(g.Key.GroupId, g.Key.GroupName, [.. g.Select((r, i) => RowDto(r, i + 1))]))
                    .ToList();
                return new BonusPageDto(page, blocks, Summary(rows));
            })
            .ToList();
        return new BonusSheetDto(
            sheet.Id,
            sheet.Year,
            sheet.Month,
            sheet.FromDate,
            sheet.ToDate,
            sheet.Status,
            sheet.CreatedByName,
            sheet.CreatedAtUtc,
            sheet.BuiltByName,
            sheet.BuiltAtUtc,
            sheet.LockedByName,
            sheet.LockedAtUtc,
            sheet.UnlockedByName,
            sheet.UnlockedAtUtc,
            sheet.UnlockReason,
            pages);
    }

    private static BonusRowDto RowDto(BonusRow row, int number) => new(
        row.Id,
        number,
        row.UserId,
        row.FullName,
        row.DepartmentId,
        row.DepartmentName,
        row.EmployeeCode,
        row.FinanceCode,
        row.Rate,
        row.AutoRate,
        row.RateNote,
        row.ExcludedDays,
        row.AutoExcludedDays,
        row.ExcludedReason,
        row.Note,
        row.AutoNote,
        row.NoteEdited,
        row.FullPeriod,
        row.HiredOn,
        row.LeftOn,
        row.EditedByName,
        row.EditedAtUtc);

    /// <summary>Dòng tổng hợp: số người, số người theo mức hưởng (cao xuống thấp), có ngày không tính TNTT, mới vào làm, nghỉ việc.</summary>
    internal static BonusSummaryDto Summary(IReadOnlyCollection<BonusRow> rows) => new(
        rows.Count,
        [.. rows.GroupBy(r => r.Rate).OrderByDescending(g => g.Key).Select(g => new BonusRateCountDto(g.Key, g.Count()))],
        rows.Count(r => r.ExcludedDays > 0),
        rows.Sum(r => r.ExcludedDays),
        rows.Count(r => r.HiredOn is not null),
        rows.Count(r => r.LeftOn is not null));

    // ----- Dùng chung -----

    private async Task<Result<BonusMonthDto>> SaveMonthAsync(BonusSheet sheet, CancellationToken cancellationToken)
    {
        try
        {
            await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        }
        catch (ConflictException)
        {
            return Error.Conflict("bonus.conflict", "Bảng thu nhập tăng thêm vừa được người khác lập hoặc sửa: tải lại rồi làm lại.");
        }

        return await MonthDtoAsync(sheet.Year, sheet.Month, (sheet.FromDate, sheet.ToDate), sheet, cancellationToken).ConfigureAwait(false);
    }

    private async Task<int> StartDayAsync(CancellationToken cancellationToken) =>
        AttendanceSettings.Read(await settings.GetAllAsync(cancellationToken).ConfigureAwait(false)).PeriodStartDay;

    private async Task<Result<(DateOnly From, DateOnly To)>> PeriodAsync(int year, int month, CancellationToken cancellationToken)
    {
        var startDay = await StartDayAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            return AttendanceCalendar.Period(year, month, startDay);
        }
        catch (DomainException exception)
        {
            return Error.ValidationField("month", exception.Message);
        }
    }

    private async Task<Dictionary<Guid, string>> DepartmentNamesAsync(CancellationToken cancellationToken) =>
        (await departments.ListAsync(includeInactive: true, cancellationToken).ConfigureAwait(false)).ToDictionary(d => d.Id, d => d.Name);

    private static string NameOf(Dictionary<Guid, string> names, Guid departmentId) =>
        names.TryGetValue(departmentId, out var name) ? name : DeletedDepartmentName;

    private async Task<AttendanceActor> ActorAsync(CancellationToken cancellationToken)
    {
        var id = currentUser.UserId ?? throw new InvalidOperationException("Chưa đăng nhập.");
        var user = await users.GetByIdAsync(id, cancellationToken).ConfigureAwait(false);
        return new AttendanceActor(id, user?.FullName ?? currentUser.UserName ?? "Không rõ");
    }

    /// <summary>Lỗi khi sửa dòng: lỗi của từng ô gắn vào ô đó trên hộp sửa.</summary>
    private static Error RowError(string message) => message switch
    {
        BonusRow.RateNoteRequiredMessage => Error.ValidationField("rateNote", message),
        BonusRow.ExcludedReasonRequiredMessage => Error.ValidationField("excludedReason", message),
        _ when message.StartsWith("Mức hưởng", StringComparison.Ordinal) => Error.ValidationField("rate", message),
        _ when message.StartsWith("Lý do đổi mức hưởng", StringComparison.Ordinal) => Error.ValidationField("rateNote", message),
        _ when message.StartsWith("Số ngày không tính", StringComparison.Ordinal) => Error.ValidationField("excludedDays", message),
        _ when message.StartsWith("Lý do sửa số ngày", StringComparison.Ordinal) => Error.ValidationField("excludedReason", message),
        _ when message.StartsWith("Ghi chú", StringComparison.Ordinal) => Error.ValidationField("note", message),
        _ => Error.BusinessRule("bonus.invalid", message),
    };

    private static Error Locked() => Error.BusinessRule("bonus.locked", BonusSheet.LockedMessage);

    private static Error NotFoundSheet() => Error.NotFound("bonus.not_found", "Tháng này chưa lập bảng thu nhập tăng thêm.");

    private static Error Forbidden() =>
        Error.Forbidden("bonus.forbidden", "Chỉ Phòng Tổ chức cán bộ và Ban Giám đốc xem được thu nhập tăng thêm.");

    private static Error ManageOnly() => Error.Forbidden("bonus.manage_only", "Chỉ Phòng Tổ chức cán bộ lập, sửa được thu nhập tăng thêm.");
}
