using System.Globalization;
using System.Runtime.CompilerServices;
using Consent.Application.Abstractions;
using Consent.Application.Common;
using Consent.Application.ConsentForms;
using Consent.Domain.Attendance;
using Consent.Domain.Exports;
using Consent.Shared;

namespace Consent.Application.Attendance;

/// <summary>
/// Lịch trực toàn viện (quyết định 81c): Phòng KHTH xem theo ngày các lịch đã duyệt của tháng (lịch toàn viện có tên trước, rồi các
/// khoa/phòng), in PDF để Giám đốc ký, xuất Excel; in PDF một lịch (người xem được lịch đó).
/// </summary>
public sealed partial class DutyRosterService
{
    private static readonly string[] WeekdayNames = ["Chủ nhật", "Thứ Hai", "Thứ Ba", "Thứ Tư", "Thứ Năm", "Thứ Sáu", "Thứ Bảy"];

    private static readonly IReadOnlyList<TabularColumn> HospitalColumns =
    [
        new("Ngày", TabularCellKind.Date, 12),
        new("Thứ", Width: 10),
        new("Lịch trực", Width: 30),
        new("Họ và tên", Width: 28),
        new("Chức danh", Width: 18),
        new("Khoa/phòng", Width: 28),
        new("Ký hiệu", Width: 9),
        new("Loại", Width: 10),
    ];

    /// <summary>Lịch trực toàn viện của tháng (Phòng KHTH): các lịch đã duyệt theo ngày, các lịch chưa duyệt (chưa có trong lịch).</summary>
    public async Task<Result<DutyHospitalDto>> GetHospitalAsync(int year, int month, CancellationToken cancellationToken)
    {
        var view = await HospitalViewAsync(year, month, cancellationToken).ConfigureAwait(false);
        return view.IsFailure ? view.Error! : view.Value.Dto;
    }

    /// <summary>In lịch trực toàn viện của tháng (PDF, A4 dọc) để Giám đốc ký: mỗi ngày mỗi lịch một dòng, người trực, người nghỉ bù.</summary>
    public async Task<Result<DutyFile>> HospitalPdfAsync(int year, int month, CancellationToken cancellationToken)
    {
        var view = await HospitalViewAsync(year, month, cancellationToken).ConfigureAwait(false);
        if (view.IsFailure)
        {
            return view.Error!;
        }

        var dto = view.Value.Dto;
        var rows = new List<DutyRosterDocumentRow>();
        foreach (var day in dto.Days)
        {
            var off = day.Kind != AttendanceDayKind.Weekday;
            if (day.Groups.Count == 0)
            {
                rows.Add(new DutyRosterDocumentRow(DayText(day.Date), Weekday(day.Date), off, string.Empty, string.Empty, string.Empty));
                continue;
            }

            rows.AddRange(day.Groups.Select(g =>
                new DutyRosterDocumentRow(DayText(day.Date), Weekday(day.Date), off, g.Name, People(g.Duty), People(g.Rest))));
        }

        var document = await DocumentAsync(
                $"LỊCH TRỰC TOÀN VIỆN THÁNG {month:D2}/{year}",
                $"Gồm {dto.ApprovedCount} lịch trực đã được Phòng Kế hoạch tổng hợp duyệt",
                statusText: null,
                showGroup: true,
                rows,
                approvalText: null,
                ["PHÒNG KẾ HOẠCH TỔNG HỢP", "GIÁM ĐỐC"],
                cancellationToken)
            .ConfigureAwait(false);
        return new DutyFile(pdf.Render(document), "application/pdf", $"lich-truc-toan-vien-{year}-{month:D2}.pdf");
    }

