using System.Text.Json.Nodes;
using Consent.Application.ConsentTemplates;
using Consent.Domain.ConsentTemplates;
using Consent.Domain.Identity;
using Consent.Tests.Samples;

namespace Consent.Application.Tests;

/// <summary>
/// Mẫu phiếu thật được khởi tạo sẵn (QT-KNGT-BM03, quyết định 104; 40-BV2, quyết định 202) và bốn mẫu bản giấy trước đây (nay
/// là mẫu minh họa của kiểm thử).
/// </summary>
public sealed class HospitalTemplateTests
{
    public static TheoryData<string> Codes =>
        new() { "QT-KNGT-BM03", "40-BV2", "QT-KNGT-BM02", "TTNB-NGOAITRU", "QT-KNGT-BM10", "TUVAN-CONGTT" };

    private static TemplateDefinition Definition(string code) =>
        TemplateDefinitionValidator.Parse(SampleConsentTemplates.Get(code).ContentJson).Definition!;

    [Fact]
    public void DefaultTemplates_AreTheOutpatientRegistration_AndTheInpatientAdmissionForm()
    {
        var roles = DefaultConsentTemplates.All.ToDictionary(t => t.Code, t => t.HospitalSignerRoleCode);

        Assert.Equal(
            new Dictionary<string, string> { ["QT-KNGT-BM03"] = SystemRoles.Receptionist, ["40-BV2"] = SystemRoles.Nurse }, roles);
        Assert.Equal("40-BV2", DefaultConsentTemplates.InpatientAdmissionCode);
        Assert.All(DefaultConsentTemplates.All, t =>
        {
            Assert.Equal(ConsentTemplate.NormalizeCode(t.Code), t.Code);
            Assert.InRange(t.Code.Length, 1, ConsentTemplate.CodeMaxLength);
            Assert.InRange(t.Name.Length, 1, ConsentTemplate.NameMaxLength);
        });
    }

    [Theory]
    [MemberData(nameof(Codes))]
    public void DefaultTemplates_AreValid(string code)
    {
        var (definition, errors) = TemplateDefinitionValidator.Parse(SampleConsentTemplates.Get(code).ContentJson);

        Assert.Empty(errors);
        Assert.NotNull(definition);
    }

    [Theory]
    [InlineData("QT-KNGT-BM03", false)]
    [InlineData("40-BV2", false)]
    [InlineData("QT-KNGT-BM02", false)]
    [InlineData("TTNB-NGOAITRU", false)]
    [InlineData("QT-KNGT-BM10", false)]
    [InlineData("TUVAN-CONGTT", true)]
    public void OnlyThePortalConsultation_AsksForAgreeOrDisagree(string code, bool requiresDecision)
    {
        var signatures = Definition(code).Signatures!;

        Assert.Equal(requiresDecision, signatures.RequiresDecision);
        if (requiresDecision)
        {
            Assert.Equal("Đồng ý (Agree)", signatures.AgreeLabel);
            Assert.Equal("Không đồng ý (Disagree)", signatures.RefuseLabel);
            Assert.StartsWith("Ông/bà đã xem và đồng ý", signatures.DecisionLabel, StringComparison.Ordinal);
        }
    }

    /// <summary>
    /// Bệnh viện yêu cầu 15/11/2026: TTNB, TUVAN không in dòng khoa; phiếu tư vấn in phần I song ngữ; BM02 in như bản giấy
    /// (đầu phiếu có mã tài liệu, song ngữ). Quyết định 43: BM10 và phiếu tư vấn in theo bản giấy (không dòng khoa, song ngữ).
    /// </summary>
    [Theory]
    [InlineData("QT-KNGT-BM02", false, true)]
    [InlineData("TTNB-NGOAITRU", true, true)]
    [InlineData("QT-KNGT-BM10", true, true)]
    [InlineData("TUVAN-CONGTT", true, true)]
    public void HeaderAndPatientSection_FollowThePaperForm(string code, bool hideDepartment, bool bilingual)
    {
        var definition = Definition(code);

        Assert.Equal(hideDepartment, definition.HideDepartment);
        Assert.Equal(bilingual, definition.Bilingual);
    }

    /// <summary>BM02 theo bản giấy bệnh viện gửi 15/11/2026 (mã QT-KNGT/BM02, lần ban hành 09).</summary>
    [Fact]
    public void Bm02_FollowsThePaperLayout()
    {
        var definition = Definition("QT-KNGT-BM02");
        var blocks = definition.Sections.SelectMany(s => s.Blocks).ToList();

        Assert.Equal(new TemplateDocumentControl("QT-KNGT/BM02", "09", string.Empty), definition.DocumentControl);
        // Tiêu đề 4 dòng như bản giấy; dòng trong ngoặc là dòng phụ (PDF không viết hoa).
        Assert.Equal(
            [
                "Giấy đồng thuận",
                "(Về chế độ thanh toán và quyền lợi khám chữa bệnh Bảo hiểm y tế)",
                "Consent Form",
                "(Regarding Payment Policy and Health Insurance Benefits for Medical Examination and Treatment)",
            ],
            definition.Title.Split('\n'));
        Assert.Null(definition.Subtitle);
        // Thông tin người bệnh như bản giấy: họ tên; ngày sinh, giới tính; mã BN; số thẻ BHYT (trường của phiếu, in ở đầu).
        Assert.Equal(
            ["fullName", "dateOfBirth+gender", "patientCode", "field:insuranceNumber"],
            definition.PatientLines!.Select(line => string.Join('+', line.Select(i => i.Patient ?? $"field:{i.Field}"))));
        Assert.Equal(["Nam/Male", "Nữ/Female"], definition.PatientLines![1][1].Options!);
        // Không còn tiêu đề phần; câu chọn chế độ chỉ in hai ô; nhân viên hướng dẫn ký bên trái, tên ô ký giữ chữ thường.
        Assert.All(definition.Sections, s => Assert.Null(s.Title));
        Assert.True(blocks.Single(b => b.Key == "careScheme").PrintOptionsOnly);
        Assert.True(definition.Signatures!.HospitalFirst);
        Assert.True(definition.Signatures.PlainTitles);
        Assert.Equal("Nhân viên hướng dẫn/ Counseling Staff", definition.Signatures.Hospital);
        Assert.Equal("Người thỏa thuận/ Declarant", definition.Signatures.Patient);
    }

