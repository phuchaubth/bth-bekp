using Consent.Application.Meetings;
using Consent.Application.Settings;
using Consent.Infrastructure.Pdf;
using Mdom = MigraDoc.DocumentObjectModel;

namespace Consent.Infrastructure.Tests;

/// <summary>
/// PDF cuộc họp (quyết định 85c), A4 dọc: danh sách thành viên dự họp có cột ký tên; biên bản cuộc họp (quốc hiệu, thành phần, nội dung,
/// kết luận, việc giao, tài liệu kèm theo, chỗ ký thư ký và chủ trì; chưa duyệt thì có chữ "Bản nháp"). Dòng lấy sẵn từ tầng nghiệp vụ;
/// PDF chỉ dàn trang. Dữ liệu giả lập.
/// </summary>
public sealed class MeetingPdfTests
{
    private static MeetingDocumentHead Head(LogoImage? logo = null, string department = "Khoa Nội (giả lập)") => new(
        "Sở Y tế Giả Lập",
        "Bệnh viện Giả Lập",
        logo,
        "Giao ban khoa tháng 12 (giả lập)",
        "07:30–08:30 ngày 07/12/2026",
        "Phòng họp A (giả lập)",
        department,
        "Trưởng khoa (giả lập)",
        "Thư ký khoa (giả lập)");

    private static MeetingAttendanceDocument Attendance(IReadOnlyList<MeetingAttendanceRow>? rows = null, LogoImage? logo = null) => new(
        Head(logo),
        rows ??
        [
            new(1, "Trưởng khoa (giả lập)", "Khoa Nội (giả lập)", "Có mặt 07:25", null),
            new(2, "Điều dưỡng A (giả lập)", "Khoa Nội (giả lập)", "Đi trễ 12 phút (07:42)", "Dự thay Bác sĩ B (giả lập)"),
            new(3, "Điều dưỡng C (giả lập)", null, "Vắng", "Không điểm danh"),
        ],
        "Có mặt 2/3 người (đi trễ 1); vắng 1",
        "Đã chốt điểm danh lúc 08:40 07/12/2026 (Thư ký khoa (giả lập))",
        "In lúc 09:00 07/12/2026 · Thư ký khoa (giả lập)");

    private static MeetingMinutesDocument Minutes(bool approved, LogoImage? logo = null, bool withTasks = true) => new(
        Head(logo, department: string.Empty),
        "Có mặt 2/3 người; vắng 1",
        ["Trưởng khoa (giả lập)", "Điều dưỡng A (giả lập)"],
        ["Điều dưỡng C (giả lập) (Không điểm danh)"],
        "1. Báo cáo công tác tháng (giả lập)\n\n2. Ý kiến\tthảo luận (giả lập)",
        "Thống nhất kế hoạch tháng 1 (giả lập)",
        withTasks
            ? [new(1, "Rà soát quy trình bàn giao (giả lập)", "Điều dưỡng A (giả lập)", "15/12/2026"), new(2, "Báo cáo vật tư (giả lập)", "Điều dưỡng C (giả lập)", "20/12/2026")]
            : [],
        ["To-trinh.pdf", "So-lieu.xlsx"],
        approved,
        approved ? "Đã được chủ trì Trưởng khoa (giả lập) duyệt lúc 10:00 07/12/2026." : "BẢN NHÁP – chưa được chủ trì duyệt.",
        "In lúc 10:05 07/12/2026 · Thư ký khoa (giả lập)");

    private static List<Mdom.DocumentObject> Body(Mdom.Document document) =>
        [.. document.Sections[0].Elements.Cast<Mdom.DocumentObject>()];

    private static string TextOf(Mdom.ParagraphElements elements) =>
        string.Concat(elements.Cast<Mdom.DocumentObject>().Select(element => element switch
        {
            Mdom.Text text => text.Content,
            Mdom.FormattedText formatted => TextOf(formatted.Elements),
            Mdom.Character { SymbolName: Mdom.SymbolName.LineBreak } => "\n",
            Mdom.Character { SymbolName: Mdom.SymbolName.Tab } => "\t",
            _ => string.Empty,
        }));

    private static string CellText(Mdom.Tables.Cell cell) =>
        string.Join('\n', cell.Elements.Cast<Mdom.DocumentObject>().OfType<Mdom.Paragraph>().Select(p => TextOf(p.Elements)));

