using Consent.Application.Abstractions;
using Consent.Application.Emr;
using Consent.Application.Tests.Fakes;
using Consent.Domain.Auditing;
using Consent.Domain.ConsentForms;
using Consent.Domain.Emr;
using Consent.Domain.Identity;
using Consent.Domain.Patients;
using Consent.Domain.Settings;
using static Consent.Application.Tests.Fakes.EmrScenario;

namespace Consent.Application.Tests;

/// <summary>Phần mềm tự gửi PDF phiếu đã ký lên HIS (quyết định 206). HIS, người bệnh, tài khoản đều giả lập.</summary>
public sealed class EmrAutomaticSendingTests
{
    private const string Off = "false";

    private static readonly EmrRecordResult Silent = EmrRecordResult.Of(EmrRecordStatus.Unavailable, "quá thời gian chờ, mã lỗi -2");

    private static EmrSubmission Submission(ConsentScenario s, EmrFormKey key) => s.Ctx.Store.EmrSubmissions.Single(x => x.FormId == key.FormId);

    private static void Advance(ConsentScenario s, double minutes) => s.Ctx.Clock.Advance(TimeSpan.FromMinutes(minutes));

    // ----- Gửi khi tới lượt -----

    [Fact]
    public async Task Run_SendsBothKindsOnceTheWaitIsOver_InEachSignersName()
    {
        var s = Automatic();
        var consent = await CompletedConsent(s);
        LinkSigner(s, consent.HospitalSignature!.UserId, "711");
        var assessment = await CompletedAssessment(s);
        LinkSigner(s, assessment.CompletedByUserId, "712");
        var signers = s.Ctx.Store.Users.TakeLast(2).Select(u => u.FullName).ToList();

        await Run(s, afterMinutes: 14.9);
        Assert.Empty(s.Ctx.Emr.Lookups);

        await Run(s, afterMinutes: 0.1);
        await Run(s, afterMinutes: 60);

        Assert.Equal(["711", "712"], s.Ctx.Emr.Attachments.Select(a => a.EmployeeId));
        Assert.Equal(2, s.Ctx.Emr.Uploads.Count);
        Assert.Equal(
            [(consent.Id, EmrSubmissionStatus.Sent, true, signers[0]), (assessment.Id, EmrSubmissionStatus.Sent, true, signers[1])],
            s.Ctx.Store.EmrSubmissions.Select(x => (x.FormId, x.Status, x.Automatic, x.StartedByName)));
        var audits = s.Ctx.Store.AuditLogs.Where(a => a.Action == AuditActions.EmrFormSent).ToList();
        Assert.Equal([((Guid?)null, "system"), (null, "system")], audits.Select(a => (a.UserId, a.UserName)));
        Assert.Contains("\"automatic\":true", audits[0].Details, StringComparison.Ordinal);
        Assert.Contains($"\"sender\":\"{signers[0]}\"", audits[0].Details, StringComparison.Ordinal);
    }

    /// <summary>Phiếu ký trước lúc bật có thể đã được tải lên HIS bằng tay; phiếu nội trú phải có người bấm; thiếu lượt tiếp nhận thì không gửi được.</summary>
    [Fact]
    public async Task Run_LeavesOlderInpatientAndIncompleteFormsAlone()
    {
        var s = Automatic(startsInMinutes: 1);
        LinkSigner(s, (await CompletedConsent(s)).HospitalSignature!.UserId);
        Advance(s, 1);
        LinkSigner(s, (await CompletedConsent(s, encounterNo: null)).HospitalSignature!.UserId);
        s.Ctx.TurnOnEncounters();
        LinkSigner(s, (await CompletedConsent(s)).HospitalSignature!.UserId);
        MoveCk01ToTheInpatientTree(s);

        await Run(s, afterMinutes: 60);

        Assert.Empty(s.Ctx.Emr.Lookups);
        Assert.Empty(s.Ctx.Store.EmrSubmissions);
    }

    /// <summary>Mỗi lượt lấy nhiều nhất 50 phiếu: phiếu nội trú không tự gửi nên không được chiếm chỗ, làm phiếu ngoại trú ký sau đứng chờ mãi.</summary>
    [Fact]
    public async Task Run_InpatientForms_DoNotTakeTheTurnOfOutpatientOnes()
    {
        var s = Automatic();
        await LinkedConsents(s, 50);
        MoveCk01ToTheInpatientTree(s);
        Advance(s, 1);
        var assessment = await CompletedAssessment(s);
        LinkSigner(s, assessment.CompletedByUserId);

        await Run(s, afterMinutes: 60);

        Assert.Equal(assessment.Id, Assert.Single(s.Ctx.Store.EmrSubmissions).FormId);
    }

    [Theory]
    [InlineData(SettingKeys.EmrSendEnabled)]
    [InlineData(SettingKeys.EmrAutoEnabled)]
    public async Task Run_SwitchedOff_NeverCallsHis(string key)
    {
        var s = Automatic();
        LinkSigner(s, (await CompletedConsent(s)).HospitalSignature!.UserId);
        Set(s, key, Off);

        await Run(s, afterMinutes: 60);

        Assert.Empty(s.Ctx.Emr.Lookups);
        Assert.Empty(s.Ctx.Store.EmrSubmissions);
    }

    /// <summary>Tắt công tắc trong lúc HIS lỗi rồi bật lại: không còn nghỉ theo lần lỗi cũ.</summary>
    [Fact]
    public async Task Run_SwitchedOff_ForgetsTheRest()
    {
        var s = Automatic();
        s.Ctx.EmrQueue.Rest("HIS lỗi (giả lập)", needsFix: true, unanswered: false, s.Ctx.Clock.UtcNow);
        Set(s, SettingKeys.EmrSendEnabled, Off);

        await Run(s);

        Assert.Null(s.Ctx.EmrQueue.Stop);
    }

