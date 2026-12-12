using System.Net;
using System.Net.Http.Headers;
using System.Text.Json;
using Consent.Api.IntegrationTests.Infrastructure;
using Consent.Application.Settings;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Consent.Api.IntegrationTests;

/// <summary>
/// Truy cập theo mạng (quyết định 80) trên SQL Server thật, cả pipeline: địa chỉ máy người dùng đến qua X-Forwarded-For như IIS (ARR)
/// gửi. Máy trong bệnh viện 192.168.4.20 (dải riêng RFC 1918), máy ngoài 203.0.113.7 (dải dành cho tài liệu RFC 5737).
/// </summary>
[Collection(SqlServerCollection.Name)]
public sealed class NetworkAccessApiTests(SqlServerFixture sql) : IAsyncLifetime
{
    private const string Inside = "192.168.4.20";
    private const string Outside = "203.0.113.7";
    private DatabaseApiFactory _factory = null!;
    private HttpClient _inside = null!;
    private HttpClient _outside = null!;

    public Task InitializeAsync()
    {
        // Không giữ trạng thái trong bộ nhớ để test thấy ngay thay đổi thẳng trong CSDL (tắt khẩn cấp bằng SQL).
        _factory = new DatabaseApiFactory(
            sql,
            testServices: services => services.Replace(ServiceDescriptor.Singleton(new NetworkAccessStateCache(TimeSpan.Zero))));
        _inside = Client(Inside);
        _outside = Client(Outside);
        return Task.CompletedTask;
    }

    public async Task DisposeAsync()
    {
        _inside.Dispose();
        _outside.Dispose();
        await _factory.DisposeAsync();
    }

    private HttpClient Client(string address)
    {
        var client = _factory.CreateHttpsClient();
        client.DefaultRequestHeaders.Add("X-Forwarded-For", address);
        return client;
    }

