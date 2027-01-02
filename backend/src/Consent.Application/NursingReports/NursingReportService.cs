using System.Globalization;
using Consent.Application.Abstractions;
using Consent.Application.Common;
using Consent.Application.ConsentForms;
using Consent.Application.Settings;
using Consent.Domain.Authorization;
using Consent.Domain.Departments;
using Consent.Domain.NursingReports;
using Consent.Domain.Settings;
using Consent.Shared;

namespace Consent.Application.NursingReports;

/// <summary>
/// Báo cáo công tác điều dưỡng hằng ngày của khoa (quyết định 31): điều dưỡng của khoa lập, lưu nháp và gửi; gửi xong khóa,
/// Phòng Điều dưỡng mở lại khi cần sửa (bắt buộc ghi lý do). Mọi thay đổi được ghi nhật ký; phần báo cáo nhập thêm (có thể có
/// thông tin người bệnh) được mã hóa khi lưu và che trong nhật ký. Khi HIS lỗi, khoa nhập số liệu HIS thuộc nhiệm vụ của khoa
/// (quyết định 35). Khoa Khám bệnh và khoa Điều trị ban ngày có mẫu riêng (quyết định 131): báo cáo mới dùng mẫu khoa đang cài,
/// báo cáo đã lập giữ mẫu lúc lập.
/// </summary>
public sealed class NursingReportService(
    INursingReportRepository reports,
    IDepartmentRepository departments,
    IUserRepository users,
    IUnitOfWork unitOfWork,
    ICurrentUser currentUser,
    IClock clock,
    SettingsService settings,
    INursingReportPdfRenderer pdf,
    ISystemSettingRepository systemSettings)
{
    /// <summary>Lập hoặc sửa được báo cáo của tối đa bấy nhiêu ngày trước (bổ sung báo cáo quên gửi).</summary>
    public const int MaxDaysBack = 366;

    private static readonly Error Forbidden = Error.Forbidden(
        "nursing_reports.forbidden", "Chỉ điều dưỡng của khoa lập được báo cáo của khoa; Phòng Điều dưỡng xem được mọi khoa.");

    private static readonly Error NotFound = Error.NotFound("nursing_reports.not_found", "Không tìm thấy báo cáo.");

    public static NursingReportFormDto Form => NursingReportForm.Definition;

    /// <summary>Mẫu báo cáo của từng loại khoa (quyết định 131).</summary>
    public static NursingReportFormDto FormFor(NursingReportFormKind kind) => NursingReportForms.For(kind).Dto;

    private bool CanSubmit => currentUser.HasPermission(Permissions.NursingReportsSubmit);

    private bool CanReadAll =>
        currentUser.HasPermission(Permissions.NursingReportsRead) || currentUser.HasPermission(Permissions.NursingReportsManage);

    private bool CanManage => currentUser.HasPermission(Permissions.NursingReportsManage);

    private DateOnly Today => DateOnly.FromDateTime(clock.UtcNow.ToOffset(ConsentFormService.VietnamOffset).DateTime);

    /// <summary>Báo cáo của khoa trong ngày; chưa có thì trả mẫu trống, điền sẵn nhân sự và chỉ tiêu theo báo cáo đã gửi gần nhất.</summary>
    public async Task<Result<NursingReportDto>> GetAsync(Guid? departmentId, DateOnly reportDate, CancellationToken cancellationToken)
    {
        if ((departmentId ?? currentUser.DepartmentId) is not { } id)
        {
            return Error.ValidationField("departmentId", "Vui lòng chọn khoa.");
        }

        var access = await AccessAsync(id, reportDate, cancellationToken).ConfigureAwait(false);
        if (!CanView(id) && !access.CanReport && !access.CanHis)
        {
            return Forbidden;
        }

        var department = await departments.GetByIdAsync(id, cancellationToken).ConfigureAwait(false);
        if (department is null)
        {
            return Error.NotFound("departments.not_found", "Không tìm thấy khoa.");
        }

        if (!CanView(id) && !access.CanReport)
        {
            // Chỉ được ủy quyền nhập số liệu HIS (quyết định 48): không xem báo cáo của khoa.
            var hisReporting = await IsReportingAsync(id, cancellationToken).ConfigureAwait(false);
            return new NursingReportDto(
                null, department.Id, department.Name, reportDate, NursingReportState.New, new Dictionary<string, int>(), new Dictionary<string, string>(),
                null, CanEdit: false, CanReopen: false, null, null, null, null, null, null, null, [], hisReporting,
                await HisEntryAsync(id, reportDate, hisReporting, access.CanHis, cancellationToken).ConfigureAwait(false),
                ReportVisible: false);
        }

        var report = await reports.FindAsync(id, reportDate, cancellationToken).ConfigureAwait(false);
        if (report is not null)
        {
            return await ToDtoAsync(report, department, access, cancellationToken).ConfigureAwait(false);
        }

        // Báo cáo mới dùng mẫu khoa đang cài (quyết định 131); khoa chưa có trong danh sách khoa báo cáo thì hiện mẫu Lâm sàng.
        var configured = await reports.ListDepartmentsAsync(cancellationToken).ConfigureAwait(false);
        var config = configured.FirstOrDefault(d => d.DepartmentId == id);
        var definition = NursingReportForms.For(config?.FormKind ?? NursingReportFormKind.Clinical);

        var previous = await reports.FindLatestSubmittedBeforeAsync(id, reportDate, cancellationToken).ConfigureAwait(false);
        var previousFigures = previous is null ? NursingReportFigures.Empty : NursingReportFigures.Parse(previous.FiguresJson);
        var carried = previousFigures.CarryOver(definition);
        // Số NB ngày hôm trước (quyết định 46, 69): Số NB hiện tại của báo cáo đã gửi gần nhất trước ngày báo cáo. Ngày hôm trước
        // khoa chưa gửi thì lấy báo cáo đã gửi trước đó; giao diện ghi ngày của báo cáo này để khoa kiểm tra lại. Mẫu không có
        // dòng này (mẫu Khám bệnh) thì không điền.
        if (definition.ValueKeys.Contains(NursingReportForm.PreviousDayPatientsKey)
            && previousFigures.Value(NursingReportForm.CurrentPatientsKey) is { } latestCurrent)
        {
            carried = carried with
            {
                Values = new Dictionary<string, int>(carried.Values, StringComparer.Ordinal) { [NursingReportForm.PreviousDayPatientsKey] = latestCurrent },
            };
        }

        var carriedOverKeys = carried.Values.Keys.ToList();
        carried = carried.WithFormulas();
        var reporting = config is not null;
        return new NursingReportDto(
            null, department.Id, department.Name, reportDate, NursingReportState.New, carried.Values, carried.Checks, null,
            CanEdit: access.CanReport && reporting && IsEditableDate(reportDate), CanReopen: false,
            null, null, null, null, null, null, null, carriedOverKeys, reporting,
            await HisEntryAsync(id, reportDate, reporting, access.CanHis, cancellationToken).ConfigureAwait(false),
            CarriedOverFrom: carriedOverKeys.Count > 0 ? previous?.ReportDate : null)
        {
            FormKind = definition.Kind,
            Wards = definition.HasWardTables
                ? ToWardDtos(await CurrentWardsAsync(configured, cancellationToken).ConfigureAwait(false))
                : [],
        };
    }

    /// <summary>Lưu báo cáo của khoa trong ngày (tạo mới nếu chưa có); <see cref="SaveNursingReportRequest.Submit"/> thì gửi luôn.</summary>
    public async Task<Result<NursingReportDto>> SaveAsync(SaveNursingReportRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if ((request.DepartmentId ?? currentUser.DepartmentId) is not { } id)
        {
            return Error.ValidationField("departmentId", "Vui lòng chọn khoa.");
        }

        var access = await AccessAsync(id, request.ReportDate, cancellationToken).ConfigureAwait(false);
        if (!access.CanReport || currentUser.UserId is not { } userId)
        {
            return Forbidden;
        }

        if (request.ReportDate > Today)
        {
            return Error.ValidationField("reportDate", "Không lập báo cáo cho ngày sau hôm nay.");
        }

        if (!IsEditableDate(request.ReportDate))
        {
            return Error.ValidationField("reportDate", $"Chỉ lập hoặc sửa được báo cáo trong {MaxDaysBack} ngày gần đây.");
        }

        var department = await departments.GetByIdAsync(id, cancellationToken).ConfigureAwait(false);
        if (department is not { IsActive: true })
        {
            return Error.ValidationField("departmentId", "Khoa không tồn tại hoặc đã ngừng sử dụng.");
        }

        var configured = await reports.ListDepartmentsAsync(cancellationToken).ConfigureAwait(false);
        if (configured.FirstOrDefault(d => d.DepartmentId == id) is not { } config)
        {
            return Error.BusinessRule(
                "nursing_reports.department_not_reporting",
                "Khoa chưa có trong danh sách khoa báo cáo điều dưỡng. Vui lòng liên hệ Phòng Điều dưỡng.");
        }

        // Mẫu của báo cáo (quyết định 131): báo cáo đã có giữ mẫu lúc lập, báo cáo mới dùng mẫu khoa đang cài. Màn hình đang hiện
        // mẫu khác (Phòng Điều dưỡng vừa đổi mẫu của khoa) thì từ chối, không kiểm tra số liệu theo nhầm mẫu.
        var report = await reports.FindAsync(id, request.ReportDate, cancellationToken).ConfigureAwait(false);
        var stored = report is null ? null : NursingReportFigures.Parse(report.FiguresJson);
        var definition = NursingReportForms.For(stored?.Kind ?? config.FormKind);
        if (request.FormKind is { } shown && shown != definition.Kind)
        {
            return Error.Conflict(
                "nursing_reports.form_changed", "Mẫu báo cáo của khoa vừa được đổi. Vui lòng tải lại trang rồi nhập lại.");
        }

        // Các dòng bảng theo khoa nhập được: đúng các dòng màn hình hiện (khoa đang được chọn và khoa đã lưu còn số).
        IReadOnlyList<NursingReportWardFigures> currentWards = definition.HasWardTables
            ? await CurrentWardsAsync(configured, cancellationToken).ConfigureAwait(false)
            : [];
        var wardRows = MergeWards(currentWards, stored?.Wards ?? []);
        if (Validate(request, definition, wardRows) is { } invalid)
        {
            return invalid;
        }

        var figures = Figures(request, definition, WardSnapshot(request, currentWards, wardRows)).WithSums();
        if (SumError(figures) is { } sumError)
        {
            return sumError;
        }

        figures = figures.WithFormulas();
        if (request.Submit && !figures.AllChecksAnswered)
        {
            return Error.ValidationField("checks", "Chọn \"Ổn\" hoặc \"Không ổn\" cho mọi dòng của phần tick trước khi gửi.");
        }

        if (FormulaError(figures, request.Submit) is { } formulaError)
        {
            return formulaError;
        }

        var figuresJson = figures.ToJson();
        if (figuresJson.Length > NursingDailyReport.FiguresMaxLength)
        {
            return Error.ValidationField(
                "wards",
                "Hai bảng theo khoa có quá nhiều khoa nên không lưu được. Vui lòng liên hệ Phòng Điều dưỡng bỏ bớt khoa khỏi bảng của mẫu Khám bệnh.");
        }

        var now = clock.UtcNow;
        if (report is { IsSubmitted: true })
        {
            return Error.BusinessRule(
                "nursing_reports.submitted",
                "Báo cáo đã gửi, không sửa được. Cần sửa thì đề nghị Phòng Điều dưỡng trả lại khoa.");
        }

        if (report is null)
        {
            report = NursingDailyReport.Create(id, request.ReportDate, figuresJson, request.Notes, userId, now);
            reports.Add(report);
        }
        else
        {
            report.Update(figuresJson, request.Notes, userId, now);
        }

        if (request.Submit)
        {
            // Người được ủy quyền gửi (kể cả người cùng khoa đang có ủy quyền): ghi ủy quyền để bảng tổng hợp ghi rõ (quyết định 48).
            report.Submit(userId, now, access.Report?.Id);
        }

        await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return await ToDtoAsync(report, department, access, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// Khoa nhập tay số liệu HIS của khoa khi HIS lỗi (quyết định 35): "NB PK chờ nhập viện" (khoa phải báo cáo) và chỉ số toàn
    /// viện Phòng Điều dưỡng giao cho khoa. Không phụ thuộc báo cáo của khoa đã gửi hay chưa; ô để trống là xóa số đã nhập. Số
    /// lấy từ HIS của ngày (nếu có) vẫn được bảng tổng hợp dùng trước.
    /// </summary>
    public async Task<Result<NursingReportDto>> SaveHisEntryAsync(SaveNursingHisEntryRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if ((request.DepartmentId ?? currentUser.DepartmentId) is not { } id)
        {
            return Error.ValidationField("departmentId", "Vui lòng chọn khoa.");
        }

        var access = await AccessAsync(id, request.ReportDate, cancellationToken).ConfigureAwait(false);
        if (!access.CanHis || currentUser.UserId is not { } userId)
        {
            return Forbidden;
        }

        if (request.ReportDate > Today)
        {
            return Error.ValidationField("reportDate", "Không nhập số liệu cho ngày sau hôm nay.");
        }

        if (!IsEditableDate(request.ReportDate))
        {
            return Error.ValidationField("reportDate", $"Chỉ nhập được số liệu trong {MaxDaysBack} ngày gần đây.");
        }

        var department = await departments.GetByIdAsync(id, cancellationToken).ConfigureAwait(false);
        if (department is not { IsActive: true })
        {
            return Error.ValidationField("departmentId", "Khoa không tồn tại hoặc đã ngừng sử dụng.");
        }

        var reporting = await IsReportingAsync(id, cancellationToken).ConfigureAwait(false);
        var lines = NursingHisEntry.LinesFor(id, reporting, await AssignmentsAsync(cancellationToken).ConfigureAwait(false));
        if (lines.Count == 0)
        {
            return Error.BusinessRule(
                "nursing_reports.no_his_entry",
                "Khoa không có số liệu HIS nào phải nhập. Phòng Điều dưỡng giao chỉ số cho khoa ở mục \"Khoa báo cáo và số giường\".");
        }

        var allowed = lines.Select(l => l.Key).ToHashSet(StringComparer.Ordinal);
        var errors = new Dictionary<string, string[]>(StringComparer.Ordinal);
        foreach (var (key, value) in request.Values ?? new Dictionary<string, int?>())
        {
            if (!allowed.Contains(key))
            {
                errors[$"values.{key}"] = ["Khoa không được giao nhập dòng số liệu này."];
            }
            else if (value is < 0 or > NursingReportForm.MaxValue)
            {
                errors[$"values.{key}"] = [$"Nhập số từ 0 đến {NursingReportForm.MaxValue}."];
            }
        }

        if (errors.Count > 0)
        {
            return Error.Validation("validation", "Dữ liệu không hợp lệ.", errors);
        }

        var values = NursingHisEntry.ToValues(
            id,
            (request.Values ?? new Dictionary<string, int?>())
                .Where(p => p.Value is not null)
                .ToDictionary(p => p.Key, p => p.Value!.Value, StringComparer.Ordinal));
        var existing = (await reports.ListDepartmentStatisticsAsync(request.ReportDate, cancellationToken).ConfigureAwait(false))
            .FirstOrDefault(s => s.DepartmentId == id);
        if (existing is null)
        {
            reports.AddDepartmentStatistics(
                NursingDepartmentStatistics.Create(id, request.ReportDate, values.ToJson(), userId, clock.UtcNow, access.His?.Id));
        }
        else
        {
            existing.Set(values.ToJson(), userId, clock.UtcNow, access.His?.Id);
        }

        await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return await GetAsync(id, request.ReportDate, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Phòng Điều dưỡng mở lại báo cáo đã gửi (nút "Trả lại khoa") để khoa sửa và gửi lại (bắt buộc ghi lý do, ghi nhật ký).</summary>
    public async Task<Result<NursingReportDto>> ReopenAsync(Guid id, ReopenNursingReportRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (!CanManage || currentUser.UserId is not { } userId)
        {
            return Error.Forbidden("nursing_reports.forbidden", "Chỉ Phòng Điều dưỡng được trả lại báo cáo cho khoa.");
        }

        var reason = request.Reason?.Trim();
        if (string.IsNullOrEmpty(reason) || reason.Length > NursingDailyReport.ReopenReasonMaxLength)
        {
            return Error.ValidationField("reason", $"Nhập lý do trả lại (tối đa {NursingDailyReport.ReopenReasonMaxLength} ký tự).");
        }

        var report = await reports.GetByIdAsync(id, cancellationToken).ConfigureAwait(false);
        if (report is null)
        {
            return NotFound;
        }

        if (!report.IsSubmitted)
        {
            return Error.BusinessRule("nursing_reports.not_submitted", "Báo cáo chưa gửi nên không cần trả lại khoa.");
        }

        report.Reopen(reason, userId, clock.UtcNow);
        await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        var department = await departments.GetByIdAsync(report.DepartmentId, cancellationToken).ConfigureAwait(false);
        var access = await AccessAsync(report.DepartmentId, report.ReportDate, cancellationToken).ConfigureAwait(false);
        return await ToDtoAsync(report, department!, access, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>PDF báo cáo của khoa theo bố cục bản giấy (bản nháp có ghi chú "Bản nháp" ở cuối trang).</summary>
    public async Task<Result<NursingReportFile>> RenderPdfAsync(Guid id, CancellationToken cancellationToken)
    {
        var report = await reports.GetByIdAsync(id, cancellationToken).ConfigureAwait(false);
        if (report is null
            || !(CanView(report.DepartmentId) || (await AccessAsync(report.DepartmentId, report.ReportDate, cancellationToken).ConfigureAwait(false)).CanReport))
        {
            return NotFound;
        }

        var department = await departments.GetByIdAsync(report.DepartmentId, cancellationToken).ConfigureAwait(false);
        var hospital = await settings.ResolveHospitalAsync(cancellationToken).ConfigureAwait(false);
        var submitter = await SubmitterAsync(report, cancellationToken).ConfigureAwait(false);
        var status = report.IsSubmitted
            ? $"Đã gửi lúc {Local(report.SubmittedAtUtc!.Value)}{(submitter is null ? string.Empty : $" bởi {submitter}")}"
            : $"Bản nháp, chưa gửi Phòng Điều dưỡng (in lúc {Local(clock.UtcNow)})";
        var figures = NursingReportFigures.Parse(report.FiguresJson);
        var content = pdf.RenderReport(new NursingReportPdfDocument(
            hospital.Name,
            department?.Name ?? string.Empty,
            report.ReportDate,
            figures,
            report.Notes,
            status,
            figures.Definition.Dto,
            await WardsAsync(report, figures, cancellationToken).ConfigureAwait(false)));
        return new NursingReportFile(
            content,
            "application/pdf",
            string.Create(CultureInfo.InvariantCulture, $"bao-cao-dieu-duong-{department?.Code ?? "khoa"}-{report.ReportDate:yyyy-MM-dd}.pdf"));
    }

    internal static string Local(DateTimeOffset utc) =>
        utc.ToOffset(ConsentFormService.VietnamOffset).ToString("HH:mm dd/MM/yyyy", CultureInfo.InvariantCulture);

    /// <summary>Lập, sửa báo cáo của một khoa của mình (khoa chính hoặc khoa khác, quyết định 41), hoặc mọi khoa khi xem toàn viện.</summary>
    private bool CanEdit(Guid departmentId) =>
        CanSubmit && (currentUser.HasPermission(Permissions.ScopeAllDepartments) || currentUser.DepartmentIds.Contains(departmentId));

    private bool CanView(Guid departmentId) => CanReadAll || CanEdit(departmentId);

    /// <summary>
    /// Quyền làm báo cáo và nhập số liệu HIS của khoa trong ngày báo cáo: người của khoa (<see cref="Own"/>), hoặc người được ủy
    /// quyền (quyết định 48) khi hôm nay và ngày báo cáo đều trong thời gian ủy quyền.
    /// </summary>
    private sealed record Access(bool Own, NursingReportDelegation? Report, NursingReportDelegation? His)
    {
        public bool CanReport => Own || Report is not null;

        public bool CanHis => Own || His is not null;
    }

    private async Task<Access> AccessAsync(Guid departmentId, DateOnly reportDate, CancellationToken cancellationToken)
    {
        var own = CanEdit(departmentId);
        if (!CanSubmit || currentUser.UserId is not { } userId)
        {
            return new Access(own, null, null);
        }

        // Ủy quyền chưa hủy có hiệu lực hôm nay (ít, không giới hạn số dòng như danh sách ủy quyền) của người dùng cho khoa này;
        // ngày báo cáo cũng phải trong thời gian ủy quyền, đúng nội dung.
        var mine = (await reports.ListDelegationsCoveringAsync(Today, cancellationToken).ConfigureAwait(false))
            .Where(d => d.DelegateUserId == userId && d.DepartmentId == departmentId)
            .OrderBy(d => d.StartDate)
            .ToList();
        NursingReportDelegation? For(NursingDelegationScope scope) => mine.FirstOrDefault(d => d.Covers(reportDate, scope));
        return new Access(own, For(NursingDelegationScope.Report), For(NursingDelegationScope.HisEntry));
    }

    /// <summary>Người gửi báo cáo, kèm người ủy quyền khi gửi theo ủy quyền; chưa gửi thì <c>null</c>.</summary>
    private async Task<string?> SubmitterAsync(NursingDailyReport report, CancellationToken cancellationToken)
    {
        if (!report.IsSubmitted || report.SubmittedByUserId is not { } submittedBy)
        {
            return null;
        }

        var names = await NamesAsync([submittedBy], cancellationToken).ConfigureAwait(false);
        return names.TryGetValue(submittedBy, out var name)
            ? NursingDelegationText.Person(name, await DelegatorAsync(report.SubmittedDelegationId, cancellationToken).ConfigureAwait(false))
            : null;
    }

    private async Task<string?> DelegatorAsync(Guid? delegationId, CancellationToken cancellationToken)
    {
        if (delegationId is not { } id || await reports.GetDelegationAsync(id, cancellationToken).ConfigureAwait(false) is not { } delegation)
        {
            return null;
        }

        return (await NamesAsync([delegation.DelegatorUserId], cancellationToken).ConfigureAwait(false)).GetValueOrDefault(delegation.DelegatorUserId, "Không rõ");
    }

    private bool IsEditableDate(DateOnly date) => date <= Today && Today.DayNumber - date.DayNumber <= MaxDaysBack;

    private async Task<bool> IsReportingAsync(Guid departmentId, CancellationToken cancellationToken) =>
        (await reports.ListDepartmentsAsync(cancellationToken).ConfigureAwait(false)).Any(d => d.DepartmentId == departmentId);

    /// <summary>Kiểm tra số liệu, phần tick và bảng theo khoa gửi lên theo mẫu của báo cáo (<paramref name="definition"/>).</summary>
    private static Error? Validate(
        SaveNursingReportRequest request, NursingReportDefinition definition, IReadOnlyList<NursingReportWardFigures> wardRows)
    {
        var errors = new Dictionary<string, string[]>(StringComparer.Ordinal);
        foreach (var (key, value) in request.Values ?? new Dictionary<string, int?>())
        {
            if (!definition.ValueKeys.Contains(key))
            {
                errors[$"values.{key}"] = ["Dòng số liệu không có trong mẫu báo cáo."];
            }
            else if (value is < 0 or > NursingReportForm.MaxValue)
            {
                errors[$"values.{key}"] = [$"Nhập số từ 0 đến {NursingReportForm.MaxValue}."];
            }
        }

        foreach (var (key, value) in request.Checks ?? new Dictionary<string, string?>())
        {
            if (!definition.CheckKeys.Contains(key))
            {
                errors[$"checks.{key}"] = ["Dòng không có trong phần tick."];
            }
            else if (value is not (null or NursingReportForm.CheckOk or NursingReportForm.CheckIssue))
            {
                errors[$"checks.{key}"] = ["Chọn \"Ổn\" hoặc \"Không ổn\"."];
            }
        }

        if (request.Notes is { Length: > NursingDailyReport.NotesMaxLength })
        {
            errors["notes"] = [$"Phần báo cáo nhập thêm tối đa {NursingDailyReport.NotesMaxLength} ký tự."];
        }

        var wards = request.Wards ?? [];
        if (!definition.HasWardTables)
        {
            if (wards.Count > 0)
            {
                errors["wards"] = ["Mẫu báo cáo này không có bảng theo khoa."];
            }
        }
        else
        {
            var allowed = wardRows.Select(w => w.DepartmentId).ToHashSet();
            for (var i = 0; i < wards.Count; i++)
            {
                if (wards[i] is not { } ward)
                {
                    errors[$"wards[{i}]"] = ["Dòng không hợp lệ."];
                    continue;
                }

                if (!allowed.Contains(ward.DepartmentId))
                {
                    errors[$"wards[{i}].departmentId"] = ["Khoa không có trong bảng của mẫu Khám bệnh."];
                }
                else if (wards.Take(i).Any(other => other?.DepartmentId == ward.DepartmentId))
                {
                    errors[$"wards[{i}].departmentId"] = ["Khoa bị lặp."];
                }

                if (ward.Waiting is < 0 or > NursingReportForm.MaxValue)
                {
                    errors[$"wards[{i}].waiting"] = [$"Nhập số từ 0 đến {NursingReportForm.MaxValue}."];
                }

                if (ward.NoBed is < 0 or > NursingReportForm.MaxValue)
                {
                    errors[$"wards[{i}].noBed"] = [$"Nhập số từ 0 đến {NursingReportForm.MaxValue}."];
                }
            }
        }

        return errors.Count == 0 ? null : Error.Validation("validation", "Dữ liệu không hợp lệ.", errors);
    }

    /// <summary>
    /// Dòng tổng tự cộng (quyết định 131) khoa để trống: tổng các dòng con phải không quá <see cref="NursingReportForm.MaxValue"/>,
    /// nếu không là khoa nhập nhầm một dòng con.
    /// </summary>
    private static Error? SumError(NursingReportFigures figures)
    {
        var definition = figures.Definition;
        var errors = new Dictionary<string, string[]>(StringComparer.Ordinal);
        foreach (var item in definition.SumItems)
        {
            if (figures.Value(item.Key) is { } value and > NursingReportForm.MaxValue)
            {
                errors[$"values.{item.Key}"] =
                [
                    $"{item.Label.TrimEnd(':')} cộng ra {value}, phải từ 0 đến {NursingReportForm.MaxValue}: kiểm tra lại "
                    + $"{string.Join(", ", item.SumOf!.Select(definition.LabelOf))}.",
                ];
            }
        }

        return errors.Count == 0 ? null : Error.Validation("validation", "Dữ liệu không hợp lệ.", errors);
    }

    /// <summary>
    /// Dòng tính tự động (quyết định 46): gửi báo cáo thì phải có số gốc (Số NB ngày hôm trước); kết quả phải từ 0 đến
    /// <see cref="NursingReportForm.MaxValue"/>, nếu không là khoa nhập nhầm một trong các số của công thức.
    /// </summary>
    private static Error? FormulaError(NursingReportFigures figures, bool submit)
    {
        var definition = figures.Definition;
        var errors = new Dictionary<string, string[]>(StringComparer.Ordinal);
        foreach (var item in definition.FormulaItems)
        {
            var formula = item.Formula!;
            if (submit && figures.Value(formula.Base) is null)
            {
                errors[$"values.{formula.Base}"] = [$"Nhập {definition.LabelOf(formula.Base)} để tính {item.Label}."];
            }
            else if (figures.Value(item.Key) is { } value and (< 0 or > NursingReportForm.MaxValue))
            {
                errors[$"values.{item.Key}"] =
                [
                    $"{item.Label} tính ra {value}, phải từ 0 đến {NursingReportForm.MaxValue}: kiểm tra lại "
                    + $"{string.Join(", ", formula.Keys.Select(definition.LabelOf))}.",
                ];
            }
        }

        return errors.Count == 0 ? null : Error.Validation("validation", "Dữ liệu không hợp lệ.", errors);
    }

    private static NursingReportFigures Figures(
        SaveNursingReportRequest request, NursingReportDefinition definition, IReadOnlyList<NursingReportWardFigures> wards) => new(
        (request.Values ?? new Dictionary<string, int?>())
            .Where(p => p.Value is not null)
            .ToDictionary(p => p.Key, p => p.Value!.Value, StringComparer.Ordinal),
        (request.Checks ?? new Dictionary<string, string?>())
            .Where(p => p.Value is not null)
            .ToDictionary(p => p.Key, p => p.Value!, StringComparer.Ordinal))
    {
        Kind = definition.Kind,
        Wards = wards,
    };

    /// <summary>
    /// Khoa đang là dòng của hai bảng theo khoa trên mẫu Khám bệnh (quyết định 131): khoa phải báo cáo, đang dùng, được Phòng Điều
    /// dưỡng chọn, không phải khoa dùng mẫu Khám bệnh. Thứ tự và tên viết tắt như mục A của bảng tổng hợp; số để trống.
    /// </summary>
    private async Task<IReadOnlyList<NursingReportWardFigures>> CurrentWardsAsync(
        IReadOnlyList<NursingReportDepartment> configured, CancellationToken cancellationToken)
    {
        var listed = configured.Where(c => c.ListedInOutpatientTables && c.FormKind != NursingReportFormKind.Outpatient).ToList();
        if (listed.Count == 0)
        {
            return [];
        }

        var active = (await departments.ListAsync(includeInactive: false, cancellationToken).ConfigureAwait(false)).ToDictionary(d => d.Id);
        return [.. listed
            .Where(c => active.ContainsKey(c.DepartmentId))
            .Select(c => (Config: c, Department: active[c.DepartmentId]))
            .OrderBy(x => x.Config.SortOrder)
            .ThenBy(x => x.Department.ShortName ?? x.Department.Code, VietnameseComparer.Instance)
            .ThenBy(x => x.Department.Name, VietnameseComparer.Instance)
            .Select(x => new NursingReportWardFigures(x.Department.Id, x.Department.ShortName ?? x.Department.Code, null, null))];
    }

    /// <summary>
    /// Các dòng bảng theo khoa của một báo cáo chưa gửi: khoa đang được chọn (thứ tự, tên hiện tại) với số đã lưu, rồi các khoa đã
    /// lưu còn số mà nay không còn được chọn (tên lúc lưu), để không giấu số đã nhập.
    /// </summary>
    private static List<NursingReportWardFigures> MergeWards(
        IReadOnlyList<NursingReportWardFigures> current, IReadOnlyList<NursingReportWardFigures> stored)
    {
        var saved = stored.ToDictionary(w => w.DepartmentId);
        var currentIds = current.Select(w => w.DepartmentId).ToHashSet();
        var rows = current
            .Select(w => saved.TryGetValue(w.DepartmentId, out var s) ? w with { Waiting = s.Waiting, NoBed = s.NoBed } : w)
            .ToList();
        rows.AddRange(stored.Where(w => !currentIds.Contains(w.DepartmentId) && w.HasNumbers));
        return rows;
    }

    /// <summary>
    /// Các dòng bảng theo khoa lưu kèm báo cáo: mọi khoa đang được chọn và khoa cũ còn số, với số gửi lên (khoa không gửi lên là
    /// để trống).
    /// </summary>
    private static List<NursingReportWardFigures> WardSnapshot(
        SaveNursingReportRequest request, IReadOnlyList<NursingReportWardFigures> current, IReadOnlyList<NursingReportWardFigures> rows)
    {
        var sent = (request.Wards ?? []).ToDictionary(w => w.DepartmentId);
        var currentIds = current.Select(w => w.DepartmentId).ToHashSet();
        return [.. rows
            .Select(w => sent.TryGetValue(w.DepartmentId, out var s) ? w with { Waiting = s.Waiting, NoBed = s.NoBed } : w with { Waiting = null, NoBed = null })
            .Where(w => currentIds.Contains(w.DepartmentId) || w.HasNumbers)];
    }

    /// <summary>
    /// Các dòng bảng theo khoa hiện trên màn hình và bản in: báo cáo đã gửi giữ đúng các dòng lúc gửi; báo cáo chưa gửi theo danh
    /// sách khoa đang được chọn (<see cref="MergeWards"/>).
    /// </summary>
    private async Task<IReadOnlyList<NursingReportWardDto>> WardsAsync(
        NursingDailyReport report, NursingReportFigures figures, CancellationToken cancellationToken)
    {
        if (!figures.Definition.HasWardTables)
        {
            return [];
        }

        return ToWardDtos(report.IsSubmitted
            ? figures.Wards
            : MergeWards(
                await CurrentWardsAsync(await reports.ListDepartmentsAsync(cancellationToken).ConfigureAwait(false), cancellationToken).ConfigureAwait(false),
                figures.Wards));
    }

    private static IReadOnlyList<NursingReportWardDto> ToWardDtos(IReadOnlyList<NursingReportWardFigures> wards) =>
        [.. wards.Select(w => new NursingReportWardDto(w.DepartmentId, w.Name, w.Waiting, w.NoBed))];

    private async Task<NursingReportDto> ToDtoAsync(NursingDailyReport report, Department department, Access access, CancellationToken cancellationToken)
    {
        var figures = NursingReportFigures.Parse(report.FiguresJson);
        var names = await NamesAsync([report.UpdatedByUserId, report.ReopenedByUserId], cancellationToken).ConfigureAwait(false);
        var reporting = await IsReportingAsync(department.Id, cancellationToken).ConfigureAwait(false);
        return new NursingReportDto(
            report.Id,
            department.Id,
            department.Name,
            report.ReportDate,
            report.IsSubmitted ? NursingReportState.Submitted : NursingReportState.Draft,
            figures.Values,
            figures.Checks,
            report.Notes,
            CanEdit: !report.IsSubmitted && access.CanReport && reporting && IsEditableDate(report.ReportDate),
            CanReopen: report.IsSubmitted && CanManage,
            names.GetValueOrDefault(report.UpdatedByUserId),
            report.UpdatedAtUtc,
            await SubmitterAsync(report, cancellationToken).ConfigureAwait(false),
            report.IsSubmitted ? report.SubmittedAtUtc : null,
            report.ReopenedByUserId is { } reopenedBy ? names.GetValueOrDefault(reopenedBy) : null,
            report.ReopenedAtUtc,
            report.ReopenReason,
            [],
            reporting,
            await HisEntryAsync(department.Id, report.ReportDate, reporting, access.CanHis, cancellationToken).ConfigureAwait(false))
        {
            FormKind = figures.Kind,
            Wards = await WardsAsync(report, figures, cancellationToken).ConfigureAwait(false),
        };
    }

    /// <summary>Phần số liệu HIS khoa nhập khi HIS lỗi; <c>null</c> khi khoa không có dòng nào phải nhập.</summary>
    private async Task<NursingHisEntryDto?> HisEntryAsync(
        Guid departmentId, DateOnly reportDate, bool reporting, bool canEdit, CancellationToken cancellationToken)
    {
        var lines = NursingHisEntry.LinesFor(departmentId, reporting, await AssignmentsAsync(cancellationToken).ConfigureAwait(false));
        if (lines.Count == 0)
        {
            return null;
        }

        var his = await reports.FindStatisticsAsync(reportDate, cancellationToken).ConfigureAwait(false);
        var hisValues = NursingStatisticsValues.Parse(his?.ValuesJson);
        var entry = (await reports.ListDepartmentStatisticsAsync(reportDate, cancellationToken).ConfigureAwait(false))
            .FirstOrDefault(s => s.DepartmentId == departmentId);
        var entered = NursingStatisticsValues.Parse(entry?.ValuesJson);
        var names = await NamesAsync([entry?.UpdatedByUserId], cancellationToken).ConfigureAwait(false);
        return new NursingHisEntryDto(
            [.. lines.Select(l => new NursingHisEntryLineDto(
                l.Key,
                l.Label,
                NursingHisEntry.Value(entered, departmentId, l.Key),
                NursingHisEntry.Value(hisValues, departmentId, l.Key)))],
            CanEdit: canEdit && IsEditableDate(reportDate),
            HisHasValues: his is not null,
            HisUpdatedAtUtc: his?.UpdatedAtUtc,
            UpdatedBy: entry is null || !names.TryGetValue(entry.UpdatedByUserId, out var enteredBy)
                ? null
                : NursingDelegationText.Person(enteredBy, await DelegatorAsync(entry.DelegationId, cancellationToken).ConfigureAwait(false)),
            UpdatedAtUtc: entry?.UpdatedAtUtc);
    }

    private async Task<IReadOnlyDictionary<string, Guid>> AssignmentsAsync(CancellationToken cancellationToken) =>
        NursingHisEntry.ParseAssignments(
            (await systemSettings.GetAllAsync(cancellationToken).ConfigureAwait(false))
                .FirstOrDefault(s => s.Key == SettingKeys.NursingHisEntryDepartments)?.Value);

    private async Task<IReadOnlyDictionary<Guid, string>> NamesAsync(IEnumerable<Guid?> userIds, CancellationToken cancellationToken)
    {
        var names = new Dictionary<Guid, string>();
        foreach (var id in userIds.OfType<Guid>().Distinct())
        {
            if (await users.GetByIdAsync(id, cancellationToken).ConfigureAwait(false) is { } user)
            {
                names[id] = user.FullName;
            }
        }

        return names;
    }
}
