using Consent.Application.Abstractions;
using Consent.Application.Emr;
using Consent.Application.Notifications;
using Consent.Application.Tests.Fakes;
using Consent.Domain.Auditing;
using Consent.Domain.Authorization;
using Consent.Domain.Emr;
using Consent.Domain.Identity;
using Consent.Domain.Notifications;
using Consent.Domain.Settings;
using Consent.Shared;
using static Consent.Application.Tests.Fakes.EmrScenario;

namespace Consent.Application.Tests;

/// <summary>
/// Theo dõi việc phần mềm tự gửi phiếu lên HIS (quyết định 206): trạng thái ở trang xem phiếu, đánh dấu không gửi, đối chiếu hằng ngày, bản cần gỡ
/// trên HIS, báo người phụ trách, tham số. HIS, người bệnh, tài khoản đều giả lập.
/// </summary>
public sealed class EmrFollowUpTests
{
    private static async Task<EmrFormStatusDto> Status(ConsentScenario s, EmrFormKey key)
    {
        var status = await s.Ctx.CreateEmrFilingService().GetStatusAsync(key, Ct);
        Assert.True(status.IsSuccess, status.Error?.Message);
        return status.Value;
    }

    private static async Task<EmrSendResultDto> Skip(ConsentScenario s, string reason, params EmrFormKey[] keys) =>
        (await s.Ctx.CreateEmrFilingService().SkipAsync(new(keys, reason), Ct)).Value;

    private static Task<IReadOnlyList<EmrRemovalDto>> Removals(ConsentScenario s) => s.Ctx.CreateEmrReconciliation().ListRemovalsAsync(Ct);

    // ----- Trạng thái ở trang xem phiếu -----

    [Fact]
    public async Task Status_ThePersonWhoSigned_IsAskedToLink_OthersOnlySeeWhoIsAwaited()
    {
        var s = Automatic();
        var form = await CompletedConsent(s);
        var signer = s.Ctx.Store.Users[^1];

        var own = await Status(s, KeyOf(form));
        s.LogIn(s.Kkb);
        var other = await Status(s, KeyOf(form));

        Assert.Equal(
            (EmrFormState.AwaitingLink, $"Chờ {signer.FullName} liên kết tài khoản HIS.", true, false), (own.State, own.Note, own.CanLink, own.EarlierVersionOnHis));
        Assert.Equal((EmrFormState.AwaitingLink, false), (other.State, other.CanLink));
        s.LogIn(s.Noi);
        Assert.Equal(ErrorType.NotFound, (await s.Ctx.CreateEmrFilingService().GetStatusAsync(KeyOf(form), Ct)).Error!.Type);
    }

    [Fact]
    public async Task Status_AfterSending_SaysWhenAndInWhoseName_EvenOnceTheSwitchIsOff()
    {
        var s = Automatic();
        var form = Assert.Single(await LinkedConsents(s, 1));
        var signer = s.Ctx.Store.Users[^1].FullName;
        await Run(s, afterMinutes: 15);
        s.LogIn(s.Kkb);

        Assert.Equal(
            new EmrFormStatusDto(EmrFormState.Sent, null, null, s.Ctx.Clock.UtcNow, signer, Automatic: true, EarlierVersionOnHis: false, CanLink: false),
            await Status(s, KeyOf(form)));
        Set(s, SettingKeys.EmrSendEnabled, "false");
        Assert.Equal(EmrFormState.Sent, (await Status(s, KeyOf(form))).State);
    }

    /// <summary>Bệnh viện chưa dùng, hoặc mẫu không đẩy lên HIS: trang phiếu không hiện gì thêm.</summary>
    [Theory]
    [InlineData("switchedOff")]
    [InlineData("noPlace")]
    [InlineData("noHis")]
    public async Task Status_WhenTheFormDoesNotGoToHis_SaysNothing(string why)
    {
        var s = Automatic();
        var form = await CompletedConsent(s);
        switch (why)
        {
            case "switchedOff":
                Set(s, SettingKeys.EmrSendEnabled, "false");
                break;
            case "noPlace":
                s.Ctx.Store.EmrFilingPlaces.Clear();
                break;
            default:
                s.Ctx.Emr.Target = null;
                break;
        }

        Assert.Equal(new EmrFormStatusDto(null, null, null, null, null, false, false, false), await Status(s, KeyOf(form)));
    }

    [Fact]
    public async Task Status_WhileReopened_StillWarnsAboutTheVersionOnHis()
    {
        var s = Automatic();
        var assessment = await CompletedAssessment(s);
        LinkSigner(s, assessment.CompletedByUserId);
        await Run(s, afterMinutes: 15);
        await Reopen(s, assessment);

        var status = await Status(s, KeyOf(assessment));

        Assert.Equal(((EmrFormState?)null, true), (status.State, status.EarlierVersionOnHis));
        await s.Ctx.CreateEmrReconciliation().MarkRemovedAsync(s.Ctx.Store.EmrSubmissions[0].Id, Ct);
        Assert.False((await Status(s, KeyOf(assessment))).EarlierVersionOnHis);
    }

