using System.Globalization;
using Consent.Application.Abstractions;
using Consent.Application.ConsentForms;
using Consent.Domain.Settings;
using Consent.Shared;

namespace Consent.Application.Settings;

/// <param name="Code">Mã dịp đang diễn ra; <c>null</c> là giao diện thường.</param>
/// <param name="Years">Số năm, chỉ có với dịp kỷ niệm thành lập bệnh viện.</param>
public sealed record FestiveThemeDto(string? Code, int? Years = null);

/// <param name="Date">Ngày chính của lần đang hoặc sắp tới; <c>null</c> khi chưa đặt ngày thành lập.</param>
public sealed record FestiveOccasionDto(string Code, string Name, bool Enabled, int DaysBefore, int DaysAfter, DateOnly? Date, DateOnly? From, DateOnly? To);

public sealed record FestiveSettingsDto(bool Enabled, DateOnly? FoundingDate, IReadOnlyList<FestiveOccasionDto> Occasions, DateTimeOffset? UpdatedAtUtc);

public sealed record UpdateFestiveOccasionRequest(string? Code, bool Enabled, int? DaysBefore, int? DaysAfter);

public sealed record UpdateFestiveSettingsRequest(bool Enabled, DateOnly? FoundingDate, IReadOnlyList<UpdateFestiveOccasionRequest>? Occasions);

/// <summary>
/// Giao diện theo dịp lễ, kỷ niệm (quyết định 159) tại Cấu hình hệ thống. <b>Mặc định tắt.</b> Bật thì đến dịp phần mềm tự đổi, hết dịp
/// tự về như thường, theo ngày của bệnh viện (UTC+7). Hai dịp trùng ngày: kỷ niệm thành lập trước, rồi dịp ngắn ngày hơn.
/// </summary>
public sealed class FestiveThemeService(ISystemSettingRepository settings, IUnitOfWork unitOfWork, IClock clock)
{
    public const int MaxDays = 30;
    private const string None = "-";
    private const string DateFormat = "yyyy-MM-dd";
    private static readonly HashSet<string> Keys = [SettingKeys.FestiveEnabled, SettingKeys.FestiveOccasions, SettingKeys.FestiveFoundingDate];

    private DateOnly Today => DateOnly.FromDateTime(clock.UtcNow.ToOffset(ConsentFormService.VietnamOffset).DateTime);

    public async Task<FestiveThemeDto> GetCurrentAsync(CancellationToken cancellationToken)
    {
        var current = await GetAsync(cancellationToken).ConfigureAwait(false);
        if (!current.Enabled)
        {
            return new FestiveThemeDto(null);
        }

        var today = Today;
        var active = current.Occasions
            .Where(o => o.Enabled && o.From <= today && today <= o.To)
            .OrderBy(o => o.Code == FestiveCalendar.Founding ? 0 : 1)
            .ThenBy(o => o.DaysBefore + o.DaysAfter)
            .FirstOrDefault();
        return active is null
            ? new FestiveThemeDto(null)
            : new FestiveThemeDto(active.Code, active.Code == FestiveCalendar.Founding ? active.Date!.Value.Year - current.FoundingDate!.Value.Year : null);
    }

    public async Task<FestiveSettingsDto> GetAsync(CancellationToken cancellationToken)
    {
        var all = (await settings.GetAllAsync(cancellationToken).ConfigureAwait(false))
            .Where(s => Keys.Contains(s.Key))
            .ToDictionary(s => s.Key, StringComparer.Ordinal);
        var founded = DateOnly.TryParseExact(all.GetValueOrDefault(SettingKeys.FestiveFoundingDate)?.Value, DateFormat, CultureInfo.InvariantCulture, DateTimeStyles.None, out var date)
            ? date
            : (DateOnly?)null;
        var saved = Parse(all.GetValueOrDefault(SettingKeys.FestiveOccasions)?.Value);
        var today = Today;
        return new FestiveSettingsDto(
            all.GetValueOrDefault(SettingKeys.FestiveEnabled)?.Value == "true",
            founded,
            [.. FestiveCalendar.Occasions.Select(o => Describe(o, saved.GetValueOrDefault(o.Code, (true, o.DaysBefore, o.DaysAfter)), founded, today))],
            all.Count == 0 ? null : all.Values.Max(s => s.UpdatedAtUtc));
    }

    public async Task<Result<FestiveSettingsDto>> UpdateAsync(UpdateFestiveSettingsRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (request.FoundingDate is { } founded && (founded.Year < 1800 || founded > Today))
        {
            return Error.ValidationField("foundingDate", "Ngày thành lập không hợp lệ.");
        }

        var occasions = request.Occasions ?? [];
        if (occasions.Any(o => o is null || FestiveCalendar.Occasions.All(known => known.Code != o.Code))
            || occasions.DistinctBy(o => o.Code).Count() != occasions.Count)
        {
            return Error.ValidationField("occasions", "Danh sách dịp lễ không hợp lệ.");
        }

        if (occasions.Any(o => o.DaysBefore is not (>= 0 and <= MaxDays) || o.DaysAfter is not (>= 0 and <= MaxDays)))
        {
            return Error.ValidationField("occasions", $"Số ngày trước, số ngày sau từ 0 đến {MaxDays}.");
        }

        var existing = (await settings.GetAllAsync(cancellationToken).ConfigureAwait(false)).ToDictionary(s => s.Key, StringComparer.Ordinal);
        Set(SettingKeys.FestiveEnabled, request.Enabled ? "true" : "false");
        Set(SettingKeys.FestiveFoundingDate, request.FoundingDate?.ToString(DateFormat, CultureInfo.InvariantCulture) ?? None);
        if (occasions.Count > 0)
        {
            Set(SettingKeys.FestiveOccasions, string.Join(',', occasions.Select(o => string.Create(CultureInfo.InvariantCulture, $"{o.Code}:{(o.Enabled ? 1 : 0)}:{o.DaysBefore}:{o.DaysAfter}"))));
        }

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

    /// <summary>Lần đang diễn ra hoặc sắp tới: xét cả năm trước, năm sau vì khoảng ngày có thể qua năm mới.</summary>
    private static FestiveOccasionDto Describe(FestiveOccasion occasion, (bool Enabled, int Before, int After) saved, DateOnly? founded, DateOnly today)
    {
        var next = new[] { today.Year - 1, today.Year, today.Year + 1 }
            .Select(year => FestiveCalendar.DateIn(occasion.Code, year, founded))
            .FirstOrDefault(date => date is { } d && d.AddDays(saved.After) >= today);
        return new FestiveOccasionDto(occasion.Code, occasion.Name, saved.Enabled, saved.Before, saved.After, next, next?.AddDays(-saved.Before), next?.AddDays(saved.After));
    }

    private static Dictionary<string, (bool Enabled, int Before, int After)> Parse(string? value)
    {
        var result = new Dictionary<string, (bool, int, int)>(StringComparer.Ordinal);
        foreach (var item in (value ?? string.Empty).Split(',', StringSplitOptions.RemoveEmptyEntries))
        {
            if (item.Split(':') is [var code, var on, var before, var after]
                && int.TryParse(before, NumberStyles.None, CultureInfo.InvariantCulture, out var b) && b <= MaxDays
                && int.TryParse(after, NumberStyles.None, CultureInfo.InvariantCulture, out var a) && a <= MaxDays)
            {
                result[code] = (on == "1", b, a);
            }
        }

        return result;
    }
}
