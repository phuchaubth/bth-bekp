using Consent.Application.Auth;
using Consent.Application.Settings;
using Consent.Application.Tests.Fakes;
using Consent.Domain.Auditing;
using Consent.Domain.Authorization;
using Consent.Domain.Identity;
using Consent.Domain.Settings;
using Consent.Shared;

namespace Consent.Application.Tests;

/// <summary>
/// Truy cập theo mạng (quyết định 80): quản trị lưu dải mạng của bệnh viện và bật giới hạn; ngoài mạng bệnh viện chỉ tài khoản có quyền
/// dùng từ ngoài mới đăng nhập, làm mới phiên được. Địa chỉ là ví dụ trong dải riêng (RFC 1918) và dải dành cho tài liệu (RFC 5737).
/// </summary>
public sealed class NetworkAccessServiceTests
{
    private const string Inside = "192.168.4.20";
    private const string Outside = "203.0.113.7";
    private const string Password = AppTestContext.DefaultPassword;

    private static AppTestContext Admin(string ip = Inside)
    {
        var ctx = new AppTestContext();
        var admin = ctx.AddUser("quantri", SystemRoles.Administrator);
        ctx.CurrentUser.UserId = admin.Id;
        ctx.CurrentUser.UserName = admin.UserName;
        ctx.Request.IpAddress = ip;
        return ctx;
    }

    private static UpdateNetworkAccessRequest Enable(params string[] networks) => new(true, networks);

    /// <summary>Bật giới hạn thẳng trong kho (như quản trị đã lưu), mạng bệnh viện là 192.168.0.0/16.</summary>
    private static void Restrict(AppTestContext ctx)
    {
        ctx.Store.SystemSettings.Add(SystemSetting.Create(SettingKeys.NetworkAccessNetworks, "192.168.0.0/16", ctx.Clock.UtcNow));
        ctx.Store.SystemSettings.Add(SystemSetting.Create(SettingKeys.NetworkAccessEnabled, "true", ctx.Clock.UtcNow));
    }

    private static string? Setting(AppTestContext ctx, string key) => ctx.Store.SystemSettings.SingleOrDefault(s => s.Key == key)?.Value;

    [Fact]
    public async Task ByDefault_NothingIsRestricted_AndTheCardShowsTheClientAddress()
    {
        var ctx = Admin(Outside);
        var service = ctx.CreateNetworkAccessService();

        var settings = await service.GetSettingsAsync(CancellationToken.None);

        Assert.False(settings.Enabled);
        Assert.Empty(settings.Networks);
        Assert.Equal(Outside, settings.ClientAddress);
        Assert.False(settings.ClientInside);
        Assert.Null(settings.UpdatedAtUtc);
        Assert.False(await service.IsOutsideAsync(CancellationToken.None));
    }

    [Fact]
    public async Task Enable_FromInside_SavesTheNetworks_AuditsAndRestrictsAtOnce()
    {
        var ctx = Admin();
        var service = ctx.CreateNetworkAccessService();

        var result = await service.UpdateAsync(Enable("192.168.0.0/16", "", " 10.10.5.7 ", "192.168.9.9/16"), CancellationToken.None);

        Assert.True(result.IsSuccess, result.Error?.Message);
        Assert.True(result.Value.Enabled);
        Assert.Equal(["192.168.0.0/16", "10.10.5.7"], result.Value.Networks);
        Assert.True(result.Value.ClientInside);
        Assert.Equal("quantri Demo (quantri)", result.Value.UpdatedBy);
        Assert.Equal(ctx.Clock.UtcNow, result.Value.UpdatedAtUtc);
        Assert.Equal("192.168.0.0/16,10.10.5.7", Setting(ctx, SettingKeys.NetworkAccessNetworks));
        Assert.Equal("true", Setting(ctx, SettingKeys.NetworkAccessEnabled));
        var audit = Assert.Single(ctx.Store.AuditLogs, a => a.Action == AuditActions.NetworkAccessUpdated);
        Assert.Contains("\"enabled\":true", audit.Details, StringComparison.Ordinal);
        Assert.Contains("192.168.0.0/16,10.10.5.7", audit.Details, StringComparison.Ordinal);
        Assert.Contains(Inside, audit.Details, StringComparison.Ordinal);

        Assert.False(await service.IsOutsideAsync(CancellationToken.None));
        ctx.Request.IpAddress = "10.10.5.7";
        Assert.False(await service.IsOutsideAsync(CancellationToken.None));
        ctx.Request.IpAddress = "10.10.5.8";
        Assert.True(await service.IsOutsideAsync(CancellationToken.None));
        ctx.Request.IpAddress = null;
        Assert.True(await service.IsOutsideAsync(CancellationToken.None));
    }

