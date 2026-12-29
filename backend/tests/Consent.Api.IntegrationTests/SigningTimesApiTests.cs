using System.Net;
using System.Text.Json;
using Consent.Api.IntegrationTests.Infrastructure;

namespace Consent.Api.IntegrationTests;

/// <summary>Đề xuất thời gian ký (quyết định 176) qua API thật với SQL Server thật. Dữ liệu giả lập.</summary>
[Collection(SqlServerCollection.Name)]
public sealed class SigningTimesApiTests(SqlServerFixture sql) : IAsyncLifetime
{
    private const string Base = "/api/v1/signing-times";
    private DatabaseApiFactory _factory = null!;
    private HttpClient _client = null!;

    public Task InitializeAsync()
    {
        _factory = new DatabaseApiFactory(sql);
        _client = _factory.CreateHttpsClient();
        return Task.CompletedTask;
    }

    public async Task DisposeAsync()
    {
        _client.Dispose();
        await _factory.DisposeAsync();
    }

    private async Task<string> LoginAsync(string userName) => (await _client.LoginAsync(userName, TestSettings.DemoPassword)).AccessToken!;

    private async Task<JsonElement> SendAsync(HttpStatusCode expected, HttpMethod method, string path, string token, object? body = null)
    {
        var (status, json) = await _client.SendJsonAsync(method, path, token, body);
        Assert.True(status == expected, $"{method} {path}: {(int)status} {json}");
        return json;
    }

    private async Task<List<string>> UnreadAsync(string token) =>
        [.. (await SendAsync(HttpStatusCode.OK, HttpMethod.Get, "/api/v1/chat/conversations", token)).EnumerateArray()
            .Where(c => c.GetProperty("unread").GetInt32() > 0).Select(c => c.GetProperty("id").GetString()!)];

    private async Task<(JsonElement Message, long Version)> OnlyMessageAsync(string token, string conversation, long? known = null)
    {
        var thread = await SendAsync(
            HttpStatusCode.OK, HttpMethod.Get, $"/api/v1/chat/conversations/{conversation}/messages{(known is null ? string.Empty : $"?version={known}")}", token);
        return (Assert.Single(thread.GetProperty("messages").EnumerateArray()), thread.GetProperty("version").GetInt64());
    }

    /// <summary>Gán thêm vai trò Phòng KHTH (lịch trực): có quyền duyệt bước hai.</summary>
    private async Task GiveDutyOfficeAsync(string admin, string userName)
    {
        var role = (await SendAsync(HttpStatusCode.OK, HttpMethod.Get, "/api/v1/roles", admin)).EnumerateArray()
            .First(r => r.GetProperty("code").GetString() != "ADMIN"
                && r.GetProperty("permissions").EnumerateArray().Any(p => p.GetString() == "signingtime.approve_planning")).GetProperty("id").GetString();
        var userId = (await SendAsync(HttpStatusCode.OK, HttpMethod.Get, $"/api/v1/users?keyword={userName}", admin)).GetProperty("items")[0].GetProperty("id").GetString();
        var user = await SendAsync(HttpStatusCode.OK, HttpMethod.Get, $"/api/v1/users/{userId}", admin);
        await SendAsync(HttpStatusCode.OK, HttpMethod.Put, $"/api/v1/users/{userId}", admin, new
        {
            fullName = user.GetProperty("fullName").GetString(),
            title = user.GetProperty("title").GetString(),
            departmentId = user.GetProperty("departmentId").GetString(),
            roleIds = new[] { role },
        });
    }

