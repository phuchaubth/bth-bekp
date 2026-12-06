using System.Globalization;
using System.IO.Compression;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security;
using System.Text;
using System.Text.Json;
using Consent.Api.IntegrationTests.Infrastructure;
using Microsoft.Data.SqlClient;

namespace Consent.Api.IntegrationTests;

/// <summary>
/// Thu nhập tăng thêm, trang TH1, TH2 (quyết định 81e) qua API với SQL Server thật (migration <c>AddIncomeBonus</c>): Phòng TCCB lập nhóm,
/// ghi phần thu nhập tăng thêm của hồ sơ (Mã TCKT không trùng), lập bảng tháng khi mọi khoa/phòng đã có bảng chấm công được duyệt, sửa
/// dòng có lý do, chốt, mở chốt; nhập Mã TCKT từ Excel; Ban Giám đốc chỉ xem, nhân viên và người chấm công không mở được; tài khoản màn
/// hình không có trong danh sách; xóa nhóm còn hồ sơ của tài khoản đã xóa (khóa ngoại SET NULL). Tháng 3/2027 (kỳ 21/02–20/03/2027) để
/// test không phụ thuộc ngày chạy. Dữ liệu giả lập.
/// </summary>
[Collection(SqlServerCollection.Name)]
public sealed class BonusApiTests(SqlServerFixture sql) : IAsyncLifetime
{
    private const string TemporaryPassword = "Mat-Khau-Tam-2026";
    private const string NewPassword = "ThuNhap@DaDoi2026";
    private const string Bonus = "/api/v1/attendance/bonus";
    private const string Xlsx = "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet";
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

    private static string RoleId(JsonElement roles, string code) =>
        roles.EnumerateArray().Single(r => r.GetProperty("code").GetString() == code).GetProperty("id").GetString()!;

    /// <summary>Quản trị tạo tài khoản một vai trò, khoa chính; không đăng nhập.</summary>
    private async Task<string> AccountAsync(string admin, JsonElement roles, string userName, string roleCode, string? departmentId)
    {
        var (status, user) = await _client.SendJsonAsync(HttpMethod.Post, "/api/v1/users", admin, new
        {
            userName,
            fullName = $"{userName} (giả lập)",
            departmentId,
            roleIds = new[] { RoleId(roles, roleCode) },
            password = TemporaryPassword,
        });
        Assert.True(status == HttpStatusCode.Created, user.ToString());
        return user.GetProperty("id").GetString()!;
    }

    /// <summary>Tạo tài khoản, đổi mật khẩu bắt buộc lần đầu rồi đăng nhập. Trả về (mã truy cập, mã tài khoản).</summary>
    private async Task<(string Token, string Id)> SignedInAsync(string admin, JsonElement roles, string userName, string roleCode, string? departmentId)
    {
        var id = await AccountAsync(admin, roles, userName, roleCode, departmentId);
        var login = await _client.LoginAsync(userName, TemporaryPassword);
        using var request = new HttpRequestMessage(HttpMethod.Post, "/api/v1/auth/change-password")
        {
            Content = JsonContent.Create(new { currentPassword = TemporaryPassword, newPassword = NewPassword }),
        };
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", login.AccessToken);
        using var response = await _client.SendAsync(request);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return ((await _client.LoginAsync(userName, NewPassword)).AccessToken!, id);
    }

    private async Task<string> DepartmentAsync(string admin, string code, string name)
    {
        var (status, department) = await _client.SendJsonAsync(HttpMethod.Post, "/api/v1/departments", admin, new { code, name });
        Assert.True(status is HttpStatusCode.OK or HttpStatusCode.Created, department.ToString());
        return department.GetProperty("id").GetString()!;
    }

    /// <summary>Gọi API, bắt buộc thành công, trả về nội dung.</summary>
    private async Task<JsonElement> OkAsync(HttpMethod method, string path, string token, object? body = null)
    {
        var (status, json) = await _client.SendJsonAsync(method, path, token, body);
        Assert.True(status == HttpStatusCode.OK, $"{method} {path}: {(int)status} {json}");
        return json;
    }

