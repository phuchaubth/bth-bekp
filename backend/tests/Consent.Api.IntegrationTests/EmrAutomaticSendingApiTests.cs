using System.Globalization;
using System.Net;
using System.Text.Json;
using Consent.Api.IntegrationTests.Infrastructure;
using Consent.Application.Emr;
using Consent.Domain.Emr;
using Microsoft.Extensions.DependencyInjection;

namespace Consent.Api.IntegrationTests;

/// <summary>
/// Phần mềm tự gửi phiếu đã ký lên HIS (quyết định 206) với SQL Server thật: phiếu nào tới lượt, thử lại, bản cần gỡ, đối chiếu theo ngày. Test gọi
/// thẳng từng lượt của hàng tự gửi và tua đồng hồ thay cho việc chờ. Dữ liệu giả lập.
/// </summary>
[Collection(SqlServerCollection.Name)]
public sealed class EmrAutomaticSendingApiTests(SqlServerFixture sql) : EmrApiTestBase(sql)
{
    private static readonly TimeSpan Wait = TimeSpan.FromMinutes(15);

    /// <summary>
    /// Đủ số phút chờ thì phiếu của cả hai loại lên HIS, đứng tên từng người ký, mỗi phiếu đúng một bản kể cả khi hai tiến trình cùng chạy (máy chủ
    /// khởi động lại gối đầu). Hai mẫu chung một loại tài liệu, khác vị trí (quyết định 207) thì file của phiếu này không chặn phiếu kia. Ai xem
    /// được phiếu thì thấy phiếu đang ở đâu.
    /// </summary>
    [Fact]
    public async Task Run_SendsBothKindsOnceTheWaitIsOver_InEachSignersName()
    {
        var app = await StartAsync();
        var nurse = await LogInAsync(app, "dieuduong.demo");
        var doctor = await LogInAsync(app, "bacsi.demo");
        var nursingOffice = await LogInAsync(app, "phongdieuduong.demo");
        await LinkAsync(app, app.Receptionist);
        await LinkAsync(app, nurse, OtherHisUser);
        await OkAsync(app.Client, HttpMethod.Put, "/api/v1/emr/places", app.Admin,
            new { kind = "ConsentForm", templateCode = ConsentTemplate, documentTypeId = "15", folderId = "43" });
        await TurnOnAsync(app);
        var consent = await CompletedConsentAsync(app);
        var assessment = await CompletedAssessmentAsync(app, nurse, consent);
        var signed = (await AppRowsAsync(app, $"SELECT CompletedAtUtc FROM ConsentForms WHERE Id = '{consent}'")).Single();

        _clock.Forward(TimeSpan.FromMinutes(10));
        Assert.False(await RunCallsHisAsync(app));
        var waiting = await StatusAsync(app, app.Receptionist, "ConsentForm", consent);
        Assert.Equal(("Waiting", (DateTimeOffset)signed["CompletedAtUtc"]! + Wait), (Text(waiting, "state"), waiting.GetProperty("plannedAtUtc").GetDateTimeOffset()));

        _clock.Forward(TimeSpan.FromMinutes(5));
        await Task.WhenAll(RunAsync(app), RunAsync(app));
        _clock.Forward(TimeSpan.FromHours(1));
        Assert.False(await RunCallsHisAsync(app));

        var onHis = await HisAttachmentsAsync();
        Assert.Equal(
            [("PND", 43, "701"), ("PND", 44, "702")],
            onHis.Select(r => ((string)r["TypeCode"]!, (int)r["FolderId"]!, (string)r["CreatedBy"]!)).Order());
        Assert.Equal(2, _his.Uploads.Count);
        var submissions = await AppRowsAsync(app, "SELECT * FROM EmrSubmissions ORDER BY FormKind DESC");
        Assert.Equal(
            [("ConsentForm", "Sent", true, "Tiếp đón Demo", "701"), ("Assessment", "Sent", true, "Điều dưỡng Demo", "702")],
            submissions.Select(s =>
                ((string)s["FormKind"]!, (string)s["Status"]!, (bool)s["Automatic"]!, (string)s["StartedByName"]!, (string)s["HisEmployeeId"]!)));
        Assert.Equal(onHis.Select(r => (string)r["SyncRef"]!).Order(), submissions.Select(s => (string)s["AttachmentId"]!).Order());
        var audit = await AppRowsAsync(app, "SELECT EntityId, UserId, UserName FROM AuditLogs WHERE Action = 'Emr.FormSent'");
        Assert.Equal(new[] { consent, assessment }.Order(), audit.Select(a => (string)a["EntityId"]!).Order());
        Assert.All(audit, a => Assert.Equal((null, "system"), (a["UserId"], (string)a["UserName"]!)));

        var listed = await ItemsAsync(app, app.Admin, "emr/forms");
        Assert.Equal([("Sent", true), ("Sent", true)], listed.Select(i => (Text(i, "state"), i.GetProperty("automatic").GetBoolean())));

        // Bác sĩ không có quyền đẩy lên HIS nhưng xem được phiếu nhận định của khoa mình.
        foreach (var (token, kind, id, signer) in new[]
                 {
                     (app.Receptionist, "ConsentForm", consent, "Tiếp đón Demo"), (nurse, "Assessment", assessment, "Điều dưỡng Demo"),
                     (doctor, "Assessment", assessment, "Điều dưỡng Demo"),
                 })
        {
            var status = await StatusAsync(app, token, kind, id);
            Assert.Equal(("Sent", signer), (Text(status, "state"), Text(status, "sentByName")));
            Assert.Equal((true, false), (status.GetProperty("automatic").GetBoolean(), status.GetProperty("canLink").GetBoolean()));
        }

        foreach (var (token, kind, id) in new[]
                 {
                     (app.Receptionist, "Assessment", assessment), (doctor, "ConsentForm", consent), (app.Admin, "ConsentForm", Guid.NewGuid().ToString()),
                 })
        {
            Assert.Equal((HttpStatusCode.NotFound, "emr.form_not_found"), await RefusedAsync(app, HttpMethod.Get, $"emr/forms/{kind}/{id}/status", token));
        }

        Assert.Equal(HttpStatusCode.Forbidden, (await RefusedAsync(app, HttpMethod.Get, $"emr/forms/ConsentForm/{consent}/status", nursingOffice)).Status);
    }

