using System.Globalization;
using System.Text.Json;
using Consent.Application.Abstractions;
using Consent.Domain.Auditing;
using Consent.Domain.Authorization;
using Consent.Domain.SampleRegistrations;
using Consent.Domain.Settings;
using Consent.Shared;

namespace Consent.Application.SampleRegistrations;

/// <summary>Tham số phân hệ gửi mẫu cận lâm sàng (quyết định 119), lưu ở cấu hình hệ thống (khóa <c>Samples.*</c>).</summary>
/// <param name="ValidHours">Hạn nhận mẫu: số giờ phiếu đăng ký có giá trị kể từ lúc lập.</param>
public sealed record SampleSettings(int ValidHours)
{
    public const string KeyPrefix = SettingKeys.SamplesPrefix;

    public const string ValidHoursKey = KeyPrefix + "ValidHours";

    public const string UpdatedByKey = KeyPrefix + "UpdatedBy";

    public static SampleSettings Default { get; } = new(SampleRegistration.DefaultValidHours);

    /// <summary>Dạng lưu của hạn nhận mẫu.</summary>
    public static string Format(int validHours) => validHours.ToString(CultureInfo.InvariantCulture);

    /// <summary>Đọc từ cấu hình hệ thống; chưa đặt, sai dạng hoặc ngoài giới hạn thì dùng mặc định.</summary>
    public static SampleSettings Read(IEnumerable<SystemSetting> stored)
    {
        ArgumentNullException.ThrowIfNull(stored);
        var raw = stored.FirstOrDefault(s => s.Key == ValidHoursKey)?.Value;
        return int.TryParse(raw, NumberStyles.None, CultureInfo.InvariantCulture, out var hours) && SampleRegistration.IsValidHours(hours)
            ? new SampleSettings(hours)
            : Default;
    }
}

/// <summary>Tham số gửi mẫu cho giao diện: giá trị đang dùng, giới hạn, mặc định, lần sửa cuối.</summary>
public sealed record SampleSettingsDto(
    int ValidHours,
    int MinValidHours,
    int MaxValidHours,
    int DefaultValidHours,
    DateTimeOffset? UpdatedAtUtc,
    string? UpdatedBy);

public sealed record SaveSampleSettingsRequest(int? ValidHours);

/// <summary>
/// Tham số gửi mẫu cận lâm sàng (quyết định 119): hạn nhận mẫu. Bệnh viện (xem, nhận mẫu, quản lý) xem; người quản lý danh mục đơn vị
/// (<see cref="Permissions.SamplesManage"/>) sửa, có ghi nhật ký giá trị cũ, mới. Đổi hạn có hiệu lực ngay với phiếu đang chờ nhận
/// mẫu (hạn tính từ lúc lập phiếu theo tham số lúc xem).
/// </summary>
public sealed class SampleSettingsService(
    ISystemSettingRepository settings,
    IUserRepository users,
    IAuditLogRepository auditLogs,
    IUnitOfWork unitOfWork,
    ICurrentUser currentUser,
    IRequestContext requestContext,
    IClock clock)
{
    private static readonly JsonSerializerOptions AuditJson = new(JsonSerializerDefaults.Web);

    /// <summary>Tham số đang dùng (không kiểm tra quyền: dùng nội bộ khi tính trạng thái phiếu).</summary>
    public async Task<SampleSettings> CurrentAsync(CancellationToken cancellationToken) =>
        SampleSettings.Read(await settings.GetAllAsync(cancellationToken).ConfigureAwait(false));

    public async Task<Result<SampleSettingsDto>> GetAsync(CancellationToken cancellationToken)
    {
        if (!currentUser.HasPermission(Permissions.SamplesManage)
            && !currentUser.HasPermission(Permissions.SamplesRead)
            && !currentUser.HasPermission(Permissions.SamplesReceive))
        {
            return Error.Forbidden("samples.forbidden", "Không có quyền xem tham số gửi mẫu cận lâm sàng.");
        }

        return ToDto(await settings.GetAllAsync(cancellationToken).ConfigureAwait(false));
    }

    public async Task<Result<SampleSettingsDto>> UpdateAsync(SaveSampleSettingsRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (!currentUser.HasPermission(Permissions.SamplesManage))
        {
            return Error.Forbidden("samples.forbidden", "Chỉ người quản lý danh mục đơn vị gửi mẫu của bệnh viện được sửa hạn nhận mẫu.");
        }

        if (request.ValidHours is not { } hours || !SampleRegistration.IsValidHours(hours))
        {
            return Error.ValidationField(
                "validHours",
                $"Hạn nhận mẫu từ {SampleRegistration.MinValidHours} đến {SampleRegistration.MaxValidHours} giờ.");
        }

        var stored = (await settings.GetAllAsync(cancellationToken).ConfigureAwait(false)).ToList();
        var before = SampleSettings.Read(stored).ValidHours;
        var value = SampleSettings.Format(hours);
        var raw = stored.FirstOrDefault(s => s.Key == SampleSettings.ValidHoursKey)?.Value;
        if (raw == value || (raw is null && hours == before))
        {
            return ToDto(stored);
        }

        var now = clock.UtcNow;
        Upsert(stored, SampleSettings.ValidHoursKey, value, now);
        var user = currentUser.UserId is { } id ? await users.GetByIdAsync(id, cancellationToken).ConfigureAwait(false) : null;
        var by = user is null ? currentUser.UserName ?? "Không rõ" : $"{user.FullName} ({user.UserName})";
        Upsert(stored, SampleSettings.UpdatedByKey, by.Length <= SystemSetting.ValueMaxLength ? by : by[..SystemSetting.ValueMaxLength], now);
        var actor = new AuditActor(
            currentUser.UserId, currentUser.UserName, requestContext.IpAddress, requestContext.UserAgent, requestContext.CorrelationId);
        var changes = new Dictionary<string, int[]>(StringComparer.Ordinal) { ["validHours"] = [before, hours] };
        auditLogs.Add(AuditLog.Create(now, AuditActions.SampleSettingsUpdated, actor, details: JsonSerializer.Serialize(changes, AuditJson)));
        await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return ToDto(stored);
    }

    private static SampleSettingsDto ToDto(IReadOnlyList<SystemSetting> stored)
    {
        var own = stored.Where(s => s.Key.StartsWith(SampleSettings.KeyPrefix, StringComparison.Ordinal)).ToList();
        return new SampleSettingsDto(
            SampleSettings.Read(stored).ValidHours,
            SampleRegistration.MinValidHours,
            SampleRegistration.MaxValidHours,
            SampleRegistration.DefaultValidHours,
            own.Count == 0 ? null : own.Max(s => s.UpdatedAtUtc),
            own.FirstOrDefault(s => s.Key == SampleSettings.UpdatedByKey)?.Value);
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
