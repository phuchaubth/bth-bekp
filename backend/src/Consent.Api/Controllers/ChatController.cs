using Consent.Api.Authorization;
using Consent.Api.Infrastructure;
using Consent.Application.Chat;
using Consent.Domain.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace Consent.Api.Controllers;

/// <summary>
/// Chat nội bộ giữa nhân viên (quyết định 145). Tài khoản đơn vị gửi mẫu bị <see cref="SampleUnitAccessMiddleware"/> chặn; kiosk và màn hình
/// bị dịch vụ chặn (không phải nhân viên).
/// </summary>
[ApiController]
[Route("api/v1/chat")]
[Produces("application/json")]
public sealed class ChatController(ChatService chat) : ControllerBase
{
    /// <summary>Chat đang bật hay tắt và số tin chưa đọc.</summary>
    [HttpGet("status")]
    public async Task<IActionResult> Status(CancellationToken cancellationToken) =>
        this.ToActionResult(await chat.StatusAsync(cancellationToken).ConfigureAwait(false));

    /// <summary>Tìm nhân viên theo tên hoặc khoa/phòng (tối đa 30 người).</summary>
    [HttpGet("people")]
    public async Task<IActionResult> People([FromQuery] string? search, CancellationToken cancellationToken) =>
        this.ToActionResult(await chat.SearchPeopleAsync(search, cancellationToken).ConfigureAwait(false));

    /// <summary>Ai đang trực lúc này, theo các lịch trực đã duyệt (quyết định 152).</summary>
    [HttpGet("on-duty")]
    public async Task<IActionResult> OnDuty(CancellationToken cancellationToken) =>
        this.ToActionResult(await chat.OnDutyAsync(cancellationToken).ConfigureAwait(false));

    /// <summary>Các nhóm cấp cứu gọi được.</summary>
    [HttpGet("emergency-teams")]
    public async Task<IActionResult> EmergencyTeams(CancellationToken cancellationToken) =>
        this.ToActionResult(await chat.EmergencyTeamsAsync(cancellationToken).ConfigureAwait(false));

    /// <summary>Gọi nhóm cấp cứu: mở cuộc trò chuyện riêng của lần gọi này, báo mọi người trong nhóm.</summary>
    [HttpPost("emergency-teams/{id:guid}/call")]
    [EnableRateLimiting(RateLimitPolicies.Chat)]
    public async Task<IActionResult> CallEmergency(Guid id, CallChatEmergencyRequest request, CancellationToken cancellationToken) =>
        this.ToActionResult(await chat.CallEmergencyAsync(id, request, cancellationToken).ConfigureAwait(false));

    /// <summary>Quản trị: các nhóm cấp cứu với người trong nhóm.</summary>
    [HttpGet("emergency-teams/manage")]
    [HasPermission(Permissions.SettingsManage)]
    public async Task<IActionResult> ManageEmergencyTeams(CancellationToken cancellationToken) =>
        this.ToActionResult(await chat.EmergencyTeamDetailsAsync(cancellationToken).ConfigureAwait(false));

    [HttpPost("emergency-teams")]
    [HasPermission(Permissions.SettingsManage)]
    public async Task<IActionResult> CreateEmergencyTeam(SaveChatEmergencyTeamRequest request, CancellationToken cancellationToken) =>
        this.ToActionResult(await chat.SaveEmergencyTeamAsync(null, request, cancellationToken).ConfigureAwait(false));

    [HttpPut("emergency-teams/{id:guid}")]
    [HasPermission(Permissions.SettingsManage)]
    public async Task<IActionResult> UpdateEmergencyTeam(Guid id, SaveChatEmergencyTeamRequest request, CancellationToken cancellationToken) =>
        this.ToActionResult(await chat.SaveEmergencyTeamAsync(id, request, cancellationToken).ConfigureAwait(false));

