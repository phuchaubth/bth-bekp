using System.Globalization;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Consent.Api.IntegrationTests.Infrastructure;
using Microsoft.Data.SqlClient;

namespace Consent.Api.IntegrationTests;

/// <summary>
/// Tài sản, thiết bị của Phòng Hành chính quản trị (quyết định 76) qua API với SQL Server thật: nhóm thứ ba HCQT trong cùng phân hệ,
/// hai vai trò hệ thống mới cùng quyền với vai trò CNTT; máy đã cài từ gói trước được thêm hai vai trò khi khởi động. Dữ liệu giả lập.
/// </summary>
[Collection(SqlServerCollection.Name)]
public sealed class EquipmentFacilityApiTests(SqlServerFixture sql) : IAsyncLifetime
{
    private const string TemporaryPassword = "Mat-Khau-Tam-2026";
    private const string NewPassword = "Hcqt@DaDoi2026";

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

    private static string[] PermissionsOf(JsonElement roles, string code) =>
    [
        .. roles.EnumerateArray().Single(r => r.GetProperty("code").GetString() == code)
            .GetProperty("permissions").EnumerateArray().Select(p => p.GetString()!).Order(StringComparer.Ordinal),
    ];

    private static string NameOf(JsonElement roles, string code) =>
        roles.EnumerateArray().Single(r => r.GetProperty("code").GetString() == code).GetProperty("name").GetString()!;

    /// <summary>Quản trị tạo tài khoản với một vai trò; người dùng đăng nhập, đổi mật khẩu bắt buộc lần đầu, nhận token có quyền.</summary>
    private async Task<string> CreateUserAndLoginAsync(string admin, JsonElement roles, string userName, string roleCode)
    {
        var roleId = roles.EnumerateArray().Single(r => r.GetProperty("code").GetString() == roleCode).GetProperty("id").GetString();
        var (status, user) = await _client.SendJsonAsync(HttpMethod.Post, "/api/v1/users", admin, new
        {
            userName,
            fullName = $"Nhân viên {userName} (giả lập)",
            title = "Chuyên viên",
            roleIds = new[] { roleId },
            password = TemporaryPassword,
        });
        Assert.True(status == HttpStatusCode.Created, user.ToString());

        var login = await _client.LoginAsync(userName, TemporaryPassword);
        using var request = new HttpRequestMessage(HttpMethod.Post, "/api/v1/auth/change-password")
        {
            Content = JsonContent.Create(new { currentPassword = TemporaryPassword, newPassword = NewPassword }),
        };
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", login.AccessToken);
        using var response = await _client.SendAsync(request);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return (await _client.LoginAsync(userName, NewPassword)).AccessToken!;
    }