    [Fact]
    public async Task Run_WaitsForTheSignerToLinkTheirHisAccount()
    {
        var s = Automatic();
        var form = await CompletedConsent(s);
        var signerId = form.HospitalSignature!.UserId;

        await Run(s, afterMinutes: 20);
        Assert.Empty(s.Ctx.Emr.Lookups);

        LinkSigner(s, signerId);
        await Run(s, afterMinutes: 1);

        Assert.Equal(EmrSubmissionStatus.Sent, Submission(s, KeyOf(form)).Status);
    }

    [Fact]
    public async Task Run_WhenTheSignersAccountIsNoLongerUsed_LeavesTheFormToSomeoneElse()
    {
        var s = Automatic();
        var form = await CompletedConsent(s);
        LinkSigner(s, form.HospitalSignature!.UserId);
        s.Ctx.Store.Users.Single(u => u.Id == form.HospitalSignature.UserId).Deactivate();

        await Run(s, afterMinutes: 20);
        LogInAsSender(s);

        Assert.Empty(s.Ctx.Emr.Lookups);
        var item = await OnlyItem(s);
        Assert.Equal((EmrFormState.Ready, "Tài khoản của người ký không còn sử dụng nên phải có người bấm gửi."), (item.State, item.Note));
        Assert.Equal(EmrSendOutcome.Sent, Assert.Single((await Send(s, KeyOf(form))).Value.Items).Outcome);
    }

    /// <summary>
    /// Trong lúc gửi phiếu trước, phiếu sau (đã nằm trong lượt) có thay đổi: phần mềm hỏi lại mọi điều kiện ngay trước khi gửi từng phiếu.
    /// </summary>
    [Theory]
    [InlineData("revoked")]
    [InlineData("reopened")]
    [InlineData("signedAgain")]
    [InlineData("switchedOff")]
    [InlineData("unlinked")]
    [InlineData("deactivated")]
    [InlineData("sentByHand")]
    [InlineData("failedByHand")]
    [InlineData("skipped")]
    [InlineData("movedToTheInpatientTree")]
    public async Task Run_ChecksAgainRightBeforeSendingEachForm(string change)
    {
        var s = Automatic();
        var before = Assert.Single(await LinkedConsents(s, 1));
        Advance(s, 1);
        var consent = change is "reopened" or "signedAgain" ? null : Assert.Single(await LinkedConsents(s, 1));
        var assessment = consent is null ? await CompletedAssessment(s) : null;
        var signerId = consent?.HospitalSignature!.UserId ?? assessment!.CompletedByUserId;
        if (consent is null)
        {
            LinkSigner(s, signerId);
        }

        var changed = false;
        s.Ctx.Emr.OnFindRecord = () =>
        {
            Assert.False(changed, "Phiếu sau không được hỏi HIS.");
            changed = true;
            switch (change)
            {
                case "revoked":
                    consent!.Revoke("Ghi sai hình thức khám", s.Ctx.Clock.UtcNow);
                    break;
                case "reopened":
                    assessment!.Reopen("Ghi nhầm cân nặng", signerId!.Value, "Điều dưỡng (giả lập)", s.Ctx.Clock.UtcNow);
                    break;
                case "signedAgain":
                    // Bản mới phải chờ đủ số phút như mọi phiếu vừa ký.
                    var patient = assessment!.PatientSnapshotJson!;
                    assessment.Reopen("Ghi nhầm cân nặng", signerId!.Value, "Điều dưỡng (giả lập)", s.Ctx.Clock.UtcNow);
                    assessment.Complete(
                        assessment.DataJson, patient, 192, signerId.Value, "Điều dưỡng (giả lập)", null,
                        Convert.FromBase64String(SignaturePng), s.Ctx.Clock.UtcNow);
                    break;
                case "switchedOff":
                    Set(s, SettingKeys.EmrAutoEnabled, Off);
                    break;
                case "unlinked":
                    s.Ctx.Store.HisAccountLinks.RemoveAll(l => l.UserId == signerId);
                    break;
                case "deactivated":
                    s.Ctx.Store.Users.Single(u => u.Id == signerId).Deactivate();
                    break;
                case "movedToTheInpatientTree":
                    s.Ctx.Store.EmrFilingPlaces.RemoveAll(p => p.TemplateCode == "CK-01");
                    AddPlace(s, EmrFormKind.ConsentForm, "CK-01");
                    MoveCk01ToTheInpatientTree(s);
                    break;
                case "skipped":
                    s.Ctx.Store.EmrSubmissions.Add(Skipped(s, consent!));
                    break;
                default:
                    var byHand = EmrSubmission.Start(
                        EmrTarget.Test, EmrFormKind.ConsentForm, consent!.Id, consent.CompletedAtUtc!.Value, Guid.NewGuid(), "Người gửi tay (giả lập)",
                        automatic: false, s.Ctx.Clock.UtcNow);
                    if (change == "failedByHand")
                    {
                        byHand.MarkFailed("HIS đã có 1 file cùng loại (giả lập).", s.Ctx.Clock.UtcNow);
                    }

                    s.Ctx.Store.EmrSubmissions.Add(byHand);
                    break;
            }
        };

        await Run(s, afterMinutes: 20);

        Assert.True(changed);
        Assert.Equal(EmrSubmissionStatus.Sent, Submission(s, KeyOf(before)).Status);
        Assert.Single(s.Ctx.Emr.Attachments);
        Assert.DoesNotContain(s.Ctx.Store.EmrSubmissions, x => x.Automatic && x.FormId != before.Id);
    }

    private static EmrSubmission Skipped(ConsentScenario s, ConsentForm form) => EmrSubmission.StartSkipped(
        EmrTarget.Test, EmrFormKind.ConsentForm, form.Id, form.CompletedAtUtc!.Value, Guid.NewGuid(), "Người gửi tay (giả lập)", "Người bệnh bỏ khám",
        s.Ctx.Clock.UtcNow);