    /// <summary>
    /// Phiếu chưa đủ điều kiện thì không có câu lệnh nào tới HIS. Người ký liên kết tài khoản HIS, mẫu ở cây ngoại trú thì lượt sau gửi; tắt công tắc
    /// là ngừng ngay.
    /// </summary>
    [Fact]
    public async Task Run_LeavesFormsThatMustNotGoAlone_WithoutCallingHis()
    {
        var app = await StartAsync(more: InpatientSettings());
        var nurse = await LogInAsync(app, "dieuduong.demo");
        await LinkAsync(app, nurse, OtherHisUser);
        var earlier = await CompletedConsentAsync(app);
        await TurnOnAsync(app);
        var noEncounter = await CompletedConsentAsync(app);
        await ExecuteInAppAsync(app.Factory, $"UPDATE ConsentForms SET EncounterNo = NULL WHERE Id = '{noEncounter}'");
        var unlinked = await CompletedConsentAsync(app);
        var signerLeft = await CompletedAssessmentAsync(app, nurse, earlier);
        var nurseId = (await AppRowsAsync(app, "SELECT Id FROM Users WHERE UserName = 'dieuduong.demo'")).Single()["Id"];
        await OkAsync(app.Client, HttpMethod.Post, $"/api/v1/users/{nurseId}/lock", app.Admin);
        _clock.Forward(Wait);

        Assert.False(await RunCallsHisAsync(app));

        var items = (await ItemsAsync(app, app.Admin, "emr/forms")).ToDictionary(i => Text(i, "formId")!, i => (Text(i, "state"), Text(i, "note")));
        Assert.Equal(
            [
                ("Ready", null), ("NotReady", "Phiếu chưa gắn lượt tiếp nhận."), ("AwaitingLink", "Chờ Tiếp đón Demo liên kết tài khoản HIS."),
                ("Ready", "Tài khoản của người ký không còn sử dụng nên phải có người bấm gửi."),
            ],
            new[] { earlier, noEncounter, unlinked, signerLeft }.Select(id => items[id]));
        var seen = await Task.WhenAll(new[] { app.Receptionist, app.Admin }.Select(token => StatusAsync(app, token, "ConsentForm", unlinked)));
        Assert.Equal([true, false], seen.Select(s => s.GetProperty("canLink").GetBoolean()));
        Assert.Equal((false, true, 1), Link(await GetAsync(app, app.Receptionist, "emr/account-link")));
        Assert.Equal((true, true, 0), Link(await LinkAsync(app, app.Receptionist)));

        await PlaceAsync(app, "45");
        Assert.False(await RunCallsHisAsync(app));
        var inpatient = await StatusAsync(app, app.Receptionist, "ConsentForm", unlinked);
        Assert.Equal(("Ready", "Phiếu vào bệnh án nội trú nên phải có người bấm gửi."), (Text(inpatient, "state"), Text(inpatient, "note")));
        Assert.Empty(await AppRowsAsync(app, "SELECT 1 AS X FROM EmrSubmissions"));

        await PlaceAsync(app, "43");
        Assert.True(await RunCallsHisAsync(app));
        Assert.Equal(unlinked, Assert.Single(await SentFormsAsync(app)));

        // Phiếu vừa gắn lượt tiếp nhận là tới lượt, nhưng công tắc đã tắt.
        await ExecuteInAppAsync(app.Factory, $"UPDATE ConsentForms SET EncounterNo = N'{EncounterNo}' WHERE Id = '{noEncounter}'");
        Assert.Equal("Waiting", Text(await StatusAsync(app, app.Receptionist, "ConsentForm", noEncounter), "state"));
        await OkAsync(app.Client, HttpMethod.Put, "/api/v1/settings/emr", app.Admin, new { enabled = false });
        Assert.False(await RunCallsHisAsync(app));
        Assert.Single(await HisAttachmentsAsync());

        static (bool Linked, bool Enabled, int WaitingForms) Link(JsonElement link) =>
            (link.GetProperty("linked").GetBoolean(), link.GetProperty("enabled").GetBoolean(), link.GetProperty("waitingForms").GetInt32());

        Task<JsonElement> PlaceAsync(App app, string folderId) => OkAsync(app.Client, HttpMethod.Put, "/api/v1/emr/places", app.Admin,
            new { kind = "ConsentForm", templateCode = ConsentTemplate, documentTypeId = "14", folderId });
    }

    /// <summary>
    /// HIS không cho ghi: phiếu chờ thử lại, cả hàng nghỉ và báo phải có người sửa, phiếu khác tới lượt cũng chưa thử. Cấp quyền xong thì gửi bằng mã
    /// đính kèm cũ, không tải lại tệp. Máy chủ dừng ngay sau khi ghi thì hỏi HIS trước, không ghi hai lần.
    /// </summary>
    [Fact]
    public async Task Run_WhenHisDeniesTheWrite_Rests_ThenSendsTheSameAttachmentOnce()
    {
        const string denied = "HIS không ghi được bản đính kèm (tài khoản SQL chưa có quyền trên bảng, mã lỗi 229).";
        var app = await StartAsync();
        await LinkAsync(app, app.Receptionist);
        await TurnOnAsync(app);
        var first = await CompletedConsentAsync(app);
        var second = await CopyConsentAsync(app, first, _clock.UtcNow.AddMinutes(3));
        await ExecAsync(His, $"DENY INSERT ON dbo.HisAttachments TO [{Writer}]");

        _clock.Forward(Wait);
        await RunAsync(app);

        var tried = (await AppRowsAsync(app, "SELECT * FROM EmrSubmissions")).Single();
        Assert.Equal((first, "Waiting", denied), (tried["FormId"]!.ToString(), tried["Status"], tried["Error"]));
        var nextAttempt = (DateTimeOffset)tried["NextAttemptAtUtc"]!;
        Assert.Equal(TimeSpan.FromMinutes(30), nextAttempt - (DateTimeOffset)tried["UpdatedAtUtc"]!);
        var stopped = await StoppedAsync(app);
        var nextTry = stopped.GetProperty("nextTryAtUtc").GetDateTimeOffset();
        Assert.Equal((denied, true, TimeSpan.FromMinutes(5)),
            (Text(stopped, "reason"), stopped.GetProperty("needsFix").GetBoolean(), nextTry - stopped.GetProperty("sinceUtc").GetDateTimeOffset()));
        var planned = (await ItemsAsync(app, app.Receptionist, "emr/forms"))
            .ToDictionary(i => Text(i, "formId")!, i => (Text(i, "note"), i.GetProperty("plannedAtUtc").GetDateTimeOffset()));
        Assert.Equal([(denied, nextAttempt), (null, nextTry)], new[] { first, second }.Select(id => planned[id]));

        // Phiếu thứ hai tới lượt trong lúc hàng đang nghỉ.
        _clock.Forward(TimeSpan.FromMinutes(3));
        Assert.False(await RunCallsHisAsync(app));
        Assert.Single(_his.Uploads);

        await ExecAsync(His, $"GRANT INSERT ON dbo.HisAttachments TO [{Writer}]");
        _clock.Forward(TimeSpan.FromMinutes(28));
        await Task.WhenAll(RunAsync(app), RunAsync(app));

        var sent = (await HisAttachmentsAsync()).Select(r => (string)r["SyncRef"]!).ToList();
        Assert.Equal((2, 2), (sent.Count, _his.Uploads.Count));
        Assert.Contains((string)tried["AttachmentId"]!, sent);
        Assert.Equal(new[] { first, second }.Order(), (await SentFormsAsync(app)).Order());
        Assert.Equal(JsonValueKind.Null, (await StoppedAsync(app)).ValueKind);

        await ExecuteInAppAsync(app.Factory,
            $"UPDATE EmrSubmissions SET Status = 'Sending', SentAtUtc = NULL, StartedAtUtc = '{_clock.UtcNow:O}' WHERE FormId = '{first}'");
        Assert.False(await RunCallsHisAsync(app));
        Assert.Equal("Sending", Text(await StatusAsync(app, app.Receptionist, "ConsentForm", first), "state"));
        _clock.Forward(TimeSpan.FromMinutes(11));
        await RunAsync(app);
        Assert.Equal(2, (await SentFormsAsync(app)).Count);
        Assert.Equal((2, 2), ((await HisAttachmentsAsync()).Count, _his.Uploads.Count));
    }