    /// <summary>Xuất lịch trực toàn viện của tháng ra Excel: mỗi người mỗi ngày một dòng (lọc, sắp xếp được).</summary>
    public async Task<Result<DutyFile>> HospitalExcelAsync(int year, int month, CancellationToken cancellationToken)
    {
        var view = await HospitalViewAsync(year, month, cancellationToken).ConfigureAwait(false);
        if (view.IsFailure)
        {
            return view.Error!;
        }

        var (dto, departmentsOfPeople) = view.Value;
        var writer = writers.First(w => w.Format == ExportFormat.Xlsx);
        var data = new TabularData(
            "Lịch trực toàn viện",
            HospitalColumns,
            HospitalRows(dto, departmentsOfPeople),
            [
                new("Tháng", $"{month:D2}/{year}"),
                new("Lịch đã duyệt", dto.ApprovedCount.ToString(CultureInfo.InvariantCulture)),
                new(
                    "Lịch chưa duyệt (không có trong file)",
                    dto.Pending.Count == 0 ? "Không có" : string.Join("; ", dto.Pending.Select(p => $"{p.Name} ({StatusName(p.Status)})"))),
                new("Người xuất", await PrintedTextAsync(cancellationToken).ConfigureAwait(false)),
            ]);
        using var stream = new MemoryStream();
        await writer.WriteAsync(data, stream, cancellationToken).ConfigureAwait(false);
        return new DutyFile(stream.ToArray(), writer.ContentType, $"lich-truc-toan-vien-{year}-{month:D2}.{writer.FileExtension}");
    }

    /// <summary>
    /// In một lịch trực (PDF, A4 dọc), người xem được lịch đó: mỗi ngày một dòng, người trực, người nghỉ bù; lịch chưa duyệt in chữ đỏ
    /// "chưa duyệt".
    /// </summary>
    public async Task<Result<DutyFile>> RosterPdfAsync(Guid id, CancellationToken cancellationToken)
    {
        var roster = await rosters.GetAsync(id, cancellationToken).ConfigureAwait(false);
        if (roster is null || !Sees(roster))
        {
            return NotFoundRoster();
        }

        var names = await DepartmentNamesAsync(cancellationToken).ConfigureAwait(false);
        var calendar = await CalendarAsync(roster.FromDate, roster.ToDate, cancellationToken).ConfigureAwait(false);
        var catalog = new AttendanceSymbolCatalog(await attendance.ListSymbolsAsync(cancellationToken).ConfigureAwait(false));
        var staff = (await attendance.ListStaffAsync(roster.MemberIds, cancellationToken).ConfigureAwait(false)).ToDictionary(s => s.UserId);
        var groups = DayGroups(roster, catalog, staff);
        var showRest = groups.Values.Any(g => g.Rest.Count > 0);
        var rows = AttendanceCalendar.Days(roster.FromDate, roster.ToDate)
            .Select(d =>
            {
                var group = groups.GetValueOrDefault(d);
                return new DutyRosterDocumentRow(
                    DayText(d),
                    Weekday(d),
                    calendar.DayKind(d) != AttendanceDayKind.Weekday,
                    null,
                    group is null ? string.Empty : People(group.Duty),
                    group is null ? null : People(group.Rest));
            })
            .ToList();
        var department = roster.Kind == DutyRosterKind.Department;
        var name = RosterName(roster.Kind, roster.DepartmentId, roster.Title, names);
        var statusText = roster.Status switch
        {
            DutyRosterStatus.Approved => null,
            DutyRosterStatus.Submitted => "ĐÃ GỬI – CHỜ PHÒNG KẾ HOẠCH TỔNG HỢP DUYỆT",
            _ => "BẢN NHÁP – CHƯA DUYỆT",
        };
        var approvalText = roster is { Status: DutyRosterStatus.Approved, ApprovedAtUtc: { } approvedAt }
            ? $"Phòng Kế hoạch tổng hợp duyệt lúc {Clock(approvedAt)}: {roster.ApprovedByName}."
            : null;
        var document = await DocumentAsync(
                $"LỊCH TRỰC THÁNG {roster.Month:D2}/{roster.Year}",
                department ? $"Khoa/phòng: {name}" : name,
                statusText,
                showGroup: false,
                rows,
                approvalText,
                department ? ["NGƯỜI LẬP LỊCH", "TRƯỞNG KHOA/PHÒNG", "PHÒNG KẾ HOẠCH TỔNG HỢP"] : ["PHÒNG KẾ HOẠCH TỔNG HỢP", "GIÁM ĐỐC"],
                cancellationToken)
            .ConfigureAwait(false);
        if (!showRest)
        {
            document = document with { ShowRest = false };
        }

        return new DutyFile(pdf.Render(document), "application/pdf", $"lich-truc-{roster.Year}-{roster.Month:D2}.pdf");
    }