    // ----- Không gửi -----

    [Fact]
    public async Task Skip_StopsAutomaticSending_ButSomeoneCanStillSend()
    {
        var s = Automatic();
        var form = Assert.Single(await LinkedConsents(s, 1));
        var sender = LogInAsSender(s);

        var skipped = await Skip(s, "  HIS đã có file do khoa tải lên  ", KeyOf(form));
        await Run(s, afterMinutes: 60);

        Assert.Equal(EmrSendOutcome.Skipped, Assert.Single(skipped.Items).Outcome);
        Assert.Empty(s.Ctx.Emr.Lookups);
        var audit = Assert.Single(s.Ctx.Store.AuditLogs, a => a.Action == AuditActions.EmrFormSkipped);
        Assert.Equal(sender.Id, audit.UserId);
        LogInAsSender(s);
        var item = await OnlyItem(s);
        Assert.Equal((EmrFormState.Skipped, "HIS đã có file do khoa tải lên", null), (item.State, item.Note, item.PlannedAtUtc));
        Assert.Equal(EmrSendOutcome.Sent, Assert.Single((await Send(s, KeyOf(form))).Value.Items).Outcome);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("  ")]
    [InlineData("201")]
    public async Task Skip_NeedsAReasonOfAtMost200Characters(string? reason)
    {
        var s = Automatic();
        var form = await CompletedConsent(s);
        LogInAsSender(s);

        var result = await s.Ctx.CreateEmrFilingService().SkipAsync(new([KeyOf(form)], reason == "201" ? new string('x', 201) : reason), Ct);

        Assert.Contains("reason", result.Error!.FieldErrors!.Keys);
        Assert.Empty(s.Ctx.Store.EmrSubmissions);
    }

    /// <summary>Lần ghi trước chưa rõ kết quả: hỏi HIS rồi mới đánh dấu, để phiếu thật ra đã lên HIS không bị ghi là "không gửi".</summary>
    [Theory]
    [InlineData(EmrCheckStatus.Attached, EmrSendOutcome.AlreadySent, EmrSubmissionStatus.Sent)]
    [InlineData(EmrCheckStatus.NotAttached, EmrSendOutcome.Skipped, EmrSubmissionStatus.Skipped)]
    [InlineData(EmrCheckStatus.Unavailable, EmrSendOutcome.Failed, EmrSubmissionStatus.Waiting)]
    public async Task Skip_AfterAnUnconfirmedWrite_AsksHisFirst(EmrCheckStatus his, EmrSendOutcome outcome, EmrSubmissionStatus kept)
    {
        var s = Automatic();
        var form = Assert.Single(await LinkedConsents(s, 1));
        s.Ctx.Emr.Write = new(EmrWriteStatus.Unavailable, "mất kết nối");
        await Run(s, afterMinutes: 15);
        var next = await CompletedConsent(s);
        LogInAsSender(s);
        s.Ctx.Emr.CheckOverride = new(his);

        var result = await Skip(s, "Không cần nữa", KeyOf(form), KeyOf(next));

        Assert.Equal((outcome, kept), (result.Items[0].Outcome, s.Ctx.Store.EmrSubmissions[0].Status));
        Assert.Equal(his == EmrCheckStatus.Unavailable, result.StoppedReason is not null);
        Assert.Equal(his == EmrCheckStatus.Unavailable ? 1 : 2, result.Items.Count);
    }

    [Fact]
    public async Task Skip_LeavesFormsThatAreOnHisOrNotSignedOrOutOfReachAlone()
    {
        var s = Automatic();
        var sent = Assert.Single(await LinkedConsents(s, 1));
        await Run(s, afterMinutes: 15);
        var reopened = await CompletedAssessment(s);
        await Reopen(s, reopened);
        LogInAsSender(s);

        var result = await Skip(s, "Không cần nữa", KeyOf(sent), KeyOf(reopened), new(EmrFormKind.ConsentForm, Guid.NewGuid()));

        Assert.Equal([EmrSendOutcome.AlreadySent, EmrSendOutcome.NotReady, EmrSendOutcome.NotFound], result.Items.Select(i => i.Outcome));
        Assert.Equal(EmrSubmissionStatus.Sent, Assert.Single(s.Ctx.Store.EmrSubmissions).Status);
        Set(s, SettingKeys.EmrSendEnabled, "false");
        Assert.Equal("emr.disabled", (await s.Ctx.CreateEmrFilingService().SkipAsync(new([KeyOf(sent)], "Không cần nữa"), Ct)).Error!.Code);
    }

    // ----- Đối chiếu -----