    /// <summary>TTNB theo bản giấy bệnh viện gửi 16/11/2026 (mã QT-KNGT/BM03, lần ban hành 08), quyết định 33.</summary>
    [Fact]
    public void OutpatientInformation_FollowsThePaperForm()
    {
        var definition = Definition("TTNB-NGOAITRU");

        Assert.Equal(
            new TemplateDocumentControl(
                "QT-KNGT/BM03", "08", string.Empty, TitleInHead: true, CodeLabel: "Mã số (Code)",
                IssueNoLabel: "Lần ban hành (Issue number)", EffectiveDateLabel: "Ngày hiệu lực (Effective date)"),
            definition.DocumentControl);
        Assert.Null(definition.Subtitle);
        // 15 mục đánh số như bản giấy: thông tin hồ sơ xen với trường của phiếu; ba dòng phụ của mục 15 không đánh số.
        Assert.True(definition.NumberedPatientLines);
        Assert.Equal(
            [
                "fullName", "gender", "dateOfBirth", "field:ethnicity", "field:religion+religionOther", "field:educationLevel", "citizenId",
                "field:occupation", "field:permanentAddress", "field:currentAddress", "phoneNumber", "field:familyName",
                "field:familyRelationship", "field:familyPhone", "field:familyIsEmergencyContact", "indent:emergencyName",
                "indent:emergencyRelationship", "indent:emergencyPhone",
            ],
            definition.PatientLines!.Select(line => line.Single() switch
            {
                { Indent: true, Field: { } field } => $"indent:{field}",
                { Field: { } field, Other: { } other } => $"field:{field}+{other}",
                { Field: { } field } => $"field:{field}",
                var item => item.Patient!,
            }));
        Assert.Equal(["Kinh", "Khác, ghi rõ (Other, specify)"], definition.PatientLines![3][0].Options!);
        // Mọi trường nhập liệu đã in ở 15 mục, thân phiếu chỉ còn lời cam đoan; không còn tiêu đề phần.
        var printed = definition.PatientLines.SelectMany(l => l).SelectMany(i => new[] { i.Field, i.Other }).OfType<string>().ToHashSet();
        Assert.All(definition.InputBlocks, b => Assert.Contains(b.Key!, printed));
        Assert.All(definition.Sections, s => Assert.Null(s.Title));
        Assert.Equal("paragraph", definition.Sections.SelectMany(s => s.Blocks).Last().Type);

        // Nhân viên tiếp nhận bên trái, người khai bên phải; ghi chú như bản giấy, dòng "đã đối chiếu…" màu đỏ.
        var signatures = definition.Signatures!;
        Assert.True(signatures.HospitalFirst);
        Assert.True(signatures.PlainTitles);
        Assert.True(signatures.CenterDate);
        Assert.True(signatures.PaperHints);
        Assert.Equal("Nhân viên tiếp nhận", signatures.Hospital);
        Assert.StartsWith("!(đã đối chiếu thông tin trên giấy tờ tùy thân)", signatures.HospitalHint, StringComparison.Ordinal);
        Assert.Equal("Người khai (ký tên, ghi rõ họ tên)", signatures.Patient);
        Assert.Contains("Nếu không phải người bệnh, ghi rõ quan hệ với người bệnh", signatures.PatientHint, StringComparison.Ordinal);
    }

    /// <summary>Phiếu tư vấn theo bản giấy QĐ-VHTT-BM02, lần ban hành 01, bệnh viện gửi 18/11/2026 (quyết định 43).</summary>
    [Fact]
    public void PortalConsultation_FollowsThePaperForm()
    {
        var definition = Definition("TUVAN-CONGTT");

        Assert.Equal(
            new TemplateDocumentControl(
                "QĐ-VHTT-BM02", "01", string.Empty, TitleInHead: true, CodeLabel: "Mã số (Code)",
                IssueNoLabel: "Lần ban hành (Issue number)", EffectiveDateLabel: "Ngày hiệu lực (Effective date)"),
            definition.DocumentControl);
        Assert.Equal(4, definition.Title.Split('\n').Length);
        Assert.Null(definition.Subtitle);
        // Thông tin người bệnh như bản giấy: họ tên, ngày sinh, giới tính, địa chỉ, mỗi mục một dòng.
        Assert.Equal(["fullName", "dateOfBirth", "gender", "address"], definition.PatientLines!.Select(line => line.Single().Patient!));
        Assert.Equal(["Nam (Male)", "Nữ (Female)"], definition.PatientLines![2][0].Options!);
        // Cuối phần I là khung lưu ý 3 mục đánh số; phiếu không có trường nhập liệu (người bệnh chọn ý kiến khi ký).
        var notice = definition.Sections[0].Blocks[^1];
        Assert.True(notice.Box);
        Assert.Equal(TemplateBlock.LayoutOrdered, notice.Layout);
        Assert.Equal("Xin Quý người bệnh và thân nhân lưu ý (Notice to Patients and Relatives)", notice.Label);
        Assert.Equal(3, notice.Items!.Count);
        Assert.Empty(definition.InputBlocks);
        Assert.StartsWith(
            "Hướng dẫn thực hiện phiếu (Instructions for completing the form)\n* Người tư vấn là Nhân viên chăm sóc khách hàng",
            definition.Footnote, StringComparison.Ordinal);

        // Hai ô ký như bản giấy: người bệnh/người đại diện và người tư vấn (xác nhận cuối); không còn bước xác nhận trung gian.
        var signatures = definition.Signatures!;
        Assert.Null(signatures.Steps);
        Assert.Equal("Người tư vấn (*) (Consultant)", signatures.Hospital);
        Assert.Equal("Người bệnh/Người đại diện của người bệnh (Patient/Patient’s Representative)", signatures.Patient);
        Assert.Equal(signatures.Patient, signatures.Representative);
        Assert.True(signatures.BoldTitles);
        Assert.True(signatures.PaperHints);
        Assert.All(definition.Sections, s => Assert.Null(s.Signer));
    }