    // ----- Dựng lịch trực toàn viện -----

    private sealed record DayGroup(IReadOnlyList<DutyPersonDto> Duty, IReadOnlyList<DutyPersonDto> Rest);

    private sealed record HospitalView(DutyHospitalDto Dto, IReadOnlyDictionary<Guid, string?> DepartmentsOfPeople);

    private async Task<Result<HospitalView>> HospitalViewAsync(int year, int month, CancellationToken cancellationToken)
    {
        if (!Approver)
        {
            return Forbidden();
        }

        var range = MonthOf(year, month);
        if (range.IsFailure)
        {
            return range.Error!;
        }

        var (from, to) = range.Value;
        var names = await DepartmentNamesAsync(cancellationToken).ConfigureAwait(false);
        var calendar = await CalendarAsync(from, to, cancellationToken).ConfigureAwait(false);
        var catalog = new AttendanceSymbolCatalog(await attendance.ListSymbolsAsync(cancellationToken).ConfigureAwait(false));
        var approved = (await rosters.ListApprovedAsync(year, month, cancellationToken).ConfigureAwait(false))
            .Select(r => (Roster: r, Name: RosterName(r.Kind, r.DepartmentId, r.Title, names)))
            .OrderBy(r => r.Roster.Kind == DutyRosterKind.Hospital ? 0 : 1)
            .ThenBy(r => r.Name, VietnameseComparer.Instance)
            .ToList();
        var staff = (await attendance.ListStaffAsync([.. approved.SelectMany(r => r.Roster.MemberIds).Distinct()], cancellationToken)
                .ConfigureAwait(false))
            .ToDictionary(s => s.UserId);
        var grouped = approved.Select(r => (r.Roster, r.Name, Days: DayGroups(r.Roster, catalog, staff))).ToList();
        var days = AttendanceCalendar.Days(from, to)
            .Select(d => new DutyHospitalDayDto(
                d,
                calendar.DayKind(d),
                [
                    .. grouped
                        .Where(g => g.Days.ContainsKey(d))
                        .Select(g => new DutyHospitalGroupDto(g.Roster.Id, g.Roster.Kind, g.Name, g.Days[d].Duty, g.Days[d].Rest)),
                ]))
            .ToList();
        var pending = (await rosters.ListAsync(year, month, cancellationToken).ConfigureAwait(false))
            .Where(s => s.Status != DutyRosterStatus.Approved)
            .Select(s => new DutyPendingRosterDto(s.Id, s.Kind, RosterName(s.Kind, s.DepartmentId, s.Title, names), s.Status))
            .OrderBy(p => p.Kind == DutyRosterKind.Hospital ? 0 : 1)
            .ThenBy(p => p.Name, VietnameseComparer.Instance)
            .ToList();
        var departmentsOfPeople = staff.Values.ToDictionary(
            s => s.UserId, s => s.DepartmentId is { } d ? names.GetValueOrDefault(d) : null);
        return new HospitalView(new DutyHospitalDto(year, month, from, to, approved.Count, days, pending), departmentsOfPeople);
    }

