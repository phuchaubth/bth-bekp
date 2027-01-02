using System.Text.Json.Nodes;
using Consent.Application.ConsentForms;
using Consent.Application.ConsentTemplates;
using Consent.Application.Emr;
using Consent.Application.Reports;
using Consent.Application.SigningTimes;
using Consent.Application.Tests.Fakes;
using Consent.Domain.Authorization;
using Consent.Domain.ConsentForms;
using Consent.Domain.ConsentTemplates;
using Consent.Domain.Departments;
using Consent.Domain.Emr;
using Consent.Domain.Identity;
using Consent.Domain.Settings;

namespace Consent.Application.Tests;

/// <summary>
/// Giấy cam kết nhập viện nội trú của Khoa Cấp cứu (mẫu 40-BV2, quyết định 202): người bệnh ký trước, nhân viên ký sau và gắn lượt tiếp
/// nhận như phiếu của Khoa Khám bệnh; danh sách, số liệu tổng quan và menu tách khỏi phiếu ngoại trú.
/// </summary>
public sealed class InpatientFormTests
{
    private static readonly string SignaturePng = Convert.ToBase64String(TestPng.Signature());

    /// <summary>Hôm nay theo giờ bệnh viện (đồng hồ giả lập: 08:00 UTC ngày 11/11/2026).</summary>
    private static readonly DateOnly Today = new(2026, 11, 11);

    private static readonly CancellationToken Ct = CancellationToken.None;

    private static JsonObject InpatientData() => new()
    {
        ["ethnicity"] = "Kinh",
        ["nationality"] = "vietnam",
        ["religion"] = "none",
        ["educationLevel"] = "12/12",
        ["occupation"] = "Nhân viên văn phòng",
        ["permanentAddress"] = "Số 9 Đường Thử Nghiệm, Phường Mẫu",
        ["contactPhone"] = "0900000125",
        ["submittedId"] = "yes",
    };

    private static (ConsentScenario Scenario, Department Emergency, ConsentTemplate Template) Create()
    {
        var s = ConsentScenario.Create();
        var emergency = s.Ctx.AddDepartment("CC", "Khoa Cấp cứu");
        var template = s.AddHospitalTemplate(DefaultConsentTemplates.InpatientAdmissionCode);
        template.Update(template.Name, template.HospitalSignerRoleCode, emergency.Id, isActive: true, s.Ctx.Clock.UtcNow);
        return (s, emergency, template);
    }

    /// <summary>Điều dưỡng đang đăng nhập lập và trình ký giấy cam kết cho người bệnh của kịch bản.</summary>
    private static async Task<Guid> SubmittedAsync(ConsentScenario s, ConsentTemplate template)
    {
        var form = (await s.Service.CreateAsync(new(s.Patient.Id, template.Id, null), Ct)).Value;
        Assert.True((await s.Service.UpdateAsync(form.Id, new(InpatientData(), ConsentSignerKind.Patient, null), Ct)).IsSuccess);
        Assert.True((await s.Service.SubmitAsync(form.Id, Ct)).IsSuccess);
        return form.Id;
    }

    private static async Task PatientSignsAsync(ConsentScenario s, Guid formId)
    {
        Assert.True((await s.Signing.StartSigningAsync(formId, Ct)).IsSuccess);
        var staffLogsInAgain = s.UseSigningToken();
        // Mẫu không hỏi đồng ý hay không đồng ý (chữ ký là lời cam kết ở phần IV), người bệnh không phải chọn gì khi ký (quyết định 204).
        var signed = await s.Signing.SignAsPatientAsync(formId, new(null, SignaturePng, "Tôi đã nghe, hiểu và đồng ý"), Ct);
        staffLogsInAgain();
        Assert.True(signed.IsSuccess, signed.Error?.Message);
    }

