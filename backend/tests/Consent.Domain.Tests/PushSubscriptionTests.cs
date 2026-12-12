using Consent.Domain.Common;
using Consent.Domain.Notifications;

namespace Consent.Domain.Tests;

/// <summary>Trình duyệt đã bật thông báo đẩy (quyết định 98): kiểm tra địa chỉ, khóa, loại thông báo, số lần lỗi. Giá trị giả lập.</summary>
public sealed class PushSubscriptionTests
{
    private const string P256dh = "BAIX5hfwtkQ5KCePlpmeaaI6TywVK99tbN9m5bgCgtTtGUp968uXcS0t2jyoWqh2Wlb0X8dYWZZS8ol8ZTBuV5Q";
    private const string Auth = "MzMzMzMzMzMzMzMzMzMzMw";
    private const string Endpoint = "https://fcm.googleapis.com/fcm/send/gia-lap";
    private static readonly DateTimeOffset Now = new(2026, 12, 7, 8, 0, 0, TimeSpan.Zero);

    private static PushSubscription Create(PushTopics topics = PushTopics.None, string deviceName = "Android · Chrome") =>
        PushSubscription.Create(Guid.NewGuid(), Endpoint, P256dh, Auth, deviceName, topics, Now);

    [Fact]
    public void Create_AlwaysIncludesCritical_AndDropsUnknownBits()
    {
        var subscription = Create((PushTopics)(64 | (int)PushTopics.Work));

        Assert.Equal(PushTopics.Critical | PushTopics.Work, subscription.Topics);
        Assert.True(subscription.Wants(PushTopics.Critical));
        Assert.True(subscription.Wants(PushTopics.Work));
        Assert.False(subscription.Wants(PushTopics.Meetings));
        Assert.Equal(Now, subscription.CreatedAtUtc);
        Assert.Equal(Now, subscription.UpdatedAtUtc);
    }

    [Theory]
    [InlineData("http://fcm.googleapis.com/x")]
    [InlineData("https://user:pw@fcm.googleapis.com/x")]
    [InlineData("https://fcm.googleapis.com:8443/x")]
    [InlineData("https://fcm.googleapis.com/có dấu")]
    [InlineData("/x")]
    [InlineData("")]
    public void Endpoint_MustBeAPlainHttpsUrl(string endpoint)
    {
        Assert.Throws<DomainException>(() => PushSubscription.NormalizeEndpoint(endpoint));
    }

    [Fact]
    public void Endpoint_TooLong_IsRejected()
    {
        Assert.Throws<DomainException>(() => PushSubscription.NormalizeEndpoint("https://fcm.googleapis.com/" + new string('a', 1000)));
        Assert.Equal(Endpoint, PushSubscription.NormalizeEndpoint("  " + Endpoint + " "));
    }

    [Theory]
    [InlineData("AAAA", Auth)]
    [InlineData(P256dh, "AAAA")]
    [InlineData("CAIX5hfwtkQ5KCePlpmeaaI6TywVK99tbN9m5bgCgtTtGUp968uXcS0t2jyoWqh2Wlb0X8dYWZZS8ol8ZTBuV5Q", Auth)]
    [InlineData("khong hop le", Auth)]
    public void Keys_MustHaveTheRightLength(string p256dh, string auth)
    {
        Assert.Throws<DomainException>(() => PushSubscription.Create(Guid.NewGuid(), Endpoint, p256dh, auth, "x", PushTopics.None, Now));
    }

    [Fact]
    public void Keys_AcceptStandardPadding()
    {
        var subscription = PushSubscription.Create(Guid.NewGuid(), Endpoint, P256dh, Auth + "==", "x", PushTopics.None, Now);

        Assert.Equal(Auth, subscription.Auth);
    }

    [Fact]
    public void DeviceName_DefaultsAndIsTruncated()
    {
        Assert.Equal("Trình duyệt", Create(deviceName: "  ").DeviceName);
        Assert.Equal(PushSubscription.DeviceNameMaxLength, Create(deviceName: new string('x', 300)).DeviceName.Length);
    }

    [Fact]
    public void Owner_IsRequired()
    {
        Assert.Throws<DomainException>(() => PushSubscription.Create(Guid.Empty, Endpoint, P256dh, Auth, "x", PushTopics.None, Now));
    }

    [Fact]
    public void Renew_MovesToTheNewOwner_AndResetsFailures()
    {
        var subscription = Create(PushTopics.All);
        subscription.RecordFailure();
        var newOwner = Guid.NewGuid();

        subscription.Renew(newOwner, P256dh, Auth, "iPhone · Safari", PushTopics.None, Now.AddDays(1));

        Assert.Equal(newOwner, subscription.UserId);
        Assert.Equal(PushTopics.Critical, subscription.Topics);
        Assert.Equal(0, subscription.FailureCount);
        Assert.Equal(Now.AddDays(1), subscription.UpdatedAtUtc);
        Assert.Equal(Now, subscription.CreatedAtUtc);
        Assert.Throws<DomainException>(() => subscription.Renew(Guid.Empty, P256dh, Auth, "x", PushTopics.None, Now));
    }

    [Fact]
    public void Failures_AreCountedUntilTheLimit_AndSuccessResets()
    {
        var subscription = Create();
        for (var i = 1; i < PushSubscription.MaxFailures; i++)
        {
            Assert.False(subscription.RecordFailure());
        }

        subscription.RecordSuccess();
        Assert.Equal(0, subscription.FailureCount);
        for (var i = 1; i < PushSubscription.MaxFailures; i++)
        {
            subscription.RecordFailure();
        }

        Assert.True(subscription.RecordFailure());
    }

    [Fact]
    public void Base64Url_RoundTrips_AndRejectsInvalidText()
    {
        var bytes = new byte[] { 0xfb, 0xff, 0x00, 0x10 };

        Assert.Equal("-_8AEA", Base64Url.Encode(bytes));
        Assert.Equal(bytes, Base64Url.Decode("-_8AEA"));
        Assert.False(Base64Url.TryDecode("+/8AEA", out _));
        Assert.False(Base64Url.TryDecode("A", out _));
        Assert.False(Base64Url.TryDecode(string.Empty, out _));
        Assert.Throws<FormatException>(() => Base64Url.Decode("a=b"));
    }
}
