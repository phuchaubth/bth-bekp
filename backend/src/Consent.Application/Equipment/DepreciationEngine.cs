using Consent.Domain.Equipment;

namespace Consent.Application.Equipment;

/// <summary>Dữ liệu để dựng bảng tính hao mòn một năm.</summary>
/// <param name="PreviousLines">Dòng của kỳ năm liền trước theo tài sản (trống là chưa có kỳ năm trước).</param>
/// <param name="PreviousSameRegulation">Kỳ năm liền trước tính theo cùng bộ quy định.</param>
public sealed record DepreciationContext(
    int Year,
    DepreciationRegulation Regulation,
    IReadOnlyList<DepreciationCategory> Categories,
    IReadOnlyList<DepreciationTypeMapping> Mappings,
    IReadOnlyDictionary<Guid, EquipmentType> Types,
    IReadOnlyDictionary<Guid, string> DepartmentNames,
    IReadOnlyDictionary<Guid, AssetFinance> Finances,
    ILookup<Guid, AssetCostChange> CostChanges,
    IReadOnlyDictionary<Guid, DateOnly> DisposedOn,
    IReadOnlyDictionary<Guid, DepreciationLine> PreviousLines,
    bool PreviousSameRegulation);

/// <summary>Kết quả dựng bảng tính: các dòng vào sổ tài sản cố định và số công cụ, dụng cụ không vào sổ.</summary>
public sealed record DepreciationSheet(IReadOnlyList<DepreciationLineData> Lines, int ToolCount);

/// <summary>
/// Dựng bảng tính hao mòn một năm từ hồ sơ tài sản (quyết định 91): phân loại theo bộ quy định của năm (tài sản cố định, công cụ dụng
/// cụ, đặc thù), lấy loại tài sản theo loại thiết bị hoặc theo lựa chọn riêng của tài sản, nguyên giá cuối năm theo các lần thay đổi
/// nguyên giá, hao mòn lũy kế đầu năm theo dòng năm trước hoặc số dư đầu kỳ, rồi tính bằng <see cref="DepreciationCalculator"/>.
/// </summary>
public static class DepreciationEngine
{
    public static DepreciationSheet Build(DepreciationContext context, IEnumerable<Asset> assets)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(assets);
        var byCode = context.Categories.ToDictionary(c => c.Code, StringComparer.Ordinal);
        var byId = context.Categories.ToDictionary(c => c.Id);
        var byType = context.Mappings
            .Where(m => byId.ContainsKey(m.CategoryId))
            .GroupBy(m => m.EquipmentTypeId)
            .ToDictionary(g => g.Key, g => byId[g.First().CategoryId]);
        var lines = new List<DepreciationLineData>();
        var tools = 0;
        foreach (var asset in assets.OrderBy(a => a.Code, StringComparer.Ordinal))
        {
            var line = BuildLine(context, asset, byCode, byType, out var isTool);
            if (isTool)
            {
                tools++;
            }
            else if (line is not null)
            {
                lines.Add(line);
            }
        }

