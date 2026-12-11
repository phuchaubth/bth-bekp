using System.Security.Cryptography;
using Consent.Application.Abstractions;
using Consent.Application.Emr;
using Consent.Application.Tests.Fakes;
using Consent.Domain.Auditing;
using Consent.Domain.Authorization;
using Consent.Domain.ConsentForms;
using Consent.Domain.ConsentTemplates;
using Consent.Domain.Identity;
using Consent.Shared;

namespace Consent.Application.Tests;

/// <summary>Gửi PDF phiếu đã ký lên EMR của HIS (quyết định 111). HIS, ký số và dữ liệu đều giả lập.</summary>
public sealed class EmrSubmissionServiceTests
{
    private const string Statement = "Tôi đã nghe, hiểu và đồng ý";
    private const string HisUser = "nv_demo";
    private const string HisPassword = "mat-khau-his-gia-lap";

    private static readonly string SignaturePng = Convert.ToBase64String(TestPng.Signature());

    /// <summary>Hôm nay theo giờ bệnh viện (đồng hồ giả lập: 08:00 UTC ngày 11/11/2026).</summary>
    private static readonly DateOnly Today = new(2026, 11, 11);

    private static readonly CancellationToken Ct = CancellationToken.None;

    /// <summary>Mẫu CK-01 lưu vào loại tài liệu PGL, nút ngoại trú 43 nhóm G1; người bệnh BN000125 có lượt TN-0001 hôm nay.</summary>
    private static ConsentScenario Scenario()
    {
        var s = ConsentScenario.Create();
        s.Ctx.EncounterSource.Add("BN000125", "TN-0001", Today.ToDateTime(new TimeOnly(7, 30)), "Phòng khám 1", "Nguyễn Tiếp Đón (giả lập)");
        s.Ctx.Store.TemplateEmrMappings.Add(TemplateEmrMapping.Create(
            s.Ck01.Id, new("14", "PGL", "Phiếu mẫu (giả lập)"), new("43", "Hồ sơ ngoại trú (giả lập)", "G1"), s.Ctx.Clock.UtcNow));
        return s;
    }

    /// <summary>Tiếp đón lập, cho ký và xác nhận một phiếu CK-01 (gắn lượt tiếp nhận khi có <paramref name="encounterNo"/>).</summary>
    private static async Task<ConsentForm> CompletedCk01(ConsentScenario s, string? encounterNo = "TN-0001")
    {
        if (encounterNo is not null && !s.Ctx.EncounterSource.IsEnabled)
        {
            s.Ctx.TurnOnEncounters();
        }

        s.LogInAs(s.Kkb, SystemRoles.Receptionist);
        var form = (await s.Service.CreateAsync(new(s.Patient.Id, s.Ck01.Id, null), Ct)).Value;
        Assert.True((await s.Service.UpdateAsync(form.Id, new(ConsentScenario.CompleteCk01(), ConsentSignerKind.Patient, null), Ct)).IsSuccess);
        Assert.True((await s.Service.SubmitAsync(form.Id, Ct)).IsSuccess);
        Assert.True((await s.Signing.StartSigningAsync(form.Id, Ct)).IsSuccess);
        var staffLogsInAgain = s.UseSigningToken();
        var signed = await s.Signing.SignAsPatientAsync(form.Id, new(ConsentDecision.Agreed, SignaturePng, Statement), Ct);
        staffLogsInAgain();
        Assert.True(signed.IsSuccess, signed.Error?.Message);
        var completed = await s.Signing.CompleteAsync(
            form.Id, new(SignaturePng, EncounterNo: encounterNo, EncounterDate: encounterNo is null ? null : Today), Ct);
        Assert.True(completed.IsSuccess, completed.Error?.Message);
        return s.Ctx.Store.ConsentForms.Single(f => f.Id == form.Id);
    }

    private static Task<Result<EmrSendResultDto>> Send(ConsentScenario s, params Guid[] formIds) =>
        s.Ctx.CreateEmrSubmissionService().SendAsync(new(formIds, HisUser, HisPassword), Ct);