    [Fact]
    public async Task SavingTheSameSettingsAgain_ChangesNothing()
    {
        var ctx = Admin();
        var service = ctx.CreateNetworkAccessService();
        Assert.True((await service.UpdateAsync(Enable("192.168.0.0/16"), CancellationToken.None)).IsSuccess);
        var saved = ctx.Store.SaveCount;

        Assert.True((await service.UpdateAsync(Enable(" 192.168.0.0/16 "), CancellationToken.None)).IsSuccess);

        Assert.Equal(saved, ctx.Store.SaveCount);
        Assert.Single(ctx.Store.AuditLogs, a => a.Action == AuditActions.NetworkAccessUpdated);
    }

    [Fact]
    public async Task Enable_FromAMachineOutsideTheNetworks_IsRefused_SoTheHospitalIsNotLockedOutByMistake()
    {
        var ctx = Admin("10.20.0.5");
        var service = ctx.CreateNetworkAccessService();

        var result = await service.UpdateAsync(Enable("192.168.0.0/16"), CancellationToken.None);

        Assert.Equal("settings.network_self_outside", result.Error!.Code);
        Assert.Contains("10.20.0.5", result.Error.Message, StringComparison.Ordinal);
        Assert.Empty(ctx.Store.SystemSettings);
        Assert.DoesNotContain(ctx.Store.AuditLogs, a => a.Action == AuditActions.NetworkAccessUpdated);
    }

    [Fact]
    public async Task Enable_WhenTheServerSeesItself_ExplainsTheProxyProblem()
    {
        var ctx = Admin("127.0.0.1");
        var loopback = await ctx.CreateNetworkAccessService().UpdateAsync(Enable("192.168.0.0/16"), CancellationToken.None);
        Assert.Contains("chính máy chủ", loopback.Error!.Message, StringComparison.Ordinal);
        Assert.Contains("5.26", loopback.Error.Message, StringComparison.Ordinal);

        ctx.Request.IpAddress = "::1";
        Assert.Contains("chính máy chủ", (await ctx.CreateNetworkAccessService().UpdateAsync(Enable("192.168.0.0/16"), CancellationToken.None)).Error!.Message, StringComparison.Ordinal);

        ctx.Request.IpAddress = null;
        var unknown = await ctx.CreateNetworkAccessService().UpdateAsync(Enable("192.168.0.0/16"), CancellationToken.None);
        Assert.Contains("không biết địa chỉ", unknown.Error!.Message, StringComparison.Ordinal);
        Assert.Empty(ctx.Store.SystemSettings);
    }

    [Fact]
    public async Task InvalidLines_AreReportedOnTheNetworksField_AndNothingIsSaved()
    {
        var ctx = Admin();
        var service = ctx.CreateNetworkAccessService();

        var result = await service.UpdateAsync(Enable("192.168.0.0/16", "192.168.1", "0.0.0.0/0"), CancellationToken.None);

        Assert.Equal(ErrorType.Validation, result.Error!.Type);
        var errors = result.Error.FieldErrors!["networks"];
        Assert.Equal(2, errors.Length);
        Assert.StartsWith("Dòng 2 “192.168.1”", errors[0], StringComparison.Ordinal);
        Assert.StartsWith("Dòng 3 “0.0.0.0/0”", errors[1], StringComparison.Ordinal);
        Assert.Empty(ctx.Store.SystemSettings);

        var empty = await service.UpdateAsync(Enable("", " "), CancellationToken.None);
        Assert.Contains("ít nhất một dải", empty.Error!.FieldErrors!["networks"][0], StringComparison.Ordinal);
        Assert.Empty(ctx.Store.SystemSettings);
    }

