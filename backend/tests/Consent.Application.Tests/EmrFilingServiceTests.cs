using System.Text;
using System.Text.Json.Nodes;
using Consent.Application.Abstractions;
using Consent.Application.ConsentTemplates;
using Consent.Application.Emr;
using Consent.Application.OutpatientAssessments;
using Consent.Application.Tests.Fakes;
using Consent.Domain.Auditing;
using Consent.Domain.Authorization;
using Consent.Domain.ConsentForms;
using Consent.Domain.ConsentTemplates;
using Consent.Domain.Departments;
using Consent.Domain.Emr;
using Consent.Domain.Identity;
using Consent.Domain.OutpatientAssessments;
using Consent.Domain.Settings;
using Consent.Shared;

namespace Consent.Application.Tests;

/// <summary>Đẩy PDF phiếu đã ký lên HIS (quyết định 196). HIS, người bệnh, tài khoản đều giả lập.</summary>
public sealed class EmrFilingServiceTests
{
    private const string Statement = "Tôi đã nghe, hiểu và đồng ý";
    private const string AssessmentCode = OutpatientAssessmentDefinitions.Code;

    private static readonly string SignaturePng = Convert.ToBase64String(TestPng.Signature());

    /// <summary>Hôm nay theo giờ bệnh viện (đồng hồ giả lập: 08:00 UTC ngày 11/11/2026).</summary>
    private static readonly DateOnly Today = new(2026, 11, 11);

    private static readonly CancellationToken Ct = CancellationToken.None;

    /// <summary>
    /// Người bệnh BN000125 có lượt TN-0001 hôm nay; công tắc đã bật; mẫu CK-01 và phiếu nhận định điều dưỡng đã chọn nơi lưu.
    /// </summary>
    private static ConsentScenario Scenario(bool enabled = true, bool places = true)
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

    private static void AddPlace(ConsentScenario s, EmrFormKind kind, string code, EmrTarget target = EmrTarget.Test) =>
        s.Ctx.Store.EmrFilingPlaces.Add(EmrFilingPlace.Create(
            target, kind, code, new("14", "DEMO", "Phiếu mẫu (giả lập)"), new("43", "Hồ sơ ngoại trú (giả lập)", "PK", false), s.Ctx.Clock.UtcNow));

    /// <summary>Chuyển nơi lưu của mẫu CK-01 sang cây bệnh án nội trú.</summary>
    private static void MoveCk01ToTheInpatientTree(ConsentScenario s) =>
        s.Ctx.Store.EmrFilingPlaces.Single(p => p.TemplateCode == "CK-01").Change(
            new("14", "DEMO", "Phiếu mẫu (giả lập)"), new("42", "Bệnh án nội trú (giả lập)", "HS", true), s.Ctx.Clock.UtcNow);

    /// <summary>Tiếp đón khoa Khám bệnh lập, cho ký và xác nhận một phiếu CK-01.</summary>
    private static async Task<ConsentForm> CompletedConsent(ConsentScenario s, string? encounterNo = "TN-0001")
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
    private static async Task<OutpatientAssessment> CompletedAssessment(ConsentScenario s)
    {
        LogInAsNurse(s);
        var service = s.Ctx.CreateOutpatientAssessmentService();
        var created = await service.CreateAsync(new(s.Patient.Id, null, "TN-0001", null, null), Ct);
        Assert.True(created.IsSuccess, created.Error?.Message);
        var done = await service.CompleteAsync(created.Value.Id, new(AdultAnswers(), SignaturePng, false), Ct);
        Assert.True(done.IsSuccess, done.Error?.Message + string.Join("; ", done.Error?.FieldErrors?.Keys ?? []));
        return s.Ctx.Store.OutpatientAssessments.Single(a => a.Id == created.Value.Id);
    }

    private static JsonObject AdultAnswers() => new()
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

    private static User LogInAsNurse(ConsentScenario s) =>
        s.LogIn(s.Kkb, [.. SystemRoles.Defaults.Single(r => r.Code == SystemRoles.Nurse).Permissions]);

    /// <summary>Đăng nhập người có quyền đẩy lên HIS, đã liên kết tài khoản HIS (mã nhân viên 701).</summary>
    private static User LogInAsSender(ConsentScenario s, Department? department = null, bool linked = true)
    {
        var user = s.LogIn(department ?? s.Kkb, Permissions.EmrSend, Permissions.AssessmentsRead);
        if (linked)
        {
            s.Ctx.Store.HisAccountLinks.Add(HisAccountLink.Create(EmrTarget.Test, user.Id, "701", "Nhân viên mẫu (giả lập)", s.Ctx.Clock.UtcNow));
        }

        return user;
    }

    /// <summary>Đăng nhập người quản lý mẫu phiếu (không có quyền đẩy lên HIS), mặc định đã xác thực với HIS.</summary>
    private static User LogInAsTemplateManager(ConsentScenario s, EmrTarget? linkedTo = EmrTarget.Test)
    {
        var user = s.LogIn(s.Kkb, Permissions.TemplatesManage);
        if (linkedTo is { } target)
        {
            s.Ctx.Store.HisAccountLinks.Add(HisAccountLink.Create(target, user.Id, "702", null, s.Ctx.Clock.UtcNow));
        }

        return user;
    }

    private static Task<Result<EmrSendResultDto>> Send(ConsentScenario s, params EmrFormKey[] keys) =>
        s.Ctx.CreateEmrFilingService().SendAsync(new(keys), Ct);

    private static EmrFormKey Consent(ConsentForm form) => new(EmrFormKind.ConsentForm, form.Id);

    private static EmrFormKey Assessment(OutpatientAssessment assessment) => new(EmrFormKind.Assessment, assessment.Id);

    private static async Task<EmrFormDto> OnlyItem(ConsentScenario s) =>
        Assert.Single((await s.Ctx.CreateEmrFilingService().ListAsync(new(), Ct)).Value.Items);

    // ----- Danh sách -----

    [Fact]
    public async Task List_ShowsBothKindsOfForms_WhereTheyWillGo_AndWhatIsMissing()
    {
        var s = Scenario();
        var noEncounter = await CompletedConsent(s, encounterNo: null);
        s.Ctx.TurnOnEncounters();
        var ready = await CompletedConsent(s);
        var assessment = await CompletedAssessment(s);
        LogInAsSender(s);

        var list = (await s.Ctx.CreateEmrFilingService().ListAsync(new(), Ct)).Value;

        Assert.Equal((EmrTarget.Test, true, true, Today, Today, false, 10),
            (list.Target, list.Enabled, list.Account.Linked, list.From, list.To, list.Truncated, list.MaxBatch));
        EmrFormDto Item(Guid id) => list.Items.Single(i => i.FormId == id);
        Assert.Equal(3, list.Items.Count);
        Assert.Equal((EmrFormState.NotReady, "Phiếu chưa gắn lượt tiếp nhận."), (Item(noEncounter.Id).State, Item(noEncounter.Id).Note));
        Assert.Equal((EmrFormState.Ready, "CK-01", "TN-0001", "BN000125", "Phiếu mẫu (giả lập)", "Hồ sơ ngoại trú (giả lập)", false),
            (Item(ready.Id).State, Item(ready.Id).TemplateCode, Item(ready.Id).EncounterNo, Item(ready.Id).PatientCode, Item(ready.Id).DocumentTypeName,
                Item(ready.Id).FolderName, Item(ready.Id).FolderInpatient));
        Assert.Equal((EmrFormState.Ready, EmrFormKind.Assessment, AssessmentCode, OutpatientAssessmentDefinitions.NameOf(AssessmentCode)),
            (Item(assessment.Id).State, Item(assessment.Id).Kind, Item(assessment.Id).TemplateCode, Item(assessment.Id).TemplateName));
    }

