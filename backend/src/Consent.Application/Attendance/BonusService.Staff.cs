using System.Globalization;
using Consent.Application.Abstractions;
using Consent.Application.Common;
using Consent.Application.Equipment;
using Consent.Domain.Attendance;
using Consent.Domain.Common;
using Consent.Domain.Personnel;
using Consent.Shared;

namespace Consent.Application.Attendance;

/// <summary>
/// Phần thu nhập tăng thêm của hồ sơ nhân viên (thẻ Nhân viên): Mã TCKT, mức hưởng mặc định, ngày nghỉ việc, nhóm riêng; nhập Mã TCKT từ
/// file Excel hai cột Mã nhân viên, Mã TCKT.
/// </summary>
public sealed partial class BonusService
{
    /// <summary>File nhập Mã TCKT tối đa 1 MB.</summary>
    public const int MaxImportBytes = 1024 * 1024;

    /// <summary>Số dòng tối đa mỗi file nhập Mã TCKT.</summary>
    public const int MaxImportRows = 5000;

    /// <summary>Số lỗi trả về tối đa mỗi lần kiểm tra file.</summary>
    public const int MaxImportErrors = 300;

    private const int HeaderSearchRows = 10;

    private const string EmployeeCodeHeader = "mã nhân viên";

    private const string FinanceCodeHeader = "mã tckt";

    private static readonly CultureInfo Vietnamese = CultureInfo.GetCultureInfo("vi-VN");

    /// <summary>Nhân viên (kể cả tài khoản ngưng sử dụng) theo khoa/phòng chính rồi họ tên; người chưa có khoa/phòng chính ở cuối.</summary>
    public async Task<Result<IReadOnlyList<BonusStaffDto>>> ListStaffAsync(CancellationToken cancellationToken)
    {
        if (!CanView)
        {
            return Forbidden();
        }

        var staff = await bonus.ListStaffAsync(cancellationToken).ConfigureAwait(false);
        var names = await DepartmentNamesAsync(cancellationToken).ConfigureAwait(false);
        var groups = (await bonus.ListGroupsAsync(cancellationToken).ConfigureAwait(false)).ToDictionary(g => g.Id, g => g.Name);
        return Result.Success<IReadOnlyList<BonusStaffDto>>([.. staff
            .Select(s => StaffDto(s, names, groups))
            .OrderBy(s => s.DepartmentName is null ? 1 : 0)
            .ThenBy(s => s.DepartmentName, VietnameseComparer.Instance)
            .ThenBy(s => s.FullName, VietnameseComparer.Instance)]);
    }

    /// <summary>
    /// Sửa phần thu nhập tăng thêm của hồ sơ; chưa có hồ sơ thì tạo (như khi sửa hồ sơ phép năm). Mã TCKT không trùng hồ sơ khác; ngày nghỉ
    /// việc sau ngày vào làm.
    /// </summary>
    public async Task<Result<BonusStaffDto>> UpdateStaffAsync(Guid userId, BonusStaffUpdateRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (!Manager)
        {
            return ManageOnly();
        }

        var person = await bonus.GetStaffAsync(userId, cancellationToken).ConfigureAwait(false);
        if (person is null)
        {
            return Error.NotFound("bonus.staff.not_found", "Không tìm thấy nhân viên.");
        }

        var groups = (await bonus.ListGroupsAsync(cancellationToken).ConfigureAwait(false)).ToDictionary(g => g.Id, g => g.Name);
        if (request.BonusGroupId is { } groupId && !groups.ContainsKey(groupId))
        {
            return Error.ValidationField("bonusGroupId", "Không tìm thấy nhóm đã chọn.");
        }

        string? code;
        try
        {
            code = EmployeeProfile.FinanceCodeOf(request.FinanceCode);
        }
        catch (DomainException exception)
        {
            return Error.ValidationField("financeCode", exception.Message);
        }

        if (code is not null
            && (await bonus.ListFinanceCodeOwnersAsync([code], cancellationToken).ConfigureAwait(false)).FirstOrDefault(o => o.UserId != userId) is { } owner)
        {
            return Error.ValidationField("financeCode", $"Mã TCKT {code} đang là của {owner.FullName}.");
        }

        var now = clock.UtcNow;
        var profile = await personnel.GetProfileAsync(userId, cancellationToken).ConfigureAwait(false);
        var created = profile is null;
        profile ??= EmployeeProfile.Create(userId, now);
        try
        {
            profile.UpdateBonus(code, request.BonusRate, request.TerminationDate, request.BonusGroupId, Today, now);
        }
        catch (DomainException exception)
        {
            return StaffError(exception.Message);
        }

        if (created)
        {
            // Chỉ thêm hồ sơ mới khi dữ liệu hợp lệ.
            personnel.Add(profile);
        }

        try
        {
            await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        }
        catch (ConflictException)
        {
            return Error.Conflict(
                "bonus.staff.conflict", "Hồ sơ vừa được người khác sửa hoặc Mã TCKT vừa được dùng cho người khác: tải lại rồi làm lại.");
        }

        var names = await DepartmentNamesAsync(cancellationToken).ConfigureAwait(false);
        var saved = person with
        {
            EmployeeCode = profile.EmployeeCode,
            HireDate = profile.HireDate,
            FinanceCode = profile.FinanceCode,
            BonusRate = profile.BonusRate,
            TerminationDate = profile.TerminationDate,
            BonusGroupId = profile.BonusGroupId,
        };
        return StaffDto(saved, names, groups);
    }

