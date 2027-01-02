using System.Text.Json.Nodes;
using Consent.Application.ConsentForms;
using Consent.Application.ConsentTemplates;
using Consent.Application.OutpatientAssessments;
using Consent.Application.SigningTimes;
using Consent.Application.Tests.Fakes;
using Consent.Domain.Authorization;
using Consent.Domain.ConsentForms;
using Consent.Domain.ConsentTemplates;
using Consent.Domain.Identity;
using Consent.Domain.OutpatientAssessments;
using Consent.Domain.SigningTimes;

namespace Consent.Application.Tests;

/// <summary>Thứ tự thời gian các phiếu ngoại trú (quyết định 185, 186). Bây giờ là 15:00 ngày 11/11/2026, dữ liệu giả lập.</summary>
public sealed class SigningOrderTests
{
    private const string Reason = "Người bệnh cấp cứu, làm phiếu sau";
    private static readonly CancellationToken Ct = CancellationToken.None;
    private static readonly DateOnly Today = new(2026, 11, 11);
    private static readonly string SignaturePng = Convert.ToBase64String(TestPng.Signature());

    private readonly ConsentScenario _s = ConsentScenario.Create();

    private AppTestContext Ctx => _s.Ctx;

    private OutpatientAssessmentService Assessments => Ctx.CreateOutpatientAssessmentService();

    private const SigningOrderMode Warn = SigningOrderMode.Warn;
    private const SigningOrderMode Block = SigningOrderMode.Block;

    private async Task Rules(SigningOrderMode registration = default, SigningOrderMode nurse = default, SigningOrderMode doctor = default) =>
        Assert.True((await Ctx.CreateSigningTimeSettingsService().UpdateAsync(new(0, 0, registration, nurse, doctor), Ct)).IsSuccess);

    private void Encounter(string number, int hour, int minute) =>
        Ctx.EncounterSource.Add("BN000125", number, Today.ToDateTime(new TimeOnly(hour, minute)), "Phòng khám 1", null);

    private User LogIn(string role, params string[] permissions) =>
        _s.LogInAs(_s.Kkb, role, [Permissions.SigningTimePropose, .. permissions]);

    private void LogInAgain(User user, string role, params string[] permissions)
    {
        LogIn(role, permissions);
        (Ctx.CurrentUser.UserId, Ctx.CurrentUser.UserName) = (user.Id, user.UserName);
    }

    private async Task ApproveAsync(Guid id)
    {
        foreach (var permission in new[] { Permissions.SigningTimeApproveDepartment, Permissions.SigningTimeApprovePlanning })
        {
            _s.LogInAs(_s.Kkb, SystemRoles.DepartmentHead);
            Ctx.CurrentUser.Permissions.Clear();
            Ctx.CurrentUser.Permissions.Add(permission);
            Assert.True((await Ctx.CreateSigningTimeService().DecideAsync(id, new(true, null), Ct)).IsSuccess);
        }
    }

    /// <summary>Phiếu đăng ký khám bệnh người bệnh vừa ký lúc 15:00.</summary>
    private async Task<(Guid FormId, User Staff)> SignedRegistrationAsync()
    {
        var template = ConsentTemplate.Create(
            DefaultConsentTemplates.OutpatientRegistrationCode, "Phiếu đăng ký khám bệnh ngoại trú", SystemRoles.Receptionist, null,
            _s.Ck01.Versions.First().ContentJson, Ctx.Clock.UtcNow);
        template.Publish(1, Ctx.Clock.UtcNow);
        Ctx.Store.ConsentTemplates.Add(template);
        var staff = LogIn(SystemRoles.Receptionist);
        var form = (await _s.Service.CreateAsync(new(_s.Patient.Id, template.Id, null), Ct)).Value;
        await _s.Service.UpdateAsync(form.Id, new(ConsentScenario.CompleteCk01(), ConsentSignerKind.Patient, null), Ct);
        Assert.True((await _s.Service.SubmitAsync(form.Id, Ct)).IsSuccess);
        Assert.True((await _s.Signing.StartSigningAsync(form.Id, Ct)).IsSuccess);
        var back = _s.UseSigningToken();
        Assert.True((await _s.Signing.SignAsPatientAsync(form.Id, new(ConsentDecision.Agreed, SignaturePng, "Tôi đã nghe, hiểu và đồng ý"), Ct)).IsSuccess);
        back();
        Ctx.Clock.Advance(TimeSpan.FromMinutes(10));
        return (form.Id, staff);
    }