    /// <summary>Bảng đối chiếu và danh sách phiếu phải khớp nhau từng số, mỗi trạng thái một phiếu.</summary>
    [Fact]
    public async Task Summary_AgreesWithTheListOfForms()
    {
        var s = Automatic();
        var yesterday = Assert.Single(await LinkedConsents(s, 1));
        await Run(s, afterMinutes: 24 * 60);
        var notReady = await CompletedConsent(s, encounterNo: null);
        s.Ctx.TurnOnEncounters();
        s.Ctx.EncounterSource.Add("BN000125", "TN-0002", Today.AddDays(1).ToDateTime(new TimeOnly(7, 30)));
        var failed = Assert.Single(await LinkedConsents(s, 1));
        s.Ctx.Emr.Record = EmrRecordResult.Of(EmrRecordStatus.NotFound);
        await Run(s, afterMinutes: 15);
        var waiting = Assert.Single(await LinkedConsents(s, 1));
        var awaiting = await CompletedConsent(s);
        var skipped = await CompletedConsent(s);
        var ready = await CompletedConsent(s);
        s.Ctx.Store.Users[^1].Deactivate();
        LogInAsSender(s);
        await Skip(s, "Không cần nữa", KeyOf(skipped));

        var summary = (await s.Ctx.CreateEmrReconciliation().SummarizeAsync(Today, Today.AddDays(2), null, Ct)).Value;
        var list = (await s.Ctx.CreateEmrFilingService().ListAsync(new(Today, Today.AddDays(2)), Ct)).Value.Items.ToDictionary(i => i.FormId, i => i.State);

        Assert.Equal(
            [
                new EmrDayDto(Today.AddDays(2), 0, 0, 0, 0, 0, 0, 0, 0),
                new EmrDayDto(Today.AddDays(1), 6, 0, 1, 1, 1, 1, 1, 1),
                new EmrDayDto(Today, 1, 1, 0, 0, 0, 0, 0, 0),
            ],
            summary.Days);
        Assert.Equal(
            [EmrFormState.Sent, EmrFormState.NotReady, EmrFormState.Failed, EmrFormState.Waiting, EmrFormState.AwaitingLink, EmrFormState.Skipped, EmrFormState.Ready],
            new[] { yesterday, notReady, failed, waiting, awaiting, skipped, ready }.Select(f => list[f.Id]));
        Assert.Equal((EmrTarget.Test, true, 0), (summary.Target, summary.Enabled, summary.Removals));
    }

    /// <summary>Phiếu ký trước lúc bắt đầu tự gửi thì phải có người gửi: bảng đối chiếu ghi là chưa gửi, không phải đang chờ.</summary>
    [Fact]
    public async Task Summary_AFormSignedBeforeTheStart_IsNotWaiting()
    {
        var s = Automatic();
        await LinkedConsents(s, 1);
        Set(s, SettingKeys.EmrAutoSince, "2026-11-12");
        LogInAsSender(s);

        var day = Assert.Single((await s.Ctx.CreateEmrReconciliation().SummarizeAsync(null, null, null, Ct)).Value.Days);

        Assert.Equal((1, 0, 1), (day.Signed, day.Waiting, day.Ready));
    }

    [Fact]
    public async Task Summary_WithoutHis_IsEmpty_AndBadRangesAreRefused()
    {
        var s = Automatic();
        LogInAsSender(s);
        var service = s.Ctx.CreateEmrReconciliation();

        Assert.Contains("from", (await service.SummarizeAsync(Today.AddDays(-31), Today, null, Ct)).Error!.FieldErrors!.Keys);
        s.Ctx.Emr.Target = null;
        var summary = (await service.SummarizeAsync(null, null, null, Ct)).Value;
        Assert.Equal(((EmrTarget?)null, false, Today, 0), (summary.Target, summary.Enabled, summary.From, summary.Days.Count));
    }

