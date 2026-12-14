using System.Text;
using System.Text.Json.Nodes;
using Consent.Application.Abstractions;
using Consent.Application.ConsentForms;
using Consent.Application.Settings;
using Consent.Application.Tests.Fakes;
using Consent.Domain.Auditing;
using Consent.Domain.ConsentForms;
using Consent.Domain.Identity;
using Consent.Domain.Patients;
using Consent.Domain.Settings;

namespace Consent.Application.Tests;

/// <summary>Gắn phiếu với lượt tiếp nhận trên HIS khi phía bệnh viện ký hoàn tất (quyết định 25).</summary>
public sealed class ConsentEncounterTests
{
    private static readonly string SignaturePng = Convert.ToBase64String(TestPng.Signature());

    private const string Statement = "Tôi đã nghe, hiểu và đồng ý";

    /// <summary>Hôm nay theo giờ bệnh viện (đồng hồ giả lập: 08:00 UTC ngày 11/11/2026, tức 15:00 giờ Việt Nam).</summary>
    private static readonly DateOnly Today = new(2026, 11, 11);

    private static readonly CancellationToken Ct = CancellationToken.None;

    /// <summary>Mã y tế và số CCCD (giả lập) trong hồ sơ người bệnh của kịch bản.</summary>
    private const string PatientCode = "BN000125";

    private const string PatientCitizenId = "036188000125";

    /// <summary>Một lần tra HIS cho hôm nay theo mã y tế.</summary>
    private static (string? PatientCode, string? CitizenId, DateOnly From, DateOnly To) TodayByCode(string patientCode) =>
        (patientCode, null, Today, Today);

    /// <summary>Một lần tra HIS cho hôm nay theo số CCCD.</summary>
    private static (string? PatientCode, string? CitizenId, DateOnly From, DateOnly To) TodayByCitizenId(string citizenId) =>
        (null, citizenId, Today, Today);

    /// <summary>Một lần tra HIS cho hôm nay theo họ tên kèm năm sinh (mặc định của người bệnh trong kịch bản, quyết định 126).</summary>
    private static (string FullName, int BirthYear, DateOnly From, DateOnly To) TodayByName(
        string fullName = "Phạm Thị Dung (giả lập)", int birthYear = 1988) =>
        (fullName, birthYear, Today, Today);

    private static DateTime At(DateOnly day, int hour, int minute) => day.ToDateTime(new TimeOnly(hour, minute));

    /// <summary>Hồ sơ người bệnh giả lập chưa có mã y tế lẫn số CCCD.</summary>
    private static Patient WithoutKeys(ConsentScenario s, string fullName, DateOnly dateOfBirth)
    {
        var patient = Patient.Create(
            new PatientDetails(
                fullName, dateOfBirth, Gender.Female, null, null, null, "Số 8 Đường Thử Nghiệm", null, null, "Kinh", null, "Việt Nam", null, null),
            s.Ctx.Clock.UtcNow);
        s.Ctx.Store.Patients.Add(patient);
        return patient;
    }

    private static DateTimeOffset HospitalTime(DateOnly day, int hour, int minute) => new(At(day, hour, minute), TimeSpan.FromHours(7));

    /// <summary>Bật gắn lượt tiếp nhận; người bệnh của kịch bản (mã y tế BN000125) có hai lượt hôm nay và một lượt hôm qua.</summary>
    private static ConsentScenario Scenario()
    {
        var s = ConsentScenario.Create();
        s.Ctx.TurnOnEncounters();
        s.Ctx.EncounterSource.Add("BN000125", "TN-0001", At(Today, 7, 30), "Phòng khám 1", "Nguyễn Tiếp Đón (giả lập)");
        s.Ctx.EncounterSource.Add("BN000125", "TN-0002", At(Today, 10, 45), "Phòng khám 3", "Trần Tiếp Đón (giả lập)");
        s.Ctx.EncounterSource.Add("BN000125", "TN-0000", At(Today.AddDays(-1), 9, 0), "Khoa Cấp cứu", null);
        return s;
    }

    /// <summary>Tiếp đón lập và trình ký một phiếu CK-01; người bệnh đã ký, chờ tiếp đón xác nhận cuối.</summary>
    private static async Task<Guid> PatientSignedCk01(ConsentScenario s, Patient? patient = null)
    {
        s.LogInAs(s.Kkb, SystemRoles.Receptionist);
        var form = (await s.Service.CreateAsync(new((patient ?? s.Patient).Id, s.Ck01.Id, null), Ct)).Value;
        await s.Service.UpdateAsync(form.Id, new(ConsentScenario.CompleteCk01(), ConsentSignerKind.Patient, null), Ct);
        Assert.True((await s.Service.SubmitAsync(form.Id, Ct)).IsSuccess);
        Assert.True((await s.Signing.StartSigningAsync(form.Id, Ct)).IsSuccess);
        var staffLogsInAgain = s.UseSigningToken();
        var signed = await s.Signing.SignAsPatientAsync(form.Id, new(ConsentDecision.Agreed, SignaturePng, Statement), Ct);
        staffLogsInAgain();
        Assert.True(signed.IsSuccess, signed.Error?.Message);
        return form.Id;
    }