    /// <summary>
    /// BM10 theo bản giấy QT-KNGT/BM10, lần ban hành 08, bệnh viện gửi 18/11/2026 (quyết định 43): bốn phần, mỗi phần một trang
    /// và một người ký ở cuối phần.
    /// </summary>
    [Fact]
    public void Bm10_FollowsThePaperForm()
    {
        var definition = Definition("QT-KNGT-BM10");

        Assert.Equal(
            new TemplateDocumentControl(
                "QT-KNGT/BM10", "08", string.Empty, TitleInHead: true, CodeLabel: "Mã số (Code)",
                IssueNoLabel: "Lần ban hành (Issue No)", EffectiveDateLabel: "Ngày hiệu lực (Effective Date)", UnitInHead: true),
            definition.DocumentControl);
        Assert.Equal(
            ["fullName", "dateOfBirth+gender", "field:consultingRoom", "address"],
            definition.PatientLines!.Select(line => string.Join('+', line.Select(i => i.Patient ?? $"field:{i.Field}"))));
        Assert.All(definition.Sections, s => Assert.True(s.Banner));
        Assert.Equal([false, true, true, true], definition.Sections.Select(s => s.NewPage));
        Assert.Equal(["patient", "screeningStaff", "nurse", "hospital"], definition.Sections.Select(s => s.Signer));
        Assert.Equal(["screeningStaff", "nurse"], definition.Signatures!.Steps!.Select(step => step.Key));
        // Câu hỏi Có/Không của người bệnh, nhân viên hướng dẫn, PNST và nhu cầu giáo dục sức khỏe in thành bảng như bản giấy.
        Assert.Equal(
            [
                "selfFallHistory", "selfMobilityAid", "infectionSymptoms", "epidemiologicalExposure", "closeContact", "staffMobilityAid",
                "staffUnsteady", "pnstWeightLoss", "pnstPoorWeightGain", "pnstPoorIntake", "pnstNoticeableLoss", "nurseEduFall",
                "nurseEduWound", "physicianEduFall", "physicianEduWound", "physicianEduPain", "physicianEduNewPatient", "physicianEduOther",
            ],
            definition.InputBlocks.Where(b => b.Layout == TemplateBlock.LayoutRow).Select(b => b.Key!));
        Assert.True(definition.Signatures.BoldTitles);
        Assert.True(definition.Signatures.PaperHints);
        Assert.Equal("Bác sĩ thực hiện (Physician in charge)", definition.Signatures.Hospital);
    }

    [Fact]
    public void Bm02_InsuranceScheme_RequiresCardNumber_AndChecksFormat()
    {
        var definition = Definition("QT-KNGT-BM02");

        var missing = FormDataEvaluator.Evaluate(definition, new JsonObject { ["careScheme"] = "insurance" });
        var invalid = FormDataEvaluator.Evaluate(definition, new JsonObject { ["careScheme"] = "insurance", ["insuranceNumber"] = "12-34" });
        var valid = FormDataEvaluator.Evaluate(definition, new JsonObject { ["careScheme"] = "insurance", ["insuranceNumber"] = "GD479012345678901" });
        var legacy = FormDataEvaluator.Evaluate(definition, new JsonObject { ["careScheme"] = "insurance", ["insuranceNumber"] = "GD4790000000125" });
        var bhxhOnly = FormDataEvaluator.Evaluate(definition, new JsonObject { ["careScheme"] = "insurance", ["insuranceNumber"] = "7900000001" });

        Assert.Contains("insuranceNumber", missing.Errors.Keys);
        Assert.Contains("Số thẻ BHYT gồm 17 ký tự", invalid.Errors["insuranceNumber"][0], StringComparison.Ordinal);
        Assert.True(valid.IsValid);
        Assert.True(legacy.IsValid);
        Assert.Contains("insuranceNumber", bhxhOnly.Errors.Keys);
    }

    [Fact]
    public void Bm02_NonInsuranceScheme_DropsCardNumber()
    {
        var result = FormDataEvaluator.Evaluate(
            Definition("QT-KNGT-BM02"), new JsonObject { ["careScheme"] = "nonInsurance", ["insuranceNumber"] = "GD4790000000125" });

        Assert.True(result.IsValid);
        Assert.Null(result.Data["insuranceNumber"]);
    }

    [Fact]
    public void OutpatientInformation_OtherReligionAndSeparateEmergencyContact_AreRequired()
    {
        var data = OutpatientInformation();
        data["religion"] = "other";
        data["familyIsEmergencyContact"] = "no";

        var result = FormDataEvaluator.Evaluate(Definition("TTNB-NGOAITRU"), data);

        Assert.Equal(
            ["emergencyName", "emergencyPhone", "emergencyRelationship", "religionOther"],
            result.Errors.Keys.Order(StringComparer.Ordinal));
    }

    [Fact]
    public void OutpatientInformation_FamilyMemberIsEmergencyContact_IsComplete()
    {
        var data = OutpatientInformation();
        data["emergencyName"] = "bị bỏ vì đang ẩn";

        var result = FormDataEvaluator.Evaluate(Definition("TTNB-NGOAITRU"), data);

        Assert.True(result.IsValid, string.Join("; ", result.Errors.Keys));
        Assert.Null(result.Data["emergencyName"]);
    }

    [Fact]
    public void Bm10_Bmi_IsComputedFromWeightAndHeight_IgnoringTypedValue()
    {
        var data = InitialAssessment();
        data["bmi"] = "99";

        var result = FormDataEvaluator.Evaluate(Definition("QT-KNGT-BM10"), data);

        // 50 kg / (1,60 m)² = 19,53 → 19,5.
        Assert.Equal("19,5", result.Data["bmi"]!.GetValue<string>());
        Assert.DoesNotContain("bmi", result.Errors.Keys);
    }

