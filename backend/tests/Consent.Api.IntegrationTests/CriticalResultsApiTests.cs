using System.Globalization;
using System.Net;
using System.Net.Http.Headers;
using System.Text.Json;
using System.Text.Json.Nodes;
using Consent.Api.IntegrationTests.Infrastructure;
using Consent.Application.Abstractions;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Consent.Api.IntegrationTests;

/// <summary>
/// Kết quả nguy cấp (quyết định 60) qua API, với SQL Server thật: KTV khoa HSH gọi điện xong ghi kết quả kèm lần báo; màn hình
/// theo dõi tại khoa Nội thấy tên viết tắt, không mở được hồ sơ; điều dưỡng khoa Nội xác nhận đã nhận, bác sĩ ghi hướng xử trí bằng
/// tài khoản của mình; KTV hủy hồ sơ báo nhầm; QLCL sửa thông số, xem dashboard; sổ và PDF sổ; số hồ sơ lấy từ sequence; mọi thay
/// đổi có trong nhật ký hệ thống; "Lưu, gọi sau" báo ngay trên phần mềm, KTV gọi sau để ghi người nhận (quyết định 68). Dữ liệu
/// giả lập.
/// </summary>
[Collection(SqlServerCollection.Name)]
public sealed class CriticalResultsApiTests(SqlServerFixture sql) : IAsyncLifetime
{
    private const string Base = "/api/v1/critical-results";
    private static readonly TimeSpan Vietnam = TimeSpan.FromHours(7);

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

    private async Task<string> LoginAsync(string userName) => (await _client.LoginAsync(userName, TestSettings.DemoPassword)).AccessToken!;

    /// <summary>Lùi giờ cập nhật cuối của hồ sơ <paramref name="days"/> ngày (như đã qua thời gian giữ trên bàn làm việc).</summary>
    private async Task AgeAsync(string id, int days)
    {
        await using var connection = new SqlConnection(_factory.ConnectionString);
        await connection.OpenAsync();
        await using var command = new SqlCommand("UPDATE CriticalResults SET UpdatedAtUtc = DATEADD(day, -@days, SYSDATETIMEOFFSET()) WHERE Id = @id", connection);
        command.Parameters.Add("@days", System.Data.SqlDbType.Int).Value = days;
        command.Parameters.Add("@id", System.Data.SqlDbType.UniqueIdentifier).Value = Guid.Parse(id);
        Assert.Equal(1, await command.ExecuteNonQueryAsync());
    }

    private async Task<Guid> DepartmentIdAsync(string code)
    {
        await using var connection = new SqlConnection(_factory.ConnectionString);
        await connection.OpenAsync();
        await using var command = new SqlCommand("SELECT Id FROM Departments WHERE Code = @code", connection);
        command.Parameters.Add("@code", System.Data.SqlDbType.NVarChar, 50).Value = code;
        return (Guid)(await command.ExecuteScalarAsync())!;
    }

