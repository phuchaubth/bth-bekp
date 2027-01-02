using Consent.Domain.Equipment;

namespace Consent.Application.Equipment;

/// <summary>Kho dữ liệu hao mòn tài sản cố định (quyết định 91).</summary>
public interface IDepreciationRepository
{
    void Add(DepreciationRegulation regulation);

    void Remove(DepreciationRegulation regulation);

    void Add(DepreciationCategory category);

    void Remove(DepreciationCategory category);

    void Add(DepreciationTypeMapping mapping);

    void Remove(DepreciationTypeMapping mapping);

    void Add(AssetFinance finance);

    void Add(AssetCostChange change);

    void Remove(AssetCostChange change);

    void Add(DepreciationPeriod period);

    void Remove(DepreciationPeriod period);

    void AddLines(IEnumerable<DepreciationLine> lines);

    void RemoveLines(IEnumerable<DepreciationLine> lines);

    /// <summary>Mọi bộ quy định (để sửa: thay đổi được lưu khi ghi).</summary>
    Task<IReadOnlyList<DepreciationRegulation>> ListRegulationsAsync(CancellationToken cancellationToken);

    /// <summary>Danh mục loại tài sản của một bộ quy định, theo thứ tự (để sửa).</summary>
    Task<IReadOnlyList<DepreciationCategory>> ListCategoriesAsync(Guid regulationId, CancellationToken cancellationToken);

    /// <summary>Loại thiết bị đã gắn loại tài sản trong một bộ quy định (để sửa).</summary>
    Task<IReadOnlyList<DepreciationTypeMapping>> ListMappingsAsync(Guid regulationId, CancellationToken cancellationToken);

    /// <summary>Mọi kỳ hao mòn, năm mới nhất trước (để sửa).</summary>
    Task<IReadOnlyList<DepreciationPeriod>> ListPeriodsAsync(CancellationToken cancellationToken);

    /// <summary>Các dòng của một kỳ, chỉ đọc.</summary>
    Task<IReadOnlyList<DepreciationLine>> ListLinesAsync(Guid periodId, CancellationToken cancellationToken);

    /// <summary>Các dòng của một kỳ để thay khi tính lại.</summary>
    Task<IReadOnlyList<DepreciationLine>> ListLinesForUpdateAsync(Guid periodId, CancellationToken cancellationToken);

    /// <summary>Các dòng hao mòn của một tài sản qua các năm, năm mới nhất trước, chỉ đọc.</summary>
    Task<IReadOnlyList<DepreciationLine>> ListLinesForAssetAsync(Guid assetId, CancellationToken cancellationToken);

    Task<AssetFinance?> GetFinanceAsync(Guid assetId, CancellationToken cancellationToken);

    /// <summary>Thông tin ghi sổ của các tài sản (để sửa khi nhập Excel).</summary>
    Task<IReadOnlyList<AssetFinance>> ListFinancesForUpdateAsync(IReadOnlyCollection<Guid> assetIds, CancellationToken cancellationToken);

    /// <summary>Thông tin ghi sổ của mọi tài sản, chỉ đọc.</summary>
    Task<IReadOnlyList<AssetFinance>> ListFinancesAsync(CancellationToken cancellationToken);

    /// <summary>Các lần thay đổi nguyên giá (của một tài sản, hoặc mọi tài sản), cũ trước, chỉ đọc.</summary>
    Task<IReadOnlyList<AssetCostChange>> ListCostChangesAsync(Guid? assetId, CancellationToken cancellationToken);

    Task<AssetCostChange?> GetCostChangeAsync(Guid id, CancellationToken cancellationToken);

    /// <summary>Mọi tài sản kể cả đã thanh lý, chỉ đọc.</summary>
    Task<IReadOnlyList<Asset>> ListAllAssetsAsync(CancellationToken cancellationToken);