    [Theory]
    [InlineData("64", "atLeast20")]      // 25,0
    [InlineData("51,2", "atLeast20")]    // 20,0 (đúng ngưỡng 20 thuộc mức ≥ 20)
    [InlineData("51", "from18_5to20")]   // 19,9
    [InlineData("47,4", "from18_5to20")] // 18,5
    [InlineData("47,3", "from18_5to20")] // 18,48 làm tròn thành 18,5: chọn theo BMI hiển thị trên phiếu
    [InlineData("47,2", "below18_5")]    // 18,4
    public void Bm10_AdultBmiScore_IsSelectedFromComputedBmi_IgnoringUserChoice(string weight, string expected)
    {
        var data = InitialAssessment();
        data["weight"] = weight;
        data["adultBmiScore"] = "atLeast20" == expected ? "below18_5" : "atLeast20";

        var result = FormDataEvaluator.Evaluate(Definition("QT-KNGT-BM10"), data);

        Assert.Equal(expected, result.Data["adultBmiScore"]!.GetValue<string>());
    }

    [Fact]
    public void Bm10_AdultBmiScore_IsChosenByHand_WhenBmiCannotBeComputed()
    {
        var data = InitialAssessment();
        data.Remove("weight");
        data["adultBmiScore"] = "below18_5";

        var result = FormDataEvaluator.Evaluate(Definition("QT-KNGT-BM10"), data);

        Assert.Equal("below18_5", result.Data["adultBmiScore"]!.GetValue<string>());
    }

    [Fact]
    public void Bm10_Bmi_IsEmptyUntilWeightAndHeightAreEntered()
    {
        var data = InitialAssessment();
        data.Remove("height");

        var result = FormDataEvaluator.Evaluate(Definition("QT-KNGT-BM10"), data);

        Assert.Null(result.Data["bmi"]);
        Assert.Contains("height", result.Errors.Keys);
        Assert.DoesNotContain("bmi", result.Errors.Keys);
    }

    [Fact]
    public void Bm10_CompleteAdultAssessment_IsValid_AndScoresNutritionRisk()
    {
        var result = FormDataEvaluator.Evaluate(Definition("QT-KNGT-BM10"), InitialAssessment());

        Assert.True(result.IsValid, string.Join("; ", result.Errors.Select(e => $"{e.Key}: {e.Value[0]}")));
        Assert.Equal(1, result.Scores["adultNutritionTotal"].Total);
        Assert.Equal("moderate", result.Scores["adultNutritionTotal"].LevelCode);
        Assert.Null(result.Scores["pnstTotal"].Total);
    }

    [Theory]
    [InlineData("atLeast20", "below5", "no", 0, "none")]
    [InlineData("from18_5to20", "below5", "no", 1, "moderate")]
    [InlineData("below18_5", "from5to10", "no", 3, "high")]
    [InlineData("from18_5to20", "from5to10", "yes", 4, "high")]
    [InlineData("below18_5", "above10", "no", 4, "high")]
    [InlineData("below18_5", "from5to10", "yes", 5, "veryHigh")]
    [InlineData("below18_5", "above10", "yes", 6, "veryHigh")]
    public void Bm10_AdultNutritionScore_FollowsTheFormThresholds(
        string bmi, string weightLoss, string acuteIllness, int expectedTotal, string expectedLevel)
    {
        var data = InitialAssessment();
        // Mức BMI tự chọn theo BMI tính từ cân nặng (cao 160 cm): 60 kg → 23,4; 50 kg → 19,5; 45 kg → 17,6.
        data["weight"] = bmi switch { "atLeast20" => "60", "from18_5to20" => "50", _ => "45" };
        data["adultWeightLossScore"] = weightLoss;
        data["adultAcuteIllnessScore"] = acuteIllness;

        var score = FormDataEvaluator.Evaluate(Definition("QT-KNGT-BM10"), data).Scores["adultNutritionTotal"];

        Assert.Equal(expectedTotal, score.Total);
        Assert.Equal(expectedLevel, score.LevelCode);
    }

    [Theory]
    [InlineData(1, "low")]
    [InlineData(2, "risk")]
    [InlineData(4, "risk")]
    public void Bm10_PediatricPnst_CountsRiskFactors(int riskFactors, string expectedLevel)
    {
        var data = InitialAssessment();
        data["nutritionGroup"] = "pediatric";
        data.Remove("adultNutritionRisk");
        data["pediatricNutritionRisk"] = expectedLevel;
        string[] questions = ["pnstWeightLoss", "pnstPoorWeightGain", "pnstPoorIntake", "pnstNoticeableLoss"];
        for (var i = 0; i < questions.Length; i++)
        {
            data[questions[i]] = i < riskFactors ? "yes" : "no";
        }

        var result = FormDataEvaluator.Evaluate(Definition("QT-KNGT-BM10"), data);

        Assert.True(result.IsValid, string.Join("; ", result.Errors.Keys));
        Assert.Equal(riskFactors, result.Scores["pnstTotal"].Total);
        Assert.Equal(expectedLevel, result.Scores["pnstTotal"].LevelCode);
        Assert.Null(result.Data["adultBmiScore"]);
        Assert.Null(result.Scores["adultNutritionTotal"].Total);
    }

    [Fact]
    public void Bm10_EmergencySigns_SkipTheAssessment()
    {
        var data = InitialAssessment();
        data["emergencySigns"] = "yes";
        data["emergencySignsDetail"] = "Khó thở, tím tái";

        var result = FormDataEvaluator.Evaluate(Definition("QT-KNGT-BM10"), data);

        Assert.True(result.IsValid, string.Join("; ", result.Errors.Keys));
        Assert.Null(result.Data["visitReason"]);
        Assert.Null(result.Data["currentPain"]);
        Assert.Null(result.Data["adultBmiScore"]);
        Assert.Null(result.Data["adultNutritionRisk"]);
        Assert.Null(result.Scores["adultNutritionTotal"].Total);
    }

    [Fact]
    public void Bm10_InfectionSymptoms_RequireEpidemiologyAndStaffAction()
    {
        var data = InitialAssessment();
        data["infectionSymptoms"] = "yes";

        var result = FormDataEvaluator.Evaluate(Definition("QT-KNGT-BM10"), data);

        Assert.Equal(["closeContact", "epidemiologicalExposure", "infectionAction"], result.Errors.Keys.Order(StringComparer.Ordinal));
    }

