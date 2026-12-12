using Consent.Application.SampleRegistrations;
using Consent.Infrastructure.Pdf;
using Mdom = MigraDoc.DocumentObjectModel;

namespace Consent.Infrastructure.Tests;

/// <summary>
/// PDF danh sách phiếu đăng ký của đơn vị gửi mẫu (quyết định 119): A4 ngang, một bảng, mỗi đơn vị một dòng tên đơn vị rồi các phiếu,
/// tiêu đề cột lặp lại ở mỗi trang, dòng tổng cộng, chân trang ghi người xuất và số trang. Dữ liệu giả lập.
/// </summary>
public sealed class SampleRegistrationListPdfTests
{
    private static SampleRegistrationListPdfRow Row(int index, string number = "CLS-2026-000001", string status = "Chờ nhận mẫu, hạn 09:00 13/12/2026") => new(
        index,
        number,
        "Nguyễn Văn Mẫu (giả lập)",
        "Nam",
        "12/03/1985",
        "001085000123",
        "DN4790000000123",
        "0900000123",
        "Số 1 Đường Thử Nghiệm, Phường Mẫu (giả lập)",
        "09:00 12/12/2026",
        status);

    private static SampleRegistrationListPdfDocument Document(params SampleRegistrationListPdfGroup[] groups) => new(
        "Sở Y tế Giả Lập",
        "Bệnh viện Giả Lập",
        "DANH SÁCH PHIẾU ĐĂNG KÝ THÔNG TIN NGƯỜI BỆNH GỬI MẪU CẬN LÂM SÀNG",
        ["Đơn vị gửi mẫu: Mọi đơn vị", "Ngày lập: Từ 12/12/2026 đến 12/12/2026", "Trạng thái: Chưa thu hồi"],
        groups.Length == 0
            ?
            [
                new("DV01 – Phòng khám Demo (giả lập)", "2 phiếu (đã nhận mẫu 1, chờ nhận mẫu 1)",
                    [Row(1, status: "Đã nhận mẫu 10:30 12/12/2026 (Nhận mẫu Demo)"), Row(2, "CLS-2026-000002")]),
                new("DV02 – Trung tâm Demo (giả lập)", "1 phiếu (chờ nhận mẫu 1)", [Row(1, "CLS-2026-000003")]),
            ]
            : groups,
        "Tổng cộng: 3 phiếu (đã nhận mẫu 1, chờ nhận mẫu 2) của 2 đơn vị gửi mẫu.",
        "Xuất lúc 11:00 12/12/2026 · Nhận mẫu Demo");

    private static string TextOf(Mdom.ParagraphElements elements) =>
        string.Concat(elements.Cast<Mdom.DocumentObject>().Select(element => element switch
        {
            Mdom.Text text => text.Content,
            Mdom.FormattedText formatted => TextOf(formatted.Elements),
            Mdom.Character { SymbolName: Mdom.SymbolName.LineBreak } => "\n",
            Mdom.Character { SymbolName: Mdom.SymbolName.Tab } => "\t",
            Mdom.Character { SymbolName: Mdom.SymbolName.Blank } => " ",
            _ => string.Empty,
        }));

    private static string CellText(Mdom.Tables.Cell cell) =>
        string.Join('\n', cell.Elements.Cast<Mdom.DocumentObject>().OfType<Mdom.Paragraph>().Select(p => TextOf(p.Elements)));

    private static List<string> Paragraphs(Mdom.Section section) =>
        [.. section.Elements.Cast<Mdom.DocumentObject>().OfType<Mdom.Paragraph>().Select(p => TextOf(p.Elements))];

    private static List<Mdom.Tables.Table> Tables(Mdom.Section section) =>
        [.. section.Elements.Cast<Mdom.DocumentObject>().OfType<Mdom.Tables.Table>()];

    [Fact]
    public void LandscapeA4_WithTheHospitalTheTitleAndTheFilters()
    {
        var document = MigraDocSampleRegistrationListPdfRenderer.Build(Document());

        var section = Assert.Single(document.Sections.Cast<Mdom.Section>());
        Assert.Equal(Mdom.Orientation.Landscape, section.PageSetup.Orientation);
        Assert.Equal(Mdom.PageFormat.A4, section.PageSetup.PageFormat);
        Assert.Equal("SỞ Y TẾ GIẢ LẬP\nBỆNH VIỆN GIẢ LẬP", CellText(Tables(section)[0].Rows[0].Cells[0]));
        var paragraphs = Paragraphs(section);
        Assert.Equal("DANH SÁCH PHIẾU ĐĂNG KÝ THÔNG TIN NGƯỜI BỆNH GỬI MẪU CẬN LÂM SÀNG", paragraphs[0]);
        Assert.Equal("Đơn vị gửi mẫu: Mọi đơn vị · Ngày lập: Từ 12/12/2026 đến 12/12/2026 · Trạng thái: Chưa thu hồi", paragraphs[1]);
        Assert.Equal("Tổng cộng: 3 phiếu (đã nhận mẫu 1, chờ nhận mẫu 2) của 2 đơn vị gửi mẫu.", paragraphs[^1]);
        Assert.Equal(document.Info.Title, paragraphs[0]);
        var footer = TextOf(section.Footers.Primary.Elements.Cast<Mdom.DocumentObject>().OfType<Mdom.Paragraph>().Single().Elements);
        Assert.Equal("Xuất lúc 11:00 12/12/2026 · Nhận mẫu Demo\tTrang /", footer);
    }