    /// <summary>
    /// Nhập Mã TCKT từ file Excel (trang đầu, dòng tiêu đề trong 10 dòng đầu có cột "Mã nhân viên" và "Mã TCKT"): mỗi dòng ghi Mã TCKT cho
    /// hồ sơ có mã nhân viên đó. Mã trùng trong file, mã nhân viên không có, Mã TCKT đang là của người khác là lỗi của dòng. Có lỗi hoặc
    /// chưa bấm nhập (<see cref="BonusFinanceImportRequest.Commit"/>) thì không lưu gì; nhập thì lưu tất cả hoặc không.
    /// </summary>
    public async Task<Result<BonusFinanceImportResultDto>> ImportFinanceCodesAsync(
        BonusFinanceImportRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (!Manager)
        {
            return ManageOnly();
        }

        var bytes = Decode(request.ContentBase64);
        if (bytes is null)
        {
            return Error.ValidationField("file", "Chọn file Excel (.xlsx) để nhập.");
        }

        if (bytes.Length > MaxImportBytes)
        {
            return Error.ValidationField("file", "File quá 1 MB; hãy chia thành nhiều file nhỏ hơn.");
        }

        TabularSheet sheet;
        try
        {
            sheet = reader.ReadXlsx(bytes, null, MaxImportRows + HeaderSearchRows);
        }
        catch (TabularFileException exception)
        {
            return Error.ValidationField("file", exception.Message);
        }

        if (FindHeader(sheet) is not { } header)
        {
            return Error.ValidationField(
                "file", "Không thấy dòng tiêu đề có cột \"Mã nhân viên\" và \"Mã TCKT\" ở 10 dòng đầu của trang đầu tiên.");
        }

        var rows = sheet.Rows.Skip(header.Index + 1).Where(r => !r.IsEmpty).ToList();
        if (rows.Count == 0)
        {
            return Error.ValidationField("file", "File không có dòng nào dưới dòng tiêu đề.");
        }

        if (rows.Count > MaxImportRows)
        {
            return Error.ValidationField(
                "file",
                $"File có {rows.Count.ToString("N0", Vietnamese)} dòng; mỗi lần nhập tối đa {MaxImportRows.ToString("N0", Vietnamese)} dòng.");
        }

        var staff = (await bonus.ListStaffAsync(cancellationToken).ConfigureAwait(false))
            .Where(s => s.EmployeeCode is not null)
            .ToDictionary(s => s.EmployeeCode!, StringComparer.Ordinal);
        var errors = new List<BonusFinanceImportErrorDto>();
        var plans = new List<FinancePlan>();
        var employeeRows = new Dictionary<string, int>(StringComparer.Ordinal);
        var financeRows = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (var row in rows)
        {
            if (PlanFinance(row, header, staff, employeeRows, financeRows, errors) is { } plan)
            {
                plans.Add(plan);
            }
        }

        var owners = await bonus.ListFinanceCodeOwnersAsync([.. plans.Select(p => p.FinanceCode)], cancellationToken).ConfigureAwait(false);
        foreach (var owner in owners)
        {
            if (plans.Find(p => p.FinanceCode == owner.FinanceCode) is { } plan && plan.Person.UserId != owner.UserId)
            {
                errors.Add(new BonusFinanceImportErrorDto(
                    plan.Row, $"Mã TCKT {owner.FinanceCode} đang là của {owner.FullName}: đổi Mã TCKT của người đó trước rồi nhập lại."));
            }
        }

        var failed = errors.Select(e => e.Row).ToHashSet();
        plans.RemoveAll(p => failed.Contains(p.Row));
        var result = plans
            .Select(p => new BonusFinanceImportRowDto(p.Row, p.Person.EmployeeCode!, p.Person.FullName, p.Person.FinanceCode, p.FinanceCode))
            .ToList();
        if (errors.Count > 0 || !request.Commit)
        {
            return new BonusFinanceImportResultDto(false, rows.Count, LimitErrors(errors), result);
        }

        var profiles = (await bonus.ListProfilesForUpdateAsync([.. plans.Select(p => p.Person.UserId)], cancellationToken).ConfigureAwait(false))
            .ToDictionary(p => p.UserId);
        var now = clock.UtcNow;
        foreach (var plan in plans)
        {
            if (!profiles.TryGetValue(plan.Person.UserId, out var profile))
            {
                return Error.Conflict(
                    "bonus.finance.conflict", $"Dòng {plan.Row}: hồ sơ vừa đổi ở nơi khác; chưa mã nào được nhập. Hãy kiểm tra lại file.");
            }

            profile.SetFinanceCode(plan.FinanceCode, now);
        }

        try
        {
            await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        }
        catch (ConflictException)
        {
            return Error.Conflict(
                "bonus.finance.conflict", "Có Mã TCKT vừa được dùng cùng lúc ở nơi khác; chưa mã nào được nhập. Hãy bấm nhập lại.");
        }

        return new BonusFinanceImportResultDto(true, rows.Count, [], result);
    }

