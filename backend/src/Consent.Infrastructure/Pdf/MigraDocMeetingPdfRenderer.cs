using System.Globalization;
using Consent.Application.Meetings;
using MigraDoc.DocumentObjectModel;
using MigraDoc.DocumentObjectModel.Tables;
using Consent.Domain.Meetings;
using MigraDoc.Rendering;
using PdfSharp.Fonts;

namespace Consent.Infrastructure.Pdf;

/// <summary>
/// In tài liệu cuộc họp (quyết định 85c), A4 dọc: danh sách thành viên dự họp có cột ký tên (in trước giờ họp để lấy chữ ký hoặc sau khi
/// chốt điểm danh để lưu hồ sơ) và biên bản cuộc họp (thời gian, địa điểm, thành phần, nội dung, kết luận, việc giao, chỗ ký của thư ký và
/// chủ trì; chưa duyệt thì in chữ "Bản nháp"). Đầu trang có logo, cơ quan chủ quản, tên bệnh viện (thông số cấu hình).
/// </summary>
internal sealed class MigraDocMeetingPdfRenderer : IMeetingPdfRenderer
{
    /// <summary>Bề rộng vùng in: A4 dọc (210 mm) trừ lề trái 15 mm, phải 12 mm.</summary>
    internal const double ContentWidthMm = 183;

    /// <summary>Cột danh sách dự họp: STT, họ tên, khoa/phòng, điểm danh, ghi chú, ký tên.</summary>
    internal static readonly double[] AttendanceColumnsMm = [10, 46, 38, 29, 30, 30];

    private static readonly Color Muted = new(0x55, 0x5D, 0x6B);
    private static readonly Color Draft = new(0xB4, 0x23, 0x18);
    private static readonly Color HeaderFill = new(0xEE, 0xF2, 0xF2);
    private static readonly CultureInfo Vietnamese = CultureInfo.GetCultureInfo("vi-VN");
    private static readonly Lock FontGate = new();

    /// <summary>Đánh dấu bảng chỗ ký trong bố cục để tìm vị trí ô ký sau khi dàn trang.</summary>
    private static readonly object SignatureTag = new();

    public MigraDocMeetingPdfRenderer()
    {
        lock (FontGate)
        {
            if (GlobalFontSettings.FontResolver is not EmbeddedFontResolver)
            {
                GlobalFontSettings.FontResolver = new EmbeddedFontResolver();
            }
        }
    }

    public byte[] RenderAttendance(MeetingAttendanceDocument document) => Render(BuildAttendance(document));

    public byte[] RenderMinutes(MeetingMinutesDocument document) => Render(BuildMinutes(document));

    /// <summary>
    /// Biên bản để ký số (quyết định 96): dàn trang, tìm bảng chỗ ký trên trang của nó rồi lấy ô ký giữa chức danh và họ tên của từng bên
    /// (thư ký bên trái, chủ trì bên phải), đổi sang điểm PDF gốc ở góc dưới trái trang.
    /// </summary>
    public SignableMeetingMinutes RenderMinutesForSigning(MeetingMinutesDocument document)
    {
        var renderer = new PdfDocumentRenderer { Document = BuildMinutes(document) };
        renderer.RenderDocument();
        var (page, area) = FindSignatures(renderer.DocumentRenderer);
        var pageHeight = renderer.PdfDocument.Pages[page - 1].Height.Point;
        using var stream = new MemoryStream();
        renderer.PdfDocument.Save(stream, false);
        return new SignableMeetingMinutes(
            stream.ToArray(), SignatureBoxOf(page, pageHeight, area, left: true), SignatureBoxOf(page, pageHeight, area, left: false));
    }

    /// <summary>Bề rộng, chiều cao ô ký số (điểm PDF): vừa khoảng trống 20 mm giữa chức danh và họ tên.</summary>
    internal const int SignatureWidth = 170;

    internal const int SignatureHeight = 50;

    /// <summary>Họ tên in dưới ô ký: chừa một dòng (điểm PDF) để chữ ký không đè lên họ tên.</summary>
    private const double NameLine = 16;

