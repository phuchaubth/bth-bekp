using Consent.Application.Abstractions;
using Consent.Application.Common;
using Consent.Domain.Common;
using Consent.Domain.Meetings;
using Consent.Shared;

namespace Consent.Application.Meetings;

/// <summary>
/// Việc giao sau họp và file đính kèm (quyết định 85c).
/// <list type="bullet">
/// <item>
/// Người tổ chức, chủ trì, thư ký giao việc (từ giờ họp) cho nhân viên dùng được phòng họp, trong hay ngoài cuộc họp, mỗi người một việc;
/// sửa, hủy, xác nhận hoàn thành, trả lại việc đã báo xong. Người nhận ghi tiến độ, báo xong. Người có tên trong cuộc họp xem các việc của
/// cuộc họp; người nhận ngoài cuộc họp chỉ xem việc của mình (họp kín thì tên cuộc họp là "Họp kín").
/// </item>
/// <item>
/// File (tối đa 10 MB, PDF, Word, Excel, PowerPoint, ảnh) tải lên theo từng phần nhỏ hơn giới hạn 2 MB mỗi yêu cầu của máy chủ web, ghép,
/// kiểm tra chữ ký đầu file rồi lưu mã hóa trong kho tài liệu. File kèm biên bản: người tổ chức, thư ký thêm, bỏ khi biên bản là bản nháp;
/// file của việc: người nhận và người giao thêm khi việc chưa xong.
/// </item>
/// </list>
/// </summary>
public sealed partial class MeetingService
{
    /// <summary>Số việc tối đa trên trang Việc sau họp.</summary>
    public const int MaxTaskList = 500;

    /// <summary>Giao việc cho một hoặc nhiều nhân viên (mỗi người một việc).</summary>
    public async Task<Result<IReadOnlyList<MeetingTaskDto>>> AssignTasksAsync(
        Guid meetingId, AssignMeetingTasksRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var found = await OverseerMeetingAsync(meetingId, cancellationToken).ConfigureAwait(false);
        if (found.IsFailure)
        {
            return found.Error!;
        }

        var meeting = found.Value;
        var ids = (request.AssigneeUserIds ?? []).Where(id => id != Guid.Empty).Distinct().ToList();
        if (ids.Count == 0)
        {
            return Error.ValidationField("assigneeUserIds", "Chọn người thực hiện.");
        }

        var people = await meetings.ListPeopleAsync(new MeetingPeopleFilter(UserIds: ids), cancellationToken).ConfigureAwait(false);
        if (people.Count != ids.Count)
        {
            return Error.ValidationField("assigneeUserIds", "Người thực hiện phải là nhân viên đang dùng phần mềm, có quyền dùng phòng họp.");
        }

        var existing = await meetings.CountTasksAsync(meeting.Id, cancellationToken).ConfigureAwait(false);
        if (existing + ids.Count > MeetingTask.MaxPerMeeting)
        {
            return Error.BusinessRule("meetings.tasks_limit", $"Một cuộc họp giao tối đa {MeetingTask.MaxPerMeeting} việc.");
        }

        var now = clock.UtcNow;
        var by = await ActorAsync(cancellationToken).ConfigureAwait(false);
        var created = new List<MeetingTask>();
        try
        {
            meeting.EnsureStarted(now, "giao việc");
            foreach (var person in people)
            {
                var task = MeetingTask.Assign(
                    meeting.Id,
                    request.Title,
                    request.Detail,
                    new MeetingPerson(person.UserId, person.FullName, person.DepartmentId),
                    request.DueDate,
                    by,
                    Today,
                    now);
                meetings.Add(task);
                created.Add(task);
            }
        }
        catch (DomainException exception)
        {
            return MeetingErrors.Field(exception);
        }

        await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        PushTasks(meeting, created);
        var departmentNames = await DepartmentNamesAsync(cancellationToken).ConfigureAwait(false);
        return Result.Success<IReadOnlyList<MeetingTaskDto>>(
            [.. created.Select(t => ToDto(t, meeting, by.UserId, departmentNames, [], true))]);
    }

