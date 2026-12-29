using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using Microsoft.Extensions.Options;

namespace Consent.Application.Auth;

/// <summary>
/// Bài tính máy chủ giao cho trình duyệt (quyết định 175): tìm số nguyên n từ 0 đến <paramref name="MaxNumber"/> sao cho
/// SHA-256(<paramref name="Salt"/> + n) bằng <paramref name="Hash"/> (hex chữ thường).
/// </summary>
public sealed record LoginChallenge(string Salt, string Hash, string Signature, int MaxNumber);

/// <summary>Lời giải gửi kèm lần đăng nhập.</summary>
public sealed record LoginProof(string? Salt, string? Hash, string? Signature, int Number);

/// <summary>
/// Kiểm tra ngầm khi đăng nhập sai nhiều lần (quyết định 175), giữ trong bộ nhớ của ứng dụng. Đếm lần sai theo tên đăng nhập và
/// theo địa chỉ máy; tới ngưỡng thì lần đăng nhập tiếp theo phải kèm lời giải của một bài tính do máy chủ ký, dùng một lần. Làm
/// chậm việc gửi đăng nhập hàng loạt mà nhân viên không phải gõ gì thêm; khóa tài khoản và giới hạn tần suất vẫn như cũ.
/// Tên không tồn tại cũng được đếm như tên có thật, nên không lộ tài khoản nào tồn tại.
/// </summary>
public sealed class LoginGuard(IOptions<AuthOptions> options)
{
    /// <summary>Thời gian nhớ lần sai, tính từ lần sai gần nhất.</summary>
    public static readonly TimeSpan FailureWindow = TimeSpan.FromMinutes(15);

    public static readonly TimeSpan ChallengeLifetime = TimeSpan.FromMinutes(5);

    /// <summary>Số phép băm nhiều nhất cho một bài: trình duyệt mất khoảng một giây.</summary>
    public const int MaxNumber = 50_000;

    /// <summary>Số tên đăng nhập và địa chỉ nhớ nhiều nhất; đầy thì bỏ mục cũ nhất, để gửi tên bừa không làm đầy bộ nhớ.</summary>
    public const int MaxEntries = 10_000;

    private const int MaxPartLength = 100;

    private readonly AuthOptions _options = options.Value;
    private readonly byte[] _key = RandomNumberGenerator.GetBytes(32);
    private readonly Lock _gate = new();
    private readonly Dictionary<string, (int Failures, DateTimeOffset LastAtUtc)> _failures = new(StringComparer.Ordinal);
    private readonly Dictionary<string, DateTimeOffset> _used = new(StringComparer.Ordinal);

    /// <summary>Lần đăng nhập này có phải kèm lời giải không.</summary>
    public bool IsRequired(string userName, string? ipAddress, DateTimeOffset nowUtc)
    {
        if (_options.ChallengeAfterFailures <= 0)
        {
            return false;
        }

        lock (_gate)
        {
            return Count(UserKey(userName), nowUtc) >= _options.ChallengeAfterFailures
                || (_options.ChallengeAfterFailuresPerAddress > 0 && ipAddress is not null
                    && Count(AddressKey(ipAddress), nowUtc) >= _options.ChallengeAfterFailuresPerAddress);
        }
    }

    public void Failed(string userName, string? ipAddress, DateTimeOffset nowUtc)
    {
        lock (_gate)
        {
            Add(UserKey(userName), nowUtc);
            if (ipAddress is not null)
            {
                Add(AddressKey(ipAddress), nowUtc);
            }
        }
    }

    /// <summary>Đăng nhập đúng thì xóa số lần sai của tên đó; số lần sai của địa chỉ giữ nguyên để không dùng một tài khoản đúng mà xóa được.</summary>
    public void Succeeded(string userName)
    {
        lock (_gate)
        {
            _failures.Remove(UserKey(userName));
        }
    }

    public LoginChallenge CreateChallenge(DateTimeOffset nowUtc)
    {
        var salt = string.Create(
            CultureInfo.InvariantCulture,
            $"{Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(16))}.{(nowUtc + ChallengeLifetime).ToUnixTimeSeconds()}.");
        var hash = HashOf(salt, RandomNumberGenerator.GetInt32(MaxNumber + 1));
        return new LoginChallenge(salt, hash, Sign(salt, hash), MaxNumber);
    }

    /// <summary>Lời giải đúng, còn hạn và chưa dùng. Trả về <c>true</c> thì bài đó coi như đã dùng.</summary>
    public bool TryAccept(LoginProof? proof, DateTimeOffset nowUtc)
    {
        if (proof is not { Salt: { Length: > 0 and <= MaxPartLength } salt, Hash: { Length: > 0 and <= MaxPartLength } hash,
                Signature: { Length: > 0 and <= MaxPartLength } signature, Number: >= 0 and <= MaxNumber }
            || !Same(signature, Sign(salt, hash))
            || !Same(hash, HashOf(salt, proof.Number)))
        {
            return false;
        }

        // Chữ ký đúng nên chuỗi này do máy chủ tạo: "<ngẫu nhiên>.<hết hạn>.".
        var expiresAtUtc = DateTimeOffset.FromUnixTimeSeconds(long.Parse(salt.Split('.')[1], CultureInfo.InvariantCulture));
        if (expiresAtUtc <= nowUtc)
        {
            return false;
        }

        lock (_gate)
        {
            foreach (var expired in _used.Where(u => u.Value <= nowUtc).Select(u => u.Key).ToList())
            {
                _used.Remove(expired);
            }

            return _used.TryAdd(salt, expiresAtUtc);
        }
    }

    private int Count(string key, DateTimeOffset nowUtc) =>
        _failures.TryGetValue(key, out var state) && nowUtc - state.LastAtUtc < FailureWindow ? state.Failures : 0;

    private void Add(string key, DateTimeOffset nowUtc)
    {
        var failures = Count(key, nowUtc);
        if (_failures.Count >= MaxEntries && !_failures.ContainsKey(key))
        {
            foreach (var expired in _failures.Where(f => nowUtc - f.Value.LastAtUtc >= FailureWindow).Select(f => f.Key).ToList())
            {
                _failures.Remove(expired);
            }

            if (_failures.Count >= MaxEntries)
            {
                _failures.Remove(_failures.MinBy(f => f.Value.LastAtUtc).Key);
            }
        }

        _failures[key] = (failures + 1, nowUtc);
    }

    private static string UserKey(string userName) => "user:" + userName;

    private static string AddressKey(string ipAddress) => "ip:" + ipAddress;

    private static string HashOf(string salt, int number) =>
        Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(salt + number.ToString(CultureInfo.InvariantCulture))));

    private string Sign(string salt, string hash) =>
        Convert.ToHexStringLower(HMACSHA256.HashData(_key, Encoding.UTF8.GetBytes(salt + "|" + hash)));

    private static bool Same(string left, string right) =>
        CryptographicOperations.FixedTimeEquals(Encoding.UTF8.GetBytes(left), Encoding.UTF8.GetBytes(right));
}
