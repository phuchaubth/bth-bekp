using Consent.Api.IntegrationTests.Infrastructure;
using Consent.Application.Kiosk;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace Consent.Api.IntegrationTests;

/// <summary>
/// Quyết định 130: công tắc điểm chỉ <c>Kiosk:Fingerprint:Enabled</c> (biến môi trường <c>Kiosk__Fingerprint__Enabled</c> của
/// Application Pool) được kiểm tra ngay khi API khởi động. Không đặt thì tắt; đặt thì chỉ nhận true hoặc false (không phân biệt
/// hoa thường). Giá trị khác (ví dụ <c>1</c>, hay giá trị rỗng) làm API dừng với thông báo nêu đúng khóa cấu hình và giá trị
/// sai, thay vì chạy rồi trả lỗi 500 cho mọi lần kiosk tải cấu hình (cả kiosk chỉ ký tay).
/// </summary>
public sealed class KioskFingerprintStartupTests
{
    /// <summary>
    /// Khóa cấu hình viết tay, không lấy từ <see cref="KioskFingerprintOptions.SectionName"/>: tên khóa là giao ước với CNTT (biến
    /// môi trường <c>Kiosk__Fingerprint__Enabled</c> trong hướng dẫn triển khai), đổi tên trong mã thì test phải báo.
    /// </summary>
    private const string SwitchKey = "Kiosk:Fingerprint:Enabled";

    [Theory]
    [InlineData("1")]
    [InlineData("0")]
    [InlineData("yes")]
    [InlineData("bật")]
    [InlineData("")]
    public void UnreadableSwitch_StopsTheApiAtStartup_NamingTheSetting(string value)
    {
        using var factory = new SwitchFactory(value);

        var exception = Assert.ThrowsAny<Exception>(() => factory.CreateClient());

        Assert.Contains(Chain(exception), e => e is InvalidOperationException
            && e.Message.Contains($"'{SwitchKey}'", StringComparison.Ordinal)
            && e.Message.Contains($"'{value}'", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData("true", true)]
    [InlineData("True", true)]
    [InlineData("TRUE", true)]
    [InlineData("false", false)]
    [InlineData("False", false)]
    [InlineData("FALSE", false)]
    [InlineData(null, false)]
    public void TrueOrFalse_InAnyLetterCase_StartsTheApi(string? value, bool enabled)
    {
        using var factory = new SwitchFactory(value);

        using var client = factory.CreateClient();

        Assert.Equal(enabled, factory.Services.GetRequiredService<IOptions<KioskFingerprintOptions>>().Value.Enabled);
    }

    private static IEnumerable<Exception> Chain(Exception exception)
    {
        for (Exception? current = exception; current is not null; current = current.InnerException)
        {
            yield return current;
        }
    }

    /// <summary>API không có CSDL (như các test khởi động khác), công tắc điểm chỉ đặt <paramref name="value"/> (null: không đặt).</summary>
    private sealed class SwitchFactory(string? value) : ConsentApiFactory
    {
        protected override IReadOnlyDictionary<string, string?> Settings
        {
            get
            {
                var settings = new Dictionary<string, string?>(base.Settings);
                if (value is not null)
                {
                    settings[SwitchKey] = value;
                }

                return settings;
            }
        }
    }
}
