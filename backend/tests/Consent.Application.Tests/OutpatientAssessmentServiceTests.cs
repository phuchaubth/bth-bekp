using System.Text.Json.Nodes;
using Consent.Application.ConsentTemplates;
using Consent.Application.Exports;
using Consent.Application.OutpatientAssessments;
using Consent.Application.Tests.Fakes;
using Consent.Domain.Auditing;
using Consent.Domain.Authorization;
using Consent.Domain.Departments;
using Consent.Domain.Identity;
using Consent.Domain.OutpatientAssessments;
using Consent.Domain.Patients;
using Consent.Shared;

namespace Consent.Application.Tests;

/// <summary>Phiếu sàng lọc và nhận định ban đầu ngoại trú của điều dưỡng (quyết định 137).</summary>
public sealed class OutpatientAssessmentServiceTests
{
    private static readonly CancellationToken Ct = CancellationToken.None;

    /// <summary>Hôm nay theo giờ bệnh viện (đồng hồ giả lập: 08:00 UTC ngày 11/11/2026).</summary>
    private static readonly DateOnly Today = new(2026, 11, 11);

    private static readonly string DrawnSignature = Convert.ToBase64String(TestPng.Signature());

    private sealed record Scene(ConsentScenario S)
    {
        public AppTestContext Ctx => S.Ctx;

        public OutpatientAssessmentService Service => Ctx.CreateOutpatientAssessmentService();

        public Patient Patient => S.Patient;

        /// <summary>Đăng nhập với đúng quyền mặc định của vai trò (như tài khoản thật).</summary>
        public User LogIn(Department department, string roleCode = SystemRoles.Nurse, params string[] extraPermissions)
        {
            var user = S.LogInAs(department, roleCode);
            Ctx.CurrentUser.Permissions.Clear();
            Ctx.CurrentUser.Permissions.UnionWith(SystemRoles.Defaults.Single(r => r.Code == roleCode).Permissions);
            Ctx.CurrentUser.Permissions.UnionWith(extraPermissions);
            return user;
        }
    }

    /// <summary>Bật gắn lượt tiếp nhận; người bệnh (mã BN000125, sinh 1988) có hai lượt hôm nay, một lượt hôm qua.</summary>
    private static Scene Create(bool encounters = true)
    {
        var s = ConsentScenario.Create();
        if (encounters)
        {
            s.Ctx.TurnOnEncounters();
            s.Ctx.EncounterSource.Add("BN000125", "TN-0001", Today.ToDateTime(new TimeOnly(7, 30)), "Phòng khám 1", "Nguyễn Tiếp Đón (giả lập)");
            s.Ctx.EncounterSource.Add("BN000125", "TN-0002", Today.ToDateTime(new TimeOnly(10, 45)), "Phòng khám 3", null);
            s.Ctx.EncounterSource.Add("BN000125", "TN-0000", Today.AddDays(-1).ToDateTime(new TimeOnly(9, 0)), "Khoa Cấp cứu", null);
        }

        return new Scene(s);
    }

    /// <summary>Câu trả lời đầy đủ của một người lớn không có gì bất thường.</summary>
    private static JsonObject CompleteAdult(Action<JsonObject>? adjust = null)
    {
        var data = new JsonObject
        {
            ["fallUnsteady"] = "no",
            ["fallHistory"] = "no",
            ["fallWorried"] = "no",
            ["infectionSymptoms"] = "no",
            ["visitReason"] = "followUp",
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
            ["currentPain"] = "no",
            ["height"] = "160",
            ["weight"] = "55",
            ["nutritionGroup"] = "adult",
            ["adultWeightLossScore"] = "below5",
            ["adultAcuteIllnessScore"] = "no",
            ["nurseEduFall"] = "provided",
            ["nurseEduWound"] = "notNeeded",
        };
        adjust?.Invoke(data);
        return data;
    }

    private static async Task<OutpatientAssessmentDetailDto> CreateFor(Scene scene, string? encounterNo = "TN-0001", Patient? patient = null)
    {
        var created = await scene.Service.CreateAsync(new((patient ?? scene.Patient).Id, null, encounterNo, null, null), Ct);
        Assert.True(created.IsSuccess, created.Error?.Message);
        return created.Value;
    }

    private static async Task<OutpatientAssessmentDetailDto> Completed(Scene scene, string encounterNo, Action<JsonObject>? adjust = null)
    {
        var created = await CreateFor(scene, encounterNo);
        var done = await scene.Service.CompleteAsync(created.Id, new(CompleteAdult(adjust), DrawnSignature, false), Ct);
        Assert.True(done.IsSuccess, done.Error?.Message + string.Join("; ", done.Error?.FieldErrors?.Keys ?? []));
        return done.Value;
    }

    // ----- Nội dung phiếu -----

    [Fact]
    public void Dinh_nghia_hien_hanh_hop_le_va_co_du_cac_muc_ke_thua()
    {
        var definition = OutpatientAssessmentDefinitions.Current;
        var keys = definition.InputBlocks.Select(b => b.Key).ToHashSet();

        Assert.All(OutpatientAssessmentDefinitions.InheritedKeys, key => Assert.Contains(key, keys));
        Assert.Contains(OutpatientAssessmentDefinitions.WeightKey, keys);
        Assert.Contains(OutpatientAssessmentDefinitions.WeightBeforeKey, keys);
        Assert.Contains(OutpatientAssessmentDefinitions.NutritionGroupKey, keys);
        // Phiếu chỉ điều dưỡng ký: không có quyết định đồng ý/từ chối của người bệnh.
        Assert.Equal("none", definition.Signatures!.Decision);
    }

    [Fact]
    public void Cau_tra_loi_day_du_cua_nguoi_lon_hop_le_va_tu_tinh_BMI_muc_nguy_co()
    {
        var evaluation = FormDataEvaluator.Evaluate(
            OutpatientAssessmentDefinitions.Current, CompleteAdult(d => d["weight3MonthsAgo"] = "60"));

        Assert.True(evaluation.IsValid, string.Join("; ", evaluation.Errors.Keys));
        Assert.Equal("21,5", evaluation.Data["bmi"]!.GetValue<string>());
        // (60 − 55) × 100 / 55 = 9,1 % → mức 5–10 %, tự chọn theo số đã tính.
        Assert.Equal("9,1", evaluation.Data["weightLossPercent"]!.GetValue<string>());
        Assert.Equal("from5to10", evaluation.Data["adultWeightLossScore"]!.GetValue<string>());
        Assert.Equal("atLeast20", evaluation.Data["adultBmiScore"]!.GetValue<string>());
        // 0 (BMI) + 1 (sụt 5–10 %) + 0 = 1 điểm; tổng của thang trẻ em không tính cho người lớn.
        Assert.Equal(1, evaluation.Scores["adultNutritionTotal"].Total);
        Assert.DoesNotContain("pnstTotal", evaluation.Scores.Keys);
    }

    [Fact]
    public void Tre_em_dung_thang_PNST_khong_bat_buoc_muc_nguoi_lon()
    {
        var data = CompleteAdult(d =>
        {
            d["nutritionGroup"] = "pediatric";
            d.Remove("adultWeightLossScore");
            d.Remove("adultAcuteIllnessScore");
        });
        var missing = FormDataEvaluator.Evaluate(OutpatientAssessmentDefinitions.Current, data.DeepClone().AsObject());
        Assert.Contains("pnstWeightLoss", missing.Errors.Keys);
        Assert.DoesNotContain("adultAcuteIllnessScore", missing.Errors.Keys);

        foreach (var key in new[] { "pnstWeightLoss", "pnstPoorWeightGain", "pnstPoorIntake", "pnstNoticeableLoss" })
        {
            data[key] = "no";
        }

        var pediatric = FormDataEvaluator.Evaluate(OutpatientAssessmentDefinitions.Current, data);
        Assert.True(pediatric.IsValid);
        Assert.Equal(0, pediatric.Scores["pnstTotal"].Total);
        Assert.DoesNotContain("adultNutritionTotal", pediatric.Scores.Keys);
    }