    [Fact]
    public async Task ThePatientSignsFirst_ThenTheNurseSignsAndPicksTheEncounter()
    {
        var (s, emergency, template) = Create();
        s.Ctx.TurnOnEncounters();
        s.Ctx.EncounterSource.Add(
            "BN000125", "TN-0202", Today.ToDateTime(new TimeOnly(10, 45)), "Khoa Cấp cứu", "Trần Tiếp Đón (giả lập)");
        // Người bệnh cấp cứu tiếp nhận (10:45) rồi mới ký (15:00): quy định "phiếu đăng ký ký trước giờ tiếp nhận" không áp dụng cho giấy này.
        Assert.True((await s.Ctx.CreateSigningTimeSettingsService().UpdateAsync(new(0, 0, SigningOrderMode.Block), Ct)).IsSuccess);
        s.LogIn(emergency);
        var formId = await SubmittedAsync(s, template);

        var tooEarly = await s.Signing.CompleteAsync(formId, new(SignaturePng, EncounterNo: "TN-0202", EncounterDate: Today), Ct);
        await PatientSignsAsync(s, formId);
        var waiting = s.Ctx.Store.ConsentForms.Single(f => f.Id == formId);
        var stage = (waiting.Status, waiting.PatientSignature is not null, waiting.HospitalSignature is not null);
        var withoutEncounter = await s.Signing.CompleteAsync(formId, new(SignaturePng), Ct);
        s.LogInAs(emergency, SystemRoles.Receptionist);
        var otherRole = await s.Signing.CompleteAsync(formId, new(SignaturePng, EncounterNo: "TN-0202", EncounterDate: Today), Ct);
        s.LogIn(emergency);
        var completed = await s.Signing.CompleteAsync(formId, new(SignaturePng, EncounterNo: "TN-0202", EncounterDate: Today), Ct);

        Assert.False(tooEarly.IsSuccess);
        Assert.Equal((ConsentFormStatus.PendingSignature, true, false), stage);
        Assert.True(withoutEncounter.Error!.FieldErrors!.ContainsKey("encounterNo"));
        Assert.False(otherRole.IsSuccess);
        Assert.True(completed.IsSuccess, completed.Error?.Message);
        Assert.Equal((ConsentFormStatus.Completed, "TN-0202"), (completed.Value.Status, completed.Value.Encounter!.EncounterNo));
        var printed = s.Ctx.Pdf.Last!;
        Assert.True(printed.IsFinal);
        Assert.Equal(("Khoa Cấp cứu", "TN-0202"), (printed.DepartmentName, printed.Encounter!.Number));
        Assert.NotNull(printed.PatientSignature);
        Assert.NotNull(printed.HospitalConfirmation);
    }

    /// <summary>
    /// Nơi lưu chọn từ trước quyết định 205 nằm ở cây ngoại trú: phiếu không được gửi vào đó, phải chọn lại ở cây nội trú.
    /// </summary>
    [Fact]
    public async Task OnHis_TheAdmissionFormGoesIntoTheInpatientRecord_NeverIntoTheOutpatientTree()
    {
        var (s, emergency, template) = Create();
        s.Ctx.TurnOnEncounters();
        s.Ctx.EncounterSource.Add(
            "BN000125", "TN-0202", Today.ToDateTime(new TimeOnly(10, 45)), "Khoa Cấp cứu", "Trần Tiếp Đón (giả lập)");
        s.Ctx.Store.SystemSettings.Add(SystemSetting.Create(SettingKeys.EmrSendEnabled, "true", s.Ctx.Clock.UtcNow));
        s.LogIn(emergency);
        var formId = await SubmittedAsync(s, template);
        await PatientSignsAsync(s, formId);
        Assert.True((await s.Signing.CompleteAsync(formId, new(SignaturePng, EncounterNo: "TN-0202", EncounterDate: Today), Ct)).IsSuccess);
        var place = EmrFilingPlace.Create(
            EmrTarget.Test, EmrFormKind.ConsentForm, template.Code, new("14", "DEMO", "Giấy cam kết (giả lập)"),
            new("43", "Hồ sơ ngoại trú (giả lập)", "PK", Inpatient: false), s.Ctx.Clock.UtcNow);
        s.Ctx.Store.EmrFilingPlaces.Add(place);
        var sender = s.LogIn(emergency, Permissions.EmrSend);
        s.Ctx.Store.HisAccountLinks.Add(HisAccountLink.Create(EmrTarget.Test, sender.Id, "701", null, s.Ctx.Clock.UtcNow));
        var service = s.Ctx.CreateEmrFilingService();
        SendEmrFormsRequest request = new([new(EmrFormKind.ConsentForm, formId)]);

        var listed = Assert.Single((await service.ListAsync(new(), Ct)).Value.Items);
        var refused = Assert.Single((await service.SendAsync(request, Ct)).Value.Items);
        var askedHis = s.Ctx.Emr.Lookups.Count;
        place.Change(new("14", "DEMO", "Giấy cam kết (giả lập)"), new("42", "Bệnh án nội trú (giả lập)", "HS", Inpatient: true), s.Ctx.Clock.UtcNow);
        var sent = Assert.Single((await service.SendAsync(request, Ct)).Value.Items);

        const string note = "Mẫu phiếu này phải nằm ở cây nội trú, cần chọn lại nơi lưu (Mẫu phiếu → Nơi lưu trên HIS).";
        Assert.Equal((EmrFormState.NotReady, note), (listed.State, listed.Note));
        Assert.Equal((EmrSendOutcome.NotReady, note, 0), (refused.Outcome, refused.Message, askedHis));
        Assert.Equal(EmrSendOutcome.Sent, sent.Outcome);
        var attachment = Assert.Single(s.Ctx.Emr.Attachments);
        Assert.Equal(("301", "42", "TN-0202"), (attachment.InpatientId, attachment.FolderId, attachment.EncounterNo));
    }

