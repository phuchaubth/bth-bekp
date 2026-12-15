using System.Globalization;
using System.Net;
using System.Text.Json;
using System.Text.RegularExpressions;
using Consent.Api.IntegrationTests.Infrastructure;
using Microsoft.Data.SqlClient;

namespace Consent.Api.IntegrationTests;

/// <summary>
/// Phiếu sửa chữa thiết bị CNTT (quyết định 70, phần 70b) qua API với SQL Server thật: khoa báo hỏng (số phiếu từ sequence), kỹ
/// thuật viên tiếp nhận, gửi hãng, nhận về, hoàn thành; kỹ thuật viên không tự nghiệm thu, trưởng khoa nghiệm thu; phạm vi khoa;
/// lịch tính hạn; dashboard. Dữ liệu demo giả lập.
/// </summary>
[Collection(SqlServerCollection.Name)]
public sealed partial class EquipmentRepairApiTests(SqlServerFixture sql) : IAsyncLifetime
{
    private readonly DatabaseApiFactory _factory = new(sql);
    private HttpClient _client = null!;

    public Task InitializeAsync()
    {
        _client = _factory.CreateHttpsClient();
        return Task.CompletedTask;
    }

    public async Task DisposeAsync()
    {
        _client.Dispose();
        await _factory.DisposeAsync();
    }

    [GeneratedRegex(@"^SC-\d{4}-\d{6}$")]
    private static partial Regex TicketNumber();

    private async Task<JsonElement> OkAsync(HttpMethod method, string path, string token, object? body = null)
    {
        var (status, json) = await _client.SendJsonAsync(method, path, token, body);
        Assert.True(status == HttpStatusCode.OK, $"{method} {path}: {(int)status} {json}");
        return json;
    }