    /// <summary>Gọi API, bắt buộc lỗi đúng mã HTTP, trả về nội dung lỗi (ProblemDetails).</summary>
    private async Task<JsonElement> FailAsync(HttpStatusCode expected, HttpMethod method, string path, string token, object? body = null)
    {
        var (status, json) = await _client.SendJsonAsync(method, path, token, body);
        Assert.True(status == expected, $"{method} {path}: {(int)status} {json}");
        return json;
    }

    private static string? Code(JsonElement problem) => problem.GetProperty("code").GetString();

    private static string FieldError(JsonElement problem, string field) => problem.GetProperty("errors").GetProperty(field)[0].GetString()!;

    private async Task<HttpResponseMessage> DownloadAsync(string url, string token)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, url);
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        return await _client.SendAsync(request);
    }

    private static string[] SheetNames(byte[] workbook)
    {
        using var zip = new ZipArchive(new MemoryStream(workbook), ZipArchiveMode.Read);
        using var stream = zip.GetEntry("xl/workbook.xml")!.Open();
        return [.. System.Xml.Linq.XDocument.Load(stream).Descendants().Where(e => e.Name.LocalName == "sheet").Select(e => e.Attribute("name")!.Value)];
    }

    private async Task ExecuteAsync(string sqlText)
    {
        await using var connection = new SqlConnection(_factory.ConnectionString);
        await connection.OpenAsync();
        await using var command = new SqlCommand(sqlText, connection);
        await command.ExecuteNonQueryAsync();
    }

    private async Task<int> CountAsync(string sqlText)
    {
        await using var connection = new SqlConnection(_factory.ConnectionString);
        await connection.OpenAsync();
        await using var command = new SqlCommand(sqlText, connection);
        return Convert.ToInt32(await command.ExecuteScalarAsync(), CultureInfo.InvariantCulture);
    }

    /// <summary>Người chấm công tạo bảng chấm công tháng 3/2027 của khoa, ghi ô (cả hai buổi), gửi; Phòng TCCB duyệt.</summary>
    private async Task ApprovedTimesheetAsync(string keeper, string hr, string departmentId, string userId, string code, IEnumerable<DateOnly> days)
    {
        var sheet = await OkAsync(HttpMethod.Post, "/api/v1/attendance/sheets", keeper, new { departmentId, year = 2027, month = 3 });
        var id = sheet.GetProperty("id").GetString();
        var cells = days
            .SelectMany(d => new[] { "Morning", "Afternoon" }.Select(half => new { userId, date = d.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture), half, code }))
            .ToArray();
        await OkAsync(HttpMethod.Put, $"/api/v1/attendance/sheets/{id}/marks", keeper, new { cells });
        await OkAsync(HttpMethod.Post, $"/api/v1/attendance/sheets/{id}/submit", keeper);
        await OkAsync(HttpMethod.Post, $"/api/v1/attendance/sheets/{id}/approve", hr);
    }

    private static IEnumerable<JsonElement> Rows(JsonElement month) =>
        month.GetProperty("sheet").GetProperty("pages").EnumerateArray()
            .SelectMany(p => p.GetProperty("groups").EnumerateArray())
            .SelectMany(g => g.GetProperty("rows").EnumerateArray());

    private static JsonElement RowOf(JsonElement month, string userId) => Rows(month).Single(r => r.GetProperty("userId").GetString() == userId);

    /// <summary>Trang: tên các nhóm và mã tài khoản theo thứ tự dòng.</summary>
    private static string[] Layout(JsonElement page) =>
    [
        .. page.GetProperty("groups").EnumerateArray().Select(g =>
            g.GetProperty("groupName").GetString() + ": "
            + string.Join(", ", g.GetProperty("rows").EnumerateArray().Select(r => $"{r.GetProperty("number").GetInt32()}.{r.GetProperty("userId").GetString()}"))),
    ];

    [Fact]
    public async Task HrBuildsEditsLocks_DirectorViews_OthersForbidden_FinanceCodesImported_GroupDeleteSetsNull()
    {
        var admin = await _client.LoginAsAdministratorAsync();
        var (_, roles) = await _client.SendJsonAsync(HttpMethod.Get, "/api/v1/roles", admin);
        var wardId = await DepartmentAsync(admin, "TNNOI", "Khoa Nội TNTT (giả lập)");
        var labId = await DepartmentAsync(admin, "TNXN", "Khoa Xét nghiệm TNTT (giả lập)");

        // Khoa/phòng demo ngưng dùng: chỉ hai khoa của test cần có bảng chấm công được duyệt.
        await ExecuteAsync($"UPDATE dbo.Departments SET IsActive = 0 WHERE Id NOT IN ('{wardId}', '{labId}')");
        var (wardKeeper, wardKeeperId) = await SignedInAsync(admin, roles, "chamcong.tnnoi", "ATTENDANCE_KEEPER", wardId);
        var (labKeeper, labKeeperId) = await SignedInAsync(admin, roles, "chamcong.tnxn", "ATTENDANCE_KEEPER", labId);
        var (nurse, nurseId) = await SignedInAsync(admin, roles, "dieuduong.tnnoi", "NURSE", wardId);
        var techId = await AccountAsync(admin, roles, "kythuat.tnxn", "NURSE", labId);
        var screenId = await AccountAsync(admin, roles, "manhinh.tnnoi", "CRITICAL_DISPLAY", wardId);
        var (hr, _) = await SignedInAsync(admin, roles, "tccb.tntt", "ATTENDANCE_HR", null);
        var (director, _) = await SignedInAsync(admin, roles, "giamdoc.tntt", "ATTENDANCE_DIRECTOR", null);

        // Quyền: nhân viên, người chấm công không mở được; Ban Giám đốc xem, không sửa.
        await FailAsync(HttpStatusCode.Forbidden, HttpMethod.Get, $"{Bonus}/options", nurse);
        await FailAsync(HttpStatusCode.Forbidden, HttpMethod.Get, $"{Bonus}/staff", wardKeeper);
        Assert.False((await OkAsync(HttpMethod.Get, $"{Bonus}/options", director)).GetProperty("canManage").GetBoolean());
        Assert.True((await OkAsync(HttpMethod.Get, $"{Bonus}/options", hr)).GetProperty("canManage").GetBoolean());
        await FailAsync(HttpStatusCode.Forbidden, HttpMethod.Post, $"{Bonus}/groups", director, new { name = "Nhóm (giả lập)", page = "Th1", sortOrder = 1 });

        // Nhóm: khoa Nội ở khối lâm sàng (TH1), khoa Xét nghiệm ở khối cận lâm sàng (TH2), nhóm hợp đồng không có khoa.
        var clinicalId = (await OkAsync(HttpMethod.Post, $"{Bonus}/groups", hr,
            new { name = "Khối lâm sàng TNTT (giả lập)", page = "Th1", sortOrder = 10, departmentIds = new[] { wardId } })).GetProperty("id").GetString();
        var contractId = (await OkAsync(HttpMethod.Post, $"{Bonus}/groups", hr,
            new { name = "Hợp đồng TNTT (giả lập)", page = "Th1", sortOrder = 20, departmentIds = Array.Empty<string>() })).GetProperty("id").GetString();
        await OkAsync(HttpMethod.Post, $"{Bonus}/groups", hr,
            new { name = "Khối cận lâm sàng TNTT (giả lập)", page = "Th2", sortOrder = 10, departmentIds = new[] { labId } });
        var taken = await FailAsync(HttpStatusCode.BadRequest, HttpMethod.Post, $"{Bonus}/groups", hr,
            new { name = "Khối khác (giả lập)", page = "Th2", sortOrder = 1, departmentIds = new[] { wardId } });
        Assert.StartsWith("Khoa Nội TNTT (giả lập) đã thuộc nhóm Khối lâm sàng TNTT (giả lập)", FieldError(taken, "departmentIds"), StringComparison.Ordinal);
        Assert.Equal(
            ["Khối lâm sàng TNTT (giả lập)", "Hợp đồng TNTT (giả lập)", "Khối cận lâm sàng TNTT (giả lập)"],
            (await OkAsync(HttpMethod.Get, $"{Bonus}/groups", director)).EnumerateArray().Select(g => g.GetProperty("name").GetString()));

        // Phần thu nhập tăng thêm của hồ sơ: điều dưỡng hợp đồng hưởng 0,7, nhóm riêng; Mã TCKT viết hoa, không trùng.
        var saved = await OkAsync(HttpMethod.Put, $"{Bonus}/staff/{nurseId}", hr,
            new { financeCode = " tc-101 ", bonusRate = 0.7m, terminationDate = (string?)null, bonusGroupId = contractId });
        Assert.Equal(
            ("TC-101", 0.7m, "Hợp đồng TNTT (giả lập)", "Khoa Nội TNTT (giả lập)"),
            (saved.GetProperty("financeCode").GetString(), saved.GetProperty("bonusRate").GetDecimal(), saved.GetProperty("bonusGroupName").GetString(),
             saved.GetProperty("departmentName").GetString()));
        var duplicate = await FailAsync(HttpStatusCode.BadRequest, HttpMethod.Put, $"{Bonus}/staff/{techId}", hr,
            new { financeCode = "TC-101", bonusRate = 1m, terminationDate = (string?)null, bonusGroupId = (string?)null });
        Assert.Equal("Mã TCKT TC-101 đang là của dieuduong.tnnoi (giả lập).", FieldError(duplicate, "financeCode"));
        await OkAsync(HttpMethod.Put, $"{Bonus}/staff/{techId}", hr,
            new { financeCode = (string?)null, bonusRate = 1m, terminationDate = (string?)null, bonusGroupId = (string?)null });
        await FailAsync(HttpStatusCode.Forbidden, HttpMethod.Put, $"{Bonus}/staff/{techId}", director,
            new { financeCode = (string?)null, bonusRate = 1m, terminationDate = (string?)null, bonusGroupId = (string?)null });
        await FailAsync(HttpStatusCode.NotFound, HttpMethod.Put, $"{Bonus}/staff/{screenId}", hr,
            new { financeCode = (string?)null, bonusRate = 1m, terminationDate = (string?)null, bonusGroupId = (string?)null });

        // Danh sách nhân viên (Ban Giám đốc xem): có nhân viên các khoa, không có tài khoản màn hình.
        var staff = (await OkAsync(HttpMethod.Get, $"{Bonus}/staff", director)).EnumerateArray().ToList();
        var listed = staff.Select(s => s.GetProperty("userId").GetString()).ToList();
        Assert.Contains(nurseId, listed);
        Assert.Contains(techId, listed);
        Assert.Contains(labKeeperId, listed);
        Assert.DoesNotContain(screenId, listed);
        var listedNurse = staff.Single(s => s.GetProperty("userId").GetString() == nurseId);
        Assert.Equal(("TC-101", "Hợp đồng TNTT (giả lập)"), (listedNurse.GetProperty("financeCode").GetString(), listedNurse.GetProperty("bonusGroupName").GetString()));

        // Chưa có bảng chấm công được duyệt: chưa lập được, nêu tên khoa.
        var before = await OkAsync(HttpMethod.Get, $"{Bonus}/months/2027/3", hr);
        Assert.Equal(("2027-02-21", "2027-03-20"), (before.GetProperty("fromDate").GetString(), before.GetProperty("toDate").GetString()));
        Assert.Equal(JsonValueKind.Null, before.GetProperty("sheet").ValueKind);
        Assert.Equal(
            ["Khoa Nội TNTT (giả lập):", "Khoa Xét nghiệm TNTT (giả lập):"],
            before.GetProperty("pending").EnumerateArray().Select(p => $"{p.GetProperty("departmentName").GetString()}:{p.GetProperty("status").GetString()}"));
        Assert.Equal("bonus.pending", Code(await FailAsync(HttpStatusCode.UnprocessableEntity, HttpMethod.Post, $"{Bonus}/build", hr, new { year = 2027, month = 3 })));

        // Bảng chấm công được duyệt: điều dưỡng nghỉ không lương thứ Hai 01/03/2027; kỹ thuật viên nghỉ thai sản cả kỳ.
        await ApprovedTimesheetAsync(wardKeeper, hr, wardId, nurseId, "NKL", [new DateOnly(2027, 3, 1)]);
        await ApprovedTimesheetAsync(labKeeper, hr, labId, techId, "TS", Enumerable.Range(0, 28).Select(i => new DateOnly(2027, 2, 21).AddDays(i)));
        await FailAsync(HttpStatusCode.Forbidden, HttpMethod.Post, $"{Bonus}/build", director, new { year = 2027, month = 3 });

        var built = await OkAsync(HttpMethod.Post, $"{Bonus}/build", hr, new { year = 2027, month = 3 });

        Assert.Empty(built.GetProperty("pending").EnumerateArray());
        var pages = built.GetProperty("sheet").GetProperty("pages");
        Assert.Equal(("Th1", "Th2"), (pages[0].GetProperty("page").GetString(), pages[1].GetProperty("page").GetString()));
        Assert.Equal([$"Khối lâm sàng TNTT (giả lập): 1.{wardKeeperId}", $"Hợp đồng TNTT (giả lập): 1.{nurseId}"], Layout(pages[0]));
        Assert.Equal([$"Khối cận lâm sàng TNTT (giả lập): 1.{labKeeperId}, 2.{techId}"], Layout(pages[1]));
        var nurseRow = RowOf(built, nurseId);
        Assert.Equal(
            (0.7m, 1m, "Nghỉ không hưởng lương 1 ngày", "TC-101", "Khoa Nội TNTT (giả lập)"),
            (nurseRow.GetProperty("rate").GetDecimal(), nurseRow.GetProperty("excludedDays").GetDecimal(), nurseRow.GetProperty("note").GetString(),
             nurseRow.GetProperty("financeCode").GetString(), nurseRow.GetProperty("departmentName").GetString()));
        var techRow = RowOf(built, techId);
        Assert.Equal(
            (0.5m, 0m, true, "Nghỉ thai sản hưởng BHXH cả kỳ"),
            (techRow.GetProperty("rate").GetDecimal(), techRow.GetProperty("excludedDays").GetDecimal(), techRow.GetProperty("fullPeriod").GetBoolean(),
             techRow.GetProperty("note").GetString()));
        var th1 = pages[0].GetProperty("summary");
        Assert.Equal((2, 1, 1m), (th1.GetProperty("people").GetInt32(), th1.GetProperty("peopleWithExcludedDays").GetInt32(), th1.GetProperty("excludedDays").GetDecimal()));
        Assert.Equal(
            ["1:1", "0.7:1"],
            th1.GetProperty("rates").EnumerateArray().Select(r =>
                r.GetProperty("rate").GetDecimal().ToString("0.##", CultureInfo.InvariantCulture) + ":" + r.GetProperty("people").GetInt32().ToString(CultureInfo.InvariantCulture)));
        Assert.DoesNotContain(Rows(built), r => r.GetProperty("userId").GetString() == screenId);

        // Sửa dòng: số ngày khác số tự tính phải ghi lý do; Ban Giám đốc không sửa được.
        var rowPath = $"{Bonus}/months/2027/3/rows/{nurseRow.GetProperty("id").GetString()}";
        var noReason = await FailAsync(HttpStatusCode.BadRequest, HttpMethod.Put, rowPath, hr,
            new { rate = 0.7m, rateNote = (string?)null, excludedDays = 0.5m, excludedReason = (string?)null, note = (string?)null });
        Assert.True(noReason.GetProperty("errors").TryGetProperty("excludedReason", out _), noReason.ToString());
        await FailAsync(HttpStatusCode.Forbidden, HttpMethod.Put, rowPath, director,
            new { rate = 0.7m, rateNote = (string?)null, excludedDays = 0.5m, excludedReason = "Bù nửa ngày (giả lập)", note = (string?)null });
        var edited = RowOf(await OkAsync(HttpMethod.Put, rowPath, hr,
            new { rate = 0.7m, rateNote = (string?)null, excludedDays = 0.5m, excludedReason = "Bù nửa ngày (giả lập)", note = (string?)null }), nurseId);
        Assert.Equal(
            (0.5m, 1m, "Bù nửa ngày (giả lập)", "tccb.tntt (giả lập)"),
            (edited.GetProperty("excludedDays").GetDecimal(), edited.GetProperty("autoExcludedDays").GetDecimal(), edited.GetProperty("excludedReason").GetString(),
             edited.GetProperty("editedByName").GetString()));

        // Chốt: không lập lại, không sửa được; Ban Giám đốc xem bảng đã chốt; mở chốt phải ghi lý do.
        await FailAsync(HttpStatusCode.Forbidden, HttpMethod.Post, $"{Bonus}/months/2027/3/lock", director);
        Assert.Equal("Locked", (await OkAsync(HttpMethod.Post, $"{Bonus}/months/2027/3/lock", hr)).GetProperty("sheet").GetProperty("status").GetString());
        Assert.Equal("bonus.locked", Code(await FailAsync(HttpStatusCode.UnprocessableEntity, HttpMethod.Post, $"{Bonus}/build", hr, new { year = 2027, month = 3 })));
        var viewed = await OkAsync(HttpMethod.Get, $"{Bonus}/months/2027/3", director);
        Assert.Equal(("Locked", false, 0.5m), (viewed.GetProperty("sheet").GetProperty("status").GetString(), viewed.GetProperty("canManage").GetBoolean(),
            RowOf(viewed, nurseId).GetProperty("excludedDays").GetDecimal()));
        // Xuất: Excel hai trang tính TH1, TH2; PDF; file bảng chấm công toàn viện có thêm TH1, TH2 khi đã chốt (người chấm công khoa thì không).
        await FailAsync(HttpStatusCode.Forbidden, HttpMethod.Get, $"{Bonus}/months/2027/3/export?format=xlsx", nurse);
        Assert.Equal("Chọn định dạng xlsx hoặc pdf.", FieldError(await FailAsync(HttpStatusCode.BadRequest, HttpMethod.Get, $"{Bonus}/months/2027/3/export", hr), "format"));
        await FailAsync(HttpStatusCode.NotFound, HttpMethod.Get, $"{Bonus}/months/2027/2/export?format=pdf", director);
        using (var excel = await DownloadAsync($"{Bonus}/months/2027/3/export?format=xlsx", director))
        {
            Assert.Equal(HttpStatusCode.OK, excel.StatusCode);
            Assert.Equal("thu-nhap-tang-them-2027-03.xlsx", excel.Content.Headers.ContentDisposition?.FileName?.Trim('"'));
            Assert.True(excel.Headers.CacheControl?.NoStore);
            Assert.Equal(["TH1", "TH2"], SheetNames(await excel.Content.ReadAsByteArrayAsync()));
        }

        using (var pdf = await DownloadAsync($"{Bonus}/months/2027/3/export?format=pdf", hr))
        {
            Assert.Equal(HttpStatusCode.OK, pdf.StatusCode);
            Assert.Equal("application/pdf", pdf.Content.Headers.ContentType?.MediaType);
            Assert.Equal("thu-nhap-tang-them-2027-03.pdf", pdf.Content.Headers.ContentDisposition?.FileName?.Trim('"'));
            Assert.Equal("%PDF"u8.ToArray(), (await pdf.Content.ReadAsByteArrayAsync())[..4]);
        }

        using (var all = await DownloadAsync("/api/v1/attendance/sheets/export?year=2027&month=3", hr))
        {
            Assert.Equal(["Bảng chấm công", "Ký hiệu", "TH1", "TH2"], SheetNames(await all.Content.ReadAsByteArrayAsync()));
        }

        using (var own = await DownloadAsync("/api/v1/attendance/sheets/export?year=2027&month=3", wardKeeper))
        {
            Assert.Equal(["Bảng chấm công", "Ký hiệu"], SheetNames(await own.Content.ReadAsByteArrayAsync()));
        }

        await FailAsync(HttpStatusCode.BadRequest, HttpMethod.Post, $"{Bonus}/months/2027/3/unlock", hr, new { reason = " " });
        var unlocked = (await OkAsync(HttpMethod.Post, $"{Bonus}/months/2027/3/unlock", hr, new { reason = "Sửa Mã TCKT (giả lập)" })).GetProperty("sheet");
        Assert.Equal(("Draft", "Sửa Mã TCKT (giả lập)"), (unlocked.GetProperty("status").GetString(), unlocked.GetProperty("unlockReason").GetString()));

        // Nhập Mã TCKT từ Excel theo mã nhân viên (ghi ở hồ sơ phép năm): kiểm tra trước, rồi nhập tất cả.
        await ExecuteAsync($"UPDATE dbo.EmployeeProfiles SET EmployeeCode = N'NV-101' WHERE UserId = '{nurseId}'");
        await ExecuteAsync($"UPDATE dbo.EmployeeProfiles SET EmployeeCode = N'NV-102' WHERE UserId = '{techId}'");
        var file = $"data:{Xlsx};base64,{Convert.ToBase64String(Workbook(["Mã nhân viên", "Họ tên", "Mã TCKT"], ["nv-101", "Điều dưỡng (giả lập)", "TC-201"], ["NV-102", "Kỹ thuật viên (giả lập)", "tc-202"]))}";
        await FailAsync(HttpStatusCode.Forbidden, HttpMethod.Post, $"{Bonus}/staff/finance-codes/import", director, new { fileName = "ma-tckt.xlsx", contentBase64 = file, commit = true });
        var preview = await OkAsync(HttpMethod.Post, $"{Bonus}/staff/finance-codes/import", hr, new { fileName = "ma-tckt.xlsx", contentBase64 = file, commit = false });
        Assert.False(preview.GetProperty("imported").GetBoolean());
        Assert.Empty(preview.GetProperty("errors").EnumerateArray());
        Assert.Equal(
            ["2|NV-101|TC-101|TC-201", "3|NV-102||TC-202"],
            preview.GetProperty("rows").EnumerateArray().Select(r =>
                $"{r.GetProperty("row").GetInt32()}|{r.GetProperty("employeeCode").GetString()}|{r.GetProperty("oldFinanceCode").GetString()}|{r.GetProperty("financeCode").GetString()}"));
        Assert.True((await OkAsync(HttpMethod.Post, $"{Bonus}/staff/finance-codes/import", hr, new { fileName = "ma-tckt.xlsx", contentBase64 = file, commit = true }))
            .GetProperty("imported").GetBoolean());
        var codes = (await OkAsync(HttpMethod.Get, $"{Bonus}/staff", hr)).EnumerateArray()
            .Where(s => s.GetProperty("userId").GetString() is var id && (id == nurseId || id == techId))
            .Select(s => s.GetProperty("financeCode").GetString())
            .Order(StringComparer.Ordinal);
        Assert.Equal(["TC-201", "TC-202"], codes);

        // Nhóm còn người chọn làm nhóm riêng không xóa được; người đó bị xóa tài khoản thì xóa được, hồ sơ của họ bỏ nhóm (SET NULL).
        var spareDepartmentId = await DepartmentAsync(admin, "TNTAM", "Khoa tạm TNTT (giả lập)");
        var tempId = (await OkAsync(HttpMethod.Post, $"{Bonus}/groups", hr,
            new { name = "Nhóm tạm TNTT (giả lập)", page = "Th2", sortOrder = 30, departmentIds = new[] { spareDepartmentId } })).GetProperty("id").GetString();
        var goneId = await AccountAsync(admin, roles, "daxoa.tnnoi", "NURSE", wardId);
        await OkAsync(HttpMethod.Put, $"{Bonus}/staff/{goneId}", hr,
            new { financeCode = "TC-999", bonusRate = 1m, terminationDate = (string?)null, bonusGroupId = tempId });
        Assert.Equal("bonus.group.in_use", Code(await FailAsync(HttpStatusCode.UnprocessableEntity, HttpMethod.Delete, $"{Bonus}/groups/{tempId}", hr)));
        Assert.Equal(HttpStatusCode.NoContent, (await _client.SendJsonAsync(HttpMethod.Post, $"/api/v1/users/{goneId}/lock", admin)).Status);
        Assert.Equal(HttpStatusCode.NoContent, (await _client.SendJsonAsync(HttpMethod.Delete, $"/api/v1/users/{goneId}", admin)).Status);
        Assert.Equal(0, (await OkAsync(HttpMethod.Get, $"{Bonus}/groups", hr)).EnumerateArray().Single(g => g.GetProperty("id").GetString() == tempId)
            .GetProperty("peopleCount").GetInt32());
        await FailAsync(HttpStatusCode.Forbidden, HttpMethod.Delete, $"{Bonus}/groups/{tempId}", director);
        Assert.Equal(HttpStatusCode.NoContent, (await _client.SendJsonAsync(HttpMethod.Delete, $"{Bonus}/groups/{tempId}", hr)).Status);
        Assert.Equal(1, await CountAsync($"SELECT COUNT(*) FROM dbo.EmployeeProfiles WHERE UserId = '{goneId}' AND BonusGroupId IS NULL AND FinanceCode = N'TC-999'"));
        Assert.Equal(0, await CountAsync($"SELECT COUNT(*) FROM dbo.BonusGroupDepartments WHERE GroupId = '{tempId}'"));
        Assert.Equal(2, await CountAsync($"SELECT COUNT(*) FROM dbo.BonusGroups WHERE Id IN ('{clinicalId}', '{contractId}')"));

        // Ký hiệu: mức hưởng khi nghỉ cả kỳ mặc định của thai sản là 0,5.
        var symbols = (await OkAsync(HttpMethod.Get, "/api/v1/attendance/symbols", hr)).EnumerateArray().ToList();
        Assert.Equal(0.5m, symbols.Single(s => s.GetProperty("code").GetString() == "TS").GetProperty("fullPeriodBonusRate").GetDecimal());
        Assert.Equal(JsonValueKind.Null, symbols.Single(s => s.GetProperty("code").GetString() == "O").GetProperty("fullPeriodBonusRate").ValueKind);
    }

    /// <summary>File .xlsx tối giản như bảng tính khác tạo: một trang, chữ trong ô (inline string), không định dạng.</summary>
    private static byte[] Workbook(params string?[][] rows)
    {
        const string main = "http://schemas.openxmlformats.org/spreadsheetml/2006/main";
        const string rel = "http://schemas.openxmlformats.org/officeDocument/2006/relationships";
        var sheet = new StringBuilder($"<worksheet xmlns=\"{main}\"><sheetData>");
        for (var r = 0; r < rows.Length; r++)
        {
            sheet.Append(CultureInfo.InvariantCulture, $"<row r=\"{r + 1}\">");
            for (var c = 0; c < rows[r].Length; c++)
            {
                if (rows[r][c] is { } value)
                {
                    sheet.Append(CultureInfo.InvariantCulture,
                        $"<c r=\"{(char)('A' + c)}{r + 1}\" t=\"inlineStr\"><is><t xml:space=\"preserve\">{SecurityElement.Escape(value)}</t></is></c>");
                }
            }

            sheet.Append("</row>");
        }

        sheet.Append("</sheetData></worksheet>");
        using var stream = new MemoryStream();
        using (var zip = new ZipArchive(stream, ZipArchiveMode.Create, leaveOpen: true))
        {
            void Part(string path, string xml)
            {
                using var writer = new StreamWriter(zip.CreateEntry(path).Open(), new UTF8Encoding(false));
                writer.Write(xml);
            }

            Part("xl/workbook.xml", $"<workbook xmlns=\"{main}\" xmlns:r=\"{rel}\"><sheets><sheet name=\"Mã TCKT\" sheetId=\"1\" r:id=\"rId1\"/></sheets></workbook>");
            Part("xl/_rels/workbook.xml.rels",
                $"<Relationships xmlns=\"http://schemas.openxmlformats.org/package/2006/relationships\"><Relationship Id=\"rId1\" Type=\"{rel}/worksheet\" Target=\"worksheets/sheet1.xml\"/></Relationships>");
            Part("xl/worksheets/sheet1.xml", sheet.ToString());
        }

        return stream.ToArray();
    }
}