    /// <summary>Phần mềm gặp lỗi với một phiếu vừa được đánh dấu không gửi: không đưa phiếu đó trở lại hàng chờ.</summary>
    [Fact]
    public async Task Run_AnUnexpectedError_DoesNotUndoSomeonesDecisionNotToSend()
    {
        var s = Automatic();
        var form = Assert.Single(await LinkedConsents(s, 1));
        s.Ctx.Store.ConflictOnSave = _ =>
        {
            s.Ctx.Store.ConflictOnSave = null;
            s.Ctx.Store.EmrSubmissions.Clear();
            s.Ctx.Store.EmrSubmissions.Add(Skipped(s, form));
            throw new InvalidOperationException("mất kết nối CSDL (giả lập)");
        };

        await Assert.ThrowsAsync<AggregateException>(() => Run(s, afterMinutes: 15));

        var submission = Submission(s, KeyOf(form));
        Assert.Equal((EmrSubmissionStatus.Skipped, "Người bệnh bỏ khám"), (submission.Status, submission.Error));
    }

    // ----- HIS lỗi -----

    /// <summary>
    /// HIS tắt: thử hai phiếu là đủ biết, cả hàng nghỉ 5 phút; phiếu đã thử xuống cuối hàng (30 phút), phiếu chưa thử được dùng để dò lại, vẫn lỗi
    /// thì nghỉ 10 phút. HIS chạy lại thì gửi hết, giữ mã đính kèm cũ.
    /// </summary>
    [Fact]
    public async Task Run_WhenHisIsDown_RestsLongerAndLonger_ThenSendsEverythingOnce()
    {
        var s = Automatic();
        var working = s.Ctx.Emr.Record;
        var forms = await LinkedConsents(s, 3);
        s.Ctx.Emr.Record = Silent;

        await Run(s, afterMinutes: 15);

        Assert.Equal(2, s.Ctx.Emr.Lookups.Count);
        var stop = s.Ctx.EmrQueue.Stop!;
        Assert.Equal(
            (s.Ctx.Clock.UtcNow, TimeSpan.FromMinutes(5), "Không tra được lượt tiếp nhận trên HIS (quá thời gian chờ, mã lỗi -2).", false),
            (stop.SinceUtc, stop.NextTryAtUtc - s.Ctx.Clock.UtcNow, stop.Reason, stop.NeedsFix));
        var first = Submission(s, KeyOf(forms[0]));
        Assert.Equal((EmrSubmissionStatus.Waiting, s.Ctx.Clock.UtcNow.AddMinutes(30)), (first.Status, first.NextAttemptAtUtc));
        var attachmentIds = s.Ctx.Store.EmrSubmissions.Select(x => x.AttachmentId).ToList();

        await Run(s, afterMinutes: 4);
        Assert.Equal(2, s.Ctx.Emr.Lookups.Count);

        await Run(s, afterMinutes: 1);
        Assert.Equal(3, s.Ctx.Emr.Lookups.Count);
        Assert.Equal((stop.SinceUtc, TimeSpan.FromMinutes(10)), (s.Ctx.EmrQueue.Stop!.SinceUtc, s.Ctx.EmrQueue.Stop.NextTryAtUtc - s.Ctx.Clock.UtcNow));

        s.Ctx.Emr.Record = working;
        await Run(s, afterMinutes: 40);

        Assert.Null(s.Ctx.EmrQueue.Stop);
        Assert.All(s.Ctx.Store.EmrSubmissions, x => Assert.Equal(EmrSubmissionStatus.Sent, x.Status));
        Assert.Equal(3, s.Ctx.Emr.Attachments.Count);
        Assert.Equal(attachmentIds, s.Ctx.Store.EmrSubmissions.Take(2).Select(x => x.AttachmentId));
    }

    /// <summary>Phiếu gắn sai lượt tiếp nhận thì chỉ phiếu đó chờ người xem, không tự gửi lại; phiếu khác vẫn lên HIS.</summary>
    [Fact]
    public async Task Run_AFormWithItsOwnProblem_DoesNotHoldUpTheOthers()
    {
        var s = Automatic();
        var working = s.Ctx.Emr.Record;
        var forms = await LinkedConsents(s, 3);
        s.Ctx.Emr.OnFindRecord = () =>
            s.Ctx.Emr.Record = s.Ctx.Emr.Lookups.Count == 0 ? EmrRecordResult.Of(EmrRecordStatus.NotFound) : working;

        await Run(s, afterMinutes: 15);
        await Run(s, afterMinutes: 600);

        Assert.Equal([EmrSubmissionStatus.Failed, EmrSubmissionStatus.Sent, EmrSubmissionStatus.Sent], forms.Select(f => Submission(s, KeyOf(f)).Status));
        Assert.Equal("HIS không có lượt tiếp nhận TN-0001 của mã y tế BN000125.", Submission(s, KeyOf(forms[0])).Error);
        Assert.Equal(3, s.Ctx.Emr.Lookups.Count);
        Assert.Null(s.Ctx.EmrQueue.Stop);
    }

