using System.Globalization;
using System.Net;
using System.Text.Json;
using Consent.Api.IntegrationTests.Infrastructure;

namespace Consent.Api.IntegrationTests;

/// <summary>
/// Dashboard trang thiết bị (quyết định 75) qua API với SQL Server thật: số thiết bị khớp danh sách tài sản theo từng trạng thái, lọc
/// nhóm CNTT / Y tế, khoa chỉ thấy thiết bị của khoa mình, phiếu sửa chữa đang mở và theo tháng, lịch kiểm định cần xử lý; tài khoản
/// không có quyền phân hệ trang thiết bị bị từ chối. Dữ liệu demo giả lập.
/// </summary>
[Collection(SqlServerCollection.Name)]
public sealed class EquipmentDashboardApiTests(SqlServerFixture sql) : IAsyncLifetime
{
    private static readonly string[] Statuses = ["InUse", "InStock", "Broken", "UnderRepair", "PendingDisposal"];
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

    /// <summary>Ngày theo giờ bệnh viện (UTC+7), như máy chủ tính.</summary>
    private static string Day(int offset) =>
        DateOnly.FromDateTime(DateTime.UtcNow.AddHours(7)).AddDays(offset).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

    /// <summary>Số tài sản theo từng trạng thái (trừ đã thanh lý) từ danh sách tài sản của người xem.</summary>
    private async Task<int[]> StatusCountsAsync(string token, string group = "")
    {
        var counts = new List<int>();
        foreach (var status in Statuses)
        {
            var (_, page) = await _client.SendJsonAsync(HttpMethod.Get, $"/api/v1/equipment/assets?pageSize=1&status={status}{group}", token);
            counts.Add(page.GetProperty("totalCount").GetInt32());
        }

        return [.. counts];
    }

    private async Task<JsonElement> DashboardAsync(string token, string query = "")
    {
        var (status, body) = await _client.SendJsonAsync(HttpMethod.Get, $"/api/v1/equipment/dashboard{query}", token);
        Assert.True(status == HttpStatusCode.OK, body.ToString());
        return body;
    }

    private static int[] Counts(JsonElement dashboard, string property) =>
        [.. dashboard.GetProperty(property).EnumerateArray().Select(c => c.GetProperty("count").GetInt32())];

