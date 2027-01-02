using System.Collections.Concurrent;
using System.Text.Json.Nodes;
using Consent.Application.ConsentTemplates;
using Consent.Domain.OutpatientAssessments;

namespace Consent.Application.OutpatientAssessments;

/// <summary>
/// Nội dung phiếu sàng lọc và nhận định ban đầu ngoại trú dành cho điều dưỡng (QT-KNGT/BM10, quyết định 137) và dành cho bác sĩ
/// (quyết định 165, <see cref="DoctorAssessmentDefinition"/>), chuyển từ bản giấy
/// sang cùng định dạng với mẫu phiếu đồng thuận (<see cref="TemplateDefinition"/>) để dùng lại màn hình nhập liệu, phần kiểm tra
/// dữ liệu và phần in PDF. Nội dung nằm trong gói cài (mỗi phiên bản một file), bệnh viện ban hành lần mới thì thêm phiên bản;
/// phiếu đã lập giữ phiên bản lúc lập.
/// </summary>
public static class OutpatientAssessmentDefinitions
{
    /// <summary>Mã biểu mẫu (in ở chân trang PDF, dùng cho tên file).</summary>
    public const string Code = "QT-KNGT-BM10";

    /// <summary>
    /// Mã của phiếu dành cho bác sĩ: hai bản giấy cùng mã QT-KNGT/BM10, thêm "BS" để file và thư mục xuất PDF của hai phiếu cùng lượt
    /// không trùng tên.
    /// </summary>
    public const string DoctorCode = "QT-KNGT-BM10-BS";

    /// <summary>Tên phiếu trên danh sách xuất PDF (tên trên bản in lấy từ nội dung phiếu).</summary>
    public const string Name = "Phiếu sàng lọc và nhận định ban đầu ngoại trú";

    public const string DoctorName = "Phiếu sàng lọc và nhận định ban đầu ngoại trú (dành cho bác sĩ)";

    /// <summary>Phiên bản dùng cho phiếu lập mới (mỗi loại phiếu đánh số riêng).</summary>
    public const int CurrentVersion = 1;
    public const int DoctorCurrentVersion = 1;

    public static string CodeOf(OutpatientAssessmentKind kind) => kind == OutpatientAssessmentKind.Doctor ? DoctorCode : Code;

    public static string NameOf(string code) => code == DoctorCode ? DoctorName : Name;

    public static int CurrentVersionOf(OutpatientAssessmentKind kind) =>
        kind == OutpatientAssessmentKind.Doctor ? DoctorCurrentVersion : CurrentVersion;

    /// <summary>Nhóm sàng lọc dinh dưỡng; máy chủ tự xếp theo số tháng tuổi (<see cref="AssessmentSettingsService"/>).</summary>
    public const string NutritionGroupKey = "nutritionGroup";
    public const string NutritionAdult = "adult";
    public const string NutritionPediatric = "pediatric";

    /// <summary>Số tuổi ghi sẵn trong nội dung phiếu, theo bản giấy.</summary>
    public const int PaperPediatricYears = 16;

    public const string AllergiesKey = "allergies";
    public const string AllergiesDetailKey = "allergiesDetail";
    public const string HeightKey = "height";
    public const string WeightKey = "weight";
    public const string WeightBeforeKey = "weight3MonthsAgo";

    /// <summary>
    /// Các mục ít thay đổi giữa các lần khám, điền sẵn theo phiếu đã hoàn tất lần trước của người bệnh: dị ứng, trở ngại chăm sóc,
    /// tình trạng sinh sống, chiều cao. Các mục còn lại (té ngã, bệnh lây nhiễm, lý do khám, tinh thần, đau, cân nặng, giáo dục sức
    /// khỏe) phải nhận định lại mỗi lần.
    /// </summary>
    public static IReadOnlyList<string> InheritedKeys { get; } =
    [
        "allergies", "allergiesDetail",
        "barrierLanguage", "barrierLanguageDetail",
        "barrierCognitive", "barrierCognitiveDetail",
        "barrierSensory", "barrierSensoryDetail",
        "barrierReligious", "barrierReligiousDetail",
        "barrierCultural", "barrierCulturalDetail",
        "barrierMobility", "barrierMobilityDetail",
        "livingStatus",
        "height",
    ];

    /// <summary>
    /// Cân nặng của phiếu lần trước được đưa vào ô "Cân nặng 3 tháng trước" khi phiếu đó hoàn tất cách đây từ
    /// <see cref="WeightBeforeMinDays"/> đến <see cref="WeightBeforeMaxDays"/> ngày (khoảng 2–4 tháng).
    /// </summary>
    public const int WeightBeforeMinDays = 60;
    public const int WeightBeforeMaxDays = 120;

    /// <summary>
    /// Câu Có/Không không chọn sẵn: ở "Trạng thái tinh thần: đáp ứng phù hợp", chọn "Không" nghĩa là đáp ứng KHÔNG phù hợp, nên điều
    /// dưỡng phải tự chọn.
    /// </summary>
    public const string MentalStatusKey = "mentalStatusAppropriate";

