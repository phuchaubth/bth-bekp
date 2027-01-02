using Consent.Application.Abstractions;
using Consent.Application.Common;
using Consent.Application.ConsentForms;
using Consent.Application.Notifications;
using Consent.Domain.Chat;
using Consent.Domain.Notifications;
using Consent.Shared;

namespace Consent.Application.Chat;

/// <summary>Nhắn người đang trực và gọi nhóm cấp cứu (quyết định 152).</summary>
public sealed partial class ChatService
{
    private const int PlaceMaxLength = 200;

    private static readonly PushPayload EmergencyPush =
        new(PushTopics.Chat, "GỌI CẤP CỨU", "Bấm để xem nơi cần hỗ trợ.", "/?chat=1", "chat-cap-cuu", Urgent: true);

    private static readonly Error AlreadySent =
        Error.Conflict("chat.emergency_sent", "Lần gọi này đã gửi. Mở danh sách trò chuyện để xem.");

    private static readonly Error TeamNotFound = Error.NotFound("chat.team_not_found", "Không tìm thấy nhóm cấp cứu này. Tải lại trang.");

    public async Task<Result<IReadOnlyList<ChatDutyGroupDto>>> OnDutyAsync(CancellationToken cancellationToken)
    {
        var (_, config, error) = await EnterAsync(cancellationToken).ConfigureAwait(false);
        if (error is not null)
        {
            return error;
        }

        var rows = await duty.ListAsync(config, cancellationToken).ConfigureAwait(false);
        var people = (await chat.ListPeopleAsync([.. rows.Select(r => r.UserId).Distinct()], cancellationToken).ConfigureAwait(false))
            .Where(p => p.CanChat)
            .ToDictionary(p => p.Id);
        var names = rows.Count == 0
            ? []
            : (await departments.ListAsync(includeInactive: true, cancellationToken).ConfigureAwait(false)).ToDictionary(d => d.Id, d => d.Name);
        return Result.Success<IReadOnlyList<ChatDutyGroupDto>>(
        [
            .. rows.Where(r => people.ContainsKey(r.UserId))
                .GroupBy(r => r.RosterId)
                .Select(g => new ChatDutyGroupDto(
                    g.First().DepartmentId is { } id ? names.GetValueOrDefault(id) ?? Unknown : g.First().Title ?? Unknown,
                    g.First().DepartmentId is null,
                    [.. g.Select(r => new ChatDutyPersonDto(ToDto(people[r.UserId], config), r.UntilUtc)).OrderBy(p => p.Person.FullName, StringComparer.CurrentCulture)]))
                .OrderByDescending(g => g.IsHospital)
                .ThenBy(g => g.Title, StringComparer.CurrentCulture),
        ]);
    }

    public async Task<Result<IReadOnlyList<ChatEmergencyTeamDto>>> EmergencyTeamsAsync(CancellationToken cancellationToken)
    {
        var (_, _, error) = await EnterAsync(cancellationToken).ConfigureAwait(false);
        return error is not null
            ? error
            : Result.Success<IReadOnlyList<ChatEmergencyTeamDto>>(
                [.. (await chat.ListTeamsAsync(cancellationToken).ConfigureAwait(false)).Select(t => new ChatEmergencyTeamDto(t.Id, t.Name, t.Members.Count))]);
    }

    /// <summary>
    /// Mọi nhân viên gọi được. Mỗi lần gọi là một cuộc trò chuyện riêng: người gọi thấy ai đã đọc, ai trả lời đang tới. Gửi lại cùng
    /// <see cref="CallChatEmergencyRequest.ClientId"/> thì vẫn là lần gọi đó.
    /// </summary>
    public async Task<Result<ChatIdDto>> CallEmergencyAsync(Guid teamId, CallChatEmergencyRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var (me, _, error) = await EnterAsync(cancellationToken).ConfigureAwait(false);
        if (error is not null)
        {
            return error;
        }

        var place = request.Place?.ReplaceLineEndings(" ").Trim();
        if (request.ClientId == Guid.Empty || place?.Length is not (>= 1 and <= PlaceMaxLength))
        {
            return Error.ValidationField("place", $"Nhập nơi cần hỗ trợ, tối đa {PlaceMaxLength} ký tự.");
        }

        if (await chat.GetTeamAsync(teamId, cancellationToken).ConfigureAwait(false) is not { } team)
        {
            return TeamNotFound;
        }

        var id = request.ClientId;
        var access = await chat.FindAccessAsync(id, me, cancellationToken).ConfigureAwait(false);
        if (access is { Conversation.IsEmergency: false } || (access is null && await chat.ExistsAsync(id, cancellationToken).ConfigureAwait(false)))
        {
            return AlreadySent;
        }

        if (access is null)
        {
            var members = (await chat.ListPeopleAsync([.. team.Members.Select(m => m.UserId)], cancellationToken).ConfigureAwait(false))
                .Where(p => p.CanChat && p.Id != me)
                .Select(p => p.Id)
                .ToList();
            if (members.Count == 0)
            {
                return Error.BusinessRule("chat.team_empty", "Nhóm này không còn ai nhận được tin. Hãy gọi điện thoại.");
            }

            var now = clock.UtcNow;
            chat.Add(ChatConversation.CreateEmergency(id, $"{team.Name} {now.ToOffset(ConsentFormService.VietnamOffset):HH:mm dd/MM}", now));
            chat.Add(ChatMember.Create(id, me, isAdmin: true, 0, now));
            foreach (var member in members)
            {
                chat.Add(ChatMember.Create(id, member, isAdmin: false, 0, now));
            }

            Audit("Chat.EmergencyCalled", id, new { teamId, memberIds = members });
            try
            {
                await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
            }
            catch (ConflictException)
            {
                return AlreadySent;
            }
        }

        var sent = await chat.AppendAsync(
            id, me, new ChatDraft(request.ClientId, $"GỌI CẤP CỨU. Nơi cần hỗ trợ: {place}", null, true, false), clock.UtcNow, cancellationToken).ConfigureAwait(false);
        if (!sent.Duplicate)
        {
            push.Notify((await chat.ListMemberRowsAsync(id, cancellationToken).ConfigureAwait(false)).Select(m => m.UserId), EmergencyPush);
        }

        return new ChatIdDto(id);
    }

