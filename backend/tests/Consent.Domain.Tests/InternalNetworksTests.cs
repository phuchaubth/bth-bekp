using System.Net;
using Consent.Domain.Settings;

namespace Consent.Domain.Tests;

/// <summary>
/// Dải địa chỉ mạng của bệnh viện (quyết định 80): đọc dòng quản trị nhập (dải, một máy, IPv6), báo lỗi theo dòng, so địa chỉ máy
/// người dùng. Địa chỉ là ví dụ trong dải riêng (RFC 1918, RFC 4193) và dải dành cho tài liệu (RFC 5737), không phải mạng thật.
/// </summary>
public sealed class InternalNetworksTests
{
    [Theory]
    [InlineData("192.168.0.0/16", "192.168.0.0/16")]
    [InlineData(" 10.10.5.0/24 ", "10.10.5.0/24")]
    [InlineData("192.168.1.5/24", "192.168.1.0/24")]
    [InlineData("10.10.5.7", "10.10.5.7")]
    [InlineData("10.10.5.7/32", "10.10.5.7")]
    [InlineData("172.16.0.0/12", "172.16.0.0/12")]
    [InlineData("10.1.2.3/9", "10.0.0.0/9")]
    [InlineData("fd00:1::/64", "fd00:1::/64")]
    [InlineData("FD00:1:0:0::5/64", "fd00:1::/64")]
    [InlineData("fd00::1", "fd00::1")]
    [InlineData("::ffff:10.0.0.0/8", "10.0.0.0/8")]
    public void Entry_IsReadAsANetwork_HostBitsCleared(string entry, string expected)
    {
        Assert.True(InternalNetworks.TryParse(entry, out var network, out var error), error);
        Assert.Equal(expected, InternalNetworks.Format(network));
    }

    [Theory]
    [InlineData("", "không phải địa chỉ")]
    [InlineData("bv.local", "không phải địa chỉ IP")]
    [InlineData("192.168.1", "đủ 4 số")]
    [InlineData("10.1", "đủ 4 số")]
    [InlineData("192.168.1.256", "đủ 4 số")]
    [InlineData("192.168.1.0/33", "từ 1 đến 32")]
    [InlineData("192.168.1.0/", "từ 1 đến 32")]
    [InlineData("192.168.1.0/-8", "từ 1 đến 32")]
    [InlineData("fd00::/129", "từ 1 đến 128")]
    [InlineData("fe80::1%3", "không phải địa chỉ IP")]
    [InlineData("0.0.0.0/0", "mọi địa chỉ trên Internet")]
    [InlineData("::/0", "mọi địa chỉ trên Internet")]
    [InlineData("127.0.0.1", "127.x.x.x")]
    [InlineData("127.0.0.0/8", "127.x.x.x")]
    [InlineData("::1", "127.x.x.x")]
    [InlineData("192.168.1.0/24, 10.0.0.0/8", "mỗi dòng chỉ ghi một dải")]
    [InlineData("192.168.1.0/24;10.0.0.0/8", "mỗi dòng chỉ ghi một dải")]
    [InlineData("192.168.1.0 /24", "mỗi dòng chỉ ghi một dải")]
    public void InvalidEntry_IsRejected_WithTheReason(string entry, string reason)
    {
        Assert.False(InternalNetworks.TryParse(entry, out _, out var error));
        Assert.Contains(reason, error, StringComparison.Ordinal);
    }

    [Fact]
    public void Parse_SkipsBlankLinesAndDuplicates_AndNamesTheLineOfEachError()
    {
        var (networks, errors) = InternalNetworks.Parse(["192.168.0.0/16", "", "10.10.5.0/24", "192.168.7.9/16", null]);
        Assert.Empty(errors);
        Assert.Equal(["192.168.0.0/16", "10.10.5.0/24"], networks.Select(InternalNetworks.Format));

        (_, errors) = InternalNetworks.Parse(["192.168.0.0/16", "", "10.10.5", "127.0.0.1"]);
        Assert.Equal(2, errors.Count);
        Assert.StartsWith("Dòng 3 “10.10.5”:", errors[0], StringComparison.Ordinal);
        Assert.StartsWith("Dòng 4 “127.0.0.1”:", errors[1], StringComparison.Ordinal);
    }

    [Fact]
    public void Parse_LimitsTheNumberOfNetworks()
    {
        var entries = Enumerable.Range(0, InternalNetworks.MaxEntries + 1).Select(i => $"10.{i}.0.0/16").ToList();
        var (_, errors) = InternalNetworks.Parse(entries);
        Assert.Contains(errors, e => e.Contains($"Tối đa {InternalNetworks.MaxEntries} dải", StringComparison.Ordinal));
        Assert.Empty(InternalNetworks.Parse(entries[..InternalNetworks.MaxEntries]).Errors);
    }

    [Fact]
    public void LongEntry_IsShortenedInTheMessage()
    {
        var (_, errors) = InternalNetworks.Parse([new string('9', 80)]);
        Assert.Contains("…”", Assert.Single(errors), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("192.168.4.20", true)]
    [InlineData("10.10.5.7", true)]
    [InlineData("10.10.5.8", false)]
    [InlineData("::ffff:192.168.4.20", true)]
    [InlineData("fd00:1::abcd", true)]
    [InlineData("fd00:2::abcd", false)]
    [InlineData("203.0.113.7", false)]
    [InlineData("127.0.0.1", false)]
    public void Contains_ComparesTheClientAddress(string client, bool inside)
    {
        var (networks, _) = InternalNetworks.Parse(["192.168.0.0/16", "10.10.5.7", "fd00:1::/64"]);
        Assert.Equal(inside, InternalNetworks.Contains(networks, IPAddress.Parse(client)));
    }

    [Fact]
    public void UnknownClientAddress_IsOutside()
    {
        var (networks, _) = InternalNetworks.Parse(["192.168.0.0/16"]);
        Assert.False(InternalNetworks.Contains(networks, null));
        Assert.False(InternalNetworks.Contains([], IPAddress.Parse("192.168.1.1")));
    }

    [Fact]
    public void StoredValue_RoundTrips_AndSkipsEntriesEditedBadlyInTheDatabase()
    {
        var (networks, _) = InternalNetworks.Parse(["192.168.0.0/16", "10.10.5.7", "fd00:1::/64"]);
        var stored = InternalNetworks.Join(networks);
        Assert.Equal("192.168.0.0/16,10.10.5.7,fd00:1::/64", stored);
        Assert.Equal(networks, InternalNetworks.ReadStored(stored));
        Assert.Equal(
            ["192.168.0.0/16", "10.0.0.0/8"],
            InternalNetworks.ReadStored(" 192.168.0.0/16 ,abc,,127.0.0.1,10.0.0.0/8,192.168.0.0/16").Select(InternalNetworks.Format));
        Assert.Empty(InternalNetworks.ReadStored(null));
    }
}
