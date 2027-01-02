using System.Globalization;
using Consent.Application.Chat;
using Consent.Domain.Attendance;
using Consent.Domain.CriticalResults;

namespace Consent.Application.Tests;

/// <summary>Báo kết quả nguy cấp qua Trao đổi nội bộ (quyết định 156): giờ hành chánh, tên người được báo. Luồng đầy đủ ở test tích hợp.</summary>
public sealed class CriticalChatAlertsTests
{
    private static readonly ChatSettingsDto Config = new(true, 90, null, false, null, CriticalEnabled: true);

    [Theory]
    [InlineData("2026-12-28 07:00", true)] // Thứ Hai
    [InlineData("2026-12-28 16:59", true)]
    [InlineData("2026-12-28 06:59", false)]
    [InlineData("2026-12-28 17:00", false)]
    [InlineData("2026-12-26 10:00", false)] // Thứ Bảy
    [InlineData("2026-12-27 10:00", false)] // Chủ nhật
    [InlineData("2027-01-01 10:00", false)] // Thứ Sáu, ngày lễ
    public void OfficeTime_WeekdaysOnly_WithoutHolidays(string local, bool expected) =>
        Assert.Equal(
            expected,
            CriticalChatAlerts.IsOfficeTime(
                DateTime.ParseExact(local, "yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture), new AttendanceCalendar([new DateOnly(2027, 1, 1)]), Config));

    [Fact]
    public void Escalation_KeepsNames_CutsLongList()
    {
        var id = Guid.NewGuid();
        var now = DateTimeOffset.UnixEpoch;
        Assert.Equal("An, Bình", CriticalEscalation.Create(id, CriticalEscalationStep.Head, ["An", "Bình"], now).Recipients);
        Assert.Null(CriticalEscalation.Create(id, CriticalEscalationStep.Leadership, [], now).Recipients);
        var cut = CriticalEscalation.Create(id, CriticalEscalationStep.OnDuty, [new string('x', 2000)], now).Recipients!;
        Assert.Equal((CriticalEscalation.RecipientsMaxLength, '…'), (cut.Length, cut[^1]));
    }

    [Fact]
    public async Task Signal_WakesOnce_NoMatterHowManyRaises()
    {
        using var signal = new CriticalChatSignal();
        signal.Raise();
        signal.Raise();
        var first = signal.WaitAsync(TimeSpan.FromMinutes(1), CancellationToken.None);
        Assert.True(first.IsCompleted);
        await first;
        var second = signal.WaitAsync(TimeSpan.FromMinutes(1), CancellationToken.None);
        Assert.False(second.IsCompleted);
        signal.Raise();
        await second;
    }
}
