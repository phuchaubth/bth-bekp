using Consent.Application.Auth;
using Consent.Application.Notifications;
using Consent.Application.Tests.Fakes;
using Consent.Domain.Authorization;
using Consent.Domain.Identity;
using Consent.Domain.Notifications;

namespace Consent.Application.Tests;

/// <summary>
/// Thông báo đẩy (quyết định 98): mỗi người tự bật trên điện thoại của mình, chọn loại (kết quả nguy cấp luôn nhận); gửi tới đúng người,
/// đúng loại; điện thoại đã gỡ hoặc lỗi mãi thì bỏ. Địa chỉ, khóa đều giả lập.
/// </summary>
public sealed class PushNotificationTests
{
    // Khóa công khai P-256 hợp lệ (giả lập) và bí mật 16 byte.
    private const string P256dh = "BAIX5hfwtkQ5KCePlpmeaaI6TywVK99tbN9m5bgCgtTtGUp968uXcS0t2jyoWqh2Wlb0X8dYWZZS8ol8ZTBuV5Q";
    private const string Auth = "MzMzMzMzMzMzMzMzMzMzMw";

    private static string Endpoint(string id = "dt-1") => FakePushSender.AllowedPrefix + id;

    private static void ActAs(AppTestContext ctx, User user)
    {
        ctx.CurrentUser.UserId = user.Id;
        ctx.CurrentUser.UserName = user.UserName;
        ctx.CurrentUser.Permissions.Clear();
        foreach (var permission in PermissionResolver.Resolve(ctx.Store.Roles.Where(r => user.RoleIds.Contains(r.Id))))
        {
            ctx.CurrentUser.Permissions.Add(permission);
        }
    }

    private static Task<Consent.Shared.Result<PushDeviceDto>> Subscribe(AppTestContext ctx, string endpoint, params string[] topics) =>
        ctx.CreatePushSubscriptionService().SubscribeAsync(new PushSubscribeRequest(endpoint, P256dh, Auth, "iPhone · Safari", topics), CancellationToken.None);

    [Fact]
    public async Task Subscribe_StoresTheBrowser_WithCriticalAlwaysOn()
    {
        var ctx = new AppTestContext();
        var nurse = ctx.AddUser("dieuduong", SystemRoles.Nurse);
        ActAs(ctx, nurse);

        var result = await Subscribe(ctx, Endpoint(), "meetings");

        Assert.True(result.IsSuccess, result.Error?.Message);
        Assert.Equal(["critical", "meetings"], result.Value!.Topics);
        var stored = Assert.Single(ctx.Store.PushSubscriptions);
        Assert.Equal(nurse.Id, stored.UserId);
        Assert.Equal(PushTopics.Critical | PushTopics.Meetings, stored.Topics);
        Assert.Equal("iPhone · Safari", stored.DeviceName);

        var status = await ctx.CreatePushSubscriptionService().GetStatusAsync(CancellationToken.None);
        Assert.True(status.Value!.Enabled);
        Assert.Equal("khoa-cong-khai-gia-lap", status.Value.PublicKey);
        Assert.Equal(Endpoint(), Assert.Single(status.Value.Devices).Endpoint);
    }

    [Theory]
    [InlineData("https://attacker.example.org/x")]
    [InlineData("http://push.gia-lap.example/x")]
    [InlineData("khong-phai-dia-chi")]
    [InlineData("")]
    public async Task Subscribe_RejectsEndpointsOutsideTheAllowedPushServices(string endpoint)
    {
        var ctx = new AppTestContext();
        ActAs(ctx, ctx.AddUser("dieuduong", SystemRoles.Nurse));

        var result = await Subscribe(ctx, endpoint);

        Assert.False(result.IsSuccess);
        Assert.Equal("validation", result.Error!.Code);
        Assert.Empty(ctx.Store.PushSubscriptions);
    }