    [Fact]
    public async Task LabCallsThenRecords_WardConfirms_DoctorActs_ScreenSeesInitials_QualityReviews_AllAudited()
    {
        var lab = await LoginAsync("ktv.demo");
        var nurse = await LoginAsync("dieuduong.demo");
        var doctor = await LoginAsync("bacsi.demo");
        var screen = await LoginAsync("manhinh.demo");
        var quality = await LoginAsync("qlcl.demo");
        var reception = await LoginAsync("tiepdon.demo");
        var hsh = await DepartmentIdAsync("HSH");
        var noi = await DepartmentIdAsync("NOI");

        // Danh mục demo: bốn mục giả lập; người không có quyền kết quả nguy cấp không xem được.
        var (_, tests) = await _client.SendJsonAsync(HttpMethod.Get, $"{Base}/tests", lab);
        var catalog = tests.EnumerateArray().ToList();
        Assert.Equal(4, catalog.Count);
        Assert.All(catalog, t => Assert.EndsWith("(giả lập)", t.GetProperty("name").GetString(), StringComparison.Ordinal));
        var potassium = catalog.Single(t => t.GetProperty("name").GetString() == "Kali (K+) (giả lập)").GetProperty("id").GetString();
        Assert.Equal(HttpStatusCode.Forbidden, (await _client.SendJsonAsync(HttpMethod.Get, $"{Base}/tests", reception)).Status);

        // KTV gọi điện xong mới ghi: kết quả 5 phút trước, báo 3 phút trước (hồ sơ báo nhầm có kết quả 4 phút trước, chưa báo).
        var now = DateTimeOffset.UtcNow;
        var resultDay = DateOnly.FromDateTime(now.AddMinutes(-5).ToOffset(Vietnam).DateTime);
        var month = resultDay.ToString("yyyy-MM", CultureInfo.InvariantCulture);
        object Record(string name, int minutesAgo, bool called) => new
        {
            sendingDepartmentId = hsh,
            testId = potassium,
            patient = new
            {
                code = "NB-GL-0001", fullName = name, dateOfBirth = "1960-01-02", gender = "Female", address = "Ấp Mẫu (giả lập)",
                source = "Manual",
            },
            value = "6,9",
            unit = "mmol/L",
            orderDate = resultDay.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
            resultAtUtc = now.AddMinutes(-minutesAgo),
            urgent = false,
            notification = called
                ? new
                {
                    receivingDepartmentId = noi, method = "Phone", notifiedAtUtc = now.AddMinutes(-3), receiverName = "Điều dưỡng nghe máy (giả lập)",
                    readBackCorrect = true, incorrectReadBacks = 0, repeatedTwice = false,
                }
                : null,
        };

        Assert.Equal(HttpStatusCode.Forbidden, (await _client.SendJsonAsync(HttpMethod.Post, Base, nurse, Record("Người Bệnh Giả Lập", 5, true))).Status);
        var (createStatus, created) = await _client.SendJsonAsync(HttpMethod.Post, Base, lab, Record("Người Bệnh Giả Lập", 5, true));
        Assert.True(createStatus == HttpStatusCode.OK, created.ToString());
        var id = created.GetProperty("id").GetString();
        var (_, mistaken) = await _client.SendJsonAsync(HttpMethod.Post, Base, lab, Record("Người Bệnh Nhầm", 4, false));
        var mistakenId = mistaken.GetProperty("id").GetString();
        var year = now.ToOffset(Vietnam).Year;
        Assert.Equal(
            ($"KQNC-{year}-000001", "AwaitingAcknowledgement", $"KQNC-{year}-000002", "AwaitingNotification"),
            (created.GetProperty("number").GetString(), created.GetProperty("status").GetString(),
                mistaken.GetProperty("number").GetString(), mistaken.GetProperty("status").GetString()));
        var (invalidStatus, invalid) = await _client.SendJsonAsync(HttpMethod.Post, Base, lab, Record(" ", 4, false));
        Assert.Equal((HttpStatusCode.UnprocessableEntity, "critical.rule"), (invalidStatus, invalid.GetProperty("code").GetString()));

        // Màn hình theo dõi tại khoa Nội: tên viết tắt, không mở được hồ sơ. KTV thấy một hồ sơ chưa báo.
        var (_, screenAlerts) = await _client.SendJsonAsync(HttpMethod.Get, $"{Base}/alerts", screen);
        var alert = Assert.Single(screenAlerts.GetProperty("awaitingAcknowledgement").EnumerateArray());
        Assert.Equal((id, "N.B.G.L", "…0001"), (alert.GetProperty("id").GetString(), alert.GetProperty("patientName").GetString(), alert.GetProperty("patientCodeTail").GetString()));
        Assert.Equal(15, screenAlerts.GetProperty("settings").GetProperty("pollSeconds").GetInt32());
        Assert.Equal(HttpStatusCode.NotFound, (await _client.SendJsonAsync(HttpMethod.Get, $"{Base}/{id}", screen)).Status);
        Assert.Equal(HttpStatusCode.Forbidden, (await _client.SendJsonAsync(HttpMethod.Get, $"{Base}/alerts", reception)).Status);
        var (_, labAlerts) = await _client.SendJsonAsync(HttpMethod.Get, $"{Base}/alerts", lab);
        Assert.Equal(1, labAlerts.GetProperty("awaitingNotification").GetInt32());
        // Màn hình theo dõi (quyết định 66): QLCL xem mọi khoa, một khoa; tài khoản màn hình chỉ khoa của mình.
        var (everyStatus, every) = await _client.SendJsonAsync(HttpMethod.Get, $"{Base}/alerts?allDepartments=true", quality);
        Assert.True(everyStatus == HttpStatusCode.OK, every.ToString());
        Assert.Equal(id, Assert.Single(every.GetProperty("awaitingAcknowledgement").EnumerateArray()).GetProperty("id").GetString());
        Assert.Equal("Toàn viện", Assert.Single(every.GetProperty("receivingDepartmentNames").EnumerateArray()).GetString());
        var (_, oneWard) = await _client.SendJsonAsync(HttpMethod.Get, $"{Base}/alerts?departmentId={noi}", quality);
        Assert.Single(oneWard.GetProperty("awaitingAcknowledgement").EnumerateArray());
        Assert.Equal(HttpStatusCode.Forbidden, (await _client.SendJsonAsync(HttpMethod.Get, $"{Base}/alerts?departmentId={hsh}", screen)).Status);
        Assert.Equal(HttpStatusCode.Forbidden, (await _client.SendJsonAsync(HttpMethod.Get, $"{Base}/alerts?allDepartments=true", screen)).Status);

        // Điều dưỡng khoa Nội xác nhận đã nhận; chỉ bác sĩ ghi được hướng xử trí.
        var (ackStatus, acknowledged) = await _client.SendJsonAsync(HttpMethod.Post, $"{Base}/{id}/acknowledge", nurse);
        Assert.True(ackStatus == HttpStatusCode.OK, acknowledged.ToString());
        Assert.Equal(
            ("AwaitingAction", "Điều dưỡng Demo"),
            (acknowledged.GetProperty("status").GetString(), acknowledged.GetProperty("acknowledgedByName").GetString()));
        var action = new { summary = "Ngưng thuốc giữ kali, làm lại điện giải đồ (giả lập)", recordedInMedicalRecord = true };
        Assert.Equal(HttpStatusCode.Forbidden, (await _client.SendJsonAsync(HttpMethod.Post, $"{Base}/{id}/action", nurse, action)).Status);
        var (actStatus, acted) = await _client.SendJsonAsync(HttpMethod.Post, $"{Base}/{id}/action", doctor, action);
        Assert.True(actStatus == HttpStatusCode.OK, acted.ToString());
        Assert.Equal(
            ("Completed", "Bác sĩ Demo", true),
            (acted.GetProperty("status").GetString(), acted.GetProperty("actionByName").GetString(), acted.GetProperty("actedOnTime").GetBoolean()));

        // KTV hủy hồ sơ báo nhầm (chưa báo khoa nào): bắt buộc lý do.
        Assert.Equal(
            HttpStatusCode.UnprocessableEntity,
            (await _client.SendJsonAsync(HttpMethod.Post, $"{Base}/{mistakenId}/cancel", lab, new { reason = " ", receivingDepartmentInformed = false })).Status);
        var (_, cancelled) = await _client.SendJsonAsync(
            HttpMethod.Post, $"{Base}/{mistakenId}/cancel", lab, new { reason = "Nhập nhầm người bệnh (giả lập)", receivingDepartmentInformed = false });
        Assert.Equal("Cancelled", cancelled.GetProperty("status").GetString());

        // Bàn làm việc hai khoa.
        var (_, sent) = await _client.SendJsonAsync(HttpMethod.Get, $"{Base}/sent", lab);
        Assert.Equal(2, sent.GetProperty("items").GetArrayLength());
        var (_, received) = await _client.SendJsonAsync(HttpMethod.Get, $"{Base}/received", nurse);
        Assert.Equal(id, Assert.Single(received.GetProperty("items").EnumerateArray()).GetProperty("id").GetString());

        // QLCL sửa thông số (KTV không sửa được; báo sắp quá hạn phải ít hơn thời hạn); hồ sơ đã ghi giữ thời hạn cũ.
        var (_, settings) = await _client.SendJsonAsync(HttpMethod.Get, $"{Base}/settings", quality);
        var values = JsonNode.Parse(settings.GetProperty("values").GetRawText())!.AsObject();
        values["notifyMinutes"] = 15;
        Assert.Equal(HttpStatusCode.Forbidden, (await _client.SendJsonAsync(HttpMethod.Put, $"{Base}/settings", lab, values)).Status);
        var (putStatus, updated) = await _client.SendJsonAsync(HttpMethod.Put, $"{Base}/settings", quality, values);
        Assert.True(putStatus == HttpStatusCode.OK, updated.ToString());
        Assert.Equal(
            (15, "QLCL Demo (qlcl.demo)"),
            (updated.GetProperty("values").GetProperty("notifyMinutes").GetInt32(), updated.GetProperty("updatedBy").GetString()));
        values["warnMinutes"] = 20;
        var (badStatus, bad) = await _client.SendJsonAsync(HttpMethod.Put, $"{Base}/settings", quality, values);
        Assert.Equal(HttpStatusCode.BadRequest, badStatus);
        Assert.True(bad.GetProperty("errors").TryGetProperty("warnMinutes", out _), bad.ToString());
        var (_, kept) = await _client.SendJsonAsync(HttpMethod.Get, $"{Base}/{id}", quality);
        Assert.Equal(10, kept.GetProperty("notifyDeadlineMinutes").GetInt32());

        // Dashboard chỉ cho QLCL: một hồ sơ báo đúng hạn, một hồ sơ hủy đếm riêng.
        Assert.Equal(HttpStatusCode.Forbidden, (await _client.SendJsonAsync(HttpMethod.Get, $"{Base}/dashboard?month={month}", lab)).Status);
        var (dashboardStatus, dashboard) = await _client.SendJsonAsync(HttpMethod.Get, $"{Base}/dashboard?month={month}", quality);
        Assert.True(dashboardStatus == HttpStatusCode.OK, dashboard.ToString());
        var kpis = dashboard.GetProperty("kpis");
        Assert.Equal((1, 1), (kpis.GetProperty("total").GetInt32(), kpis.GetProperty("cancelled").GetInt32()));
        Assert.Equal(100.0, kpis.GetProperty("notifyOnTime").GetProperty("percent").GetDouble());
        Assert.Equal(12, dashboard.GetProperty("trend").GetArrayLength());
        // Dashboard một khoa (quyết định 64): khoa Nội chỉ có hồ sơ được báo cho khoa; khoa không có thì báo lỗi ô departmentId.
        var (wardStatus, ward) = await _client.SendJsonAsync(HttpMethod.Get, $"{Base}/dashboard?month={month}&departmentId={noi}", quality);
        Assert.True(wardStatus == HttpStatusCode.OK, ward.ToString());
        Assert.Equal(noi, ward.GetProperty("departmentId").GetGuid());
        Assert.Equal((1, 0), (ward.GetProperty("kpis").GetProperty("total").GetInt32(), ward.GetProperty("kpis").GetProperty("cancelled").GetInt32()));
        var (unknownStatus, unknown) = await _client.SendJsonAsync(HttpMethod.Get, $"{Base}/dashboard?month={month}&departmentId={Guid.NewGuid()}", quality);
        Assert.Equal(HttpStatusCode.BadRequest, unknownStatus);
        Assert.True(unknown.GetProperty("errors").TryGetProperty("departmentId", out _), unknown.ToString());
        // Tài khoản của khoa (quyết định 65): dashboard của khoa mình; khoa khác, toàn viện thì không có quyền.
        var (ownStatus, own) = await _client.SendJsonAsync(HttpMethod.Get, $"{Base}/dashboard?month={month}&departmentId={hsh}", lab);
        Assert.True(ownStatus == HttpStatusCode.OK, own.ToString());
        Assert.Equal((hsh, 1), (own.GetProperty("departmentId").GetGuid(), own.GetProperty("kpis").GetProperty("total").GetInt32()));
        var (nurseStatus, nurseView) = await _client.SendJsonAsync(HttpMethod.Get, $"{Base}/dashboard?month={month}&departmentId={noi}", nurse);
        Assert.True(nurseStatus == HttpStatusCode.OK, nurseView.ToString());
        Assert.Equal(HttpStatusCode.Forbidden, (await _client.SendJsonAsync(HttpMethod.Get, $"{Base}/dashboard?month={month}&departmentId={noi}", lab)).Status);
        Assert.Equal(HttpStatusCode.Forbidden, (await _client.SendJsonAsync(HttpMethod.Get, $"{Base}/dashboard?month={month}&departmentId={hsh}", nurse)).Status);

        // Sổ ST01 của khoa HSH (dòng hủy đánh dấu); điều dưỡng không xem sổ của khoa HSH.
        var bookUrl = $"{Base}/logbook?form=Laboratory&departmentId={hsh}&month={month}";
        var (_, book) = await _client.SendJsonAsync(HttpMethod.Get, bookUrl, lab);
        Assert.Equal("QT-KQNC/ST01", book.GetProperty("code").GetString());
        Assert.Equal([false, true], book.GetProperty("rows").EnumerateArray().Select(r => r.GetProperty("cancelled").GetBoolean()));
        Assert.Equal(HttpStatusCode.Forbidden, (await _client.SendJsonAsync(HttpMethod.Get, bookUrl, nurse)).Status);

        // PDF sổ ST02 của khoa Nội.
        foreach (var (token, expected) in new[] { (nurse, HttpStatusCode.OK), (reception, HttpStatusCode.Forbidden) })
        {
            using var request = new HttpRequestMessage(HttpMethod.Get, $"{Base}/logbook/pdf?form=Clinical&departmentId={noi}&month={month}");
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
            using var pdf = await _client.SendAsync(request);
            Assert.Equal(expected, pdf.StatusCode);
            if (expected == HttpStatusCode.OK)
            {
                Assert.Equal("application/pdf", pdf.Content.Headers.ContentType?.MediaType);
                Assert.Equal($"ket-qua-nguy-cap-so-ST02-{month}.pdf", pdf.Content.Headers.ContentDisposition?.FileNameStar);
                Assert.Equal("%PDF"u8.ToArray(), (await pdf.Content.ReadAsByteArrayAsync())[..4]);
            }
        }

        // Không có lệnh xóa: hồ sơ hủy còn nguyên; mọi lần ghi, báo, xác nhận, xử trí, hủy, sửa thông số, in sổ có trong nhật ký.
        await using var connection = new SqlConnection(_factory.ConnectionString);
        await connection.OpenAsync();
        await using (var rows = new SqlCommand("SELECT COUNT(*), SUM(CASE WHEN Status = 'Cancelled' THEN 1 ELSE 0 END) FROM CriticalResults", connection))
        await using (var reader = await rows.ExecuteReaderAsync())
        {
            Assert.True(await reader.ReadAsync());
            Assert.Equal((2, 1), (reader.GetInt32(0), reader.GetInt32(1)));
        }

        await using var audit = new SqlCommand(
            "SELECT COALESCE(EntityType, ''), Action, COUNT(*) FROM AuditLogs "
            + "WHERE EntityType LIKE 'Critical%' OR Action LIKE 'CriticalResults.%' GROUP BY EntityType, Action",
            connection);
        var counts = new Dictionary<string, int>(StringComparer.Ordinal);
        await using (var auditReader = await audit.ExecuteReaderAsync())
        {
            while (await auditReader.ReadAsync())
            {
                counts[$"{auditReader.GetString(0)}.{auditReader.GetString(1)}"] = auditReader.GetInt32(2);
            }
        }

        Assert.Equal(2, counts.GetValueOrDefault("CriticalResult.Create"));
        Assert.True(counts.GetValueOrDefault("CriticalResult.Update") >= 3, string.Join(", ", counts));
        Assert.Equal(1, counts.GetValueOrDefault("CriticalNotification.Create"));
        Assert.Equal(1, counts.GetValueOrDefault(".CriticalResults.SettingsUpdated"));
        Assert.Equal(1, counts.GetValueOrDefault(".CriticalResults.LogbookPrinted"));
    }