    /// <summary>
    /// Hai phiếu liên tiếp bị HIS từ chối thì lượt đó thôi thử tiếp; lượt không gửi được phiếu nào thì cả hàng nghỉ. HIS nhận lại thì gửi hết.
    /// </summary>
    [Fact]
    public async Task Run_WhenHisRefusesTwoInARow_StopsTrying_AndRestsOnceNothingGoesThrough()
    {
        var app = await StartAsync();
        await LinkAsync(app, app.Receptionist);
        await TurnOnAsync(app);
        var forms = new List<string> { await CompletedConsentAsync(app) };
        for (var i = 1; i <= 3; i++)
        {
            forms.Add(await CopyConsentAsync(app, forms[0], _clock.UtcNow.AddSeconds(i), "EncounterNo = N'TN-EMR-CU'"));
        }

        await ExecAsync(His, "ALTER TABLE dbo.HisAttachments ADD CONSTRAINT CK_GiaLap CHECK (EncounterRef <> 202)");
        _clock.Forward(Wait + TimeSpan.FromSeconds(5));
        await RunAsync(app);

        // HIS vừa nhận phiếu đầu nên hàng chưa nghỉ.
        var tried = (await AppRowsAsync(app, "SELECT FormId, Status FROM EmrSubmissions"))
            .ToDictionary(s => s["FormId"]!.ToString()!, s => (string)s["Status"]!);
        Assert.Equal(["Sent", "Waiting", "Waiting", null], forms.Select(id => tried.GetValueOrDefault(id)));
        Assert.Equal(JsonValueKind.Null, (await StoppedAsync(app)).ValueKind);

        _clock.Forward(TimeSpan.FromMinutes(1));
        await RunAsync(app);
        Assert.False((await StoppedAsync(app)).GetProperty("needsFix").GetBoolean());
        _clock.Forward(TimeSpan.FromMinutes(1));
        Assert.False(await RunCallsHisAsync(app));

        await ExecAsync(His, "ALTER TABLE dbo.HisAttachments DROP CONSTRAINT CK_GiaLap");
        _clock.Forward(TimeSpan.FromMinutes(30));
        await RunAsync(app);
        Assert.Equal(forms.Order(), (await SentFormsAsync(app)).Order());
    }

    /// <summary>
    /// Phiếu đã lên HIS rồi bị thu hồi, mở lại, ký lại thì bản cũ nằm trong danh sách cần gỡ của đúng khoa; bản ký lại lên HIS như phiếu mới. Gỡ
    /// xong đánh dấu một lần. Ban ngày có bản mới phải gỡ thì báo người phụ trách ngay.
    /// </summary>
    [Fact]
    public async Task Removals_ListWhatChangedAfterSending_UntilSomeoneMarksItRemoved()
    {
        var app = await StartAsync();
        await ExecuteInAppAsync(app.Factory, """
            INSERT INTO RolePermissions (RoleId, PermissionCode) SELECT Id, 'emr.send' FROM Roles WHERE Code = 'DOCTOR';
            UPDATE Users SET DepartmentId = (SELECT Id FROM Departments WHERE Code = 'HSH') WHERE UserName = 'bacsi.demo';
            """);
        var nurse = await LogInAsync(app, "dieuduong.demo");
        var otherDepartment = await LogInAsync(app, "bacsi.demo");
        await LinkAsync(app, app.Receptionist);
        await LinkAsync(app, nurse, OtherHisUser);
        await TurnOnAsync(app);
        var consent = await CompletedConsentAsync(app);
        var laterRevoked = await CopyConsentAsync(app, consent, _clock.UtcNow);
        var assessment = await CompletedAssessmentAsync(app, nurse, consent);
        _clock.Forward(Wait);
        await RunAsync(app);
        Assert.Equal(3, (await HisAttachmentsAsync()).Count);

        await RevokeAsync(consent);
        await ReopenAsync();

        var removals = await RemovalsAsync(app.Admin);
        var expected = await AppRowsAsync(app, $"""
            SELECT s.Id, s.AttachmentId, s.SentAtUtc, a.Number AS FormNo, a.ReopenedAtUtc AS CausedAtUtc, d.Name AS Department
            FROM EmrSubmissions s JOIN OutpatientAssessments a ON a.Id = s.FormId JOIN Departments d ON d.Id = a.DepartmentId
            UNION ALL
            SELECT s.Id, s.AttachmentId, s.SentAtUtc, f.FormNo, f.RevokedAtUtc, d.Name
            FROM EmrSubmissions s JOIN ConsentForms f ON f.Id = s.FormId JOIN Departments d ON d.Id = f.DepartmentId WHERE f.Status = 'Revoked'
            ORDER BY CausedAtUtc DESC
            """);
        Assert.Equal(
            [("Reopened", assessment, AssessmentTemplate, "Phiếu khám (giả lập)", "Điều dưỡng Demo", "Điều dưỡng Demo", "Ghi nhầm cân nặng (giả lập)"),
                ("Revoked", consent, ConsentTemplate, "Hồ sơ ngoại trú (giả lập)", "Tiếp đón Demo", null, "Lập nhầm phiếu (giả lập)")],
            removals.Select(r => (Text(r, "cause"), Text(r, "formId"), Text(r, "templateCode"), Text(r, "folderName"), Text(r, "sentByName"), Text(r, "causedByName"),
                Text(r, "causeNote"))));
        Assert.Equal(
            expected.Select(e => (e["Id"]!.ToString(), (string?)e["AttachmentId"], (string?)e["FormNo"], (string?)e["Department"], (DateTimeOffset)e["SentAtUtc"]!,
                (DateTimeOffset)e["CausedAtUtc"]!)),
            removals.Select(r => (Text(r, "submissionId"), Text(r, "attachmentId"), Text(r, "formNo"), Text(r, "departmentName"),
                r.GetProperty("sentAtUtc").GetDateTimeOffset(), r.GetProperty("causedAtUtc").GetDateTimeOffset())));
        Assert.All(removals, r => Assert.Equal(
            (EncounterNo, PatientCode, false), (Text(r, "encounterNo"), Text(r, "patientCode"), r.GetProperty("folderInpatient").GetBoolean())));
        foreach (var (token, kind, id) in new[] { (nurse, "Assessment", assessment), (app.Receptionist, "ConsentForm", consent) })
        {
            var changed = await StatusAsync(app, token, kind, id);
            Assert.Equal((null, true), (Text(changed, "state"), changed.GetProperty("earlierVersionOnHis").GetBoolean()));
        }

        // Tiếp đón không xem được phiếu nhận định, điều dưỡng khoa Nội không thấy phiếu của khoa Khám bệnh, khoa khác không thấy phiếu nào.
        Assert.Equal(consent, Text(Assert.Single(await RemovalsAsync(app.Receptionist)), "formId"));
        Assert.Equal(assessment, Text(Assert.Single(await RemovalsAsync(nurse)), "formId"));
        Assert.Empty(await RemovalsAsync(otherDepartment));
        foreach (var (token, removal) in new[]
                 {
                     (otherDepartment, removals[0]), (otherDepartment, removals[1]), (nurse, removals[1]), (app.Receptionist, removals[0]),
                 })
        {
            Assert.Equal((HttpStatusCode.NotFound, "emr.submission_not_found"), await MarkAsync(token, Text(removal, "submissionId")!));
        }

        await SignAssessmentAsync(app, nurse, assessment);
        _clock.Forward(Wait);
        await RunAsync(app);
        Assert.Equal(4, (await HisAttachmentsAsync()).Count);
        var again = (await ItemsAsync(app, nurse, "emr/forms")).Single();
        Assert.Equal(("Sent", true), (Text(again, "state"), again.GetProperty("earlierVersionSent").GetBoolean()));
        Assert.Equal([("SignedAgain", Text(removals[0], "submissionId")), ("Revoked", Text(removals[1], "submissionId"))],
            (await RemovalsAsync(app.Admin)).Select(r => (Text(r, "cause"), Text(r, "submissionId"))));
        var counts = await Task.WhenAll(new[] { app.Admin, app.Receptionist, nurse, otherDepartment }.Select(RemovalCountAsync));
        Assert.Equal([2, 1, 1, 0], counts);

        Assert.Equal((HttpStatusCode.UnprocessableEntity, "emr.nothing_to_remove"), await MarkAsync(nurse, Text(again, "submissionId")!));
        Assert.Equal(HttpStatusCode.NoContent, (await MarkAsync(nurse, Text(removals[0], "submissionId")!)).Status);
        Assert.Equal(HttpStatusCode.NoContent, (await MarkAsync(app.Receptionist, Text(removals[1], "submissionId")!)).Status);
        Assert.Equal((HttpStatusCode.UnprocessableEntity, "emr.nothing_to_remove"), await MarkAsync(nurse, Text(removals[0], "submissionId")!));
        Assert.Equal((0, 0), ((await RemovalsAsync(app.Admin)).Count, await RemovalCountAsync(app.Admin)));
        var audit = await AppRowsAsync(app, "SELECT UserName FROM AuditLogs WHERE Action = 'Emr.CopyRemoved' ORDER BY UserName");
        Assert.Equal(["dieuduong.demo", "tiepdon.demo"], audit.Select(a => (string)a["UserName"]!));

        // 10 giờ sáng hôm sau: báo một lần, không có gì mới thì thôi, có bản mới phải gỡ thì báo tiếp.
        var morning = new DateTimeOffset(VietnamDay(_clock.UtcNow).AddDays(1), new TimeOnly(10, 0), TimeSpan.FromHours(7));
        _clock.Forward(morning - _clock.UtcNow);
        await RevokeAsync(laterRevoked);
        await RunAsync(app);
        var noticed = await NoticedAtAsync();
        Assert.True(noticed >= morning);
        _clock.Forward(TimeSpan.FromMinutes(11));
        await RunAsync(app);
        Assert.Equal(noticed, await NoticedAtAsync());
        await ReopenAsync();
        _clock.Forward(TimeSpan.FromMinutes(11));
        await RunAsync(app);
        Assert.True(await NoticedAtAsync() > noticed);
        Assert.Equal([("Reopened", Text(again, "submissionId")), ("Revoked", laterRevoked)],
            (await RemovalsAsync(app.Admin)).Select(r => (Text(r, "cause"), Text(r, Text(r, "cause") == "Revoked" ? "formId" : "submissionId"))));

        Task RevokeAsync(string id) =>
            OkAsync(app.Client, HttpMethod.Post, $"/api/v1/consent-forms/{id}/revoke", app.Admin, new { reason = "Lập nhầm phiếu (giả lập)" });

        Task ReopenAsync() => OkAsync(app.Client, HttpMethod.Post, $"/api/v1/outpatient-assessments/{assessment}/reopen", nurse,
            new { reason = "Ghi nhầm cân nặng (giả lập)" });

        async Task<List<JsonElement>> RemovalsAsync(string token) => [.. (await GetAsync(app, token, "emr/removals")).EnumerateArray()];

        async Task<int> RemovalCountAsync(string token) => (await GetAsync(app, token, "emr/summary")).GetProperty("removals").GetInt32();

        Task<(HttpStatusCode Status, string? Code)> MarkAsync(string token, string submissionId) =>
            RefusedAsync(app, HttpMethod.Post, $"emr/submissions/{submissionId}/removed", token);

        async Task<DateTimeOffset> NoticedAtAsync()
        {
            var mark = (await AppRowsAsync(app, "SELECT Value FROM SystemSettings WHERE [Key] = 'Emr.NoticeAtUtc'")).Single();
            return DateTimeOffset.Parse((string)mark["Value"]!, CultureInfo.InvariantCulture);
        }
    }