    [HttpDelete("emergency-teams/{id:guid}")]
    [HasPermission(Permissions.SettingsManage)]
    public async Task<IActionResult> DeleteEmergencyTeam(Guid id, CancellationToken cancellationToken) =>
        this.ToActionResult(await chat.DeleteEmergencyTeamAsync(id, cancellationToken).ConfigureAwait(false));

    [HttpGet("conversations")]
    public async Task<IActionResult> List(CancellationToken cancellationToken) =>
        this.ToActionResult(await chat.ListAsync(cancellationToken).ConfigureAwait(false));

    /// <summary>Mở cuộc nhắn riêng với một nhân viên.</summary>
    [HttpPost("direct/{userId:guid}")]
    public async Task<IActionResult> OpenDirect(Guid userId, CancellationToken cancellationToken) =>
        this.ToActionResult(await chat.OpenDirectAsync(userId, cancellationToken).ConfigureAwait(false));

    [HttpPost("groups")]
    public async Task<IActionResult> CreateGroup(CreateChatGroupRequest request, CancellationToken cancellationToken) =>
        this.ToActionResult(await chat.CreateGroupAsync(request, cancellationToken).ConfigureAwait(false));

    [HttpPut("groups/{id:guid}")]
    public async Task<IActionResult> RenameGroup(Guid id, RenameChatGroupRequest request, CancellationToken cancellationToken) =>
        this.ToActionResult(await chat.RenameGroupAsync(id, request, cancellationToken).ConfigureAwait(false));

    [HttpPost("groups/{id:guid}/members")]
    public async Task<IActionResult> AddMembers(Guid id, AddChatMembersRequest request, CancellationToken cancellationToken) =>
        this.ToActionResult(await chat.AddMembersAsync(id, request, cancellationToken).ConfigureAwait(false));

    /// <summary>Bớt một người (người quản lý nhóm), hoặc tự rời nhóm.</summary>
    [HttpDelete("groups/{id:guid}/members/{userId:guid}")]
    public async Task<IActionResult> RemoveMember(Guid id, Guid userId, CancellationToken cancellationToken) =>
        this.ToActionResult(await chat.RemoveMemberAsync(id, userId, cancellationToken).ConfigureAwait(false));

    [HttpGet("conversations/{id:guid}/members")]
    public async Task<IActionResult> Members(Guid id, CancellationToken cancellationToken) =>
        this.ToActionResult(await chat.MembersAsync(id, cancellationToken).ConfigureAwait(false));

    /// <summary>Các tin mới nhất. Gửi <paramref name="version"/> đang giữ thì chỉ nhận lại tin khi có thay đổi.</summary>
    [HttpGet("conversations/{id:guid}/messages")]
    public async Task<IActionResult> Messages(Guid id, [FromQuery] int? take, [FromQuery] long? version, CancellationToken cancellationToken)
    {
        Response.Headers.CacheControl = "no-store";
        return this.ToActionResult(await chat.ThreadAsync(id, take, version, cancellationToken).ConfigureAwait(false));
    }

    /// <summary>Gửi tin: chữ, hoặc một hình PNG/JPG (Base64, tối đa 1 MB), hoặc cả hai.</summary>
    [HttpPost("conversations/{id:guid}/messages")]
    [EnableRateLimiting(RateLimitPolicies.Chat)]
    [RequestSizeLimit(2 * 1024 * 1024)]
    public async Task<IActionResult> Send(Guid id, SendChatMessageRequest request, CancellationToken cancellationToken) =>
        this.ToActionResult(await chat.SendAsync(id, request, cancellationToken).ConfigureAwait(false));

    /// <summary>Tìm chữ trong một cuộc trò chuyện (quyết định 154). Dùng POST để từ cần tìm không nằm trên địa chỉ, không vào nhật ký truy cập.</summary>
    [HttpPost("conversations/{id:guid}/search")]
    [EnableRateLimiting(RateLimitPolicies.Chat)]
    public async Task<IActionResult> Search(Guid id, SearchChatRequest request, CancellationToken cancellationToken)
    {
        Response.Headers.CacheControl = "no-store";
        return this.ToActionResult(await chat.SearchAsync(id, request, cancellationToken).ConfigureAwait(false));
    }

