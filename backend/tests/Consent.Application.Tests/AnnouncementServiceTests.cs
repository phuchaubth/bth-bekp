using Consent.Application.Announcements;
using Consent.Application.Tests.Fakes;
using Consent.Domain.Announcements;
using Consent.Domain.Authorization;
using Consent.Domain.Identity;
using Consent.Shared;

namespace Consent.Application.Tests;

/// <summary>Thông báo toàn hệ thống (quyết định 144). Dữ liệu giả lập.</summary>
public sealed class AnnouncementServiceTests
{
    private readonly AppTestContext _ctx = new();
    private readonly User _manager;
    private readonly User _nurse;
    private readonly User _doctor;

    public AnnouncementServiceTests()
    {
        _manager = _ctx.AddUser("quantri", SystemRoles.Administrator);
        _nurse = _ctx.AddUser("dieuduong", SystemRoles.Nurse);
        _doctor = _ctx.AddUser("bacsi", SystemRoles.Doctor);
        ActAs(_manager);
    }

    private AnnouncementService Service => _ctx.CreateAnnouncementService();

    private DateTimeOffset Now => _ctx.Clock.UtcNow;

    private void ActAs(User user)
    {
        _ctx.CurrentUser.UserId = user.Id;
        _ctx.CurrentUser.Permissions.Clear();
        foreach (var permission in _ctx.Store.Roles.Where(r => user.RoleIds.Contains(r.Id)).SelectMany(r => r.Permissions))
        {
            _ctx.CurrentUser.Permissions.Add(permission.PermissionCode);
        }
    }

    private static AnnouncementBlock Text(string text) => new(AnnouncementBlockType.Paragraph, Runs: [new(text, Bold: true, Color: AnnouncementColor.Red)]);

    private static AnnouncementBlock Picture(Guid id) => new(AnnouncementBlockType.Image, ImageId: id);

    private SaveAnnouncementRequest Request(params AnnouncementBlock[] blocks) =>
        new(AnnouncementKind.General, "Chúc mừng năm mới (giả lập)", "🎉", "red", blocks, Now, Now.AddDays(7));

    private async Task<AnnouncementDto> PublishAsync(params AnnouncementBlock[] blocks)
    {
        ActAs(_manager);
        var created = await Service.CreateAsync(Request(blocks), CancellationToken.None);
        Assert.True(created.IsSuccess, created.Error?.Message);
        Assert.Equal(AnnouncementStatus.Draft, created.Value.Status);
        var published = await Service.PublishAsync(created.Value.Id, CancellationToken.None);
        Assert.True(published.IsSuccess, published.Error?.Message);
        return published.Value;
    }

    private async Task<Guid> UploadAsync() =>
        (await Service.UploadImageAsync(new(Convert.ToBase64String(TestPng.Signature())), CancellationToken.None)).Value.Id;

    private async Task<IReadOnlyList<ActiveAnnouncementDto>> SeenByAsync(User user)
    {
        ActAs(user);
        return (await Service.ActiveAsync(CancellationToken.None)).Value;
    }

    [Fact]
    public async Task Published_ShowsToEveryone_UntilEachAcknowledges()
    {
        var item = await PublishAsync(Text("Nội dung"));

        var seen = Assert.Single(await SeenByAsync(_nurse));
        var run = Assert.Single(Assert.Single(seen.Blocks).Runs!);
        Assert.Equal(new AnnouncementRun("Nội dung", Bold: true, Color: AnnouncementColor.Red), run);

        Assert.True((await Service.AcknowledgeAsync(item.Id, CancellationToken.None)).IsSuccess);
        Assert.True((await Service.AcknowledgeAsync(item.Id, CancellationToken.None)).IsSuccess);
        Assert.Empty(await SeenByAsync(_nurse));
        Assert.Single(await SeenByAsync(_doctor));

        ActAs(_manager);
        Assert.Equal(1, Assert.Single((await Service.ListAsync(CancellationToken.None)).Value).ReadCount);
    }