    [Fact]
    public async Task FacilityGroup_HcqtRolesSeeded_StaffManageOwnAssets_ListsRepairsInspectionsDashboardFilterByGroup()
    {
        var admin = await _client.LoginAsAdministratorAsync();
        var nurse = (await _client.LoginAsync("dieuduong.demo", TestSettings.DemoPassword)).AccessToken!;

        // Hai vai trò hệ thống mới của Phòng HCQT cùng quyền với vai trò CNTT.
        var (_, roles) = await _client.SendJsonAsync(HttpMethod.Get, "/api/v1/roles", admin);
        Assert.Equal(PermissionsOf(roles, "IT_EQUIPMENT"), PermissionsOf(roles, "FACILITY_EQUIPMENT"));
        Assert.Equal(PermissionsOf(roles, "IT_TECHNICIAN"), PermissionsOf(roles, "FACILITY_TECHNICIAN"));
        Assert.Contains("equipment.manage", PermissionsOf(roles, "FACILITY_EQUIPMENT"));
        Assert.DoesNotContain("equipment.manage", PermissionsOf(roles, "FACILITY_TECHNICIAN"));
        Assert.Equal(("Phòng HCQT (tài sản)", "Nhân viên kỹ thuật HCQT"), (NameOf(roles, "FACILITY_EQUIPMENT"), NameOf(roles, "FACILITY_TECHNICIAN")));

        // Nhân viên Phòng HCQT (vai trò mới) thêm loại tài sản nhóm HCQT, lập hồ sơ: một máy ở khoa Nội, một máy trong kho.
        var hcqt = await CreateUserAndLoginAsync(admin, roles, "hcqt.thu", "FACILITY_EQUIPMENT");
        var (typeStatus, airConditionerType) = await _client.SendJsonAsync(HttpMethod.Post, "/api/v1/equipment/types", hcqt,
            new { code = "DH", name = "Điều hòa", hasStorage = false, lifespanYears = 8, group = "Facility", inspectionKinds = new[] { "Verification" } });
        Assert.True(typeStatus == HttpStatusCode.OK, airConditionerType.ToString());
        Assert.Equal("Facility", airConditionerType.GetProperty("group").GetString());
        var (_, departments) = await _client.SendJsonAsync(HttpMethod.Get, "/api/v1/departments", hcqt);
        var ward = departments.EnumerateArray().Single(d => d.GetProperty("code").GetString() == "NOI").GetProperty("id").GetString();
        async Task<JsonElement> CreateAsync(string code, string name, string? departmentId, string status)
        {
            var (createStatus, asset) = await _client.SendJsonAsync(HttpMethod.Post, "/api/v1/equipment/assets", hcqt, new
            {
                code,
                name,
                typeId = airConditionerType.GetProperty("id").GetString(),
                departmentId,
                status,
            });
            Assert.True(createStatus == HttpStatusCode.OK, asset.ToString());
            return asset;
        }

        var wardAc = await CreateAsync("DH-NOI-01", "Điều hòa phòng hành chính khoa Nội (giả lập)", ward, "InUse");
        await CreateAsync("DH-KHO-01", "Điều hòa dự phòng (giả lập)", null, "InStock");
        Assert.Equal("Facility", wardAc.GetProperty("group").GetString());

        // Khoa Nội thấy tài sản HCQT của khoa mình; lọc nhóm.
        var (_, wardFacility) = await _client.SendJsonAsync(HttpMethod.Get, "/api/v1/equipment/assets?group=Facility&pageSize=50", nurse);
        Assert.Equal(["DH-NOI-01"], Codes(wardFacility));
        var (_, wardIt) = await _client.SendJsonAsync(HttpMethod.Get, "/api/v1/equipment/assets?group=It&pageSize=50", nurse);
        Assert.Contains("DEMO-PC-02", Codes(wardIt));
        Assert.DoesNotContain("DH-NOI-01", Codes(wardIt));
        var (_, allFacility) = await _client.SendJsonAsync(HttpMethod.Get, "/api/v1/equipment/assets?group=Facility&pageSize=50", hcqt);
        Assert.Equal(["DH-KHO-01", "DH-NOI-01"], Codes(allFacility).Order(StringComparer.Ordinal));

        // Khoa báo hỏng điều hòa; phiếu sửa chữa lọc theo nhóm của thiết bị.
        var (reportStatus, ticket) = await _client.SendJsonAsync(HttpMethod.Post, "/api/v1/equipment/repairs", nurse,
            new { assetId = wardAc.GetProperty("id").GetString(), description = "Điều hòa không mát, chảy nước (giả lập)", priority = "Medium" });
        Assert.True(reportStatus == HttpStatusCode.OK, ticket.ToString());
        var number = ticket.GetProperty("number").GetString();
        var (_, facilityTickets) = await _client.SendJsonAsync(HttpMethod.Get, "/api/v1/equipment/repairs?view=All&group=Facility", hcqt);
        Assert.Contains(number, facilityTickets.GetProperty("items").EnumerateArray().Select(t => t.GetProperty("number").GetString()));
        var (_, medicalTickets) = await _client.SendJsonAsync(HttpMethod.Get, "/api/v1/equipment/repairs?view=All&group=Medical", hcqt);
        Assert.DoesNotContain(number, medicalTickets.GetProperty("items").EnumerateArray().Select(t => t.GetProperty("number").GetString()));

        // Lịch kiểm định của tài sản HCQT (ví dụ thang máy, xe ô tô) lọc theo nhóm như các nhóm khác.
        var dueDate = DateOnly.FromDateTime(DateTime.UtcNow.AddHours(7)).AddDays(15).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        var (scheduleStatus, schedule) = await _client.SendJsonAsync(HttpMethod.Post, "/api/v1/equipment/inspections", hcqt,
            new { assetIds = new[] { wardAc.GetProperty("id").GetString() }, kind = "Verification", intervalMonths = 12, dueDate });
        Assert.True(scheduleStatus == HttpStatusCode.OK, schedule.ToString());
        var (_, facilityInspections) = await _client.SendJsonAsync(HttpMethod.Get, "/api/v1/equipment/inspections?group=Facility", hcqt);
        Assert.Equal(["DH-NOI-01"], facilityInspections.GetProperty("items").EnumerateArray().Select(i => i.GetProperty("assetCode").GetString()!));
        var (_, itInspections) = await _client.SendJsonAsync(HttpMethod.Get, "/api/v1/equipment/inspections?group=It", hcqt);
        Assert.Empty(itInspections.GetProperty("items").EnumerateArray());

        // Dashboard: lọc HCQT đếm đúng tài sản, phiếu của nhóm; không lọc thì có dòng HCQT trong xếp hạng theo nhóm.
        var (dashboardStatus, facilityDashboard) = await _client.SendJsonAsync(HttpMethod.Get, "/api/v1/equipment/dashboard?group=Facility", hcqt);
        Assert.True(dashboardStatus == HttpStatusCode.OK, facilityDashboard.ToString());
        Assert.Equal(("Facility", 2, 1), (facilityDashboard.GetProperty("group").GetString(), facilityDashboard.GetProperty("assets").GetInt32(),
            facilityDashboard.GetProperty("repairsOpen").GetInt32()));
        var (_, allDashboard) = await _client.SendJsonAsync(HttpMethod.Get, "/api/v1/equipment/dashboard", hcqt);
        string[] byGroup =
        [
            .. allDashboard.GetProperty("byGroup").EnumerateArray()
                .Select(g => $"{g.GetProperty("key").GetString()}:{g.GetProperty("label").GetString()}"),
        ];
        Assert.Equal(["It:CNTT", "Medical:Y tế", "Facility:HCQT"], byGroup);
        Assert.Equal(2, allDashboard.GetProperty("byGroup")[2].GetProperty("count").GetInt32());
    }