    private static List<string[]> Rows(Mdom.Tables.Table table) =>
        [.. Enumerable.Range(0, table.Rows.Count).Select(r => Enumerable.Range(0, table.Columns.Count).Select(c => CellText(table.Rows[r].Cells[c])).ToArray())];

    private static List<string> Paragraphs(Mdom.Document document) =>
        [.. Body(document).OfType<Mdom.Paragraph>().Select(p => TextOf(p.Elements)).Where(t => t.Length > 0)];

    [Fact]
    public void AttendanceColumns_FillThePortraitPage()
    {
        Assert.Equal(6, MigraDocMeetingPdfRenderer.AttendanceColumnsMm.Length);
        Assert.Equal(MigraDocMeetingPdfRenderer.ContentWidthMm, MigraDocMeetingPdfRenderer.AttendanceColumnsMm.Sum(), 3);
    }

    [Fact]
    public void Attendance_HeadInfoTableWithSignatureColumn_SummaryLockAndSigners()
    {
        var document = MigraDocMeetingPdfRenderer.BuildAttendance(Attendance());

        Assert.Equal(Mdom.Orientation.Portrait, document.Sections[0].PageSetup.Orientation);
        var tables = Body(document).OfType<Mdom.Tables.Table>().ToList();
        Assert.Equal(3, tables.Count);
        Assert.Equal(["", "SỞ Y TẾ GIẢ LẬP\nBỆNH VIỆN GIẢ LẬP"], Rows(tables[0])[0]);

        var paragraphs = Paragraphs(document);
        Assert.Equal("DANH SÁCH THÀNH VIÊN DỰ HỌP\nGiao ban khoa tháng 12 (giả lập)", paragraphs[0]);
        Assert.Equal("Thời gian: 07:30–08:30 ngày 07/12/2026", paragraphs[1]);
        Assert.Equal("Địa điểm: Phòng họp A (giả lập)", paragraphs[2]);
        Assert.Equal("Đơn vị tổ chức: Khoa Nội (giả lập)", paragraphs[3]);
        Assert.Equal("Chủ trì: Trưởng khoa (giả lập)", paragraphs[4]);
        Assert.Equal("Thư ký: Thư ký khoa (giả lập)", paragraphs[5]);
        Assert.Contains("Có mặt 2/3 người (đi trễ 1); vắng 1.", paragraphs);
        Assert.Contains("Đã chốt điểm danh lúc 08:40 07/12/2026 (Thư ký khoa (giả lập)).", paragraphs);

        var rows = Rows(tables[1]);
        Assert.True(tables[1].Rows[0].HeadingFormat);
        Assert.Equal(["STT", "Họ và tên", "Khoa/phòng", "Điểm danh", "Ghi chú", "Ký tên"], rows[0]);
        Assert.Equal(["1", "Trưởng khoa (giả lập)", "Khoa Nội (giả lập)", "Có mặt 07:25", "", ""], rows[1]);
        Assert.Equal(["2", "Điều dưỡng A (giả lập)", "Khoa Nội (giả lập)", "Đi trễ 12 phút (07:42)", "Dự thay Bác sĩ B (giả lập)", ""], rows[2]);
        Assert.Equal(["3", "Điều dưỡng C (giả lập)", "", "Vắng", "Không điểm danh", ""], rows[3]);
        Assert.Equal(Mdom.Unit.FromMillimeter(9), tables[1].Rows[1].Height);

        Assert.Equal(
            [
                "CHỦ TRÌ\n(Ký, ghi rõ họ tên)\nTrưởng khoa (giả lập)",
                "THƯ KÝ\n(Ký, ghi rõ họ tên)\nThư ký khoa (giả lập)",
            ],
            Rows(tables[2])[0]);
    }

    [Fact]
    public void Attendance_NoRows_SaysEmpty_NoDepartmentLine()
    {
        var document = MigraDocMeetingPdfRenderer.BuildAttendance(Attendance(rows: []) with { Head = Head(department: string.Empty) });

        var rows = Rows(Body(document).OfType<Mdom.Tables.Table>().ElementAt(1));
        Assert.Equal(2, rows.Count);
        Assert.Equal("Chưa có ai trong danh sách.", rows[1][0]);
        Assert.DoesNotContain(Paragraphs(document), p => p.StartsWith("Đơn vị tổ chức", StringComparison.Ordinal));
    }