    /// <summary>
    /// Đã gọi HIS ghi mà chưa biết kết quả, rồi phiếu thu hồi, mở lại hoặc ký lại: phần mềm hỏi HIS, có thì đưa vào danh sách cần gỡ, không có thì bỏ.
    /// Phiếu còn đúng bản ký đó thì vẫn chờ gửi lại như thường.
    /// </summary>
    [Fact]
    public async Task Run_AsksHisAboutUnconfirmedWrites_OfFormsThatChangedSince()
    {
        var app = await StartAsync();
        var nurse = await LogInAsync(app, "dieuduong.demo");
        await LinkAsync(app, app.Receptionist);
        await LinkAsync(app, nurse, OtherHisUser);
        await TurnOnAsync(app);
        var revoked = await CompletedConsentAsync(app);
        var unchanged = await CopyConsentAsync(app, revoked, _clock.UtcNow);
        var reopened = await CompletedAssessmentAsync(app, nurse, revoked);
        var signedAgain = await CompletedAssessmentAsync(app, nurse, revoked, "TN-EMR-CU");
        _clock.Forward(Wait);
        await RunAsync(app);
        Assert.Equal(4, (await SentFormsAsync(app)).Count);

        // HIS đã nhận lệnh ghi mà phần mềm không nhận được trả lời; riêng một phiếu thì thật ra HIS không ghi.
        await ExecuteInAppAsync(app.Factory, $"""
            UPDATE EmrSubmissions SET SentAtUtc = NULL, StartedAtUtc = '{_clock.UtcNow:O}', Status = CASE FormId
                WHEN '{reopened}' THEN 'Sending' WHEN '{signedAgain}' THEN 'Failed' ELSE 'Waiting' END;
            UPDATE EmrSubmissions SET NextAttemptAtUtc = '{_clock.UtcNow.AddHours(6):O}' WHERE Status = 'Waiting';
            """);
        var lost = (await AppRowsAsync(app, $"SELECT AttachmentId FROM EmrSubmissions WHERE FormId = '{signedAgain}'")).Single()["AttachmentId"];
        await ExecAsync(His, $"DELETE dbo.HisAttachments WHERE SyncRef = '{lost}'");
        foreach (var id in new[] { reopened, signedAgain })
        {
            await OkAsync(app.Client, HttpMethod.Post, $"/api/v1/outpatient-assessments/{id}/reopen", nurse, new { reason = "Ghi nhầm (giả lập)" });
        }

        await SignAssessmentAsync(app, nurse, signedAgain);
        await OkAsync(app.Client, HttpMethod.Post, $"/api/v1/consent-forms/{revoked}/revoke", app.Admin, new { reason = "Lập nhầm (giả lập)" });

        await RunAsync(app);
        Assert.Equal(
            [("Sent", null), ("Waiting", null), ("Sending", null), ("Skipped", "Phiếu đã thu hồi hoặc mở lại trước khi lên HIS.")],
            await OutcomesAsync(revoked, unchanged, reopened, signedAgain));

        // Lần gửi đang chạy quá 10 phút thì coi là bị ngắt, tới lúc đó mới hỏi HIS.
        _clock.Forward(TimeSpan.FromMinutes(11));
        await RunAsync(app);
        Assert.Equal([("Sent", null), ("Waiting", null)], await OutcomesAsync(reopened, unchanged));
        Assert.Equal([("Reopened", reopened), ("Revoked", revoked)],
            (await GetAsync(app, app.Admin, "emr/removals")).EnumerateArray().Select(r => (Text(r, "cause"), Text(r, "formId"))));
        Assert.Equal(3, (await HisAttachmentsAsync()).Count);

        _clock.Forward(TimeSpan.FromMinutes(5));
        await RunAsync(app);
        Assert.Equal(4, (await HisAttachmentsAsync()).Count);
        var status = await StatusAsync(app, nurse, "Assessment", signedAgain);
        Assert.Equal(("Sent", false), (Text(status, "state"), status.GetProperty("earlierVersionOnHis").GetBoolean()));

        async Task<List<(string?, string?)>> OutcomesAsync(params string[] ids)
        {
            var rows = await AppRowsAsync(app, "SELECT FormId, Status, Error FROM EmrSubmissions ORDER BY SignedAtUtc");
            return [.. ids.Select(id => rows.First(r => r["FormId"]!.ToString() == id)).Select(r => ((string?)r["Status"], (string?)r["Error"]))];
        }
    }

