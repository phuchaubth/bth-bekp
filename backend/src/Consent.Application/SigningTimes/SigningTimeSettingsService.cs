using System.Globalization;
using Consent.Application.Abstractions;
using Consent.Domain.Settings;
using Consent.Shared;

namespace Consent.Application.SigningTimes;

/// <param name="LimitMinutes">Quá số phút này kể từ lúc tiếp nhận thì nhân viên phải được duyệt mới ký được; 0 là không giới hạn.</param>
/// <param name="BackdateMinutes">Giờ ký đề xuất được lùi tối đa số phút này so với lúc gửi đề xuất; 0 là không giới hạn.</param>
/// <param name="RegistrationBeforeReception">Người bệnh ký phiếu đăng ký khám bệnh sau giờ tiếp nhận thì phải được duyệt (quyết định 185).</param>
/// <param name="NurseBeforeExamination">Điều dưỡng ký phiếu nhận định sau giờ khám hoặc sau phiếu của bác sĩ thì phải được duyệt.</param>
/// <param name="DoctorBeforeExamination">Bác sĩ ký phiếu nhận định sau giờ khám thì phải được duyệt.</param>
public sealed record SigningTimeSettingsDto(
    int LimitMinutes,
    int BackdateMinutes,
    DateTimeOffset? UpdatedAtUtc,
    bool RegistrationBeforeReception = false,
    bool NurseBeforeExamination = false,
    bool DoctorBeforeExamination = false);

/// <summary>Các quy định thứ tự thời gian bỏ trống thì giữ nguyên.</summary>
public sealed record UpdateSigningTimeSettingsRequest(
    int? LimitMinutes,
    int? BackdateMinutes,
    bool? RegistrationBeforeReception = null,
    bool? NurseBeforeExamination = null,
    bool? DoctorBeforeExamination = null);

/// <summary>
/// Tham số thời gian ký của nhân viên (quyết định 178). Chưa đặt là 0 (không giới hạn), để cài gói mới không chặn ký khi bệnh viện chưa
/// cấp quyền đề xuất và duyệt.
/// </summary>
public sealed class SigningTimeSettingsService(ISystemSettingRepository settings, IUnitOfWork unitOfWork, IClock clock)
{
    /// <summary>30 ngày.</summary>
    public const int MaxMinutes = 43200;

    public async Task<SigningTimeSettingsDto> GetAsync(CancellationToken cancellationToken)
    {
        var all = await settings.GetAllAsync(cancellationToken).ConfigureAwait(false);
        var limit = all.FirstOrDefault(s => s.Key == SettingKeys.SigningLimitMinutes);
        var backdate = all.FirstOrDefault(s => s.Key == SettingKeys.SigningBackdateMinutes);
        var registration = all.FirstOrDefault(s => s.Key == SettingKeys.SigningRegistrationBeforeReception);
        var nurse = all.FirstOrDefault(s => s.Key == SettingKeys.SigningNurseBeforeExamination);
        var doctor = all.FirstOrDefault(s => s.Key == SettingKeys.SigningDoctorBeforeExamination);
        return new SigningTimeSettingsDto(
            Parse(limit),
            Parse(backdate),
            new[] { limit, backdate, registration, nurse, doctor }.Max(s => s?.UpdatedAtUtc),
            registration?.Value == "true",
            nurse?.Value == "true",
            doctor?.Value == "true");
    }

    /// <summary>Có hiệu lực ngay cho mọi phiếu chưa ký; thay đổi được ghi nhật ký như mọi cấu hình khác.</summary>
    public async Task<Result<SigningTimeSettingsDto>> UpdateAsync(UpdateSigningTimeSettingsRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (request.LimitMinutes is not (>= 0 and <= MaxMinutes))
        {
            return Error.ValidationField("limitMinutes", $"Số phút từ 0 (không giới hạn) đến {MaxMinutes}.");
        }

        if (request.BackdateMinutes is not (>= 0 and <= MaxMinutes))
        {
            return Error.ValidationField("backdateMinutes", $"Số phút từ 0 (không giới hạn) đến {MaxMinutes}.");
        }

        var all = await settings.GetAllAsync(cancellationToken).ConfigureAwait(false);
        Set(SettingKeys.SigningLimitMinutes, request.LimitMinutes.Value.ToString(CultureInfo.InvariantCulture));
        Set(SettingKeys.SigningBackdateMinutes, request.BackdateMinutes.Value.ToString(CultureInfo.InvariantCulture));
        SetFlag(SettingKeys.SigningRegistrationBeforeReception, request.RegistrationBeforeReception);
        SetFlag(SettingKeys.SigningNurseBeforeExamination, request.NurseBeforeExamination);
        SetFlag(SettingKeys.SigningDoctorBeforeExamination, request.DoctorBeforeExamination);
        await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return await GetAsync(cancellationToken).ConfigureAwait(false);

        void SetFlag(string key, bool? on)
        {
            if (on is { } value)
            {
                Set(key, value ? "true" : "false");
            }
        }

        void Set(string key, string value)
        {
            var existing = all.FirstOrDefault(s => s.Key == key);
            if (existing is null)
            {
                settings.Add(SystemSetting.Create(key, value, clock.UtcNow));
            }
            else if (existing.Value != value)
            {
                existing.Update(value, clock.UtcNow);
            }
        }
    }

    private static int Parse(SystemSetting? setting) =>
        int.TryParse(setting?.Value, NumberStyles.None, CultureInfo.InvariantCulture, out var value) && value <= MaxMinutes ? value : 0;
}