    /// <summary>
    /// HIS từ chối một phiếu (chưa rõ lỗi của phiếu hay của cấu hình) mà vẫn nhận phiếu khác: là lỗi của riêng phiếu, cả lượt vẫn chạy hết và hàng không nghỉ.
    /// </summary>
    [Fact]
    public async Task Run_WhenHisRefusesSomeButTakesOthers_KeepsGoing()
    {
        var s = Automatic();
        var forms = await LinkedConsents(s, 5);
        s.Ctx.Emr.OnFindRecord = () => s.Ctx.Emr.Write = s.Ctx.Emr.Lookups.Count % 2 == 0
            ? new(EmrWriteStatus.Failed, "câu lệnh SQL lỗi, mã lỗi 515", EmrFault.Unclear)
            : new(EmrWriteStatus.Written);

        await Run(s, afterMinutes: 15);

        const EmrSubmissionStatus Sent = EmrSubmissionStatus.Sent, Waiting = EmrSubmissionStatus.Waiting;
        Assert.Equal([Waiting, Sent, Waiting, Sent, Waiting], forms.Select(f => Submission(s, KeyOf(f)).Status));
        Assert.Null(s.Ctx.EmrQueue.Stop);
    }

    /// <summary>
    /// Dịch vụ lưu tệp từ chối mọi tệp (chẳng hạn HIS vừa cập nhật): hai phiếu là đủ biết, cả hàng nghỉ; sửa xong thì phiếu nào cũng tự lên, không phải
    /// bấm lại từng phiếu.
    /// </summary>
    [Fact]
    public async Task Run_WhenTheFileServiceRefusesEveryFile_RestsAndSendsThemLater()
    {
        var s = Automatic();
        var forms = await LinkedConsents(s, 5);
        (s.Ctx.Emr.UploadStatus, s.Ctx.Emr.UploadReason) = (EmrUploadStatus.Failed, "mã HTTP 400");

        await Run(s, afterMinutes: 15);

        Assert.Equal(2, s.Ctx.Emr.Uploads.Count);
        Assert.Equal("Dịch vụ lưu tệp của HIS không nhận tệp này (mã HTTP 400).", s.Ctx.EmrQueue.Stop!.Reason);

        s.Ctx.Emr.UploadStatus = EmrUploadStatus.Uploaded;
        await Run(s, afterMinutes: 30);

        Assert.All(forms, f => Assert.Equal(EmrSubmissionStatus.Sent, Submission(s, KeyOf(f)).Status));
        Assert.Null(s.Ctx.EmrQueue.Stop);
    }

    /// <summary>
    /// Phiếu thử lại gặp vấn đề của riêng nó: HIS đã trả lời, nên dừng vì tra không được thì hết dừng, không báo nhầm. Dừng ở bước tải tệp hay ghi thì
    /// chưa biết đã hết lỗi chưa, nên vẫn nhớ dừng từ lúc nào để còn báo người phụ trách.
    /// </summary>
    [Theory]
    [InlineData("tra", false)]
    [InlineData("tải tệp", true)]
    [InlineData("ghi", true)]
    public async Task Run_WhenHisAnswersAgain_ButThatFormMustBeLookedAt_EndsTheStopOnlyIfAskingHadFailed(string failedStep, bool stillStopped)
    {
        var s = Automatic();
        var form = Assert.Single(await LinkedConsents(s, 1));
        var working = s.Ctx.Emr.Record;
        switch (failedStep)
        {
            case "tra":
                s.Ctx.Emr.Record = EmrRecordResult.Of(EmrRecordStatus.Unavailable, "thiếu quyền, mã lỗi 229", EmrFault.Configuration);
                break;
            case "tải tệp":
                s.Ctx.Emr.UploadStatus = EmrUploadStatus.Unavailable;
                break;
            default:
                s.Ctx.Emr.Write = new(EmrWriteStatus.Failed, "thiếu quyền, mã lỗi 229", EmrFault.Configuration);
                break;
        }

        await Run(s, afterMinutes: 15);
        var since = s.Ctx.EmrQueue.Stop!.SinceUtc;

        s.Ctx.Emr.Record = working with { ExistingDocuments = 1 };
        await Run(s, afterMinutes: 30);

        Assert.Equal(EmrSubmissionStatus.Failed, Submission(s, KeyOf(form)).Status);
        Assert.Equal(stillStopped ? since : null, s.Ctx.EmrQueue.Stop?.SinceUtc);
    }

    /// <summary>
    /// Đang dừng vì thiếu quyền, sửa xong thì có người gửi tay thử một phiếu ngoại trú: qua đủ các bước của việc tự gửi nên hết dừng, không báo nhầm người
    /// phụ trách. Phiếu vào bệnh án nội trú dùng câu lệnh khác, phiếu HIS đã có từ lần trước thì chưa ghi gì, nên chưa nói được gì.
    /// </summary>
    [Theory]
    [InlineData("ngoại trú", true)]
    [InlineData("nội trú", false)]
    [InlineData("HIS đã có", false)]
    public async Task SendByHand_EndsTheStop_OnlyWhenItTakesTheSameStepsAsTheQueue(string form, bool ended)
    {
        var s = Automatic();
        var consent = Assert.Single(await LinkedConsents(s, 1));
        var working = s.Ctx.Emr.Write;
        s.Ctx.Emr.Write = new(EmrWriteStatus.Failed, "thiếu quyền, mã lỗi 229", EmrFault.Configuration);
        await Run(s, afterMinutes: 15);
        var since = s.Ctx.EmrQueue.Stop!.SinceUtc;
        s.Ctx.Emr.Write = working;
        if (form == "nội trú")
        {
            MoveCk01ToTheInpatientTree(s);
        }
        else if (form == "HIS đã có")
        {
            s.Ctx.Emr.Attachments.AddRange(s.Ctx.Emr.AttachAttempts);
        }

        Advance(s, 1);
        LogInAsSender(s);
        Assert.Equal(EmrSendOutcome.Sent, Assert.Single((await Send(s, KeyOf(consent))).Value.Items).Outcome);

        Assert.Equal(ended ? null : since, s.Ctx.EmrQueue.Stop?.SinceUtc);
    }