    /// <summary>
    /// Phiếu mới chọn sẵn "Không" ở các câu Có/Không (quyết định 146), trừ <see cref="MentalStatusKey"/>, và "Không cần thiết" ở các câu
    /// nhu cầu giáo dục sức khỏe (quyết định 169).
    /// </summary>
    public static void ApplyNoDefaults(TemplateDefinition definition, JsonObject target)
    {
        ArgumentNullException.ThrowIfNull(definition);
        ArgumentNullException.ThrowIfNull(target);
        foreach (var block in definition.InputBlocks.Where(b => b.Type == BlockTypes.Choice && b.Key != MentalStatusKey))
        {
            if (block.Options is { Count: 2 } options
                && options.FirstOrDefault(o => o.Value is "no" or "none" or "notNeeded") is { } no
                && (no.Value == "notNeeded" || options.Any(o => o.Value == "yes")))
            {
                target[block.Key!] = no.Value;
            }
        }
    }

    private static readonly ConcurrentDictionary<(OutpatientAssessmentKind Kind, int Version), TemplateDefinition> Cache = new();

    public static TemplateDefinition Current => Get(CurrentVersion);

    public static TemplateDefinition Get(int version, OutpatientAssessmentKind kind = OutpatientAssessmentKind.Nurse) =>
        Cache.GetOrAdd((kind, version), key => Load(CodeOf(key.Kind), key.Version));

    /// <summary>
    /// Câu trả lời điền sẵn từ phiếu lần trước (<paramref name="previous"/> là câu trả lời đang hiển thị của phiếu đó): các mục
    /// <see cref="InheritedKeys"/> có trong nội dung hiện hành, và cân nặng lần trước làm "cân nặng 3 tháng trước" khi
    /// <paramref name="daysSince"/> nằm trong khoảng cho phép. Phiếu cũ hơn <paramref name="maxDays"/> ngày thì chỉ giữ dị ứng "Có", để
    /// không mất cảnh báo dị ứng. Bệnh nhi (<paramref name="pediatric"/>) không kế thừa chiều cao, phải đo lại (quyết định 147). Trả về
    /// các khóa đã điền.
    /// </summary>
    public static IReadOnlyList<string> Inherit(
        TemplateDefinition definition, JsonObject previous, int daysSince, int maxDays, bool pediatric, JsonObject target)
    {
        ArgumentNullException.ThrowIfNull(definition);
        ArgumentNullException.ThrowIfNull(previous);
        ArgumentNullException.ThrowIfNull(target);
        var known = definition.InputBlocks.Select(b => b.Key!).ToHashSet(StringComparer.Ordinal);
        var filled = new List<string>();
        var expired = maxDays == 0 || daysSince > maxDays;
        var allergic = previous[AllergiesKey]?.ToString() == "yes";
        foreach (var key in InheritedKeys.Where(known.Contains))
        {
            var allowed = expired ? allergic && key is (AllergiesKey or AllergiesDetailKey) : !(pediatric && key == HeightKey);
            if (allowed && previous[key] is { } value)
            {
                target[key] = value.DeepClone();
                filled.Add(key);
            }
        }

        if (!expired && daysSince is >= WeightBeforeMinDays and <= WeightBeforeMaxDays && known.Contains(WeightBeforeKey)
            && previous[WeightKey] is { } weight)
        {
            target[WeightBeforeKey] = weight.DeepClone();
            filled.Add(WeightBeforeKey);
        }

        return filled;
    }

    /// <summary>Nội dung phiếu với số tuổi của nhóm bệnh nhi theo tham số đang áp dụng (bản giấy ghi 16 tuổi).</summary>
    public static TemplateDefinition WithPediatricYears(TemplateDefinition definition, int years)
    {
        ArgumentNullException.ThrowIfNull(definition);
        if (years == PaperPediatricYears)
        {
            return definition;
        }

        string? Replace(string? text) => text?
            .Replace($"< {PaperPediatricYears} tuổi", $"< {years} tuổi", StringComparison.Ordinal)
            .Replace($"< {PaperPediatricYears} years old", $"< {years} years old", StringComparison.Ordinal);
        return definition with
        {
            Sections = [.. definition.Sections.Select(section => section with
            {
                Blocks = [.. section.Blocks.Select(block => block with
                {
                    Label = Replace(block.Label),
                    Text = Replace(block.Text),
                    Options = block.Options is { } options ? [.. options.Select(o => o with { Label = Replace(o.Label)! })] : null,
                })],
            })],
        };
    }

    private static TemplateDefinition Load(string code, int version)
    {
        var name = $"OutpatientAssessments.Definitions.{code}-v{version}.json";
        using var stream = typeof(OutpatientAssessmentDefinitions).Assembly.GetManifestResourceStream(name)
            ?? throw new InvalidOperationException($"Thiếu nội dung phiếu nhận định {name}.");
        using var reader = new StreamReader(stream);
        var (definition, errors) = TemplateDefinitionValidator.Parse(reader.ReadToEnd());
        return definition is not null && errors.Count == 0
            ? definition
            : throw new InvalidOperationException($"Nội dung phiếu nhận định {name} không hợp lệ: {string.Join("; ", errors)}");
    }
}
