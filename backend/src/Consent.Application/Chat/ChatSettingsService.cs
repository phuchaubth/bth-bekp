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
/// <param name="CriticalEnabled">Tự báo kết quả nguy cấp qua Trao đổi nội bộ (quyết định 156). Mặc định tắt.</param>
/// <param name="CriticalMinutes">Khoa chưa nhận sau mấy phút thì chuyển bước kế tiếp.</param>
/// <param name="OfficeStart">Giờ hành chánh: bước cuối báo Phòng KHTH; ngoài giờ báo trực lãnh đạo.</param>
/// <param name="LeaderRoster">Tên lịch trực toàn viện của trực lãnh đạo.</param>
/// <param name="TeamsDomain">Tên miền email Teams của bệnh viện; <c>null</c> thì không có nút "Mở Teams".</param>
public sealed record ChatSettingsDto(bool Enabled, int RetentionDays, string? TeamsDomain, bool AllowReveal, DateTimeOffset? UpdatedAtUtc, string DayShiftStart = "07:00",
    string NightShiftStart = "19:00", int EscalateMinutes = ChatSettingsService.DefaultEscalateMinutes, bool CriticalEnabled = false,
    int CriticalMinutes = ChatSettingsService.DefaultCriticalMinutes, string OfficeStart = "07:00", string OfficeEnd = "17:00",
    string LeaderRoster = ChatSettingsService.DefaultLeaderRoster)
{
    public (TimeOnly Start, TimeOnly End) OfficeHours() => (
        TimeOnly.ParseExact(OfficeStart, ChatSettingsService.TimeFormat, CultureInfo.InvariantCulture),
        TimeOnly.ParseExact(OfficeEnd, ChatSettingsService.TimeFormat, CultureInfo.InvariantCulture));

    public DutyShiftHours ShiftHours() => new(
        TimeOnly.ParseExact(DayShiftStart, ChatSettingsService.TimeFormat, CultureInfo.InvariantCulture),
        TimeOnly.ParseExact(NightShiftStart, ChatSettingsService.TimeFormat, CultureInfo.InvariantCulture));
}

public sealed record UpdateChatSettingsRequest(bool Enabled, int? RetentionDays, string? TeamsDomain, bool AllowReveal = false, string? DayShiftStart = null,
    string? NightShiftStart = null, int? EscalateMinutes = null, bool? CriticalEnabled = null, int? CriticalMinutes = null, string? OfficeStart = null,
    string? OfficeEnd = null, string? LeaderRoster = null);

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
    public const int DefaultCriticalMinutes = 3;
    public const int MaxCriticalMinutes = 30;
    public const string DefaultLeaderRoster = "Trực lãnh đạo";
    private static readonly TimeOnly DefaultOfficeStart = new(7, 0);
    private static readonly TimeOnly DefaultOfficeEnd = new(17, 0);
    internal const string TimeFormat = "HH:mm";

    private static readonly HashSet<string> Keys =
    [
        SettingKeys.ChatEnabled, SettingKeys.ChatRetentionDays, SettingKeys.ChatTeamsDomain, SettingKeys.ChatAllowReveal,
        SettingKeys.ChatDayShiftStart, SettingKeys.ChatNightShiftStart, SettingKeys.ChatEscalateMinutes,
        SettingKeys.ChatCriticalEnabled, SettingKeys.ChatCriticalMinutes, SettingKeys.ChatOfficeStart, SettingKeys.ChatOfficeEnd,
        SettingKeys.ChatLeaderRoster,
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
                : DefaultEscalateMinutes,
            all.GetValueOrDefault(SettingKeys.ChatCriticalEnabled)?.Value == "true",
            int.TryParse(all.GetValueOrDefault(SettingKeys.ChatCriticalMinutes)?.Value, NumberStyles.None, CultureInfo.InvariantCulture, out var wait)
                && wait is >= 1 and <= MaxCriticalMinutes
                ? wait
                : DefaultCriticalMinutes,
            Text(ParseTime(all.GetValueOrDefault(SettingKeys.ChatOfficeStart)?.Value) ?? DefaultOfficeStart),
            Text(ParseTime(all.GetValueOrDefault(SettingKeys.ChatOfficeEnd)?.Value) ?? DefaultOfficeEnd),
            all.GetValueOrDefault(SettingKeys.ChatLeaderRoster)?.Value is { Length: > 0 } roster ? roster : DefaultLeaderRoster);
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

        // Không gửi lên (trang mở từ bản cũ) thì giữ như đang đặt.
        var current = await GetAsync(cancellationToken).ConfigureAwait(false);
        var wait = request.CriticalMinutes ?? current.CriticalMinutes;
        if (wait is < 1 or > MaxCriticalMinutes)
        {
            return Error.ValidationField("criticalMinutes", $"Số phút từ 1 đến {MaxCriticalMinutes}.");
        }

        if (ParseTime(request.OfficeStart ?? current.OfficeStart) is not { } officeStart)
        {
            return Error.ValidationField("officeStart", "Nhập giờ bắt đầu giờ hành chánh.");
        }

        if (ParseTime(request.OfficeEnd ?? current.OfficeEnd) is not { } officeEnd || officeEnd <= officeStart)
        {
            return Error.ValidationField("officeEnd", "Giờ hết giờ hành chánh phải sau giờ bắt đầu.");
        }

        var roster = (request.LeaderRoster ?? current.LeaderRoster).Trim();
        if (roster.Length is 0 or > DutyRoster.TitleMaxLength)
        {
            return Error.ValidationField("leaderRoster", $"Nhập tên lịch trực lãnh đạo, tối đa {DutyRoster.TitleMaxLength} ký tự.");
        }

        var existing = (await settings.GetAllAsync(cancellationToken).ConfigureAwait(false)).ToDictionary(s => s.Key, StringComparer.Ordinal);
        Set(SettingKeys.ChatEnabled, request.Enabled ? "true" : "false");
        Set(SettingKeys.ChatRetentionDays, request.RetentionDays.Value.ToString(CultureInfo.InvariantCulture));
        Set(SettingKeys.ChatTeamsDomain, domain.Length == 0 ? None : domain);
        Set(SettingKeys.ChatAllowReveal, request.AllowReveal ? "true" : "false");
        Set(SettingKeys.ChatDayShiftStart, Text(dayStart));
        Set(SettingKeys.ChatNightShiftStart, Text(nightStart));
        Set(SettingKeys.ChatEscalateMinutes, escalate.ToString(CultureInfo.InvariantCulture));
        Set(SettingKeys.ChatCriticalEnabled, request.CriticalEnabled ?? current.CriticalEnabled ? "true" : "false");
        Set(SettingKeys.ChatCriticalMinutes, wait.ToString(CultureInfo.InvariantCulture));
        Set(SettingKeys.ChatOfficeStart, Text(officeStart));
        Set(SettingKeys.ChatOfficeEnd, Text(officeEnd));
        Set(SettingKeys.ChatLeaderRoster, roster);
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