    /// <summary>
    /// Quyết định 134: một lần ghi nhận nhiều chỉ số. Hồ sơ lưu chỉ số đầu và các chỉ số ghi thêm (bảng CriticalResultItems), đọc lại
    /// đủ và đúng thứ tự ở hồ sơ, bàn làm việc, cảnh báo và sổ; chỉ số khác mẫu sổ thì từ chối, không lưu gì.
    /// </summary>
    [Fact]
    public async Task OneRecordWithSeveralIndicators_IsStoredAndShownEverywhere_OtherLogbookRejected()
    {
        var lab = await LoginAsync("ktv.demo");
        var nurse = await LoginAsync("dieuduong.demo");
        var hsh = await DepartmentIdAsync("HSH");
        var noi = await DepartmentIdAsync("NOI");
        var (_, tests) = await _client.SendJsonAsync(HttpMethod.Get, $"{Base}/tests", lab);
        string TestId(string name) => tests.EnumerateArray().Single(t => t.GetProperty("name").GetString() == name).GetProperty("id").GetString()!;
        var now = DateTimeOffset.UtcNow;
        var resultDay = DateOnly.FromDateTime(now.AddMinutes(-6).ToOffset(Vietnam).DateTime);
        object Record(params object[] additionalItems) => new
        {
            sendingDepartmentId = hsh,
            testId = TestId("Kali (K+) (giả lập)"),
            patient = new
            {
                code = "NB-GL-0134", fullName = "Người Bệnh Nhiều Chỉ Số", dateOfBirth = "1970-03-04", gender = "Male", address = "Ấp Mẫu (giả lập)",
                source = "Manual",
            },
            value = "6,9",
            unit = "mmol/L",
            orderDate = resultDay.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
            resultAtUtc = now.AddMinutes(-6),
            additionalItems,
            notification = new
            {
                receivingDepartmentId = noi, method = "Phone", notifiedAtUtc = now.AddMinutes(-4), receiverName = "Người nghe máy (giả lập)",
                readBackCorrect = true, incorrectReadBacks = 0, repeatedTwice = false,
            },
        };

        var (otherBookStatus, otherBook) = await _client.SendJsonAsync(
            HttpMethod.Post, Base, lab, Record(new { testId = TestId("Cấy máu (giả lập)"), value = "Dương tính (giả lập)" }));
        Assert.True(otherBookStatus == HttpStatusCode.UnprocessableEntity, otherBook.ToString());
        Assert.Equal(
            HttpStatusCode.BadRequest,
            (await _client.SendJsonAsync(HttpMethod.Post, Base, lab, Record(new { testId = Guid.NewGuid(), value = "1", unit = "x" }))).Status);

        var (status, created) = await _client.SendJsonAsync(HttpMethod.Post, Base, lab, Record(
            new { testId = TestId("Tiểu cầu (PLT) (giả lập)"), value = "8", unit = "K/µL" },
            new { testId = TestId("Siêu âm tim (giả lập)"), value = "Suy tim cấp (giả lập)" }));
        Assert.True(status == HttpStatusCode.OK, created.ToString());
        var id = created.GetProperty("id").GetString();
        static List<(string?, string?, string?)> Items(JsonElement record) =>
            [.. record.GetProperty("additionalItems").EnumerateArray().Select(i => (
                i.GetProperty("testName").GetString(), i.GetProperty("value").GetString(), i.GetProperty("unit").GetString()))];
        List<(string?, string?, string?)> expected = [("Tiểu cầu (PLT) (giả lập)", "8", "K/µL"), ("Siêu âm tim (giả lập)", "Suy tim cấp (giả lập)", null)];
        Assert.Equal(("Kali (K+) (giả lập)", "6,9"), (created.GetProperty("testName").GetString(), created.GetProperty("value").GetString()));
        Assert.Equal(expected, Items(created));

        // Đọc lại từ CSDL: khoa nhận mở hồ sơ, bàn làm việc khoa báo, cảnh báo của khoa nhận.
        var (_, detail) = await _client.SendJsonAsync(HttpMethod.Get, $"{Base}/{id}", nurse);
        Assert.Equal(expected, Items(detail));
        var (_, sent) = await _client.SendJsonAsync(HttpMethod.Get, $"{Base}/sent", lab);
        Assert.Equal(expected, Items(sent.GetProperty("items").EnumerateArray().Single(r => r.GetProperty("id").GetString() == id)));
        var (_, alerts) = await _client.SendJsonAsync(HttpMethod.Get, $"{Base}/alerts", nurse);
        Assert.Equal(
            expected, Items(alerts.GetProperty("awaitingAcknowledgement").EnumerateArray().Single(r => r.GetProperty("id").GetString() == id)));

        // Sổ ST01: một dòng, mỗi chỉ số một dòng trong ô.
        var month = resultDay.ToString("yyyy-MM", CultureInfo.InvariantCulture);
        var (_, book) = await _client.SendJsonAsync(HttpMethod.Get, $"{Base}/logbook?form=Laboratory&departmentId={hsh}&month={month}", lab);
        var row = book.GetProperty("rows").EnumerateArray()
            .Single(r => r.GetProperty("cells")[1].GetString()!.StartsWith("Người Bệnh Nhiều Chỉ Số", StringComparison.Ordinal));
        Assert.Equal("Kali (K+) (giả lập)\nTiểu cầu (PLT) (giả lập)\nSiêu âm tim (giả lập)", row.GetProperty("cells")[2].GetString());
        Assert.Equal("6,9\n8\nSuy tim cấp (giả lập)", row.GetProperty("cells")[3].GetString());

        // Một lần xác nhận, một hướng xử trí cho cả hồ sơ.
        var (_, acknowledged) = await _client.SendJsonAsync(HttpMethod.Post, $"{Base}/{id}/acknowledge", nurse);
        Assert.Equal("AwaitingAction", acknowledged.GetProperty("status").GetString());
        Assert.Equal(expected, Items(acknowledged));
    }

