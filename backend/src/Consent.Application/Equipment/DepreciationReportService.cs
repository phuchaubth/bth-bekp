using System.Globalization;
using Consent.Application.Abstractions;
using Consent.Application.Common;
using Consent.Application.ConsentForms;
using Consent.Application.Settings;
using Consent.Domain.Authorization;
using Consent.Domain.Equipment;
using Consent.Domain.Exports;
using Consent.Shared;

namespace Consent.Application.Equipment;

/// <summary>
/// Báo cáo và file Excel của hao mòn tài sản cố định (quyết định 91): bảng tính hao mòn năm (Excel, PDF có chỗ ký), sổ tài sản cố định
/// (Excel, có tăng giảm trong năm), thẻ tài sản cố định (PDF từng tài sản), danh sách tài sản đã tính đủ hao mòn và sắp hết thời gian sử
/// dụng (Excel); file Excel nguyên giá và số dư đầu kỳ để Phòng TCKT điền rồi nhập lại; file Excel danh mục loại tài sản của một bộ quy
/// định. Quyền xem, sửa theo <see cref="DepreciationService"/>.
/// </summary>
public sealed class DepreciationReportService(
    DepreciationService depreciation,
    SettingsService hospital,
    ITabularFileReader reader,
    IEnumerable<ITabularFileWriter> writers,
    IDepreciationPdfRenderer pdf,
    IUserRepository users,
    ICurrentUser currentUser,
    IClock clock)
{
    /// <summary>Số dòng tối đa của một file nhập.</summary>
    public const int MaxImportRows = 5000;

    /// <summary>Dung lượng tối đa của file nhập.</summary>
    public const int MaxImportBytes = 1024 * 1024;

    public const string BalanceSheetName = "Số dư đầu kỳ";
    public const string CategorySheetName = "Loại tài sản";
    public const string GuideSheetName = "Hướng dẫn";
    public const string DraftStatusText = "CHƯA CHỐT - số liệu có thể thay đổi";
    public const string EstimateStatusText = "ƯỚC TÍNH - chưa tính hao mòn năm";

    private const int HeaderSearchRows = 10;
    private const string ColumnSpecial = "Tài sản đặc thù";
    private const string ColumnGroup = "Nhóm tài sản";
    private const string ColumnCategoryLife = "Thời gian sử dụng (năm)";
    private const string ColumnRate = "Tỷ lệ hao mòn (% năm)";
    private const string ColumnOrder = "Thứ tự";

    private static readonly CultureInfo Vietnamese = CultureInfo.GetCultureInfo("vi-VN");
    private static readonly string[] YearSigners = ["Người lập biểu", "Kế toán trưởng", "Thủ trưởng đơn vị"];
    private static readonly string[] CardSigners = ["Người lập thẻ", "Kế toán trưởng", "Thủ trưởng đơn vị"];

    private static readonly TabularColumn[] YearColumns =
    [
        new("STT", TabularCellKind.Number, 6),
        new("Mã tài sản", TabularCellKind.Text, 16),
        new("Tên tài sản", TabularCellKind.Text, 36),
        new("Khoa/phòng", TabularCellKind.Text, 24),
        new(ColumnGroup, TabularCellKind.Text, 22),
        new("Loại tài sản", TabularCellKind.Text, 34),
        new("Năm bắt đầu tính", TabularCellKind.Number, 10),
        new(ColumnCategoryLife, TabularCellKind.Number, 10),
        new(ColumnRate, TabularCellKind.Number, 10),
        new("Nguyên giá", TabularCellKind.Number, 16),
        new("Hao mòn lũy kế đầu năm", TabularCellKind.Number, 16),
        new("Hao mòn trong năm", TabularCellKind.Number, 16),
        new("Hao mòn lũy kế cuối năm", TabularCellKind.Number, 16),
        new("Giá trị còn lại", TabularCellKind.Number, 16),
        new("Cách tính", TabularCellKind.Text, 30),
        new("Ghi chú", TabularCellKind.Text, 40),
    ];

    private static readonly TabularColumn[] LedgerColumns =
    [
        new("STT", TabularCellKind.Number, 6),
        new("Mã tài sản", TabularCellKind.Text, 16),
        new("Tên tài sản", TabularCellKind.Text, 36),
        new("Khoa/phòng", TabularCellKind.Text, 24),
        new(ColumnGroup, TabularCellKind.Text, 22),
        new("Loại tài sản", TabularCellKind.Text, 34),
        new("Năm đưa vào sử dụng", TabularCellKind.Number, 10),
        new("Nguyên giá đầu năm", TabularCellKind.Number, 16),
        new("Tăng trong năm", TabularCellKind.Number, 16),
        new("Giảm trong năm", TabularCellKind.Number, 16),
        new("Nguyên giá cuối năm", TabularCellKind.Number, 16),
        new("Hao mòn lũy kế đầu năm", TabularCellKind.Number, 16),
        new("Hao mòn trong năm", TabularCellKind.Number, 16),
        new("Hao mòn lũy kế cuối năm", TabularCellKind.Number, 16),
        new("Giá trị còn lại cuối năm", TabularCellKind.Number, 16),
        new("Ghi chú", TabularCellKind.Text, 30),
    ];

    private static readonly TabularColumn[] AlertColumns =
    [
        new("STT", TabularCellKind.Number, 6),
        new("Mã tài sản", TabularCellKind.Text, 16),
        new("Tên tài sản", TabularCellKind.Text, 36),
        new("Khoa/phòng", TabularCellKind.Text, 24),
        new("Nhóm thiết bị", TabularCellKind.Text, 14),
        new("Loại tài sản", TabularCellKind.Text, 34),
        new("Năm bắt đầu tính", TabularCellKind.Number, 10),
        new(ColumnCategoryLife, TabularCellKind.Number, 10),
        new("Năm hết thời gian sử dụng", TabularCellKind.Number, 12),
        new("Nguyên giá", TabularCellKind.Number, 16),
        new("Giá trị còn lại", TabularCellKind.Number, 16),
        new("Tình trạng", TabularCellKind.Text, 30),
    ];

    private static readonly TabularColumn[] BalanceColumns =
    [
        new(DepreciationService.ColumnAssetCode + " (*)", TabularCellKind.Text, 16),
        new("Tên tài sản", TabularCellKind.Text, 36),
        new("Khoa/phòng", TabularCellKind.Text, 24),
        new("Loại thiết bị", TabularCellKind.Text, 22),
        new(DepreciationService.ColumnCost, TabularCellKind.Number, 16),
        new(DepreciationService.ColumnStartYear, TabularCellKind.Number, 12),
        new(DepreciationService.ColumnOpening, TabularCellKind.Number, 18),
        new(DepreciationService.ColumnCategory, TabularCellKind.Text, 14),
        new(DepreciationService.ColumnLife, TabularCellKind.Number, 14),
        new(ColumnSpecial, TabularCellKind.Text, 12),
    ];

    private static readonly TabularColumn[] CategoryColumns =
    [
        new(DepreciationService.ColumnCategoryCode + " (*)", TabularCellKind.Text, 12),
        new(DepreciationService.ColumnCategoryName + " (*)", TabularCellKind.Text, 60),
        new(ColumnGroup + " (*)", TabularCellKind.Text, 30),
        new(ColumnCategoryLife, TabularCellKind.Number, 14),
        new(ColumnRate, TabularCellKind.Number, 14),
        new(ColumnOrder, TabularCellKind.Number, 10),
    ];

    /// <summary>Bảng tính hao mòn tài sản cố định một năm dạng Excel: xếp theo nhóm tài sản, có dòng cộng từng nhóm và tổng cộng.</summary>
    public async Task<Result<AssetFile>> YearExcelAsync(int year, CancellationToken cancellationToken)
    {
        var export = await depreciation.ExportYearAsync(year, cancellationToken).ConfigureAwait(false);
        if (export.IsFailure)
        {
            return export.Error!;
        }

        var (header, lines) = export.Value;
        var rows = new List<IReadOnlyList<object?>>();
        var number = 0;
        foreach (var group in Groups(lines))
        {
            rows.AddRange(group.Lines.Select(l => (IReadOnlyList<object?>)
            [
                ++number, l.AssetCode, l.AssetName, l.DepartmentName, l.CategoryGroup, l.CategoryName, l.StartYear, l.LifeYears, l.RatePercent,
                Listed(l) ? l.Cost : 0m, l.OpeningAccumulated, l.Amount, l.ClosingAccumulated, l.RemainingValue,
                DepreciationLabels.Basis(l.Basis), l.Issue,
            ]));
            rows.Add(TotalRow($"Cộng {group.Name}", group.Total));
        }

        rows.Add(TotalRow("TỔNG CỘNG", header.Total));
        var properties = await PropertiesAsync(header, cancellationToken).ConfigureAwait(false);
        properties.Add(new("CỘNG THEO KHOA/PHÒNG", "Số tài sản; nguyên giá; hao mòn trong năm; giá trị còn lại (đồng)"));
        properties.AddRange(header.ByDepartment.Select(t => new KeyValuePair<string, string>(
            t.Name, $"{t.Count.ToString("N0", Vietnamese)}; {Money(t.Cost)}; {Money(t.Amount)}; {Money(t.RemainingValue)}")));
        return await WriteAsync(
            new TabularData("Hao mòn " + year.ToString(CultureInfo.InvariantCulture), YearColumns, Rows(rows), properties),
            $"bang-tinh-hao-mon-{year}",
            cancellationToken).ConfigureAwait(false);

        static IReadOnlyList<object?> TotalRow(string name, DepreciationTotalDto t) =>
            [null, null, name, null, null, null, null, null, null, t.Cost, t.OpeningAccumulated, t.Amount, t.ClosingAccumulated, t.RemainingValue, null, null];
    }

    /// <summary>
    /// Sổ tài sản cố định một năm dạng Excel: mỗi tài sản một dòng với nguyên giá đầu năm, tăng, giảm trong năm (mua mới, thay đổi nguyên
    /// giá, thanh lý), nguyên giá cuối năm, hao mòn và giá trị còn lại.
    /// </summary>
    public async Task<Result<AssetFile>> LedgerExcelAsync(int year, CancellationToken cancellationToken)
    {
        var export = await depreciation.ExportYearAsync(year, cancellationToken).ConfigureAwait(false);
        if (export.IsFailure)
        {
            return export.Error!;
        }

        var (header, lines) = export.Value;
        var rows = new List<IReadOnlyList<object?>>();
        var number = 0;
        decimal opening = 0, increase = 0, decrease = 0, closing = 0;
        foreach (var l in Groups(lines).SelectMany(g => g.Lines))
        {
            var end = Listed(l) ? l.Cost : 0m;
            var start = end - l.CostIncrease + l.CostDecrease;
            opening += start;
            increase += l.CostIncrease;
            decrease += l.CostDecrease;
            closing += end;
            rows.Add(
            [
                ++number, l.AssetCode, l.AssetName, l.DepartmentName, l.CategoryGroup, l.CategoryName, l.StartYear, start, l.CostIncrease, l.CostDecrease, end,
                l.OpeningAccumulated, l.Amount, l.ClosingAccumulated, l.RemainingValue, LedgerNote(l),
            ]);
        }

        rows.Add(
        [
            null, null, "TỔNG CỘNG", null, null, null, null, opening, increase, decrease, closing,
            header.Total.OpeningAccumulated, header.Total.Amount, header.Total.ClosingAccumulated, header.Total.RemainingValue, null,
        ]);
        var properties = await PropertiesAsync(header, cancellationToken).ConfigureAwait(false);
        return await WriteAsync(
            new TabularData("Sổ TSCĐ " + year.ToString(CultureInfo.InvariantCulture), LedgerColumns, Rows(rows), properties),
            $"so-tai-san-co-dinh-{year}",
            cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Bảng tính hao mòn tài sản cố định một năm dạng PDF (A4 ngang), có chỗ ký.</summary>
    public async Task<Result<AssetFile>> YearPdfAsync(int year, CancellationToken cancellationToken)
    {
        var export = await depreciation.ExportYearAsync(year, cancellationToken).ConfigureAwait(false);
        if (export.IsFailure)
        {
            return export.Error!;
        }

        var (header, lines) = export.Value;
        var info = await hospital.ResolveHospitalAsync(cancellationToken).ConfigureAwait(false);
        var logo = await hospital.ResolveLogoAsync(cancellationToken).ConfigureAwait(false);
        var notes = new List<string>
        {
            "Hao mòn tính mỗi năm một lần theo nguyên giá và tỷ lệ hao mòn của loại tài sản; tài sản dùng từ trước tính theo giá trị còn lại chia số năm sử dụng còn lại.",
        };
        if (header.ToolCount > 0)
        {
            notes.Add($"Có {header.ToolCount.ToString("N0", Vietnamese)} thiết bị dưới tiêu chuẩn tài sản cố định (công cụ, dụng cụ) không vào bảng này.");
        }

        if (header.MissingCount > 0)
        {
            notes.Add($"Có {header.MissingCount.ToString("N0", Vietnamese)} tài sản thiếu thông tin nên chưa tính hao mòn (cột Cách tính ghi \"Thiếu thông tin\").");
        }

        var document = new DepreciationYearDocument(
            info.ParentAgency,
            info.Name,
            logo,
            year,
            header.RegulationName ?? string.Empty,
            StatusText(header),
            Groups(lines),
            header.Total,
            header.ByDepartment,
            notes,
            YearSigners,
            await PrintedTextAsync(cancellationToken).ConfigureAwait(false));
        return new AssetFile(pdf.RenderYear(document), "application/pdf", $"bang-tinh-hao-mon-{year}.pdf");
    }

    /// <summary>Thẻ tài sản cố định của một tài sản dạng PDF: thông tin chung, thay đổi nguyên giá, hao mòn qua các năm.</summary>
    public async Task<Result<AssetFile>> AssetCardPdfAsync(Guid assetId, CancellationToken cancellationToken)
    {
        var found = await depreciation.GetAssetAsync(assetId, cancellationToken).ConfigureAwait(false);
        if (found.IsFailure)
        {
            return found.Error!;
        }

        var asset = found.Value;
        var line = asset.Current ?? asset.Years.FirstOrDefault()?.Line;
        var info = await hospital.ResolveHospitalAsync(cancellationToken).ConfigureAwait(false);
        var logo = await hospital.ResolveLogoAsync(cancellationToken).ConfigureAwait(false);
        var fields = new List<AssetCardField>
        {
            new("Mã tài sản", asset.AssetCode),
            new("Tên tài sản", asset.AssetName),
            new("Phân loại", asset.Classification is { } classification ? DepreciationLabels.Classification(classification) : "Chưa xác định"),
            new("Khoa/phòng sử dụng", line?.DepartmentName ?? string.Empty),
            new("Loại thiết bị", line?.TypeName ?? string.Empty),
            new("Loại tài sản", line?.CategoryName is { } category ? $"{line.CategoryCode} - {category}" : string.Empty),
            new("Năm bắt đầu tính hao mòn", line?.StartYear?.ToString(CultureInfo.InvariantCulture) ?? string.Empty),
            new("Thời gian sử dụng", line?.LifeYears is { } life ? $"{life} năm" : string.Empty),
            new("Tỷ lệ hao mòn", line?.RatePercent is { } rate ? rate.ToString("0.##", Vietnamese) + "% năm" : string.Empty),
            new("Nguyên giá hiện tại", Money(asset.Cost) + " đồng"),
            new("Bộ quy định áp dụng", asset.RegulationName ?? string.Empty),
        };
        if (asset.Finance is { OpeningYear: { } openingYear, OpeningAccumulated: { } openingAmount })
        {
            fields.Add(new($"Hao mòn lũy kế đến 31/12/{openingYear}", Money(openingAmount) + " đồng"));
        }

        var document = new AssetCardDocument(
            info.ParentAgency,
            info.Name,
            logo,
            asset.AssetCode,
            asset.AssetName,
            fields,
            [
                .. asset.CostChanges
                    .OrderBy(c => c.ChangedOn)
                    .ThenBy(c => c.RecordedAtUtc)
                    .Select(c => new AssetCardChange(c.ChangedOn, DepreciationLabels.Reason(c.Reason), c.Amount, c.CostAfter, c.DocumentNumber)),
            ],
            [
                .. asset.Years
                    .OrderBy(y => y.Year)
                    .Select(y => new AssetCardYear(
                        y.Year,
                        Listed(y.Line) ? y.Line.Cost : 0m,
                        y.Line.Amount,
                        y.Line.ClosingAccumulated,
                        y.Line.RemainingValue,
                        y.Estimated ? "Ước tính" : y.Closed ? "Đã chốt" : "Chưa chốt")),
            ],
            CardSigners,
            await PrintedTextAsync(cancellationToken).ConfigureAwait(false));
        return new AssetFile(pdf.RenderCard(document), "application/pdf", $"the-tai-san-{FileSafe(asset.AssetCode)}.pdf");
    }

    /// <summary>Tài sản đã tính đủ hao mòn còn sử dụng và tài sản sắp hết thời gian sử dụng, dạng Excel.</summary>
    public async Task<Result<AssetFile>> AlertsExcelAsync(EquipmentGroup? group, CancellationToken cancellationToken)
    {
        var alerts = await depreciation.AlertsAsync(group, cancellationToken).ConfigureAwait(false);
        if (alerts.IsFailure)
        {
            return alerts.Error!;
        }

        var number = 0;
        var rows = alerts.Value.Items.Select(a => (IReadOnlyList<object?>)
        [
            ++number, a.AssetCode, a.AssetName, a.DepartmentName, EquipmentType.GroupLabel(a.Group), a.CategoryName, a.StartYear, a.LifeYears, a.EndYear, a.Cost,
            a.RemainingValue, a.FullyDepreciated ? "Đã tính đủ hao mòn, còn sử dụng" : "Sắp hết thời gian sử dụng",
        ]).ToList();
        var exportedAt = clock.UtcNow.ToOffset(ConsentFormService.VietnamOffset);
        List<KeyValuePair<string, string>> properties =
        [
            new("Năm", alerts.Value.Year.ToString(CultureInfo.InvariantCulture)),
            new("Nhóm thiết bị", group is { } g ? EquipmentType.GroupLabel(g) : "Tất cả"),
            new("Đã tính đủ hao mòn, còn sử dụng", alerts.Value.FullyDepreciatedCount.ToString("N0", Vietnamese)),
            new("Sắp hết thời gian sử dụng", alerts.Value.ExpiringCount.ToString("N0", Vietnamese)),
            new("Người xuất", await ActorNameAsync(cancellationToken).ConfigureAwait(false)),
            new("Thời điểm xuất", exportedAt.ToString("dd/MM/yyyy HH:mm", CultureInfo.InvariantCulture)),
        ];
        return await WriteAsync(
            new TabularData("Tài sản cần chú ý", AlertColumns, Rows(rows), properties),
            $"tai-san-het-hao-mon-{exportedAt:yyyyMMdd-HHmm}",
            cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// File Excel nguyên giá và số dư đầu kỳ: mọi tài sản chưa thanh lý với số đang có; Phòng TCKT điền nguyên giá theo sổ kế toán, năm
    /// bắt đầu tính, hao mòn lũy kế rồi nhập lại. Trang Hướng dẫn ghi cách điền và các mã loại tài sản.
    /// </summary>
    public async Task<Result<AssetFile>> BalanceFileAsync(CancellationToken cancellationToken)
    {
        var balances = await depreciation.ListBalancesAsync(cancellationToken).ConfigureAwait(false);
        if (balances.IsFailure)
        {
            return balances.Error!;
        }

        var rows = balances.Value.Select(b => (IReadOnlyList<object?>)
        [
            b.AssetCode, b.AssetName, b.DepartmentName, b.TypeName, b.Cost, b.StartYear, b.OpeningAccumulated, b.CategoryCode, b.LifeYears,
            b.Special ? "Có" : null,
        ]).ToList();
        var guide = new List<KeyValuePair<string, string>>
        {
            new("Cách dùng", $"Mỗi dòng ở trang \"{BalanceSheetName}\" là một tài sản đã có trên phần mềm, tìm theo cột Mã tài sản. Điền số theo sổ kế toán rồi "
                + "nhập lại file ở trang Hao mòn tài sản, thẻ Nguyên giá và số dư. Dòng không cần sửa có thể xóa."),
            new("Ô để trống", "Ô để trống là giữ nguyên số đang có trên phần mềm (không xóa số cũ)."),
            new("Kiểm tra trước khi nhập", "Phần mềm kiểm tra cả file trước: có lỗi thì không ghi dòng nào và liệt kê lỗi theo số dòng."),
            new(DepreciationService.ColumnCost, "Nguyên giá theo sổ kế toán, số nguyên đồng."),
            new(DepreciationService.ColumnStartYear, "Năm đưa tài sản vào sử dụng; để trống thì lấy năm của ngày đưa vào sử dụng (hoặc ngày mua) trên hồ sơ thiết bị."),
            new(DepreciationService.ColumnOpening, "Hao mòn lũy kế đến 31/12 của năm chọn khi nhập (năm liền trước năm đầu tiên tính hao mòn trên phần mềm)."),
            new(DepreciationService.ColumnCategory, "Chỉ ghi khi tài sản thuộc loại tài sản khác với loại đã gắn cho loại thiết bị; ghi mã ở danh sách bên dưới."),
            new(DepreciationService.ColumnLife, "Chỉ ghi khi tài sản có thời gian sử dụng riêng (loại tài sản không có thời gian chung, tài sản mua đã qua sử dụng…)."),
            new(ColumnSpecial, "Ghi \"Có\" với tài sản cố định đặc thù (không tính hao mòn); ghi \"Không\" để bỏ đánh dấu."),
            new("Tài sản đã chốt", "Tài sản đã có hao mòn năm chốt thì nguyên giá, năm bắt đầu và số dư không sửa được bằng file."),
            new("MÃ LOẠI TÀI SẢN", "Mã (cột trái) và tên loại tài sản của bộ quy định đang áp dụng."),
        };
        var regulations = await depreciation.ListRegulationsAsync(cancellationToken).ConfigureAwait(false);
        var today = DateOnly.FromDateTime(clock.UtcNow.ToOffset(ConsentFormService.VietnamOffset).DateTime);
        if (regulations.IsSuccess && regulations.Value.FirstOrDefault(r => r.AppliesFromYear <= today.Year) is { } current
            && await depreciation.GetRegulationAsync(current.Id, cancellationToken).ConfigureAwait(false) is { IsSuccess: true } detail)
        {
            guide.AddRange(detail.Value.Categories.Select(c => new KeyValuePair<string, string>(
                c.Code, c.LifeYears is { } life ? $"{c.Name} ({life} năm)" : $"{c.Name} (thời gian sử dụng riêng từng tài sản)")));
        }

        return await WriteAsync(new TabularData(BalanceSheetName, BalanceColumns, Rows(rows), guide, GuideSheetName), "so-du-dau-ky-tai-san", cancellationToken)
            .ConfigureAwait(false);
    }

    /// <summary>Đọc file Excel nguyên giá và số dư đầu kỳ rồi kiểm tra hoặc nhập (xem <see cref="DepreciationService.ImportBalancesAsync"/>).</summary>
    public async Task<Result<BalanceImportResultDto>> ImportBalancesAsync(ImportBalancesRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (!currentUser.HasPermission(Permissions.EquipmentFinance))
        {
            return Error.Forbidden("equipment.forbidden", "Chỉ Phòng Tài chính kế toán thực hiện được thao tác này.");
        }

        var read = Read(request.ContentBase64, BalanceSheetName, [DepreciationService.ColumnAssetCode]);
        if (read.Error is { } error)
        {
            return error;
        }

        var (rows, columns) = read;
        var errors = new List<AssetImportErrorDto>();
        var parsed = new List<BalanceImportRow>();
        foreach (var row in rows!)
        {
            var before = errors.Count;
            object? Cell(string name) => columns!.TryGetValue(AssetSheet.Normalize(name), out var index) && index < row.Cells.Count ? row.Cells[index] : null;
            var cost = Amount(Cell(DepreciationService.ColumnCost), row.Number, DepreciationService.ColumnCost, errors);
            var opening = Amount(Cell(DepreciationService.ColumnOpening), row.Number, DepreciationService.ColumnOpening, errors);
            var start = Whole(Cell(DepreciationService.ColumnStartYear), row.Number, DepreciationService.ColumnStartYear, errors);
            var life = Whole(Cell(DepreciationService.ColumnLife), row.Number, DepreciationService.ColumnLife, errors);
            var special = Flag(Cell(ColumnSpecial), row.Number, errors);
            if (errors.Count == before)
            {
                parsed.Add(new BalanceImportRow(
                    row.Number,
                    AssetSheet.Text(Cell(DepreciationService.ColumnAssetCode), multiline: false),
                    cost,
                    start,
                    opening,
                    AssetSheet.Text(Cell(DepreciationService.ColumnCategory), multiline: false),
                    life,
                    special));
            }
        }

        var result = await depreciation.ImportBalancesAsync(parsed, request.OpeningYear, request.Commit && errors.Count == 0, cancellationToken).ConfigureAwait(false);
        if (result.IsFailure || errors.Count == 0)
        {
            return result;
        }

        return result.Value with { RowCount = rows.Count, Errors = [.. errors.Concat(result.Value.Errors).OrderBy(e => e.Row)] };
    }

    /// <summary>Danh mục loại tài sản của một bộ quy định dạng Excel (cũng là file mẫu để nhập danh mục).</summary>
    public async Task<Result<AssetFile>> CategoryFileAsync(Guid regulationId, CancellationToken cancellationToken)
    {
        var detail = await depreciation.GetRegulationAsync(regulationId, cancellationToken).ConfigureAwait(false);
        if (detail.IsFailure)
        {
            return detail.Error!;
        }

        var rows = detail.Value.Categories
            .Select(c => (IReadOnlyList<object?>)[c.Code, c.Name, c.GroupName, c.LifeYears, c.RatePercent, c.SortOrder])
            .ToList();
        List<KeyValuePair<string, string>> guide =
        [
            new("Bộ quy định", detail.Value.Regulation.Name),
            new("Cách dùng", $"Mỗi dòng ở trang \"{CategorySheetName}\" là một loại tài sản. Nhập file: mã đã có thì cập nhật, mã mới thì thêm, loại không có trong file giữ nguyên."),
            new(DepreciationService.ColumnCategoryCode, "Chữ in hoa, chữ số, dấu chấm, gạch nối; tối đa 20 ký tự. Mã giữ ổn định giữa các bộ quy định để tài sản chọn loại riêng không phải chọn lại."),
            new(ColumnCategoryLife, "Thời gian sử dụng để tính hao mòn; để trống với loại mà từng tài sản có thời gian sử dụng riêng."),
            new(ColumnRate, "Tỷ lệ hao mòn theo phụ lục; để trống thì phần mềm lấy 100 chia thời gian sử dụng, làm tròn 2 chữ số thập phân."),
            new(ColumnOrder, "Thứ tự hiển thị; để trống thì xếp cuối."),
        ];
        return await WriteAsync(new TabularData(CategorySheetName, CategoryColumns, Rows(rows), guide, GuideSheetName), "danh-muc-loai-tai-san", cancellationToken)
            .ConfigureAwait(false);
    }

    /// <summary>Đọc file Excel danh mục loại tài sản rồi kiểm tra hoặc nhập vào bộ quy định (bộ đã dùng để chốt thì không nhập được).</summary>
    public async Task<Result<CategoryImportResultDto>> ImportCategoriesAsync(Guid regulationId, ImportAssetsRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (!currentUser.HasPermission(Permissions.EquipmentFinance))
        {
            return Error.Forbidden("equipment.forbidden", "Chỉ Phòng Tài chính kế toán thực hiện được thao tác này.");
        }

        var read = Read(request.ContentBase64, CategorySheetName, [DepreciationService.ColumnCategoryCode, DepreciationService.ColumnCategoryName]);
        if (read.Error is { } error)
        {
            return error;
        }

        var (rows, columns) = read;
        var errors = new List<AssetImportErrorDto>();
        var parsed = new List<CategoryImportRow>();
        foreach (var row in rows!)
        {
            var before = errors.Count;
            object? Cell(string name) => columns!.TryGetValue(AssetSheet.Normalize(name), out var index) && index < row.Cells.Count ? row.Cells[index] : null;
            var life = Whole(Cell(ColumnCategoryLife), row.Number, ColumnCategoryLife, errors);
            var order = Whole(Cell(ColumnOrder), row.Number, ColumnOrder, errors);
            var rate = Rate(Cell(ColumnRate), row.Number, errors);
            if (errors.Count == before)
            {
                parsed.Add(new CategoryImportRow(
                    row.Number,
                    AssetSheet.Text(Cell(DepreciationService.ColumnCategoryCode), multiline: false),
                    AssetSheet.Text(Cell(DepreciationService.ColumnCategoryName), multiline: false),
                    AssetSheet.Text(Cell(ColumnGroup), multiline: false),
                    life,
                    rate,
                    order));
            }
        }

        var result = await depreciation.ImportCategoriesAsync(regulationId, parsed, request.Commit && errors.Count == 0, cancellationToken).ConfigureAwait(false);
        if (result.IsFailure || errors.Count == 0)
        {
            return result;
        }

        return result.Value with { RowCount = rows.Count, Errors = [.. errors.Concat(result.Value.Errors).OrderBy(e => e.Row)] };
    }

    /// <summary>Các dòng xếp theo nhóm tài sản (nhóm chưa xác định xếp cuối), trong nhóm theo mã; kèm dòng cộng từng nhóm.</summary>
    internal static List<DepreciationDocumentGroup> Groups(IReadOnlyList<DepreciationLineDto> lines) =>
    [
        .. lines
            .GroupBy(l => l.CategoryGroup ?? DepreciationService.UnclassifiedGroup)
            .OrderBy(g => g.Key == DepreciationService.UnclassifiedGroup)
            .ThenBy(g => g.Key, StringComparer.Create(Vietnamese, ignoreCase: true))
            .Select(g =>
            {
                var items = g.OrderBy(l => l.AssetCode, StringComparer.Ordinal).ToList();
                return new DepreciationDocumentGroup(g.Key, items, DepreciationService.Total(g.Key, items));
            }),
    ];

    /// <summary>Tài sản còn trên sổ cuối năm (tài sản thanh lý trong năm đã ghi giảm hết nguyên giá).</summary>
    private static bool Listed(DepreciationLineDto line) => line.Basis != DepreciationBasis.Disposed;

    private static string? LedgerNote(DepreciationLineDto l) => l.Basis switch
    {
        DepreciationBasis.Disposed => "Thanh lý, ghi giảm trong năm",
        DepreciationBasis.Special => "Tài sản cố định đặc thù",
        DepreciationBasis.NotUsable => "Hư hỏng không tiếp tục sử dụng được",
        DepreciationBasis.FullyDepreciated => "Đã tính đủ hao mòn",
        DepreciationBasis.Missing => l.Issue,
        _ => null,
    };

    private static string? StatusText(DepreciationYearDto header) =>
        header.Estimated ? EstimateStatusText : header.Period?.Status == DepreciationPeriodStatus.Closed ? null : DraftStatusText;

    private async Task<List<KeyValuePair<string, string>>> PropertiesAsync(DepreciationYearDto header, CancellationToken cancellationToken)
    {
        var exportedAt = clock.UtcNow.ToOffset(ConsentFormService.VietnamOffset);
        return
        [
            new("Năm", header.Year.ToString(CultureInfo.InvariantCulture)),
            new("Bộ quy định áp dụng", header.RegulationName ?? "Chưa có"),
            new("Trạng thái", header.Estimated
                ? "Ước tính theo dữ liệu hiện tại (chưa tính hao mòn năm)"
                : header.Period?.Status == DepreciationPeriodStatus.Closed ? "Đã chốt" : "Đã tính, chưa chốt"),
            new("Số tài sản cố định", header.Total.Count.ToString("N0", Vietnamese)),
            new("Công cụ, dụng cụ (không vào sổ)", header.ToolCount.ToString("N0", Vietnamese)),
            new("Tài sản thiếu thông tin", header.MissingCount.ToString("N0", Vietnamese)),
            new("Người xuất", await ActorNameAsync(cancellationToken).ConfigureAwait(false)),
            new("Thời điểm xuất", exportedAt.ToString("dd/MM/yyyy HH:mm", CultureInfo.InvariantCulture)),
        ];
    }

    private async Task<string> PrintedTextAsync(CancellationToken cancellationToken)
    {
        var now = clock.UtcNow.ToOffset(ConsentFormService.VietnamOffset);
        return $"In lúc {now:HH:mm} ngày {now:dd/MM/yyyy} bởi {await ActorNameAsync(cancellationToken).ConfigureAwait(false)}";
    }

    private async Task<string> ActorNameAsync(CancellationToken cancellationToken)
    {
        var user = currentUser.UserId is { } id ? await users.GetByIdAsync(id, cancellationToken).ConfigureAwait(false) : null;
        return user?.FullName ?? currentUser.UserName ?? "Không rõ";
    }

    private sealed record ReadResult(IReadOnlyList<TabularSheetRow>? Rows, Dictionary<string, int>? Columns, Error? Error)
    {
        public void Deconstruct(out IReadOnlyList<TabularSheetRow>? rows, out Dictionary<string, int>? columns)
        {
            rows = Rows;
            columns = Columns;
        }
    }

    /// <summary>Đọc file: tìm dòng tiêu đề (10 dòng đầu) có đủ các cột bắt buộc; trả về các dòng dữ liệu và vị trí cột theo tiêu đề đã chuẩn hóa.</summary>
    private ReadResult Read(string? contentBase64, string sheetName, string[] required)
    {
        var bytes = Decode(contentBase64);
        if (bytes is null)
        {
            return new(null, null, Error.ValidationField("file", "Chọn file Excel (.xlsx) để nhập."));
        }

        if (bytes.Length > MaxImportBytes)
        {
            return new(null, null, Error.ValidationField("file", "File quá 1 MB; hãy chia thành nhiều file nhỏ hơn."));
        }

        TabularSheet sheet;
        try
        {
            sheet = reader.ReadXlsx(bytes, sheetName, MaxImportRows + HeaderSearchRows);
        }
        catch (TabularFileException ex)
        {
            return new(null, null, Error.ValidationField("file", ex.Message));
        }

        for (var i = 0; i < Math.Min(HeaderSearchRows, sheet.Rows.Count); i++)
        {
            var columns = new Dictionary<string, int>(StringComparer.Ordinal);
            var cells = sheet.Rows[i].Cells;
            for (var c = 0; c < cells.Count; c++)
            {
                if (cells[c] is string text && AssetSheet.Normalize(text) is { Length: > 0 } key)
                {
                    columns.TryAdd(key, c);
                }
            }

            if (required.All(name => columns.ContainsKey(AssetSheet.Normalize(name))))
            {
                var rows = sheet.Rows.Skip(i + 1).ToList();
                return rows.Count switch
                {
                    0 => new(null, null, Error.ValidationField("file", "File không có dòng dữ liệu nào dưới dòng tiêu đề.")),
                    > MaxImportRows => new(null, null, Error.ValidationField(
                        "file", $"File có {rows.Count.ToString("N0", Vietnamese)} dòng; mỗi lần nhập tối đa {MaxImportRows.ToString("N0", Vietnamese)} dòng.")),
                    _ => new(rows, columns, null),
                };
            }
        }

        return new(null, null, Error.ValidationField(
            "file", $"Không thấy dòng tiêu đề có cột \"{string.Join("\", \"", required)}\" ở 10 dòng đầu. Hãy dùng file Excel tải từ phần mềm."));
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
            return new byte[MaxImportBytes + 1];
        }

        var buffer = new byte[(payload.Length * 3 / 4) + 3];
        return Convert.TryFromBase64String(payload, buffer, out var written) && written > 0 ? buffer[..written] : null;
    }

    /// <summary>Số tiền (đồng) ở một ô; ô trống là null.</summary>
    private static decimal? Amount(object? value, int row, string column, List<AssetImportErrorDto> errors)
    {
        if (AssetSheet.Text(value, multiline: false) is null)
        {
            return null;
        }

        var (amount, error) = AssetSheet.Money(value);
        if (error is null)
        {
            return amount;
        }

        errors.Add(new(row, column, $"Không đọc được số tiền ở cột {column} (ghi số đồng từ 0 đến 100.000.000.000, ví dụ 15000000)."));
        return null;
    }

    /// <summary>Số nguyên (năm, số năm, thứ tự) ở một ô; ô trống là null.</summary>
    private static int? Whole(object? value, int row, string column, List<AssetImportErrorDto> errors)
    {
        switch (value)
        {
            case null:
                return null;
            case double number when Math.Floor(number) == number && number is >= 0 and <= 100_000:
                return (int)number;
            case string text when string.IsNullOrWhiteSpace(text):
                return null;
            case string text when int.TryParse(text.Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out var parsed) && parsed <= 100_000:
                return parsed;
            default:
                errors.Add(new(row, column, $"Cột {column} phải là số nguyên."));
                return null;
        }
    }

    /// <summary>Tỷ lệ hao mòn (%): số của Excel, hoặc chữ "14,29", "14.29".</summary>
    private static decimal? Rate(object? value, int row, List<AssetImportErrorDto> errors)
    {
        switch (value)
        {
            case null:
                return null;
            case double number when number is > 0 and <= 100:
                return Math.Round((decimal)number, 2, MidpointRounding.AwayFromZero);
            case string text when string.IsNullOrWhiteSpace(text):
                return null;
            case string text when decimal.TryParse(
                text.Trim().TrimEnd('%').Replace(',', '.'), NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var parsed) && parsed is > 0 and <= 100:
                return Math.Round(parsed, 2, MidpointRounding.AwayFromZero);
            default:
                errors.Add(new(row, ColumnRate, "Tỷ lệ hao mòn là số lớn hơn 0 đến 100 (ví dụ 14,29)."));
                return null;
        }
    }

    /// <summary>Cột Tài sản đặc thù: "Có", "x" là đúng; "Không" là sai; trống là giữ nguyên.</summary>
    private static bool? Flag(object? value, int row, List<AssetImportErrorDto> errors)
    {
        var text = AssetSheet.Text(value, multiline: false);
        switch (AssetSheet.Normalize(text))
        {
            case "":
                return null;
            case "có" or "co" or "x" or "yes" or "1":
                return true;
            case "không" or "khong" or "no" or "0":
                return false;
            default:
                errors.Add(new(row, ColumnSpecial, "Cột Tài sản đặc thù ghi \"Có\", \"Không\" hoặc để trống."));
                return null;
        }
    }

    private async Task<Result<AssetFile>> WriteAsync(TabularData data, string fileName, CancellationToken cancellationToken)
    {
        var writer = writers.First(w => w.Format == ExportFormat.Xlsx);
        using var stream = new MemoryStream();
        await writer.WriteAsync(data, stream, cancellationToken).ConfigureAwait(false);
        return new AssetFile(stream.ToArray(), writer.ContentType, $"{fileName}.{writer.FileExtension}");
    }

    private static async IAsyncEnumerable<IReadOnlyList<object?>> Rows(IEnumerable<IReadOnlyList<object?>> rows)
    {
        foreach (var row in rows)
        {
            yield return row;
        }

        await Task.CompletedTask.ConfigureAwait(false);
    }

    private static string Money(decimal value) => DepreciationService.Money(value);

    private static string FileSafe(string code) => new([.. code.Select(c => char.IsAsciiLetterOrDigit(c) || c is '-' or '_' ? c : '-')]);
}