    private static (int Page, (double X, double Top, double Width, double Bottom) Area) FindSignatures(DocumentRenderer renderer)
    {
        var pages = renderer.FormattedDocument?.PageCount ?? 0;
        for (var page = pages; page >= 1; page--)
        {
            foreach (var info in renderer.GetRenderInfoFromPage(page) ?? [])
            {
                if (info.DocumentObject is Table { Tag: { } tag } && ReferenceEquals(tag, SignatureTag))
                {
                    var area = info.LayoutInfo.ContentArea;
                    return (page, (area.X.Point, area.Y.Point, area.Width.Point, area.Y.Point + area.Height.Point));
                }
            }
        }

        throw new InvalidOperationException("Không tìm thấy chỗ ký trên biên bản.");
    }

    private static SignatureBox SignatureBoxOf(
        int page, double pageHeight, (double X, double Top, double Width, double Bottom) area, bool left)
    {
        var half = area.Width / 2;
        var x = area.X + (left ? 0 : half) + ((half - SignatureWidth) / 2);
        var bottomFromTop = area.Bottom - NameLine;
        return new SignatureBox(
            page,
            (int)Math.Round(x),
            (int)Math.Round(pageHeight - bottomFromTop),
            SignatureWidth,
            SignatureHeight);
    }

    /// <summary>Bố cục danh sách dự họp (MigraDoc) trước khi in; test xem được từng phần.</summary>
    internal static Document BuildAttendance(MeetingAttendanceDocument document)
    {
        ArgumentNullException.ThrowIfNull(document);
        var (pdf, section) = NewDocument($"Danh sách dự họp – {document.Head.MeetingTitle}", document.PrintedText);
        AddHead(section, document.Head, motto: false);
        AddTitle(section, "DANH SÁCH THÀNH VIÊN DỰ HỌP", document.Head.MeetingTitle);
        AddInfo(section, "Thời gian", document.Head.WhenText);
        AddInfo(section, "Địa điểm", document.Head.PlaceText);
        if (document.Head.DepartmentName.Length > 0)
        {
            AddInfo(section, "Đơn vị tổ chức", document.Head.DepartmentName);
        }

        // Hai dòng riêng như biên bản: MigraDoc gộp nhiều dấu cách liền nhau thành một khi in, nên không ngăn bằng dấu cách được.
        AddInfo(section, "Chủ trì", document.Head.ChairName);
        AddInfo(section, "Thư ký", document.Head.SecretaryName);

        var table = NewTable(section, AttendanceColumnsMm, 10);
        var head = table.AddRow();
        head.HeadingFormat = true;
        head.Shading.Color = HeaderFill;
        head.VerticalAlignment = VerticalAlignment.Center;
        string[] headers = ["STT", "Họ và tên", "Khoa/phòng", "Điểm danh", "Ghi chú", "Ký tên"];
        for (var i = 0; i < headers.Length; i++)
        {
            var paragraph = head.Cells[i].AddParagraph();
            paragraph.Format.Alignment = ParagraphAlignment.Center;
            paragraph.AddFormattedText(headers[i], TextFormat.Bold);
        }

        if (document.Rows.Count == 0)
        {
            var empty = table.AddRow();
            empty.Cells[0].MergeRight = headers.Length - 1;
            var paragraph = empty.Cells[0].AddParagraph("Chưa có ai trong danh sách.");
            paragraph.Format.Alignment = ParagraphAlignment.Center;
            paragraph.Format.Font.Color = Muted;
        }

        foreach (var data in document.Rows)
        {
            var row = table.AddRow();
            row.Height = Unit.FromMillimeter(9);
            row.HeightRule = RowHeightRule.AtLeast;
            row.VerticalAlignment = VerticalAlignment.Center;
            var no = row.Cells[0].AddParagraph(data.No.ToString(CultureInfo.InvariantCulture));
            no.Format.Alignment = ParagraphAlignment.Center;
            row.Cells[1].AddParagraph(data.FullName);
            row.Cells[2].AddParagraph(data.DepartmentName ?? string.Empty);
            row.Cells[3].AddParagraph(data.AttendanceText);
            var note = row.Cells[4].AddParagraph(data.Note ?? string.Empty);
            note.Format.Font.Size = 8.5;
        }

        var summary = section.AddParagraph();
        summary.Format.SpaceBefore = Unit.FromMillimeter(3);
        summary.AddFormattedText(document.SummaryText + ".", TextFormat.Bold);
        var locked = section.AddParagraph(document.LockText + ".");
        locked.Format.Font.Color = Muted;
        AddSignatures(section, ("CHỦ TRÌ", document.Head.ChairName), ("THƯ KÝ", document.Head.SecretaryName));
        return pdf;
    }