        return new DepreciationSheet(lines, tools);
    }

    /// <summary>Năm bắt đầu tính hao mòn: năm Phòng TCKT ghi, không có thì năm đưa vào sử dụng, không có thì năm mua.</summary>
    public static int? StartYear(Asset asset, AssetFinance? finance)
    {
        ArgumentNullException.ThrowIfNull(asset);
        return finance?.StartYear ?? (asset.InServiceDate ?? asset.PurchaseDate)?.Year;
    }

    private static DepreciationLineData? BuildLine(
        DepreciationContext context,
        Asset asset,
        Dictionary<string, DepreciationCategory> byCode,
        Dictionary<Guid, DepreciationCategory> byType,
        out bool isTool)
    {
        isTool = false;
        var year = context.Year;
        context.Finances.TryGetValue(asset.Id, out var finance);
        var startYear = StartYear(asset, finance);
        int? disposedYear = asset.IsDisposed
            ? (context.DisposedOn.TryGetValue(asset.Id, out var disposedOn) ? disposedOn.Year : asset.UpdatedAtUtc.Year)
            : null;
        if (disposedYear < year || startYear > year)
        {
            return null;
        }

        var changes = context.CostChanges[asset.Id].ToList();
        var cost = asset.Cost - changes.Where(c => c.ChangedOn.Year > year).Sum(c => c.Amount);
        var inYear = changes.Where(c => c.ChangedOn.Year == year).ToList();
        var increase = inYear.Where(c => c.Amount > 0).Sum(c => c.Amount);
        var decrease = -inYear.Where(c => c.Amount < 0).Sum(c => c.Amount);
        if (startYear == year)
        {
            // Tài sản mới trong năm: nguyên giá ban đầu là số tăng trong năm.
            increase += cost - inYear.Sum(c => c.Amount);
        }

        if (disposedYear == year)
        {
            decrease += cost;
        }

        var category = finance?.CategoryCode is { } code && byCode.TryGetValue(code, out var chosen)
            ? chosen
            : byType.GetValueOrDefault(asset.TypeId);
        var life = finance?.LifeYears ?? category?.LifeYears;
        var rate = finance?.LifeYears is null ? category?.RatePercent : null;
        var shownRate = rate ?? (life is { } years ? DepreciationCategory.DefaultRate(years) : (decimal?)null);
        var special = finance?.Kind == AssetAccountingKind.Special;
        context.PreviousLines.TryGetValue(asset.Id, out var previous);
        var opening = previous?.ClosingAccumulated
            ?? (finance is { OpeningYear: { } openingYear, OpeningAccumulated: { } accumulated } && openingYear == year - 1 ? accumulated : (decimal?)null);

        DepreciationLineData Line(AssetClassification classification, decimal prior, decimal annual, decimal amount, DepreciationBasis basis, string? issue) =>
            new(
                asset.Id,
                asset.Code,
                asset.Name,
                asset.DepartmentId,
                AssetService.DepartmentName(asset.DepartmentId, context.DepartmentNames) ?? EquipmentText.Warehouse,
                context.Types.TryGetValue(asset.TypeId, out var type) ? type.Name : string.Empty,
                context.Types.TryGetValue(asset.TypeId, out var groupType) ? groupType.Group : EquipmentGroup.It,
                classification,
                category?.Code,
                category?.Name,
                category?.GroupName,
                startYear,
                life,
                shownRate,
                cost,
                increase,
                decrease,
                prior,
                annual,
                amount,
                basis,
                issue);

        if (special)
        {
            return Line(AssetClassification.Special, opening ?? 0, 0, 0, DepreciationBasis.Special, null);
        }

        if (cost < context.Regulation.MinCost || life < context.Regulation.MinLifeYears)
        {
            isTool = true;
            return null;
        }

        DepreciationLineData Missing(string issue) => Line(AssetClassification.FixedAsset, opening ?? 0, 0, 0, DepreciationBasis.Missing, issue);

        if (category is null)
        {
            return Missing("Loại thiết bị chưa gắn loại tài sản trong bộ quy định; gắn ở thẻ Bộ quy định hoặc chọn riêng cho tài sản.");
        }

        if (life is not { } lifeYears)
        {
            return Missing("Loại tài sản không có thời gian sử dụng chung: nhập thời gian sử dụng riêng cho tài sản.");
        }

        if (startYear is not { } start)
        {
            return Missing("Chưa có ngày đưa vào sử dụng (hoặc ngày mua); nhập năm bắt đầu tính hao mòn.");
        }

        if (opening is null && start < year)
        {
            return Missing($"Chưa nhập hao mòn lũy kế đến 31/12/{year - 1} (số dư đầu kỳ).");
        }

        var prior = opening ?? 0;
        if (prior > cost)
        {
            return Missing("Hao mòn lũy kế đầu năm lớn hơn nguyên giá; kiểm tra số dư đầu kỳ và nguyên giá.");
        }

        if (disposedYear == year)
        {
            return Line(AssetClassification.FixedAsset, prior, 0, 0, DepreciationBasis.Disposed, null);
        }

        if (asset.Status == AssetStatus.PendingDisposal)
        {
            return Line(AssetClassification.FixedAsset, prior, 0, 0, DepreciationBasis.NotUsable, null);
        }

        var outcome = DepreciationCalculator.Compute(new DepreciationInput(
            year,
            start,
            lifeYears,
            rate,
            cost,
            prior,
            category.Code,
            previous is not null && context.PreviousSameRegulation
                ? new DepreciationPrevious(previous.Cost, previous.LifeYears, previous.CategoryCode, previous.AnnualAmount, previous.Basis)
                : null,
            context.Regulation.TransitionMethod,
            changes.Any(c => c.ChangedOn.Year <= year && c.ChangedOn.Year < start + lifeYears)));
        return Line(AssetClassification.FixedAsset, prior, outcome.AnnualAmount, outcome.Amount, outcome.Basis, null);
    }
}
