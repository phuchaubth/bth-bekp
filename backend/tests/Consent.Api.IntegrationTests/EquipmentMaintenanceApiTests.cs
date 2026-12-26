using System.Globalization;
using System.Net;
using System.Text.Json;
using System.Text.RegularExpressions;
using Consent.Api.IntegrationTests.Infrastructure;
using Microsoft.Data.SqlClient;

namespace Consent.Api.IntegrationTests;

/// <summary>
/// Bảo trì định kỳ thiết bị CNTT (quyết định 70, phần 70c) qua API với SQL Server thật: Phòng CNTT lập kế hoạch, nhiều người mở danh
/// sách cùng lúc vẫn chỉ một phiếu mỗi thiết bị (chỉ mục duy nhất), số phiếu từ sequence, khoa chỉ thấy phiếu của khoa mình, kỹ thuật
/// viên hoàn thành (mục không đạt lập phiếu sửa chữa) hoặc bỏ qua kỳ, số liệu. Dữ liệu demo giả lập.
/// </summary>
[Collection(SqlServerCollection.Name)]
public sealed partial class EquipmentMaintenanceApiTests(SqlServerFixture sql) : IAsyncLifetime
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

    [GeneratedRegex(@"^BT-\d{4}-\d{6}$")]
    private static partial Regex OrderNumber();

    [GeneratedRegex(@"^SC-\d{4}-\d{6}$")]
    private static partial Regex TicketNumber();

    /// <summary>Ngày theo giờ bệnh viện (UTC+7), như máy chủ tính.</summary>
    private static string Day(int offset) =>
        DateOnly.FromDateTime(DateTime.UtcNow.AddHours(7)).AddDays(offset).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

    private async Task<JsonElement> OkAsync(HttpMethod method, string path, string token, object? body = null)
    {
        var (status, json) = await _client.SendJsonAsync(method, path, token, body);
        Assert.True(status == HttpStatusCode.OK, $"{method} {path}: {(int)status} {json}");
        return json;
    }

    private static string[] Codes(JsonElement page) =>
        [.. page.GetProperty("items").EnumerateArray().Select(i => i.GetProperty("assetCode").GetString()!).Order(StringComparer.Ordinal)];

    [Fact]
    public async Task ItPlans_OrdersGenerateOncePerDevice_WardsSeeTheirOwn_FailedItemOpensRepair()
    {
        var it = (await _client.LoginAsync("cntt.demo", TestSettings.DemoPassword)).AccessToken!;
        var technician = (await _client.LoginAsync("kythuat.demo", TestSettings.DemoPassword)).AccessToken!;
        var nurse = (await _client.LoginAsync("dieuduong.demo", TestSettings.DemoPassword)).AccessToken!;
        var reception = (await _client.LoginAsync("tiepdon.demo", TestSettings.DemoPassword)).AccessToken!;

        // Phòng CNTT lập kế hoạch vệ sinh máy tính hằng tháng, kỳ đầu sau 3 ngày (trong khoảng sinh trước 7 ngày).
        var types = await OkAsync(HttpMethod.Get, "/api/v1/equipment/types", it);
        var pcType = types.EnumerateArray().Single(t => t.GetProperty("code").GetString() == "PC").GetProperty("id").GetString();
        // Máy tính trong kho không có phiếu bảo trì: kế hoạch chỉ áp dụng thiết bị đang sử dụng.
        await OkAsync(HttpMethod.Post, "/api/v1/equipment/assets", it, new { name = "Máy tính dự phòng trong kho (giả lập)", typeId = pcType, status = "InStock" });
        var request = new
        {
            name = "Vệ sinh máy tính hằng tháng (giả lập)",
            typeId = pcType,
            intervalMonths = 1,
            startDate = Day(3),
            leadDays = 7,
            items = new[] { "Vệ sinh bụi, quạt", "Quét virus" },
        };
        Assert.Equal(HttpStatusCode.Forbidden, (await _client.SendJsonAsync(HttpMethod.Post, "/api/v1/equipment/maintenance-plans", nurse, request)).Status);
        var plan = await OkAsync(HttpMethod.Post, "/api/v1/equipment/maintenance-plans", it, request);
        Assert.Equal(2, plan.GetProperty("assetCount").GetInt32());

        // Nhiều người mở danh sách cùng lúc: mỗi máy tính đang dùng một phiếu, không trùng.
        var opened = await Task.WhenAll(Enumerable.Range(0, 4).Select(_ =>
            _client.SendJsonAsync(HttpMethod.Get, "/api/v1/equipment/maintenance", technician)));
        Assert.All(opened, o => Assert.Equal(HttpStatusCode.OK, o.Status));
        var all = await OkAsync(HttpMethod.Get, "/api/v1/equipment/maintenance", technician);
        Assert.Equal(["DEMO-PC-01", "DEMO-PC-02"], Codes(all));
        Assert.All(all.GetProperty("items").EnumerateArray(), i =>
        {
            Assert.Matches(OrderNumber(), i.GetProperty("number").GetString());
            Assert.Equal(Day(3), i.GetProperty("dueDate").GetString());
        });

        // Khoa Nội thấy phiếu máy của khoa Nội, tiếp đón thấy máy quầy tiếp đón; khoa không làm phiếu.
        Assert.Equal(["DEMO-PC-02"], Codes(await OkAsync(HttpMethod.Get, "/api/v1/equipment/maintenance", nurse)));
        Assert.Equal(["DEMO-PC-01"], Codes(await OkAsync(HttpMethod.Get, "/api/v1/equipment/maintenance", reception)));
        var items = all.GetProperty("items").EnumerateArray().ToList();
        var wardOrder = items.Single(i => i.GetProperty("assetCode").GetString() == "DEMO-PC-02").GetProperty("id").GetString();
        var receptionOrder = items.Single(i => i.GetProperty("assetCode").GetString() == "DEMO-PC-01").GetProperty("id").GetString();
        Assert.Equal(HttpStatusCode.Forbidden, (await _client.SendJsonAsync(HttpMethod.Get, $"/api/v1/equipment/maintenance/{receptionOrder}", nurse)).Status);
        Assert.Equal(HttpStatusCode.Forbidden, (await _client.SendJsonAsync(HttpMethod.Post, $"/api/v1/equipment/maintenance/{wardOrder}/skip", nurse, new { reason = "Không" })).Status);

        // Thiếu kết quả một mục: báo lỗi; đủ thì hoàn thành, mục không đạt lập phiếu sửa chữa, thiết bị chuyển Đang sửa chữa.
        var missing = await _client.SendJsonAsync(HttpMethod.Post, $"/api/v1/equipment/maintenance/{wardOrder}/complete", technician, new
        {
            items = new object[] { new { result = "Pass" } },
        });
        Assert.Equal(HttpStatusCode.BadRequest, missing.Status);
        var done = await OkAsync(HttpMethod.Post, $"/api/v1/equipment/maintenance/{wardOrder}/complete", technician, new
        {
            items = new object[] { new { result = "Pass" }, new { result = "Fail", note = "Có mã độc (giả lập)" } },
            laborHours = 0.5,
            createRepair = true,
        });
        Assert.Equal(("Done", true), (done.GetProperty("status").GetString(), done.GetProperty("onTime").GetBoolean()));
        Assert.Matches(TicketNumber(), done.GetProperty("repairTicketNumber").GetString());
        var assetId = done.GetProperty("assetId").GetString();
        Assert.Equal("UnderRepair", (await OkAsync(HttpMethod.Get, $"/api/v1/equipment/assets/{assetId}", nurse)).GetProperty("status").GetString());
        var repair = await OkAsync(HttpMethod.Get, $"/api/v1/equipment/repairs/{done.GetProperty("repairTicketId").GetString()}", nurse);
        Assert.Contains("Quét virus (Có mã độc (giả lập))", repair.GetProperty("description").GetString(), StringComparison.Ordinal);

        var skipped = await OkAsync(HttpMethod.Post, $"/api/v1/equipment/maintenance/{receptionOrder}/skip", technician, new { reason = "Quầy đóng cửa sửa chữa (giả lập)" });
        Assert.Equal("Skipped", skipped.GetProperty("status").GetString());

        // Kỳ đã làm, đã bỏ qua không sinh lại; kỳ sau chưa tới khoảng sinh trước.
        Assert.Equal(0, (await OkAsync(HttpMethod.Get, "/api/v1/equipment/maintenance", technician)).GetProperty("totalCount").GetInt32());
        var summary = await OkAsync(HttpMethod.Get, "/api/v1/equipment/maintenance/summary", it);
        Assert.Equal(
            (0, 1, 1, 1),
            (summary.GetProperty("open").GetInt32(), summary.GetProperty("done").GetInt32(), summary.GetProperty("skipped").GetInt32(),
                summary.GetProperty("failedItems").GetInt32()));

        // Kết quả từng mục, lý lịch thiết bị nằm trong CSDL.
        await using var connection = new SqlConnection(_factory.ConnectionString);
        await connection.OpenAsync();
        await using var command = connection.CreateCommand();
        command.CommandText =
            "SELECT (SELECT COUNT(*) FROM dbo.EquipmentMaintenanceOrderItems WHERE OrderId = @id AND Result IS NOT NULL), " +
            "(SELECT COUNT(*) FROM dbo.EquipmentAssetEvents WHERE ReferenceId = @id AND Kind = 'Maintenance'), " +
            "(SELECT COUNT(*) FROM dbo.EquipmentMaintenanceOrders)";
        command.Parameters.AddWithValue("@id", Guid.Parse(wardOrder!));
        await using var reader = await command.ExecuteReaderAsync();
        Assert.True(await reader.ReadAsync());
        Assert.Equal((2, 1, 2), (reader.GetInt32(0), reader.GetInt32(1), reader.GetInt32(2)));
    }
}
