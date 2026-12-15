using System.Globalization;
using Consent.Application.Abstractions;
using Consent.Domain.Common;
using Consent.Domain.Exports;
using Consent.Domain.Meetings;
using Consent.Shared;

namespace Consent.Application.Meetings;

/// <summary>
/// Sau họp (quyết định 85c): chốt, mở lại điểm danh; biên bản (người tổ chức, thư ký ghi, chủ trì duyệt, trả lại, mở lại); in danh sách dự
/// họp có cột ký tên (PDF), xuất Excel; in biên bản (PDF). Người có tên trong cuộc họp xem biên bản đã duyệt; người tổ chức, chủ trì, thư ký
/// xem cả bản nháp.
/// </summary>
public sealed partial class MeetingService
{
    /// <summary>Số việc tối đa đọc mỗi lần đếm việc cần chú ý.</summary>
    private const int CountedTasks = 1000;

    /// <summary>Nhắc chốt điểm danh các cuộc họp kết thúc trong 14 ngày qua.</summary>
    private const int LockReminderDays = 14;

    /// <summary>Chốt điểm danh (người tổ chức, thư ký), sau giờ kết thúc: người chưa điểm danh thành vắng.</summary>
    public async Task<Result<MeetingDto>> LockAttendanceAsync(Guid id, CancellationToken cancellationToken)
    {
        var found = await MarkerMeetingAsync(id, cancellationToken).ConfigureAwait(false);
        if (found.IsFailure)
        {
            return found.Error!;
        }

        var by = await ActorAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            found.Value.LockAttendance(by, clock.UtcNow);
        }
        catch (DomainException exception)
        {
            return MeetingErrors.Field(exception);
        }

