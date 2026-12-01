using System.Globalization;
using Consent.Application.Abstractions;
using Consent.Application.Common;
using Consent.Application.ConsentForms;
using Consent.Domain.Authorization;
using Consent.Domain.Common;
using Consent.Domain.Equipment;
using Consent.Shared;

namespace Consent.Application.Equipment;

/// <summary>
/// Kiểm định, hiệu chuẩn, kiểm xạ thiết bị (quyết định 74): phòng quản lý thiết bị lập lịch cho một hoặc nhiều thiết bị (loại, chu kỳ,
/// hạn tiếp theo), sửa, tạm ngưng; phòng quản lý hoặc kỹ thuật viên ghi kết quả theo giấy chứng nhận (đạt thì hạn mới là ngày hiệu
/// lực đến; không đạt thì có thể chuyển thiết bị sang Hỏng). Phần mềm nhắc lịch quá hạn, không đạt, sắp đến hạn (số ngày nhắc trước
/// trong tham số) trên trang Kiểm định, hồ sơ thiết bị, dashboard và trang Tổng quan. Khoa xem lịch của thiết bị khoa mình. Bảo hiểm
/// xe máy, xe ô tô (quyết định 77) dùng chung lịch: ghi lần cấp mới, gia hạn theo giấy chứng nhận (không có kết quả Không đạt).
/// </summary>
public sealed class InspectionService(
    IInspectionRepository inspections,
    IEquipmentRepository equipment,
    IDepartmentRepository departments,
    IUserRepository users,
    EquipmentSettingsService settings,
    IUnitOfWork unitOfWork,
    ICurrentUser currentUser,
    IClock clock)
{
    /// <summary>Số thiết bị tối đa một lần thêm lịch.</summary>
    public const int MaxAssetsPerRequest = 200;

    /// <summary>Số lần kiểm định hiện trên hồ sơ thiết bị.</summary>
    public const int RecordLimit = 50;

    private static readonly Error NoAccess = Error.Forbidden("equipment.forbidden", "Không có quyền phân hệ trang thiết bị.");
    private static readonly Error ManageOnly = Error.Forbidden("equipment.forbidden", "Chỉ phòng quản lý thiết bị lập, sửa lịch kiểm định.");
    private static readonly Error NotFound = Error.NotFound("equipment.inspection_not_found", "Không tìm thấy lịch kiểm định.");

    private bool Manages => currentUser.HasPermission(Permissions.EquipmentManage);

    private bool CanRecord => Manages || currentUser.HasPermission(Permissions.EquipmentRepair);

    public async Task<Result<PagedResult<InspectionListItemDto>>> ListAsync(InspectionListQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        if (!EquipmentAccess.CanUse(currentUser))
        {
            return NoAccess;
        }

        var scope = EquipmentAccess.Scope(currentUser);
        if ((query.DepartmentId is { } department && scope is not null && !scope.Contains(department)) || (query.WarehouseOnly && scope is not null))
        {
            return Error.Forbidden("equipment.other_department", "Thiết bị thuộc khoa khác, không xem được.");
        }

        var warnDays = (await settings.CurrentAsync(cancellationToken).ConfigureAwait(false)).InspectionWarnDays;
        var today = Today();
        var (page, pageSize) = Paging.Normalize(query.Page, query.PageSize);
        var found = await inspections.SearchAsync(
            new InspectionSearch(
                string.IsNullOrWhiteSpace(query.Search) ? null : query.Search.Trim(),
                scope,
                Enum.IsDefined(query.View) ? query.View : InspectionView.Attention,
                today.AddDays(warnDays),
                query.DepartmentId,
                query.WarehouseOnly,
                query.Group is { } group && Enum.IsDefined(group) ? group : null,
                query.Kind is { } kind && Enum.IsDefined(kind) ? kind : null,
                page,
                pageSize),
            cancellationToken).ConfigureAwait(false);
        var names = await DepartmentNamesAsync(cancellationToken).ConfigureAwait(false);
        var types = (await equipment.ListTypesAsync(cancellationToken).ConfigureAwait(false)).ToDictionary(t => t.Id);
        return new PagedResult<InspectionListItemDto>(
            [.. found.Items.Select(row => ToListItem(row, names, types, today, warnDays))], found.Page, found.PageSize, found.TotalCount);
    }

    /// <summary>Số lịch cần nhắc (quá hạn, không đạt, sắp đến hạn) trong phạm vi người xem, lọc nhóm thiết bị nếu có.</summary>
    public async Task<Result<InspectionSummaryDto>> SummaryAsync(EquipmentGroup? group, CancellationToken cancellationToken)
    {
        if (!EquipmentAccess.CanUse(currentUser))
        {
            return NoAccess;
        }

        var warnDays = (await settings.CurrentAsync(cancellationToken).ConfigureAwait(false)).InspectionWarnDays;
        var rows = await inspections.ListActiveAsync(
            EquipmentAccess.Scope(currentUser), group is { } g && Enum.IsDefined(g) ? g : null, cancellationToken).ConfigureAwait(false);
        return Summarize(rows.Select(r => r.Schedule), Today(), warnDays);
    }

    /// <summary>Đếm lịch đang theo dõi theo tình trạng (dùng chung với dashboard trang thiết bị).</summary>
    internal static InspectionSummaryDto Summarize(IEnumerable<InspectionSchedule> schedules, DateOnly today, int warnDays)
    {
        var states = schedules.Select(s => s.State(today, warnDays)).ToList();
        return new InspectionSummaryDto(
            states.Count(s => s == InspectionState.Overdue),
            states.Count(s => s == InspectionState.Failed),
            states.Count(s => s == InspectionState.DueSoon),
            states.Count(s => s != InspectionState.Paused),
            warnDays);
    }

    /// <summary>Lịch và các lần kiểm định của một thiết bị (theo phạm vi khoa như hồ sơ).</summary>
    public async Task<Result<AssetInspectionsDto>> ForAssetAsync(Guid assetId, CancellationToken cancellationToken)
    {
        if (!EquipmentAccess.CanUse(currentUser))
        {
            return NoAccess;
        }

        var asset = await equipment.GetAssetAsync(assetId, cancellationToken).ConfigureAwait(false);
        if (asset is null)
        {
            return Error.NotFound("equipment.asset_not_found", "Không tìm thấy tài sản.");
        }

        if (!EquipmentAccess.CanSee(currentUser, asset.DepartmentId))
        {
            return Error.Forbidden("equipment.other_department", "Thiết bị thuộc khoa khác, không xem được.");
        }

        return await ToAssetDtoAsync(asset, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// Thêm lịch cùng loại, chu kỳ, hạn cho các thiết bị đã chọn. Thiết bị đã thanh lý, không có, hoặc đã có lịch loại đó thì báo lỗi,
    /// không thêm lịch nào (tránh thêm nửa chừng).
    /// </summary>
    public async Task<Result<CreateInspectionSchedulesResult>> CreateAsync(CreateInspectionSchedulesRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (!Manages)
        {
            return ManageOnly;
        }

        var ids = (request.AssetIds ?? []).Where(id => id != Guid.Empty).Distinct().ToList();
        if (ids.Count is 0 or > MaxAssetsPerRequest)
        {
            return Error.ValidationField("assetIds", $"Chọn từ 1 đến {MaxAssetsPerRequest} thiết bị.");
        }

        if (request.Kind is not { } kind || !Enum.IsDefined(kind))
        {
            return Error.ValidationField("kind", "Chọn loại kiểm định.");
        }

        if (request.IntervalMonths is not { } interval || interval is < 1 or > InspectionSchedule.MaxIntervalMonths)
        {
            return Error.ValidationField("intervalMonths", $"Chu kỳ từ 1 đến {InspectionSchedule.MaxIntervalMonths} tháng.");
        }

        if (request.DueDate is not { } due)
        {
            return Error.ValidationField(
                "dueDate",
                InspectionSchedule.IsInsurance(kind)
                    ? "Nhập ngày hết hạn bảo hiểm (theo giấy chứng nhận đang có)."
                    : "Nhập hạn kiểm định tiếp theo (ngày hết hiệu lực của giấy chứng nhận đang có).");
        }

        var assets = await equipment.ListAssetsAsync(ids, cancellationToken).ConfigureAwait(false);
        var missing = ids.Count - assets.Count;
        if (missing > 0)
        {
            return Error.ValidationField("assetIds", "Có thiết bị không tìm thấy, tải lại trang rồi chọn lại.");
        }

        var disposed = assets.Where(a => a.IsDisposed).Select(a => a.Code).Order(StringComparer.Ordinal).ToList();
        if (disposed.Count > 0)
        {
            return Error.ValidationField("assetIds", $"Thiết bị đã thanh lý: {string.Join(", ", disposed)}.");
        }

        var existing = await inspections.AssetsWithKindAsync(ids, kind, cancellationToken).ConfigureAwait(false);
        if (existing.Count > 0)
        {
            var codes = assets.Where(a => existing.Contains(a.Id)).Select(a => a.Code).Order(StringComparer.Ordinal);
            return Error.ValidationField(
                "assetIds", $"Đã có lịch {EquipmentText.LowerFirst(InspectionLabels.Kind(kind))}: {string.Join(", ", codes)} (sửa lịch đang có ở hồ sơ thiết bị).");
        }

        var now = clock.UtcNow;
        var actor = await ActorAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            foreach (var asset in assets)
            {
                var schedule = InspectionSchedule.Create(asset.Id, kind, interval, due, request.Note, now);
                inspections.Add(schedule);
                equipment.Add(AssetEvent.Create(
                    asset.Id,
                    AssetEventKind.Inspection,
                    $"Thêm lịch {EquipmentText.LowerFirst(InspectionLabels.Kind(kind))}: chu kỳ {interval} tháng, hạn {Format(due)}.",
                    actor.UserId,
                    actor.Name,
                    now));
            }
        }
        catch (DomainException exception)
        {
            return EquipmentErrors.Rule(exception);
        }

        await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return new CreateInspectionSchedulesResult(assets.Count);
    }

    /// <summary>Sửa chu kỳ, hạn, ghi chú; tạm ngưng hoặc theo dõi lại. Thay đổi ghi vào lý lịch thiết bị.</summary>
    public async Task<Result<AssetInspectionsDto>> UpdateAsync(Guid id, UpdateInspectionScheduleRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (!Manages)
        {
            return ManageOnly;
        }

        if (await inspections.GetAsync(id, cancellationToken).ConfigureAwait(false) is not { } schedule)
        {
            return NotFound;
        }

        var asset = await equipment.GetAssetAsync(schedule.AssetId, cancellationToken).ConfigureAwait(false);
        if (asset is null || asset.IsDisposed)
        {
            return Error.BusinessRule("equipment.rule", "Thiết bị đã thanh lý, không sửa lịch kiểm định được nữa.");
        }

        var interval = request.IntervalMonths ?? schedule.IntervalMonths;
        var due = request.DueDate ?? schedule.DueDate;
        var active = request.IsActive ?? schedule.IsActive;
        var changes = new List<string>();
        if (interval != schedule.IntervalMonths)
        {
            changes.Add($"chu kỳ {schedule.IntervalMonths} → {interval} tháng");
        }

        if (due != schedule.DueDate)
        {
            changes.Add($"hạn {Format(schedule.DueDate)} → {Format(due)}");
        }

        if (active != schedule.IsActive)
        {
            changes.Add(active ? "theo dõi lại" : "tạm ngưng theo dõi");
        }

        var noteChanged = !string.Equals((request.Note ?? string.Empty).Trim(), schedule.Note ?? string.Empty, StringComparison.Ordinal);
        if (noteChanged)
        {
            changes.Add("ghi chú");
        }

        var now = clock.UtcNow;
        try
        {
            schedule.Update(interval, due, active, request.Note, now);
        }
        catch (DomainException exception)
        {
            return Error.ValidationField(
                exception.Message.StartsWith("Chu kỳ", StringComparison.Ordinal) ? "intervalMonths"
                : exception.Message.StartsWith("Hạn", StringComparison.Ordinal) ? "dueDate" : "note",
                exception.Message);
        }

        if (changes.Count > 0)
        {
            var actor = await ActorAsync(cancellationToken).ConfigureAwait(false);
            equipment.Add(AssetEvent.Create(
                asset.Id,
                AssetEventKind.Inspection,
                $"Sửa lịch {EquipmentText.LowerFirst(InspectionLabels.Kind(schedule.Kind))}: {string.Join(", ", changes)}.",
                actor.UserId,
                actor.Name,
                now));
        }

        await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return await ToAssetDtoAsync(asset, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Xóa lịch lập nhầm (chưa ghi lần kiểm định nào); lịch đã có kết quả thì chỉ tạm ngưng được.</summary>
    public async Task<Result<AssetInspectionsDto>> DeleteAsync(Guid id, CancellationToken cancellationToken)
    {
        if (!Manages)
        {
            return ManageOnly;
        }

        if (await inspections.GetAsync(id, cancellationToken).ConfigureAwait(false) is not { } schedule)
        {
            return NotFound;
        }

        if (await inspections.HasRecordsAsync(id, cancellationToken).ConfigureAwait(false))
        {
            return Error.BusinessRule("equipment.rule", "Lịch đã ghi kết quả kiểm định, không xóa được: tạm ngưng nếu không theo dõi nữa.");
        }

        var asset = await equipment.GetAssetAsync(schedule.AssetId, cancellationToken).ConfigureAwait(false);
        var actor = await ActorAsync(cancellationToken).ConfigureAwait(false);
        var now = clock.UtcNow;
        inspections.Remove(schedule);
        equipment.Add(AssetEvent.Create(
            schedule.AssetId,
            AssetEventKind.Inspection,
            $"Xóa lịch {EquipmentText.LowerFirst(InspectionLabels.Kind(schedule.Kind))} (lập nhầm, chưa có kết quả).",
            actor.UserId,
            actor.Name,
            now));
        await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return asset is null ? NotFound : await ToAssetDtoAsync(asset, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// Ghi kết quả một lần kiểm định (phòng quản lý hoặc kỹ thuật viên). Không đạt và chọn chuyển Hỏng: thiết bị đang sử dụng hoặc trong
    /// kho chuyển Hỏng (thiết bị đang sửa, chờ thanh lý giữ nguyên trạng thái).
    /// </summary>
    public async Task<Result<AssetInspectionsDto>> RecordAsync(Guid id, RecordInspectionRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (!CanRecord)
        {
            return Error.Forbidden("equipment.forbidden", "Phòng quản lý thiết bị hoặc kỹ thuật viên ghi kết quả kiểm định.");
        }

        if (await inspections.GetAsync(id, cancellationToken).ConfigureAwait(false) is not { } schedule)
        {
            return NotFound;
        }

        var asset = await equipment.GetAssetAsync(schedule.AssetId, cancellationToken).ConfigureAwait(false);
        if (asset is null || asset.IsDisposed)
        {
            return Error.BusinessRule("equipment.rule", "Thiết bị đã thanh lý, không ghi kết quả kiểm định được nữa.");
        }

        // Bảo hiểm (quyết định 77): không chọn kết quả, mỗi lần ghi là một lần cấp mới, gia hạn.
        var insurance = InspectionSchedule.IsInsurance(schedule.Kind);
        if (request.PerformedOn is not { } performedOn)
        {
            return Error.ValidationField("performedOn", insurance ? "Nhập ngày cấp giấy chứng nhận bảo hiểm." : "Nhập ngày kiểm định.");
        }

        if ((request.Result ?? (insurance ? InspectionResult.Pass : null)) is not { } result || !Enum.IsDefined(result))
        {
            return Error.ValidationField("result", "Chọn kết quả Đạt hoặc Không đạt.");
        }

        if (string.IsNullOrWhiteSpace(request.Organization))
        {
            return Error.ValidationField("organization", insurance ? "Nhập công ty bảo hiểm." : "Nhập đơn vị thực hiện.");
        }

        var now = clock.UtcNow;
        var today = Today();
        var actor = await ActorAsync(cancellationToken).ConfigureAwait(false);
        InspectionRecord record;
        try
        {
            record = schedule.Record(
                new InspectionRecordDetails(performedOn, result, request.ValidUntil, request.Organization, request.CertificateNumber, request.Note),
                actor,
                today,
                now);
        }
        catch (DomainException exception)
        {
            return Error.ValidationField(FieldOf(exception.Message), exception.Message);
        }

        inspections.Add(record);
        var text = (insurance
                ? $"{InspectionLabels.Kind(record.Kind)}: cấp ngày {Format(record.PerformedOn)}"
                : $"{InspectionLabels.Kind(record.Kind)}: {EquipmentText.LowerFirst(InspectionLabels.Result(record.Result))} ngày {Format(record.PerformedOn)}")
            + (record.ValidUntil is { } until ? $", hiệu lực đến {Format(until)}" : string.Empty)
            + (insurance ? $"; công ty {record.Organization}" : $"; đơn vị {record.Organization}")
            + (record.CertificateNumber is { } number ? $"; số {number}" : string.Empty)
            + ".";
        if (result == InspectionResult.Fail && request.MarkBroken == true && asset.Status is AssetStatus.InUse or AssetStatus.InStock)
        {
            var before = asset.Status;
            asset.SetStatus(AssetStatus.Broken, now);
            text += $" Thiết bị chuyển {EquipmentText.LowerFirst(Asset.StatusLabel(AssetStatus.Broken))} (trước đó {EquipmentText.LowerFirst(Asset.StatusLabel(before))}).";
        }

        equipment.Add(AssetEvent.Create(
            asset.Id, AssetEventKind.Inspection, text, actor.UserId, actor.Name, now, record.Id, Clip(record.CertificateNumber)));
        await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return await ToAssetDtoAsync(asset, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Hôm nay theo giờ bệnh viện.</summary>
    internal DateOnly Today() => DateOnly.FromDateTime(clock.UtcNow.ToOffset(ConsentFormService.VietnamOffset).DateTime);

    internal static string Format(DateOnly date) => date.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture);

    private static string? Clip(string? text) =>
        text is null ? null : text.Length <= AssetEvent.ReferenceMaxLength ? text : text[..AssetEvent.ReferenceMaxLength];

    /// <summary>Ô của lỗi quy tắc khi ghi kết quả (để giao diện báo đúng ô).</summary>
    private static string FieldOf(string message) =>
        message.StartsWith("Ngày kiểm định", StringComparison.Ordinal) || message.StartsWith("Ngày cấp", StringComparison.Ordinal) ? "performedOn"
        : message.StartsWith("Hiệu lực", StringComparison.Ordinal) || message.StartsWith("Nhập ngày hiệu lực", StringComparison.Ordinal) ? "validUntil"
        : message.StartsWith("Đơn vị", StringComparison.Ordinal) || message.StartsWith("Nhập đơn vị", StringComparison.Ordinal)
            || message.StartsWith("Công ty bảo hiểm", StringComparison.Ordinal) || message.StartsWith("Nhập công ty", StringComparison.Ordinal) ? "organization"
        : message.StartsWith("Số giấy", StringComparison.Ordinal) ? "certificateNumber"
        : message.StartsWith("Chọn kết quả", StringComparison.Ordinal) || message.StartsWith("Bảo hiểm chỉ ghi", StringComparison.Ordinal) ? "result"
        : message.StartsWith("Lịch kiểm định đang tạm ngưng", StringComparison.Ordinal) ? "performedOn"
        : "note";

    internal static InspectionListItemDto ToListItem(
        InspectionRow row, IReadOnlyDictionary<Guid, string> names, IReadOnlyDictionary<Guid, EquipmentType> types, DateOnly today, int warnDays)
    {
        var (schedule, asset) = (row.Schedule, row.Asset);
        types.TryGetValue(asset.TypeId, out var type);
        return new InspectionListItemDto(
            schedule.Id,
            asset.Id,
            asset.Code,
            asset.Name,
            type?.Name ?? string.Empty,
            type?.Group ?? EquipmentGroup.It,
            asset.DepartmentId,
            AssetService.DepartmentName(asset.DepartmentId, names),
            asset.Status,
            schedule.Kind,
            schedule.IntervalMonths,
            schedule.DueDate,
            schedule.DaysLeft(today),
            schedule.State(today, warnDays),
            schedule.LastPerformedOn,
            schedule.LastResult,
            schedule.LastCertificateNumber,
            schedule.Note);
    }

    private async Task<AssetInspectionsDto> ToAssetDtoAsync(Asset asset, CancellationToken cancellationToken)
    {
        var warnDays = (await settings.CurrentAsync(cancellationToken).ConfigureAwait(false)).InspectionWarnDays;
        var today = Today();
        var schedules = await inspections.ListForAssetAsync(asset.Id, cancellationToken).ConfigureAwait(false);
        var records = await inspections.ListRecordsAsync(asset.Id, RecordLimit, cancellationToken).ConfigureAwait(false);
        var withRecords = records.Select(r => r.ScheduleId).ToHashSet();
        return new AssetInspectionsDto(
            asset.Id,
            [
                .. schedules
                    .OrderBy(s => s.Kind)
                    .Select(s => new InspectionScheduleDto(
                        s.Id,
                        s.Kind,
                        s.IntervalMonths,
                        s.DueDate,
                        s.DaysLeft(today),
                        s.State(today, warnDays),
                        s.IsActive,
                        s.Note,
                        s.LastPerformedOn,
                        s.LastResult,
                        s.LastCertificateNumber,
                        withRecords.Contains(s.Id))),
            ],
            [
                .. records.Select(r => new InspectionRecordDto(
                    r.Id, r.ScheduleId, r.Kind, r.PerformedOn, r.Result, r.ValidUntil, r.Organization, r.CertificateNumber, r.Note, r.RecordedByName, r.RecordedAtUtc)),
            ],
            Manages && !asset.IsDisposed,
            CanRecord && !asset.IsDisposed,
            warnDays);
    }

    private async Task<IReadOnlyDictionary<Guid, string>> DepartmentNamesAsync(CancellationToken cancellationToken) =>
        (await departments.ListAsync(includeInactive: true, cancellationToken).ConfigureAwait(false)).ToDictionary(d => d.Id, d => d.Name);

    private async Task<RepairActor> ActorAsync(CancellationToken cancellationToken)
    {
        var user = currentUser.UserId is { } id ? await users.GetByIdAsync(id, cancellationToken).ConfigureAwait(false) : null;
        return new RepairActor(currentUser.UserId, user?.FullName ?? currentUser.UserName ?? "Không rõ");
    }
}
