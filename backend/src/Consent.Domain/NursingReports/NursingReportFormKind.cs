namespace Consent.Domain.NursingReports;

/// <summary>
/// Mẫu báo cáo công tác điều dưỡng của một khoa (quyết định 131). Phòng Điều dưỡng chọn cho từng khoa ở "Khoa báo cáo và số
/// giường"; khoa chưa chọn dùng mẫu Lâm sàng. Giá trị 0 là Lâm sàng để khoa và báo cáo có từ trước giữ nguyên mẫu.
/// </summary>
public enum NursingReportFormKind
{
    /// <summary>Mẫu khoa lâm sàng (quyết định 31), mặc định.</summary>
    Clinical = 0,

    /// <summary>Mẫu khoa Khám bệnh: không có mục ADR và mục số lượng NB nội trú, có hai bảng số liệu theo khoa.</summary>
    Outpatient = 1,

    /// <summary>Mẫu khoa Điều trị ban ngày: mẫu lâm sàng, dòng "NB còn sau 16h00" chia thêm nhóm.</summary>
    DayTreatment = 2,

    /// <summary>Mẫu bộ phận Thủ thuật (quyết định 168): chỉ có nhân sự, theo dõi người bệnh, chiết tách, thủ thuật; không có mục IV, V, VI.</summary>
    Procedure = 3,
}
