using System.Globalization;
using System.Net;
using System.Text.Json;
using System.Text.RegularExpressions;
using Consent.Api.IntegrationTests.Infrastructure;
using Microsoft.Data.SqlClient;

namespace Consent.Api.IntegrationTests;

/// <summary>
/// Thiết bị CNTT, phần tài sản (quyết định 70) qua API với SQL Server thật: Phòng CNTT lập hồ sơ (mã tự sinh từ sequence), khoa chỉ
/// thấy thiết bị của khoa mình, kỹ thuật viên sửa cấu hình, lãnh đạo xem toàn viện, in tem, tham số. Dữ liệu demo giả lập.
/// </summary>
[Collection(SqlServerCollection.Name)]
public sealed partial class EquipmentApiTests(SqlServerFixture sql) : IAsyncLifetime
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

    private static IReadOnlyList<string> Codes(JsonElement page) =>
        [.. page.GetProperty("items").EnumerateArray().Select(a => a.GetProperty("code").GetString()!)];

    [GeneratedRegex(@"^MIN-NOI-\d{4}-\d{5}$")]
    private static partial Regex GeneratedPrinterCode();

    [Fact]
    public async Task ItCreatesAssets_DepartmentsSeeTheirOwn_TechnicianConfigures_DirectorSeesAll()
    {
        var it = (await _client.LoginAsync("cntt.demo", TestSettings.DemoPassword)).AccessToken!;
        var technician = (await _client.LoginAsync("kythuat.demo", TestSettings.DemoPassword)).AccessToken!;
        var director = (await _client.LoginAsync("lanhdao.demo", TestSettings.DemoPassword)).AccessToken!;
        var nurse = (await _client.LoginAsync("dieuduong.demo", TestSettings.DemoPassword)).AccessToken!;
        var reception = (await _client.LoginAsync("tiepdon.demo", TestSettings.DemoPassword)).AccessToken!;
        var auditor = (await _client.LoginAsync("kiemtra.demo", TestSettings.DemoPassword)).AccessToken!;

        // Danh mục demo: năm loại thiết bị, đều là thiết bị CNTT (loại có từ trước quyết định 74).
        var (_, types) = await _client.SendJsonAsync(HttpMethod.Get, "/api/v1/equipment/types", nurse);
        var printerType = types.EnumerateArray().Single(t => t.GetProperty("code").GetString() == "MIN");
        Assert.Equal(5, types.GetArrayLength());
        Assert.All(types.EnumerateArray(), t => Assert.Equal("It", t.GetProperty("group").GetString()));
        Assert.Equal(HttpStatusCode.Forbidden, (await _client.SendJsonAsync(HttpMethod.Get, "/api/v1/equipment/types", auditor)).Status);
        Assert.Equal(HttpStatusCode.Forbidden,
            (await _client.SendJsonAsync(HttpMethod.Post, "/api/v1/equipment/types", nurse, new { code = "CAM", name = "Camera" })).Status);

        // Phòng CNTT lập hồ sơ: mã tự sinh {LOAI}-{KHOA}-{NAM}-{STT:5} từ sequence của SQL Server.
        var (_, departments) = await _client.SendJsonAsync(HttpMethod.Get, "/api/v1/departments", it);
        var ward = departments.EnumerateArray().Single(d => d.GetProperty("code").GetString() == "NOI").GetProperty("id").GetString();
        var (createdStatus, created) = await _client.SendJsonAsync(HttpMethod.Post, "/api/v1/equipment/assets", it, new
        {
            name = "Máy in buồng bệnh 3 (giả lập)",
            typeId = printerType.GetProperty("id").GetString(),
            departmentId = ward,
            location = "Buồng 3",
            status = "InUse",
            cost = 5_500_000,
            purchaseDate = "2026-01-05",
            warrantyUntil = "2028-01-05",
            configuration = new { ipAddress = "10.20.2.60", macAddress = "00-11-22-33-44-99" },
        });
        Assert.True(createdStatus == HttpStatusCode.OK, created.ToString());
        var code = created.GetProperty("code").GetString()!;
        Assert.Matches(GeneratedPrinterCode(), code);
        Assert.Equal("00:11:22:33:44:99", created.GetProperty("configuration").GetProperty("macAddress").GetString());
        Assert.Equal("Created", created.GetProperty("events")[0].GetProperty("kind").GetString());
        var duplicate = await _client.SendJsonAsync(HttpMethod.Post, "/api/v1/equipment/assets", it, new
        {
            code = code.ToLowerInvariant(),
            name = "Trùng mã",
            typeId = printerType.GetProperty("id").GetString(),
            departmentId = ward,
            status = "InUse",
        });
        Assert.Equal(HttpStatusCode.BadRequest, duplicate.Status);
        Assert.Contains("code", duplicate.Body.GetProperty("errors").EnumerateObject().Select(p => p.Name));
        Assert.Equal(HttpStatusCode.Forbidden, (await _client.SendJsonAsync(HttpMethod.Post, "/api/v1/equipment/assets", technician, new
        {
            name = "Không có quyền",
            typeId = printerType.GetProperty("id").GetString(),
            departmentId = ward,
            status = "InUse",
        })).Status);

        // Điều dưỡng khoa Nội: chỉ thiết bị khoa Nội; tiếp đón khoa Khám bệnh: chỉ khoa Khám bệnh.
        var (_, wardAssets) = await _client.SendJsonAsync(HttpMethod.Get, "/api/v1/equipment/assets?pageSize=50", nurse);
        Assert.Equal(["DEMO-MIN-01", "DEMO-PC-02", "DEMO-SW-01", code], Codes(wardAssets).Order(StringComparer.Ordinal));
        var (_, receptionAssets) = await _client.SendJsonAsync(HttpMethod.Get, "/api/v1/equipment/assets", reception);
        Assert.Equal(["DEMO-PC-01", "DEMO-UPS-01"], Codes(receptionAssets));
        Assert.Equal(HttpStatusCode.Forbidden, (await _client.SendJsonAsync(HttpMethod.Get, "/api/v1/equipment/assets?warehouse=true", nurse)).Status);
        var receptionPc = receptionAssets.GetProperty("items")[0].GetProperty("id").GetString();
        Assert.Equal(HttpStatusCode.Forbidden, (await _client.SendJsonAsync(HttpMethod.Get, $"/api/v1/equipment/assets/{receptionPc}", nurse)).Status);
        var (lookupStatus, lookup) = await _client.SendJsonAsync(HttpMethod.Get, "/api/v1/equipment/assets/lookup?code=demo-pc-02", nurse);
        Assert.Equal(HttpStatusCode.OK, lookupStatus);
        Assert.False(lookup.GetProperty("canEdit").GetBoolean());
        Assert.Equal(HttpStatusCode.NotFound, (await _client.SendJsonAsync(HttpMethod.Get, "/api/v1/equipment/assets/lookup?code=KHONG-CO", nurse)).Status);

        // Tìm theo địa chỉ IP, tên máy (tên tài sản tìm không dấu nhờ collation).
        var (_, byIp) = await _client.SendJsonAsync(HttpMethod.Get, "/api/v1/equipment/assets?search=10.20.2.21", it);
        Assert.Equal(["DEMO-PC-02"], Codes(byIp));
        var (_, unaccented) = await _client.SendJsonAsync(HttpMethod.Get, "/api/v1/equipment/assets?search=may%20in%20buong", it);
        Assert.Equal([code], Codes(unaccented));

        // Kỹ thuật viên cập nhật cấu hình (không sửa được hồ sơ); dòng thời gian ghi trường đổi.
        var pcId = lookup.GetProperty("id").GetString();
        var (configStatus, configured) = await _client.SendJsonAsync(HttpMethod.Put, $"/api/v1/equipment/assets/{pcId}/configuration", technician, new
        {
            hostname = "NOI-DD-01",
            ipAddress = "10.20.2.21",
            macAddress = "00:11:22:33:44:02",
            cpu = "Core i5",
            ram = "32 GB",
            storage = "SSD 512 GB",
            operatingSystem = "Windows 11 Pro",
            license = "Có bản quyền",
            software = "HIS, Office",
        });
        Assert.True(configStatus == HttpStatusCode.OK, configured.ToString());
        Assert.Equal("Đổi cấu hình: RAM: 16 GB → 32 GB.", configured.GetProperty("events")[0].GetProperty("description").GetString());
        Assert.Equal("Kỹ thuật viên CNTT Demo", configured.GetProperty("events")[0].GetProperty("actorName").GetString());
        Assert.Equal(HttpStatusCode.Forbidden, (await _client.SendJsonAsync(HttpMethod.Put, $"/api/v1/equipment/assets/{pcId}/configuration", nurse, new { ram = "1 GB" })).Status);

        // Lãnh đạo xem toàn viện, cả kho thiết bị.
        var (_, all) = await _client.SendJsonAsync(HttpMethod.Get, "/api/v1/equipment/assets?pageSize=50", director);
        Assert.Equal(7, all.GetProperty("totalCount").GetInt32());
        var (_, stock) = await _client.SendJsonAsync(HttpMethod.Get, "/api/v1/equipment/assets?warehouse=true", director);
        Assert.Equal(["DEMO-LAP-01"], Codes(stock));

        // Tem QR: chỉ Phòng CNTT, theo thứ tự mã.
        var ids = new[] { created.GetProperty("id").GetString(), pcId };
        var (labelStatus, labels) = await _client.SendJsonAsync(HttpMethod.Post, "/api/v1/equipment/assets/labels", it, new { ids });
        Assert.Equal(HttpStatusCode.OK, labelStatus);
        Assert.Equal(["DEMO-PC-02", code], labels.EnumerateArray().Select(l => l.GetProperty("code").GetString()));
        Assert.Equal(HttpStatusCode.Forbidden, (await _client.SendJsonAsync(HttpMethod.Post, "/api/v1/equipment/assets/labels", technician, new { ids })).Status);

        // Tham số: khoa đọc được, chỉ Phòng CNTT sửa; mẫu mã sai bị từ chối.
        var (_, settings) = await _client.SendJsonAsync(HttpMethod.Get, "/api/v1/equipment/settings", nurse);
        Assert.Equal("{LOAI}-{KHOA}-{NAM}-{STT:5}", settings.GetProperty("values").GetProperty("assetCodePattern").GetString());
        var payload = new { assetCodePattern = "{LOAI}", autoAssetCode = true, warrantyWarnDays = 60 };
        Assert.Equal(HttpStatusCode.Forbidden, (await _client.SendJsonAsync(HttpMethod.Put, "/api/v1/equipment/settings", nurse, payload)).Status);
        var invalid = await _client.SendJsonAsync(HttpMethod.Put, "/api/v1/equipment/settings", it, payload);
        Assert.Equal(HttpStatusCode.BadRequest, invalid.Status);
        Assert.Contains("assetCodePattern", invalid.Body.GetProperty("errors").EnumerateObject().Select(p => p.Name));

        // Hồ sơ tài sản và dòng thời gian nằm trong CSDL; thay đổi hồ sơ có trong nhật ký hệ thống.
        await using var connection = new SqlConnection(_factory.ConnectionString);
        await connection.OpenAsync();
        await using var command = connection.CreateCommand();
        command.CommandText =
            "SELECT (SELECT COUNT(*) FROM dbo.EquipmentAssetEvents WHERE AssetId = @id), " +
            "(SELECT COUNT(*) FROM dbo.AuditLogs WHERE EntityType = 'Asset' AND EntityId = @id)";
        command.Parameters.AddWithValue("@id", Guid.Parse(pcId!));
        await using var reader = await command.ExecuteReaderAsync();
        Assert.True(await reader.ReadAsync());
        Assert.Equal(2, reader.GetInt32(0));
        Assert.True(reader.GetInt32(1) >= 1, string.Create(CultureInfo.InvariantCulture, $"audit rows: {reader.GetInt32(1)}"));
    }

    [Fact]
    public async Task MedicalEquipment_SameModule_TypesHaveGroup_ListsFilterByGroup_MedicalRolesSeeded()
    {
        // Quyết định 74: thiết bị y tế dùng chung phân hệ; loại thiết bị có nhóm, danh sách tài sản và phiếu sửa chữa lọc theo nhóm;
        // hai vai trò hệ thống mới của Phòng VT-TBYT cùng quyền với vai trò CNTT.
        var it = (await _client.LoginAsync("cntt.demo", TestSettings.DemoPassword)).AccessToken!;
        var nurse = (await _client.LoginAsync("dieuduong.demo", TestSettings.DemoPassword)).AccessToken!;
        var admin = await _client.LoginAsAdministratorAsync();

        var (_, roles) = await _client.SendJsonAsync(HttpMethod.Get, "/api/v1/roles", admin);
        string[] Permissions(string code) =>
        [
            .. roles.EnumerateArray().Single(r => r.GetProperty("code").GetString() == code)
                .GetProperty("permissions").EnumerateArray().Select(p => p.GetString()!).Order(StringComparer.Ordinal),
        ];
        Assert.Equal(Permissions("IT_EQUIPMENT"), Permissions("MEDICAL_EQUIPMENT"));
        Assert.Equal(Permissions("IT_TECHNICIAN"), Permissions("MEDICAL_TECHNICIAN"));
        Assert.Contains("equipment.manage", Permissions("MEDICAL_EQUIPMENT"));
        var director = roles.EnumerateArray().Single(r => r.GetProperty("code").GetString() == "EQUIPMENT_DIRECTOR");
        Assert.Equal("Lãnh đạo (trang thiết bị)", director.GetProperty("name").GetString());

        // Phòng quản lý thêm loại thiết bị y tế, lập hồ sơ: một máy ở khoa Nội, một máy trong kho.
        var (typeStatus, ventilatorType) = await _client.SendJsonAsync(HttpMethod.Post, "/api/v1/equipment/types", it,
            new { code = "MTH", name = "Máy thở", hasStorage = false, lifespanYears = 10, group = "Medical" });
        Assert.Equal(HttpStatusCode.OK, typeStatus);
        Assert.Equal("Medical", ventilatorType.GetProperty("group").GetString());
        var (_, departments) = await _client.SendJsonAsync(HttpMethod.Get, "/api/v1/departments", it);
        var ward = departments.EnumerateArray().Single(d => d.GetProperty("code").GetString() == "NOI").GetProperty("id").GetString();
        async Task<JsonElement> CreateAsync(string code, string name, string? departmentId, string status)
        {
            var (createStatus, asset) = await _client.SendJsonAsync(HttpMethod.Post, "/api/v1/equipment/assets", it, new
            {
                code,
                name,
                typeId = ventilatorType.GetProperty("id").GetString(),
                departmentId,
                status,
            });
            Assert.True(createStatus == HttpStatusCode.OK, asset.ToString());
            return asset;
        }

        var ventilator = await CreateAsync("MTH-NOI-01", "Máy thở hồi sức 01 (giả lập)", ward, "InUse");
        var spare = await CreateAsync("MTH-KHO-01", "Máy thở dự phòng (giả lập)", null, "InStock");
        Assert.Equal("Medical", ventilator.GetProperty("group").GetString());
        Assert.Contains("Kho thiết bị", spare.GetProperty("events")[0].GetProperty("description").GetString(), StringComparison.Ordinal);

        // Khoa Nội thấy thiết bị y tế của khoa; lọc nhóm.
        var (_, wardMedical) = await _client.SendJsonAsync(HttpMethod.Get, "/api/v1/equipment/assets?group=Medical&pageSize=50", nurse);
        Assert.Equal(["MTH-NOI-01"], Codes(wardMedical));
        Assert.Equal("Medical", wardMedical.GetProperty("items")[0].GetProperty("group").GetString());
        var (_, wardIt) = await _client.SendJsonAsync(HttpMethod.Get, "/api/v1/equipment/assets?group=It&pageSize=50", nurse);
        Assert.Contains("DEMO-PC-02", Codes(wardIt));
        Assert.DoesNotContain("MTH-NOI-01", Codes(wardIt));
        var (_, allMedical) = await _client.SendJsonAsync(HttpMethod.Get, "/api/v1/equipment/assets?group=Medical&pageSize=50", it);
        Assert.Equal(["MTH-KHO-01", "MTH-NOI-01"], Codes(allMedical));

        // Phiếu sửa chữa lọc theo nhóm của thiết bị.
        var (reportStatus, ticket) = await _client.SendJsonAsync(HttpMethod.Post, "/api/v1/equipment/repairs", nurse,
            new { assetId = ventilator.GetProperty("id").GetString(), description = "Báo động áp lực liên tục (giả lập)", priority = "High" });
        Assert.True(reportStatus == HttpStatusCode.OK, ticket.ToString());
        var number = ticket.GetProperty("number").GetString();
        var (_, medicalTickets) = await _client.SendJsonAsync(HttpMethod.Get, "/api/v1/equipment/repairs?view=All&group=Medical", it);
        Assert.Contains(number, medicalTickets.GetProperty("items").EnumerateArray().Select(t => t.GetProperty("number").GetString()));
        var (_, itTickets) = await _client.SendJsonAsync(HttpMethod.Get, "/api/v1/equipment/repairs?view=All&group=It", it);
        Assert.DoesNotContain(number, itTickets.GetProperty("items").EnumerateArray().Select(t => t.GetProperty("number").GetString()));
    }
}
