using Consent.Domain.Common;

namespace Consent.Domain.CriticalResults;

/// <summary>Các bước tự báo qua Trao đổi nội bộ khi khoa nhận chưa bấm xác nhận đã nhận (quyết định 156), theo thứ tự.</summary>
public enum CriticalEscalationStep
{
    /// <summary>Tin trong nhóm của khoa nhận, gửi ngay khi có lần báo.</summary>
    Department,

    /// <summary>Nhắn riêng những người đang trực của khoa nhận.</summary>
    OnDuty,

    /// <summary>Nhắn riêng Trưởng khoa.</summary>
    Head,

    /// <summary>Giờ hành chánh: Phòng KHTH; ngoài giờ: trực lãnh đạo. Báo thêm khoa cận lâm sàng để gọi lại.</summary>
    Leadership,
}

/// <summary>
/// Một bước đã báo của một lần báo kết quả nguy cấp (quyết định 156): lúc nào, cho ai. Do tiến trình nền ghi thẳng, không qua hồ sơ, nên
/// không làm khoa nhận bị báo trùng thay đổi khi bấm xác nhận.
/// </summary>
public sealed class CriticalEscalation
{
    public const int RecipientsMaxLength = 1000;

    private CriticalEscalation()
    {
    }

    public Guid NotificationId { get; private set; }

    public CriticalEscalationStep Step { get; private set; }

    public DateTimeOffset AtUtc { get; private set; }

    /// <summary>Họ tên người được báo lúc đó; <c>null</c> khi không có ai để báo (hoặc là tin trong nhóm khoa).</summary>
    public string? Recipients { get; private set; }

    /// <summary>Lần nhắc lại gần nhất của bước cuối.</summary>
    public DateTimeOffset? RemindedAtUtc { get; private set; }

    public static CriticalEscalation Create(
        Guid notificationId, CriticalEscalationStep step, IReadOnlyCollection<string> recipients, DateTimeOffset nowUtc)
    {
        ArgumentNullException.ThrowIfNull(recipients);
        if (notificationId == Guid.Empty)
        {
            throw new DomainException("Thiếu lần báo kết quả nguy cấp.");
        }

        var names = string.Join(", ", recipients);
        return new CriticalEscalation
        {
            NotificationId = notificationId,
            Step = step,
            AtUtc = nowUtc,
            Recipients = names.Length == 0 ? null : names.Length <= RecipientsMaxLength ? names : names[..(RecipientsMaxLength - 1)] + "…",
        };
    }
}
