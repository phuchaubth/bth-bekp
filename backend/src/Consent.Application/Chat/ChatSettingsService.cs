using System.Globalization;
using System.Text.RegularExpressions;
using Consent.Application.Abstractions;
using Consent.Domain.Settings;
using Consent.Shared;

namespace Consent.Application.Chat;

/// <param name="AllowReveal">Cho người gửi chọn "Che, cho mở xem". Mặc định tắt: bật thì hình gốc có thông tin người bệnh nằm trên máy chủ 7 ngày.</param>
/// <param name="TeamsDomain">Tên miền email Teams của bệnh viện; <c>null</c> thì không có nút "Mở Teams".</param>
public sealed record ChatSettingsDto(bool Enabled, int RetentionDays, string? TeamsDomain, bool AllowReveal, DateTimeOffset? UpdatedAtUtc);

public sealed record UpdateChatSettingsRequest(bool Enabled, int? RetentionDays, string? TeamsDomain, bool AllowReveal = false);

/// <summary>
/// Tham số Chat nội bộ (quyết định 145) tại Cấu hình hệ thống. <b>Mặc định tắt</b>: bật trên UAT thử trước, đạt rồi mới bật ở máy chủ
/// thật. Thay đổi được ghi nhật ký như mọi cấu hình khác.
/// </summary>
public sealed partial class ChatSettingsService(ISystemSettingRepository settings, IUnitOfWork unitOfWork, IClock clock)
{
    public const int DefaultRetentionDays = 90;
    public const int MinRetentionDays = 7;
    public const int MaxRetentionDays = 365;

    public async Task<ChatSettingsDto> GetAsync(CancellationToken cancellationToken)
    {
        var all = (await settings.GetAllAsync(cancellationToken).ConfigureAwait(false))
            .Where(s => s.Key is SettingKeys.ChatEnabled or SettingKeys.ChatRetentionDays or SettingKeys.ChatTeamsDomain or SettingKeys.ChatAllowReveal)
            .ToDictionary(s => s.Key, StringComparer.Ordinal);
        return new ChatSettingsDto(
            all.GetValueOrDefault(SettingKeys.ChatEnabled)?.Value == "true",
            int.TryParse(all.GetValueOrDefault(SettingKeys.ChatRetentionDays)?.Value, NumberStyles.None, CultureInfo.InvariantCulture, out var days)
                && days is >= MinRetentionDays and <= MaxRetentionDays
                ? days
                : DefaultRetentionDays,
            all.GetValueOrDefault(SettingKeys.ChatTeamsDomain)?.Value is { Length: > 0 } domain and not None ? domain : null,
            all.GetValueOrDefault(SettingKeys.ChatAllowReveal)?.Value == "true",
            all.Count == 0 ? null : all.Values.Max(s => s.UpdatedAtUtc));
    }

    public async Task<Result<ChatSettingsDto>> UpdateAsync(UpdateChatSettingsRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (request.RetentionDays is not (>= MinRetentionDays and <= MaxRetentionDays))
        {
            return Error.ValidationField("retentionDays", $"Số ngày lưu tin từ {MinRetentionDays} đến {MaxRetentionDays}.");
        }

        var domain = (request.TeamsDomain ?? string.Empty).Trim().TrimStart('@').ToLowerInvariant();
        if (domain.Length > 0 && (domain.Length > 200 || !DomainPattern().IsMatch(domain)))
        {
            return Error.ValidationField("teamsDomain", "Tên miền không hợp lệ. Ví dụ: benhvien.example.");
        }

        var existing = (await settings.GetAllAsync(cancellationToken).ConfigureAwait(false)).ToDictionary(s => s.Key, StringComparer.Ordinal);
        Set(SettingKeys.ChatEnabled, request.Enabled ? "true" : "false");
        Set(SettingKeys.ChatRetentionDays, request.RetentionDays.Value.ToString(CultureInfo.InvariantCulture));
        Set(SettingKeys.ChatTeamsDomain, domain.Length == 0 ? None : domain);
        Set(SettingKeys.ChatAllowReveal, request.AllowReveal ? "true" : "false");
        await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return await GetAsync(cancellationToken).ConfigureAwait(false);

        void Set(string key, string value)
        {
            if (!existing.TryGetValue(key, out var setting))
            {
                settings.Add(SystemSetting.Create(key, value, clock.UtcNow));
            }
            else if (setting.Value != value)
            {
                setting.Update(value, clock.UtcNow);
            }
        }
    }

    /// <summary>Giá trị cấu hình không được rỗng nên "không dùng" ghi bằng dấu này.</summary>
    private const string None = "-";

    [GeneratedRegex(@"^([a-z0-9]([a-z0-9-]*[a-z0-9])?\.)+[a-z]{2,}$", RegexOptions.CultureInvariant)]
    private static partial Regex DomainPattern();
}
