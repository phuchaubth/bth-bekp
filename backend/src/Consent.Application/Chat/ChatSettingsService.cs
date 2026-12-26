using System.Globalization;
using System.Text.RegularExpressions;
using Consent.Application.Abstractions;
using Consent.Domain.Attendance;
using Consent.Domain.Settings;
using Consent.Shared;

namespace Consent.Application.Chat;

/// <param name="AllowReveal">Cho người gửi chọn "Che, cho mở xem". Mặc định tắt: bật thì hình gốc có thông tin người bệnh nằm trên máy chủ 7 ngày.</param>
/// <param name="DayShiftStart">Giờ bắt đầu ca trực ngày (<c>HH:mm</c>), dùng để biết ai đang trực.</param>
/// <param name="EscalateMinutes">Tin ưu tiên chưa đọc sau mấy phút thì tự chuyển; 0 là không chuyển.</param>
/// <param name="TeamsDomain">Tên miền email Teams của bệnh viện; <c>null</c> thì không có nút "Mở Teams".</param>
public sealed record ChatSettingsDto(bool Enabled, int RetentionDays, string? TeamsDomain, bool AllowReveal, DateTimeOffset? UpdatedAtUtc, string DayShiftStart = "07:00",
    string NightShiftStart = "19:00", int EscalateMinutes = ChatSettingsService.DefaultEscalateMinutes)
{
    public DutyShiftHours ShiftHours() => new(
        TimeOnly.ParseExact(DayShiftStart, ChatSettingsService.TimeFormat, CultureInfo.InvariantCulture),
        TimeOnly.ParseExact(NightShiftStart, ChatSettingsService.TimeFormat, CultureInfo.InvariantCulture));
}

public sealed record UpdateChatSettingsRequest(bool Enabled, int? RetentionDays, string? TeamsDomain, bool AllowReveal = false, string? DayShiftStart = null,
    string? NightShiftStart = null, int? EscalateMinutes = null);

/// <summary>
/// Tham số Chat nội bộ (quyết định 145) tại Cấu hình hệ thống. <b>Mặc định tắt</b>: bật trên UAT thử trước, đạt rồi mới bật ở máy chủ
/// thật. Thay đổi được ghi nhật ký như mọi cấu hình khác.
/// </summary>
public sealed partial class ChatSettingsService(ISystemSettingRepository settings, IUnitOfWork unitOfWork, IClock clock)
{
    public const int DefaultRetentionDays = 90;
    public const int MinRetentionDays = 7;
    public const int MaxRetentionDays = 365;
    public const int DefaultEscalateMinutes = 5;
    public const int MaxEscalateMinutes = 30;
    internal const string TimeFormat = "HH:mm";

    private static readonly HashSet<string> Keys =
    [
        SettingKeys.ChatEnabled, SettingKeys.ChatRetentionDays, SettingKeys.ChatTeamsDomain, SettingKeys.ChatAllowReveal,
        SettingKeys.ChatDayShiftStart, SettingKeys.ChatNightShiftStart, SettingKeys.ChatEscalateMinutes,
    ];

    public async Task<ChatSettingsDto> GetAsync(CancellationToken cancellationToken)
    {
        var all = (await settings.GetAllAsync(cancellationToken).ConfigureAwait(false))
            .Where(s => Keys.Contains(s.Key))
            .ToDictionary(s => s.Key, StringComparer.Ordinal);
        return new ChatSettingsDto(
            all.GetValueOrDefault(SettingKeys.ChatEnabled)?.Value == "true",
            int.TryParse(all.GetValueOrDefault(SettingKeys.ChatRetentionDays)?.Value, NumberStyles.None, CultureInfo.InvariantCulture, out var days)
                && days is >= MinRetentionDays and <= MaxRetentionDays
                ? days
                : DefaultRetentionDays,
            all.GetValueOrDefault(SettingKeys.ChatTeamsDomain)?.Value is { Length: > 0 } domain and not None ? domain : null,
            all.GetValueOrDefault(SettingKeys.ChatAllowReveal)?.Value == "true",
            all.Count == 0 ? null : all.Values.Max(s => s.UpdatedAtUtc),
            Text(ParseTime(all.GetValueOrDefault(SettingKeys.ChatDayShiftStart)?.Value) ?? DutyShiftHours.Default.DayStart),
            Text(ParseTime(all.GetValueOrDefault(SettingKeys.ChatNightShiftStart)?.Value) ?? DutyShiftHours.Default.NightStart),
            int.TryParse(all.GetValueOrDefault(SettingKeys.ChatEscalateMinutes)?.Value, NumberStyles.None, CultureInfo.InvariantCulture, out var minutes)
                && minutes <= MaxEscalateMinutes
                ? minutes
                : DefaultEscalateMinutes);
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

        // Khoảng giờ cho phép giữ ca ngày trước giờ hết hành chánh, ca đêm sau 16 giờ: nhập nhầm sáng thành chiều thì báo ngay.
        var day = request.DayShiftStart is null ? DutyShiftHours.Default.DayStart : ParseTime(request.DayShiftStart);
        if (day is not { Hour: >= 5 and <= 9 } dayStart)
        {
            return Error.ValidationField("dayShiftStart", "Ca ngày bắt đầu từ 05:00 đến 09:59.");
        }

        var night = request.NightShiftStart is null ? DutyShiftHours.Default.NightStart : ParseTime(request.NightShiftStart);
        if (night is not { Hour: >= 16 and <= 22 } nightStart)
        {
            return Error.ValidationField("nightShiftStart", "Ca đêm bắt đầu từ 16:00 đến 22:59.");
        }

        var escalate = request.EscalateMinutes ?? DefaultEscalateMinutes;
        if (escalate is < 0 or > MaxEscalateMinutes)
        {
            return Error.ValidationField("escalateMinutes", $"Số phút từ 0 (không chuyển) đến {MaxEscalateMinutes}.");
        }

        var existing = (await settings.GetAllAsync(cancellationToken).ConfigureAwait(false)).ToDictionary(s => s.Key, StringComparer.Ordinal);
        Set(SettingKeys.ChatEnabled, request.Enabled ? "true" : "false");
        Set(SettingKeys.ChatRetentionDays, request.RetentionDays.Value.ToString(CultureInfo.InvariantCulture));
        Set(SettingKeys.ChatTeamsDomain, domain.Length == 0 ? None : domain);
        Set(SettingKeys.ChatAllowReveal, request.AllowReveal ? "true" : "false");
        Set(SettingKeys.ChatDayShiftStart, Text(dayStart));
        Set(SettingKeys.ChatNightShiftStart, Text(nightStart));
        Set(SettingKeys.ChatEscalateMinutes, escalate.ToString(CultureInfo.InvariantCulture));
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

    private static TimeOnly? ParseTime(string? value) =>
        TimeOnly.TryParseExact(value?.Trim(), TimeFormat, CultureInfo.InvariantCulture, DateTimeStyles.None, out var time) ? time : null;

    private static string Text(TimeOnly time) => time.ToString(TimeFormat, CultureInfo.InvariantCulture);

    /// <summary>Giá trị cấu hình không được rỗng nên "không dùng" ghi bằng dấu này.</summary>
    private const string None = "-";

    [GeneratedRegex(@"^([a-z0-9]([a-z0-9-]*[a-z0-9])?\.)+[a-z]{2,}$", RegexOptions.CultureInvariant)]
    private static partial Regex DomainPattern();
}
