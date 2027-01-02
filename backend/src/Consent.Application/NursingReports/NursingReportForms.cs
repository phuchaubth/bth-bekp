using Consent.Domain.NursingReports;

namespace Consent.Application.NursingReports;

/// <summary>
/// Một mẫu báo cáo khoa (quyết định 131): các mục, dòng, phần tick của mẫu và các tập khóa suy ra từ đó. Báo cáo ghi mẫu của
/// mình khi lưu (<see cref="NursingReportFigures.Kind"/>); kiểm tra dữ liệu, công thức, bảng tổng hợp và bản in đều theo mẫu của
/// báo cáo, không theo mẫu khoa đang cài.
/// </summary>
public sealed class NursingReportDefinition
{
    private readonly Dictionary<string, NursingReportItem> _items;

    internal NursingReportDefinition(
        NursingReportFormKind kind, string category, IReadOnlyList<NursingReportSection> sections, IReadOnlyList<NursingReportCheck> checks)
    {
        Kind = kind;
        Category = category;
        Sections = sections;
        Checks = checks;
        Items = [.. sections.SelectMany(s => s.Items)];
        _items = Items.ToDictionary(i => i.Key, StringComparer.Ordinal);
        ValueKeys = new HashSet<string>(
            sections.SelectMany(s => s.Items.Select(i => i.Key).Concat(s.ValueKey is null ? [] : [s.ValueKey])),
            StringComparer.Ordinal);
        CheckKeys = new HashSet<string>(checks.Select(c => c.Key), StringComparer.Ordinal);
        FormulaItems = [.. Items.Where(i => i.Formula is not null)];
        SumItems = [.. Items.Where(i => i.SumOf is not null)];
        CarryOverKeys = [.. Items.Where(i => i.CarryOver).Select(i => i.Key)];
        WardTables = [.. sections.SelectMany(s => s.WardTables ?? [])];
        Dto = new NursingReportFormDto(
            NursingReportForm.Title,
            category,
            sections,
            checks,
            NursingReportForm.IssueLabel,
            NursingReportForm.OkLabel,
            NursingReportForm.NotesLabel,
            NursingReportForm.MaxValue,
            NursingDailyReport.NotesMaxLength,
            kind);
    }

    public NursingReportFormKind Kind { get; }

    /// <summary>Ghi ở góc phải đầu báo cáo khoa như bản giấy.</summary>
    public string Category { get; }

    public IReadOnlyList<NursingReportSection> Sections { get; }

    public IReadOnlyList<NursingReportCheck> Checks { get; }

    /// <summary>Mọi dòng con của các mục, theo thứ tự trong mẫu.</summary>
    public IReadOnlyList<NursingReportItem> Items { get; }

    /// <summary>Mọi khóa số liệu khoa nhập được ở mẫu này (dòng con và dòng tiêu đề là ô nhập).</summary>
    public IReadOnlySet<string> ValueKeys { get; }

    public IReadOnlySet<string> CheckKeys { get; }

    /// <summary>Các dòng tính tự động (quyết định 46), theo thứ tự trong mẫu.</summary>
    public IReadOnlyList<NursingReportItem> FormulaItems { get; }

    /// <summary>Các dòng tổng tự cộng, sửa được (<see cref="NursingReportItem.SumOf"/>).</summary>
    public IReadOnlyList<NursingReportItem> SumItems { get; }

    public IReadOnlyList<string> CarryOverKeys { get; }

    /// <summary>Các bảng số liệu theo khoa của mẫu (chỉ mẫu Khám bệnh có).</summary>
    public IReadOnlyList<NursingReportWardTable> WardTables { get; }

    public bool HasWardTables => WardTables.Count > 0;

    /// <summary>Mẫu trả cho giao diện.</summary>
    public NursingReportFormDto Dto { get; }

    /// <summary>Tên dòng theo khóa, để ghi thông báo lỗi.</summary>
    public string LabelOf(string key) => _items.TryGetValue(key, out var item) ? item.Label : key;