    [Fact]
    public async Task Run_WhenHisDeniesTheWrite_StopsAfterTwo_AndSaysSomeoneMustFixIt()
    {
        var s = Automatic();
        await LinkedConsents(s, 3);
        s.Ctx.Emr.Write = new(EmrWriteStatus.Failed, "thiếu quyền, mã lỗi 229", EmrFault.Configuration);

        await Run(s, afterMinutes: 15);

        Assert.Equal(2, s.Ctx.Emr.AttachAttempts.Count);
        Assert.True(s.Ctx.EmrQueue.Stop!.NeedsFix);
        Assert.Equal("HIS không ghi được bản đính kèm (thiếu quyền, mã lỗi 229).", s.Ctx.EmrQueue.Stop.Reason);
    }

    /// <summary>
    /// Không ai xem danh sách trước khi phần mềm gửi, nên máy chủ phải trả lời được HIS đã có file cùng loại chưa; người gửi tay thì tự chịu trách nhiệm xem.
    /// Gửi tay được không có nghĩa là lỗi này đã hết: hàng thử lại ngay nhưng vẫn nhớ đã dừng từ lúc nào để còn báo người phụ trách.
    /// </summary>
    [Fact]
    public async Task Run_NeedsToKnowWhatHisAlreadyHas()
    {
        var s = Automatic();
        s.Ctx.Emr.Record = s.Ctx.Emr.Record with { ExistingDocuments = null };
        var form = await CompletedConsent(s);
        LinkSigner(s, form.HospitalSignature!.UserId);

        await Run(s, afterMinutes: 15);

        Assert.Empty(s.Ctx.Emr.Uploads);
        Assert.True(s.Ctx.EmrQueue.Stop!.NeedsFix);
        Assert.Contains("ExistingDocuments", s.Ctx.EmrQueue.Stop.Reason, StringComparison.Ordinal);
        var since = s.Ctx.EmrQueue.Stop.SinceUtc;
        Advance(s, 1);
        LogInAsSender(s);
        Assert.Equal(EmrSendOutcome.Sent, Assert.Single((await Send(s, KeyOf(form))).Value.Items).Outcome);
        Assert.Equal((since, s.Ctx.Clock.UtcNow, true), (s.Ctx.EmrQueue.Stop!.SinceUtc, s.Ctx.EmrQueue.Stop.NextTryAtUtc, s.Ctx.EmrQueue.Stop.NeedsFix));
    }

    /// <summary>HIS có sẵn file cùng loại do người khác tải lên bằng tay: để người xem, không gửi chồng, cũng không hỏi HIS mãi.</summary>
    [Fact]
    public async Task Run_WhenHisAlreadyHasThatKindOfFile_LeavesItToSomeone()
    {
        var s = Automatic();
        s.Ctx.Emr.Record = s.Ctx.Emr.Record with { ExistingDocuments = 1 };
        var form = await CompletedConsent(s);
        LinkSigner(s, form.HospitalSignature!.UserId);

        await Run(s, afterMinutes: 15);
        await Run(s, afterMinutes: 600);

        Assert.Empty(s.Ctx.Emr.Uploads);
        Assert.Single(s.Ctx.Emr.Lookups);
        var submission = Submission(s, KeyOf(form));
        Assert.Equal(EmrSubmissionStatus.Failed, submission.Status);
        Assert.StartsWith(
            "HIS đã có 1 file cùng loại ở vị trí Hồ sơ ngoại trú (giả lập) của lượt tiếp nhận này.", submission.Error, StringComparison.Ordinal);
        Assert.Null(s.Ctx.EmrQueue.Stop);
    }

    /// <summary>Phiếu nhận định mở lại rồi ký lại: file HIS đang có là bản trước của chính phần mềm nên bản mới vẫn tự lên.</summary>
    [Fact]
    public async Task Run_AFormSignedAgain_IsSentAsANewFile_AndTheOldOneMustBeRemoved()
    {
        var s = Automatic();
        var assessment = await CompletedAssessment(s);
        LinkSigner(s, assessment.CompletedByUserId);
        await Run(s, afterMinutes: 15);
        await Reopen(s, assessment);
        LinkSigner(s, s.Ctx.CurrentUser.UserId, "713");
        Assert.True((await s.Ctx.CreateOutpatientAssessmentService().CompleteAsync(assessment.Id, new(AdultAnswers(), SignaturePng, false), Ct)).IsSuccess);
        s.Ctx.Emr.Record = s.Ctx.Emr.Record with { ExistingDocuments = 1 };

        await Run(s, afterMinutes: 15);

        Assert.Equal(["711", "713"], s.Ctx.Emr.Attachments.Select(a => a.EmployeeId));
        LogInAsSender(s);
        var removal = Assert.Single(await s.Ctx.CreateEmrReconciliation().ListRemovalsAsync(Ct));
        Assert.Equal((EmrRemovalCause.SignedAgain, s.Ctx.Emr.Attachments[0].AttachmentId), (removal.Cause, removal.AttachmentId));
    }

    /// <summary>Ghi được mà HIS chưa kịp trả lời: lần sau hỏi HIS theo mã đính kèm, không ghi thêm bản nữa.</summary>
    [Fact]
    public async Task Run_WhenTheReplyToAWriteWasLost_AsksHisInsteadOfWritingAgain()
    {
        var s = Automatic();
        var form = await CompletedConsent(s);
        LinkSigner(s, form.HospitalSignature!.UserId);
        s.Ctx.Emr.Write = new(EmrWriteStatus.Unavailable, "mất kết nối");
        await Run(s, afterMinutes: 15);
        s.Ctx.Emr.Attachments.AddRange(s.Ctx.Emr.AttachAttempts);

        await Run(s, afterMinutes: 30);

        Assert.Equal(EmrSubmissionStatus.Sent, Submission(s, KeyOf(form)).Status);
        Assert.Single(s.Ctx.Emr.AttachAttempts);
        Assert.Single(s.Ctx.Emr.Lookups);
    }

