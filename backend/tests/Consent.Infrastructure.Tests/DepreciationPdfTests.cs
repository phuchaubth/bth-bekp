using Consent.Application.Equipment;
using Consent.Domain.Equipment;
using Consent.Infrastructure.Pdf;
using Mdom = MigraDoc.DocumentObjectModel;

namespace Consent.Infrastructure.Tests;

/// <summary>
/// PDF hao mòn tài sản cố định (quyết định 91). Bảng tính hao mòn năm, A4 ngang: tiêu đề có năm, bộ quy định áp dụng, chữ báo khi năm
/// chưa chốt; một bảng xếp theo nhóm tài sản có dòng cộng từng nhóm và tổng cộng; bảng cộng theo khoa/phòng; ghi chú; chỗ ký. Thẻ tài sản
/// cố định, A4 dọc: thông tin chung, thay đổi nguyên giá, hao mòn qua các năm, chỗ ký. Số liệu lấy sẵn từ tầng nghiệp vụ; PDF chỉ dàn
/// trang. Dữ liệu giả lập.
/// </summary>
public sealed class DepreciationPdfTests
{
    private const string Machinery = "Máy móc, thiết bị";
    private const string Intangible = "Tài sản cố định vô hình";

    private static DepreciationLineDto Line(
        string code, string group, decimal cost, decimal opening, decimal amount, DepreciationBasis basis = DepreciationBasis.Rate, string? issue = null) => new(
        Guid.NewGuid(), code, $"Thiết bị {code} (giả lập)", null, "Khoa Nội (giả lập)", "Máy tính để bàn", EquipmentGroup.It, AssetClassification.FixedAsset,
        "MM3", "Máy vi tính (giả lập)", group, 2026, 7, 14.29m, cost, 0, 0, opening, amount, amount, opening + amount, cost - opening - amount, basis, issue);

    private static DepreciationTotalDto Total(string name, params DepreciationLineDto[] lines) => new(
        name, lines.Length, lines.Sum(l => l.Cost), lines.Sum(l => l.OpeningAccumulated), lines.Sum(l => l.Amount), lines.Sum(l => l.ClosingAccumulated),
        lines.Sum(l => l.RemainingValue));

    private static DepreciationYearDocument Year(string? status = DepreciationReportService.DraftStatusText, bool empty = false)
    {
        var pc = Line("PC-01", Machinery, 21_000_000m, 0, 3_000_900m);
        var missing = Line("PC-02", Machinery, 20_000_000m, 0, 0, DepreciationBasis.Missing, "Chưa nhập hao mòn lũy kế đến 31/12/2025 (số dư đầu kỳ).");
        var disposed = Line("PC-04", Machinery, 15_000_000m, 9_000_000m, 0, DepreciationBasis.Disposed);
        var software = Line("PM-01", Intangible, 1_250_000_000m, 250_000_000m, 250_000_000m);
        DepreciationLineDto[] all = [pc, missing, disposed, software];
        return new(
            "Sở Y tế Giả Lập",
            "Bệnh viện Giả Lập",
            null,
            2026,
            "Thông tư 141/2025/TT-BTC (141/2025/TT-BTC)",
            status,
            empty ? [] : [new(Machinery, [pc, missing, disposed], Total(Machinery, pc, missing, disposed)), new(Intangible, [software], Total(Intangible, software))],
            empty ? Total("Tổng cộng") : Total("Tổng cộng", all),
            empty ? [] : [Total("Khoa Nội (giả lập)", all)],
            ["Hao mòn tính mỗi năm một lần (giả lập).", "Có 2 thiết bị dưới tiêu chuẩn tài sản cố định (giả lập)."],
            ["Người lập biểu", "Kế toán trưởng", "Thủ trưởng đơn vị"],
            "In lúc 09:00 ngày 15/12/2026 bởi Kế toán (giả lập)");
    }

