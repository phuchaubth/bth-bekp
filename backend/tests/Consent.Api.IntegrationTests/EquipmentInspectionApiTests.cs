using System.Globalization;
using System.Net;
using System.Text.Json;
using Consent.Api.IntegrationTests.Infrastructure;
using Microsoft.Data.SqlClient;

namespace Consent.Api.IntegrationTests;

/// <summary>
/// Kiểm định thiết bị (quyết định 74) qua API với SQL Server thật: phòng quản lý lập lịch cho nhiều thiết bị, khoa chỉ thấy lịch
/// của khoa mình, kỹ thuật viên ghi kết quả (đạt dời hạn, không đạt chuyển Hỏng), số liệu nhắc theo tham số số ngày nhắc trước, tạm
/// ngưng, không xóa lịch đã có kết quả, nhật ký hệ thống. Dữ liệu demo giả lập.
/// </summary>
[Collection(SqlServerCollection.Name)]
public sealed class EquipmentInspectionApiTests(SqlServerFixture sql) : IAsyncLifetime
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

    /// <summary>Ngày theo giờ bệnh viện (UTC+7), như máy chủ tính.</summary>
    private static string Day(int offset) =>
        DateOnly.FromDateTime(DateTime.UtcNow.AddHours(7)).AddDays(offset).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

    private static (int Overdue, int Failed, int DueSoon, int Active) Counts(JsonElement summary) =>
        (summary.GetProperty("overdue").GetInt32(), summary.GetProperty("failed").GetInt32(), summary.GetProperty("dueSoon").GetInt32(),
            summary.GetProperty("active").GetInt32());

    [Fact]
    public async Task ManagerSchedules_DepartmentSeesOwn_TechnicianRecords_RemindersFollowSettings()
    {
        var it = (await _client.LoginAsync("cntt.demo", TestSettings.DemoPassword)).AccessToken!;
        var technician = (await _client.LoginAsync("kythuat.demo", TestSettings.DemoPassword)).AccessToken!;
        var nurse = (await _client.LoginAsync("dieuduong.demo", TestSettings.DemoPassword)).AccessToken!;

        var (_, assets) = await _client.SendJsonAsync(HttpMethod.Get, "/api/v1/equipment/assets?pageSize=50", it);
        string IdOf(string code) => assets.GetProperty("items").EnumerateArray().Single(a => a.GetProperty("code").GetString() == code).GetProperty("id").GetString()!;
        var wardPc = IdOf("DEMO-PC-02");
        var receptionUps = IdOf("DEMO-UPS-01");

        // Khoa không lập lịch; phòng quản lý lập một lần cho hai thiết bị, hạn 10 ngày nữa (trong 30 ngày nhắc trước).
        var request = new { assetIds = new[] { wardPc, receptionUps }, kind = "Verification", intervalMonths = 12, dueDate = Day(10) };
        Assert.Equal(HttpStatusCode.Forbidden, (await _client.SendJsonAsync(HttpMethod.Post, "/api/v1/equipment/inspections", nurse, request)).Status);
        var (createStatus, created) = await _client.SendJsonAsync(HttpMethod.Post, "/api/v1/equipment/inspections", it, request);
        Assert.True(createStatus == HttpStatusCode.OK, created.ToString());
        Assert.Equal(2, created.GetProperty("created").GetInt32());
        var (duplicateStatus, duplicate) = await _client.SendJsonAsync(HttpMethod.Post, "/api/v1/equipment/inspections", it, request);
        Assert.Equal(HttpStatusCode.BadRequest, duplicateStatus);
        Assert.Contains("assetIds", duplicate.GetProperty("errors").EnumerateObject().Select(p => p.Name));

        var (_, summary) = await _client.SendJsonAsync(HttpMethod.Get, "/api/v1/equipment/inspections/summary", it);
        Assert.Equal((0, 0, 2, 2), Counts(summary));
        Assert.Equal(30, summary.GetProperty("warnDays").GetInt32());

        // Khoa Nội chỉ thấy lịch của thiết bị khoa mình.
        var (_, wardList) = await _client.SendJsonAsync(HttpMethod.Get, "/api/v1/equipment/inspections", nurse);
        var wardItem = Assert.Single(wardList.GetProperty("items").EnumerateArray());
        Assert.Equal(("DEMO-PC-02", "DueSoon", 10), (wardItem.GetProperty("assetCode").GetString(), wardItem.GetProperty("state").GetString(), wardItem.GetProperty("daysLeft").GetInt32()));
        Assert.Equal((0, 0, 1, 1), Counts((await _client.SendJsonAsync(HttpMethod.Get, "/api/v1/equipment/inspections/summary", nurse)).Body));
        Assert.Equal(HttpStatusCode.Forbidden, (await _client.SendJsonAsync(HttpMethod.Get, $"/api/v1/equipment/assets/{receptionUps}/inspections", nurse)).Status);

        // Kỹ thuật viên ghi đạt cho máy tính: hạn mới là ngày hiệu lực; khoa không ghi được.
        var scheduleId = wardItem.GetProperty("id").GetString();
        var pass = new { performedOn = Day(-1), result = "Pass", validUntil = Day(364), organization = "Trung tâm kiểm định (giả lập)", certificateNumber = "GCN-001" };
        Assert.Equal(HttpStatusCode.Forbidden, (await _client.SendJsonAsync(HttpMethod.Post, $"/api/v1/equipment/inspections/{scheduleId}/results", nurse, pass)).Status);
        var (recordStatus, recorded) = await _client.SendJsonAsync(HttpMethod.Post, $"/api/v1/equipment/inspections/{scheduleId}/results", technician, pass);
        Assert.True(recordStatus == HttpStatusCode.OK, recorded.ToString());
        var schedule = recorded.GetProperty("schedules")[0];
        Assert.Equal((Day(364), "Valid", "Pass"), (schedule.GetProperty("dueDate").GetString(), schedule.GetProperty("state").GetString(), schedule.GetProperty("lastResult").GetString()));
        Assert.Equal("GCN-001", recorded.GetProperty("records")[0].GetProperty("certificateNumber").GetString());
        var (badStatus, bad) = await _client.SendJsonAsync(HttpMethod.Post, $"/api/v1/equipment/inspections/{scheduleId}/results", technician,
            new { performedOn = Day(1), result = "Pass", validUntil = Day(365), organization = "Trung tâm (giả lập)" });
        Assert.Equal(HttpStatusCode.BadRequest, badStatus);
        Assert.Contains("performedOn", bad.GetProperty("errors").EnumerateObject().Select(p => p.Name));

        // Không đạt, chuyển Hỏng: bộ lưu điện quầy tiếp đón chuyển Hỏng, vào danh sách cần xử lý.
        var (_, upsInspections) = await _client.SendJsonAsync(HttpMethod.Get, $"/api/v1/equipment/assets/{receptionUps}/inspections", it);
        var upsSchedule = upsInspections.GetProperty("schedules")[0].GetProperty("id").GetString();
        var (failStatus, _) = await _client.SendJsonAsync(HttpMethod.Post, $"/api/v1/equipment/inspections/{upsSchedule}/results", technician,
            new { performedOn = Day(0), result = "Fail", organization = "Trung tâm kiểm định (giả lập)", markBroken = true });
        Assert.Equal(HttpStatusCode.OK, failStatus);
        var (_, ups) = await _client.SendJsonAsync(HttpMethod.Get, $"/api/v1/equipment/assets/{receptionUps}", it);
        Assert.Equal("Broken", ups.GetProperty("status").GetString());
        Assert.Equal("Inspection", ups.GetProperty("events")[0].GetProperty("kind").GetString());
        Assert.Equal((0, 1, 0, 2), Counts((await _client.SendJsonAsync(HttpMethod.Get, "/api/v1/equipment/inspections/summary", it)).Body));

        // Lịch đã có kết quả không xóa được; tạm ngưng thì hết nhắc.
        Assert.Equal(HttpStatusCode.UnprocessableEntity, (await _client.SendJsonAsync(HttpMethod.Delete, $"/api/v1/equipment/inspections/{upsSchedule}", it)).Status);
        var (pauseStatus, paused) = await _client.SendJsonAsync(HttpMethod.Put, $"/api/v1/equipment/inspections/{upsSchedule}", it,
            new { isActive = false, note = "Chờ thay bộ lưu điện mới" });
        Assert.Equal(HttpStatusCode.OK, pauseStatus);
        Assert.Equal("Paused", paused.GetProperty("schedules")[0].GetProperty("state").GetString());
        Assert.Equal((0, 0, 0, 1), Counts((await _client.SendJsonAsync(HttpMethod.Get, "/api/v1/equipment/inspections/summary", it)).Body));
        var (_, pausedList) = await _client.SendJsonAsync(HttpMethod.Get, "/api/v1/equipment/inspections?view=Paused", it);
        Assert.Equal("DEMO-UPS-01", Assert.Single(pausedList.GetProperty("items").EnumerateArray()).GetProperty("assetCode").GetString());

        // Tham số số ngày nhắc trước: lịch mới hạn 20 ngày nữa chỉ vào danh sách cần xử lý khi nhắc trước từ 20 ngày.
        var printer = IdOf("DEMO-MIN-01");
        Assert.Equal(HttpStatusCode.OK, (await _client.SendJsonAsync(HttpMethod.Post, "/api/v1/equipment/inspections", it,
            new { assetIds = new[] { printer }, kind = "Calibration", intervalMonths = 6, dueDate = Day(20) })).Status);
        Assert.Equal(1, Counts((await _client.SendJsonAsync(HttpMethod.Get, "/api/v1/equipment/inspections/summary", it)).Body).DueSoon);
        var (settingsStatus, _) = await _client.SendJsonAsync(HttpMethod.Put, "/api/v1/equipment/settings", it, new { inspectionWarnDays = 7 });
        Assert.Equal(HttpStatusCode.OK, settingsStatus);
        Assert.Equal((0, 0, 0, 2), Counts((await _client.SendJsonAsync(HttpMethod.Get, "/api/v1/equipment/inspections/summary", it)).Body));
        var (_, attention) = await _client.SendJsonAsync(HttpMethod.Get, "/api/v1/equipment/inspections", it);
        Assert.Equal(0, attention.GetProperty("totalCount").GetInt32());

        // Lịch, lần kiểm định nằm trong CSDL và có nhật ký hệ thống.
        await using var connection = new SqlConnection(_factory.ConnectionString);
        await connection.OpenAsync();
        await using var command = connection.CreateCommand();
        command.CommandText =
            "SELECT (SELECT COUNT(*) FROM dbo.EquipmentInspectionSchedules), (SELECT COUNT(*) FROM dbo.EquipmentInspectionRecords), " +
            "(SELECT COUNT(*) FROM dbo.AuditLogs WHERE EntityType = 'InspectionRecord')";
        await using var reader = await command.ExecuteReaderAsync();
        Assert.True(await reader.ReadAsync());
        Assert.Equal((3, 2), (reader.GetInt32(0), reader.GetInt32(1)));
        Assert.True(reader.GetInt32(2) >= 2, string.Create(CultureInfo.InvariantCulture, $"audit rows: {reader.GetInt32(2)}"));
    }

    [Fact]
    public async Task VehicleInsurance_ScheduleRenewWithoutResult_FailRejected_StoredKindAndCountedInReminders()
    {
        // Quyết định 77: bảo hiểm xe (bắt buộc, tự nguyện) là loại lịch mới, lưu tên loại trong cột Kind sẵn có (không migration).
        var it = (await _client.LoginAsync("cntt.demo", TestSettings.DemoPassword)).AccessToken!;
        var technician = (await _client.LoginAsync("kythuat.demo", TestSettings.DemoPassword)).AccessToken!;
        var (typeStatus, carType) = await _client.SendJsonAsync(HttpMethod.Post, "/api/v1/equipment/types", it,
            new { code = "OTO", name = "Xe ô tô", hasStorage = false, lifespanYears = 15, group = "Facility" });
        Assert.True(typeStatus == HttpStatusCode.OK, carType.ToString());
        var (assetStatus, car) = await _client.SendJsonAsync(HttpMethod.Post, "/api/v1/equipment/assets", it,
            new { code = "OTO-KHO-01", name = "Xe ô tô 7 chỗ (giả lập)", typeId = carType.GetProperty("id").GetString(), departmentId = (string?)null, status = "InStock" });
        Assert.True(assetStatus == HttpStatusCode.OK, car.ToString());
        var carId = car.GetProperty("id").GetString();

        var (createStatus, created) = await _client.SendJsonAsync(HttpMethod.Post, "/api/v1/equipment/inspections", it,
            new { assetIds = new[] { carId }, kind = "CompulsoryInsurance", intervalMonths = 12, dueDate = Day(10) });
        Assert.True(createStatus == HttpStatusCode.OK, created.ToString());
        var (_, voluntary) = await _client.SendJsonAsync(HttpMethod.Post, "/api/v1/equipment/inspections", it,
            new { assetIds = new[] { carId }, kind = "VoluntaryInsurance", intervalMonths = 12, dueDate = Day(-1) });
        Assert.Equal(1, voluntary.GetProperty("created").GetInt32());

        var (_, list) = await _client.SendJsonAsync(HttpMethod.Get, "/api/v1/equipment/inspections?kind=CompulsoryInsurance", it);
        var row = Assert.Single(list.GetProperty("items").EnumerateArray());
        Assert.Equal(("OTO-KHO-01", "DueSoon", "Facility"), (row.GetProperty("assetCode").GetString(), row.GetProperty("state").GetString(), row.GetProperty("group").GetString()));
        var (_, summary) = await _client.SendJsonAsync(HttpMethod.Get, "/api/v1/equipment/inspections/summary?group=Facility", it);
        Assert.Equal((1, 0, 1, 2), Counts(summary));

        // Ghi gia hạn không gửi kết quả; gửi Không đạt thì bị từ chối ở ô kết quả.
        var scheduleId = row.GetProperty("id").GetString();
        var (failStatus, fail) = await _client.SendJsonAsync(HttpMethod.Post, $"/api/v1/equipment/inspections/{scheduleId}/results", technician,
            new { performedOn = Day(0), result = "Fail", organization = "Công ty bảo hiểm (giả lập)" });
        Assert.Equal(HttpStatusCode.BadRequest, failStatus);
        Assert.Contains("result", fail.GetProperty("errors").EnumerateObject().Select(p => p.Name));
        var (renewStatus, renewed) = await _client.SendJsonAsync(HttpMethod.Post, $"/api/v1/equipment/inspections/{scheduleId}/results", technician,
            new { performedOn = Day(0), validUntil = Day(375), organization = "Công ty bảo hiểm (giả lập)", certificateNumber = "BH-0001" });
        Assert.True(renewStatus == HttpStatusCode.OK, renewed.ToString());
        var schedule = renewed.GetProperty("schedules").EnumerateArray().Single(s => s.GetProperty("kind").GetString() == "CompulsoryInsurance");
        Assert.Equal((Day(375), "Valid", "Pass"), (schedule.GetProperty("dueDate").GetString(), schedule.GetProperty("state").GetString(), schedule.GetProperty("lastResult").GetString()));

        await using var connection = new SqlConnection(_factory.ConnectionString);
        await connection.OpenAsync();
        await using var command = connection.CreateCommand();
        command.CommandText =
            "SELECT s.Kind FROM dbo.EquipmentInspectionSchedules s WHERE s.AssetId = @id ORDER BY s.Kind; " +
            "SELECT TOP (1) e.Description FROM dbo.EquipmentAssetEvents e WHERE e.AssetId = @id AND e.Kind = 'Inspection' ORDER BY e.AtUtc DESC";
        command.Parameters.AddWithValue("@id", Guid.Parse(carId!));
        await using var reader = await command.ExecuteReaderAsync();
        var kinds = new List<string>();
        while (await reader.ReadAsync())
        {
            kinds.Add(reader.GetString(0));
        }

        Assert.Equal(["CompulsoryInsurance", "VoluntaryInsurance"], kinds);
        Assert.True(await reader.NextResultAsync());
        Assert.True(await reader.ReadAsync());
        Assert.StartsWith("Bảo hiểm bắt buộc: cấp ngày", reader.GetString(0), StringComparison.Ordinal);
    }
}