    /// <summary>
    /// Người này ghi được mà mất trả lời, lần sau người khác (hoặc phần mềm) thử lại thì HIS báo đã có: file trên HIS đứng tên người ghi, phần mềm phải nói
    /// đúng tên đó, kể cả khi giữa chừng có lần thử không hỏi được HIS. HIS chưa ghi thật thì người ghi lại đứng tên.
    /// </summary>
    [Theory]
    [InlineData(false, true)]
    [InlineData(true, true)]
    [InlineData(false, false)]
    [InlineData(true, false)]
    public async Task ALostReply_IsCreditedToWhoeverWroteTheFile(bool queueFirst, bool hisHasIt)
    {
        var s = Automatic();
        var form = await CompletedConsent(s);
        var signer = s.Ctx.Store.Users.Single(u => u.Id == form.HospitalSignature!.UserId);
        LinkSigner(s, signer.Id);
        var written = s.Ctx.Emr.Write;
        s.Ctx.Emr.Write = new(EmrWriteStatus.Unavailable, "mất kết nối");
        var first = await Try(queue: queueFirst);
        if (hisHasIt)
        {
            s.Ctx.Emr.Attachments.AddRange(s.Ctx.Emr.AttachAttempts);
        }

        (s.Ctx.Emr.Write, s.Ctx.Emr.CheckOverride) = (written, new(EmrCheckStatus.Unavailable, "không kết nối được"));
        await Try(queue: !queueFirst);
        s.Ctx.Emr.CheckOverride = null;

        var last = await Try(queue: !queueFirst);

        var writer = hisHasIt ? first : last;
        var submission = Submission(s, KeyOf(form));
        Assert.Equal(hisHasIt ? 1 : 2, s.Ctx.Emr.AttachAttempts.Count);
        Assert.Equal(
            (EmrSubmissionStatus.Sent, writer.Id, writer.FullName, hisHasIt == queueFirst, s.Ctx.Emr.AttachAttempts[^1].EmployeeId),
            (submission.Status, submission.StartedByUserId, submission.StartedByName, submission.Automatic, submission.HisEmployeeId));

        async Task<User> Try(bool queue)
        {
            Advance(s, 60);
            if (queue)
            {
                await Run(s);
                return signer;
            }

            var sender = LogInAsSender(s);
            await Send(s, KeyOf(form));
            return sender;
        }
    }

    /// <summary>
    /// Lần ghi chưa rõ kết quả mà phiếu đã mở lại thì không ai gửi lại nữa: hỏi HIS, có thì đưa vào danh sách cần gỡ, không có thì thôi.
    /// </summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Run_AnUnconfirmedWriteOfAFormSinceReopened_IsCheckedOnHis(bool onHis)
    {
        var s = Automatic();
        var assessment = await CompletedAssessment(s);
        LinkSigner(s, assessment.CompletedByUserId);
        s.Ctx.Emr.Write = new(EmrWriteStatus.Unavailable, "mất kết nối");
        await Run(s, afterMinutes: 15);
        await Reopen(s, assessment);
        s.Ctx.Emr.CheckOverride = new(EmrCheckStatus.Unavailable, "không kết nối được");
        await Run(s, afterMinutes: 5);
        var asked = s.Ctx.Emr.Checks.Count;
        Assert.Equal(("Không kiểm tra được trên HIS phiếu đã gửi lần trước chưa (không kết nối được).", EmrSubmissionStatus.Waiting),
            (s.Ctx.EmrQueue.Stop!.Reason, Submission(s, KeyOf(assessment)).Status));
        s.Ctx.Emr.CheckOverride = null;
        if (onHis)
        {
            s.Ctx.Emr.Attachments.AddRange(s.Ctx.Emr.AttachAttempts);
        }

        await Run(s, afterMinutes: 60);
        Assert.Null(s.Ctx.EmrQueue.Stop);
        await Run(s, afterMinutes: 60);

        Assert.Equal(1, asked);
        Assert.Equal(2, s.Ctx.Emr.Checks.Count);
        Assert.Single(s.Ctx.Emr.AttachAttempts);
        Assert.Equal(onHis ? EmrSubmissionStatus.Sent : EmrSubmissionStatus.Skipped, Submission(s, KeyOf(assessment)).Status);
        LogInAsSender(s);
        Assert.Equal(onHis ? 1 : 0, (await s.Ctx.CreateEmrReconciliation().ListRemovalsAsync(Ct)).Count);
    }

    /// <summary>Phần mềm gặp lỗi không lường trước ở một phiếu: phiếu đó xuống cuối hàng và nói rõ, các phiếu khác vẫn gửi, lỗi vẫn báo ra nhật ký.</summary>
    [Fact]
    public async Task Run_AnUnexpectedError_PutsThatFormAtTheBack_AndIsReported()
    {
        var s = Automatic();
        var forms = await LinkedConsents(s, 2);
        var calls = 0;
        s.Ctx.Emr.OnFindRecord = () =>
        {
            if (++calls == 1)
            {
                throw new InvalidOperationException("lỗi không lường trước (giả lập)");
            }
        };

        var error = await Assert.ThrowsAsync<AggregateException>(() => Run(s, afterMinutes: 15));

        Assert.Equal("lỗi không lường trước (giả lập)", Assert.Single(error.InnerExceptions).Message);
        var broken = Submission(s, KeyOf(forms[0]));
        Assert.Equal((EmrSubmissionStatus.Waiting, s.Ctx.Clock.UtcNow.AddMinutes(30)), (broken.Status, broken.NextAttemptAtUtc));
        Assert.StartsWith("Phần mềm gặp lỗi khi gửi phiếu này", broken.Error, StringComparison.Ordinal);
        Assert.Equal(EmrSubmissionStatus.Sent, Submission(s, KeyOf(forms[1])).Status);
    }