    /// <summary>Ô của lịch theo ngày: người trực (ký hiệu trực), người nghỉ bù, theo thứ tự trên lịch; ngày không có ai không có trong kết quả.</summary>
    private static Dictionary<DateOnly, DayGroup> DayGroups(
        DutyRoster roster, AttendanceSymbolCatalog catalog, IReadOnlyDictionary<Guid, AttendanceStaff> staff)
    {
        var order = roster.MemberIds.Select((id, index) => (id, index)).ToDictionary(x => x.id, x => x.index);
        return roster.Entries
            .Where(e => order.ContainsKey(e.UserId))
            .GroupBy(e => e.Date)
            .ToDictionary(
                g => g.Key,
                g =>
                {
                    var people = g.OrderBy(e => order[e.UserId])
                        .Select(e => (IsRest: catalog.Find(e.Code)?.Category == AttendanceCategory.CompensatoryRest, Person: Person(e, staff)))
                        .ToList();
                    return new DayGroup([.. people.Where(p => !p.IsRest).Select(p => p.Person)], [.. people.Where(p => p.IsRest).Select(p => p.Person)]);
                });
    }

    private static DutyPersonDto Person(DutyRosterEntry entry, IReadOnlyDictionary<Guid, AttendanceStaff> staff)
    {
        var person = staff.GetValueOrDefault(entry.UserId);
        return new DutyPersonDto(entry.UserId, person?.FullName ?? DeletedAccount, person?.Title, entry.Code);
    }

    private static async IAsyncEnumerable<IReadOnlyList<object?>> HospitalRows(
        DutyHospitalDto dto, IReadOnlyDictionary<Guid, string?> departmentsOfPeople, [EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        await Task.CompletedTask.ConfigureAwait(false);
        foreach (var day in dto.Days)
        {
            foreach (var group in day.Groups)
            {
                foreach (var (person, kind) in group.Duty.Select(p => (p, "Trực")).Concat(group.Rest.Select(p => (p, "Nghỉ bù"))))
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    yield return
                    [
                        day.Date,
                        Weekday(day.Date),
                        group.Name,
                        person.FullName,
                        person.Title,
                        departmentsOfPeople.GetValueOrDefault(person.UserId),
                        person.Code,
                        kind,
                    ];
                }
            }
        }
    }

    private async Task<DutyRosterDocument> DocumentAsync(
        string title,
        string subtitle,
        string? statusText,
        bool showGroup,
        IReadOnlyList<DutyRosterDocumentRow> rows,
        string? approvalText,
        IReadOnlyList<string> signers,
        CancellationToken cancellationToken)
    {
        var info = await hospital.ResolveHospitalAsync(cancellationToken).ConfigureAwait(false);
        var logo = await hospital.ResolveLogoAsync(cancellationToken).ConfigureAwait(false);
        return new DutyRosterDocument(
            info.ParentAgency,
            info.Name,
            logo,
            title,
            subtitle,
            statusText,
            showGroup,
            ShowRest: true,
            rows,
            approvalText,
            signers,
            await PrintedTextAsync(cancellationToken).ConfigureAwait(false));
    }

    private async Task<string> PrintedTextAsync(CancellationToken cancellationToken)
    {
        var actor = await ActorAsync(cancellationToken).ConfigureAwait(false);
        return $"In lúc {Clock(clock.UtcNow)} · {actor.Name}";
    }

    /// <summary>Người trên một dòng in: mỗi người một dòng "Họ tên (ký hiệu)".</summary>
    private static string People(IReadOnlyList<DutyPersonDto> people) =>
        string.Join("\n", people.Select(p => $"{p.FullName} ({p.Code})"));

    private static string StatusName(DutyRosterStatus status) => status switch
    {
        DutyRosterStatus.Submitted => "chờ duyệt",
        DutyRosterStatus.Approved => "đã duyệt",
        _ => "đang lập",
    };

    private static string Weekday(DateOnly date) => WeekdayNames[(int)date.DayOfWeek];

    private static string DayText(DateOnly date) => date.ToString("dd/MM", CultureInfo.InvariantCulture);

    private static string Clock(DateTimeOffset utc) =>
        utc.ToOffset(ConsentFormService.VietnamOffset).ToString("HH:mm dd/MM/yyyy", CultureInfo.InvariantCulture);
}