    private static EmrSubmission SubmissionOf(ConsentScenario s, ConsentForm form) => s.Ctx.Store.EmrSubmissions.Single(e => e.FormId == form.Id);

    [Fact]
    public async Task List_ShowsTodaysCompletedForms_WithWhatIsMissing()
    {
        var s = Scenario();
        var noEncounter = await CompletedCk01(s, encounterNo: null);
        var ready = await CompletedCk01(s);
        s.Ctx.Clock.Advance(TimeSpan.FromMinutes(1));

        var queue = (await s.Ctx.CreateEmrSubmissionService().ListAsync(new(), Ct)).Value;

        Assert.Equal((true, false, 10, false), (queue.Enabled, queue.DigitalSigning, queue.MaxBatch, queue.Truncated));
        Assert.Equal(new DateTimeOffset(2026, 11, 11, 0, 0, 0, TimeSpan.FromHours(7)), queue.From);
        Assert.Equal(s.Ctx.Clock.UtcNow, queue.To);
        Assert.Equal([noEncounter.Id, ready.Id], queue.Items.Select(i => i.FormId));
        var first = queue.Items[0];
        Assert.Equal((EmrReadiness.NoEncounter, "Phiếu chưa gắn lượt tiếp nhận."), (first.Readiness, first.NotReadyReason));
        var second = queue.Items[1];
        Assert.Equal(
            (EmrReadiness.Ready, (string?)null, "TN-0001", "BN000125", "Phiếu mẫu (giả lập)", "Hồ sơ ngoại trú (giả lập)", (EmrSubmissionStatus?)null),
            (second.Readiness, second.NotReadyReason, second.EncounterNo, second.PatientCode, second.DocumentTypeName, second.FolderName, second.Status));
    }

    [Fact]
    public async Task List_TemplateWithoutAnEmrFolder_IsNotReady()
    {
        var s = Scenario();
        var form = await CompletedCk01(s);
        s.Ctx.Store.TemplateEmrMappings.Clear();
        s.Ctx.Clock.Advance(TimeSpan.FromMinutes(1));

        var item = (await s.Ctx.CreateEmrSubmissionService().ListAsync(new(), Ct)).Value.Items.Single();
        var sent = (await Send(s, form.Id)).Value.Items.Single();

        Assert.Equal(EmrReadiness.NoMapping, item.Readiness);
        Assert.Equal((EmrSendOutcome.NotReady, "Mẫu phiếu chưa chọn nơi lưu EMR (Mẫu phiếu → Lưu trữ EMR)."), (sent.Outcome, sent.Message));
        Assert.Empty(s.Ctx.EmrGateway.Uploads);
    }

    [Fact]
    public async Task List_OnlyShowsFormsInTheUsersDepartments()
    {
        var s = Scenario();
        await CompletedCk01(s);
        s.Ctx.Clock.Advance(TimeSpan.FromMinutes(1));

        s.LogIn(s.Noi);
        var otherDepartment = (await s.Ctx.CreateEmrSubmissionService().ListAsync(new(), Ct)).Value;
        s.LogIn(s.Noi, Permissions.ScopeAllDepartments);
        var allDepartments = (await s.Ctx.CreateEmrSubmissionService().ListAsync(new(), Ct)).Value;

        Assert.Empty(otherDepartment.Items);
        Assert.Single(allDepartments.Items);
    }

    [Fact]
    public async Task List_ValidatesTheTimeWindow()
    {
        var s = Scenario();
        s.LogIn(s.Kkb);
        var service = s.Ctx.CreateEmrSubmissionService();
        var now = s.Ctx.Clock.UtcNow;

        var backwards = await service.ListAsync(new(now, now.AddHours(-1)), Ct);
        var tooLong = await service.ListAsync(new(now.AddDays(-32), now), Ct);

        Assert.True(backwards.Error!.FieldErrors!.ContainsKey("to"));
        Assert.True(tooLong.Error!.FieldErrors!.ContainsKey("from"));
    }