    private static AssetCardDocument Card(bool withHistory = true) => new(
        "Sở Y tế Giả Lập",
        "Bệnh viện Giả Lập",
        null,
        "PC-02",
        "Máy tính để bàn (giả lập)",
        [new("Mã tài sản", "PC-02"), new("Nguyên giá hiện tại", "25.000.000 đồng"), new("Thời gian sử dụng", "7 năm")],
        withHistory ? [new(new DateOnly(2026, 6, 1), "Nâng cấp, mở rộng", 5_000_000m, 25_000_000m, "QĐ-01 (giả lập)"), new(new DateOnly(2027, 2, 3), "Tháo dỡ bộ phận", -1_000_000m, 24_000_000m, null)] : [],
        withHistory ? [new(2026, 25_000_000m, 3_000_000m, 19_000_000m, 6_000_000m, "Đã chốt"), new(2027, 24_000_000m, 2_500_000m, 21_500_000m, 2_500_000m, "Ước tính")] : [],
        ["Người lập thẻ", "Kế toán trưởng", "Thủ trưởng đơn vị"],
        "In lúc 09:00 ngày 15/12/2026 bởi Kế toán (giả lập)");

    private static List<Mdom.DocumentObject> Body(Mdom.Document document) => [.. document.Sections[0].Elements.Cast<Mdom.DocumentObject>()];

    private static List<Mdom.Tables.Table> Tables(Mdom.Document document) => [.. Body(document).OfType<Mdom.Tables.Table>()];

    private static string TextOf(Mdom.ParagraphElements elements) =>
        string.Concat(elements.Cast<Mdom.DocumentObject>().Select(element => element switch
        {
            Mdom.Text text => text.Content,
            Mdom.FormattedText formatted => TextOf(formatted.Elements),
            Mdom.Character { SymbolName: Mdom.SymbolName.LineBreak } => "\n",
            _ => string.Empty,
        }));

    private static string CellText(Mdom.Tables.Cell cell) =>
        string.Join('\n', cell.Elements.Cast<Mdom.DocumentObject>().OfType<Mdom.Paragraph>().Select(p => TextOf(p.Elements))).TrimEnd('\n');

    private static string[] RowText(Mdom.Tables.Table table, int row) =>
        [.. Enumerable.Range(0, table.Columns.Count).Select(c => CellText(table.Rows[row].Cells[c]))];

    private static List<string> Paragraphs(Mdom.Document document) =>
        [.. Body(document).OfType<Mdom.Paragraph>().Select(p => TextOf(p.Elements)).Where(t => t.Length > 0)];

    private static double WidthMm(Mdom.Tables.Table table) => table.Columns.Cast<Mdom.Tables.Column>().Sum(c => c.Width.Millimeter);

    /// <summary>Bảng có đúng số cột và dòng tiêu đề cho trước.</summary>
    private static Mdom.Tables.Table TableWith(Mdom.Document document, string[] headers) =>
        Tables(document).Single(t => t.Columns.Count == headers.Length && t.Rows.Count > 0 && RowText(t, 0).SequenceEqual(headers));

    [Fact]
    public void Year_IsLandscape_WithTitleRegulationAndDraftMark()
    {
        var document = MigraDocDepreciationPdfRenderer.BuildYear(Year());

        var setup = document.Sections[0].PageSetup;
        Assert.Equal(Mdom.Orientation.Landscape, setup.Orientation);
        Assert.Equal(297 - MigraDocDepreciationPdfRenderer.YearWidthMm, setup.LeftMargin.Millimeter + setup.RightMargin.Millimeter, 3);
        var text = Paragraphs(document);
        Assert.Contains("BẢNG TÍNH HAO MÒN TÀI SẢN CỐ ĐỊNH NĂM 2026\nTheo Thông tư 141/2025/TT-BTC (141/2025/TT-BTC)", text);
        Assert.Contains(DepreciationReportService.DraftStatusText, text);
        Assert.Contains("Hao mòn tính mỗi năm một lần (giả lập).", string.Join('\n', text), StringComparison.Ordinal);

        var closed = Paragraphs(MigraDocDepreciationPdfRenderer.BuildYear(Year(status: null)));
        Assert.DoesNotContain(DepreciationReportService.DraftStatusText, closed);
    }