    /// <summary>Khoa nhận trả lại lần báo không đúng khoa; khoa báo báo lại đúng khoa (lần báo 2).</summary>
    [Fact]
    public async Task WrongDepartmentReturnsTheCall_LabCallsAgain()
    {
        var lab = await LoginAsync("ktv.demo");
        var nurse = await LoginAsync("dieuduong.demo");
        var hsh = await DepartmentIdAsync("HSH");
        var noi = await DepartmentIdAsync("NOI");
        var kkb = await DepartmentIdAsync("KKB");
        var (_, tests) = await _client.SendJsonAsync(HttpMethod.Get, $"{Base}/tests", lab);
        var platelet = tests.EnumerateArray().Single(t => t.GetProperty("name").GetString() == "Tiểu cầu (PLT) (giả lập)").GetProperty("id").GetString();
        var now = DateTimeOffset.UtcNow;
        object Call(Guid ward, int minutesAgo) => new
        {
            receivingDepartmentId = ward, method = "Phone", notifiedAtUtc = now.AddMinutes(-minutesAgo), receiverName = "Người nghe máy (giả lập)",
            readBackCorrect = true, incorrectReadBacks = 1, repeatedTwice = false,
        };

        var (status, created) = await _client.SendJsonAsync(HttpMethod.Post, Base, lab, new
        {
            sendingDepartmentId = hsh,
            testId = platelet,
            patient = new
            {
                code = "NB-GL-0002", fullName = "Người Bệnh Chuyển Khoa", dateOfBirth = "1975-05-06", gender = "Male", address = "Ấp Mẫu (giả lập)",
                source = "Manual",
            },
            value = "8",
            unit = "K/µL",
            orderDate = DateOnly.FromDateTime(now.AddMinutes(-6).ToOffset(Vietnam).DateTime).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
            resultAtUtc = now.AddMinutes(-6),
            notification = Call(noi, 5),
        });
        Assert.True(status == HttpStatusCode.OK, created.ToString());
        var id = created.GetProperty("id").GetString();

        Assert.Equal(HttpStatusCode.UnprocessableEntity, (await _client.SendJsonAsync(HttpMethod.Post, $"{Base}/{id}/reject", nurse, new { reason = "" })).Status);
        var (_, rejected) = await _client.SendJsonAsync(HttpMethod.Post, $"{Base}/{id}/reject", nurse, new { reason = "Người bệnh không nằm khoa Nội (giả lập)" });
        Assert.Equal("AwaitingNotification", rejected.GetProperty("status").GetString());
        Assert.Equal(HttpStatusCode.NotFound, (await _client.SendJsonAsync(HttpMethod.Get, $"{Base}/{id}", nurse)).Status);
        var (_, again) = await _client.SendJsonAsync(HttpMethod.Post, $"{Base}/{id}/notifications", lab, Call(kkb, 1));

        Assert.Equal("AwaitingAcknowledgement", again.GetProperty("status").GetString());
        var attempts = again.GetProperty("notifications").EnumerateArray().ToList();
        Assert.Equal([1, 2], attempts.Select(n => n.GetProperty("attemptNo").GetInt32()));
        Assert.Equal("Người bệnh không nằm khoa Nội (giả lập)", attempts[0].GetProperty("rejectReason").GetString());
        Assert.Equal("Khoa Khám bệnh", again.GetProperty("receivingDepartmentName").GetString());
    }
    /// <summary>"Lưu, gọi sau" (quyết định 68): khoa nhận được báo ngay trên phần mềm; KTV gọi sau để ghi người nhận thông tin.</summary>
    [Fact]
    public async Task SaveCallLater_WardIsAlertedAtOnce_LabRecordsTheCallLater_StaysOnLabDeskUntilCalled()
    {
        var lab = await LoginAsync("ktv.demo");
        var nurse = await LoginAsync("dieuduong.demo");
        var doctor = await LoginAsync("bacsi.demo");
        var hsh = await DepartmentIdAsync("HSH");
        var noi = await DepartmentIdAsync("NOI");
        var (_, tests) = await _client.SendJsonAsync(HttpMethod.Get, $"{Base}/tests", lab);
        var potassium = tests.EnumerateArray().Single(t => t.GetProperty("name").GetString() == "Kali (K+) (giả lập)").GetProperty("id").GetString();
        var now = DateTimeOffset.UtcNow;

        var (status, created) = await _client.SendJsonAsync(HttpMethod.Post, Base, lab, new
        {
            sendingDepartmentId = hsh,
            testId = potassium,
            patient = new
            {
                code = "NB-GL-0003", fullName = "Người Bệnh Gọi Sau", dateOfBirth = "1970-03-04", gender = "Female", address = "Ấp Mẫu (giả lập)",
                source = "Manual",
            },
            value = "6,9",
            unit = "mmol/L",
            orderDate = DateOnly.FromDateTime(now.AddMinutes(-3).ToOffset(Vietnam).DateTime).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
            resultAtUtc = now.AddMinutes(-3),
            notification = new { receivingDepartmentId = noi, method = "App" },
        });
        Assert.True(status == HttpStatusCode.OK, created.ToString());
        var id = created.GetProperty("id").GetString();
        var first = Assert.Single(created.GetProperty("notifications").EnumerateArray());
        Assert.Equal(
            ("AwaitingAcknowledgement", true, true),
            (created.GetProperty("status").GetString(), created.GetProperty("callPending").GetBoolean(),
                created.GetProperty("can").GetProperty("confirmCall").GetBoolean()));
        Assert.Equal(
            ("App", JsonValueKind.Null, true),
            (first.GetProperty("method").GetString(), first.GetProperty("receiverName").ValueKind, first.GetProperty("callPending").GetBoolean()));

        // Điều dưỡng khoa Nội thấy cảnh báo ngay và xác nhận đã nhận; không ghi được cuộc gọi thay khoa báo.
        var (_, alerts) = await _client.SendJsonAsync(HttpMethod.Get, $"{Base}/alerts", nurse);
        var alert = Assert.Single(alerts.GetProperty("awaitingAcknowledgement").EnumerateArray());
        Assert.Equal(
            (id, true, JsonValueKind.Null),
            (alert.GetProperty("id").GetString(), alert.GetProperty("callPending").GetBoolean(), alert.GetProperty("receiverName").ValueKind));
        var call = new
        {
            method = "Phone", calledAtUtc = now, receiverName = "Điều dưỡng nghe máy sau (giả lập)", readBackCorrect = true, incorrectReadBacks = 0,
            repeatedTwice = false,
        };
        Assert.Equal(HttpStatusCode.Forbidden, (await _client.SendJsonAsync(HttpMethod.Post, $"{Base}/{id}/call", nurse, call)).Status);
        var (ackStatus, acknowledged) = await _client.SendJsonAsync(HttpMethod.Post, $"{Base}/{id}/acknowledge", nurse);
        Assert.True(ackStatus == HttpStatusCode.OK, acknowledged.ToString());

        // Bác sĩ xử trí ngay: hồ sơ hoàn tất nhưng còn chờ gọi xác nhận, vẫn ở bàn làm việc của khoa báo.
        var (actStatus, acted) = await _client.SendJsonAsync(
            HttpMethod.Post, $"{Base}/{id}/action", doctor, new { summary = "Xử trí theo phác đồ (giả lập)", recordedInMedicalRecord = true });
        Assert.True(actStatus == HttpStatusCode.OK, acted.ToString());
        Assert.Equal(("Completed", true), (acted.GetProperty("status").GetString(), acted.GetProperty("callPending").GetBoolean()));

        // Hai ngày sau (quá 24 giờ giữ trên bàn làm việc), chưa gọi xác nhận: hồ sơ vẫn ở bàn làm việc khoa báo.
        await AgeAsync(id!, days: 2);
        var (_, sent) = await _client.SendJsonAsync(HttpMethod.Get, $"{Base}/sent", lab);
        var onDesk = Assert.Single(sent.GetProperty("items").EnumerateArray(), r => r.GetProperty("id").GetString() == id);
        Assert.True(onDesk.GetProperty("can").GetProperty("confirmCall").GetBoolean());

        // KTV gọi được: người nhận phải đọc lại chính xác; ghi một lần.
        Assert.Equal(
            HttpStatusCode.UnprocessableEntity,
            (await _client.SendJsonAsync(HttpMethod.Post, $"{Base}/{id}/call", lab, call with { readBackCorrect = false })).Status);
        var (callStatus, called) = await _client.SendJsonAsync(HttpMethod.Post, $"{Base}/{id}/call", lab, call);
        Assert.True(callStatus == HttpStatusCode.OK, called.ToString());
        var confirmed = Assert.Single(called.GetProperty("notifications").EnumerateArray());
        Assert.Equal(
            ("Completed", false, false),
            (called.GetProperty("status").GetString(), called.GetProperty("callPending").GetBoolean(),
                called.GetProperty("can").GetProperty("confirmCall").GetBoolean()));
        Assert.Equal(
            ("Phone", "Điều dưỡng nghe máy sau (giả lập)", first.GetProperty("notifiedByName").GetString(), first.GetProperty("notifiedAtUtc").GetDateTimeOffset()),
            (confirmed.GetProperty("method").GetString(), confirmed.GetProperty("receiverName").GetString(),
                confirmed.GetProperty("callRecordedByName").GetString(), confirmed.GetProperty("notifiedAtUtc").GetDateTimeOffset()));
        Assert.Equal(JsonValueKind.String, confirmed.GetProperty("calledAtUtc").ValueKind);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, (await _client.SendJsonAsync(HttpMethod.Post, $"{Base}/{id}/call", lab, call)).Status);

