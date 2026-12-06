using Consent.Domain.Common;
using Consent.Domain.Documents;

namespace Consent.Domain.Tests;

/// <summary>
/// Trình ký văn bản (quyết định 93): giao soạn, tự lập hồ sơ, trình ký theo thứ tự người ký, đồng ý, trả lại, trình lại, rút, ban hành,
/// hủy; quyền thêm, bỏ file theo trạng thái; nhật ký các mốc thời gian; quá hạn. Dữ liệu giả lập.
/// </summary>
public sealed class DocRequestDomainTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 7, 1, 0, 0, TimeSpan.Zero);
    private static readonly DateOnly Today = new(2026, 12, 7);
    private static readonly Guid Office = Guid.NewGuid();
    private static readonly DocActor Leader = new(Guid.NewGuid(), "Trưởng phòng (giả lập)");
    private static readonly DocPerson DrafterPerson = new(Guid.NewGuid(), "Chuyên viên A (giả lập)", Office);
    private static readonly DocActor Drafter = new(DrafterPerson.UserId, DrafterPerson.Name);
    private static readonly DocSigner Head = new(Leader.UserId, Leader.Name, "Trưởng phòng");
    private static readonly DocSigner Deputy = new(Guid.NewGuid(), "Phó Giám đốc (giả lập)", "Phó Giám đốc");
    private static readonly DocSigner Director = new(Guid.NewGuid(), "Giám đốc (giả lập)", "Giám đốc");
    private static readonly DocActor DeputyActor = new(Deputy.UserId, Deputy.Name);
    private static readonly DocActor DirectorActor = new(Director.UserId, Director.Name);
    private static readonly DocActor Clerk = new(Guid.NewGuid(), "Văn thư (giả lập)");
    private static readonly DocActor Stranger = new(Guid.NewGuid(), "Người ngoài (giả lập)");

    private static DocContent Content(DateOnly? due = null, string? title = "Kế hoạch tập huấn (giả lập)") =>
        new(title, DocType.Plan, "Soạn theo kết luận giao ban (giả lập)", due);

    private static DocRequest Assigned() => DocRequest.Assign(2026, 7, Content(Today.AddDays(5)), DrafterPerson, Leader, Now, Today);

    private static DocRequest SelfDraft() => DocRequest.Draft(2026, 8, Content(), DrafterPerson, Now, Today);

    private static DocRequest InReview(params DocSigner[] signers)
    {
        var doc = SelfDraft();
        doc.Submit(signers.Length == 0 ? [Head, Deputy, Director] : signers, null, hasDraftFile: true, Drafter, Now.AddHours(1));
        return doc;
    }

    private static DocUpload Upload(DocRequest doc, DocFileKind kind, Guid? stepId = null) =>
        DocUpload.Start(doc.Id, kind, stepId, "ban-thao.pdf", 1000, Drafter.UserId, Now);

    [Fact]
    public void Assign_WaitsForDrafter_ThenAccept_StartsDrafting()
    {
        var doc = Assigned();

        Assert.Equal("TK-2026-0007", doc.Code);
        Assert.Equal(DocStatus.Requested, doc.Status);
        Assert.Equal(Leader.UserId, doc.RequestedByUserId);
        Assert.Equal(Leader.UserId, doc.OwnerUserId);
        Assert.Equal(Office, doc.DepartmentId);
        Assert.Null(doc.AcceptedAtUtc);
        var assigned = Assert.Single(doc.Events);
        Assert.Equal(DocEventKind.Assigned, assigned.Kind);
        Assert.Contains("hạn 12/12/2026", assigned.Note, StringComparison.Ordinal);

        Assert.Throws<DomainException>(() => doc.Accept(Stranger, Now));
        Assert.Throws<DomainException>(() => doc.Submit([Head], null, true, Drafter, Now));
        doc.Accept(Drafter, Now.AddMinutes(10));

        Assert.Equal(DocStatus.Drafting, doc.Status);
        Assert.Equal(Now.AddMinutes(10), doc.AcceptedAtUtc);
        Assert.Equal([1, 2], doc.Events.Select(e => e.Sequence));
        Assert.Throws<DomainException>(() => doc.Accept(Drafter, Now));
    }

    [Fact]
    public void Assign_NeedsDueDate_AnotherDrafter_ValidContent()
    {
        Assert.Contains("hạn hoàn thành", Assert.Throws<DomainException>(
            () => DocRequest.Assign(2026, 1, Content(), DrafterPerson, Leader, Now, Today)).Message, StringComparison.Ordinal);
        Assert.Throws<DomainException>(
            () => DocRequest.Assign(2026, 1, Content(Today.AddDays(1)), new DocPerson(Leader.UserId, Leader.Name, null), Leader, Now, Today));
        Assert.Throws<DomainException>(() => DocRequest.Assign(2026, 1, Content(Today.AddDays(-1)), DrafterPerson, Leader, Now, Today));
        Assert.Throws<DomainException>(
            () => DocRequest.Assign(2026, 1, Content(Today.AddDays(DocRequest.MaxDueDays + 1)), DrafterPerson, Leader, Now, Today));
        Assert.Throws<DomainException>(() => DocRequest.Draft(2026, 1, Content(title: " "), DrafterPerson, Now, Today));
        Assert.Throws<DomainException>(() => DocRequest.Draft(2026, 1, Content() with { DocType = (DocType)99 }, DrafterPerson, Now, Today));
        Assert.Throws<DomainException>(() => DocRequest.Draft(2026, 0, Content(), DrafterPerson, Now, Today));
    }

    [Fact]
    public void Draft_BySelf_IsDraftingAtOnce_WithoutDueDate()
    {
        var doc = SelfDraft();

        Assert.Equal(DocStatus.Drafting, doc.Status);
        Assert.Null(doc.RequestedByUserId);
        Assert.Equal(Drafter.UserId, doc.OwnerUserId);
        Assert.Equal(Now, doc.AcceptedAtUtc);
        Assert.Null(doc.DueDate);
        Assert.Equal(DocEventKind.Created, Assert.Single(doc.Events).Kind);
    }

    [Fact]
    public void Edit_OwnerChangesEverything_AssignedDrafterCannotChangeDueDate()
    {
        var doc = Assigned();
        doc.Accept(Drafter, Now);

        doc.Edit(new DocContent("Tên mới (giả lập)", DocType.Report, null, Today.AddDays(30)), Drafter, Now, Today);
        Assert.Equal("Tên mới (giả lập)", doc.Title);
        Assert.Equal(DocType.Report, doc.DocType);
        Assert.Equal(Today.AddDays(5), doc.DueDate);

        doc.Edit(new DocContent("Tên mới (giả lập)", DocType.Report, null, Today.AddDays(30)), Leader, Now, Today);
        Assert.Equal(Today.AddDays(30), doc.DueDate);
        Assert.Contains("06/01/2027", doc.Events.Last().Note, StringComparison.Ordinal);

        Assert.Throws<DomainException>(() => doc.Edit(Content(), Leader, Now, Today));
        Assert.Throws<DomainException>(() => doc.Edit(Content(Today.AddDays(1)), Stranger, Now, Today));
        doc.Submit([Head], null, true, Drafter, Now);
        Assert.Throws<DomainException>(() => doc.Edit(Content(Today.AddDays(1)), Leader, Now, Today));
    }

    [Fact]
    public void Edit_KeepsAnOldDueDateThatIsNowInThePast()
    {
        var doc = Assigned();
        doc.Accept(Drafter, Now);
        var later = Today.AddDays(20);

        doc.Edit(new DocContent("Sửa tên khi đã quá hạn (giả lập)", DocType.Plan, null, Today.AddDays(5)), Leader, Now, later);

        Assert.Equal(Today.AddDays(5), doc.DueDate);
        Assert.Throws<DomainException>(() => doc.Edit(Content(Today.AddDays(6)), Leader, Now, later));
    }

    [Fact]
    public void Submit_CreatesStepsInOrder_FirstSignerReceivesAtOnce()
    {
        var doc = SelfDraft();

        doc.Submit([Head, Deputy, Director], "Kính trình (giả lập)", hasDraftFile: true, Drafter, Now.AddHours(1));

        Assert.Equal(DocStatus.InReview, doc.Status);
        Assert.Equal(1, doc.Round);
        Assert.Equal(Head.UserId, doc.CurrentSignerUserId);
        Assert.Equal(Now.AddHours(1), doc.SubmittedAtUtc);
        Assert.Equal(Now.AddHours(1), doc.FirstSubmittedAtUtc);
        var steps = doc.Steps.OrderBy(s => s.Order).ToList();
        Assert.Equal([1, 2, 3], steps.Select(s => s.Order));
        Assert.Equal([DocStepStatus.Current, DocStepStatus.Waiting, DocStepStatus.Waiting], steps.Select(s => s.Status));
        Assert.Equal(Now.AddHours(1), steps[0].ReceivedAtUtc);
        Assert.Null(steps[1].ReceivedAtUtc);
        Assert.Equal("Phó Giám đốc", steps[1].SignerTitle);
        var submitted = doc.Events.Last();
        Assert.Equal(DocEventKind.Submitted, submitted.Kind);
        Assert.Equal(1, submitted.Round);
        Assert.Contains("Trưởng phòng (giả lập) → Phó Giám đốc (giả lập) → Giám đốc (giả lập)", submitted.Note, StringComparison.Ordinal);
        Assert.Contains("Kính trình", submitted.Note, StringComparison.Ordinal);
    }

    [Fact]
    public void Submit_Rejects_NoDraft_NoSigner_Duplicate_Self_TooMany_NotDrafter()
    {
        var doc = SelfDraft();

        Assert.Contains("bản thảo", Assert.Throws<DomainException>(() => doc.Submit([Head], null, false, Drafter, Now)).Message, StringComparison.Ordinal);
        Assert.Throws<DomainException>(() => doc.Submit([], null, true, Drafter, Now));
        Assert.Throws<DomainException>(() => doc.Submit([Head, Deputy, Head], null, true, Drafter, Now));
        Assert.Throws<DomainException>(() => doc.Submit([new DocSigner(Drafter.UserId, Drafter.Name, null)], null, true, Drafter, Now));
        Assert.Throws<DomainException>(() => doc.Submit(
            [.. Enumerable.Range(0, DocRequest.MaxSigners + 1).Select(i => new DocSigner(Guid.NewGuid(), $"Người ký {i} (giả lập)", null))],
            null, true, Drafter, Now));
        Assert.Throws<DomainException>(() => doc.Submit([Head], null, true, Leader, Now));
        Assert.Equal(DocStatus.Drafting, doc.Status);
        Assert.Empty(doc.Steps);
        Assert.Equal(0, doc.Round);
    }

    [Fact]
    public void Approve_PassesToNextSigner_LastApprovalCompletes()
    {
        var doc = InReview();

        Assert.Throws<DomainException>(() => doc.Approve(null, DeputyActor, Now));
        doc.Approve("Đồng ý (giả lập)", Leader, Now.AddHours(2));

        var steps = doc.Steps.OrderBy(s => s.Order).ToList();
        Assert.Equal(DocStepStatus.Approved, steps[0].Status);
        Assert.Equal(Now.AddHours(2), steps[0].DecidedAtUtc);
        Assert.Equal("Đồng ý (giả lập)", steps[0].Comment);
        Assert.Equal(DocStepStatus.Current, steps[1].Status);
        Assert.Equal(Now.AddHours(2), steps[1].ReceivedAtUtc);
        Assert.Equal(Deputy.UserId, doc.CurrentSignerUserId);
        Assert.Equal(DocStatus.InReview, doc.Status);
        Assert.Throws<DomainException>(() => doc.Approve(null, Leader, Now));

        doc.Approve(null, DeputyActor, Now.AddHours(3));
        doc.Approve(null, DirectorActor, Now.AddHours(5));

        Assert.Equal(DocStatus.Approved, doc.Status);
        Assert.Equal(Now.AddHours(5), doc.ApprovedAtUtc);
        Assert.Null(doc.CurrentSignerUserId);
        Assert.Null(doc.CurrentStep);
        Assert.Equal(
            [DocEventKind.Created, DocEventKind.Submitted, DocEventKind.StepApproved, DocEventKind.StepApproved, DocEventKind.StepApproved, DocEventKind.Completed],
            doc.Events.OrderBy(e => e.Sequence).Select(e => e.Kind));
        Assert.Throws<DomainException>(() => doc.Approve(null, DirectorActor, Now));
    }

    [Fact]
    public void Return_NeedsComment_SkipsLaterSteps_ThenResubmitIsRoundTwo()
    {
        var doc = InReview();
        doc.Approve(null, Leader, Now.AddHours(2));

        Assert.Throws<DomainException>(() => doc.Return("  ", DeputyActor, Now));
        Assert.Throws<DomainException>(() => doc.Return("Sửa", DirectorActor, Now));
        doc.Return("Sửa căn cứ pháp lý (giả lập)", DeputyActor, Now.AddHours(3));

        Assert.Equal(DocStatus.Returned, doc.Status);
        Assert.Null(doc.CurrentSignerUserId);
        Assert.Equal(
            [DocStepStatus.Approved, DocStepStatus.Returned, DocStepStatus.Skipped], doc.Steps.OrderBy(s => s.Order).Select(s => s.Status));
        Assert.Equal("Sửa căn cứ pháp lý (giả lập)", doc.Events.Last().Note);
        Assert.Throws<DomainException>(() => doc.Approve(null, DirectorActor, Now));

        doc.Submit([Deputy, Director], null, true, Drafter, Now.AddHours(6));

        Assert.Equal(2, doc.Round);
        Assert.Equal(DocStatus.InReview, doc.Status);
        Assert.Equal(Now.AddHours(1), doc.FirstSubmittedAtUtc);
        Assert.Equal(Now.AddHours(6), doc.SubmittedAtUtc);
        Assert.Equal(5, doc.Steps.Count);
        Assert.Equal(Deputy.UserId, doc.CurrentStep!.SignerUserId);
        Assert.Equal(2, doc.CurrentStep.Round);
        Assert.Equal(2, doc.Events.Last().Round);
    }

    [Fact]
    public void Withdraw_ByDrafter_ReturnsToDrafting()
    {
        var doc = InReview();

        Assert.Throws<DomainException>(() => doc.Withdraw("Nhầm", Leader, Now));
        Assert.Throws<DomainException>(() => doc.Withdraw(null, Drafter, Now));
        doc.Withdraw("Chọn nhầm người ký (giả lập)", Drafter, Now.AddHours(2));

        Assert.Equal(DocStatus.Drafting, doc.Status);
        Assert.All(doc.Steps, s => Assert.Equal(DocStepStatus.Skipped, s.Status));
        Assert.Null(doc.CurrentSignerUserId);
        Assert.Equal(DocEventKind.Withdrawn, doc.Events.Last().Kind);
        Assert.Throws<DomainException>(() => doc.Withdraw("Lần nữa", Drafter, Now));
    }

    [Fact]
    public void Issue_OnlyWhenApproved_NeedsNumberDateAndIssuedFile()
    {
        var doc = InReview(Head);
        Assert.Throws<DomainException>(() => doc.Issue("12/KH-BV", Today, true, Clerk, Now, Today));
        doc.Approve(null, Leader, Now.AddHours(2));

        Assert.Throws<DomainException>(() => doc.Issue(" ", Today, true, Clerk, Now, Today));
        Assert.Throws<DomainException>(() => doc.Issue("12/KH-BV", null, true, Clerk, Now, Today));
        Assert.Throws<DomainException>(() => doc.Issue("12/KH-BV", Today.AddDays(1), true, Clerk, Now, Today));
        Assert.Contains("bản ban hành", Assert.Throws<DomainException>(
            () => doc.Issue("12/KH-BV", Today, false, Clerk, Now, Today)).Message, StringComparison.Ordinal);
        doc.Issue(" 12/KH-BV ", Today, true, Clerk, Now.AddHours(4), Today);

        Assert.Equal(DocStatus.Issued, doc.Status);
        Assert.Equal("12/KH-BV", doc.IssuedNumber);
        Assert.Equal(Today, doc.IssuedDate);
        Assert.Equal(Clerk.UserId, doc.IssuedByUserId);
        Assert.Equal(Now.AddHours(4), doc.IssuedAtUtc);
        Assert.False(doc.IsOpen);
        Assert.Contains("Số 12/KH-BV, ngày 07/12/2026", doc.Events.Last().Note, StringComparison.Ordinal);
        Assert.Throws<DomainException>(() => doc.Cancel("Hủy", Drafter, Now));
    }

    [Fact]
    public void Cancel_ByOwnerOnly_NeedsReason_StopsTheRound()
    {
        var assigned = Assigned();
        Assert.Throws<DomainException>(() => assigned.Cancel("Không soạn", Drafter, Now));
        Assert.Throws<DomainException>(() => assigned.Cancel(null, Leader, Now));
        assigned.Cancel("Không còn cần (giả lập)", Leader, Now.AddHours(1));
        Assert.Equal(DocStatus.Cancelled, assigned.Status);
        Assert.Equal("Không còn cần (giả lập)", assigned.CancelReason);
        Assert.Equal(Leader.Name, assigned.CancelledByName);
        Assert.Throws<DomainException>(() => assigned.Cancel("Lần nữa", Leader, Now));
        Assert.Throws<DomainException>(() => assigned.Accept(Drafter, Now));

        var reviewing = InReview();
        reviewing.Cancel("Thôi trình (giả lập)", Drafter, Now.AddHours(2));
        Assert.All(reviewing.Steps, s => Assert.Equal(DocStepStatus.Skipped, s.Status));
        Assert.Null(reviewing.CurrentSignerUserId);
        Assert.Throws<DomainException>(() => reviewing.Approve(null, Leader, Now));
    }

    [Fact]
    public void Involves_Requester_Drafter_AndEverySignerOfEveryRound()
    {
        var doc = Assigned();
        doc.Accept(Drafter, Now);
        doc.Submit([Deputy], null, true, Drafter, Now);
        doc.Return("Sửa (giả lập)", DeputyActor, Now);
        doc.Submit([Director], null, true, Drafter, Now);

        Assert.True(doc.Involves(Leader.UserId));
        Assert.True(doc.Involves(Drafter.UserId));
        Assert.True(doc.Involves(Deputy.UserId));
        Assert.True(doc.Involves(Director.UserId));
        Assert.False(doc.Involves(Stranger.UserId));
    }

    [Fact]
    public void DraftFiles_OnlyDrafterWhileDrafting_LockedOnceSubmitted()
    {
        var doc = SelfDraft();
        Assert.True(doc.CanAddFile(DocFileKind.Draft, null, Drafter.UserId, false));
        Assert.False(doc.CanAddFile(DocFileKind.Draft, null, Leader.UserId, true));
        Assert.False(doc.CanAddFile(DocFileKind.Issued, null, Clerk.UserId, true));
        var draft = DocFile.Create(doc, Upload(doc, DocFileKind.Draft), "khoa-1", Drafter, Now);
        Assert.Equal(1, draft.Round);
        Assert.True(doc.CanRemoveFile(draft, Drafter.UserId, false));
        Assert.False(doc.CanRemoveFile(draft, Leader.UserId, true));

        doc.Submit([Head], null, true, Drafter, Now);
        Assert.False(doc.CanAddFile(DocFileKind.Draft, null, Drafter.UserId, false));
        Assert.False(doc.CanRemoveFile(draft, Drafter.UserId, false));

        doc.Return("Sửa (giả lập)", Leader, Now);
        Assert.True(doc.CanAddFile(DocFileKind.Draft, null, Drafter.UserId, false));
        Assert.False(doc.CanRemoveFile(draft, Drafter.UserId, false));
        var second = DocFile.Create(doc, Upload(doc, DocFileKind.Draft), "khoa-2", Drafter, Now);
        Assert.Equal(2, second.Round);
        Assert.True(doc.CanRemoveFile(second, Drafter.UserId, false));
    }

    [Fact]
    public void SignedFiles_CurrentSigner_ThenDrafterAndClerkForApprovedSteps()
    {
        var doc = InReview(Head, Deputy);
        var steps = doc.Steps.OrderBy(s => s.Order).ToList();

        Assert.True(doc.CanAddFile(DocFileKind.Signed, steps[0].Id, Leader.UserId, false));
        Assert.False(doc.CanAddFile(DocFileKind.Signed, steps[0].Id, Drafter.UserId, false));
        Assert.False(doc.CanAddFile(DocFileKind.Signed, steps[0].Id, Clerk.UserId, true));
        Assert.False(doc.CanAddFile(DocFileKind.Signed, steps[1].Id, Deputy.UserId, false));
        Assert.False(doc.CanAddFile(DocFileKind.Signed, null, Leader.UserId, false));
        Assert.False(doc.CanAddFile(DocFileKind.Signed, Guid.NewGuid(), Leader.UserId, false));

        doc.Approve(null, Leader, Now);
        Assert.True(doc.CanAddFile(DocFileKind.Signed, steps[0].Id, Leader.UserId, false));
        Assert.True(doc.CanAddFile(DocFileKind.Signed, steps[0].Id, Drafter.UserId, false));
        Assert.True(doc.CanAddFile(DocFileKind.Signed, steps[0].Id, Clerk.UserId, true));
        Assert.False(doc.CanAddFile(DocFileKind.Signed, steps[0].Id, Stranger.UserId, false));
        var signed = DocFile.Create(doc, Upload(doc, DocFileKind.Signed, steps[0].Id), "khoa-3", Drafter, Now);
        Assert.Equal(1, signed.Round);
        Assert.Equal(steps[0].Id, signed.StepId);
        Assert.True(doc.CanRemoveFile(signed, Drafter.UserId, false));
        Assert.False(doc.CanRemoveFile(signed, Leader.UserId, false));

        doc.Return("Sửa (giả lập)", DeputyActor, Now);
        Assert.False(doc.CanAddFile(DocFileKind.Signed, steps[0].Id, Leader.UserId, false));
        Assert.False(doc.CanRemoveFile(signed, Drafter.UserId, false));
    }

    [Fact]
    public void IssuedFiles_ClerkOnlyWhileApproved()
    {
        var doc = InReview(Head);
        Assert.False(doc.CanAddFile(DocFileKind.Issued, null, Clerk.UserId, true));
        doc.Approve(null, Leader, Now);

        Assert.True(doc.CanAddFile(DocFileKind.Issued, null, Clerk.UserId, true));
        Assert.False(doc.CanAddFile(DocFileKind.Issued, null, Drafter.UserId, false));
        Assert.False(doc.CanAddFile(DocFileKind.Issued, Guid.NewGuid(), Clerk.UserId, true));
        var issued = DocFile.Create(doc, Upload(doc, DocFileKind.Issued), "khoa-4", Clerk, Now);
        Assert.True(doc.CanRemoveFile(issued, Guid.NewGuid(), true));
        Assert.False(doc.CanRemoveFile(issued, Drafter.UserId, false));

        doc.RecordFile(issued, added: true, Clerk, Now);
        Assert.Equal(DocEventKind.FileAdded, doc.Events.Last().Kind);
        Assert.Equal("Bản ban hành: ban-thao.pdf", doc.Events.Last().Note);
        doc.Issue("01/QĐ-BV", Today, true, Clerk, Now, Today);
        Assert.False(doc.CanAddFile(DocFileKind.Issued, null, Clerk.UserId, true));
        Assert.False(doc.CanRemoveFile(issued, Clerk.UserId, true));
    }

    [Fact]
    public void Overdue_WhileNotYetApproved_AfterTheDueDate()
    {
        var doc = Assigned();
        Assert.False(doc.IsOverdue(Today.AddDays(5)));
        Assert.True(doc.IsOverdue(Today.AddDays(6)));
        doc.Accept(Drafter, Now);
        doc.Submit([Head], null, true, Drafter, Now);
        Assert.True(doc.IsOverdue(Today.AddDays(6)));
        doc.Approve(null, Leader, Now);
        Assert.False(doc.IsOverdue(Today.AddDays(6)));
        Assert.False(SelfDraft().IsOverdue(Today.AddDays(900)));
    }

    [Fact]
    public void Upload_ChecksNameSizeAndChunks()
    {
        var doc = SelfDraft();
        Assert.Throws<DomainException>(() => DocUpload.Start(doc.Id, DocFileKind.Draft, null, "virus.exe", 10, Drafter.UserId, Now));
        Assert.Throws<DomainException>(() => DocUpload.Start(doc.Id, DocFileKind.Draft, null, "a.pdf", 0, Drafter.UserId, Now));
        Assert.Throws<DomainException>(() => DocUpload.Start(doc.Id, DocFileKind.Draft, null, "a.pdf", (10L * 1024 * 1024) + 1, Drafter.UserId, Now));

        var upload = DocUpload.Start(doc.Id, DocFileKind.Draft, null, " to-trinh.docx ", DocUpload.ChunkBytes + 5, Drafter.UserId, Now);
        Assert.Equal("to-trinh.docx", upload.FileName);
        Assert.Equal(2, upload.ChunkCount);
        upload.CheckChunk(0, DocUpload.ChunkBytes);
        upload.CheckChunk(1, 5);
        Assert.Throws<DomainException>(() => upload.CheckChunk(1, 6));
        Assert.Throws<DomainException>(() => upload.CheckChunk(2, 5));
        Assert.Throws<DomainException>(() => DocUploadChunk.Create(upload, 0, new byte[3]));
        Assert.False(upload.IsExpired(Now.AddHours(23)));
        Assert.True(upload.IsExpired(Now.AddHours(25)));
    }
}
