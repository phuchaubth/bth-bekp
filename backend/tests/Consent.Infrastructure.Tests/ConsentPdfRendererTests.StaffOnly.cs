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

    private static ConsentPdfDocument AssessmentDocument(bool completed, bool staffOnly = true)
    {
        var definition = OutpatientAssessmentDefinitions.Current;
        var evaluation = FormDataEvaluator.Evaluate(definition, AssessmentData());
        Assert.True(evaluation.IsValid, string.Join("; ", evaluation.Errors.Select(e => $"{e.Key}: {string.Join(",", e.Value)}")));
        return new ConsentPdfDocument(
            new HospitalOptions(), "Khoa Khám bệnh (giả lập)", OutpatientAssessmentDefinitions.Code, 1, "NDNT-2026-000001", definition,
            evaluation.Data, evaluation.Scores, Patient, null, new DateOnly(2026, 12, 23), IsFinal: completed,
            HospitalConfirmation: completed
                ? new ConsentPdfConfirmation(
                    "Điều dưỡng A (giả lập)", "Điều dưỡng", new DateTimeOffset(2026, 12, 23, 9, 30, 0, TimeSpan.FromHours(7)),
                    SignatureImage.Normalize(TestPng.Signature()).Png)
                : null)
        {
            Encounter = new ConsentEncounter(
                "TN-0001", new DateTimeOffset(2026, 12, 23, 7, 30, 0, TimeSpan.FromHours(7)), "Phòng khám 1 (giả lập)", null),
            StaffOnly = staffOnly,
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
        // Người lớn: in tổng điểm của người lớn, không in dòng tổng của thang trẻ em.
        Assert.Contains("Tổng điểm", text, StringComparison.Ordinal);
        Assert.DoesNotContain("Số yếu tố nguy cơ PNST", text, StringComparison.Ordinal);

        // Cùng nội dung nhưng không đặt StaffOnly thì có thêm ô ký của người bệnh: cờ này mới là thứ bỏ ô ký.
        var withPatient = AllText(MigraDocConsentPdfRenderer.Build(AssessmentDocument(completed: true, staffOnly: false)));
        Assert.Contains(Patient.FullName.ToUpperInvariant(), withPatient.ToUpperInvariant(), StringComparison.Ordinal);
        Assert.True(withPatient.Length > text.Length);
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
        }
    }
}
