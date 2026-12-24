using System.Text.Json.Nodes;
using Consent.Application.ConsentForms;
using Consent.Application.ConsentTemplates;
using Consent.Application.OutpatientAssessments;
using Consent.Application.Settings;
using Consent.Domain.ConsentForms;
using Consent.Infrastructure.Pdf;
using Mdom = MigraDoc.DocumentObjectModel;

namespace Consent.Infrastructure.Tests;

/// <summary>Phiếu nhận định ban đầu ngoại trú (quyết định 137): chỉ điều dưỡng ký, không in ô ký của người bệnh.</summary>
public sealed partial class ConsentPdfRendererTests
{
    private static JsonObject AssessmentData() => new()
    {
        ["fallUnsteady"] = "no",
        ["fallHistory"] = "yes",
        ["fallWorried"] = "no",
        ["fallInterventions"] = new JsonArray("assistAmbulation"),
        ["infectionSymptoms"] = "no",
        ["visitReason"] = "newPatient",
        ["visitReasonDetail"] = "Đau gối phải (giả lập)",
        ["allergies"] = "yes",
        ["allergiesDetail"] = "Dị ứng thuốc X (giả lập)",
        ["mentalStatusAppropriate"] = "no",
        ["barrierLanguage"] = "no",
        ["barrierCognitive"] = "no",
        ["barrierSensory"] = "yes",
        ["barrierSensoryDetail"] = "Nghe kém tai trái",
        ["barrierReligious"] = "no",
        ["barrierCultural"] = "no",
        ["barrierMobility"] = "no",
        ["livingStatus"] = "withFamily",
        ["currentPain"] = "yes",
        ["painOnset"] = "2 ngày",
        ["painLocation"] = "Gối phải",
        ["painScore"] = "4",
        ["painScale"] = "nrs",
        ["height"] = "160",
        ["weight"] = "55",
        ["weight3MonthsAgo"] = "60",
        ["nutritionGroup"] = "adult",
        ["adultAcuteIllnessScore"] = "no",
        ["nurseEduFall"] = "provided",
        ["nurseEduWound"] = "notNeeded",
    };

    private static ConsentPdfDocument AssessmentDocument(bool completed, JsonObject? answers = null)
    {
        var definition = OutpatientAssessmentDefinitions.Current;
        var evaluation = FormDataEvaluator.Evaluate(definition, answers ?? AssessmentData());
        Assert.True(evaluation.IsValid, string.Join("; ", evaluation.Errors.Select(e => $"{e.Key}: {string.Join(",", e.Value)}")));
        var child = evaluation.Data["nutritionGroup"]?.GetValue<string>() == "pediatric";
        return new ConsentPdfDocument(
            new HospitalOptions(), "Khoa Khám bệnh (giả lập)", OutpatientAssessmentDefinitions.Code, 1, "NDNT-2026-000001", definition,
            evaluation.Data, evaluation.Scores, child ? Patient with { FullName = "Lê Bé Na (giả lập)", DateOfBirth = new DateOnly(2019, 3, 2) } : Patient, null, new DateOnly(2026, 12, 23), IsFinal: completed,
            HospitalConfirmation: completed
                ? new ConsentPdfConfirmation(
                    "Điều dưỡng A (giả lập)", "Điều dưỡng", new DateTimeOffset(2026, 12, 23, 9, 30, 0, TimeSpan.FromHours(7)),
                    SignatureImage.Normalize(TestPng.Signature()).Png)
                : null)
        {
            Encounter = new ConsentEncounter(
                "TN-0001", new DateTimeOffset(2026, 12, 23, 7, 30, 0, TimeSpan.FromHours(7)), "Phòng khám 1 (giả lập)", null),
            StaffOnly = true,
        };
    }

    /// <summary>Chữ của cả phiếu: đầu trang (dòng "bản xem trước") rồi thân phiếu.</summary>
    private static string AllText(Mdom.Document layout) =>
        string.Join('\n', layout.Sections.Cast<Mdom.Section>()
            .SelectMany(s => Paragraphs(s.Headers.Primary.Elements).Append(SectionText(s))));

