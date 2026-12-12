using System.Net;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Unicode;
using Consent.Application.Abstractions;
using Consent.Domain.Auditing;
using Consent.Domain.Authorization;
using Consent.Domain.Settings;
using Consent.Shared;

namespace Consent.Application.Settings;

/// <summary>Giới hạn truy cập theo mạng đang có hiệu lực: bật hay tắt và các dải địa chỉ mạng của bệnh viện.</summary>
public sealed record NetworkAccessState(bool Enabled, IReadOnlyList<IPNetwork> Networks)
{
    public static NetworkAccessState Off { get; } = new(false, []);
}

/// <summary>
/// Thẻ "Truy cập từ ngoài bệnh viện" ở Cấu hình hệ thống. <paramref name="ClientAddress"/>: địa chỉ máy chủ thấy của máy đang mở
/// trang (để quản trị kiểm tra IIS đã chuyển đúng địa chỉ máy người dùng); <paramref name="ClientInside"/>: địa chỉ đó thuộc các dải
/// đã lưu.
/// </summary>
public sealed record NetworkAccessSettingsDto(
    bool Enabled,
    IReadOnlyList<string> Networks,
    DateTimeOffset? UpdatedAtUtc,
    string? UpdatedBy,
    string? ClientAddress,
    bool ClientInside);

/// <param name="Enabled">Bật giới hạn: tài khoản không có quyền truy cập từ ngoài chỉ dùng được trong các dải đã nhập.</param>
/// <param name="Networks">Các dải địa chỉ mạng của bệnh viện, mỗi phần tử một dòng quản trị nhập (dòng trống bỏ qua).</param>
public sealed record UpdateNetworkAccessRequest(bool Enabled, IReadOnlyList<string?>? Networks);

