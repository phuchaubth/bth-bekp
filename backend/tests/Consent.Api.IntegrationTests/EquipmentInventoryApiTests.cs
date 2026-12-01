using System.Net;
using System.Text.Json;
using Consent.Api.IntegrationTests.Infrastructure;
using Microsoft.Data.SqlClient;

namespace Consent.Api.IntegrationTests;

/// <summary>
/// Kiểm kê thiết bị CNTT (quyết định 70, phần 70c) qua API với SQL Server thật: Phòng CNTT lập đợt toàn viện (chốt danh sách tài sản
/// demo), kỹ thuật viên quét tem, ghi sai vị trí, tài sản thừa chưa có hồ sơ, khóa sổ ghi lý lịch; khoa không vào được. Dữ liệu giả
/// lập.
/// </summary>
[Collection(SqlServerCollection.Name)]
public sealed class EquipmentInventoryApiTests(SqlServerFixture sql) : IAsyncLifetime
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

    [Fact]
    public async Task ItOpensWholeHospital_TechnicianScans_CloseRecordsLifecycle()
    {
        var it = (await _client.LoginAsync("cntt.demo", TestSettings.DemoPassword)).AccessToken!;
        var technician = (await _client.LoginAsync("kythuat.demo", TestSettings.DemoPassword)).AccessToken!;
        var nurse = (await _client.LoginAsync("dieuduong.demo", TestSettings.DemoPassword)).AccessToken!;

        Assert.Equal(HttpStatusCode.Forbidden, (await _client.SendJsonAsync(HttpMethod.Post, "/api/v1/equipment/inventories", technician, new { name = "Đợt" })).Status);
        var audit = await OkAsync(HttpMethod.Post, "/api/v1/equipment/inventories", it, new { name = "Kiểm kê cuối năm (giả lập)" });
        var id = audit.GetProperty("id").GetString();
        Assert.Equal("Toàn viện (mọi khoa và kho Phòng CNTT)", audit.GetProperty("scopeLabel").GetString());
        Assert.Equal(
            ["DEMO-LAP-01", "DEMO-MIN-01", "DEMO-PC-01", "DEMO-PC-02", "DEMO-SW-01", "DEMO-UPS-01"],
            audit.GetProperty("lines").EnumerateArray().Select(l => l.GetProperty("code").GetString()));
        Assert.Equal(6, audit.GetProperty("results").GetProperty("Pending").GetInt32());
        Assert.Equal(HttpStatusCode.Forbidden, (await _client.SendJsonAsync(HttpMethod.Get, $"/api/v1/equipment/inventories/{id}", nurse)).Status);

        // Quét tem máy trạm khoa Nội: thấy đúng nơi trên sổ. Máy in khoa Nội thấy ở khoa Khám bệnh: sai vị trí.
        var departments = await OkAsync(HttpMethod.Get, "/api/v1/departments", it);
        var kkb = departments.EnumerateArray().Single(d => d.GetProperty("code").GetString() == "KKB").GetProperty("id").GetString();
        var matched = await OkAsync(HttpMethod.Post, $"/api/v1/equipment/inventories/{id}/scan", technician, new { code = "demo-pc-02" });
        Assert.Equal(("Matched", false), (matched.GetProperty("line").GetProperty("result").GetString(), matched.GetProperty("again").GetBoolean()));
        var moved = await OkAsync(HttpMethod.Post, $"/api/v1/equipment/inventories/{id}/scan", technician, new
        {
            code = "DEMO-MIN-01",
            foundDepartmentId = kkb,
            condition = "Broken",
            needsRelabel = true,
        });
        Assert.Equal("WrongLocation", moved.GetProperty("line").GetProperty("result").GetString());
        var again = await OkAsync(HttpMethod.Post, $"/api/v1/equipment/inventories/{id}/scan", technician, new { code = "DEMO-PC-02" });
        Assert.True(again.GetProperty("again").GetBoolean());

        // Mã chưa có trong phần mềm: báo để ghi tài sản thừa chưa có hồ sơ.
        var unknown = await _client.SendJsonAsync(HttpMethod.Post, $"/api/v1/equipment/inventories/{id}/scan", technician, new { code = "KHONG-CO-01" });
        Assert.Equal(HttpStatusCode.NotFound, unknown.Status);
        var extra = await OkAsync(HttpMethod.Post, $"/api/v1/equipment/inventories/{id}/unknown", technician, new
        {
            code = "KHONG-CO-01",
            description = "Máy in cũ không có hồ sơ (giả lập)",
            foundInWarehouse = true,
            condition = "Unused",
        });
        Assert.Equal("Extra", extra.GetProperty("line").GetProperty("result").GetString());

        // Khóa sổ: chưa thấy là thiếu; lý lịch từng tài sản có hồ sơ ghi kết quả; không quét được nữa.
        var closed = await OkAsync(HttpMethod.Post, $"/api/v1/equipment/inventories/{id}/close", it);
        var results = closed.GetProperty("results");
        Assert.Equal(
            (1, 1, 4, 1, 1),
            (results.GetProperty("Matched").GetInt32(), results.GetProperty("WrongLocation").GetInt32(), results.GetProperty("Missing").GetInt32(),
                results.GetProperty("Extra").GetInt32(), closed.GetProperty("needsRelabel").GetInt32()));
        Assert.Equal(HttpStatusCode.UnprocessableEntity, (await _client.SendJsonAsync(HttpMethod.Post, $"/api/v1/equipment/inventories/{id}/scan", technician, new { code = "DEMO-PC-01" })).Status);
        var list = await OkAsync(HttpMethod.Get, "/api/v1/equipment/inventories", technician);
        var row = Assert.Single(list.EnumerateArray());
        Assert.Equal(("Closed", 6, 2, 1), (row.GetProperty("status").GetString(), row.GetProperty("listed").GetInt32(), row.GetProperty("found").GetInt32(), row.GetProperty("extra").GetInt32()));

        await using var connection = new SqlConnection(_factory.ConnectionString);
        await connection.OpenAsync();
        await using var command = connection.CreateCommand();
        command.CommandText =
            "SELECT (SELECT COUNT(*) FROM dbo.EquipmentAssetEvents WHERE ReferenceId = @id AND Kind = 'Inventory'), " +
            "(SELECT COUNT(*) FROM dbo.EquipmentInventoryLines WHERE AuditId = @id)";
        command.Parameters.AddWithValue("@id", Guid.Parse(id!));
        await using var reader = await command.ExecuteReaderAsync();
        Assert.True(await reader.ReadAsync());
        Assert.Equal((6, 7), (reader.GetInt32(0), reader.GetInt32(1)));
    }
}