    public async Task<Result<IReadOnlyList<ChatEmergencyTeamDetailDto>>> EmergencyTeamDetailsAsync(CancellationToken cancellationToken)
    {
        var (_, config, error) = await EnterAsync(cancellationToken).ConfigureAwait(false);
        if (error is not null)
        {
            return error;
        }

        var teams = await chat.ListTeamsAsync(cancellationToken).ConfigureAwait(false);
        var people = (await chat.ListPeopleAsync([.. teams.SelectMany(t => t.Members).Select(m => m.UserId).Distinct()], cancellationToken).ConfigureAwait(false))
            .ToDictionary(p => p.Id);
        return Result.Success<IReadOnlyList<ChatEmergencyTeamDetailDto>>(
        [
            .. teams.Select(t => new ChatEmergencyTeamDetailDto(
                t.Id,
                t.Name,
                [.. t.Members.Select(m => people.GetValueOrDefault(m.UserId)).OfType<ChatPerson>().OrderBy(p => p.FullName, StringComparer.CurrentCulture).Select(p => ToDto(p, config))])),
        ]);
    }

    /// <param name="id"><c>null</c> là lập nhóm mới.</param>
    public async Task<Result<ChatIdDto>> SaveEmergencyTeamAsync(Guid? id, SaveChatEmergencyTeamRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var (_, _, error) = await EnterAsync(cancellationToken).ConfigureAwait(false);
        if (error is not null)
        {
            return error;
        }

        if (request.Name?.Trim().Length is not (>= 1 and <= ChatEmergencyTeam.NameMaxLength))
        {
            return Error.ValidationField("name", $"Tên nhóm phải có từ 1 đến {ChatEmergencyTeam.NameMaxLength} ký tự.");
        }

        var members = (request.MemberIds ?? []).Distinct().ToList();
        if (members.Count == 0)
        {
            return Error.ValidationField("memberIds", "Chọn ít nhất một người.");
        }

        var team = id is { } existing ? await chat.GetTeamAsync(existing, cancellationToken).ConfigureAwait(false) : null;
        if (id is not null && team is null)
        {
            return TeamNotFound;
        }

        // Người đã ngưng sử dụng vẫn được giữ trong nhóm cũ; chỉ kiểm tra người mới thêm. Chừa một chỗ cho người gọi.
        var added = members.Where(m => team is null || team.Members.All(t => t.UserId != m)).ToList();
        if (await MembersErrorAsync(added, members.Count - added.Count + 1, cancellationToken).ConfigureAwait(false) is { } membersError)
        {
            return membersError;
        }

        if (team is null)
        {
            if ((await chat.ListTeamsAsync(cancellationToken).ConfigureAwait(false)).Count >= ChatEmergencyTeam.MaxTeams)
            {
                return Error.BusinessRule("chat.too_many_teams", $"Tối đa {ChatEmergencyTeam.MaxTeams} nhóm cấp cứu.");
            }

            team = ChatEmergencyTeam.Create(request.Name!, members);
            chat.Add(team);
        }
        else
        {
            team.Update(request.Name!, members);
        }

        Audit("Chat.EmergencyTeamSaved", nameof(ChatEmergencyTeam), team.Id, new { memberIds = members });
        await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return new ChatIdDto(team.Id);
    }

    public async Task<Result> DeleteEmergencyTeamAsync(Guid id, CancellationToken cancellationToken)
    {
        var (_, _, error) = await EnterAsync(cancellationToken).ConfigureAwait(false);
        if (error is not null)
        {
            return Result.Failure(error);
        }

        if (await chat.GetTeamAsync(id, cancellationToken).ConfigureAwait(false) is not { } team)
        {
            return Result.Failure(TeamNotFound);
        }

        chat.Remove(team);
        Audit("Chat.EmergencyTeamDeleted", nameof(ChatEmergencyTeam), id, null);
        await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return Result.Success();
    }
}
