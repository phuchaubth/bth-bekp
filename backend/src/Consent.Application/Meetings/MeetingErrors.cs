using System.Globalization;
using Consent.Application.ConsentForms;
using Consent.Domain.Common;
using Consent.Shared;

namespace Consent.Application.Meetings;

/// <summary>Câu báo lỗi, giờ Việt Nam dùng chung cho phân hệ phòng họp (quyết định 85).</summary>
internal static class MeetingErrors
{
    private static readonly (string Prefix, string Field)[] Fields =
    [
        // Sau họp (quyết định 85c): đặt trước "Nội dung" để câu báo của biên bản, việc gắn đúng ô.
        ("Nội dung cuộc họp", "body"), ("Kết luận", "conclusion"), ("Lý do trả lại", "note"), ("Lý do mở lại", "note"),
        ("Nội dung công việc", "title"), ("Yêu cầu chi tiết", "detail"), ("Hạn hoàn thành", "dueDate"),
        ("Chọn người thực hiện", "assigneeUserIds"), ("Tiến độ", "note"), ("Kết quả thực hiện", "note"), ("Lý do hủy việc", "note"),
        ("Tên file", "fileName"), ("Chỉ nhận file", "fileName"), ("File tối đa", "fileName"), ("File rỗng", "fileName"),
        ("Chọn file", "fileName"),
        ("Tên phòng họp", "name"), ("Vị trí", "location"), ("Số chỗ ngồi", "capacity"), ("Thiết bị", "equipment"), ("Ghi chú", "note"),
        ("Tên nhóm", "name"), ("Chọn thành viên", "memberIds"), ("Thành viên", "memberIds"),
        ("Tên cuộc họp", "title"), ("Nội dung", "content"), ("Giờ kết thúc", "endsAt"), ("Thời gian họp", "endsAt"),
        ("Giờ bắt đầu", "startsAt"), ("Chọn phòng họp hoặc nhập địa điểm", "roomId"), ("Địa điểm", "location"), ("Số chỗ", "capacity"),
        ("Họp mở không đặt là họp kín", "isConfidential"), ("Chọn loại cuộc họp", "kind"), ("Chọn người chủ trì", "chairUserId"),
        ("Chọn thư ký", "secretaryUserId"), ("Lý do hủy họp", "reason"), ("Lý do đổi giờ", "reason"), ("Lý do không duyệt", "note"), ("Lý do thu hồi phòng", "note"),
        ("Lý do vắng", "note"), ("Lý do không đồng ý", "note"), ("Lý do cử người thay", "note"), ("Chọn người dự thay", "substituteUserId"),
        ("Người dự thay", "substituteUserId"), ("Chọn Tham dự hoặc Vắng", "response"), ("Lặp lại mỗi", "repeatInterval"),
        ("Ngày kết thúc lặp lại", "repeatUntil"), ("Họp định kỳ", "repeatUntil"), ("Cách lặp lại", "repeat"),
        ("Số phút tính đi trễ", "lateAfterMinutes"), ("Giờ đến", "arrivedAt"), ("Chọn Có mặt", "attendance"),
    ];

    /// <summary>Lỗi của thực thể gắn vào ô tương ứng trên giao diện (theo đầu câu báo); còn lại là lỗi nghiệp vụ.</summary>
    public static Error Field(DomainException exception)
    {
        ArgumentNullException.ThrowIfNull(exception);
        var match = Fields.FirstOrDefault(f => exception.Message.StartsWith(f.Prefix, StringComparison.Ordinal)
            || exception.Message.StartsWith("Nhập " + LowerFirst(f.Prefix), StringComparison.Ordinal));
        return match.Field is { } field ? Error.ValidationField(field, exception.Message) : Error.BusinessRule("meetings.rule", exception.Message);
    }

    public static Error Unauthorized() => Error.Unauthorized("auth.required", "Vui lòng đăng nhập.");

    public static Error Forbidden() => Error.Forbidden("meetings.forbidden", "Bạn không có quyền dùng phân hệ phòng họp.");

    public static Error NotFound() => Error.NotFound("meetings.not_found", "Không tìm thấy cuộc họp.");

    public static Error Changed() => Error.Conflict("meetings.changed", "Cuộc họp vừa được người khác cập nhật: tải lại để xem thông tin mới.");

    public static DateTime Local(DateTimeOffset utc) => utc.ToOffset(ConsentFormService.VietnamOffset).DateTime;

    public static DateOnly LocalDate(DateTimeOffset utc) => DateOnly.FromDateTime(Local(utc));

    public static DateTimeOffset Utc(DateTime local) =>
        new DateTimeOffset(DateTime.SpecifyKind(local, DateTimeKind.Unspecified), ConsentFormService.VietnamOffset).ToUniversalTime();

    /// <summary>"14:00–16:00 ngày 03/12/2026" theo giờ Việt Nam.</summary>
    public static string When(DateTimeOffset startsAtUtc, DateTimeOffset endsAtUtc)
    {
        var start = Local(startsAtUtc);
        var end = Local(endsAtUtc);
        return string.Create(CultureInfo.InvariantCulture, $"{start:HH:mm}–{end:HH:mm} ngày {start:dd/MM/yyyy}");
    }

    public static string LowerFirst(string text) => text.Length == 0 ? text : char.ToLowerInvariant(text[0]) + text[1..];
}
