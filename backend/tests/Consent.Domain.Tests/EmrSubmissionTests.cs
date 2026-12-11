using Consent.Domain.Common;
using Consent.Domain.ConsentForms;

namespace Consent.Domain.Tests;

/// <summary>Lần gửi PDF phiếu lên EMR của HIS (quyết định 111). Dữ liệu giả lập.</summary>
public sealed class EmrSubmissionTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 11, 8, 0, 0, TimeSpan.Zero);
    private static readonly Guid FormId = Guid.NewGuid();
    private static readonly Guid UserId = Guid.NewGuid();

    [Fact]
    public void Start_GeneratesAVersion4AttachmentId_AndIsInProgress()
    {
        var submission = EmrSubmission.Start(FormId, UserId, Now);

        Assert.True(Guid.TryParseExact(submission.AttachmentId, "D", out var attachmentId));
        Assert.Equal(4, attachmentId.Version);
        Assert.Equal(submission.AttachmentId.ToLowerInvariant(), submission.AttachmentId);
        Assert.Equal((FormId, EmrSubmissionStatus.Sending, Now, UserId), (submission.FormId, submission.Status, submission.StartedAtUtc, submission.StartedByUserId));
        Assert.True(submission.IsInProgress(Now.AddMinutes(9)));
        Assert.False(submission.CanStart(Now.AddMinutes(9)));
    }

    [Fact]
    public void Start_RequiresFormAndUser()
    {
        Assert.Throws<DomainException>(() => EmrSubmission.Start(Guid.Empty, UserId, Now));
        Assert.Throws<DomainException>(() => EmrSubmission.Start(FormId, Guid.Empty, Now));
    }

    [Fact]
    public void Uploaded_ThenMarkSent_RecordsTheFileAndTheSender()
    {
        var submission = EmrSubmission.Start(FormId, UserId, Now);

        submission.Uploaded(" TN01-99000001-PDT-2026-000001.pdf ", " https://files.invalid/d/1 ", new string('a', 64), true, " 701 ", Now.AddSeconds(5));
        submission.MarkSent(UserId, Now.AddSeconds(6));

        Assert.Equal(
            ("TN01-99000001-PDT-2026-000001.pdf", "https://files.invalid/d/1", true, "701", EmrSubmissionStatus.Sent, Now.AddSeconds(6), UserId),
            (submission.FileName, submission.FilePath, submission.DigitallySigned, submission.HisEmployeeId, submission.Status,
                submission.SentAtUtc, submission.SentByUserId));
        Assert.False(submission.CanStart(Now.AddDays(1)));
        Assert.Throws<DomainException>(() => submission.Restart(UserId, Now.AddDays(1)));
    }

    [Fact]
    public void Failed_CanRestart_KeepingTheAttachmentId()
    {
        var submission = EmrSubmission.Start(FormId, UserId, Now);
        var attachmentId = submission.AttachmentId;

        submission.MarkFailed(new string('x', 600), Now.AddSeconds(3));
        Assert.Equal((EmrSubmissionStatus.Failed, EmrSubmission.ErrorMaxLength), (submission.Status, submission.Error!.Length));

        var other = Guid.NewGuid();
        submission.Restart(other, Now.AddMinutes(1));

        Assert.Equal((EmrSubmissionStatus.Sending, attachmentId, other, (string?)null), (submission.Status, submission.AttachmentId, submission.StartedByUserId, submission.Error));
    }

    [Fact]
    public void Sending_BlocksARestart_UntilItIsStale()
    {
        var submission = EmrSubmission.Start(FormId, UserId, Now);

        Assert.Throws<DomainException>(() => submission.Restart(UserId, Now.AddMinutes(5)));

        submission.Restart(UserId, Now + EmrSubmission.StaleAfter);
        Assert.Equal(Now + EmrSubmission.StaleAfter, submission.StartedAtUtc);
    }

    [Fact]
    public void OutcomesRequireASendingSubmission()
    {
        var submission = EmrSubmission.Start(FormId, UserId, Now);
        submission.MarkFailed("Lỗi giả lập", Now);

        Assert.Throws<DomainException>(() => submission.MarkSent(UserId, Now));
        Assert.Throws<DomainException>(() => submission.MarkFailed("Lỗi", Now));
        Assert.Throws<DomainException>(() => submission.Uploaded("a.pdf", "p", "h", false, "701", Now));
    }

    [Theory]
    [InlineData("", "p", "701")]
    [InlineData("a.pdf", " ", "701")]
    [InlineData("a.pdf", "p", "")]
    public void Uploaded_RejectsEmptyValues(string fileName, string filePath, string employeeId)
    {
        var submission = EmrSubmission.Start(FormId, UserId, Now);

        Assert.Throws<DomainException>(() => submission.Uploaded(fileName, filePath, "h", false, employeeId, Now));
    }

    [Fact]
    public void MarkFailed_WithoutAMessage_UsesAGenericOne()
    {
        var submission = EmrSubmission.Start(FormId, UserId, Now);

        submission.MarkFailed("  ", Now);

        Assert.Equal("Gửi lỗi.", submission.Error);
    }
}
