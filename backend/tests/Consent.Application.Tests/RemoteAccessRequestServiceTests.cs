using Consent.Application.Auth;
using Consent.Application.Settings;
using Consent.Application.Tests.Fakes;
using Consent.Domain.Auditing;
using Consent.Domain.Identity;
using Consent.Domain.Settings;
using Consent.Shared;

namespace Consent.Application.Tests;

/// <summary>
/// Yêu cầu dùng từ ngoài mạng bệnh viện (quyết định 92): người bị chặn gửi yêu cầu kèm địa chỉ máy, quản trị duyệt có thời hạn; còn
/// hạn thì đúng tài khoản đó dùng được từ đúng địa chỉ đó. Địa chỉ là ví dụ trong dải riêng (RFC 1918) và dải tài liệu (RFC 5737).
/// </summary>
public sealed class RemoteAccessRequestServiceTests
{
    private const string Outside = "203.0.113.7";
    private const string OtherOutside = "203.0.113.99";
    private const string Password = AppTestContext.DefaultPassword;
    private const string Inside = "10.10.5.20";

    private sealed record World(AppTestContext Ctx, User Admin, User Nurse);

    /// <summary>Đang giới hạn (mạng bệnh viện 10.10.0.0/16); quản trị ở trong, điều dưỡng ở ngoài.</summary>
    private static World Restricted()
    {
        var ctx = new AppTestContext();
        var admin = ctx.AddUser("quantri", SystemRoles.Administrator);
        var nurse = ctx.AddUser("dieuduong", SystemRoles.Nurse);
        ctx.Store.SystemSettings.Add(SystemSetting.Create(SettingKeys.NetworkAccessNetworks, "10.10.0.0/16", ctx.Clock.UtcNow));
        ctx.Store.SystemSettings.Add(SystemSetting.Create(SettingKeys.NetworkAccessEnabled, "true", ctx.Clock.UtcNow));
        ctx.Request.IpAddress = Outside;
        return new World(ctx, admin, nurse);
    }

    private static void ActAsAdmin(World w)
    {
        w.Ctx.CurrentUser.UserId = w.Admin.Id;
        w.Ctx.CurrentUser.UserName = w.Admin.UserName;
        w.Ctx.Request.IpAddress = Inside;
    }

    private static void ActAsOutsider(World w, string ip = Outside)
    {
        w.Ctx.CurrentUser.UserId = null;
        w.Ctx.CurrentUser.UserName = null;
        w.Ctx.Request.IpAddress = ip;
    }

    private static Task<Result<RemoteAccessSubmitResult>> Submit(World w, string userName = "dieuduong", string password = Password, string reason = "Trực từ xa") =>
        w.Ctx.CreateRemoteAccessRequestService().SubmitAsync(new SubmitRemoteAccessRequest(userName, password, reason), CancellationToken.None);

    private static async Task<RemoteAccessRequest> SubmitAndApprove(World w, int hours = 24)
    {
        Assert.True((await Submit(w)).IsSuccess);
        var request = w.Ctx.Store.RemoteAccessRequests.Single();
        ActAsAdmin(w);
        var approved = await w.Ctx.CreateRemoteAccessRequestService().ApproveAsync(request.Id, new ApproveRemoteAccessRequest(hours), CancellationToken.None);
        Assert.True(approved.IsSuccess, approved.Error?.Message);
        ActAsOutsider(w);
        return request;
    }

    private static Task<Result<AuthSession>> Login(World w, string userName = "dieuduong") =>
        w.Ctx.CreateAuthService().LoginAsync(new LoginRequest(userName, Password), CancellationToken.None);

