using System.Globalization;
using Consent.Application.Abstractions;
using Consent.Domain.Settings;
using Consent.Shared;

namespace Consent.Application.OutpatientAssessments;

/// <summary>Tham số phiếu nhận định ngoại trú ở màn hình Cấu hình hệ thống: số tháng tuổi phân nhóm, số ngày kế thừa phiếu lần trước, lần đổi gần nhất.</summary>
public sealed record AssessmentSettingsDto(int PediatricMonths, int InheritanceDays, DateTimeOffset? UpdatedAtUtc);

/// <param name="InheritanceDays">Bỏ trống thì giữ số đang đặt.</param>
public sealed record UpdateAssessmentSettingsRequest(int? PediatricMonths, int? InheritanceDays = null);

/// <summary>
/// Số tháng tuổi phân nhóm sàng lọc dinh dưỡng của phiếu nhận định ngoại trú (quyết định 141): số tháng từ tháng sinh đến tháng
/// lập phiếu <b>nhỏ hơn</b> số này là bệnh nhi, còn lại là người lớn. Mặc định 192 (16 năm). Thay đổi có hiệu lực ngay với phiếu
/// lập mới và phiếu nháp, không đổi phiếu đã hoàn tất; được ghi nhật ký như mọi cấu hình khác.
/// Số ngày kế thừa (quyết định 147): phiếu lần trước hoàn tất cách nay quá số ngày này thì không điền sẵn vào phiếu mới, trừ dị ứng "Có".
/// </summary>
public sealed class AssessmentSettingsService(ISystemSettingRepository settings, IUnitOfWork unitOfWork, IClock clock)
{
    public const int DefaultPediatricMonths = 192;

    /// <summary>Khoảng đặt được: 1 đến 21 tuổi, để gõ nhầm không xếp sai nhóm toàn bộ người bệnh.</summary>
    public const int MinPediatricMonths = 12;
    public const int MaxPediatricMonths = 252;

    public const int DefaultInheritanceDays = 365;

    /// <summary>0 là không kế thừa; tối đa 10 năm.</summary>
    public const int MaxInheritanceDays = 3650;

    /// <summary>Số tháng từ tháng sinh đến tháng của <paramref name="onDate"/>, tính theo tháng dương lịch, không xét ngày.</summary>
    public static int AgeInMonths(DateOnly dateOfBirth, DateOnly onDate) =>
        ((onDate.Year - dateOfBirth.Year) * 12) + onDate.Month - dateOfBirth.Month;

    /// <summary>
    /// Số tuổi ghi trên phiếu ("bệnh nhi &lt; … tuổi"): số tháng lớn nhất còn là bệnh nhi (<paramref name="pediatricMonths"/> − 1) chia
    /// 12 lấy phần nguyên rồi cộng 1. 192 tháng ghi 16 tuổi, đúng như bản giấy.
    /// </summary>
    public static int PediatricYears(int pediatricMonths) => ((pediatricMonths - 1) / 12) + 1;

    public async Task<int> GetPediatricMonthsAsync(CancellationToken cancellationToken) =>
        (await GetAsync(cancellationToken).ConfigureAwait(false)).PediatricMonths;

    public async Task<int> GetInheritanceDaysAsync(CancellationToken cancellationToken) =>
        (await GetAsync(cancellationToken).ConfigureAwait(false)).InheritanceDays;

    public async Task<AssessmentSettingsDto> GetAsync(CancellationToken cancellationToken)
    {
        var all = await settings.GetAllAsync(cancellationToken).ConfigureAwait(false);
        var months = all.FirstOrDefault(s => s.Key == SettingKeys.AssessmentPediatricMonths);
        var days = all.FirstOrDefault(s => s.Key == SettingKeys.AssessmentInheritanceDays);
        return new AssessmentSettingsDto(
            Parse(months, MinPediatricMonths, MaxPediatricMonths, DefaultPediatricMonths),
            Parse(days, 0, MaxInheritanceDays, DefaultInheritanceDays),
            new[] { months?.UpdatedAtUtc, days?.UpdatedAtUtc }.Max());
    }

    public async Task<Result<AssessmentSettingsDto>> UpdateAsync(UpdateAssessmentSettingsRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (request.PediatricMonths is not (>= MinPediatricMonths and <= MaxPediatricMonths))
        {
            return Error.ValidationField("pediatricMonths", $"Số tháng từ {MinPediatricMonths} đến {MaxPediatricMonths}.");
        }

        if (request.InheritanceDays is < 0 or > MaxInheritanceDays)
        {
            return Error.ValidationField("inheritanceDays", $"Số ngày từ 0 đến {MaxInheritanceDays}.");
        }

        var all = await settings.GetAllAsync(cancellationToken).ConfigureAwait(false);
        Set(SettingKeys.AssessmentPediatricMonths, request.PediatricMonths.Value);
        if (request.InheritanceDays is { } inheritanceDays)
        {
            Set(SettingKeys.AssessmentInheritanceDays, inheritanceDays);
        }

        await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return await GetAsync(cancellationToken).ConfigureAwait(false);

        void Set(string key, int number)
        {
            var value = number.ToString(CultureInfo.InvariantCulture);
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

    private static int Parse(SystemSetting? setting, int min, int max, int fallback) =>
        int.TryParse(setting?.Value, NumberStyles.None, CultureInfo.InvariantCulture, out var number) && number >= min && number <= max
            ? number
            : fallback;
}