    [Fact]
    public async Task Send_AttachesThePdfToTheTemplatesFolder_OnTheEncountersRecord_Once()
    {
        var s = Scenario();
        var form = await CompletedCk01(s);
        var sender = s.LogIn(s.Kkb);

        var result = (await Send(s, form.Id)).Value;

        Assert.Equal("Nhân viên mẫu (giả lập)", result.HisEmployeeName);
        Assert.Null(result.StoppedReason);
        Assert.Equal((EmrSendOutcome.Sent, "Đã gửi lên EMR."), (result.Items.Single().Outcome, result.Items.Single().Message));
        var gateway = s.Ctx.EmrGateway;
        Assert.Equal([(HisUser, HisPassword)], gateway.Logins);
        Assert.Equal([("TN-0001", "BN000125")], gateway.Lookups);
        var fileName = $"TN-0001-BN000125-{form.FormNo}.pdf";
        var upload = Assert.Single(gateway.Uploads);
        Assert.Equal(fileName, upload.FileName);
        Assert.Equal(s.Ctx.Documents.Files[form.SignedPdfKey!], upload.Content);
        var submission = SubmissionOf(s, form);
        Assert.Equal(
            new EmrAttachment(
                submission.AttachmentId, "14", "PGL", "Phiếu mẫu (giả lập)", "43", "G1", "101", "201", "TN-0001", "BN000125", fileName,
                $"TN-0001-BN000125-{form.FormNo}", ".pdf", "https://files.invalid/d/1", "701", "TN-000143G1PGL", form.FormNo, s.Ck01.Name),
            Assert.Single(gateway.Attachments));
        Assert.Equal(
            (EmrSubmissionStatus.Sent, sender.Id, "701", fileName, "https://files.invalid/d/1", form.SignedPdfSha256, false),
            (submission.Status, submission.SentByUserId, submission.HisEmployeeId, submission.FileName, submission.FilePath,
                submission.SentPdfSha256, submission.DigitallySigned));
        var audit = s.Ctx.Store.AuditLogs.Single(a => a.Action == AuditActions.ConsentFormSentToEmr);
        Assert.Equal((form.Id.ToString(), $"Mã đính kèm {submission.AttachmentId}"), (audit.EntityId, audit.Details));

        var again = (await Send(s, form.Id)).Value.Items.Single();
        s.Ctx.Clock.Advance(TimeSpan.FromMinutes(1));
        var listed = (await s.Ctx.CreateEmrSubmissionService().ListAsync(new(), Ct)).Value.Items.Single();

        Assert.Equal(EmrSendOutcome.AlreadySent, again.Outcome);
        Assert.Single(gateway.Uploads);
        Assert.Equal((EmrSubmissionStatus.Sent, sender.FullName, false), (listed.Status, listed.SentByName, listed.InProgress));
    }

    [Fact]
    public async Task Send_WrongHisPassword_IsAFieldError_AndNothingIsSent()
    {
        var s = Scenario();
        var form = await CompletedCk01(s);
        s.Ctx.EmrGateway.Login = HisLoginResult.Of(HisLoginStatus.Rejected);

        var result = await Send(s, form.Id);

        Assert.Equal("Sai tài khoản hoặc mật khẩu HIS.", result.Error!.FieldErrors!["hisPassword"].Single());
        Assert.Empty(s.Ctx.EmrGateway.Lookups);
        Assert.Empty(s.Ctx.Store.EmrSubmissions);
    }

    [Fact]
    public async Task Send_HisLoginUnavailable_OrNotConfigured_IsABusinessRule()
    {
        var s = Scenario();
        var form = await CompletedCk01(s);
        s.Ctx.EmrGateway.Login = HisLoginResult.Of(HisLoginStatus.Unavailable);
        var unavailable = await Send(s, form.Id);
        s.Ctx.EmrGateway.IsEnabled = false;
        var disabled = await Send(s, form.Id);

        Assert.Equal("emr.his_unavailable", unavailable.Error!.Code);
        Assert.Equal("emr.send_disabled", disabled.Error!.Code);
        Assert.Single(s.Ctx.EmrGateway.Logins);
    }