    [Theory]
    [InlineData("bloodPressure", "120-80")]
    [InlineData("painScore", "11")]
    [InlineData("pulse", "tám mươi")]
    public void Bm10_Measurements_AreChecked(string key, string value)
    {
        var data = InitialAssessment();
        data["currentPain"] = "yes";
        data["painOnset"] = "Hai ngày trước";
        data["painLocation"] = "Lưng";
        data["painScore"] = "3";
        data["painScale"] = "nrs";
        data[key] = value;

        var result = FormDataEvaluator.Evaluate(Definition("QT-KNGT-BM10"), data);

        Assert.Equal([key], result.Errors.Keys);
    }

    [Fact]
    public void Bm10_DietCounselingOther_RequiresDescription()
    {
        var data = InitialAssessment();
        data["dietCounseling"] = "required";
        data["dietRegimens"] = new JsonArray("ironDeficiency", "other");

        var result = FormDataEvaluator.Evaluate(Definition("QT-KNGT-BM10"), data);

        Assert.Equal(["dietRegimenOther"], result.Errors.Keys);
    }

    private static JsonObject OutpatientInformation() => new()
    {
        ["ethnicity"] = "Kinh",
        ["religion"] = "buddhism",
        ["educationLevel"] = "12/12",
        ["occupation"] = "Nhân viên văn phòng",
        ["permanentAddress"] = "1 Đường Thử Nghiệm, Phường Mẫu, TP. Hồ Chí Minh",
        ["currentAddress"] = "1 Đường Thử Nghiệm, Phường Mẫu, TP. Hồ Chí Minh",
        ["familyName"] = "Người Nhà Thử Nghiệm",
        ["familyRelationship"] = "Con",
        ["familyPhone"] = "0900000001",
        ["familyIsEmergencyContact"] = "yes",
    };

    /// <summary>Phiếu nhận định người lớn đầy đủ, không có dấu hiệu cấp cứu (dữ liệu giả lập).</summary>
    private static JsonObject InitialAssessment() => new()
    {
        ["consultingRoom"] = "Phòng 05",
        ["selfFallHistory"] = "no",
        ["selfMobilityAid"] = "no",
        ["infectionSymptoms"] = "no",
        ["staffMobilityAid"] = "no",
        ["staffUnsteady"] = "no",
        ["pulse"] = "80",
        ["temperature"] = "37,2",
        ["bloodPressure"] = "120/80",
        ["respiratoryRate"] = "18",
        ["height"] = "160",
        ["weight"] = "50",
        ["bmi"] = "19,5",
        ["emergencySigns"] = "no",
        ["visitReason"] = "followUp",
        ["allergies"] = "none",
        ["mentalStatusAppropriate"] = "no",
        ["barrierLanguage"] = "no",
        ["barrierCognitive"] = "no",
        ["barrierSensory"] = "no",
        ["barrierReligious"] = "no",
        ["barrierCultural"] = "no",
        ["barrierMobility"] = "no",
        ["livingStatus"] = "withFamily",
        ["currentPain"] = "no",
        ["nutritionGroup"] = "adult",
        ["adultBmiScore"] = "from18_5to20",
        ["adultWeightLossScore"] = "below5",
        ["adultAcuteIllnessScore"] = "no",
        ["highFallRisk"] = "no",
        ["nurseEduFall"] = "notNeeded",
        ["nurseEduWound"] = "notNeeded",
        ["adultNutritionRisk"] = "moderate",
        ["dietCounseling"] = "notRequired",
        ["physicianEduFall"] = "notRequired",
        ["physicianEduWound"] = "notRequired",
        ["physicianEduPain"] = "notRequired",
        ["physicianEduNewPatient"] = "notRequired",
        ["physicianEduOther"] = "notRequired",
    };

    /// <summary>
    /// Quyết định 104: các trường có dấu (*) của bản giấy QT-KNGT/BM03 lần 08 là bắt buộc (họ tên, giới tính, ngày sinh lấy từ
    /// hồ sơ; dân tộc, quốc tịch, tôn giáo, trình độ văn hóa, nghề nghiệp (quyết định 170), địa chỉ
    /// thường trú, số điện thoại liên lạc là trường của phiếu); cùng chế độ khám người khai chọn ở phần II.
    /// </summary>
    [Fact]
    public void OutpatientRegistration_StarredFields_AreRequired_OthersAreOptional()
    {
        var result = FormDataEvaluator.Evaluate(Definition("QT-KNGT-BM03"), new JsonObject());

        Assert.Equal(
            ["contactPhone", "educationLevel", "ethnicity", "examType", "nationality", "occupation", "permanentAddress", "religion"],
            result.Errors.Keys.Order(StringComparer.Ordinal));
    }

    [Fact]
    public void OutpatientRegistration_OtherNationalityAndReligion_RequireDescription()
    {
        var data = OutpatientRegistration();
        data["nationality"] = "other";
        data["religion"] = "other";

        var result = FormDataEvaluator.Evaluate(Definition("QT-KNGT-BM03"), data);

        Assert.Equal(["nationalityOther", "religionOther"], result.Errors.Keys.Order(StringComparer.Ordinal));
    }

    [Fact]
    public void OutpatientRegistration_MinimalStarredAnswers_AreValid()
    {
        var result = FormDataEvaluator.Evaluate(Definition("QT-KNGT-BM03"), OutpatientRegistration());

        Assert.True(result.IsValid, string.Join("; ", result.Errors.Keys));
    }

    /// <summary>
    /// Thông tin hành chính lấy từ hồ sơ người bệnh (quét QR căn cước điền họ tên, ngày sinh, giới tính, số căn cước, địa chỉ
    /// thường trú): dòng thông tin in từ hồ sơ, các trường còn lại tự điền khi lập phiếu.
    /// </summary>
    [Fact]
    public void OutpatientRegistration_AdministrativeInformation_ComesFromThePatientRecord()
    {
        var definition = Definition("QT-KNGT-BM03");
        var sources = definition.PatientLines!.SelectMany(line => line).Select(item => item.Patient).OfType<string>().ToList();
        var prefills = definition.InputBlocks.Where(b => b.Prefill is not null).ToDictionary(b => b.Key!, b => b.Prefill);

        Assert.Equal(
            [PatientLineSources.FullName, PatientLineSources.Gender, PatientLineSources.DateOfBirth, PatientLineSources.CitizenId],
            sources);
        Assert.Equal(PrefillSources.PermanentAddress, prefills["permanentAddress"]);
        Assert.Equal(PrefillSources.PhoneNumber, prefills["contactPhone"]);
        Assert.Equal(PrefillSources.HealthInsuranceOrCitizenId, prefills["healthInsuranceNumber"]);
        Assert.Equal(PrefillSources.DeclaredCurrentAddress, prefills["currentAddress"]);
    }