    /// <summary>Một dòng hợp lệ của file: số dòng, nhân viên, Mã TCKT mới.</summary>
    private sealed record FinancePlan(int Row, BonusStaff Person, string FinanceCode);

    /// <summary>Dòng tiêu đề: số thứ tự trong các dòng đã đọc, cột Mã nhân viên, cột Mã TCKT.</summary>
    private sealed record FinanceHeader(int Index, int EmployeeColumn, int FinanceColumn);

    private static FinancePlan? PlanFinance(
        TabularSheetRow row,
        FinanceHeader header,
        Dictionary<string, BonusStaff> staff,
        Dictionary<string, int> employeeRows,
        Dictionary<string, int> financeRows,
        List<BonusFinanceImportErrorDto> errors)
    {
        var employee = EmployeeProfile.NormalizeCode(AssetSheet.Text(Cell(row, header.EmployeeColumn), multiline: false));
        string? finance;
        try
        {
            finance = EmployeeProfile.FinanceCodeOf(AssetSheet.Text(Cell(row, header.FinanceColumn), multiline: false));
        }
        catch (DomainException exception)
        {
            errors.Add(new BonusFinanceImportErrorDto(row.Number, exception.Message));
            return null;
        }

        string? message = null;
        BonusStaff? person = null;
        if (employee is null)
        {
            message = "Thiếu mã nhân viên.";
        }
        else if (finance is null)
        {
            message = "Thiếu Mã TCKT.";
        }
        else if (employeeRows.TryGetValue(employee, out var firstEmployee))
        {
            message = $"Mã nhân viên {employee} trùng với dòng {firstEmployee}.";
        }
        else if (financeRows.TryGetValue(finance, out var firstFinance))
        {
            message = $"Mã TCKT {finance} trùng với dòng {firstFinance}.";
        }
        else if (!staff.TryGetValue(employee, out person))
        {
            message = $"Không có nhân viên nào có mã nhân viên {employee} (mã nhân viên ghi ở hồ sơ phép năm).";
        }

        if (employee is not null)
        {
            employeeRows.TryAdd(employee, row.Number);
        }

        if (finance is not null)
        {
            financeRows.TryAdd(finance, row.Number);
        }

        if (message is not null || person is null)
        {
            errors.Add(new BonusFinanceImportErrorDto(row.Number, message ?? "Dòng không hợp lệ."));
            return null;
        }

        return new FinancePlan(row.Number, person, finance!);
    }

