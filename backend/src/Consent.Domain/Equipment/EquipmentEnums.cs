namespace Consent.Domain.Equipment;

/// <summary>
/// Nhóm thiết bị (quyết định 74, 76): phân hệ quản lý thiết bị CNTT (Phòng CNTT), thiết bị y tế (Phòng Vật tư – Thiết bị y tế) và
/// tài sản, thiết bị của Phòng Hành chính quản trị. Mỗi loại thiết bị thuộc một nhóm; tài sản thuộc nhóm của loại. Lưu trong CSDL
/// theo tên (chuỗi), thêm nhóm không cần migration.
/// </summary>
public enum EquipmentGroup
{
    /// <summary>Thiết bị công nghệ thông tin.</summary>
    It,

    /// <summary>Thiết bị y tế.</summary>
    Medical,

    /// <summary>
    /// Tài sản, thiết bị do Phòng Hành chính quản trị (HCQT) quản lý (quyết định 76): điều hòa, máy phát điện, thang máy, xe ô tô,
    /// bàn ghế, tủ…
    /// </summary>
    Facility,
}

/// <summary>
/// Trạng thái tài sản (quyết định 70). Người quản lý chỉ chọn được ba trạng thái đầu khi lập, sửa hồ sơ; các trạng thái còn lại
/// do nghiệp vụ đặt (phiếu sửa chữa, thanh lý) để không lệch với phiếu đang mở.
/// </summary>
public enum AssetStatus
{
    /// <summary>Trong kho Phòng CNTT hoặc kho của khoa, chưa giao sử dụng.</summary>
    InStock,

    /// <summary>Đang sử dụng tại khoa.</summary>
    InUse,

    /// <summary>Hỏng, chưa sửa hoặc không sửa được.</summary>
    Broken,

    /// <summary>Đang có phiếu sửa chữa mở.</summary>
    UnderRepair,

    /// <summary>Nằm trong đề xuất thanh lý chưa hoàn tất.</summary>
    PendingDisposal,

    /// <summary>Đã thanh lý (ghi giảm): không sửa, không điều chuyển được nữa.</summary>
    Disposed,
}

/// <summary>Loại sự kiện trên dòng thời gian của tài sản.</summary>
public enum AssetEventKind
{
    Created,
    Updated,
    ConfigurationChanged,
    StatusChanged,
    Repair,
    Maintenance,
    Transfer,
    Disposal,
    Inventory,

    /// <summary>Kiểm định, hiệu chuẩn, kiểm xạ: lập, sửa lịch và ghi kết quả (quyết định 74).</summary>
    Inspection,
}
