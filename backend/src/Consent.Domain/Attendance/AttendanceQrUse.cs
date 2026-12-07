using Consent.Domain.Common;

namespace Consent.Domain.Attendance;

/// <summary>
/// Một mã QR điểm danh đã được dùng (quyết định 94): mã QR điểm danh đi làm, mã của cuộc họp và mã cá nhân chỉ dùng được một lần. Mỗi mã
/// gồm loại mã, đối tượng (khoa đặt màn hình, cuộc họp, người dự), bước thời gian 30 giây và số thứ tự của mã trong bước
/// (<see cref="Seq"/>): mã vừa dùng thì màn hình hiện mã có số thứ tự kế tiếp, không chờ hết bước. Cơ sở dữ liệu giữ khóa duy nhất
/// (loại, đối tượng, bước, số thứ tự): hai người quét cùng một mã cùng lúc thì chỉ một người được ghi nhận.
/// Bản ghi lịch sử: không sửa, không xóa.
/// </summary>
public sealed class AttendanceQrUse : Entity
{
    /// <summary>Số thứ tự lớn nhất của mã trong một bước 30 giây (một bước đủ cho mọi lượt quét có thể có).</summary>
    public const int MaxSeq = 9999;

    private AttendanceQrUse(Guid id)
        : base(id)
    {
    }

    public AttendanceQrKind Kind { get; private set; }

    /// <summary>Khoa đặt màn hình, cuộc họp hoặc người dự (theo <see cref="Kind"/>).</summary>
    public Guid ScopeId { get; private set; }

    public long Step { get; private set; }

    public int Seq { get; private set; }

    /// <summary>Người được điểm danh bằng mã này.</summary>
    public Guid UsedByUserId { get; private set; }

    public DateTimeOffset UsedAtUtc { get; private set; }

    public static AttendanceQrUse Create(AttendanceQrKind kind, Guid scopeId, long step, int seq, Guid usedByUserId, DateTimeOffset usedAtUtc)
    {
        if (!Enum.IsDefined(kind) || scopeId == Guid.Empty || usedByUserId == Guid.Empty)
        {
            throw new DomainException("Mã QR không hợp lệ.");
        }

        if (step <= 0 || !IsValidSeq(seq))
        {
            throw new DomainException("Mã QR không hợp lệ.");
        }

        return new AttendanceQrUse(Guid.CreateVersion7())
        {
            Kind = kind,
            ScopeId = scopeId,
            Step = step,
            Seq = seq,
            UsedByUserId = usedByUserId,
            UsedAtUtc = usedAtUtc.ToUniversalTime(),
        };
    }

    public static bool IsValidSeq(int seq) => seq is >= 0 and <= MaxSeq;

    /// <summary>Số thứ tự của mã đang hiện: kế sau mã lớn nhất đã dùng trong bước (0 khi chưa dùng mã nào).</summary>
    public static int NextSeq(int? maxUsedSeq) => maxUsedSeq is { } used ? Math.Min(used + 1, MaxSeq) : 0;
}
