using System.Globalization;
using Consent.Application.Abstractions;
using Consent.Domain.Settings;
using Consent.Shared;

namespace Consent.Application.OutpatientAssessments;

/// <summary>Tham số phiếu nhận định ngoại trú ở màn hình Cấu hình hệ thống: số tháng tuổi phân nhóm, số ngày kế thừa phiếu lần trước, lần đổi gần nhất.</summary>
/// <param name="LateMinutes">Lập sau giờ tiếp nhận quá số phút này thì phải ghi lý do (quyết định 183); 0 là không áp dụng.</param>
/// <param name="BackfillDays">Lập bù được cho lượt cách nay tối đa số ngày này; 0 là không giới hạn.</param>
public sealed record AssessmentSettingsDto(
    int PediatricMonths, int InheritanceDays, DateTimeOffset? UpdatedAtUtc, int LateMinutes = 0, int BackfillDays = 0);

/// <param name="InheritanceDays">Bỏ trống thì giữ số đang đặt.</param>
/// <param name="LateMinutes">Bỏ trống thì giữ số đang đặt; <paramref name="BackfillDays"/> cũng vậy.</param>
public sealed record UpdateAssessmentSettingsRequest(
    int? PediatricMonths, int? InheritanceDays = null, int? LateMinutes = null, int? BackfillDays = null);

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

    /// <summary>30 ngày.</summary>
    public const int MaxLateMinutes = 43200;

    public const int MaxBackfillDays = 365;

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
        var late = all.FirstOrDefault(s => s.Key == SettingKeys.AssessmentLateMinutes);
        var backfill = all.FirstOrDefault(s => s.Key == SettingKeys.AssessmentBackfillDays);
        return new AssessmentSettingsDto(
            Parse(months, MinPediatricMonths, MaxPediatricMonths, DefaultPediatricMonths),
            Parse(days, 0, MaxInheritanceDays, DefaultInheritanceDays),
            new[] { months?.UpdatedAtUtc, days?.UpdatedAtUtc, late?.UpdatedAtUtc, backfill?.UpdatedAtUtc }.Max(),
            Parse(late, 0, MaxLateMinutes, 0),
            Parse(backfill, 0, MaxBackfillDays, 0));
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

        if (request.LateMinutes is < 0 or > MaxLateMinutes)
        {
            return Error.ValidationField("lateMinutes", $"Số phút từ 0 (không áp dụng) đến {MaxLateMinutes}.");
        }

        if (request.BackfillDays is < 0 or > MaxBackfillDays)
        {
            return Error.ValidationField("backfillDays", $"Số ngày từ 0 (không giới hạn) đến {MaxBackfillDays}.");
        }

        var all = await settings.GetAllAsync(cancellationToken).ConfigureAwait(false);
        Set(SettingKeys.AssessmentPediatricMonths, request.PediatricMonths.Value);
        if (request.InheritanceDays is { } inheritanceDays)
        {
            Set(SettingKeys.AssessmentInheritanceDays, inheritanceDays);
        }

        if (request.LateMinutes is { } lateMinutes)
        {
            Set(SettingKeys.AssessmentLateMinutes, lateMinutes);
        }

        if (request.BackfillDays is { } backfillDays)
        {
            Set(SettingKeys.AssessmentBackfillDays, backfillDays);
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
