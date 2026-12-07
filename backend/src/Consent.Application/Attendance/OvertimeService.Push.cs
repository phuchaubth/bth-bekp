using System.Globalization;
using Consent.Application.Notifications;
using Consent.Domain.Attendance;
using Consent.Domain.Authorization;
using Consent.Domain.Notifications;

namespace Consent.Application.Attendance;

/// <summary>
/// Thông báo đẩy làm thêm giờ (quyết định 98), gửi sau khi đã lưu: đề nghị mới báo Trưởng khoa của khoa/phòng (hoặc Ban Giám đốc với làm
/// thêm giờ của Trưởng khoa, khoa/phòng chưa có Trưởng khoa); kết quả duyệt báo người làm thêm giờ. Không báo người đang thao tác.
/// </summary>
public sealed partial class OvertimeService
{
    private const string OvertimeUrl = "/cham-cong/lam-them-gio";

    private static string Day(DateOnly date) => date.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture);

    private async Task PushCreatedAsync(IReadOnlyList<OvertimeRequest> created, OvertimeBook book, CancellationToken cancellationToken)
    {
        if (created.Count == 0)
        {
            return;
        }

        var first = created[0];
        var department = first.DepartmentId;
        foreach (var group in created.GroupBy(r => book.Heads.LevelOf(r.UserId, r.DepartmentId) == OvertimeApprovalLevel.Director))
        {
            var people = group.Select(r => r.UserId).ToHashSet();
            var payload = new PushPayload(
                PushTopics.Personnel,
                "Làm thêm giờ chờ duyệt",
                people.Count == 1
                    ? $"{book.DepartmentName(department)}: {book.FullName(group.First().UserId)} làm thêm giờ ngày {Day(first.Date)}."
                    : $"{book.DepartmentName(department)}: {people.Count} người làm thêm giờ ngày {Day(first.Date)}.",
                OvertimeUrl,
                $"overtime-{first.BatchId:N}");
            if (group.Key)
            {
                await push.NotifyAsync([Permissions.OvertimeDirector], r => !people.Contains(r.Id), payload, cancellationToken).ConfigureAwait(false);
            }
            else
            {
                await push.NotifyAsync(
                        [Permissions.OvertimeApprove],
                        r => r.DepartmentIds.Contains(department) && !people.Contains(r.Id),
                        payload,
                        cancellationToken)
                    .ConfigureAwait(false);
            }
        }
    }

    private void PushDecided(IReadOnlyList<OvertimeRequest> decided, bool approved)
    {
        foreach (var mine in decided.GroupBy(r => r.UserId))
        {
            var days = mine.Select(r => r.Date).Distinct().Order().ToList();
            push.Notify(
                mine.Key,
                new PushPayload(
                    PushTopics.Personnel,
                    approved ? "Làm thêm giờ đã được duyệt" : "Làm thêm giờ không được duyệt",
                    days.Count == 1 ? $"Làm thêm giờ ngày {Day(days[0])}. Mở phần mềm để xem." : $"{days.Count} ngày làm thêm giờ, từ {Day(days[0])}. Mở phần mềm để xem.",
                    OvertimeUrl,
                    $"overtime-result-{mine.First().Id:N}"));
        }
    }
}