    [Fact]
    public async Task TheListAndTheOverview_KeepTheAdmissionFormApartFromTheOtherForms()
    {
        var (s, emergency, template) = Create();
        s.LogIn(emergency);
        var draft = (await s.Service.CreateAsync(new(s.Patient.Id, template.Id, null), Ct)).Value.Id;
        var waiting = await SubmittedAsync(s, template);
        await PatientSignsAsync(s, waiting);
        var done = await SubmittedAsync(s, template);
        await PatientSignsAsync(s, done);
        Assert.True((await s.Signing.CompleteAsync(done, new(SignaturePng), Ct)).IsSuccess);
        var other = (await s.Service.CreateAsync(new(s.Patient.Id, s.Tn01.Id, null), Ct)).Value.Id;

        var all = await s.Service.SearchAsync(new(), Ct);
        var inpatient = await s.Service.SearchAsync(new(Inpatient: true), Ct);
        var others = await s.Service.SearchAsync(new(Inpatient: false), Ct);
        var dashboard = s.Ctx.CreateDashboardService();
        var outpatientCounts = await dashboard.GetAsync(Ct);
        var inpatientCounts = await dashboard.GetInpatientAsync(Ct);

        Assert.Equal(4, all.TotalCount);
        Assert.Equal(new[] { draft, waiting, done }.Order(), inpatient.Items.Select(f => f.Id).Order());
        Assert.Equal(other, Assert.Single(others.Items).Id);
        Assert.Equal(new DashboardFormCounts(Drafts: 1, PendingSignature: 1, CompletedToday: 1, RevokedLast30Days: 0), inpatientCounts);
        Assert.Equal(
            (1, 0, 0, 0),
            (outpatientCounts.Drafts, outpatientCounts.PendingSignature, outpatientCounts.CompletedToday, outpatientCounts.RevokedLast30Days));
        // Việc chờ tôi và biểu đồ là của mọi phiếu: giấy cam kết đang chờ điều dưỡng ký vẫn hiện ở đây.
        Assert.Equal(waiting, Assert.Single(outpatientCounts.AwaitingMyConfirmation.Items).Id);
        Assert.Equal(3, outpatientCounts.MyOpenForms.Total);
        Assert.Equal(4, outpatientCounts.Last14Days[^1].Created);

        // Điều dưỡng khoa khác không thấy giấy cam kết của Khoa Cấp cứu.
        s.LogIn(s.Noi);
        Assert.Equal(0, (await s.Service.SearchAsync(new(Inpatient: true), Ct)).TotalCount);
        Assert.Equal(new DashboardFormCounts(0, 0, 0, 0), await s.Ctx.CreateDashboardService().GetInpatientAsync(Ct));
    }

