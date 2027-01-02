namespace Consent.Domain.Equipment;

/// <summary>
/// Bộ quy định mặc định khi cài phần mềm (quyết định 91): Thông tư 141/2025/TT-BTC, áp dụng từ năm tài chính 2026. Danh mục tài sản
/// cố định hữu hình chép đúng Phụ lục I của thông tư; tài sản cố định vô hình (sản phẩm phần mềm, vô hình khác) theo quy định của Ủy
/// ban nhân dân cấp tỉnh (khoản 2 Điều 13): 5 năm, 20%/năm. Phòng TCKT sửa được trên phần mềm khi chưa chốt năm nào.
/// </summary>
public static class DepreciationDefaults
{
    public const string Buildings = "Nhà, công trình xây dựng";
    public const string Structures = "Vật kiến trúc";
    public const string Cars = "Xe ô tô";
    public const string OtherVehicles = "Phương tiện vận tải khác (ngoài xe ô tô)";
    public const string Machinery = "Máy móc, thiết bị";
    public const string OtherTangible = "Tài sản cố định hữu hình khác";
    public const string Intangible = "Tài sản cố định vô hình";

    /// <summary>Mã loại "Máy vi tính, máy in…" (7 năm).</summary>
    public const string OfficeIt = "MM3";

    /// <summary>Mã loại "Máy móc, thiết bị chuyên dùng đã có quy định thời gian sử dụng tại pháp luật có liên quan".</summary>
    public const string Specialized = "MM4";

    /// <summary>Mã loại "Máy móc, thiết bị khác (bao gồm cả máy móc, thiết bị chuyên dùng khác)" (5 năm).</summary>
    public const string OtherMachinery = "MM5";

    public static DepreciationRegulationDetails Regulation { get; } = new(
        "Thông tư 141/2025/TT-BTC",
        "141/2025/TT-BTC",
        new DateOnly(2026, 1, 1),
        2026,
        10_000_000m,
        1,
        DepreciationTransitionMethod.RemainingValueOverRemainingYears,
        "Danh mục tài sản cố định hữu hình theo Phụ lục I Thông tư 141/2025/TT-BTC ngày 31/12/2025 của Bộ Tài chính. Tài sản cố định vô hình theo quy định của Ủy ban nhân dân cấp tỉnh.");

    public static IReadOnlyList<DepreciationCategoryDetails> Categories { get; } =
    [
        new("N1", "Biệt thự, công trình xây dựng cấp đặc biệt", Buildings, 80, 1.25m, 10),
        new("N2", "Nhà, công trình xây dựng cấp I", Buildings, 80, 1.25m, 20),
        new("N3", "Nhà, công trình xây dựng cấp II", Buildings, 50, 2m, 30),
        new("N4", "Nhà, công trình xây dựng cấp III", Buildings, 25, 4m, 40),
        new("N5", "Nhà, công trình xây dựng cấp IV", Buildings, 15, 6.67m, 50),
        new("VKT1", "Kho chứa, bể chứa, bãi đỗ, sân phơi, sân chơi, sân thể thao, bể bơi, công trình điện", Structures, 20, 5m, 60),
        new("VKT2", "Giếng khoan, giếng đào, tường rào và vật kiến trúc khác", Structures, 10, 10m, 70),
        new("OTO", "Xe ô tô", Cars, 15, 6.67m, 80),
        new("PTVT", "Phương tiện vận tải khác (ngoài xe ô tô)", OtherVehicles, 10, 10m, 90),
        new("MM1", "Bộ bàn ghế ngồi làm việc; bộ bàn ghế họp; bộ bàn ghế tiếp khách; giá đựng công văn đi, đến; thang máy; két sắt", Machinery, 10, 10m, 100),
        new("MM2", "Tủ đựng tài liệu; máy điều hòa không khí, máy bơm nước; bộ bàn ghế hội trường; bộ bàn ghế phòng ăn", Machinery, 8, 12.5m, 110),
        new(OfficeIt, "Máy vi tính để bàn; máy vi tính xách tay hoặc máy tính bảng; máy in; điện thoại cố định; máy scan tài liệu; máy hủy tài liệu; máy photocopy", Machinery, 7, 14.29m, 120),
        new(Specialized, "Máy móc, thiết bị chuyên dùng đã có quy định về thời gian sử dụng tại pháp luật có liên quan (nhập thời gian sử dụng cho từng tài sản)", Machinery, null, null, 130),
        new(OtherMachinery, "Máy móc, thiết bị khác (bao gồm cả máy móc, thiết bị chuyên dùng khác)", Machinery, 5, 20m, 140),
        new("HHK", "Tài sản cố định hữu hình khác", OtherTangible, 8, 12.5m, 150),
        new("VH-PM", "Sản phẩm phần mềm (phần mềm hệ thống, ứng dụng, công cụ, tiện ích, phần mềm khác)", Intangible, 5, 20m, 160),
        new("VH-K", "Tài sản cố định vô hình khác", Intangible, 5, 20m, 170),
    ];
}
