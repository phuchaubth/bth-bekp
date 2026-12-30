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

/// <summary>Thứ tự thời gian các phiếu ngoại trú (quyết định 185). Bây giờ là 15:00 ngày 11/11/2026, dữ liệu giả lập.</summary>
public sealed class SigningOrderTests
{
    private const string Reason = "Người bệnh cấp cứu, làm phiếu sau";
    private static readonly CancellationToken Ct = CancellationToken.None;
    private static readonly DateOnly Today = new(2026, 11, 11);
    private static readonly string SignaturePng = Convert.ToBase64String(TestPng.Signature());

    private readonly ConsentScenario _s = ConsentScenario.Create();

    private AppTestContext Ctx => _s.Ctx;

    private OutpatientAssessmentService Assessments => Ctx.CreateOutpatientAssessmentService();

    private async Task Rules(bool registration = false, bool nurse = false, bool doctor = false) =>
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

    private Task<Shared.Result<ConsentFormDetailDto>> CompleteAsync(Guid formId, string encounterNo) =>
        _s.Signing.CompleteAsync(formId, new(SignaturePng, EncounterNo: encounterNo, EncounterDate: Today), Ct);

    [Fact]
    public async Task Nguoi_benh_ky_phieu_dang_ky_sau_gio_tiep_nhan_thi_phai_duyet_va_gio_ky_cua_nguoi_benh_giu_nguyen()
    {
        Ctx.TurnOnEncounters();
        Encounter("TN-TRUOC", 14, 30);
        Encounter("TN-SAU", 15, 5);
        await Rules(registration: true);
        var (formId, staff) = await SignedRegistrationAsync();
        var signedAt = Ctx.Clock.UtcNow.AddMinutes(-10);

        var blocked = await CompleteAsync(formId, "TN-TRUOC");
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
    [InlineData(true, 15, 5)]
    [InlineData(true, 15, 0)]
    [InlineData(true, 0, 0)]
    [InlineData(false, 14, 30)]
    public async Task Ky_truoc_gio_tiep_nhan_hoac_khong_ap_dung_thi_hoan_tat_binh_thuong(bool on, int hour, int minute)
    {
        Ctx.TurnOnEncounters();
        Encounter("TN-0001", hour, minute);
        await Rules(registration: on);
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

    private Task<string?> IssueAsync(Guid id) => Ctx.CreateSigningOrderRules().AssessmentAsync(Ctx.Store.OutpatientAssessments.Single(a => a.Id == id), Ct);

    [Fact]
    public async Task Dieu_duong_ky_sau_gio_kham_thi_phai_duoc_duyet_va_man_hinh_bao_truoc()
    {
        Ctx.TurnOnEncounters();
        Encounter("TN-0001", 14, 0);
        await Rules(nurse: true);
        var nurse = LogIn(SystemRoles.Nurse, Permissions.AssessmentsRecord);
        var id = await AssessmentAsync(OutpatientAssessmentKind.Nurse);
        Ctx.Examinations.Started["TN-0001"] = Today.ToDateTime(new TimeOnly(15, 20));
        Ctx.Clock.Advance(TimeSpan.FromMinutes(20));
        var atTheMinute = await IssueAsync(id);
        Ctx.Clock.Advance(TimeSpan.FromMinutes(10));

        var view = await Ctx.CreateSigningTimeService().GetForSubjectAsync(SigningTimeSubject.Assessment, id, Ct);
        var blocked = await Assessments.CompleteAsync(id, new(NurseAnswers(), SignaturePng, false), Ct);
        var request = await Ctx.CreateSigningTimeService().CreateAsync(
            new(SigningTimeSubject.Assessment, id, Ctx.Clock.UtcNow.AddMinutes(-15), Reason), Ct);
        await ApproveAsync(request.Value.Id);
        LogInAgain(nurse, SystemRoles.Nurse, Permissions.AssessmentsRecord);
        var done = await Assessments.CompleteAsync(id, new(NurseAnswers(), SignaturePng, false), Ct);

        Assert.Null(atTheMinute);
        Assert.Contains("bắt đầu khám lúc 15:20 11/11/2026", view.Value.OrderIssue, StringComparison.Ordinal);
        Assert.Equal("signing_times.out_of_order", blocked.Error!.Code);
        Assert.True(done.IsSuccess, done.Error?.Message);
    }

    [Fact]
    public async Task Dieu_duong_chua_ky_ma_bac_si_da_ky_thi_phai_duoc_duyet()
    {
        Ctx.TurnOnEncounters();
        Encounter("TN-0001", 14, 0);
        await Rules(nurse: true);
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

        await Rules(registration: true, nurse: true);
        var off = await IssueAsync(id);
        await Rules(doctor: true);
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
        await Rules(registration: true, doctor: true);

        var saved = await Ctx.CreateSigningTimeSettingsService().UpdateAsync(new(30, 0), Ct);

        Assert.Equal((30, true, false, true),
            (saved.Value.LimitMinutes, saved.Value.RegistrationBeforeReception, saved.Value.NurseBeforeExamination, saved.Value.DoctorBeforeExamination));
    }
}