    [Fact]
    public void Year_Table_GroupsAssets_WithSubtotalsAndGrandTotal()
    {
        var document = MigraDocDepreciationPdfRenderer.BuildYear(Year());

        var table = TableWith(document, MigraDocDepreciationPdfRenderer.YearHeaders);
        Assert.Equal(13, MigraDocDepreciationPdfRenderer.YearHeaders.Length);
        Assert.True(table.Rows[0].HeadingFormat, "Tiêu đề cột phải lặp lại ở mỗi trang.");
        Assert.InRange(WidthMm(table), 270, MigraDocDepreciationPdfRenderer.YearWidthMm);
        // Tiêu đề, nhóm 1 (tên, 3 tài sản, cộng), nhóm 2 (tên, 1 tài sản, cộng), tổng cộng.
        Assert.Equal(10, table.Rows.Count);
        Assert.Equal(Machinery, CellText(table.Rows[1].Cells[0]));
        Assert.Equal(12, table.Rows[1].Cells[0].MergeRight);
        Assert.Equal(
            ["1", "PC-01", "Thiết bị PC-01 (giả lập)", "Khoa Nội (giả lập)", "Máy vi tính (giả lập)", "2026", "7", "14,29", "21.000.000", "0", "3.000.900", "3.000.900", "17.999.100"],
            RowText(table, 2));
        // Dòng thiếu thông tin ghi rõ lý do dưới tên; tài sản thanh lý ghi nguyên giá cuối năm bằng 0.
        Assert.Equal("Thiết bị PC-02 (giả lập)\nThiếu thông tin: Chưa nhập hao mòn lũy kế đến 31/12/2025 (số dư đầu kỳ).", CellText(table.Rows[3].Cells[2]));
        Assert.Equal(["3", "PC-04"], RowText(table, 4)[..2]);
        Assert.Equal(["0", "9.000.000", "0", "9.000.000", "6.000.000"], RowText(table, 4)[8..]);
        Assert.EndsWith(DepreciationLabels.Basis(DepreciationBasis.Disposed), CellText(table.Rows[4].Cells[2]), StringComparison.Ordinal);
        Assert.Equal($"Cộng {Machinery} (3 tài sản)", CellText(table.Rows[5].Cells[0]));
        Assert.Equal(7, table.Rows[5].Cells[0].MergeRight);
        Assert.Equal(["56.000.000", "9.000.000", "3.000.900", "12.000.900", "43.999.100"], RowText(table, 5)[8..]);
        Assert.Equal(Intangible, CellText(table.Rows[6].Cells[0]));
        Assert.Equal(["4", "PM-01"], RowText(table, 7)[..2]);
        Assert.Equal($"Cộng {Intangible} (1 tài sản)", CellText(table.Rows[8].Cells[0]));
        Assert.Equal("TỔNG CỘNG (4 tài sản)", CellText(table.Rows[9].Cells[0]));
        Assert.Equal(["1.306.000.000", "259.000.000", "253.000.900", "512.000.900", "793.999.100"], RowText(table, 9)[8..]);
    }

    [Fact]
    public void Year_HasDepartmentTotals_AndThreeSigners()
    {
        var document = MigraDocDepreciationPdfRenderer.BuildYear(Year());

        var departments = TableWith(document, MigraDocDepreciationPdfRenderer.DepartmentHeaders);
        Assert.Equal(2, departments.Rows.Count);
        Assert.Equal(["Khoa Nội (giả lập)", "4", "1.306.000.000", "259.000.000", "253.000.900", "512.000.900", "793.999.100"], RowText(departments, 1));
        var signers = Tables(document).Last();
        Assert.Equal(3, signers.Columns.Count);
        Assert.Equal(["Người lập biểu", "Kế toán trưởng", "Thủ trưởng đơn vị"], RowText(signers, 0).Select(t => t.Split('\n')[0]));
    }