    /// <summary>Chuyển tiếp một tin sang cuộc trò chuyện khác.</summary>
    [HttpPost("conversations/{id:guid}/messages/{messageId:guid}/forward")]
    [EnableRateLimiting(RateLimitPolicies.Chat)]
    public async Task<IActionResult> Forward(Guid id, Guid messageId, ForwardChatMessageRequest request, CancellationToken cancellationToken) =>
        this.ToActionResult(await chat.ForwardAsync(id, messageId, request, cancellationToken).ConfigureAwait(false));

    /// <summary>Không làm phiền và các câu trả lời nhanh của chính mình.</summary>
    [HttpGet("preferences")]
    public async Task<IActionResult> Preference(CancellationToken cancellationToken) =>
        this.ToActionResult(await chat.PreferenceAsync(cancellationToken).ConfigureAwait(false));

    [HttpPut("preferences/busy")]
    public async Task<IActionResult> SetBusy(SetChatBusyRequest request, CancellationToken cancellationToken) =>
        this.ToActionResult(await chat.SetBusyAsync(request, cancellationToken).ConfigureAwait(false));

    [HttpPut("preferences/quick-replies")]
    public async Task<IActionResult> SetQuickReplies(SetChatQuickRepliesRequest request, CancellationToken cancellationToken) =>
        this.ToActionResult(await chat.SetQuickRepliesAsync(request, cancellationToken).ConfigureAwait(false));

    [HttpPost("conversations/{id:guid}/read")]
    public async Task<IActionResult> MarkRead(Guid id, MarkChatReadRequest request, CancellationToken cancellationToken) =>
        this.ToActionResult(await chat.MarkReadAsync(id, request.Sequence, cancellationToken).ConfigureAwait(false));

    /// <summary>Thu hồi tin của mình.</summary>
    [HttpPost("conversations/{id:guid}/messages/{messageId:guid}/recall")]
    public async Task<IActionResult> Recall(Guid id, Guid messageId, CancellationToken cancellationToken) =>
        this.ToActionResult(await chat.RecallAsync(id, messageId, cancellationToken).ConfigureAwait(false));

    /// <summary>Mở phần che của hình: nhập lại mật khẩu của chính mình.</summary>
    [HttpPost("conversations/{id:guid}/messages/{messageId:guid}/reveal")]
    [EnableRateLimiting(RateLimitPolicies.Chat)]
    public async Task<IActionResult> Reveal(Guid id, Guid messageId, RevealChatImageRequest request, CancellationToken cancellationToken)
    {
        var result = await chat.RevealAsync(id, messageId, request, cancellationToken).ConfigureAwait(false);
        Response.Headers.CacheControl = "no-store";
        return this.ToActionResult(result, image => Ok(new { image = $"data:{image.ContentType};base64,{Convert.ToBase64String(image.Content)}" }));
    }

    /// <summary>Ai đã mở phần che của hình mình gửi.</summary>
    [HttpGet("conversations/{id:guid}/messages/{messageId:guid}/reveals")]
    public async Task<IActionResult> Reveals(Guid id, Guid messageId, CancellationToken cancellationToken) =>
        this.ToActionResult(await chat.RevealsAsync(id, messageId, cancellationToken).ConfigureAwait(false));

    [HttpGet("images/{id:guid}")]
    [Produces("image/png", "image/jpeg")]
    public async Task<IActionResult> Image(Guid id, CancellationToken cancellationToken)
    {
        var result = await chat.ImageAsync(id, cancellationToken).ConfigureAwait(false);
        Response.Headers.CacheControl = "no-store";
        return this.ToActionResult(result, image => File(image.Content, image.ContentType));
    }
}