    /// <summary>Người giao sửa nội dung, hạn của việc chưa xong.</summary>
    public Task<Result<MeetingTaskDto>> UpdateTaskAsync(Guid taskId, UpdateMeetingTaskRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        return ChangeTaskAsync(
            taskId, TaskRole.Lead, (task, by, now) => task.Edit(request.Title, request.Detail, request.DueDate, by, Today, now), cancellationToken);
    }

    /// <summary>Người nhận ghi tiến độ.</summary>
    public Task<Result<MeetingTaskDto>> ProgressTaskAsync(Guid taskId, MeetingNoteRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        return ChangeTaskAsync(taskId, TaskRole.Assignee, (task, by, now) => task.Progress(request.Note, by, now), cancellationToken);
    }

    /// <summary>Người nhận báo xong (chờ người giao xác nhận).</summary>
    public Task<Result<MeetingTaskDto>> ReportTaskAsync(Guid taskId, MeetingNoteRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        return ChangeTaskAsync(taskId, TaskRole.Assignee, (task, by, now) => task.Report(request.Note, by, now), cancellationToken);
    }

    /// <summary>Người giao xác nhận hoàn thành.</summary>
    public Task<Result<MeetingTaskDto>> ConfirmTaskAsync(Guid taskId, MeetingNoteRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        return ChangeTaskAsync(taskId, TaskRole.Lead, (task, by, now) => task.Confirm(request.Note, by, now), cancellationToken);
    }

    /// <summary>Người giao trả lại việc đã báo xong (ghi lý do).</summary>
    public Task<Result<MeetingTaskDto>> ReturnTaskAsync(Guid taskId, MeetingNoteRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        return ChangeTaskAsync(taskId, TaskRole.Lead, (task, by, now) => task.Return(request.Note, by, now), cancellationToken);
    }

    /// <summary>Người giao hủy việc chưa xong (ghi lý do).</summary>
    public Task<Result<MeetingTaskDto>> CancelTaskAsync(Guid taskId, MeetingNoteRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        return ChangeTaskAsync(taskId, TaskRole.Lead, (task, by, now) => task.Cancel(request.Note, by, now), cancellationToken);
    }

    /// <summary>Người nhận đã mở việc (bỏ nhắc "việc mới").</summary>
    public Task<Result<MeetingTaskDto>> SeeTaskAsync(Guid taskId, CancellationToken cancellationToken) =>
        ChangeTaskAsync(taskId, TaskRole.Assignee, (task, _, now) => task.See(now), cancellationToken);