    [Fact]
    public void OutpatientRegistration_HasAnEnglishVersion_WithTheSameStructure()
    {
        var definition = Definition("QT-KNGT-BM03");
        var english = definition.English!;

        Assert.Null(definition.Language);
        Assert.True(english.IsEnglish);
        Assert.Equal("Outpatient Medical Examination Registration Form", english.Title);
        Assert.Equal(definition.InputBlocks.Select(b => b.Key), english.InputBlocks.Select(b => b.Key));
        Assert.Equal("Ho Chi Minh City", english.Signatures!.Place);
        Assert.Equal("QT-KNGT/BM03", english.DocumentControl!.Code);
        Assert.Equal("08", english.DocumentControl.IssueNo);
    }

    /// <summary>Quyết định 170: bản giấy mới có ba chế độ khám.</summary>
    [Fact]
    public void OutpatientRegistration_HasThreeSchemes()
    {
        var definition = Definition("QT-KNGT-BM03");

        Assert.Equal(
            ["Khám Bảo hiểm y tế", "Khám theo yêu cầu (có sử dụng thẻ BHYT)", "Khám theo yêu cầu (không có thẻ BHYT)"],
            definition.InputBlocks.Single(b => b.Key == "examType").Options!.Select(o => o.Label));
    }

    /// <summary>
    /// Quyết định 203: bản giấy trình duyệt cho người bệnh biết phần tự trả ở hai chế độ dùng thẻ BHYT, phần cổng thông tin sang trang hai.
    /// Hai bản cùng dấu ghi chú; tên lựa chọn không kèm dấu.
    /// </summary>
    [Fact]
    public void OutpatientRegistration_FollowsThePaperForm_WithCostNotes()
    {
        var definition = Definition("QT-KNGT-BM03");

        foreach (var version in new[] { definition, definition.English! })
        {
            Assert.True(version.PaperFormStyle);
            Assert.False(version.DocumentControl!.TitleInHead);
            Assert.Equal([false, false, true], version.Sections.Select(s => s.NewPage));
            Assert.Null(version.Sections[2].Title);
            Assert.All(version.Sections[2].Blocks, b => Assert.Null(b.Key));

            // Ghi chú "(*)" đứng ngay dưới câu chọn chế độ khám nên in cùng chỗ với hai ghi chú chi phí.
            var blocks = version.Sections[1].Blocks;
            Assert.Equal(["(**)", "(***)", null], blocks[1].Options!.Select(o => o.Mark));
            Assert.DoesNotContain(blocks[1].Options!, o => o.Label.Contains('*', StringComparison.Ordinal));
            Assert.Equal(TemplateBlock.LayoutNote, blocks[2].Layout);
            Assert.StartsWith("(*): ", blocks[2].Text, StringComparison.Ordinal);
        }

        Assert.Equal(
            [
                "Người bệnh được thanh toán chi phí BHYT theo mức hưởng trên thẻ BHYT và mức chi trả của BHYT về thuốc, vật tư y tế, dịch vụ "
                + "kỹ thuật… Người bệnh cần thanh toán phần cùng chi trả BHYT và các khoản chi phí ngoài phạm vi thanh toán của Quỹ BHYT.",
                "Người bệnh vẫn được hưởng chế độ BHYT đầy đủ theo mức hưởng trên thẻ BHYT. Bên cạnh đó, người bệnh cần thanh toán phần cùng "
                + "chi trả BHYT, các khoản chi phí ngoài phạm vi thanh toán của Quỹ BHYT và phần chênh lệch giữa giá dịch vụ theo yêu cầu và "
                + "mức thanh toán của Quỹ BHYT.",
                null,
            ],
            definition.InputBlocks.Single(b => b.Key == "examType").Options!.Select(o => o.Note));
        Assert.Equal(
            [
                "The Health Insurance Fund pays the patient's costs according to the benefit level on the Health Insurance card and its payment "
                + "rates for medicines, medical supplies, technical services… The patient pays the Health Insurance co-payment and the costs "
                + "outside the payment scope of the Health Insurance Fund.",
                "The patient still receives full Health Insurance benefits according to the benefit level on the Health Insurance card. In "
                + "addition, the patient pays the Health Insurance co-payment, the costs outside the payment scope of the Health Insurance "
                + "Fund, and the difference between the on-demand service price and the amount paid by the Health Insurance Fund.",
                null,
            ],
            definition.English!.InputBlocks.Single(b => b.Key == "examType").Options!.Select(o => o.Note));
    }

    /// <summary>Quyết định 171, 177: số không phải 12 (CCCD), 15 (thẻ cũ), 17 ký tự (thẻ mới) chỉ bị cảnh báo trên màn hình, máy chủ vẫn nhận.</summary>
    [Theory]
    [InlineData("001085000001", true)]
    [InlineData("GD4790000000125", true)]
    [InlineData("GD479001085000001", true)]
    [InlineData("GD47900000001256", false)]
    [InlineData("123", false)]
    public void OutpatientRegistration_HealthInsuranceNumber_IsNeverBlocked(string number, bool usualLength)
    {
        var definition = Definition("QT-KNGT-BM03");
        var data = OutpatientRegistration();
        data["healthInsuranceNumber"] = number;

        var block = definition.InputBlocks.Single(b => b.Key == "healthInsuranceNumber");
        Assert.True(FormDataEvaluator.Evaluate(definition, data).IsValid);
        Assert.Null(block.Pattern);
        Assert.Equal(usualLength, System.Text.RegularExpressions.Regex.IsMatch(number, block.WarnPattern!));
        Assert.StartsWith("Mã thẻ BHYT có đủ 17 ký tự.", block.WarnMessage, StringComparison.Ordinal);
    }