    /// <summary>Bố cục biên bản (MigraDoc) trước khi in; test xem được từng phần.</summary>
    internal static Document BuildMinutes(MeetingMinutesDocument document)
    {
        ArgumentNullException.ThrowIfNull(document);
        var (pdf, section) = NewDocument($"Biên bản cuộc họp – {document.Head.MeetingTitle}", document.PrintedText);
        AddHead(section, document.Head, motto: true);
        AddTitle(section, "BIÊN BẢN CUỘC HỌP", document.Head.MeetingTitle);
        if (!document.Approved)
        {
            var draft = section.AddParagraph();
            draft.Format.Alignment = ParagraphAlignment.Center;
            draft.Format.SpaceAfter = Unit.FromMillimeter(2);
            var text = draft.AddFormattedText(document.StatusText, TextFormat.Bold);
            text.Color = Draft;
        }

        AddHeading(section, "I. THỜI GIAN, ĐỊA ĐIỂM");
        AddInfo(section, "Thời gian", document.Head.WhenText);
        AddInfo(section, "Địa điểm", document.Head.PlaceText);
        if (document.Head.DepartmentName.Length > 0)
        {
            AddInfo(section, "Đơn vị tổ chức", document.Head.DepartmentName);
        }

        AddHeading(section, "II. THÀNH PHẦN");
        AddInfo(section, "Chủ trì", document.Head.ChairName);
        AddInfo(section, "Thư ký", document.Head.SecretaryName);
        AddInfo(section, "Điểm danh", document.AttendanceText);
        if (document.PresentNames.Count > 0)
        {
            AddInfo(section, "Có mặt", string.Join(", ", document.PresentNames));
        }

        if (document.AbsentNames.Count > 0)
        {
            AddInfo(section, "Vắng", string.Join(", ", document.AbsentNames));
        }

        AddHeading(section, "III. NỘI DUNG");
        AddText(section, document.Body);
        AddHeading(section, "IV. KẾT LUẬN");
        AddText(section, document.Conclusion);

        if (document.Tasks.Count > 0)
        {
            AddHeading(section, "V. GIAO VIỆC");
            var table = NewTable(section, [10, 103, 45, 25], 10);
            var head = table.AddRow();
            head.HeadingFormat = true;
            head.Shading.Color = HeaderFill;
            string[] headers = ["STT", "Nội dung công việc", "Người thực hiện", "Hạn"];
            for (var i = 0; i < headers.Length; i++)
            {
                var paragraph = head.Cells[i].AddParagraph();
                paragraph.Format.Alignment = ParagraphAlignment.Center;
                paragraph.AddFormattedText(headers[i], TextFormat.Bold);
            }

            foreach (var task in document.Tasks)
            {
                var row = table.AddRow();
                var no = row.Cells[0].AddParagraph(task.No.ToString(CultureInfo.InvariantCulture));
                no.Format.Alignment = ParagraphAlignment.Center;
                row.Cells[1].AddParagraph(task.Title);
                row.Cells[2].AddParagraph(task.AssigneeName);
                var due = row.Cells[3].AddParagraph(task.DueText);
                due.Format.Alignment = ParagraphAlignment.Center;
            }
        }

        if (document.Attachments.Count > 0)
        {
            var attachments = section.AddParagraph();
            attachments.Format.SpaceBefore = Unit.FromMillimeter(3);
            attachments.AddFormattedText("Tài liệu kèm theo: ", TextFormat.Bold);
            attachments.AddText(string.Join("; ", document.Attachments));
        }

        AddSignatures(section, ("THƯ KÝ", document.Head.SecretaryName), ("CHỦ TRÌ", document.Head.ChairName));
        if (document.Approved)
        {
            var status = section.AddParagraph(document.StatusText);
            status.Format.SpaceBefore = Unit.FromMillimeter(4);
            status.Format.Font.Size = 9;
            status.Format.Font.Italic = true;
            status.Format.Font.Color = Muted;
        }

        return pdf;
    }

