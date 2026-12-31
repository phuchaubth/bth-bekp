using System.Text.Json.Nodes;
using Consent.Application.Abstractions;
using Consent.Application.Emr;
using Consent.Application.OutpatientAssessments;
using Consent.Domain.Authorization;
using Consent.Domain.ConsentForms;
using Consent.Domain.Departments;
using Consent.Domain.Emr;
using Consent.Domain.Identity;
using Consent.Domain.OutpatientAssessments;
using Consent.Domain.Settings;
using Consent.Shared;

namespace Consent.Application.Tests.Fakes;

/// <summary>Bối cảnh chung của các test đẩy PDF phiếu đã ký lên HIS (quyết định 196, 206). HIS, người bệnh, tài khoản đều giả lập.</summary>
internal static class EmrScenario
{
    public const string Statement = "Tôi đã nghe, hiểu và đồng ý";
    public const string AssessmentCode = OutpatientAssessmentDefinitions.Code;

    public static readonly string SignaturePng = Convert.ToBase64String(TestPng.Signature());

    /// <summary>Hôm nay theo giờ bệnh viện (đồng hồ giả lập: 08:00 UTC ngày 11/11/2026).</summary>
    public static readonly DateOnly Today = new(2026, 11, 11);

    public static readonly CancellationToken Ct = CancellationToken.None;

    /// <summary>
    /// Người bệnh BN000125 có lượt TN-0001 hôm nay; công tắc đã bật; mẫu CK-01 và phiếu nhận định điều dưỡng đã chọn nơi lưu.
    /// </summary>
    public static ConsentScenario Scenario(bool enabled = true, bool places = true)
    {
        var s = ConsentScenario.Create();
        s.Ctx.TurnOnEncounters();
        s.Ctx.EncounterSource.Add("BN000125", "TN-0001", Today.ToDateTime(new TimeOnly(7, 30)), "Phòng khám 1", "Nguyễn Tiếp Đón (giả lập)");
        if (enabled)
        {
            s.Ctx.Store.SystemSettings.Add(SystemSetting.Create(SettingKeys.EmrSendEnabled, "true", s.Ctx.Clock.UtcNow));
        }

        if (places)
        {
            AddPlace(s, EmrFormKind.ConsentForm, "CK-01");
            AddPlace(s, EmrFormKind.Assessment, AssessmentCode);
        }

        return s;
    }

    public static void AddPlace(ConsentScenario s, EmrFormKind kind, string code, EmrTarget target = EmrTarget.Test) =>
        s.Ctx.Store.EmrFilingPlaces.Add(EmrFilingPlace.Create(
            target, kind, code, new("14", "DEMO", "Phiếu mẫu (giả lập)"), new("43", "Hồ sơ ngoại trú (giả lập)", "PK", false), s.Ctx.Clock.UtcNow));

    /// <summary>Chuyển nơi lưu của mẫu CK-01 sang cây bệnh án nội trú.</summary>
    public static void MoveCk01ToTheInpatientTree(ConsentScenario s) =>
        s.Ctx.Store.EmrFilingPlaces.Single(p => p.TemplateCode == "CK-01").Change(
            new("14", "DEMO", "Phiếu mẫu (giả lập)"), new("42", "Bệnh án nội trú (giả lập)", "HS", true), s.Ctx.Clock.UtcNow);