    [Fact]
    public async Task List_OnlyShowsFormsTheUserMayRead()
    {
        var s = Scenario();
        await CompletedConsent(s);
        await CompletedAssessment(s);

        LogInAsSender(s, s.Noi);
        var otherDepartment = (await s.Ctx.CreateEmrFilingService().ListAsync(new(), Ct)).Value;
        LogInAsSender(s);
        s.Ctx.CurrentUser.Permissions.Remove(Permissions.AssessmentsRead);
        var withoutAssessments = (await s.Ctx.CreateEmrFilingService().ListAsync(new(), Ct)).Value;
        s.Ctx.CurrentUser.Permissions.Add(Permissions.AssessmentsRead);
        s.Ctx.CurrentUser.Permissions.Remove(Permissions.ConsentsRead);
        var withoutConsents = (await s.Ctx.CreateEmrFilingService().ListAsync(new(), Ct)).Value;

        Assert.Empty(otherDepartment.Items);
        Assert.Equal(EmrFormKind.ConsentForm, Assert.Single(withoutAssessments.Items).Kind);
        Assert.Equal(EmrFormKind.Assessment, Assert.Single(withoutConsents.Items).Kind);
    }

    [Fact]
    public async Task List_TemplateWithoutAPlace_IsNotReady_AndServerWithoutHisShowsNothing()
    {
        var s = Scenario(places: false);
        await CompletedConsent(s);
        LogInAsSender(s, linked: false);

        var item = await OnlyItem(s);
        s.Ctx.Emr.Target = null;
        var off = (await s.Ctx.CreateEmrFilingService().ListAsync(new(), Ct)).Value;

        Assert.Equal(EmrFormState.NotReady, item.State);
        Assert.Contains("Nơi lưu trên HIS", item.Note, StringComparison.Ordinal);
        Assert.Equal((null, false, 0), (off.Target, off.Enabled, off.Items.Count));
    }

    [Theory]
    [InlineData("2026-11-11", "2026-11-10", "to")]
    [InlineData("2026-10-01", "2026-11-01", "from")]
    public async Task List_RejectsBadDayRanges(string from, string to, string field)
    {
        var s = Scenario();
        LogInAsSender(s);

        var result = await s.Ctx.CreateEmrFilingService().ListAsync(
            new(DateOnly.Parse(from, null), DateOnly.Parse(to, null)), Ct);

        Assert.Contains(field, result.Error!.FieldErrors!.Keys);
    }

    // ----- Gửi -----

    [Fact]
    public async Task Send_ConsentForm_AttachesTheSignedPdf_ToTheRightEncounterAndFolder_InTheSendersName()
    {
        var s = Scenario();
        var form = await CompletedConsent(s);
        var sender = LogInAsSender(s);
        var savesBeforeCallingHis = 0;
        var savesBefore = s.Ctx.Store.SaveCount;
        s.Ctx.Emr.OnFindRecord = () => savesBeforeCallingHis = s.Ctx.Store.SaveCount - savesBefore;

        var result = (await Send(s, Consent(form))).Value;

        Assert.Equal(EmrSendOutcome.Sent, Assert.Single(result.Items).Outcome);
        Assert.Null(result.StoppedReason);
        Assert.Equal(1, savesBeforeCallingHis);
        Assert.Equal(("TN-0001", "BN000125", "14", false), Assert.Single(s.Ctx.Emr.Lookups));
        Assert.Empty(s.Ctx.Emr.Logins);
        Assert.Empty(s.Ctx.Emr.Checks);
        var upload = Assert.Single(s.Ctx.Emr.Uploads);
        var fileName = $"TN-0001-BN000125-{form.FormNo}.pdf";
        Assert.Equal(fileName, upload.FileName);
        Assert.Equal(await s.Ctx.Documents.ReadAsync(form.SignedPdfKey!, Ct), upload.Content);

        var submission = Assert.Single(s.Ctx.Store.EmrSubmissions);
        Assert.Equal(
            new EmrAttachment(
                submission.AttachmentId, "14", "DEMO", "Phiếu mẫu (giả lập)", "43", "PK", "101", "201", "TN-0001", "BN000125",
                fileName, fileName[..^4], ".pdf", "https://files.invalid/d/1", "701", "TN-000143PKDEMO", form.FormNo, s.Ck01.Name, InpatientId: null),
            Assert.Single(s.Ctx.Emr.Attachments));
        Assert.Equal((EmrSubmissionStatus.Sent, "701", sender.FullName, form.SignedPdfSha256),
            (submission.Status, submission.HisEmployeeId, submission.StartedByName, submission.PdfSha256));

        var audit = Assert.Single(s.Ctx.Store.AuditLogs, a => a.Action == AuditActions.EmrFormSent);
        Assert.Equal(form.Id.ToString(), audit.EntityId);
        Assert.Contains(submission.AttachmentId, audit.Details, StringComparison.Ordinal);
        Assert.DoesNotContain("BN000125", audit.Details, StringComparison.Ordinal);
        var item = await OnlyItem(s);
        Assert.Equal((EmrFormState.Sent, submission.AttachmentId, sender.FullName, false),
            (item.State, item.AttachmentId, item.SentByName, item.EarlierVersionSent));
    }

    [Fact]
    public async Task Send_Assessment_RendersThePdfOnce_KeepsThatCopy_AndSendsItsOwnCode()
    {
        var s = Scenario();
        var assessment = await CompletedAssessment(s);
        LogInAsSender(s);

        var result = (await Send(s, Assessment(assessment))).Value;

        Assert.Equal(EmrSendOutcome.Sent, Assert.Single(result.Items).Outcome);
        var submission = Assert.Single(s.Ctx.Store.EmrSubmissions);
        var kept = await s.Ctx.Documents.ReadAsync(submission.PdfKey!, Ct);
        Assert.Equal("%PDF-giả", Encoding.UTF8.GetString(kept));
        Assert.Equal(kept, Assert.Single(s.Ctx.Emr.Uploads).Content);
        Assert.Equal($"TN-0001-BN000125-{assessment.Number}.pdf", submission.FileName);
        Assert.Equal(OutpatientAssessmentDefinitions.NameOf(AssessmentCode), Assert.Single(s.Ctx.Emr.Attachments).TemplateName);
        Assert.Single(s.Ctx.Store.AuditLogs, a => a.Action == AuditActions.EmrFormSent && a.EntityType == nameof(OutpatientAssessment));

        var pdf = await s.Ctx.CreateEmrFilingService().GetPdfAsync(submission.Id, Ct);
        Assert.Equal(kept, pdf.Value.Content);
        Assert.Single(s.Ctx.Store.AuditLogs, a => a.Action == AuditActions.EmrPdfViewed);
        LogInAsSender(s, s.Noi);
        Assert.Equal(ErrorType.NotFound, (await s.Ctx.CreateEmrFilingService().GetPdfAsync(submission.Id, Ct)).Error!.Type);
    }

