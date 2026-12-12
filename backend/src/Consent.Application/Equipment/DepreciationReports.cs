using Consent.Application.Settings;

namespace Consent.Application.Equipment;

/// <summary>Dựng PDF bảng tính hao mòn năm và thẻ tài sản cố định (tầng Infrastructure).</summary>
public interface IDepreciationPdfRenderer
{
    byte[] RenderYear(DepreciationYearDocument document);

    byte[] RenderCard(AssetCardDocument document);
}

/// <summary>Một nhóm tài sản trên bảng tính hao mòn: các dòng và dòng cộng của nhóm.</summary>
public sealed record DepreciationDocumentGroup(string Name, IReadOnlyList<DepreciationLineDto> Lines, DepreciationTotalDto Total);

/// <summary>
/// Bảng tính hao mòn tài sản cố định một năm để in PDF (quyết định 91): tên đơn vị lấy ở Cấu hình hệ thống; các dòng xếp theo nhóm tài
/// sản, có cộng từng nhóm, tổng cộng và bảng cộng theo khoa/phòng; <paramref name="StatusText"/> in chữ đỏ khi năm chưa chốt.
/// </summary>
public sealed record DepreciationYearDocument(
    string ParentAgency,
    string HospitalName,
    LogoImage? Logo,
    int Year,
    string RegulationName,
    string? StatusText,
    IReadOnlyList<DepreciationDocumentGroup> Groups,
    DepreciationTotalDto Total,
    IReadOnlyList<DepreciationTotalDto> ByDepartment,
    IReadOnlyList<string> Notes,
    IReadOnlyList<string> Signers,
    string PrintedText);

/// <summary>Một dòng thông tin chung trên thẻ tài sản cố định (nhãn, giá trị).</summary>
public sealed record AssetCardField(string Label, string Value);

/// <summary>Một năm trên thẻ: nguyên giá cuối năm, hao mòn trong năm, lũy kế, giá trị còn lại, ghi chú (đã chốt, chưa chốt, ước tính).</summary>
public sealed record AssetCardYear(int Year, decimal Cost, decimal Amount, decimal ClosingAccumulated, decimal RemainingValue, string Note);

/// <summary>Một lần thay đổi nguyên giá trên thẻ.</summary>
public sealed record AssetCardChange(DateOnly ChangedOn, string Reason, decimal Amount, decimal CostAfter, string? DocumentNumber);

/// <summary>Thẻ tài sản cố định của một tài sản để in PDF: thông tin chung, thay đổi nguyên giá, hao mòn qua các năm.</summary>
public sealed record AssetCardDocument(
    string ParentAgency,
    string HospitalName,
    LogoImage? Logo,
    string AssetCode,
    string AssetName,
    IReadOnlyList<AssetCardField> Fields,
    IReadOnlyList<AssetCardChange> Changes,
    IReadOnlyList<AssetCardYear> Years,
    IReadOnlyList<string> Signers,
    string PrintedText);

/// <summary>Nhập số dư đầu kỳ từ Excel: nội dung file .xlsx dạng Base64; hao mòn lũy kế trong file là số đến 31/12 năm <paramref name="OpeningYear"/>.</summary>
public sealed record ImportBalancesRequest(string? FileName, string? ContentBase64, int OpeningYear, bool Commit);

/// <summary>Nguyên giá và thông tin ghi sổ hiện có của một tài sản (trang Nguyên giá và số dư, file Excel số dư).</summary>
public sealed record AssetBalanceDto(
    Guid AssetId,
    string AssetCode,
    string AssetName,
    string DepartmentName,
    string TypeName,
    Domain.Equipment.EquipmentGroup Group,
    decimal Cost,
    int? StartYear,
    int? OpeningYear,
    decimal? OpeningAccumulated,
    string? CategoryCode,
    int? LifeYears,
    bool Special,
    bool Locked);
