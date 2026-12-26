using Consent.Domain.Common;

namespace Consent.Domain.CriticalResults;

/// <summary>Một y lệnh điều trị đọc từ HIS mà bác sĩ chọn làm hướng xử trí: mã y lệnh, giờ ra y lệnh, nội dung, người ra y lệnh.</summary>
public sealed record CriticalTreatmentOrderInput(string? HisOrderId, DateTimeOffset OrderedAtUtc, string? Content, string? OrderedBy);

/// <summary>
/// Cách bác sĩ kết thúc bước xử trí (quyết định 135). Có <paramref name="Orders"/> thì hướng xử trí là nội dung các y lệnh, giờ xử
/// trí là giờ y lệnh sớm nhất trên HIS, <paramref name="Note"/> là ghi chú thêm. Không có y lệnh thì bác sĩ nhập
/// <paramref name="Summary"/> và <paramref name="ActionAtUtc"/> như trước; khi <paramref name="RequireOrder"/> (thông số đang bật)
/// thì bắt buộc <paramref name="NoOrderReason"/>.
/// </summary>
public sealed record CriticalActionDetails(
    string? Summary,
    DateTimeOffset? ActionAtUtc,
    bool RecordedInMedicalRecord,
    IReadOnlyList<CriticalTreatmentOrderInput>? Orders = null,
    string? Note = null,
    string? NoOrderReason = null,
    bool RequireOrder = false);

/// <summary>
/// Y lệnh điều trị trên HIS gắn với hồ sơ kết quả nguy cấp khi bác sĩ kết thúc bước xử trí (quyết định 135). Chép mã, giờ, nội
/// dung và người ra y lệnh lúc chọn: HIS đổi sau này không làm đổi hồ sơ. Không sửa sau khi ghi.
/// </summary>
public sealed class CriticalResultOrder : Entity
{
    public const int HisOrderIdMaxLength = 100;
    public const int ContentMaxLength = 500;
    public const int OrderedByMaxLength = 200;

    private CriticalResultOrder(Guid id)
        : base(id)
    {
    }

    public Guid ResultId { get; private set; }

    /// <summary>Thứ tự trong hồ sơ, từ 1, theo giờ ra y lệnh.</summary>
    public int Sequence { get; private set; }

    /// <summary>Mã y lệnh trên HIS.</summary>
    public string HisOrderId { get; private set; } = string.Empty;

    public DateTimeOffset OrderedAtUtc { get; private set; }

    public string Content { get; private set; } = string.Empty;

    public string? OrderedBy { get; private set; }

    internal static CriticalResultOrder Create(
        Guid resultId, int sequence, string hisOrderId, DateTimeOffset orderedAtUtc, string content, string? orderedBy) =>
        new(Guid.CreateVersion7())
        {
            ResultId = resultId,
            Sequence = sequence,
            HisOrderId = hisOrderId,
            OrderedAtUtc = orderedAtUtc,
            Content = content,
            OrderedBy = orderedBy,
        };
}
