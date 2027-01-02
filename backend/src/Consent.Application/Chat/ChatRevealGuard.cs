namespace Consent.Application.Chat;

/// <summary>
/// Đếm số lần nhập sai mật khẩu khi mở phần che của hình (trong bộ nhớ): sai <see cref="MaxFailures"/> lần thì người đó không mở được
/// hình nào trong <see cref="BlockFor"/>. Không khóa tài khoản: nhập sai ở Chat không được làm bác sĩ mất quyền vào phần mềm.
/// </summary>
public sealed class ChatRevealGuard
{
    public const int MaxFailures = 5;

    public static readonly TimeSpan BlockFor = TimeSpan.FromMinutes(15);

    private readonly Lock _gate = new();
    private readonly Dictionary<Guid, (int Failures, DateTimeOffset LastAtUtc)> _failures = [];

    /// <summary>
    /// Tính lần thử này là sai ngay từ đầu, đúng thì gọi <see cref="Succeeded"/>: gửi nhiều yêu cầu cùng lúc cũng không thử được quá số
    /// lần. Trả về số lần còn lại nếu lần này sai; <c>null</c> khi đang bị chặn.
    /// </summary>
    public int? TryBegin(Guid userId, DateTimeOffset nowUtc)
    {
        lock (_gate)
        {
            var failures = _failures.TryGetValue(userId, out var state) && nowUtc - state.LastAtUtc < BlockFor ? state.Failures : 0;
            if (failures >= MaxFailures)
            {
                return null;
            }

            _failures[userId] = (failures + 1, nowUtc);
            return MaxFailures - failures - 1;
        }
    }

    public void Succeeded(Guid userId)
    {
        lock (_gate)
        {
            _failures.Remove(userId);
        }
    }
}
