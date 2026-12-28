using System.Text.Json.Nodes;
using Consent.Application.ConsentTemplates;
using Consent.Application.Exports;
using Consent.Application.OutpatientAssessments;
using Consent.Application.Tests.Fakes;
using Consent.Domain.Authorization;
using Consent.Domain.Departments;
using Consent.Domain.Identity;
using Consent.Domain.OutpatientAssessments;
using Consent.Domain.Patients;
using Consent.Shared;

namespace Consent.Application.Tests;

/// <summary>Phiếu sàng lọc và nhận định ban đầu ngoại trú dành cho bác sĩ (quyết định 165). Dữ liệu giả lập.</summary>
public sealed class DoctorAssessmentServiceTests
{
    private static readonly CancellationToken Ct = CancellationToken.None;
    private static readonly DateOnly Today = new(2026, 11, 11);
    private static readonly string DrawnSignature = Convert.ToBase64String(TestPng.Signature());

    private readonly ConsentScenario _s = ConsentScenario.Create();

    private AppTestContext Ctx => _s.Ctx;

    private OutpatientAssessmentService Service => Ctx.CreateOutpatientAssessmentService();

    private void LogIn(string roleCode, Department? department = null, params string[] extraPermissions)
    {
        _s.LogInAs(department ?? _s.Kkb, roleCode);
        Ctx.CurrentUser.Permissions.Clear();
        Ctx.CurrentUser.Permissions.UnionWith(SystemRoles.Defaults.Single(r => r.Code == roleCode).Permissions);
        Ctx.CurrentUser.Permissions.UnionWith(extraPermissions);
    }

    private void TurnOnEncounters()
    {
        Ctx.TurnOnEncounters();
        Ctx.EncounterSource.Add("BN000125", "TN-0001", Today.ToDateTime(new TimeOnly(7, 30)), "Phòng khám 1", null);
        Ctx.EncounterSource.Add("BN000125", "TN-0002", Today.ToDateTime(new TimeOnly(10, 45)), "Phòng khám 3", null);
    }

    private static JsonObject NurseData(string weight = "55", string acute = "no", bool pediatric = false, int pnst = 0)
    {
        var data = new JsonObject
        {
            ["visitReason"] = "followUp",
            ["mentalStatusAppropriate"] = "no",
            ["livingStatus"] = "withFamily",
            ["height"] = "160",
            ["weight"] = weight,
            ["adultWeightLossScore"] = "below5",
            ["adultAcuteIllnessScore"] = acute,
            ["nurseEduFall"] = "notNeeded",
            ["nurseEduWound"] = "notNeeded",
        };
        OutpatientAssessmentDefinitions.ApplyNoDefaults(OutpatientAssessmentDefinitions.Current, data);
        data["adultAcuteIllnessScore"] = acute;
        if (pediatric)
        {
            string[] keys = ["pnstWeightLoss", "pnstPoorWeightGain", "pnstPoorIntake", "pnstNoticeableLoss"];
            for (var i = 0; i < keys.Length; i++)
            {
                data[keys[i]] = i < pnst ? "yes" : "no";
            }
        }

        return data;
    }

    private async Task<OutpatientAssessmentDetailDto> CreateAsync(OutpatientAssessmentKind kind, string? encounterNo = "TN-0001", Patient? patient = null)
    {
        var created = await Service.CreateAsync(new((patient ?? _s.Patient).Id, null, encounterNo, null, null, kind), Ct);
        Assert.True(created.IsSuccess, created.Error?.Message);
        return created.Value;
    }

    private async Task<OutpatientAssessmentDetailDto> NurseSignsAsync(JsonObject data, string? encounterNo = "TN-0001", Patient? patient = null)
    {
        LogIn(SystemRoles.Nurse);
        var form = await CreateAsync(OutpatientAssessmentKind.Nurse, encounterNo, patient);
        return await SignAsync(form.Id, data);
    }

    private async Task<OutpatientAssessmentDetailDto> SignAsync(Guid id, JsonObject? data)
    {
        var done = await Service.CompleteAsync(id, new(data, DrawnSignature, false), Ct);
        Assert.True(done.IsSuccess, done.Error?.Message + string.Join("; ", done.Error?.FieldErrors?.Keys ?? []));
        return done.Value;
    }

    // ----- Mức nguy cơ suy ra từ phiếu điều dưỡng -----

    [Theory]
    [InlineData(0, "21,5", "none")]
    [InlineData(1, "19,0", "moderate")]
    [InlineData(2, "18,0", "high")]
    [InlineData(4, "18,0", "high")]
    [InlineData(5, "18,0", "veryHigh")]
    [InlineData(2, "15,9", "veryHigh")]
    [InlineData(2, "16,0", "high")]
    [InlineData(0, "30,0", "none")]
    [InlineData(0, "30,1", "veryHigh")]
    public void Muc_nguy_co_nguoi_lon_theo_bang_cua_phieu(int score, string bmi, string expected) =>
        Assert.Equal(
            expected,
            DoctorAssessmentDefinition.SuggestLevel(
                new JsonObject { ["bmi"] = bmi }, Scores(DoctorAssessmentDefinition.NurseAdultScoreKey, score), pediatric: false));