    [Fact]
    public void Co_trieu_chung_lay_nhiem_thi_bat_buoc_tra_loi_tiep_va_chon_can_thiep()
    {
        var evaluation = FormDataEvaluator.Evaluate(
            OutpatientAssessmentDefinitions.Current, CompleteAdult(d => d["infectionSymptoms"] = "yes"));

        Assert.Contains("infectionEpidemiology", evaluation.Errors.Keys);
        Assert.Contains("infectionCloseContact", evaluation.Errors.Keys);
        Assert.Contains("infectionIntervention", evaluation.Errors.Keys);
    }

    // ----- Lập phiếu theo lượt tiếp nhận -----

    [Fact]
    public async Task Dieu_duong_lap_phieu_gan_luot_tiep_nhan_da_chon()
    {
        var scene = Create();
        var nurse = scene.LogIn(scene.S.Kkb);

        var detail = await CreateFor(scene, "TN-0002");

        Assert.Equal("NDNT-2026-000001", detail.Number);
        Assert.Equal(OutpatientAssessmentStatus.Draft, detail.Status);
        Assert.Equal("TN-0002", detail.EncounterNo);
        Assert.Equal("Phòng khám 3", detail.EncounterPlace);
        Assert.Equal(scene.S.Kkb.Id, detail.DepartmentId);
        Assert.Equal(nurse.FullName, detail.CreatedByName);
        Assert.Equal("adult", detail.Data["nutritionGroup"]!.GetValue<string>());
        Assert.Null(detail.Inherited);
        Assert.True(detail.Actions is { CanEdit: true, CanComplete: true, CanDelete: true, CanReopen: false });
        Assert.Contains(scene.Ctx.Store.AuditLogs, a => a.Action == AuditActions.OutpatientAssessmentCreated);
    }

    [Fact]
    public async Task Phieu_moi_chon_san_Khong_o_cau_Co_Khong_tru_trang_thai_tinh_than()
    {
        var scene = Create();
        scene.LogIn(scene.S.Kkb);

        var detail = await CreateFor(scene, "TN-0001");

        foreach (var key in new[]
                 {
                     "fallUnsteady", "fallHistory", "fallWorried", "infectionSymptoms", "infectionEpidemiology", "infectionCloseContact",
                     "barrierLanguage", "barrierCognitive", "barrierSensory", "barrierReligious", "barrierCultural", "barrierMobility",
                     "currentPain", "adultAcuteIllnessScore", "pnstWeightLoss", "pnstPoorWeightGain", "pnstPoorIntake", "pnstNoticeableLoss",
                 })
        {
            Assert.Equal("no", detail.Data[key]?.GetValue<string>());
        }

        Assert.Equal("none", detail.Data["allergies"]!.GetValue<string>());
        // "Không" ở câu này nghĩa là đáp ứng không phù hợp; các câu khác không phải Có/Không.
        foreach (var key in new[] { "mentalStatusAppropriate", "visitReason", "livingStatus", "adultWeightLossScore" })
        {
            Assert.Null(detail.Data[key]);
        }

        // Nhu cầu giáo dục sức khỏe chọn sẵn "Không cần thiết" (quyết định 169).
        Assert.Equal("notNeeded", detail.Data["nurseEduFall"]!.GetValue<string>());
        Assert.Equal("notNeeded", detail.Data["nurseEduWound"]!.GetValue<string>());

        // Điều dưỡng đổi thành "Có" rồi lưu thì giữ "Có".
        var data = detail.Data.DeepClone().AsObject();
        data["currentPain"] = "yes";
        var saved = await scene.Service.SaveAsync(detail.Id, new(data), Ct);
        Assert.Equal("yes", saved.Value.Data["currentPain"]!.GetValue<string>());
    }

    /// <summary>
    /// Quyết định 169: đáp ứng phù hợp "Có" không bắt buộc ghi rõ, cân nặng 3 tháng trước không bắt buộc; tỷ lệ % sụt cân của người lớn
    /// vẫn phải chọn vì tính vào tổng điểm dinh dưỡng.
    /// </summary>
    [Fact]
    public void Ghi_ro_trang_thai_tinh_than_va_can_nang_3_thang_truoc_khong_bat_buoc()
    {
        void NoOptional(JsonObject d)
        {
            d["mentalStatusAppropriate"] = "yes";
            d.Remove("mentalStatusDetail");
            d.Remove("weight3MonthsAgo");
        }

        var evaluation = FormDataEvaluator.Evaluate(OutpatientAssessmentDefinitions.Current, CompleteAdult(NoOptional));
        Assert.Empty(evaluation.Errors);

        var noLossLevel = FormDataEvaluator.Evaluate(
            OutpatientAssessmentDefinitions.Current, CompleteAdult(d => { NoOptional(d); d.Remove("adultWeightLossScore"); }));
        Assert.Equal(["adultWeightLossScore"], noLossLevel.Errors.Keys);
    }

    [Fact]
    public async Task Tre_duoi_16_tuoi_duoc_chon_san_thang_dinh_duong_tre_em()
    {
        var scene = Create(encounters: false);
        scene.LogIn(scene.S.Kkb);
        var child = Patient.Create(
            new PatientDetails(
                "Lê Bé Na (giả lập)", new DateOnly(2015, 3, 2), Gender.Female, null, null, null, "Số 3 Đường Thử Nghiệm", null, null, "Kinh",
                null, "Việt Nam", null, "BN000777"),
            scene.Ctx.Clock.UtcNow);
        scene.Ctx.Store.Patients.Add(child);

        var detail = await CreateFor(scene, null, child);

        Assert.Equal("pediatric", detail.Data["nutritionGroup"]!.GetValue<string>());
    }

    private static Patient AddPatient(Scene scene, DateOnly dateOfBirth)
    {
        var patient = Patient.Create(
            new PatientDetails(
                "Lê Bé Na (giả lập)", dateOfBirth, Gender.Female, null, null, null, "Số 3 Đường Thử Nghiệm", null, null, "Kinh",
                null, "Việt Nam", null, "BN000777"),
            scene.Ctx.Clock.UtcNow);
        scene.Ctx.Store.Patients.Add(patient);
        return patient;
    }

    private static string Group(OutpatientAssessmentDetailDto detail) => detail.Data["nutritionGroup"]!.GetValue<string>();

    /// <summary>Quyết định 141: tính theo tháng (tháng 11/2026), không xét ngày; đúng 192 tháng là người lớn.</summary>
    [Theory]
    [InlineData(2010, 12, 1, 191, "pediatric")]
    [InlineData(2010, 11, 30, 192, "adult")]
    [InlineData(2010, 11, 1, 192, "adult")]
    [InlineData(2026, 11, 1, 0, "pediatric")]
    public async Task Nhom_benh_nhi_theo_so_thang_tu_thang_sinh_den_thang_lap_phieu(int year, int month, int day, int months, string group)
    {
        var scene = Create(encounters: false);
        scene.LogIn(scene.S.Kkb);

        var detail = await CreateFor(scene, null, AddPatient(scene, new DateOnly(year, month, day)));

        Assert.Equal(new AssessmentAgeGroupDto(months, 192), detail.AgeGroup);
        Assert.Equal(group, Group(detail));
    }

    [Fact]
    public async Task Nhom_do_may_chu_xep_khong_nhan_tu_trinh_duyet_khi_luu_nhap_va_ky()
    {
        var scene = Create(encounters: false);
        scene.LogIn(scene.S.Kkb);
        var adult = await CreateFor(scene, null);

        var saved = await scene.Service.SaveAsync(adult.Id, new(new JsonObject { ["nutritionGroup"] = "pediatric" }), Ct);
        Assert.Equal("adult", Group(saved.Value));

        var signed = await scene.Service.CompleteAsync(
            adult.Id, new(CompleteAdult(d => d["nutritionGroup"] = "pediatric"), DrawnSignature, false), Ct);
        Assert.True(signed.IsSuccess, signed.Error?.Message);
        Assert.Equal("adult", Group(signed.Value));

        var child = await CreateFor(scene, null, AddPatient(scene, new DateOnly(2015, 3, 2)));
        var refused = await scene.Service.CompleteAsync(child.Id, new(CompleteAdult(), DrawnSignature, false), Ct);
        Assert.Contains("pnstWeightLoss", refused.Error!.FieldErrors!.Keys);
    }

