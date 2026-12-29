using System.Text.Json.Nodes;
using Consent.Application.ConsentForms;
using Consent.Application.ConsentTemplates;
using Consent.Application.OutpatientAssessments;
using Consent.Application.Settings;
using Consent.Domain.ConsentForms;
using Consent.Domain.OutpatientAssessments;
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

    // ----- Phiếu dành cho bác sĩ (quyết định 165) -----

    private static JsonObject DoctorData() => new()
    {
        ["nutritionGroup"] = "adult",
        ["adultNutritionLevel"] = "high",
        ["dietCounseling"] = "needed",
        ["dietRegimens"] = new JsonArray("thrombocytopenia", "other"),
        ["dietOther"] = "Ăn nhạt (giả lập)",
        ["eduFall"] = "provided",
        ["eduWound"] = "notNeeded",
        ["eduPain"] = "notNeeded",
        ["eduNewPatient"] = "provided",
        ["eduOther"] = "provided",
        ["eduOtherDetail"] = "Uống thuốc đúng giờ (giả lập)",
    };

    private static ConsentPdfDocument DoctorDocument(bool completed, JsonObject answers)
    {
        var definition = OutpatientAssessmentDefinitions.Get(1, OutpatientAssessmentKind.Doctor);
        var evaluation = FormDataEvaluator.Evaluate(definition, answers);
        Assert.True(evaluation.IsValid, string.Join("; ", evaluation.Errors.Keys));
        var nurse = AssessmentDocument(completed, answers["nutritionGroup"]!.GetValue<string>() == "pediatric" ? PediatricData() : null);
        return nurse with
        {
            TemplateCode = OutpatientAssessmentDefinitions.DoctorCode,
            FormNo = "NDBS-2026-000002",
            Definition = definition,
            Data = evaluation.Data,
            Scores = evaluation.Scores,
            HospitalConfirmation = nurse.HospitalConfirmation is { } signed ? signed with { Name = "Bác sĩ B (giả lập)", Title = "Bác sĩ" } : null,
            AssessmentKind = OutpatientAssessmentKind.Doctor,
        };
    }

    [Fact]
    public void DoctorAssessment_PrintsThePaperForm_WithTheChosenAnswers_AndTheDoctorSignature()
    {
        var text = AllText(MigraDocConsentPdfRenderer.Build(DoctorDocument(completed: true, DoctorData())));
        var lines = text.Split('\n');

        Assert.Contains("(Dành cho bác sĩ)", text, StringComparison.Ordinal);
        Assert.Contains("(For doctors)", text, StringComparison.Ordinal);
        Assert.Contains("Bác sĩ thực hiện", text, StringComparison.Ordinal);
        Assert.Contains("Bác sĩ B (giả lập)", text, StringComparison.Ordinal);
        Assert.DoesNotContain("iều dưỡng", text, StringComparison.Ordinal);
        Assert.Contains(lines, l => l.StartsWith('☒') && l.Contains("Nguy cơ cao (2-4 điểm)", StringComparison.Ordinal));
        Assert.Contains(lines, l => l.StartsWith('☐') && l.Contains("Không nguy cơ (0 điểm)", StringComparison.Ordinal));
        Assert.Contains(lines, l => l.StartsWith('☒') && l.Contains("giảm tiểu cầu", StringComparison.Ordinal));
        Assert.Contains(lines, l => l.StartsWith('☐') && l.Contains("thiếu sắt", StringComparison.Ordinal));
        Assert.Contains("Ăn nhạt (giả lập)", text, StringComparison.Ordinal);
        Assert.Contains("Uống thuốc đúng giờ (giả lập)", text, StringComparison.Ordinal);
        // Người lớn không in phần bệnh nhi.
        Assert.DoesNotContain("PNST", text, StringComparison.Ordinal);
    }

    [Fact]
    public void DoctorAssessment_ForAChild_PrintsOnlyThePnstTable_WithTheConfiguredAge()
    {
        var answers = DoctorData();
        answers["nutritionGroup"] = "pediatric";
        answers["pediatricNutritionLevel"] = "risk";
        var text = AllText(MigraDocConsentPdfRenderer.Build(DoctorDocument(completed: true, answers) with { PediatricYears = 18 }));

        Assert.Contains("Dành cho bệnh nhi (< 18 tuổi)", text, StringComparison.Ordinal);
        Assert.Contains(text.Split('\n'), l => l.StartsWith('☒') && l.Contains("≥ 2 yếu tố nguy cơ", StringComparison.Ordinal));
        Assert.DoesNotContain("Dành cho người lớn", text, StringComparison.Ordinal);
    }

    [Fact]
    public void DoctorAssessment_StaysWithinTwoPages_EvenWithLongNotes()
    {
        var renderer = new MigraDocConsentPdfRenderer();
        var child = DoctorData();
        child["nutritionGroup"] = "pediatric";
        child["pediatricNutritionLevel"] = "low";
        var completed = renderer.Render(DoctorDocument(completed: true, DoctorData()));
        var pediatric = renderer.Render(DoctorDocument(completed: true, child));
        var longNotes = DoctorData();
        var note = string.Concat(Enumerable.Repeat("Nội dung tư vấn (giả lập). ", 18)).Trim();
        longNotes["dietOther"] = note;
        longNotes["eduOtherDetail"] = note;

        Assert.InRange(PageCount(completed), 1, 2);
        Assert.InRange(PageCount(pediatric), 1, 2);
        Assert.InRange(PageCount(renderer.Render(DoctorDocument(completed: true, longNotes))), 1, 2);
        Assert.Contains(
            "BẢN XEM TRƯỚC", AllText(MigraDocConsentPdfRenderer.Build(DoctorDocument(completed: false, DoctorData()))), StringComparison.Ordinal);
        if (Environment.GetEnvironmentVariable("BEKP_TEST_PDF_DIR") is { Length: > 0 } directory)
        {
            File.WriteAllBytes(Path.Combine(directory, "phieu-bac-si.pdf"), completed);
            File.WriteAllBytes(Path.Combine(directory, "phieu-bac-si-benh-nhi.pdf"), pediatric);
        }
    }

    /// <summary>Giờ được duyệt (quyết định 176): bản in ghi giờ đó và nói rõ là giờ được duyệt; ký bình thường thì không có dòng này.</summary>
    [Fact]
    public void ApprovedSigningTime_IsMarkedOnThePrint()
    {
        var nurse = AssessmentDocument(completed: true);
        var consent = HospitalDocument("TTNB-NGOAITRU") with { IsFinal = true, HospitalConfirmation = nurse.HospitalConfirmation };

        static ConsentPdfDocument Approved(ConsentPdfDocument document) =>
            document with { HospitalConfirmation = document.HospitalConfirmation! with { IsApprovedTime = true } };

        Assert.Contains("(giờ được duyệt)", AllText(MigraDocConsentPdfRenderer.Build(Approved(nurse))), StringComparison.Ordinal);
        Assert.DoesNotContain("giờ được duyệt", AllText(MigraDocConsentPdfRenderer.Build(nurse)), StringComparison.Ordinal);
        Assert.Contains("Xác nhận lúc 09:30, 23/12/2026 (giờ được duyệt)", AllText(MigraDocConsentPdfRenderer.Build(Approved(consent))), StringComparison.Ordinal);
        Assert.DoesNotContain("giờ được duyệt", AllText(MigraDocConsentPdfRenderer.Build(consent)), StringComparison.Ordinal);
    }
}