    [Fact]
    public async Task Removal_OfARevokedForm_StaysListedUntilSomeoneSaysItIsGone()
    {
        var s = Automatic();
        var forms = await LinkedConsents(s, 2);
        await Run(s, afterMinutes: 15);
        s.Ctx.Clock.Advance(TimeSpan.FromHours(1));
        await Revoke(s, forms[0]);
        LogInAsSender(s);
        var service = s.Ctx.CreateEmrReconciliation();

        var removal = Assert.Single(await Removals(s));
        Assert.Equal(
            (forms[0].FormNo, EmrRemovalCause.Revoked, "Ghi sai hình thức khám", s.Ctx.Clock.UtcNow, s.Ctx.Emr.Attachments[0].AttachmentId),
            (removal.FormNo, removal.Cause, removal.CauseNote, removal.CausedAtUtc, removal.AttachmentId));
        var stillSigned = s.Ctx.Store.EmrSubmissions.Single(x => x.FormId == forms[1].Id).Id;
        Assert.Equal("emr.nothing_to_remove", (await service.MarkRemovedAsync(stillSigned, Ct)).Error!.Code);

        s.LogIn(s.Noi, Permissions.EmrSend);
        Assert.Empty(await Removals(s));
        Assert.Equal(ErrorType.NotFound, (await service.MarkRemovedAsync(removal.SubmissionId, Ct)).Error!.Type);

        LogInAsSender(s);
        Assert.True((await service.MarkRemovedAsync(removal.SubmissionId, Ct)).IsSuccess);
        Assert.Empty(await Removals(s));
        Assert.Equal("emr.nothing_to_remove", (await service.MarkRemovedAsync(removal.SubmissionId, Ct)).Error!.Code);
        Assert.Contains(removal.AttachmentId, Assert.Single(s.Ctx.Store.AuditLogs, a => a.Action == AuditActions.EmrCopyRemoved).Details, StringComparison.Ordinal);
    }

    // ----- Báo người phụ trách -----

    /// <summary>Đang tự gửi, một quản trị nhận báo lỗi.</summary>
    private static (ConsentScenario Scenario, User Recipient) WithRecipient()
    {
        var s = Automatic();
        var recipient = s.Ctx.AddUser("phutrach", SystemRoles.Administrator);
        Set(s, SettingKeys.EmrAlertTo, recipient.Id.ToString("N"));
        return (s, recipient);
    }

    /// <summary>Những tin đã báo khi xét ở thời điểm sau <paramref name="hours"/> giờ.</summary>
    private static async Task<List<PushDispatch>> NoticesAfter(ConsentScenario s, double hours)
    {
        s.Ctx.Clock.Advance(TimeSpan.FromHours(hours));
        await s.Ctx.CreateEmrNotices().NotifyAsync(Ct);
        return s.Ctx.DrainPushQueue();
    }

    /// <summary>Đồng hồ giả lập bắt đầu lúc 15:00 giờ Việt Nam.</summary>
    [Fact]
    public async Task Notice_FormsOverADayOld_OncePerDay_NeverAtNight()
    {
        var (s, recipient) = WithRecipient();
        await CompletedConsent(s);

        Assert.Empty(await NoticesAfter(s, 1));
        var notice = Assert.Single(await NoticesAfter(s, 24));
        Assert.Empty(await NoticesAfter(s, 3));
        Assert.Empty(await NoticesAfter(s, 11));
        Assert.Single(await NoticesAfter(s, 2));

        Assert.Equal([recipient.Id], notice.UserIds);
        Assert.Equal(
            (PushTopics.Work, "1 phiếu ký quá 24 giờ chưa lên HIS (1 phiếu chờ người ký liên kết tài khoản HIS).", "/day-len-his?tab=doi-chieu&tu=2026-10-13&den=2026-11-12"),
            (notice.Payload.Topic, notice.Payload.Body, notice.Payload.Url));
    }

    /// <summary>
    /// Mẫu chưa chọn nơi lưu là mẫu bệnh viện chưa dùng với HIS: đếm vào thì ngày nào cũng báo. Phiếu phải gửi tay thì vẫn nhắc.
    /// </summary>
    [Fact]
    public async Task Notice_LeavesOutTemplatesWithoutAPlaceOnHis()
    {
        var (s, _) = WithRecipient();
        await CompletedConsent(s);
        var place = Assert.Single(s.Ctx.Store.EmrFilingPlaces, p => p.TemplateCode == "CK-01");
        s.Ctx.Store.EmrFilingPlaces.Remove(place);
        Assert.Empty(await NoticesAfter(s, 25));

        s.Ctx.Store.EmrFilingPlaces.Add(place);
        MoveCk01ToTheInpatientTree(s);
        Assert.Equal("1 phiếu ký quá 24 giờ chưa lên HIS.", Assert.Single(await NoticesAfter(s, 0.1)).Payload.Body);
    }

    /// <summary>Bản mới phải gỡ trên HIS thì báo ngay, dù hôm nay đã báo việc khác.</summary>
    [Fact]
    public async Task Notice_AFormRevokedAfterItWasSent_IsReportedAtOnce_AndOnce()
    {
        var (s, _) = WithRecipient();
        await CompletedConsent(s);
        var sent = Assert.Single(await LinkedConsents(s, 1));
        await Run(s, afterMinutes: 15);
        s.Ctx.DrainPushQueue();
        Assert.Single(await NoticesAfter(s, 24));
        s.Ctx.Clock.Advance(TimeSpan.FromMinutes(1));
        await Revoke(s, sent);

        var notice = Assert.Single(await NoticesAfter(s, 0.1));

        Assert.StartsWith("1 bản cần gỡ trên HIS; 1 phiếu ký quá 24 giờ chưa lên HIS", notice.Payload.Body, StringComparison.Ordinal);
        Assert.Equal("/day-len-his?tab=can-go", notice.Payload.Url);
        Assert.DoesNotContain("Phạm Thị Dung", notice.Payload.Title + notice.Payload.Body, StringComparison.Ordinal);
        Assert.Empty(await NoticesAfter(s, 0.2));
    }