    /// <summary>
    /// Hồ sơ chưa có mã y tế: lấy từ HIS lúc gửi; HIS không có thì người phụ trách phải xem; HIS không trả lời thì gửi lại sau. Tra mã không phải là gửi,
    /// nên không vì thế mà coi hàng đang dừng là đã hết lỗi.
    /// </summary>
    [Theory]
    [InlineData("found", EmrSubmissionStatus.Sent)]
    [InlineData("missing", EmrSubmissionStatus.Failed)]
    [InlineData("unavailable", EmrSubmissionStatus.Waiting)]
    public async Task Run_WithoutAPatientCode_TakesItFromHis(string his, EmrSubmissionStatus expected)
    {
        var s = Automatic();
        var form = await CompletedConsent(s);
        LinkSigner(s, form.HospitalSignature!.UserId);
        s.Patient.Update(
            new PatientDetails(
                s.Patient.FullName, s.Patient.DateOfBirth, s.Patient.Gender, s.Patient.CitizenId, null, null, s.Patient.PermanentAddress, null, null, "Kinh", null,
                "Việt Nam", null, PatientCode: null),
            s.Ctx.Clock.UtcNow);
        if (his == "found")
        {
            s.Ctx.EncounterSource.Add("036188000125", "TN-0001", Today.ToDateTime(new TimeOnly(7, 30)), hisPatientCode: "BN000125");
        }

        s.Ctx.EncounterSource.Unavailable = his == "unavailable";
        s.Ctx.EmrQueue.Rest("thiếu quyền (giả lập)", needsFix: true, unanswered: true, s.Ctx.Clock.UtcNow);

        await Run(s, afterMinutes: 15);

        Assert.Equal(expected, Submission(s, KeyOf(form)).Status);
        Assert.Equal(his == "found" ? 1 : 0, s.Ctx.Emr.Attachments.Count);
        Assert.Equal(his == "found", s.Ctx.EmrQueue.Stop is null);
    }

    /// <summary>Phiếu càng để lâu càng thử thưa; quá 30 ngày thì thôi tự gửi.</summary>
    [Theory]
    [InlineData(5.9, 0.5)]
    [InlineData(6, 2.0)]
    [InlineData(23.9, 2.0)]
    [InlineData(24, 6.0)]
    [InlineData(700, 6.0)]
    [InlineData(721, null)]
    public async Task Run_TriesOldFormsLessOften_AndGivesUpAfterThirtyDays(double ageHours, double? nextInHours)
    {
        var s = Automatic();
        var form = Assert.Single(await LinkedConsents(s, 1));
        s.Ctx.Emr.Record = Silent;

        await Run(s, afterMinutes: ageHours * 60);

        var submission = s.Ctx.Store.EmrSubmissions.Find(x => x.FormId == form.Id);
        Assert.Equal(nextInHours, (submission?.NextAttemptAtUtc - s.Ctx.Clock.UtcNow)?.TotalHours);
    }

    // ----- Gửi tay khi đang tự gửi -----

    /// <summary>Bấm gửi tay lúc HIS lỗi: phiếu thuộc diện tự gửi thì phần mềm gửi lại; phiếu nội trú không thuộc diện đó nên báo lỗi để người xem.</summary>
    [Theory]
    [InlineData(false, EmrFormState.Waiting)]
    [InlineData(true, EmrFormState.Failed)]
    public async Task SendByHand_WhenHisIsDown_OnlyRetriesWhatSendsItself(bool inpatient, EmrFormState expected)
    {
        var s = Automatic();
        var form = await CompletedConsent(s);
        LinkSigner(s, form.HospitalSignature!.UserId);
        if (inpatient)
        {
            MoveCk01ToTheInpatientTree(s);
        }

        LogInAsSender(s);
        s.Ctx.Emr.UploadStatus = EmrUploadStatus.Unavailable;

        var result = (await Send(s, KeyOf(form))).Value;

        Assert.Equal(EmrSendOutcome.Failed, Assert.Single(result.Items).Outcome);
        Assert.NotNull(result.StoppedReason);
        var item = await OnlyItem(s);
        Assert.Equal((expected, "Không gửi được tệp lên dịch vụ lưu tệp của HIS."), (item.State, item.Note));
        Assert.Equal(inpatient ? null : s.Ctx.Clock.UtcNow.AddMinutes(30), item.PlannedAtUtc);
    }

    // ----- Trạng thái -----

    [Fact]
    public async Task List_SaysWhereEachFormIs_AndWhenItWillGo()
    {
        var s = Automatic();
        var linked = await CompletedConsent(s);
        LinkSigner(s, linked.HospitalSignature!.UserId);
        var unlinked = await CompletedAssessment(s);
        var signer = s.Ctx.Store.Users[^1];
        LogInAsSender(s);

        async Task<EmrFormDto> Item(Guid id) =>
            (await s.Ctx.CreateEmrFilingService().ListAsync(new(), Ct)).Value.Items.Single(i => i.FormId == id);

        var waiting = await Item(linked.Id);
        var awaiting = await Item(unlinked.Id);
        Assert.Equal((EmrFormState.Waiting, null, linked.CompletedAtUtc!.Value.AddMinutes(15)), (waiting.State, waiting.Note, waiting.PlannedAtUtc));
        Assert.Equal((EmrFormState.AwaitingLink, $"Chờ {signer.FullName} liên kết tài khoản HIS.", null), (awaiting.State, awaiting.Note, awaiting.PlannedAtUtc));

        // Hàng đang nghỉ lâu hơn thời gian chờ thì giờ dự kiến lùi theo.
        s.Ctx.EmrQueue.Rest("HIS lỗi (giả lập)", needsFix: false, unanswered: true, s.Ctx.Clock.UtcNow.AddMinutes(20));
        Assert.Equal(s.Ctx.EmrQueue.Stop!.NextTryAtUtc, (await Item(linked.Id)).PlannedAtUtc);

        MoveCk01ToTheInpatientTree(s);
        Assert.Equal((EmrFormState.Ready, "Phiếu vào bệnh án nội trú nên phải có người bấm gửi."), ((await Item(linked.Id)).State, (await Item(linked.Id)).Note));
    }