    [Theory]
    [InlineData(0, "low")]
    [InlineData(1, "low")]
    [InlineData(2, "risk")]
    [InlineData(4, "risk")]
    public void Muc_nguy_co_benh_nhi_theo_PNST(int score, string expected) =>
        Assert.Equal(
            expected,
            DoctorAssessmentDefinition.SuggestLevel([], Scores(DoctorAssessmentDefinition.NursePnstScoreKey, score), pediatric: true));

    [Fact]
    public void Phieu_dieu_duong_xep_nhom_tuoi_khac_thi_khong_suy_ra_muc() =>
        Assert.Null(DoctorAssessmentDefinition.SuggestLevel([], Scores(DoctorAssessmentDefinition.NursePnstScoreKey, 3), pediatric: false));

    private static Dictionary<string, ScoreResult> Scores(string key, int total) => new() { [key] = new ScoreResult(total, null, null) };

    // ----- Lập, điền sẵn -----

    [Fact]
    public async Task Bac_si_lap_phieu_cung_luot_voi_phieu_dieu_duong_va_duoc_dien_san_muc_nguy_co()
    {
        TurnOnEncounters();
        // BMI 15,6 (cân nặng 40, cao 160): dưới 16 nên rất cao dù chỉ 2 điểm.
        var nurse = await NurseSignsAsync(NurseData(weight: "40"));

        LogIn(SystemRoles.Doctor);
        var doctor = await CreateAsync(OutpatientAssessmentKind.Doctor);

        Assert.Equal(OutpatientAssessmentKind.Doctor, doctor.Kind);
        Assert.StartsWith("NDBS-2026-", doctor.Number, StringComparison.Ordinal);
        Assert.Equal("TN-0001", doctor.EncounterNo);
        Assert.Equal("veryHigh", doctor.Data["adultNutritionLevel"]!.GetValue<string>());
        Assert.Equal("notNeeded", doctor.Data["dietCounseling"]!.GetValue<string>());
        Assert.All(DoctorAssessmentDefinition.EducationKeys, key => Assert.Equal("notNeeded", doctor.Data[key]!.GetValue<string>()));
        Assert.Null(doctor.Inherited);
        Assert.Equal(new AssessmentNurseFormDto(
            nurse.Id, nurse.Number, OutpatientAssessmentStatus.Completed, nurse.CompletedByName, nurse.CompletedAtUtc, 2, "15,6", "veryHigh"), doctor.NurseForm);

        // Bác sĩ chọn mức khác được; ký xong khóa, không còn phần đối chiếu.
        var done = await SignAsync(doctor.Id, new JsonObject(doctor.Data.DeepClone().AsObject().Select(p => KeyValuePair.Create(p.Key, p.Value?.DeepClone())))
        {
            ["adultNutritionLevel"] = "high",
        });
        Assert.Equal(OutpatientAssessmentStatus.Completed, done.Status);
        Assert.Equal("high", done.Data["adultNutritionLevel"]!.GetValue<string>());
        Assert.Null(done.NurseForm);
    }

    [Fact]
    public async Task Dieu_duong_chua_ky_thi_bac_si_van_lap_va_phai_tu_chon_muc()
    {
        TurnOnEncounters();
        LogIn(SystemRoles.Nurse);
        var nurse = await CreateAsync(OutpatientAssessmentKind.Nurse);

        LogIn(SystemRoles.Doctor);
        var doctor = await CreateAsync(OutpatientAssessmentKind.Doctor);
        Assert.False(doctor.Data.ContainsKey("adultNutritionLevel"));
        Assert.Equal(OutpatientAssessmentStatus.Draft, doctor.NurseForm!.Status);
        Assert.Null(doctor.NurseForm.SuggestedLevel);

        var refused = await Service.CompleteAsync(doctor.Id, new(null, DrawnSignature, false), Ct);
        Assert.Equal(["adultNutritionLevel"], refused.Error!.FieldErrors!.Keys);

        // Điều dưỡng ký sau: phiếu nháp của bác sĩ thấy mức gợi ý, không tự đổi câu trả lời.
        LogIn(SystemRoles.Nurse);
        await SignAsync(nurse.Id, NurseData(acute: "yes"));
        LogIn(SystemRoles.Doctor);
        var later = (await Service.GetAsync(doctor.Id, Ct)).Value;
        Assert.Equal("high", later.NurseForm!.SuggestedLevel);
        Assert.False(later.Data.ContainsKey("adultNutritionLevel"));
    }