    /// <summary>
    /// Giấy cam kết nhập viện nội trú theo bản giấy mã số 40/BV2 (quyết định 202, bản cập nhật 31/12/2026 ở quyết định 204): 17 mục hành
    /// chính, bốn phần, hai chỗ ký; người bệnh chỉ ký, không chọn hình thức khám.
    /// </summary>
    [Fact]
    public void InpatientAdmission_FollowsThePaperForm()
    {
        var definition = Definition("40-BV2");

        Assert.True(definition.MedicalRecordStyle);
        Assert.True(definition.Bilingual);
        Assert.False(definition.HideDepartment);
        Assert.Null(definition.English);
        Assert.Equal(new TemplateDocumentControl("40/BV2", CodeLabel: "MS"), definition.DocumentControl);
        Assert.Equal(
            [
                "Giấy cung cấp thông tin và cam kết chung", "về nhập viện nội trú", "Information and general consent form",
                "for inpatient admission",
            ],
            definition.Title.Split('\n'));

        // 17 mục đánh số; ba thông tin về người liên hệ khẩn cấp và bốn giấy tờ nộp là dòng phụ.
        Assert.True(definition.NumberedPatientLines);
        Assert.Equal(17, definition.PatientLines!.Count(line => !line[0].Indent));
        Assert.Equal(
            [
                "fullName", "gender", "dateOfBirth", "ethnicity", "nationality", "religion", "educationLevel", "citizenId",
                "healthInsuranceNumber", "occupation", "permanentAddress", "currentAddress", "contactPhone", "familyName",
                "familyRelationship+familyPhone", "familyIsEmergencyContact", "- emergencyName", "- emergencyRelationship+emergencyPhone",
                "Các giấy tờ người bệnh/thân nhân nộp khi nhập viện (Documents submitted upon admission)",
                "- submittedId", "- submittedInsuranceCard", "- submittedReferral", "- submittedOther",
            ],
            definition.PatientLines!.Select(line =>
                (line[0].Indent ? "- " : string.Empty) + string.Join('+', line.Select(item => item.Patient ?? item.Field ?? item.Label))));
        // Mọi trường nhập liệu in ở phần I; bản cập nhật không còn hỏi hình thức khám bệnh khi ký.
        var printed = definition.PatientLines!.SelectMany(l => l).SelectMany(i => new[] { i.Field, i.Other }).OfType<string>().ToHashSet();
        Assert.DoesNotContain(definition.InputBlocks, b => !printed.Contains(b.Key!));
        Assert.DoesNotContain(definition.InputBlocks, b => b.SignerChoice);

        // Người cung cấp thông tin ký cuối phần II, người bệnh/thân nhân ký cuối phần IV; không hỏi đồng ý hay không đồng ý.
        Assert.Equal(
            [
                null, "II. Cam kết của cơ sở khám bệnh, chữa bệnh (Hospital's Commitments)",
                "III. Giới thiệu cổng thông tin chính thức của bệnh viện (Counseling)", "IV. Cam kết của người bệnh (Patient's Commitment)",
            ],
            definition.Sections.Select(s => s.Title));
        Assert.Equal([null, "hospital", null, "patient"], definition.Sections.Select(s => s.Signer));
        Assert.Equal([8, 3], definition.Sections[1].Blocks.Where(b => b.Type == BlockTypes.List).Select(b => b.Items!.Count));
        Assert.Equal(
            [BlockTypes.Paragraph, BlockTypes.List, BlockTypes.Paragraph, BlockTypes.Paragraph], definition.Sections[2].Blocks.Select(b => b.Type));
        Assert.Equal(5, definition.Sections[3].Blocks.Single(b => b.Type == BlockTypes.List).Items!.Count);
        var signatures = definition.Signatures!;
        Assert.Null(signatures.Steps);
        Assert.Equal("Người bệnh/thân nhân (Patient/Representative)", signatures.Patient);
        Assert.Equal(signatures.Patient, signatures.Representative);
        Assert.Equal("Người cung cấp thông tin (Information provider)", signatures.Hospital);
    }

    /// <summary>
    /// Trường trùng với phiếu đăng ký khám bệnh ngoại trú có cùng mã, cùng danh mục, cùng cách tự điền và cùng yêu cầu bắt buộc, nên
    /// thông tin người bệnh, "Chép thông tin" và kiosk dùng được như nhau. Bốn trường giấy tờ nộp là của riêng mẫu này, không bắt buộc;
    /// hình thức khám bệnh chỉ có ở phiếu đăng ký khám.
    /// </summary>
    [Fact]
    public void InpatientAdmission_SharesItsFieldsWithTheOutpatientRegistration()
    {
        var outpatient = Definition("QT-KNGT-BM03").InputBlocks.ToDictionary(b => b.Key!);
        var inpatient = Definition("40-BV2").InputBlocks.ToDictionary(b => b.Key!);

        Assert.Equal(
            ["submittedId", "submittedInsuranceCard", "submittedOther", "submittedReferral"],
            inpatient.Keys.Except(outpatient.Keys).Order(StringComparer.Ordinal));
        Assert.Equal(["examType"], outpatient.Keys.Except(inpatient.Keys));
        Assert.All(outpatient.Values.Where(source => source.Key != "examType"), source =>
        {
            var copy = inpatient[source.Key!];
            Assert.Equal(
                (source.Type, source.Required, source.Prefill, source.DefaultValue, source.Pattern, source.WarnPattern, source.PrintWhenEmpty),
                (copy.Type, copy.Required, copy.Prefill, copy.DefaultValue, copy.Pattern, copy.WarnPattern, copy.PrintWhenEmpty));
            Assert.Equal(source.Choices, copy.Choices);
            // Bản giấy nhập viện không có ô "Không" ở mục Tôn giáo; mẫu thêm ô này sau "Thiên chúa giáo": thứ tự ô khác, giá trị lưu như nhau.
            Assert.Equal((source.Options ?? []).Select(o => o.Value).Order(), (copy.Options ?? []).Select(o => o.Value).Order());
            Assert.Equal(source.VisibleWhen?.Field, copy.VisibleWhen?.Field);
        });

        var result = FormDataEvaluator.Evaluate(Definition("40-BV2"), OutpatientRegistration());
        Assert.True(result.IsValid, string.Join("; ", result.Errors.Keys));
        Assert.Null(result.Data["examType"]);
        Assert.Equal(
            ["contactPhone", "educationLevel", "ethnicity", "nationality", "occupation", "permanentAddress", "religion"],
            FormDataEvaluator.Evaluate(Definition("40-BV2"), new JsonObject()).Errors.Keys.Order(StringComparer.Ordinal));
    }

