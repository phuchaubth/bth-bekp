using System.Net;
using System.Text.Json;
using Consent.Api.IntegrationTests.Infrastructure;
using Microsoft.Data.SqlClient;

namespace Consent.Api.IntegrationTests;

/// <summary>
/// Thanh lý thiết bị CNTT (quyết định 70, phần 70d; QĐ-03) qua API với SQL Server thật: Phòng CNTT lập hồ sơ cho máy tính trạm và máy in
/// khoa Nội (tài sản Chờ thanh lý), khoa không xem được; ghi giảm bị chặn khi chưa ghi nhận tháo ổ của máy tính; kỹ thuật viên ghi nhận
/// tháo ổ; lãnh đạo duyệt theo quyết định; Phòng CNTT ghi giảm (tài sản Đã thanh lý, lý lịch ghi thanh lý); ổ thu hồi còn lưu kho. Dữ liệu
/// giả lập.
/// </summary>
[Collection(SqlServerCollection.Name)]
public sealed class EquipmentDisposalApiTests(SqlServerFixture sql) : IAsyncLifetime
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

    private async Task<JsonElement> OkAsync(HttpMethod method, string path, string token, object? body = null)
    {
        var (status, json) = await _client.SendJsonAsync(method, path, token, body);
        Assert.True(status == HttpStatusCode.OK, $"{method} {path}: {(int)status} {json}");
        return json;
    }

    private async Task<string> AssetIdAsync(string code, string token)
    {
        var page = await OkAsync(HttpMethod.Get, $"/api/v1/equipment/assets?search={code}", token);
        return page.GetProperty("items").EnumerateArray().Single(a => a.GetProperty("code").GetString() == code).GetProperty("id").GetString()!;
    }

    [Fact]
    public async Task ItProposes_TechnicianRecordsDisk_DirectorApproves_ItWritesOff()
    {
        var it = (await _client.LoginAsync("cntt.demo", TestSettings.DemoPassword)).AccessToken!;
        var technician = (await _client.LoginAsync("kythuat.demo", TestSettings.DemoPassword)).AccessToken!;
        var director = (await _client.LoginAsync("lanhdao.demo", TestSettings.DemoPassword)).AccessToken!;
        var nurse = (await _client.LoginAsync("dieuduong.demo", TestSettings.DemoPassword)).AccessToken!;
        var pc = await AssetIdAsync("DEMO-PC-02", it);
        var printer = await AssetIdAsync("DEMO-MIN-01", it);

        Assert.Equal(HttpStatusCode.Forbidden, (await _client.SendJsonAsync(HttpMethod.Post, "/api/v1/equipment/disposals", technician, new { assetIds = new[] { pc }, reason = "x" })).Status);
        var created = await OkAsync(HttpMethod.Post, "/api/v1/equipment/disposals", it, new { assetIds = new[] { pc, printer }, reason = "Hỏng nặng, hết khấu hao (giả lập)" });
        var id = created.GetProperty("id").GetString();
        Assert.Matches("^TL-[0-9]{4}-000001$", created.GetProperty("number").GetString());
        Assert.Equal(("PendingApproval", 22_000_000m, 1), (created.GetProperty("status").GetString(), created.GetProperty("totalCost").GetDecimal(), created.GetProperty("missingDisks").GetInt32()));
        Assert.Equal("PendingDisposal", (await OkAsync(HttpMethod.Get, $"/api/v1/equipment/assets/{pc}", it)).GetProperty("status").GetString());
        Assert.Equal(HttpStatusCode.Forbidden, (await _client.SendJsonAsync(HttpMethod.Get, $"/api/v1/equipment/disposals/{id}", nurse)).Status);

        // Tài sản chờ thanh lý không điều chuyển được.
        var transfer = await _client.SendJsonAsync(HttpMethod.Post, "/api/v1/equipment/transfers", it, new { assetIds = new[] { pc }, toWarehouse = true, reason = "Thu hồi (giả lập)" });
        Assert.Equal(HttpStatusCode.UnprocessableEntity, transfer.Status);

        Assert.Equal(HttpStatusCode.Forbidden, (await _client.SendJsonAsync(HttpMethod.Post, $"/api/v1/equipment/disposals/{id}/approve", it, new { decisionNumber = "12/QĐ-BV", decisionDate = "2026-12-05" })).Status);
        await OkAsync(HttpMethod.Post, $"/api/v1/equipment/disposals/{id}/approve", director, new { decisionNumber = "12/QĐ-BV", decisionDate = "2026-12-05" });
        var blocked = await _client.SendJsonAsync(HttpMethod.Post, $"/api/v1/equipment/disposals/{id}/complete", it, new { method = "Destruction", disposedOn = "2026-12-10" });
        Assert.Equal(HttpStatusCode.UnprocessableEntity, blocked.Status);
        Assert.Contains("DEMO-PC-02", blocked.Body.GetProperty("title").GetString(), StringComparison.Ordinal);

        await OkAsync(HttpMethod.Post, $"/api/v1/equipment/disposals/{id}/disks/{pc}", technician, new
        {
            serial = "WD-0002 (giả lập)",
            removedBy = "Kỹ thuật viên CNTT Demo",
            removedOn = "2026-12-08",
            handling = "Stored",
        });
        var done = await OkAsync(HttpMethod.Post, $"/api/v1/equipment/disposals/{id}/complete", it, new
        {
            method = "Destruction",
            disposedOn = "2026-12-10",
            recipient = "Đơn vị tiêu hủy (giả lập)",
        });
        Assert.Equal("Completed", done.GetProperty("status").GetString());
        Assert.Equal("Disposed", (await OkAsync(HttpMethod.Get, $"/api/v1/equipment/assets/{printer}", it)).GetProperty("status").GetString());
        var disks = await OkAsync(HttpMethod.Get, "/api/v1/equipment/disposals/disks?stored=true", it);
        Assert.Equal("WD-0002 (giả lập)", Assert.Single(disks.EnumerateArray()).GetProperty("serial").GetString());

        await using var connection = new SqlConnection(_factory.ConnectionString);
        await connection.OpenAsync();
        await using var command = connection.CreateCommand();
        command.CommandText =
            "SELECT (SELECT COUNT(*) FROM dbo.EquipmentAssetEvents WHERE ReferenceId = @id AND Kind = 'Disposal'), " +
            "(SELECT COUNT(*) FROM dbo.EquipmentAssets WHERE Status = 'Disposed'), " +
            "(SELECT COUNT(*) FROM dbo.EquipmentDisposalEntries WHERE DisposalId = @id)";
        command.Parameters.AddWithValue("@id", Guid.Parse(id!));
        await using var reader = await command.ExecuteReaderAsync();
        Assert.True(await reader.ReadAsync());
        Assert.Equal((4, 2, 4), (reader.GetInt32(0), reader.GetInt32(1), reader.GetInt32(2)));
    }
}