    [Fact]
    public async Task TooLongList_IsRefused()
    {
        var ctx = Admin();
        var networks = Enumerable.Range(0, 14).Select(i => $"fd00:1234:5678:9abc:def0:1234:5678:{i + 1000:x4}").Prepend("192.168.0.0/16");

        var result = await ctx.CreateNetworkAccessService().UpdateAsync(Enable([.. networks]), CancellationToken.None);

        Assert.Contains("quá dài", result.Error!.FieldErrors!["networks"][0], StringComparison.Ordinal);
    }

    [Fact]
    public async Task Disable_WorksFromAnywhere_AndKeepsTheNetworksForNextTime()
    {
        var ctx = Admin();
        var service = ctx.CreateNetworkAccessService();
        Assert.True((await service.UpdateAsync(Enable("192.168.0.0/16"), CancellationToken.None)).IsSuccess);
        ctx.Request.IpAddress = Outside;
        ctx.Clock.Advance(TimeSpan.FromHours(2));

        var result = await service.UpdateAsync(new UpdateNetworkAccessRequest(false, ["192.168.0.0/16"]), CancellationToken.None);

        Assert.True(result.IsSuccess, result.Error?.Message);
        Assert.False(result.Value.Enabled);
        // Chỉ tắt, không sửa dải: lần lưu cuối là lúc tắt.
        Assert.Equal(ctx.Clock.UtcNow, result.Value.UpdatedAtUtc);
        Assert.Equal(ctx.Clock.UtcNow, (await service.GetSettingsAsync(CancellationToken.None)).UpdatedAtUtc);
        Assert.Equal(["192.168.0.0/16"], result.Value.Networks);
        Assert.Null(Setting(ctx, SettingKeys.NetworkAccessEnabled));
        Assert.Equal("192.168.0.0/16", Setting(ctx, SettingKeys.NetworkAccessNetworks));
        Assert.False(await service.IsOutsideAsync(CancellationToken.None));
        Assert.Equal(2, ctx.Store.AuditLogs.Count(a => a.Action == AuditActions.NetworkAccessUpdated));

        // Tắt và bỏ hết dải: không còn dòng nào.
        Assert.True((await service.UpdateAsync(new UpdateNetworkAccessRequest(false, []), CancellationToken.None)).IsSuccess);
        Assert.DoesNotContain(ctx.Store.SystemSettings, s => s.Key is SettingKeys.NetworkAccessNetworks or SettingKeys.NetworkAccessEnabled);
    }

    [Fact]
    public void StoredRows_AreReadSafely()
    {
        static SystemSetting Row(string key, string value) => SystemSetting.Create(key, value, DateTimeOffset.UnixEpoch);

        // Có dòng bật nhưng không còn dải nào đọc được (sửa tay trong CSDL): không giới hạn, tránh khóa cả bệnh viện.
        Assert.False(NetworkAccessService.Read([Row(SettingKeys.NetworkAccessEnabled, "true"), Row(SettingKeys.NetworkAccessNetworks, "abc")]).Enabled);
        Assert.True(NetworkAccessService.Read([Row(SettingKeys.NetworkAccessEnabled, "TRUE"), Row(SettingKeys.NetworkAccessNetworks, "10.0.0.0/8")]).Enabled);
        Assert.False(NetworkAccessService.Read([Row(SettingKeys.NetworkAccessEnabled, "false"), Row(SettingKeys.NetworkAccessNetworks, "10.0.0.0/8")]).Enabled);
        Assert.False(NetworkAccessService.Read([Row(SettingKeys.NetworkAccessNetworks, "10.0.0.0/8")]).Enabled);
    }

    [Fact]
    public async Task ChangesMadeDirectlyInTheDatabase_ApplyWhenTheCacheExpires_ButSavingAppliesAtOnce()
    {
        var ctx = Admin(Outside);
        ctx.NetworkCache = new NetworkAccessStateCache(TimeSpan.FromSeconds(5));
        var service = ctx.CreateNetworkAccessService();
        Assert.False(await service.IsOutsideAsync(CancellationToken.None));

        Restrict(ctx);
        Assert.False(await service.IsOutsideAsync(CancellationToken.None));
        ctx.Clock.Advance(TimeSpan.FromSeconds(5));
        Assert.True(await service.IsOutsideAsync(CancellationToken.None));

        // Tắt khẩn cấp bằng SQL: xóa dòng NetworkAccess.Enabled.
        ctx.Store.SystemSettings.RemoveAll(s => s.Key == SettingKeys.NetworkAccessEnabled);
        ctx.Clock.Advance(TimeSpan.FromSeconds(5));
        Assert.False(await service.IsOutsideAsync(CancellationToken.None));

        ctx.Request.IpAddress = Inside;
        Assert.True((await service.UpdateAsync(Enable("192.168.0.0/16"), CancellationToken.None)).IsSuccess);
        ctx.Request.IpAddress = Outside;
        Assert.True(await service.IsOutsideAsync(CancellationToken.None));
    }