    private Task<Shared.Result<ConsentFormDetailDto>> CompleteAsync(Guid formId, string encounterNo, bool accept = false) =>
        _s.Signing.CompleteAsync(formId, new(SignaturePng, EncounterNo: encounterNo, EncounterDate: Today, AcceptOutOfOrder: accept), Ct);

    [Fact]
    public async Task Nguoi_benh_ky_phieu_dang_ky_sau_gio_tiep_nhan_thi_phai_duyet_va_gio_ky_cua_nguoi_benh_giu_nguyen()
    {
        Ctx.TurnOnEncounters();
        Encounter("TN-TRUOC", 14, 30);
        Encounter("TN-SAU", 15, 5);
        await Rules(registration: Block);
        var (formId, staff) = await SignedRegistrationAsync();
        var signedAt = Ctx.Clock.UtcNow.AddMinutes(-10);

        var blocked = await CompleteAsync(formId, "TN-TRUOC", accept: true);
        var request = await Ctx.CreateSigningTimeService().CreateAsync(new(SigningTimeSubject.ConsentForm, formId, signedAt.AddMinutes(1), Reason), Ct);
        Assert.True(request.IsSuccess, request.Error?.Message);
        await ApproveAsync(request.Value.Id);
        LogInAgain(staff, SystemRoles.Receptionist);
        var done = await CompleteAsync(formId, "TN-TRUOC");

        Assert.Equal("signing_times.out_of_order", blocked.Error!.Code);
        Assert.Contains("sau giờ tiếp nhận 14:30 11/11/2026", blocked.Error.Message, StringComparison.Ordinal);
        Assert.True(done.IsSuccess, done.Error?.Message);
        var patient = done.Value.Signatures.Single(x => x.Role == ConsentSignerRole.Patient);
        Assert.Equal((signedAt, (DateTimeOffset?)null), (patient.SignedAtUtc, patient.ApprovedAtUtc));
    }

    [Theory]
    [InlineData(Block, 15, 5)]
    [InlineData(Block, 15, 0)]
    [InlineData(Block, 0, 0)]
    [InlineData(SigningOrderMode.Off, 14, 30)]
    public async Task Ky_truoc_gio_tiep_nhan_hoac_khong_ap_dung_thi_hoan_tat_binh_thuong(SigningOrderMode mode, int hour, int minute)
    {
        Ctx.TurnOnEncounters();
        Encounter("TN-0001", hour, minute);
        await Rules(registration: mode);
        var (formId, _) = await SignedRegistrationAsync();

        var done = await CompleteAsync(formId, "TN-0001");

        Assert.True(done.IsSuccess, done.Error?.Message);
    }

    private static JsonObject NurseAnswers() => new()
    {
        ["fallUnsteady"] = "no", ["fallHistory"] = "no", ["fallWorried"] = "no", ["infectionSymptoms"] = "no", ["visitReason"] = "followUp",
        ["allergies"] = "yes", ["allergiesDetail"] = "Thuốc X (giả lập)", ["mentalStatusAppropriate"] = "yes", ["barrierLanguage"] = "no", ["barrierCognitive"] = "no",
        ["barrierSensory"] = "no", ["barrierReligious"] = "no", ["barrierCultural"] = "no", ["barrierMobility"] = "no",
        ["livingStatus"] = "withFamily", ["currentPain"] = "no", ["height"] = "160", ["weight"] = "55", ["nutritionGroup"] = "adult",
        ["adultWeightLossScore"] = "below5", ["adultAcuteIllnessScore"] = "no", ["nurseEduFall"] = "notNeeded", ["nurseEduWound"] = "notNeeded",
    };

    private async Task<Guid> AssessmentAsync(OutpatientAssessmentKind kind)
    {
        var created = await Assessments.CreateAsync(new(_s.Patient.Id, null, "TN-0001", null, null, kind), Ct);
        Assert.True(created.IsSuccess, created.Error?.Message);
        return created.Value.Id;
    }

    private async Task<string?> IssueAsync(Guid id) =>
        (await Ctx.CreateSigningOrderRules().AssessmentAsync(Ctx.Store.OutpatientAssessments.Single(a => a.Id == id), Ct))?.Text;

