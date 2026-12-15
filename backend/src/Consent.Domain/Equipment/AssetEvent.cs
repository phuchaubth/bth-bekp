using Consent.Domain.Common;

namespace Consent.Domain.Equipment;

/// <summary>
/// Một sự kiện trên dòng thời gian của tài sản (quyết định 70): lập hồ sơ, sửa, đổi cấu hình, sửa chữa, bảo trì, điều chuyển,
/// thanh lý, kiểm kê. Chỉ thêm, không sửa, không xóa.
/// </summary>
public sealed class AssetEvent : Entity
{
    public const int DescriptionMaxLength = 2000;
    public const int ActorMaxLength = 200;
    public const int ReferenceMaxLength = 30;

    private AssetEvent(Guid id)
        : base(id)
    {
    }

    public Guid AssetId { get; private set; }

    public AssetEventKind Kind { get; private set; }

    public DateTimeOffset AtUtc { get; private set; }

    public string Description { get; private set; } = string.Empty;

    public Guid? ActorUserId { get; private set; }

    /// <summary>Họ tên người làm lúc ghi (giữ nguyên khi tài khoản đổi tên hoặc bị xóa).</summary>
    public string ActorName { get; private set; } = string.Empty;

    /// <summary>Phiếu liên quan (phiếu sửa chữa, điều chuyển, thanh lý, lệnh bảo trì, đợt kiểm kê), nếu có.</summary>
    public Guid? ReferenceId { get; private set; }

    /// <summary>Số phiếu liên quan, để hiện và mở nhanh.</summary>
    public string? ReferenceNumber { get; private set; }

    public static AssetEvent Create(
        Guid assetId,
        AssetEventKind kind,
        string description,
        Guid? actorUserId,
        string actorName,
        DateTimeOffset atUtc,
        Guid? referenceId = null,
        string? referenceNumber = null)
    {
        if (assetId == Guid.Empty)
        {
            throw new DomainException("Thiếu tài sản của sự kiện.");
        }

        var text = (description ?? string.Empty).Trim();
        if (text.Length == 0)
        {
            throw new DomainException("Thiếu nội dung sự kiện.");
        }

        var actor = string.IsNullOrWhiteSpace(actorName) ? "Hệ thống" : actorName.Trim();
        return new AssetEvent(Guid.CreateVersion7())
        {
            AssetId = assetId,
            Kind = kind,
            AtUtc = atUtc,
            Description = text.Length <= DescriptionMaxLength ? text : text[..(DescriptionMaxLength - 1)] + "…",
            ActorUserId = actorUserId,
            ActorName = actor.Length <= ActorMaxLength ? actor : actor[..ActorMaxLength],
            ReferenceId = referenceId,
            ReferenceNumber = referenceNumber is null || referenceNumber.Length <= ReferenceMaxLength
                ? referenceNumber
                : referenceNumber[..ReferenceMaxLength],
        };
    }
}
