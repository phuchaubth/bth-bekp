using System.Text;
using Consent.Application.Abstractions;
using Consent.Application.Common;
using Consent.Application.Settings;
using Consent.Domain.Authorization;
using Consent.Domain.Common;
using Consent.Domain.Personnel;
using Consent.Shared;

namespace Consent.Application.Personnel;

/// <summary>
/// Phòng Tổ chức cán bộ (quyết định 78): danh sách nhân viên với số phép năm (tạm tính, đã chốt, đã nghỉ, đang chờ, còn lại), sửa hồ sơ
/// nhân viên, chốt số phép năm; xuất Đơn xin nghỉ phép năm theo mẫu (mỗi người một trang tính, tên đơn vị lấy từ cấu hình hệ thống).
/// Giám đốc xem danh sách và xuất đơn (chỉ xem); mỗi nhân viên xuất được đơn của mình.
/// </summary>
public sealed class PersonnelService(
    IPersonnelRepository personnel,
    SettingsService settings,
    ILeaveFormWorkbookWriter workbook,
    IUnitOfWork unitOfWork,
    ICurrentUser currentUser,
    IClock clock)
{
    /// <summary>Số người tối đa của một lần xuất đơn.</summary>
    public const int MaxExportPeople = 100;

    private const int SheetNameMaxLength = 31;

    private bool Manages => currentUser.HasPermission(Permissions.LeaveManage);

    private bool CanView => Manages || currentUser.HasPermission(Permissions.LeaveDirector);

    private DateOnly Today => LeaveDtos.VietnamDate(clock.UtcNow);

    public async Task<Result<PagedResult<StaffLeaveRowDto>>> ListStaffAsync(StaffLeaveQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        if (!CanView)
        {
            return Forbidden();
        }

        var year = query.Year ?? Today.Year;
        if (!LeaveDtos.ValidYear(year))
        {
            return Error.ValidationField("year", "Năm không hợp lệ.");
        }

        var (page, pageSize) = Paging.Normalize(query.Page, query.PageSize);
        var text = string.IsNullOrWhiteSpace(query.Search) ? null : query.Search.Trim();
        var found = await personnel.SearchStaffAsync(new StaffSearch(text, query.DepartmentId, page, pageSize), cancellationToken)
            .ConfigureAwait(false);
        var rows = await RowsAsync(found.Items, year, cancellationToken).ConfigureAwait(false);
        return new PagedResult<StaffLeaveRowDto>(rows, found.Page, found.PageSize, found.TotalCount);
    }

    /// <summary>Phòng TCCB sửa hồ sơ nhân viên (tạo hồ sơ khi chưa có); trả lại dòng của năm <paramref name="year"/>.</summary>
    public async Task<Result<StaffLeaveRowDto>> UpdateProfileAsync(
        Guid userId, int? year, UpdateEmployeeProfileRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (!Manages)
        {
            return Error.Forbidden("leave.forbidden", "Phòng TCCB sửa hồ sơ nhân viên.");
        }

        var selected = year ?? Today.Year;
        if (!LeaveDtos.ValidYear(selected))
        {
            return Error.ValidationField("year", "Năm không hợp lệ.");
        }

        var member = (await personnel.ListStaffAsync([userId], cancellationToken).ConfigureAwait(false)).FirstOrDefault();
        if (member is null)
        {
            return NotFound();
        }

        if (EmployeeProfile.NormalizeCode(request.EmployeeCode) is { } code
            && await personnel.EmployeeCodeTakenAsync(code, userId, cancellationToken).ConfigureAwait(false))
        {
            return Error.ValidationField("employeeCode", $"Mã nhân viên {code} đã dùng cho người khác.");
        }

        var now = clock.UtcNow;
        var profile = await personnel.GetProfileAsync(userId, cancellationToken).ConfigureAwait(false);
        var created = profile is null;
        profile ??= EmployeeProfile.Create(userId, now);
        try
        {
            profile.Update(
                request.EmployeeCode,
                request.Position,
                request.JobTitle,
                request.HireDate,
                request.AnnualLeaveDays ?? EmployeeProfile.DefaultAnnualLeaveDays,
                request.LeaveTrack ?? LeaveTrack.Staff,
                Today,
                now);
        }
        catch (DomainException exception)
        {
            return LeaveDtos.FieldError(exception);
        }

        if (created)
        {
            personnel.Add(profile);
        }

        return await SaveAsync(member, selected, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Phòng TCCB chốt số phép năm của một người; không ghi số thì bỏ số đã chốt, dùng lại số tạm tính.</summary>
    public async Task<Result<StaffLeaveRowDto>> SetEntitlementAsync(
        Guid userId, int year, SetLeaveEntitlementRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (!Manages)
        {
            return Error.Forbidden("leave.forbidden", "Phòng TCCB chốt số phép năm.");
        }

        if (!LeaveDtos.ValidYear(year))
        {
            return Error.ValidationField("year", "Năm không hợp lệ.");
        }

        var member = (await personnel.ListStaffAsync([userId], cancellationToken).ConfigureAwait(false)).FirstOrDefault();
        if (member is null)
        {
            return NotFound();
        }

        var entitlement = await personnel.GetEntitlementAsync(userId, year, cancellationToken).ConfigureAwait(false);
        var now = clock.UtcNow;
        try
        {
            if (request.Days is not { } days)
            {
                if (entitlement is not null)
                {
                    personnel.Remove(entitlement);
                }
            }
            else if (entitlement is null)
            {
                personnel.Add(LeaveEntitlement.Create(userId, year, days, request.Note, now));
            }
            else
            {
                entitlement.Update(days, request.Note, now);
            }
        }
        catch (DomainException exception)
        {
            return LeaveDtos.FieldError(exception);
        }

        return await SaveAsync(member, year, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// Xuất Đơn xin nghỉ phép năm của các nhân viên: mỗi người một trang tính, mỗi đơn (trừ đơn đã hủy) một dòng, các ô ký ghi người
    /// quyết định và ngày. Phòng TCCB, Giám đốc xuất cho mọi người; nhân viên chỉ xuất đơn của mình.
    /// </summary>
    public async Task<Result<LeaveFormFile>> ExportFormsAsync(LeaveFormExportRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (currentUser.UserId is not { } me)
        {
            return Error.Unauthorized("auth.required", "Vui lòng đăng nhập.");
        }

        var year = request.Year ?? Today.Year;
        if (!LeaveDtos.ValidYear(year))
        {
            return Error.ValidationField("year", "Năm không hợp lệ.");
        }

        var ids = (request.UserIds ?? []).Distinct().ToList();
        if (ids.Count == 0)
        {
            return Error.ValidationField("userIds", "Chọn nhân viên cần xuất đơn.");
        }

        if (ids.Count > MaxExportPeople)
        {
            return Error.ValidationField("userIds", $"Mỗi lần xuất tối đa {MaxExportPeople} người.");
        }

        var own = ids is [var only] && only == me && currentUser.HasPermission(Permissions.LeaveRequest);
        if (!CanView && !own)
        {
            return Error.Forbidden("leave.forbidden", "Bạn chỉ xuất được đơn nghỉ phép của mình.");
        }

        var members = await personnel.ListStaffAsync(ids, cancellationToken).ConfigureAwait(false);
        if (members.Count != ids.Count)
        {
            return Error.ValidationField("userIds", "Có nhân viên không còn trong danh sách tài khoản.");
        }

        var profiles = (await personnel.ListProfilesAsync(ids, cancellationToken).ConfigureAwait(false)).ToDictionary(p => p.UserId);
        var entitlements = (await personnel.ListEntitlementsAsync(ids, year, cancellationToken).ConfigureAwait(false)).ToDictionary(e => e.UserId);
        var requests = (await personnel.ListRequestsAsync(ids, year, cancellationToken).ConfigureAwait(false)).ToLookup(r => r.UserId);
        var used = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var sheets = new List<LeaveFormSheet>();
        foreach (var member in members
            .OrderBy(m => m.DepartmentName ?? string.Empty, VietnameseComparer.Instance)
            .ThenBy(m => m.FullName, VietnameseComparer.Instance))
        {
            var profile = profiles.GetValueOrDefault(member.UserId);
            var balance = LeaveDtos.Balance(year, profile, entitlements.GetValueOrDefault(member.UserId), requests[member.UserId]);
            sheets.Add(new LeaveFormSheet(
                SheetName(profile?.EmployeeCode, member.FullName, used),
                member.FullName,
                profile?.EmployeeCode,
                profile?.Position ?? member.Title,
                profile?.JobTitle,
                profile?.HireDate,
                balance.Entitlement,
                member.DepartmentName,
                [.. requests[member.UserId]
                    .Where(r => r.Status != LeaveStatus.Cancelled)
                    .OrderBy(r => r.FromDate)
                    .ThenBy(r => r.CreatedAtUtc)
                    .Select(Row)]));
        }

        var hospital = await settings.ResolveHospitalAsync(cancellationToken).ConfigureAwait(false);
        var content = workbook.Write(new LeaveFormDocument(hospital.ParentAgency, hospital.Name, year, sheets));
        var suffix = members.Count == 1 ? "-" + FileNamePart(profiles.GetValueOrDefault(members[0].UserId)?.EmployeeCode ?? members[0].UserName) : string.Empty;
        return new LeaveFormFile(
            content, "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet", $"don-nghi-phep-{year}{suffix}.xlsx");
    }

    /// <summary>Một đơn thành một dòng của mẫu: ô ký ghi quyết định (nếu cột không tự nói lên), người quyết định và ngày.</summary>
    internal static LeaveFormRow Row(LeaveRequest r)
    {
        static string? Sign(LeaveEntry? entry, bool withDecision) => entry is null
            ? null
            : (withDecision ? LeaveLabels.Decision(entry.Step!.Value, entry.Kind == LeaveEntryKind.Approved) + "\n" : string.Empty)
                + $"{entry.ActorName}\n{LeaveDtos.Date(LeaveDtos.VietnamDate(entry.AtUtc))}";

        var department = r.DecisionAt(LeaveStep.Department);
        var notes = r.Entries
            .Where(e => e.Kind == LeaveEntryKind.Declined && e.Step is not null && e.Note is not null)
            .OrderBy(e => e.AtUtc)
            .Select(e => $"{LeaveLabels.Step(e.Step!.Value)}: {e.Note}")
            .ToList();
        if (r.IsPending)
        {
            notes.Add(LeaveLabels.Status(r.Status));
        }

        return new LeaveFormRow(
            r.RequestedOn,
            r.FromDate,
            r.ToDate,
            r.Days,
            r.Reason,
            r.FullName,
            department?.Kind == LeaveEntryKind.Approved ? Sign(department, withDecision: false) : null,
            department?.Kind == LeaveEntryKind.Declined ? Sign(department, withDecision: false) : null,
            Sign(r.DecisionAt(LeaveStep.Nursing), withDecision: true),
            Sign(r.DecisionAt(LeaveStep.Hr), withDecision: true),
            Sign(r.DecisionAt(LeaveStep.Director), withDecision: true),
            notes.Count == 0 ? null : string.Join("\n", notes));
    }

    /// <summary>Tên trang tính: mã nhân viên và họ tên, bỏ ký tự Excel không nhận, tối đa 31 ký tự, không trùng.</summary>
    public static string SheetName(string? employeeCode, string fullName, ISet<string> used)
    {
        var raw = employeeCode is null ? fullName : $"{employeeCode} {fullName}";
        var cleaned = new string([.. raw.Select(c => c is '[' or ']' or ':' or '*' or '?' or '/' or '\\' || char.IsControl(c) ? ' ' : c)]).Trim().Trim('\'');
        var name = cleaned.Length == 0 ? "Nhân viên" : cleaned;
        var candidate = name.Length <= SheetNameMaxLength ? name : name[..SheetNameMaxLength].TrimEnd();
        for (var n = 2; !used.Add(candidate); n++)
        {
            var tail = $" ({n})";
            candidate = (name.Length + tail.Length <= SheetNameMaxLength ? name : name[..(SheetNameMaxLength - tail.Length)].TrimEnd()) + tail;
        }

        return candidate;
    }

    private static string FileNamePart(string value)
    {
        var builder = new StringBuilder();
        foreach (var c in value.ToLowerInvariant())
        {
            builder.Append(c is (>= 'a' and <= 'z') or (>= '0' and <= '9') or '.' or '_' or '-' ? c : '-');
        }

        return builder.ToString().Trim('-', '.');
    }

    private async Task<Result<StaffLeaveRowDto>> SaveAsync(StaffMember member, int year, CancellationToken cancellationToken)
    {
        try
        {
            await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        }
        catch (ConflictException)
        {
            return Error.Conflict("leave.profile_conflict", "Mã nhân viên vừa được dùng cho người khác hoặc hồ sơ vừa được sửa: tải lại rồi thử lại.");
        }

        return (await RowsAsync([member], year, cancellationToken).ConfigureAwait(false))[0];
    }

    private async Task<IReadOnlyList<StaffLeaveRowDto>> RowsAsync(IReadOnlyList<StaffMember> members, int year, CancellationToken cancellationToken)
    {
        var ids = members.Select(m => m.UserId).ToList();
        var profiles = (await personnel.ListProfilesAsync(ids, cancellationToken).ConfigureAwait(false)).ToDictionary(p => p.UserId);
        var entitlements = (await personnel.ListEntitlementsAsync(ids, year, cancellationToken).ConfigureAwait(false)).ToDictionary(e => e.UserId);
        var requests = (await personnel.ListRequestsAsync(ids, year, cancellationToken).ConfigureAwait(false)).ToLookup(r => r.UserId);
        return
        [
            .. members.Select(m =>
            {
                var profile = profiles.GetValueOrDefault(m.UserId);
                return new StaffLeaveRowDto(
                    LeaveDtos.Profile(m, profile),
                    LeaveDtos.Balance(year, profile, entitlements.GetValueOrDefault(m.UserId), requests[m.UserId]));
            }),
        ];
    }

    private static Error Forbidden() => Error.Forbidden("leave.forbidden", "Phòng TCCB hoặc Giám đốc xem danh sách phép năm.");

    private static Error NotFound() => Error.NotFound("leave.staff_not_found", "Không tìm thấy tài khoản nhân viên.");
}