    [Fact]
    public async Task Dieu_duong_ky_sau_gio_kham_thi_phai_duoc_duyet_va_man_hinh_bao_truoc()
    {
        Ctx.TurnOnEncounters();
        Encounter("TN-0001", 14, 0);
        await Rules(nurse: Block);
        var nurse = LogIn(SystemRoles.Nurse, Permissions.AssessmentsRecord);
        var id = await AssessmentAsync(OutpatientAssessmentKind.Nurse);
        Ctx.Examinations.Started["TN-0001"] = Today.ToDateTime(new TimeOnly(15, 20));
        Ctx.Clock.Advance(TimeSpan.FromMinutes(20));
        var atTheMinute = await IssueAsync(id);
        Ctx.Clock.Advance(TimeSpan.FromMinutes(10));

        var view = await Ctx.CreateSigningTimeService().GetForSubjectAsync(SigningTimeSubject.Assessment, id, Ct);
        var blocked = await Assessments.CompleteAsync(id, new(NurseAnswers(), SignaturePng, false, true), Ct);
        var request = await Ctx.CreateSigningTimeService().CreateAsync(
            new(SigningTimeSubject.Assessment, id, Ctx.Clock.UtcNow.AddMinutes(-15), Reason), Ct);
        await ApproveAsync(request.Value.Id);
        LogInAgain(nurse, SystemRoles.Nurse, Permissions.AssessmentsRecord);
        var done = await Assessments.CompleteAsync(id, new(NurseAnswers(), SignaturePng, false), Ct);

        Assert.Null(atTheMinute);
        Assert.Contains("bắt đầu khám lúc 15:20 11/11/2026", view.Value.OrderIssue, StringComparison.Ordinal);
        Assert.True(view.Value.OrderBlocks);
        Assert.Equal("signing_times.out_of_order", blocked.Error!.Code);
        Assert.True(done.IsSuccess, done.Error?.Message);
    }