    [Fact]
    public void WarningAndPrintWhenEmpty_AreValidated()
    {
        TemplateDefinition With(string key, Func<TemplateBlock, TemplateBlock> change)
        {
            var definition = Definition("QT-KNGT-BM03") with { English = null };
            return definition with
            {
                Sections = [.. definition.Sections.Select(s => s with { Blocks = [.. s.Blocks.Select(b => b.Key == key ? change(b) : b)] })],
            };
        }

        Assert.Empty(TemplateDefinitionValidator.Validate(With("currentAddress", b => b)));
        Assert.Contains(
            TemplateDefinitionValidator.Validate(With("healthInsuranceNumber", b => b with { WarnMessage = null })),
            e => e.Contains("warnPattern", StringComparison.Ordinal));
        Assert.Contains(
            TemplateDefinitionValidator.Validate(With("currentAddress", b => b with { PrintWhenEmpty = "contactPhone" })),
            e => e.Contains("printWhenEmpty", StringComparison.Ordinal));
        Assert.Contains(
            TemplateDefinitionValidator.Validate(With("currentAddress", b => b with { PrintWhenEmpty = "nationality" })),
            e => e.Contains("printWhenEmpty", StringComparison.Ordinal));
    }

    /// <summary>Quyết định 172: dân tộc chọn trong danh sách 54 dân tộc, mặc định Kinh, giống nhau ở hai bản.</summary>
    [Fact]
    public void OutpatientRegistration_Ethnicity_IsChosenFromAList()
    {
        var definition = Definition("QT-KNGT-BM03");
        var block = definition.InputBlocks.Single(b => b.Key == "ethnicity");

        Assert.Equal("Kinh", block.Choices![0]);
        Assert.Equal(55, block.Choices.Count);
        Assert.Equal(block.Choices, definition.English!.InputBlocks.Single(b => b.Key == "ethnicity").Choices);
    }

    /// <summary>Quyết định 190: nghề nghiệp chọn trong danh mục của bệnh viện, không chọn sẵn, giống nhau ở hai bản.</summary>
    [Fact]
    public void OutpatientRegistration_Occupation_IsChosenFromAList_WithoutADefault()
    {
        var definition = Definition("QT-KNGT-BM03");
        var block = definition.InputBlocks.Single(b => b.Key == "occupation");

        Assert.True(block.SearchList);
        Assert.Null(block.InitialValue);
        Assert.Equal(101, block.Choices!.Count);
        Assert.Contains("Khác", block.Choices);
        Assert.Equal("Kỹ Sư", block.MatchChoice("kỹ sư"));
        Assert.Equal("Nghề ngoài danh mục (giả lập)", block.MatchChoice("Nghề ngoài danh mục (giả lập)"));
        var english = definition.English!.InputBlocks.Single(b => b.Key == "occupation");
        Assert.True(english.SearchList);
        Assert.Equal(block.Choices, english.Choices);
    }

    [Fact]
    public void SearchList_NeedsChoices()
    {
        var definition = Definition("QT-KNGT-BM03") with { English = null };
        var errors = TemplateDefinitionValidator.Validate(definition with
        {
            Sections = [.. definition.Sections.Select(s => s with { Blocks = [.. s.Blocks.Select(b => b.Key == "educationLevel" ? b with { SearchList = true } : b)] })],
        });

        Assert.Contains(errors, e => e.Contains("searchList", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData("educationLevel", "12/12", true)]
    [InlineData("educationLevel", " ", false)]
    [InlineData("ethnicity", "Kinh", false)]
    [InlineData("nationality", "vietnam", false)]
    public void DefaultValue_IsOnlyForFreeText(string key, string value, bool valid)
    {
        var definition = Definition("QT-KNGT-BM03") with { English = null };
        var errors = TemplateDefinitionValidator.Validate(definition with
        {
            Sections = [.. definition.Sections.Select(s => s with { Blocks = [.. s.Blocks.Select(b => b.Key == key ? b with { DefaultValue = value } : b)] })],
        });

        Assert.Equal(valid, !errors.Any(e => e.Contains("defaultValue", StringComparison.Ordinal)));
    }

    [Fact]
    public void Choices_AreValidated()
    {
        List<string> Errors(string key, params string[] choices)
        {
            var definition = Definition("QT-KNGT-BM03") with { English = null };
            return [.. TemplateDefinitionValidator.Validate(definition with
            {
                Sections = [.. definition.Sections.Select(s => s with { Blocks = [.. s.Blocks.Select(b => b.Key == key ? b with { Choices = choices } : b)] })],
            })];
        }

        Assert.Empty(Errors("ethnicity", "Kinh", "Tày"));
        Assert.Contains(Errors("ethnicity", "Kinh"), e => e.Contains("choices", StringComparison.Ordinal));
        Assert.Contains(Errors("ethnicity", "Kinh", "kinh"), e => e.Contains("choices", StringComparison.Ordinal));
        Assert.Contains(Errors("ethnicity", "Kinh", " "), e => e.Contains("choices", StringComparison.Ordinal));
        Assert.Contains(Errors("nationality", "A", "B"), e => e.Contains("choices", StringComparison.Ordinal));
    }

    private static JsonObject OutpatientRegistration() => new()
    {
        ["ethnicity"] = "Kinh",
        ["educationLevel"] = "12/12",
        ["occupation"] = "Nhân viên văn phòng",
        ["nationality"] = "vietnam",
        ["religion"] = "none",
        ["permanentAddress"] = "Số 9 Đường Thử Nghiệm, Phường Mẫu",
        ["contactPhone"] = "0900000125",
        ["examType"] = "onDemandInsurance",
    };
}
