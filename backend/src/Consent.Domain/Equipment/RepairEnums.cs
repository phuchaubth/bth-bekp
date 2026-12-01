namespace Consent.Domain.Equipment;

/// <summary>Mức ưu tiên của phiếu sửa chữa (quyết định 70); hạn xử lý theo mức (tham số SLA).</summary>
public enum RepairPriority
{
    Low,
    Medium,
    High,
    Emergency,
}

/// <summary>
/// Trạng thái phiếu sửa chữa, như ứng dụng Quản lý trang thiết bị CNTT: Mới → Đã tiếp nhận → Đang xử lý ⇄ (Chờ linh kiện | Gửi hãng)
/// → Hoàn thành → Đã nghiệm thu; khoa không đồng ý thì trả lại (về Đang xử lý); hủy khi báo nhầm.
/// </summary>
public enum RepairStatus
{
    New,
    Received,
    InProgress,
    WaitingParts,
    SentToVendor,
    Completed,
    Accepted,
    Cancelled,
}

/// <summary>Hình thức xử lý.</summary>
public enum RepairMethod
{
    InHouse,
    Warranty,
    Outsourced,
}

/// <summary>Nhóm nguyên nhân hỏng (thống kê, đề nghị thay thế).</summary>
public enum RepairCause
{
    Hardware,
    Software,
    User,
    Power,
    Network,
    Malware,
    Environment,
    Consumables,
    Other,
}

/// <summary>Hành động khắc phục chính.</summary>
public enum RepairAction
{
    FixOnSite,
    ReplacePart,
    Reinstall,
    Reconfigure,
    Clean,
    Guide,
    SendToVendor,
    ReplaceDevice,
    Other,
}

/// <summary>Loại dòng nhật ký của phiếu sửa chữa.</summary>
public enum RepairEntryKind
{
    Reported,
    Received,
    Started,
    Paused,
    Completed,
    Accepted,
    Returned,
    Cancelled,
}

/// <summary>Tên tiếng Việt (nhật ký phiếu, lý lịch thiết bị, thông báo lỗi).</summary>
public static class RepairLabels
{
    public static string Priority(RepairPriority priority) => priority switch
    {
        RepairPriority.Low => "Thấp",
        RepairPriority.Medium => "Trung bình",
        RepairPriority.High => "Cao",
        RepairPriority.Emergency => "Khẩn cấp",
        _ => priority.ToString(),
    };

    public static string Status(RepairStatus status) => status switch
    {
        RepairStatus.New => "Mới",
        RepairStatus.Received => "Đã tiếp nhận",
        RepairStatus.InProgress => "Đang xử lý",
        RepairStatus.WaitingParts => "Chờ linh kiện",
        RepairStatus.SentToVendor => "Gửi hãng/bảo hành",
        RepairStatus.Completed => "Hoàn thành",
        RepairStatus.Accepted => "Đã nghiệm thu",
        RepairStatus.Cancelled => "Đã hủy",
        _ => status.ToString(),
    };

    public static string Method(RepairMethod method) => method switch
    {
        RepairMethod.InHouse => "Tự sửa (Phòng CNTT)",
        RepairMethod.Warranty => "Bảo hành hãng",
        RepairMethod.Outsourced => "Thuê ngoài",
        _ => method.ToString(),
    };

    public static string Cause(RepairCause cause) => cause switch
    {
        RepairCause.Hardware => "Phần cứng hỏng, hao mòn",
        RepairCause.Software => "Phần mềm, hệ điều hành",
        RepairCause.User => "Thao tác người dùng",
        RepairCause.Power => "Nguồn điện",
        RepairCause.Network => "Mạng, kết nối",
        RepairCause.Malware => "Virus, mã độc",
        RepairCause.Environment => "Môi trường (nhiệt, ẩm, bụi)",
        RepairCause.Consumables => "Vật tư tiêu hao (mực, giấy…)",
        RepairCause.Other => "Khác, không xác định",
        _ => cause.ToString(),
    };

    public static string Action(RepairAction action) => action switch
    {
        RepairAction.FixOnSite => "Sửa, cân chỉnh tại chỗ",
        RepairAction.ReplacePart => "Thay linh kiện",
        RepairAction.Reinstall => "Cài đặt lại, cập nhật phần mềm",
        RepairAction.Reconfigure => "Cấu hình lại",
        RepairAction.Clean => "Vệ sinh, bảo dưỡng",
        RepairAction.Guide => "Hướng dẫn người dùng",
        RepairAction.SendToVendor => "Gửi hãng, bảo hành",
        RepairAction.ReplaceDevice => "Thay thiết bị khác",
        RepairAction.Other => "Khác",
        _ => action.ToString(),
    };
}
