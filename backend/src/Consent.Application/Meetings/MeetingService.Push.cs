using System.Globalization;
using Consent.Application.Notifications;
using Consent.Domain.Authorization;
using Consent.Domain.Meetings;
using Consent.Domain.Notifications;

namespace Consent.Application.Meetings;

/// <summary>
/// Thông báo đẩy của phòng họp (quyết định 98), gửi sau khi đã lưu: đặt phòng chờ duyệt (Phòng HCQT), kết quả duyệt/thu hồi phòng (người tổ
/// chức), lời mời, đổi giờ, hủy họp (người có tên trong cuộc họp), biên bản chờ duyệt/trả lại/đã duyệt, việc mới giao. Họp kín không đưa
/// tên cuộc họp vào thông báo (thông báo đi qua dịch vụ của Google, Apple…): chỉ ghi "Một cuộc họp kín" và giờ họp.
/// </summary>
public sealed partial class MeetingService
{
    private const int PushTitleLength = 80;

    private static string PushName(Meeting meeting) =>
        meeting.IsConfidential
            ? "Một cuộc họp kín"
            : $"\"{(meeting.Title.Length > PushTitleLength ? meeting.Title[..PushTitleLength] + "…" : meeting.Title)}\"";

    private static string PushTime(DateTimeOffset utc) =>
        MeetingErrors.Local(utc).ToString("HH:mm 'ngày' dd/MM", CultureInfo.InvariantCulture);

    private static Func<Task> Then(Action action) => () =>
    {
        action();
        return Task.CompletedTask;
    };

    private static string MeetingUrl(Meeting meeting) => $"/phong-hop/cua-toi/{meeting.Id}";

    /// <summary>Người có tên trong cuộc họp: người tổ chức, chủ trì, thư ký, người được mời (kể cả người dự thay).</summary>
    private static IEnumerable<Guid> Participants(Meeting meeting) =>
        meeting.Invitees.Select(i => i.UserId).Append(meeting.OrganizerUserId).Append(meeting.ChairUserId).Append(meeting.SecretaryUserId);

    private void PushMeeting(IEnumerable<Guid> userIds, Meeting meeting, string title, string body, string tagKind) =>
        push.Notify(userIds, new PushPayload(PushTopics.Meetings, title, body, MeetingUrl(meeting), $"meeting-{tagKind}-{meeting.Id:N}"));

    /// <summary>Lời mời họp cho những người vừa có tên (không báo người đang thao tác).</summary>
    private void PushInvited(Meeting meeting, IEnumerable<Guid> userIds, int sessions = 1) =>
        PushMeeting(
            userIds,
            meeting,
            "Lời mời họp",
            sessions > 1
                ? $"{PushName(meeting)} ({sessions} buổi), buổi đầu lúc {PushTime(meeting.StartsAtUtc)}. Mở phần mềm để trả lời."
                : $"{PushName(meeting)} lúc {PushTime(meeting.StartsAtUtc)}. Mở phần mềm để trả lời.",
            "invite");

    /// <summary>Phòng HCQT: có đặt phòng chờ duyệt. Không ghi tên cuộc họp (HCQT không xem tên họp kín); chỉ giờ họp.</summary>
    private Task PushRoomPendingAsync(Meeting meeting, int sessions, CancellationToken cancellationToken)
    {
        if (meeting.RoomStatus != MeetingRoomStatus.Pending || meeting.IsCancelled)
        {
            return Task.CompletedTask;
        }

        var body = sessions > 1
            ? $"{sessions} buổi họp định kỳ chờ duyệt phòng, buổi đầu lúc {PushTime(meeting.StartsAtUtc)}."
            : $"Cuộc họp lúc {PushTime(meeting.StartsAtUtc)} chờ duyệt phòng.";
        return push.NotifyAsync(
            [Permissions.MeetingsManage],
            _ => true,
            new PushPayload(PushTopics.Meetings, "Đặt phòng họp chờ duyệt", body, "/phong-hop/duyet-phong", $"meeting-room-{meeting.Id:N}"),
            cancellationToken);
    }

    private void PushRoomDecided(Meeting meeting, int sessions = 1)
    {
        var (title, verb) = meeting.RoomStatus == MeetingRoomStatus.Approved
            ? ("Phòng họp đã được duyệt", "đã được duyệt phòng")
            : ("Phòng họp không được duyệt", "không được duyệt phòng");
        var what = sessions > 1 ? $"{sessions} buổi của {PushName(meeting)}" : $"{PushName(meeting)} lúc {PushTime(meeting.StartsAtUtc)}";
        PushMeeting([meeting.OrganizerUserId], meeting, title, $"{what} {verb}. Mở phần mềm để xem.", "room");
    }

    private void PushRoomRevoked(Meeting meeting) =>
        PushMeeting(
            [meeting.OrganizerUserId],
            meeting,
            "Phòng họp bị thu hồi",
            $"Phòng HCQT thu hồi phòng của {PushName(meeting)} lúc {PushTime(meeting.StartsAtUtc)}. Mở phần mềm để xem lý do.",
            "room");

    private void PushRescheduled(Meeting meeting) =>
        PushMeeting(
            Participants(meeting),
            meeting,
            "Cuộc họp đổi giờ",
            $"{PushName(meeting)} đổi sang {PushTime(meeting.StartsAtUtc)}.",
            "time");

    private void PushCancelled(Meeting meeting, int sessions = 1) =>
        PushMeeting(
            Participants(meeting),
            meeting,
            "Cuộc họp bị hủy",
            sessions > 1
                ? $"{PushName(meeting)}: hủy {sessions} buổi từ {PushTime(meeting.StartsAtUtc)}."
                : $"{PushName(meeting)} lúc {PushTime(meeting.StartsAtUtc)} đã hủy.",
            "cancel");

    private void PushMinutes(Meeting meeting, MeetingMinutesStatus status)
    {
        switch (status)
        {
            case MeetingMinutesStatus.Submitted:
                PushMeeting([meeting.ChairUserId], meeting, "Biên bản họp chờ duyệt", $"Thư ký gửi biên bản {PushName(meeting)}. Mở phần mềm để duyệt.", "minutes");
                break;
            case MeetingMinutesStatus.Draft:
                PushMeeting([meeting.SecretaryUserId], meeting, "Biên bản họp cần sửa", $"Chủ trì trả lại biên bản {PushName(meeting)} để sửa. Mở phần mềm để xem lý do.", "minutes");
                break;
            case MeetingMinutesStatus.Approved:
                PushMeeting([meeting.SecretaryUserId], meeting, "Biên bản họp đã duyệt", $"Chủ trì đã duyệt biên bản {PushName(meeting)}.", "minutes");
                break;
        }
    }

    private void PushTasks(Meeting meeting, IReadOnlyList<MeetingTask> tasks)
    {
        foreach (var task in tasks)
        {
            push.Notify(
                task.AssigneeUserId,
                new PushPayload(
                    PushTopics.Work,
                    "Việc mới giao sau họp",
                    $"Việc từ {PushName(meeting)}, hạn {task.DueDate.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture)}. Mở phần mềm để xem.",
                    "/phong-hop/viec-sau-hop",
                    $"meeting-task-{task.Id:N}"));
        }
    }
}
