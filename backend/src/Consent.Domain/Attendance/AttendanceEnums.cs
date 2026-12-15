namespace Consent.Domain.Attendance;

/// <summary>
/// Nhóm của ký hiệu chấm công, theo các cột tổng của bảng chấm công bệnh viện (quyết định 81, mẫu T10.26): mỗi ô là nửa ngày, ngày
/// công của một nhóm là số ô có ký hiệu thuộc nhóm chia 2.
/// </summary>
public enum AttendanceCategory
{
    /// <summary>Ngày công hưởng lương thời gian (X, ĐH).</summary>
    TimeWork,

    /// <summary>Số ngày công trực 24/24 (T, T1, T2).</summary>
    Duty24,

    /// <summary>Số ngày công trực ca 1, 2 và trực hành chánh (N, Đ, HC và các biến thể, T16).</summary>
    DutyShift,

    /// <summary>Số ngày nghỉ bù, bù lễ (B, B1, BL).</summary>
    CompensatoryRest,

    /// <summary>Nghỉ việc riêng hưởng nguyên lương (P, Pdd, Pc, Ptg).</summary>
    PaidPersonalLeave,

    /// <summary>Hội nghị, công tác, ngày lễ, ngày học có tham gia công tác (L, CT, HN, H).</summary>
    PaidOther,

    /// <summary>Đi học không làm việc (H1).</summary>
    StudyNoWork,

    /// <summary>Nghỉ việc riêng không lương (NKL).</summary>
    UnpaidLeave,

    /// <summary>Nghỉ việc hưởng BHXH (O, CO, TS, DS, KT).</summary>
    SocialInsurance,

    /// <summary>Không tính công (CK chuyển khoa).</summary>
    NotCounted,
}

/// <summary>Loại ngày để chọn biến thể ký hiệu trực: ngày thường (T), cuối tuần (T1), ngày lễ (T2).</summary>
public enum AttendanceDayKind
{
    /// <summary>Ký hiệu dùng cho mọi ngày (không có biến thể theo ngày).</summary>
    Any,

    Weekday,

    Weekend,

    Holiday,
}

/// <summary>Buổi của ô chấm công: mỗi ngày hai ô Sáng (S), Chiều (C) như mẫu.</summary>
public enum AttendanceHalf
{
    Morning,

    Afternoon,
}

/// <summary>Bảng chấm công của khoa trong kỳ: khoa ghi (Nháp), gửi Phòng TCCB (Đã gửi), Phòng TCCB duyệt và khóa (Đã duyệt).</summary>
public enum AttendanceSheetStatus
{
    Draft,

    Submitted,

    Approved,
}

/// <summary>Buổi được đề nghị sửa công.</summary>
public enum AttendanceCorrectionPart
{
    Morning,

    Afternoon,

    WholeDay,
}

public enum AttendanceCorrectionStatus
{
    Pending,

    Approved,

    Rejected,

    Cancelled,
}