    [Fact]
    public async Task Login_FromInside_Works_AsBefore()
    {
        var ctx = new AppTestContext();
        Restrict(ctx);
        ctx.AddUser("bacsi");
        ctx.Request.IpAddress = Inside;

        var result = await ctx.CreateAuthService().LoginAsync(new LoginRequest("bacsi", Password), CancellationToken.None);

        Assert.True(result.IsSuccess);
        Assert.DoesNotContain(Permissions.AccessRemote, result.Value.User.Permissions);
    }

    [Fact]
    public async Task Login_FromOutside_WithoutRemoteAccess_IsRefused_WithoutCheckingThePasswordOrCountingFailures()
    {
        var ctx = new AppTestContext(new AuthOptions { ChallengeAfterFailures = 0 });
        Restrict(ctx);
        var doctor = ctx.AddUser("bacsi");
        var deleted = ctx.AddUser("daxoa");
        deleted.Deactivate();
        deleted.Delete(Guid.NewGuid(), ctx.Clock.UtcNow);
        ctx.Request.IpAddress = Outside;
        var service = ctx.CreateAuthService();

        var right = await service.LoginAsync(new LoginRequest("bacsi", Password), CancellationToken.None);
        var unknown = await service.LoginAsync(new LoginRequest("khongco", Password), CancellationToken.None);
        var gone = await service.LoginAsync(new LoginRequest("daxoa", Password), CancellationToken.None);
        for (var i = 0; i < 8; i++)
        {
            Assert.Equal(NetworkAccessService.ErrorCode, (await service.LoginAsync(new LoginRequest("bacsi", "Sai-Mat-Khau-1"), CancellationToken.None)).Error!.Code);
        }

        // Cùng một câu báo: người dò từ Internet không biết tài khoản nào có thật, mật khẩu nào đúng.
        foreach (var error in new[] { right.Error!, unknown.Error!, gone.Error! })
        {
            Assert.Equal(NetworkAccessService.ErrorCode, error.Code);
            Assert.Equal(ErrorType.Forbidden, error.Type);
            Assert.Equal(NetworkAccessService.LoginBlockedMessage, error.Message);
        }

        Assert.Equal(0, doctor.FailedLoginCount);
        Assert.False(doctor.IsLockedOut(ctx.Clock.UtcNow));
        Assert.Null(doctor.LastLoginAtUtc);
        Assert.Empty(ctx.Store.RefreshTokens);
        Assert.Equal(11, ctx.Store.AuditLogs.Count(a => a.Action == AuditActions.LoginFailed && a.Details!.Contains("outside_network", StringComparison.Ordinal)));
        Assert.Contains(ctx.Store.AuditLogs, a => a.UserId == doctor.Id && a.IpAddress == Outside);
    }

    [Fact]
    public async Task Login_FromOutside_WithRemoteAccess_Works_AndWrongPasswordsStillLockTheAccount()
    {
        var ctx = new AppTestContext(new AuthOptions { ChallengeAfterFailures = 0 });
        Restrict(ctx);
        var leader = ctx.AddUser("lanhdao", SystemRoles.DepartmentHead);
        leader.SetRoles([ctx.RoleByCode(SystemRoles.DepartmentHead).Id, ctx.RoleByCode(SystemRoles.RemoteAccess).Id]);
        ctx.Request.IpAddress = Outside;
        var service = ctx.CreateAuthService();

        var ok = await service.LoginAsync(new LoginRequest("lanhdao", Password), CancellationToken.None);
        Assert.True(ok.IsSuccess);
        Assert.Contains(Permissions.AccessRemote, ok.Value.User.Permissions);
        Assert.Contains(Permissions.AccessRemote, ctx.Tokens.LastClaims!.Permissions);

        // Sai mật khẩu từ ngoài: cùng câu báo như tài khoản không được dùng từ ngoài, nhưng vẫn tính lần sai và khóa như thường.
        var wrong = await service.LoginAsync(new LoginRequest("lanhdao", "Sai-Mat-Khau-1"), CancellationToken.None);
        Assert.Equal(NetworkAccessService.LoginBlockedMessage, wrong.Error!.Message);
        Assert.Equal(1, leader.FailedLoginCount);
        Error? last = null;
        for (var i = 0; i < 4; i++)
        {
            last = (await service.LoginAsync(new LoginRequest("lanhdao", "Sai-Mat-Khau-1"), CancellationToken.None)).Error;
        }

        Assert.Equal("auth.locked_out", last!.Code);
    }