    /// <summary>
    /// Bộ BM02 + TUVAN-CONGTT của Khoa Khám bệnh, người bệnh đã ký một lần cho cả bộ. Tiếp đón xác nhận cuối BM02 và bước
    /// "người tư vấn" của TUVAN; điều dưỡng xác nhận cuối TUVAN.
    /// </summary>
    private static async Task<(Guid BundleId, Guid Bm02, Guid Tuvan)> PatientSignedBundle(ConsentScenario s)
    {
        var bm02Template = s.AddHospitalTemplate("QT-KNGT-BM02");
        var tuvanTemplate = s.AddHospitalTemplate("TUVAN-CONGTT", ConsentScenario.WithConsultantStep);
        s.LogInAs(s.Kkb, SystemRoles.Receptionist);
        var bundle = (await s.Service.CreateBundleAsync(new(s.Patient.Id, [bm02Template.Id, tuvanTemplate.Id], null), Ct)).Value;
        var bm02 = bundle.Forms.Single(f => f.TemplateId == bm02Template.Id).Id;
        var tuvan = bundle.Forms.Single(f => f.TemplateId == tuvanTemplate.Id).Id;
        Assert.True((await s.Service.UpdateAsync(
            bm02,
            new(new JsonObject { ["careScheme"] = "insurance", ["insuranceNumber"] = "GD4790000000125" }, ConsentSignerKind.Patient, null),
            Ct)).IsSuccess);
        Assert.True((await s.Service.UpdateAsync(tuvan, new([], ConsentSignerKind.Patient, null), Ct)).IsSuccess);
        foreach (var form in bundle.Forms)
        {
            Assert.True((await s.Service.SubmitAsync(form.Id, Ct)).IsSuccess);
        }

        Assert.True((await s.Signing.StartBundleSigningAsync(bundle.BundleId, Ct)).IsSuccess);
        var staffLogsInAgain = s.UseSigningToken();
        var signed = await s.Signing.SignBundleAsPatientAsync(
            new(SignaturePng, Statement, new Dictionary<Guid, ConsentDecision> { [tuvan] = ConsentDecision.Agreed }), Ct);
        staffLogsInAgain();
        Assert.True(signed.IsSuccess, signed.Error?.Message);
        return (bundle.BundleId, bm02, tuvan);
    }

    [Fact]
    public async Task Complete_WhenEnabled_RequiresAnEncounter_AndChangesNothingWithoutOne()
    {
        var s = Scenario();
        var formId = await PatientSignedCk01(s);

        var missing = await s.Signing.CompleteAsync(formId, new(SignaturePng), Ct);
        var noDate = await s.Signing.CompleteAsync(formId, new(SignaturePng, EncounterNo: "TN-0002"), Ct);
        var blank = await s.Signing.CompleteAsync(formId, new(SignaturePng, EncounterNo: "  ", EncounterDate: Today), Ct);

        Assert.All([missing, noDate, blank], r => Assert.True(r.Error!.FieldErrors!.ContainsKey("encounterNo")));
        Assert.Empty(s.Ctx.EncounterSource.Calls);
        var form = s.Ctx.Store.ConsentForms.Single();
        Assert.Equal(ConsentFormStatus.PendingSignature, form.Status);
        Assert.Null(form.HospitalSignature);
        Assert.Empty(s.Ctx.Documents.Files);
    }

    [Fact]
    public async Task Complete_AttachesTheChosenEncounter_AfterCheckingHis_AndPrintsItOnThePdf()
    {
        var s = Scenario();
        var formId = await PatientSignedCk01(s);

        var completed = await s.Signing.CompleteAsync(formId, new(SignaturePng, EncounterNo: " tn-0002 ", EncounterDate: Today), Ct);

        Assert.True(completed.IsSuccess, completed.Error?.Message);
        var receivedAt = HospitalTime(Today, 10, 45);
        Assert.Equal(new ConsentFormEncounterDto("TN-0002", receivedAt, "Phòng khám 3", "Trần Tiếp Đón (giả lập)"), completed.Value.Encounter);
        var form = s.Ctx.Store.ConsentForms.Single();
        Assert.Equal(ConsentFormStatus.Completed, form.Status);
        Assert.Equal(
            ("TN-0002", (DateTimeOffset?)receivedAt, "Phòng khám 3", "Trần Tiếp Đón (giả lập)"),
            (form.EncounterNo, form.EncounterReceivedAt, form.EncounterPlace, form.EncounterReceivedBy));
        Assert.Equal(TimeSpan.FromHours(7), form.EncounterReceivedAt!.Value.Offset);
        // Chân trang PDF: số tiếp nhận và người tiếp nhận để đối soát.
        var printed = s.Ctx.Pdf.Last!.Encounter!;
        Assert.Equal(("TN-0002", "Phòng khám 3", "Trần Tiếp Đón (giả lập)"), (printed.Number, printed.Place, printed.ReceivedBy));
        // Máy chủ tra lại HIS theo mã y tế của người bệnh, đúng ngày đã chọn; theo mã đã thấy lượt nên không tra thêm theo CCCD
        // hay họ tên.
        Assert.Equal(("BN000125", (string?)null, Today, Today), Assert.Single(s.Ctx.EncounterSource.Calls));
        Assert.Empty(s.Ctx.EncounterSource.NameCalls);
        var audit = Assert.Single(s.Ctx.Store.AuditLogs, a => a.Action == AuditActions.ConsentFormCompleted);
        Assert.Contains("\"encounter\":\"TN-0002\"}", audit.Details, StringComparison.Ordinal);
        // Phiếu đã hoàn tất thì vẫn hiện lượt tiếp nhận khi mở lại.
        Assert.Equal("TN-0002", (await s.Service.GetAsync(formId, Ct)).Value.Encounter!.EncounterNo);
    }