    [Fact]
    public async Task Doi_so_thang_phan_nhom_ap_dung_cho_phieu_nhap_khong_doi_phieu_da_hoan_tat()
    {
        var scene = Create(encounters: false);
        scene.LogIn(scene.S.Kkb);
        var patient = AddPatient(scene, new DateOnly(2010, 11, 5));
        var done = await CreateFor(scene, null, patient);
        Assert.True((await scene.Service.CompleteAsync(done.Id, new(CompleteAdult(), DrawnSignature, false), Ct)).IsSuccess);
        var draft = await CreateFor(scene, null, patient);
        Assert.Equal("adult", Group(draft));

        var updated = await scene.Ctx.CreateAssessmentSettingsService().UpdateAsync(new(216), Ct);

        Assert.Equal(216, updated.Value.PediatricMonths);
        var draftNow = (await scene.Service.GetAsync(draft.Id, Ct)).Value;
        Assert.Equal("pediatric", Group(draftNow));
        Assert.Equal(new AssessmentAgeGroupDto(192, 216), draftNow.AgeGroup);
        var doneNow = (await scene.Service.GetAsync(done.Id, Ct)).Value;
        Assert.Equal("adult", Group(doneNow));
        Assert.Null(doneNow.AgeGroup);

        // Số tuổi ghi trên phiếu: phiếu nháp theo số đang đặt (216 tháng = 18 tuổi), phiếu đã ký giữ 16 tuổi, mở lại thì theo số mới.
        static string Label(OutpatientAssessmentDetailDto detail) =>
            detail.Definition.InputBlocks.Single(b => b.Key == "nutritionGroup").Options!.Single(o => o.Value == "pediatric").Label;
        Assert.Equal("Bệnh nhi < 18 tuổi – thang điểm PNST (Pediatric patient < 18 years old – PNST scale)", Label(draftNow));
        Assert.Contains("< 16 tuổi", Label(doneNow), StringComparison.Ordinal);
        Assert.True((await scene.Service.PrintAsync(draft.Id, Ct)).IsSuccess);
        Assert.Equal(18, scene.Ctx.Pdf.Last!.PediatricYears);
        Assert.True((await scene.Service.PrintAsync(done.Id, Ct)).IsSuccess);
        Assert.Equal(16, scene.Ctx.Pdf.Last!.PediatricYears);
        var reopened = await scene.Service.ReopenAsync(done.Id, new("Sửa lại (giả lập)"), Ct);
        Assert.Contains("< 18 tuổi", Label(reopened.Value), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(192, 16)]
    [InlineData(180, 15)]
    [InlineData(181, 16)]
    [InlineData(191, 16)]
    [InlineData(193, 17)]
    [InlineData(216, 18)]
    public void So_tuoi_ghi_tren_phieu_tinh_tu_so_thang(int months, int years) =>
        Assert.Equal(years, AssessmentSettingsService.PediatricYears(months));

    [Theory]
    [InlineData(null)]
    [InlineData(11)]
    [InlineData(253)]
    public async Task So_thang_phan_nhom_ngoai_khoang_thi_tu_choi_va_giu_mac_dinh(int? months)
    {
        var service = Create().Ctx.CreateAssessmentSettingsService();

        var result = await service.UpdateAsync(new(months), Ct);

        Assert.Contains("pediatricMonths", result.Error!.FieldErrors!.Keys);
        Assert.Equal(new AssessmentSettingsDto(192, 365, null), await service.GetAsync(Ct));
    }

    [Fact]
    public async Task Lap_qua_so_phut_quy_dinh_thi_phai_ghi_ly_do_va_qua_so_ngay_thi_khong_lap_bu_duoc()
    {
        var scene = Create();
        scene.LogIn(scene.S.Kkb);
        var settings = scene.Ctx.CreateAssessmentSettingsService();
        // Bây giờ là 15:00: TN-0001 đã 450 phút, TN-0002 mới 255 phút.
        Assert.True((await settings.UpdateAsync(new(null, null, 300, 1), Ct)).IsSuccess is false);
        Assert.True((await settings.UpdateAsync(new(192, null, 300, 1), Ct)).IsSuccess);
        scene.Ctx.EncounterSource.Add("BN000125", "TN-CU", Today.AddDays(-2).ToDateTime(new TimeOnly(9, 0)), "Phòng khám 1", null);

        var listed = (await scene.Service.ListEncountersAsync(scene.Patient.Id, null, OutpatientAssessmentKind.Nurse, Ct)).Value.Items;
        var noReason = await scene.Service.CreateAsync(new(scene.Patient.Id, null, "TN-0001", null, null, LateReason: "abc"), Ct);
        var late = await scene.Service.CreateAsync(new(scene.Patient.Id, null, "TN-0001", null, null, LateReason: "  Người bệnh đi xét nghiệm trước "), Ct);
        var onTime = await scene.Service.CreateAsync(new(scene.Patient.Id, null, "TN-0002", null, null, LateReason: "Không cần ghi"), Ct);
        var yesterday = await scene.Service.CreateAsync(
            new(scene.Patient.Id, null, "TN-0000", Today.AddDays(-1), null, LateReason: "Quên lập hôm qua"), Ct);
        var tooOld = await scene.Service.CreateAsync(
            new(scene.Patient.Id, null, "TN-CU", Today.AddDays(-2), null, LateReason: "Quên lập hôm kia"), Ct);

        Assert.Equal([("TN-0001", true), ("TN-0002", false)], listed.Select(i => (i.EncounterNo, i.Late)).Order());
        Assert.DoesNotContain(listed, i => i.TooOld);
        Assert.Contains("lateReason", noReason.Error!.FieldErrors!.Keys);
        Assert.Equal("Người bệnh đi xét nghiệm trước", late.Value.LateReason);
        Assert.Null(onTime.Value.LateReason);
        Assert.Equal("Quên lập hôm qua", yesterday.Value.LateReason);
        Assert.Contains("1 ngày", tooOld.Error!.FieldErrors!["encounterNo"][0], StringComparison.Ordinal);
        Assert.Contains(scene.Ctx.Store.AuditLogs, a => a.Details?.Contains("\"late\":true", StringComparison.Ordinal) == true);
    }

    [Theory]
    [InlineData(43201, 0, "lateMinutes")]
    [InlineData(0, 366, "backfillDays")]
    public async Task Tham_so_lap_tre_ngoai_khoang_thi_khong_luu(int late, int days, string field)
    {
        var service = Create().Ctx.CreateAssessmentSettingsService();

        Assert.Contains(field, (await service.UpdateAsync(new(192, null, late, days), Ct)).Error!.FieldErrors!.Keys);
        Assert.Equal(new AssessmentSettingsDto(192, 365, null), await service.GetAsync(Ct));
    }

    [Fact]
    public async Task Dang_bat_gan_luot_ma_khong_chon_luot_thi_khong_lap_duoc_du_co_ghi_ly_do()
    {
        var scene = Create();
        scene.LogIn(scene.S.Kkb);

        var result = await scene.Service.CreateAsync(new(scene.Patient.Id, null, null, null, "Người bệnh cần nhận định gấp"), Ct);

        Assert.True(result.IsFailure);
        Assert.Contains("encounterNo", result.Error!.FieldErrors!.Keys);
        Assert.Empty(scene.Ctx.Store.OutpatientAssessments);
    }

    [Fact]
    public async Task Nguoi_benh_chua_co_luot_tiep_nhan_trong_ngay_thi_chua_lap_duoc_phieu()
    {
        var scene = Create();
        scene.LogIn(scene.S.Kkb);
        scene.Ctx.EncounterSource.ByPatientKey.Clear();

        var result = await scene.Service.CreateAsync(new(scene.Patient.Id, null, null, null, "Người bệnh cần nhận định gấp"), Ct);

        Assert.True(result.IsFailure);
        Assert.Contains("chưa có lượt tiếp nhận", result.Error!.FieldErrors!["encounterNo"][0], StringComparison.Ordinal);
    }

    [Fact]
    public async Task Luot_khong_co_tren_HIS_cua_nguoi_benh_bi_tu_choi()
    {
        var scene = Create();
        scene.LogIn(scene.S.Kkb);

        var result = await scene.Service.CreateAsync(new(scene.Patient.Id, null, "TN-9999", null, null), Ct);

        Assert.True(result.IsFailure);
        Assert.Empty(scene.Ctx.Store.OutpatientAssessments);
    }

    [Fact]
    public async Task Luot_hom_qua_chi_gan_duoc_khi_chon_dung_ngay()
    {
        var scene = Create();
        scene.LogIn(scene.S.Kkb);

        Assert.True((await scene.Service.CreateAsync(new(scene.Patient.Id, null, "TN-0000", null, null), Ct)).IsFailure);
        var created = await scene.Service.CreateAsync(new(scene.Patient.Id, null, "TN-0000", Today.AddDays(-1), null), Ct);

        Assert.True(created.IsSuccess, created.Error?.Message);
        Assert.Equal("Khoa Cấp cứu", created.Value.EncounterPlace);
        Assert.True((await scene.Service.CreateAsync(new(scene.Patient.Id, null, "TN-0001", Today.AddDays(1), null), Ct)).IsFailure);
    }

    [Fact]
    public async Task HIS_loi_thi_lap_duoc_khi_ghi_ly_do_con_khong_ghi_thi_bi_tu_choi()
    {
        var scene = Create();
        scene.LogIn(scene.S.Kkb);
        scene.Ctx.EncounterSource.Unavailable = true;

        var withoutReason = await scene.Service.CreateAsync(new(scene.Patient.Id, null, null, null, "  ab "), Ct);
        Assert.Contains("noEncounterReason", withoutReason.Error!.FieldErrors!.Keys);

        var created = await scene.Service.CreateAsync(new(scene.Patient.Id, null, null, null, "  HIS đang bảo trì  "), Ct);

        Assert.True(created.IsSuccess, created.Error?.Message);
        Assert.Null(created.Value.EncounterNo);
        Assert.Equal("HIS đang bảo trì", created.Value.NoEncounterReason);
    }

    [Fact]
    public async Task HIS_loi_ma_van_gui_so_luot_thi_khong_lap_phieu_voi_luot_chua_kiem_tra()
    {
        var scene = Create();
        scene.LogIn(scene.S.Kkb);
        scene.Ctx.EncounterSource.Unavailable = true;

        var result = await scene.Service.CreateAsync(new(scene.Patient.Id, null, "TN-0001", null, "HIS đang bảo trì"), Ct);

        Assert.True(result.IsFailure);
        Assert.Empty(scene.Ctx.Store.OutpatientAssessments);
    }

    [Fact]
    public async Task Benh_vien_tat_gan_luot_thi_lap_khong_can_luot_va_khong_luu_ly_do()
    {
        var scene = Create(encounters: false);
        scene.LogIn(scene.S.Kkb);

        var created = await scene.Service.CreateAsync(new(scene.Patient.Id, null, "TN-0001", null, "Lý do không cần"), Ct);

        Assert.True(created.IsSuccess, created.Error?.Message);
        Assert.Null(created.Value.EncounterNo);
        Assert.Null(created.Value.NoEncounterReason);
        Assert.False((await scene.Service.GetContextAsync(Ct)).Value.EncountersRequired);
    }

    [Fact]
    public async Task Moi_luot_tiep_nhan_chi_mot_phieu_ke_ca_khoa_khac_lap()
    {
        var scene = Create();
        scene.LogIn(scene.S.Kkb);
        var first = await CreateFor(scene, "TN-0001");

        var again = await scene.Service.CreateAsync(new(scene.Patient.Id, null, "TN-0001", null, null), Ct);
        Assert.Equal(ErrorType.Conflict, again.Error!.Type);
        Assert.Contains(first.Number, again.Error.Message, StringComparison.Ordinal);
        Assert.Equal(first.Id, again.Error.Metadata!["assessmentId"]);

        // Khoa khác: vẫn bị chặn, biết số phiếu nhưng không được mã để mở phiếu ngoài phạm vi.
        scene.LogIn(scene.S.Noi);
        var other = await scene.Service.CreateAsync(new(scene.Patient.Id, null, "TN-0001", null, null), Ct);
        Assert.Equal(ErrorType.Conflict, other.Error!.Type);
        Assert.Null(other.Error.Metadata!["assessmentId"]);
        Assert.Single(scene.Ctx.Store.OutpatientAssessments);
    }

    // Quyết định 164: hồ sơ ngưng sử dụng không chọn lượt, không lập phiếu nhận định.
    [Fact]
    public async Task Ho_so_ngung_su_dung_thi_khong_lap_phieu_moi()
    {
        var scene = Create();
        scene.LogIn(scene.S.Kkb);
        scene.Patient.Deactivate("Hồ sơ trùng", scene.Ctx.Clock.UtcNow);

        var encounters = await scene.Service.ListEncountersAsync(scene.Patient.Id, null, OutpatientAssessmentKind.Nurse, Ct);
        var created = await scene.Service.CreateAsync(new(scene.Patient.Id, null, "TN-0001", null, null), Ct);

        Assert.Equal("patients.inactive", encounters.Error?.Code);
        Assert.Equal("patients.inactive", created.Error?.Code);
        Assert.Empty(scene.Ctx.Store.OutpatientAssessments);
    }

    [Fact]
    public async Task Danh_sach_luot_cho_biet_luot_nao_da_co_phieu()
    {
        var scene = Create();
        scene.LogIn(scene.S.Kkb);
        var first = await CreateFor(scene, "TN-0001");

        var list = (await scene.Service.ListEncountersAsync(scene.Patient.Id, null, OutpatientAssessmentKind.Nurse, Ct)).Value;

        Assert.Equal(AssessmentEncounterStatus.Found, list.Status);
        Assert.Equal(Today, list.Date);
        Assert.Equal(2, list.Items.Count);
        var taken = list.Items.Single(e => e.EncounterNo == "TN-0001");
        Assert.Equal(first.Id, taken.AssessmentId);
        Assert.Equal(first.Number, taken.AssessmentNumber);
        Assert.Null(list.Items.Single(e => e.EncounterNo == "TN-0002").AssessmentNumber);

        scene.LogIn(scene.S.Noi);
        var otherDepartment = (await scene.Service.ListEncountersAsync(scene.Patient.Id, null, OutpatientAssessmentKind.Nurse, Ct)).Value;
        var hidden = otherDepartment.Items.Single(e => e.EncounterNo == "TN-0001");
        Assert.Null(hidden.AssessmentId);
        Assert.Equal(first.Number, hidden.AssessmentNumber);
    }

    [Fact]
    public async Task Danh_sach_luot_bao_ro_khi_HIS_loi_hoac_benh_vien_tat_gan_luot()
    {
        var scene = Create();
        scene.LogIn(scene.S.Kkb);
        scene.Ctx.EncounterSource.Unavailable = true;
        Assert.Equal(AssessmentEncounterStatus.Unavailable, (await scene.Service.ListEncountersAsync(scene.Patient.Id, null, OutpatientAssessmentKind.Nurse, Ct)).Value.Status);

        var off = Create(encounters: false);
        off.LogIn(off.S.Kkb);
        Assert.Equal(AssessmentEncounterStatus.Disabled, (await off.Service.ListEncountersAsync(off.Patient.Id, null, OutpatientAssessmentKind.Nurse, Ct)).Value.Status);
    }

    // ----- Quyền và phạm vi -----

    [Fact]
    public async Task Bac_si_chi_xem_khong_lap_khong_ky_khong_mo_lai()
    {
        var scene = Create();
        scene.LogIn(scene.S.Kkb);
        var done = await Completed(scene, "TN-0001");
        var draft = await CreateFor(scene, "TN-0002");

        scene.LogIn(scene.S.Kkb, SystemRoles.Doctor);

        Assert.Equal(ErrorType.Forbidden, (await scene.Service.CreateAsync(new(scene.Patient.Id, null, "TN-0002", null, null), Ct)).Error!.Type);
        Assert.Equal(ErrorType.Forbidden, (await scene.Service.ListEncountersAsync(scene.Patient.Id, null, OutpatientAssessmentKind.Nurse, Ct)).Error!.Type);
        Assert.Equal(ErrorType.Forbidden, (await scene.Service.SaveAsync(draft.Id, new(CompleteAdult()), Ct)).Error!.Type);
        Assert.Equal(ErrorType.Forbidden, (await scene.Service.CompleteAsync(draft.Id, new(CompleteAdult(), DrawnSignature, false), Ct)).Error!.Type);
        Assert.Equal(ErrorType.Forbidden, (await scene.Service.ReopenAsync(done.Id, new("Sửa cân nặng ghi nhầm"), Ct)).Error!.Type);
        Assert.Equal(ErrorType.Forbidden, (await scene.Service.DeleteAsync(draft.Id, Ct)).Error!.Type);

        var seen = await scene.Service.GetAsync(done.Id, Ct);
        Assert.True(seen.IsSuccess);
        Assert.True(seen.Value.Actions is { CanEdit: false, CanComplete: false, CanReopen: false, CanDelete: false });
        Assert.True((await scene.Service.PrintAsync(done.Id, Ct)).IsSuccess);
        var context = (await scene.Service.GetContextAsync(Ct)).Value;
        Assert.True(context is { CanRead: true, CanRecord: false, EncountersRequired: true });
    }

    [Fact]
    public async Task Tiep_don_khong_co_quyen_thi_khong_xem_duoc_gi()
    {
        var scene = Create();
        scene.LogIn(scene.S.Kkb);
        var draft = await CreateFor(scene);

        scene.LogIn(scene.S.Kkb, SystemRoles.Receptionist);

        Assert.Equal(ErrorType.Forbidden, (await scene.Service.GetContextAsync(Ct)).Error!.Type);
        Assert.Equal(ErrorType.Forbidden, (await scene.Service.SearchAsync(new(), Ct)).Error!.Type);
        Assert.Equal(ErrorType.Forbidden, (await scene.Service.GetAsync(draft.Id, Ct)).Error!.Type);
        Assert.Equal(ErrorType.Forbidden, (await scene.Service.PrintAsync(draft.Id, Ct)).Error!.Type);
    }

    [Fact]
    public async Task Khoa_khac_khong_thay_phieu_tru_khi_co_quyen_toan_vien()
    {
        var scene = Create();
        scene.LogIn(scene.S.Kkb);
        var draft = await CreateFor(scene);

        scene.LogIn(scene.S.Noi);
        Assert.Equal(ErrorType.NotFound, (await scene.Service.GetAsync(draft.Id, Ct)).Error!.Type);
        Assert.Equal(ErrorType.NotFound, (await scene.Service.PrintAsync(draft.Id, Ct)).Error!.Type);
        Assert.Equal(ErrorType.NotFound, (await scene.Service.SaveAsync(draft.Id, new(CompleteAdult()), Ct)).Error!.Type);
        Assert.Equal(ErrorType.NotFound, (await scene.Service.DeleteAsync(draft.Id, Ct)).Error!.Type);
        Assert.Empty((await scene.Service.SearchAsync(new(), Ct)).Value.Items);
        Assert.Empty((await scene.Service.SearchAsync(new() { DepartmentId = scene.S.Kkb.Id }, Ct)).Value.Items);
        // Không lập phiếu cho khoa không phải của mình.
        Assert.Contains(
            "departmentId",
            (await scene.Service.CreateAsync(new(scene.Patient.Id, scene.S.Kkb.Id, "TN-0002", null, null), Ct)).Error!.FieldErrors!.Keys);

        scene.LogIn(scene.S.Noi, SystemRoles.Nurse, Permissions.ScopeAllDepartments);
        Assert.True((await scene.Service.GetAsync(draft.Id, Ct)).IsSuccess);
        Assert.Single((await scene.Service.SearchAsync(new(), Ct)).Value.Items);
    }

    [Fact]
    public async Task Danh_sach_loc_theo_tu_khoa_trang_thai_va_ngay_lap()
    {
        var scene = Create();
        scene.LogIn(scene.S.Kkb);
        var done = await Completed(scene, "TN-0001");
        await CreateFor(scene, "TN-0002");

        Assert.Equal(2, (await scene.Service.SearchAsync(new() { Keyword = " dung phạm " }, Ct)).Value.TotalCount);
        Assert.Equal(2, (await scene.Service.SearchAsync(new() { Keyword = "BN000125" }, Ct)).Value.TotalCount);
        Assert.Empty((await scene.Service.SearchAsync(new() { Keyword = "không có ai" }, Ct)).Value.Items);
        var completed = (await scene.Service.SearchAsync(new() { Status = OutpatientAssessmentStatus.Completed }, Ct)).Value.Items;
        Assert.Equal(done.Number, Assert.Single(completed).Number);
        Assert.Equal(2, (await scene.Service.SearchAsync(new() { From = Today, To = Today }, Ct)).Value.TotalCount);
        Assert.Empty((await scene.Service.SearchAsync(new() { From = Today.AddDays(1), To = Today.AddDays(2) }, Ct)).Value.Items);
        Assert.True((await scene.Service.SearchAsync(new() { From = Today, To = Today.AddDays(-1) }, Ct)).IsFailure);
        Assert.True((await scene.Service.SearchAsync(new() { Keyword = new string('a', 101) }, Ct)).IsFailure);
    }

    // ----- Lưu nháp, ký hoàn tất, mở lại, xóa -----

    [Fact]
    public async Task Luu_nhap_khong_bat_buoc_du_va_bo_truong_la()
    {
        var scene = Create();
        scene.LogIn(scene.S.Kkb);
        var draft = await CreateFor(scene);

        var saved = await scene.Service.SaveAsync(
            draft.Id, new(new JsonObject { ["fallUnsteady"] = "yes", ["khongCoTrongPhieu"] = "x", ["height"] = "160", ["weight"] = "55" }), Ct);

        Assert.True(saved.IsSuccess, saved.Error?.Message);
        Assert.Equal(OutpatientAssessmentStatus.Draft, saved.Value.Status);
        Assert.Equal("yes", saved.Value.Data["fallUnsteady"]!.GetValue<string>());
        Assert.Null(saved.Value.Data["khongCoTrongPhieu"]);
        Assert.Equal("21,5", saved.Value.Data["bmi"]!.GetValue<string>());
    }

    [Fact]
    public async Task Thieu_muc_bat_buoc_thi_khong_hoan_tat_duoc()
    {
        var scene = Create();
        scene.LogIn(scene.S.Kkb);
        var draft = await CreateFor(scene);

        var result = await scene.Service.CompleteAsync(draft.Id, new(CompleteAdult(d => d.Remove("fallHistory")), DrawnSignature, false), Ct);

        Assert.Equal("assessments.incomplete", result.Error!.Code);
        Assert.Contains("fallHistory", result.Error.FieldErrors!.Keys);
        Assert.False(scene.Ctx.Store.OutpatientAssessments.Single().IsCompleted);
    }

    [Fact]
    public async Task Ky_tay_hoan_tat_ghi_ten_chuc_danh_tai_khoan_va_khoa_phieu()
    {
        var scene = Create();
        var nurse = scene.LogIn(scene.S.Kkb);
        var draft = await CreateFor(scene);
        Assert.False(draft.HasSpecimen);

        Assert.True((await scene.Service.CompleteAsync(draft.Id, new(CompleteAdult(), null, false), Ct)).IsFailure);
        Assert.Contains(
            "image", (await scene.Service.CompleteAsync(draft.Id, new(CompleteAdult(), null, true), Ct)).Error!.FieldErrors!.Keys);
        var done = await scene.Service.CompleteAsync(draft.Id, new(CompleteAdult(), DrawnSignature, false), Ct);

        Assert.True(done.IsSuccess, done.Error?.Message);
        Assert.Equal(OutpatientAssessmentStatus.Completed, done.Value.Status);
        Assert.Equal(nurse.FullName, done.Value.CompletedByName);
        Assert.Equal("Chức danh giả lập", done.Value.CompletedByTitle);
        Assert.Equal(scene.Ctx.Clock.UtcNow, done.Value.CompletedAtUtc);
        Assert.True(done.Value.Actions is { CanEdit: false, CanComplete: false, CanReopen: true, CanDelete: false });
        var stored = scene.Ctx.Store.OutpatientAssessments.Single();
        Assert.NotNull(stored.SignaturePng);
        Assert.NotNull(stored.PatientSnapshotJson);
        Assert.Contains(scene.Ctx.Store.AuditLogs, a => a.Action == AuditActions.OutpatientAssessmentCompleted);

        // Đã khóa: không lưu, không ký lại, không xóa.
        Assert.Equal(ErrorType.Conflict, (await scene.Service.SaveAsync(draft.Id, new(CompleteAdult()), Ct)).Error!.Type);
        Assert.Equal(ErrorType.Conflict, (await scene.Service.CompleteAsync(draft.Id, new(null, DrawnSignature, false), Ct)).Error!.Type);
        Assert.Equal(ErrorType.Conflict, (await scene.Service.DeleteAsync(draft.Id, Ct)).Error!.Type);
    }

    [Fact]
    public async Task Ky_bang_chu_ky_mau_da_luu_cua_dieu_duong()
    {
        var scene = Create();
        var nurse = scene.LogIn(scene.S.Kkb);
        var specimen = TestPng.Signature();
        nurse.SetSignatureSpecimen(specimen, scene.Ctx.Clock.UtcNow);
        var draft = await CreateFor(scene);
        Assert.True(draft.HasSpecimen);
        await scene.Service.SaveAsync(draft.Id, new(CompleteAdult()), Ct);

        // Không gửi lại nội dung: ký trên bản nháp đã lưu.
        var done = await scene.Service.CompleteAsync(draft.Id, new(null, null, true), Ct);

        Assert.True(done.IsSuccess, done.Error?.Message);
        Assert.Equal(specimen, scene.Ctx.Store.OutpatientAssessments.Single().SignaturePng);
    }

    [Fact]
    public async Task Ho_so_nguoi_benh_doi_sau_khi_hoan_tat_thi_phieu_van_giu_thong_tin_luc_ky()
    {
        var scene = Create();
        scene.LogIn(scene.S.Kkb);
        var done = await Completed(scene, "TN-0001");
        var nameAtSigning = done.Patient.FullName;

        var p = scene.Patient;
        p.Update(
            new PatientDetails(
                "Tên Đã Đổi (giả lập)", p.DateOfBirth, p.Gender, p.CitizenId, null, null, p.PermanentAddress, null, p.PhoneNumber, p.Ethnicity, null,
                p.Nationality, p.HealthInsuranceNumber, p.PatientCode),
            scene.Ctx.Clock.UtcNow);

        Assert.Equal(nameAtSigning, (await scene.Service.GetAsync(done.Id, Ct)).Value.Patient.FullName);
    }

    [Fact]
    public async Task Mo_lai_can_ly_do_xoa_chu_ky_va_phai_ky_lai()
    {
        var scene = Create();
        scene.LogIn(scene.S.Kkb);
        var done = await Completed(scene, "TN-0001");

        Assert.Contains("reason", (await scene.Service.ReopenAsync(done.Id, new(" ab "), Ct)).Error!.FieldErrors!.Keys);
        var reopened = await scene.Service.ReopenAsync(done.Id, new("  Ghi nhầm cân nặng  "), Ct);

        Assert.True(reopened.IsSuccess, reopened.Error?.Message);
        Assert.Equal(OutpatientAssessmentStatus.Draft, reopened.Value.Status);
        Assert.Equal("Ghi nhầm cân nặng", reopened.Value.ReopenReason);
        Assert.Null(reopened.Value.CompletedByName);
        Assert.Null(scene.Ctx.Store.OutpatientAssessments.Single().SignaturePng);
        // Phiếu đã từng hoàn tất: không xóa được nữa; chưa hoàn tất thì không mở lại.
        Assert.False(reopened.Value.Actions.CanDelete);
        Assert.Equal(ErrorType.Conflict, (await scene.Service.DeleteAsync(done.Id, Ct)).Error!.Type);
        Assert.Equal(ErrorType.Conflict, (await scene.Service.ReopenAsync(done.Id, new("Mở lại lần nữa"), Ct)).Error!.Type);
        var audit = scene.Ctx.Store.AuditLogs.Single(a => a.Action == AuditActions.OutpatientAssessmentReopened);
        Assert.Equal("Ghi nhầm cân nặng", JsonNode.Parse(audit.Details!)!["reason"]!.GetValue<string>());

        var again = await scene.Service.CompleteAsync(done.Id, new(CompleteAdult(d => d["weight"] = "56"), DrawnSignature, false), Ct);
        Assert.True(again.IsSuccess, again.Error?.Message);
        Assert.Equal("56", again.Value.Data["weight"]!.GetValue<string>());
    }

    [Fact]
    public async Task Xoa_phieu_nhap_lap_nham_thi_luot_tiep_nhan_lap_lai_duoc()
    {
        var scene = Create();
        scene.LogIn(scene.S.Kkb);
        var draft = await CreateFor(scene, "TN-0001");

        Assert.True((await scene.Service.DeleteAsync(draft.Id, Ct)).IsSuccess);

        Assert.Empty(scene.Ctx.Store.OutpatientAssessments);
        Assert.Contains(scene.Ctx.Store.AuditLogs, a => a.Action == AuditActions.OutpatientAssessmentDeleted);
        Assert.True((await scene.Service.CreateAsync(new(scene.Patient.Id, null, "TN-0001", null, null), Ct)).IsSuccess);
    }

    // ----- Kế thừa phiếu lần trước -----

    [Fact]
    public async Task Phieu_moi_dien_san_muc_it_thay_doi_cua_phieu_hoan_tat_lan_truoc()
    {
        var scene = Create();
        scene.LogIn(scene.S.Kkb);
        var previous = await Completed(scene, "TN-0001", d =>
        {
            d["fallUnsteady"] = "yes";
            d["currentPain"] = "yes";
            d["painOnset"] = "2 ngày";
            d["painLocation"] = "Gối phải";
            d["painScore"] = "4";
            d["painScale"] = "nrs";
        });

        // Khoa khác lập phiếu cho lượt sau vẫn được điền sẵn (kế thừa theo người bệnh), nhưng không mở được phiếu cũ.
        scene.LogIn(scene.S.Noi);
        var next = await CreateFor(scene, "TN-0002");

        Assert.Equal("yes", next.Data["allergies"]!.GetValue<string>());
        Assert.Equal("Dị ứng thuốc X (giả lập)", next.Data["allergiesDetail"]!.GetValue<string>());
        Assert.Equal("yes", next.Data["barrierSensory"]!.GetValue<string>());
        Assert.Equal("Nghe kém tai trái", next.Data["barrierSensoryDetail"]!.GetValue<string>());
        Assert.Equal("no", next.Data["barrierLanguage"]!.GetValue<string>());
        Assert.Equal("withFamily", next.Data["livingStatus"]!.GetValue<string>());
        Assert.Equal("160", next.Data["height"]!.GetValue<string>());
        // Phải nhận định lại mỗi lần: té ngã, lây nhiễm, lý do khám, tinh thần, đau, cân nặng.
        foreach (var key in new[]
                 {
                     "visitReason", "mentalStatusAppropriate", "painLocation", "weight", "weight3MonthsAgo",
                 })
        {
            Assert.Null(next.Data[key]);
        }

        // Câu Có/Không không kế thừa: lần trước "Có" thì lần này vẫn chọn sẵn "Không".
        Assert.Equal("no", next.Data["fallUnsteady"]!.GetValue<string>());
        Assert.Equal("no", next.Data["currentPain"]!.GetValue<string>());
        // Giáo dục sức khỏe cũng không kế thừa: lần trước "Cần thiết" thì lần này chọn sẵn "Không cần thiết".
        Assert.Equal("notNeeded", next.Data["nurseEduFall"]!.GetValue<string>());

        Assert.NotNull(next.Inherited);
        Assert.Equal(previous.Number, next.Inherited!.Number);
        Assert.Contains("allergies", next.Inherited.Keys);
        Assert.Contains("height", next.Inherited.Keys);
        Assert.DoesNotContain("weight3MonthsAgo", next.Inherited.Keys);
        Assert.Equal(previous.Id, scene.Ctx.Store.OutpatientAssessments.Single(a => a.Id == next.Id).InheritedFromId);
    }

    [Theory]
    [InlineData(59, false)]
    [InlineData(60, true)]
    [InlineData(120, true)]
    [InlineData(121, false)]
    public async Task Can_nang_lan_truoc_thanh_can_nang_3_thang_truoc_khi_phieu_cu_cach_2_den_4_thang(int days, bool expected)
    {
        var scene = Create();
        scene.LogIn(scene.S.Kkb);
        await Completed(scene, "TN-0001");

        scene.Ctx.Clock.Advance(TimeSpan.FromDays(days));
        scene.Ctx.EncounterSource.Add(
            "BN000125", "TN-0100", Today.AddDays(days).ToDateTime(new TimeOnly(8, 0)), "Phòng khám 1", null);
        var next = await CreateFor(scene, "TN-0100");

        Assert.Equal(expected ? "55" : null, next.Data["weight3MonthsAgo"]?.GetValue<string>());
        Assert.Equal(expected, next.Inherited!.Keys.Contains("weight3MonthsAgo"));
    }

    [Theory]
    [InlineData(365, 365, true)]
    [InlineData(365, 366, false)]
    [InlineData(30, 31, false)]
    [InlineData(0, 0, false)]
    public async Task Qua_so_ngay_ke_thua_thi_chi_giu_di_ung_Co(int maxDays, int days, bool inherits)
    {
        var scene = Create();
        scene.LogIn(scene.S.Kkb);
        await Completed(scene, "TN-0001");
        Assert.True((await scene.Ctx.CreateAssessmentSettingsService().UpdateAsync(new(192, maxDays), Ct)).IsSuccess);

        scene.Ctx.Clock.Advance(TimeSpan.FromDays(days));
        scene.Ctx.EncounterSource.Add("BN000125", "TN-0100", Today.AddDays(days).ToDateTime(new TimeOnly(8, 0)), "Phòng khám 1", null);
        var next = await CreateFor(scene, "TN-0100");

        Assert.Equal("yes", next.Data["allergies"]!.GetValue<string>());
        Assert.Equal("Dị ứng thuốc X (giả lập)", next.Data["allergiesDetail"]!.GetValue<string>());
        Assert.Equal(inherits ? "yes" : "no", next.Data["barrierSensory"]!.GetValue<string>());
        Assert.Equal(inherits ? "withFamily" : null, next.Data["livingStatus"]?.GetValue<string>());
        Assert.Equal(inherits ? "160" : null, next.Data["height"]?.GetValue<string>());
        if (!inherits)
        {
            Assert.Equal(["allergies", "allergiesDetail"], next.Inherited!.Keys);
        }
    }

    [Fact]
    public async Task Qua_han_va_lan_truoc_khong_di_ung_thi_khong_ke_thua_gi()
    {
        var scene = Create();
        scene.LogIn(scene.S.Kkb);
        await Completed(scene, "TN-0001", d =>
        {
            d["allergies"] = "none";
            d.Remove("allergiesDetail");
        });
        scene.Ctx.Clock.Advance(TimeSpan.FromDays(400));
        scene.Ctx.EncounterSource.Add("BN000125", "TN-0100", Today.AddDays(400).ToDateTime(new TimeOnly(8, 0)), "Phòng khám 1", null);

        var next = await CreateFor(scene, "TN-0100");

        Assert.Null(next.Inherited);
        Assert.Null(scene.Ctx.Store.OutpatientAssessments.Single(a => a.Id == next.Id).InheritedFromId);
    }

    [Fact]
    public async Task Benh_nhi_khong_ke_thua_chieu_cao()
    {
        var scene = Create(encounters: false);
        scene.LogIn(scene.S.Kkb);
        var child = AddPatient(scene, new DateOnly(2018, 3, 2));
        var first = await CreateFor(scene, null, child);
        var data = CompleteAdult();
        foreach (var key in new[] { "pnstWeightLoss", "pnstPoorWeightGain", "pnstPoorIntake", "pnstNoticeableLoss" })
        {
            data[key] = "no";
        }

        Assert.True((await scene.Service.CompleteAsync(first.Id, new(data, DrawnSignature, false), Ct)).IsSuccess);

        var next = await CreateFor(scene, null, child);

        Assert.Null(next.Data["height"]);
        Assert.Equal("withFamily", next.Data["livingStatus"]!.GetValue<string>());
        Assert.DoesNotContain("height", next.Inherited!.Keys);
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(3651)]
    public async Task So_ngay_ke_thua_ngoai_khoang_thi_tu_choi_bo_trong_thi_giu_nguyen(int days)
    {
        var service = Create().Ctx.CreateAssessmentSettingsService();
        await service.UpdateAsync(new(192, 90), Ct);

        Assert.Contains("inheritanceDays", (await service.UpdateAsync(new(192, days), Ct)).Error!.FieldErrors!.Keys);
        Assert.Equal((180, 90), ((await service.UpdateAsync(new(180), Ct)).Value is var v) ? (v.PediatricMonths, v.InheritanceDays) : default);
    }

    [Fact]
    public async Task Phieu_nhap_khong_duoc_dung_de_ke_thua_va_het_nhac_sau_khi_hoan_tat()
    {
        var scene = Create();
        scene.LogIn(scene.S.Kkb);
        var draft = await CreateFor(scene, "TN-0001");
        await scene.Service.SaveAsync(draft.Id, new(CompleteAdult()), Ct);

        var next = await CreateFor(scene, "TN-0002");
        Assert.Null(next.Inherited);
        Assert.Equal("none", next.Data["allergies"]!.GetValue<string>());

        // Hoàn tất phiếu đầu; phiếu lập sau đó mới được điền sẵn, và hết nhắc khi chính nó hoàn tất.
        await scene.Service.CompleteAsync(draft.Id, new(null, DrawnSignature, false), Ct);
        await scene.Service.DeleteAsync(next.Id, Ct);
        var third = await CreateFor(scene, "TN-0002");
        Assert.NotNull(third.Inherited);
        var done = await scene.Service.CompleteAsync(third.Id, new(CompleteAdult(), DrawnSignature, false), Ct);
        Assert.Null(done.Value.Inherited);
    }

    // ----- In PDF -----

    [Fact]
    public async Task PDF_chi_co_o_ky_dieu_duong_va_ban_nhap_la_ban_xem_truoc()
    {
        var scene = Create();
        var nurse = scene.LogIn(scene.S.Kkb);
        var draft = await CreateFor(scene, "TN-0001");

        var preview = await scene.Service.PrintAsync(draft.Id, Ct);
        Assert.True(preview.IsSuccess);
        Assert.Equal($"{draft.Number}.pdf", preview.Value.FileName);
        var previewDocument = scene.Ctx.Pdf.Last!;
        Assert.False(previewDocument.IsFinal);
        Assert.True(previewDocument.StaffOnly);
        Assert.Null(previewDocument.HospitalConfirmation);

        await scene.Service.CompleteAsync(draft.Id, new(CompleteAdult(), DrawnSignature, false), Ct);
        Assert.True((await scene.Service.PrintAsync(draft.Id, Ct)).IsSuccess);

        var document = scene.Ctx.Pdf.Last!;
        Assert.True(document.IsFinal);
        Assert.True(document.StaffOnly);
        Assert.Null(document.PatientSignature);
        Assert.Equal(nurse.FullName, document.HospitalConfirmation!.Name);
        Assert.NotNull(document.HospitalConfirmation.ImagePng);
        Assert.Equal("QT-KNGT-BM10", document.TemplateCode);
        Assert.Equal(draft.Number, document.FormNo);
        Assert.Equal("TN-0001", document.Encounter!.Number);
        Assert.Equal(scene.S.Kkb.Name, document.DepartmentName);
        Assert.Equal(2, scene.Ctx.Store.AuditLogs.Count(a => a.Action == AuditActions.OutpatientAssessmentPrinted));
    }

    // ----- Xuất PDF ra thư mục (quyết định 142) -----

    private static AssessmentPdfExportService LogInAsExporter(Scene scene, Department department, params string[] permissions)
    {
        scene.S.LogIn(department, [Permissions.ExportsRun, .. permissions]);
        return scene.Ctx.CreateAssessmentPdfExportService();
    }

    [Fact]
    public async Task Xuat_PDF_chi_phieu_hoan_tat_cua_khoa_dat_ten_theo_quy_tac_co_watermark_va_ghi_nhat_ky()
    {
        var scene = Create();
        scene.LogIn(scene.S.Noi);
        var done = await Completed(scene, "TN-0001");
        var draft = await CreateFor(scene, "TN-0002");
        var export = LogInAsExporter(scene, scene.S.Noi, Permissions.AssessmentsRead);

        var item = Assert.Single((await export.ListAsync(new(), Ct)).Value.Items);
        Assert.Equal(
            (done.Id, "TN-0001-BN000125.pdf", "QT-KNGT-BM10", (string?)null, 0, false),
            (item.FormId, item.FileName, item.Folder, item.Problem, item.ExportCount, item.ExportOutdated));

        var file = await export.GetFileAsync(done.Id, Ct);
        Assert.True(file.IsSuccess, file.Error?.Message);
        Assert.Equal("TN-0001-BN000125.pdf", file.Value.FileName);
        Assert.True(scene.Ctx.Pdf.Last!.IsFinal);
        // Mã trong file trùng mã của danh sách: giao diện nhận ra file đã có trong thư mục.
        Assert.Equal(item.Sha256, Assert.Single(scene.Ctx.Watermarker.Applied).SourceSha256);
        Assert.Matches("^[0-9a-f]{64}$", item.Sha256);
        var audit = Assert.Single(scene.Ctx.Store.AuditLogs, a => a.Action == AuditActions.OutpatientAssessmentPdfExported);
        Assert.Contains("TN-0001-BN000125.pdf", audit.Details, StringComparison.Ordinal);

        Assert.Equal(ErrorType.BusinessRule, (await export.GetFileAsync(draft.Id, Ct)).Error!.Type);
        Assert.Equal(ErrorType.BusinessRule, (await export.MarkExportedAsync(draft.Id, new("PDF\\a.pdf"), Ct)).Error!.Type);
    }

    [Fact]
    public async Task Xuat_PDF_can_quyen_xem_phieu_nhan_dinh_va_dung_khoa()
    {
        var scene = Create();
        scene.LogIn(scene.S.Noi);
        var done = await Completed(scene, "TN-0001");

        // Chỉ có quyền xuất dữ liệu: không đọc được phiếu nhận định.
        var noRead = LogInAsExporter(scene, scene.S.Noi);
        Assert.Equal(ErrorType.Forbidden, (await noRead.ListAsync(new(), Ct)).Error!.Type);
        Assert.Equal(ErrorType.Forbidden, (await noRead.GetFileAsync(done.Id, Ct)).Error!.Type);
        Assert.Equal(ErrorType.Forbidden, (await noRead.MarkExportedAsync(done.Id, new("PDF\\a.pdf"), Ct)).Error!.Type);
        Assert.Equal(ErrorType.Forbidden, (await noRead.FillPatientCodesAsync(new([done.Id]), Ct)).Error!.Type);

        var otherDepartment = LogInAsExporter(scene, scene.S.Kkb, Permissions.AssessmentsRead);
        Assert.Empty((await otherDepartment.ListAsync(new(), Ct)).Value.Items);
        Assert.Equal(ErrorType.NotFound, (await otherDepartment.GetFileAsync(done.Id, Ct)).Error!.Type);
        Assert.Equal(ErrorType.NotFound, (await otherDepartment.MarkExportedAsync(done.Id, new("PDF\\a.pdf"), Ct)).Error!.Type);

        var everywhere = LogInAsExporter(scene, scene.S.Kkb, Permissions.AssessmentsRead, Permissions.ScopeAllDepartments);
        Assert.Single((await everywhere.ListAsync(new(), Ct)).Value.Items);
        Assert.Empty((await everywhere.ListAsync(new(DepartmentId: scene.S.Kkb.Id), Ct)).Value.Items);
    }

    [Fact]
    public async Task Da_xuat_thi_roi_danh_sach_chua_xuat_ky_lai_thi_thanh_chua_xuat_voi_ma_khac()
    {
        var scene = Create();
        scene.LogIn(scene.S.Noi);
        var done = await Completed(scene, "TN-0001");
        var export = LogInAsExporter(scene, scene.S.Noi, Permissions.AssessmentsRead);
        var first = Assert.Single((await export.ListAsync(new(Exported: false), Ct)).Value.Items);

        scene.Ctx.Clock.Advance(TimeSpan.FromMinutes(1));
        Assert.Equal(ErrorType.Validation, (await export.MarkExportedAsync(done.Id, new(" "), Ct)).Error!.Type);
        Assert.True((await export.MarkExportedAsync(done.Id, new("PDF\\QT-KNGT-BM10\\TN-0001-BN000125.pdf"), Ct)).IsSuccess);

        Assert.Empty((await export.ListAsync(new(Exported: false), Ct)).Value.Items);
        var exported = Assert.Single((await export.ListAsync(new(Exported: true), Ct)).Value.Items);
        Assert.Equal((1, "PDF\\QT-KNGT-BM10\\TN-0001-BN000125.pdf", false), (exported.ExportCount, exported.LastExportedPath, exported.ExportOutdated));
        Assert.NotNull(exported.LastExportedByName);

        scene.Ctx.Clock.Advance(TimeSpan.FromMinutes(1));
        scene.LogIn(scene.S.Noi);
        Assert.True((await scene.Service.ReopenAsync(done.Id, new("Ghi nhầm cân nặng"), Ct)).IsSuccess);
        Assert.True((await scene.Service.CompleteAsync(done.Id, new(CompleteAdult(), DrawnSignature, false), Ct)).IsSuccess);
        export = LogInAsExporter(scene, scene.S.Noi, Permissions.AssessmentsRead);

        var again = Assert.Single((await export.ListAsync(new(Exported: false), Ct)).Value.Items);
        Assert.Equal((1, true), (again.ExportCount, again.ExportOutdated));
        Assert.NotEqual(first.Sha256, again.Sha256);
        Assert.Empty((await export.ListAsync(new(Exported: true), Ct)).Value.Items);
    }

    [Fact]
    public async Task Ho_so_chua_co_ma_y_te_thi_lay_ma_tu_HIS_theo_luot_cua_phieu_nhan_dinh()
    {
        var scene = Create();
        var patient = Patient.Create(
            new PatientDetails(
                "Hoàng Văn Chưa Mã (giả lập)", new DateOnly(1990, 3, 4), Gender.Male, "036090000142", null, null, "Số 12 Đường Thử Nghiệm",
                null, null, "Kinh", null, "Việt Nam", null, null),
            scene.Ctx.Clock.UtcNow);
        scene.Ctx.Store.Patients.Add(patient);
        scene.Ctx.EncounterSource.ByPatientKey["036090000142"] =
            [new("TN-0142", Today.ToDateTime(new TimeOnly(9, 15)), null, null, PatientCode: "BN000142")];
        scene.LogIn(scene.S.Noi);
        var created = await CreateFor(scene, "TN-0142", patient);
        Assert.True((await scene.Service.CompleteAsync(created.Id, new(CompleteAdult(), DrawnSignature, false), Ct)).IsSuccess);
        var export = LogInAsExporter(scene, scene.S.Noi, Permissions.AssessmentsRead);

        var before = Assert.Single((await export.ListAsync(new(), Ct)).Value.Items);
        Assert.Equal(((string?)null, true), (before.FileName, before.CanFillPatientCode));
        var filled = await export.FillPatientCodesAsync(new([created.Id]), Ct);

        Assert.True(filled.IsSuccess, filled.Error?.Message);
        Assert.Equal((1, 0), (filled.Value.Updated, filled.Value.Problems.Count));
        Assert.Equal("TN-0142-BN000142.pdf", Assert.Single((await export.ListAsync(new(), Ct)).Value.Items).FileName);
    }
}