    [Fact]
    public async Task Khong_co_phieu_dieu_duong_cung_luot_thi_khong_lay_phieu_cua_luot_khac()
    {
        TurnOnEncounters();
        await NurseSignsAsync(NurseData(acute: "yes"), "TN-0002");

        LogIn(SystemRoles.Doctor);
        var doctor = await CreateAsync(OutpatientAssessmentKind.Doctor, "TN-0001");

        Assert.Null(doctor.NurseForm);
        Assert.False(doctor.Data.ContainsKey("adultNutritionLevel"));
    }

    [Fact]
    public async Task Khong_gan_luot_thi_lay_phieu_dieu_duong_ky_trong_ngay_hom_sau_thi_khong()
    {
        var nurse = await NurseSignsAsync(NurseData(acute: "yes"), null);
        LogIn(SystemRoles.Doctor);
        Assert.Equal(nurse.Number, (await CreateAsync(OutpatientAssessmentKind.Doctor, null)).NurseForm!.Number);

        Ctx.Clock.UtcNow = Ctx.Clock.UtcNow.AddDays(1);
        Assert.Null((await CreateAsync(OutpatientAssessmentKind.Doctor, null)).NurseForm);
    }

    [Fact]
    public async Task Benh_nhi_dung_bang_PNST_va_khong_hoi_muc_nguoi_lon()
    {
        var child = Patient.Create(
            new PatientDetails(
                "Lê Bé Na (giả lập)", new DateOnly(2019, 3, 2), Gender.Female, null, null, null, "Số 3 Đường Thử Nghiệm", null, null, "Kinh",
                null, "Việt Nam", null, "BN000777"),
            Ctx.Clock.UtcNow);
        Ctx.Store.Patients.Add(child);
        await NurseSignsAsync(NurseData(pediatric: true, pnst: 2), null, child);

        LogIn(SystemRoles.Doctor);
        var doctor = await CreateAsync(OutpatientAssessmentKind.Doctor, null, child);
        Assert.Equal("risk", doctor.Data["pediatricNutritionLevel"]!.GetValue<string>());
        Assert.Equal(2, doctor.NurseForm!.Score);
        Assert.Null(doctor.NurseForm.Bmi);

        var done = await SignAsync(doctor.Id, null);
        Assert.False(done.Data.ContainsKey("adultNutritionLevel"));
    }

    [Fact]
    public async Task Can_tu_van_che_do_an_thi_phai_chon_che_do_va_ghi_ro_muc_khac()
    {
        LogIn(SystemRoles.Doctor);
        var doctor = await CreateAsync(OutpatientAssessmentKind.Doctor, null);
        var data = new JsonObject
        {
            ["adultNutritionLevel"] = "none",
            ["dietCounseling"] = "needed",
            ["eduFall"] = "provided",
            ["eduWound"] = "notNeeded",
            ["eduPain"] = "notNeeded",
            ["eduNewPatient"] = "notNeeded",
            ["eduOther"] = "provided",
        };

        var missing = await Service.CompleteAsync(doctor.Id, new(data.DeepClone().AsObject(), DrawnSignature, false), Ct);
        Assert.Equal(["dietRegimens", "eduOtherDetail"], missing.Error!.FieldErrors!.Keys.Order());

        data["dietRegimens"] = new JsonArray("ironDeficiency", "other");
        data["eduOtherDetail"] = "Hướng dẫn uống thuốc đúng giờ (giả lập)";
        var other = await Service.CompleteAsync(doctor.Id, new(data.DeepClone().AsObject(), DrawnSignature, false), Ct);
        Assert.Equal(["dietOther"], other.Error!.FieldErrors!.Keys);

        data["dietOther"] = "Ăn nhạt (giả lập)";
        await SignAsync(doctor.Id, data);
    }

    // ----- Mỗi lượt một phiếu mỗi loại, phân quyền -----

    [Fact]
    public async Task Moi_luot_mot_phieu_bac_si_va_mot_phieu_dieu_duong()
    {
        TurnOnEncounters();
        LogIn(SystemRoles.Doctor);
        var doctor = await CreateAsync(OutpatientAssessmentKind.Doctor);
        var second = await Service.CreateAsync(new(_s.Patient.Id, null, "TN-0001", null, null, OutpatientAssessmentKind.Doctor), Ct);
        Assert.Equal("assessments.encounter_taken", second.Error!.Code);
        var listed = (await Service.ListEncountersAsync(_s.Patient.Id, null, OutpatientAssessmentKind.Doctor, Ct)).Value;
        Assert.Equal(doctor.Number, listed.Items.Single(i => i.EncounterNo == "TN-0001").AssessmentNumber);

        LogIn(SystemRoles.Nurse);
        var forNurse = (await Service.ListEncountersAsync(_s.Patient.Id, null, OutpatientAssessmentKind.Nurse, Ct)).Value;
        Assert.All(forNurse.Items, i => Assert.Null(i.AssessmentNumber));
        await CreateAsync(OutpatientAssessmentKind.Nurse);
    }