    /// <summary>Nơi lưu ở cây nội trú thì ghi vào bệnh án nội trú của đúng lượt tiếp nhận (quyết định 205).</summary>
    [Fact]
    public async Task Send_ToTheInpatientTree_AttachesToTheInpatientRecord_UnderItsNumber()
    {
        var s = Scenario();
        MoveCk01ToTheInpatientTree(s);
        var form = await CompletedConsent(s);
        LogInAsSender(s);
        Assert.Equal((EmrFormState.Ready, "Bệnh án nội trú (giả lập)", true), await StateAndPlace(s));

        var item = Assert.Single((await Send(s, Consent(form))).Value.Items);

        Assert.Equal((EmrSendOutcome.Sent, "Đã đẩy lên HIS, bệnh án nội trú số 26.000901."), (item.Outcome, item.Message));
        // Tra một lần, chỉ tra bệnh án nội trú.
        Assert.Equal(("TN-0001", "BN000125", "14", true), Assert.Single(s.Ctx.Emr.Lookups));
        var submission = Assert.Single(s.Ctx.Store.EmrSubmissions);
        var fileName = $"26.000901-BN000125-{form.FormNo}.pdf";
        Assert.Equal(
            new EmrAttachment(
                submission.AttachmentId, "14", "DEMO", "Phiếu mẫu (giả lập)", "42", "HS", "101", "201", "TN-0001", "BN000125",
                fileName, fileName[..^4], ".pdf", "https://files.invalid/d/1", "701", "26.00090142HSDEMO", form.FormNo, s.Ck01.Name, InpatientId: "301"),
            Assert.Single(s.Ctx.Emr.Attachments));
        var details = Assert.Single(s.Ctx.Store.AuditLogs, a => a.Action == AuditActions.EmrFormSent).Details!;
        Assert.Contains("\"inpatient\":true", details, StringComparison.Ordinal);
        Assert.DoesNotContain("26.000901", details, StringComparison.Ordinal);
    }

    private static async Task<(EmrFormState State, string? Folder, bool? Inpatient)> StateAndPlace(ConsentScenario s)
    {
        var item = await OnlyItem(s);
        return (item.State, item.FolderName, item.FolderInpatient);
    }

    /// <summary>
    /// Khoa làm bệnh án nội trú sau khi người bệnh ký: lúc chưa có bệnh án thì phiếu vẫn ở mục Chưa gửi, không thành phiếu lỗi và không giữ
    /// các phiếu khác lại. Có ID mà thiếu số bệnh án (hoặc ngược lại) cũng là chưa có.
    /// </summary>
    [Theory]
    [InlineData(null, null)]
    [InlineData("301", null)]
    [InlineData(null, "26.000901")]
    public async Task Send_BeforeTheInpatientRecordExists_LeavesTheFormUnsent(string? inpatientId, string? inpatientNo)
    {
        var s = Scenario();
        MoveCk01ToTheInpatientTree(s);
        var form = await CompletedConsent(s);
        var assessment = await CompletedAssessment(s);
        LogInAsSender(s);
        var admitted = s.Ctx.Emr.Record;
        s.Ctx.Emr.Record = admitted with { InpatientId = inpatientId, InpatientNo = inpatientNo };

        var early = (await Send(s, Consent(form), Assessment(assessment))).Value;
        var listed = (await s.Ctx.CreateEmrFilingService().ListAsync(new(), Ct)).Value.Items.Single(i => i.FormId == form.Id);
        var kept = s.Ctx.Store.EmrSubmissions.Select(x => x.FormId).ToList();
        s.Ctx.Emr.Record = admitted;
        var later = (await Send(s, Consent(form))).Value;

        Assert.Equal([EmrSendOutcome.NotReady, EmrSendOutcome.Sent], early.Items.Select(i => i.Outcome));
        Assert.StartsWith("HIS chưa có bệnh án nội trú của lượt tiếp nhận TN-0001.", early.Items[0].Message, StringComparison.Ordinal);
        Assert.Null(early.StoppedReason);
        Assert.Equal((EmrFormState.Ready, (string?)null), (listed.State, listed.Note));
        Assert.Equal([assessment.Id], kept);
        Assert.Equal(EmrSendOutcome.Sent, Assert.Single(later.Items).Outcome);
        Assert.Equal([(string?)null, "301"], s.Ctx.Emr.Attachments.Select(a => a.InpatientId));
    }

    /// <summary>Phiếu đã gửi lỗi một lần thì hỏi mã đính kèm cũ trước; bệnh án bị hủy giữa chừng thì không ghi gì.</summary>
    [Fact]
    public async Task Resend_WhenTheInpatientRecordIsGone_WritesNothing_AndSaysWhy()
    {
        var s = Scenario();
        MoveCk01ToTheInpatientTree(s);
        var form = await CompletedConsent(s);
        LogInAsSender(s);
        s.Ctx.Emr.UploadStatus = EmrUploadStatus.Failed;
        await Send(s, Consent(form));
        s.Ctx.Emr.UploadStatus = EmrUploadStatus.Uploaded;
        s.Ctx.Emr.Record = new(EmrRecordStatus.Found, "101", "201");

        var result = (await Send(s, Consent(form))).Value;
        var item = await OnlyItem(s);

        Assert.Equal((EmrSendOutcome.NotReady, (string?)null), (result.Items[0].Outcome, result.StoppedReason));
        Assert.Equal((EmrFormState.Failed, result.Items[0].Message), (item.State, item.Note));
        Assert.Single(s.Ctx.Emr.Checks);
        Assert.Single(s.Ctx.Emr.Uploads);
        Assert.Empty(s.Ctx.Emr.AttachAttempts);
    }

    [Theory]
    [InlineData(EmrRecordStatus.NotFound, "HIS không có lượt tiếp nhận TN-0001 của mã y tế BN000125.", false)]
    [InlineData(EmrRecordStatus.Ambiguous, "HIS có nhiều bệnh án nội trú của lượt tiếp nhận TN-0001, cần Phòng CNTT kiểm tra.", false)]
    [InlineData(EmrRecordStatus.Unavailable, "Không tra được bệnh án nội trú trên HIS (mã lỗi 229).", true)]
    public async Task Send_WhenTheInpatientRecordCannotBeUsed_SaysWhy(EmrRecordStatus status, string message, bool stops)
    {
        var s = Scenario();
        MoveCk01ToTheInpatientTree(s);
        var form = await CompletedConsent(s);
        LogInAsSender(s);
        s.Ctx.Emr.Record = EmrRecordResult.Of(status, "mã lỗi 229");

        var result = (await Send(s, Consent(form))).Value;

        Assert.Equal((EmrSendOutcome.Failed, message), (result.Items[0].Outcome, result.Items[0].Message));
        Assert.Equal(stops ? message : null, result.StoppedReason);
        Assert.Single(s.Ctx.Emr.Lookups);
        Assert.Empty(s.Ctx.Emr.Uploads);
        Assert.Empty(s.Ctx.Emr.AttachAttempts);
    }

    [Fact]
    public async Task Inpatient_WhenTheServerCannotWriteThere_OnlyThoseFormsWait()
    {
        var s = Scenario();
        MoveCk01ToTheInpatientTree(s);
        var form = await CompletedConsent(s);
        var assessment = await CompletedAssessment(s);
        LogInAsSender(s);
        s.Ctx.Emr.InpatientProblem = "chưa đặt hoặc đặt chưa đúng EmrSend__InpatientInsertCommand";

        var listed = (await s.Ctx.CreateEmrFilingService().ListAsync(new(), Ct)).Value.Items;
        var result = (await Send(s, Consent(form), Assessment(assessment))).Value;

        const string note = "Máy chủ chưa cấu hình ghi vào bệnh án nội trú, báo Phòng CNTT.";
        Assert.Equal((EmrFormState.NotReady, note), listed.Where(i => i.FormId == form.Id).Select(i => (i.State, i.Note)).Single());
        Assert.Equal(EmrFormState.Ready, listed.Single(i => i.FormId == assessment.Id).State);
        Assert.Equal([(EmrSendOutcome.NotReady, note), (EmrSendOutcome.Sent, "Đã đẩy lên HIS.")], result.Items.Select(i => (i.Outcome, i.Message)));
        Assert.False(Assert.Single(s.Ctx.Emr.Lookups).Inpatient);
    }