    /// <summary>Ngày thanh lý, ghi giảm của các tài sản đã thanh lý.</summary>
    Task<IReadOnlyDictionary<Guid, DateOnly>> ListDisposedOnAsync(CancellationToken cancellationToken);
}

public sealed record DepreciationCategoryDto(Guid Id, string Code, string Name, string GroupName, int? LifeYears, decimal? RatePercent, int SortOrder);

public sealed record DepreciationRegulationDto(
    Guid Id,
    string Name,
    string? DocumentNumber,
    DateOnly EffectiveFrom,
    int AppliesFromYear,
    int? AppliesToYear,
    decimal MinCost,
    int MinLifeYears,
    DepreciationTransitionMethod TransitionMethod,
    string? Note,
    int CategoryCount,
    bool Locked,
    IReadOnlyList<int> ClosedYears);

/// <summary>Loại thiết bị và loại tài sản đã gắn trong bộ quy định (<c>null</c> là chưa gắn).</summary>
public sealed record DepreciationTypeMappingDto(Guid TypeId, string TypeCode, string TypeName, EquipmentGroup Group, bool IsActive, Guid? CategoryId);

public sealed record DepreciationRegulationDetailDto(
    DepreciationRegulationDto Regulation,
    IReadOnlyList<DepreciationCategoryDto> Categories,
    IReadOnlyList<DepreciationTypeMappingDto> Mappings,
    bool CanManage);

/// <param name="CopyFromId">Chép danh mục loại tài sản và cách gắn loại thiết bị từ bộ quy định này.</param>
public sealed record SaveDepreciationRegulationRequest(
    string? Name,
    string? DocumentNumber,
    DateOnly EffectiveFrom,
    int AppliesFromYear,
    decimal MinCost,
    int MinLifeYears,
    DepreciationTransitionMethod TransitionMethod,
    string? Note,
    Guid? CopyFromId = null);

public sealed record SaveDepreciationCategoryRequest(string? Code, string? Name, string? GroupName, int? LifeYears, decimal? RatePercent, int SortOrder);

public sealed record DepreciationMappingItem(Guid TypeId, Guid? CategoryId);

public sealed record SaveDepreciationMappingsRequest(IReadOnlyList<DepreciationMappingItem>? Items);

public sealed record DepreciationPeriodDto(
    int Year,
    DepreciationPeriodStatus Status,
    Guid RegulationId,
    string RegulationName,
    DateTimeOffset ComputedAtUtc,
    string ComputedByName,
    DateTimeOffset? ClosedAtUtc,
    string? ClosedByName,
    DateTimeOffset? ReopenedAtUtc,
    string? ReopenedByName,
    string? ReopenReason);

public sealed record DepreciationLineDto(
    Guid AssetId,
    string AssetCode,
    string AssetName,
    Guid? DepartmentId,
    string DepartmentName,
    string TypeName,
    EquipmentGroup Group,
    AssetClassification Classification,
    string? CategoryCode,
    string? CategoryName,
    string? CategoryGroup,
    int? StartYear,
    int? LifeYears,
    decimal? RatePercent,
    decimal Cost,
    decimal CostIncrease,
    decimal CostDecrease,
    decimal OpeningAccumulated,
    decimal AnnualAmount,
    decimal Amount,
    decimal ClosingAccumulated,
    decimal RemainingValue,
    DepreciationBasis Basis,
    string? Issue);

/// <summary>Một dòng cộng (theo nhóm tài sản hoặc theo khoa/phòng).</summary>
public sealed record DepreciationTotalDto(string Name, int Count, decimal Cost, decimal OpeningAccumulated, decimal Amount, decimal ClosingAccumulated, decimal RemainingValue);

