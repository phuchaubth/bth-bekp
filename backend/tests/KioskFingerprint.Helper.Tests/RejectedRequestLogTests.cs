using System.Net;
using KioskFingerprint.Helper.Tests.Support;
using Microsoft.Extensions.Logging;

namespace KioskFingerprint.Helper.Tests;

/// <summary>
/// Yêu cầu bị từ chối được đếm và ghi nhật ký nhiều nhất mỗi phút một lần (CNTT nhận ra kiosk cài sai địa chỉ trang mà nhật
/// ký không tràn); giá trị header lạ được lọc trước khi ghi.
/// </summary>
public sealed class RejectedRequestLogTests
{
    [Fact]
    public void Record_LogsFirstAtOnceThenAtMostOncePerMinuteWithCount()
    {
        var time = new ManualTimeProvider();
        var logs = new LogCapture();
        using var factory = LoggerFactory.Create(logging => logging.AddProvider(logs));
        using (var log = new RejectedRequestLog(factory.CreateLogger<RejectedRequestLog>(), time))
        {
            log.Record("origin", "https://evil.example");
            Assert.Single(logs.Entries);
            Assert.Contains("đã từ chối 1 yêu cầu", logs.Entries[0].Message, StringComparison.Ordinal);
            Assert.Contains("origin = https://evil.example", logs.Entries[0].Message, StringComparison.Ordinal);

            time.Advance(TimeSpan.FromSeconds(30));
            log.Record("origin", "https://evil.example");
            log.Record("host", "localhost:18130");
            Assert.Single(logs.Entries);

            time.Advance(TimeSpan.FromSeconds(31));
            log.Record("preflight", "PUT []");
            Assert.Equal(2, logs.Entries.Count);
            Assert.Contains("đã từ chối 3 yêu cầu", logs.Entries[1].Message, StringComparison.Ordinal);
            Assert.Contains("preflight = PUT []", logs.Entries[1].Message, StringComparison.Ordinal);

            time.Advance(TimeSpan.FromSeconds(5));
            log.Record("host", null);
        }

        // Khi dừng: ghi nốt số chưa kịp ghi.
        Assert.Equal(3, logs.Entries.Count);
        Assert.Contains("đã từ chối 1 yêu cầu", logs.Entries[2].Message, StringComparison.Ordinal);
        Assert.Contains("host = (không có)", logs.Entries[2].Message, StringComparison.Ordinal);
        Assert.All(logs.Entries, entry => Assert.Equal(LogLevel.Warning, entry.Level));
    }

    [Theory]
    [InlineData(null, "(không có)")]
    [InlineData("https://phieudongthuan.benhvien.example", "https://phieudongthuan.benhvien.example")]
    [InlineData("a\r\nb\tc", "a??b?c")]
    [InlineData("bệnh", "b?nh")]
    public void Sanitize_KeepsOnlyPrintableAscii(string? value, string expected) =>
        Assert.Equal(expected, RejectedRequestLog.Sanitize(value));

    [Fact]
    public void Sanitize_LongValue_IsCut()
    {
        var shown = RejectedRequestLog.Sanitize(new string('a', 500));

        Assert.Equal(new string('a', 120) + "…", shown);
    }

    [Fact]
    public async Task RejectedRequests_AreSummarizedNotLoggedOneByOne()
    {
        await using var helper = await HelperHost.StartAsync();
        using var client = helper.CreateClient("https://evil.example");

        for (var i = 0; i < 5; i++)
        {
            using var response = await client.GetAsync("/v1/status");
            Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        }

        var entry = Assert.Single(helper.Logs.Entries, entry => entry.Category == typeof(RejectedRequestLog).FullName);
        Assert.Contains("origin = https://evil.example", entry.Message, StringComparison.Ordinal);
    }
}