    /// <summary>
    /// Lần đầu chưa ghi được (dịch vụ lưu tệp không trả lời, hoặc HIS đã có file cùng loại nên phải hỏi lại): lần sau vẫn tra và ghi vào bệnh án
    /// nội trú.
    /// </summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Resend_ToTheInpatientTree_StillWritesToTheInpatientRecord(bool hisHasTheSameKind)
    {
        var s = Scenario();
        MoveCk01ToTheInpatientTree(s);
        var form = await CompletedConsent(s);
        LogInAsSender(s);
        s.Ctx.Emr.UploadStatus = hisHasTheSameKind ? EmrUploadStatus.Uploaded : EmrUploadStatus.Unavailable;
        s.Ctx.Emr.Record = s.Ctx.Emr.Record with { ExistingDocuments = hisHasTheSameKind ? 1 : 0 };

        var first = (await Send(s, Consent(form))).Value;
        s.Ctx.Emr.UploadStatus = EmrUploadStatus.Uploaded;
        var again = (await s.Ctx.CreateEmrFilingService().SendAsync(new([Consent(form)], AllowExisting: hisHasTheSameKind), Ct)).Value;

        Assert.Equal(hisHasTheSameKind ? EmrSendOutcome.NeedsConfirmation : EmrSendOutcome.Failed, first.Items[0].Outcome);
        Assert.Equal(EmrSendOutcome.Sent, again.Items[0].Outcome);
        Assert.Equal([true, true], s.Ctx.Emr.Lookups.Select(l => l.Inpatient));
        Assert.Equal("301", Assert.Single(s.Ctx.Emr.Attachments).InpatientId);
    }

    /// <summary>Đổi nơi lưu không chuyển phiếu đã lên HIS: danh sách vẫn ghi chỗ file đang nằm.</summary>
    [Fact]
    public async Task List_AFormSentBeforeThePlaceChanged_ShowsWhereItWasSent()
    {
        var s = Scenario();
        var form = await CompletedConsent(s);
        LogInAsSender(s);
        await Send(s, Consent(form));
        Assert.Equal((EmrFormState.Sent, "Hồ sơ ngoại trú (giả lập)", false), await StateAndPlace(s));

        s.Ctx.Clock.UtcNow = s.Ctx.Clock.UtcNow.AddMinutes(1);
        MoveCk01ToTheInpatientTree(s);

        Assert.Equal((EmrFormState.Sent, "Hồ sơ ngoại trú (giả lập)", false), await StateAndPlace(s));
        Assert.Equal("Phiếu mẫu (giả lập)", (await OnlyItem(s)).DocumentTypeName);
    }

    /// <summary>
    /// HIS đã ghi vào hồ sơ ngoại trú rồi mới mất kết nối, sau đó mẫu đổi sang nội trú: gửi lại thấy file đã có, danh sách và nhật ký ghi chỗ
    /// file đang nằm, kể cả khi giữa chừng còn một lần gửi lại bị lỗi.
    /// </summary>
    [Fact]
    public async Task Resend_AfterThePlaceChanged_SaysWhereHisHasTheFile()
    {
        var s = Scenario();
        var form = await CompletedConsent(s);
        LogInAsSender(s);
        s.Ctx.Emr.Write = new(EmrWriteStatus.Unavailable);
        await Send(s, Consent(form));
        s.Ctx.Emr.Attachments.Add(s.Ctx.Emr.AttachAttempts[0]);
        s.Ctx.Clock.UtcNow = s.Ctx.Clock.UtcNow.AddMinutes(1);
        MoveCk01ToTheInpatientTree(s);
        s.Ctx.Clock.UtcNow = s.Ctx.Clock.UtcNow.AddMinutes(1);
        s.Ctx.Emr.CheckOverride = new(EmrCheckStatus.Unavailable);
        await Send(s, Consent(form));
        s.Ctx.Emr.CheckOverride = null;

        var again = (await Send(s, Consent(form))).Value;

        Assert.Equal("Đã có trên HIS từ lần gửi trước.", again.Items[0].Message);
        Assert.Equal((EmrFormState.Sent, "Hồ sơ ngoại trú (giả lập)", false), await StateAndPlace(s));
        Assert.Equal(("Phiếu mẫu (giả lập)", "Hồ sơ ngoại trú (giả lập)", false), AuditedPlace(s));
        Assert.Single(s.Ctx.Emr.AttachAttempts);
    }

    /// <summary>HIS không nhận, mẫu đổi nơi lưu rồi gửi lại: file vào nơi lưu mới, danh sách và nhật ký ghi chỗ mới, không giữ chỗ của lần lỗi.</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Resend_AfterAFailedWriteAndANewPlace_GoesToTheNewPlace(bool toInpatient)
    {
        var s = Scenario();
        var place = s.Ctx.Store.EmrFilingPlaces.Single(p => p.TemplateCode == "CK-01");
        var outpatient = (Type: new EmrDocumentTypeRef("14", "DEMO", "Phiếu mẫu (giả lập)"), Folder: new EmrFolderRef("43", "Hồ sơ ngoại trú (giả lập)", "PK", false));
        var inpatient = (Type: new EmrDocumentTypeRef("15", "DEMO2", "Phiếu khác (giả lập)"), Folder: new EmrFolderRef("42", "Bệnh án nội trú (giả lập)", "HS", true));
        var (before, after) = toInpatient ? (outpatient, inpatient) : (inpatient, outpatient);
        place.Change(before.Type, before.Folder, s.Ctx.Clock.UtcNow);
        var form = await CompletedConsent(s);
        LogInAsSender(s);
        s.Ctx.Emr.Write = new(EmrWriteStatus.Failed, "mã lỗi 547");
        await Send(s, Consent(form));

        place.Change(after.Type, after.Folder, s.Ctx.Clock.UtcNow);
        Assert.Equal((EmrFormState.Failed, after.Folder.Name, toInpatient), await StateAndPlace(s));
        s.Ctx.Emr.Write = new(EmrWriteStatus.Written);
        await Send(s, Consent(form));

        var written = Assert.Single(s.Ctx.Emr.Attachments);
        Assert.Equal((after.Type.Id, after.Folder.Id, toInpatient ? "301" : null), (written.DocumentTypeId, written.FolderId, written.InpatientId));
        Assert.StartsWith(toInpatient ? "26.000901-" : "TN-0001-", written.FileName, StringComparison.Ordinal);
        Assert.Equal((EmrFormState.Sent, after.Folder.Name, toInpatient), await StateAndPlace(s));
        Assert.Equal(after.Type.Name, (await OnlyItem(s)).DocumentTypeName);
        Assert.Equal((after.Type.Name, after.Folder.Name, toInpatient), AuditedPlace(s));
    }

    /// <summary>Chỗ lưu ghi trong nhật ký của lần gửi được.</summary>
    private static (string? DocumentType, string? Folder, bool? Inpatient) AuditedPlace(ConsentScenario s)
    {
        var details = JsonNode.Parse(Assert.Single(s.Ctx.Store.AuditLogs, a => a.Action == AuditActions.EmrFormSent).Details!)!;
        return ((string?)details["documentType"], (string?)details["folder"], (bool?)details["inpatient"]);
    }