    /// <summary>Tắt cả chức năng thì phiếu vẫn có thể bị thu hồi, bản cũ trên HIS vẫn phải có người gỡ.</summary>
    [Fact]
    public async Task Notice_WithEverythingSwitchedOff_StillReportsCopiesToRemove()
    {
        var (s, recipient) = WithRecipient();
        var forms = await LinkedConsents(s, 2);
        await Run(s, afterMinutes: 15);
        Set(s, SettingKeys.EmrSendEnabled, "false");
        await Run(s, afterMinutes: 30);
        Assert.Empty(s.Ctx.DrainPushQueue());

        await Revoke(s, forms[0]);
        await Run(s, afterMinutes: 10);

        var notice = Assert.Single(s.Ctx.DrainPushQueue());
        Assert.Equal((recipient.Id, "1 bản cần gỡ trên HIS."), (Assert.Single(notice.UserIds), notice.Payload.Body));
    }

    /// <summary>HIS không trả lời thì tự thử lại, chưa phiền ai; sai cấu hình hoặc thiếu quyền kéo dài nửa giờ thì báo.</summary>
    [Fact]
    public async Task Notice_AStoppedQueue_OnlyWhenSomeoneMustFixIt()
    {
        var (s, _) = WithRecipient();
        s.Ctx.EmrQueue.Rest("HIS không trả lời (giả lập)", needsFix: false, unanswered: true, s.Ctx.Clock.UtcNow);
        Assert.Empty(await NoticesAfter(s, 1));

        s.Ctx.EmrQueue.Resume();
        s.Ctx.EmrQueue.Rest("thiếu quyền (giả lập)", needsFix: true, unanswered: false, s.Ctx.Clock.UtcNow);
        Assert.Empty(await NoticesAfter(s, 0.4));
        Assert.Equal(
            "Phần mềm đang dừng gửi vì sai cấu hình hoặc thiếu quyền trên HIS.", Assert.Single(await NoticesAfter(s, 0.2)).Payload.Body);
        Assert.Empty(await NoticesAfter(s, 1));
    }

    [Fact]
    public async Task Notice_AFormThatFailed_IsReportedWithoutWaitingADay()
    {
        var (s, _) = WithRecipient();
        await LinkedConsents(s, 1);
        s.Ctx.Emr.Record = EmrRecordResult.Of(EmrRecordStatus.NotFound);

        // Lượt chạy tự xét việc báo mỗi 10 phút.
        await Run(s, afterMinutes: 15);

        Assert.Equal("1 phiếu gửi lỗi.", Assert.Single(s.Ctx.DrainPushQueue()).Payload.Body);
        await Run(s, afterMinutes: 30);
        Assert.Empty(s.Ctx.DrainPushQueue());
    }

    /// <summary>Người nhận nghỉ việc hoặc mất quyền: không báo cho họ, cũng không tính là đã báo.</summary>
    [Fact]
    public async Task Notice_WaitsForARecipientWhoCanStillOpenThePage()
    {
        var (s, recipient) = WithRecipient();
        await CompletedConsent(s);
        recipient.Deactivate();
        Assert.Empty(await NoticesAfter(s, 25));

        var next = s.Ctx.AddUser("phutrach2", SystemRoles.Administrator);
        Set(s, SettingKeys.EmrAlertTo, $"{recipient.Id:N},{next.Id:N}");

        Assert.Equal([next.Id], Assert.Single(await NoticesAfter(s, 0.1)).UserIds);
    }

    // ----- Tham số -----

    private static UpdateEmrSettingsRequest Request(ConsentScenario s, DateOnly? since = null, int? wait = 15, bool on = true) => new(
        true, new(on, since ?? Today, wait, [s.Ctx.Store.Users.Single(u => u.UserName == "phutrach").Id]));

    private static ConsentScenario Unset()
    {
        var s = Scenario();
        s.Ctx.AddUser("phutrach", SystemRoles.Administrator);
        return s;
    }