    [Fact]
    public async Task Administrator_IsNotRemoteByDefault_ButCanBeGivenTheRemoteAccessRole()
    {
        var ctx = new AppTestContext();
        Restrict(ctx);
        var admin = ctx.AddUser("quantri", SystemRoles.Administrator);
        ctx.Request.IpAddress = Outside;
        var service = ctx.CreateAuthService();

        Assert.Equal(NetworkAccessService.ErrorCode, (await service.LoginAsync(new LoginRequest("quantri", Password), CancellationToken.None)).Error!.Code);

        admin.SetRoles([ctx.RoleByCode(SystemRoles.Administrator).Id, ctx.RoleByCode(SystemRoles.RemoteAccess).Id]);
        var result = await service.LoginAsync(new LoginRequest("quantri", Password), CancellationToken.None);
        Assert.True(result.IsSuccess);
        Assert.Contains(Permissions.AccessRemote, result.Value.User.Permissions);
        Assert.Contains(Permissions.UsersManage, result.Value.User.Permissions);
    }

    [Fact]
    public async Task FirstLogin_WithPasswordToChange_MustBeInside_EvenWithRemoteAccess()
    {
        var ctx = new AppTestContext();
        Restrict(ctx);
        ctx.AddUser("moi", SystemRoles.RemoteAccess, mustChangePassword: true);
        ctx.Request.IpAddress = Outside;
        var service = ctx.CreateAuthService();

        Assert.Equal(NetworkAccessService.ErrorCode, (await service.LoginAsync(new LoginRequest("moi", Password), CancellationToken.None)).Error!.Code);

        ctx.Request.IpAddress = Inside;
        Assert.True((await service.LoginAsync(new LoginRequest("moi", Password), CancellationToken.None)).IsSuccess);
    }

    /// <summary>
    /// Quyết định 118: tài khoản đơn vị gửi mẫu là người ngoài bệnh viện, không có máy nào trong mạng bệnh viện, nên đăng nhập lần đầu
    /// (còn phải đổi mật khẩu tạm) và đổi mật khẩu từ ngoài được. Token lúc đó chưa có quyền nào; đổi mật khẩu xong mới có hai quyền cố
    /// định của vai trò. Nhân viên có vai trò dùng từ ngoài vẫn phải đăng nhập lần đầu trong bệnh viện (test ở trên).
    /// </summary>
    [Fact]
    public async Task SampleUnitAccount_SignsInAndChangesItsTemporaryPasswordFromOutside()
    {
        var ctx = new AppTestContext();
        Restrict(ctx);
        var unit = ctx.AddUser("donvi", SystemRoles.SampleUnit, mustChangePassword: true);
        ctx.Request.IpAddress = Outside;
        var service = ctx.CreateAuthService();

        // Sai mật khẩu từ ngoài: vẫn tính lần sai như mọi tài khoản dùng được từ ngoài.
        var wrong = await service.LoginAsync(new LoginRequest("donvi", "Sai-Mat-Khau-1"), CancellationToken.None);
        Assert.Equal(NetworkAccessService.LoginBlockedMessage, wrong.Error!.Message);
        Assert.Equal(1, unit.FailedLoginCount);

        var login = await service.LoginAsync(new LoginRequest("donvi", Password), CancellationToken.None);
        Assert.True(login.IsSuccess);
        Assert.True(login.Value.User.MustChangePassword);
        Assert.Empty(login.Value.User.Permissions);
        Assert.Empty(ctx.Tokens.LastClaims!.Permissions);
        Assert.Equal([SystemRoles.SampleUnit], ctx.Tokens.LastClaims.Roles);
        Assert.True((await service.RefreshAsync(login.Value.RefreshToken, CancellationToken.None)).IsSuccess);

        var changed = await service.ChangePasswordAsync(unit.Id, new ChangePasswordRequest(Password, "Mat-Khau-Moi-2026"), CancellationToken.None);
        Assert.True(changed.IsSuccess);
        Assert.False(changed.Value.User.MustChangePassword);
        Assert.Equal(
            [Permissions.AccessRemote, Permissions.SamplesRegister], changed.Value.User.Permissions.Order(StringComparer.Ordinal));
        Assert.True((await service.LoginAsync(new LoginRequest("donvi", "Mat-Khau-Moi-2026"), CancellationToken.None)).IsSuccess);
    }