    [Fact]
    public void Minutes_Draft_HasMottoDraftMarkSectionsTasksAttachments_SecretaryThenChair()
    {
        var document = MigraDocMeetingPdfRenderer.BuildMinutes(Minutes(approved: false));

        var tables = Body(document).OfType<Mdom.Tables.Table>().ToList();
        Assert.Equal(3, tables.Count);
        Assert.Equal(
            ["", "SỞ Y TẾ GIẢ LẬP\nBỆNH VIỆN GIẢ LẬP", "CỘNG HÒA XÃ HỘI CHỦ NGHĨA VIỆT NAM\nĐộc lập - Tự do - Hạnh phúc"],
            Rows(tables[0])[0]);
        Assert.Equal(
            MigraDocMeetingPdfRenderer.ContentWidthMm,
            tables[0].Columns.Cast<Mdom.Tables.Column>().Sum(c => c.Width.Millimeter),
            3);

        var paragraphs = Paragraphs(document);
        Assert.Equal("BIÊN BẢN CUỘC HỌP\nGiao ban khoa tháng 12 (giả lập)", paragraphs[0]);
        Assert.Equal("BẢN NHÁP – chưa được chủ trì duyệt.", paragraphs[1]);
        Assert.Equal(
            [
                "I. THỜI GIAN, ĐỊA ĐIỂM", "Thời gian: 07:30–08:30 ngày 07/12/2026", "Địa điểm: Phòng họp A (giả lập)",
                "II. THÀNH PHẦN", "Chủ trì: Trưởng khoa (giả lập)", "Thư ký: Thư ký khoa (giả lập)", "Điểm danh: Có mặt 2/3 người; vắng 1",
                "Có mặt: Trưởng khoa (giả lập), Điều dưỡng A (giả lập)", "Vắng: Điều dưỡng C (giả lập) (Không điểm danh)",
                "III. NỘI DUNG", "1. Báo cáo công tác tháng (giả lập)", "2. Ý kiến    thảo luận (giả lập)",
                "IV. KẾT LUẬN", "Thống nhất kế hoạch tháng 1 (giả lập)",
                "V. GIAO VIỆC",
                "Tài liệu kèm theo: To-trinh.pdf; So-lieu.xlsx",
            ],
            paragraphs.Skip(2).ToArray());

        Assert.Equal(
            [
                ["STT", "Nội dung công việc", "Người thực hiện", "Hạn"],
                ["1", "Rà soát quy trình bàn giao (giả lập)", "Điều dưỡng A (giả lập)", "15/12/2026"],
                ["2", "Báo cáo vật tư (giả lập)", "Điều dưỡng C (giả lập)", "20/12/2026"],
            ],
            Rows(tables[1]));
        Assert.Equal(
            [
                "THƯ KÝ\n(Ký, ghi rõ họ tên)\nThư ký khoa (giả lập)",
                "CHỦ TRÌ\n(Ký, ghi rõ họ tên)\nTrưởng khoa (giả lập)",
            ],
            Rows(tables[2])[0]);
    }

    [Fact]
    public void Minutes_Approved_NoDraftMark_StatusAfterSignatures_NoTasksSection()
    {
        var document = MigraDocMeetingPdfRenderer.BuildMinutes(Minutes(approved: true, withTasks: false));

        var paragraphs = Paragraphs(document);
        Assert.Equal("I. THỜI GIAN, ĐỊA ĐIỂM", paragraphs[1]);
        Assert.DoesNotContain(paragraphs, p => p.StartsWith("BẢN NHÁP", StringComparison.Ordinal));
        Assert.DoesNotContain("V. GIAO VIỆC", paragraphs);
        Assert.Equal("Đã được chủ trì Trưởng khoa (giả lập) duyệt lúc 10:00 07/12/2026.", paragraphs[^1]);
        Assert.Equal(2, Body(document).OfType<Mdom.Tables.Table>().Count());
    }

    [Fact]
    public void Render_ProducesPdfs_WithOrWithoutLogo()
    {
        var renderer = new MigraDocMeetingPdfRenderer();
        foreach (var logo in new[] { null, Logo() })
        {
            foreach (var pdf in new[] { renderer.RenderAttendance(Attendance(logo: logo)), renderer.RenderMinutes(Minutes(approved: false, logo: logo)) })
            {
                Assert.True(pdf.Length > 1000);
                Assert.Equal("%PDF"u8.ToArray(), pdf[..4]);
            }
        }
    }