    [Fact]
    public async Task Subscribe_RejectsUnknownTopics_AndBadKeys()
    {
        var ctx = new AppTestContext();
        ActAs(ctx, ctx.AddUser("dieuduong", SystemRoles.Nurse));
        var service = ctx.CreatePushSubscriptionService();

        var badTopic = await Subscribe(ctx, Endpoint(), "everything");
        var badKey = await service.SubscribeAsync(new PushSubscribeRequest(Endpoint(), "AAAA", Auth, "x", []), CancellationToken.None);
        var badAuth = await service.SubscribeAsync(new PushSubscribeRequest(Endpoint(), P256dh, "AAAA", "x", []), CancellationToken.None);

        Assert.Equal("validation", badTopic.Error!.Code);
        Assert.Equal("push.invalid", badKey.Error!.Code);
        Assert.Equal("push.invalid", badAuth.Error!.Code);
        Assert.Empty(ctx.Store.PushSubscriptions);
    }

    [Fact]
    public async Task Disabled_RejectsSubscribing_ButStatusSaysSo()
    {
        var ctx = new AppTestContext();
        ActAs(ctx, ctx.AddUser("dieuduong", SystemRoles.Nurse));
        ctx.PushSender.IsEnabled = false;

        var result = await Subscribe(ctx, Endpoint());
        var status = await ctx.CreatePushSubscriptionService().GetStatusAsync(CancellationToken.None);

        Assert.Equal("push.disabled", result.Error!.Code);
        Assert.False(status.Value!.Enabled);
        Assert.Null(status.Value.PublicKey);
    }

    [Fact]
    public async Task ScreenAndKioskAccounts_CannotSubscribe()
    {
        var ctx = new AppTestContext();
        ActAs(ctx, ctx.AddUser("kiosk1", SystemRoles.Kiosk));

        var result = await Subscribe(ctx, Endpoint());

        Assert.Equal("push.forbidden", result.Error!.Code);
    }

    [Fact]
    public async Task SameBrowser_SubscribedByAnotherAccount_MovesToThatAccount()
    {
        var ctx = new AppTestContext();
        var first = ctx.AddUser("nguoi1", SystemRoles.Nurse);
        var second = ctx.AddUser("nguoi2", SystemRoles.Doctor);
        ActAs(ctx, first);
        await Subscribe(ctx, Endpoint(), "work");

        ActAs(ctx, second);
        var result = await Subscribe(ctx, Endpoint());

        Assert.True(result.IsSuccess);
        var stored = Assert.Single(ctx.Store.PushSubscriptions);
        Assert.Equal(second.Id, stored.UserId);
        Assert.Equal(PushTopics.Critical, stored.Topics);
    }

    [Fact]
    public async Task EleventhBrowser_DropsTheOldest()
    {
        var ctx = new AppTestContext();
        var nurse = ctx.AddUser("dieuduong", SystemRoles.Nurse);
        ActAs(ctx, nurse);
        for (var i = 0; i < PushSubscriptionService.MaxDevicesPerUser + 1; i++)
        {
            ctx.Clock.Advance(TimeSpan.FromMinutes(1));
            Assert.True((await Subscribe(ctx, Endpoint($"dt-{i}"))).IsSuccess);
        }

        Assert.Equal(PushSubscriptionService.MaxDevicesPerUser, ctx.Store.PushSubscriptions.Count);
        Assert.DoesNotContain(ctx.Store.PushSubscriptions, s => s.Endpoint == Endpoint("dt-0"));
        Assert.Contains(ctx.Store.PushSubscriptions, s => s.Endpoint == Endpoint("dt-10"));
    }

    [Fact]
    public async Task Topics_Unsubscribe_Test_OnlyTouchMyOwnBrowsers()
    {
        var ctx = new AppTestContext();
        var owner = ctx.AddUser("chu", SystemRoles.Nurse);
        var other = ctx.AddUser("khac", SystemRoles.Nurse);
        ActAs(ctx, owner);
        await Subscribe(ctx, Endpoint());

        ActAs(ctx, other);
        var service = ctx.CreatePushSubscriptionService();
        var topics = await service.UpdateTopicsAsync(new PushTopicsRequest(Endpoint(), ["work"]), CancellationToken.None);
        var removed = await service.UnsubscribeAsync(new PushEndpointRequest(Endpoint()), CancellationToken.None);
        var test = await service.TestAsync(new PushEndpointRequest(Endpoint()), CancellationToken.None);

        Assert.Equal("push.not_found", topics.Error!.Code);
        Assert.True(removed.IsSuccess);
        Assert.Equal("push.not_found", test.Error!.Code);
        Assert.Equal(PushTopics.Critical, Assert.Single(ctx.Store.PushSubscriptions).Topics);
        Assert.Empty(ctx.PushSender.Sent);
    }

