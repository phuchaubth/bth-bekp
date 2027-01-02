using System.Globalization;
using Consent.Application.Abstractions;
using Consent.Domain.Settings;
using Consent.Shared;

namespace Consent.Application.OutpatientAssessments;

public enum NurseAlertAudience
{
    /// <summary>Mọi người lập được phiếu điều dưỡng của khoa/phòng.</summary>
    Nurses,

    /// <summary>Trưởng khoa.</summary>
    Heads,
}

/// <param name="UnsignedMinutes">Phiếu đã lập quá số phút này mà chưa ký thì báo người lập phiếu.</param>
/// <param name="MissingMinutes">Phiếu đăng ký khám bệnh ký xong quá số phút này mà chưa có phiếu nhận định thì báo <paramref name="MissingTo"/>.</param>
/// <param name="Start">Giờ bắt đầu chạy trong ngày (<c>HH:mm</c>).</param>
public sealed record NurseAssessmentAlertSettings(
    bool UnsignedEnabled, int UnsignedMinutes, bool MissingEnabled, int MissingMinutes, NurseAlertAudience MissingTo, string Start, string End);

/// <param name="ChatEnabled">Trao đổi nội bộ đang bật; chưa bật thì không báo được.</param>
public sealed record NurseAssessmentAlertSettingsDto(NurseAssessmentAlertSettings Settings, bool ChatEnabled);

public sealed record UpdateNurseAssessmentAlertSettingsRequest(
    bool UnsignedEnabled, int? UnsignedMinutes, bool MissingEnabled, int? MissingMinutes, NurseAlertAudience MissingTo, string? Start, string? End);

/// <summary>Tham số nhắc điều dưỡng về phiếu nhận định (quyết định 184). Mặc định tắt; đổi là có hiệu lực ngay.</summary>
public sealed class NurseAssessmentAlertSettingsService(
    ISystemSettingRepository settings, IUnitOfWork unitOfWork, IClock clock, Chat.ChatSettingsService chat)
{
    public const int DefaultMinutes = 10;
    public const int MaxMinutes = 480;
    private const string DefaultStart = "07:00";
    private const string DefaultEnd = "17:00";

    public async Task<NurseAssessmentAlertSettings> LoadAsync(CancellationToken cancellationToken)
    {
        var all = (await settings.GetAllAsync(cancellationToken).ConfigureAwait(false)).ToDictionary(s => s.Key, s => s.Value, StringComparer.Ordinal);
        return new NurseAssessmentAlertSettings(
            all.GetValueOrDefault(SettingKeys.NurseAlertsUnsignedEnabled) == "true",
            Minutes(SettingKeys.NurseAlertsUnsignedMinutes),
            all.GetValueOrDefault(SettingKeys.NurseAlertsMissingEnabled) == "true",
            Minutes(SettingKeys.NurseAlertsMissingMinutes),
            all.GetValueOrDefault(SettingKeys.NurseAlertsMissingTo) == nameof(NurseAlertAudience.Heads) ? NurseAlertAudience.Heads : NurseAlertAudience.Nurses,
            Time(SettingKeys.NurseAlertsStart, DefaultStart),
            Time(SettingKeys.NurseAlertsEnd, DefaultEnd));

        int Minutes(string key) =>
            int.TryParse(all.GetValueOrDefault(key), NumberStyles.None, CultureInfo.InvariantCulture, out var value) && value is >= 1 and <= MaxMinutes
                ? value
                : DefaultMinutes;

        string Time(string key, string fallback) =>
            all.GetValueOrDefault(key) is { } value && ExaminationAlertSettingsService.ParseTime(value) is not null ? value : fallback;
    }

    public async Task<NurseAssessmentAlertSettingsDto> GetAsync(CancellationToken cancellationToken) =>
        new(await LoadAsync(cancellationToken).ConfigureAwait(false), (await chat.GetAsync(cancellationToken).ConfigureAwait(false)).Enabled);

    public async Task<Result<NurseAssessmentAlertSettingsDto>> UpdateAsync(
        UpdateNurseAssessmentAlertSettingsRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (request.UnsignedMinutes is not (>= 1 and <= MaxMinutes))
        {
            return Error.ValidationField("unsignedMinutes", $"Số phút từ 1 đến {MaxMinutes}.");
        }

        if (request.MissingMinutes is not (>= 1 and <= MaxMinutes))
        {
            return Error.ValidationField("missingMinutes", $"Số phút từ 1 đến {MaxMinutes}.");
        }

        if (!Enum.IsDefined(request.MissingTo))
        {
            return Error.ValidationField("missingTo", "Chọn người nhận tin.");
        }

        if (ExaminationAlertSettingsService.ParseTime(request.Start) is not { } start)
        {
            return Error.ValidationField("start", "Nhập giờ bắt đầu.");
        }

        if (ExaminationAlertSettingsService.ParseTime(request.End) is not { } end || end <= start)
        {
            return Error.ValidationField("end", "Giờ ngưng phải sau giờ bắt đầu.");
        }

        var existing = (await settings.GetAllAsync(cancellationToken).ConfigureAwait(false)).ToDictionary(s => s.Key, StringComparer.Ordinal);
        Set(SettingKeys.NurseAlertsUnsignedEnabled, request.UnsignedEnabled ? "true" : "false");
        Set(SettingKeys.NurseAlertsUnsignedMinutes, request.UnsignedMinutes.Value.ToString(CultureInfo.InvariantCulture));
        Set(SettingKeys.NurseAlertsMissingEnabled, request.MissingEnabled ? "true" : "false");
        Set(SettingKeys.NurseAlertsMissingMinutes, request.MissingMinutes.Value.ToString(CultureInfo.InvariantCulture));
        Set(SettingKeys.NurseAlertsMissingTo, request.MissingTo.ToString());
        Set(SettingKeys.NurseAlertsStart, request.Start!.Trim());
        Set(SettingKeys.NurseAlertsEnd, request.End!.Trim());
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
}
