using Consent.Domain.Common;
using Consent.Domain.Emr;

namespace Consent.Domain.Tests;

/// <summary>Đẩy PDF lên HIS (quyết định 196, 206): lần gửi, nơi lưu, liên kết tài khoản HIS. Dữ liệu giả lập.</summary>
public sealed class EmrTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 30, 8, 0, 0, TimeSpan.Zero);
    private static readonly Guid UserId = Guid.NewGuid();
    private static readonly string Hash = new('a', 64);

    private static EmrSubmission Start() =>
        EmrSubmission.Start(EmrTarget.Test, EmrFormKind.ConsentForm, Guid.NewGuid(), Now, UserId, "Người gửi (giả lập)", automatic: false, Now);

    /// <summary>Lần gửi đã gọi HIS ghi, chưa biết kết quả.</summary>
    private static EmrSubmission StartWriting()
    {
        var submission = Start();
        Write(submission, UserId, "Người gửi (giả lập)", "701", automatic: false);
        return submission;
    }

    private static void Write(EmrSubmission submission, Guid userId, string userName, string employeeId, bool automatic) => submission.UsePlace(
        EmrFilingPlace.Create(EmrTarget.Test, EmrFormKind.ConsentForm, "CK-01", new("14", "DEMO", "Phiếu mẫu"), new("43", "Hồ sơ mẫu", null, false), Now),
        "TN260901.00001",
        employeeId,
        userId,
        userName,
        automatic,
        Now);

    [Fact]
    public void Start_CreatesAVersion4Id_ThatSurvivesRetries()
    {
        var submission = Start();
        var id = submission.AttachmentId;

        submission.MarkFailed(new string('x', 600), Now);
        submission.Restart(Guid.NewGuid(), "Người khác (giả lập)", automatic: false, Now.AddMinutes(1));

        Assert.Equal(id, submission.AttachmentId);
        Assert.Equal((36, '4', id.ToLowerInvariant()), (id.Length, id[14], id));
        Assert.Equal((EmrSubmissionStatus.Sending, "Người khác (giả lập)", (string?)null), (submission.Status, submission.StartedByName, submission.Error));
    }

    /// <summary>
    /// Đã gọi HIS ghi thì file trên HIS (nếu có) đứng tên người của lần đó: người thử lại chỉ thay tên khi chính họ ghi lần mới.
    /// </summary>
    [Fact]
    public void Restart_KeepsWhoeverWroteLast_UntilTheNextWrite()
    {
        var submission = StartWriting();
        submission.MarkWaiting("Mất kết nối lúc ghi (giả lập).", Now.AddMinutes(30), Now);
        var signer = Guid.NewGuid();
        submission.Restart(signer, "Người ký (giả lập)", automatic: true, Now.AddMinutes(30));

        Assert.Equal(
            (UserId, "Người gửi (giả lập)", false, "701"),
            (submission.StartedByUserId, submission.StartedByName, submission.Automatic, submission.HisEmployeeId));

        Write(submission, signer, "Người ký (giả lập)", "711", automatic: true);

        Assert.Equal(
            (signer, "Người ký (giả lập)", true, "711"),
            (submission.StartedByUserId, submission.StartedByName, submission.Automatic, submission.HisEmployeeId));
    }

    [Fact]
    public void Restart_OnlyWhenFailedOrStale()
    {
        var running = Start();
        Assert.True(running.IsInProgress(Now.AddMinutes(9)));
        Assert.Throws<DomainException>(() => running.Restart(UserId, "A", automatic: false, Now.AddMinutes(9)));
        running.Restart(UserId, "A", automatic: false, Now + EmrSubmission.StaleAfter);

        running.MarkSent(Now.AddMinutes(11));
        Assert.False(running.CanStart(Now.AddDays(1)));
        Assert.Throws<DomainException>(() => running.Restart(UserId, "A", automatic: false, Now.AddDays(1)));
        Assert.Throws<DomainException>(() => running.MarkFailed("lỗi", Now));
        Assert.Equal(Now.AddMinutes(11), running.SentAtUtc);
    }

    /// <summary>Phiếu chờ HIS có giờ hẹn tự gửi lại (quyết định 206); bắt đầu gửi lại, kể cả có người bấm trước giờ hẹn, thì bỏ giờ hẹn cũ.</summary>
    [Fact]
    public void Waiting_HasATimeToTryAgain_UntilTheNextStart()
    {
        var submission = Start();
        submission.MarkWaiting(" HIS không trả lời (giả lập). ", Now.AddMinutes(30), Now.AddMinutes(1));

        Assert.Equal(
            (EmrSubmissionStatus.Waiting, Now.AddMinutes(30), "HIS không trả lời (giả lập)."),
            (submission.Status, submission.NextAttemptAtUtc, submission.Error));
        Assert.Throws<DomainException>(() => submission.MarkWaiting("Chờ thêm", Now.AddHours(1), Now.AddMinutes(1)));

        submission.Restart(UserId, "Người gửi (giả lập)", automatic: true, Now.AddMinutes(2));
        Assert.Equal((EmrSubmissionStatus.Sending, true), (submission.Status, submission.Automatic));
        Assert.Equal((null, null), (submission.NextAttemptAtUtc, submission.Error));
    }

    /// <summary>
    /// Đã gọi HIS ghi mà chưa biết kết quả (ghi lỗi, chờ gửi lại, bị gián đoạn) thì phải hỏi lại HIS. Chưa gọi ghi, đang gửi, đã gửi xong hay đã quyết
    /// định không gửi thì không hỏi.
    /// </summary>
    [Fact]
    public void Unconfirmed_IsAWriteWhoseResultIsUnknown()
    {
        var interruptedAt = Now + EmrSubmission.StaleAfter;
        EmrSubmission notWritten = Start(), writing = StartWriting(), failed = StartWriting();
        EmrSubmission waiting = StartWriting(), sent = StartWriting(), skipped = StartWriting();
        notWritten.MarkFailed("Không tra được lượt tiếp nhận (giả lập).", Now);
        failed.MarkFailed("HIS không ghi được (giả lập).", Now);
        waiting.MarkWaiting("Mất kết nối (giả lập).", Now.AddMinutes(30), Now);
        sent.MarkSent(Now);
        skipped.Skip("Phiếu đã thu hồi", interruptedAt);

        Assert.True(failed.IsUnconfirmed(Now));
        Assert.True(waiting.IsUnconfirmed(Now));
        Assert.True(writing.IsUnconfirmed(interruptedAt));
        Assert.False(writing.IsUnconfirmed(interruptedAt.AddSeconds(-1)));
        Assert.All((EmrSubmission[])[notWritten, sent, skipped], s => Assert.False(s.IsUnconfirmed(interruptedAt)));
    }

    /// <summary>Hỏi lại thấy HIS đã có bản đó thì thành đã gửi, hết hẹn gửi lại; bản không chờ hỏi lại thì không nhận.</summary>
    [Fact]
    public void ConfirmOnHis_TurnsAnUnknownWriteIntoASentOne()
    {
        var waiting = StartWriting();
        waiting.MarkWaiting("Mất kết nối (giả lập).", Now.AddMinutes(30), Now);
        waiting.ConfirmOnHis(Now.AddMinutes(5));

        Assert.Equal((EmrSubmissionStatus.Sent, true, Now.AddMinutes(5)), (waiting.Status, waiting.IsOnHis, waiting.SentAtUtc));
        Assert.Equal((null, null), (waiting.NextAttemptAtUtc, waiting.Error));

        var notWritten = Start();
        notWritten.MarkFailed("Không tra được lượt tiếp nhận (giả lập).", Now);
        Assert.Throws<DomainException>(() => notWritten.ConfirmOnHis(Now));
        Assert.Throws<DomainException>(() => StartWriting().ConfirmOnHis(Now));
        Assert.Throws<DomainException>(() => waiting.ConfirmOnHis(Now.AddMinutes(6)));
        Assert.Equal(Now.AddMinutes(5), waiting.SentAtUtc);
    }

    /// <summary>Quyết định không gửi thì phải có lý do và bỏ giờ hẹn; người dùng vẫn gửi tay lại được, với đúng mã đính kèm cũ.</summary>
    [Fact]
    public void Skip_KeepsTheReason_AndTheFormCanStillBeSentByHand()
    {
        var submission = Start();
        var id = submission.AttachmentId;
        Assert.Equal("Phiếu đang được gửi lên HIS.", Assert.Throws<DomainException>(() => submission.Skip("HIS đã có file", Now)).Message);
        submission.MarkWaiting("HIS không trả lời (giả lập).", Now.AddMinutes(30), Now);
        Assert.Throws<DomainException>(() => submission.Skip(" ", Now));
        Assert.Throws<DomainException>(() => submission.Skip(new string('x', EmrSubmission.ErrorMaxLength + 1), Now));
        Assert.Equal((EmrSubmissionStatus.Waiting, Now.AddMinutes(30)), (submission.Status, submission.NextAttemptAtUtc));

        submission.Skip(" HIS đã có file ", Now.AddMinutes(1));
        Assert.Equal((EmrSubmissionStatus.Skipped, "HIS đã có file", null), (submission.Status, submission.Error, submission.NextAttemptAtUtc));

        submission.Restart(UserId, "Người gửi (giả lập)", automatic: false, Now.AddMinutes(2));
        submission.MarkSent(Now.AddMinutes(3));
        Assert.Equal((id, true), (submission.AttachmentId, submission.IsOnHis));
        Assert.Equal("Phiếu đã có trên HIS.", Assert.Throws<DomainException>(() => submission.Skip("Không gửi nữa", Now.AddDays(1))).Message);
    }

    /// <summary>Quyết định không gửi một phiếu chưa gửi lần nào: ghi lại ai quyết định và vì sao; không có gì để hỏi lại HIS.</summary>
    [Fact]
    public void StartSkipped_RecordsWhoDecided_AndWhy()
    {
        static EmrSubmission StartSkipped(Guid userId, string reason) => EmrSubmission.StartSkipped(
            EmrTarget.Test, EmrFormKind.Assessment, Guid.NewGuid(), Now.AddDays(-1), userId, "Người quyết định (giả lập)", reason, Now);

        var skipped = StartSkipped(UserId, " Người bệnh không nhập viện ");

        Assert.Equal((EmrSubmissionStatus.Skipped, "Người bệnh không nhập viện", null), (skipped.Status, skipped.Error, skipped.NextAttemptAtUtc));
        Assert.Equal((UserId, "Người quyết định (giả lập)", Now, false), (skipped.StartedByUserId, skipped.StartedByName, skipped.StartedAtUtc, skipped.Automatic));
        Assert.Equal((true, false, false), (skipped.CanStart(Now), skipped.IsUnconfirmed(Now.AddDays(1)), skipped.IsOnHis));
        Assert.Throws<DomainException>(() => StartSkipped(UserId, " "));
        Assert.Throws<DomainException>(() => StartSkipped(UserId, new string('x', EmrSubmission.ErrorMaxLength + 1)));
        Assert.Throws<DomainException>(() => StartSkipped(Guid.Empty, "Người bệnh không nhập viện"));
    }

    /// <summary>Chỉ ghi nhận đã gỡ bản đang nằm trên HIS, một lần; gỡ rồi thì vẫn là bản đã gửi, không gửi lại.</summary>
    [Fact]
    public void Removed_IsNoLongerOnHis_AndIsRecordedOnce()
    {
        var submission = Start();
        Assert.False(submission.IsOnHis);
        Assert.Throws<DomainException>(() => submission.MarkRemoved(Now));

        submission.MarkSent(Now);
        Assert.True(submission.IsOnHis);
        submission.MarkRemoved(Now.AddDays(1));

        Assert.Throws<DomainException>(() => submission.MarkRemoved(Now.AddDays(2)));
        Assert.Equal((EmrSubmissionStatus.Sent, Now.AddDays(1)), (submission.Status, submission.RemovedAtUtc));
        Assert.Equal((false, false), (submission.IsOnHis, submission.CanStart(Now.AddDays(2))));
    }

    [Fact]
    public void UploadedFile_IsReused_OnlyForTheSamePdfAndName()
    {
        var submission = Start();
        submission.UsePdf("2026/12/a.pdf.enc", Hash, Now);
        submission.Uploaded("a.pdf", "https://files.invalid/d/1", Now);

        Assert.True(submission.HasUploaded("a.pdf"));
        Assert.False(submission.HasUploaded("b.pdf"));
        submission.UsePdf("2026/12/a.pdf.enc", Hash, Now);
        Assert.True(submission.HasUploaded("a.pdf"));
        submission.UsePdf("2026/12/b.pdf.enc", new string('b', 64), Now);
        Assert.False(submission.HasUploaded("a.pdf"));
    }

    [Fact]
    public void Submission_RejectsMissingValues()
    {
        Assert.Throws<DomainException>(() => EmrSubmission.Start(EmrTarget.Test, EmrFormKind.Assessment, Guid.Empty, Now, UserId, "A", automatic: false, Now));
        Assert.Throws<DomainException>(() => EmrSubmission.Start(EmrTarget.Test, EmrFormKind.Assessment, Guid.NewGuid(), Now, Guid.Empty, "A", automatic: false, Now));
        var place = EmrFilingPlace.Create(
            EmrTarget.Test, EmrFormKind.ConsentForm, "CK-01", new("14", "DEMO", "Phiếu mẫu"), new("43", "Hồ sơ mẫu", null, false), Now);
        Assert.Throws<DomainException>(() => Start().UsePlace(place, "TN260901.00001", " ", UserId, "A", automatic: false, Now));
        Assert.Throws<DomainException>(() => Start().UsePlace(place, "TN260901.00001", "701", Guid.Empty, "A", automatic: false, Now));
        Assert.Throws<DomainException>(() => Start().Uploaded("a.pdf", new string('x', EmrSubmission.FilePathMaxLength + 1), Now));
    }

    [Fact]
    public void Place_KeepsTheValuesFromHis_AndChecksThem()
    {
        var place = EmrFilingPlace.Create(
            EmrTarget.Test, EmrFormKind.ConsentForm, " CK-01 ", new(" 14 ", "DEMO", "Phiếu mẫu"), new("43", "Hồ sơ mẫu", " ", false), Now);

        Assert.Equal(("CK-01", "14", (string?)null, false), (place.TemplateCode, place.DocumentTypeId, place.FolderGroupName, place.FolderInpatient));
        place.Change(new("15", "DEMO2", "Phiếu khác"), new("44", "Thư mục khác", "PK", true), Now.AddDays(1));
        Assert.Equal(("DEMO2", "PK", true, Now.AddDays(1)), (place.DocumentTypeCode, place.FolderGroupName, place.FolderInpatient, place.UpdatedAtUtc));
        Assert.Throws<DomainException>(() => place.Change(new("15", " ", "Phiếu"), new("44", "Thư mục", null, false), Now));
        Assert.Throws<DomainException>(() => place.Change(new("15", "D", "Phiếu"), new(new string('4', 51), "Thư mục", null, false), Now));
    }

    /// <summary>Lần ghi giữ số tiếp nhận, loại tài liệu và vị trí lúc ghi (quyết định 207): đổi nơi lưu của mẫu về sau không đổi lần đã ghi.</summary>
    [Fact]
    public void UsePlace_KeepsTheTypeAndTheFolder_OfThatWrite()
    {
        var place = EmrFilingPlace.Create(
            EmrTarget.Test, EmrFormKind.ConsentForm, "CK-01", new("14", "DEMO", "Phiếu mẫu"), new("43", "Hồ sơ mẫu", null, false), Now);
        var submission = Start();
        Assert.Equal((null, null, null), (submission.EncounterNo, submission.DocumentTypeId, submission.FolderId));

        submission.UsePlace(place, "TN260901.00001", "701", UserId, "A", automatic: false, Now);
        place.Change(new("15", "DEMO2", "Phiếu khác"), new("44", "Thư mục khác", null, false), Now);

        Assert.Equal(("TN260901.00001", "14", "43"), (submission.EncounterNo, submission.DocumentTypeId, submission.FolderId));
    }

    [Fact]
    public void AccountLink_KeepsTheEmployee_AndShortensALongName()
    {
        var link = HisAccountLink.Create(EmrTarget.Test, UserId, " 701 ", new string('a', 300), Now);

        Assert.Equal(("701", HisAccountLink.EmployeeNameMaxLength), (link.EmployeeId, link.EmployeeName!.Length));
        link.Change("702", " ", Now.AddDays(1));
        Assert.Equal(("702", (string?)null, Now.AddDays(1)), (link.EmployeeId, link.EmployeeName, link.LinkedAtUtc));
        Assert.Throws<DomainException>(() => link.Change(" ", null, Now));
        Assert.Throws<DomainException>(() => HisAccountLink.Create(EmrTarget.Test, Guid.Empty, "701", null, Now));
    }
}
