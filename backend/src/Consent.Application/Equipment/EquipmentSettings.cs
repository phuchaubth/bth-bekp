using System.Globalization;
using System.Text.Json;
using Consent.Application.Abstractions;
using Consent.Domain.Auditing;
using Consent.Domain.Authorization;
using Consent.Domain.Equipment;
using Consent.Domain.Settings;
using Consent.Shared;

namespace Consent.Application.Equipment;

/// <summary>
/// Tham số phân hệ trang thiết bị (quyết định 70, 74), phòng quản lý thiết bị chỉnh khi vận hành, không gán cứng trong mã (như ứng
/// dụng Quản lý trang thiết bị CNTT).
/// </summary>
/// <param name="AssetCodePattern">Mẫu mã tài sản tự sinh (<see cref="AssetCodeFormat"/>).</param>
/// <param name="AutoAssetCode">Để trống mã khi lập hồ sơ thì tự sinh theo mẫu; tắt thì bắt buộc nhập mã.</param>
/// <param name="WarrantyWarnDays">Báo sắp hết bảo hành trước bấy nhiêu ngày; 0 là không báo.</param>
/// <param name="SlaEmergencyHours">Hạn xử lý phiếu sửa chữa mức Khẩn cấp (giờ, QĐ-04).</param>
/// <param name="SlaHighHours">Hạn xử lý mức Cao (giờ).</param>
/// <param name="SlaMediumHours">Hạn xử lý mức Trung bình (giờ).</param>
/// <param name="SlaLowHours">Hạn xử lý mức Thấp (giờ).</param>
/// <param name="SlaCriticalFactor">Hệ số rút ngắn hạn cho khoa trọng yếu (0,5 là một nửa thời gian).</param>
/// <param name="SlaCritical24h">Khoa trọng yếu tính hạn 24/7 (cả đêm, ngày nghỉ); khoa khác luôn theo giờ hành chính.</param>
/// <param name="WorkdayStart">Giờ hành chính bắt đầu (HH:mm).</param>
/// <param name="WorkdayEnd">Giờ hành chính kết thúc (HH:mm).</param>
/// <param name="WorkDays">Các thứ làm việc, cách nhau dấu phẩy: 1 là thứ Hai … 6 là thứ Bảy, 7 là Chủ nhật.</param>
/// <param name="PauseSlaOnWait">Dừng đồng hồ SLA khi chờ linh kiện, gửi hãng.</param>
/// <param name="AutoAcceptDays">Phiếu hoàn thành quá bấy nhiêu ngày mà khoa không phản hồi thì tự nghiệm thu; 0 là tắt.</param>
/// <param name="TransferDirectorThreshold">Phiếu điều chuyển có tổng nguyên giá từ mức này (đồng) phải thêm cấp lãnh đạo duyệt (QĐ-02).</param>
/// <param name="InspectionWarnDays">
/// Nhắc kiểm định, hiệu chuẩn, kiểm xạ, bảo hiểm trước hạn bấy nhiêu ngày (quyết định 74): lịch có hạn trong bấy nhiêu ngày tới là gần
/// hạn; 0 là chỉ nhắc từ ngày đến hạn.
/// </param>
/// <param name="InspectionDueDays">
/// Báo đến hạn trước bấy nhiêu ngày (quyết định 82): lịch có hạn trong bấy nhiêu ngày tới (kể cả hôm nay) là đến hạn, mức nhắc cao hơn
/// gần hạn; không lớn hơn <paramref name="InspectionWarnDays"/>; 0 là chỉ ngày hết hạn.
/// </param>
public sealed record EquipmentSettings(
    string AssetCodePattern,
    bool AutoAssetCode,
    int WarrantyWarnDays,
    decimal SlaEmergencyHours,
    decimal SlaHighHours,
    decimal SlaMediumHours,
    decimal SlaLowHours,
    decimal SlaCriticalFactor,
    bool SlaCritical24h,
    string WorkdayStart,
    string WorkdayEnd,
    string WorkDays,
    bool PauseSlaOnWait,
    int AutoAcceptDays,
    decimal TransferDirectorThreshold,
    int InspectionWarnDays = EquipmentSettings.DefaultInspectionWarnDays,
    int InspectionDueDays = EquipmentSettings.DefaultInspectionDueDays)
{
    public const int DefaultInspectionWarnDays = 30;

    public const int DefaultInspectionDueDays = 7;

    public const string KeyPrefix = SettingKeys.EquipmentPrefix;

    public static EquipmentSettings Default { get; } = new(
        AssetCodeFormat.DefaultPattern,
        AutoAssetCode: true,
        WarrantyWarnDays: 60,
        SlaEmergencyHours: 2,
        SlaHighHours: 8,
        SlaMediumHours: 24,
        SlaLowHours: 72,
        SlaCriticalFactor: 0.5m,
        SlaCritical24h: true,
        WorkdayStart: "07:00",
        WorkdayEnd: "17:00",
        WorkDays: "1,2,3,4,5,6",
        PauseSlaOnWait: true,
        AutoAcceptDays: 3,
        TransferDirectorThreshold: 30_000_000m,
        InspectionWarnDays: DefaultInspectionWarnDays,
        InspectionDueDays: DefaultInspectionDueDays);

    /// <summary>Giới hạn của từng tham số số nguyên (tên khóa, nhỏ nhất, lớn nhất, tên hiển thị).</summary>
    internal static IReadOnlyList<(string Key, int Min, int Max, string Name)> Ranges { get; } =
    [
        (nameof(WarrantyWarnDays), 0, 365, "Báo sắp hết bảo hành trước"),
        (nameof(AutoAcceptDays), 0, 30, "Tự nghiệm thu sau"),
        (nameof(InspectionWarnDays), 0, 365, "Nhắc kiểm định trước"),
        (nameof(InspectionDueDays), 0, 365, "Báo đến hạn trước"),
    ];

    /// <summary>Giới hạn của từng tham số số thập phân.</summary>
    internal static IReadOnlyList<(string Key, decimal Min, decimal Max, string Name)> DecimalRanges { get; } =
    [
        (nameof(SlaEmergencyHours), 0.25m, 720m, "Hạn xử lý mức Khẩn cấp"),
        (nameof(SlaHighHours), 0.25m, 720m, "Hạn xử lý mức Cao"),
        (nameof(SlaMediumHours), 0.25m, 720m, "Hạn xử lý mức Trung bình"),
        (nameof(SlaLowHours), 0.25m, 2160m, "Hạn xử lý mức Thấp"),
        (nameof(SlaCriticalFactor), 0.1m, 1m, "Hệ số khoa trọng yếu"),
        (nameof(TransferDirectorThreshold), 0m, Asset.MaxCost, "Ngưỡng cần lãnh đạo duyệt điều chuyển"),
    ];

    /// <summary>Đọc từ cấu hình hệ thống; khóa thiếu hoặc sai dạng thì dùng mặc định (không chặn làm việc).</summary>
    public static EquipmentSettings Read(IEnumerable<SystemSetting> stored)
    {
        var values = stored
            .Where(s => s.Key.StartsWith(KeyPrefix, StringComparison.Ordinal))
            .ToDictionary(s => s.Key[KeyPrefix.Length..], s => s.Value, StringComparer.Ordinal);
        var d = Default;
        int Int(string key, int fallback)
        {
            var range = Ranges.First(r => r.Key == key);
            return values.TryGetValue(key, out var raw)
                && int.TryParse(raw, NumberStyles.Integer, CultureInfo.InvariantCulture, out var value)
                && value >= range.Min && value <= range.Max
                ? value
                : fallback;
        }

        decimal Dec(string key, decimal fallback)
        {
            var range = DecimalRanges.First(r => r.Key == key);
            return values.TryGetValue(key, out var raw)
                && decimal.TryParse(raw, NumberStyles.Number, CultureInfo.InvariantCulture, out var value)
                && value >= range.Min && value <= range.Max
                ? value
                : fallback;
        }

        bool Bool(string key, bool fallback) =>
            values.TryGetValue(key, out var raw) && bool.TryParse(raw, out var value) ? value : fallback;

        string Text(string key, string fallback, Func<string, bool> valid) =>
            values.TryGetValue(key, out var raw) && valid(raw) ? raw : fallback;

        var pattern = Text(nameof(AssetCodePattern), d.AssetCodePattern, p => AssetCodeFormat.Validate(p) is null);

        // Mức đến hạn nằm trong mức gần hạn: số ngày nhắc trước đặt từ trước quyết định 82 nhỏ hơn 7 thì báo đến hạn theo số đó.
        var warnDays = Int(nameof(InspectionWarnDays), d.InspectionWarnDays);
        var start = Text(nameof(WorkdayStart), d.WorkdayStart, t => ParseTime(t) is not null);
        var end = Text(nameof(WorkdayEnd), d.WorkdayEnd, t => ParseTime(t) is not null);
        if (ParseTime(end) <= ParseTime(start))
        {
            (start, end) = (d.WorkdayStart, d.WorkdayEnd);
        }

        return new EquipmentSettings(
            pattern,
            Bool(nameof(AutoAssetCode), d.AutoAssetCode),
            Int(nameof(WarrantyWarnDays), d.WarrantyWarnDays),
            Dec(nameof(SlaEmergencyHours), d.SlaEmergencyHours),
            Dec(nameof(SlaHighHours), d.SlaHighHours),
            Dec(nameof(SlaMediumHours), d.SlaMediumHours),
            Dec(nameof(SlaLowHours), d.SlaLowHours),
            Dec(nameof(SlaCriticalFactor), d.SlaCriticalFactor),
            Bool(nameof(SlaCritical24h), d.SlaCritical24h),
            start,
            end,
            Text(nameof(WorkDays), d.WorkDays, w => ParseWorkDays(w) is not null),
            Bool(nameof(PauseSlaOnWait), d.PauseSlaOnWait),
            Int(nameof(AutoAcceptDays), d.AutoAcceptDays),
            Dec(nameof(TransferDirectorThreshold), d.TransferDirectorThreshold),
            warnDays,
            Math.Min(Int(nameof(InspectionDueDays), d.InspectionDueDays), warnDays));
    }

    /// <summary>Số giờ xử lý theo mức ưu tiên (tính hạn phiếu sửa chữa).</summary>
    public SlaHours ToSlaHours() =>
        new(SlaEmergencyHours, SlaHighHours, SlaMediumHours, SlaLowHours, SlaCriticalFactor, SlaCritical24h);

    /// <summary>Lịch làm việc tính hạn: giờ hành chính, thứ làm việc, ngày nghỉ lễ, theo giờ bệnh viện.</summary>
    public SlaCalendar ToCalendar(IEnumerable<DateOnly> holidays, TimeSpan localOffset) =>
        new(
            ParseTime(WorkdayStart) ?? new TimeOnly(7, 0),
            ParseTime(WorkdayEnd) ?? new TimeOnly(17, 0),
            ParseWorkDays(WorkDays) ?? new HashSet<DayOfWeek>(),
            holidays.ToHashSet(),
            localOffset);

    /// <summary>Giá trị lưu vào cấu hình hệ thống, theo tên khóa (không có tiền tố).</summary>
    internal IReadOnlyDictionary<string, string> ToValues() => new Dictionary<string, string>(StringComparer.Ordinal)
    {
        [nameof(AssetCodePattern)] = AssetCodePattern,
        [nameof(AutoAssetCode)] = AutoAssetCode ? "true" : "false",
        [nameof(WarrantyWarnDays)] = WarrantyWarnDays.ToString(CultureInfo.InvariantCulture),
        [nameof(SlaEmergencyHours)] = Number(SlaEmergencyHours),
        [nameof(SlaHighHours)] = Number(SlaHighHours),
        [nameof(SlaMediumHours)] = Number(SlaMediumHours),
        [nameof(SlaLowHours)] = Number(SlaLowHours),
        [nameof(SlaCriticalFactor)] = Number(SlaCriticalFactor),
        [nameof(SlaCritical24h)] = SlaCritical24h ? "true" : "false",
        [nameof(WorkdayStart)] = WorkdayStart,
        [nameof(WorkdayEnd)] = WorkdayEnd,
        [nameof(WorkDays)] = WorkDays,
        [nameof(PauseSlaOnWait)] = PauseSlaOnWait ? "true" : "false",
        [nameof(AutoAcceptDays)] = AutoAcceptDays.ToString(CultureInfo.InvariantCulture),
        [nameof(TransferDirectorThreshold)] = Number(TransferDirectorThreshold),
        [nameof(InspectionWarnDays)] = InspectionWarnDays.ToString(CultureInfo.InvariantCulture),
        [nameof(InspectionDueDays)] = InspectionDueDays.ToString(CultureInfo.InvariantCulture),
    };

    /// <summary>Chuẩn hóa chữ do người dùng gửi (bỏ khoảng trắng, sắp thứ tự ngày làm việc) trước khi kiểm tra, lưu.</summary>
    internal EquipmentSettings Normalized() => this with
    {
        AssetCodePattern = AssetCodePattern?.Trim() ?? string.Empty,
        WorkdayStart = ParseTime(WorkdayStart) is { } start ? start.ToString("HH:mm", CultureInfo.InvariantCulture) : WorkdayStart ?? string.Empty,
        WorkdayEnd = ParseTime(WorkdayEnd) is { } end ? end.ToString("HH:mm", CultureInfo.InvariantCulture) : WorkdayEnd ?? string.Empty,
        WorkDays = ParseWorkDays(WorkDays) is { } days
            ? string.Join(',', days.Select(IsoDay).Order())
            : WorkDays ?? string.Empty,
    };

    internal Error? Validate()
    {
        var errors = new Dictionary<string, string[]>(StringComparer.Ordinal);
        var numbers = new Dictionary<string, int>(StringComparer.Ordinal)
        {
            [nameof(WarrantyWarnDays)] = WarrantyWarnDays,
            [nameof(AutoAcceptDays)] = AutoAcceptDays,
            [nameof(InspectionWarnDays)] = InspectionWarnDays,
            [nameof(InspectionDueDays)] = InspectionDueDays,
        };
        foreach (var (key, min, max, name) in Ranges)
        {
            if (numbers[key] < min || numbers[key] > max)
            {
                errors[Camel(key)] = [$"{name}: từ {min} đến {max}."];
            }
        }

        if (!errors.ContainsKey(Camel(nameof(InspectionDueDays))) && InspectionDueDays > InspectionWarnDays)
        {
            errors[Camel(nameof(InspectionDueDays))] = ["Báo đến hạn trước không được nhiều ngày hơn nhắc kiểm định trước."];
        }

        var decimals = new Dictionary<string, decimal>(StringComparer.Ordinal)
        {
            [nameof(SlaEmergencyHours)] = SlaEmergencyHours,
            [nameof(SlaHighHours)] = SlaHighHours,
            [nameof(SlaMediumHours)] = SlaMediumHours,
            [nameof(SlaLowHours)] = SlaLowHours,
            [nameof(SlaCriticalFactor)] = SlaCriticalFactor,
            [nameof(TransferDirectorThreshold)] = TransferDirectorThreshold,
        };
        foreach (var (key, min, max, name) in DecimalRanges)
        {
            if (decimals[key] < min || decimals[key] > max)
            {
                errors[Camel(key)] = [string.Create(CultureInfo.InvariantCulture, $"{name}: từ {min:0.##} đến {max:0.##}.")];
            }
        }

        if (AssetCodeFormat.Validate(AssetCodePattern) is { } patternError)
        {
            errors[Camel(nameof(AssetCodePattern))] = [patternError];
        }

        var start = ParseTime(WorkdayStart);
        var end = ParseTime(WorkdayEnd);
        if (start is null)
        {
            errors[Camel(nameof(WorkdayStart))] = ["Giờ bắt đầu dạng HH:mm, ví dụ 07:00."];
        }

        if (end is null)
        {
            errors[Camel(nameof(WorkdayEnd))] = ["Giờ kết thúc dạng HH:mm, ví dụ 17:00."];
        }
        else if (start is not null && end <= start)
        {
            errors[Camel(nameof(WorkdayEnd))] = ["Giờ kết thúc phải sau giờ bắt đầu."];
        }

        if (ParseWorkDays(WorkDays) is null)
        {
            errors[Camel(nameof(WorkDays))] = ["Chọn ít nhất một ngày làm việc trong tuần."];
        }

        return errors.Count == 0 ? null : Error.Validation("validation", "Tham số chưa hợp lệ.", errors);
    }

    private static string Camel(string key) => char.ToLowerInvariant(key[0]) + key[1..];

    private static string Number(decimal value) => value.ToString("0.##", CultureInfo.InvariantCulture);

    internal static TimeOnly? ParseTime(string? value) =>
        TimeOnly.TryParseExact(value?.Trim(), ["HH:mm", "H:mm"], CultureInfo.InvariantCulture, DateTimeStyles.None, out var time)
            ? time
            : null;

    /// <summary>"1,2,3,4,5,6" → thứ Hai đến thứ Bảy; sai dạng hoặc rỗng thì <c>null</c>.</summary>
    internal static IReadOnlySet<DayOfWeek>? ParseWorkDays(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return null;
        }

        var days = new HashSet<DayOfWeek>();
        foreach (var part in value.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries))
        {
            if (!int.TryParse(part, NumberStyles.Integer, CultureInfo.InvariantCulture, out var number) || number is < 1 or > 7)
            {
                return null;
            }

            days.Add(number == 7 ? DayOfWeek.Sunday : (DayOfWeek)number);
        }

        return days.Count == 0 ? null : days;
    }

    private static int IsoDay(DayOfWeek day) => day == DayOfWeek.Sunday ? 7 : (int)day;
}