    private static byte[] Render(Document document)
    {
        var renderer = new PdfDocumentRenderer { Document = document };
        renderer.RenderDocument();
        using var stream = new MemoryStream();
        renderer.PdfDocument.Save(stream, false);
        return stream.ToArray();
    }

    private static (Document Pdf, Section Section) NewDocument(string title, string printedText)
    {
        var pdf = new Document();
        pdf.Info.Title = title;
        var normal = pdf.Styles[StyleNames.Normal]!;
        normal.Font.Name = EmbeddedFontResolver.FamilyName;
        normal.Font.Size = 11;
        normal.ParagraphFormat.SpaceAfter = 0;
        normal.ParagraphFormat.LineSpacingRule = LineSpacingRule.Single;

        var section = pdf.AddSection();
        section.PageSetup.PageFormat = PageFormat.A4;
        section.PageSetup.Orientation = Orientation.Portrait;
        section.PageSetup.TopMargin = Unit.FromMillimeter(12);
        section.PageSetup.BottomMargin = Unit.FromMillimeter(16);
        section.PageSetup.LeftMargin = Unit.FromMillimeter(15);
        section.PageSetup.RightMargin = Unit.FromMillimeter(12);
        section.PageSetup.FooterDistance = Unit.FromMillimeter(7);

        var footer = section.Footers.Primary.AddParagraph();
        footer.Format.Font.Size = 7.5;
        footer.Format.Font.Color = Muted;
        footer.Format.TabStops.AddTabStop(Unit.FromMillimeter(ContentWidthMm), TabAlignment.Right);
        footer.AddText(printedText);
        footer.AddTab();
        footer.AddText("Trang ");
        footer.AddPageField();
        footer.AddText("/");
        footer.AddNumPagesField();
        return (pdf, section);
    }

    /// <summary>Đầu trang: logo, cơ quan chủ quản và tên bệnh viện; biên bản có thêm quốc hiệu, tiêu ngữ bên phải.</summary>
    private static void AddHead(Section section, MeetingDocumentHead head, bool motto)
    {
        const double LogoMm = 22;
        var unitMm = motto ? 72 : ContentWidthMm - LogoMm;
        var table = section.AddTable();
        table.Format.Font.Size = 10.5;
        table.AddColumn(Unit.FromMillimeter(LogoMm));
        table.AddColumn(Unit.FromMillimeter(unitMm));
        if (motto)
        {
            table.AddColumn(Unit.FromMillimeter(ContentWidthMm - LogoMm - unitMm));
        }

        var row = table.AddRow();
        row.VerticalAlignment = VerticalAlignment.Top;
        if (head.Logo is { } logo && MigraDocConsentPdfRenderer.CanDecode(logo))
        {
            MigraDocConsentPdfRenderer.AddLogo(row.Cells[0], logo, LogoMm - 4, 16, alignWithTextOfSize: 10.5);
        }

        var unit = row.Cells[1].AddParagraph();
        unit.Format.Alignment = motto ? ParagraphAlignment.Center : ParagraphAlignment.Left;
        unit.AddText(head.ParentAgency.ToUpper(Vietnamese));
        unit.AddLineBreak();
        unit.AddFormattedText(head.HospitalName.ToUpper(Vietnamese), TextFormat.Bold);

        if (motto)
        {
            var nation = row.Cells[2].AddParagraph();
            nation.Format.Alignment = ParagraphAlignment.Center;
            nation.AddFormattedText("CỘNG HÒA XÃ HỘI CHỦ NGHĨA VIỆT NAM", TextFormat.Bold);
            nation.AddLineBreak();
            nation.AddFormattedText("Độc lập - Tự do - Hạnh phúc", TextFormat.Bold);
        }
    }