        // Đã gọi xác nhận: hết thời gian giữ thì hồ sơ rời bàn làm việc như hồ sơ hoàn tất khác.
        await AgeAsync(id!, days: 2);
        var (_, later) = await _client.SendJsonAsync(HttpMethod.Get, $"{Base}/sent", lab);
        Assert.DoesNotContain(later.GetProperty("items").EnumerateArray(), r => r.GetProperty("id").GetString() == id);

        // Lưu trong SQL Server: cách báo đổi sang điện thoại, có người nhận, giờ gọi, người ghi; có trong nhật ký.
        await using var connection = new SqlConnection(_factory.ConnectionString);
        await connection.OpenAsync();
        await using (var row = new SqlCommand(
            "SELECT Method, ReceiverName, CalledAtUtc, CallRecordedByName, CallRecordedAtUtc FROM CriticalNotifications WHERE ResultId = @id", connection))
        {
            row.Parameters.Add("@id", System.Data.SqlDbType.UniqueIdentifier).Value = Guid.Parse(id!);
            await using var reader = await row.ExecuteReaderAsync();
            Assert.True(await reader.ReadAsync());
            Assert.Equal(("Phone", "Điều dưỡng nghe máy sau (giả lập)"), (reader.GetString(0), reader.GetString(1)));
            Assert.False(reader.IsDBNull(2));
            Assert.Equal(first.GetProperty("notifiedByName").GetString(), reader.GetString(3));
            Assert.False(reader.IsDBNull(4));
            Assert.False(await reader.ReadAsync());
        }