/// <summary>
/// Truy cập theo mạng (quyết định 80). Quản trị khai báo các dải địa chỉ mạng của bệnh viện và bật giới hạn ở Cấu hình hệ thống.
/// Khi bật, tài khoản không có quyền <see cref="Permissions.AccessRemote"/> chỉ đăng nhập, làm mới phiên và thao tác được từ máy có
/// địa chỉ trong các dải đó (máy tính, điện thoại dùng mạng của bệnh viện); tài khoản có quyền này (lãnh đạo, quản lý theo dõi,
/// giám sát) dùng được từ bất cứ đâu. Trang người bệnh ký qua mã QR và các trang không cần đăng nhập không bị giới hạn.
/// Lưu ở cấu hình hệ thống: <c>NetworkAccess.Networks</c> (các dải), có dòng <c>NetworkAccess.Enabled</c> là đang bật (tắt khẩn
/// cấp bằng SQL: xóa dòng này), <c>NetworkAccess.UpdatedBy</c> (người lưu cuối).
/// </summary>
public sealed class NetworkAccessService(
    ISystemSettingRepository settings,
    IUserRepository users,
    IAuditLogRepository auditLogs,
    IUnitOfWork unitOfWork,
    NetworkAccessStateCache cache,
    IRemoteAccessRequestRepository remoteRequests,
    RemoteAccessGrantCache grantCache,
    ICurrentUser currentUser,
    IRequestContext requestContext,
    IClock clock)
{
    /// <summary>Mã lỗi khi bị chặn vì ở ngoài mạng bệnh viện (giao diện dựa vào mã này để về trang đăng nhập và báo lý do).</summary>
    public const string ErrorCode = "auth.outside_network";

    /// <summary>Đang dùng (đã đăng nhập) mà ra ngoài mạng bệnh viện: chặn thao tác, làm mới phiên.</summary>
    public const string BlockedMessage =
        "Bạn đang truy cập từ ngoài mạng của bệnh viện. Tài khoản của bạn chỉ dùng được trên máy tính, điện thoại kết nối mạng của "
        + "bệnh viện.";

    /// <summary>
    /// Đăng nhập từ ngoài mạng bệnh viện không được: một câu cho mọi trường hợp (sai tên, sai mật khẩu, tài khoản không có quyền truy
    /// cập từ ngoài) để người dò mật khẩu từ Internet không biết tài khoản nào có thật, mật khẩu nào đúng.
    /// </summary>
    public const string LoginBlockedMessage =
        "Không đăng nhập được từ ngoài mạng của bệnh viện: tên đăng nhập hoặc mật khẩu không đúng, hoặc tài khoản chỉ dùng được trong "
        + "mạng của bệnh viện.";

    private const string On = "true";

    /// <summary>Như nhật ký tự động: giữ nguyên tiếng Việt có dấu trong chi tiết để đọc được thẳng trong CSDL.</summary>
    private static readonly JsonSerializerOptions AuditJson = new() { Encoder = JavaScriptEncoder.Create(UnicodeRanges.All) };

    public static Error Blocked(string message) => Error.Forbidden(ErrorCode, message);

    /// <summary>Tài khoản có các quyền này dùng được phần mềm từ ngoài mạng bệnh viện.</summary>
    public static bool CanAccessRemotely(IEnumerable<string> permissions)
    {
        ArgumentNullException.ThrowIfNull(permissions);
        return permissions.Contains(Permissions.AccessRemote, StringComparer.Ordinal);
    }

    /// <summary>Địa chỉ máy đang gửi yêu cầu (máy chủ thấy, sau khi đọc X-Forwarded-For của reverse proxy tin cậy).</summary>
    public IPAddress? ClientAddress() =>
        IPAddress.TryParse(requestContext.IpAddress, out var address) ? address : null;

    /// <summary>
    /// Trạng thái hiện tại; giữ trong bộ nhớ vài giây (<see cref="NetworkAccessStateCache"/>) vì mọi yêu cầu đã đăng nhập đều hỏi.
    /// </summary>
    public async Task<NetworkAccessState> GetStateAsync(CancellationToken cancellationToken)
    {
        var now = clock.UtcNow;
        if (cache.TryGet(now, out var cached))
        {
            return cached;
        }

        var state = Read(await settings.GetAllAsync(cancellationToken).ConfigureAwait(false));
        cache.Set(state, now);
        return state;
    }

    /// <summary>Đang bật giới hạn và yêu cầu hiện tại đến từ ngoài các dải mạng của bệnh viện (không rõ địa chỉ cũng là ở ngoài).</summary>
    public async Task<bool> IsOutsideAsync(CancellationToken cancellationToken)
    {
        var state = await GetStateAsync(cancellationToken).ConfigureAwait(false);
        return state.Enabled && !InternalNetworks.Contains(state.Networks, ClientAddress());
    }

    /// <summary>
    /// Tài khoản đang có yêu cầu dùng từ ngoài đã duyệt, còn hạn, cho đúng địa chỉ máy đang gửi yêu cầu (quyết định 92). Danh sách
    /// đang còn hạn giữ trong bộ nhớ vài giây (<see cref="RemoteAccessGrantCache"/>); duyệt, thu hồi trên giao diện có hiệu lực ngay.
    /// </summary>
    public async Task<bool> HasGrantAsync(Guid userId, CancellationToken cancellationToken)
    {
        if (RemoteAccessGrant.Key(ClientAddress()) is not { } client)
        {
            return false;
        }

        var now = clock.UtcNow;
        if (!grantCache.TryGet(now, out var grants))
        {
            grants =
            [
                .. (await remoteRequests.ListActiveAsync(now, cancellationToken).ConfigureAwait(false))
                    .Select(r => new RemoteAccessGrant(r.UserId, r.IpAddress, r.ValidUntilUtc!.Value)),
            ];
            grantCache.Set(grants, now);
        }

        return grants.Any(g => g.UserId == userId && now < g.ValidUntilUtc && string.Equals(g.IpAddress, client, StringComparison.Ordinal));
    }

    /// <summary>
    /// Yêu cầu hiện tại của tài khoản bị chặn vì ở ngoài mạng bệnh viện: đang giới hạn, máy ở ngoài, tài khoản không có quyền dùng từ
    /// ngoài và không có yêu cầu đã duyệt còn hạn cho địa chỉ này.
    /// </summary>
    public async Task<bool> IsBlockedAsync(Guid userId, bool canAccessRemotely, CancellationToken cancellationToken) =>
        !canAccessRemotely
        && await IsOutsideAsync(cancellationToken).ConfigureAwait(false)
        && !await HasGrantAsync(userId, cancellationToken).ConfigureAwait(false);

    /// <summary>Cấu hình cho thẻ ở Cấu hình hệ thống, đọc thẳng từ CSDL (thấy ngay cả thay đổi bằng SQL).</summary>
    public async Task<NetworkAccessSettingsDto> GetSettingsAsync(CancellationToken cancellationToken)
    {
        var stored = await settings.GetAllAsync(cancellationToken).ConfigureAwait(false);
        var state = Read(stored);
        cache.Set(state, clock.UtcNow);
        return ToDto(stored, state);
    }

    /// <summary>
    /// Lưu các dải và bật/tắt giới hạn, có hiệu lực ngay. Bật (hoặc sửa dải khi đang bật) phải làm trên máy có địa chỉ thuộc các dải
    /// vừa nhập: tránh khóa nhầm cả bệnh viện vì gõ sai dải, hoặc vì IIS chưa chuyển địa chỉ máy người dùng (mọi máy đều là
    /// 127.0.0.1). Tắt thì làm ở đâu cũng được.
    /// </summary>
    public async Task<Result<NetworkAccessSettingsDto>> UpdateAsync(UpdateNetworkAccessRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var (networks, errors) = InternalNetworks.Parse(request.Networks ?? []);
        var joined = InternalNetworks.Join(networks);
        if (errors.Count == 0 && request.Enabled && networks.Count == 0)
        {
            errors = ["Nhập ít nhất một dải địa chỉ mạng của bệnh viện để bật giới hạn."];
        }
        else if (errors.Count == 0 && joined.Length > SystemSetting.ValueMaxLength)
        {
            errors = [$"Danh sách dải quá dài (tối đa {SystemSetting.ValueMaxLength} ký tự khi lưu): gộp các dải liền nhau thành dải lớn hơn."];
        }

        if (errors.Count > 0)
        {
            return Error.Validation(
                "validation",
                "Dữ liệu không hợp lệ.",
                new Dictionary<string, string[]> { ["networks"] = [.. errors] });
        }

        var client = ClientAddress();
        if (request.Enabled && !InternalNetworks.Contains(networks, client))
        {
            return Error.BusinessRule("settings.network_self_outside", SelfOutsideMessage(client));
        }

        var now = clock.UtcNow;
        var stored = (await settings.GetAllAsync(cancellationToken).ConfigureAwait(false)).ToList();
        var current = Read(stored);
        var currentJoined = InternalNetworks.Join(current.Networks);
        if (current.Enabled == request.Enabled && currentJoined == joined)
        {
            cache.Set(current, now);
            return ToDto(stored, current);
        }

        Upsert(stored, SettingKeys.NetworkAccessNetworks, joined, now);
        Upsert(stored, SettingKeys.NetworkAccessEnabled, request.Enabled ? On : null, now);
        Touch(stored, SettingKeys.NetworkAccessUpdatedBy, await DescribeCurrentUserAsync(cancellationToken).ConfigureAwait(false), now);
        AddAudit(new
        {
            enabled = request.Enabled,
            networks = joined,
            previousEnabled = current.Enabled,
            previousNetworks = currentJoined,
            clientAddress = client?.ToString(),
        });
        await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);

        var next = new NetworkAccessState(request.Enabled, networks);
        cache.Set(next, now);
        return ToDto(stored, next);
    }

    /// <summary>Có dòng <see cref="SettingKeys.NetworkAccessEnabled"/> và ít nhất một dải đọc được là đang giới hạn.</summary>
    public static NetworkAccessState Read(IEnumerable<SystemSetting> stored)
    {
        var values = stored
            .Where(s => s.Key.StartsWith(SettingKeys.NetworkAccessPrefix, StringComparison.Ordinal))
            .ToDictionary(s => s.Key, s => s.Value, StringComparer.Ordinal);
        var networks = InternalNetworks.ReadStored(values.GetValueOrDefault(SettingKeys.NetworkAccessNetworks));
        var enabled = string.Equals(values.GetValueOrDefault(SettingKeys.NetworkAccessEnabled), On, StringComparison.OrdinalIgnoreCase)
            && networks.Count > 0;
        return new NetworkAccessState(enabled, networks);
    }

    private static string SelfOutsideMessage(IPAddress? client)
    {
        if (client is null)
        {
            return "Máy chủ không biết địa chỉ máy bạn đang dùng nên chưa bật được giới hạn. Kiểm tra cấu hình reverse proxy (tài liệu "
                + "triển khai, mục 5.26).";
        }

        if (IPAddress.IsLoopback(client))
        {
            return $"Máy chủ thấy địa chỉ máy bạn là {client} (chính máy chủ) nên chưa bật được giới hạn. Mở trang này từ một máy tính "
                + "khác trong bệnh viện; nếu vẫn thấy địa chỉ này thì IIS chưa chuyển địa chỉ máy người dùng tới phần mềm (tài liệu "
                + "triển khai, mục 5.26).";
        }

        return $"Máy bạn đang dùng có địa chỉ {client}, không thuộc các dải vừa nhập: bật giới hạn thì chính máy này bị coi là ở ngoài "
            + "bệnh viện. Thêm dải chứa địa chỉ này, hoặc bật giới hạn trên một máy tính trong bệnh viện.";
    }

    /// <summary>Lần lưu cuối là thời điểm của dòng người lưu (dòng này được ghi lại ở mọi lần lưu, kể cả chỉ bật hoặc tắt).</summary>
    private NetworkAccessSettingsDto ToDto(IReadOnlyList<SystemSetting> stored, NetworkAccessState state)
    {
        var updatedBy = stored.FirstOrDefault(s => s.Key == SettingKeys.NetworkAccessUpdatedBy);
        var client = ClientAddress();
        return new NetworkAccessSettingsDto(
            state.Enabled,
            [.. state.Networks.Select(InternalNetworks.Format)],
            updatedBy?.UpdatedAtUtc,
            updatedBy?.Value,
            client?.ToString(),
            InternalNetworks.Contains(state.Networks, client));
    }

    /// <summary>Ghi dòng cấu hình kể cả khi giá trị không đổi (cập nhật thời điểm lưu).</summary>
    private void Touch(List<SystemSetting> stored, string key, string? value, DateTimeOffset now)
    {
        var existing = stored.FirstOrDefault(s => s.Key == key);
        if (existing is not null && !string.IsNullOrEmpty(value))
        {
            existing.Update(value, now);
            return;
        }

        Upsert(stored, key, value, now);
    }

    /// <summary>Thêm, sửa hoặc (giá trị trống) xóa một dòng cấu hình.</summary>
    private void Upsert(List<SystemSetting> stored, string key, string? value, DateTimeOffset now)
    {
        var existing = stored.FirstOrDefault(s => s.Key == key);
        if (string.IsNullOrEmpty(value))
        {
            if (existing is not null)
            {
                settings.Remove(existing);
                stored.Remove(existing);
            }

            return;
        }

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

    /// <summary>"Họ tên (tên đăng nhập)" của người đang lưu.</summary>
    private async Task<string?> DescribeCurrentUserAsync(CancellationToken cancellationToken)
    {
        var user = currentUser.UserId is { } id ? await users.GetByIdAsync(id, cancellationToken).ConfigureAwait(false) : null;
        return user is null ? currentUser.UserName : $"{user.FullName} ({user.UserName})";
    }

    private void AddAudit(object details)
    {
        var actor = new AuditActor(
            currentUser.UserId, currentUser.UserName, requestContext.IpAddress, requestContext.UserAgent, requestContext.CorrelationId);
        auditLogs.Add(AuditLog.Create(clock.UtcNow, AuditActions.NetworkAccessUpdated, actor, details: JsonSerializer.Serialize(details, AuditJson)));
    }
}