    [Fact]
    public async Task Nurse_Proposes_HeadThenPlanningApprove_AndOnlyOneOpenRequestPerForm()
    {
        var nurse = await LoginAsync("dieuduong.demo");
        var head = await LoginAsync("truongkhoa.demo");
        var admin = await _client.LoginAsAdministratorAsync();
        await SendAsync(HttpStatusCode.OK, HttpMethod.Put, "/api/v1/settings/encounters", admin, new { enabled = false });
        var patientId = (await SendAsync(HttpStatusCode.OK, HttpMethod.Get, "/api/v1/patients?keyword=001085000001", nurse))
            .GetProperty("items")[0].GetProperty("id").GetString();
        var form = await SendAsync(HttpStatusCode.OK, HttpMethod.Post, "/api/v1/outpatient-assessments", nurse, new { patientId });
        var subjectId = form.GetProperty("id").GetString();
        var body = new { subject = "Assessment", subjectId, proposedAt = form.GetProperty("createdAtUtc").GetString(), reason = "Quên ký do đông người bệnh" };

        await SendAsync(HttpStatusCode.Forbidden, HttpMethod.Get, Base, nurse);
        // Quyền đề xuất không tự cấp cho vai trò nào: quản trị cấp rồi đăng nhập lại mới đề xuất được.
        await SendAsync(HttpStatusCode.Forbidden, HttpMethod.Post, Base, nurse, body);
        Assert.False((await SendAsync(HttpStatusCode.OK, HttpMethod.Get, $"{Base}/subject/Assessment/{subjectId}", nurse)).GetProperty("canPropose").GetBoolean());
        var role = (await SendAsync(HttpStatusCode.OK, HttpMethod.Get, "/api/v1/roles", admin))
            .EnumerateArray().Single(r => r.GetProperty("code").GetString() == "NURSE");
        string[] permissions = [.. role.GetProperty("permissions").EnumerateArray().Select(p => p.GetString()!), "signingtime.propose"];
        await SendAsync(HttpStatusCode.OK, HttpMethod.Put, $"/api/v1/roles/{role.GetProperty("id").GetString()}/permissions", admin, new { permissions });
        nurse = await LoginAsync("dieuduong.demo");

        // Trao đổi nội bộ đang bật (quyết định 182): người duyệt nhận tin riêng của người đề xuất.
        await SendAsync(HttpStatusCode.OK, HttpMethod.Put, "/api/v1/settings/chat", admin, new { enabled = true, retentionDays = 90 });
        await GiveDutyOfficeAsync(admin, "lanhdao.demo");
        var planning = await LoginAsync("lanhdao.demo");
        Assert.Empty(await UnreadAsync(planning));

        var created = await SendAsync(HttpStatusCode.OK, HttpMethod.Post, Base, nurse, body);
        var toHead = Assert.Single(await UnreadAsync(head));
        var (message, version) = await OnlyMessageAsync(head, toHead);
        Assert.Contains(form.GetProperty("number").GetString()!, message.GetProperty("text").GetString(), StringComparison.Ordinal);
        Assert.DoesNotContain("đông người bệnh", message.GetProperty("text").GetString(), StringComparison.Ordinal);
        Assert.Equal(("PendingDepartment", false), (message.GetProperty("signingTime").GetString(), message.GetProperty("priority").GetBoolean()));
        Assert.Empty(await UnreadAsync(planning));
        await SendAsync(
            HttpStatusCode.UnprocessableEntity, HttpMethod.Post,
            $"/api/v1/chat/conversations/{toHead}/messages/{message.GetProperty("id").GetString()}/recall", nurse);
        var id = created.GetProperty("id").GetString();
        await SendAsync(HttpStatusCode.Conflict, HttpMethod.Post, Base, nurse, body);
        await SendAsync(HttpStatusCode.Forbidden, HttpMethod.Post, $"{Base}/{id}/decide", nurse, new { approve = true });

        var waiting = await SendAsync(HttpStatusCode.OK, HttpMethod.Get, Base, head);
        Assert.Contains(waiting.EnumerateArray(), r => r.GetProperty("id").GetString() == id && r.GetProperty("canDecide").GetBoolean());
        Assert.Equal("PendingPlanning", (await SendAsync(HttpStatusCode.OK, HttpMethod.Post, $"{Base}/{id}/decide", head, new { approve = true, reason = "Đồng ý" })).GetProperty("status").GetString());
        await SendAsync(HttpStatusCode.Forbidden, HttpMethod.Post, $"{Base}/{id}/decide", head, new { approve = true });
        // Trưởng khoa duyệt: Phòng KHTH nhận tin; khung đang mở của Trưởng khoa thấy trạng thái mới dù cuộc trò chuyện không có tin mới.
        Assert.Equal("PendingPlanning", (await OnlyMessageAsync(planning, Assert.Single(await UnreadAsync(planning)))).Message.GetProperty("signingTime").GetString());
        Assert.Equal("PendingPlanning", (await OnlyMessageAsync(head, toHead, version)).Message.GetProperty("signingTime").GetString());
        Assert.Equal("Approved", (await SendAsync(HttpStatusCode.OK, HttpMethod.Post, $"{Base}/{id}/decide", admin, new { approve = true })).GetProperty("status").GetString());

        var subject = await SendAsync(HttpStatusCode.OK, HttpMethod.Get, $"{Base}/subject/Assessment/{subjectId}", nurse);
        Assert.Equal("Approved", subject.GetProperty("current").GetProperty("status").GetString());
        Assert.False(subject.GetProperty("canPropose").GetBoolean());

        Assert.Equal("Đồng ý", subject.GetProperty("current").GetProperty("departmentNote").GetString());

        // Tham số hạn ký (quyết định 178): chỉ quản trị đổi được, có hiệu lực ngay.
        const string Limits = "/api/v1/settings/signing-times";
        await SendAsync(HttpStatusCode.Forbidden, HttpMethod.Put, Limits, nurse, new { limitMinutes = 60, backdateMinutes = 30 });
        await SendAsync(HttpStatusCode.BadRequest, HttpMethod.Put, Limits, admin, new { limitMinutes = -1, backdateMinutes = 0 });
        await SendAsync(HttpStatusCode.OK, HttpMethod.Put, Limits, admin, new { limitMinutes = 60, backdateMinutes = 30 });
        var limited = await SendAsync(HttpStatusCode.OK, HttpMethod.Get, $"{Base}/subject/Assessment/{subjectId}", nurse);
        Assert.Equal((60, 30), (limited.GetProperty("limit").GetProperty("minutes").GetInt32(), limited.GetProperty("backdateMinutes").GetInt32()));
        await SendAsync(HttpStatusCode.OK, HttpMethod.Put, Limits, admin, new { limitMinutes = 0, backdateMinutes = 0 });

        // Rút rồi đề xuất lại được: chỉ mục duy nhất chỉ tính đề xuất còn hiệu lực.
        await SendAsync(HttpStatusCode.NotFound, HttpMethod.Post, $"{Base}/{id}/withdraw", head);
        await SendAsync(HttpStatusCode.OK, HttpMethod.Post, $"{Base}/{id}/withdraw", nurse);
        await SendAsync(HttpStatusCode.OK, HttpMethod.Post, Base, nurse, body);
        var closed = await SendAsync(HttpStatusCode.OK, HttpMethod.Get, $"{Base}?pending=false", head);
        Assert.Contains(closed.EnumerateArray(), r => r.GetProperty("id").GetString() == id);
        await SendAsync(HttpStatusCode.Unauthorized, HttpMethod.Get, Base, "token-khong-hop-le");
    }
}