    [Fact]
    public async Task ExistingInstallWithoutHcqtRoles_StartupAddsThem_KeepsRenamedRoles()
    {
        // Máy đã cài gói trước (chưa có hai vai trò HCQT), quản trị đã đổi tên vai trò Phòng CNTT (thiết bị).
        var admin = await _client.LoginAsAdministratorAsync();
        await using (var connection = new SqlConnection(_factory.ConnectionString))
        {
            await connection.OpenAsync();
            await using var command = connection.CreateCommand();
            command.CommandText =
                "DELETE p FROM dbo.RolePermissions p JOIN dbo.Roles r ON r.Id = p.RoleId WHERE r.Code IN ('FACILITY_EQUIPMENT', 'FACILITY_TECHNICIAN'); " +
                "DELETE FROM dbo.Roles WHERE Code IN ('FACILITY_EQUIPMENT', 'FACILITY_TECHNICIAN'); " +
                "UPDATE dbo.Roles SET Name = N'Phòng CNTT (đổi tên)' WHERE Code = 'IT_EQUIPMENT';";
            await command.ExecuteNonQueryAsync();
        }

        var (_, before) = await _client.SendJsonAsync(HttpMethod.Get, "/api/v1/roles", admin);
        Assert.DoesNotContain(before.EnumerateArray(), r => r.GetProperty("code").GetString()!.StartsWith("FACILITY_", StringComparison.Ordinal));

        // Cài gói mới: ứng dụng khởi động trên cùng CSDL, tạo vai trò hệ thống còn thiếu, không sửa vai trò đã có.
        await using var upgraded = new DatabaseApiFactory(sql, new Dictionary<string, string?> { ["ConnectionStrings:Default"] = _factory.ConnectionString });
        using var client = upgraded.CreateHttpsClient();
        var upgradedAdmin = await client.LoginAsAdministratorAsync();
        var (_, after) = await client.SendJsonAsync(HttpMethod.Get, "/api/v1/roles", upgradedAdmin);
        Assert.Equal(PermissionsOf(after, "IT_EQUIPMENT"), PermissionsOf(after, "FACILITY_EQUIPMENT"));
        Assert.Equal(PermissionsOf(after, "IT_TECHNICIAN"), PermissionsOf(after, "FACILITY_TECHNICIAN"));
        Assert.Equal("Phòng HCQT (tài sản)", NameOf(after, "FACILITY_EQUIPMENT"));
        Assert.Equal("Phòng CNTT (đổi tên)", NameOf(after, "IT_EQUIPMENT"));
    }
}