    [Fact]
    public async Task Complete_WithAnEncounterOfAnotherDayOrAnotherPatient_IsRefused()
    {
        var s = Scenario();
        s.Ctx.EncounterSource.Add("BN-KHAC", "TN-9999", At(Today, 8, 0), "Phòng khám 2", null);
        var formId = await PatientSignedCk01(s);

        // TN-0000 có thật nhưng là lượt hôm qua; TN-9999 là lượt hôm nay của người bệnh khác.
        var wrongDay = await s.Signing.CompleteAsync(formId, new(SignaturePng, EncounterNo: "TN-0000", EncounterDate: Today), Ct);
        var otherPatient = await s.Signing.CompleteAsync(formId, new(SignaturePng, EncounterNo: "TN-9999", EncounterDate: Today), Ct);

        Assert.Contains("không thuộc người bệnh này", wrongDay.Error!.FieldErrors!["encounterNo"][0], StringComparison.Ordinal);
        Assert.True(otherPatient.Error!.FieldErrors!.ContainsKey("encounterNo"));
        var form = s.Ctx.Store.ConsentForms.Single();
        Assert.Equal(ConsentFormStatus.PendingSignature, form.Status);
        Assert.Null(form.EncounterNo);
        Assert.Empty(s.Ctx.Documents.Files);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Complete_WhenHisCannotBeReached_IsRefused_AndTheFormStaysPending(bool throws)
    {
        var s = Scenario();
        var formId = await PatientSignedCk01(s);
        s.Ctx.EncounterSource.Unavailable = !throws;
        s.Ctx.EncounterSource.Throws = throws;

        var result = await s.Signing.CompleteAsync(formId, new(SignaturePng, EncounterNo: "TN-0002", EncounterDate: Today), Ct);

        Assert.Equal("consent_forms.encounters_unavailable", result.Error!.Code);
        Assert.Equal(ConsentFormStatus.PendingSignature, s.Ctx.Store.ConsentForms.Single().Status);
    }

    [Fact]
    public async Task Complete_ByStaffWhoMayNotConfirm_IsRefusedBeforeAskingHis()
    {
        var s = Scenario();
        var formId = await PatientSignedCk01(s);
        // CK-01 do tiếp đón xác nhận cuối; điều dưỡng không xác nhận được.
        s.LogInAs(s.Kkb, SystemRoles.Nurse);

        var result = await s.Signing.CompleteAsync(formId, new(SignaturePng, EncounterNo: "TN-0002", EncounterDate: Today), Ct);

        Assert.True(result.IsFailure);
        Assert.Empty(s.Ctx.EncounterSource.Calls);
    }

    [Fact]
    public async Task Complete_WhenTheHospitalHasNotEnabledIt_WorksAsBefore()
    {
        var s = ConsentScenario.Create();
        var formId = await PatientSignedCk01(s);

        var completed = await s.Signing.CompleteAsync(formId, new(SignaturePng, EncounterNo: "TN-0002", EncounterDate: Today), Ct);

        Assert.True(completed.IsSuccess, completed.Error?.Message);
        Assert.Null(completed.Value.Encounter);
        Assert.Null(s.Ctx.Store.ConsentForms.Single().EncounterNo);
        Assert.Null(s.Ctx.Pdf.Last!.Encounter);
        Assert.Empty(s.Ctx.EncounterSource.Calls);
        Assert.Equal(
            "consent_forms.encounters_disabled",
            (await s.Ctx.CreateConsentEncounterService().ListForFormAsync(formId, null, null, Ct)).Error!.Code);
    }

    [Fact]
    public async Task Complete_WhenTheApiIsConfiguredButTheAdminHasNotSwitchedItOn_NeedsNoEncounter()
    {
        var s = ConsentScenario.Create();
        s.Ctx.EncounterSource.IsEnabled = true;
        var formId = await PatientSignedCk01(s);

        var completed = await s.Signing.CompleteAsync(formId, new(SignaturePng), Ct);

        Assert.True(completed.IsSuccess, completed.Error?.Message);
        Assert.Empty(s.Ctx.EncounterSource.Calls);
        Assert.Equal(new EncounterSettingsDto(false, true, null), await s.Ctx.CreateEncounterSettingsService().GetAsync(Ct));
    }

    [Fact]
    public async Task HisDown_AdminSwitchesItOff_StaffCompleteWithoutAnEncounter_AndSwitchingBackOnRequiresItAgain()
    {
        var s = Scenario();
        var first = await PatientSignedCk01(s);
        s.Ctx.EncounterSource.Unavailable = true;
        var settings = s.Ctx.CreateEncounterSettingsService();

        // HIS lỗi: không lấy được danh sách lượt, và đang bật thì chưa chọn lượt không hoàn tất được.
        var list = await s.Ctx.CreateConsentEncounterService().ListForFormAsync(first, null, null, Ct);
        var blocked = await s.Signing.CompleteAsync(first, new(SignaturePng), Ct);
        Assert.Equal("consent_forms.encounters_unavailable", list.Error!.Code);
        Assert.True(blocked.Error!.FieldErrors!.ContainsKey("encounterNo"));

        // Quản trị tắt ở Cấu hình hệ thống: có hiệu lực ngay, nhân viên hoàn tất tiếp (phiếu không gắn lượt).
        var off = await settings.UpdateAsync(new(false), Ct);
        var completed = await s.Signing.CompleteAsync(first, new(SignaturePng), Ct);
        var listWhileOff = await s.Ctx.CreateConsentEncounterService().ListForFormAsync(first, null, null, Ct);

        Assert.False(off.Value.Enabled);
        Assert.True(completed.IsSuccess, completed.Error?.Message);
        Assert.Null(completed.Value.Encounter);
        Assert.Equal("consent_forms.encounters_disabled", listWhileOff.Error!.Code);
        // Dòng cấu hình được giữ (đổi sang false) để nhật ký có giá trị cũ/mới.
        Assert.Equal("false", s.Ctx.Store.SystemSettings.Single(x => x.Key == SettingKeys.EncountersEnabled).Value);

        // HIS ổn định, bật lại: phiếu sau lại bắt buộc chọn lượt.
        s.Ctx.EncounterSource.Unavailable = false;
        var on = await settings.UpdateAsync(new(true), Ct);
        var second = await PatientSignedCk01(s);
        var again = await s.Signing.CompleteAsync(second, new(SignaturePng), Ct);

        Assert.True(on.Value.Enabled);
        Assert.True(again.Error!.FieldErrors!.ContainsKey("encounterNo"));
    }

    [Fact]
    public async Task Settings_CanOnlyBeSwitchedOn_WhenThePatientInfoApiIsConfigured()
    {
        var s = ConsentScenario.Create();
        var settings = s.Ctx.CreateEncounterSettingsService();

        var refused = await settings.UpdateAsync(new(true), Ct);
        var offIsFine = await settings.UpdateAsync(new(false), Ct);

        Assert.Equal("settings.encounters_unavailable", refused.Error!.Code);
        Assert.Equal(new EncounterSettingsDto(false, false, null), offIsFine.Value);
        Assert.Empty(s.Ctx.Store.SystemSettings);
    }

    [Fact]
    public async Task List_DefaultsToToday_NewestFirst_WithTheFormsAlreadyAttached()
    {
        var s = Scenario();
        // Số tiếp nhận dài bất thường trên HIS không gắn được vào phiếu: không đưa lên danh sách.
        s.Ctx.EncounterSource.Add("BN000125", new string('9', ConsentEncounter.NumberMaxLength + 1), At(Today, 11, 0));
        // Nguồn có gửi kèm mã, họ tên, năm sinh trên HIS thì cũng chỉ hiện khi danh sách là gợi ý theo họ tên (quyết định 126).
        var byCode = s.Ctx.EncounterSource.ByPatientKey[PatientCode];
        byCode[0] = byCode[0] with { Patient = new ExternalEncounterPatient(PatientCode, "Phạm Thị Dung (giả lập)", 1988) };
        var first = await PatientSignedCk01(s);
        Assert.True((await s.Signing.CompleteAsync(first, new(SignaturePng, EncounterNo: "TN-0001", EncounterDate: Today), Ct)).IsSuccess);
        var second = await PatientSignedCk01(s);

        var list = await s.Ctx.CreateConsentEncounterService().ListForFormAsync(second, null, null, Ct);

        Assert.True(list.IsSuccess, list.Error?.Message);
        Assert.Equal((Today, Today), (list.Value.From, list.Value.To));
        Assert.Equal(["TN-0002", "TN-0001"], list.Value.Items.Select(i => i.EncounterNo).ToList());
        Assert.False(list.Value.SuggestedByName);
        Assert.All(list.Value.Items, i => Assert.Null(i.HisPatient));
        var latest = list.Value.Items[0];
        Assert.Equal(HospitalTime(Today, 10, 45), latest.ReceivedAt);
        Assert.Equal(TimeSpan.FromHours(7), latest.ReceivedAt.Offset);
        Assert.Equal(("Phòng khám 3", "Trần Tiếp Đón (giả lập)"), (latest.Place, latest.ReceivedBy));
        Assert.Empty(latest.Forms);
        var firstForm = s.Ctx.Store.ConsentForms.Single(f => f.Id == first);
        Assert.Equal(
            new EncounterFormDto(first, firstForm.FormNo, s.Ck01.Name, ConsentFormStatus.Completed),
            Assert.Single(list.Value.Items[1].Forms));
    }

    [Fact]
    public async Task List_FromDateToDate_IncludesEachDay_AndRejectsBadRanges()
    {
        var s = Scenario();
        var formId = await PatientSignedCk01(s);
        var encounters = s.Ctx.CreateConsentEncounterService();

        var twoDays = await encounters.ListForFormAsync(formId, Today.AddDays(-1), Today, Ct);
        var yesterday = await encounters.ListForFormAsync(formId, Today.AddDays(-1), null, Ct);
        var longest = await encounters.ListForFormAsync(formId, Today.AddDays(-(ConsentEncounterService.MaxDays - 1)), Today, Ct);
        var reversed = await encounters.ListForFormAsync(formId, Today, Today.AddDays(-1), Ct);
        var tooLong = await encounters.ListForFormAsync(formId, Today.AddDays(-ConsentEncounterService.MaxDays), Today, Ct);

        Assert.Equal(["TN-0002", "TN-0001", "TN-0000"], twoDays.Value.Items.Select(i => i.EncounterNo).ToList());
        Assert.Equal((Today.AddDays(-1), Today), (twoDays.Value.From, twoDays.Value.To));
        Assert.Equal(["TN-0000"], yesterday.Value.Items.Select(i => i.EncounterNo).ToList());
        Assert.True(longest.IsSuccess);
        Assert.True(reversed.Error!.FieldErrors!.ContainsKey("from"));
        Assert.True(tooLong.Error!.FieldErrors!.ContainsKey("from"));
    }

    [Fact]
    public async Task List_UsesTheCitizenIdWhenThePatientHasNoCode_AndAsksToCompleteARecordWithNeither()
    {
        var s = Scenario();
        var noCode = Patient.Create(
            new PatientDetails(
                "Hoàng Văn Chưa Mã (giả lập)", new DateOnly(1990, 1, 2), Gender.Male, "036090000777", null, null,
                "Số 3 Đường Thử Nghiệm", null, null, "Kinh", null, "Việt Nam", null, null),
            s.Ctx.Clock.UtcNow);
        var neither = Patient.Create(
            new PatientDetails(
                "Lý Thị Chưa Giấy Tờ (giả lập)", new DateOnly(1992, 3, 4), Gender.Female, null, null, null,
                "Số 4 Đường Thử Nghiệm", null, null, "Kinh", null, "Việt Nam", null, null),
            s.Ctx.Clock.UtcNow);
        s.Ctx.Store.Patients.AddRange([noCode, neither]);
        s.Ctx.EncounterSource.Add("036090000777", "TN-0100", At(Today, 9, 15), "Phòng khám 2", null);
        var byCitizenId = await PatientSignedCk01(s, noCode);
        var withNeither = await PatientSignedCk01(s, neither);
        var encounters = s.Ctx.CreateConsentEncounterService();

        var listed = await encounters.ListForFormAsync(byCitizenId, null, null, Ct);
        var noKey = await encounters.ListForFormAsync(withNeither, null, null, Ct);
        var completeNoKey = await s.Signing.CompleteAsync(withNeither, new(SignaturePng, EncounterNo: "TN-0100", EncounterDate: Today), Ct);

        Assert.Equal(["TN-0100"], listed.Value.Items.Select(i => i.EncounterNo).ToList());
        Assert.Equal(((string?)null, "036090000777", Today, Today), Assert.Single(s.Ctx.EncounterSource.Calls));
        Assert.Equal("consent_forms.encounters_no_patient_key", noKey.Error!.Code);
        Assert.Equal("consent_forms.encounters_no_patient_key", completeNoKey.Error!.Code);
    }

    [Fact]
    public async Task List_WhenTheCodeFindsEncounters_DoesNotSearchByTheCitizenId()
    {
        var s = Scenario();
        // TN-0003 chỉ ra khi tra theo CCCD. Theo mã y tế đã thấy lượt nên không tra thêm: TN-0003 không hiện, không gắn được.
        s.Ctx.EncounterSource.Add(PatientCitizenId, "TN-0003", At(Today, 13, 20), "Phòng khám 5", null);
        var formId = await PatientSignedCk01(s);

        var list = await s.Ctx.CreateConsentEncounterService().ListForFormAsync(formId, null, null, Ct);
        var onlyByCitizenId = await s.Signing.CompleteAsync(formId, new(SignaturePng, EncounterNo: "TN-0003", EncounterDate: Today), Ct);

        Assert.Equal(["TN-0002", "TN-0001"], list.Value.Items.Select(i => i.EncounterNo).ToList());
        Assert.True(onlyByCitizenId.Error!.FieldErrors!.ContainsKey("encounterNo"));
        Assert.Equal(ConsentFormStatus.PendingSignature, s.Ctx.Store.ConsentForms.Single().Status);
        Assert.Equal([TodayByCode(PatientCode), TodayByCode(PatientCode)], s.Ctx.EncounterSource.Calls);
    }

    [Fact]
    public async Task WhenTheCodeFindsNoEncounter_TheCitizenIdIsSearched_AndItsEncounterCanBeAttached()
    {
        var s = Scenario();
        // Hồ sơ còn giữ mã y tế cũ, HIS đã cấp mã mới: lượt hôm nay chỉ ra khi tra theo CCCD. Theo mã cũ chỉ có một số tiếp nhận
        // quá dài (không gắn được vào phiếu) nên coi như không thấy lượt nào.
        var oldCode = Patient.Create(
            new PatientDetails(
                "Võ Thị Mã Cũ (giả lập)", new DateOnly(1985, 7, 8), Gender.Female, "036185000900", null, null,
                "Số 6 Đường Thử Nghiệm", null, null, "Kinh", null, "Việt Nam", null, "BN000900"),
            s.Ctx.Clock.UtcNow);
        s.Ctx.Store.Patients.Add(oldCode);
        s.Ctx.EncounterSource.Add("BN000900", new string('9', ConsentEncounter.NumberMaxLength + 1), At(Today, 8, 0));
        s.Ctx.EncounterSource.Add("036185000900", "TN-0900", At(Today, 9, 50), "Phòng khám 6", "Lê Tiếp Đón (giả lập)");
        s.Ctx.EncounterSource.Add("036185000900", "TN-0899", At(Today.AddDays(-3), 14, 10), "Khoa Cấp cứu", null);
        var formId = await PatientSignedCk01(s, oldCode);

        var list = await s.Ctx.CreateConsentEncounterService().ListForFormAsync(formId, null, null, Ct);
        var completed = await s.Signing.CompleteAsync(formId, new(SignaturePng, EncounterNo: "TN-0900", EncounterDate: Today), Ct);

        Assert.Equal(["TN-0900"], list.Value.Items.Select(i => i.EncounterNo).ToList());
        Assert.True(completed.IsSuccess, completed.Error?.Message);
        Assert.Equal(
            new ConsentFormEncounterDto("TN-0900", HospitalTime(Today, 9, 50), "Phòng khám 6", "Lê Tiếp Đón (giả lập)"),
            completed.Value.Encounter);
        Assert.Equal("TN-0900", s.Ctx.Store.ConsentForms.Single().EncounterNo);
        // Danh sách và lần hoàn tất đều tra theo mã trước, không thấy lượt mới tra theo CCCD; theo CCCD đã thấy nên không gợi ý
        // theo họ tên.
        Assert.Equal(
            [TodayByCode("BN000900"), TodayByCitizenId("036185000900"), TodayByCode("BN000900"), TodayByCitizenId("036185000900")],
            s.Ctx.EncounterSource.Calls);
        Assert.False(list.Value.SuggestedByName);
        Assert.Empty(s.Ctx.EncounterSource.NameCalls);
    }

    [Fact]
    public async Task List_ForARecordWithOnlyACode_ThatFindsNoEncounter_IsEmpty_WithoutSearchingByACitizenId()
    {
        var s = Scenario();
        var codeOnly = Patient.Create(
            new PatientDetails(
                "Đặng Văn Chỉ Mã (giả lập)", new DateOnly(1979, 5, 6), Gender.Male, null, null, null,
                "Số 5 Đường Thử Nghiệm", null, null, "Kinh", null, "Việt Nam", null, "BN000555"),
            s.Ctx.Clock.UtcNow);
        s.Ctx.Store.Patients.Add(codeOnly);
        s.Ctx.EncounterSource.Add("BN000555", "TN-0555", At(Today.AddDays(-1), 9, 40), "Phòng khám 4", null);
        var formId = await PatientSignedCk01(s, codeOnly);

        var list = await s.Ctx.CreateConsentEncounterService().ListForFormAsync(formId, null, null, Ct);

        Assert.True(list.IsSuccess, list.Error?.Message);
        Assert.Empty(list.Value.Items);
        Assert.False(list.Value.SuggestedByName);
        Assert.Equal(TodayByCode("BN000555"), Assert.Single(s.Ctx.EncounterSource.Calls));
        // Không có lượt cùng họ tên, năm sinh để gợi ý (quyết định 126).
        Assert.Equal(TodayByName("Đặng Văn Chỉ Mã (giả lập)", 1979), Assert.Single(s.Ctx.EncounterSource.NameCalls));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task WhenSearchingByTheCodeFails_HisIsUnavailable_WithoutSearchingByTheCitizenId(bool throws)
    {
        var s = Scenario();
        s.Ctx.EncounterSource.Add(PatientCitizenId, "TN-0003", At(Today, 13, 20), "Phòng khám 5", null);
        var formId = await PatientSignedCk01(s);
        (throws ? s.Ctx.EncounterSource.ThrowingKeys : s.Ctx.EncounterSource.UnavailableKeys).Add(PatientCode);

        var list = await s.Ctx.CreateConsentEncounterService().ListForFormAsync(formId, null, null, Ct);
        var completed = await s.Signing.CompleteAsync(formId, new(SignaturePng, EncounterNo: "TN-0003", EncounterDate: Today), Ct);

        // Chưa biết theo mã y tế có lượt nào không: báo không lấy được để thử lại, không hiện riêng lượt tra theo CCCD.
        Assert.Equal("consent_forms.encounters_unavailable", list.Error!.Code);
        Assert.Equal("consent_forms.encounters_unavailable", completed.Error!.Code);
        Assert.Equal(ConsentFormStatus.PendingSignature, s.Ctx.Store.ConsentForms.Single().Status);
        Assert.Equal([TodayByCode(PatientCode), TodayByCode(PatientCode)], s.Ctx.EncounterSource.Calls);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task WhenTheCodeFindsNoEncounter_AndSearchingByTheCitizenIdFails_HisIsUnavailable(bool throws)
    {
        var s = Scenario();
        var formId = await PatientSignedCk01(s);
        s.Ctx.EncounterSource.ByPatientKey.Remove(PatientCode);
        (throws ? s.Ctx.EncounterSource.ThrowingKeys : s.Ctx.EncounterSource.UnavailableKeys).Add(PatientCitizenId);

        var list = await s.Ctx.CreateConsentEncounterService().ListForFormAsync(formId, null, null, Ct);

        Assert.Equal("consent_forms.encounters_unavailable", list.Error!.Code);
        Assert.Equal([TodayByCode(PatientCode), TodayByCitizenId(PatientCitizenId)], s.Ctx.EncounterSource.Calls);
    }

    [Fact]
    public async Task WhenNeitherTheCodeNorTheCitizenIdFindsAnEncounter_TheSameNameAndBirthYearAreSuggested_AndCanBeAttached()
    {
        var s = Scenario();
        // Theo mã y tế và số CCCD trong hồ sơ, HIS không có lượt nào hôm nay (ví dụ HIS lập hồ sơ mới cho người bệnh). Tra theo
        // họ tên kèm năm sinh 1988 (quyết định 126): nguồn trả cả lượt của người khác (câu truy vấn viết rộng), máy chủ chỉ giữ lượt
        // cùng họ tên (HIS lưu chữ in hoa, hoặc không dấu) và cùng năm sinh.
        s.Ctx.EncounterSource.ByPatientKey.Clear();
        var his = s.Ctx.EncounterSource;
        his.AddByName("TN-0700", At(Today, 11, 20), "BN000700", "PHẠM THỊ DUNG (GIẢ LẬP)", 1988, "Phòng khám 7");
        his.AddByName("TN-0701", At(Today, 8, 5), null, "pham  thi dung (gia lap)", 1988, "Khoa Cấp cứu");
        his.AddByName("TN-0702", At(Today, 12, 0), "BN000702", "Phạm Thị Dung (giả lập)", 1990);
        his.AddByName("TN-0703", At(Today, 12, 30), "BN000703", "Phạm Thị Dũng (giả lập)", 1988);
        his.AddByName("TN-0704", At(Today, 13, 0), "BN000704", "Phạm Thị Dung", 1988);
        his.AddByName("TN-0705", At(Today.AddDays(-1), 9, 0), "BN000700", "PHẠM THỊ DUNG (GIẢ LẬP)", 1988);
        his.AddByName(new string('9', ConsentEncounter.NumberMaxLength + 1), At(Today, 14, 0), "BN000700", "PHẠM THỊ DUNG (GIẢ LẬP)", 1988);
        var formId = await PatientSignedCk01(s);

        var list = await s.Ctx.CreateConsentEncounterService().ListForFormAsync(formId, null, null, Ct);
        var otherYear = await s.Signing.CompleteAsync(formId, new(SignaturePng, EncounterNo: "TN-0702", EncounterDate: Today), Ct);
        var otherName = await s.Signing.CompleteAsync(formId, new(SignaturePng, EncounterNo: "TN-0703", EncounterDate: Today), Ct);
        var completed = await s.Signing.CompleteAsync(formId, new(SignaturePng, EncounterNo: "TN-0700", EncounterDate: Today), Ct);

        Assert.True(list.IsSuccess, list.Error?.Message);
        Assert.True(list.Value.SuggestedByName);
        Assert.Equal(["TN-0700", "TN-0701"], list.Value.Items.Select(i => i.EncounterNo).ToList());
        Assert.Equal(new EncounterHisPatientDto("BN000700", "PHẠM THỊ DUNG (GIẢ LẬP)", 1988), list.Value.Items[0].HisPatient);
        Assert.Equal(new EncounterHisPatientDto(null, "pham  thi dung (gia lap)", 1988), list.Value.Items[1].HisPatient);
        Assert.Equal((HospitalTime(Today, 11, 20), "Phòng khám 7"), (list.Value.Items[0].ReceivedAt, list.Value.Items[0].Place));
        // Lượt khác năm sinh, khác dấu (Dũng) không gắn được, kể cả gửi thẳng số tiếp nhận lên máy chủ.
        Assert.True(otherYear.Error!.FieldErrors!.ContainsKey("encounterNo"));
        Assert.True(otherName.Error!.FieldErrors!.ContainsKey("encounterNo"));
        Assert.True(completed.IsSuccess, completed.Error?.Message);
        Assert.Equal("TN-0700", s.Ctx.Store.ConsentForms.Single().EncounterNo);
        // Mỗi lần (danh sách, ba lần hoàn tất) đều tra theo mã, rồi CCCD, không thấy mới tra theo họ tên.
        Assert.Equal(
            [.. Enumerable.Repeat<(string?, string?, DateOnly, DateOnly)>(TodayByCode(PatientCode), 4)
                .Zip(Enumerable.Repeat<(string?, string?, DateOnly, DateOnly)>(TodayByCitizenId(PatientCitizenId), 4))
                .SelectMany(pair => new[] { pair.First, pair.Second })],
            his.Calls);
        Assert.Equal(Enumerable.Repeat(TodayByName(), 4), his.NameCalls);
        // Nhật ký đánh dấu lượt chọn từ danh sách gợi ý theo họ tên.
        var audit = Assert.Single(s.Ctx.Store.AuditLogs, a => a.Action == AuditActions.ConsentFormCompleted);
        Assert.Contains("\"encounter\":\"TN-0700\",\"encounterSuggestedByName\":true}", audit.Details, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ARecordWithNeitherCodeNorCitizenId_IsSearchedByNameOnly_AndStillAsksToCompleteTheRecordWhenNothingMatches()
    {
        var s = Scenario();
        // Họ tên trong hồ sơ có khoảng trắng thừa, gõ bằng Unicode tổ hợp; HIS lưu không dấu.
        var suggested = WithoutKeys(s, "  Đỗ   Thị Gợi Ý (giả lập) ".Normalize(NormalizationForm.FormD), new DateOnly(1995, 6, 1));
        var nothing = WithoutKeys(s, "Ngô Thị Không Thấy (giả lập)", new DateOnly(1975, 2, 3));
        s.Ctx.EncounterSource.AddByName("TN-0800", At(Today, 10, 0), "BN000800", "DO THI GOI Y (GIA LAP)", 1995, "Phòng khám 8");
        var withSuggestion = await PatientSignedCk01(s, suggested);
        var withNothing = await PatientSignedCk01(s, nothing);
        var encounters = s.Ctx.CreateConsentEncounterService();

        var list = await encounters.ListForFormAsync(withSuggestion, null, null, Ct);
        var none = await encounters.ListForFormAsync(withNothing, null, null, Ct);

        Assert.True(list.Value.SuggestedByName);
        Assert.Equal(new EncounterHisPatientDto("BN000800", "DO THI GOI Y (GIA LAP)", 1995), Assert.Single(list.Value.Items).HisPatient);
        Assert.Equal("consent_forms.encounters_no_patient_key", none.Error!.Code);
        // Không có mã y tế lẫn CCCD: chỉ tra theo họ tên (đã bỏ khoảng trắng thừa, đưa về một dạng Unicode).
        Assert.Empty(s.Ctx.EncounterSource.Calls);
        Assert.Equal(
            [TodayByName("Đỗ Thị Gợi Ý (giả lập)", 1995), TodayByName("Ngô Thị Không Thấy (giả lập)", 1975)],
            s.Ctx.EncounterSource.NameCalls);
    }

    [Fact]
    public async Task WhenTheSourceCannotSearchByName_TheListIsAsBefore()
    {
        var s = Scenario();
        // API thông tin người bệnh bản cũ, hoặc câu truy vấn chưa dùng @FullName, @BirthYear.
        s.Ctx.EncounterSource.ByPatientKey.Clear();
        s.Ctx.EncounterSource.NameStatus = EncounterSourceStatus.NotSupported;
        var neither = WithoutKeys(s, "Lý Thị Chưa Giấy Tờ (giả lập)", new DateOnly(1992, 3, 4));
        var withKeys = await PatientSignedCk01(s);
        var withNeither = await PatientSignedCk01(s, neither);
        var encounters = s.Ctx.CreateConsentEncounterService();

        var list = await encounters.ListForFormAsync(withKeys, null, null, Ct);
        var noKey = await encounters.ListForFormAsync(withNeither, null, null, Ct);

        Assert.True(list.IsSuccess, list.Error?.Message);
        Assert.Empty(list.Value.Items);
        Assert.False(list.Value.SuggestedByName);
        Assert.Equal("consent_forms.encounters_no_patient_key", noKey.Error!.Code);
        Assert.Equal(2, s.Ctx.EncounterSource.NameCalls.Count);
    }

    [Theory]
    [InlineData("unavailable")]
    [InlineData("throws")]
    [InlineData("hangs")]
    public async Task WhenSearchingByNameFails_HisIsUnavailable_AndTheFormStaysPending(string failure)
    {
        var s = Scenario();
        s.Ctx.EncounterSource.ByPatientKey.Clear();
        s.Ctx.EncounterSource.AddByName("TN-0700", At(Today, 11, 20), "BN000700", "PHẠM THỊ DUNG (GIẢ LẬP)", 1988);
        var formId = await PatientSignedCk01(s);
        s.Ctx.EncounterSource.NameStatus = failure == "unavailable" ? EncounterSourceStatus.Unavailable : null;
        s.Ctx.EncounterSource.NameThrows = failure == "throws";
        s.Ctx.EncounterSource.NameHangs = failure == "hangs";

        var list = await s.Ctx.CreateConsentEncounterService().ListForFormAsync(formId, null, null, Ct);
        var completed = await s.Signing.CompleteAsync(formId, new(SignaturePng, EncounterNo: "TN-0700", EncounterDate: Today), Ct);

        // Chưa biết theo họ tên có lượt nào không: báo không lấy được để thử lại, không báo "không có lượt nào".
        Assert.Equal("consent_forms.encounters_unavailable", list.Error!.Code);
        Assert.Equal("consent_forms.encounters_unavailable", completed.Error!.Code);
        Assert.Equal(ConsentFormStatus.PendingSignature, s.Ctx.Store.ConsentForms.Single().Status);
    }

    [Fact]
    public async Task ANameLongerThanThePatientInfoApiAccepts_IsNotSearched()
    {
        var s = Scenario();
        var longest = WithoutKeys(s, "Trần Văn " + new string('X', 91), new DateOnly(1980, 1, 1));
        var tooLong = WithoutKeys(s, "Trần Văn " + new string('X', 92), new DateOnly(1980, 1, 1));
        var withLongest = await PatientSignedCk01(s, longest);
        var withTooLong = await PatientSignedCk01(s, tooLong);
        var encounters = s.Ctx.CreateConsentEncounterService();

        var searched = await encounters.ListForFormAsync(withLongest, null, null, Ct);
        var notSearched = await encounters.ListForFormAsync(withTooLong, null, null, Ct);

        Assert.Equal("consent_forms.encounters_no_patient_key", searched.Error!.Code);
        Assert.Equal("consent_forms.encounters_no_patient_key", notSearched.Error!.Code);
        Assert.Equal(100, Assert.Single(s.Ctx.EncounterSource.NameCalls).FullName.Length);
    }

    [Fact]
    public async Task ConfirmBundle_WithoutAValidEncounter_WhenAFormWouldBeCompleted_ChangesNothing()
    {
        var s = Scenario();
        var (bundleId, _, _) = await PatientSignedBundle(s);

        var missing = await s.Signing.ConfirmBundleAsync(bundleId, new(SignaturePng), Ct);
        var wrongDay = await s.Signing.ConfirmBundleAsync(bundleId, new(SignaturePng, EncounterNo: "TN-0000", EncounterDate: Today), Ct);

        Assert.True(missing.Error!.FieldErrors!.ContainsKey("encounterNo"));
        Assert.True(wrongDay.Error!.FieldErrors!.ContainsKey("encounterNo"));
        // Không phiếu nào bị đổi, kể cả bước "người tư vấn" của TUVAN (bước trung gian không cần lượt tiếp nhận).
        Assert.All(s.Ctx.Store.ConsentForms, f =>
        {
            Assert.Equal(ConsentFormStatus.PendingSignature, f.Status);
            Assert.Single(f.Signatures);
            Assert.Null(f.EncounterNo);
        });
    }

    [Fact]
    public async Task ConfirmBundle_AttachesTheEncounterToTheFormsItCompletes_CheckingHisOncePerConfirmation()
    {
        var s = Scenario();
        var (bundleId, bm02, tuvan) = await PatientSignedBundle(s);

        // Tiếp đón: hoàn tất BM02 và xác nhận bước "người tư vấn" của TUVAN trong một lần.
        var receptionist = await s.Signing.ConfirmBundleAsync(bundleId, new(SignaturePng, EncounterNo: "TN-0002", EncounterDate: Today), Ct);

        Assert.True(receptionist.IsSuccess, receptionist.Error?.Message);
        Assert.Empty(receptionist.Value.Failed);
        Assert.Single(s.Ctx.EncounterSource.Calls);
        var forms = s.Ctx.Store.ConsentForms;
        Assert.Equal("TN-0002", forms.Single(f => f.Id == bm02).EncounterNo);
        Assert.Null(forms.Single(f => f.Id == tuvan).EncounterNo);

        // Điều dưỡng: hoàn tất TUVAN vào cùng lượt tiếp nhận.
        s.LogInAs(s.Kkb, SystemRoles.Nurse);
        var nurse = await s.Signing.ConfirmBundleAsync(bundleId, new(SignaturePng, EncounterNo: "TN-0002", EncounterDate: Today), Ct);

        Assert.True(nurse.IsSuccess, nurse.Error?.Message);
        Assert.All(forms, f => Assert.Equal(("TN-0002", ConsentFormStatus.Completed), (f.EncounterNo, f.Status)));
        Assert.Equal("TN-0002", s.Ctx.Pdf.Last!.Encounter!.Number);

        // Danh sách lượt tiếp nhận của bộ: lượt TN-0002 kèm cả hai phiếu, theo số phiếu.
        var list = await s.Ctx.CreateConsentEncounterService().ListForBundleAsync(bundleId, null, null, Ct);
        var chosen = list.Value.Items[0];
        Assert.Equal("TN-0002", chosen.EncounterNo);
        Assert.Equal(
            forms.OrderBy(f => f.FormNo, StringComparer.Ordinal).Select(f => f.Id).ToList(),
            chosen.Forms.Select(f => f.Id).ToList());
        Assert.Empty(list.Value.Items[1].Forms);
    }

    [Fact]
    public async Task ConfirmBundle_WithOnlyIntermediateSteps_NeedsNoEncounter()
    {
        var s = Scenario();
        var (bundleId, bm02, tuvan) = await PatientSignedBundle(s);
        Assert.True((await s.Signing.CompleteAsync(bm02, new(SignaturePng, EncounterNo: "TN-0001", EncounterDate: Today), Ct)).IsSuccess);

        var stepOnly = await s.Signing.ConfirmBundleAsync(bundleId, new(SignaturePng), Ct);

        Assert.True(stepOnly.IsSuccess, stepOnly.Error?.Message);
        Assert.Equal([("step", tuvan)], stepOnly.Value.Confirmed.Select(c => (c.Action, c.Id)).ToList());
        Assert.Single(s.Ctx.EncounterSource.Calls);
    }

    [Fact]
    public async Task List_OutsideTheUsersScope_IsNotFound()
    {
        var s = Scenario();
        var (bundleId, bm02, _) = await PatientSignedBundle(s);
        s.LogIn(s.Noi);
        var encounters = s.Ctx.CreateConsentEncounterService();

        Assert.Equal("consent_forms.not_found", (await encounters.ListForFormAsync(bm02, null, null, Ct)).Error!.Code);
        Assert.Equal("consent_forms.bundle_not_found", (await encounters.ListForBundleAsync(bundleId, null, null, Ct)).Error!.Code);
        Assert.Empty(s.Ctx.EncounterSource.Calls);
    }
}