    /// <summary>Một việc kèm lịch sử, file: người nhận, người có tên trong cuộc họp.</summary>
    public async Task<Result<MeetingTaskDto>> GetTaskAsync(Guid taskId, CancellationToken cancellationToken)
    {
        var found = await VisibleTaskAsync(taskId, cancellationToken).ConfigureAwait(false);
        if (found.IsFailure)
        {
            return found.Error!;
        }

        var (task, meeting) = found.Value;
        return await TaskDtoAsync(task, meeting, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// Việc của tôi (<paramref name="assigned"/> sai) hoặc việc của các cuộc họp tôi tổ chức, chủ trì, làm thư ký (<paramref name="assigned"/>
    /// đúng), mới giao trước; không kèm lịch sử, file.
    /// </summary>
    public async Task<Result<IReadOnlyList<MeetingTaskDto>>> ListTasksAsync(bool assigned, CancellationToken cancellationToken)
    {
        if (currentUser.UserId is not { } me)
        {
            return MeetingErrors.Unauthorized();
        }

        if (!CanTakePart)
        {
            return MeetingErrors.Forbidden();
        }

        var tasks = await meetings.ListTasksForUserAsync(me, assigned, MaxTaskList, cancellationToken).ConfigureAwait(false);
        var byId = (await meetings.ListMeetingsAsync([.. tasks.Select(t => t.MeetingId)], cancellationToken).ConfigureAwait(false))
            .ToDictionary(m => m.Id);
        var participating = await meetings.ParticipatingAsync(me, [.. byId.Keys], cancellationToken).ConfigureAwait(false);
        var departmentNames = await DepartmentNamesAsync(cancellationToken).ConfigureAwait(false);
        return Result.Success<IReadOnlyList<MeetingTaskDto>>(
            [.. tasks
                .Where(t => byId.ContainsKey(t.MeetingId))
                .Select(t => ToDto(t, byId[t.MeetingId], me, departmentNames, [], participating.Contains(t.MeetingId), withEvents: false))]);
    }

    // ----- File đính kèm -----

    /// <summary>
    /// Bắt đầu tải một file (kèm biên bản hoặc của một việc); bỏ các lượt tải dở quá một ngày và lượt tải dở cũ của người này vượt
    /// <see cref="MeetingUpload.MaxOpenPerUser"/>.
    /// </summary>
    public async Task<Result<MeetingUploadDto>> StartUploadAsync(
        Guid meetingId, StartMeetingUploadRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var target = await UploadTargetAsync(meetingId, request.TaskId, cancellationToken).ConfigureAwait(false);
        if (target.IsFailure)
        {
            return target.Error!;
        }

        var now = clock.UtcNow;
        MeetingUpload upload;
        try
        {
            upload = MeetingUpload.Start(meetingId, request.TaskId, request.FileName, request.Size, currentUser.UserId!.Value, now);
        }
        catch (DomainException exception)
        {
            return MeetingErrors.Field(exception);
        }

        await meetings.DeleteUploadsBeforeAsync(now - MeetingUpload.Lifetime, cancellationToken).ConfigureAwait(false);
        await meetings.DeleteOlderUploadsAsync(upload.UserId, MeetingUpload.MaxOpenPerUser - 1, cancellationToken).ConfigureAwait(false);
        meetings.Add(upload);
        await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return new MeetingUploadDto(upload.Id, MeetingUpload.ChunkBytes, upload.ChunkCount);
    }

    /// <summary>Gửi một phần của file (Base64); gửi lại phần đã có thì bỏ qua.</summary>
    public async Task<Result<MeetingUploadDto>> UploadChunkAsync(
        Guid uploadId, int index, MeetingUploadChunkRequest request, CancellationToken cancellationToken)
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
        }
        catch (FormatException)
        {
            return Error.BusinessRule("meetings.upload_invalid", "Phần file không hợp lệ: tải lại file.");
        }

        try
        {
            upload.CheckChunk(index, content.Length);
        }
        catch (DomainException exception)
        {
            return Error.BusinessRule("meetings.upload_invalid", exception.Message);
        }

        if (!await meetings.HasChunkAsync(upload.Id, index, cancellationToken).ConfigureAwait(false))
        {
            meetings.Add(MeetingUploadChunk.Create(upload, index, content));
            await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        }

        return new MeetingUploadDto(upload.Id, MeetingUpload.ChunkBytes, upload.ChunkCount);
    }

    /// <summary>
    /// Ghép các phần, kiểm tra chữ ký đầu file đúng loại, lưu mã hóa vào kho tài liệu và thêm file (kiểm tra lại quyền, số file lúc này).
    /// </summary>
    public async Task<Result<MeetingFileDto>> CompleteUploadAsync(Guid uploadId, CancellationToken cancellationToken)
    {
        var found = await MyUploadAsync(uploadId, cancellationToken).ConfigureAwait(false);
        if (found.IsFailure)
        {
            return found.Error!;
        }

        var upload = found.Value;
        var target = await UploadTargetAsync(upload.MeetingId, upload.TaskId, cancellationToken).ConfigureAwait(false);
        if (target.IsFailure)
        {
            return target.Error!;
        }

        var chunks = await meetings.ListChunksAsync(upload.Id, cancellationToken).ConfigureAwait(false);
        if (chunks.Count != upload.ChunkCount || chunks.Select(c => c.Index).Distinct().Count() != upload.ChunkCount)
        {
            return Error.BusinessRule("meetings.upload_incomplete", "File chưa tải đủ: tải lại file.");
        }

        var content = new byte[upload.SizeBytes];
        var offset = 0;
        foreach (var chunk in chunks.OrderBy(c => c.Index))
        {
            chunk.Content.CopyTo(content, offset);
            offset += chunk.Content.Length;
        }

        if (offset != upload.SizeBytes || !MeetingFileTypes.Matches(upload.FileName, content))
        {
            meetings.Remove(upload);
            await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
            return Error.ValidationField("fileName", $"Nội dung không đúng loại file: chỉ nhận file {MeetingFileTypes.AcceptedText} thật.");
        }

        var key = await documents.SaveAsync(upload.FileName, content, cancellationToken).ConfigureAwait(false);
        var by = await ActorAsync(cancellationToken).ConfigureAwait(false);
        var file = MeetingFile.Create(upload.MeetingId, upload.TaskId, upload.FileName, upload.SizeBytes, key, by, clock.UtcNow);
        meetings.Add(file);
        meetings.Remove(upload);
        await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return ToDto(file, true);
    }

