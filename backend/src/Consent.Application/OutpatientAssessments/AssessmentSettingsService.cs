using System.Globalization;
using Consent.Application.Abstractions;
using Consent.Domain.Settings;
using Consent.Shared;

namespace Consent.Application.OutpatientAssessments;

/// <summary>Tham số phiếu nhận định ngoại trú ở màn hình Cấu hình hệ thống: số tháng tuổi phân nhóm, lần đổi gần nhất.</summary>
public sealed record AssessmentSettingsDto(int PediatricMonths, DateTimeOffset? UpdatedAtUtc);

public sealed record UpdateAssessmentSettingsRequest(int? PediatricMonths);

/// <summary>
/// Số tháng tuổi phân nhóm sàng lọc dinh dưỡng của phiếu nhận định ngoại trú (quyết định 141): số tháng từ tháng sinh đến tháng
/// lập phiếu <b>nhỏ hơn</b> số này là bệnh nhi, còn lại là người lớn. Mặc định 192 (16 năm). Thay đổi có hiệu lực ngay với phiếu
/// lập mới và phiếu nháp, không đổi phiếu đã hoàn tất; được ghi nhật ký như mọi cấu hình khác.
/// </summary>
public sealed class AssessmentSettingsService(ISystemSettingRepository settings, IUnitOfWork unitOfWork, IClock clock)
{
    public const int DefaultPediatricMonths = 192;

    /// <summary>Khoảng đặt được: 1 đến 21 tuổi, để gõ nhầm không xếp sai nhóm toàn bộ người bệnh.</summary>
    public const int MinPediatricMonths = 12;
    public const int MaxPediatricMonths = 252;

    /// <summary>Số tháng từ tháng sinh đến tháng của <paramref name="onDate"/>, tính theo tháng dương lịch, không xét ngày.</summary>
    public static int AgeInMonths(DateOnly dateOfBirth, DateOnly onDate) =>
        ((onDate.Year - dateOfBirth.Year) * 12) + onDate.Month - dateOfBirth.Month;

    /// <summary>
    /// Số tuổi ghi trên phiếu ("bệnh nhi &lt; … tuổi"): số tháng lớn nhất còn là bệnh nhi (<paramref name="pediatricMonths"/> − 1) chia
    /// 12 lấy phần nguyên rồi cộng 1. 192 tháng ghi 16 tuổi, đúng như bản giấy.
    /// </summary>
    public static int PediatricYears(int pediatricMonths) => ((pediatricMonths - 1) / 12) + 1;

    public async Task<int> GetPediatricMonthsAsync(CancellationToken cancellationToken) =>
        Parse(await FindAsync(cancellationToken).ConfigureAwait(false));

    public async Task<AssessmentSettingsDto> GetAsync(CancellationToken cancellationToken)
    {
        var setting = await FindAsync(cancellationToken).ConfigureAwait(false);
        return new AssessmentSettingsDto(Parse(setting), setting?.UpdatedAtUtc);
    }

    public async Task<Result<AssessmentSettingsDto>> UpdateAsync(UpdateAssessmentSettingsRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (request.PediatricMonths is not (>= MinPediatricMonths and <= MaxPediatricMonths))
        {
            return Error.ValidationField("pediatricMonths", $"Số tháng từ {MinPediatricMonths} đến {MaxPediatricMonths}.");
        }

        var value = request.PediatricMonths.Value.ToString(CultureInfo.InvariantCulture);
        var existing = await FindAsync(cancellationToken).ConfigureAwait(false);
        if (existing is null)
        {
            settings.Add(SystemSetting.Create(SettingKeys.AssessmentPediatricMonths, value, clock.UtcNow));
        }
        else if (existing.Value != value)
        {
            existing.Update(value, clock.UtcNow);
        }

        await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return await GetAsync(cancellationToken).ConfigureAwait(false);
    }

    private static int Parse(SystemSetting? setting) =>
        int.TryParse(setting?.Value, NumberStyles.None, CultureInfo.InvariantCulture, out var months)
        && months is >= MinPediatricMonths and <= MaxPediatricMonths
            ? months
            : DefaultPediatricMonths;

    private async Task<SystemSetting?> FindAsync(CancellationToken cancellationToken) =>
        (await settings.GetAllAsync(cancellationToken).ConfigureAwait(false)).FirstOrDefault(s => s.Key == SettingKeys.AssessmentPediatricMonths);
}