/// <summary>
/// Trạng thái giới hạn truy cập theo mạng giữ trong bộ nhớ (dùng chung cho mọi yêu cầu), để không phải đọc CSDL ở mỗi yêu cầu. Lưu
/// trên giao diện thì cập nhật ngay; sửa thẳng trong CSDL (tắt khẩn cấp bằng SQL) thì có hiệu lực sau tối đa <see cref="Lifetime"/>.
/// </summary>
public sealed class NetworkAccessStateCache(TimeSpan lifetime)
{
    public static readonly TimeSpan DefaultLifetime = TimeSpan.FromSeconds(5);

    private Entry? _entry;

    public TimeSpan Lifetime { get; } = lifetime;

    public bool TryGet(DateTimeOffset nowUtc, [System.Diagnostics.CodeAnalysis.NotNullWhen(true)] out NetworkAccessState? state)
    {
        var entry = Volatile.Read(ref _entry);
        if (entry is not null && nowUtc >= entry.LoadedAtUtc && nowUtc - entry.LoadedAtUtc < Lifetime)
        {
            state = entry.State;
            return true;
        }

        state = null;
        return false;
    }

    public void Set(NetworkAccessState state, DateTimeOffset nowUtc) => Volatile.Write(ref _entry, new Entry(state, nowUtc));