/// <summary>
/// Bảng tính hao mòn một năm: kỳ đã tính (<c>null</c> là chưa tính, số liệu là ước tính theo dữ liệu hiện tại), bộ quy định áp dụng,
/// tổng cộng, cộng theo nhóm tài sản và theo khoa/phòng, số công cụ dụng cụ không vào sổ, số dòng thiếu thông tin.
/// </summary>
public sealed record DepreciationYearDto(
    int Year,
    DepreciationPeriodDto? Period,
    Guid? RegulationId,
    string? RegulationName,
    bool Estimated,
    DepreciationTotalDto Total,
    IReadOnlyList<DepreciationTotalDto> ByCategoryGroup,
    IReadOnlyList<DepreciationTotalDto> ByDepartment,
    int ToolCount,
    int MissingCount,
    bool CanManage,
    bool CanCompute,
    string? ComputeBlockedReason);

public sealed record DepreciationLineQuery(
    string? Search,
    EquipmentGroup? Group,
    Guid? DepartmentId,
    string? CategoryGroup,
    DepreciationBasis? Basis,
    int Page,
    int PageSize);

public sealed record ReopenDepreciationRequest(string? Reason);

public sealed record AssetCostChangeDto(
    Guid Id,
    DateOnly ChangedOn,
    CostChangeReason Reason,
    decimal Amount,
    decimal CostBefore,
    decimal CostAfter,
    string? DocumentNumber,
    string? Note,
    string RecordedByName,
    DateTimeOffset RecordedAtUtc,
    bool CanDelete);

public sealed record AssetFinanceDto(
    AssetAccountingKind Kind,
    string? CategoryCode,
    int? LifeYears,
    int? StartYear,
    int? OpeningYear,
    decimal? OpeningAccumulated,
    string? Note);

/// <summary>Số liệu hao mòn một năm của một tài sản trên hồ sơ (năm đã chốt, đã tính chưa chốt, hoặc ước tính).</summary>
public sealed record AssetDepreciationYearDto(int Year, bool Closed, bool Estimated, DepreciationLineDto Line);

/// <summary>Thẻ ghi sổ của một tài sản: phân loại theo bộ quy định năm nay, thông tin ghi sổ, thay đổi nguyên giá, hao mòn qua các năm.</summary>
public sealed record AssetDepreciationDto(
    Guid AssetId,
    string AssetCode,
    string AssetName,
    decimal Cost,
    int Year,
    string? RegulationName,
    AssetClassification? Classification,
    DepreciationLineDto? Current,
    AssetFinanceDto Finance,
    IReadOnlyList<AssetCostChangeDto> CostChanges,
    IReadOnlyList<AssetDepreciationYearDto> Years,
    IReadOnlyList<DepreciationCategoryDto> Categories,
    int? LastClosedYear,
    bool CanManage);

/// <param name="Cost">Nguyên giá theo sổ kế toán; trống là giữ nguyên. Tài sản đã có năm chốt thì đổi nguyên giá bằng "Thay đổi nguyên giá".</param>
public sealed record SaveAssetFinanceRequest(
    AssetAccountingKind Kind,
    string? CategoryCode,
    int? LifeYears,
    int? StartYear,
    int? OpeningYear,
    decimal? OpeningAccumulated,
    decimal? Cost,
    string? Note);

public sealed record AddCostChangeRequest(DateOnly ChangedOn, CostChangeReason Reason, decimal Amount, string? DocumentNumber, string? Note);

/// <summary>Tài sản cần chú ý: đã tính đủ hao mòn còn sử dụng, hoặc sắp hết thời gian sử dụng.</summary>
public sealed record DepreciationAlertDto(
    Guid AssetId,
    string AssetCode,
    string AssetName,
    string DepartmentName,
    string TypeName,
    EquipmentGroup Group,
    string? CategoryName,
    int? StartYear,
    int? LifeYears,
    int? EndYear,
    decimal Cost,
    decimal RemainingValue,
    bool FullyDepreciated);

public sealed record DepreciationAlertsDto(int Year, int FullyDepreciatedCount, int ExpiringCount, IReadOnlyList<DepreciationAlertDto> Items);