    [Fact]
    public async Task Send_ValidatesTheBatchAndTheCredentials()
    {
        var s = Scenario();
        s.LogIn(s.Kkb);
        var service = s.Ctx.CreateEmrSubmissionService();
        var id = Guid.NewGuid();

        async Task<string> FieldOf(SendToEmrRequest request) =>
            (await service.SendAsync(request, Ct)).Error!.FieldErrors!.Keys.Single();

        Assert.Equal("formIds", await FieldOf(new([], HisUser, HisPassword)));
        Assert.Equal("formIds", await FieldOf(new([id, id], HisUser, HisPassword)));
        Assert.Equal("formIds", await FieldOf(new([.. Enumerable.Range(0, 11).Select(_ => Guid.NewGuid())], HisUser, HisPassword)));
        Assert.Equal("hisUsername", await FieldOf(new([id], " ", HisPassword)));
        Assert.Equal("hisPassword", await FieldOf(new([id], HisUser, "")));
        s.Ctx.DigitalSigner.IsEnabled = true;
        Assert.Equal("serial", await FieldOf(new([id], HisUser, HisPassword, "AB 12", "123456")));
        Assert.Equal("pin", await FieldOf(new([id], HisUser, HisPassword, "AB12", null)));
        Assert.Empty(s.Ctx.EmrGateway.Logins);
    }

    [Fact]
    public async Task Send_UnknownOrUnfinishedForms_AreReported_WithoutTouchingHis()
    {
        var s = Scenario();
        s.LogInAs(s.Kkb, SystemRoles.Receptionist);
        var draft = (await s.Service.CreateAsync(new(s.Patient.Id, s.Ck01.Id, null), Ct)).Value;
        var unknown = Guid.NewGuid();

        var items = (await Send(s, draft.Id, unknown)).Value.Items;

        Assert.Equal([EmrSendOutcome.NotReady, EmrSendOutcome.NotFound], items.Select(i => i.Outcome));
        Assert.Empty(s.Ctx.EmrGateway.Lookups);
        Assert.Empty(s.Ctx.Store.EmrSubmissions);
    }

    [Fact]
    public async Task Send_EncounterNotOnHis_FailsThatForm_AndTheNextFormIsStillSent()
    {
        var s = Scenario();
        var first = await CompletedCk01(s);
        var second = await CompletedCk01(s);
        var gateway = s.Ctx.EmrGateway;
        gateway.Record = EmrRecordResult.Of(EmrRecordStatus.NotFound);
        var result = (await Send(s, first.Id)).Value;
        gateway.Record = new EmrRecordResult(EmrRecordStatus.Found, "101", "201");
        var next = (await Send(s, second.Id)).Value;

        var failed = result.Items.Single();
        Assert.Equal((EmrSendOutcome.Failed, "Không tìm thấy trên HIS lượt tiếp nhận TN-0001 của mã y tế BN000125."), (failed.Outcome, failed.Message));
        Assert.Null(result.StoppedReason);
        Assert.Equal((EmrSubmissionStatus.Failed, failed.Message), (SubmissionOf(s, first).Status, SubmissionOf(s, first).Error));
        Assert.Equal(EmrSendOutcome.Sent, next.Items.Single().Outcome);
    }

    [Fact]
    public async Task Send_FileServiceDown_StopsTheBatch()
    {
        var s = Scenario();
        var first = await CompletedCk01(s);
        var second = await CompletedCk01(s);
        s.Ctx.EmrGateway.UploadStatus = EmrUploadStatus.Unavailable;

        var result = (await Send(s, first.Id, second.Id)).Value;

        Assert.Equal(first.Id, result.Items.Single().FormId);
        Assert.Equal("Không gửi được tệp lên dịch vụ lưu tệp của HIS.", result.StoppedReason);
        Assert.Single(s.Ctx.EmrGateway.Uploads);
        Assert.DoesNotContain(s.Ctx.Store.EmrSubmissions, e => e.FormId == second.Id);
    }