    /// <summary>
    /// Bảng đối chiếu khớp danh sách phiếu ở mọi trạng thái, theo ngày giờ Việt Nam, đúng phạm vi của từng người; trang xem phiếu và trang Xuất PDF cũng
    /// nói như vậy. Hàng tự gửi lấy đúng phiếu tới lượt, phiếu chưa thử đi trước, và không để phiếu nào đứng mãi ở đầu hàng. Các phiếu chép thẳng
    /// trong CSDL từ hai phiếu đã ký.
    /// </summary>
    [Fact]
    public async Task Summary_AgreesWithTheList_AndTheQueueTakesExactlyWhatIsDue()
    {
        var app = await StartAsync();
        var nurse = await LogInAsync(app, "dieuduong.demo");
        await LinkAsync(app, app.Receptionist);
        await LinkAsync(app, nurse, OtherHisUser);
        await TurnOnAsync(app);
        var consent = await CompletedConsentAsync(app);
        var assessment = await CompletedAssessmentAsync(app, nurse, consent);
        var now = _clock.UtcNow;
        var day3 = VietnamDay(now).AddDays(-1);
        var (day0, day1, day2) = (day3.AddDays(-3), day3.AddDays(-2), day3.AddDays(-1));

        // Tự gửi từ đầu ngày 2. Trưởng khoa mới liên kết với HIS khác, tài khoản kiểm tra đã liên kết nhưng bị khóa.
        await ExecuteInAppAsync(app.Factory, $"""
            UPDATE SystemSettings SET UpdatedAtUtc = '{At(day2, 0):O}' WHERE [Key] = 'Emr.AutoEnabled';
            UPDATE SystemSettings SET Value = '{day2:yyyy-MM-dd}' WHERE [Key] = 'Emr.AutoSince';
            INSERT INTO HisAccountLinks (Id, Target, UserId, EmployeeId, LinkedAtUtc)
                SELECT NEWID(), CASE UserName WHEN 'kiemtra.demo' THEN 'Test' ELSE 'Production' END, Id, '799', SYSDATETIMEOFFSET()
                FROM Users WHERE UserName IN ('kiemtra.demo', 'truongkhoa.demo');
            UPDATE Users SET IsActive = 0 WHERE UserName = 'kiemtra.demo';
            """);
        var names = new Dictionary<string, string>();
        const string noi = "DepartmentId = (SELECT Id FROM Departments WHERE Code = 'NOI')";
        await ConsentAsync("trước ngày bắt đầu", At(day1, 8));
        await ConsentAsync("trước ngày bắt đầu, từng thử", At(day1, 9), submission: "Waiting", nextAttempt: now.AddHours(-1));
        await ConsentAsync("cuối ngày 1", At(day2, 0).AddTicks(-1));
        await ConsentAsync("đầu ngày 2", At(day2, 0));
        await ConsentAsync("đang gửi", At(day2, 8), submission: "Sending", tried: now);
        await ConsentAsync("bị ngắt", At(day2, 9), submission: "Sending", tried: At(day2, 10));
        await ConsentAsync("lỗi", At(day2, 10), submission: "Failed");
        await ConsentAsync("không gửi", At(day2, 11), submission: "Skipped");
        await ConsentAsync("thiếu lượt", At(day2, 12), "EncounterNo = NULL");
        await ConsentAsync("đã gửi", At(day2, 13), submission: "Sent");
        await AssessmentAsync("nhận định", At(day2, 14));
        await AssessmentAsync("nhận định đã gửi", At(day2, 15), submission: "Sent");
        await ConsentAsync("tới lúc thử lại", At(day3, 8), submission: "Waiting", tried: At(day3, 9), nextAttempt: now.AddMinutes(-1));
        await ConsentAsync("chưa tới lúc thử lại", At(day3, 8), submission: "Waiting", tried: now.AddMinutes(-20), nextAttempt: now.AddHours(1));
        await ConsentAsync("chưa liên kết", At(day3, 9), signer: "truongkhoa.demo");
        await ConsentAsync("người ký bị khóa", At(day3, 9), signer: "kiemtra.demo");
        await ConsentAsync("thiếu mã y tế", At(day3, 9), "PatientId = (SELECT TOP 1 Id FROM Patients WHERE PatientCode IS NULL)");
        await ConsentAsync("đã gửi lên HIS khác", At(day3, 10), submission: "Sent", target: "Production");
        await ConsentAsync("khoa Nội, tiếp đón lập", At(day3, 11), noi);
        await ConsentAsync("khoa Nội, người khác lập", At(day3, 12), noi + ", CreatedByUserId = (SELECT Id FROM Users WHERE UserName = 'admin')");
        var signedAgain = await AssessmentAsync("nhận định ký lại", At(day3, 13),
            $"ReopenedAtUtc = '{At(day3, 12):O}', ReopenedByName = N'Điều dưỡng Demo', ReopenReason = N'Sửa (giả lập)'");
        await AddSubmissionAsync(app, "Assessment", signedAgain, At(day3, 11), "Sent", now, null, "Test");
        await AssessmentAsync("nhận định bác sĩ", At(day3, 14), "Kind = 'Doctor'");
        await AssessmentAsync("nhận định khoa khác", At(day3, 15), "DepartmentId = (SELECT Id FROM Departments WHERE Code = 'HSH')",
            submission: "Waiting", tried: At(day3, 16), nextAttempt: now.AddMinutes(-10));

        // Lần lượt: ký xong, đã lên HIS, đang chờ, chờ liên kết, phải gửi tay, lỗi, chưa đủ điều kiện, không gửi.
        var all = $"from={day0:yyyy-MM-dd}&to={day3:yyyy-MM-dd}";
        (DateOnly, string)[] inNoi = [(day3, "4 0 3 0 0 0 1 0"), (day2, "2 1 1 0 0 0 0 0"), (day1, "0 0 0 0 0 0 0 0"), (day0, "0 0 0 0 0 0 0 0")];
        Assert.Equal(
            [(day3, "11 0 7 1 1 0 2 0"), (day2, "9 2 4 0 0 1 1 1"), (day1, "3 0 0 0 2 1 0 0"), (day0, "0 0 0 0 0 0 0 0")], await SummaryAsync(app.Admin, all));
        Assert.Equal([(day2, "9 2 4 0 0 1 1 1")], await SummaryAsync(app.Admin, $"from={day2:yyyy-MM-dd}&to={day2:yyyy-MM-dd}"));
        Assert.Equal(
            [(day3, "7 0 4 1 1 0 1 0"), (day2, "7 1 3 0 0 1 1 1"), (day1, "3 0 0 0 2 1 0 0"), (day0, "0 0 0 0 0 0 0 0")], await SummaryAsync(app.Receptionist, all));
        Assert.Equal(inNoi, await SummaryAsync(nurse, all));
        var noiId = (await AppRowsAsync(app, "SELECT Id FROM Departments WHERE Code = 'NOI'")).Single()["Id"];
        Assert.Equal(inNoi, await SummaryAsync(app.Admin, $"{all}&departmentId={noiId}"));
        var summaries = await Task.WhenAll(new[] { app.Admin, app.Receptionist, nurse }.Select(token => GetAsync(app, token, "emr/summary")));
        Assert.Equal([1, 0, 1], summaries.Select(s => s.GetProperty("removals").GetInt32()));

        var listed = await ItemsAsync(app, app.Admin, "emr/forms", all);
        Assert.Equal(["nhận định ký lại"], listed.Where(i => i.GetProperty("earlierVersionSent").GetBoolean()).Select(Name));
        var unsent = await ItemsAsync(app, app.Admin, "emr/forms", all + "&unsent=true");
        Assert.Equal(listed.Select(Name).Except(["đã gửi", "nhận định đã gửi"]), unsent.Select(Name));
        foreach (var item in listed)
        {
            // Mẫu chưa chọn nơi lưu thì trang xem phiếu không nói gì về HIS.
            var status = await StatusAsync(app, app.Admin, Text(item, "kind")!, Text(item, "formId")!);
            Assert.Equal(
                (Name(item), Name(item) == "nhận định bác sĩ" ? null : Text(item, "state"), item.GetProperty("plannedAtUtc").ToString(),
                    item.GetProperty("earlierVersionSent").GetBoolean()),
                (Name(item), Text(status, "state"), status.GetProperty("plannedAtUtc").ToString(), status.GetProperty("earlierVersionOnHis").GetBoolean()));
        }

        foreach (var (path, sent) in new[] { ("exports/pdf", "đã gửi"), ("exports/assessment-pdf", "nhận định đã gửi") })
        {
            var exported = Assert.Single(await ItemsAsync(app, app.Admin, path, all), i => i.GetProperty("sentToHisAtUtc").ValueKind != JsonValueKind.Null);
            Assert.Equal((sent, now.AddHours(-1)), (Name(exported), exported.GetProperty("sentToHisAtUtc").GetDateTimeOffset()));
        }

        var head = await GetAsync(app, await LogInAsync(app, "truongkhoa.demo"), "emr/account-link");
        Assert.Equal((false, 1), (head.GetProperty("linked").GetBoolean(), head.GetProperty("waitingForms").GetInt32()));

        string[] due =
        [
            "đầu ngày 2", "nhận định", "đã gửi lên HIS khác", "khoa Nội, tiếp đón lập", "khoa Nội, người khác lập", "nhận định ký lại",
            "bị ngắt", "tới lúc thử lại", "nhận định khoa khác",
        ];
        Assert.Equal(due, await DueAsync(50));
        Assert.Equal(due[..4], await DueAsync(4));

        // Tắt tự gửi: phiếu chưa thử thì chờ người bấm gửi, phiếu đang chờ thử lại thành phiếu lỗi.
        var on = (await AppRowsAsync(app, "SELECT Value FROM SystemSettings WHERE [Key] = 'Emr.AutoEnabled'")).Single()["Value"];
        await TurnAsync("false");
        Assert.Equal(
            [(day3, "11 0 0 0 6 3 2 0"), (day2, "9 2 1 0 2 2 1 1"), (day1, "3 0 0 0 2 1 0 0"), (day0, "0 0 0 0 0 0 0 0")], await SummaryAsync(app.Admin, all));

        // Bật lại rồi chạy một lượt: phiếu tới lượt nào cũng có kết quả, sáu phiếu lên HIS, ba phiếu nhận định có lượt tiếp nhận HIS không biết.
        await TurnAsync(on);
        await RunAsync(app);
        Assert.Equal(6, (await HisAttachmentsAsync()).Count);
        Assert.Empty(await DueAsync(50));

        Task TurnAsync(object? value) => ExecuteInAppAsync(app.Factory, $"UPDATE SystemSettings SET Value = '{value}' WHERE [Key] = 'Emr.AutoEnabled'");

        async Task ConsentAsync(string name, DateTimeOffset signedAt, string? changes = null, string? submission = null, DateTimeOffset? tried = null,
            DateTimeOffset? nextAttempt = null, string? signer = null, string target = "Test")
        {
            var id = await CopyConsentAsync(app, consent, signedAt, changes, signer);
            names[id] = name;
            if (submission is not null)
            {
                await AddSubmissionAsync(app, "ConsentForm", id, signedAt, submission, tried ?? now.AddHours(-1), nextAttempt, target);
            }
        }

        async Task<string> AssessmentAsync(string name, DateTimeOffset signedAt, string? changes = null, string? submission = null,
            DateTimeOffset? tried = null, DateTimeOffset? nextAttempt = null)
        {
            var id = Guid.NewGuid().ToString();
            await CopyRowAsync(app, "OutpatientAssessments", $"Id = '{assessment}'",
                $"Id = '{id}', Number = 'GL-{id[..8]}', EncounterNo = N'TN-{id[..8]}', CompletedAtUtc = '{signedAt:O}'", changes);
            names[id] = name;
            if (submission is not null)
            {
                await AddSubmissionAsync(app, "Assessment", id, signedAt, submission, tried ?? now.AddHours(-1), nextAttempt, "Test");
            }

            return id;
        }

        string Name(JsonElement item) => names[Text(item, "formId")!];

        // Mỗi số của bảng đối chiếu phải bằng số phiếu cùng ngày, cùng trạng thái trong danh sách mà chính người đó thấy.
        async Task<List<(DateOnly, string)>> SummaryAsync(string token, string query)
        {
            var forms = (await ItemsAsync(app, token, "emr/forms", query))
                .Select(i => (Day: VietnamDay(i.GetProperty("completedAtUtc").GetDateTimeOffset()), State: Text(i, "state"))).ToList();
            string[] columns = ["signed", "sent", "waiting", "awaitingLink", "ready", "failed", "notReady", "skipped"];
            var days = (await GetAsync(app, token, "emr/summary?" + query)).GetProperty("days").EnumerateArray()
                .Select(d => (Day: DateOnly.Parse(Text(d, "date")!, CultureInfo.InvariantCulture),
                    Counts: string.Join(' ', columns.Select(column => d.GetProperty(column).GetInt32()))))
                .ToList();
            Assert.All(days, d =>
            {
                var states = forms.Where(f => f.Day == d.Day).Select(f => f.State).ToList();
                int Of(params string[] wanted) => states.Count(wanted.Contains);
                Assert.Equal(d.Counts, string.Join(' ', states.Count, Of("Sent"), Of("Waiting", "Sending"), Of("AwaitingLink"), Of("Ready"), Of("Failed"),
                    Of("NotReady"), Of("Skipped")));
            });
            return days;
        }

        async Task<List<string>> DueAsync(int take)
        {
            await using var scope = app.Factory.Services.CreateAsyncScope();
            var emr = scope.ServiceProvider.GetRequiredService<IEmrRepository>();
            var search = new EmrAutoSearch(EmrTarget.Test, At(day2, 0),
                [(EmrFormKind.ConsentForm, ConsentTemplate), (EmrFormKind.Assessment, AssessmentTemplate)], NeedsPatientCode: true);
            return [.. (await emr.ListDueAsync(search, now - Wait, now, take, CancellationToken.None)).Select(d => names[d.FormId.ToString()])];
        }
    }