    [Fact]
    public async Task Dieu_duong_khong_lap_khong_sua_phieu_bac_si_va_nguoc_lai()
    {
        LogIn(SystemRoles.Doctor);
        var doctor = await CreateAsync(OutpatientAssessmentKind.Doctor, null);
        LogIn(SystemRoles.Nurse);
        var nurse = await CreateAsync(OutpatientAssessmentKind.Nurse, null);

        await AssertReadOnly(doctor.Id, OutpatientAssessmentKind.Doctor);
        LogIn(SystemRoles.Doctor);
        await AssertReadOnly(nurse.Id, OutpatientAssessmentKind.Nurse);

        async Task AssertReadOnly(Guid id, OutpatientAssessmentKind kind)
        {
            Assert.Equal(new AssessmentActionsDto(false, false, false, false), (await Service.GetAsync(id, Ct)).Value.Actions);
            Assert.Equal(ErrorType.Forbidden, (await Service.CreateAsync(new(_s.Patient.Id, null, null, null, null, kind), Ct)).Error!.Type);
            Assert.Equal(ErrorType.Forbidden, (await Service.ListEncountersAsync(_s.Patient.Id, null, kind, Ct)).Error!.Type);
            Assert.Equal(ErrorType.Forbidden, (await Service.SaveAsync(id, new([]), Ct)).Error!.Type);
            Assert.Equal(ErrorType.Forbidden, (await Service.CompleteAsync(id, new(null, DrawnSignature, false), Ct)).Error!.Type);
            Assert.Equal(ErrorType.Forbidden, (await Service.ReopenAsync(id, new("Thử mở lại"), Ct)).Error!.Type);
            Assert.Equal(ErrorType.Forbidden, (await Service.DeleteAsync(id, Ct)).Error!.Type);
        }
    }

    [Fact]
    public async Task Phieu_bac_si_khong_duoc_dung_de_ke_thua_cho_phieu_dieu_duong()
    {
        LogIn(SystemRoles.Doctor);
        var doctor = await CreateAsync(OutpatientAssessmentKind.Doctor, null);
        await SignAsync(doctor.Id, new JsonObject(doctor.Data.Select(p => KeyValuePair.Create(p.Key, p.Value?.DeepClone()))) { ["adultNutritionLevel"] = "none" });

        LogIn(SystemRoles.Nurse);
        Assert.Null((await CreateAsync(OutpatientAssessmentKind.Nurse, null)).Inherited);
    }

    [Fact]
    public async Task Ngu_canh_va_danh_sach_phan_biet_hai_loai_phieu()
    {
        LogIn(SystemRoles.Nurse);
        await CreateAsync(OutpatientAssessmentKind.Nurse, null);
        LogIn(SystemRoles.Doctor);
        var context = (await Service.GetContextAsync(Ct)).Value;
        Assert.True(context is { CanRecord: false, CanRecordDoctor: true, CanRead: true });
        var doctor = await CreateAsync(OutpatientAssessmentKind.Doctor, null);

        Assert.Equal(2, (await Service.SearchAsync(new(), Ct)).Value.TotalCount);
        var item = Assert.Single((await Service.SearchAsync(new() { Kind = OutpatientAssessmentKind.Doctor }, Ct)).Value.Items);
        Assert.Equal((doctor.Id, OutpatientAssessmentKind.Doctor), (item.Id, item.Kind));
    }

    [Fact]
    public async Task Xuat_PDF_phieu_bac_si_co_ma_mau_va_thu_muc_rieng()
    {
        await NurseSignsAsync(NurseData(), null);
        LogIn(SystemRoles.Doctor, null, Permissions.ExportsRun);
        var doctor = await CreateAsync(OutpatientAssessmentKind.Doctor, null);
        await SignAsync(doctor.Id, null);

        var listed = await Ctx.CreateAssessmentPdfExportService().ListAsync(new PdfExportQuery(Today, Today), Ct);
        Assert.True(listed.IsSuccess, listed.Error?.Message);
        Assert.Equal(
            ["QT-KNGT-BM10", "QT-KNGT-BM10-BS"], listed.Value.Items.Select(i => i.TemplateCode).Order(StringComparer.Ordinal));
        Assert.Equal(2, listed.Value.Items.Select(i => i.Folder).Distinct().Count());
        Assert.Contains(listed.Value.Items, i => i.TemplateName.Contains("bác sĩ", StringComparison.Ordinal));
    }
}