    [Fact]
    public async Task Send_ReopenedAndSignedAgain_IsANewAttachment_AndTheOldOneIsPointedOut()
    {
        var s = Scenario();
        var assessment = await CompletedAssessment(s);
        LogInAsSender(s);
        await Send(s, Assessment(assessment));
        LogInAsNurse(s);
        s.Ctx.CurrentUser.UserId = assessment.CreatedByUserId;
        var service = s.Ctx.CreateOutpatientAssessmentService();
        Assert.True((await service.ReopenAsync(assessment.Id, new("Ghi nhầm cân nặng"), Ct)).IsSuccess);
        LogInAsSender(s);
        var whileOpen = (await Send(s, Assessment(assessment))).Value;

        LogInAsNurse(s);
        s.Ctx.CurrentUser.UserId = assessment.CreatedByUserId;
        s.Ctx.Clock.UtcNow = s.Ctx.Clock.UtcNow.AddMinutes(20);
        Assert.True((await service.CompleteAsync(assessment.Id, new(AdultAnswers(), SignaturePng, false), Ct)).IsSuccess);
        LogInAsSender(s);
        var before = await OnlyItem(s);
        var again = (await Send(s, Assessment(assessment))).Value;

        Assert.Equal(EmrSendOutcome.NotReady, Assert.Single(whileOpen.Items).Outcome);
        Assert.Equal((EmrFormState.Ready, true), (before.State, before.EarlierVersionSent));
        Assert.Equal(EmrSendOutcome.Sent, Assert.Single(again.Items).Outcome);
        Assert.Equal(2, s.Ctx.Emr.Attachments.Select(a => a.AttachmentId).Distinct().Count());
    }

    [Fact]
    public async Task Send_SecondTime_DoesNothing()
    {
        var s = Scenario();
        var form = await CompletedConsent(s);
        LogInAsSender(s);
        await Send(s, Consent(form));

        var again = (await Send(s, Consent(form))).Value;

        Assert.Equal(EmrSendOutcome.AlreadySent, Assert.Single(again.Items).Outcome);
        Assert.Single(s.Ctx.Emr.Attachments);
        Assert.Single(s.Ctx.Emr.Uploads);
    }

    [Fact]
    public async Task Send_AfterAWriteError_ReusesTheUploadedFileAndTheSameAttachmentId()
    {
        var s = Scenario();
        var form = await CompletedConsent(s);
        LogInAsSender(s);
        s.Ctx.Emr.Write = new(EmrWriteStatus.Failed, "câu lệnh SQL lỗi, mã lỗi 515");

        var failed = (await Send(s, Consent(form))).Value;
        var item = await OnlyItem(s);
        s.Ctx.Emr.Write = new(EmrWriteStatus.Written);
        var retried = (await Send(s, Consent(form))).Value;

        Assert.Equal(EmrSendOutcome.Failed, Assert.Single(failed.Items).Outcome);
        Assert.Contains("515", failed.StoppedReason, StringComparison.Ordinal);
        Assert.Equal(EmrFormState.Failed, item.State);
        Assert.Contains("515", item.Note, StringComparison.Ordinal);
        Assert.Equal(EmrSendOutcome.Sent, Assert.Single(retried.Items).Outcome);
        Assert.Single(s.Ctx.Emr.Uploads);
        Assert.Single(s.Ctx.Emr.Checks);
        Assert.Equal(2, s.Ctx.Emr.AttachAttempts.Count);
        Assert.Single(s.Ctx.Emr.AttachAttempts.Select(a => a.AttachmentId).Distinct());
    }

    [Fact]
    public async Task Send_WhenHisAlreadyHasTheInterruptedAttachment_DoesNotAttachTwice()
    {
        var s = Scenario();
        var form = await CompletedConsent(s);
        LogInAsSender(s);
        s.Ctx.Emr.Write = new(EmrWriteStatus.Unavailable);
        await Send(s, Consent(form));
        // HIS thật ra đã ghi trước khi mất kết nối.
        s.Ctx.Emr.Attachments.Add(s.Ctx.Emr.AttachAttempts[0]);
        s.Ctx.Emr.Write = new(EmrWriteStatus.Written);

        var retried = (await Send(s, Consent(form))).Value;

        Assert.Equal((EmrSendOutcome.Sent, "Đã có trên HIS từ lần gửi trước."), (retried.Items[0].Outcome, retried.Items[0].Message));
        Assert.Single(s.Ctx.Emr.AttachAttempts);
        Assert.Equal(EmrSubmissionStatus.Sent, s.Ctx.Store.EmrSubmissions[0].Status);
    }

    [Fact]
    public async Task Send_WhenTheCheckFails_StopsInsteadOfRiskingADuplicate()
    {
        var s = Scenario();
        var form = await CompletedConsent(s);
        LogInAsSender(s);
        s.Ctx.Emr.Write = new(EmrWriteStatus.Unavailable, "quá thời gian chờ, mã lỗi -2");
        var first = (await Send(s, Consent(form))).Value;
        s.Ctx.Emr.CheckOverride = new(EmrCheckStatus.Unavailable, "không kết nối được máy chủ SQL, mã lỗi 10061");

        var retried = (await Send(s, Consent(form))).Value;

        Assert.Equal("Mất kết nối CSDL HIS lúc ghi bản đính kèm (quá thời gian chờ, mã lỗi -2).", first.Items[0].Message);
        Assert.Equal(EmrSendOutcome.Failed, retried.Items[0].Outcome);
        Assert.NotNull(retried.StoppedReason);
        Assert.Single(s.Ctx.Emr.AttachAttempts);
        // Gửi lại vẫn lỗi thì câu báo và ghi chú của phiếu vẫn có lý do để gửi phòng CNTT.
        const string reason = "Không kiểm tra được trên HIS phiếu đã gửi lần trước chưa (không kết nối được máy chủ SQL, mã lỗi 10061).";
        Assert.Equal((reason, reason), (retried.Items[0].Message, s.Ctx.Store.EmrSubmissions.Single().Error));
    }

    [Fact]
    public async Task Send_WhenHisHasFilesOfThatKind_AsksFirst()
    {
        var s = Scenario();
        var form = await CompletedConsent(s);
        LogInAsSender(s);
        s.Ctx.Emr.Record = new(EmrRecordStatus.Found, "101", "201", ExistingDocuments: 2);

        var asked = (await Send(s, Consent(form))).Value;
        var confirmed = (await s.Ctx.CreateEmrFilingService().SendAsync(new([Consent(form)], AllowExisting: true), Ct)).Value;

        Assert.Equal(EmrSendOutcome.NeedsConfirmation, asked.Items[0].Outcome);
        Assert.Contains("2 file", asked.Items[0].Message, StringComparison.Ordinal);
        Assert.Null(asked.StoppedReason);
        Assert.Equal(EmrSendOutcome.Sent, confirmed.Items[0].Outcome);
        Assert.Single(s.Ctx.Emr.Uploads);
    }

    [Theory]
    [InlineData(EmrRecordStatus.NotFound, false)]
    [InlineData(EmrRecordStatus.Ambiguous, false)]
    [InlineData(EmrRecordStatus.Unavailable, true)]
    public async Task Send_WhenTheEncounterCannotBeUsed_UploadsNothing(EmrRecordStatus status, bool stops)
    {
        var s = Scenario();
        var first = await CompletedConsent(s);
        var second = await CompletedConsent(s);
        LogInAsSender(s);
        s.Ctx.Emr.Record = EmrRecordResult.Of(status);

        var result = (await Send(s, Consent(first), Consent(second))).Value;

        Assert.Equal(stops ? 1 : 2, result.Items.Count);
        Assert.All(result.Items, i => Assert.Equal(EmrSendOutcome.Failed, i.Outcome));
        Assert.Equal(stops, result.StoppedReason is not null);
        Assert.Empty(s.Ctx.Emr.Uploads);
        Assert.Empty(s.Ctx.Emr.AttachAttempts);
    }