    [Fact]
    public async Task List_DescribesTheQueue_AndCanLeaveOutWhatHisHas()
    {
        var s = Automatic();
        var sent = await CompletedConsent(s);
        LinkSigner(s, sent.HospitalSignature!.UserId);
        await Run(s, afterMinutes: 15);
        var ranAt = s.Ctx.Clock.UtcNow;
        var notSent = await CompletedConsent(s);
        LogInAsSender(s);

        var list = (await s.Ctx.CreateEmrFilingService().ListAsync(new(Unsent: true), Ct)).Value;

        Assert.Equal(notSent.Id, Assert.Single(list.Items).FormId);
        Assert.Equal((sent.CompletedAtUtc!.Value, 15, ranAt, null), (list.Auto!.StartsAtUtc, list.Auto.WaitMinutes, list.Auto.LastRunAtUtc, list.Auto.Stopped));
        var onHis = (await s.Ctx.CreateEmrFilingService().ListAsync(new(), Ct)).Value.Items.Single(i => i.FormId == sent.Id);
        Assert.Equal((EmrFormState.Sent, true, ranAt), (onHis.State, onHis.Automatic, onHis.SentAtUtc));
        Set(s, SettingKeys.EmrAutoEnabled, Off);
        Assert.Null((await s.Ctx.CreateEmrFilingService().ListAsync(new(), Ct)).Value.Auto);
    }

    [Theory]
    [InlineData(EmrSubmissionStatus.Sent, false, false, true, true, true, EmrFormState.Sent)]
    [InlineData(EmrSubmissionStatus.Sending, true, true, true, true, true, EmrFormState.Sending)]
    [InlineData(EmrSubmissionStatus.Skipped, false, true, true, true, true, EmrFormState.Skipped)]
    [InlineData(null, false, false, true, true, true, EmrFormState.NotReady)]
    [InlineData(EmrSubmissionStatus.Failed, false, false, true, true, true, EmrFormState.NotReady)]
    [InlineData(EmrSubmissionStatus.Failed, false, true, true, true, true, EmrFormState.Failed)]
    [InlineData(null, false, true, true, true, true, EmrFormState.Waiting)]
    [InlineData(EmrSubmissionStatus.Waiting, false, true, true, true, true, EmrFormState.Waiting)]
    [InlineData(EmrSubmissionStatus.Sending, false, true, true, true, true, EmrFormState.Waiting)]
    [InlineData(null, false, true, true, true, false, EmrFormState.AwaitingLink)]
    [InlineData(EmrSubmissionStatus.Waiting, false, true, true, true, false, EmrFormState.AwaitingLink)]
    [InlineData(null, false, true, true, false, true, EmrFormState.Ready)]
    [InlineData(null, false, true, false, true, true, EmrFormState.Ready)]
    [InlineData(EmrSubmissionStatus.Waiting, false, true, false, true, true, EmrFormState.Failed)]
    [InlineData(EmrSubmissionStatus.Sending, false, true, false, true, true, EmrFormState.Failed)]
    public void State_FollowsOneRule(
        EmrSubmissionStatus? status, bool inProgress, bool complete, bool sendsItself, bool signerActive, bool signerLinked, EmrFormState expected) =>
        Assert.Equal(expected, new EmrFormFacts(status, inProgress, complete, sendsItself, signerActive, signerLinked).State);

    /// <summary>
    /// Gửi tay được mà không qua đủ các bước của việc tự gửi: HIS lỗi tạm thời thì coi như đã hết; dừng vì sai cấu hình thì thử lại ngay nhưng vẫn nhớ dừng
    /// từ lúc nào.
    /// </summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Queue_WhenSomeoneSendsByHand_TriesAgainAtOnce(bool needsFix)
    {
        var queue = new EmrQueueState();
        var start = new DateTimeOffset(2026, 11, 11, 8, 0, 0, TimeSpan.Zero);
        queue.Rest("lỗi (giả lập)", needsFix, unanswered: false, start);

        queue.SentByHand(start.AddMinutes(2));

        Assert.False(queue.IsResting(start.AddMinutes(2)));
        Assert.Equal(needsFix ? start : null, queue.Stop?.SinceUtc);
    }

    [Fact]
    public void Queue_RestsFiveTenTwentyThenThirtyMinutes_AndRemembersSinceWhen()
    {
        var queue = new EmrQueueState();
        var start = new DateTimeOffset(2026, 11, 11, 8, 0, 0, TimeSpan.Zero);
        var pauses = new List<double>();
        for (var i = 0; i < 5; i++)
        {
            queue.Rest("lỗi (giả lập)", needsFix: i == 4, unanswered: true, start.AddHours(i));
            pauses.Add((queue.Stop!.NextTryAtUtc - start.AddHours(i)).TotalMinutes);
        }

        Assert.Equal([5, 10, 20, 30, 30], pauses);
        Assert.Equal((start, true), (queue.Stop!.SinceUtc, queue.Stop.NeedsFix));
        Assert.True(queue.IsResting(start.AddHours(4).AddMinutes(29.9)));
        Assert.False(queue.IsResting(start.AddHours(4).AddMinutes(30)));

        queue.Resume();
        queue.Rest("lỗi mới (giả lập)", needsFix: false, unanswered: true, start.AddHours(9));

        Assert.Equal((start.AddHours(9), start.AddHours(9).AddMinutes(5)), (queue.Stop!.SinceUtc, queue.Stop.NextTryAtUtc));
    }
}