    /// <summary>Đánh dấu không gửi phải có lý do; phần mềm không tự gửi phiếu đó nữa, đổi ý thì vẫn bấm gửi được.</summary>
    [Fact]
    public async Task Skip_NeedsAReason_StopsAutomaticSending_ButNotSendingByHand()
    {
        var app = await StartAsync();
        await LinkAsync(app, app.Receptionist);
        await TurnOnAsync(app);
        var skipped = await CompletedConsentAsync(app);
        var other = await CopyConsentAsync(app, skipped, _clock.UtcNow);
        var forms = new[] { new { kind = "ConsentForm", formId = skipped } };

        const string skip = "/api/v1/emr/forms/skip";
        const string reason = "HIS đã có bản này (giả lập)";

        var (refused, problem) = await app.Client.SendJsonAsync(HttpMethod.Post, skip, app.Receptionist, new { forms, reason = " " });
        Assert.Equal((HttpStatusCode.BadRequest, true), (refused, problem.GetProperty("errors").TryGetProperty("reason", out _)));
        var result = await OkAsync(app.Client, HttpMethod.Post, skip, app.Receptionist, new { forms, reason });
        Assert.Equal("Skipped", Text(result.GetProperty("items")[0], "outcome"));
        _clock.Forward(Wait);
        await RunAsync(app);

        Assert.Equal(other, Assert.Single(await SentFormsAsync(app)));
        var item = Assert.Single(await ItemsAsync(app, app.Receptionist, "emr/forms", Range + "&unsent=true"));
        Assert.Equal((skipped, "Skipped", reason), (Text(item, "formId"), Text(item, "state"), Text(item, "note")));
        var audit = (await AppRowsAsync(app, "SELECT EntityId, UserName FROM AuditLogs WHERE Action = 'Emr.FormSkipped'")).Single();
        Assert.Equal((skipped, "tiepdon.demo"), (audit["EntityId"], audit["UserName"]));

        Assert.Equal("Sent", Text((await SendAsync(app, app.Receptionist, "ConsentForm", skipped)).GetProperty("items")[0], "outcome"));
        var status = await StatusAsync(app, app.Receptionist, "ConsentForm", skipped);
        Assert.Equal(("Sent", null, false), (Text(status, "state"), Text(status, "note"), status.GetProperty("automatic").GetBoolean()));
        Assert.Equal(2, (await HisAttachmentsAsync()).Count);
    }