    [Fact]
    public void Year_WithoutAssets_SaysSo_InsteadOfAnEmptyTable()
    {
        var document = MigraDocDepreciationPdfRenderer.BuildYear(Year(empty: true));

        Assert.Contains("Năm này không có tài sản cố định nào trên sổ.", Paragraphs(document));
        Assert.DoesNotContain(Tables(document), t => t.Columns.Count == MigraDocDepreciationPdfRenderer.YearHeaders.Length);
    }

    [Fact]
    public void Card_IsPortrait_WithFieldsChangesYearsAndSigners()
    {
        var document = MigraDocDepreciationPdfRenderer.BuildCard(Card());

        Assert.Equal(Mdom.Orientation.Portrait, document.Sections[0].PageSetup.Orientation);
        var text = Paragraphs(document);
        Assert.Contains("THẺ TÀI SẢN CỐ ĐỊNH\nPC-02 - Máy tính để bàn (giả lập)", text);
        var fields = Tables(document).First(t => t.Columns.Count == 2 && t.Rows.Count == 3);
        Assert.Equal(["Nguyên giá hiện tại", "25.000.000 đồng"], RowText(fields, 1));
        var changes = TableWith(document, MigraDocDepreciationPdfRenderer.ChangeHeaders);
        Assert.Equal(["01/06/2026", "Nâng cấp, mở rộng", "+5.000.000", "25.000.000", "QĐ-01 (giả lập)"], RowText(changes, 1));
        Assert.Equal(["03/02/2027", "Tháo dỡ bộ phận", "-1.000.000", "24.000.000", string.Empty], RowText(changes, 2));
        var years = TableWith(document, MigraDocDepreciationPdfRenderer.CardYearHeaders);
        Assert.Equal(["2026", "25.000.000", "3.000.000", "19.000.000", "6.000.000", "Đã chốt"], RowText(years, 1));
        Assert.Equal("Ước tính", RowText(years, 2)[5]);
        // Các bảng của thẻ vừa khít bề ngang trang A4 dọc (lề 15 mm).
        Assert.Equal(MigraDocDepreciationPdfRenderer.CardWidthMm, WidthMm(years), 3);
        Assert.Equal(MigraDocDepreciationPdfRenderer.CardWidthMm, WidthMm(changes), 3);
        Assert.Equal(MigraDocDepreciationPdfRenderer.CardWidthMm, WidthMm(fields), 3);
        var setup = document.Sections[0].PageSetup;
        Assert.Equal(210 - MigraDocDepreciationPdfRenderer.CardWidthMm, setup.LeftMargin.Millimeter + setup.RightMargin.Millimeter, 3);
        Assert.Equal("Người lập thẻ", RowText(Tables(document).Last(), 0)[0].Split('\n')[0]);
    }

    [Fact]
    public void Card_WithoutHistory_SaysSo()
    {
        var text = Paragraphs(MigraDocDepreciationPdfRenderer.BuildCard(Card(withHistory: false)));

        Assert.Contains("Chưa có lần thay đổi nguyên giá nào.", text);
        Assert.Contains("Chưa có năm nào tính hao mòn.", text);
    }

    [Fact]
    public void Render_ProducesPdfFiles()
    {
        var renderer = new MigraDocDepreciationPdfRenderer();

        var year = renderer.RenderYear(Year());
        var card = renderer.RenderCard(Card());

        Assert.Equal("%PDF-", System.Text.Encoding.ASCII.GetString(year, 0, 5));
        Assert.Equal("%PDF-", System.Text.Encoding.ASCII.GetString(card, 0, 5));
        Assert.True(year.Length > 10_000 && card.Length > 10_000);
        if (Environment.GetEnvironmentVariable("DEPRECIATION_PDF_OUT") is { Length: > 0 } folder)
        {
            File.WriteAllBytes(Path.Combine(folder, "hao-mon-nam.pdf"), year);
            File.WriteAllBytes(Path.Combine(folder, "the-tai-san.pdf"), card);
        }
    }
}