    [Fact]
    public async Task Dieu_duong_chua_ky_ma_bac_si_da_ky_thi_phai_duoc_duyet()
    {
        Ctx.TurnOnEncounters();
        Encounter("TN-0001", 14, 0);
        await Rules(nurse: Warn);
        LogIn(SystemRoles.Nurse, Permissions.AssessmentsRecord);
        var id = await AssessmentAsync(OutpatientAssessmentKind.Nurse);
        var doctor = OutpatientAssessment.Create(
            "BS-GL-1", _s.Patient.Id, _s.Kkb.Id, 1, "{}", new ConsentEncounter("TN-0001", Ctx.Clock.UtcNow.AddHours(-1), null, null), null, null,
            Guid.NewGuid(), "BS Giả Lập", Ctx.Clock.UtcNow, OutpatientAssessmentKind.Doctor);
        Ctx.Store.OutpatientAssessments.Add(doctor);
        Ctx.Clock.Advance(TimeSpan.FromMinutes(5));
        var before = await IssueAsync(id);
        doctor.Complete("{}", "{}", 192, Guid.NewGuid(), "BS Giả Lập", "Bác sĩ", TestPng.Signature(), Ctx.Clock.UtcNow, null);
        Ctx.Clock.Advance(TimeSpan.FromMinutes(5));

        Assert.Null(before);
        Assert.Contains("BS-GL-1 lúc 15:05", await IssueAsync(id), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Moi_quy_dinh_bat_rieng_va_khong_lay_duoc_gio_kham_thi_khong_chan()
    {
        Ctx.TurnOnEncounters();
        Encounter("TN-0001", 14, 0);
        LogIn(SystemRoles.Doctor, Permissions.AssessmentsRecordDoctor);
        var id = await AssessmentAsync(OutpatientAssessmentKind.Doctor);
        Ctx.Examinations.Started["TN-0001"] = Today.ToDateTime(new TimeOnly(14, 10));

        await Rules(registration: Block, nurse: Block);
        var off = await IssueAsync(id);
        await Rules(doctor: Warn);
        var on = await IssueAsync(id);
        Ctx.Examinations.Fails = true;
        var failing = await IssueAsync(id);
        Ctx.Examinations.Fails = false;
        Ctx.Examinations.Started["TN-0001"] = Today.ToDateTime(TimeOnly.MinValue);
        var dateOnly = await IssueAsync(id);

        Assert.Null(off);
        Assert.Contains("14:10", on, StringComparison.Ordinal);
        Assert.Null(failing);
        Assert.Null(dateOnly);
    }

    [Fact]
    public async Task Bo_trong_quy_dinh_thi_giu_nguyen()
    {
        await Rules(registration: Warn, doctor: Block);

        var saved = await Ctx.CreateSigningTimeSettingsService().UpdateAsync(new(30, 0), Ct);

        Assert.Equal((30, Warn, SigningOrderMode.Off, Block),
            (saved.Value.LimitMinutes, saved.Value.RegistrationBeforeReception, saved.Value.NurseBeforeExamination, saved.Value.DoctorBeforeExamination));
    }

    [Fact]
    public async Task Gia_tri_true_cua_goi_306_van_la_phai_duyet_va_gia_tri_la_bi_tu_choi()
    {
        Ctx.Store.SystemSettings.Add(Domain.Settings.SystemSetting.Create(
            Domain.Settings.SettingKeys.SigningDoctorBeforeExamination, "true", Ctx.Clock.UtcNow));

        var settings = Ctx.CreateSigningTimeSettingsService();

        Assert.Equal(Block, (await settings.GetAsync(Ct)).DoctorBeforeExamination);
        Assert.True((await settings.UpdateAsync(new(0, 0, (SigningOrderMode)9), Ct)).IsFailure);
    }

    private Domain.Auditing.AuditLog[] Accepted =>
        [.. Ctx.Store.AuditLogs.Where(a => a.Action == Domain.Auditing.AuditActions.SigningOrderAccepted)];

    [Fact]
    public async Task Canh_bao_thi_xac_nhan_chiu_trach_nhiem_moi_ky_duoc_va_ghi_nhat_ky()
    {
        Ctx.TurnOnEncounters();
        Encounter("TN-TRUOC", 14, 30);
        await Rules(registration: Warn);
        var (formId, _) = await SignedRegistrationAsync();
        var signedAt = Ctx.Clock.UtcNow;

        var asked = await CompleteAsync(formId, "TN-TRUOC");
        var loggedBefore = Accepted.Length;
        var done = await CompleteAsync(formId, "TN-TRUOC", accept: true);

        Assert.Equal("signing_times.out_of_order_warning", asked.Error!.Code);
        Assert.Contains("sau giờ tiếp nhận 14:30 11/11/2026", asked.Error.Message, StringComparison.Ordinal);
        Assert.Equal(0, loggedBefore);
        Assert.True(done.IsSuccess, done.Error?.Message);
        Assert.Contains("14:30", Assert.Single(Accepted).Details!, StringComparison.Ordinal);
        Assert.Equal(signedAt, done.Value.Signatures.Single(x => x.Role == ConsentSignerRole.Hospital).SignedAtUtc);
    }

    [Fact]
    public async Task Phieu_nhan_dinh_canh_bao_thi_xac_nhan_la_ky_duoc()
    {
        Ctx.TurnOnEncounters();
        Encounter("TN-0001", 14, 0);
        await Rules(nurse: Warn);
        LogIn(SystemRoles.Nurse, Permissions.AssessmentsRecord);
        var id = await AssessmentAsync(OutpatientAssessmentKind.Nurse);
        Ctx.Examinations.Started["TN-0001"] = Today.ToDateTime(new TimeOnly(14, 10));

        var view = await Ctx.CreateSigningTimeService().GetForSubjectAsync(SigningTimeSubject.Assessment, id, Ct);
        var asked = await Assessments.CompleteAsync(id, new(NurseAnswers(), SignaturePng, false), Ct);
        var done = await Assessments.CompleteAsync(id, new(NurseAnswers(), SignaturePng, false, true), Ct);

        Assert.False(view.Value.OrderBlocks);
        Assert.Contains("14:10", view.Value.OrderIssue, StringComparison.Ordinal);
        Assert.Equal("signing_times.out_of_order_warning", asked.Error!.Code);
        Assert.True(done.IsSuccess, done.Error?.Message);
        Assert.Single(Accepted);
    }

    [Fact]
    public async Task Ky_ca_bo_sai_thu_tu_thi_hoi_mot_lan_truoc_khi_ky()
    {
        Ctx.TurnOnEncounters();
        Encounter("TN-TRUOC", 14, 30);
        await Rules(registration: Warn);
        var (formId, _) = await SignedRegistrationAsync();
        var bundleId = Guid.NewGuid();
        var form = Ctx.Store.ConsentForms.Single(f => f.Id == formId);
        typeof(ConsentForm).GetProperty(nameof(ConsentForm.BundleId))!.SetValue(form, bundleId);

        var asked = await _s.Signing.ConfirmBundleAsync(bundleId, new(SignaturePng, EncounterNo: "TN-TRUOC", EncounterDate: Today), Ct);
        var done = await _s.Signing.ConfirmBundleAsync(
            bundleId, new(SignaturePng, EncounterNo: "TN-TRUOC", EncounterDate: Today, AcceptOutOfOrder: true), Ct);

        Assert.Equal("signing_times.out_of_order_warning", asked.Error!.Code);
        Assert.Single(done.Value.Confirmed);
        Assert.Single(Accepted);
    }
}
