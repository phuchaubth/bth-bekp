using System.Net;
using System.Text.Json;
using Consent.Api.IntegrationTests.Infrastructure;
using Microsoft.Data.SqlClient;

namespace Consent.Api.IntegrationTests;

/// <summary>
/// Điều chuyển thiết bị CNTT (quyết định 70, phần 70d) qua API với SQL Server thật: trưởng khoa Nội lập phiếu cho hai thiết bị của khoa,
/// ngưỡng lãnh đạo hạ xuống nên cần thêm lãnh đạo; tài sản đã trong phiếu không lập phiếu khác được; người lập không tự duyệt; Phòng
/// CNTT, lãnh đạo duyệt; kỹ thuật viên bàn giao: tài sản sang khoa Khám bệnh, ghi lý lịch; chỉ mục lọc chặn một tài sản trong hai
/// phiếu. Dữ liệu giả lập.
/// </summary>
[Collection(SqlServerCollection.Name)]
public sealed class EquipmentTransferApiTests(SqlServerFixture sql) : IAsyncLifetime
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
    public async Task HeadTransfersWardAssets_ItAndDirectorApprove_TechnicianHandsOver()
    {
        var head = (await _client.LoginAsync("truongkhoa.demo", TestSettings.DemoPassword)).AccessToken!;
        var it = (await _client.LoginAsync("cntt.demo", TestSettings.DemoPassword)).AccessToken!;
        var technician = (await _client.LoginAsync("kythuat.demo", TestSettings.DemoPassword)).AccessToken!;
        var director = (await _client.LoginAsync("lanhdao.demo", TestSettings.DemoPassword)).AccessToken!;
        var nurse = (await _client.LoginAsync("dieuduong.demo", TestSettings.DemoPassword)).AccessToken!;

        // Hạ ngưỡng xuống 20 triệu: hai thiết bị 22 triệu cần thêm lãnh đạo duyệt.
        var settings = await OkAsync(HttpMethod.Put, "/api/v1/equipment/settings", it, new { transferDirectorThreshold = 20_000_000 });
        Assert.Equal(20_000_000m, settings.GetProperty("values").GetProperty("transferDirectorThreshold").GetDecimal());
        var pc = await AssetIdAsync("DEMO-PC-02", it);
        var printer = await AssetIdAsync("DEMO-MIN-01", it);
        var departments = await OkAsync(HttpMethod.Get, "/api/v1/departments", it);
        var kkb = departments.EnumerateArray().Single(d => d.GetProperty("code").GetString() == "KKB").GetProperty("id").GetString();

        var created = await OkAsync(HttpMethod.Post, "/api/v1/equipment/transfers", head, new
        {
            assetIds = new[] { pc, printer },
            toDepartmentId = kkb,
            toLocation = "Quầy tiếp đón 2",
            receiverName = "Nhân viên tiếp đón (giả lập)",
            reason = "Bổ sung máy cho quầy tiếp đón (giả lập)",
            expectedDate = "2026-12-05",
        });
        var id = created.GetProperty("id").GetString();
        Assert.Matches("^DC-[0-9]{4}-000001$", created.GetProperty("number").GetString());
        Assert.Equal(("PendingIt", 22_000_000m, true), (created.GetProperty("status").GetString(), created.GetProperty("totalCost").GetDecimal(), created.GetProperty("needsDirector").GetBoolean()));
        Assert.Equal(["It", "Director"], created.GetProperty("steps").EnumerateArray().Select(s => s.GetProperty("step").GetString()));

        // Thiết bị đã trong phiếu còn hiệu lực: không lập phiếu khác (BR-DC-01). Người lập không tự duyệt.
        var busy = await _client.SendJsonAsync(HttpMethod.Post, "/api/v1/equipment/transfers", it, new { assetIds = new[] { pc }, toWarehouse = true, reason = "Thu hồi (giả lập)" });
        Assert.Equal(HttpStatusCode.UnprocessableEntity, busy.Status);
        Assert.Equal(HttpStatusCode.Forbidden, (await _client.SendJsonAsync(HttpMethod.Post, $"/api/v1/equipment/transfers/{id}/approve", head, new { })).Status);
        Assert.Equal(HttpStatusCode.OK, (await _client.SendJsonAsync(HttpMethod.Get, $"/api/v1/equipment/transfers/{id}", nurse)).Status);

        var itApproved = await OkAsync(HttpMethod.Post, $"/api/v1/equipment/transfers/{id}/approve", it, new { comment = "Đồng ý (giả lập)" });
        Assert.Equal("PendingDirector", itApproved.GetProperty("status").GetString());
        var mine = await OkAsync(HttpMethod.Get, "/api/v1/equipment/transfers?view=Mine", director);
        Assert.Equal(id, Assert.Single(mine.GetProperty("items").EnumerateArray()).GetProperty("id").GetString());
        Assert.Equal(1, (await OkAsync(HttpMethod.Get, "/api/v1/equipment/transfers/counts", director)).GetProperty("mine").GetInt32());
        var approved = await OkAsync(HttpMethod.Post, $"/api/v1/equipment/transfers/{id}/approve", director, new { });
        Assert.Equal("Approved", approved.GetProperty("status").GetString());

        var done = await OkAsync(HttpMethod.Post, $"/api/v1/equipment/transfers/{id}/complete", technician, new
        {
            items = new[] { new { assetId = pc, condition = "Tốt, đủ chuột phím" } },
            note = "Giao tại quầy (giả lập)",
        });
        Assert.Equal(("Completed", "Kỹ thuật viên CNTT Demo"), (done.GetProperty("status").GetString(), done.GetProperty("completedByName").GetString()));
        var asset = await OkAsync(HttpMethod.Get, $"/api/v1/equipment/assets/{pc}", it);
        Assert.Equal((kkb, "Quầy tiếp đón 2", "Nhân viên tiếp đón (giả lập)"), (asset.GetProperty("departmentId").GetString(), asset.GetProperty("location").GetString(), asset.GetProperty("assignedTo").GetString()));
        Assert.Contains(asset.GetProperty("events").EnumerateArray(), e => e.GetProperty("kind").GetString() == "Transfer" && e.GetProperty("referenceId").GetString() == id);
        var closed = await OkAsync(HttpMethod.Get, "/api/v1/equipment/transfers?view=Closed&search=DEMO-MIN", it);
        Assert.Equal(1, closed.GetProperty("totalCount").GetInt32());

        await using var connection = new SqlConnection(_factory.ConnectionString);
        await connection.OpenAsync();
        await using var command = connection.CreateCommand();
        command.CommandText =
            "SELECT (SELECT COUNT(*) FROM dbo.EquipmentAssetEvents WHERE ReferenceId = @id AND Kind = 'Transfer'), " +
            "(SELECT COUNT(*) FROM dbo.EquipmentTransferItems WHERE TransferId = @id AND Active = 1), " +
            "(SELECT COUNT(*) FROM sys.indexes WHERE name = 'IX_EquipmentTransferItems_AssetId_Active' AND is_unique = 1 AND has_filter = 1)";
        command.Parameters.AddWithValue("@id", Guid.Parse(id!));
        await using var reader = await command.ExecuteReaderAsync();
        Assert.True(await reader.ReadAsync());
        Assert.Equal((2, 0, 1), (reader.GetInt32(0), reader.GetInt32(1), reader.GetInt32(2)));
    }
}
