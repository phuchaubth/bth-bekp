using Consent.Application.Abstractions;
using Consent.Domain.Settings;
using Consent.Shared;

namespace Consent.Application.Settings;

/// <summary>Nhập liệu bằng giọng nói ở màn hình Cấu hình hệ thống: đang bật hay tắt, lần đổi gần nhất.</summary>
public sealed record DictationSettingsDto(bool Enabled, DateTimeOffset? UpdatedAtUtc);

public sealed record UpdateDictationSettingsRequest(bool Enabled);

/// <summary>
/// Bật/tắt nhập liệu bằng giọng nói tiếng Việt (quyết định 136) tại Cấu hình hệ thống. <b>Mặc định tắt</b>: trình duyệt nhận
/// giọng nói bằng dịch vụ của hãng trình duyệt nên âm thanh có thể đi ra ngoài bệnh viện; bệnh viện đồng ý thì quản trị mới bật.
/// Máy chủ không nhận, không lưu âm thanh hay văn bản đọc: chỉ giữ công tắc. Thay đổi được ghi nhật ký như mọi cấu hình khác.
/// </summary>
public sealed class DictationSettingsService(ISystemSettingRepository settings, IUnitOfWork unitOfWork, IClock clock)
{
    private const string On = "true";
    private const string Off = "false";

    public async Task<bool> IsEnabledAsync(CancellationToken cancellationToken) =>
        IsOn(await FindAsync(cancellationToken).ConfigureAwait(false));

    public async Task<DictationSettingsDto> GetAsync(CancellationToken cancellationToken)
    {
        var setting = await FindAsync(cancellationToken).ConfigureAwait(false);
        return new DictationSettingsDto(IsOn(setting), setting?.UpdatedAtUtc);
    }

    public async Task<Result<DictationSettingsDto>> UpdateAsync(UpdateDictationSettingsRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var existing = await FindAsync(cancellationToken).ConfigureAwait(false);
        var value = request.Enabled ? On : Off;
        if (existing is null)
        {
            if (request.Enabled)
            {
                settings.Add(SystemSetting.Create(SettingKeys.DictationEnabled, value, clock.UtcNow));
            }
        }
        else if (existing.Value != value)
        {
            // Giữ dòng cấu hình khi tắt (không xóa) để nhật ký có giá trị cũ/mới.
            existing.Update(value, clock.UtcNow);
        }

        await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return await GetAsync(cancellationToken).ConfigureAwait(false);
    }

    private static bool IsOn(SystemSetting? setting) => string.Equals(setting?.Value, On, StringComparison.OrdinalIgnoreCase);

    private async Task<SystemSetting?> FindAsync(CancellationToken cancellationToken) =>
        (await settings.GetAllAsync(cancellationToken).ConfigureAwait(false)).FirstOrDefault(s => s.Key == SettingKeys.DictationEnabled);
}