    /// <summary>Tiếp đón khoa Khám bệnh lập, cho ký và xác nhận một phiếu CK-01.</summary>
    public static async Task<ConsentForm> CompletedConsent(ConsentScenario s, string? encounterNo = "TN-0001")
    {
        s.LogInAs(s.Kkb, SystemRoles.Receptionist);
        var form = (await s.Service.CreateAsync(new(s.Patient.Id, s.Ck01.Id, null), Ct)).Value;
        Assert.True((await s.Service.UpdateAsync(form.Id, new(ConsentScenario.CompleteCk01(), ConsentSignerKind.Patient, null), Ct)).IsSuccess);
        Assert.True((await s.Service.SubmitAsync(form.Id, Ct)).IsSuccess);
        Assert.True((await s.Signing.StartSigningAsync(form.Id, Ct)).IsSuccess);
        var staffLogsInAgain = s.UseSigningToken();
        Assert.True((await s.Signing.SignAsPatientAsync(form.Id, new(ConsentDecision.Agreed, SignaturePng, Statement), Ct)).IsSuccess);
        staffLogsInAgain();
        if (encounterNo is null)
        {
            s.Ctx.Store.SystemSettings.RemoveAll(x => x.Key == SettingKeys.EncountersEnabled);
        }

        var completed = await s.Signing.CompleteAsync(
            form.Id, new(SignaturePng, EncounterNo: encounterNo, EncounterDate: encounterNo is null ? null : Today), Ct);
        Assert.True(completed.IsSuccess, completed.Error?.Message);
        return s.Ctx.Store.ConsentForms.Single(f => f.Id == form.Id);
    }

    /// <summary>Phiếu nhận định điều dưỡng đã ký hoàn tất cho lượt TN-0001 (nội dung không quan trọng với việc gửi).</summary>
    public static async Task<OutpatientAssessment> CompletedAssessment(ConsentScenario s)
    {
        LogInAsNurse(s);
        var service = s.Ctx.CreateOutpatientAssessmentService();
        var created = await service.CreateAsync(new(s.Patient.Id, null, "TN-0001", null, null), Ct);
        Assert.True(created.IsSuccess, created.Error?.Message);
        var done = await service.CompleteAsync(created.Value.Id, new(AdultAnswers(), SignaturePng, false), Ct);
        Assert.True(done.IsSuccess, done.Error?.Message + string.Join("; ", done.Error?.FieldErrors?.Keys ?? []));
        return s.Ctx.Store.OutpatientAssessments.Single(a => a.Id == created.Value.Id);
    }

    public static JsonObject AdultAnswers() => new()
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
        ["barrierSensory"] = "no",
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

    public static User LogInAsNurse(ConsentScenario s) =>
        s.LogIn(s.Kkb, [.. SystemRoles.Defaults.Single(r => r.Code == SystemRoles.Nurse).Permissions]);

    /// <summary>Đăng nhập người có quyền đẩy lên HIS, đã liên kết tài khoản HIS (mã nhân viên 701).</summary>
    public static User LogInAsSender(ConsentScenario s, Department? department = null, bool linked = true)
    {
        var user = s.LogIn(department ?? s.Kkb, Permissions.EmrSend, Permissions.AssessmentsRead);
        if (linked)
        {
            s.Ctx.Store.HisAccountLinks.Add(HisAccountLink.Create(EmrTarget.Test, user.Id, "701", "Nhân viên mẫu (giả lập)", s.Ctx.Clock.UtcNow));
        }

        return user;
    }

    /// <summary>Đăng nhập người quản lý mẫu phiếu (không có quyền đẩy lên HIS), mặc định đã xác thực với HIS.</summary>
    public static User LogInAsTemplateManager(ConsentScenario s, EmrTarget? linkedTo = EmrTarget.Test)
    {
        var user = s.LogIn(s.Kkb, Permissions.TemplatesManage);
        if (linkedTo is { } target)
        {
            s.Ctx.Store.HisAccountLinks.Add(HisAccountLink.Create(target, user.Id, "702", null, s.Ctx.Clock.UtcNow));
        }

        return user;
    }

    public static Task<Result<EmrSendResultDto>> Send(ConsentScenario s, params EmrFormKey[] keys) =>
        s.Ctx.CreateEmrFilingService().SendAsync(new(keys), Ct);

    public static EmrFormKey KeyOf(ConsentForm form) => new(EmrFormKind.ConsentForm, form.Id);

    public static EmrFormKey KeyOf(OutpatientAssessment assessment) => new(EmrFormKind.Assessment, assessment.Id);

    public static async Task<EmrFormDto> OnlyItem(ConsentScenario s) =>
        Assert.Single((await s.Ctx.CreateEmrFilingService().ListAsync(new(), Ct)).Value.Items);

    // ----- Tự gửi (quyết định 206) -----