    [Theory]
    [InlineData(EmrUploadStatus.Failed, false)]
    [InlineData(EmrUploadStatus.Unavailable, true)]
    public async Task Send_WhenTheUploadFails_WritesNothingToHis(EmrUploadStatus status, bool stops)
    {
        var s = Scenario();
        var form = await CompletedConsent(s);
        LogInAsSender(s);
        s.Ctx.Emr.UploadStatus = status;

        var result = (await Send(s, Consent(form))).Value;

        Assert.Equal(EmrSendOutcome.Failed, result.Items[0].Outcome);
        Assert.Equal(stops, result.StoppedReason is not null);
        Assert.Empty(s.Ctx.Emr.AttachAttempts);
    }

    /// <summary>Câu báo kèm lý do ngắn, để người dùng báo đúng việc cho Phòng CNTT (quyết định 200).</summary>
    [Fact]
    public async Task Send_WhenHisGivesAReason_TheMessageCarriesIt()
    {
        var s = Scenario();
        var form = await CompletedConsent(s);
        LogInAsSender(s);
        s.Ctx.Emr.UploadReason = "mã HTTP 404";

        s.Ctx.Emr.UploadStatus = EmrUploadStatus.Unavailable;
        var stopped = (await Send(s, Consent(form))).Value.StoppedReason;
        s.Ctx.Emr.UploadStatus = EmrUploadStatus.Failed;
        var refused = (await Send(s, Consent(form))).Value.Items[0].Message;
        s.Ctx.Emr.Record = EmrRecordResult.Of(EmrRecordStatus.Unavailable, "không kết nối được máy chủ SQL, mã lỗi 10061");
        var notFound = (await Send(s, Consent(form))).Value.StoppedReason;

        Assert.Equal("Không gửi được tệp lên dịch vụ lưu tệp của HIS (mã HTTP 404).", stopped);
        Assert.Equal("Dịch vụ lưu tệp của HIS không nhận tệp này (mã HTTP 404).", refused);
        Assert.Equal("Không tra được lượt tiếp nhận trên HIS (không kết nối được máy chủ SQL, mã lỗi 10061).", notFound);
        Assert.Empty(s.Ctx.Emr.AttachAttempts);
    }

    [Fact]
    public async Task Send_AnAlteredSignedPdf_IsNotSent()
    {
        var s = Scenario();
        var form = await CompletedConsent(s);
        LogInAsSender(s);
        s.Ctx.Documents.Tamper(form.SignedPdfKey!);

        var result = (await Send(s, Consent(form))).Value;

        Assert.Contains("mã băm", result.Items[0].Message, StringComparison.Ordinal);
        Assert.Empty(s.Ctx.Emr.Uploads);
    }

    [Fact]
    public async Task Send_WhileSomeoneElseIsSending_IsRefused_UntilThatAttemptIsStale()
    {
        var s = Scenario();
        var form = await CompletedConsent(s);
        LogInAsSender(s);
        var running = EmrSubmission.Start(
            EmrTarget.Test, EmrFormKind.ConsentForm, form.Id, form.CompletedAtUtc!.Value, Guid.NewGuid(), "Người khác (giả lập)", s.Ctx.Clock.UtcNow);
        s.Ctx.Store.EmrSubmissions.Add(running);

        var busy = (await Send(s, Consent(form))).Value;
        s.Ctx.Clock.UtcNow += EmrSubmission.StaleAfter;
        var item = await OnlyItem(s);
        var taken = (await Send(s, Consent(form))).Value;

        Assert.Equal(EmrSendOutcome.InProgress, busy.Items[0].Outcome);
        Assert.Equal(EmrFormState.Failed, item.State);
        Assert.Equal(EmrSendOutcome.Sent, taken.Items[0].Outcome);
        Assert.Equal(running.AttachmentId, Assert.Single(s.Ctx.Emr.Checks));
    }

    [Fact]
    public async Task Send_WhenTwoPeoplePressAtOnce_TheLoserDoesNotCallHis()
    {
        var s = Scenario();
        var form = await CompletedConsent(s);
        LogInAsSender(s);
        var next = s.Ctx.Store.SaveCount + 1;
        s.Ctx.Store.ConflictOnSave = count => count == next;

        var result = (await Send(s, Consent(form))).Value;

        Assert.Equal(EmrSendOutcome.InProgress, result.Items[0].Outcome);
        Assert.Equal(1, s.Ctx.Store.RejectCount);
        Assert.Empty(s.Ctx.Emr.Lookups);
    }

    [Fact]
    public async Task Send_NeedsTheSwitch_TheServerConfiguration_AndALinkedAccount()
    {
        var s = Scenario(enabled: false);
        var form = await CompletedConsent(s);
        LogInAsSender(s, linked: false);

        var switchedOff = await Send(s, Consent(form));
        s.Ctx.Store.SystemSettings.Add(SystemSetting.Create(SettingKeys.EmrSendEnabled, "true", s.Ctx.Clock.UtcNow));
        var notLinked = await Send(s, Consent(form));
        s.Ctx.Emr.Target = null;
        var notConfigured = await Send(s, Consent(form));

        Assert.Equal("emr.disabled", switchedOff.Error!.Code);
        Assert.Equal("emr.account_not_linked", notLinked.Error!.Code);
        Assert.Equal("emr.not_configured", notConfigured.Error!.Code);
        Assert.Empty(s.Ctx.Store.EmrSubmissions);
    }

    [Fact]
    public async Task Send_ALinkToAnotherHis_DoesNotCount()
    {
        var s = Scenario();
        var form = await CompletedConsent(s);
        var user = LogInAsSender(s, linked: false);
        s.Ctx.Store.HisAccountLinks.Add(HisAccountLink.Create(EmrTarget.Simulated, user.Id, "GIALAP", null, s.Ctx.Clock.UtcNow));

        Assert.Equal("emr.account_not_linked", (await Send(s, Consent(form))).Error!.Code);
    }

    [Fact]
    public async Task Send_FormsOutsideTheUsersReach_AreNotFound()
    {
        var s = Scenario();
        var form = await CompletedConsent(s);
        var assessment = await CompletedAssessment(s);
        LogInAsSender(s, s.Noi);

        var result = (await Send(s, Consent(form), Assessment(assessment), new(EmrFormKind.Assessment, form.Id))).Value;

        Assert.All(result.Items, i => Assert.Equal((EmrSendOutcome.NotFound, (string?)null), (i.Outcome, i.FormNo)));
        Assert.Empty(s.Ctx.Emr.Lookups);
    }

    [Fact]
    public async Task Send_ChecksTheBatch()
    {
        var s = Scenario();
        LogInAsSender(s);
        var same = new EmrFormKey(EmrFormKind.ConsentForm, Guid.NewGuid());

        Assert.Contains("forms", (await Send(s)).Error!.FieldErrors!.Keys);
        Assert.Contains("forms", (await Send(s, same, same)).Error!.FieldErrors!.Keys);
        Assert.Contains("forms", (await Send(
            s, [.. Enumerable.Range(0, 11).Select(_ => new EmrFormKey(EmrFormKind.ConsentForm, Guid.NewGuid()))])).Error!.FieldErrors!.Keys);
        Assert.Contains("forms", (await s.Ctx.CreateEmrFilingService().SendAsync(new(null), Ct)).Error!.FieldErrors!.Keys);
    }

    [Theory]
    [InlineData("TN260901.00001", "99000002", "PDT-2026-000001", "TN260901.00001-99000002-PDT-2026-000001.pdf")]
    [InlineData(" TN/1 ", "BN 2", "PĐ:3", "TN_1-BN_2-P__3.pdf")]
    public void FileName_HasOnlySafeCharacters(string encounterNo, string patientCode, string formNo, string expected) =>
        Assert.Equal(expected, EmrFilingService.FileNameOf(encounterNo, patientCode, formNo));

