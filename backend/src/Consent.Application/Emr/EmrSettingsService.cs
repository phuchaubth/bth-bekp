using System.Globalization;
using Consent.Application.Abstractions;
using Consent.Application.ConsentForms;
using Consent.Domain.Emr;
using Consent.Domain.Settings;
using Consent.Shared;

namespace Consent.Application.Emr;

/// <summary>Tham số của việc tự gửi phiếu ký xong lên HIS (quyết định 206).</summary>
/// <param name="Since">Ngày bắt đầu đã chọn; <c>null</c> khi chưa bật lần nào.</param>
/// <param name="StartsAtUtc">
/// Chỉ tự gửi phiếu ký hoàn tất từ lúc này: đầu ngày bắt đầu hoặc lúc bật công tắc, lấy mốc muộn hơn. Phiếu ký trước đó có thể đã được tải lên HIS
/// bằng tay nên phải có người chọn gửi. <c>null</c> khi đang tắt.
/// </param>
/// <param name="WaitMinutes">Ký xong bao nhiêu phút thì gửi.</param>
/// <param name="AlertTo">Người nhận báo lỗi.</param>
public sealed record EmrAutoSettings(
    bool Enabled, DateOnly? Since, DateTimeOffset? StartsAtUtc, int WaitMinutes, IReadOnlyList<Guid> AlertTo)
{
    /// <summary>Ký quá lâu mà vẫn chưa lên HIS (chẳng hạn người ký không bao giờ liên kết tài khoản) thì thôi tự gửi, phải có người xem.</summary>
    public static readonly TimeSpan MaxAge = TimeSpan.FromDays(30);

    /// <summary>Tự gửi phiếu ký từ lúc này; <c>null</c> khi không tự gửi.</summary>
    internal DateTimeOffset? EarliestSigning(DateTimeOffset nowUtc) =>
        StartsAtUtc is { } start ? start > nowUtc - MaxAge ? start : nowUtc - MaxAge : null;

    /// <summary>
    /// Phiếu thuộc diện tự gửi. Phiếu vào bệnh án nội trú thì không: người bệnh có thể nhập viện nhiều lần sau khi ký, phải có người biết là
    /// thuộc đợt nào.
    /// </summary>
    internal bool Covers(EmrFilingPlace? place, DateTimeOffset signedAtUtc, DateTimeOffset nowUtc) =>
        place is { FolderInpatient: false } && EarliestSigning(nowUtc) is { } earliest && signedAtUtc >= earliest;
}

/// <param name="Target">HIS máy chủ đang nối tới; <c>null</c> khi phòng CNTT chưa cấu hình trên máy chủ.</param>
/// <param name="Auto">Việc tự gửi; chỉ chạy khi <paramref name="Enabled"/>.</param>
/// <param name="People">Những người chọn được để nhận báo lỗi.</param>
/// <param name="Simulation">Tình huống HIS giả lập đang diễn; <c>null</c> khi nối HIS thật.</param>
public sealed record EmrSettingsDto(
    EmrTarget? Target,
    bool Enabled,
    DateTimeOffset? UpdatedAtUtc,
    EmrAutoSettings Auto,
    IReadOnlyList<EmrPersonDto> People,
    EmrSimulation? Simulation);

public sealed record UpdateEmrAutoSettingsRequest(bool Enabled, DateOnly? Since, int? WaitMinutes, IReadOnlyList<Guid>? AlertTo);

/// <param name="Enabled">Không gửi thì giữ nguyên công tắc chính.</param>
/// <param name="Auto">Không gửi thì giữ nguyên phần tự gửi (tắt <paramref name="Enabled"/> thì phần tự gửi luôn tắt theo).</param>
/// <param name="UpdatedAtUtc">Lần đổi cuối mà trang đang hiện; khác với máy chủ thì không lưu gì. Không gửi thì không kiểm tra.</param>
public sealed record UpdateEmrSettingsRequest(
    bool? Enabled = null, UpdateEmrAutoSettingsRequest? Auto = null, DateTimeOffset? UpdatedAtUtc = null);

public sealed record SetEmrSimulationRequest(EmrSimulation Simulation);

