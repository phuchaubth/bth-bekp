using System.Globalization;
using System.Net;
using System.Text.Json;
using Consent.Api.IntegrationTests.Infrastructure;
using Microsoft.Data.SqlClient;

namespace Consent.Api.IntegrationTests;

/// <summary>
/// Kiểm định thiết bị (quyết định 74) qua API với SQL Server thật: chỉ lập lịch được khi loại thiết bị đã ghi cần lịch đó, thiết bị
/// chưa lập lịch cần theo dõi (quyết định 82); phòng quản lý lập lịch cho nhiều thiết bị, khoa chỉ thấy lịch của khoa mình, kỹ thuật
/// viên ghi kết quả (đạt dời hạn, không đạt chuyển Hỏng), số liệu nhắc theo tham số (gần hạn, đến hạn), tạm ngưng, không xóa lịch đã
/// có kết quả, nhật ký hệ thống. Dữ liệu demo giả lập.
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

    private static (int Overdue, int Due, int DueSoon, int Failed, int Missing, int Active) Counts(JsonElement summary) =>
        (summary.GetProperty("overdue").GetInt32(), summary.GetProperty("due").GetInt32(), summary.GetProperty("dueSoon").GetInt32(),
            summary.GetProperty("failed").GetInt32(), summary.GetProperty("missing").GetInt32(), summary.GetProperty("active").GetInt32());

    /// <summary>Ghi các lịch cần theo dõi của loại thiết bị (giữ mã, tên; trường khác không gửi thì giữ nguyên).</summary>
    private async Task MarkTypeAsync(string token, string code, params string[] kinds)
    {
        var (_, types) = await _client.SendJsonAsync(HttpMethod.Get, "/api/v1/equipment/types", token);
        var type = types.EnumerateArray().Single(t => t.GetProperty("code").GetString() == code);
        var (status, saved) = await _client.SendJsonAsync(HttpMethod.Put, $"/api/v1/equipment/types/{type.GetProperty("id").GetString()}", token,
            new { code, name = type.GetProperty("name").GetString(), inspectionKinds = kinds });
        Assert.True(status == HttpStatusCode.OK, saved.ToString());
        Assert.Equal(kinds, saved.GetProperty("inspectionKinds").EnumerateArray().Select(k => k.GetString()!));
    }

    private static string[] Missing(JsonElement page) =>
        [.. page.GetProperty("items").EnumerateArray().Select(i => $"{i.GetProperty("assetCode").GetString()}:{i.GetProperty("kind").GetString()}")];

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

        // Quyết định 82: loại thiết bị chưa ghi cần kiểm định thì không lập lịch được, câu báo ghi mã thiết bị.
        var request = new { assetIds = new[] { wardPc, receptionUps }, kind = "Verification", intervalMonths = 12, dueDate = Day(10) };
        var (blockedStatus, blocked) = await _client.SendJsonAsync(HttpMethod.Post, "/api/v1/equipment/inspections", it, request);
        Assert.Equal(HttpStatusCode.BadRequest, blockedStatus);
        Assert.StartsWith(
            "Loại thiết bị chưa ghi cần kiểm định: DEMO-PC-02, DEMO-UPS-01.",
            blocked.GetProperty("errors").GetProperty("assetIds")[0].GetString(),
            StringComparison.Ordinal);
        Assert.Equal(0, (await _client.SendJsonAsync(HttpMethod.Get, "/api/v1/equipment/inspections/missing", it)).Body.GetProperty("totalCount").GetInt32());

        // Ghi máy tính để bàn, bộ lưu điện cần kiểm định: các thiết bị của hai loại chưa có lịch vào danh sách chưa lập lịch.
        await MarkTypeAsync(it, "PC", "Verification");
        await MarkTypeAsync(it, "UPS", "Verification");
        Assert.Equal(
            ["DEMO-PC-01:Verification", "DEMO-PC-02:Verification", "DEMO-UPS-01:Verification"],
            Missing((await _client.SendJsonAsync(HttpMethod.Get, "/api/v1/equipment/inspections/missing", it)).Body));
        Assert.Equal(["DEMO-PC-02:Verification"], Missing((await _client.SendJsonAsync(HttpMethod.Get, "/api/v1/equipment/inspections/missing", nurse)).Body));
        Assert.Equal(["DEMO-UPS-01:Verification"], Missing((await _client.SendJsonAsync(HttpMethod.Get, "/api/v1/equipment/inspections/missing?search=UPS", it)).Body));
        Assert.Empty(Missing((await _client.SendJsonAsync(HttpMethod.Get, "/api/v1/equipment/inspections/missing?kind=Calibration", it)).Body));
        // Máy tính, bộ lưu điện đều ở khoa: lọc kho thiết bị thì không có.
        Assert.Empty(Missing((await _client.SendJsonAsync(HttpMethod.Get, "/api/v1/equipment/inspections/missing?warehouse=true", it)).Body));

        // Khoa không lập lịch; phòng quản lý lập một lần cho hai thiết bị, hạn 10 ngày nữa (gần hạn: trong 30 ngày, ngoài 7 ngày).
        Assert.Equal(HttpStatusCode.Forbidden, (await _client.SendJsonAsync(HttpMethod.Post, "/api/v1/equipment/inspections", nurse, request)).Status);
        var (createStatus, created) = await _client.SendJsonAsync(HttpMethod.Post, "/api/v1/equipment/inspections", it, request);
        Assert.True(createStatus == HttpStatusCode.OK, created.ToString());
        Assert.Equal(2, created.GetProperty("created").GetInt32());
        var (duplicateStatus, duplicate) = await _client.SendJsonAsync(HttpMethod.Post, "/api/v1/equipment/inspections", it, request);
        Assert.Equal(HttpStatusCode.BadRequest, duplicateStatus);
        Assert.Contains("assetIds", duplicate.GetProperty("errors").EnumerateObject().Select(p => p.Name));

        var (_, summary) = await _client.SendJsonAsync(HttpMethod.Get, "/api/v1/equipment/inspections/summary", it);
        Assert.Equal((0, 0, 2, 0, 1, 2), Counts(summary));
        Assert.Equal((30, 7), (summary.GetProperty("warnDays").GetInt32(), summary.GetProperty("dueDays").GetInt32()));
        Assert.Equal(["DEMO-PC-01:Verification"], Missing((await _client.SendJsonAsync(HttpMethod.Get, "/api/v1/equipment/inspections/missing", it)).Body));

        // Thiết bị đã thanh lý không còn phải lập lịch (đặt thẳng trạng thái trong CSDL để thử, rồi trả lại).
        async Task SetStatusAsync(string code, string status)
        {
            await using var sqlConnection = new SqlConnection(_factory.ConnectionString);
            await sqlConnection.OpenAsync();
            await using var update = sqlConnection.CreateCommand();
            update.CommandText = "UPDATE dbo.EquipmentAssets SET Status = @status WHERE Code = @code";
            update.Parameters.AddWithValue("@status", status);
            update.Parameters.AddWithValue("@code", code);
            Assert.Equal(1, await update.ExecuteNonQueryAsync());
        }

        await SetStatusAsync("DEMO-PC-01", "Disposed");
        Assert.Empty(Missing((await _client.SendJsonAsync(HttpMethod.Get, "/api/v1/equipment/inspections/missing", it)).Body));
        await SetStatusAsync("DEMO-PC-01", "InUse");

        // Khoa Nội chỉ thấy lịch của thiết bị khoa mình.
        var (_, wardList) = await _client.SendJsonAsync(HttpMethod.Get, "/api/v1/equipment/inspections", nurse);
        var wardItem = Assert.Single(wardList.GetProperty("items").EnumerateArray());
        Assert.Equal(("DEMO-PC-02", "DueSoon", 10), (wardItem.GetProperty("assetCode").GetString(), wardItem.GetProperty("state").GetString(), wardItem.GetProperty("daysLeft").GetInt32()));
        Assert.Equal((0, 0, 1, 0, 0, 1), Counts((await _client.SendJsonAsync(HttpMethod.Get, "/api/v1/equipment/inspections/summary", nurse)).Body));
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
        Assert.Equal((0, 0, 0, 1, 1, 2), Counts((await _client.SendJsonAsync(HttpMethod.Get, "/api/v1/equipment/inspections/summary", it)).Body));

        // Lịch đã có kết quả không xóa được; tạm ngưng thì hết nhắc.
        Assert.Equal(HttpStatusCode.UnprocessableEntity, (await _client.SendJsonAsync(HttpMethod.Delete, $"/api/v1/equipment/inspections/{upsSchedule}", it)).Status);
        var (pauseStatus, paused) = await _client.SendJsonAsync(HttpMethod.Put, $"/api/v1/equipment/inspections/{upsSchedule}", it,
            new { isActive = false, note = "Chờ thay bộ lưu điện mới" });
        Assert.Equal(HttpStatusCode.OK, pauseStatus);
        Assert.Equal("Paused", paused.GetProperty("schedules")[0].GetProperty("state").GetString());
        Assert.Equal((0, 0, 0, 0, 1, 1), Counts((await _client.SendJsonAsync(HttpMethod.Get, "/api/v1/equipment/inspections/summary", it)).Body));
        var (_, pausedList) = await _client.SendJsonAsync(HttpMethod.Get, "/api/v1/equipment/inspections?view=Paused", it);
        Assert.Equal("DEMO-UPS-01", Assert.Single(pausedList.GetProperty("items").EnumerateArray()).GetProperty("assetCode").GetString());

        // Tham số số ngày nhắc trước: lịch mới hạn 20 ngày nữa chỉ vào danh sách cần xử lý khi nhắc trước từ 20 ngày. Máy in phải ghi
        // cần hiệu chuẩn trước.
        var printer = IdOf("DEMO-MIN-01");
        var calibration = new { assetIds = new[] { printer }, kind = "Calibration", intervalMonths = 6, dueDate = Day(20) };
        Assert.Equal(HttpStatusCode.BadRequest, (await _client.SendJsonAsync(HttpMethod.Post, "/api/v1/equipment/inspections", it, calibration)).Status);
        await MarkTypeAsync(it, "MIN", "Calibration");
        Assert.Equal(HttpStatusCode.OK, (await _client.SendJsonAsync(HttpMethod.Post, "/api/v1/equipment/inspections", it, calibration)).Status);
        Assert.Equal(1, Counts((await _client.SendJsonAsync(HttpMethod.Get, "/api/v1/equipment/inspections/summary", it)).Body).DueSoon);
        var (settingsStatus, _) = await _client.SendJsonAsync(HttpMethod.Put, "/api/v1/equipment/settings", it, new { inspectionWarnDays = 7 });
        Assert.Equal(HttpStatusCode.OK, settingsStatus);
        Assert.Equal((0, 0, 0, 0, 1, 2), Counts((await _client.SendJsonAsync(HttpMethod.Get, "/api/v1/equipment/inspections/summary", it)).Body));
        var (_, attention) = await _client.SendJsonAsync(HttpMethod.Get, "/api/v1/equipment/inspections", it);
        Assert.Equal(0, attention.GetProperty("totalCount").GetInt32());

        // Báo đến hạn không được nhiều ngày hơn nhắc trước; lịch hạn 3 ngày nữa là đến hạn, vào danh sách cần xử lý.
        var (dueDaysStatus, dueDaysError) = await _client.SendJsonAsync(HttpMethod.Put, "/api/v1/equipment/settings", it, new { inspectionDueDays = 8 });
        Assert.Equal(HttpStatusCode.BadRequest, dueDaysStatus);
        Assert.Contains("inspectionDueDays", dueDaysError.GetProperty("errors").EnumerateObject().Select(p => p.Name));
        Assert.Equal(HttpStatusCode.OK, (await _client.SendJsonAsync(HttpMethod.Post, "/api/v1/equipment/inspections", it,
            new { assetIds = new[] { IdOf("DEMO-PC-01") }, kind = "Verification", intervalMonths = 12, dueDate = Day(3) })).Status);
        Assert.Equal((0, 1, 0, 0, 0, 3), Counts((await _client.SendJsonAsync(HttpMethod.Get, "/api/v1/equipment/inspections/summary", it)).Body));
        var (_, due) = await _client.SendJsonAsync(HttpMethod.Get, "/api/v1/equipment/inspections", it);
        var dueItem = Assert.Single(due.GetProperty("items").EnumerateArray());
        Assert.Equal(("DEMO-PC-01", "Due", 3), (dueItem.GetProperty("assetCode").GetString(), dueItem.GetProperty("state").GetString(), dueItem.GetProperty("daysLeft").GetInt32()));

        // Lịch, lần kiểm định nằm trong CSDL và có nhật ký hệ thống.
        await using var connection = new SqlConnection(_factory.ConnectionString);
        await connection.OpenAsync();
        await using var command = connection.CreateCommand();
        command.CommandText =
            "SELECT (SELECT COUNT(*) FROM dbo.EquipmentInspectionSchedules), (SELECT COUNT(*) FROM dbo.EquipmentInspectionRecords), " +
            "(SELECT COUNT(*) FROM dbo.AuditLogs WHERE EntityType = 'InspectionRecord')";
        await using var reader = await command.ExecuteReaderAsync();
        Assert.True(await reader.ReadAsync());
        Assert.Equal((4, 2), (reader.GetInt32(0), reader.GetInt32(1)));
        Assert.True(reader.GetInt32(2) >= 2, string.Create(CultureInfo.InvariantCulture, $"audit rows: {reader.GetInt32(2)}"));
    }

    [Fact]
    public async Task VehicleInsurance_ScheduleRenewWithoutResult_FailRejected_StoredKindAndCountedInReminders()
    {
        // Quyết định 77: bảo hiểm xe (bắt buộc, tự nguyện) là loại lịch mới, lưu tên loại trong cột Kind sẵn có (không migration).
        var it = (await _client.LoginAsync("cntt.demo", TestSettings.DemoPassword)).AccessToken!;
        var technician = (await _client.LoginAsync("kythuat.demo", TestSettings.DemoPassword)).AccessToken!;
        var (typeStatus, carType) = await _client.SendJsonAsync(HttpMethod.Post, "/api/v1/equipment/types", it,
            new { code = "OTO", name = "Xe ô tô", hasStorage = false, lifespanYears = 15, group = "Facility",
                inspectionKinds = new[] { "VoluntaryInsurance", "Verification", "CompulsoryInsurance" } });
        Assert.True(typeStatus == HttpStatusCode.OK, carType.ToString());
        Assert.Equal(
            ["Verification", "CompulsoryInsurance", "VoluntaryInsurance"],
            carType.GetProperty("inspectionKinds").EnumerateArray().Select(k => k.GetString()!));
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
        Assert.Equal((1, 0, 1, 0, 1, 2), Counts(summary));
        Assert.Equal(
            ["OTO-KHO-01:Verification"],
            Missing((await _client.SendJsonAsync(HttpMethod.Get, "/api/v1/equipment/inspections/missing?group=Facility&warehouse=true", it)).Body));

        // Lọc nhóm: máy tính (CNTT) cũng cần kiểm định nhưng không nằm trong danh sách nhóm HCQT.
        var (_, types) = await _client.SendJsonAsync(HttpMethod.Get, "/api/v1/equipment/types", it);
        var pcType = types.EnumerateArray().Single(t => t.GetProperty("code").GetString() == "PC");
        Assert.Equal(HttpStatusCode.OK, (await _client.SendJsonAsync(HttpMethod.Put, $"/api/v1/equipment/types/{pcType.GetProperty("id").GetString()}", it,
            new { code = "PC", name = pcType.GetProperty("name").GetString(), inspectionKinds = new[] { "Verification" } })).Status);
        Assert.Equal(
            ["OTO-KHO-01:Verification"],
            Missing((await _client.SendJsonAsync(HttpMethod.Get, "/api/v1/equipment/inspections/missing?group=Facility", it)).Body));
        Assert.Equal(
            ["DEMO-PC-01:Verification", "DEMO-PC-02:Verification"],
            Missing((await _client.SendJsonAsync(HttpMethod.Get, "/api/v1/equipment/inspections/missing?group=It", it)).Body));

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
            "SELECT TOP (1) e.Description FROM dbo.EquipmentAssetEvents e WHERE e.AssetId = @id AND e.Kind = 'Inspection' ORDER BY e.AtUtc DESC; " +
            "SELECT t.InspectionKinds FROM dbo.EquipmentTypes t WHERE t.Code = 'OTO'";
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
        Assert.True(await reader.NextResultAsync());
        Assert.True(await reader.ReadAsync());
        Assert.Equal("Verification,CompulsoryInsurance,VoluntaryInsurance", reader.GetString(0));
    }
}
