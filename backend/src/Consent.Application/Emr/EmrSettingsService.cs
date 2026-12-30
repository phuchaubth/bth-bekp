using Consent.Application.Abstractions;
using Consent.Domain.Emr;
using Consent.Domain.Settings;
using Consent.Shared;

namespace Consent.Application.Emr;

/// <param name="Target">HIS máy chủ đang nối tới; <c>null</c> khi phòng CNTT chưa cấu hình trên máy chủ.</param>
public sealed record EmrSettingsDto(EmrTarget? Target, bool Enabled, DateTimeOffset? UpdatedAtUtc);

public sealed record UpdateEmrSettingsRequest(bool Enabled);

/// <summary>
/// Công tắc đẩy PDF phiếu đã ký lên HIS (quyết định 196) tại Cấu hình hệ thống. <b>Mặc định tắt</b>; chỉ bật được khi máy chủ đã cấu hình
/// HIS. Tắt là ngừng gửi ngay, việc ký phiếu không ảnh hưởng, bản đã có trên HIS giữ nguyên. Thay đổi được ghi nhật ký.
/// </summary>
public sealed class EmrSettingsService(ISystemSettingRepository settings, IEmrGateway gateway, IUnitOfWork unitOfWork, IClock clock)
{
    private const string On = "true";
    private const string Off = "false";

    internal static readonly Error NotConfigured = Error.BusinessRule(
        "emr.not_configured", "Máy chủ chưa cấu hình kết nối để đẩy PDF lên HIS. Liên hệ Phòng CNTT.");

    /// <summary>Gửi được: máy chủ đã cấu hình và công tắc đang bật.</summary>
    public async Task<bool> IsActiveAsync(CancellationToken cancellationToken) =>
        gateway.Target is not null && IsOn(await FindAsync(cancellationToken).ConfigureAwait(false));

    public async Task<EmrSettingsDto> GetAsync(CancellationToken cancellationToken)
    {
        var setting = await FindAsync(cancellationToken).ConfigureAwait(false);
        return new EmrSettingsDto(gateway.Target, IsOn(setting), setting?.UpdatedAtUtc);
    }

    public async Task<Result<EmrSettingsDto>> UpdateAsync(UpdateEmrSettingsRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (request.Enabled && gateway.Target is null)
        {
            return NotConfigured;
        }

        var existing = await FindAsync(cancellationToken).ConfigureAwait(false);
        var value = request.Enabled ? On : Off;
        if (existing is null)
        {
            if (request.Enabled)
            {
                settings.Add(SystemSetting.Create(SettingKeys.EmrSendEnabled, value, clock.UtcNow));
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
        (await settings.GetAllAsync(cancellationToken).ConfigureAwait(false)).FirstOrDefault(s => s.Key == SettingKeys.EmrSendEnabled);
}