/// <summary>
/// Công tắc đẩy PDF phiếu đã ký lên HIS (quyết định 196) và tham số tự gửi (quyết định 206) tại Cấu hình hệ thống. <b>Mặc định tắt</b>; chỉ bật
/// được khi máy chủ đã cấu hình HIS. Tắt là ngừng gửi ngay, việc ký phiếu không ảnh hưởng, bản đã có trên HIS giữ nguyên. Thay đổi được ghi
/// nhật ký.
/// </summary>
public sealed class EmrSettingsService(
    ISystemSettingRepository settings, IEmrGateway gateway, EmrContacts contacts, EmrQueueState queue, IUnitOfWork unitOfWork, IClock clock)
{
    public const int DefaultWaitMinutes = 15;
    public const int MaxWaitMinutes = 1440;

    /// <summary>Số người nhận báo lỗi tối đa.</summary>
    public const int MaxAlertTo = 10;

    /// <summary>Ngày bắt đầu xa nhất tính từ hôm nay: gõ nhầm năm thì báo lỗi, không im lặng chờ nhiều năm.</summary>
    public const int MaxDaysAhead = 60;

    private const string On = "true";
    private const string Off = "false";
    private const string NoOne = "-";
    private const string DateFormat = "yyyy-MM-dd";

    internal static readonly Error NotConfigured = Error.BusinessRule(
        "emr.not_configured", "Máy chủ chưa cấu hình kết nối để đẩy PDF lên HIS. Liên hệ Phòng CNTT.");

    private static readonly Error MainSwitchOff = Error.BusinessRule(
        "emr.disabled", "Việc đẩy PDF lên HIS đang tắt. Bật lại rồi mới lưu được phần tự gửi.");

    private static readonly Error ChangedMeanwhile = Error.Conflict(
        "emr.settings_changed", "Cấu hình vừa được người khác đổi: xem lại giá trị mới rồi lưu.");

    private static readonly Error NotSimulated = Error.BusinessRule("emr.not_simulated", "Máy chủ không nối HIS giả lập.");

    /// <summary>Gửi được: máy chủ đã cấu hình và công tắc đang bật.</summary>
    public async Task<bool> IsActiveAsync(CancellationToken cancellationToken) =>
        gateway.Target is not null && IsOn(await LoadAllAsync(cancellationToken).ConfigureAwait(false), SettingKeys.EmrSendEnabled);

    /// <summary>Tham số tự gửi đang có hiệu lực; <c>null</c> khi không tự gửi (chưa cấu hình HIS, một trong hai công tắc đang tắt).</summary>
    public async Task<EmrAutoSettings?> ActiveAutoAsync(CancellationToken cancellationToken)
    {
        if (gateway.Target is null)
        {
            return null;
        }

        var all = await LoadAllAsync(cancellationToken).ConfigureAwait(false);
        return IsOn(all, SettingKeys.EmrSendEnabled) && AutoOf(all) is { StartsAtUtc: not null } auto ? auto : null;
    }

    public async Task<EmrSettingsDto> GetAsync(CancellationToken cancellationToken)
    {
        var all = await LoadAllAsync(cancellationToken).ConfigureAwait(false);
        var auto = AutoOf(all);
        var people = await contacts.ListAsync(cancellationToken).ConfigureAwait(false);
        return new EmrSettingsDto(
            gateway.Target,
            IsOn(all, SettingKeys.EmrSendEnabled),
            UpdatedAt(all),
            auto with { AlertTo = Eligible(auto, people) },
            people,
            (gateway as IEmrSimulator)?.Simulation);
    }

    public async Task<Result<EmrSettingsDto>> UpdateAsync(UpdateEmrSettingsRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (request.Enabled == true && gateway.Target is null)
        {
            return NotConfigured;
        }

        var all = await LoadAllAsync(cancellationToken).ConfigureAwait(false);
        if (request.Enabled is null && !IsOn(all, SettingKeys.EmrSendEnabled))
        {
            // Trang mở từ trước, trong lúc đó có người vừa tắt: lưu tham số không được bật lại việc họ vừa tắt.
            return MainSwitchOff;
        }

        if (request.UpdatedAtUtc is { } seen && seen != UpdatedAt(all))
        {
            // Cũng vậy với phần tự gửi: có người vừa tắt thì lưu số phút chờ từ trang cũ không được bật lại.
            return ChangedMeanwhile;
        }

        var mainSwitch = request.Enabled ?? true;
        if (request.Auto is { } auto)
        {
            var enabled = mainSwitch && auto.Enabled;
            if (await CheckAsync(auto, enabled, AutoOf(all), cancellationToken).ConfigureAwait(false) is { } error)
            {
                return error;
            }

            Set(SettingKeys.EmrAutoEnabled, enabled && gateway.Target is { } target ? target.ToString() : Off, unset: Off);
            Set(SettingKeys.EmrAutoWaitMinutes, auto.WaitMinutes!.Value.ToString(CultureInfo.InvariantCulture), unset: null);
            Set(SettingKeys.EmrAlertTo, auto.AlertTo is { Count: > 0 } ids ? string.Join(',', ids.Distinct().Select(id => id.ToString("N"))) : NoOne, unset: NoOne);
            if (auto.Since is { } since)
            {
                Set(SettingKeys.EmrAutoSince, since.ToString(DateFormat, CultureInfo.InvariantCulture), unset: null);
            }
        }
        else if (!mainSwitch)
        {
            // Bật lại công tắc chính (chẳng hạn chỉ để gửi tay) không được làm việc tự gửi chạy theo.
            Set(SettingKeys.EmrAutoEnabled, Off, unset: Off);
        }

        // Giữ dòng cấu hình khi tắt (không xóa) để nhật ký có giá trị cũ/mới.
        Set(SettingKeys.EmrSendEnabled, mainSwitch ? On : Off, unset: Off);
        await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);

        // Tắt, bật lại sau khi sửa trên HIS thì thử lại ngay, không nhắc lại lần dừng cũ.
        queue.Resume();
        return await GetAsync(cancellationToken).ConfigureAwait(false);

        void Set(string key, string value, string? unset) => Store(all, key, value, unset);
    }

    /// <summary>Chọn tình huống để diễn thử với HIS giả lập; khởi động lại máy chủ thì về bình thường.</summary>
    public async Task<Result<EmrSettingsDto>> SimulateAsync(SetEmrSimulationRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (gateway is not IEmrSimulator simulator)
        {
            return NotSimulated;
        }

        simulator.Simulation = request.Simulation;
        return await GetAsync(cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Người nhận báo lỗi đã chọn mà còn đủ quyền; trống thì chỉ hiện trên trang Đẩy lên HIS và Tổng quan.</summary>
    internal async Task<IReadOnlyList<Guid>> AlertRecipientsAsync(CancellationToken cancellationToken) => Eligible(
        AutoOf(await LoadAllAsync(cancellationToken).ConfigureAwait(false)), await contacts.ListAsync(cancellationToken).ConfigureAwait(false));

    /// <summary>Lần gần nhất báo người phụ trách; <c>null</c> khi chưa báo lần nào.</summary>
    internal async Task<DateTimeOffset?> LastNoticeAsync(CancellationToken cancellationToken) =>
        (await LoadAllAsync(cancellationToken).ConfigureAwait(false)).TryGetValue(SettingKeys.EmrNoticeAtUtc, out var mark)
            && DateTimeOffset.TryParse(mark.Value, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var at)
                ? at
                : null;

    internal async Task RecordNoticeAsync(CancellationToken cancellationToken) => Store(
        await LoadAllAsync(cancellationToken).ConfigureAwait(false),
        SettingKeys.EmrNoticeAtUtc,
        clock.UtcNow.ToString("O", CultureInfo.InvariantCulture),
        unset: null);

    private async Task<Error?> CheckAsync(
        UpdateEmrAutoSettingsRequest auto, bool enabled, EmrAutoSettings current, CancellationToken cancellationToken)
    {
        if (auto.WaitMinutes is not (>= 1 and <= MaxWaitMinutes))
        {
            return Error.ValidationField("auto.waitMinutes", $"Số phút chờ từ 1 đến {MaxWaitMinutes}.");
        }

        if (enabled)
        {
            // Đang tự gửi thì giữ được ngày đã chọn; còn lại chỉ bắt đầu từ hôm nay trở đi.
            var today = VietnamDay(clock.UtcNow);
            var earliest = current is { StartsAtUtc: { } starts } && VietnamDay(starts) < today ? VietnamDay(starts) : today;
            if (current is { StartsAtUtc: not null, Since: { } kept } && kept < earliest)
            {
                earliest = kept;
            }

            if (auto.Since is not { } chosen || chosen < earliest || chosen > today.AddDays(MaxDaysAhead))
            {
                return Error.ValidationField(
                    "auto.since",
                    string.Create(CultureInfo.InvariantCulture, $"Chọn ngày bắt đầu từ {earliest:dd/MM/yyyy} đến {today.AddDays(MaxDaysAhead):dd/MM/yyyy}."));
            }

            if (auto.AlertTo is not { Count: > 0 })
            {
                return Error.ValidationField("auto.alertTo", "Chọn ít nhất một người nhận báo lỗi trước khi bật tự gửi.");
            }
        }

        if (auto.AlertTo is { Count: > 0 } alertTo)
        {
            var people = await contacts.ListAsync(cancellationToken).ConfigureAwait(false);
            if (alertTo.Distinct().Count() > MaxAlertTo || alertTo.Any(id => people.All(p => p.Id != id)))
            {
                return Error.ValidationField("auto.alertTo", $"Chọn tối đa {MaxAlertTo} người trong danh sách.");
            }
        }

        return null;
    }

    private static DateTimeOffset? UpdatedAt(Dictionary<string, SystemSetting> all) =>
        new[] { SettingKeys.EmrSendEnabled, SettingKeys.EmrAutoEnabled, SettingKeys.EmrAutoSince, SettingKeys.EmrAutoWaitMinutes, SettingKeys.EmrAlertTo }
            .Max(key => all.GetValueOrDefault(key)?.UpdatedAtUtc);

    private EmrAutoSettings AutoOf(Dictionary<string, SystemSetting> all)
    {
        // Bật với HIS giả lập để diễn thử rồi máy chủ chuyển sang HIS khác: phải gửi tay thử với HIS mới trước, rồi có người bật lại.
        var enabled = gateway.Target is { } target && all.GetValueOrDefault(SettingKeys.EmrAutoEnabled)?.Value == target.ToString();
        DateOnly? since = DateOnly.TryParseExact(
            all.GetValueOrDefault(SettingKeys.EmrAutoSince)?.Value, DateFormat, CultureInfo.InvariantCulture, DateTimeStyles.None, out var date)
            ? date
            : null;
        DateTimeOffset? startsAt = null;
        if (enabled)
        {
            var turnedOn = all[SettingKeys.EmrAutoEnabled].UpdatedAtUtc;
            startsAt = since is { } day && StartOfDayUtc(day) is var start && start > turnedOn ? start : turnedOn;
        }

        return new EmrAutoSettings(
            enabled,
            since,
            startsAt,
            int.TryParse(all.GetValueOrDefault(SettingKeys.EmrAutoWaitMinutes)?.Value, NumberStyles.None, CultureInfo.InvariantCulture, out var minutes)
                && minutes is >= 1 and <= MaxWaitMinutes ? minutes : DefaultWaitMinutes,
            [.. (all.GetValueOrDefault(SettingKeys.EmrAlertTo)?.Value ?? string.Empty)
                .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                .Select(text => Guid.TryParse(text, out var id) ? id : Guid.Empty)
                .Where(id => id != Guid.Empty)]);
    }

    private static IReadOnlyList<Guid> Eligible(EmrAutoSettings auto, IReadOnlyList<EmrPersonDto> people) =>
        [.. auto.AlertTo.Where(id => people.Any(p => p.Id == id))];

    /// <param name="unset">Giá trị coi như chưa đặt: chưa có dòng cấu hình thì không cần thêm.</param>
    private void Store(Dictionary<string, SystemSetting> all, string key, string value, string? unset)
    {
        if (all.TryGetValue(key, out var existing))
        {
            if (existing.Value != value)
            {
                existing.Update(value, clock.UtcNow);
            }
        }
        else if (value != unset)
        {
            settings.Add(SystemSetting.Create(key, value, clock.UtcNow));
        }
    }

    internal static DateOnly VietnamDay(DateTimeOffset at) => DateOnly.FromDateTime(at.ToOffset(ConsentFormService.VietnamOffset).DateTime);

    internal static DateTimeOffset StartOfDayUtc(DateOnly day) =>
        new DateTimeOffset(day.ToDateTime(TimeOnly.MinValue), ConsentFormService.VietnamOffset).ToUniversalTime();

    private static bool IsOn(Dictionary<string, SystemSetting> all, string key) =>
        string.Equals(all.GetValueOrDefault(key)?.Value, On, StringComparison.OrdinalIgnoreCase);

    private async Task<Dictionary<string, SystemSetting>> LoadAllAsync(CancellationToken cancellationToken) =>
        (await settings.GetAllAsync(cancellationToken).ConfigureAwait(false)).ToDictionary(s => s.Key, StringComparer.Ordinal);
}