    /// <summary>
    /// Cấu hình tự gửi nói đúng ô nào sai và không lưu gì; chỉ HIS giả lập mới chọn được tình huống. Người ký phiếu liên kết được tài khoản HIS dù không
    /// có quyền đẩy lên HIS.
    /// </summary>
    [Fact]
    public async Task Settings_SayWhichValueIsWrong_AndSignersMayLinkWithoutTheRightToSend()
    {
        var app = await StartAsync();
        var settings = await GetAsync(app, app.Admin, "settings/emr");
        Assert.False(settings.GetProperty("auto").GetProperty("enabled").GetBoolean());
        Assert.Equal(JsonValueKind.Null, settings.GetProperty("simulation").ValueKind);
        var admin = settings.GetProperty("people")[0].GetProperty("id").GetGuid();
        var today = VietnamDay(_clock.UtcNow);

        foreach (var (field, since, waitMinutes, alertTo) in new (string, DateOnly?, int?, Guid[])[]
                 {
                     ("auto.waitMinutes", today.AddDays(1), 0, [admin]), ("auto.waitMinutes", today.AddDays(1), 1441, [admin]),
                     ("auto.waitMinutes", today.AddDays(1), null, [admin]), ("auto.since", null, 15, [admin]),
                     ("auto.since", today.AddDays(-1), 15, [admin]), ("auto.since", today.AddDays(62), 15, [admin]),
                     ("auto.alertTo", today.AddDays(1), 15, []), ("auto.alertTo", today.AddDays(1), 15, [admin, Guid.NewGuid()]),
                 })
        {
            var (status, problem) = await PutAsync(app.Admin, since, waitMinutes, alertTo);
            Assert.Equal(HttpStatusCode.BadRequest, status);
            Assert.Equal(field, Assert.Single(problem.GetProperty("errors").EnumerateObject()).Name);
        }

        Assert.Equal(HttpStatusCode.Forbidden, (await PutAsync(app.Receptionist, today.AddDays(1), 15, [admin])).Status);
        Assert.Equal(settings.ToString(), (await GetAsync(app, app.Admin, "settings/emr")).ToString());
        Assert.Equal((HttpStatusCode.UnprocessableEntity, "emr.not_simulated"),
            await RefusedAsync(app, HttpMethod.Put, "settings/emr/simulation", app.Admin, new { simulation = "LostReply" }));
        var (saved, body) = await PutAsync(app.Admin, today.AddDays(1), 30, [admin]);
        var auto = body.GetProperty("auto");
        Assert.Equal((HttpStatusCode.OK, true, 30), (saved, auto.GetProperty("enabled").GetBoolean(), auto.GetProperty("waitMinutes").GetInt32()));
        Assert.Equal((At(today.AddDays(1), 0), admin), (auto.GetProperty("startsAtUtc").GetDateTimeOffset(), auto.GetProperty("alertTo")[0].GetGuid()));

        var doctor = await LogInAsync(app, "bacsi.demo");
        Assert.True((await LinkAsync(app, doctor)).GetProperty("linked").GetBoolean());
        Assert.Equal("701", Text(await GetAsync(app, doctor, "emr/account-link"), "employeeId"));
        Assert.False((await OkAsync(app.Client, HttpMethod.Delete, "/api/v1/emr/account-link", doctor)).GetProperty("linked").GetBoolean());
        foreach (var (method, path) in new[]
                 {
                     (HttpMethod.Get, "emr/forms"), (HttpMethod.Get, "emr/summary"), (HttpMethod.Get, "emr/removals"), (HttpMethod.Post, "emr/forms/skip"),
                     (HttpMethod.Post, $"emr/submissions/{Guid.NewGuid()}/removed"),
                 })
        {
            Assert.Equal(HttpStatusCode.Forbidden, (await RefusedAsync(app, method, path, doctor, method == HttpMethod.Post ? new { } : null)).Status);
        }

        Task<(HttpStatusCode Status, JsonElement Body)> PutAsync(string token, DateOnly? since, int? waitMinutes, Guid[] alertTo) => app.Client.SendJsonAsync(
            HttpMethod.Put, "/api/v1/settings/emr", token, new { enabled = true, auto = new { enabled = true, since, waitMinutes, alertTo } });
    }

