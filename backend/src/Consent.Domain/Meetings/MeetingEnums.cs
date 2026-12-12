namespace Consent.Domain.Meetings;

/// <summary>Loại cuộc họp (quyết định 85).</summary>
public enum MeetingKind
{
    /// <summary>Họp mời: chỉ người được mời dự; người được mời trả lời tham dự, vắng hoặc đề nghị cử người thay.</summary>
    Invited,

    /// <summary>Họp mở (sinh hoạt khoa học, tập huấn): nhân viên tự đăng ký dự, có thể giới hạn số chỗ.</summary>
    Open,
}

/// <summary>Trạng thái cuộc họp. Họp đã qua giờ kết thúc vẫn là <see cref="Scheduled"/> (tính theo giờ).</summary>
public enum MeetingStatus
{
    Scheduled,
    Cancelled,
}

/// <summary>Đặt phòng họp của cuộc họp: Phòng HCQT duyệt.</summary>
public enum MeetingRoomStatus
{
    /// <summary>Cuộc họp không dùng phòng họp của bệnh viện (họp ở nơi khác, họp trực tuyến).</summary>
    None,
    Pending,
    Approved,
    Rejected,
}

/// <summary>Người được mời có tên trong danh sách theo cách nào.</summary>
public enum MeetingInviteSource
{
    /// <summary>Chủ trì, thư ký: có tên khi lập hoặc sửa cuộc họp.</summary>
    Lead,
    Individual,
    Department,
    Group,
    Role,

    /// <summary>Nhân viên tự đăng ký họp mở.</summary>
    SelfRegistered,

    /// <summary>Người dự thay, khi chủ trì hoặc thư ký đồng ý đề nghị cử người thay.</summary>
    Substitute,

    /// <summary>Có mặt tại cuộc họp mời nhưng chưa có tên: thư ký thêm vào danh sách khi quét mã cá nhân (quyết định 85b).</summary>
    WalkIn,
}

/// <summary>Trả lời của người được mời.</summary>
public enum MeetingResponse
{
    Pending,
    Accepted,
    Declined,

    /// <summary>Đã cử người khác dự thay (chủ trì hoặc thư ký đã đồng ý).</summary>
    Replaced,
}

/// <summary>Đề nghị cử người thay của người được mời.</summary>
public enum MeetingSubstituteStatus
{
    None,
    Pending,
    Approved,
    Rejected,
}

/// <summary>Điểm danh của một người trong cuộc họp (quyết định 85b).</summary>
public enum MeetingAttendance
{
    NotChecked,

    /// <summary>Có mặt; đến sau giờ họp quá số phút cho phép (<see cref="Meeting.LateAfterMinutes"/>) là đi trễ.</summary>
    Present,

    /// <summary>Vắng: thư ký ghi trên danh sách.</summary>
    Absent,
}

/// <summary>Cách điểm danh có mặt.</summary>
public enum MeetingCheckInMethod
{
    None,

    /// <summary>Người dự quét mã QR của cuộc họp (màn hình phòng họp, mã thư ký mở trên máy chiếu) bằng điện thoại đã đăng ký.</summary>
    RoomCode,

    /// <summary>Thư ký quét mã cá nhân trên điện thoại của người dự.</summary>
    PersonalCode,

    /// <summary>Thư ký điểm danh trên danh sách.</summary>
    Secretary,
}

/// <summary>Lặp lại cuộc họp định kỳ.</summary>
public enum MeetingRepeat
{
    None,

    /// <summary>Cùng thứ trong tuần, mỗi 1–4 tuần.</summary>
    Weekly,

    /// <summary>Cùng ngày trong tháng (tháng không có ngày đó thì ngày cuối tháng).</summary>
    Monthly,
}

/// <summary>Biên bản cuộc họp (quyết định 85c): thư ký ghi, chủ trì duyệt.</summary>
public enum MeetingMinutesStatus
{
    /// <summary>Thư ký đang ghi (cả khi chủ trì trả lại hoặc mở lại).</summary>
    Draft,

    /// <summary>Đã gửi, chờ chủ trì duyệt: thư ký không sửa được.</summary>
    Submitted,

    /// <summary>Chủ trì đã duyệt: khóa, người có tên trong cuộc họp xem được.</summary>
    Approved,
}

/// <summary>Việc giao sau họp (quyết định 85c).</summary>
public enum MeetingTaskStatus
{
    /// <summary>Mới giao, người nhận chưa ghi tiến độ.</summary>
    Assigned,

    /// <summary>Người nhận đã ghi tiến độ hoặc bị trả lại.</summary>
    InProgress,

    /// <summary>Người nhận báo xong, chờ chủ trì, thư ký xác nhận.</summary>
    Reported,

    /// <summary>Đã xác nhận hoàn thành.</summary>
    Done,

    Cancelled,
}

/// <summary>Một mốc trong lịch sử của việc giao sau họp.</summary>
public enum MeetingTaskEventKind
{
    Assigned,
    Edited,
    Progress,
    Reported,
    Returned,
    Confirmed,
    Cancelled,
}

/// <summary>Tên tiếng Việt của các giá trị dùng trong câu báo.</summary>
public static class MeetingLabels
{
    public static string Response(MeetingResponse response) => response switch
    {
        MeetingResponse.Pending => "Chưa trả lời",
        MeetingResponse.Accepted => "Tham dự",
        MeetingResponse.Declined => "Vắng",
        MeetingResponse.Replaced => "Cử người thay",
        _ => response.ToString(),
    };

    public static string RoomStatus(MeetingRoomStatus status) => status switch
    {
        MeetingRoomStatus.None => "Không dùng phòng họp",
        MeetingRoomStatus.Pending => "Chờ Phòng HCQT duyệt",
        MeetingRoomStatus.Approved => "Đã duyệt",
        MeetingRoomStatus.Rejected => "Không duyệt",
        _ => status.ToString(),
    };
}