    [Fact]
    public void Minutes_LongBody_RendersOnSeveralPages()
    {
        var body = string.Join('\n', Enumerable.Range(1, 300).Select(i => $"Dòng nội dung thứ {i} của biên bản (giả lập)."));

        var pdf = new MigraDocMeetingPdfRenderer().RenderMinutes(Minutes(approved: true) with { Body = body });

        using var stream = new MemoryStream(pdf);
        Assert.True(PdfSharp.Pdf.IO.PdfReader.Open(stream, PdfSharp.Pdf.IO.PdfDocumentOpenMode.Import).PageCount >= 3);
    }

    [Theory]
    [InlineData(5)]
    [InlineData(60)]
    [InlineData(300)]
    public void MinutesForSigning_PlacesBothSignatureBoxesBetweenTitleAndName_OnTheSignaturePage(int lines)
    {
        var body = string.Join('\n', Enumerable.Range(1, lines).Select(i => $"Dòng nội dung thứ {i} của biên bản (giả lập)."));

        var signable = new MigraDocMeetingPdfRenderer().RenderMinutesForSigning(Minutes(approved: true) with { Body = body });

        using var stream = new MemoryStream(signable.Pdf);
        using var pdf = PdfSharp.Pdf.IO.PdfReader.Open(stream, PdfSharp.Pdf.IO.PdfDocumentOpenMode.Import);
        var (secretary, chair) = (signable.Secretary, signable.Chair);

        // Chỗ ký nằm cuối biên bản: trang cuối (hoặc trang trước nếu chỉ dòng ghi chú cuối sang trang).
        Assert.Equal(secretary.Page, chair.Page);
        Assert.InRange(chair.Page, Math.Max(1, pdf.PageCount - 1), pdf.PageCount);

        // Hai ô cùng hàng, thư ký bên trái, chủ trì bên phải, không chồng nhau, nằm trong vùng in (lề trái 15 mm ≈ 42,5 điểm, A4 595 × 842).
        Assert.Equal(secretary.Y, chair.Y);
        Assert.Equal((MigraDocMeetingPdfRenderer.SignatureWidth, MigraDocMeetingPdfRenderer.SignatureHeight), (secretary.Width, secretary.Height));
        Assert.Equal((secretary.Width, secretary.Height), (chair.Width, chair.Height));
        Assert.True(secretary.X >= 42 && secretary.X + secretary.Width < chair.X, $"{secretary} / {chair}");
        Assert.True(chair.X + chair.Width <= 595 - 34, chair.ToString());
        Assert.InRange(secretary.Y, 45, 842 - 36 - secretary.Height);
    }

    [Fact]
    public void MinutesForSigning_MeasuresYFromTheBottomOfThePage_SoLongerMinutesPutTheBoxLower()
    {
        // EasySign đặt chữ ký theo điểm PDF tính từ góc dưới trái: thêm nội dung trên cùng trang làm chỗ ký dời xuống, Y nhỏ đi.
        var renderer = new MigraDocMeetingPdfRenderer();
        static string Body(int lines) => string.Join('\n', Enumerable.Range(1, lines).Select(i => $"Dòng {i} (giả lập)."));

        var shorter = renderer.RenderMinutesForSigning(Minutes(approved: true) with { Body = Body(2) }).Chair;
        var longer = renderer.RenderMinutesForSigning(Minutes(approved: true) with { Body = Body(12) }).Chair;

        Assert.Equal(1, shorter.Page);
        Assert.Equal(shorter.Page, longer.Page);
        Assert.True(longer.Y < shorter.Y - 50, $"{shorter} / {longer}");
    }

    [Fact]
    public void MinutesForSigning_IsTheSamePrintoutAsTheApprovedMinutes()
    {
        var renderer = new MigraDocMeetingPdfRenderer();

        var signable = renderer.RenderMinutesForSigning(Minutes(approved: true));

        Assert.Equal("%PDF"u8.ToArray(), signable.Pdf[..4]);
        using var a = new MemoryStream(signable.Pdf);
        using var b = new MemoryStream(renderer.RenderMinutes(Minutes(approved: true)));
        Assert.Equal(
            PdfSharp.Pdf.IO.PdfReader.Open(b, PdfSharp.Pdf.IO.PdfDocumentOpenMode.Import).PageCount,
            PdfSharp.Pdf.IO.PdfReader.Open(a, PdfSharp.Pdf.IO.PdfDocumentOpenMode.Import).PageCount);
    }

    private static LogoImage Logo() => LogoImage.Read(Convert.FromBase64String(TestLogos.Png64))!;
}