    [Fact]
    public async Task WardReports_TechnicianRepairs_HeadAccepts_TechnicianCannotSelfAccept()
    {
        var nurse = (await _client.LoginAsync("dieuduong.demo", TestSettings.DemoPassword)).AccessToken!;
        var head = (await _client.LoginAsync("truongkhoa.demo", TestSettings.DemoPassword)).AccessToken!;
        var technician = (await _client.LoginAsync("kythuat.demo", TestSettings.DemoPassword)).AccessToken!;
        var it = (await _client.LoginAsync("cntt.demo", TestSettings.DemoPassword)).AccessToken!;
        var reception = (await _client.LoginAsync("tiepdon.demo", TestSettings.DemoPassword)).AccessToken!;

        // Khoa Nội báo hỏng máy tính của khoa (quét tem hoặc mở hồ sơ): thiết bị chuyển Đang sửa chữa.
        var pc = await OkAsync(HttpMethod.Get, "/api/v1/equipment/assets/lookup?code=DEMO-PC-02", nurse);
        var assetId = pc.GetProperty("id").GetString();
        var reported = await OkAsync(HttpMethod.Post, "/api/v1/equipment/repairs", nurse, new
        {
            assetId,
            description = "Máy không lên màn hình (giả lập)",
            priority = "High",
            contactPhone = "0900000001",
        });
        var id = reported.GetProperty("id").GetString();
        Assert.Matches(TicketNumber(), reported.GetProperty("number").GetString());
        Assert.Equal("New", reported.GetProperty("status").GetString());
        Assert.True(reported.GetProperty("dueAtUtc").GetDateTimeOffset() > reported.GetProperty("reportedAtUtc").GetDateTimeOffset());
        Assert.Equal("UnderRepair", (await OkAsync(HttpMethod.Get, $"/api/v1/equipment/assets/{assetId}", nurse)).GetProperty("status").GetString());
        var again = await _client.SendJsonAsync(HttpMethod.Post, "/api/v1/equipment/repairs", nurse, new { assetId, description = "Lại hỏng" });
        Assert.Equal(HttpStatusCode.UnprocessableEntity, again.Status);

        // Khoa khác không thấy phiếu; tiếp đón không báo hỏng thiết bị của khoa Nội.
        Assert.Equal(HttpStatusCode.Forbidden, (await _client.SendJsonAsync(HttpMethod.Get, $"/api/v1/equipment/repairs/{id}", reception)).Status);
        Assert.Equal(0, (await OkAsync(HttpMethod.Get, "/api/v1/equipment/repairs?view=All", reception)).GetProperty("totalCount").GetInt32());

        // Kỹ thuật viên tiếp nhận, gửi hãng, nhận về, sửa xong.
        var technicians = await OkAsync(HttpMethod.Get, "/api/v1/equipment/technicians", it);
        Assert.Contains("Kỹ thuật viên CNTT Demo", technicians.EnumerateArray().Select(t => t.GetProperty("fullName").GetString()));
        Assert.Equal(HttpStatusCode.Forbidden, (await _client.SendJsonAsync(HttpMethod.Post, $"/api/v1/equipment/repairs/{id}/receive", nurse, new { })).Status);
        Assert.Equal("Received", (await OkAsync(HttpMethod.Post, $"/api/v1/equipment/repairs/{id}/receive", technician, new { method = "Warranty" })).GetProperty("status").GetString());
        var sent = await OkAsync(HttpMethod.Post, $"/api/v1/equipment/repairs/{id}/pause", technician, new { reason = "SentToVendor", vendorTicketNumber = "RMA-GL-01" });
        Assert.True(sent.GetProperty("paused").GetBoolean());
        Assert.Equal("InProgress", (await OkAsync(HttpMethod.Post, $"/api/v1/equipment/repairs/{id}/start", technician)).GetProperty("status").GetString());
        var done = await OkAsync(HttpMethod.Post, $"/api/v1/equipment/repairs/{id}/complete", technician, new
        {
            @fixed = true,
            cause = "Hardware",
            resolution = "Hãng thay card màn hình (giả lập)",
            action = "SendToVendor",
            laborHours = 1.5,
        });
        Assert.Equal("Completed", done.GetProperty("status").GetString());
        Assert.Equal("InUse", (await OkAsync(HttpMethod.Get, $"/api/v1/equipment/assets/{assetId}", nurse)).GetProperty("status").GetString());

        // QĐ-01: kỹ thuật viên không tự nghiệm thu; trưởng khoa của khoa có thiết bị nghiệm thu.
        Assert.Equal(HttpStatusCode.Forbidden, (await _client.SendJsonAsync(HttpMethod.Post, $"/api/v1/equipment/repairs/{id}/accept", technician, new { rating = 5 })).Status);
        var waiting = await OkAsync(HttpMethod.Get, "/api/v1/equipment/repairs?view=AwaitingAcceptance", head);
        Assert.Equal([id], waiting.GetProperty("items").EnumerateArray().Select(i => i.GetProperty("id").GetString()));
        var accepted = await OkAsync(HttpMethod.Post, $"/api/v1/equipment/repairs/{id}/accept", head, new { rating = 5, feedback = "Tốt" });
        Assert.Equal(("Accepted", 5), (accepted.GetProperty("status").GetString(), accepted.GetProperty("rating").GetInt32()));
        Assert.Equal(
            ["Reported", "Received", "Paused", "Started", "Completed", "Accepted"],
            accepted.GetProperty("entries").EnumerateArray().Select(e => e.GetProperty("kind").GetString()));

        // Lịch tính hạn (Phòng CNTT); dashboard.
        var departments = await OkAsync(HttpMethod.Get, "/api/v1/departments", it);
        var kkb = departments.EnumerateArray().Single(d => d.GetProperty("code").GetString() == "KKB").GetProperty("id").GetString();
        Assert.Equal([kkb], (await OkAsync(HttpMethod.Put, "/api/v1/equipment/critical-departments", it, new { departmentIds = new[] { kkb } }))
            .EnumerateArray().Select(d => d.GetString()));
        Assert.Equal(HttpStatusCode.Forbidden, (await _client.SendJsonAsync(HttpMethod.Put, "/api/v1/equipment/critical-departments", nurse, new { departmentIds = Array.Empty<string>() })).Status);
        var holidays = await OkAsync(HttpMethod.Post, "/api/v1/equipment/holidays", it, new { from = "2027-01-01", name = "Tết Dương lịch (giả lập)" });
        Assert.Equal("2027-01-01", holidays[0].GetProperty("date").GetString());
        Assert.Empty((await OkAsync(HttpMethod.Delete, "/api/v1/equipment/holidays/2027-01-01", it)).EnumerateArray());
        var summary = await OkAsync(HttpMethod.Get, "/api/v1/equipment/repairs/summary", it);
        Assert.Equal((1, 1), (summary.GetProperty("reported").GetInt32(), summary.GetProperty("completed").GetInt32()));

        // Phiếu, nhật ký phiếu, lý lịch thiết bị nằm trong CSDL; thao tác trên phiếu có trong nhật ký hệ thống.
        await using var connection = new SqlConnection(_factory.ConnectionString);
        await connection.OpenAsync();
        await using var command = connection.CreateCommand();
        command.CommandText =
            "SELECT (SELECT COUNT(*) FROM dbo.EquipmentRepairEntries WHERE TicketId = @id), " +
            "(SELECT COUNT(*) FROM dbo.EquipmentAssetEvents WHERE ReferenceId = @id), " +
            "(SELECT COUNT(*) FROM dbo.AuditLogs WHERE EntityType = 'RepairTicket' AND EntityId = @id)";
        command.Parameters.AddWithValue("@id", Guid.Parse(id!));
        await using var reader = await command.ExecuteReaderAsync();
        Assert.True(await reader.ReadAsync());
        Assert.Equal((6, 4), (reader.GetInt32(0), reader.GetInt32(1)));
        Assert.True(reader.GetInt32(2) >= 1, string.Create(CultureInfo.InvariantCulture, $"audit rows: {reader.GetInt32(2)}"));
    }
}
