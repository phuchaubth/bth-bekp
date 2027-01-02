using System.Globalization;
using Consent.Application.Abstractions;
using Consent.Domain.Settings;
using Consent.Shared;

namespace Consent.Application.SigningTimes;

/// <summary>Cách xử lý khi ký sai thứ tự thời gian (quyết định 186).</summary>
public enum SigningOrderMode
{
    Off,

    /// <summary>Cảnh báo; người ký xác nhận chịu trách nhiệm thì ký được.</summary>
    Warn,

    /// <summary>Phải được duyệt thời gian ký mới ký được.</summary>
    Block,
}

/// <param name="LimitMinutes">Quá số phút này kể từ lúc tiếp nhận thì nhân viên phải được duyệt mới ký được; 0 là không giới hạn.</param>
/// <param name="BackdateMinutes">Giờ ký đề xuất được lùi tối đa số phút này so với lúc gửi đề xuất; 0 là không giới hạn.</param>
/// <param name="RegistrationBeforeReception">Người bệnh ký phiếu đăng ký khám bệnh sau giờ tiếp nhận (quyết định 185).</param>
/// <param name="NurseBeforeExamination">Điều dưỡng ký phiếu nhận định sau giờ khám hoặc sau phiếu của bác sĩ.</param>
/// <param name="DoctorBeforeExamination">Bác sĩ ký phiếu nhận định sau giờ khám.</param>
public sealed record SigningTimeSettingsDto(
    int LimitMinutes,
    int BackdateMinutes,
    DateTimeOffset? UpdatedAtUtc,
    SigningOrderMode RegistrationBeforeReception = SigningOrderMode.Off,
    SigningOrderMode NurseBeforeExamination = SigningOrderMode.Off,
    SigningOrderMode DoctorBeforeExamination = SigningOrderMode.Off);

/// <summary>Các quy định thứ tự thời gian bỏ trống thì giữ nguyên.</summary>
public sealed record UpdateSigningTimeSettingsRequest(
    int? LimitMinutes,
    int? BackdateMinutes,
    SigningOrderMode? RegistrationBeforeReception = null,
    SigningOrderMode? NurseBeforeExamination = null,
    SigningOrderMode? DoctorBeforeExamination = null);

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
            ParseMode(registration),
            ParseMode(nurse),
            ParseMode(doctor));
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

        if (new[] { request.RegistrationBeforeReception, request.NurseBeforeExamination, request.DoctorBeforeExamination }
            .Any(m => m is { } mode && !Enum.IsDefined(mode)))
        {
            return Error.Validation("signing_times.invalid_mode", "Chọn Tắt, Cảnh báo hoặc Chặn cho từng quy định.");
        }

        var all = await settings.GetAllAsync(cancellationToken).ConfigureAwait(false);
        Set(SettingKeys.SigningLimitMinutes, request.LimitMinutes.Value.ToString(CultureInfo.InvariantCulture));
        Set(SettingKeys.SigningBackdateMinutes, request.BackdateMinutes.Value.ToString(CultureInfo.InvariantCulture));
        SetMode(SettingKeys.SigningRegistrationBeforeReception, request.RegistrationBeforeReception);
        SetMode(SettingKeys.SigningNurseBeforeExamination, request.NurseBeforeExamination);
        SetMode(SettingKeys.SigningDoctorBeforeExamination, request.DoctorBeforeExamination);
        await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return await GetAsync(cancellationToken).ConfigureAwait(false);

        void SetMode(string key, SigningOrderMode? mode)
        {
            if (mode is { } value)
            {
                Set(key, value.ToString());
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

    /// <summary>Gói 306 lưu <c>true</c>/<c>false</c>, <c>true</c> là phải được duyệt: giữ nguyên cách chặn khi nâng cấp.</summary>
    private static SigningOrderMode ParseMode(SystemSetting? setting) => setting?.Value switch
    {
        nameof(SigningOrderMode.Warn) => SigningOrderMode.Warn,
        nameof(SigningOrderMode.Block) or "true" => SigningOrderMode.Block,
        _ => SigningOrderMode.Off,
    };

    private static int Parse(SystemSetting? setting) =>
        int.TryParse(setting?.Value, NumberStyles.None, CultureInfo.InvariantCulture, out var value) && value <= MaxMinutes ? value : 0;
}