/// <summary>Sửa tham số qua API: trường không gửi (null) giữ giá trị đang dùng.</summary>
public sealed record EquipmentSettingsRequest(
    string? AssetCodePattern,
    bool? AutoAssetCode,
    int? WarrantyWarnDays,
    decimal? SlaEmergencyHours,
    decimal? SlaHighHours,
    decimal? SlaMediumHours,
    decimal? SlaLowHours,
    decimal? SlaCriticalFactor,
    bool? SlaCritical24h,
    string? WorkdayStart,
    string? WorkdayEnd,
    string? WorkDays,
    bool? PauseSlaOnWait,
    int? AutoAcceptDays,
    decimal? TransferDirectorThreshold = null,
    int? InspectionWarnDays = null,
    int? InspectionDueDays = null)
{
    public EquipmentSettings ApplyTo(EquipmentSettings current)
    {
        ArgumentNullException.ThrowIfNull(current);
        return new EquipmentSettings(
            AssetCodePattern ?? current.AssetCodePattern,
            AutoAssetCode ?? current.AutoAssetCode,
            WarrantyWarnDays ?? current.WarrantyWarnDays,
            SlaEmergencyHours ?? current.SlaEmergencyHours,
            SlaHighHours ?? current.SlaHighHours,
            SlaMediumHours ?? current.SlaMediumHours,
            SlaLowHours ?? current.SlaLowHours,
            SlaCriticalFactor ?? current.SlaCriticalFactor,
            SlaCritical24h ?? current.SlaCritical24h,
            WorkdayStart ?? current.WorkdayStart,
            WorkdayEnd ?? current.WorkdayEnd,
            WorkDays ?? current.WorkDays,
            PauseSlaOnWait ?? current.PauseSlaOnWait,
            AutoAcceptDays ?? current.AutoAcceptDays,
            TransferDirectorThreshold ?? current.TransferDirectorThreshold,
            InspectionWarnDays ?? current.InspectionWarnDays,
            InspectionDueDays ?? current.InspectionDueDays);
    }
}

