using Consent.Domain.Common;
using Consent.Domain.Emr;

namespace Consent.Domain.Tests;

/// <summary>Đẩy PDF lên HIS (quyết định 196): lần gửi, nơi lưu, liên kết tài khoản HIS. Dữ liệu giả lập.</summary>
public sealed class EmrTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 30, 8, 0, 0, TimeSpan.Zero);
    private static readonly Guid UserId = Guid.NewGuid();
    private static readonly string Hash = new('a', 64);

    private static EmrSubmission Start() =>
        EmrSubmission.Start(EmrTarget.Test, EmrFormKind.ConsentForm, Guid.NewGuid(), Now, UserId, "Người gửi (giả lập)", Now);

    [Fact]
    public void Start_CreatesAVersion4Id_ThatSurvivesRetries()
    {
        var submission = Start();
        var id = submission.AttachmentId;

        submission.MarkFailed(new string('x', 600), Now);
        submission.Restart(Guid.NewGuid(), "Người khác (giả lập)", Now.AddMinutes(1));

        Assert.Equal(id, submission.AttachmentId);
        Assert.Equal((36, '4', id.ToLowerInvariant()), (id.Length, id[14], id));
        Assert.Equal((EmrSubmissionStatus.Sending, "Người khác (giả lập)", (string?)null), (submission.Status, submission.StartedByName, submission.Error));
    }

    [Fact]
    public void Restart_OnlyWhenFailedOrStale()
    {
        var running = Start();
        Assert.True(running.IsInProgress(Now.AddMinutes(9)));
        Assert.Throws<DomainException>(() => running.Restart(UserId, "A", Now.AddMinutes(9)));
        running.Restart(UserId, "A", Now + EmrSubmission.StaleAfter);

        running.MarkSent(Now.AddMinutes(11));
        Assert.False(running.CanStart(Now.AddDays(1)));
        Assert.Throws<DomainException>(() => running.Restart(UserId, "A", Now.AddDays(1)));
        Assert.Throws<DomainException>(() => running.MarkFailed("lỗi", Now));
        Assert.Equal(Now.AddMinutes(11), running.SentAtUtc);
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
        Assert.Throws<DomainException>(() => EmrSubmission.Start(EmrTarget.Test, EmrFormKind.Assessment, Guid.Empty, Now, UserId, "A", Now));
        Assert.Throws<DomainException>(() => EmrSubmission.Start(EmrTarget.Test, EmrFormKind.Assessment, Guid.NewGuid(), Now, Guid.Empty, "A", Now));
        var place = EmrFilingPlace.Create(
            EmrTarget.Test, EmrFormKind.ConsentForm, "CK-01", new("14", "DEMO", "Phiếu mẫu"), new("43", "Hồ sơ mẫu", null, false), Now);
        Assert.Throws<DomainException>(() => Start().UsePlace(place, " ", Now));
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