    [Fact]
    public async Task Refresh_FromOutside_WithoutRemoteAccess_IsRefused_ButTheSessionIsKeptForBackInside()
    {
        var ctx = new AppTestContext();
        Restrict(ctx);
        ctx.AddUser("bacsi");
        ctx.Request.IpAddress = Inside;
        var service = ctx.CreateAuthService();
        var login = (await service.LoginAsync(new LoginRequest("bacsi", Password), CancellationToken.None)).Value;

        ctx.Request.IpAddress = Outside;
        var blocked = await service.RefreshAsync(login.RefreshToken, CancellationToken.None);
        Assert.Equal(NetworkAccessService.ErrorCode, blocked.Error!.Code);
        Assert.Equal(NetworkAccessService.BlockedMessage, blocked.Error.Message);
        Assert.False(Assert.Single(ctx.Store.RefreshTokens).IsRevoked);

        ctx.Request.IpAddress = Inside;
        Assert.True((await service.RefreshAsync(login.RefreshToken, CancellationToken.None)).IsSuccess);
    }

    [Fact]
    public async Task Refresh_FromOutside_WithRemoteAccess_Works()
    {
        var ctx = new AppTestContext();
        Restrict(ctx);
        ctx.AddUser("giamsat", SystemRoles.RemoteAccess);
        ctx.Request.IpAddress = Outside;
        var service = ctx.CreateAuthService();
        var login = (await service.LoginAsync(new LoginRequest("giamsat", Password), CancellationToken.None)).Value;

        Assert.True((await service.RefreshAsync(login.RefreshToken, CancellationToken.None)).IsSuccess);
    }

    [Fact]
    public async Task WithoutRestriction_EveryoneLogsInFromAnywhere()
    {
        var ctx = new AppTestContext();
        ctx.Store.SystemSettings.Add(SystemSetting.Create(SettingKeys.NetworkAccessNetworks, "192.168.0.0/16", ctx.Clock.UtcNow));
        ctx.AddUser("bacsi");
        ctx.Request.IpAddress = Outside;

        var result = await ctx.CreateAuthService().LoginAsync(new LoginRequest("bacsi", Password), CancellationToken.None);

        Assert.True(result.IsSuccess);
        Assert.Equal(AuthErrors.InvalidCredentials, (await ctx.CreateAuthService().LoginAsync(new LoginRequest("bacsi", "Sai-Mat-Khau-1"), CancellationToken.None)).Error);
    }

    [Fact]
    public void PermissionResolver_AdministratorHasEverythingButRemoteAccess_UnlessGivenTheRole()
    {
        var ctx = new AppTestContext();
        var admin = PermissionResolver.Resolve([ctx.RoleByCode(SystemRoles.Administrator)]);
        Assert.DoesNotContain(Permissions.AccessRemote, admin);
        // Lập phiếu gửi mẫu (quyết định 118) chỉ của tài khoản đơn vị gửi mẫu, quản trị cũng không có.
        Assert.DoesNotContain(Permissions.SamplesRegister, admin);
        Assert.Equal(PermissionCatalog.AllCodes.Count - 2, admin.Count);

        var both = PermissionResolver.Resolve([ctx.RoleByCode(SystemRoles.Administrator), ctx.RoleByCode(SystemRoles.RemoteAccess)]);
        Assert.Equal(PermissionCatalog.AllCodes.Count - 1, both.Count);
        Assert.Contains(Permissions.AccessRemote, both);
        Assert.Equal([Permissions.AccessRemote], PermissionResolver.Resolve([ctx.RoleByCode(SystemRoles.RemoteAccess)]));
    }
}