    /// <summary>Tải file: file kèm biên bản theo quyền xem biên bản; file của việc theo quyền xem việc.</summary>
    public async Task<Result<MeetingDocumentFile>> DownloadFileAsync(Guid fileId, CancellationToken cancellationToken)
    {
        var found = await VisibleFileAsync(fileId, forDelete: false, cancellationToken).ConfigureAwait(false);
        if (found.IsFailure)
        {
            return found.Error!;
        }

        try
        {
            var content = await documents.ReadAsync(found.Value.StorageKey, cancellationToken).ConfigureAwait(false);
            return new MeetingDocumentFile(content, found.Value.ContentType, found.Value.FileName);
        }
        catch (DocumentUnavailableException)
        {
            return Error.BusinessRule("meetings.file_unavailable", "Không đọc được file đã lưu (mất hoặc hỏng): báo quản trị kiểm tra thư mục lưu tài liệu.");
        }
    }

    /// <summary>Bỏ file: file kèm biên bản (người tổ chức, thư ký, biên bản là bản nháp); file của việc (người tải lên, người giao, việc chưa xong).</summary>
    public async Task<Result> DeleteFileAsync(Guid fileId, CancellationToken cancellationToken)
    {
        var found = await VisibleFileAsync(fileId, forDelete: true, cancellationToken).ConfigureAwait(false);
        if (found.IsFailure)
        {
            return Result.Failure(found.Error!);
        }

        meetings.Remove(found.Value);
        await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return Result.Success();
    }

    private enum TaskRole
    {
        Lead,
        Assignee,
    }

    private async Task<Result<MeetingTaskDto>> ChangeTaskAsync(
        Guid taskId, TaskRole role, Action<MeetingTask, MeetingActor, DateTimeOffset> change, CancellationToken cancellationToken)
    {
        var found = await VisibleTaskAsync(taskId, cancellationToken).ConfigureAwait(false);
        if (found.IsFailure)
        {
            return found.Error!;
        }

        var (task, meeting) = found.Value;
        var me = currentUser.UserId!.Value;
        if (role == TaskRole.Lead && !IsOverseer(meeting, me))
        {
            return Error.Forbidden("meetings.not_task_lead", "Người tổ chức, chủ trì hoặc thư ký cuộc họp mới sửa, hủy, xác nhận việc được.");
        }

        if (role == TaskRole.Assignee && task.AssigneeUserId != me)
        {
            return Error.Forbidden("meetings.not_assignee", "Người nhận việc mới ghi tiến độ, báo xong được.");
        }

        var by = await ActorAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            change(task, by, clock.UtcNow);
        }
        catch (DomainException exception)
        {
            return MeetingErrors.Field(exception);
        }

        try
        {
            await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        }
        catch (ConflictException)
        {
            return Error.Conflict("meetings.task_changed", "Việc vừa được người khác cập nhật: tải lại để xem thông tin mới.");
        }