    [Fact]
    public async Task Resend_AfterAnInterruptedWrite_FindsTheAttachmentOnHis_AndDoesNotAttachTwice()
    {
        var s = Scenario();
        var form = await CompletedCk01(s);
        var gateway = s.Ctx.EmrGateway;
        gateway.Write = new EmrWriteResult(EmrWriteStatus.Unavailable);
        var interrupted = (await Send(s, form.Id)).Value;
        // HIS đã ghi xong nhưng phản hồi không về tới phần mềm.
        gateway.Attachments.Add(gateway.AttachAttempts.Single());
        gateway.Write = new EmrWriteResult(EmrWriteStatus.Written);

        var resent = (await Send(s, form.Id)).Value.Items.Single();

        Assert.Equal(EmrSendOutcome.Failed, interrupted.Items.Single().Outcome);
        Assert.Equal("Không kết nối được CSDL HIS để ghi bản đính kèm.", interrupted.StoppedReason);
        Assert.Equal((EmrSendOutcome.Sent, "Đã có trên EMR từ lần gửi trước."), (resent.Outcome, resent.Message));
        Assert.Equal([SubmissionOf(s, form).AttachmentId], gateway.Checks);
        Assert.Single(gateway.Uploads);
        Assert.Single(gateway.AttachAttempts);
        Assert.Equal(EmrSubmissionStatus.Sent, SubmissionOf(s, form).Status);
    }

    [Fact]
    public async Task Resend_AfterAFailedWrite_SendsAgain_WithTheSameAttachmentId()
    {
        var s = Scenario();
        var form = await CompletedCk01(s);
        var gateway = s.Ctx.EmrGateway;
        gateway.Write = new EmrWriteResult(EmrWriteStatus.Failed, "mã lỗi SQL 229");
        var failed = (await Send(s, form.Id)).Value;
        var attachmentId = SubmissionOf(s, form).AttachmentId;
        gateway.Write = new EmrWriteResult(EmrWriteStatus.Written);

        var resent = (await Send(s, form.Id)).Value.Items.Single();

        Assert.Equal("HIS không ghi được bản đính kèm (mã lỗi SQL 229).", failed.StoppedReason);
        Assert.Equal(EmrSendOutcome.Sent, resent.Outcome);
        Assert.Equal(2, gateway.Uploads.Count);
        Assert.Equal(attachmentId, Assert.Single(gateway.Attachments).AttachmentId);
        Assert.Equal("https://files.invalid/d/2", SubmissionOf(s, form).FilePath);
    }

    [Fact]
    public async Task Send_WhileAnotherSendIsRunning_IsNotSentTwice_UntilThatSendIsStale()
    {
        var s = Scenario();
        var form = await CompletedCk01(s);
        var other = s.LogIn(s.Kkb);
        s.Ctx.Store.EmrSubmissions.Add(EmrSubmission.Start(form.Id, other.Id, s.Ctx.Clock.UtcNow));

        var running = (await Send(s, form.Id)).Value.Items.Single();
        s.Ctx.Clock.Advance(EmrSubmission.StaleAfter);
        var afterwards = (await Send(s, form.Id)).Value.Items.Single();

        Assert.Equal(EmrSendOutcome.InProgress, running.Outcome);
        Assert.Equal(EmrSendOutcome.Sent, afterwards.Outcome);
        Assert.Single(s.Ctx.EmrGateway.Checks);
        Assert.Single(s.Ctx.EmrGateway.Attachments);
    }

    [Fact]
    public async Task Send_TwoUsersAtTheSameMoment_OnlyOneSends()
    {
        var s = Scenario();
        var form = await CompletedCk01(s);
        var other = s.LogIn(s.Kkb);
        s.Ctx.Store.EmrSubmissions.Add(EmrSubmission.Start(form.Id, other.Id, s.Ctx.Clock.UtcNow));
        s.Ctx.Store.EmrSubmissionReadIsStale = true;

        var item = (await Send(s, form.Id)).Value.Items.Single();

        Assert.Equal(EmrSendOutcome.InProgress, item.Outcome);
        Assert.Empty(s.Ctx.Store.PendingEmrSubmissions);
        Assert.Empty(s.Ctx.EmrGateway.Lookups);
    }

