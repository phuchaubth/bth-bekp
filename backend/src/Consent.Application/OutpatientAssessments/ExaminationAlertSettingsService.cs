using System.Globalization;
using Consent.Application.Abstractions;
using Consent.Domain.Settings;
using Consent.Shared;

namespace Consent.Application.OutpatientAssessments;

/// <param name="WaitMinutes">Sau giờ khám mấy phút mà chưa có phiếu thì báo.</param>
/// <param name="PollMinutes">Số phút giữa hai lần hỏi HIS.</param>
/// <param name="Start">Giờ bắt đầu chạy trong ngày (<c>HH:mm</c>).</param>
/// <param name="End">Giờ ngưng chạy trong ngày.</param>
public sealed record ExaminationAlertSettings(bool Enabled, int WaitMinutes, int PollMinutes, string Start, string End);

/// <param name="Available">Đã cấu hình API thông tin người bệnh nên bật được.</param>
/// <param name="ChatEnabled">Trao đổi nội bộ đang bật; chưa bật thì không báo được.</param>
/// <param name="LastRun">Lần hỏi HIS gần nhất kể từ khi dịch vụ chạy; <c>null</c> khi chưa hỏi lần nào.</param>
/// <param name="UnmatchedDoctors">Bác sĩ trên HIS không tìm được tài khoản để báo, 30 ngày qua.</param>
public sealed record ExaminationAlertSettingsDto(
    ExaminationAlertSettings Settings, bool Available, bool ChatEnabled, ExaminationAlertRun? LastRun, IReadOnlyList<UnmatchedDoctorDto> UnmatchedDoctors);

public sealed record UnmatchedDoctorDto(string Code, string? Name, int Count, DateTimeOffset LastAtUtc);

public sealed record UpdateExaminationAlertSettingsRequest(bool Enabled, int? WaitMinutes, int? PollMinutes, string? Start, string? End);

/// <summary>Tham số báo bác sĩ chưa lập phiếu nhận định (quyết định 181). Mặc định tắt; đổi là có hiệu lực ngay, không khởi động lại.</summary>
public sealed class ExaminationAlertSettingsService(
    ISystemSettingRepository settings,
    IUnitOfWork unitOfWork,
    IClock clock,
    IExaminationSource source,
    IExaminationAlertRepository alerts,
    ExaminationAlertState state,
    Chat.ChatSettingsService chat)
{
    public const int DefaultWaitMinutes = 5;
    public const int MaxWaitMinutes = 120;
    public const int DefaultPollMinutes = 2;
    public const int MaxPollMinutes = 30;
    private const string DefaultStart = "07:00";
    private const string DefaultEnd = "17:00";

    public async Task<ExaminationAlertSettings> LoadAsync(CancellationToken cancellationToken)
    {
        var all = (await settings.GetAllAsync(cancellationToken).ConfigureAwait(false)).ToDictionary(s => s.Key, s => s.Value, StringComparer.Ordinal);
        return new ExaminationAlertSettings(
            all.GetValueOrDefault(SettingKeys.ExaminationAlertsEnabled) == "true",
            Minutes(SettingKeys.ExaminationAlertsWaitMinutes, DefaultWaitMinutes, MaxWaitMinutes),
            Minutes(SettingKeys.ExaminationAlertsPollMinutes, DefaultPollMinutes, MaxPollMinutes),
            ParseTime(all.GetValueOrDefault(SettingKeys.ExaminationAlertsStart)) is null ? DefaultStart : all[SettingKeys.ExaminationAlertsStart],
            ParseTime(all.GetValueOrDefault(SettingKeys.ExaminationAlertsEnd)) is null ? DefaultEnd : all[SettingKeys.ExaminationAlertsEnd]);

        int Minutes(string key, int fallback, int max) =>
            int.TryParse(all.GetValueOrDefault(key), NumberStyles.None, CultureInfo.InvariantCulture, out var value) && value >= 1 && value <= max ? value : fallback;
    }

    public async Task<ExaminationAlertSettingsDto> GetAsync(CancellationToken cancellationToken) =>
        new(
            await LoadAsync(cancellationToken).ConfigureAwait(false),
            source.IsAvailable,
            (await chat.GetAsync(cancellationToken).ConfigureAwait(false)).Enabled,
            state.LastRun,
            await alerts.ListUnmatchedAsync(clock.UtcNow.AddDays(-30), cancellationToken).ConfigureAwait(false));

    public async Task<Result<ExaminationAlertSettingsDto>> UpdateAsync(UpdateExaminationAlertSettingsRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (request.Enabled && !source.IsAvailable)
        {
            return Error.BusinessRule("examination_alerts.unavailable", "Chưa cấu hình API thông tin người bệnh nên chưa bật được.");
        }

        if (request.WaitMinutes is not (>= 1 and <= MaxWaitMinutes))
        {
            return Error.ValidationField("waitMinutes", $"Số phút từ 1 đến {MaxWaitMinutes}.");
        }

        if (request.PollMinutes is not (>= 1 and <= MaxPollMinutes))
        {
            return Error.ValidationField("pollMinutes", $"Số phút từ 1 đến {MaxPollMinutes}.");
        }

        if (ParseTime(request.Start) is not { } start)
        {
            return Error.ValidationField("start", "Nhập giờ bắt đầu.");
        }

        if (ParseTime(request.End) is not { } end || end <= start)
        {
            return Error.ValidationField("end", "Giờ ngưng phải sau giờ bắt đầu.");
        }

        var existing = (await settings.GetAllAsync(cancellationToken).ConfigureAwait(false)).ToDictionary(s => s.Key, StringComparer.Ordinal);
        Set(SettingKeys.ExaminationAlertsEnabled, request.Enabled ? "true" : "false");
        Set(SettingKeys.ExaminationAlertsWaitMinutes, request.WaitMinutes.Value.ToString(CultureInfo.InvariantCulture));
        Set(SettingKeys.ExaminationAlertsPollMinutes, request.PollMinutes.Value.ToString(CultureInfo.InvariantCulture));
        Set(SettingKeys.ExaminationAlertsStart, request.Start!.Trim());
        Set(SettingKeys.ExaminationAlertsEnd, request.End!.Trim());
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

    internal static TimeOnly? ParseTime(string? value) =>
        TimeOnly.TryParseExact(value?.Trim(), "HH:mm", CultureInfo.InvariantCulture, DateTimeStyles.None, out var time) ? time : null;
}