    [Fact]
    public async Task UpdateTopics_KeepsCritical_AndUnsubscribeIsIdempotent()
    {
        var ctx = new AppTestContext();
        ActAs(ctx, ctx.AddUser("dieuduong", SystemRoles.Nurse));
        await Subscribe(ctx, Endpoint(), "meetings", "personnel");
        var service = ctx.CreatePushSubscriptionService();

        var updated = await service.UpdateTopicsAsync(new PushTopicsRequest(Endpoint(), ["work"]), CancellationToken.None);

        Assert.Equal(["critical", "work"], updated.Value!.Topics);
        Assert.True((await service.UnsubscribeAsync(new PushEndpointRequest(Endpoint()), CancellationToken.None)).IsSuccess);
        Assert.True((await service.UnsubscribeAsync(new PushEndpointRequest(Endpoint()), CancellationToken.None)).IsSuccess);
        Assert.True((await service.UnsubscribeAsync(new PushEndpointRequest(null), CancellationToken.None)).IsSuccess);
        Assert.Empty(ctx.Store.PushSubscriptions);
    }

    [Theory]
    [InlineData(PushSendStatus.Sent, "sent", 1)]
    [InlineData(PushSendStatus.Failed, "failed", 1)]
    [InlineData(PushSendStatus.Gone, "gone", 0)]
    public async Task Test_SendsNow_AndRemovesAGoneBrowser(PushSendStatus outcome, string expected, int remaining)
    {
        var ctx = new AppTestContext();
        ActAs(ctx, ctx.AddUser("dieuduong", SystemRoles.Nurse));
        await Subscribe(ctx, Endpoint());
        ctx.PushSender.Results[Endpoint()] = outcome;

        var result = await ctx.CreatePushSubscriptionService().TestAsync(new PushEndpointRequest(Endpoint()), CancellationToken.None);

        Assert.Equal(expected, result.Value!.Status);
        Assert.Equal(remaining, ctx.Store.PushSubscriptions.Count);
        var sent = Assert.Single(ctx.PushSender.Sent);
        Assert.Equal("/tai-khoan", sent.Payload.Url);
    }

    [Fact]
    public async Task Test_SenderException_IsReportedAsFailed()
    {
        var ctx = new AppTestContext();
        ActAs(ctx, ctx.AddUser("dieuduong", SystemRoles.Nurse));
        await Subscribe(ctx, Endpoint());
        ctx.PushSender.Throwing.Add(Endpoint());

        var result = await ctx.CreatePushSubscriptionService().TestAsync(new PushEndpointRequest(Endpoint()), CancellationToken.None);

        Assert.Equal("failed", result.Value!.Status);
        Assert.Single(ctx.Store.PushSubscriptions);
    }

    [Fact]
    public void Notifier_SkipsTheActingUser_Duplicates_AndEmptyIds()
    {
        var ctx = new AppTestContext();
        var me = ctx.AddUser("toi", SystemRoles.Nurse);
        var other = ctx.AddUser("ban", SystemRoles.Nurse);
        ActAs(ctx, me);

        ctx.CreatePushNotifier().Notify([me.Id, other.Id, other.Id, Guid.Empty], Payload(PushTopics.Personnel));
        ctx.CreatePushNotifier().Notify(me.Id, Payload(PushTopics.Personnel));

        var queued = Assert.Single(ctx.DrainPushQueue());
        Assert.Equal([other.Id], queued.UserIds);
    }

    [Fact]
    public void Notifier_DoesNothing_WhenDisabled()
    {
        var ctx = new AppTestContext();
        ctx.PushSender.IsEnabled = false;

        ctx.CreatePushNotifier().Notify(Guid.NewGuid(), Payload(PushTopics.Critical));

        Assert.Empty(ctx.DrainPushQueue());
    }

