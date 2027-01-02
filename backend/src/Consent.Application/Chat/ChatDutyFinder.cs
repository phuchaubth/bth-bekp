using Consent.Application.Abstractions;
using Consent.Application.Attendance;
using Consent.Application.ConsentForms;

namespace Consent.Application.Chat;

/// <summary>
/// Ai đang trực lúc này (quyết định 152): chỉ lấy lịch trực đã được Phòng KHTH duyệt, và giờ đổi ca tại Cấu hình hệ thống. Khoa chưa có
/// lịch duyệt thì không có ai, không đoán.
/// </summary>
public sealed class ChatDutyFinder(IDutyRosterRepository rosters, IAttendanceRepository attendance, IClock clock)
{
    public async Task<IReadOnlyList<ChatOnDuty>> ListAsync(ChatSettingsDto config, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(config);
        var now = clock.UtcNow.ToOffset(ConsentFormService.VietnamOffset).DateTime;
        var today = DateOnly.FromDateTime(now);
        // Ca đêm, ca 24 giờ của hôm qua còn kéo tới sáng nay.
        var days = await rosters.ListApprovedDaysAsync(today.AddDays(-1), today, cancellationToken).ConfigureAwait(false);
        if (days.Count == 0)
        {
            return [];
        }

        var hours = config.ShiftHours();
        var symbols = (await attendance.ListSymbolsAsync(cancellationToken).ConfigureAwait(false))
            .DistinctBy(s => s.Code, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(s => s.Code, StringComparer.OrdinalIgnoreCase);
        return
        [
            .. days
                .Select(d => (Day: d, Window: symbols.GetValueOrDefault(d.Code) is { } symbol ? hours.Window(symbol, d.Date) : null))
                .Where(x => x.Window is { } w && w.Start <= now && now < w.End)
                .Select(x => new ChatOnDuty(
                    x.Day.RosterId, x.Day.DepartmentId, x.Day.Title, x.Day.UserId, new DateTimeOffset(x.Window!.Value.End, ConsentFormService.VietnamOffset)))
                .GroupBy(x => (x.RosterId, x.UserId))
                .Select(g => g.MaxBy(x => x.UntilUtc)!),
        ];
    }
}
