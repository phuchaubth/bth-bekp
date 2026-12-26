using Consent.Application.Abstractions;
using Consent.Application.Common;
using Consent.Application.ConsentForms;
using Consent.Domain.Authorization;
using Consent.Domain.Common;
using Consent.Domain.Documents;
using Consent.Domain.Meetings;
using Consent.Shared;

namespace Consent.Application.Documents;

/// <summary>
/// Trình ký văn bản (quyết định 93). Nhân viên (quyền <c>documents.use</c>) nhận việc soạn được giao hoặc tự lập hồ sơ, đính kèm bản thảo,
/// chọn người ký theo thứ tự và trình; người ký Đồng ý hoặc Trả lại, đính kèm bản đã ký; lãnh đạo (<c>documents.assign</c>) giao soạn có hạn;
/// văn thư (<c>documents.issue</c>) ghi số, ngày, đính kèm bản đóng dấu và ban hành. Chỉ người có tên trong hồ sơ, văn thư và người theo dõi
/// (<c>documents.monitor</c>) xem được hồ sơ. Mọi thao tác ghi mốc thời gian vào nhật ký của hồ sơ.
/// </summary>
public sealed partial class DocService(
    IDocRepository docs,
    IUserRepository users,
    IDepartmentRepository departments,
    IDocumentStore store,
    IUnitOfWork unitOfWork,
    ICurrentUser currentUser,
    IClock clock,
    Notifications.PushNotifier push)
{
    /// <summary>Số hồ sơ tối đa mỗi lần xem danh sách.</summary>
    public const int MaxList = 300;

    /// <summary>Số người tối đa mỗi lần tìm người soạn, người ký.</summary>
    public const int MaxPeople = 30;

    private static readonly (string Prefix, string Field)[] Fields =
    [
        ("Tên văn bản", "title"), ("Chọn loại văn bản", "docType"), ("Nội dung yêu cầu", "summary"), ("Hạn hoàn thành", "dueDate"),
        ("Chọn người soạn", "drafterUserId"), ("Chọn người ký", "signerUserIds"), ("Lời trình", "note"), ("Ý kiến", "note"),
        ("Lý do", "note"), ("Số, ký hiệu văn bản", "number"), ("Ngày văn bản", "issuedDate"),
        ("Tên file", "fileName"), ("Chỉ nhận file", "fileName"), ("File tối đa", "fileName"), ("File rỗng", "fileName"),
        ("Chọn file", "fileName"),
    ];

    private bool IsClerk => currentUser.HasPermission(Permissions.DocumentsIssue);

    private bool CanAssign => currentUser.HasPermission(Permissions.DocumentsAssign);

    private bool SeesAll => IsClerk || currentUser.HasPermission(Permissions.DocumentsMonitor);

    private bool CanUse => currentUser.HasPermission(Permissions.DocumentsUse) || CanAssign || SeesAll;

    private DateOnly Today => DateOnly.FromDateTime(clock.UtcNow.ToOffset(ConsentFormService.VietnamOffset).DateTime);

    /// <summary>Số hồ sơ chờ tôi xử lý và việc tôi được làm.</summary>
    public async Task<Result<DocSummaryDto>> SummaryAsync(CancellationToken cancellationToken)
    {
        if (Guard() is { } error)
        {
            return error;
        }

        var todo = await docs.CountTodoAsync(currentUser.UserId!.Value, IsClerk, cancellationToken).ConfigureAwait(false);
        return new DocSummaryDto(todo, CanAssign, IsClerk, SeesAll);
    }

    /// <summary>Danh sách hồ sơ theo hộp; hộp Tất cả chỉ dành cho văn thư, người theo dõi.</summary>
    public async Task<Result<IReadOnlyList<DocListItemDto>>> ListAsync(
        DocBox box, DocStatus? status, string? text, CancellationToken cancellationToken)
    {
        if (Guard() is { } error)
        {
            return error;
        }

        if (!Enum.IsDefined(box) || (status is { } s && !Enum.IsDefined(s)))
        {
            return Error.ValidationField("box", "Bộ lọc không hợp lệ.");
        }

        if (box == DocBox.All && !SeesAll)
        {
            return Error.Forbidden("documents.all_forbidden", "Chỉ văn thư và người theo dõi trình ký xem được mọi hồ sơ.");
        }

        var me = currentUser.UserId!.Value;
        var search = string.IsNullOrWhiteSpace(text) ? null : text.Trim();
        var found = await docs.ListAsync(new DocListFilter(box, me, IsClerk, status, search, MaxList), cancellationToken).ConfigureAwait(false);
        var names = await DepartmentNamesAsync(cancellationToken).ConfigureAwait(false);
        return Result.Success<IReadOnlyList<DocListItemDto>>([.. found.Select(r => ToItem(r, me, names))]);
    }

    public async Task<Result<DocDetailDto>> GetAsync(Guid id, CancellationToken cancellationToken)
    {
        var found = await VisibleAsync(id, cancellationToken).ConfigureAwait(false);
        return found.IsFailure ? found.Error! : await DetailAsync(found.Value, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Tìm người soạn, người ký: nhân viên có quyền dùng phân hệ, trừ chính mình.</summary>
    public async Task<Result<IReadOnlyList<DocPersonDto>>> SearchPeopleAsync(string? text, CancellationToken cancellationToken)
    {
        if (Guard() is { } error)
        {
            return error;
        }

        var search = string.IsNullOrWhiteSpace(text) ? null : text.Trim();
        var people = await docs.ListPeopleAsync(null, search, MaxPeople + 1, cancellationToken).ConfigureAwait(false);
        return Result.Success<IReadOnlyList<DocPersonDto>>([.. people.Where(p => p.UserId != currentUser.UserId).Take(MaxPeople)]);
    }

    /// <summary>Lập hồ sơ: tự soạn, hoặc giao một nhân viên soạn (quyền giao).</summary>
    public async Task<Result<DocDetailDto>> CreateAsync(SaveDocRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (Guard() is { } error)
        {
            return error;
        }

        var me = await PersonAsync(cancellationToken).ConfigureAwait(false);
        var now = clock.UtcNow;
        var content = new DocContent(request.Title, request.DocType, request.Summary, request.DueDate);
        DocPerson drafter;
        if (request.DrafterUserId is { } drafterId && drafterId != me.UserId)
        {
            if (!CanAssign)
            {
                return Error.Forbidden("documents.assign_forbidden", "Bạn không có quyền giao soạn văn bản.");
            }

            var people = await docs.ListPeopleAsync([drafterId], null, null, cancellationToken).ConfigureAwait(false);
            if (people.Count == 0)
            {
                return Error.ValidationField("drafterUserId", "Chọn người soạn là nhân viên đang sử dụng phần mềm, có quyền trình ký văn bản.");
            }

            drafter = new DocPerson(people[0].UserId, people[0].FullName, people[0].DepartmentId);
        }
        else
        {
            if (!currentUser.HasPermission(Permissions.DocumentsUse))
            {
                return Forbidden();
            }

            drafter = me;
        }

        var number = await docs.NextNumberAsync(Today.Year, cancellationToken).ConfigureAwait(false);
        DocRequest doc;
        try
        {
            doc = drafter.UserId == me.UserId
                ? DocRequest.Draft(Today.Year, number, content, drafter, now, Today)
                : DocRequest.Assign(Today.Year, number, content, drafter, new DocActor(me.UserId, me.Name), now, Today);
        }
        catch (DomainException exception)
        {
            return Field(exception);
        }

        docs.Add(doc);
        return await SaveAsync(doc, cancellationToken, notify: true).ConfigureAwait(false);
    }

    public Task<Result<DocDetailDto>> EditAsync(Guid id, SaveDocRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        return ActAsync(
            id,
            (doc, by, now) => doc.Edit(new DocContent(request.Title, request.DocType, request.Summary, request.DueDate), by, now, Today),
            cancellationToken);
    }

    public Task<Result<DocDetailDto>> AcceptAsync(Guid id, CancellationToken cancellationToken) =>
        ActAsync(id, (doc, by, now) => doc.Accept(by, now), cancellationToken);

    /// <summary>Trình ký: người ký phải là nhân viên đang sử dụng có quyền dùng phân hệ; phải có bản thảo.</summary>
    public async Task<Result<DocDetailDto>> SubmitAsync(Guid id, SubmitDocRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var found = await VisibleAsync(id, cancellationToken).ConfigureAwait(false);
        if (found.IsFailure)
        {
            return found.Error!;
        }

        var doc = found.Value;
        var ids = request.SignerUserIds ?? [];
        var people = ids.Count == 0 || ids.Count > DocRequest.MaxSigners
            ? []
            : await docs.ListPeopleAsync([.. ids.Distinct()], null, null, cancellationToken).ConfigureAwait(false);
        var byId = people.ToDictionary(p => p.UserId);
        if (ids.Count is > 0 and <= DocRequest.MaxSigners && ids.Any(i => !byId.ContainsKey(i)))
        {
            return Error.ValidationField("signerUserIds", "Chọn người ký là nhân viên đang sử dụng phần mềm, có quyền trình ký văn bản.");
        }

        var files = await docs.ListFilesAsync(doc.Id, cancellationToken).ConfigureAwait(false);
        var by = await ActorAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            doc.Submit(
                [.. ids.Where(byId.ContainsKey).Select(i => new DocSigner(i, byId[i].FullName, byId[i].Title))],
                request.Note,
                files.Any(f => f.Kind == DocFileKind.Draft),
                by,
                clock.UtcNow);
        }
        catch (DomainException exception)
        {
            return Field(exception);
        }

        return await SaveAsync(doc, cancellationToken, notify: true).ConfigureAwait(false);
    }

    public Task<Result<DocDetailDto>> ApproveAsync(Guid id, DocNoteRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        return ActAsync(id, (doc, by, now) => doc.Approve(request.Note, by, now), cancellationToken, notify: true);
    }

    public Task<Result<DocDetailDto>> ReturnAsync(Guid id, DocNoteRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        return ActAsync(id, (doc, by, now) => doc.Return(request.Note, by, now), cancellationToken, notify: true);
    }

    public Task<Result<DocDetailDto>> WithdrawAsync(Guid id, DocNoteRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        return ActAsync(id, (doc, by, now) => doc.Withdraw(request.Note, by, now), cancellationToken);
    }

    public Task<Result<DocDetailDto>> CancelAsync(Guid id, DocNoteRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        return ActAsync(id, (doc, by, now) => doc.Cancel(request.Note, by, now), cancellationToken, notify: true);
    }

    /// <summary>Văn thư ban hành: ghi số, ngày văn bản; phải có bản ban hành đính kèm.</summary>
    public async Task<Result<DocDetailDto>> IssueAsync(Guid id, IssueDocRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var found = await VisibleAsync(id, cancellationToken).ConfigureAwait(false);
        if (found.IsFailure)
        {
            return found.Error!;
        }

        if (!IsClerk)
        {
            return Error.Forbidden("documents.issue_forbidden", "Chỉ văn thư ban hành văn bản.");
        }

        var doc = found.Value;
        var files = await docs.ListFilesAsync(doc.Id, cancellationToken).ConfigureAwait(false);
        var by = await ActorAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            doc.Issue(request.Number, request.IssuedDate, files.Any(f => f.Kind == DocFileKind.Issued), by, clock.UtcNow, Today);
        }
        catch (DomainException exception)
        {
            return Field(exception);
        }

        return await SaveAsync(doc, cancellationToken, notify: true).ConfigureAwait(false);
    }

    // ----- File -----

    /// <summary>Bắt đầu tải một file; bỏ các lượt tải dở quá một ngày và lượt tải dở cũ của người này.</summary>
    public async Task<Result<DocUploadDto>> StartUploadAsync(Guid id, StartDocUploadRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var target = await UploadTargetAsync(id, request.Kind, request.StepId, cancellationToken).ConfigureAwait(false);
        if (target.IsFailure)
        {
            return target.Error!;
        }

        var now = clock.UtcNow;
        DocUpload upload;
        try
        {
            upload = DocUpload.Start(id, request.Kind, request.StepId, request.FileName, request.Size, currentUser.UserId!.Value, now);
        }
        catch (DomainException exception)
        {
            return Field(exception);
        }

        await docs.DeleteUploadsBeforeAsync(now - DocUpload.Lifetime, cancellationToken).ConfigureAwait(false);
        await docs.DeleteOlderUploadsAsync(upload.UserId, DocUpload.MaxOpenPerUser - 1, cancellationToken).ConfigureAwait(false);
        docs.Add(upload);
        await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return new DocUploadDto(upload.Id, DocUpload.ChunkBytes, upload.ChunkCount);
    }

    /// <summary>Gửi một phần của file (Base64); gửi lại phần đã có thì bỏ qua.</summary>
    public async Task<Result<DocUploadDto>> UploadChunkAsync(
        Guid uploadId, int index, DocUploadChunkRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var found = await MyUploadAsync(uploadId, cancellationToken).ConfigureAwait(false);
        if (found.IsFailure)
        {
            return found.Error!;
        }

        var upload = found.Value;
        byte[] content;
        try
        {
            content = Convert.FromBase64String(request.Content ?? string.Empty);
            upload.CheckChunk(index, content.Length);
        }
        catch (FormatException)
        {
            return Error.BusinessRule("documents.upload_invalid", "Phần file không hợp lệ: tải lại file.");
        }
        catch (DomainException exception)
        {
            return Error.BusinessRule("documents.upload_invalid", exception.Message);
        }

        if (!await docs.HasChunkAsync(upload.Id, index, cancellationToken).ConfigureAwait(false))
        {
            docs.Add(DocUploadChunk.Create(upload, index, content));
            await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        }

        return new DocUploadDto(upload.Id, DocUpload.ChunkBytes, upload.ChunkCount);
    }

    /// <summary>
    /// Ghép các phần, kiểm tra chữ ký đầu file đúng loại, lưu mã hóa vào kho tài liệu, thêm file và ghi nhật ký (kiểm tra lại quyền, số
    /// file lúc này).
    /// </summary>
    public async Task<Result<DocDetailDto>> CompleteUploadAsync(Guid uploadId, CancellationToken cancellationToken)
    {
        var found = await MyUploadAsync(uploadId, cancellationToken).ConfigureAwait(false);
        if (found.IsFailure)
        {
            return found.Error!;
        }

        var upload = found.Value;
        var target = await UploadTargetAsync(upload.RequestId, upload.Kind, upload.StepId, cancellationToken).ConfigureAwait(false);
        if (target.IsFailure)
        {
            return target.Error!;
        }

        var chunks = await docs.ListChunksAsync(upload.Id, cancellationToken).ConfigureAwait(false);
        if (chunks.Count != upload.ChunkCount || chunks.Select(c => c.Index).Distinct().Count() != upload.ChunkCount)
        {
            return Error.BusinessRule("documents.upload_incomplete", "File chưa tải đủ: tải lại file.");
        }

        var content = new byte[upload.SizeBytes];
        var offset = 0;
        foreach (var chunk in chunks.OrderBy(c => c.Index))
        {
            chunk.Content.CopyTo(content, offset);
            offset += chunk.Content.Length;
        }

        if (!MeetingFileTypes.Matches(upload.FileName, content))
        {
            docs.Remove(upload);
            await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
            return Error.ValidationField("fileName", $"Nội dung không đúng loại file: chỉ nhận file {MeetingFileTypes.AcceptedText} thật.");
        }

        var doc = target.Value;
        var key = await store.SaveAsync(upload.FileName, content, cancellationToken).ConfigureAwait(false);
        var by = await ActorAsync(cancellationToken).ConfigureAwait(false);
        var now = clock.UtcNow;
        var file = DocFile.Create(doc, upload, key, by, now);
        doc.RecordFile(file, added: true, by, now);
        docs.Add(file);
        docs.Remove(upload);
        return await SaveAsync(doc, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Tải file về: mọi người xem được hồ sơ.</summary>
    public async Task<Result<DocDownload>> DownloadFileAsync(Guid fileId, CancellationToken cancellationToken)
    {
        var found = await VisibleFileAsync(fileId, cancellationToken).ConfigureAwait(false);
        if (found.IsFailure)
        {
            return found.Error!;
        }

        var file = found.Value.File;
        try
        {
            var content = await store.ReadAsync(file.StorageKey, cancellationToken).ConfigureAwait(false);
            return new DocDownload(content, file.ContentType, file.FileName);
        }
        catch (DocumentUnavailableException)
        {
            return Error.BusinessRule(
                "documents.file_unavailable", "Không đọc được file đã lưu (mất hoặc hỏng): báo quản trị kiểm tra thư mục lưu tài liệu.");
        }
    }

    /// <summary>Bỏ file (xem <see cref="DocRequest.CanRemoveFile"/>); ghi nhật ký.</summary>
    public async Task<Result<DocDetailDto>> DeleteFileAsync(Guid fileId, CancellationToken cancellationToken)
    {
        var found = await VisibleFileAsync(fileId, cancellationToken).ConfigureAwait(false);
        if (found.IsFailure)
        {
            return found.Error!;
        }

        var (doc, file) = found.Value;
        if (!doc.CanRemoveFile(file, currentUser.UserId!.Value, IsClerk))
        {
            return Error.Forbidden("documents.file_locked", "Không bỏ được file này: file đã nằm trong lần trình, hoặc không phải file bạn tải lên.");
        }

        var by = await ActorAsync(cancellationToken).ConfigureAwait(false);
        doc.RecordFile(file, added: false, by, clock.UtcNow);
        docs.Remove(file);
        return await SaveAsync(doc, cancellationToken).ConfigureAwait(false);
    }

    // ----- Dùng chung -----

    private static Error Field(DomainException exception)
    {
        var match = Fields.FirstOrDefault(f => exception.Message.StartsWith(f.Prefix, StringComparison.Ordinal)
            || exception.Message.StartsWith("Nhập " + LowerFirst(f.Prefix), StringComparison.Ordinal));
        return match.Field is { } field ? Error.ValidationField(field, exception.Message) : Error.BusinessRule("documents.rule", exception.Message);
    }

    private static string LowerFirst(string text) => char.ToLowerInvariant(text[0]) + text[1..];

    private static Error Forbidden() => Error.Forbidden("documents.forbidden", "Bạn không có quyền dùng phân hệ trình ký văn bản.");

    private static Error NotFound() => Error.NotFound("documents.not_found", "Không tìm thấy hồ sơ trình ký.");

    private Error? Guard() =>
        currentUser.UserId is null ? Error.Unauthorized("auth.required", "Vui lòng đăng nhập.") : CanUse ? null : Forbidden();

    /// <summary>Hồ sơ người đang đăng nhập xem được: có tên trong hồ sơ, hoặc văn thư, người theo dõi. Hồ sơ không xem được báo như không có.</summary>
    private async Task<Result<DocRequest>> VisibleAsync(Guid id, CancellationToken cancellationToken)
    {
        if (Guard() is { } error)
        {
            return error;
        }

        var doc = await docs.GetAsync(id, cancellationToken).ConfigureAwait(false);
        return doc is null || !(SeesAll || doc.Involves(currentUser.UserId!.Value)) ? NotFound() : doc;
    }

    private async Task<Result<(DocRequest Doc, DocFile File)>> VisibleFileAsync(Guid fileId, CancellationToken cancellationToken)
    {
        if (Guard() is { } error)
        {
            return error;
        }

        var file = await docs.GetFileAsync(fileId, cancellationToken).ConfigureAwait(false);
        if (file is null)
        {
            return Error.NotFound("documents.file_not_found", "Không tìm thấy file.");
        }

        var doc = await VisibleAsync(file.RequestId, cancellationToken).ConfigureAwait(false);
        return doc.IsFailure ? Error.NotFound("documents.file_not_found", "Không tìm thấy file.") : (doc.Value, file);
    }

    private async Task<Result<DocRequest>> UploadTargetAsync(Guid id, DocFileKind kind, Guid? stepId, CancellationToken cancellationToken)
    {
        var found = await VisibleAsync(id, cancellationToken).ConfigureAwait(false);
        if (found.IsFailure)
        {
            return found;
        }

        if (!Enum.IsDefined(kind) || !found.Value.CanAddFile(kind, stepId, currentUser.UserId!.Value, IsClerk))
        {
            return Error.Forbidden("documents.file_forbidden", "Không thêm được file loại này vào hồ sơ lúc này.");
        }

        var files = await docs.ListFilesAsync(id, cancellationToken).ConfigureAwait(false);
        return files.Count >= DocFile.MaxPerRequest
            ? Error.BusinessRule("documents.file_limit", $"Hồ sơ đã có {DocFile.MaxPerRequest} file: bỏ bớt file cũ.")
            : found;
    }

    private async Task<Result<DocUpload>> MyUploadAsync(Guid uploadId, CancellationToken cancellationToken)
    {
        if (Guard() is { } error)
        {
            return error;
        }

        var upload = await docs.GetUploadAsync(uploadId, cancellationToken).ConfigureAwait(false);
        return upload is null || upload.UserId != currentUser.UserId || upload.IsExpired(clock.UtcNow)
            ? Error.NotFound("documents.upload_not_found", "Lượt tải file không còn: tải lại file.")
            : upload;
    }

    private async Task<Result<DocDetailDto>> ActAsync(
        Guid id, Action<DocRequest, DocActor, DateTimeOffset> action, CancellationToken cancellationToken, bool notify = false)
    {
        var found = await VisibleAsync(id, cancellationToken).ConfigureAwait(false);
        if (found.IsFailure)
        {
            return found.Error!;
        }

        var by = await ActorAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            action(found.Value, by, clock.UtcNow);
        }
        catch (DomainException exception)
        {
            return Field(exception);
        }

        return await SaveAsync(found.Value, cancellationToken, notify).ConfigureAwait(false);
    }

    private async Task<Result<DocDetailDto>> SaveAsync(DocRequest doc, CancellationToken cancellationToken, bool notify = false)
    {
        try
        {
            await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        }
        catch (ConflictException)
        {
            return Error.Conflict("documents.changed", "Hồ sơ vừa được người khác cập nhật: tải lại để xem thông tin mới.");
        }

        if (notify)
        {
            await PushAsync(doc, cancellationToken).ConfigureAwait(false);
        }

        return await DetailAsync(doc, cancellationToken).ConfigureAwait(false);
    }

    private async Task<DocDetailDto> DetailAsync(DocRequest doc, CancellationToken cancellationToken)
    {
        var me = currentUser.UserId!.Value;
        var files = await docs.ListFilesAsync(doc.Id, cancellationToken).ConfigureAwait(false);
        var names = await DepartmentNamesAsync(cancellationToken).ConfigureAwait(false);
        var isOwner = me == doc.OwnerUserId;
        var isDrafter = me == doc.DrafterUserId;
        var editable = doc.Status is DocStatus.Requested or DocStatus.Drafting or DocStatus.Returned;
        var can = new DocCapabilitiesDto(
            Accept: isDrafter && doc.Status == DocStatus.Requested,
            Edit: editable && (isOwner || isDrafter),
            EditDueDate: editable && isOwner,
            AddDraft: doc.CanAddFile(DocFileKind.Draft, null, me, IsClerk),
            Submit: isDrafter && doc.IsWithDrafter,
            Withdraw: isDrafter && doc.Status == DocStatus.InReview,
            Decide: doc.CurrentStep?.SignerUserId == me,
            AddIssued: doc.CanAddFile(DocFileKind.Issued, null, me, IsClerk),
            Issue: IsClerk && doc.Status == DocStatus.Approved,
            Cancel: isOwner && doc.IsOpen);
        return new DocDetailDto(
            ToItem(doc, me, names),
            doc.Summary,
            doc.DrafterUserId,
            doc.RequestedByUserId,
            doc.AcceptedAtUtc,
            doc.FirstSubmittedAtUtc,
            doc.IssuedByName,
            doc.CancelledAtUtc,
            doc.CancelledByName,
            doc.CancelReason,
            [.. doc.Steps.OrderBy(s => s.Round).ThenBy(s => s.Order).Select(s => new DocStepDto(
                s.Id, s.Round, s.Order, s.SignerUserId, s.SignerName, s.SignerTitle, s.Status, s.ReceivedAtUtc, s.DecidedAtUtc, s.Comment,
                doc.CanAddFile(DocFileKind.Signed, s.Id, me, IsClerk)))],
            [.. files.Select(f => new DocFileDto(
                f.Id, f.Kind, f.Round, f.StepId, f.FileName, f.SizeBytes, f.UploadedByName, f.UploadedAtUtc, doc.CanRemoveFile(f, me, IsClerk)))],
            [.. doc.Events.OrderBy(e => e.Sequence).Select(e => new DocEventDto(e.Kind, e.Round, e.Note, e.ByName, e.AtUtc))],
            can);
    }

    private DocListItemDto ToItem(DocRequest doc, Guid me, IReadOnlyDictionary<Guid, string> departmentNames)
    {
        var round = doc.Steps.Where(s => s.Round == doc.Round).ToList();
        var current = doc.CurrentStep;
        var needsMe = (me == doc.DrafterUserId && doc.Status is DocStatus.Requested or DocStatus.Drafting or DocStatus.Returned)
            || current?.SignerUserId == me
            || (IsClerk && doc.Status == DocStatus.Approved);
        return new DocListItemDto(
            doc.Id,
            doc.Code,
            doc.Title,
            doc.DocType,
            doc.Status,
            doc.Round,
            doc.DrafterName,
            doc.RequestedByName,
            doc.DepartmentId is { } d && departmentNames.TryGetValue(d, out var name) ? name : null,
            doc.DueDate,
            doc.IsOverdue(Today),
            current?.SignerName,
            round.Count(s => s.Status == DocStepStatus.Approved),
            round.Count,
            doc.CreatedAtUtc,
            doc.SubmittedAtUtc,
            current?.ReceivedAtUtc,
            doc.ApprovedAtUtc,
            doc.IssuedAtUtc,
            doc.IssuedNumber,
            doc.IssuedDate,
            needsMe);
    }

    private async Task<IReadOnlyDictionary<Guid, string>> DepartmentNamesAsync(CancellationToken cancellationToken) =>
        (await departments.ListAsync(includeInactive: true, cancellationToken).ConfigureAwait(false)).ToDictionary(d => d.Id, d => d.Name);

    private async Task<DocActor> ActorAsync(CancellationToken cancellationToken)
    {
        var person = await PersonAsync(cancellationToken).ConfigureAwait(false);
        return new DocActor(person.UserId, person.Name);
    }

    private async Task<DocPerson> PersonAsync(CancellationToken cancellationToken)
    {
        var id = currentUser.UserId ?? throw new InvalidOperationException("Chưa đăng nhập.");
        var user = await users.GetByIdAsync(id, cancellationToken).ConfigureAwait(false);
        return new DocPerson(id, user?.FullName ?? currentUser.UserName ?? "Không rõ", user?.DepartmentId ?? currentUser.DepartmentId);
    }
}