    /// <summary>Một lượt của hàng tự gửi, như tiến trình nền gọi mỗi phút.</summary>
    private static Task RunAsync(App app) => app.Factory.Services.GetRequiredService<EmrQueueRunner>().RunAsync(CancellationToken.None);

    /// <summary>Chạy một lượt; trả về lượt đó có gửi câu lệnh nào tới SQL Server của HIS không (đếm gói tin của tài khoản ghi).</summary>
    private async Task<bool> RunCallsHisAsync(App app)
    {
        var before = await PacketsAsync();
        await RunAsync(app);
        return await PacketsAsync() != before;

        async Task<long> PacketsAsync() => (long)(await RowsAsync(Sql.CreateConnectionString("master"),
            "SELECT ISNULL(SUM(CAST(c.num_reads AS bigint)), 0) AS N FROM sys.dm_exec_connections c JOIN sys.dm_exec_sessions s ON s.session_id = c.session_id "
            + $"WHERE s.login_name = N'{Writer}'")).Single()["N"]!;
    }

    private static async Task<string> LogInAsync(App app, string userName) => (await app.Client.LoginAsync(userName, TestSettings.DemoPassword)).AccessToken!;

    /// <summary>Quản trị bật tự gửi từ hôm nay, chờ 15 phút, chính mình nhận báo lỗi.</summary>
    private async Task TurnOnAsync(App app)
    {
        var people = (await GetAsync(app, app.Admin, "settings/emr")).GetProperty("people");
        await OkAsync(app.Client, HttpMethod.Put, "/api/v1/settings/emr", app.Admin, new
        {
            enabled = true,
            auto = new { enabled = true, since = VietnamDay(_clock.UtcNow), waitMinutes = Wait.TotalMinutes, alertTo = new[] { Text(people[0], "id") } },
        });
    }

    private static Task<JsonElement> GetAsync(App app, string token, string path) => OkAsync(app.Client, HttpMethod.Get, "/api/v1/" + path, token);

    private static Task<JsonElement> StatusAsync(App app, string token, string kind, string formId) => GetAsync(app, token, $"emr/forms/{kind}/{formId}/status");

    private static async Task<(HttpStatusCode Status, string? Code)> RefusedAsync(App app, HttpMethod method, string path, string token, object? body = null)
    {
        var (status, problem) = await app.Client.SendJsonAsync(method, "/api/v1/" + path, token, body);
        return (status, problem.ValueKind == JsonValueKind.Object && problem.TryGetProperty("code", out var code) ? code.GetString() : null);
    }

    /// <summary>Test tua đồng hồ qua ngày khác nên danh sách nào cũng hỏi rõ khoảng ngày.</summary>
    private string Range => $"from={VietnamDay(DateTimeOffset.UtcNow).AddDays(-1):yyyy-MM-dd}&to={VietnamDay(_clock.UtcNow).AddDays(1):yyyy-MM-dd}";

    private async Task<List<JsonElement>> ItemsAsync(App app, string token, string path, string? query = null) =>
        [.. (await GetAsync(app, token, $"{path}?{query ?? Range}")).GetProperty("items").EnumerateArray()];

    private async Task<JsonElement> StoppedAsync(App app) =>
        (await GetAsync(app, app.Admin, "emr/forms?" + Range)).GetProperty("auto").GetProperty("stopped");

    private static string? Text(JsonElement item, string name) => item.GetProperty(name).GetString();

    private static DateOnly VietnamDay(DateTimeOffset at) => DateOnly.FromDateTime(at.ToOffset(TimeSpan.FromHours(7)).DateTime);

    /// <summary>Giờ Việt Nam của một ngày, đổi ra UTC như phần mềm lưu.</summary>
    private static DateTimeOffset At(DateOnly day, int hour) => new DateTimeOffset(day, new TimeOnly(hour, 0), TimeSpan.FromHours(7)).ToUniversalTime();

    private static Task<List<Dictionary<string, object?>>> AppRowsAsync(App app, string query) => RowsAsync(app.Factory.ConnectionString, query);

    private static async Task<List<string>> SentFormsAsync(App app) =>
        [.. (await AppRowsAsync(app, "SELECT FormId FROM EmrSubmissions WHERE Status = 'Sent'")).Select(s => s["FormId"]!.ToString()!)];

    /// <summary>
    /// Chép một phiếu đã ký, kèm chữ ký của bệnh viện, thẳng trong CSDL thành phiếu ký lúc khác: có nhiều phiếu mà không phải ký lại từng phiếu. Trả
    /// về mã phiếu mới.
    /// </summary>
    private static async Task<string> CopyConsentAsync(App app, string formId, DateTimeOffset signedAt, string? changes = null, string? signer = null)
    {
        var id = Guid.NewGuid().ToString();
        await CopyRowAsync(app, "ConsentForms", $"Id = '{formId}'", $"Id = '{id}', FormNo = 'GL-{id[..8]}', CompletedAtUtc = '{signedAt:O}'", changes);
        await CopyRowAsync(app, "ConsentSignatures", $"FormId = '{formId}' AND Role = 'Hospital'", $"Id = NEWID(), FormId = '{id}'",
            signer is null ? null : $"UserId = (SELECT Id FROM Users WHERE UserName = '{signer}')");
        return id;
    }

    private static async Task CopyRowAsync(App app, string table, string where, string set, string? changes)
    {
        // Cột phiên bản dòng (timestamp) do SQL Server tự ghi.
        var columns = (await AppRowsAsync(app, $"SELECT STRING_AGG(CAST(QUOTENAME(name) AS nvarchar(max)), ', ') AS Names FROM sys.columns "
            + $"WHERE object_id = OBJECT_ID('{table}') AND system_type_id <> TYPE_ID('timestamp')")).Single()["Names"];
        await ExecuteInAppAsync(app.Factory, $"""
            SELECT {columns} INTO #copy FROM {table} WHERE {where};
            UPDATE #copy SET {set};
            {(changes is null ? string.Empty : $"UPDATE #copy SET {changes};")}
            INSERT INTO {table} ({columns}) SELECT {columns} FROM #copy;
            """);
    }

    private static Task AddSubmissionAsync(
        App app, string kind, string formId, DateTimeOffset signedAt, string status, DateTimeOffset tried, DateTimeOffset? nextAttempt, string target) =>
        ExecuteInAppAsync(app.Factory, $"""
            INSERT INTO EmrSubmissions (Id, Target, FormKind, FormId, SignedAtUtc, AttachmentId, Status, StartedAtUtc, StartedByUserId, StartedByName, Automatic,
                NextAttemptAtUtc, SentAtUtc, UpdatedAtUtc)
            SELECT NEWID(), '{target}', '{kind}', '{formId}', '{signedAt:O}', LOWER(NEWID()), '{status}', '{tried:O}', Id, FullName, 1,
                {(nextAttempt is { } at ? $"'{at:O}'" : "NULL")}, {(status == "Sent" ? $"'{tried:O}'" : "NULL")}, '{tried:O}' FROM Users WHERE UserName = 'tiepdon.demo';
            """);
}
