using System.Globalization;
using System.Runtime.CompilerServices;
using System.Text.Json;
using Consent.Application.Abstractions;
using Consent.Application.Common;
using Consent.Application.ConsentForms;
using Consent.Application.Settings;
using Consent.Domain.Auditing;
using Consent.Domain.Authorization;
using Consent.Domain.Common;
using Consent.Domain.Exports;
using Consent.Domain.Patients;
using Consent.Domain.SampleRegistrations;
using Consent.Shared;

namespace Consent.Application.SampleRegistrations;

/// <summary>
/// Phiếu đăng ký thông tin người bệnh của đơn vị gửi mẫu cận lâm sàng (quyết định 118). Tài khoản đơn vị (vai trò Đơn vị gửi mẫu CLS,
/// gắn với một đơn vị) lập phiếu trước khi gửi mẫu, sửa, hủy phiếu lập nhầm, in phiếu, xuất danh sách của đơn vị mình; không thấy phiếu
/// của đơn vị khác. Bệnh viện (<see cref="Permissions.SamplesRead"/>) xem, in, xuất danh sách mọi đơn vị, lọc theo đơn vị; bộ phận nhận
/// mẫu (<see cref="Permissions.SamplesManage"/>) hủy được phiếu lập nhầm của mọi đơn vị. Đơn vị của tài khoản đọc từ CSDL mỗi lần (đổi
/// đơn vị, ngưng dùng đơn vị có hiệu lực ngay, không chờ hết phiên đăng nhập). Xem chi tiết, in, xuất có ghi nhật ký.
/// </summary>
public sealed class SampleRegistrationService(
    ISampleRegistrationRepository registrations,
    ISampleUnitRepository units,
    ISampleRegistrationNumberGenerator numbers,
    IAuditLogRepository auditLogs,
    IUnitOfWork unitOfWork,
    ICurrentUser currentUser,
    IRequestContext requestContext,
    IClock clock,
    SettingsService hospital,
    IEnumerable<ITabularFileWriter> writers,
    ISampleRegistrationPdfRenderer pdf)
{
    /// <summary>Số phiếu tối đa của một file Excel (lọc hẹp hơn nếu nhiều hơn).</summary>
    public const int MaxExportRows = 20_000;

    /// <summary>Số phiếu tối đa của một lần in (mỗi phiếu một trang).</summary>
    public const int MaxPrintPages = 200;

    public const int MaxKeywordLength = 100;

    private static readonly JsonSerializerOptions AuditJson = new(JsonSerializerDefaults.Web);

    private static readonly Error NotFound = Error.NotFound("samples.not_found", "Không tìm thấy phiếu đăng ký.");

    private static readonly Error NoUnit = Error.Forbidden(
        "samples.no_unit", "Tài khoản chưa được gắn với đơn vị gửi mẫu. Liên hệ bệnh viện để được gắn tài khoản với đơn vị.");

    private static readonly IReadOnlyList<TabularColumn> Columns =
    [
        new("STT", TabularCellKind.Number, 6),
        new("Số phiếu", Width: 18),
        new("Mã đơn vị gửi mẫu", Width: 12),
        new("Đơn vị gửi mẫu", Width: 30),
        new("Ngày lập", TabularCellKind.DateTime, 17),
        new("Họ và tên", Width: 26),
        new("Giới tính", Width: 9),
        new("Ngày sinh", TabularCellKind.Date, 12),
        new("Dân tộc", Width: 12),
        new("Tôn giáo", Width: 14),
        new("Trình độ văn hóa", Width: 14),
        new("Số căn cước/mã số định danh cá nhân/số hộ chiếu", Width: 22),
        new("Mã thẻ BHYT", Width: 20),
        new("Nghề nghiệp", Width: 16),
        new("Địa chỉ thường trú", Width: 40),
        new("Chỗ ở hiện nay", Width: 40),
        new("Số điện thoại liên lạc", Width: 16),
        new("Người lập", Width: 22),
        new("Trạng thái", Width: 30),
    ];

    /// <summary>Việc tài khoản làm được: đơn vị của tài khoản đơn vị, xem mọi đơn vị, quản lý (hủy phiếu mọi đơn vị).</summary>
    private sealed record Access(Guid UserId, string Name, bool Register, bool ReadAll, bool Manage, SampleUnit? Unit)
    {
        public bool CanCreate => Register && Unit is { IsActive: true };

        public bool CanSee(SampleRegistration registration) => ReadAll || (Unit is { } unit && registration.SampleUnitId == unit.Id);

        public bool CanEdit(SampleRegistration registration) =>
            !registration.IsCancelled && Register && Unit is { IsActive: true } unit && registration.SampleUnitId == unit.Id;

        public bool CanCancel(SampleRegistration registration) => !registration.IsCancelled && (Manage || CanEdit(registration));
    }

    public async Task<Result<SampleContextDto>> GetContextAsync(CancellationToken cancellationToken)
    {
        var access = await AccessAsync(cancellationToken).ConfigureAwait(false);
        if (access.IsFailure)
        {
            return access.Error!;
        }

        var a = access.Value;
        return new SampleContextDto(a.CanCreate, a.ReadAll, a.Manage, a.Unit is { } unit ? SampleUnitService.ToRef(unit) : null);
    }

    public async Task<Result<PagedResult<SampleRegistrationListItemDto>>> SearchAsync(
        SampleRegistrationQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        var access = await AccessAsync(cancellationToken).ConfigureAwait(false);
        if (access.IsFailure)
        {
            return access.Error!;
        }

        var search = BuildSearch(access.Value, query);
        if (search.IsFailure)
        {
            return search.Error!;
        }

        var (page, pageSize) = Paging.Normalize(query.Page, query.PageSize);
        var found = await registrations.SearchAsync(search.Value, page, pageSize, cancellationToken).ConfigureAwait(false);
        var unitById = await UnitsAsync(cancellationToken).ConfigureAwait(false);
        return new PagedResult<SampleRegistrationListItemDto>(
            [.. found.Items.Select(r => ToListItem(r, unitById))], found.Page, found.PageSize, found.TotalCount);
    }

    /// <summary>Chi tiết phiếu (đủ số căn cước, số thẻ BHYT, số điện thoại); ghi nhật ký người xem.</summary>
    public async Task<Result<SampleRegistrationDto>> GetAsync(Guid id, CancellationToken cancellationToken)
    {
        var found = await FindAsync(id, cancellationToken).ConfigureAwait(false);
        if (found.IsFailure)
        {
            return found.Error!;
        }

        var (access, registration) = found.Value;
        AddAudit(AuditActions.SampleRegistrationViewed, registration.Id, null);
        await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return await ToDtoAsync(registration, access, cancellationToken).ConfigureAwait(false);
    }

    public async Task<Result<SampleRegistrationDto>> CreateAsync(SaveSampleRegistrationRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var access = await AccessAsync(cancellationToken).ConfigureAwait(false);
        if (access.IsFailure)
        {
            return access.Error!;
        }

        var a = access.Value;
        if (!a.Register)
        {
            return Error.Forbidden("samples.forbidden", "Chỉ tài khoản của đơn vị gửi mẫu lập được phiếu đăng ký.");
        }

        if (a.Unit is not { } unit)
        {
            return NoUnit;
        }

        if (!unit.IsActive)
        {
            return Error.BusinessRule("samples.unit_inactive", "Đơn vị gửi mẫu đã ngưng dùng, không lập được phiếu mới. Liên hệ bệnh viện.");
        }

        var now = clock.UtcNow;
        SampleRegistration registration;
        try
        {
            var details = Details(request);
            // Kiểm tra trước khi lấy số phiếu: phiếu sai không làm mất số.
            SampleRegistration.Create("CLS-KIEM-TRA", unit.Id, details, a.UserId, a.Name, now, Today(now));
            var number = await numbers.NextAsync(now, cancellationToken).ConfigureAwait(false);
            registration = SampleRegistration.Create(number, unit.Id, details, a.UserId, a.Name, now, Today(now));
        }
        catch (DomainException ex)
        {
            return Error.BusinessRule("samples.rule", ex.Message);
        }

        registrations.Add(registration);
        await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return ToDto(registration, unit, a);
    }

    public async Task<Result<SampleRegistrationDto>> UpdateAsync(
        Guid id, SaveSampleRegistrationRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var found = await FindAsync(id, cancellationToken).ConfigureAwait(false);
        if (found.IsFailure)
        {
            return found.Error!;
        }

        var (access, registration) = found.Value;
        if (!access.CanEdit(registration))
        {
            return registration.IsCancelled
                ? Error.BusinessRule("samples.cancelled", "Phiếu đã hủy, không sửa được.")
                : Error.Forbidden("samples.forbidden", "Chỉ đơn vị gửi mẫu lập phiếu (đơn vị đang dùng) được sửa phiếu.");
        }

        var now = clock.UtcNow;
        try
        {
            registration.Update(Details(request), access.UserId, now, Today(now));
        }
        catch (DomainException ex)
        {
            return Error.BusinessRule("samples.rule", ex.Message);
        }

        await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return await ToDtoAsync(registration, access, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Hủy phiếu lập nhầm (có lý do): đơn vị lập phiếu, hoặc bộ phận nhận mẫu của bệnh viện.</summary>
    public async Task<Result<SampleRegistrationDto>> CancelAsync(
        Guid id, CancelSampleRegistrationRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var found = await FindAsync(id, cancellationToken).ConfigureAwait(false);
        if (found.IsFailure)
        {
            return found.Error!;
        }

        var (access, registration) = found.Value;
        if (!access.CanCancel(registration))
        {
            return registration.IsCancelled
                ? Error.BusinessRule("samples.cancelled", "Phiếu đã hủy.")
                : Error.Forbidden("samples.forbidden", "Chỉ đơn vị lập phiếu hoặc bộ phận nhận mẫu của bệnh viện được hủy phiếu.");
        }

        try
        {
            registration.Cancel(request.Reason, access.UserId, access.Name, clock.UtcNow);
        }
        catch (DomainException ex)
        {
            return Error.BusinessRule("samples.rule", ex.Message);
        }

        await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return await ToDtoAsync(registration, access, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// Danh sách Excel theo bộ lọc (đủ 12 mục của mẫu, đơn vị gửi mẫu, người lập, trạng thái), xếp theo đơn vị rồi giờ lập; ghi nhật ký
    /// bộ lọc và số dòng.
    /// </summary>
    public async Task<Result<SampleFile>> ExportAsync(SampleRegistrationQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        var output = await ForOutputAsync(query, MaxExportRows, "xuất", cancellationToken).ConfigureAwait(false);
        if (output.IsFailure)
        {
            return output.Error!;
        }

        var (access, search, rows, unitById) = output.Value;
        var now = clock.UtcNow;
        var writer = writers.First(w => w.Format == ExportFormat.Xlsx);
        var data = new TabularData(
            "Phiếu đăng ký gửi mẫu",
            Columns,
            ExcelRows(rows, unitById),
            [
                new("Nội dung", "Phiếu đăng ký thông tin người bệnh của đơn vị gửi mẫu cận lâm sàng"),
                new("Đơn vị gửi mẫu", search.UnitId is { } unitId && unitById.TryGetValue(unitId, out var unit) ? UnitText(unit) : "Mọi đơn vị"),
                new("Ngày lập", PeriodText(query)),
                new("Trạng thái", StateText(query.State)),
                new("Từ khóa", search.Keyword ?? "(không)"),
                new("Số phiếu", rows.Count.ToString(CultureInfo.InvariantCulture)),
                new("Người xuất", $"{access.Name} ({currentUser.UserName}), {Local(now)}"),
            ]);
        using var stream = new MemoryStream();
        var written = await writer.WriteAsync(data, stream, cancellationToken).ConfigureAwait(false);
        AddAudit(AuditActions.SampleRegistrationsExported, null, AuditFilter(search, written));
        await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return new SampleFile(stream.ToArray(), writer.ContentType, $"phieu-dang-ky-gui-mau-{Local(now, "yyyyMMdd-HHmm")}.{writer.FileExtension}");
    }

    /// <summary>In một phiếu theo mẫu (PDF A4); ghi nhật ký.</summary>
    public async Task<Result<SampleFile>> PrintAsync(Guid id, CancellationToken cancellationToken)
    {
        var found = await FindAsync(id, cancellationToken).ConfigureAwait(false);
        if (found.IsFailure)
        {
            return found.Error!;
        }

        var (access, registration) = found.Value;
        var unitById = await UnitsAsync(cancellationToken).ConfigureAwait(false);
        var content = await RenderAsync([registration], unitById, access.Name, cancellationToken).ConfigureAwait(false);
        AddAudit(AuditActions.SampleRegistrationsPrinted, registration.Id, new { numbers = new[] { registration.Number } });
        await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return new SampleFile(content, "application/pdf", $"phieu-dang-ky-{registration.Number}.pdf");
    }

    /// <summary>In các phiếu khớp bộ lọc, mỗi phiếu một trang (tối đa <see cref="MaxPrintPages"/> phiếu); ghi nhật ký.</summary>
    public async Task<Result<SampleFile>> PrintManyAsync(SampleRegistrationQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        var output = await ForOutputAsync(query, MaxPrintPages, "in", cancellationToken).ConfigureAwait(false);
        if (output.IsFailure)
        {
            return output.Error!;
        }

        var (access, search, rows, unitById) = output.Value;
        if (rows.Count == 0)
        {
            return Error.BusinessRule("samples.nothing_to_print", "Không có phiếu nào khớp bộ lọc để in.");
        }

        var content = await RenderAsync(rows, unitById, access.Name, cancellationToken).ConfigureAwait(false);
        AddAudit(AuditActions.SampleRegistrationsPrinted, null, AuditFilter(search, rows.Count));
        await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return new SampleFile(content, "application/pdf", $"phieu-dang-ky-gui-mau-{Local(clock.UtcNow, "yyyyMMdd-HHmm")}.pdf");
    }

    private static DateOnly Today(DateTimeOffset nowUtc) => DateOnly.FromDateTime(nowUtc.ToOffset(ConsentFormService.VietnamOffset).DateTime);

    private static string Local(DateTimeOffset utc, string format = "HH:mm dd/MM/yyyy") =>
        utc.ToOffset(ConsentFormService.VietnamOffset).ToString(format, CultureInfo.InvariantCulture);

    private static DateTimeOffset? StartOf(DateOnly? date) =>
        date is { } value ? new DateTimeOffset(value.ToDateTime(TimeOnly.MinValue), ConsentFormService.VietnamOffset) : null;

    private static string UnitText(SampleUnit unit) => $"{unit.Code} – {unit.Name}";

    private static string GenderText(Gender gender) => gender == Gender.Male ? "Nam" : "Nữ";

    private static string PeriodText(SampleRegistrationQuery query) => (query.From, query.To) switch
    {
        ({ } from, { } to) => $"Từ {from:dd/MM/yyyy} đến {to:dd/MM/yyyy}",
        ({ } from, null) => $"Từ {from:dd/MM/yyyy}",
        (null, { } to) => $"Đến {to:dd/MM/yyyy}",
        _ => "Mọi ngày",
    };

    private static string StateText(SampleRegistrationState? state) => state switch
    {
        SampleRegistrationState.Active => "Chưa hủy",
        SampleRegistrationState.Cancelled => "Đã hủy",
        _ => "Tất cả, kể cả phiếu đã hủy",
    };

    private static object AuditFilter(SampleRegistrationSearch search, int rows) => new
    {
        unitId = search.UnitId,
        from = search.FromUtc,
        to = search.ToUtc,
        keyword = search.Keyword is null ? null : "***",
        state = search.State?.ToString(),
        rows,
    };

    private static SampleRegistrationDetails Details(SaveSampleRegistrationRequest request) => new(
        request.FullName,
        request.Gender,
        request.DateOfBirth,
        request.Ethnicity,
        request.Religion,
        request.EducationLevel,
        request.CitizenId,
        request.HealthInsuranceNumber,
        request.Occupation,
        request.PermanentAddress,
        request.CurrentAddress,
        request.PhoneNumber);

    private async Task<Result<Access>> AccessAsync(CancellationToken cancellationToken)
    {
        if (currentUser.UserId is not { } userId)
        {
            return Error.Unauthorized("auth.unauthorized", "Bạn cần đăng nhập.");
        }

        var register = currentUser.HasPermission(Permissions.SamplesRegister);
        var manage = currentUser.HasPermission(Permissions.SamplesManage);
        var readAll = manage || currentUser.HasPermission(Permissions.SamplesRead);
        if (!register && !readAll)
        {
            return Error.Forbidden("samples.forbidden", "Không có quyền xem phiếu đăng ký người bệnh gửi mẫu.");
        }

        // Tài khoản đã ngưng sử dụng, đã xóa (token cũ còn hạn) không thao tác được.
        if (await registrations.GetAccountAsync(userId, cancellationToken).ConfigureAwait(false) is not { } account)
        {
            return Error.Unauthorized("auth.unauthorized", "Tài khoản không còn sử dụng. Đăng nhập lại.");
        }

        SampleUnit? unit = null;
        if (register && account.SampleUnitId is { } unitId)
        {
            unit = await units.GetAsync(unitId, cancellationToken).ConfigureAwait(false);
        }

        return new Access(userId, account.FullName, register, readAll, manage, unit);
    }

    /// <summary>Phiếu trong phạm vi của tài khoản; phiếu của đơn vị khác coi như không có (không lộ là có phiếu).</summary>
    private async Task<Result<(Access Access, SampleRegistration Registration)>> FindAsync(Guid id, CancellationToken cancellationToken)
    {
        var access = await AccessAsync(cancellationToken).ConfigureAwait(false);
        if (access.IsFailure)
        {
            return access.Error!;
        }

        if (!access.Value.ReadAll && access.Value.Unit is null)
        {
            return NoUnit;
        }

        var registration = await registrations.GetAsync(id, cancellationToken).ConfigureAwait(false);
        return registration is not null && access.Value.CanSee(registration) ? (access.Value, registration) : NotFound;
    }

    private static Result<SampleRegistrationSearch> BuildSearch(Access access, SampleRegistrationQuery query)
    {
        Guid? unitId;
        if (access.ReadAll)
        {
            unitId = query.UnitId;
        }
        else if (access.Unit is { } unit)
        {
            // Tài khoản đơn vị luôn chỉ thấy đơn vị của mình, kể cả khi gửi mã đơn vị khác.
            unitId = unit.Id;
        }
        else
        {
            return NoUnit;
        }

        if (query.From is { } from && query.To is { } to && from > to)
        {
            return Error.ValidationField("to", "Ngày kết thúc phải từ ngày bắt đầu trở đi.");
        }

        var keyword = string.IsNullOrWhiteSpace(query.Keyword) ? null : query.Keyword.Trim();
        if (keyword?.Length > MaxKeywordLength)
        {
            return Error.ValidationField("keyword", $"Từ khóa tối đa {MaxKeywordLength} ký tự.");
        }

        if (query.State is { } state && !Enum.IsDefined(state))
        {
            return Error.ValidationField("state", "Trạng thái không hợp lệ.");
        }

        return new SampleRegistrationSearch(unitId, StartOf(query.From), StartOf(query.To?.AddDays(1)), keyword, query.State);
    }

    private async Task<Result<(Access Access, SampleRegistrationSearch Search, IReadOnlyList<SampleRegistration> Rows, IReadOnlyDictionary<Guid, SampleUnit> Units)>> ForOutputAsync(
        SampleRegistrationQuery query, int max, string verb, CancellationToken cancellationToken)
    {
        var access = await AccessAsync(cancellationToken).ConfigureAwait(false);
        if (access.IsFailure)
        {
            return access.Error!;
        }

        var search = BuildSearch(access.Value, query);
        if (search.IsFailure)
        {
            return search.Error!;
        }

        var count = await registrations.CountAsync(search.Value, cancellationToken).ConfigureAwait(false);
        if (count > max)
        {
            return Error.BusinessRule(
                "samples.too_many",
                $"Có {count} phiếu khớp bộ lọc; mỗi lần {verb} tối đa {max} phiếu. Chọn đơn vị hoặc khoảng ngày hẹp hơn.");
        }

        var rows = await registrations.ListForOutputAsync(search.Value, max, cancellationToken).ConfigureAwait(false);
        var unitById = await UnitsAsync(cancellationToken).ConfigureAwait(false);
        return (access.Value, search.Value, rows, unitById);
    }

    private async Task<IReadOnlyDictionary<Guid, SampleUnit>> UnitsAsync(CancellationToken cancellationToken) =>
        (await units.ListAsync(cancellationToken).ConfigureAwait(false)).ToDictionary(u => u.Id);

    private static async IAsyncEnumerable<IReadOnlyList<object?>> ExcelRows(
        IReadOnlyList<SampleRegistration> rows,
        IReadOnlyDictionary<Guid, SampleUnit> unitById,
        [EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        await Task.CompletedTask.ConfigureAwait(false);
        var index = 0;
        foreach (var r in rows)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var unit = unitById.GetValueOrDefault(r.SampleUnitId);
            index++;
            yield return
            [
                index,
                r.Number,
                unit?.Code,
                unit?.Name,
                r.CreatedAtUtc.ToOffset(ConsentFormService.VietnamOffset).DateTime,
                r.FullName,
                GenderText(r.Gender),
                r.DateOfBirth,
                r.Ethnicity,
                r.Religion,
                r.EducationLevel,
                r.CitizenId,
                r.HealthInsuranceNumber,
                r.Occupation,
                r.PermanentAddress,
                r.CurrentAddress,
                r.PhoneNumber,
                r.CreatedByName,
                r.IsCancelled ? $"Đã hủy: {r.CancelReason}" : "Đang dùng",
            ];
        }
    }

    private async Task<byte[]> RenderAsync(
        IReadOnlyList<SampleRegistration> rows, IReadOnlyDictionary<Guid, SampleUnit> unitById, string printedBy, CancellationToken cancellationToken)
    {
        var info = await hospital.ResolveHospitalAsync(cancellationToken).ConfigureAwait(false);
        var logo = await hospital.ResolveLogoAsync(cancellationToken).ConfigureAwait(false);
        var pages = rows.Select(r => new SampleRegistrationPdfPage(
            r.Number,
            unitById.GetValueOrDefault(r.SampleUnitId) is { } unit ? UnitText(unit) : string.Empty,
            r.FullName,
            r.Gender,
            r.DateOfBirth,
            r.Ethnicity,
            r.Religion,
            r.EducationLevel,
            r.CitizenId,
            r.HealthInsuranceNumber,
            r.Occupation,
            r.PermanentAddress,
            r.CurrentAddress,
            r.PhoneNumber,
            $"Người lập: {r.CreatedByName}, lúc {Local(r.CreatedAtUtc)}",
            r.IsCancelled ? $"ĐÃ HỦY lúc {Local(r.CancelledAtUtc!.Value)} ({r.CancelledByName}): {r.CancelReason}" : null)).ToList();
        return pdf.Render(new SampleRegistrationPdfDocument(
            info.ParentAgency, info.Name, logo, pages, $"In lúc {Local(clock.UtcNow)} · {printedBy}"));
    }

    private static SampleRegistrationListItemDto ToListItem(SampleRegistration r, IReadOnlyDictionary<Guid, SampleUnit> unitById)
    {
        var unit = unitById.GetValueOrDefault(r.SampleUnitId);
        return new SampleRegistrationListItemDto(
            r.Id,
            r.Number,
            r.SampleUnitId,
            unit?.Code ?? string.Empty,
            unit?.Name ?? string.Empty,
            r.FullName,
            r.Gender,
            r.DateOfBirth,
            SensitiveMask.CitizenId(r.CitizenId),
            SensitiveMask.PhoneNumber(r.PhoneNumber) ?? string.Empty,
            r.CreatedByName,
            r.CreatedAtUtc,
            r.IsCancelled);
    }

    private async Task<SampleRegistrationDto> ToDtoAsync(SampleRegistration registration, Access access, CancellationToken cancellationToken)
    {
        var unit = await units.GetAsync(registration.SampleUnitId, cancellationToken).ConfigureAwait(false);
        return ToDto(registration, unit, access);
    }

    private static SampleRegistrationDto ToDto(SampleRegistration r, SampleUnit? unit, Access access) => new(
        r.Id,
        r.Number,
        r.SampleUnitId,
        unit?.Code ?? string.Empty,
        unit?.Name ?? string.Empty,
        r.FullName,
        r.Gender,
        r.DateOfBirth,
        r.Ethnicity,
        r.Religion,
        r.EducationLevel,
        r.CitizenId,
        r.HealthInsuranceNumber,
        r.Occupation,
        r.PermanentAddress,
        r.CurrentAddress,
        r.PhoneNumber,
        r.CreatedByName,
        r.CreatedAtUtc,
        r.UpdatedAtUtc,
        r.IsCancelled,
        r.CancelledAtUtc,
        r.CancelledByName,
        r.CancelReason,
        access.CanEdit(r),
        access.CanCancel(r));

    private void AddAudit(string action, Guid? registrationId, object? details)
    {
        var actor = new AuditActor(
            currentUser.UserId, currentUser.UserName, requestContext.IpAddress, requestContext.UserAgent, requestContext.CorrelationId);
        auditLogs.Add(AuditLog.Create(
            clock.UtcNow,
            action,
            actor,
            nameof(SampleRegistration),
            registrationId?.ToString(),
            details is null ? null : JsonSerializer.Serialize(details, AuditJson)));
    }
}
