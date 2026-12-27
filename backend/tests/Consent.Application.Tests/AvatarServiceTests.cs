using Consent.Application.Tests.Fakes;
using Consent.Application.Users;
using Consent.Domain.Authorization;

namespace Consent.Application.Tests;

/// <summary>Hình đại diện vẽ sẵn (quyết định 157).</summary>
public sealed class AvatarServiceTests
{
    private static AvatarService Service(AppTestContext ctx) => new(new InMemoryUserRepository(ctx.Store), ctx.CurrentUser, ctx.Store);

    [Fact]
    public async Task Staff_ChoosesChangesAndClearsTheirOwn()
    {
        var ctx = new AppTestContext();
        var me = ctx.AddUser("dieuduong");
        ctx.AddUser("bacsi");
        ctx.CurrentUser.UserId = me.Id;
        ctx.CurrentUser.Permissions.Add(Permissions.UsersRead);

        Assert.True((await Service(ctx).SaveMineAsync(new SaveAvatarRequest("nu-02"), CancellationToken.None)).IsSuccess);
        Assert.True((await Service(ctx).SaveMineAsync(new SaveAvatarRequest("giap-12"), CancellationToken.None)).IsSuccess);
        Assert.Equal(new(me.Id, "giap-12"), Assert.Single((await Service(ctx).ListAsync(CancellationToken.None)).Value));
        Assert.True((await Service(ctx).SaveMineAsync(new SaveAvatarRequest(null), CancellationToken.None)).IsSuccess);
        Assert.Empty((await Service(ctx).ListAsync(CancellationToken.None)).Value);
    }

    [Theory]
    [InlineData("")]
    [InlineData("nam-1")]
    [InlineData("nam-01\n")]
    [InlineData("NAM-01")]
    [InlineData("nam-01-02")]
    [InlineData("khunglong-01")]
    [InlineData("nu-٠١")]
    [InlineData("data:image/jpeg;base64,AAAA")]
    [InlineData("https://vidu.example/anh.jpg")]
    public async Task AnythingButACode_IsRejected(string value)
    {
        var ctx = new AppTestContext();
        var me = ctx.AddUser("dieuduong");
        ctx.CurrentUser.UserId = me.Id;
        ctx.CurrentUser.Permissions.Add(Permissions.UsersRead);
        Assert.True((await Service(ctx).SaveMineAsync(new SaveAvatarRequest(value), CancellationToken.None)).IsFailure);
        Assert.Null(me.AvatarCode);
    }

    [Fact]
    public async Task Kiosk_IsRefused()
    {
        var ctx = new AppTestContext();
        var kiosk = ctx.AddUser("kiosk");
        ctx.CurrentUser.UserId = kiosk.Id;
        ctx.CurrentUser.Permissions.Add(Permissions.KioskUse);
        Assert.True((await Service(ctx).ListAsync(CancellationToken.None)).IsFailure);
        Assert.True((await Service(ctx).SaveMineAsync(new SaveAvatarRequest("nam-01"), CancellationToken.None)).IsFailure);
    }
}