    /// <summary>Dòng đầu tiên (trong 10 dòng đầu) có cả cột Mã nhân viên và Mã TCKT; cột lặp tên thì lấy cột đầu.</summary>
    private static FinanceHeader? FindHeader(TabularSheet sheet)
    {
        for (var i = 0; i < Math.Min(HeaderSearchRows, sheet.Rows.Count); i++)
        {
            int? employee = null;
            int? finance = null;
            var cells = sheet.Rows[i].Cells;
            for (var c = 0; c < cells.Count; c++)
            {
                var key = AssetSheet.Normalize(cells[c] as string);
                if (key == EmployeeCodeHeader)
                {
                    employee ??= c;
                }
                else if (key == FinanceCodeHeader)
                {
                    finance ??= c;
                }
            }

            if (employee is { } e && finance is { } f)
            {
                return new FinanceHeader(i, e, f);
            }
        }

        return null;
    }

    private static object? Cell(TabularSheetRow row, int column) => column < row.Cells.Count ? row.Cells[column] : null;

    private static List<BonusFinanceImportErrorDto> LimitErrors(List<BonusFinanceImportErrorDto> errors)
    {
        var sorted = errors.OrderBy(e => e.Row).ToList();
        if (sorted.Count <= MaxImportErrors)
        {
            return sorted;
        }

        var shown = sorted.Take(MaxImportErrors).ToList();
        shown.Add(new BonusFinanceImportErrorDto(
            sorted[MaxImportErrors].Row,
            $"Còn {(sorted.Count - MaxImportErrors).ToString("N0", Vietnamese)} lỗi khác; sửa các lỗi trên rồi kiểm tra lại."));
        return shown;
    }

    private static byte[]? Decode(string? base64)
    {
        if (string.IsNullOrWhiteSpace(base64))
        {
            return null;
        }

        var comma = base64.StartsWith("data:", StringComparison.OrdinalIgnoreCase) ? base64.IndexOf(',', StringComparison.Ordinal) : -1;
        var payload = (comma >= 0 ? base64[(comma + 1)..] : base64).Trim();
        if (payload.Length > (MaxImportBytes * 4 / 3) + 8)
        {
            // Lớn hơn giới hạn: trả về mảng vượt cỡ để báo "File quá 1 MB" mà không phải giải mã.
            return new byte[MaxImportBytes + 1];
        }

        var buffer = new byte[(payload.Length * 3 / 4) + 3];
        return Convert.TryFromBase64String(payload, buffer, out var written) && written > 0 ? buffer[..written] : null;
    }

    private static BonusStaffDto StaffDto(BonusStaff staff, Dictionary<Guid, string> names, Dictionary<Guid, string> groups) => new(
        staff.UserId,
        staff.FullName,
        staff.Title,
        staff.DepartmentId,
        staff.DepartmentId is { } id ? NameOf(names, id) : null,
        staff.IsActive,
        staff.EmployeeCode,
        staff.HireDate,
        staff.FinanceCode,
        staff.BonusRate ?? IncomeBonus.DefaultRate,
        staff.TerminationDate,
        staff.BonusGroupId,
        staff.BonusGroupId is { } groupId && groups.TryGetValue(groupId, out var groupName) ? groupName : null);

    /// <summary>Lỗi kiểm tra phần thu nhập tăng thêm của hồ sơ gắn vào ô tương ứng.</summary>
    private static Error StaffError(string message) => message switch
    {
        EmployeeProfile.FinanceCodeInvalidMessage => Error.ValidationField("financeCode", message),
        EmployeeProfile.TerminationBeforeHireMessage => Error.ValidationField("terminationDate", message),
        _ when message.StartsWith("Mức hưởng", StringComparison.Ordinal) => Error.ValidationField("bonusRate", message),
        _ when message.StartsWith("Ngày nghỉ việc", StringComparison.Ordinal) => Error.ValidationField("terminationDate", message),
        _ when message.StartsWith("Nhóm", StringComparison.Ordinal) => Error.ValidationField("bonusGroupId", message),
        _ => Error.BusinessRule("bonus.staff.invalid", message),
    };
}