    /// <summary>
    /// Bật giữa ngày thì chỉ tự gửi phiếu ký từ lúc bật (phiếu trước đó có thể đã được tải lên HIS bằng tay); chọn ngày sau thì từ đầu ngày đó. Lưu lại
    /// tham số khác không làm đổi mốc này.
    /// </summary>
    [Fact]
    public async Task Settings_StartFromTheMomentTheyAreTurnedOn_OrTheChosenDay()
    {
        var s = Unset();
        var turnedOn = s.Ctx.Clock.UtcNow;

        var first = (await s.Ctx.CreateEmrSettingsService().UpdateAsync(Request(s), Ct)).Value.Auto;
        s.Ctx.Clock.Advance(TimeSpan.FromDays(3));
        var changed = (await s.Ctx.CreateEmrSettingsService().UpdateAsync(Request(s, wait: 30), Ct)).Value.Auto;

        Assert.Equal((true, turnedOn, 15), (first.Enabled, first.StartsAtUtc, first.WaitMinutes));
        Assert.Equal((Today, turnedOn, 30), (changed.Since!.Value, changed.StartsAtUtc, changed.WaitMinutes));

        var later = (await s.Ctx.CreateEmrSettingsService().UpdateAsync(Request(s, since: Today.AddDays(10)), Ct)).Value.Auto;
        Assert.Equal(new DateTimeOffset(2026, 11, 20, 17, 0, 0, TimeSpan.Zero), later.StartsAtUtc);
    }

    /// <summary>Quản trị tắt tự gửi, nhờ sửa trên HIS rồi bật lại: hàng thử ngay, không báo người phụ trách về lần dừng đã sửa xong.</summary>
    [Fact]
    public async Task Settings_SavedAfterARepair_StartTheQueueAgain()
    {
        var s = Unset();
        await s.Ctx.CreateEmrSettingsService().UpdateAsync(Request(s), Ct);
        s.Ctx.EmrQueue.Rest("thiếu quyền (giả lập)", needsFix: true, unanswered: false, s.Ctx.Clock.UtcNow);

        await s.Ctx.CreateEmrSettingsService().UpdateAsync(Request(s, on: false), Ct);
        Assert.Null(s.Ctx.EmrQueue.Stop);
        s.Ctx.EmrQueue.Rest("thiếu quyền (giả lập)", needsFix: true, unanswered: false, s.Ctx.Clock.UtcNow);
        Assert.False((await s.Ctx.CreateEmrSettingsService().UpdateAsync(Request(s, wait: 0), Ct)).IsSuccess);
        Assert.NotNull(s.Ctx.EmrQueue.Stop);
        await s.Ctx.CreateEmrSettingsService().UpdateAsync(Request(s), Ct);

        Assert.Null(s.Ctx.EmrQueue.Stop);
    }

    /// <summary>Tắt công tắc chính thì việc tự gửi tắt theo, và không tự chạy lại khi có người bật công tắc chính chỉ để gửi tay.</summary>
    [Fact]
    public async Task Settings_TheMainSwitchTurnsAutomaticSendingOffForGood()
    {
        var s = Unset();
        await s.Ctx.CreateEmrSettingsService().UpdateAsync(Request(s), Ct);
        Assert.NotNull(await s.Ctx.CreateEmrSettingsService().ActiveAutoAsync(Ct));

        await s.Ctx.CreateEmrSettingsService().UpdateAsync(new(false), Ct);
        var on = (await s.Ctx.CreateEmrSettingsService().UpdateAsync(new(true), Ct)).Value;

        Assert.Equal((true, false, (DateTimeOffset?)null), (on.Enabled, on.Auto.Enabled, on.Auto.StartsAtUtc));
        Assert.Null(await s.Ctx.CreateEmrSettingsService().ActiveAutoAsync(Ct));
    }

    /// <summary>Trang cấu hình mở từ trước, trong lúc đó có người vừa tắt: bấm Lưu tham số không được bật lại việc họ vừa tắt.</summary>
    [Fact]
    public async Task Settings_SavingOnlyTheAutomaticPart_NeverTurnsTheMainSwitchBackOn()
    {
        var s = Unset();
        var automatic = Request(s) with { Enabled = null };
        Assert.True((await s.Ctx.CreateEmrSettingsService().UpdateAsync(automatic, Ct)).Value.Auto.Enabled);
        await s.Ctx.CreateEmrSettingsService().UpdateAsync(new(false), Ct);

        var late = await s.Ctx.CreateEmrSettingsService().UpdateAsync(automatic, Ct);

        Assert.Equal("emr.disabled", late.Error!.Code);
        var now = await s.Ctx.CreateEmrSettingsService().GetAsync(Ct);
        Assert.Equal((false, false), (now.Enabled, now.Auto.Enabled));
    }