    private sealed record Entry(NetworkAccessState State, DateTimeOffset LoadedAtUtc);
}

/// <summary>Một yêu cầu dùng từ ngoài đã duyệt: tài khoản, địa chỉ máy (dạng <see cref="Key"/>), hạn dùng.</summary>
public sealed record RemoteAccessGrant(Guid UserId, string IpAddress, DateTimeOffset ValidUntilUtc)
{
    /// <summary>Dạng chữ dùng để lưu và so địa chỉ: IPv4 viết dạng IPv6 (<c>::ffff:1.2.3.4</c>) đổi về IPv4.</summary>
    public static string? Key(IPAddress? address) =>
        address is null ? null : (address.IsIPv4MappedToIPv6 ? address.MapToIPv4() : address).ToString();
}

/// <summary>
/// Các yêu cầu dùng từ ngoài đang còn hạn, giữ trong bộ nhớ (dùng chung cho mọi yêu cầu) để không đọc CSDL ở mỗi yêu cầu của người
/// đang dùng từ ngoài. Duyệt, thu hồi trên giao diện thì xóa ngay (<see cref="Clear"/>).
/// </summary>
public sealed class RemoteAccessGrantCache(TimeSpan lifetime)
{
    private Entry? _entry;

    public bool TryGet(DateTimeOffset nowUtc, [System.Diagnostics.CodeAnalysis.NotNullWhen(true)] out IReadOnlyList<RemoteAccessGrant>? grants)
    {
        var entry = Volatile.Read(ref _entry);
        if (entry is not null && nowUtc >= entry.LoadedAtUtc && nowUtc - entry.LoadedAtUtc < lifetime)
        {
            grants = entry.Grants;
            return true;
        }

        grants = null;
        return false;
    }

    public void Set(IReadOnlyList<RemoteAccessGrant> grants, DateTimeOffset nowUtc) => Volatile.Write(ref _entry, new Entry(grants, nowUtc));

    public void Clear() => Volatile.Write(ref _entry, null);

    private sealed record Entry(IReadOnlyList<RemoteAccessGrant> Grants, DateTimeOffset LoadedAtUtc);
}
