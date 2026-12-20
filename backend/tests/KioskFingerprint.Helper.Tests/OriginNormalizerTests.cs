namespace KioskFingerprint.Helper.Tests;

/// <summary>
/// ISS-16: địa chỉ trang kiosk khai khi cài được chuẩn hóa về đúng dạng trình duyệt gửi trong header Origin (scheme và host chữ
/// thường, bỏ :443, tên miền tiếng Việt sang punycode); có đường dẫn, dấu ?, dấu #, tên đăng nhập thì từ chối. D16: nhận đúng những
/// địa chỉ script cài kiosk nhận, cho cùng kết quả; không bao giờ ném lỗi.
/// </summary>
public sealed class OriginNormalizerTests
{
    private const string Missing = OriginNormalizer.MissingMessage;

    private const string NotHttps = OriginNormalizer.HttpsMessage;

    private const string Invalid = OriginNormalizer.InvalidMessage;

    [Theory]
    [InlineData("https://phieudongthuan.benhvien.example", "https://phieudongthuan.benhvien.example")]
    [InlineData("https://PhieuDongThuan.BenhVien.Example", "https://phieudongthuan.benhvien.example")]
    [InlineData("HTTPS://phieudongthuan.benhvien.example", "https://phieudongthuan.benhvien.example")]
    [InlineData("https://phieudongthuan.benhvien.example:443", "https://phieudongthuan.benhvien.example")]
    [InlineData("https://phieudongthuan.benhvien.example/", "https://phieudongthuan.benhvien.example")]
    [InlineData("  https://phieudongthuan.benhvien.example  ", "https://phieudongthuan.benhvien.example")]
    [InlineData("https://phieudongthuan.benhvien.example:8443", "https://phieudongthuan.benhvien.example:8443")]
    [InlineData("https://phieudongthuan.benhvien.example:08443", "https://phieudongthuan.benhvien.example:8443")]
    [InlineData("https://bệnhviện.example", "https://xn--bnhvin-ik8be.example")]
    [InlineData("https://BỆNHVIỆN.example:443/", "https://xn--bnhvin-ik8be.example")]
    [InlineData("https://192.0.2.10:8443", "https://192.0.2.10:8443")]
    [InlineData("https://[2001:db8::1]", "https://[2001:db8::1]")]
    [InlineData("https://[2001:DB8:0:0::1]:8443", "https://[2001:db8::1]:8443")]
    public void TryNormalize_Https_IsNormalizedLikeBrowserOrigin(string value, string expected)
    {
        Assert.True(OriginNormalizer.TryNormalize(value, development: false, out var origin, out var error), error);
        Assert.Equal(expected, origin);
        Assert.Empty(error);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void TryNormalize_Missing_IsRejected(string? value)
    {
        Assert.False(OriginNormalizer.TryNormalize(value, development: true, out var origin, out var error));
        Assert.Equal(OriginNormalizer.MissingMessage, error);
        Assert.Empty(origin);
    }

    [Theory]
    [InlineData("https://phieudongthuan.benhvien.example/kiosk")]
    [InlineData("https://phieudongthuan.benhvien.example/kiosk/")]
    [InlineData("https://phieudongthuan.benhvien.example//")]
    [InlineData("https://phieudongthuan.benhvien.example/./")]
    [InlineData("https://phieudongthuan.benhvien.example/%2e%2e/")]
    [InlineData("https://phieudongthuan.benhvien.example\\kiosk")]
    [InlineData("https://phieudongthuan.benhvien.example?")]
    [InlineData("https://phieudongthuan.benhvien.example/?a=1")]
    [InlineData("https://phieudongthuan.benhvien.example#")]
    [InlineData("https://phieudongthuan.benhvien.example#kiosk")]
    [InlineData("https://nhanvien@phieudongthuan.benhvien.example")]
    [InlineData("https://nhanvien:matkhau@phieudongthuan.benhvien.example")]
    [InlineData("https://*.benhvien.example")]
    [InlineData("*")]
    [InlineData("null")]
    [InlineData("phieudongthuan.benhvien.example")]
    [InlineData("//phieudongthuan.benhvien.example")]
    [InlineData("https:phieudongthuan.benhvien.example")]
    [InlineData("ftp://phieudongthuan.benhvien.example")]
    [InlineData("wss://phieudongthuan.benhvien.example")]
    [InlineData("file:///C:/kiosk")]
    [InlineData("https://phieudongthuan.benhvien.example:0")]
    [InlineData("https://phieudongthuan.benhvien.example:99999")]
    [InlineData("https://phieudongthuan.benhvien.example, https://evil.example")]
    public void TryNormalize_NotAPlainOrigin_IsRejected(string value)
    {
        Assert.False(OriginNormalizer.TryNormalize(value, development: true, out var origin, out var error));
        Assert.Equal(OriginNormalizer.InvalidMessage, error);
        Assert.Empty(origin);
    }

    [Theory]
    [InlineData("http://phieudongthuan.benhvien.example", false)]
    [InlineData("http://phieudongthuan.benhvien.example", true)]
    [InlineData("http://localhost:5173", false)]
    [InlineData("http://127.0.0.1:5173", false)]
    [InlineData("http://192.0.2.10", true)]
    [InlineData("http://a\u200db.example", true)]
    public void TryNormalize_HttpOutsideLocalDevelopment_IsRejected(string value, bool development)
    {
        Assert.False(OriginNormalizer.TryNormalize(value, development, out _, out var error));
        Assert.Equal(OriginNormalizer.HttpsMessage, error);
    }

    [Theory]
    [InlineData("http://localhost:5173", "http://localhost:5173")]
    [InlineData("http://LOCALHOST:5173/", "http://localhost:5173")]
    [InlineData("http://127.0.0.1:5173", "http://127.0.0.1:5173")]
    [InlineData("http://127.0.0.1:4173", "http://127.0.0.1:4173")]
    [InlineData("http://[::1]:5173", "http://[::1]:5173")]
    [InlineData("http://localhost:80", "http://localhost")]
    [InlineData("https://localhost:5173", "https://localhost:5173")]
    public void TryNormalize_LocalHttpInDevelopment_IsAccepted(string value, string expected)
    {
        Assert.True(OriginNormalizer.TryNormalize(value, development: true, out var origin, out var error), error);
        Assert.Equal(expected, origin);
    }

    /// <summary>
    /// D16: kết quả hàm ConvertTo-DiaChiKiosk của script cài kiosk (deploy/kiosk/cai-dat-diem-chi.ps1, chạy bằng PowerShell) cho
    /// từng địa chỉ: địa chỉ đã chuẩn hóa, hoặc câu báo tương ứng khi script từ chối. Gồm mọi địa chỉ của bộ so sánh script với
    /// chương trình điểm chỉ chưa có ở các test trên, thêm: ký tự nối vô hình (trước đây làm Uri.IdnHost ném lỗi), khoảng trắng
    /// không ngắt, dấu gạch dưới, IPv4 viết gọn, số 0 ở đầu, dấu chấm cuối, nhãn rỗng, punycode chữ hoa và chữ thường, tên miền
    /// tiếng Việt, cổng 0, 443, 65535, 65536, đường dẫn, dấu ?, dấu #, tên đăng nhập, ký tự đại diện, IPv6, khoảng trắng.
    /// </summary>
    public static TheoryData<string, string> InstallScriptCases() => new()
    {
        // Scheme, cổng, khoảng trắng hai đầu.
        { "https://phieudongthuan.benhvien.example:0443", "https://phieudongthuan.benhvien.example" },
        { "https://phieudongthuan.benhvien.example:443/", "https://phieudongthuan.benhvien.example" },
        { " HTTPS://PHIEUDONGTHUAN.BENHVIEN.EXAMPLE:443/ ", "https://phieudongthuan.benhvien.example" },
        { "Https://Phieu.Example:00443", "https://phieu.example" },
        { "hTTpS://phieudongthuan.benhvien.example", "https://phieudongthuan.benhvien.example" },
        { "https://phieudongthuan.benhvien.example:0000000443", "https://phieudongthuan.benhvien.example" },
        { "https://phieudongthuan.benhvien.example:8443/", "https://phieudongthuan.benhvien.example:8443" },
        { "https://phieudongthuan.benhvien.example:65535", "https://phieudongthuan.benhvien.example:65535" },
        { "https://phieudongthuan.benhvien.example:1", "https://phieudongthuan.benhvien.example:1" },
        { "https://phieudongthuan-uat.benhvien.example", "https://phieudongthuan-uat.benhvien.example" },
        { "https://localhost", "https://localhost" },
        { "https://a.b.c.d.e.f.example", "https://a.b.c.d.e.f.example" },
        { "\u00a0https://phieudongthuan.benhvien.example\u3000", "https://phieudongthuan.benhvien.example" },
        { "https://phieudongthuan.benhvien.example/ ", "https://phieudongthuan.benhvien.example" },
        { "https://phieudongthuan.benhvien.example\t", "https://phieudongthuan.benhvien.example" },
        { "https://" + new string('a', 63) + ".example", "https://" + new string('a', 63) + ".example" },
        { "https://" + LongHost(253), "https://" + LongHost(253) },
        // Tên miền tiếng Việt, punycode chữ hoa và chữ thường, ký tự IDNA đổi.
        { "https://xn--bnhvin-ik8be.example", "https://xn--bnhvin-ik8be.example" },
        { "https://XN--BNHVIN-IK8BE.EXAMPLE", "https://xn--bnhvin-ik8be.example" },
        { "https://Xn--Bnhvin-Ik8be.Example:443/", "https://xn--bnhvin-ik8be.example" },
        { "https://PHIEU.BỆNHVIỆN.EXAMPLE", "https://phieu.xn--bnhvin-ik8be.example" },
        { "https://bệnh-viện.example", "https://xn--bnh-vin-yv4cf.example" },
        { "https://BỆNH.viện.EXAMPLE:443", "https://xn--bnh-4kz.xn--vin-5kz.example" },
        { "https://be\u0323\u0302nhvie\u0323\u0302n.example", "https://xn--bnhvin-ik8be.example" },
        { "https://phiếuđồngthuận.bệnhviện.example", "https://xn--phiungthun-ykb9702gqgamk.xn--bnhvin-ik8be.example" },
        { "https://\uff50\uff48\uff49\uff45\uff55.example", "https://phieu.example" },
        { "https://phieu\u00addongthuan.benhvien.example", "https://phieudongthuan.benhvien.example" },
        { "https://a\u200bb.example", "https://ab.example" },
        { "https://\u03c3a.example", "https://xn--a-zmb.example" },
        { "https://\u03a3a.example", "https://xn--a-zmb.example" },
        // IPv4 dạng a.b.c.d, IPv6.
        { "https://127.0.0.1", "https://127.0.0.1" },
        { "https://0.0.0.0:443", "https://0.0.0.0" },
        { "https://255.255.255.255", "https://255.255.255.255" },
        { "https://1.2.3.4", "https://1.2.3.4" },
        { "https://\uff11\uff12\uff17.0.0.1", "https://127.0.0.1" },
        { "https://[2001:db8::1]:443", "https://[2001:db8::1]" },
        { "https://[2001:db8::1]/", "https://[2001:db8::1]" },
        { "https://[::1]", "https://[::1]" },
        { "https://[::]", "https://[::]" },
        { "https://[2001:db8:0:0:1:0:0:1]", "https://[2001:db8::1:0:0:1]" },
        { "https://[2001:0db8::0001]:08443", "https://[2001:db8::1]:8443" },
        // Dấu "/" cuối theo sau là ký tự mà phép so theo văn hóa bỏ qua: so từng ký tự (Ordinal, như script) thì bị từ chối.
        { "https://phieudongthuan.benhvien.example/\u00ad", Invalid },
        { "https://phieudongthuan.benhvien.example/\u200b", Invalid },
        { "https://phieudongthuan.benhvien.example/x\u00ad", Invalid },
        // Ký tự trình duyệt và .NET đổi khác nhau, khoảng trắng giữa tên, dấu gạch dưới, %.
        { "https://a\u200db.example", Invalid },
        { "https://a\u200cb.example", Invalid },
        { "https://\u200d.example", Invalid },
        { "https://\u0301a.example", Invalid },
        { "https://a.\u0301b.example", Invalid },
        { "https://phieu\u00a0.example", Invalid },
        { "https://phieu dong.example", Invalid },
        { "https://phieu\tdong.example", Invalid },
        { "https://phieu\u2028dong.example", Invalid },
        { "https://a\u0000b.example", Invalid },
        { "https://phieu_dong.benhvien.example", Invalid },
        { "https://stra\u00dfe.example", Invalid },
        { "https://\u1e9e.example", Invalid },
        { "https://\u03c2a.example", Invalid },
        { "https://phieu\u3002example", Invalid },
        { "https://phieu\uff0eexample", Invalid },
        { "https://phieu\uff61example", Invalid },
        { "https://ph%69eu.benhvien.example", Invalid },
        // Tên miền sai: dấu chấm cuối, nhãn rỗng, dấu gạch ở đầu/cuối nhãn, quá dài, punycode sai, không có tên.
        { "https://phieudongthuan.benhvien.example.", Invalid },
        { "https://phieu..benhvien.example", Invalid },
        { "https://.benhvien.example", Invalid },
        { "https://-phieu.benhvien.example", Invalid },
        { "https://phieu-.benhvien.example", Invalid },
        { "https://xn--zz.example", Invalid },
        { "https://xn--.example", Invalid },
        { "https://xn--a.example", Invalid },
        { "https://", Invalid },
        { "https:///", Invalid },
        { "https://:443", Invalid },
        { "https://" + new string('a', 64) + ".example", Invalid },
        { "https://" + LongHost(254), Invalid },
        { "https://" + string.Join('.', Enumerable.Repeat("abcd", 50)) + ".example", Invalid },
        // IPv4 viết gọn, số 0 ở đầu, bát phân, thập lục phân, nhãn cuối là số.
        { "https://10", Invalid },
        { "https://1.2.3", Invalid },
        { "https://127.1", Invalid },
        { "https://010.0.0.1", Invalid },
        { "https://01.2.3.4", Invalid },
        { "https://192.168.001.010", Invalid },
        { "https://0177.0.0.1", Invalid },
        { "https://0x7f.0.0.1", Invalid },
        { "https://0x7f.1", Invalid },
        { "https://256.1.1.1", Invalid },
        { "https://1.2.3.4.5", Invalid },
        { "https://1.2.3.4.", Invalid },
        { "https://4294967295", Invalid },
        { "https://phieu.123", Invalid },
        { "https://phieu.0x1", Invalid },
        { "https://phieu.0x", Invalid },
        // IPv6 sai: IPv4 viết dạng IPv6, vùng (%), thiếu ngoặc.
        { "https://[::ffff:192.0.2.1]", Invalid },
        { "https://[::ffff:c000:201]", Invalid },
        { "https://[::c000:201]", Invalid },
        { "https://[fe80::1%25eth0]", Invalid },
        { "https://[2001:db8::1", Invalid },
        { "https://[2001:db8::1]:0", Invalid },
        { "https://user@[2001:db8::1]", Invalid },
        { "https://[g::1]", Invalid },
        { "https://2001:db8::1", Invalid },
        // Cổng sai.
        { "https://phieudongthuan.benhvien.example:", Invalid },
        { "https://phieudongthuan.benhvien.example:65536", Invalid },
        { "https://phieudongthuan.benhvien.example:+443", Invalid },
        { "https://phieudongthuan.benhvien.example:443:443", Invalid },
        { "https://phieudongthuan.benhvien.example:00000000443", Invalid },
        // Cổng 10 chữ số vượt Int32 (2^32 + 443 cắt về Int32 là 443): từ chối, không ném lỗi.
        { "https://phieudongthuan.benhvien.example:9999999999", Invalid },
        { "https://phieudongthuan.benhvien.example:4294967739", Invalid },
        { "https://phieudongthuan.benhvien.example:\uff18\uff14\uff14\uff13", Invalid },
        // Đường dẫn, dấu ?, dấu #, tên đăng nhập, ký tự đại diện.
        { "https://phieudongthuan.benhvien.example:443/./", Invalid },
        { "https://phieudongthuan.benhvien.example/%2e", Invalid },
        { "https://phieudongthuan.benhvien.example#/", Invalid },
        { "https://phieudongthuan.benhvien.example/#", Invalid },
        { "https://phieudongthuan.benhvien.example\\", Invalid },
        { "https://phieudongthuan.benhvien.example:443?x", Invalid },
        { "https://@phieudongthuan.benhvien.example", Invalid },
        { "https://*", Invalid },
        { "https://phieu*.example", Invalid },
        // Scheme khác https.
        { "javascript://phieu.example", Invalid },
        { "https+x://phieudongthuan.benhvien.example", Invalid },
        { "https ://phieudongthuan.benhvien.example", Invalid },
        { "HTTP://phieudongthuan.benhvien.example", NotHttps },
        { "http://phieudongthuan.benhvien.example:443", NotHttps },
        // Thiếu (chỉ có khoảng trắng).
        { "\u00a0", Missing },
        { "\t\u3000", Missing },
    };

    [Theory]
    [MemberData(nameof(InstallScriptCases))]
    public void TryNormalize_SameResultAsInstallScript(string value, string expected)
    {
        AssertResult(value, development: false, expected);
        if (expected is not (Missing or NotHttps or Invalid))
        {
            // Script ghi giá trị đã chuẩn hóa vào appsettings.json: chương trình đọc lại vẫn nhận, không đổi.
            AssertResult(expected, development: false, expected);
        }
    }

    /// <summary>Development chỉ nhận thêm http cho localhost, 127.0.0.1, [::1] (không có trong bảng): mọi dòng cho cùng kết quả.</summary>
    [Theory]
    [MemberData(nameof(InstallScriptCases))]
    public void TryNormalize_InDevelopment_SameResultAsInstallScript(string value, string expected)
    {
        AssertResult(value, development: true, expected);
    }

    /// <summary>
    /// Không bao giờ ném lỗi, kể cả với chuỗi trước đây làm Uri.IdnHost ném lỗi: giá trị sai bị từ chối để chương trình ghi nhật ký
    /// rồi thoát với mã 2 (D4). Chuỗi ghép ngẫu nhiên (hạt giống cố định) từ các mảnh dễ gây lỗi. Địa chỉ được nhận chỉ có ký tự
    /// ASCII và chuẩn hóa lại vẫn y nguyên.
    /// </summary>
    [Fact]
    public void TryNormalize_GeneratedValues_NeverThrowsAndAcceptedOriginIsStable()
    {
        string[] pieces =
        [
            "https://", "http://", "HTTPS://", "[", "]", ":", ":443", ":0", "/", ".", "-", "_", "@", "%", "*", "?", "#", "\\", " ", "0x",
            "0", "01", "127", "255", "256", "xn--", "xn--bnhvin-ik8be", "a", "Z9", "bệnh", "VIỆN", "localhost", "::ffff:", "2001:db8::1",
            "\u00a0", "\u00ad", "\u200b", "\u200c", "\u200d", "\u0301", "\u0323", "\u00df", "\u1e9e", "\u03c2", "\u03c3", "\u3002",
            "\uff0e", "\uff61", "\uff11", "\uff50", "\u2028", "\u3000", "\u0000", "\u007f", "\ud800", "\udc00", "\U0001F600",
        ];
        var random = new Random(130);
        for (var i = 0; i < 10_000; i++)
        {
            var value = string.Concat(Enumerable.Range(0, random.Next(1, 10)).Select(_ => pieces[random.Next(pieces.Length)]));
            foreach (var development in (bool[])[false, true])
            {
                if (OriginNormalizer.TryNormalize(value, development, out var origin, out var error))
                {
                    Assert.Empty(error);
                    Assert.Matches(development ? "^https?://[!-~]+$" : "^https://[!-~]+$", origin);
                    Assert.True(OriginNormalizer.TryNormalize(origin, development, out var again, out _), origin);
                    Assert.Equal(origin, again);
                }
                else
                {
                    Assert.Empty(origin);
                    Assert.Contains(error, (string[])[Missing, NotHttps, Invalid]);
                }
            }
        }
    }

    /// <summary>Kết quả mong đợi là địa chỉ đã chuẩn hóa, hoặc một trong các câu báo lỗi (từ chối).</summary>
    private static void AssertResult(string value, bool development, string expected)
    {
        var accepted = OriginNormalizer.TryNormalize(value, development, out var origin, out var error);

        if (expected is Missing or NotHttps or Invalid)
        {
            Assert.False(accepted, origin);
            Assert.Equal(expected, error);
            Assert.Empty(origin);
            return;
        }

        Assert.True(accepted, error);
        Assert.Equal(expected, origin);
        Assert.Empty(error);
    }

    /// <summary>Tên máy chủ dài đúng <paramref name="length"/> ký tự: các nhãn 63 chữ a cách nhau bằng dấu chấm.</summary>
    private static string LongHost(int length)
    {
        var labels = new List<string>();
        var left = length;
        while (left > 64)
        {
            labels.Add(new string('a', 63));
            left -= 64;
        }

        labels.Add(new string('a', left));
        return string.Join('.', labels);
    }
}
