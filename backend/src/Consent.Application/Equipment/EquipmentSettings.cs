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
/// Tham số phân hệ thiết bị CNTT (quyết định 70), Phòng CNTT chỉnh khi vận hành, không gán cứng trong mã (như ứng dụng Quản lý
/// trang thiết bị CNTT).
/// </summary>
/// <param name="AssetCodePattern">Mẫu mã tài sản tự sinh (<see cref="AssetCodeFormat"/>).</param>
/// <param name="AutoAssetCode">Để trống mã khi lập hồ sơ thì tự sinh theo mẫu; tắt thì bắt buộc nhập mã.</param>
/// <param name="WarrantyWarnDays">Báo sắp hết bảo hành trước bấy nhiêu ngày; 0 là không báo.</param>
public sealed record EquipmentSettings(string AssetCodePattern, bool AutoAssetCode, int WarrantyWarnDays)
{
    public const string KeyPrefix = SettingKeys.EquipmentPrefix;

    public static EquipmentSettings Default { get; } = new(AssetCodeFormat.DefaultPattern, AutoAssetCode: true, WarrantyWarnDays: 60);

    /// <summary>Giới hạn của từng tham số số (tên khóa, nhỏ nhất, lớn nhất, tên hiển thị).</summary>
    internal static IReadOnlyList<(string Key, int Min, int Max, string Name)> Ranges { get; } =
    [
        (nameof(WarrantyWarnDays), 0, 365, "Báo sắp hết bảo hành trước"),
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

        bool Bool(string key, bool fallback) =>
            values.TryGetValue(key, out var raw) && bool.TryParse(raw, out var value) ? value : fallback;

        var pattern = values.TryGetValue(nameof(AssetCodePattern), out var storedPattern) && AssetCodeFormat.Validate(storedPattern) is null
            ? storedPattern
            : d.AssetCodePattern;
        return new EquipmentSettings(
            pattern,
            Bool(nameof(AutoAssetCode), d.AutoAssetCode),
            Int(nameof(WarrantyWarnDays), d.WarrantyWarnDays));
    }

    /// <summary>Giá trị lưu vào cấu hình hệ thống, theo tên khóa (không có tiền tố).</summary>
    internal IReadOnlyDictionary<string, string> ToValues() => new Dictionary<string, string>(StringComparer.Ordinal)
    {
        [nameof(AssetCodePattern)] = AssetCodePattern,
        [nameof(AutoAssetCode)] = AutoAssetCode ? "true" : "false",
        [nameof(WarrantyWarnDays)] = WarrantyWarnDays.ToString(CultureInfo.InvariantCulture),
    };

    internal Error? Validate()
    {
        var errors = new Dictionary<string, string[]>(StringComparer.Ordinal);
        var numbers = new Dictionary<string, int>(StringComparer.Ordinal) { [nameof(WarrantyWarnDays)] = WarrantyWarnDays };
        foreach (var (key, min, max, name) in Ranges)
        {
            if (numbers[key] < min || numbers[key] > max)
            {
                errors[Camel(key)] = [$"{name}: từ {min} đến {max}."];
            }
        }

        if (AssetCodeFormat.Validate(AssetCodePattern) is { } patternError)
        {
            errors[Camel(nameof(AssetCodePattern))] = [patternError];
        }

        return errors.Count == 0 ? null : Error.Validation("validation", "Tham số chưa hợp lệ.", errors);
    }

    private static string Camel(string key) => char.ToLowerInvariant(key[0]) + key[1..];
}

/// <summary>Tham số kèm lần sửa cuối.</summary>
public sealed record EquipmentSettingsDto(EquipmentSettings Values, DateTimeOffset? UpdatedAtUtc, string? UpdatedBy);

/// <summary>Đọc và sửa tham số thiết bị CNTT; mỗi lần sửa ghi nhật ký giá trị cũ và mới.</summary>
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
            return Error.Forbidden("equipment.forbidden", "Không có quyền phân hệ thiết bị CNTT.");
        }

        return ToDto(await settings.GetAllAsync(cancellationToken).ConfigureAwait(false));
    }

    public async Task<Result<EquipmentSettingsDto>> UpdateAsync(EquipmentSettings request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (!currentUser.HasPermission(Permissions.EquipmentManage))
        {
            return Error.Forbidden("equipment.forbidden", "Chỉ Phòng CNTT được sửa tham số thiết bị.");
        }

        var cleaned = request with { AssetCodePattern = request.AssetCodePattern?.Trim() ?? string.Empty };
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