    [Fact]
    public async Task Dashboard_MatchesAssetLists_FiltersGroup_DepartmentSeesOwn_RepairsAndInspections_OthersForbidden()
    {
        var it = (await _client.LoginAsync("cntt.demo", TestSettings.DemoPassword)).AccessToken!;
        var nurse = (await _client.LoginAsync("dieuduong.demo", TestSettings.DemoPassword)).AccessToken!;
        var auditor = (await _client.LoginAsync("kiemtra.demo", TestSettings.DemoPassword)).AccessToken!;
        Assert.Equal(HttpStatusCode.Forbidden, (await _client.SendJsonAsync(HttpMethod.Get, "/api/v1/equipment/dashboard", auditor)).Status);

        // Thiết bị y tế: máy thở (loại cần kiểm định, hiệu chuẩn) ở khoa Nội, lịch kiểm định đã hết hạn 3 ngày, chưa lập lịch hiệu
        // chuẩn (quyết định 82); khoa báo hỏng.
        var (_, type) = await _client.SendJsonAsync(HttpMethod.Post, "/api/v1/equipment/types", it,
            new { code = "MTH", name = "Máy thở", hasStorage = false, lifespanYears = 10, group = "Medical", inspectionKinds = new[] { "Verification", "Calibration" } });
        var (_, departments) = await _client.SendJsonAsync(HttpMethod.Get, "/api/v1/departments", it);
        var ward = departments.EnumerateArray().Single(d => d.GetProperty("code").GetString() == "NOI");
        var (assetStatus, ventilator) = await _client.SendJsonAsync(HttpMethod.Post, "/api/v1/equipment/assets", it, new
        {
            code = "MTH-NOI-01",
            name = "Máy thở hồi sức 01 (giả lập)",
            typeId = type.GetProperty("id").GetString(),
            departmentId = ward.GetProperty("id").GetString(),
            status = "InUse",
            cost = 450_000_000,
        });
        Assert.True(assetStatus == HttpStatusCode.OK, ventilator.ToString());
        var ventilatorId = ventilator.GetProperty("id").GetString();
        Assert.Equal(HttpStatusCode.OK, (await _client.SendJsonAsync(HttpMethod.Post, "/api/v1/equipment/inspections", it,
            new { assetIds = new[] { ventilatorId }, kind = "Verification", intervalMonths = 12, dueDate = Day(-3) })).Status);
        var (reportStatus, ticket) = await _client.SendJsonAsync(HttpMethod.Post, "/api/v1/equipment/repairs", nurse,
            new { assetId = ventilatorId, description = "Báo động áp lực liên tục (giả lập)", priority = "High" });
        Assert.True(reportStatus == HttpStatusCode.OK, ticket.ToString());

        // Phòng quản lý: số theo trạng thái khớp danh sách tài sản; nhóm CNTT + Y tế bằng tổng.
        var all = await DashboardAsync(it);
        var statusCounts = await StatusCountsAsync(it);
        Assert.Equal(statusCounts, Counts(all, "byStatus"));
        Assert.Equal(statusCounts.Sum(), all.GetProperty("assets").GetInt32());
        // Ba nhóm theo thứ tự CNTT, Y tế, HCQT (quyết định 76); nhóm chưa có thiết bị vẫn có dòng, số 0.
        Assert.Equal([(await StatusCountsAsync(it, "&group=It")).Sum(), 1, 0], Counts(all, "byGroup"));
        Assert.Equal(JsonValueKind.Null, all.GetProperty("group").ValueKind);
        var months = all.GetProperty("repairsByMonth");
        Assert.Equal(12, months.GetArrayLength());
        Assert.Equal(DateTime.UtcNow.AddHours(7).ToString("yyyy-MM", CultureInfo.InvariantCulture), months[11].GetProperty("month").GetString());
        Assert.True(months[11].GetProperty("reported").GetInt32() >= 1);
        Assert.True(all.GetProperty("repairsOpen").GetInt32() >= 1);

        var medical = await DashboardAsync(it, "?group=Medical");
        Assert.Equal(("Medical", 1, 450_000_000m), (medical.GetProperty("group").GetString(), medical.GetProperty("assets").GetInt32(), medical.GetProperty("totalCost").GetDecimal()));
        Assert.Equal(0, medical.GetProperty("byGroup").GetArrayLength());
        var byType = Assert.Single(medical.GetProperty("byType").EnumerateArray());
        Assert.Equal(("Máy thở", 1), (byType.GetProperty("label").GetString(), byType.GetProperty("count").GetInt32()));
        var inspections = medical.GetProperty("inspections");
        Assert.Equal((1, 0, 0, 1, 1), (inspections.GetProperty("overdue").GetInt32(), inspections.GetProperty("due").GetInt32(),
            inspections.GetProperty("dueSoon").GetInt32(), inspections.GetProperty("missing").GetInt32(), inspections.GetProperty("active").GetInt32()));
        var attention = Assert.Single(medical.GetProperty("inspectionAttention").EnumerateArray());
        Assert.Equal(("MTH-NOI-01", "Overdue", -3), (attention.GetProperty("assetCode").GetString(), attention.GetProperty("state").GetString(), attention.GetProperty("daysLeft").GetInt32()));
        Assert.Equal((1, 1), (medical.GetProperty("repairsOpen").GetInt32(), medical.GetProperty("repairsByMonth")[11].GetProperty("reported").GetInt32()));
        Assert.Equal(0, (await DashboardAsync(it, "?group=It")).GetProperty("inspectionAttention").GetArrayLength());

        // Khoa Nội: chỉ thiết bị của khoa mình.
        var wardDashboard = await DashboardAsync(nurse);
        Assert.Equal(await StatusCountsAsync(nurse), Counts(wardDashboard, "byStatus"));
        var place = Assert.Single(wardDashboard.GetProperty("byDepartment").EnumerateArray());
        Assert.Equal(ward.GetProperty("name").GetString(), place.GetProperty("label").GetString());
        Assert.Equal(1, (await DashboardAsync(nurse, "?group=Medical")).GetProperty("assets").GetInt32());
    }
}