        await using var audit = new SqlCommand(
            "SELECT COUNT(*) FROM AuditLogs WHERE EntityType = 'CriticalNotification' AND Action = 'Update'", connection);
        Assert.Equal(1, (int)(await audit.ExecuteScalarAsync())!);
    }
    /// <summary>
    /// Lần báo trên phần mềm bị khoa nhận trả lại, khoa báo gọi lại rồi bác sĩ xử trí xong: lần báo bị trả lại không giữ hồ sơ ở bàn
    /// làm việc khoa báo (quyết định 68).
    /// </summary>
    [Fact]
    public async Task SaveCallLater_ReturnedByWard_CalledAgainAndCompleted_LeavesLabDeskAfterKeepHours()
    {
        var lab = await LoginAsync("ktv.demo");
        var nurse = await LoginAsync("dieuduong.demo");
        var doctor = await LoginAsync("bacsi.demo");
        var hsh = await DepartmentIdAsync("HSH");
        var noi = await DepartmentIdAsync("NOI");
        var (_, tests) = await _client.SendJsonAsync(HttpMethod.Get, $"{Base}/tests", lab);
        var potassium = tests.EnumerateArray().Single(t => t.GetProperty("name").GetString() == "Kali (K+) (giả lập)").GetProperty("id").GetString();
        var now = DateTimeOffset.UtcNow;

        var (status, created) = await _client.SendJsonAsync(HttpMethod.Post, Base, lab, new
        {
            sendingDepartmentId = hsh,
            testId = potassium,
            patient = new
            {
                code = "NB-GL-0004", fullName = "Người Bệnh Trả Lại Rồi Gọi", dateOfBirth = "1966-07-08", gender = "Male", address = "Ấp Mẫu (giả lập)",
                source = "Manual",
            },
            value = "2,1",
            unit = "mmol/L",
            orderDate = DateOnly.FromDateTime(now.AddMinutes(-4).ToOffset(Vietnam).DateTime).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
            resultAtUtc = now.AddMinutes(-4),
            notification = new { receivingDepartmentId = noi, method = "App" },
        });
        Assert.True(status == HttpStatusCode.OK, created.ToString());
        var id = created.GetProperty("id").GetString()!;

        // Khoa Nội trả lại lần báo trên phần mềm; KTV gọi được, ghi lần báo qua điện thoại (lần 2); bác sĩ xử trí xong.
        var (_, rejected) = await _client.SendJsonAsync(HttpMethod.Post, $"{Base}/{id}/reject", nurse, new { reason = "Thông tin chưa khớp (giả lập)" });
        Assert.Equal(("AwaitingNotification", false), (rejected.GetProperty("status").GetString(), rejected.GetProperty("callPending").GetBoolean()));
        var (_, called) = await _client.SendJsonAsync(HttpMethod.Post, $"{Base}/{id}/notifications", lab, new
        {
            receivingDepartmentId = noi, method = "Phone", notifiedAtUtc = now, receiverName = "Điều dưỡng nghe máy (giả lập)", readBackCorrect = true,
            incorrectReadBacks = 0, repeatedTwice = false,
        });
        Assert.Equal(["App", "Phone"], called.GetProperty("notifications").EnumerateArray().Select(n => n.GetProperty("method").GetString()));
        var (actStatus, acted) = await _client.SendJsonAsync(
            HttpMethod.Post, $"{Base}/{id}/action", doctor, new { summary = "Bù kali (giả lập)", recordedInMedicalRecord = true });
        Assert.True(actStatus == HttpStatusCode.OK, acted.ToString());
        Assert.Equal(("Completed", false), (acted.GetProperty("status").GetString(), acted.GetProperty("callPending").GetBoolean()));

        // Hai ngày sau: hồ sơ rời bàn làm việc khoa báo như hồ sơ hoàn tất khác.
        await AgeAsync(id, days: 2);
        var (_, sent) = await _client.SendJsonAsync(HttpMethod.Get, $"{Base}/sent", lab);
        Assert.DoesNotContain(sent.GetProperty("items").EnumerateArray(), r => r.GetProperty("id").GetString() == id);
    }

    /// <summary>Y lệnh điều trị giả lập trên HIS (quyết định 135).</summary>
    private sealed class StubTreatmentOrders : ITreatmentOrderSource
    {
        public TreatmentOrderSourceStatus Status { get; set; } = TreatmentOrderSourceStatus.Found;

        public List<ExternalTreatmentOrder> Orders { get; } = [];

        public Task<TreatmentOrderSourceResult> FindAsync(string patientCode, DateOnly from, DateOnly to, CancellationToken cancellationToken) =>
            Task.FromResult(new TreatmentOrderSourceResult(Status, Status == TreatmentOrderSourceStatus.Found ? [.. Orders] : []));
    }

    /// <summary>
    /// Quyết định 135 qua API với SQL Server thật: bác sĩ lưu tạm (ghi giờ đã nhận thông tin), xem y lệnh điều trị đọc từ HIS, chọn
    /// y lệnh rồi kết thúc: hướng xử trí và giờ xử trí lấy từ HIS, y lệnh lưu ở bảng CriticalResultOrders. Bật thông số bắt buộc
    /// chọn y lệnh thì kết thúc không có y lệnh phải kèm lý do.
    /// </summary>
    [Fact]
    public async Task DoctorSavesDraft_ChoosesHisOrders_OrFinishesWithAReason_WhenOrdersAreRequired()
    {
        var his = new StubTreatmentOrders();
        await using var factory = new DatabaseApiFactory(sql, testServices: services =>
        {
            services.RemoveAll<ITreatmentOrderSource>();
            services.AddSingleton<ITreatmentOrderSource>(his);
        });
        using var client = factory.CreateHttpsClient();
        async Task<string> Login(string userName) => (await client.LoginAsync(userName, TestSettings.DemoPassword)).AccessToken!;
        var lab = await Login("ktv.demo");
        var nurse = await Login("dieuduong.demo");
        var doctor = await Login("bacsi.demo");
        var quality = await Login("qlcl.demo");
        async Task<Guid> DepartmentId(string code)
        {
            await using var connection = new SqlConnection(factory.ConnectionString);
            await connection.OpenAsync();
            await using var command = new SqlCommand("SELECT Id FROM Departments WHERE Code = @code", connection);
            command.Parameters.Add("@code", System.Data.SqlDbType.NVarChar, 50).Value = code;
            return (Guid)(await command.ExecuteScalarAsync())!;
        }

        var hsh = await DepartmentId("HSH");
        var noi = await DepartmentId("NOI");
        var (_, tests) = await client.SendJsonAsync(HttpMethod.Get, $"{Base}/tests", lab);
        var potassium = tests.EnumerateArray().Single(t => t.GetProperty("name").GetString() == "Kali (K+) (giả lập)").GetProperty("id").GetString();
        var now = DateTimeOffset.UtcNow;
        var notifiedAt = now.AddMinutes(-6);
        async Task<string> RecordAsync(string code)
        {
            var (status, created) = await client.SendJsonAsync(HttpMethod.Post, Base, lab, new
            {
                sendingDepartmentId = hsh,
                testId = potassium,
                patient = new
                {
                    code, fullName = "Người Bệnh Y Lệnh (giả lập)", dateOfBirth = "1970-03-04", gender = "Male", address = "Ấp Mẫu (giả lập)",
                    source = "Manual",
                },
                value = "6,9",
                unit = "mmol/L",
                orderDate = DateOnly.FromDateTime(now.AddMinutes(-8).ToOffset(Vietnam).DateTime).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
                resultAtUtc = now.AddMinutes(-8),
                notification = new
                {
                    receivingDepartmentId = noi, method = "Phone", notifiedAtUtc = notifiedAt, receiverName = "Người nghe máy (giả lập)",
                    readBackCorrect = true, incorrectReadBacks = 0, repeatedTwice = false,
                },
            });
            Assert.True(status == HttpStatusCode.OK, created.ToString());
            return created.GetProperty("id").GetString()!;
        }

        DateTime Local(DateTimeOffset at) => at.ToOffset(Vietnam).DateTime;
        var orderedAt = now.AddMinutes(-3);
        his.Orders.Add(new("YL-GL-2", Local(now.AddMinutes(-1)), "Theo dõi điện tim (giả lập)", null));
        his.Orders.Add(new("YL-GL-1", Local(orderedAt), "Calci gluconat 10% (giả lập)", "BS Ra Y Lệnh (giả lập)"));
        his.Orders.Add(new("YL-GL-0", Local(now.AddMinutes(-30)), "Y lệnh có trước khi báo (giả lập)", null));
        var id = await RecordAsync("NB-GL-0135");

        // Điều dưỡng không xem y lệnh, không lưu tạm thay bác sĩ.
        Assert.Equal(HttpStatusCode.Forbidden, (await client.SendJsonAsync(HttpMethod.Get, $"{Base}/{id}/treatment-orders", nurse)).Status);
        Assert.Equal(HttpStatusCode.Forbidden, (await client.SendJsonAsync(HttpMethod.Post, $"{Base}/{id}/action-draft", nurse, new { note = "x" })).Status);

        var (draftStatus, draft) = await client.SendJsonAsync(HttpMethod.Post, $"{Base}/{id}/action-draft", doctor, new { note = "Đang khám (giả lập)" });
        Assert.True(draftStatus == HttpStatusCode.OK, draft.ToString());
        Assert.Equal("AwaitingAction", draft.GetProperty("status").GetString());
        Assert.Equal("Đang khám (giả lập)", draft.GetProperty("actionNote").GetString());
        var receivedAt = draft.GetProperty("doctorReceivedAtUtc").GetDateTimeOffset();
        Assert.InRange(receivedAt, now.AddMinutes(-1), DateTimeOffset.UtcNow.AddMinutes(1));
        var (_, alerts) = await client.SendJsonAsync(HttpMethod.Get, $"{Base}/alerts", nurse);
        Assert.Equal(
            receivedAt,
            alerts.GetProperty("awaitingAction").EnumerateArray().Single(r => r.GetProperty("id").GetString() == id).GetProperty("doctorReceivedAtUtc").GetDateTimeOffset());

        var (listStatus, listed) = await client.SendJsonAsync(HttpMethod.Get, $"{Base}/{id}/treatment-orders", doctor);
        Assert.Equal(HttpStatusCode.OK, listStatus);
        Assert.Equal("Found", listed.GetProperty("status").GetString());
        Assert.Equal(["YL-GL-1", "YL-GL-2"], listed.GetProperty("items").EnumerateArray().Select(o => o.GetProperty("orderId").GetString()));

        Assert.Equal(
            HttpStatusCode.UnprocessableEntity,
            (await client.SendJsonAsync(HttpMethod.Post, $"{Base}/{id}/action", doctor, new { recordedInMedicalRecord = true, orderIds = new[] { "YL-GL-0" } })).Status);
        var (actStatus, acted) = await client.SendJsonAsync(
            HttpMethod.Post, $"{Base}/{id}/action", doctor,
            new { recordedInMedicalRecord = true, orderIds = new[] { "YL-GL-2", "YL-GL-1" }, note = "Báo trưởng khoa (giả lập)" });
        Assert.True(actStatus == HttpStatusCode.OK, acted.ToString());

        // Đọc lại từ CSDL: giờ xử trí là giờ y lệnh sớm nhất trên HIS, đúng hạn tính theo giờ đó.
        var (_, detail) = await client.SendJsonAsync(HttpMethod.Get, $"{Base}/{id}", nurse);
        Assert.Equal("Completed", detail.GetProperty("status").GetString());
        Assert.Equal(
            "Calci gluconat 10% (giả lập); Theo dõi điện tim (giả lập). Ghi chú: Báo trưởng khoa (giả lập)", detail.GetProperty("actionSummary").GetString());
        Assert.InRange((detail.GetProperty("actionAtUtc").GetDateTimeOffset() - orderedAt).Duration(), TimeSpan.Zero, TimeSpan.FromSeconds(1));
        Assert.True(detail.GetProperty("actedOnTime").GetBoolean());
        Assert.Equal(receivedAt, detail.GetProperty("doctorReceivedAtUtc").GetDateTimeOffset());
        Assert.Equal(
            [("YL-GL-1", "Calci gluconat 10% (giả lập)", "BS Ra Y Lệnh (giả lập)"), ("YL-GL-2", "Theo dõi điện tim (giả lập)", null)],
            detail.GetProperty("orders").EnumerateArray().Select(o => (
                o.GetProperty("orderId").GetString(), o.GetProperty("content").GetString(), o.GetProperty("orderedBy").GetString())));
        await using (var connection = new SqlConnection(factory.ConnectionString))
        {
            await connection.OpenAsync();
            await using var count = new SqlCommand("SELECT COUNT(*) FROM CriticalResultOrders WHERE ResultId = @id", connection);
            count.Parameters.Add("@id", System.Data.SqlDbType.UniqueIdentifier).Value = Guid.Parse(id);
            Assert.Equal(2, (int)(await count.ExecuteScalarAsync())!);
        }

        // QLCL bật "bắt buộc chọn y lệnh"; HIS lỗi: không chọn được y lệnh thì phải ghi lý do.
        var (_, settings) = await client.SendJsonAsync(HttpMethod.Get, $"{Base}/settings", quality);
        var values = JsonNode.Parse(settings.GetProperty("values").GetRawText())!.AsObject();
        Assert.False(values["requireTreatmentOrder"]!.GetValue<bool>());
        values["requireTreatmentOrder"] = true;
        Assert.Equal(HttpStatusCode.OK, (await client.SendJsonAsync(HttpMethod.Put, $"{Base}/settings", quality, values)).Status);
        his.Status = TreatmentOrderSourceStatus.Unavailable;
        var second = await RecordAsync("NB-GL-0136");
        var (_, down) = await client.SendJsonAsync(HttpMethod.Get, $"{Base}/{second}/treatment-orders", doctor);
        Assert.Equal("Unavailable", down.GetProperty("status").GetString());
        Assert.Equal(
            HttpStatusCode.UnprocessableEntity,
            (await client.SendJsonAsync(HttpMethod.Post, $"{Base}/{second}/action", doctor, new { recordedInMedicalRecord = true, orderIds = new[] { "YL-GL-1" } })).Status);
        var (noReasonStatus, noReason) = await client.SendJsonAsync(
            HttpMethod.Post, $"{Base}/{second}/action", doctor, new { summary = "Làm lại xét nghiệm (giả lập)", recordedInMedicalRecord = true });
        Assert.True(noReasonStatus == HttpStatusCode.UnprocessableEntity, noReason.ToString());
        var (reasonStatus, withReason) = await client.SendJsonAsync(
            HttpMethod.Post, $"{Base}/{second}/action", doctor,
            new { summary = "Làm lại xét nghiệm (giả lập)", recordedInMedicalRecord = true, noOrderReason = "HIS đang lỗi (giả lập)" });
        Assert.True(reasonStatus == HttpStatusCode.OK, withReason.ToString());
        Assert.Equal("HIS đang lỗi (giả lập)", withReason.GetProperty("noOrderReason").GetString());
        Assert.Equal(0, withReason.GetProperty("orders").GetArrayLength());
    }
}