    private static async Task<HttpStatusCode> GetAsync(HttpClient client, string path, string? token)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, path);
        if (token is not null)
        {
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        }

        using var response = await client.SendAsync(request);
        return response.StatusCode;
    }

    private async Task<JsonElement> RestrictAsync(string admin)
    {
        var (status, body) = await _inside.SendJsonAsync(
            HttpMethod.Put, "/api/v1/settings/network-access", admin, new { enabled = true, networks = new[] { "192.168.0.0/16", "10.10.5.7" } });
        Assert.True(status == HttpStatusCode.OK, body.ToString());
        return body;
    }

    private async Task<int> CountAsync(string sqlText)
    {
        await using var connection = new SqlConnection(_factory.ConnectionString);
        await connection.OpenAsync();
        await using var command = new SqlCommand(sqlText, connection);
        return (int)(await command.ExecuteScalarAsync())!;
    }

    /// <summary>
    /// Yêu cầu dùng từ ngoài (quyết định 92), cả pipeline: gửi không cần đăng nhập, quản trị duyệt, tài khoản đó đăng nhập và gọi API
    /// được từ đúng địa chỉ đã gửi; địa chỉ khác và sau khi thu hồi thì bị chặn.
    /// </summary>
    [Fact]
    public async Task BlockedStaff_SendARequest_AdminApproves_ThenThatAddressWorks_UntilRevoked()
    {
        var admin = await _inside.LoginAsAdministratorAsync();
        await RestrictAsync(admin);
        Assert.Equal(HttpStatusCode.Forbidden, (await _outside.LoginAsync("dieuduong.demo", TestSettings.DemoPassword)).Status);

        // Sai mật khẩu: trả lời như đúng, không ghi yêu cầu.
        var (wrong, wrongBody) = await _outside.SendJsonAsync(
            HttpMethod.Post, "/api/v1/auth/remote-access-requests", null, new { userName = "dieuduong.demo", password = "sai-mat-khau-0", reason = "Trực từ xa" });
        Assert.Equal(HttpStatusCode.OK, wrong);
        Assert.Equal(Outside, wrongBody.GetProperty("clientAddress").GetString());
        Assert.Equal(0, await CountAsync("SELECT COUNT(*) FROM dbo.RemoteAccessRequests"));

        var (sent, sentBody) = await _outside.SendJsonAsync(
            HttpMethod.Post, "/api/v1/auth/remote-access-requests", null, new { userName = "dieuduong.demo", password = TestSettings.DemoPassword, reason = "Trực từ xa" });
        Assert.Equal(HttpStatusCode.OK, sent);
        Assert.Equal(wrongBody.ToString(), sentBody.ToString());

        // Trong bệnh viện không cần gửi.
        var (inside, _) = await _inside.SendJsonAsync(
            HttpMethod.Post, "/api/v1/auth/remote-access-requests", null, new { userName = "dieuduong.demo", password = TestSettings.DemoPassword, reason = "x" });
        Assert.Equal(HttpStatusCode.UnprocessableEntity, inside);

        // Nhân viên không có quyền cấu hình không xem được danh sách.
        var nurseInside = await _inside.LoginAsync("dieuduong.demo", TestSettings.DemoPassword);
        Assert.Equal(HttpStatusCode.Forbidden, await GetAsync(_inside, "/api/v1/settings/remote-access-requests", nurseInside.AccessToken));

        var (_, count) = await _inside.SendJsonAsync(HttpMethod.Get, "/api/v1/settings/remote-access-requests/pending-count", admin);
        Assert.Equal(1, count.GetProperty("count").GetInt32());
        var (_, list) = await _inside.SendJsonAsync(HttpMethod.Get, "/api/v1/settings/remote-access-requests", admin);
        var pending = list.GetProperty("pending")[0];
        Assert.Equal(Outside, pending.GetProperty("ipAddress").GetString());
        Assert.Equal("Trực từ xa", pending.GetProperty("reason").GetString());
        var id = pending.GetProperty("id").GetString();

        var (approved, approvedBody) = await _inside.SendJsonAsync(
            HttpMethod.Post, $"/api/v1/settings/remote-access-requests/{id}/approve", admin, new { hours = 8 });
        Assert.True(approved == HttpStatusCode.OK, approvedBody.ToString());
        Assert.Equal("Approved", approvedBody.GetProperty("status").GetString());

        // Đúng tài khoản, đúng địa chỉ: đăng nhập và gọi API được. Địa chỉ khác, tài khoản khác: vẫn bị chặn.
        var nurse = await _outside.LoginAsync("dieuduong.demo", TestSettings.DemoPassword);
        Assert.Equal(HttpStatusCode.OK, nurse.Status);
        Assert.Equal(HttpStatusCode.OK, await GetAsync(_outside, "/api/v1/auth/me", nurse.AccessToken));
        using var elsewhere = Client("203.0.113.99");
        Assert.Equal(HttpStatusCode.Forbidden, await GetAsync(elsewhere, "/api/v1/auth/me", nurse.AccessToken));
        Assert.Equal(HttpStatusCode.Forbidden, (await elsewhere.LoginAsync("dieuduong.demo", TestSettings.DemoPassword)).Status);
        Assert.Equal(HttpStatusCode.Forbidden, (await _outside.LoginAsync("bacsi.demo", TestSettings.DemoPassword)).Status);

        var (revoked, _) = await _inside.SendJsonAsync(
            HttpMethod.Post, $"/api/v1/settings/remote-access-requests/{id}/revoke", admin, new { note = "Hết đợt trực" });
        Assert.Equal(HttpStatusCode.OK, revoked);
        Assert.Equal(HttpStatusCode.Forbidden, await GetAsync(_outside, "/api/v1/auth/me", nurse.AccessToken));
        Assert.Equal(3, await CountAsync("SELECT COUNT(*) FROM dbo.AuditLogs WHERE Action IN ('RemoteAccess.Requested', 'RemoteAccess.Approved', 'RemoteAccess.Revoked')"));
    }

    [Fact]
    public async Task AdminRestrictsFromInside_StaffWorkOnlyInside_RemoteRoleWorksFromAnywhere()
    {
        var admin = await _inside.LoginAsAdministratorAsync();

        // Thẻ cấu hình: chưa giới hạn, hiện đúng địa chỉ máy đang mở trang (máy chủ đọc từ X-Forwarded-For).
        var (status, settings) = await _inside.SendJsonAsync(HttpMethod.Get, "/api/v1/settings/network-access", admin);
        Assert.Equal(HttpStatusCode.OK, status);
        Assert.False(settings.GetProperty("enabled").GetBoolean());
        Assert.Equal(Inside, settings.GetProperty("clientAddress").GetString());

        // Bật từ máy ngoài các dải vừa nhập: bị từ chối, chưa giới hạn gì.
        var (refused, problem) = await _outside.SendJsonAsync(
            HttpMethod.Put, "/api/v1/settings/network-access", admin, new { enabled = true, networks = new[] { "192.168.0.0/16" } });
        Assert.Equal(HttpStatusCode.UnprocessableEntity, refused);
        Assert.Equal("settings.network_self_outside", problem.GetProperty("code").GetString());
        Assert.Contains(Outside, problem.GetProperty("title").GetString(), StringComparison.Ordinal);

        // Dòng sai: lỗi theo ô networks.
        var (invalid, errors) = await _inside.SendJsonAsync(
            HttpMethod.Put, "/api/v1/settings/network-access", admin, new { enabled = true, networks = new[] { "192.168.1" } });
        Assert.Equal(HttpStatusCode.BadRequest, invalid);
        Assert.Contains("Dòng 1", errors.GetProperty("errors").GetProperty("networks")[0].GetString(), StringComparison.Ordinal);

        var saved = await RestrictAsync(admin);
        Assert.True(saved.GetProperty("enabled").GetBoolean());
        Assert.True(saved.GetProperty("clientInside").GetBoolean());
        Assert.Equal(["192.168.0.0/16", "10.10.5.7"], saved.GetProperty("networks").EnumerateArray().Select(n => n.GetString()));

        // Nhân viên: trong bệnh viện làm việc bình thường.
        var nurse = await _inside.LoginAsync("dieuduong.demo", TestSettings.DemoPassword);
        Assert.Equal(HttpStatusCode.OK, nurse.Status);
        Assert.Equal(HttpStatusCode.OK, await GetAsync(_inside, "/api/v1/auth/me", nurse.AccessToken));

        // Mang máy ra ngoài: mọi thao tác bị chặn 403 với mã riêng, làm mới phiên cũng vậy (không thu hồi phiên).
        var (blocked, blockedBody) = await _outside.SendJsonAsync(HttpMethod.Get, "/api/v1/auth/me", nurse.AccessToken);
        Assert.Equal(HttpStatusCode.Forbidden, blocked);
        Assert.Equal(NetworkAccessService.ErrorCode, blockedBody.GetProperty("code").GetString());
        Assert.Equal(NetworkAccessService.BlockedMessage, blockedBody.GetProperty("title").GetString());
        var refreshOutside = await _outside.RefreshAsync(nurse.RefreshCookie);
        Assert.Equal(HttpStatusCode.Forbidden, refreshOutside.Status);
        Assert.Equal(NetworkAccessService.ErrorCode, refreshOutside.Code);
        var refreshInside = await _inside.RefreshAsync(nurse.RefreshCookie);
        Assert.Equal(HttpStatusCode.OK, refreshInside.Status);

        // Đăng nhập từ ngoài: tài khoản thật, tài khoản không có, quản trị (chưa gán quyền dùng từ ngoài) cùng một câu báo.
        foreach (var (user, password) in new[] { ("dieuduong.demo", TestSettings.DemoPassword), ("khong.co", TestSettings.DemoPassword), ("admin", TestSettings.AdminNewPassword) })
        {
            var login = await _outside.LoginAsync(user, password);
            Assert.Equal(HttpStatusCode.Forbidden, login.Status);
            Assert.Equal(NetworkAccessService.ErrorCode, login.Code);
            Assert.Equal(NetworkAccessService.LoginBlockedMessage, login.Body.GetProperty("title").GetString());
            Assert.Null(login.RefreshCookie);
        }

        Assert.Equal(HttpStatusCode.Forbidden, await GetAsync(_outside, "/api/v1/users", admin));

        // Trang không cần đăng nhập vẫn mở được từ ngoài (trạng thái bảo trì, kiểm tra sức khỏe).
        Assert.Equal(HttpStatusCode.OK, await GetAsync(_outside, "/api/v1/maintenance", null));
        Assert.Equal(HttpStatusCode.OK, await GetAsync(_outside, "/health", null));

        // Gán thêm vai trò "Truy cập từ ngoài bệnh viện" cho trưởng khoa: dùng được từ ngoài.
        var (_, roles) = await _inside.SendJsonAsync(HttpMethod.Get, "/api/v1/roles", admin);
        var remote = roles.EnumerateArray().Single(r => r.GetProperty("code").GetString() == "REMOTE_ACCESS");
        Assert.Equal(["access.remote"], remote.GetProperty("permissions").EnumerateArray().Select(p => p.GetString()));
        var adminRole = roles.EnumerateArray().Single(r => r.GetProperty("code").GetString() == "ADMIN");
        Assert.DoesNotContain("access.remote", adminRole.GetProperty("permissions").EnumerateArray().Select(p => p.GetString()));

        var (_, users) = await _inside.SendJsonAsync(HttpMethod.Get, "/api/v1/users?keyword=truongkhoa.demo", admin);
        var headId = users.GetProperty("items").EnumerateArray().Single(u => u.GetProperty("userName").GetString() == "truongkhoa.demo").GetProperty("id").GetString();
        var (_, head) = await _inside.SendJsonAsync(HttpMethod.Get, $"/api/v1/users/{headId}", admin);
        var roleIds = head.GetProperty("roles").EnumerateArray().Select(r => r.GetProperty("id").GetString()).Append(remote.GetProperty("id").GetString()).ToArray();
        var (updated, updatedBody) = await _inside.SendJsonAsync(HttpMethod.Put, $"/api/v1/users/{headId}", admin, new
        {
            fullName = head.GetProperty("fullName").GetString(),
            title = head.GetProperty("title").GetString(),
            departmentId = head.GetProperty("departmentId").GetString(),
            roleIds,
            additionalDepartmentIds = head.GetProperty("additionalDepartments").EnumerateArray().Select(d => d.GetProperty("id").GetString()).ToArray(),
        });
        Assert.True(updated == HttpStatusCode.OK, updatedBody.ToString());

        var leader = await _outside.LoginAsync("truongkhoa.demo", TestSettings.DemoPassword);
        Assert.Equal(HttpStatusCode.OK, leader.Status);
        var (me, meBody) = await _outside.SendJsonAsync(HttpMethod.Get, "/api/v1/auth/me", leader.AccessToken);
        Assert.Equal(HttpStatusCode.OK, me);
        Assert.Contains("access.remote", meBody.GetProperty("permissions").EnumerateArray().Select(p => p.GetString()));
        Assert.Equal(HttpStatusCode.OK, (await _outside.RefreshAsync(leader.RefreshCookie)).Status);

        // Nhật ký: lần lưu cấu hình, các lần đăng nhập bị chặn kèm địa chỉ máy.
        Assert.Equal(1, await CountAsync("SELECT COUNT(*) FROM dbo.AuditLogs WHERE Action = 'Settings.NetworkAccessUpdated'"));
        Assert.Equal(3, await CountAsync(
            $"SELECT COUNT(*) FROM dbo.AuditLogs WHERE Action = 'Auth.LoginFailed' AND Details LIKE '%outside_network%' AND IpAddress = '{Outside}'"));
    }

    [Fact]
    public async Task PatientSignsOnTheirOwnPhoneFromOutside_WhileStaffOutsideAreBlocked()
    {
        var admin = await _inside.LoginAsAdministratorAsync();
        await RestrictAsync(admin);

        // Tiếp đón (trong bệnh viện) lập phiếu CK-01 cho người bệnh demo (giả lập), tạo mã QR.
        var receptionist = (await _inside.LoginAsync("tiepdon.demo", TestSettings.DemoPassword)).AccessToken!;
        var (_, patients) = await _inside.SendJsonAsync(HttpMethod.Get, "/api/v1/patients?keyword=001085000001", receptionist);
        var patientId = patients.GetProperty("items")[0].GetProperty("id").GetString();
        var (_, available) = await _inside.SendJsonAsync(HttpMethod.Get, "/api/v1/consent-templates/available", receptionist);
        var templateId = available.EnumerateArray().Single(t => t.GetProperty("templateCode").GetString() == "CK-01").GetProperty("templateId").GetString();
        var (_, created) = await _inside.SendJsonAsync(HttpMethod.Post, "/api/v1/consent-forms", receptionist, new { patientId, templateId });
        var formId = created.GetProperty("id").GetString()!;
        var data = new
        {
            examType = "bhyt",
            insuranceNumber = "DN4790000000001",
            insuranceValidFrom = "2026-01-01",
            insuranceValidTo = "2026-12-31",
            primaryCareFacility = "Trạm Y tế Phường Mẫu",
            referralPaper = "no",
            acknowledged = true,
        };
        await _inside.SendJsonAsync(HttpMethod.Put, $"/api/v1/consent-forms/{formId}", receptionist, new { data, signerKind = "Patient" });
        Assert.Equal(HttpStatusCode.OK, (await _inside.SendJsonAsync(HttpMethod.Post, $"/api/v1/consent-forms/{formId}/submit", receptionist)).Status);
        var (_, link) = await _inside.SendJsonAsync(HttpMethod.Post, $"/api/v1/consent-forms/{formId}/remote-signing", receptionist);

        // Điện thoại người bệnh dùng 4G (ngoài mạng bệnh viện): mở mã, ký được như thường.
        var (opened, openedBody) = await _outside.SendJsonAsync(
            HttpMethod.Post, "/api/v1/remote-signing/claim", null, new { code = link.GetProperty("code").GetString(), dateOfBirth = "1985-03-12" });
        Assert.True(opened == HttpStatusCode.OK, openedBody.ToString());
        var (signed, signedBody) = await _outside.SendJsonAsync(
            HttpMethod.Post, $"/api/v1/consent-forms/{formId}/patient-signature", openedBody.GetProperty("token").GetString(),
            new { decision = "Agreed", image = Convert.ToBase64String(TestPng.Signature()), statement = "Tôi đã nghe, hiểu và đồng ý" });
        Assert.True(signed == HttpStatusCode.OK, signedBody.ToString());

        // Tài khoản tiếp đón mang ra ngoài thì không xem được trạng thái.
        var linkPath = $"/api/v1/remote-signing/{link.GetProperty("id").GetString()}";
        Assert.Equal(HttpStatusCode.Forbidden, await GetAsync(_outside, linkPath, receptionist));
        var (_, state) = await _inside.SendJsonAsync(HttpMethod.Get, linkPath, receptionist);
        Assert.Equal("Signed", state.GetProperty("state").GetString());
    }

    /// <summary>
    /// Quyết định 118: tài khoản đơn vị gửi mẫu là người ngoài bệnh viện, không có máy nào trong mạng bệnh viện. Đang giới hạn truy cập
    /// theo mạng, tài khoản quản trị vừa tạo (còn phải đổi mật khẩu tạm) vẫn đăng nhập và đổi mật khẩu từ ngoài được. Lúc chưa đổi mật
    /// khẩu, token chưa có quyền nào nhưng tài khoản vẫn chỉ gọi được endpoint của phiên đăng nhập và phân hệ gửi mẫu: endpoint chỉ cần
    /// đăng nhập của nhân viên (vai trò, danh mục quyền, khoa/phòng) không mở. Đổi xong thì lập phiếu được từ ngoài. Dữ liệu giả lập.
    /// </summary>
    [Fact]
    public async Task SampleUnitAccount_WithATemporaryPassword_SignsInFromOutside_AndIsScopedBeforeAndAfterChangingIt()
    {
        var admin = await _inside.LoginAsAdministratorAsync();
        await RestrictAsync(admin);

        var (_, roles) = await _inside.SendJsonAsync(HttpMethod.Get, "/api/v1/roles", admin);
        var unitRoleId = roles.EnumerateArray().Single(r => r.GetProperty("code").GetString() == "SAMPLE_UNIT").GetProperty("id").GetString();
        var (_, units) = await _inside.SendJsonAsync(HttpMethod.Get, "/api/v1/sample-units", admin);
        var unitId = units.EnumerateArray().Single(u => u.GetProperty("code").GetString() == "DV01").GetProperty("id").GetString();
        var (created, account) = await _inside.SendJsonAsync(HttpMethod.Post, "/api/v1/users", admin, new
        {
            userName = "donvi.moi",
            fullName = "Nhân viên Đơn vị Mới (giả lập)",
            roleIds = new[] { unitRoleId },
            sampleUnitId = unitId,
            password = "Mat-Khau-Tam-2026",
        });
        Assert.True(created == HttpStatusCode.Created, account.ToString());

        // Lần đăng nhập đầu từ ngoài: được, nhưng chưa có quyền nào và phải đổi mật khẩu.
        var first = await _outside.LoginAsync("donvi.moi", "Mat-Khau-Tam-2026");
        Assert.True(first.Status == HttpStatusCode.OK, first.Body.ToString());
        var (meStatus, me) = await _outside.SendJsonAsync(HttpMethod.Get, "/api/v1/auth/me", first.AccessToken);
        Assert.Equal(HttpStatusCode.OK, meStatus);
        Assert.True(me.GetProperty("mustChangePassword").GetBoolean());
        Assert.Empty(me.GetProperty("permissions").EnumerateArray());
        Assert.Equal(HttpStatusCode.OK, (await _outside.RefreshAsync(first.RefreshCookie)).Status);

        foreach (var path in new[] { "/api/v1/roles", "/api/v1/permissions", "/api/v1/departments", "/api/v1/sample-units", "/api/v1/users" })
        {
            var (status, problem) = await _outside.SendJsonAsync(HttpMethod.Get, path, first.AccessToken);
            Assert.True(status == HttpStatusCode.Forbidden, $"{path}: {status}");
            Assert.Equal("samples.unit_scope", problem.GetProperty("code").GetString());
        }

        // Chưa đổi mật khẩu thì chưa lập, chưa xem được phiếu.
        var (early, earlyProblem) = await _outside.SendJsonAsync(HttpMethod.Get, "/api/v1/sample-registrations", first.AccessToken);
        Assert.Equal(HttpStatusCode.Forbidden, early);
        Assert.Equal("samples.forbidden", earlyProblem.GetProperty("code").GetString());

        // Đổi mật khẩu từ ngoài: phiên mới có đủ hai quyền cố định của vai trò, lập phiếu được.
        var (changed, session) = await _outside.SendJsonAsync(
            HttpMethod.Post, "/api/v1/auth/change-password", first.AccessToken,
            new { currentPassword = "Mat-Khau-Tam-2026", newPassword = "Don-Vi-Gia-Lap-2026!" });
        Assert.True(changed == HttpStatusCode.OK, session.ToString());
        Assert.Equal(
            ["access.remote", "samples.register"],
            session.GetProperty("user").GetProperty("permissions").EnumerateArray().Select(p => p.GetString()).Order(StringComparer.Ordinal));
        var token = session.GetProperty("accessToken").GetString();
        var (contextStatus, context) = await _outside.SendJsonAsync(HttpMethod.Get, "/api/v1/sample-registrations/context", token);
        Assert.Equal(HttpStatusCode.OK, contextStatus);
        Assert.True(context.GetProperty("canRegister").GetBoolean());
        Assert.Equal("DV01", context.GetProperty("unit").GetProperty("code").GetString());
        var (registered, registration) = await _outside.SendJsonAsync(HttpMethod.Post, "/api/v1/sample-registrations", token, new
        {
            fullName = "Trần Thị Mẫu (giả lập)",
            gender = "Female",
            dateOfBirth = "1990-07-01",
            ethnicity = "Kinh",
            religion = "Không",
            permanentAddress = "Số 2 Đường Thử Nghiệm, Phường Mẫu (giả lập)",
            phoneNumber = "0900000456",
        });
        Assert.True(registered == HttpStatusCode.OK, registration.ToString());
        var (scoped, scopedProblem) = await _outside.SendJsonAsync(HttpMethod.Get, "/api/v1/roles", token);
        Assert.Equal(HttpStatusCode.Forbidden, scoped);
        Assert.Equal("samples.unit_scope", scopedProblem.GetProperty("code").GetString());

        // Nhân viên bệnh viện mới tạo (còn phải đổi mật khẩu) vẫn phải đăng nhập lần đầu trong bệnh viện, kể cả có vai trò dùng từ ngoài.
        var remoteRoleId = roles.EnumerateArray().Single(r => r.GetProperty("code").GetString() == "REMOTE_ACCESS").GetProperty("id").GetString();
        var (staffCreated, staff) = await _inside.SendJsonAsync(HttpMethod.Post, "/api/v1/users", admin, new
        {
            userName = "giamsat.moi",
            fullName = "Giám sát Mới (giả lập)",
            roleIds = new[] { remoteRoleId },
            password = "Mat-Khau-Tam-2026",
        });
        Assert.True(staffCreated == HttpStatusCode.Created, staff.ToString());
        Assert.Equal(HttpStatusCode.Forbidden, (await _outside.LoginAsync("giamsat.moi", "Mat-Khau-Tam-2026")).Status);
        Assert.Equal(HttpStatusCode.OK, (await _inside.LoginAsync("giamsat.moi", "Mat-Khau-Tam-2026")).Status);
    }

    [Fact]
    public async Task EmergencyDisable_ByDeletingTheEnabledRow_LetsEveryoneBackIn()
    {
        var admin = await _inside.LoginAsAdministratorAsync();
        await RestrictAsync(admin);
        Assert.Equal(HttpStatusCode.Forbidden, (await _outside.LoginAsync("dieuduong.demo", TestSettings.DemoPassword)).Status);

        await using (var connection = new SqlConnection(_factory.ConnectionString))
        {
            await connection.OpenAsync();
            await using var command = new SqlCommand("DELETE FROM dbo.SystemSettings WHERE [Key] = N'NetworkAccess.Enabled'", connection);
            Assert.Equal(1, await command.ExecuteNonQueryAsync());
        }

        Assert.Equal(HttpStatusCode.OK, (await _outside.LoginAsync("dieuduong.demo", TestSettings.DemoPassword)).Status);
        var (_, settings) = await _inside.SendJsonAsync(HttpMethod.Get, "/api/v1/settings/network-access", admin);
        Assert.False(settings.GetProperty("enabled").GetBoolean());
        Assert.Equal(2, settings.GetProperty("networks").GetArrayLength());
    }

    [Fact]
    public async Task OnlySettingsManagers_SeeOrChangeTheNetworkSettings()
    {
        var nurse = await _inside.LoginAsync("dieuduong.demo", TestSettings.DemoPassword);
        Assert.Equal(HttpStatusCode.Forbidden, await GetAsync(_inside, "/api/v1/settings/network-access", nurse.AccessToken));
        var (status, _) = await _inside.SendJsonAsync(
            HttpMethod.Put, "/api/v1/settings/network-access", nurse.AccessToken, new { enabled = true, networks = new[] { "192.168.0.0/16" } });
        Assert.Equal(HttpStatusCode.Forbidden, status);
        Assert.Equal(HttpStatusCode.Unauthorized, await GetAsync(_inside, "/api/v1/settings/network-access", null));
    }
}