    [Fact]
    public async Task DraftScheduledStoppedExpired_AreNotShown()
    {
        var draft = (await Service.CreateAsync(Request(Text("Nháp")), CancellationToken.None)).Value;
        Assert.Empty(await SeenByAsync(_nurse));
        Assert.False((await Service.AcknowledgeAsync(draft.Id, CancellationToken.None)).IsSuccess);

        ActAs(_manager);
        await Service.UpdateAsync(draft.Id, Request(Text("Hẹn giờ")) with { StartsAtUtc = Now.AddHours(1) }, CancellationToken.None);
        Assert.Equal(AnnouncementStatus.Scheduled, (await Service.PublishAsync(draft.Id, CancellationToken.None)).Value.Status);
        Assert.Empty(await SeenByAsync(_nurse));

        _ctx.Clock.Advance(TimeSpan.FromHours(1));
        Assert.Single(await SeenByAsync(_nurse));

        ActAs(_manager);
        Assert.Equal(AnnouncementStatus.Stopped, (await Service.StopAsync(draft.Id, CancellationToken.None)).Value.Status);
        Assert.Empty(await SeenByAsync(_nurse));

        ActAs(_manager);
        Assert.True((await Service.PublishAsync(draft.Id, CancellationToken.None)).IsSuccess);
        _ctx.Clock.Advance(TimeSpan.FromDays(8));
        Assert.Empty(await SeenByAsync(_nurse));
        ActAs(_manager);
        await Service.StopAsync(draft.Id, CancellationToken.None);
        Assert.Equal("announcements.ended", (await Service.PublishAsync(draft.Id, CancellationToken.None)).Error!.Code);
    }

    [Fact]
    public async Task Update_KeepsReads_UnlessShowAgain()
    {
        var item = await PublishAsync(Text("Bản đầu"));
        ActAs(_nurse);
        await Service.AcknowledgeAsync(item.Id, CancellationToken.None);

        ActAs(_manager);
        Assert.Equal(1, (await Service.UpdateAsync(item.Id, Request(Text("Sửa chính tả")), CancellationToken.None)).Value.ReadCount);
        Assert.Empty(await SeenByAsync(_nurse));

        ActAs(_manager);
        Assert.Equal(0, (await Service.UpdateAsync(item.Id, Request(Text("Nội dung mới")) with { ShowAgain = true }, CancellationToken.None)).Value.ReadCount);
        Assert.Equal("Nội dung mới", Assert.Single(await SeenByAsync(_nurse)).Blocks[0].Runs![0].Text);
    }

    [Fact]
    public async Task OnlyManagers_CanManage()
    {
        var item = await PublishAsync(Text("Nội dung"));
        ActAs(_nurse);

        Assert.Equal(ErrorType.Forbidden, (await Service.ListAsync(CancellationToken.None)).Error!.Type);
        Assert.Equal(ErrorType.Forbidden, (await Service.CreateAsync(Request(Text("x")), CancellationToken.None)).Error!.Type);
        Assert.Equal(ErrorType.Forbidden, (await Service.UpdateAsync(item.Id, Request(Text("x")), CancellationToken.None)).Error!.Type);
        Assert.Equal(ErrorType.Forbidden, (await Service.PublishAsync(item.Id, CancellationToken.None)).Error!.Type);
        Assert.Equal(ErrorType.Forbidden, (await Service.StopAsync(item.Id, CancellationToken.None)).Error!.Type);
        Assert.Equal(ErrorType.Forbidden, (await Service.DeleteAsync(item.Id, CancellationToken.None)).Error!.Type);
        Assert.Equal(ErrorType.Forbidden, (await Service.UploadImageAsync(new("x"), CancellationToken.None)).Error!.Type);
    }

