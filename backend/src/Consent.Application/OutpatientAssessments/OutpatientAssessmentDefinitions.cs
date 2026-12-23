using System.Collections.Concurrent;
using System.Text.Json.Nodes;
using Consent.Application.ConsentTemplates;

namespace Consent.Application.OutpatientAssessments;

/// <summary>
/// Nội dung phiếu sàng lọc và nhận định ban đầu ngoại trú dành cho điều dưỡng (QT-KNGT/BM10, quyết định 137), chuyển từ bản giấy
/// sang cùng định dạng với mẫu phiếu đồng thuận (<see cref="TemplateDefinition"/>) để dùng lại màn hình nhập liệu, phần kiểm tra
/// dữ liệu và phần in PDF. Nội dung nằm trong gói cài (mỗi phiên bản một file), bệnh viện ban hành lần mới thì thêm phiên bản;
/// phiếu đã lập giữ phiên bản lúc lập.
/// </summary>
public static class OutpatientAssessmentDefinitions
{
    /// <summary>Mã biểu mẫu (in ở chân trang PDF, dùng cho tên file).</summary>
    public const string Code = "QT-KNGT-BM10";

    /// <summary>Phiên bản dùng cho phiếu lập mới.</summary>
    public const int CurrentVersion = 1;

    /// <summary>Tuổi phân nhóm sàng lọc dinh dưỡng: dưới 16 tuổi dùng thang PNST (như bản giấy).</summary>
    public const int PediatricAgeLimit = 16;

    public const string NutritionGroupKey = "nutritionGroup";
    public const string NutritionAdult = "adult";
    public const string NutritionPediatric = "pediatric";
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

    private static readonly ConcurrentDictionary<int, TemplateDefinition> Cache = new();

    public static TemplateDefinition Current => Get(CurrentVersion);

    public static TemplateDefinition Get(int version) => Cache.GetOrAdd(version, Load);

    /// <summary>
    /// Câu trả lời điền sẵn từ phiếu lần trước (<paramref name="previous"/> là câu trả lời đang hiển thị của phiếu đó): các mục
    /// <see cref="InheritedKeys"/> có trong nội dung hiện hành, và cân nặng lần trước làm "cân nặng 3 tháng trước" khi
    /// <paramref name="daysSince"/> nằm trong khoảng cho phép. Trả về các khóa đã điền.
    /// </summary>
    public static IReadOnlyList<string> Inherit(TemplateDefinition definition, JsonObject previous, int daysSince, JsonObject target)
    {
        ArgumentNullException.ThrowIfNull(definition);
        ArgumentNullException.ThrowIfNull(previous);
        ArgumentNullException.ThrowIfNull(target);
        var known = definition.InputBlocks.Select(b => b.Key!).ToHashSet(StringComparer.Ordinal);
        var filled = new List<string>();
        foreach (var key in InheritedKeys.Where(known.Contains))
        {
            if (previous[key] is { } value)
            {
                target[key] = value.DeepClone();
                filled.Add(key);
            }
        }

        if (daysSince is >= WeightBeforeMinDays and <= WeightBeforeMaxDays && known.Contains(WeightBeforeKey)
            && previous[WeightKey] is { } weight)
        {
            target[WeightBeforeKey] = weight.DeepClone();
            filled.Add(WeightBeforeKey);
        }

        return filled;
    }

    private static TemplateDefinition Load(int version)
    {
        var name = $"OutpatientAssessments.Definitions.{Code}-v{version}.json";
        using var stream = typeof(OutpatientAssessmentDefinitions).Assembly.GetManifestResourceStream(name)
            ?? throw new InvalidOperationException($"Thiếu nội dung phiếu nhận định {name}.");
        using var reader = new StreamReader(stream);
        var (definition, errors) = TemplateDefinitionValidator.Parse(reader.ReadToEnd());
        return definition is not null && errors.Count == 0
            ? definition
            : throw new InvalidOperationException($"Nội dung phiếu nhận định {name} không hợp lệ: {string.Join("; ", errors)}");
    }
}