    // ----- Liên kết tài khoản HIS -----

    [Fact]
    public async Task Link_KeepsOnlyTheEmployee_AndCanBeChangedOrRemoved()
    {
        var s = Scenario();
        var user = LogInAsSender(s, linked: false);
        var service = s.Ctx.CreateHisAccountLinkService();

        var linked = (await service.LinkAsync(new(" nv_demo ", "mat-khau-gia-lap"), Ct)).Value;
        s.Ctx.Emr.Login = new(HisLoginStatus.Success, "702", null);
        var changed = (await service.LinkAsync(new("nv_khac", "mat-khau-gia-lap"), Ct)).Value;

        Assert.Equal((true, "701", "Nhân viên mẫu (giả lập)"), (linked.Linked, linked.EmployeeId, linked.EmployeeName));
        Assert.Equal(("nv_demo", "mat-khau-gia-lap"), s.Ctx.Emr.Logins[0]);
        Assert.Equal((true, "702", (string?)null), (changed.Linked, changed.EmployeeId, changed.EmployeeName));
        Assert.Equal((user.Id, EmrTarget.Test), (s.Ctx.Store.HisAccountLinks.Single().UserId, s.Ctx.Store.HisAccountLinks.Single().Target));
        Assert.False((await service.UnlinkAsync(Ct)).Linked);
        Assert.Empty(s.Ctx.Store.HisAccountLinks);
        Assert.False((await service.UnlinkAsync(Ct)).Linked);
    }