    [Fact]
    public void Queue_DropsNewItems_WhenFull()
    {
        var queue = new PushQueue();
        for (var i = 0; i < PushQueue.Capacity; i++)
        {
            Assert.True(queue.TryEnqueue(new PushDispatch([Guid.NewGuid()], Payload(PushTopics.Work))));
        }

        Assert.False(queue.TryEnqueue(new PushDispatch([Guid.NewGuid()], Payload(PushTopics.Work))));
    }

    [Fact]
    public async Task Dispatch_GoesOnlyToActiveRecipients_WhoChoseTheTopic()
    {
        var ctx = new AppTestContext();
        var wantsMeetings = ctx.AddUser("hop", SystemRoles.Nurse);
        var onlyCritical = ctx.AddUser("nguycap", SystemRoles.Nurse);
        var inactive = ctx.AddUser("nghi", SystemRoles.Nurse);
        var notRecipient = ctx.AddUser("khac", SystemRoles.Nurse);
        await SubscribeAs(ctx, wantsMeetings, "a", "meetings");
        await SubscribeAs(ctx, wantsMeetings, "a2", "meetings");
        await SubscribeAs(ctx, onlyCritical, "b");
        await SubscribeAs(ctx, inactive, "c", "meetings");
        await SubscribeAs(ctx, notRecipient, "d", "meetings");
        inactive.Deactivate();

        var meetings = await ctx.CreatePushDispatcher().DispatchAsync(
            new PushDispatch([wantsMeetings.Id, onlyCritical.Id, inactive.Id], Payload(PushTopics.Meetings)), CancellationToken.None);

        Assert.Equal(new PushDispatchResult(2, 0, 0), meetings);
        Assert.Equal([Endpoint("a"), Endpoint("a2")], ctx.PushSender.Sent.Select(s => s.Target.Endpoint).Order());

        ctx.PushSender.Sent.Clear();
        var critical = await ctx.CreatePushDispatcher().DispatchAsync(
            new PushDispatch([wantsMeetings.Id, onlyCritical.Id], Payload(PushTopics.Critical)), CancellationToken.None);
        Assert.Equal(3, critical.Sent);
    }

    [Fact]
    public async Task Dispatch_ChatCarriesEachRecipientsOwnUnreadCount()
    {
        var ctx = new AppTestContext();
        var (first, second) = (ctx.AddUser("mot", SystemRoles.Nurse), ctx.AddUser("hai", SystemRoles.Nurse));
        await SubscribeAs(ctx, first, "a", "chat", "meetings");
        await SubscribeAs(ctx, second, "b", "chat");
        ctx.PushBadges.Counts[first.Id] = 6;
        ctx.PushBadges.Counts[second.Id] = 1;

        await ctx.CreatePushDispatcher().DispatchAsync(new PushDispatch([first.Id, second.Id], Payload(PushTopics.Chat)), CancellationToken.None);
        await ctx.CreatePushDispatcher().DispatchAsync(new PushDispatch([first.Id], Payload(PushTopics.Meetings)), CancellationToken.None);

        Assert.Equal(
            [(Endpoint("a"), 6), (Endpoint("b"), 1)],
            ctx.PushSender.Sent.Where(s => s.Payload.Topic == PushTopics.Chat).Select(s => (s.Target.Endpoint, s.Payload.Badge ?? -1)).Order());
        Assert.Null(ctx.PushSender.Sent.Single(s => s.Payload.Topic == PushTopics.Meetings).Payload.Badge);
    }