    [Fact]
    public void Columns_FillThePrintableWidth()
    {
        Assert.Equal(MigraDocSampleRegistrationListPdfRenderer.ContentWidthMm, MigraDocSampleRegistrationListPdfRenderer.Columns.Sum(c => c.WidthMm), 3);
        Assert.Equal(
            ["STT", "Số phiếu", "Họ và tên", "Giới tính", "Ngày sinh", "Số căn cước/ hộ chiếu", "Mã thẻ BHYT", "Điện thoại", "Địa chỉ thường trú", "Lập lúc", "Tình trạng"],
            MigraDocSampleRegistrationListPdfRenderer.Columns.Select(c => c.Header));
    }

    [Fact]
    public void OneTable_TheHeaderRepeats_EachUnitHasItsHeadingRowThenItsForms()
    {
        var table = Tables(MigraDocSampleRegistrationListPdfRenderer.Build(Document()).Sections[0])[1];

        Assert.Equal(11, table.Columns.Count);
        Assert.Equal(1 + 1 + 2 + 1 + 1, table.Rows.Count);
        var header = table.Rows[0];
        Assert.True(header.HeadingFormat);
        Assert.Equal("Số phiếu", CellText(header.Cells[1]));
        Assert.Equal("Tình trạng", CellText(header.Cells[10]));

        var firstUnit = table.Rows[1];
        Assert.False(firstUnit.HeadingFormat);
        Assert.Equal(10, firstUnit.Cells[0].MergeRight);
        Assert.Equal(1, firstUnit.KeepWith);
        Assert.Equal("DV01 – Phòng khám Demo (giả lập) · 2 phiếu (đã nhận mẫu 1, chờ nhận mẫu 1)", CellText(firstUnit.Cells[0]));
        Assert.Equal(
            ["1", "CLS-2026-000001", "Nguyễn Văn Mẫu (giả lập)", "Nam", "12/03/1985", "001085000123", "DN4790000000123", "0900000123",
                "Số 1 Đường Thử Nghiệm, Phường Mẫu (giả lập)", "09:00 12/12/2026", "Đã nhận mẫu 10:30 12/12/2026 (Nhận mẫu Demo)"],
            Enumerable.Range(0, 11).Select(i => CellText(table.Rows[2].Cells[i])));
        Assert.Equal("2", CellText(table.Rows[3].Cells[0]));
        Assert.Equal("CLS-2026-000002", CellText(table.Rows[3].Cells[1]));

        Assert.Equal("DV02 – Trung tâm Demo (giả lập) · 1 phiếu (chờ nhận mẫu 1)", CellText(table.Rows[4].Cells[0]));
        Assert.Equal("1", CellText(table.Rows[5].Cells[0]));
        Assert.Equal("CLS-2026-000003", CellText(table.Rows[5].Cells[1]));
    }

    [Fact]
    public void EmptyOptionalItems_PrintAsEmptyCells()
    {
        var row = Row(1) with { CitizenId = null, HealthInsuranceNumber = null };
        var table = Tables(MigraDocSampleRegistrationListPdfRenderer.Build(
            Document(new SampleRegistrationListPdfGroup("DV01 – Phòng khám Demo (giả lập)", "1 phiếu (chờ nhận mẫu 1)", [row]))).Sections[0])[1];

        Assert.Equal(string.Empty, CellText(table.Rows[2].Cells[5]));
        Assert.Equal(string.Empty, CellText(table.Rows[2].Cells[6]));
    }

    [Fact]
    public void Render_ProducesAPdf_LongListsRunOverSeveralLandscapePages()
    {
        var rows = Enumerable.Range(1, 120).Select(i => Row(i, $"CLS-2026-{i:000000}")).ToList();
        var bytes = new MigraDocSampleRegistrationListPdfRenderer().Render(
            Document(new SampleRegistrationListPdfGroup("DV01 – Phòng khám Demo (giả lập)", "120 phiếu (chờ nhận mẫu 120)", rows)));

        Assert.Equal("%PDF", System.Text.Encoding.ASCII.GetString(bytes, 0, 4));
        using var stream = new MemoryStream(bytes);
        using var pdf = PdfSharp.Pdf.IO.PdfReader.Open(stream, PdfSharp.Pdf.IO.PdfDocumentOpenMode.Import);
        Assert.True(pdf.PageCount > 1, $"Số trang: {pdf.PageCount}");
        Assert.All(pdf.Pages.Cast<PdfSharp.Pdf.PdfPage>(), page => Assert.True(page.Width.Point > page.Height.Point));
    }

    [Fact]
    public void NoForm_IsRefused()
    {
        Assert.Throws<ArgumentException>(() => MigraDocSampleRegistrationListPdfRenderer.Build(
            new SampleRegistrationListPdfDocument("Sở", "Bệnh viện", "Danh sách", [], [], "Tổng cộng", "Xuất")));
    }
}