    /// <summary>
    /// Như <see cref="Scenario"/>, thêm: đang tự gửi phiếu ký từ <paramref name="startsInMinutes"/> phút nữa, chờ 15 phút sau khi ký; HIS chưa có file nào
    /// cùng loại ở lượt tiếp nhận.
    /// </summary>
    public static ConsentScenario Automatic(int startsInMinutes = 0)
    {
        var s = Scenario();
        s.Ctx.Store.SystemSettings.Add(
            SystemSetting.Create(SettingKeys.EmrAutoEnabled, nameof(EmrTarget.Test), s.Ctx.Clock.UtcNow.AddMinutes(startsInMinutes)));
        s.Ctx.Emr.Record = s.Ctx.Emr.Record with { ExistingDocuments = 0 };
        return s;
    }

    public static void Set(ConsentScenario s, string key, string value)
    {
        if (s.Ctx.Store.SystemSettings.Find(x => x.Key == key) is { } existing)
        {
            existing.Update(value, s.Ctx.Clock.UtcNow);
        }
        else
        {
            s.Ctx.Store.SystemSettings.Add(SystemSetting.Create(key, value, s.Ctx.Clock.UtcNow));
        }
    }

    public static void LinkSigner(ConsentScenario s, Guid? signerId, string employeeId = "711") =>
        s.Ctx.Store.HisAccountLinks.Add(HisAccountLink.Create(EmrTarget.Test, signerId!.Value, employeeId, null, s.Ctx.Clock.UtcNow));

    /// <summary>Các phiếu CK-01 đã hoàn tất, người ký đều đã liên kết tài khoản HIS.</summary>
    public static async Task<List<ConsentForm>> LinkedConsents(ConsentScenario s, int count)
    {
        var forms = new List<ConsentForm>();
        for (var i = 0; i < count; i++)
        {
            forms.Add(await CompletedConsent(s));
            LinkSigner(s, forms[i].HospitalSignature!.UserId);
        }

        return forms;
    }

    /// <summary>Một lượt của hàng tự gửi, chạy nền như trên máy chủ: không có yêu cầu nào, không có ai đăng nhập.</summary>
    public static async Task Run(ConsentScenario s, double afterMinutes = 0)
    {
        s.Ctx.Clock.Advance(TimeSpan.FromMinutes(afterMinutes));
        s.Ctx.CurrentUser.UserId = null;
        s.Ctx.CurrentUser.UserName = null;
        s.Ctx.CurrentUser.DepartmentId = null;
        s.Ctx.CurrentUser.Roles.Clear();
        s.Ctx.CurrentUser.Permissions.Clear();
        var (address, device, trace) = (s.Ctx.Request.IpAddress, s.Ctx.Request.UserAgent, s.Ctx.Request.CorrelationId);
        (s.Ctx.Request.IpAddress, s.Ctx.Request.UserAgent, s.Ctx.Request.CorrelationId) = (null, null, null);
        try
        {
            await s.Ctx.CreateEmrQueueRunner().RunAsync(Ct);
        }
        finally
        {
            (s.Ctx.Request.IpAddress, s.Ctx.Request.UserAgent, s.Ctx.Request.CorrelationId) = (address, device, trace);
        }
    }

    /// <summary>Tiếp đón khoa Khám bệnh thu hồi phiếu.</summary>
    public static async Task Revoke(ConsentScenario s, ConsentForm form)
    {
        s.LogIn(s.Kkb, Permissions.ConsentsRevoke);
        Assert.True((await s.Signing.RevokeAsync(form.Id, new("Ghi sai hình thức khám"), Ct)).IsSuccess);
    }

    /// <summary>Điều dưỡng khoa Khám bệnh mở lại phiếu nhận định.</summary>
    public static async Task Reopen(ConsentScenario s, OutpatientAssessment assessment)
    {
        LogInAsNurse(s);
        Assert.True((await s.Ctx.CreateOutpatientAssessmentService().ReopenAsync(assessment.Id, new("Ghi nhầm cân nặng"), Ct)).IsSuccess);
    }
}