    /// <summary>Phiên bản mẫu thêm dòng <paramref name="key"/> (1 với dòng có từ đầu và cột không phải dòng của báo cáo khoa).</summary>
    public int Since(string key) => _items.TryGetValue(key, out var item) ? item.Since : 1;
}

/// <summary>
/// Các mẫu báo cáo khoa (quyết định 131). <see cref="Clinical"/> là mẫu Lâm sàng của <see cref="NursingReportForm"/>, không đổi.
/// <see cref="DayTreatment"/> (khoa Điều trị ban ngày) và <see cref="Outpatient"/> (khoa Khám bệnh) theo hai bản giấy bệnh viện
/// gửi tháng 12/2026, dùng lại khóa và nhãn của mẫu Lâm sàng ở các dòng giống nhau để bảng tổng hợp và dashboard đọc như cũ.
/// </summary>
public static class NursingReportForms
{
    /// <summary>Bảng "Số lượng BN chờ nhập viện" theo khoa của mẫu Khám bệnh.</summary>
    public const string WaitingWardTable = "waiting";

    /// <summary>Bảng "Số lượng người bệnh chưa có giường" theo khoa của mẫu Khám bệnh.</summary>
    public const string NoBedWardTable = "noBed";

    /// <summary>Dòng tổng "NB còn sau 16h00" của mẫu Điều trị ban ngày và bốn dòng con của nó.</summary>
    public const string After16hKey = "after16h";

    public static IReadOnlyList<string> After16hParts { get; } = ["after16hTt", "after16hTm", "after16hHtl", "after16hPhlebotomy"];

    public static NursingReportDefinition Clinical { get; } = new(
        NursingReportFormKind.Clinical, NursingReportForm.Category, NursingReportForm.Sections, NursingReportForm.Checks);

    /// <summary>
    /// Mẫu Điều trị ban ngày: mẫu Lâm sàng, dòng "NB còn sau 16h00" là dòng tổng của bốn dòng con (TT, TM, HTL, Rút máu) và dòng
    /// "NB truyền hóa chất" ghi là "NB tiêm truyền hóa chất".
    /// </summary>
    public static NursingReportDefinition DayTreatment { get; } = new(
        NursingReportFormKind.DayTreatment,
        NursingReportForm.Category,
        [.. NursingReportForm.Sections.Select(s => s with { Items = [.. s.Items.SelectMany(DayTreatmentItems)] })],
        NursingReportForm.Checks);

    /// <summary>
    /// Mẫu Khám bệnh: mục I, II (không có trực ca), III (số liệu phòng khám và hai bảng theo khoa), V; không có mục IV (ADR) và mục
    /// VI (số lượng NB nội trú); phần tick 5 dòng. Số mục nhảy từ III sang V như bản giấy.
    /// </summary>
    public static NursingReportDefinition Outpatient { get; } = new(
        NursingReportFormKind.Outpatient,
        "Khoa Khám bệnh",
        [
            ClinicalSection("I."),
            ClinicalSection("II.", except: ["shift1", "shift2"]),
            new(
                "III. TÌNH HÌNH NGƯỜI BỆNH",
                [
                    ClinicalItem("transfusedToday"),
                    ClinicalItem("bloodProductsToday"),
                    new("visits", "TSNB đến khám"),
                    ClinicalItem("phlebotomy"),
                    ClinicalItem("injections"),
                    new("after1530", "NB còn sau 15h30"),
                    ClinicalItem("chemicalInfusion"),
                ],
                WardTables:
                [
                    new(WaitingWardTable, "Số lượng BN chờ nhập viện:"),
                    new(NoBedWardTable, "Số lượng người bệnh chưa có giường"),
                ]),
            ClinicalSection("V."),
        ],
        [.. NursingReportForm.Checks.Where(c => c.Key is "professional" or "patientFeedback" or "security" or "facilities" or "speakers")]);