/// <summary>Tham số kèm lần sửa cuối.</summary>
public sealed record EquipmentSettingsDto(EquipmentSettings Values, DateTimeOffset? UpdatedAtUtc, string? UpdatedBy);

/// <summary>Đọc và sửa tham số trang thiết bị; mỗi lần sửa ghi nhật ký giá trị cũ và mới.</summary>
public sealed class EquipmentSettingsService(
    ISystemSettingRepository settings,
    IUserRepository users,
    IAuditLogRepository auditLogs,
    IUnitOfWork unitOfWork,
    ICurrentUser currentUser,
    IRequestContext requestContext,
    IClock clock)
{
    private const string UpdatedByKey = EquipmentSettings.KeyPrefix + "UpdatedBy";

    private static readonly JsonSerializerOptions AuditJson = new(JsonSerializerDefaults.Web);

    /// <summary>Tham số đang dùng (không kiểm tra quyền: dùng nội bộ khi lập hồ sơ, tính hạn).</summary>
    public async Task<EquipmentSettings> CurrentAsync(CancellationToken cancellationToken) =>
        EquipmentSettings.Read(await settings.GetAllAsync(cancellationToken).ConfigureAwait(false));

    /// <summary>Tham số cho giao diện: mọi tài khoản dùng phân hệ thiết bị (mẫu mã khi lập hồ sơ, ngày báo bảo hành).</summary>
    public async Task<Result<EquipmentSettingsDto>> GetAsync(CancellationToken cancellationToken)
    {
        if (!EquipmentAccess.CanUse(currentUser))
        {
            return Error.Forbidden("equipment.forbidden", "Không có quyền phân hệ trang thiết bị.");
        }

        return ToDto(await settings.GetAllAsync(cancellationToken).ConfigureAwait(false));
    }

    /// <summary>Sửa tham số qua API: trường không gửi giữ giá trị đang dùng.</summary>
    public async Task<Result<EquipmentSettingsDto>> UpdateAsync(EquipmentSettingsRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (!currentUser.HasPermission(Permissions.EquipmentManage))
        {
            return Error.Forbidden("equipment.forbidden", "Chỉ phòng quản lý thiết bị được sửa tham số thiết bị.");
        }

        var current = await CurrentAsync(cancellationToken).ConfigureAwait(false);
        return await UpdateAsync(request.ApplyTo(current), cancellationToken).ConfigureAwait(false);
    }

    public async Task<Result<EquipmentSettingsDto>> UpdateAsync(EquipmentSettings request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (!currentUser.HasPermission(Permissions.EquipmentManage))
        {
            return Error.Forbidden("equipment.forbidden", "Chỉ phòng quản lý thiết bị được sửa tham số thiết bị.");
        }

        var cleaned = request.Normalized();
        if (cleaned.Validate() is { } error)
        {
            return error;
        }

        var stored = (await settings.GetAllAsync(cancellationToken).ConfigureAwait(false)).ToList();
        var before = EquipmentSettings.Read(stored).ToValues();
        var after = cleaned.ToValues();
        var changes = after
            .Where(pair => before[pair.Key] != pair.Value)
            .ToDictionary(pair => pair.Key, pair => new[] { before[pair.Key], pair.Value }, StringComparer.Ordinal);
        if (changes.Count == 0)
        {
            return ToDto(stored);
        }

        var now = clock.UtcNow;
        foreach (var (key, value) in after)
        {
            Upsert(stored, EquipmentSettings.KeyPrefix + key, value, now);
        }

        var user = currentUser.UserId is { } id ? await users.GetByIdAsync(id, cancellationToken).ConfigureAwait(false) : null;
        var by = user is null ? currentUser.UserName ?? "Không rõ" : $"{user.FullName} ({user.UserName})";
        Upsert(stored, UpdatedByKey, by.Length <= SystemSetting.ValueMaxLength ? by : by[..SystemSetting.ValueMaxLength], now);
        var actor = new AuditActor(
            currentUser.UserId, currentUser.UserName, requestContext.IpAddress, requestContext.UserAgent, requestContext.CorrelationId);
        auditLogs.Add(AuditLog.Create(now, AuditActions.EquipmentSettingsUpdated, actor, details: JsonSerializer.Serialize(changes, AuditJson)));
        await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return ToDto(stored);
    }

    private static EquipmentSettingsDto ToDto(IReadOnlyList<SystemSetting> stored)
    {
        var own = stored.Where(s => s.Key.StartsWith(EquipmentSettings.KeyPrefix, StringComparison.Ordinal)).ToList();
        return new EquipmentSettingsDto(
            EquipmentSettings.Read(stored),
            own.Count == 0 ? null : own.Max(s => s.UpdatedAtUtc),
            own.FirstOrDefault(s => s.Key == UpdatedByKey)?.Value);
    }

    private void Upsert(List<SystemSetting> stored, string key, string value, DateTimeOffset now)
    {
        var existing = stored.FirstOrDefault(s => s.Key == key);
        if (existing is null)
        {
            var created = SystemSetting.Create(key, value, now);
            settings.Add(created);
            stored.Add(created);
        }
        else if (existing.Value != value)
        {
            existing.Update(value, now);
        }
    }
}