    [Fact]
    public async Task Dispatch_RemovesGoneBrowsers_CountsFailures_AndResetsOnSuccess()
    {
        var ctx = new AppTestContext();
        var user = ctx.AddUser("dieuduong", SystemRoles.Nurse);
        await SubscribeAs(ctx, user, "gone");
        await SubscribeAs(ctx, user, "flaky");
        await SubscribeAs(ctx, user, "throws");
        ctx.PushSender.Results[Endpoint("gone")] = PushSendStatus.Gone;
        ctx.PushSender.Results[Endpoint("flaky")] = PushSendStatus.Failed;
        ctx.PushSender.Throwing.Add(Endpoint("throws"));
        ctx.CurrentUser.UserId = null;
        var dispatch = new PushDispatch([user.Id], Payload(PushTopics.Critical));

        var first = await ctx.CreatePushDispatcher().DispatchAsync(dispatch, CancellationToken.None);

        Assert.Equal(new PushDispatchResult(0, 1, 2), first);
        Assert.DoesNotContain(ctx.Store.PushSubscriptions, s => s.Endpoint == Endpoint("gone"));
        var flaky = ctx.Store.PushSubscriptions.Single(s => s.Endpoint == Endpoint("flaky"));
        Assert.Equal(1, flaky.FailureCount);

        ctx.PushSender.Results.Remove(Endpoint("flaky"));
        await ctx.CreatePushDispatcher().DispatchAsync(dispatch, CancellationToken.None);
        Assert.Equal(0, flaky.FailureCount);
    }

    [Fact]
    public async Task Dispatch_DropsABrowser_AfterTooManyConsecutiveFailures()
    {
        var ctx = new AppTestContext();
        var user = ctx.AddUser("dieuduong", SystemRoles.Nurse);
        await SubscribeAs(ctx, user, "loi");
        ctx.PushSender.Results[Endpoint("loi")] = PushSendStatus.Failed;
        var dispatch = new PushDispatch([user.Id], Payload(PushTopics.Critical));

        for (var i = 1; i < PushSubscription.MaxFailures; i++)
        {
            await ctx.CreatePushDispatcher().DispatchAsync(dispatch, CancellationToken.None);
            Assert.Single(ctx.Store.PushSubscriptions);
        }

        var last = await ctx.CreatePushDispatcher().DispatchAsync(dispatch, CancellationToken.None);

        Assert.Equal(new PushDispatchResult(0, 1, 1), last);
        Assert.Empty(ctx.Store.PushSubscriptions);
    }

    [Fact]
    public async Task Dispatch_WhenDisabled_SendsNothing()
    {
        var ctx = new AppTestContext();
        var user = ctx.AddUser("dieuduong", SystemRoles.Nurse);
        await SubscribeAs(ctx, user, "a");
        ctx.PushSender.IsEnabled = false;

        var result = await ctx.CreatePushDispatcher().DispatchAsync(new PushDispatch([user.Id], Payload(PushTopics.Critical)), CancellationToken.None);

        Assert.Equal(new PushDispatchResult(0, 0, 0), result);
        Assert.Empty(ctx.PushSender.Sent);
    }

    [Fact]
    public async Task Audience_FindsActiveUsersWithThePermission_SeenAsThemselves()
    {
        var ctx = new AppTestContext();
        var department = ctx.AddDepartment("NOI", "Khoa Nội (giả lập)");
        var head = ctx.AddUser("truongkhoa", SystemRoles.DepartmentHead, departmentId: department.Id);
        var gone = ctx.AddUser("danghi", SystemRoles.DepartmentHead, active: false);
        ctx.AddUser("dieuduong", SystemRoles.Nurse);

        var recipients = await ctx.CreatePushAudience().WithAnyPermissionAsync(Permissions.LeaveApprove, CancellationToken.None);

        var recipient = Assert.Single(recipients);
        Assert.Equal(head.Id, recipient.Id);
        Assert.Equal(department.Id, recipient.DepartmentId);
        Assert.True(recipient.HasPermission(Permissions.LeaveApprove));
        Assert.True(recipient.IsInRole(SystemRoles.DepartmentHead));
        Assert.True(recipient.IsStaff);
        Assert.DoesNotContain(recipients, r => r.Id == gone.Id);

        ctx.PushSender.IsEnabled = false;
        Assert.Empty(await ctx.CreatePushAudience().WithAnyPermissionAsync(Permissions.LeaveApprove, CancellationToken.None));
    }

    private static async Task SubscribeAs(AppTestContext ctx, User user, string id, params string[] topics)
    {
        ActAs(ctx, user);
        Assert.True((await Subscribe(ctx, Endpoint(id), topics)).IsSuccess);
    }

    private static PushPayload Payload(PushTopics topic) => new(topic, "Tiêu đề (giả lập)", "Nội dung (giả lập)", "/", "tag");
}
