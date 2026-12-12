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
/// gắn với một đơn vị) lập phiếu trước khi gửi mẫu, sửa, thu hồi phiếu, in phiếu, xuất danh sách của đơn vị mình; không thấy phiếu
/// của đơn vị khác. Bệnh viện (<see cref="Permissions.SamplesRead"/>) xem, in, xuất danh sách mọi đơn vị, lọc theo đơn vị; người quản
/// lý (<see cref="Permissions.SamplesManage"/>) thu hồi được phiếu lập nhầm của mọi đơn vị. Đơn vị của tài khoản đọc từ CSDL mỗi lần
/// (đổi đơn vị, ngưng dùng đơn vị có hiệu lực ngay, không chờ hết phiên đăng nhập). Xem chi tiết, in, xuất có ghi nhật ký.
/// <para>
/// Quyết định 119: người nhận mẫu của bệnh viện (<see cref="Permissions.SamplesReceive"/>) tra phiếu theo số ghi kèm mẫu rồi ghi nhận
/// mẫu; chỉ phiếu còn chờ nhận mẫu (chưa thu hồi, chưa nhận, còn trong hạn nhận mẫu kể từ lúc lập) mới nhận được, nên mẫu chưa có
/// phiếu còn hạn không ghi nhận được. Ghi nhận nhầm thì người quản lý hủy nhận mẫu, có lý do. Đơn vị sửa phiếu khi còn chờ nhận mẫu,
/// thu hồi khi bệnh viện chưa nhận mẫu. Danh sách xuất được Excel và PDF (gom theo đơn vị).
/// </para>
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
    SampleSettingsService sampleSettings,
    IEnumerable<ITabularFileWriter> writers,
    ISampleRegistrationPdfRenderer pdf,
    ISampleRegistrationListPdfRenderer listPdf)
{
    /// <summary>Số phiếu tối đa của một file Excel (lọc hẹp hơn nếu nhiều hơn).</summary>
    public const int MaxExportRows = 20_000;

    /// <summary>Số phiếu tối đa của một lần in (mỗi phiếu một trang).</summary>
    public const int MaxPrintPages = 200;

    /// <summary>Số phiếu tối đa của một danh sách PDF (nhiều hơn thì xuất Excel, hoặc lọc hẹp hơn).</summary>
    public const int MaxListPdfRows = 2_000;

    public const int MaxKeywordLength = 100;

    private const string ListTitle = "DANH SÁCH PHIẾU ĐĂNG KÝ THÔNG TIN NGƯỜI BỆNH GỬI MẪU CẬN LÂM SÀNG";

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
        new("Hạn nhận mẫu", TabularCellKind.DateTime, 17),
        new("Nhận mẫu lúc", TabularCellKind.DateTime, 17),
        new("Người nhận mẫu", Width: 22),
    ];

    /// <summary>
    /// Việc tài khoản làm được: đơn vị của tài khoản đơn vị, xem mọi đơn vị, nhận mẫu, quản lý (thu hồi phiếu mọi đơn vị, hủy nhận
    /// mẫu); <see cref="ValidHours"/> là hạn nhận mẫu đang đặt.
    /// </summary>
    private sealed record Access(
        Guid UserId, string Name, bool Register, bool ReadAll, bool Receive, bool Manage, SampleUnit? Unit, int ValidHours)
    {
        public bool CanCreate => Register && Unit is { IsActive: true };

        public bool CanSee(SampleRegistration registration) => ReadAll || (Unit is { } unit && registration.SampleUnitId == unit.Id);

        /// <summary>Tài khoản của chính đơn vị lập phiếu, đơn vị đang dùng.</summary>
        public bool OwnsActive(SampleRegistration registration) =>
            Register && Unit is { IsActive: true } unit && registration.SampleUnitId == unit.Id;

        /// <summary>Thu hồi: đơn vị lập phiếu, hoặc người quản lý của bệnh viện.</summary>
        public bool MayCancel(SampleRegistration registration) => Manage || OwnsActive(registration);

        public bool CanEdit(SampleRegistration registration, DateTimeOffset nowUtc) =>
            OwnsActive(registration) && registration.StatusAt(nowUtc, ValidHours) == SampleRegistrationStatus.Pending;

        public bool CanCancel(SampleRegistration registration) =>
            !registration.IsCancelled && !registration.IsReceived && MayCancel(registration);

        public bool CanReceive(SampleRegistration registration, DateTimeOffset nowUtc) =>
            Receive && registration.StatusAt(nowUtc, ValidHours) == SampleRegistrationStatus.Pending;

        public bool CanUndoReceive(SampleRegistration registration) => Manage && registration.IsReceived;
    }

    public async Task<Result<SampleContextDto>> GetContextAsync(CancellationToken cancellationToken)
    {
        var access = await AccessAsync(cancellationToken).ConfigureAwait(false);
        if (access.IsFailure)
        {
            return access.Error!;
        }

        var a = access.Value;
        return new SampleContextDto(
            a.CanCreate, a.ReadAll, a.Manage, a.Unit is { } unit ? SampleUnitService.ToRef(unit) : null, a.Receive, a.ValidHours);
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

        var now = clock.UtcNow;
        var search = BuildSearch(access.Value, query, now);
        if (search.IsFailure)
        {
            return search.Error!;
        }

        var (page, pageSize) = Paging.Normalize(query.Page, query.PageSize);
        var found = await registrations.SearchAsync(search.Value, page, pageSize, cancellationToken).ConfigureAwait(false);
        var unitById = await UnitsAsync(cancellationToken).ConfigureAwait(false);
        return new PagedResult<SampleRegistrationListItemDto>(
            [.. found.Items.Select(r => ToListItem(r, unitById, now, access.Value.ValidHours))], found.Page, found.PageSize, found.TotalCount);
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
        return await ToDtoAsync(registration, access, clock.UtcNow, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// Tra phiếu theo số ghi kèm mẫu (quyết định 119): đủ số phiếu (không phân biệt hoa thường), hoặc chỉ số thứ tự ở cuối số phiếu.
    /// Phiếu của đơn vị khác coi như không có. Trả chi tiết như <see cref="GetAsync"/>, có ghi nhật ký người xem.
    /// </summary>
    public async Task<Result<SampleRegistrationDto>> GetByNumberAsync(string? number, CancellationToken cancellationToken)
    {
        var access = await AccessAsync(cancellationToken).ConfigureAwait(false);
        if (access.IsFailure)
        {
            return access.Error!;
        }

        var a = access.Value;
        if (!a.ReadAll && a.Unit is null)
        {
            return NoUnit;
        }

        if (SampleRegistration.NormalizeNumber(number) is not { } text)
        {
            return Error.ValidationField(
                "number", "Nhập số phiếu ghi kèm mẫu, ví dụ CLS-2026-000015 (hoặc chỉ số ở cuối số phiếu: 15).");
        }

        SampleRegistration? registration;
        if (SampleRegistration.NumberSuffixOf(text) is { } suffix)
        {
            var matches = await registrations
                .ListByNumberSuffixAsync(suffix, a.ReadAll ? null : a.Unit!.Id, cancellationToken)
                .ConfigureAwait(false);
            if (matches.Count > 1)
            {
                return Error.BusinessRule(
                    "samples.number_ambiguous", $"Có nhiều phiếu có số cuối {text}. Nhập đủ số phiếu, ví dụ {matches[0].Number}.");
            }

            registration = matches.Count == 1 ? matches[0] : null;
        }
        else
        {
            registration = await registrations.GetByNumberAsync(text, cancellationToken).ConfigureAwait(false);
        }

        if (registration is null || !a.CanSee(registration))
        {
            return Error.NotFound("samples.not_found", $"Không tìm thấy phiếu đăng ký số \"{text}\".");
        }

        AddAudit(AuditActions.SampleRegistrationViewed, registration.Id, null);
        await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return await ToDtoAsync(registration, a, clock.UtcNow, cancellationToken).ConfigureAwait(false);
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
        return ToDto(registration, unit, a, now);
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
        if (!access.OwnsActive(registration))
        {
            return Error.Forbidden("samples.forbidden", "Chỉ đơn vị gửi mẫu lập phiếu (đơn vị đang dùng) được sửa phiếu.");
        }

        var now = clock.UtcNow;
        var status = registration.StatusAt(now, access.ValidHours);
        try
        {
            registration.Update(Details(request), access.UserId, now, Today(now), access.ValidHours);
        }
        catch (DomainException ex)
        {
            return Error.BusinessRule(RuleCode(status), ex.Message);
        }

        await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return await ToDtoAsync(registration, access, now, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// Thu hồi phiếu (có lý do) khi bệnh viện chưa nhận mẫu: đơn vị lập phiếu, hoặc người quản lý của bệnh viện (phiếu lập nhầm).
    /// </summary>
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
        if (!access.MayCancel(registration))
        {
            return Error.Forbidden(
                "samples.forbidden", "Chỉ đơn vị lập phiếu hoặc người quản lý danh mục đơn vị gửi mẫu của bệnh viện được thu hồi phiếu.");
        }

        var now = clock.UtcNow;
        var status = registration.StatusAt(now, access.ValidHours);
        try
        {
            registration.Cancel(request.Reason, access.UserId, access.Name, now);
        }
        catch (DomainException ex)
        {
            // Phiếu quá hạn vẫn thu hồi được: lỗi lúc đó là thiếu lý do.
            return Error.BusinessRule(status == SampleRegistrationStatus.Expired ? "samples.rule" : RuleCode(status), ex.Message);
        }

        await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return await ToDtoAsync(registration, access, now, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// Bệnh viện ghi nhận mẫu theo phiếu (quyết định 119): chỉ phiếu còn chờ nhận mẫu. Phiếu đã thu hồi, đã nhận, đã quá hạn bị từ chối
    /// kèm lý do; ghi nhật ký người nhận.
    /// </summary>
    public async Task<Result<SampleRegistrationDto>> ReceiveAsync(Guid id, CancellationToken cancellationToken)
    {
        var found = await FindAsync(id, cancellationToken).ConfigureAwait(false);
        if (found.IsFailure)
        {
            return found.Error!;
        }

        var (access, registration) = found.Value;
        if (!access.Receive)
        {
            return Error.Forbidden("samples.forbidden", "Chỉ người có quyền Nhận mẫu của bệnh viện ghi nhận mẫu được.");
        }

        var now = clock.UtcNow;
        var status = registration.StatusAt(now, access.ValidHours);
        try
        {
            registration.Receive(access.UserId, access.Name, now, access.ValidHours);
        }
        catch (DomainException ex)
        {
            return Error.BusinessRule(RuleCode(status), ex.Message);
        }

        AddAudit(AuditActions.SampleRegistrationReceived, registration.Id, new { number = registration.Number });
        await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return await ToDtoAsync(registration, access, now, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// Hủy nhận mẫu ghi nhầm (quyết định 119), có lý do: người quản lý của bệnh viện. Phiếu trở lại chờ nhận mẫu (hoặc quá hạn); nhật ký
    /// ghi lý do, người và giờ đã nhận.
    /// </summary>
    public async Task<Result<SampleRegistrationDto>> UndoReceiveAsync(
        Guid id, UndoSampleReceiptRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var found = await FindAsync(id, cancellationToken).ConfigureAwait(false);
        if (found.IsFailure)
        {
            return found.Error!;
        }

        var (access, registration) = found.Value;
        if (!access.Manage)
        {
            return Error.Forbidden(
                "samples.forbidden", "Chỉ người quản lý danh mục đơn vị gửi mẫu của bệnh viện hủy nhận mẫu được.");
        }

        var receivedAtUtc = registration.ReceivedAtUtc;
        var receivedBy = registration.ReceivedByName;
        string reason;
        try
        {
            reason = registration.UndoReceive(request.Reason);
        }
        catch (DomainException ex)
        {
            return Error.BusinessRule(receivedAtUtc is null ? "samples.not_received" : "samples.rule", ex.Message);
        }

        AddAudit(
            AuditActions.SampleRegistrationReceiptUndone,
            registration.Id,
            new { number = registration.Number, reason, receivedAtUtc, receivedBy });
        await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return await ToDtoAsync(registration, access, clock.UtcNow, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// Danh sách Excel theo bộ lọc (đủ 12 mục của mẫu, đơn vị gửi mẫu, người lập, trạng thái, hạn nhận mẫu, giờ và người nhận mẫu), xếp
    /// theo đơn vị rồi giờ lập; ghi nhật ký bộ lọc và số dòng.
    /// </summary>
    public async Task<Result<SampleFile>> ExportAsync(SampleRegistrationQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        var output = await ForOutputAsync(query, MaxExportRows, "xuất", cancellationToken).ConfigureAwait(false);
        if (output.IsFailure)
        {
            return output.Error!;
        }

        var (access, search, rows, unitById, now) = output.Value;
        var writer = writers.First(w => w.Format == ExportFormat.Xlsx);
        var data = new TabularData(
            "Phiếu đăng ký gửi mẫu",
            Columns,
            ExcelRows(rows, unitById, now, access.ValidHours),
            [
                new("Nội dung", "Phiếu đăng ký thông tin người bệnh của đơn vị gửi mẫu cận lâm sàng"),
                new("Đơn vị gửi mẫu", UnitFilterText(search, unitById)),
                new("Ngày lập", PeriodText(query)),
                new("Trạng thái", StateText(query.State)),
                new("Từ khóa", search.Keyword ?? "(không)"),
                new("Hạn nhận mẫu", ValidHoursText(access.ValidHours)),
                new("Số phiếu", rows.Count.ToString(CultureInfo.InvariantCulture)),
                new("Người xuất", $"{access.Name} ({currentUser.UserName}), {Local(now)}"),
            ]);
        using var stream = new MemoryStream();
        var written = await writer.WriteAsync(data, stream, cancellationToken).ConfigureAwait(false);
        AddAudit(AuditActions.SampleRegistrationsExported, null, AuditFilter(search, written, writer.FileExtension));
        await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return new SampleFile(stream.ToArray(), writer.ContentType, $"phieu-dang-ky-gui-mau-{Local(now, "yyyyMMdd-HHmm")}.{writer.FileExtension}");
    }

    /// <summary>
    /// Danh sách PDF theo bộ lọc (quyết định 119): A4 ngang, mỗi đơn vị gửi mẫu một bảng (xếp theo mã đơn vị rồi giờ lập), có số phiếu
    /// từng đơn vị và tổng cộng; tối đa <see cref="MaxListPdfRows"/> phiếu. Ghi nhật ký bộ lọc và số dòng.
    /// </summary>
    public async Task<Result<SampleFile>> ExportPdfAsync(SampleRegistrationQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        var output = await ForOutputAsync(query, MaxListPdfRows, "xuất danh sách PDF", cancellationToken).ConfigureAwait(false);
        if (output.IsFailure)
        {
            return output.Error!;
        }

        var (access, search, rows, unitById, now) = output.Value;
        if (rows.Count == 0)
        {
            return Error.BusinessRule("samples.nothing_to_export", "Không có phiếu nào khớp bộ lọc để xuất danh sách.");
        }

        var info = await hospital.ResolveHospitalAsync(cancellationToken).ConfigureAwait(false);
        var groups = rows
            .GroupBy(r => r.SampleUnitId)
            .Select(g => new SampleRegistrationListPdfGroup(
                unitById.GetValueOrDefault(g.Key) is { } unit ? UnitText(unit) : "(không rõ đơn vị)",
                CountText(g.Select(r => r.StatusAt(now, access.ValidHours))),
                [.. g.Select((r, index) => ToListRow(r, index + 1, now, access.ValidHours))]))
            .ToList();
        List<string> filters =
        [
            $"Đơn vị gửi mẫu: {UnitFilterText(search, unitById)}",
            $"Ngày lập: {PeriodText(query)}",
            $"Trạng thái: {StateText(query.State)}",
        ];
        if (search.Keyword is { } keyword)
        {
            filters.Add($"Từ khóa: {keyword}");
        }

        filters.Add($"Hạn nhận mẫu: {ValidHoursText(access.ValidHours)}");
        var content = listPdf.Render(new SampleRegistrationListPdfDocument(
            info.ParentAgency,
            info.Name,
            ListTitle,
            filters,
            groups,
            $"Tổng cộng: {CountText(rows.Select(r => r.StatusAt(now, access.ValidHours)))} của {groups.Count} đơn vị gửi mẫu.",
            $"Xuất lúc {Local(now)} · {access.Name}"));
        AddAudit(AuditActions.SampleRegistrationsExported, null, AuditFilter(search, rows.Count, "pdf"));
        await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return new SampleFile(content, "application/pdf", $"danh-sach-phieu-gui-mau-{Local(now, "yyyyMMdd-HHmm")}.pdf");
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
        var content = await RenderAsync([registration], unitById, access, clock.UtcNow, cancellationToken).ConfigureAwait(false);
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

        var (access, search, rows, unitById, now) = output.Value;
        if (rows.Count == 0)
        {
            return Error.BusinessRule("samples.nothing_to_print", "Không có phiếu nào khớp bộ lọc để in.");
        }

        var content = await RenderAsync(rows, unitById, access, now, cancellationToken).ConfigureAwait(false);
        AddAudit(AuditActions.SampleRegistrationsPrinted, null, AuditFilter(search, rows.Count));
        await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return new SampleFile(content, "application/pdf", $"phieu-dang-ky-gui-mau-{Local(now, "yyyyMMdd-HHmm")}.pdf");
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
        SampleRegistrationState.Active => "Chưa thu hồi",
        SampleRegistrationState.Cancelled => "Đã thu hồi",
        SampleRegistrationState.Pending => "Chờ nhận mẫu",
        SampleRegistrationState.Expired => "Quá hạn nhận mẫu",
        SampleRegistrationState.Received => "Đã nhận mẫu",
        _ => "Tất cả, kể cả phiếu đã thu hồi",
    };

    private static string StatusText(SampleRegistrationStatus status) => status switch
    {
        SampleRegistrationStatus.Pending => "Chờ nhận mẫu",
        SampleRegistrationStatus.Expired => "Quá hạn",
        SampleRegistrationStatus.Received => "Đã nhận mẫu",
        _ => "Đã thu hồi",
    };

    private static string ValidHoursText(int validHours) => $"{validHours} giờ kể từ lúc lập phiếu";

    private static string UnitFilterText(SampleRegistrationSearch search, IReadOnlyDictionary<Guid, SampleUnit> unitById) =>
        search.UnitId is { } unitId && unitById.TryGetValue(unitId, out var unit) ? UnitText(unit) : "Mọi đơn vị";

    /// <summary>Ví dụ "5 phiếu (đã nhận mẫu 3, chờ nhận mẫu 1, đã thu hồi 1)": chỉ ghi trạng thái có phiếu.</summary>
    private static string CountText(IEnumerable<SampleRegistrationStatus> statuses)
    {
        var all = statuses.ToList();
        SampleRegistrationStatus[] order =
        [
            SampleRegistrationStatus.Received, SampleRegistrationStatus.Pending, SampleRegistrationStatus.Expired,
            SampleRegistrationStatus.Cancelled,
        ];
        var parts = order
            .Select(status => (Status: status, Count: all.Count(s => s == status)))
            .Where(x => x.Count > 0)
            .Select(x => $"{StatusText(x.Status).ToLowerInvariant()} {x.Count}");
        return $"{all.Count} phiếu ({string.Join(", ", parts)})";
    }

    /// <summary>Trạng thái đầy đủ của một phiếu trên danh sách: kèm hạn, giờ và người nhận, hoặc lý do thu hồi.</summary>
    private static string StatusDetail(SampleRegistration r, DateTimeOffset nowUtc, int validHours) => r.StatusAt(nowUtc, validHours) switch
    {
        SampleRegistrationStatus.Pending => $"Chờ nhận mẫu, hạn {Local(r.ReceiveDeadlineUtc(validHours))}",
        SampleRegistrationStatus.Expired => $"Quá hạn từ {Local(r.ReceiveDeadlineUtc(validHours))}",
        SampleRegistrationStatus.Received => $"Đã nhận mẫu {Local(r.ReceivedAtUtc!.Value)} ({r.ReceivedByName})",
        _ => $"Đã thu hồi {Local(r.CancelledAtUtc!.Value)} ({r.CancelledByName}): {r.CancelReason}",
    };

    private static string RuleCode(SampleRegistrationStatus status) => status switch
    {
        SampleRegistrationStatus.Cancelled => "samples.cancelled",
        SampleRegistrationStatus.Received => "samples.received",
        SampleRegistrationStatus.Expired => "samples.expired",
        _ => "samples.rule",
    };

    /// <param name="format">Dạng file khi xuất danh sách (<c>xlsx</c>, <c>pdf</c>); in phiếu thì không ghi.</param>
    private static Dictionary<string, object?> AuditFilter(SampleRegistrationSearch search, int rows, string? format = null)
    {
        var details = new Dictionary<string, object?>(StringComparer.Ordinal)
        {
            ["unitId"] = search.UnitId,
            ["from"] = search.FromUtc,
            ["to"] = search.ToUtc,
            ["keyword"] = search.Keyword is null ? null : "***",
            ["state"] = search.State?.ToString(),
            ["rows"] = rows,
        };
        if (format is not null)
        {
            details["format"] = format;
        }

        return details;
    }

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
        var receive = currentUser.HasPermission(Permissions.SamplesReceive);
        var readAll = manage || receive || currentUser.HasPermission(Permissions.SamplesRead);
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

        var settings = await sampleSettings.CurrentAsync(cancellationToken).ConfigureAwait(false);
        return new Access(userId, account.FullName, register, readAll, receive, manage, unit, settings.ValidHours);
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

    private static Result<SampleRegistrationSearch> BuildSearch(Access access, SampleRegistrationQuery query, DateTimeOffset nowUtc)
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

        return new SampleRegistrationSearch(
            unitId, StartOf(query.From), StartOf(query.To?.AddDays(1)), keyword, query.State, nowUtc.AddHours(-access.ValidHours));
    }

    private async Task<Result<(Access Access, SampleRegistrationSearch Search, IReadOnlyList<SampleRegistration> Rows, IReadOnlyDictionary<Guid, SampleUnit> Units, DateTimeOffset NowUtc)>> ForOutputAsync(
        SampleRegistrationQuery query, int max, string verb, CancellationToken cancellationToken)
    {
        var access = await AccessAsync(cancellationToken).ConfigureAwait(false);
        if (access.IsFailure)
        {
            return access.Error!;
        }

        var now = clock.UtcNow;
        var search = BuildSearch(access.Value, query, now);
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
        return (access.Value, search.Value, rows, unitById, now);
    }

    private async Task<IReadOnlyDictionary<Guid, SampleUnit>> UnitsAsync(CancellationToken cancellationToken) =>
        (await units.ListAsync(cancellationToken).ConfigureAwait(false)).ToDictionary(u => u.Id);

    private static async IAsyncEnumerable<IReadOnlyList<object?>> ExcelRows(
        IReadOnlyList<SampleRegistration> rows,
        IReadOnlyDictionary<Guid, SampleUnit> unitById,
        DateTimeOffset nowUtc,
        int validHours,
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
                r.IsCancelled ? $"Đã thu hồi: {r.CancelReason}" : StatusText(r.StatusAt(nowUtc, validHours)),
                r.ReceiveDeadlineUtc(validHours).ToOffset(ConsentFormService.VietnamOffset).DateTime,
                r.ReceivedAtUtc?.ToOffset(ConsentFormService.VietnamOffset).DateTime,
                r.ReceivedByName,
            ];
        }
    }

    private static SampleRegistrationListPdfRow ToListRow(SampleRegistration r, int index, DateTimeOffset nowUtc, int validHours) => new(
        index,
        r.Number,
        r.FullName,
        GenderText(r.Gender),
        r.DateOfBirth.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture),
        r.CitizenId,
        r.HealthInsuranceNumber,
        r.PhoneNumber,
        r.PermanentAddress,
        Local(r.CreatedAtUtc),
        StatusDetail(r, nowUtc, validHours));

    /// <summary>Dòng tình trạng in trên phiếu còn giá trị: hạn nhận mẫu (chờ nhận mẫu), hoặc đã nhận mẫu (giờ, người nhận).</summary>
    private static string? PrintStatusText(SampleRegistration r, DateTimeOffset nowUtc, int validHours) => r.StatusAt(nowUtc, validHours) switch
    {
        SampleRegistrationStatus.Pending =>
            $"Hạn nhận mẫu: {Local(r.ReceiveDeadlineUtc(validHours))} ({ValidHoursText(validHours)})",
        SampleRegistrationStatus.Received => $"Bệnh viện đã nhận mẫu lúc {Local(r.ReceivedAtUtc!.Value)} ({r.ReceivedByName})",
        _ => null,
    };

    /// <summary>Dòng đỏ in trên phiếu không còn giá trị nhận mẫu: đã thu hồi (người thu hồi, lý do) hoặc đã quá hạn.</summary>
    private static string? PrintAlertText(SampleRegistration r, DateTimeOffset nowUtc, int validHours) => r.StatusAt(nowUtc, validHours) switch
    {
        SampleRegistrationStatus.Cancelled =>
            $"ĐÃ THU HỒI lúc {Local(r.CancelledAtUtc!.Value)} ({r.CancelledByName}): {r.CancelReason}",
        SampleRegistrationStatus.Expired =>
            $"ĐÃ QUÁ HẠN NHẬN MẪU từ {Local(r.ReceiveDeadlineUtc(validHours))}: phiếu không còn giá trị nhận mẫu",
        _ => null,
    };

    private async Task<byte[]> RenderAsync(
        IReadOnlyList<SampleRegistration> rows,
        IReadOnlyDictionary<Guid, SampleUnit> unitById,
        Access access,
        DateTimeOffset nowUtc,
        CancellationToken cancellationToken)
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
            PrintAlertText(r, nowUtc, access.ValidHours),
            PrintStatusText(r, nowUtc, access.ValidHours))).ToList();
        return pdf.Render(new SampleRegistrationPdfDocument(
            info.ParentAgency, info.Name, logo, pages, $"In lúc {Local(nowUtc)} · {access.Name}"));
    }

    private static SampleRegistrationListItemDto ToListItem(
        SampleRegistration r, IReadOnlyDictionary<Guid, SampleUnit> unitById, DateTimeOffset nowUtc, int validHours)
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
            r.IsCancelled,
            r.StatusAt(nowUtc, validHours),
            r.ReceiveDeadlineUtc(validHours),
            r.ReceivedAtUtc,
            r.ReceivedByName);
    }

    private async Task<SampleRegistrationDto> ToDtoAsync(
        SampleRegistration registration, Access access, DateTimeOffset nowUtc, CancellationToken cancellationToken)
    {
        var unit = await units.GetAsync(registration.SampleUnitId, cancellationToken).ConfigureAwait(false);
        return ToDto(registration, unit, access, nowUtc);
    }

    private static SampleRegistrationDto ToDto(SampleRegistration r, SampleUnit? unit, Access access, DateTimeOffset nowUtc) => new(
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
        access.CanEdit(r, nowUtc),
        access.CanCancel(r),
        unit?.IsActive ?? false,
        r.StatusAt(nowUtc, access.ValidHours),
        r.ReceiveDeadlineUtc(access.ValidHours),
        r.ReceivedAtUtc,
        r.ReceivedByName,
        access.CanReceive(r, nowUtc),
        access.CanUndoReceive(r));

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