    [Fact]
    public void StaffOnlyAssessment_PrintsTheNurseSignature_AndNoPatientSignatureSlot()
    {
        var text = AllText(MigraDocConsentPdfRenderer.Build(AssessmentDocument(completed: true)));

        Assert.Contains("Điều dưỡng thực hiện", text, StringComparison.Ordinal);
        Assert.Contains("Điều dưỡng A (giả lập)", text, StringComparison.Ordinal);
        Assert.DoesNotContain("Người bệnh/Người đại diện", text, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("Patient/", text, StringComparison.Ordinal);
        Assert.DoesNotContain("BẢN XEM TRƯỚC", text, StringComparison.Ordinal);
        // Nội dung nhận định có trên phiếu: BMI, phần trăm sụt cân tự tính, số lượt tiếp nhận.
        Assert.Contains("21,5", text, StringComparison.Ordinal);
        Assert.Contains("9,1", text, StringComparison.Ordinal);
        Assert.Contains("Dị ứng thuốc X (giả lập)", text, StringComparison.Ordinal);
    }

    /// <summary>Bệnh nhi có triệu chứng lây nhiễm: các nhánh còn lại của phiếu.</summary>
    private static JsonObject PediatricData()
    {
        var data = AssessmentData();
        foreach (var (key, value) in new (string, string)[]
        {
            ("infectionSymptoms", "yes"), ("infectionEpidemiology", "yes"), ("infectionCloseContact", "no"),
            ("infectionIntervention", "screeningClinic"), ("nutritionGroup", "pediatric"), ("height", "120"), ("weight", "20"),
            ("weight3MonthsAgo", "21"), ("pnstWeightLoss", "yes"), ("pnstPoorWeightGain", "no"), ("pnstPoorIntake", "yes"),
            ("pnstNoticeableLoss", "no"), ("nurseEduWound", "provided"),
        })
        {
            data[key] = value;
        }

        return data;
    }

    private static List<string> Lines(JsonObject answers) =>
        [.. SectionText(MigraDocConsentPdfRenderer.Build(AssessmentDocument(completed: true, answers)).LastSection).Split('\n')];

    private static string After(List<string> lines, string start, int cell = 1) =>
        lines[lines.FindIndex(line => line.StartsWith(start, StringComparison.Ordinal)) + 1 + cell]; // câu hỏi có thêm dòng tiếng Anh

    [Fact]
    public void Assessment_FollowsThePaperOrder_AndMarksTheAdultScale()
    {
        var lines = Lines(AssessmentData());
        var text = string.Join('\n', lines);

        int[] order = [.. new[] { "A – SÀNG LỌC", "B – SÀNG LỌC", "C – ĐÁNH GIÁ", "Dành cho người lớn", "D – NHU CẦU", "Điều dưỡng thực hiện" }
            .Select(part => text.IndexOf(part, StringComparison.Ordinal))];
        Assert.DoesNotContain(-1, order);
        Assert.Equal(order.Order(), order);
        // BMI 21,5 (0 điểm), sụt 9,1% (1 điểm), không bệnh cấp (0 điểm): tổng 1.
        Assert.Contains(lines, line => line.StartsWith("☒\u00A0≥ 20", StringComparison.Ordinal));
        Assert.Contains(lines, line => line.StartsWith("☒\u00A05 – 10%", StringComparison.Ordinal));
        Assert.Contains("☒\u00A01", lines);
        foreach (var points in new[] { 0, 2, 3, 4, 5, 6 })
        {
            Assert.Contains($"☐\u00A0{points}", lines);
        }

        // Người lớn thì không in phần của bệnh nhi.
        Assert.DoesNotContain("bệnh nhi", text, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("PNST", text, StringComparison.Ordinal);
        Assert.Contains("09 giờ (hour) 30 phút (minute), ngày (day) 23 tháng (month) 12 năm (year) 2026", text, StringComparison.Ordinal);
    }

    [Fact]
    public void Assessment_ForAChild_MarksThePediatricScale_AndOmitsTheAdultScale()
    {
        var lines = Lines(PediatricData());

        Assert.Equal("☒", After(lines, "Bé có sụt cân không chủ đích"));
        Assert.Equal("☐", After(lines, "Bé có sụt cân không chủ đích", 2));
        Assert.Equal("☐", After(lines, "Bé có chậm tăng cân"));
        Assert.Equal("☒", After(lines, "Bé có chậm tăng cân", 2));
        Assert.DoesNotContain(lines, line => line.Contains("người lớn", StringComparison.OrdinalIgnoreCase)
            || line.Contains("≥ 20", StringComparison.Ordinal) || line.Contains("(Risk level)", StringComparison.Ordinal));
        Assert.Contains(lines, line => line.StartsWith("☒\u00A0Chuyển người bệnh đến phòng khám sàng lọc", StringComparison.Ordinal));
        Assert.Contains(lines, line => line.StartsWith("☐\u00A0Hướng dẫn người bệnh đeo khẩu trang", StringComparison.Ordinal));
    }

    [Fact]
    public void Assessment_ForAChild_PrintsTheConfiguredAge()
    {
        var text = SectionText(MigraDocConsentPdfRenderer.Build(
            AssessmentDocument(completed: true, PediatricData()) with { PediatricYears = 18 }).LastSection);

        Assert.Contains("Dành cho bệnh nhi (< 18 tuổi)", text, StringComparison.Ordinal);
        Assert.Contains("(< 18 years old)", text, StringComparison.Ordinal);
        Assert.DoesNotContain("< 16", text, StringComparison.Ordinal);
    }

    [Fact]
    public void Assessment_WithLongAnswers_ShrinksTheText_ToStayOnTwoPages()
    {
        var answers = PediatricData();
        foreach (var key in new[] { "Language", "Cognitive", "Sensory", "Religious", "Cultural", "Mobility" })
        {
            answers[$"barrier{key}"] = "yes";
            answers[$"barrier{key}Detail"] = string.Concat(Enumerable.Repeat("Cần người nhà hỗ trợ (giả lập). ", 4)).Trim();
        }

        Assert.InRange(PageCount(new MigraDocConsentPdfRenderer().Render(AssessmentDocument(completed: true, answers))), 1, 2);
    }

    [Fact]
    public void StaffOnlyAssessment_Draft_IsMarkedAsPreview_AndRendersWithinTwoPages()
    {
        var draft = AssessmentDocument(completed: false);

        Assert.Contains("BẢN XEM TRƯỚC", AllText(MigraDocConsentPdfRenderer.Build(draft)), StringComparison.Ordinal);
        var renderer = new MigraDocConsentPdfRenderer();
        Assert.InRange(PageCount(renderer.Render(draft)), 1, 2);
        var bytes = renderer.Render(AssessmentDocument(completed: true));
        Assert.InRange(PageCount(bytes), 1, 2);
        if (Environment.GetEnvironmentVariable("BEKP_TEST_PDF_DIR") is { Length: > 0 } directory)
        {
            File.WriteAllBytes(Path.Combine(directory, "phieu-nhan-dinh.pdf"), bytes);
            File.WriteAllBytes(
                Path.Combine(directory, "phieu-nhan-dinh-benh-nhi.pdf"), renderer.Render(AssessmentDocument(completed: true, PediatricData())));
        }
    }
}
