using Consent.Domain.Common;
using Consent.Domain.Equipment;
using Consent.Shared;

namespace Consent.Application.Equipment;

/// <summary>
/// Một dòng của file nhập nguyên giá và số dư đầu kỳ (đã đọc từ Excel). Ô trống (<c>null</c>) là giữ nguyên giá trị đang có của tài
/// sản; <paramref name="Special"/> đúng là tài sản cố định đặc thù, sai là tài sản thường.
/// </summary>
public sealed record BalanceImportRow(
    int Row,
    string? AssetCode,
    decimal? Cost,
    int? StartYear,
    decimal? OpeningAccumulated,
    string? CategoryCode,
    int? LifeYears,
    bool? Special);

/// <summary>Một dòng hợp lệ của file nhập số dư: giá trị sẽ ghi cho tài sản (sau khi giữ nguyên các ô trống).</summary>
public sealed record BalanceImportRowDto(
    int Row,
    string AssetCode,
    string AssetName,
    decimal Cost,
    int? StartYear,
    decimal? OpeningAccumulated,
    string? CategoryCode,
    int? LifeYears,
    bool Special);

/// <summary>
/// Kết quả kiểm tra hoặc nhập số dư: <paramref name="Committed"/> đúng khi đã ghi mọi dòng; <paramref name="OpeningYear"/> là năm của
/// hao mòn lũy kế đầu kỳ (lũy kế đến 31/12 năm đó).
/// </summary>
public sealed record BalanceImportResultDto(
    bool Committed,
    int RowCount,
    int OpeningYear,
    IReadOnlyList<AssetImportErrorDto> Errors,
    IReadOnlyList<BalanceImportRowDto> Rows);

/// <summary>Một dòng của file nhập danh mục loại tài sản (đã đọc từ Excel).</summary>
public sealed record CategoryImportRow(int Row, string? Code, string? Name, string? GroupName, int? LifeYears, decimal? RatePercent, int? SortOrder);

/// <summary>Kết quả kiểm tra hoặc nhập danh mục: số loại thêm mới, số loại cập nhật (theo mã).</summary>
public sealed record CategoryImportResultDto(
    bool Committed,
    int RowCount,
    int Added,
    int Updated,
    IReadOnlyList<AssetImportErrorDto> Errors,
    IReadOnlyList<DepreciationCategoryDto> Rows);

/// <summary>
/// Nhập nhiều dòng một lần cho hao mòn tài sản cố định (quyết định 91): nguyên giá và số dư đầu kỳ theo mã tài sản, danh mục loại tài sản
/// của một bộ quy định. Kiểm tra cả file trước: có lỗi thì không ghi dòng nào; không lỗi thì ghi tất cả trong một lần lưu.
/// </summary>
public sealed partial class DepreciationService
{
    /// <summary>Năm sớm nhất nhận làm năm của số dư đầu kỳ, năm bắt đầu tính hao mòn.</summary>
    public const int MinYear = 1950;

    internal const string ColumnAssetCode = "Mã tài sản";
    internal const string ColumnCost = "Nguyên giá";
    internal const string ColumnStartYear = "Năm bắt đầu tính hao mòn";
    internal const string ColumnOpening = "Hao mòn lũy kế đầu kỳ";
    internal const string ColumnCategory = "Mã loại tài sản riêng";
    internal const string ColumnLife = "Thời gian sử dụng riêng (năm)";
    internal const string ColumnCategoryCode = "Mã loại";
    internal const string ColumnCategoryName = "Tên loại tài sản";