    /// <summary>
    /// Như trên với phần tự gửi: một người vừa tắt, người kia lưu số phút chờ từ trang mở trước đó thì phải xem lại, việc gửi lên HIS không tự chạy lại.
    /// </summary>
    [Fact]
    public async Task Settings_SavedFromAnOlderPage_AreRefused()
    {
        var s = Unset();
        var older = (await s.Ctx.CreateEmrSettingsService().UpdateAsync(Request(s), Ct)).Value;
        s.Ctx.Clock.Advance(TimeSpan.FromMinutes(1));
        var newer = (await s.Ctx.CreateEmrSettingsService().UpdateAsync(Request(s, on: false) with { UpdatedAtUtc = older.UpdatedAtUtc }, Ct)).Value;

        var late = await s.Ctx.CreateEmrSettingsService().UpdateAsync(Request(s, wait: 20) with { UpdatedAtUtc = older.UpdatedAtUtc }, Ct);

        Assert.Equal((ErrorType.Conflict, "emr.settings_changed"), (late.Error!.Type, late.Error.Code));
        var now = (await s.Ctx.CreateEmrSettingsService().GetAsync(Ct)).Auto;
        Assert.Equal((false, 15), (now.Enabled, now.WaitMinutes));

        var reread = await s.Ctx.CreateEmrSettingsService().UpdateAsync(Request(s, wait: 20, on: false) with { UpdatedAtUtc = newer.UpdatedAtUtc }, Ct);
        Assert.Equal((false, 20), (reread.Value.Auto.Enabled, reread.Value.Auto.WaitMinutes));
    }

    [Theory]
    [InlineData(-1, 15, true, "auto.since")]
    [InlineData(61, 15, true, "auto.since")]
    [InlineData(0, 0, true, "auto.waitMinutes")]
    [InlineData(0, 1441, true, "auto.waitMinutes")]
    [InlineData(0, null, true, "auto.waitMinutes")]
    [InlineData(0, 15, false, "auto.alertTo")]
    public async Task Settings_RefuseValuesThatWouldNotWork(int daysFromToday, int? wait, bool withRecipient, string field)
    {
        var s = Unset();
        var request = Request(s, Today.AddDays(daysFromToday), wait);

        var result = await s.Ctx.CreateEmrSettingsService().UpdateAsync(
            withRecipient ? request : request with { Auto = request.Auto! with { AlertTo = [] } }, Ct);

        Assert.Equal([field], result.Error!.FieldErrors!.Keys);
        Assert.Null(await s.Ctx.CreateEmrSettingsService().ActiveAutoAsync(Ct));
    }

    /// <summary>Báo cho người mở trang ra chỉ thấy khoa mình thì họ thấy danh sách trống, nên chỉ chọn được người xem được mọi khoa, cả hai loại phiếu.</summary>
    [Theory]
    [InlineData(null)]
    [InlineData(Permissions.EmrSend)]
    [InlineData(Permissions.ScopeAllDepartments)]
    [InlineData(Permissions.ConsentsRead)]
    [InlineData(Permissions.AssessmentsRead)]
    public async Task Settings_OfferOnlyPeopleWhoCanSeeEveryForm(string? missing)
    {
        var s = Unset();
        var clerk = s.Ctx.AddUser("tiepdon", SystemRoles.Receptionist, departmentId: s.Kkb.Id);
        string[] needed = [Permissions.EmrSend, Permissions.ScopeAllDepartments, Permissions.ConsentsRead, Permissions.AssessmentsRead];
        s.Ctx.RoleByCode(SystemRoles.Receptionist).SetPermissions(needed.Where(p => p != missing));

        var people = (await s.Ctx.CreateEmrSettingsService().GetAsync(Ct)).People;
        var update = await s.Ctx.CreateEmrSettingsService().UpdateAsync(new(true, new(true, Today, 15, [clerk.Id])), Ct);

        Assert.Equal(missing is null ? ["phutrach Demo", "tiepdon Demo"] : ["phutrach Demo"], people.Select(p => p.FullName));
        Assert.All(people, p => Assert.False(p.ReceivesNotices));
        Assert.Equal(missing is null ? [] : ["auto.alertTo"], update.Error?.FieldErrors?.Keys ?? []);
    }

    /// <summary>
    /// Bật thử với HIS giả lập rồi máy chủ chuyển sang HIS khác: không được gửi ngay loạt phiếu đã ký, phải có người bật lại sau khi thử gửi tay.
    /// </summary>
    [Fact]
    public async Task Settings_AutomaticSending_DoesNotFollowTheServerToAnotherHis()
    {
        var s = Unset();
        await s.Ctx.CreateEmrSettingsService().UpdateAsync(Request(s), Ct);
        s.Ctx.Clock.Advance(TimeSpan.FromDays(1));

        s.Ctx.Emr.Target = EmrTarget.Production;

        var moved = await s.Ctx.CreateEmrSettingsService().GetAsync(Ct);
        Assert.Equal((true, false, (DateTimeOffset?)null), (moved.Enabled, moved.Auto.Enabled, moved.Auto.StartsAtUtc));
        Assert.Null(await s.Ctx.CreateEmrSettingsService().ActiveAutoAsync(Ct));
        var again = (await s.Ctx.CreateEmrSettingsService().UpdateAsync(Request(s, since: Today.AddDays(1)), Ct)).Value.Auto;
        Assert.Equal((true, s.Ctx.Clock.UtcNow), (again.Enabled, again.StartsAtUtc));
    }