        return await TaskDtoAsync(task, meeting, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Việc (theo dõi thay đổi) và cuộc họp của việc, người xem là người nhận hoặc có tên trong cuộc họp.</summary>
    private async Task<Result<(MeetingTask Task, Meeting Meeting)>> VisibleTaskAsync(Guid taskId, CancellationToken cancellationToken)
    {
        if (currentUser.UserId is not { } me)
        {
            return MeetingErrors.Unauthorized();
        }

        if (!CanTakePart)
        {
            return MeetingErrors.Forbidden();
        }

        var task = await meetings.GetTaskAsync(taskId, cancellationToken).ConfigureAwait(false);
        var meeting = task is null ? null : await meetings.GetMeetingAsync(task.MeetingId, cancellationToken).ConfigureAwait(false);
        if (task is null || meeting is null)
        {
            return Error.NotFound("meetings.task_not_found", "Không tìm thấy việc.");
        }

        return task.AssigneeUserId == me || IsParticipant(meeting, me)
            ? (task, meeting)
            : Error.Forbidden("meetings.task_forbidden", "Bạn không có tên trong cuộc họp này và không nhận việc này.");
    }

    private async Task<MeetingTaskDto> TaskDtoAsync(MeetingTask task, Meeting meeting, CancellationToken cancellationToken)
    {
        var me = currentUser.UserId!.Value;
        var files = await meetings.ListFilesAsync(meeting.Id, cancellationToken).ConfigureAwait(false);
        var departmentNames = await DepartmentNamesAsync(cancellationToken).ConfigureAwait(false);
        return ToDto(task, meeting, me, departmentNames, files.Where(f => f.TaskId == task.Id), IsParticipant(meeting, me));
    }

    private MeetingTaskDto ToDto(
        MeetingTask t,
        Meeting m,
        Guid me,
        IReadOnlyDictionary<Guid, string> departmentNames,
        IEnumerable<MeetingFile> files,
        bool participant,
        bool withEvents = true)
    {
        var today = Today;
        var lead = IsOverseer(m, me);
        var assignee = t.AssigneeUserId == me;
        var hidden = m.IsConfidential && !participant;
        var attach = (lead || assignee) && !t.IsClosed;
        return new MeetingTaskDto(
            t.Id,
            m.Id,
            hidden ? HiddenTitle : m.Title,
            hidden,
            m.StartsAtUtc,
            t.Title,
            t.Detail,
            t.AssigneeUserId,
            t.AssigneeName,
            t.AssigneeDepartmentId is { } department ? departmentNames.GetValueOrDefault(department) : null,
            t.DueDate,
            t.Status,
            t.IsOverdue(today),
            t.IsDueSoon(today),
            t.IsUnseen,
            t.AssignedByName,
            t.AssignedAtUtc,
            t.LastNote,
            t.ReportedAtUtc,
            t.ConfirmedByName,
            t.CompletedAtUtc,
            new MeetingTaskActionsDto(
                Edit: lead && !t.IsClosed,
                Cancel: lead && !t.IsClosed,
                Confirm: lead && !t.IsClosed,
                Return: lead && t.Status == MeetingTaskStatus.Reported,
                Progress: assignee && t.IsOpen,
                Report: assignee && t.IsOpen,
                Attach: attach),
            withEvents ? [.. t.Events.OrderBy(e => e.AtUtc).Select(e => new MeetingTaskEventDto(e.Kind, e.Note, e.ByName, e.AtUtc))] : [],
            [.. files.OrderBy(f => f.UploadedAtUtc).Select(f => ToDto(f, attach && (f.UploadedByUserId == me || lead)))]);
    }

    /// <summary>
    /// Kiểm tra người tải được thêm file vào biên bản (<paramref name="taskId"/> trống: người tổ chức, thư ký; cuộc họp đã đến giờ, chưa hủy;
    /// biên bản là bản nháp, chưa đủ 20 file — chưa có biên bản thì tạo bản nháp) hoặc vào việc (người nhận, người giao; việc chưa xong, chưa
    /// đủ 10 file).
    /// </summary>
    private async Task<Result> UploadTargetAsync(Guid meetingId, Guid? taskId, CancellationToken cancellationToken)
    {
        if (taskId is { } id)
        {
            var found = await VisibleTaskAsync(id, cancellationToken).ConfigureAwait(false);
            if (found.IsFailure)
            {
                return Result.Failure(found.Error!);
            }

            var (task, meeting) = found.Value;
            var me = currentUser.UserId!.Value;
            if (task.MeetingId != meetingId || !(task.AssigneeUserId == me || IsOverseer(meeting, me)))
            {
                return Result.Failure(Error.Forbidden("meetings.task_upload_forbidden", "Người nhận việc hoặc người giao việc mới đính kèm file được."));
            }

            try
            {
                task.EnsureNotClosed("đính kèm file");
            }
            catch (DomainException exception)
            {
                return Result.Failure(Error.BusinessRule("meetings.rule", exception.Message));
            }

            return await meetings.CountFilesAsync(meetingId, id, cancellationToken).ConfigureAwait(false) >= MeetingFile.MaxTaskFiles
                ? Result.Failure(Error.BusinessRule("meetings.files_limit", $"Một việc đính kèm tối đa {MeetingFile.MaxTaskFiles} file."))
                : Result.Success();
        }

        var marker = await MarkerMeetingAsync(meetingId, cancellationToken).ConfigureAwait(false);
        if (marker.IsFailure)
        {
            return Result.Failure(marker.Error!);
        }

        var now = clock.UtcNow;
        try
        {
            marker.Value.EnsureStarted(now, "đính kèm file biên bản");
            var minutes = await meetings.GetMinutesAsync(meetingId, cancellationToken).ConfigureAwait(false);
            if (minutes is null)
            {
                meetings.Add(MeetingMinutes.Start(meetingId, await ActorAsync(cancellationToken).ConfigureAwait(false), now));
            }
            else
            {
                minutes.EnsureDraft("đính kèm file");
            }
        }
        catch (DomainException exception)
        {
            return Result.Failure(Error.BusinessRule("meetings.rule", exception.Message));
        }

        return await meetings.CountFilesAsync(meetingId, null, cancellationToken).ConfigureAwait(false) >= MeetingFile.MaxMinutesFiles
            ? Result.Failure(Error.BusinessRule("meetings.files_limit", $"Biên bản đính kèm tối đa {MeetingFile.MaxMinutesFiles} file."))
            : Result.Success();
    }

    private async Task<Result<MeetingUpload>> MyUploadAsync(Guid uploadId, CancellationToken cancellationToken)
    {
        if (currentUser.UserId is not { } me)
        {
            return MeetingErrors.Unauthorized();
        }

        var upload = await meetings.GetUploadAsync(uploadId, cancellationToken).ConfigureAwait(false);
        return upload is null || upload.UserId != me || upload.IsExpired(clock.UtcNow)
            ? Error.NotFound("meetings.upload_not_found", "Không tìm thấy lượt tải file (đã quá một ngày hoặc đã xong): tải lại file.")
            : upload;
    }

    /// <summary>File người xem được (tải về) hoặc bỏ được (<paramref name="forDelete"/>).</summary>
    private async Task<Result<MeetingFile>> VisibleFileAsync(Guid fileId, bool forDelete, CancellationToken cancellationToken)
    {
        if (currentUser.UserId is not { } me)
        {
            return MeetingErrors.Unauthorized();
        }

        var file = await meetings.GetFileAsync(fileId, cancellationToken).ConfigureAwait(false);
        if (file is null)
        {
            return Error.NotFound("meetings.file_not_found", "Không tìm thấy file.");
        }

        if (file.TaskId is { } taskId)
        {
            var task = await VisibleTaskAsync(taskId, cancellationToken).ConfigureAwait(false);
            if (task.IsFailure)
            {
                return task.Error!;
            }

            if (forDelete)
            {
                var lead = IsOverseer(task.Value.Meeting, me);
                if (task.Value.Task.IsClosed || !(file.UploadedByUserId == me || lead))
                {
                    return Error.Forbidden("meetings.file_delete_forbidden", "Chỉ người tải lên hoặc người giao việc bỏ được file của việc chưa xong.");
                }
            }

            return file;
        }

        var found = await FindAsync(file.MeetingId, cancellationToken).ConfigureAwait(false);
        if (found.IsFailure)
        {
            return found.Error!;
        }

        var meeting = found.Value;
        var minutes = await meetings.GetMinutesAsync(meeting.Id, cancellationToken).ConfigureAwait(false);
        if (forDelete)
        {
            return IsMarker(meeting, me) && minutes?.Status is null or MeetingMinutesStatus.Draft
                ? file
                : Error.Forbidden("meetings.file_delete_forbidden", "Người tổ chức, thư ký mới bỏ được file của biên bản đang là bản nháp.");
        }

        return IsParticipant(meeting, me) && (IsOverseer(meeting, me) || minutes?.IsApproved == true)
            ? file
            : Error.Forbidden("meetings.file_forbidden", "Biên bản chưa được duyệt: chưa xem được file đính kèm.");
    }
}
