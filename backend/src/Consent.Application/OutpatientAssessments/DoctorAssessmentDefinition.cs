using System.Globalization;
using System.Text.Json.Nodes;
using Consent.Application.ConsentTemplates;

namespace Consent.Application.OutpatientAssessments;

/// <summary>
/// Phần riêng của phiếu sàng lọc và nhận định ban đầu ngoại trú dành cho bác sĩ (QT-KNGT/BM10, quyết định 165): khóa các mục, câu
/// chọn sẵn, và mức nguy cơ dinh dưỡng suy ra từ phiếu điều dưỡng đã ký.
/// </summary>
public static class DoctorAssessmentDefinition
{
    public const string AdultLevelKey = "adultNutritionLevel";
    public const string PediatricLevelKey = "pediatricNutritionLevel";

    public const string LevelNone = "none";
    public const string LevelModerate = "moderate";
    public const string LevelHigh = "high";
    public const string LevelVeryHigh = "veryHigh";
    public const string LevelPnstLow = "low";
    public const string LevelPnstRisk = "risk";

    public const string DietCounselingKey = "dietCounseling";
    public const string DietRegimensKey = "dietRegimens";
    public const string DietOtherKey = "dietOther";
    public const string NotNeeded = "notNeeded";
    public const string Needed = "needed";
    public const string Provided = "provided";

    /// <summary>Phần B: mỗi nội dung giáo dục sức khỏe chọn <see cref="NotNeeded"/> hoặc <see cref="Provided"/>.</summary>
    public static IReadOnlyList<string> EducationKeys { get; } = ["eduFall", "eduWound", "eduPain", "eduNewPatient", "eduOther"];

    public const string EducationOtherDetailKey = "eduOtherDetail";

    /// <summary>Tổng điểm, BMI trên phiếu điều dưỡng.</summary>
    public const string NurseAdultScoreKey = "adultNutritionTotal";
    public const string NursePnstScoreKey = "pnstTotal";
    public const string NurseBmiKey = "bmi";

    public static string LevelKey(bool pediatric) => pediatric ? PediatricLevelKey : AdultLevelKey;

    /// <summary>Phiếu mới chọn sẵn "Không cần thiết" ở mục tư vấn chế độ ăn và các nội dung giáo dục sức khỏe (bệnh viện chọn).</summary>
    public static void ApplyDefaults(JsonObject target)
    {
        ArgumentNullException.ThrowIfNull(target);
        foreach (var key in EducationKeys.Prepend(DietCounselingKey))
        {
            target[key] = NotNeeded;
        }
    }

    public static int? NurseScore(IReadOnlyDictionary<string, ScoreResult> scores, bool pediatric)
    {
        ArgumentNullException.ThrowIfNull(scores);
        return scores.TryGetValue(pediatric ? NursePnstScoreKey : NurseAdultScoreKey, out var score) ? score.Total : null;
    }

    /// <summary>
    /// Mức nguy cơ theo bảng của phiếu bác sĩ. Người lớn: trên 4 điểm, BMI dưới 16,0 hoặc trên 30 là rất cao; 2–4 điểm là cao; 1 điểm là
    /// trung bình; 0 điểm là không nguy cơ. Bệnh nhi: từ 2 yếu tố nguy cơ PNST. Trả về <c>null</c> khi phiếu điều dưỡng xếp nhóm tuổi khác.
    /// </summary>
    public static string? SuggestLevel(JsonObject nurseData, IReadOnlyDictionary<string, ScoreResult> scores, bool pediatric)
    {
        ArgumentNullException.ThrowIfNull(nurseData);
        if (NurseScore(scores, pediatric) is not { } score)
        {
            return null;
        }

        if (pediatric)
        {
            return score >= 2 ? LevelPnstRisk : LevelPnstLow;
        }

        // BMI trên phiếu viết dấu phẩy thập phân ("21,5").
        var extremeBmi = decimal.TryParse(
                nurseData[NurseBmiKey]?.ToString().Replace(',', '.'), NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var bmi)
            && bmi is < 16m or > 30m;
        return score > 4 || extremeBmi ? LevelVeryHigh
            : score >= 2 ? LevelHigh
            : score == 1 ? LevelModerate
            : LevelNone;
    }
}