    /// <summary>
    /// Mẫu Thủ thuật (quyết định 168): các dòng bệnh viện đánh dấu trên bản giấy. Mục I, II (không có trực ca), III (theo dõi người
    /// bệnh, chiết tách, thủ thuật); không có mục IV (ADR), V (ngoại viện), VI (số lượng NB); phần tick 6 dòng.
    /// </summary>
    public static NursingReportDefinition Procedure { get; } = new(
        NursingReportFormKind.Procedure,
        NursingReportForm.Category,
        [
            ClinicalSection("I."),
            ClinicalSection("II.", except: ["shift1", "shift2"]),
            ClinicalSection(
                "III.",
                only:
                [
                    "oxygen", "monitored", "apheresisWbc", "apheresisStemCell", "apheresisLymphocyte", "boneMarrow", "marrowBiopsy",
                    "lymphNodeBiopsy", "skinBiopsy", "lumbarPuncture", "hickman", "btdd", "catheterRemoval", "anesthesia", "cvp",
                    "paracentesis", "thoracentesis",
                ]),
        ],
        [.. NursingReportForm.Checks.Where(c => c.Key is not ("drugAdministration" or "speakers"))]);

    /// <summary>Mọi mẫu, mẫu Lâm sàng đứng đầu.</summary>
    public static IReadOnlyList<NursingReportDefinition> All { get; } = [Clinical, Outpatient, DayTreatment, Procedure];

    /// <summary>
    /// Phần tick của mọi mẫu theo thứ tự mẫu Lâm sàng (dòng chỉ mẫu khác có thì đứng sau): mục E của bảng tổng hợp và dashboard
    /// duyệt danh sách này.
    /// </summary>
    public static IReadOnlyList<NursingReportCheck> AllChecks { get; } =
        [.. All.SelectMany(d => d.Checks).DistinctBy(c => c.Key, StringComparer.Ordinal)];

    /// <summary>Mẫu theo loại; loại không biết (dữ liệu cũ, bản sau thêm loại) đọc như mẫu Lâm sàng.</summary>
    public static NursingReportDefinition For(NursingReportFormKind kind) => kind switch
    {
        NursingReportFormKind.Outpatient => Outpatient,
        NursingReportFormKind.DayTreatment => DayTreatment,
        NursingReportFormKind.Procedure => Procedure,
        _ => Clinical,
    };

    private static IEnumerable<NursingReportItem> DayTreatmentItems(NursingReportItem item) => item.Key switch
    {
        After16hKey => [item with { Label = "NB còn sau 16h00:", SumOf = After16hParts }],
        "after16hTt" => [item with { Label = "1/ NB còn sau 16h00 (TT)" }],
        "after16hTm" =>
        [
            item with { Label = "2/ NB còn sau 16h00 (TM)" },
            new("after16hHtl", "3/ NB còn sau 16h00 (HTL)"),
            new("after16hPhlebotomy", "4/ NB còn sau 16h00 (Rút máu)"),
        ],
        "chemicalInfusion" => [item with { Label = "NB tiêm truyền hóa chất" }],
        _ => [item],
    };

    private static NursingReportItem ClinicalItem(string key) =>
        NursingReportForm.Sections.SelectMany(s => s.Items).First(i => i.Key == key);

    /// <summary>Một mục của mẫu Lâm sàng theo số mục ("I.", "II."…), bỏ các dòng <paramref name="except"/>, hoặc chỉ lấy các dòng <paramref name="only"/>.</summary>
    private static NursingReportSection ClinicalSection(string number, IReadOnlyList<string>? except = null, IReadOnlyList<string>? only = null)
    {
        var section = NursingReportForm.Sections.First(s => s.Title.StartsWith(number + " ", StringComparison.Ordinal));
        return section with
        {
            Items = [.. section.Items.Where(i => except?.Contains(i.Key) != true && only?.Contains(i.Key) != false)],
        };
    }
}