    private static void AddTitle(Section section, string title, string meetingTitle)
    {
        var heading = section.AddParagraph();
        heading.Format.Alignment = ParagraphAlignment.Center;
        heading.Format.SpaceBefore = Unit.FromMillimeter(6);
        heading.Format.SpaceAfter = Unit.FromMillimeter(3);
        heading.Format.Font.Bold = true;
        heading.Format.Font.Size = 15;
        heading.AddText(title);
        heading.AddLineBreak();
        var name = heading.AddFormattedText(meetingTitle);
        name.Size = 12;
    }

    private static void AddHeading(Section section, string text)
    {
        var heading = section.AddParagraph();
        heading.Format.SpaceBefore = Unit.FromMillimeter(4);
        heading.Format.SpaceAfter = Unit.FromMillimeter(1.5);
        heading.Format.KeepWithNext = true;
        heading.AddFormattedText(text, TextFormat.Bold);
    }

    private static void AddInfo(Section section, string label, string value)
    {
        var paragraph = section.AddParagraph();
        paragraph.Format.SpaceAfter = Unit.FromMillimeter(1);
        paragraph.AddFormattedText($"{label}: ", TextFormat.Bold);
        paragraph.AddText(value);
    }

    /// <summary>Đoạn chữ nhiều dòng: mỗi dòng một đoạn, dòng trống giữ khoảng cách.</summary>
    private static void AddText(Section section, string text)
    {
        foreach (var line in text.Replace("\r\n", "\n", StringComparison.Ordinal).Split('\n'))
        {
            var paragraph = section.AddParagraph(line.Replace("\t", "    ", StringComparison.Ordinal));
            paragraph.Format.SpaceAfter = Unit.FromMillimeter(1);
            paragraph.Format.Alignment = ParagraphAlignment.Justify;
        }
    }

    private static Table NewTable(Section section, IReadOnlyList<double> widths, double fontSize)
    {
        var spacer = section.AddParagraph();
        spacer.Format.SpaceBefore = Unit.FromMillimeter(2);
        var table = section.AddTable();
        table.Borders.Width = 0.5;
        table.Borders.Color = Colors.Black;
        table.Format.Font.Size = fontSize;
        table.LeftPadding = Unit.FromMillimeter(1.2);
        table.RightPadding = Unit.FromMillimeter(1.2);
        table.TopPadding = Unit.FromMillimeter(1);
        table.BottomPadding = Unit.FromMillimeter(1);
        foreach (var width in widths)
        {
            table.AddColumn(Unit.FromMillimeter(width));
        }

        return table;
    }

    /// <summary>Chỗ ký hai bên: chức danh in đậm, "(Ký, ghi rõ họ tên)", khoảng trống ký, họ tên.</summary>
    private static void AddSignatures(Section section, (string Title, string Name) left, (string Title, string Name) right)
    {
        var spacer = section.AddParagraph();
        spacer.Format.SpaceBefore = Unit.FromMillimeter(6);
        var table = section.AddTable();
        table.Tag = SignatureTag;
        table.AddColumn(Unit.FromMillimeter(ContentWidthMm / 2));
        table.AddColumn(Unit.FromMillimeter(ContentWidthMm / 2));
        var row = table.AddRow();
        row.KeepWith = 0;
        foreach (var (cell, signer) in new[] { (row.Cells[0], left), (row.Cells[1], right) })
        {
            var title = cell.AddParagraph();
            title.Format.Alignment = ParagraphAlignment.Center;
            title.Format.KeepWithNext = true;
            title.AddFormattedText(signer.Title, TextFormat.Bold);
            title.AddLineBreak();
            title.AddFormattedText("(Ký, ghi rõ họ tên)", TextFormat.Italic);
            var name = cell.AddParagraph(signer.Name);
            name.Format.Alignment = ParagraphAlignment.Center;
            name.Format.SpaceBefore = Unit.FromMillimeter(20);
            name.Format.Font.Bold = true;
        }
    }
}