    [Fact]
    public async Task Submit_WithTheRightPassword_RecordsTheServerSeenAddress_AndAudits()
    {
        var w = Restricted();

        var result = await Submit(w, reason: "  Trực từ xa  ");

        Assert.True(result.IsSuccess);
        Assert.Equal(Outside, result.Value!.ClientAddress);
        var request = Assert.Single(w.Ctx.Store.RemoteAccessRequests);
        Assert.Equal(w.Nurse.Id, request.UserId);
        Assert.Equal(Outside, request.IpAddress);
        Assert.Equal("Trực từ xa", request.Reason);
        Assert.Equal(RemoteAccessRequestStatus.Pending, request.Status);
        Assert.Equal("dieuduong Demo (dieuduong)", request.RequesterName);
        var audit = Assert.Single(w.Ctx.Store.AuditLogs, a => a.Action == AuditActions.RemoteAccessRequested);
        Assert.Contains(Outside, audit.Details, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("dieuduong", "sai-mat-khau")]
    [InlineData("khongco", Password)]
    public async Task Submit_WithWrongCredentials_AnswersTheSame_ButRecordsNothing_AndDoesNotCountAFailedLogin(string userName, string password)
    {
        var w = Restricted();

        var result = await Submit(w, userName, password);

        Assert.True(result.IsSuccess);
        Assert.Equal(Outside, result.Value!.ClientAddress);
        Assert.Empty(w.Ctx.Store.RemoteAccessRequests);
        Assert.Equal(0, w.Nurse.FailedLoginCount);
        Assert.Single(w.Ctx.Store.AuditLogs, a => a.Action == AuditActions.RemoteAccessRequestFailed);
    }

    [Fact]
    public async Task Submit_ForAnInactiveAccount_RecordsNothing()
    {
        var w = Restricted();
        w.Ctx.AddUser("nghiviec", SystemRoles.Nurse, active: false);

        Assert.True((await Submit(w, "nghiviec")).IsSuccess);

        Assert.Empty(w.Ctx.Store.RemoteAccessRequests);
    }

    [Fact]
    public async Task Submit_FromInside_OrWhenNotRestricted_IsRefused()
    {
        var w = Restricted();
        w.Ctx.Request.IpAddress = Inside;

        var result = await Submit(w);

        Assert.Equal("remote_access.not_outside", result.Error!.Code);
        Assert.Empty(w.Ctx.Store.RemoteAccessRequests);
    }

    [Theory]
    [InlineData("", Password, "Lý do", "userName")]
    [InlineData("dieuduong", "", "Lý do", "password")]
    [InlineData("dieuduong", Password, " ", "reason")]
    public async Task Submit_RequiresEveryField(string userName, string password, string reason, string field)
    {
        var w = Restricted();

        var result = await Submit(w, userName, password, reason);

        Assert.Equal(ErrorType.Validation, result.Error!.Type);
        Assert.True(result.Error.FieldErrors!.ContainsKey(field));
    }

    [Fact]
    public async Task Submit_Again_WhilePending_UpdatesTheSameRequest_WithTheNewAddress()
    {
        var w = Restricted();
        await Submit(w);
        ActAsOutsider(w, OtherOutside);
        w.Ctx.Clock.Advance(TimeSpan.FromMinutes(5));

        await Submit(w, reason: "Đổi mạng");

        var request = Assert.Single(w.Ctx.Store.RemoteAccessRequests);
        Assert.Equal(OtherOutside, request.IpAddress);
        Assert.Equal("Đổi mạng", request.Reason);
        Assert.Equal(w.Ctx.Clock.UtcNow, request.RequestedAtUtc);
    }

    [Fact]
    public async Task Submit_StopsRecording_WhenTooManyArePending()
    {
        var w = Restricted();
        for (var i = 0; i < RemoteAccessRequestService.MaxPending; i++)
        {
            var other = w.Ctx.AddUser($"nv{i}", SystemRoles.Nurse);
            w.Ctx.Store.RemoteAccessRequests.Add(RemoteAccessRequest.Create(other.Id, other.UserName, Outside, "x", w.Ctx.Clock.UtcNow));
        }

        Assert.True((await Submit(w)).IsSuccess);

        Assert.DoesNotContain(w.Ctx.Store.RemoteAccessRequests, r => r.UserId == w.Nurse.Id);
    }

    [Fact]
    public async Task BeforeApproval_TheAccountStillCannotLogInFromOutside()
    {
        var w = Restricted();
        await Submit(w);

        var login = await Login(w);

        Assert.Equal(NetworkAccessService.ErrorCode, login.Error!.Code);
    }

    [Fact]
    public async Task AfterApproval_ThatAccountLogsIn_FromThatAddressOnly_UntilItExpires()
    {
        var w = Restricted();
        var request = await SubmitAndApprove(w, hours: 8);

        Assert.Equal(RemoteAccessRequestStatus.Approved, request.Status);
        Assert.Equal(w.Ctx.Clock.UtcNow.AddHours(8), request.ValidUntilUtc);
        Assert.Equal("quantri Demo (quantri)", request.DecidedByName);
        Assert.True((await Login(w)).IsSuccess);
        Assert.True(await w.Ctx.CreateNetworkAccessService().HasGrantAsync(w.Nurse.Id, CancellationToken.None));

        // Địa chỉ khác: vẫn bị chặn.
        ActAsOutsider(w, OtherOutside);
        Assert.Equal(NetworkAccessService.ErrorCode, (await Login(w)).Error!.Code);

        // Tài khoản khác ở cùng địa chỉ: vẫn bị chặn.
        ActAsOutsider(w);
        w.Ctx.AddUser("bacsi", SystemRoles.Doctor);
        Assert.Equal(NetworkAccessService.ErrorCode, (await Login(w, "bacsi")).Error!.Code);

        // Vừa hết hạn: bị chặn lại.
        w.Ctx.Clock.Advance(TimeSpan.FromHours(8));
        Assert.Equal(NetworkAccessService.ErrorCode, (await Login(w)).Error!.Code);
        Assert.False(await w.Ctx.CreateNetworkAccessService().HasGrantAsync(w.Nurse.Id, CancellationToken.None));
    }

    [Fact]
    public async Task Expiry_IsExact_EvenWhileTheGrantListIsStillCached()
    {
        var w = Restricted();
        w.Ctx.GrantCache = new RemoteAccessGrantCache(TimeSpan.FromSeconds(5));
        await SubmitAndApprove(w, hours: 1);

        // Còn 2 giây: vẫn dùng được, danh sách đã duyệt được giữ trong bộ nhớ 5 giây.
        w.Ctx.Clock.Advance(TimeSpan.FromHours(1) - TimeSpan.FromSeconds(2));
        Assert.True(await w.Ctx.CreateNetworkAccessService().HasGrantAsync(w.Nurse.Id, CancellationToken.None));

        // 3 giây sau đã quá hạn 1 giây, danh sách trong bộ nhớ chưa làm mới: vẫn phải chặn.
        w.Ctx.Clock.Advance(TimeSpan.FromSeconds(3));
        Assert.False(await w.Ctx.CreateNetworkAccessService().HasGrantAsync(w.Nurse.Id, CancellationToken.None));
    }

    [Fact]
    public async Task ApprovedAddress_WrittenAsIpv6MappedIpv4_StillMatches()
    {
        var w = Restricted();
        await SubmitAndApprove(w);
        w.Ctx.Request.IpAddress = "::ffff:" + Outside;

        Assert.True(await w.Ctx.CreateNetworkAccessService().HasGrantAsync(w.Nurse.Id, CancellationToken.None));
    }

    [Fact]
    public async Task ApprovedAddress_IsNotAHospitalNetwork()
    {
        var w = Restricted();
        await SubmitAndApprove(w);

        Assert.True(await w.Ctx.CreateNetworkAccessService().IsOutsideAsync(CancellationToken.None));
    }

    [Fact]
    public async Task AfterApproval_RefreshWorksFromThatAddress_AndIsBlockedAfterRevoke()
    {
        var w = Restricted();
        var request = await SubmitAndApprove(w);
        var session = await Login(w);
        Assert.True((await w.Ctx.CreateAuthService().RefreshAsync(session.Value!.RefreshToken, CancellationToken.None)).IsSuccess);

        ActAsAdmin(w);
        var revoked = await w.Ctx.CreateRemoteAccessRequestService().RevokeAsync(request.Id, new DecideRemoteAccessRequest("Hết đợt trực"), CancellationToken.None);
        ActAsOutsider(w);

        Assert.True(revoked.IsSuccess);
        Assert.Equal("Revoked", revoked.Value!.Status);
        Assert.Equal(NetworkAccessService.ErrorCode, (await Login(w)).Error!.Code);
        Assert.Single(w.Ctx.Store.AuditLogs, a => a.Action == AuditActions.RemoteAccessRevoked);
    }

    [Fact]
    public async Task Approve_ClearsTheGrantCache_SoItWorksAtOnce()
    {
        var w = Restricted();
        w.Ctx.GrantCache = new RemoteAccessGrantCache(TimeSpan.FromMinutes(1));
        await Submit(w);
        Assert.False(await w.Ctx.CreateNetworkAccessService().HasGrantAsync(w.Nurse.Id, CancellationToken.None));

        ActAsAdmin(w);
        await w.Ctx.CreateRemoteAccessRequestService().ApproveAsync(w.Ctx.Store.RemoteAccessRequests.Single().Id, new ApproveRemoteAccessRequest(1), CancellationToken.None);
        ActAsOutsider(w);

        Assert.True(await w.Ctx.CreateNetworkAccessService().HasGrantAsync(w.Nurse.Id, CancellationToken.None));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(721)]
    public async Task Approve_RejectsHoursOutOfRange(int hours)
    {
        var w = Restricted();
        await Submit(w);
        ActAsAdmin(w);

        var result = await w.Ctx.CreateRemoteAccessRequestService().ApproveAsync(
            w.Ctx.Store.RemoteAccessRequests.Single().Id, new ApproveRemoteAccessRequest(hours), CancellationToken.None);

        Assert.Equal(ErrorType.Validation, result.Error!.Type);
        Assert.Equal(RemoteAccessRequestStatus.Pending, w.Ctx.Store.RemoteAccessRequests.Single().Status);
    }

    [Fact]
    public async Task Approve_Twice_IsAConflict_AndOnesOwnRequest_CannotBeSelfApproved()
    {
        var w = Restricted();
        var request = await SubmitAndApprove(w);
        ActAsAdmin(w);
        var service = w.Ctx.CreateRemoteAccessRequestService();

        Assert.Equal(ErrorType.Conflict, (await service.ApproveAsync(request.Id, new ApproveRemoteAccessRequest(1), CancellationToken.None)).Error!.Type);
        Assert.Equal(ErrorType.NotFound, (await service.ApproveAsync(Guid.NewGuid(), new ApproveRemoteAccessRequest(1), CancellationToken.None)).Error!.Type);

        ActAsOutsider(w);
        await Submit(w, "quantri");
        var own = w.Ctx.Store.RemoteAccessRequests.Single(r => r.UserId == w.Admin.Id);
        ActAsAdmin(w);
        Assert.Equal("remote_access.self", (await service.ApproveAsync(own.Id, new ApproveRemoteAccessRequest(1), CancellationToken.None)).Error!.Code);
    }

    [Fact]
    public async Task Reject_KeepsTheAccountBlocked_AndANewRequestCanBeSent()
    {
        var w = Restricted();
        await Submit(w);
        ActAsAdmin(w);
        var rejected = await w.Ctx.CreateRemoteAccessRequestService().RejectAsync(
            w.Ctx.Store.RemoteAccessRequests.Single().Id, new DecideRemoteAccessRequest(" Không rõ lý do "), CancellationToken.None);
        ActAsOutsider(w);

        Assert.Equal("Rejected", rejected.Value!.Status);
        Assert.Equal("Không rõ lý do", rejected.Value.DecisionNote);
        Assert.Equal(NetworkAccessService.ErrorCode, (await Login(w)).Error!.Code);
        await Submit(w);
        Assert.Equal(2, w.Ctx.Store.RemoteAccessRequests.Count);
    }

    [Fact]
    public async Task List_SplitsPending_Active_AndHistory_WithExpiredShownAsExpired()
    {
        var w = Restricted();
        await SubmitAndApprove(w, hours: 1);
        var doctor = w.Ctx.AddUser("bacsi", SystemRoles.Doctor);
        await Submit(w, "bacsi");
        ActAsAdmin(w);
        var service = w.Ctx.CreateRemoteAccessRequestService();

        var list = await service.ListAsync(CancellationToken.None);
        Assert.Equal(doctor.Id, w.Ctx.Store.RemoteAccessRequests.Single(r => r.Id == list.Pending.Single().Id).UserId);
        Assert.Equal("Approved", list.Active.Single().Status);
        Assert.Empty(list.History);
        Assert.Equal(1, await service.CountPendingAsync(CancellationToken.None));

        w.Ctx.Clock.Advance(TimeSpan.FromHours(2));
        list = await service.ListAsync(CancellationToken.None);
        Assert.Empty(list.Active);
        Assert.Equal("Expired", list.History.Single().Status);
    }
}