    /// <summary>Tin báo đi theo loại thông báo "Trình ký văn bản, việc sau họp": thiết bị bỏ chọn loại này thì coi như chưa nhận được.</summary>
    [Theory]
    [InlineData(PushTopics.All, true)]
    [InlineData(PushTopics.Critical | PushTopics.Chat, false)]
    public async Task Settings_SayWhoWouldNotGetTheNotice(PushTopics topics, bool receives)
    {
        var s = Unset();
        var person = s.Ctx.Store.Users.Single(u => u.UserName == "phutrach");
        s.Ctx.Store.PushSubscriptions.Add(PushSubscription.Create(
            person.Id, "https://fcm.googleapis.com/fcm/send/gia-lap",
            "BAIX5hfwtkQ5KCePlpmeaaI6TywVK99tbN9m5bgCgtTtGUp968uXcS0t2jyoWqh2Wlb0X8dYWZZS8ol8ZTBuV5Q", "MzMzMzMzMzMzMzMzMzMzMw",
            "Android · Chrome", topics, s.Ctx.Clock.UtcNow));

        Assert.Equal(receives, Assert.Single((await s.Ctx.CreateEmrSettingsService().GetAsync(Ct)).People).ReceivesNotices);
    }

    [Fact]
    public async Task Settings_OnlyASimulatedHisCanBeToldHowToBehave()
    {
        var s = Unset();

        Assert.Null((await s.Ctx.CreateEmrSettingsService().GetAsync(Ct)).Simulation);
        Assert.Equal(
            "emr.not_simulated", (await s.Ctx.CreateEmrSettingsService().SimulateAsync(new(EmrSimulation.NotResponding), Ct)).Error!.Code);
    }

    // ----- Liên kết tài khoản, xuất PDF -----

    [Fact]
    public async Task Link_CountsTheFormsWaitingForMyAccount()
    {
        var s = Automatic();
        await CompletedConsent(s);
        await CompletedAssessment(s);

        Assert.Equal((true, false, 1), await Mine(s));
        await s.Ctx.CreateHisAccountLinkService().LinkAsync(new("nv_demo", "mat-khau-gia-lap"), Ct);
        Assert.Equal((true, true, 0), await Mine(s));
        await s.Ctx.CreateHisAccountLinkService().UnlinkAsync(Ct);
        Set(s, SettingKeys.EmrAutoEnabled, "false");
        Assert.Equal((true, false, 0), await Mine(s));

        static async Task<(bool, bool, int)> Mine(ConsentScenario s)
        {
            var link = await s.Ctx.CreateHisAccountLinkService().GetAsync(Ct);
            return (link.Enabled, link.Linked, link.WaitingForms);
        }
    }

    /// <summary>Phiếu vào bệnh án nội trú luôn gửi tay, đứng tên người gửi: không nhắc người ký liên kết vì phiếu đó.</summary>
    [Fact]
    public async Task Link_DoesNotAskForInpatientForms()
    {
        var s = Automatic();
        await CompletedConsent(s);
        Assert.Equal(1, (await s.Ctx.CreateHisAccountLinkService().GetAsync(Ct)).WaitingForms);

        MoveCk01ToTheInpatientTree(s);

        Assert.Equal(0, (await s.Ctx.CreateHisAccountLinkService().GetAsync(Ct)).WaitingForms);
    }

    /// <summary>Trang Xuất PDF dự phòng đánh dấu phiếu đã lên HIS, để không nhập lại bằng tay.</summary>
    [Fact]
    public async Task Export_MarksTheVersionThatIsOnHis()
    {
        var s = Automatic();
        var consent = Assert.Single(await LinkedConsents(s, 1));
        var assessment = await CompletedAssessment(s);
        LinkSigner(s, assessment.CompletedByUserId);
        await Run(s, afterMinutes: 15);
        var sentAt = s.Ctx.Clock.UtcNow;
        await Reopen(s, assessment);
        Assert.True((await s.Ctx.CreateOutpatientAssessmentService().CompleteAsync(assessment.Id, new(AdultAnswers(), SignaturePng, false), Ct)).IsSuccess);
        s.LogIn(s.Kkb, Permissions.ExportsRun, Permissions.AssessmentsRead);

        var consents = (await s.Ctx.CreatePdfExportService().ListAsync(new(), Ct)).Value.Items;
        var assessments = (await s.Ctx.CreateAssessmentPdfExportService().ListAsync(new(), Ct)).Value.Items;

        Assert.Equal((consent.Id, sentAt), (Assert.Single(consents).FormId, consents[0].SentToHisAtUtc));
        Assert.Equal((assessment.Id, null), (Assert.Single(assessments).FormId, assessments[0].SentToHisAtUtc));
    }
}