    [Fact]
    public async Task TheMenuIsShown_ToTheDepartmentOfTheTemplate_OnceItHasBeenPublished()
    {
        var s = ConsentScenario.Create();
        var emergency = s.Ctx.AddDepartment("CC", "Khoa Cấp cứu");
        var source = DefaultConsentTemplates.All.Single(t => t.Code == DefaultConsentTemplates.InpatientAdmissionCode);
        var template = ConsentTemplate.Create(
            source.Code, source.Name, source.HospitalSignerRoleCode, emergency.Id, source.ContentJson, s.Ctx.Clock.UtcNow);

        async Task<bool> ShownToAsync(Department department, params string[] permissions)
        {
            s.LogIn(department, permissions);
            return await s.Service.UsesInpatientFormsAsync(Ct);
        }

        Assert.False(await ShownToAsync(emergency));
        s.Ctx.Store.ConsentTemplates.Add(template);
        // Mới khởi tạo, còn là bản nháp: chưa hiện.
        Assert.False(await ShownToAsync(emergency, Permissions.ScopeAllDepartments));

        template.Publish(1, s.Ctx.Clock.UtcNow);
        Assert.True(await ShownToAsync(emergency));
        Assert.False(await ShownToAsync(s.Noi));
        Assert.True(await ShownToAsync(s.Noi, Permissions.ScopeAllDepartments));
        // Quyết định 41: Khoa Cấp cứu là một trong các khoa khác của người dùng.
        s.LogIn(s.Noi);
        s.Ctx.CurrentUser.AdditionalDepartmentIds.Add(emergency.Id);
        Assert.True(await s.Service.UsesInpatientFormsAsync(Ct));
        // Không có quyền xem phiếu.
        s.Ctx.CurrentUser.Permissions.Remove(Permissions.ConsentsRead);
        Assert.False(await s.Service.UsesInpatientFormsAsync(Ct));

        // Mẫu toàn viện: mọi khoa. Ngừng dùng rồi vẫn hiện để xem các giấy đã ký.
        template.Update(template.Name, template.HospitalSignerRoleCode, null, isActive: true, s.Ctx.Clock.UtcNow);
        Assert.True(await ShownToAsync(s.Noi));
        template.Retire(1, s.Ctx.Clock.UtcNow);
        template.Update(template.Name, template.HospitalSignerRoleCode, null, isActive: false, s.Ctx.Clock.UtcNow);
        Assert.True(await ShownToAsync(s.Noi));
    }

    [Fact]
    public async Task TheMenuIsAlsoShown_ToWhoeverStillHasAdmissionFormsToFind()
    {
        // Nhân viên Khoa Nội lập giấy cho Khoa Cấp cứu (quyết định 19: chọn "Khoa của phiếu" là khoa khác, vẫn thấy phiếu mình lập).
        var (s, emergency, template) = Create();
        s.LogIn(s.Noi);
        Assert.False(await s.Service.UsesInpatientFormsAsync(Ct));
        var created = (await s.Service.CreateAsync(new(s.Patient.Id, template.Id, emergency.Id), Ct)).Value;
        Assert.True(await s.Service.UsesInpatientFormsAsync(Ct));
        Assert.Equal(created.Id, Assert.Single((await s.Service.SearchAsync(new(Inpatient: true), Ct)).Items).Id);

        // Đồng nghiệp cùng Khoa Nội không lập giấy nào: không thấy giấy, không hiện menu. Có phiếu khác để xem cũng vậy.
        s.LogIn(s.Noi);
        Assert.False(await s.Service.UsesInpatientFormsAsync(Ct));
        Assert.True((await s.Service.CreateAsync(new(s.Patient.Id, s.Tn01.Id, null), Ct)).IsSuccess);
        Assert.False(await s.Service.UsesInpatientFormsAsync(Ct));

        // Mẫu đang dùng toàn viện thì Khoa Nội lập một giấy cho khoa mình; sau đó mẫu chuyển về Khoa Cấp cứu.
        template.Update(template.Name, template.HospitalSignerRoleCode, null, isActive: true, s.Ctx.Clock.UtcNow);
        Assert.True((await s.Service.CreateAsync(new(s.Patient.Id, template.Id, null), Ct)).IsSuccess);
        template.Update(template.Name, template.HospitalSignerRoleCode, emergency.Id, isActive: true, s.Ctx.Clock.UtcNow);
        s.LogIn(s.Noi);
        Assert.True(await s.Service.UsesInpatientFormsAsync(Ct));

        // Không có quyền xem phiếu thì không hiện.
        s.Ctx.CurrentUser.Permissions.Remove(Permissions.ConsentsRead);
        Assert.False(await s.Service.UsesInpatientFormsAsync(Ct));
    }
}