        return await SaveAsync(() => ToDetailAsync(found.Value, cancellationToken), cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Mở lại điểm danh đã chốt (người tổ chức, thư ký, chủ trì): phải ghi lý do.</summary>
    public async Task<Result<MeetingDto>> ReopenAttendanceAsync(Guid id, MeetingNoteRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var found = await OverseerMeetingAsync(id, cancellationToken).ConfigureAwait(false);
        if (found.IsFailure)
        {
            return found.Error!;
        }

        var by = await ActorAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            found.Value.ReopenAttendance(request.Note, by, clock.UtcNow);
        }
        catch (DomainException exception)
        {
            return MeetingErrors.Field(exception);
        }

        return await SaveAsync(() => ToDetailAsync(found.Value, cancellationToken), cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Lưu bản nháp biên bản (người tổ chức, thư ký), từ giờ họp; chưa có biên bản thì tạo.</summary>
    public async Task<Result<MeetingDto>> SaveMinutesAsync(Guid id, MeetingMinutesRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var found = await MarkerMeetingAsync(id, cancellationToken).ConfigureAwait(false);
        if (found.IsFailure)
        {
            return found.Error!;
        }

        var meeting = found.Value;
        var now = clock.UtcNow;
        var by = await ActorAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            meeting.EnsureStarted(now, "ghi biên bản");
            var minutes = await meetings.GetMinutesAsync(meeting.Id, cancellationToken).ConfigureAwait(false);
            if (minutes is null)
            {
                minutes = MeetingMinutes.Start(meeting.Id, by, now);
                meetings.Add(minutes);
            }

            minutes.Save(request.Body, request.Conclusion, by, now);
        }
        catch (DomainException exception)
        {
            return MeetingErrors.Field(exception);
        }

        return await SaveAsync(() => ToDetailAsync(meeting, cancellationToken), cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Gửi biên bản cho chủ trì duyệt (người tổ chức, thư ký).</summary>
    public Task<Result<MeetingDto>> SubmitMinutesAsync(Guid id, MeetingSignRequest? sign, CancellationToken cancellationToken) =>
        ChangeMinutesAsync(
            id, MinutesRole.Writer, (minutes, by, now) => minutes.Submit(by, now), MinutesSignStep.Secretary, sign, cancellationToken);

    /// <summary>Chủ trì duyệt biên bản đang chờ duyệt.</summary>
    public Task<Result<MeetingDto>> ApproveMinutesAsync(Guid id, MeetingSignRequest? sign, CancellationToken cancellationToken) =>
        ChangeMinutesAsync(
            id, MinutesRole.Chair, (minutes, by, now) => minutes.Approve(by, now), MinutesSignStep.Chair, sign, cancellationToken);

    /// <summary>Chủ trì trả lại biên bản đang chờ duyệt (ghi lý do).</summary>
    public Task<Result<MeetingDto>> ReturnMinutesAsync(Guid id, MeetingNoteRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        return ChangeMinutesAsync(
            id, MinutesRole.Chair, (minutes, by, now) => minutes.Return(request.Note, by, now), MinutesSignStep.Discard, null, cancellationToken);
    }

    /// <summary>Chủ trì mở lại biên bản đã duyệt để sửa (ghi lý do).</summary>
    public Task<Result<MeetingDto>> ReopenMinutesAsync(Guid id, MeetingNoteRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        return ChangeMinutesAsync(
            id, MinutesRole.Chair, (minutes, by, now) => minutes.Reopen(request.Note, by, now), MinutesSignStep.Discard, null, cancellationToken);
    }

    /// <summary>
    /// Danh sách dự họp (PDF, A4 dọc) có cột ký tên (người tổ chức, chủ trì, thư ký): in trước giờ họp để lấy chữ ký, hoặc sau khi chốt
    /// điểm danh để lưu hồ sơ.
    /// </summary>
    public async Task<Result<MeetingDocumentFile>> AttendancePdfAsync(Guid id, CancellationToken cancellationToken)
    {
        var found = await OverseerMeetingAsync(id, cancellationToken).ConfigureAwait(false);
        if (found.IsFailure)
        {
            return found.Error!;
        }

        var meeting = found.Value;
        var names = await NamesAsync(cancellationToken).ConfigureAwait(false);
        var now = clock.UtcNow;
        var listed = Listed(meeting);
        var document = new MeetingAttendanceDocument(
            await HeadAsync(meeting, names, cancellationToken).ConfigureAwait(false),
            [.. listed.Select((i, index) => new MeetingAttendanceRow(
                index + 1,
                i.FullName,
                i.DepartmentId is { } department ? names.Departments.GetValueOrDefault(department) : null,
                AttendanceText(meeting, i),
                InviteeNote(i)))],
            AttendanceSummary(meeting, listed),
            LockText(meeting),
            await PrintedTextAsync(now, cancellationToken).ConfigureAwait(false));
        return new MeetingDocumentFile(
            meetingPdf.RenderAttendance(document), "application/pdf", $"danh-sach-du-hop-{MeetingErrors.Local(meeting.StartsAtUtc):yyyyMMdd-HHmm}.pdf");
    }

    /// <summary>Danh sách dự họp (Excel) kèm trả lời, điểm danh, giờ đến, đi trễ, ghi chú (người tổ chức, chủ trì, thư ký).</summary>
    public async Task<Result<MeetingDocumentFile>> AttendanceExcelAsync(Guid id, CancellationToken cancellationToken)
    {
        var found = await OverseerMeetingAsync(id, cancellationToken).ConfigureAwait(false);
        if (found.IsFailure)
        {
            return found.Error!;
        }

        var meeting = found.Value;
        var names = await NamesAsync(cancellationToken).ConfigureAwait(false);
        var now = clock.UtcNow;
        var listed = Listed(meeting);
        var writer = writers.First(w => w.Format == ExportFormat.Xlsx);
        var data = new TabularData(
            "Danh sách dự họp",
            AttendanceColumns,
            AttendanceRows(meeting, listed, names),
            [
                new("Cuộc họp", meeting.Title),
                new("Thời gian", MeetingErrors.When(meeting.StartsAtUtc, meeting.EndsAtUtc)),
                new("Địa điểm", Place(meeting, names)),
                new("Chủ trì", meeting.ChairName),
                new("Thư ký", meeting.SecretaryName),
                new("Điểm danh", $"{AttendanceSummary(meeting, listed)}. {LockText(meeting)}."),
                new("Người xuất", await PrintedTextAsync(now, cancellationToken).ConfigureAwait(false)),
            ]);
        using var stream = new MemoryStream();
        await writer.WriteAsync(data, stream, cancellationToken).ConfigureAwait(false);
        return new MeetingDocumentFile(
            stream.ToArray(),
            writer.ContentType,
            $"danh-sach-du-hop-{MeetingErrors.Local(meeting.StartsAtUtc):yyyyMMdd-HHmm}.{writer.FileExtension}");
    }

    /// <summary>
    /// Biên bản (PDF): người tổ chức, chủ trì, thư ký in được cả bản nháp (in chữ "Bản nháp"); người có tên khác chỉ in biên bản đã duyệt.
    /// </summary>
    public async Task<Result<MeetingDocumentFile>> MinutesPdfAsync(Guid id, CancellationToken cancellationToken)
    {
        var found = await FindAsync(id, cancellationToken).ConfigureAwait(false);
        if (found.IsFailure)
        {
            return found.Error!;
        }

        var meeting = found.Value;
        var me = currentUser.UserId!.Value;
        var minutes = await meetings.GetMinutesAsync(meeting.Id, cancellationToken).ConfigureAwait(false);
        if (!IsParticipant(meeting, me) || minutes is null || !(IsOverseer(meeting, me) || minutes.IsApproved))
        {
            return Error.NotFound("meetings.minutes_not_found", "Cuộc họp chưa có biên bản được duyệt.");
        }

        if (minutes.Body is null)
        {
            return Error.BusinessRule("meetings.minutes_empty", "Biên bản chưa có nội dung.");
        }

        var fileName = $"bien-ban-hop-{MeetingErrors.Local(meeting.StartsAtUtc):yyyyMMdd-HHmm}.pdf";
        if (minutes.IsDigitallySigned
            && await meetings.GetSignedMinutesAsync(minutes.Id, cancellationToken).ConfigureAwait(false) is { } signed)
        {
            // Biên bản đã ký số: bản chính thức là file PDF đã ký (mở bằng phần mềm đọc PDF để xem chữ ký số).
            return new MeetingDocumentFile(signed.Content, "application/pdf", fileName);
        }

        var document = await MinutesDocumentAsync(meeting, minutes, forSigning: false, cancellationToken).ConfigureAwait(false);
        return new MeetingDocumentFile(meetingPdf.RenderMinutes(document), "application/pdf", fileName);
    }

    /// <summary>Nội dung in biên bản. Bản để ký số (quyết định 96) in như bản đã duyệt, không có chữ "Bản nháp".</summary>
    private async Task<MeetingMinutesDocument> MinutesDocumentAsync(
        Meeting meeting, MeetingMinutes minutes, bool forSigning, CancellationToken cancellationToken)
    {
        var names = await NamesAsync(cancellationToken).ConfigureAwait(false);
        var now = clock.UtcNow;
        var listed = Listed(meeting);
        var tasks = await meetings.ListTasksAsync(meeting.Id, cancellationToken).ConfigureAwait(false);
        var files = await meetings.ListFilesAsync(meeting.Id, cancellationToken).ConfigureAwait(false);
        return new MeetingMinutesDocument(
            await HeadAsync(meeting, names, cancellationToken).ConfigureAwait(false),
            AttendanceSummary(meeting, listed),
            [.. listed.Where(i => i.Attendance == MeetingAttendance.Present).Select(i => i.FullName)],
            [.. listed.Where(i => i.Attendance == MeetingAttendance.Absent)
                .Select(i => i.AttendanceNote is { Length: > 0 } note ? $"{i.FullName} ({note})" : i.FullName)],
            minutes.Body ?? string.Empty,
            minutes.Conclusion ?? string.Empty,
            [.. tasks.Where(t => t.Status != MeetingTaskStatus.Cancelled)
                .OrderBy(t => t.AssignedAtUtc)
                .Select((t, index) => new MeetingMinutesTaskRow(index + 1, t.Title, t.AssigneeName, t.DueDate.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture)))],
            [.. files.Where(f => f.TaskId is null).Select(f => f.FileName)],
            forSigning || minutes.IsApproved,
            forSigning
                ? "Biên bản được ký số: thư ký ký khi gửi chủ trì duyệt, chủ trì ký khi duyệt."
                : minutes.IsApproved
                    ? $"Đã được chủ trì {minutes.ApprovedByName} duyệt lúc {Local(minutes.ApprovedAtUtc!.Value)}."
                    : "BẢN NHÁP – chưa được chủ trì duyệt.",
            await PrintedTextAsync(now, cancellationToken).ConfigureAwait(false));
    }

    private enum MinutesRole
    {
        Writer,
        Chair,
    }

    /// <summary>Bước ký số đi kèm thao tác trên biên bản (quyết định 96).</summary>
    private enum MinutesSignStep
    {
        /// <summary>Thư ký ký khi gửi duyệt.</summary>
        Secretary,

        /// <summary>Chủ trì ký khi duyệt.</summary>
        Chair,

        /// <summary>Trả lại, mở lại: bỏ bản đã ký (nội dung sẽ sửa, ký lại từ đầu).</summary>
        Discard,
    }

    private async Task<Result<MeetingDto>> ChangeMinutesAsync(
        Guid id,
        MinutesRole role,
        Action<MeetingMinutes, MeetingActor, DateTimeOffset> change,
        MinutesSignStep step,
        MeetingSignRequest? sign,
        CancellationToken cancellationToken)
    {

        var found = role == MinutesRole.Writer
            ? await MarkerMeetingAsync(id, cancellationToken).ConfigureAwait(false)
            : await ChairMeetingAsync(id, cancellationToken).ConfigureAwait(false);
        if (found.IsFailure)
        {
            return found.Error!;
        }

        var meeting = found.Value;
        var minutes = await meetings.GetMinutesAsync(meeting.Id, cancellationToken).ConfigureAwait(false);
        if (minutes is null)
        {
            return Error.BusinessRule("meetings.no_minutes", "Cuộc họp chưa có biên bản.");
        }

        var by = await ActorAsync(cancellationToken).ConfigureAwait(false);
        var now = clock.UtcNow;
        try
        {
            if (meeting.IsCancelled)
            {
                throw new DomainException("Cuộc họp đã hủy.");
            }

            change(minutes, by, now);
        }
        catch (DomainException exception)
        {
            return MeetingErrors.Field(exception);
        }

        var signed = await SignMinutesAsync(meeting, minutes, by, now, step, sign, cancellationToken).ConfigureAwait(false);
        if (signed is not null)
        {
            return signed;
        }

        return await SaveAsync(() => ToDetailAsync(meeting, cancellationToken), cancellationToken, Then(() => PushMinutes(meeting, minutes.Status)))
            .ConfigureAwait(false);
    }

    /// <summary>
    /// Ký số biên bản (quyết định 96), chạy sau khi đổi trạng thái và trước khi lưu: ký không được thì không lưu gì (biên bản giữ trạng thái
    /// cũ). Thư ký ký bản in của biên bản khi gửi duyệt; chủ trì ký tiếp trên bản thư ký đã ký (biên bản gửi duyệt trước khi bật ký số thì
    /// chủ trì ký bản in mới). Trả lại, mở lại thì bỏ bản đã ký. Chưa cấu hình ký số thì không làm gì.
    /// </summary>
    private async Task<Error?> SignMinutesAsync(
        Meeting meeting,
        MeetingMinutes minutes,
        MeetingActor by,
        DateTimeOffset now,
        MinutesSignStep step,
        MeetingSignRequest? sign,
        CancellationToken cancellationToken)
    {
        var file = await meetings.GetSignedMinutesAsync(minutes.Id, cancellationToken).ConfigureAwait(false);
        if (step == MinutesSignStep.Discard)
        {
            if (file is not null)
            {
                meetings.Remove(file);
            }

            return null;
        }

        if (!signer.IsEnabled)
        {
            return null;
        }

        if (step == MinutesSignStep.Secretary && meeting.SecretaryUserId != currentUser.UserId)
        {
            return Error.Forbidden(
                "meetings.sign_secretary_only", "Biên bản được ký số: thư ký cuộc họp gửi chủ trì duyệt (ký bằng chứng thư số của thư ký).");
        }

        var serial = sign?.Serial?.Trim();
        if (string.IsNullOrEmpty(serial) || serial.Length > MeetingSignRequest.SerialMaxLength || !serial.All(char.IsAsciiLetterOrDigit))
        {
            return Error.ValidationField("serial", "Nhập số serial chứng thư số (chữ và số, không dấu cách).");
        }

        var pin = sign!.Pin;
        if (string.IsNullOrEmpty(pin) || pin.Length > MeetingSignRequest.PinMaxLength)
        {
            return Error.ValidationField("pin", "Nhập mã PIN chứng thư số.");
        }

        var resume = step == MinutesSignStep.Chair && file is not null && minutes.SecretarySignedAtUtc is not null;
        SignatureBox box;
        SignatureBox chairBox;
        byte[] pdf;
        if (resume)
        {
            (pdf, box, chairBox) = (file!.Content, file.ChairBox, file.ChairBox);
        }
        else
        {
            var document = await MinutesDocumentAsync(meeting, minutes, forSigning: true, cancellationToken).ConfigureAwait(false);
            var layout = meetingPdf.RenderMinutesForSigning(document);
            (pdf, box, chairBox) = (layout.Pdf, step == MinutesSignStep.Secretary ? layout.Secretary : layout.Chair, layout.Chair);
        }

        var name = $"bien-ban-hop-{MeetingErrors.Local(meeting.StartsAtUtc):yyyyMMdd-HHmm}.pdf";
        var result = await signer.SignPdfAsync(new DigitalSignRequest(pdf, name, serial, pin, box), cancellationToken).ConfigureAwait(false);
        if (result.Status != DigitalSignStatus.Signed)
        {
            return SignError(result.Status);
        }

        try
        {
            if (file is null)
            {
                meetings.Add(MeetingMinutesSignedFile.Create(minutes.Id, result.SignedPdf!, chairBox, now));
            }
            else if (resume)
            {
                file.Replace(result.SignedPdf!, now);
            }
            else
            {
                file.Restart(result.SignedPdf!, chairBox, now);
            }

            if (step == MinutesSignStep.Secretary)
            {
                minutes.MarkSecretarySigned(by, now);
            }
            else
            {
                minutes.MarkChairSigned(by, now);
            }
        }
        catch (DomainException exception)
        {
            return Error.BusinessRule("meetings.sign_failed", exception.Message);
        }

        return null;
    }

    private static Error SignError(DigitalSignStatus status) => status switch
    {
        DigitalSignStatus.WrongPin => Error.ValidationField("pin", "Mã PIN chứng thư số không đúng."),
        DigitalSignStatus.CertificateInvalid => Error.ValidationField(
            "serial", "Không ký được bằng chứng thư số này: kiểm tra số serial, chứng thư còn hạn và đã đăng ký với dịch vụ ký số."),
        DigitalSignStatus.Failed => Error.BusinessRule("meetings.sign_failed", "Dịch vụ ký số báo lỗi khi ký: thử lại sau ít phút."),
        _ => Error.Unavailable(
            "meetings.sign_unavailable", "Không kết nối được dịch vụ ký số: thử lại sau ít phút hoặc báo quản trị hệ thống."),
    };


    /// <summary>Biên bản, file, việc của cuộc họp người có tên xem được (chi tiết cuộc họp).</summary>
    private async Task<AfterMeetingView> AfterMeetingAsync(Meeting m, Guid me, bool overseer, CancellationToken cancellationToken)
    {
        var minutes = await meetings.GetMinutesAsync(m.Id, cancellationToken).ConfigureAwait(false);
        var visible = minutes is not null && (overseer || minutes.IsApproved);
        var files = await meetings.ListFilesAsync(m.Id, cancellationToken).ConfigureAwait(false);
        var tasks = await meetings.ListTasksAsync(m.Id, cancellationToken).ConfigureAwait(false);
        var departmentNames = tasks.Count == 0
            ? new Dictionary<Guid, string>()
            : await DepartmentNamesAsync(cancellationToken).ConfigureAwait(false);
        var writer = IsMarker(m, me) && minutes?.Status is null or MeetingMinutesStatus.Draft;
        return new AfterMeetingView(
            minutes,
            visible,
            visible ? [.. files.Where(f => f.TaskId is null).Select(f => ToDto(f, writer))] : [],
            [.. tasks.OrderBy(t => t.AssignedAtUtc).Select(t => ToDto(t, m, me, departmentNames, files.Where(f => f.TaskId == t.Id), true))]);
    }

    private MeetingMinutesDto ToDto(MeetingMinutes minutes) => new(
        minutes.Status,
        minutes.Body,
        minutes.Conclusion,
        minutes.WrittenByName,
        minutes.UpdatedAtUtc,
        minutes.SubmittedByName,
        minutes.SubmittedAtUtc,
        minutes.ReturnNote,
        minutes.ReturnedByName,
        minutes.ReturnedAtUtc,
        minutes.ApprovedByName,
        minutes.ApprovedAtUtc,
        signer.IsEnabled,
        minutes.SecretarySignedByName,
        minutes.SecretarySignedAtUtc,
        minutes.ChairSignedByName,
        minutes.ChairSignedAtUtc);

    private static MeetingFileDto ToDto(MeetingFile file, bool canDelete) => new(
        file.Id, file.TaskId, file.FileName, file.ContentType, file.SizeBytes, file.UploadedByName, file.UploadedAtUtc, canDelete);

    /// <summary>Người tổ chức, chủ trì, thư ký (xem điểm danh, biên bản nháp; in, xuất danh sách; giao, xác nhận việc).</summary>
    private static bool IsOverseer(Meeting m, Guid me) => IsMarker(m, me) || m.ChairUserId == me;

    private async Task<Result<Meeting>> OverseerMeetingAsync(Guid id, CancellationToken cancellationToken)
    {
        var found = await FindAsync(id, cancellationToken).ConfigureAwait(false);
        if (found.IsFailure)
        {
            return found;
        }

        return IsOverseer(found.Value, currentUser.UserId!.Value)
            ? found
            : Error.Forbidden("meetings.not_overseer", "Người tổ chức, chủ trì hoặc thư ký cuộc họp mới làm được việc này.");
    }

    private async Task<Result<Meeting>> ChairMeetingAsync(Guid id, CancellationToken cancellationToken)
    {
        var found = await FindAsync(id, cancellationToken).ConfigureAwait(false);
        if (found.IsFailure)
        {
            return found;
        }

        return found.Value.ChairUserId == currentUser.UserId!.Value
            ? found
            : Error.Forbidden("meetings.not_chair", "Chủ trì cuộc họp mới duyệt, trả lại, mở lại biên bản được.");
    }

    /// <summary>Người có tên (trừ người đã cử người thay): chủ trì, thư ký trước, rồi theo họ tên.</summary>
    private static List<MeetingInvitee> Listed(Meeting m) =>
        [.. m.Invitees
            .Where(i => i.Response != MeetingResponse.Replaced)
            .OrderBy(i => i.UserId == m.ChairUserId ? 0 : i.UserId == m.SecretaryUserId ? 1 : 2)
            .ThenBy(i => i.FullName, StringComparer.Create(CultureInfo.GetCultureInfo("vi-VN"), ignoreCase: true))];

    private static string AttendanceText(Meeting m, MeetingInvitee i) => i.Attendance switch
    {
        MeetingAttendance.Present when i.CheckedInAtUtc is { } arrived => m.LateMinutes(i) is > 0 and var late
            ? string.Create(CultureInfo.InvariantCulture, $"Đi trễ {late} phút ({MeetingErrors.Local(arrived):HH:mm})")
            : string.Create(CultureInfo.InvariantCulture, $"Có mặt {MeetingErrors.Local(arrived):HH:mm}"),
        MeetingAttendance.Present => "Có mặt",
        MeetingAttendance.Absent => "Vắng",
        _ => string.Empty,
    };

    private static string? InviteeNote(MeetingInvitee i)
    {
        var parts = new List<string>();
        if (i.Source == MeetingInviteSource.Substitute && i.SourceName is { Length: > 0 } original)
        {
            parts.Add($"Dự thay {original}");
        }

        if (i.Source == MeetingInviteSource.WalkIn)
        {
            parts.Add("Chưa mời trước");
        }

        if (i.Attendance == MeetingAttendance.Absent && i.AttendanceNote is { Length: > 0 } note)
        {
            parts.Add(note);
        }

        return parts.Count == 0 ? null : string.Join("; ", parts);
    }

    private static string AttendanceSummary(Meeting m, IReadOnlyCollection<MeetingInvitee> listed)
    {
        var present = listed.Count(i => i.Attendance == MeetingAttendance.Present);
        var late = listed.Count(i => m.LateMinutes(i) > 0);
        var absent = listed.Count(i => i.Attendance == MeetingAttendance.Absent);
        var notChecked = listed.Count - present - absent;
        return string.Create(
            CultureInfo.InvariantCulture,
            $"Có mặt {present}/{listed.Count} người{(late > 0 ? $" (đi trễ {late})" : string.Empty)}; vắng {absent}{(notChecked > 0 ? $"; chưa điểm danh {notChecked}" : string.Empty)}");
    }

    private static string LockText(Meeting m) => m.AttendanceLockedAtUtc is { } locked
        ? $"Đã chốt điểm danh lúc {Local(locked)} ({m.AttendanceLockedByName})"
        : "Chưa chốt điểm danh";

    private static string Place(Meeting m, Names names)
    {
        var room = m.RoomId is { } id ? names.Rooms.GetValueOrDefault(id) : null;
        return room is null ? m.Location ?? string.Empty : m.Location is { Length: > 0 } extra ? $"{room} ({extra})" : room;
    }

    private async Task<MeetingDocumentHead> HeadAsync(Meeting m, Names names, CancellationToken cancellationToken)
    {
        var info = await hospital.ResolveHospitalAsync(cancellationToken).ConfigureAwait(false);
        var logo = await hospital.ResolveLogoAsync(cancellationToken).ConfigureAwait(false);
        return new MeetingDocumentHead(
            info.ParentAgency,
            info.Name,
            logo,
            m.Title,
            MeetingErrors.When(m.StartsAtUtc, m.EndsAtUtc),
            Place(m, names),
            m.DepartmentId is { } department ? names.Departments.GetValueOrDefault(department) ?? string.Empty : string.Empty,
            m.ChairName,
            m.SecretaryName);
    }

    private async Task<string> PrintedTextAsync(DateTimeOffset now, CancellationToken cancellationToken)
    {
        var person = await PersonAsync(cancellationToken).ConfigureAwait(false);
        return $"In lúc {Local(now)} · {person.Name}";
    }

    private static string Local(DateTimeOffset utc) =>
        MeetingErrors.Local(utc).ToString("HH:mm dd/MM/yyyy", CultureInfo.InvariantCulture);

    private static readonly IReadOnlyList<TabularColumn> AttendanceColumns =
    [
        new("STT", TabularCellKind.Number, 6),
        new("Họ và tên", Width: 28),
        new("Khoa/phòng", Width: 28),
        new("Mời theo", Width: 24),
        new("Trả lời", Width: 14),
        new("Điểm danh", Width: 14),
        new("Giờ đến", TabularCellKind.DateTime, 18),
        new("Đi trễ (phút)", TabularCellKind.Number, 12),
        new("Cách điểm danh", Width: 22),
        new("Người ghi", Width: 24),
        new("Ghi chú", Width: 36),
    ];

    private static async IAsyncEnumerable<IReadOnlyList<object?>> AttendanceRows(Meeting m, IReadOnlyList<MeetingInvitee> listed, Names names)
    {
        await Task.CompletedTask.ConfigureAwait(false);
        var no = 0;
        foreach (var i in listed)
        {
            no++;
            yield return
            [
                no,
                i.FullName,
                i.DepartmentId is { } department ? names.Departments.GetValueOrDefault(department) : null,
                SourceText(m, i),
                MeetingLabels.Response(i.Response),
                i.Attendance switch
                {
                    MeetingAttendance.Present => "Có mặt",
                    MeetingAttendance.Absent => "Vắng",
                    _ => "Chưa điểm danh",
                },
                i.CheckedInAtUtc is { } arrived ? MeetingErrors.Local(arrived) : null,
                m.LateMinutes(i) is > 0 and var late ? late : null,
                i.CheckInMethod switch
                {
                    MeetingCheckInMethod.RoomCode => "Quét mã tại phòng",
                    MeetingCheckInMethod.PersonalCode => "Thư ký quét mã cá nhân",
                    MeetingCheckInMethod.Secretary => "Thư ký ghi",
                    _ => null,
                },
                i.AttendanceByName,
                InviteeNote(i),
            ];
        }
    }

    /// <summary>Cột "Mời theo": chủ trì, thư ký ghi đúng vai trò hiện tại (bảng trên màn hình có thẻ Chủ trì/Thư ký cạnh tên).</summary>
    private static string SourceText(Meeting m, MeetingInvitee i) => i.Source switch
    {
        MeetingInviteSource.Lead => (i.UserId == m.ChairUserId, i.UserId == m.SecretaryUserId) switch
        {
            (true, false) => "Chủ trì",
            (false, true) => "Thư ký",
            _ => "Chủ trì, thư ký",
        },
        MeetingInviteSource.Individual => "Mời từng người",
        MeetingInviteSource.Department => $"Khoa/phòng: {i.SourceName}",
        MeetingInviteSource.Group => $"Nhóm: {i.SourceName}",
        MeetingInviteSource.Role => $"Vai trò: {i.SourceName}",
        MeetingInviteSource.SelfRegistered => "Tự đăng ký",
        MeetingInviteSource.Substitute => $"Dự thay {i.SourceName}",
        MeetingInviteSource.WalkIn => "Có mặt, chưa mời trước",
        _ => i.Source.ToString(),
    };

    /// <summary>Phần sau họp của chi tiết cuộc họp.</summary>
    private sealed record AfterMeetingView(
        MeetingMinutes? Minutes, bool MinutesVisible, IReadOnlyList<MeetingFileDto> Files, IReadOnlyList<MeetingTaskDto> Tasks)
    {
        public static readonly AfterMeetingView None = new(null, false, [], []);
    }
}