    [Fact]
    public async Task Images_FollowTheirAnnouncement()
    {
        var kept = await UploadAsync();
        var dropped = await UploadAsync();
        ActAs(_nurse);
        Assert.False((await Service.ImageAsync(kept, CancellationToken.None)).IsSuccess);

        var item = await PublishAsync(Picture(kept), Picture(dropped));
        ActAs(_nurse);
        Assert.Equal("image/png", (await Service.ImageAsync(kept, CancellationToken.None)).Value.ContentType);

        // Bỏ một hình thì hình đó bị xóa; hình của thông báo này không dùng được cho thông báo khác.
        ActAs(_manager);
        await Service.UpdateAsync(item.Id, Request(Picture(kept)), CancellationToken.None);
        Assert.Equal(kept, Assert.Single(_ctx.Store.AnnouncementImages).Id);
        Assert.Contains("blocks", (await Service.CreateAsync(Request(Picture(kept)), CancellationToken.None)).Error!.FieldErrors!.Keys);

        await Service.StopAsync(item.Id, CancellationToken.None);
        ActAs(_nurse);
        Assert.False((await Service.ImageAsync(kept, CancellationToken.None)).IsSuccess);
    }

    [Fact]
    public async Task UnusedUploads_AreRemovedAfterADay_AndDraftsCanBeDeleted()
    {
        await UploadAsync();
        _ctx.Clock.Advance(TimeSpan.FromDays(2));
        var used = await UploadAsync();
        var draft = (await Service.CreateAsync(Request(Picture(used)), CancellationToken.None)).Value;
        Assert.Equal(used, Assert.Single(_ctx.Store.AnnouncementImages).Id);

        Assert.True((await Service.DeleteAsync(draft.Id, CancellationToken.None)).IsSuccess);
        Assert.Empty(_ctx.Store.Announcements);
        Assert.Empty(_ctx.Store.AnnouncementImages);

        var published = await PublishAsync(Text("Đã đăng"));
        Assert.Equal("announcements.published", (await Service.DeleteAsync(published.Id, CancellationToken.None)).Error!.Code);
    }

    [Fact]
    public async Task InvalidInput_IsRejectedWithFieldErrors()
    {
        var bad = await Service.CreateAsync(
            Request() with { Title = " ", Theme = "black;background:url(x)", Icon = new string('x', 17), EndsAtUtc = Now, ReleaseThrough = 0 },
            CancellationToken.None);
        Assert.Equal(["blocks", "endsAtUtc", "icon", "releaseThrough", "theme", "title"], bad.Error!.FieldErrors!.Keys.Order());

        Assert.False((await Service.CreateAsync(Request(Text("  ")), CancellationToken.None)).IsSuccess);
        Assert.False((await Service.CreateAsync(Request(Text(new string('a', AnnouncementContent.MaxTextLength + 1))), CancellationToken.None)).IsSuccess);
        Assert.False((await Service.CreateAsync(Request(Picture(Guid.NewGuid())), CancellationToken.None)).IsSuccess);
        Assert.False((await Service.CreateAsync(Request(Text("x")) with { EndsAtUtc = Now.AddDays(400) }, CancellationToken.None)).IsSuccess);
        Assert.False((await Service.UploadImageAsync(new(Convert.ToBase64String("<svg/>"u8.ToArray())), CancellationToken.None)).IsSuccess);
        Assert.Empty(_ctx.Store.Announcements);
    }

    [Fact]
    public void Serialize_KeepsStyles_AndDropsControlCharacters()
    {
        var json = AnnouncementContent.Serialize(
            [new(AnnouncementBlockType.Bullet, AnnouncementAlign.Center, [new("a\u0000b\nc", Italic: true, Size: AnnouncementTextSize.Huge), new("")])]);
        var block = Assert.Single(AnnouncementContent.Deserialize(json));
        Assert.Equal((AnnouncementBlockType.Bullet, AnnouncementAlign.Center), (block.Type, block.Align));
        Assert.Equal(new AnnouncementRun("ab c", Italic: true, Size: AnnouncementTextSize.Huge), Assert.Single(block.Runs!));
    }

    [Fact]
    public void Administrator_HasTheNewPermission() =>
        Assert.Contains(_ctx.Store.Roles.Single(r => r.Code == SystemRoles.Administrator).Permissions, p => p.PermissionCode == Permissions.AnnouncementsManage);
}