    [Fact]
    public async Task Send_WithDigitalSigning_SignsWithTheSendersCertificate_AndSendsTheSignedPdf()
    {
        var s = Scenario();
        var form = await CompletedCk01(s);
        s.Ctx.DigitalSigner.IsEnabled = true;

        var result = await s.Ctx.CreateEmrSubmissionService().SendAsync(new([form.Id], HisUser, HisPassword, " ABC123 ", "123456"), Ct);

        Assert.Equal(EmrSendOutcome.Sent, result.Value.Items.Single().Outcome);
        var request = Assert.Single(s.Ctx.DigitalSigner.Requests);
        Assert.Equal(("ABC123", "123456", s.Ctx.Pdf.EmrSignatureBox), (request.Serial, request.Pin, request.Box));
        var signedPdf = FakeDigitalSigner.Signed(s.Ctx.Documents.Files[form.SignedPdfKey!]);
        Assert.Equal(signedPdf, s.Ctx.EmrGateway.Uploads.Single().Content);
        var submission = SubmissionOf(s, form);
        Assert.Equal((true, Convert.ToHexStringLower(SHA256.HashData(signedPdf))), (submission.DigitallySigned, submission.SentPdfSha256));
    }

    [Fact]
    public async Task Send_WrongPin_StopsTheBatch_OnThePinField()
    {
        var s = Scenario();
        var first = await CompletedCk01(s);
        var second = await CompletedCk01(s);
        s.Ctx.DigitalSigner.IsEnabled = true;
        s.Ctx.DigitalSigner.Status = DigitalSignStatus.WrongPin;

        var result = (await s.Ctx.CreateEmrSubmissionService().SendAsync(new([first.Id, second.Id], HisUser, HisPassword, "ABC123", "000000"), Ct)).Value;

        Assert.Equal(("Sai mã PIN chứng thư số.", "pin"), (result.StoppedReason, result.StoppedField));
        Assert.Single(result.Items);
        Assert.Empty(s.Ctx.EmrGateway.Uploads);
    }

    [Fact]
    public async Task Send_TamperedPdf_FailsThatForm_WithoutStoppingTheBatch()
    {
        var s = Scenario();
        var form = await CompletedCk01(s);
        s.Ctx.Documents.Tamper(form.SignedPdfKey!);

        var result = (await Send(s, form.Id)).Value;

        Assert.Equal((EmrSendOutcome.Failed, "PDF đã ký của phiếu không khớp mã băm (file bị sửa)."), (result.Items.Single().Outcome, result.Items.Single().Message));
        Assert.Null(result.StoppedReason);
        Assert.Empty(s.Ctx.EmrGateway.Uploads);
    }

    [Fact]
    public void FileName_KeepsOnlyPortableCharacters_AndParentKeyJoinsTheParts()
    {
        var mapping = TemplateEmrMapping.Create(Guid.NewGuid(), new("14", "PGL", "Phiếu mẫu"), new("43", "Nút", null), DateTimeOffset.UnixEpoch);

        Assert.Equal("TN_26_0001-BN_01-PDT-2026-000001.pdf", EmrSubmissionService.FileNameOf(" TN 26/0001 ", "BN:01", "PDT-2026-000001"));
        Assert.Equal("TN260901.0000143PGL", EmrSubmissionService.ParentKeyOf("TN260901.00001", mapping));
    }

    [Fact]
    public void SendRequest_ToString_HidesThePasswordAndThePin()
    {
        var text = new SendToEmrRequest([Guid.NewGuid()], HisUser, HisPassword, "ABC123", "654321").ToString();

        Assert.DoesNotContain(HisPassword, text, StringComparison.Ordinal);
        Assert.DoesNotContain("654321", text, StringComparison.Ordinal);
    }
}