    [Theory]
    [InlineData(HisLoginStatus.Rejected, "validation")]
    [InlineData(HisLoginStatus.Unavailable, "emr.his_unavailable")]
    public async Task Link_WhenHisSaysNo_NothingIsKept(HisLoginStatus status, string code)
    {
        var s = Scenario();
        LogInAsSender(s, linked: false);
        s.Ctx.Emr.Login = HisLoginResult.Of(status);

        var result = await s.Ctx.CreateHisAccountLinkService().LinkAsync(new("nv_demo", "mat-khau-gia-lap"), Ct);

        Assert.StartsWith(code, result.Error!.Code, StringComparison.Ordinal);
        Assert.Empty(s.Ctx.Store.HisAccountLinks);
        var rejections = s.Ctx.Store.AuditLogs.Where(a => a.Action == AuditActions.HisAccountLinkRejected).ToList();
        Assert.Equal(status == HisLoginStatus.Rejected ? 1 : 0, rejections.Count);
        Assert.DoesNotContain(s.Ctx.Store.AuditLogs, a => (a.Details ?? string.Empty).Contains("nv_demo", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData(null, "Không xác thực được với HIS. Thử lại sau ít phút; vẫn lỗi thì báo Phòng CNTT.")]
    [InlineData("mã HTTP 404", "Không xác thực được với HIS (mã HTTP 404). Thử lại sau ít phút; vẫn lỗi thì báo Phòng CNTT.")]
    public async Task Link_WhenHisCannotAnswer_SaysWhy(string? reason, string message)
    {
        var s = Scenario();
        LogInAsSender(s, linked: false);
        s.Ctx.Emr.Login = HisLoginResult.Of(HisLoginStatus.Unavailable, reason);

        var result = await s.Ctx.CreateHisAccountLinkService().LinkAsync(new("nv_demo", "mat-khau-gia-lap"), Ct);

        Assert.Equal(message, result.Error!.Message);
    }

    [Theory]
    [InlineData(" ", "x", "username")]
    [InlineData("nv_demo", "", "password")]
    public async Task Link_NeedsBothValues(string username, string password, string field)
    {
        var s = Scenario();
        LogInAsSender(s, linked: false);

        var result = await s.Ctx.CreateHisAccountLinkService().LinkAsync(new(username, password), Ct);

        Assert.Contains(field, result.Error!.FieldErrors!.Keys);
        Assert.Empty(s.Ctx.Emr.Logins);
    }

    [Fact]
    public void Link_RequestNeverPrintsTheAccount() =>
        Assert.Equal("LinkHisAccountRequest", new LinkHisAccountRequest("nv_demo", "mat-khau-gia-lap").ToString());

    // ----- Công tắc và nơi lưu -----

    [Fact]
    public async Task Switch_IsOffByDefault_AndNeedsAConfiguredServer()
    {
        var s = Scenario(enabled: false);
        var service = s.Ctx.CreateEmrSettingsService();

        Assert.Equal(new EmrSettingsDto(EmrTarget.Test, false, null), await service.GetAsync(Ct));
        Assert.True((await service.UpdateAsync(new(true), Ct)).Value.Enabled);
        Assert.False((await service.UpdateAsync(new(false), Ct)).Value.Enabled);
        s.Ctx.Emr.Target = null;
        Assert.Equal("emr.not_configured", (await service.UpdateAsync(new(true), Ct)).Error!.Code);
        Assert.True((await service.UpdateAsync(new(false), Ct)).IsSuccess);
        Assert.False(await service.IsActiveAsync(Ct));
    }

    [Fact]
    public async Task Places_ListEveryTemplateAndBothAssessments_AndKeepWhatHisReturned()
    {
        var s = Scenario(places: false);
        LogInAsTemplateManager(s);
        var service = s.Ctx.CreateEmrPlaceService();

        var set = (await service.SetAsync(new(EmrFormKind.ConsentForm, " CK-01 ", "14", " 43 "), Ct)).Value;
        await service.SetAsync(new(EmrFormKind.Assessment, OutpatientAssessmentDefinitions.DoctorCode, "15", "44"), Ct);
        AddPlace(s, EmrFormKind.ConsentForm, "TN-01", EmrTarget.Simulated);
        var rows = (await service.ListAsync(Ct)).Value;

        Assert.Equal(("DEMO", "Hồ sơ ngoại trú (giả lập)"), (set.Place!.DocumentTypeCode, set.Place.FolderName));
        Assert.Equal(
            [("CK-01", true), ("TN-01", false), (AssessmentCode, false), (OutpatientAssessmentDefinitions.DoctorCode, true)],
            rows.Select(r => (r.TemplateCode, r.Place is not null)));
        Assert.True((await service.ClearAsync(EmrFormKind.ConsentForm, "CK-01", Ct)).IsSuccess);
        Assert.All((await service.ListAsync(Ct)).Value.Where(r => r.Kind == EmrFormKind.ConsentForm), r => Assert.Null(r.Place));
    }

    [Theory]
    [InlineData(null, "43", "documentTypeId")]
    [InlineData("14", " ", "folderId")]
    [InlineData("99", "43", "documentTypeId")]
    [InlineData("14", "99", "folderId")]
    public async Task Places_OnlyTakeWhatIsInTheHisCatalog(string? documentTypeId, string? folderId, string field)
    {
        var s = Scenario(places: false);
        LogInAsTemplateManager(s);

        var result = await s.Ctx.CreateEmrPlaceService().SetAsync(new(EmrFormKind.ConsentForm, "CK-01", documentTypeId, folderId), Ct);

        Assert.Contains(field, result.Error!.FieldErrors!.Keys);
        Assert.Empty(s.Ctx.Store.EmrFilingPlaces);
    }

    /// <summary>Lúc lưu mà cây nội trú không đọc được: nói lý do thay vì báo vị trí không còn. Mẫu chỉ ở ngoại trú thì không liên quan.</summary>
    [Theory]
    [InlineData("CK-01", "Không thấy vị trí này trên HIS, và chưa lấy được vị trí nội trú (quá thời gian chờ, mã lỗi -2). Tải lại danh mục rồi thử lại.")]
    [InlineData(DefaultConsentTemplates.OutpatientRegistrationCode, "Vị trí này không còn trên cây bệnh án của HIS. Tải lại danh mục rồi chọn lại.")]
    public async Task Places_WhenTheInpatientTreeCannotBeReadWhileSaving_SayWhy(string code, string message)
    {
        var s = Scenario(places: false);
        s.AddHospitalTemplate(DefaultConsentTemplates.OutpatientRegistrationCode);
        LogInAsTemplateManager(s);
        s.Ctx.Emr.Catalog = s.Ctx.Emr.Catalog with
        {
            Folders = [.. s.Ctx.Emr.Catalog.Folders.Where(f => !f.Inpatient)],
            InpatientProblem = "quá thời gian chờ, mã lỗi -2",
        };

        var result = await s.Ctx.CreateEmrPlaceService().SetAsync(new(EmrFormKind.ConsentForm, code, "14", "42"), Ct);

        Assert.Equal([message], result.Error!.FieldErrors!["folderId"]);
    }

    /// <summary>
    /// Giấy cam kết nhập viện chỉ nằm ở cây nội trú; phiếu đăng ký khám, hai phiếu nhận định chỉ ở cây ngoại trú; mẫu khác chọn được cả hai
    /// (quyết định 205). Chọn sai cây thì nơi lưu cũ giữ nguyên.
    /// </summary>
    [Theory]
    [InlineData(EmrFormKind.ConsentForm, DefaultConsentTemplates.InpatientAdmissionCode, true)]
    [InlineData(EmrFormKind.ConsentForm, DefaultConsentTemplates.OutpatientRegistrationCode, false)]
    [InlineData(EmrFormKind.Assessment, OutpatientAssessmentDefinitions.Code, false)]
    [InlineData(EmrFormKind.Assessment, OutpatientAssessmentDefinitions.DoctorCode, false)]
    [InlineData(EmrFormKind.ConsentForm, "CK-01", null)]
    public async Task Places_KeepEachTemplateInItsOwnTree(EmrFormKind kind, string code, bool? inpatient)
    {
        var s = Scenario(places: false);
        s.AddHospitalTemplate(DefaultConsentTemplates.InpatientAdmissionCode);
        s.AddHospitalTemplate(DefaultConsentTemplates.OutpatientRegistrationCode);
        LogInAsTemplateManager(s);
        var service = s.Ctx.CreateEmrPlaceService();

        Assert.Equal(inpatient, (await service.ListAsync(Ct)).Value.Single(r => r.TemplateCode == code).Inpatient);
        // Cây dùng được trước, cây kia sau: mẫu có quy định thì lần chọn sau bị từ chối.
        var first = inpatient ?? false;
        var allowed = (await service.SetAsync(new(kind, code, "14", first ? "42" : "43"), Ct)).Value;
        var other = await service.SetAsync(new(kind, code, "14", first ? "43" : "42"), Ct);

        Assert.Equal((inpatient, first), (allowed.Inpatient, allowed.Place!.FolderInpatient));
        Assert.Equal(inpatient is null, other.IsSuccess);
        if (inpatient is not null)
        {
            var tree = first ? "nội trú" : "ngoại trú";
            Assert.Equal([$"Mẫu phiếu này phải nằm ở cây {tree}. Chọn một vị trí {tree}."], other.Error!.FieldErrors!["folderId"]);
        }

        Assert.Equal(inpatient is null ? !first : first, s.Ctx.Store.EmrFilingPlaces.Single().FolderInpatient);
    }

    /// <summary>Như công cụ ghi file của HIS: xác thực với HIS trước, rồi mới lấy được loại tài liệu và cây bệnh án (quyết định 201).</summary>
    [Theory]
    [InlineData(null)]
    [InlineData(EmrTarget.Simulated)]
    public async Task Catalog_NeedsAnAccountOnThisHis(EmrTarget? linkedTo)
    {
        var s = Scenario();
        LogInAsTemplateManager(s, linkedTo);
        var service = s.Ctx.CreateEmrPlaceService();
        var before = s.Ctx.Store.EmrFilingPlaces.Count;

        var catalog = await service.GetCatalogAsync(Ct);
        var set = await service.SetAsync(new(EmrFormKind.ConsentForm, "TN-01", "14", "43"), Ct);

        Assert.Equal(
            (ErrorType.BusinessRule, "emr.account_not_linked", "Bạn chưa xác thực với HIS. Liên kết tài khoản HIS của bạn rồi lấy lại danh mục."),
            (catalog.Error!.Type, catalog.Error.Code, catalog.Error.Message));
        Assert.Equal("emr.account_not_linked", set.Error!.Code);
        Assert.Equal(before, s.Ctx.Store.EmrFilingPlaces.Count);

        // Xem và bỏ nơi lưu đã chọn không cần đọc HIS.
        Assert.Contains((await service.ListAsync(Ct)).Value, r => r.Place is not null);
        Assert.True((await service.ClearAsync(EmrFormKind.ConsentForm, "CK-01", Ct)).IsSuccess);

        Assert.True((await s.Ctx.CreateHisAccountLinkService().LinkAsync(new("ql_demo", "mat-khau-gia-lap"), Ct)).IsSuccess);
        Assert.Equal(["43", "44", "42"], (await service.GetCatalogAsync(Ct)).Value.Folders.Select(f => f.Id));
        Assert.True((await service.SetAsync(new(EmrFormKind.ConsentForm, "TN-01", "14", "43"), Ct)).IsSuccess);
    }

    [Fact]
    public async Task Places_UnknownTemplate_OrHisNotAnswering_IsAnError()
    {
        var s = Scenario(places: false);
        LogInAsTemplateManager(s);
        var service = s.Ctx.CreateEmrPlaceService();

        Assert.Equal(ErrorType.NotFound, (await service.SetAsync(new(EmrFormKind.ConsentForm, AssessmentCode, "14", "43"), Ct)).Error!.Type);
        Assert.Equal(ErrorType.NotFound, (await service.SetAsync(new(EmrFormKind.Assessment, "CK-01", "14", "43"), Ct)).Error!.Type);
        // Đọc được danh mục mà thiếu cây nội trú thì vẫn chọn nơi lưu ngoại trú được, kèm lý do để báo CNTT.
        s.Ctx.Emr.Catalog = s.Ctx.Emr.Catalog with { InpatientProblem = "không có bảng này, có thể chọn nhầm CSDL, mã lỗi 208" };
        Assert.Equal(s.Ctx.Emr.Catalog.InpatientProblem, (await service.GetCatalogAsync(Ct)).Value.InpatientProblem);
        s.Ctx.Emr.Catalog = EmrCatalog.Unavailable with { Reason = "cây bệnh án: tài khoản SQL chưa có quyền trên bảng, mã lỗi 229" };
        Assert.Equal("emr.unavailable", (await service.SetAsync(new(EmrFormKind.ConsentForm, "CK-01", "14", "43"), Ct)).Error!.Code);
        var unavailable = (await service.GetCatalogAsync(Ct)).Error!;
        Assert.Equal("emr.unavailable", unavailable.Code);
        Assert.Equal(
            "Không lấy được danh mục từ HIS (cây bệnh án: tài khoản SQL chưa có quyền trên bảng, mã lỗi 229). Thử lại sau ít phút; vẫn lỗi thì báo Phòng CNTT.",
            unavailable.Message);
        s.Ctx.Emr.Target = null;
        Assert.Equal("emr.not_configured", (await service.GetCatalogAsync(Ct)).Error!.Code);
        Assert.Equal("emr.not_configured", (await service.ListAsync(Ct)).Error!.Code);
    }
}