    /// <summary>
    /// Kiểm tra các dòng nguyên giá, số dư đầu kỳ; <paramref name="commit"/> đúng và không lỗi thì ghi. Hao mòn lũy kế trong file là số
    /// lũy kế đến 31/12 năm <paramref name="openingYear"/>. Tài sản đã có năm chốt thì nguyên giá, năm bắt đầu, số dư không đổi được.
    /// </summary>
    public async Task<Result<BalanceImportResultDto>> ImportBalancesAsync(
        IReadOnlyList<BalanceImportRow> rows, int openingYear, bool commit, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(rows);
        if (!CanManage)
        {
            return ManageOnly;
        }

        var thisYear = Today().Year;
        if (openingYear < MinYear || openingYear >= thisYear + 1)
        {
            return Error.ValidationField("openingYear", $"Năm của số dư đầu kỳ từ {MinYear} đến {thisYear}.");
        }

        var assets = (await depreciation.ListAllAssetsAsync(cancellationToken).ConfigureAwait(false))
            .GroupBy(a => a.Code, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(g => g.Key, g => g.First(), StringComparer.OrdinalIgnoreCase);
        var finances = (await depreciation.ListFinancesAsync(cancellationToken).ConfigureAwait(false))
            .GroupBy(f => f.AssetId)
            .ToDictionary(g => g.Key, g => g.First());
        var closedAssets = await ClosedAssetsAsync(cancellationToken).ConfigureAwait(false);
        var codes = await KnownCategoryCodesAsync(cancellationToken).ConfigureAwait(false);
        var errors = new List<AssetImportErrorDto>();
        var plans = new List<(Asset Asset, AssetFinanceDetails Details, BalanceImportRowDto Dto)>();
        var seen = new Dictionary<Guid, int>();
        foreach (var row in rows)
        {
            var before = errors.Count;
            if (string.IsNullOrWhiteSpace(row.AssetCode))
            {
                errors.Add(new(row.Row, ColumnAssetCode, "Chưa ghi mã tài sản."));
                continue;
            }

            if (!assets.TryGetValue(row.AssetCode.Trim(), out var asset))
            {
                errors.Add(new(row.Row, ColumnAssetCode, $"Không có tài sản mã {row.AssetCode.Trim()}."));
                continue;
            }

            if (!seen.TryAdd(asset.Id, row.Row))
            {
                errors.Add(new(row.Row, ColumnAssetCode, $"Mã {asset.Code} đã có ở dòng {seen[asset.Id]}."));
                continue;
            }

            finances.TryGetValue(asset.Id, out var finance);
            var cost = row.Cost ?? asset.Cost;
            var startYear = row.StartYear ?? finance?.StartYear;
            var opening = row.OpeningAccumulated ?? finance?.OpeningAccumulated;
            var openingOf = row.OpeningAccumulated is null ? finance?.OpeningYear : openingYear;
            var category = string.IsNullOrWhiteSpace(row.CategoryCode) ? finance?.CategoryCode : EquipmentText.NormalizeCode(row.CategoryCode);
            var life = row.LifeYears ?? finance?.LifeYears;
            var kind = row.Special is { } special
                ? (special ? AssetAccountingKind.Special : AssetAccountingKind.Auto)
                : finance?.Kind ?? AssetAccountingKind.Auto;
            if (cost < 0)
            {
                errors.Add(new(row.Row, ColumnCost, "Nguyên giá không âm."));
            }

            if (row.StartYear is { } start && (start < MinYear || start > thisYear))
            {
                errors.Add(new(row.Row, ColumnStartYear, $"Năm bắt đầu tính hao mòn từ {MinYear} đến {thisYear}."));
            }

            if (cost != decimal.Truncate(cost) || cost > Asset.MaxCost)
            {
                errors.Add(new(row.Row, ColumnCost, "Nguyên giá là số nguyên (VNĐ)."));
            }

            if (opening < 0 || (opening is { } whole && whole != decimal.Truncate(whole)))
            {
                errors.Add(new(row.Row, ColumnOpening, "Hao mòn lũy kế là số nguyên không âm (VNĐ)."));
            }
            else if (opening > cost)
            {
                errors.Add(new(row.Row, ColumnOpening, $"Hao mòn lũy kế ({Money(opening.Value)}) lớn hơn nguyên giá ({Money(cost)})."));
            }

            if (row.LifeYears is < 1 or > DepreciationCategory.MaxLifeYears)
            {
                errors.Add(new(row.Row, ColumnLife, $"Thời gian sử dụng từ 1 đến {DepreciationCategory.MaxLifeYears} năm."));
            }

            if (!string.IsNullOrWhiteSpace(row.CategoryCode) && !codes.Contains(category!))
            {
                errors.Add(new(row.Row, ColumnCategory, $"Mã loại tài sản {category} không có trong danh mục của bộ quy định nào."));
            }

            if (closedAssets.Contains(asset.Id)
                && (cost != asset.Cost || startYear != finance?.StartYear || opening != finance?.OpeningAccumulated || openingOf != finance?.OpeningYear))
            {
                errors.Add(new(
                    row.Row, null, "Tài sản đã có hao mòn năm chốt: nguyên giá, năm bắt đầu và số dư đầu kỳ không sửa được (nguyên giá đổi thì ghi Thay đổi nguyên giá)."));
            }

            if (errors.Count == before)
            {
                plans.Add((
                    asset,
                    new AssetFinanceDetails(kind, category, life, startYear, openingOf, opening, finance?.Note),
                    new BalanceImportRowDto(row.Row, asset.Code, asset.Name, cost, startYear, opening, category, life, kind == AssetAccountingKind.Special)));
            }
        }

        if (errors.Count > 0 || !commit)
        {
            return new BalanceImportResultDto(false, rows.Count, openingYear, errors, [.. plans.Select(p => p.Dto)]);
        }

        var now = clock.UtcNow;
        var actor = await ActorAsync(cancellationToken).ConfigureAwait(false);
        var tracked = (await depreciation.ListFinancesForUpdateAsync([.. plans.Select(p => p.Asset.Id)], cancellationToken).ConfigureAwait(false))
            .ToDictionary(f => f.AssetId);
        try
        {
            foreach (var (listed, details, dto) in plans)
            {
                if (tracked.TryGetValue(listed.Id, out var finance))
                {
                    finance.Update(details, now);
                }
                else
                {
                    depreciation.Add(AssetFinance.Create(listed.Id, details, now));
                }

                if (dto.Cost != listed.Cost && await equipment.GetAssetAsync(listed.Id, cancellationToken).ConfigureAwait(false) is { } asset)
                {
                    var before = asset.Cost;
                    asset.SetCost(dto.Cost, now);
                    equipment.Add(AssetEvent.Create(
                        asset.Id,
                        AssetEventKind.Updated,
                        $"Phòng TCKT ghi nguyên giá theo sổ kế toán (nhập từ file Excel, dòng {dto.Row}): {Money(before)} → {Money(dto.Cost)} đồng.",
                        actor.UserId,
                        actor.Name,
                        now));
                }
            }
        }
        catch (DomainException exception)
        {
            return Error.Validation("equipment.finance_invalid", exception.Message);
        }

        await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return new BalanceImportResultDto(true, rows.Count, openingYear, [], [.. plans.Select(p => p.Dto)]);
    }

    /// <summary>
    /// Kiểm tra các dòng danh mục loại tài sản của một bộ quy định; <paramref name="commit"/> đúng và không lỗi thì ghi: mã đã có thì
    /// cập nhật, mã mới thì thêm; loại không có trong file giữ nguyên.
    /// </summary>
    public async Task<Result<CategoryImportResultDto>> ImportCategoriesAsync(
        Guid regulationId, IReadOnlyList<CategoryImportRow> rows, bool commit, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(rows);
        var found = await EditableRegulationAsync(regulationId, cancellationToken).ConfigureAwait(false);
        if (found.Error is { } error)
        {
            return error;
        }

        var existing = (await depreciation.ListCategoriesAsync(regulationId, cancellationToken).ConfigureAwait(false)).ToDictionary(c => c.Code, StringComparer.Ordinal);
        var errors = new List<AssetImportErrorDto>();
        var plans = new List<(DepreciationCategoryDetails Details, DepreciationCategory Checked)>();
        var seen = new Dictionary<string, int>(StringComparer.Ordinal);
        var nextOrder = existing.Count == 0 ? 10 : existing.Values.Max(c => c.SortOrder) + 10;
        foreach (var row in rows)
        {
            try
            {
                var code = EquipmentText.NormalizeCode(row.Code ?? string.Empty);
                var order = row.SortOrder ?? (existing.TryGetValue(code, out var current) ? current.SortOrder : nextOrder);
                var details = new DepreciationCategoryDetails(code, row.Name ?? string.Empty, row.GroupName ?? string.Empty, row.LifeYears, row.RatePercent, order);
                var category = DepreciationCategory.Create(regulationId, details);
                if (!seen.TryAdd(category.Code, row.Row))
                {
                    errors.Add(new(row.Row, ColumnCategoryCode, $"Mã {category.Code} đã có ở dòng {seen[category.Code]}."));
                    continue;
                }

                if (row.SortOrder is null && !existing.ContainsKey(category.Code))
                {
                    nextOrder += 10;
                }

                plans.Add((details, category));
            }
            catch (DomainException exception)
            {
                errors.Add(new(row.Row, null, exception.Message));
            }
        }

        var added = plans.Count(p => !existing.ContainsKey(p.Checked.Code));
        var preview = plans.Select(p => ToDto(p.Checked)).ToList();
        if (errors.Count > 0 || !commit)
        {
            return new CategoryImportResultDto(false, rows.Count, added, plans.Count - added, errors, preview);
        }

        foreach (var (details, category) in plans)
        {
            if (existing.TryGetValue(category.Code, out var current))
            {
                current.Update(details);
            }
            else
            {
                depreciation.Add(category);
            }
        }

        await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return new CategoryImportResultDto(true, rows.Count, added, plans.Count - added, [], preview);
    }

    /// <summary>Nguyên giá và thông tin ghi sổ của mọi tài sản chưa thanh lý, theo mã (trang Nguyên giá và số dư, file Excel số dư).</summary>
    public async Task<Result<IReadOnlyList<AssetBalanceDto>>> ListBalancesAsync(CancellationToken cancellationToken)
    {
        if (!CanView)
        {
            return NoAccess;
        }

        var types = (await equipment.ListTypesAsync(cancellationToken).ConfigureAwait(false)).ToDictionary(t => t.Id);
        var names = (await departments.ListAsync(includeInactive: true, cancellationToken).ConfigureAwait(false)).ToDictionary(d => d.Id, d => d.Name);
        var finances = (await depreciation.ListFinancesAsync(cancellationToken).ConfigureAwait(false))
            .GroupBy(f => f.AssetId)
            .ToDictionary(g => g.Key, g => g.First());
        var closedAssets = await ClosedAssetsAsync(cancellationToken).ConfigureAwait(false);
        return (await depreciation.ListAllAssetsAsync(cancellationToken).ConfigureAwait(false))
            .Where(a => !a.IsDisposed)
            .OrderBy(a => a.Code, StringComparer.Ordinal)
            .Select(a =>
            {
                finances.TryGetValue(a.Id, out var finance);
                types.TryGetValue(a.TypeId, out var type);
                return new AssetBalanceDto(
                    a.Id,
                    a.Code,
                    a.Name,
                    AssetService.DepartmentName(a.DepartmentId, names) ?? EquipmentText.Warehouse,
                    type?.Name ?? string.Empty,
                    type?.Group ?? EquipmentGroup.It,
                    a.Cost,
                    DepreciationEngine.StartYear(a, finance),
                    finance?.OpeningYear,
                    finance?.OpeningAccumulated,
                    finance?.CategoryCode,
                    finance?.LifeYears,
                    finance?.Kind == AssetAccountingKind.Special,
                    closedAssets.Contains(a.Id));
            })
            .ToList();
    }

    /// <summary>Mã loại tài sản có trong danh mục của ít nhất một bộ quy định.</summary>
    internal async Task<HashSet<string>> KnownCategoryCodesAsync(CancellationToken cancellationToken)
    {
        var codes = new HashSet<string>(StringComparer.Ordinal);
        foreach (var regulation in await depreciation.ListRegulationsAsync(cancellationToken).ConfigureAwait(false))
        {
            codes.UnionWith((await depreciation.ListCategoriesAsync(regulation.Id, cancellationToken).ConfigureAwait(false)).Select(c => c.Code));
        }

        return codes;
    }

    /// <summary>Tài sản đã có dòng hao mòn trong một năm đã chốt.</summary>
    private async Task<HashSet<Guid>> ClosedAssetsAsync(CancellationToken cancellationToken)
    {
        var ids = new HashSet<Guid>();
        foreach (var period in (await depreciation.ListPeriodsAsync(cancellationToken).ConfigureAwait(false)).Where(p => p.IsClosed))
        {
            ids.UnionWith((await depreciation.ListLinesAsync(period.Id, cancellationToken).ConfigureAwait(false)).Select(l => l.AssetId));
        }

        return ids;
    }
}
