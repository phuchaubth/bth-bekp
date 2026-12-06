using System.Globalization;
using Consent.Application.Abstractions;
using Consent.Application.Common;
using Consent.Application.ConsentForms;
using Consent.Domain.Authorization;
using Consent.Domain.Common;
using Consent.Domain.Equipment;
using Consent.Shared;

namespace Consent.Application.Equipment;

/// <summary>
/// Hao mòn tài sản cố định theo Thông tư 141/2025/TT-BTC (quyết định 91). Phòng TCKT quản lý bộ quy định theo năm áp dụng (tiêu chuẩn
/// tài sản cố định, danh mục loại tài sản, cách tính chuyển tiếp), gắn loại thiết bị vào loại tài sản, ghi nguyên giá và số dư đầu kỳ,
/// các lần thay đổi nguyên giá; mỗi năm tính hao mòn một lần theo bộ quy định áp dụng cho năm đó, xem lại rồi chốt (mở chốt phải ghi
/// lý do). Năm đã chốt giữ nguyên số liệu và bộ quy định đã dùng; quy định đổi thì lập bộ mới cho các năm sau. Phòng quản lý thiết bị
/// và lãnh đạo chỉ xem. Năm chưa tính thì số liệu là ước tính theo dữ liệu hiện tại.
/// </summary>
public sealed partial class DepreciationService(
    IDepreciationRepository depreciation,
    IEquipmentRepository equipment,
    IDepartmentRepository departments,
    IUserRepository users,
    IUnitOfWork unitOfWork,
    ICurrentUser currentUser,
    IClock clock)
{
    /// <summary>Tên nhóm của tài sản chưa xác định được loại tài sản.</summary>
    public const string UnclassifiedGroup = "Chưa phân loại";

    /// <summary>Số năm báo trước tài sản sắp hết thời gian sử dụng (năm nay và năm sau).</summary>
    public const int ExpiringWithinYears = 1;

    private static readonly Error NoAccess = Error.Forbidden("equipment.forbidden", "Không có quyền xem hao mòn tài sản cố định.");
    private static readonly Error ManageOnly = Error.Forbidden("equipment.forbidden", "Chỉ Phòng Tài chính kế toán thực hiện được thao tác này.");
    private static readonly Error RegulationNotFound = Error.NotFound("equipment.regulation_not_found", "Không tìm thấy bộ quy định.");
    private static readonly Error AssetNotFound = Error.NotFound("equipment.asset_not_found", "Không tìm thấy tài sản.");

    private bool CanManage => currentUser.HasPermission(Permissions.EquipmentFinance);

    private bool CanView =>
        CanManage || currentUser.HasPermission(Permissions.EquipmentManage) || currentUser.HasPermission(Permissions.EquipmentDirector);

    // ---------- Bộ quy định ----------

    public async Task<Result<IReadOnlyList<DepreciationRegulationDto>>> ListRegulationsAsync(CancellationToken cancellationToken)
    {
        if (!CanView)
        {
            return NoAccess;
        }

        var regulations = await depreciation.ListRegulationsAsync(cancellationToken).ConfigureAwait(false);
        var periods = await depreciation.ListPeriodsAsync(cancellationToken).ConfigureAwait(false);
        var result = new List<DepreciationRegulationDto>();
        foreach (var regulation in regulations.OrderByDescending(r => r.AppliesFromYear))
        {
            var categories = await depreciation.ListCategoriesAsync(regulation.Id, cancellationToken).ConfigureAwait(false);
            result.Add(ToDto(regulation, regulations, periods, categories.Count));
        }

        return result;
    }

    public async Task<Result<DepreciationRegulationDetailDto>> GetRegulationAsync(Guid id, CancellationToken cancellationToken)
    {
        if (!CanView)
        {
            return NoAccess;
        }

        var regulations = await depreciation.ListRegulationsAsync(cancellationToken).ConfigureAwait(false);
        return regulations.FirstOrDefault(r => r.Id == id) is { } regulation
            ? await DetailAsync(regulation, regulations, cancellationToken).ConfigureAwait(false)
            : RegulationNotFound;
    }

    /// <summary>Lập bộ quy định mới (có thể chép danh mục và cách gắn loại thiết bị từ bộ cũ). Mỗi năm bắt đầu áp dụng chỉ một bộ.</summary>
    public async Task<Result<DepreciationRegulationDetailDto>> CreateRegulationAsync(SaveDepreciationRegulationRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (!CanManage)
        {
            return ManageOnly;
        }

        var regulations = (await depreciation.ListRegulationsAsync(cancellationToken).ConfigureAwait(false)).ToList();
        if (regulations.Any(r => r.AppliesFromYear == request.AppliesFromYear))
        {
            return Error.Conflict("equipment.regulation_year_exists", $"Đã có bộ quy định bắt đầu áp dụng từ năm {request.AppliesFromYear}.");
        }

        var periods = await depreciation.ListPeriodsAsync(cancellationToken).ConfigureAwait(false);
        if (periods.Where(p => p.IsClosed && p.Year >= request.AppliesFromYear).Select(p => (int?)p.Year).Max() is { } closedYear)
        {
            return Error.BusinessRule(
                "equipment.regulation_year_closed",
                $"Hao mòn năm {closedYear} đã chốt theo bộ quy định khác; bộ mới phải bắt đầu áp dụng sau năm đã chốt, hoặc mở chốt trước.");
        }

        var source = request.CopyFromId is { } copyId ? regulations.FirstOrDefault(r => r.Id == copyId) : null;
        if (request.CopyFromId is not null && source is null)
        {
            return RegulationNotFound;
        }

        DepreciationRegulation regulation;
        try
        {
            regulation = DepreciationRegulation.Create(ToDetails(request), clock.UtcNow);
            depreciation.Add(regulation);
            if (source is not null)
            {
                var categories = await depreciation.ListCategoriesAsync(source.Id, cancellationToken).ConfigureAwait(false);
                var mappings = await depreciation.ListMappingsAsync(source.Id, cancellationToken).ConfigureAwait(false);
                var copies = new Dictionary<Guid, DepreciationCategory>();
                foreach (var category in categories)
                {
                    var copy = DepreciationCategory.Create(
                        regulation.Id,
                        new DepreciationCategoryDetails(category.Code, category.Name, category.GroupName, category.LifeYears, category.RatePercent, category.SortOrder));
                    copies[category.Id] = copy;
                    depreciation.Add(copy);
                }

                foreach (var mapping in mappings.Where(m => copies.ContainsKey(m.CategoryId)))
                {
                    depreciation.Add(DepreciationTypeMapping.Create(regulation.Id, mapping.EquipmentTypeId, copies[mapping.CategoryId].Id));
                }
            }
        }
        catch (DomainException exception)
        {
            return Error.Validation("equipment.regulation_invalid", exception.Message);
        }

        await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        regulations.Add(regulation);
        return await DetailAsync(regulation, regulations, cancellationToken).ConfigureAwait(false);
    }

    public async Task<Result<DepreciationRegulationDetailDto>> UpdateRegulationAsync(Guid id, SaveDepreciationRegulationRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var found = await EditableRegulationAsync(id, cancellationToken).ConfigureAwait(false);
        if (found.Error is { } error)
        {
            return error;
        }

        var (regulation, regulations) = (found.Regulation!, found.Regulations);
        if (regulations.Any(r => r.Id != id && r.AppliesFromYear == request.AppliesFromYear))
        {
            return Error.Conflict("equipment.regulation_year_exists", $"Đã có bộ quy định bắt đầu áp dụng từ năm {request.AppliesFromYear}.");
        }

        try
        {
            regulation.Update(ToDetails(request), clock.UtcNow);
        }
        catch (DomainException exception)
        {
            return Error.Validation("equipment.regulation_invalid", exception.Message);
        }

        await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return await DetailAsync(regulation, regulations, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Xóa bộ quy định lập nhầm: chưa dùng để tính năm nào.</summary>
    public async Task<Result> DeleteRegulationAsync(Guid id, CancellationToken cancellationToken)
    {
        if (!CanManage)
        {
            return Result.Failure(ManageOnly);
        }

        var regulations = await depreciation.ListRegulationsAsync(cancellationToken).ConfigureAwait(false);
        if (regulations.FirstOrDefault(r => r.Id == id) is not { } regulation)
        {
            return Result.Failure(RegulationNotFound);
        }

        var periods = await depreciation.ListPeriodsAsync(cancellationToken).ConfigureAwait(false);
        if (periods.Any(p => p.RegulationId == id))
        {
            return Result.Failure(Error.BusinessRule("equipment.regulation_in_use", "Bộ quy định đã dùng để tính hao mòn, không xóa được."));
        }

        foreach (var mapping in await depreciation.ListMappingsAsync(id, cancellationToken).ConfigureAwait(false))
        {
            depreciation.Remove(mapping);
        }

        foreach (var category in await depreciation.ListCategoriesAsync(id, cancellationToken).ConfigureAwait(false))
        {
            depreciation.Remove(category);
        }

        depreciation.Remove(regulation);
        await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return Result.Success();
    }

    /// <summary>Thêm (<paramref name="categoryId"/> trống) hoặc sửa một loại tài sản của bộ quy định chưa khóa.</summary>
    public async Task<Result<DepreciationRegulationDetailDto>> SaveCategoryAsync(
        Guid regulationId, Guid? categoryId, SaveDepreciationCategoryRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var found = await EditableRegulationAsync(regulationId, cancellationToken).ConfigureAwait(false);
        if (found.Error is { } error)
        {
            return error;
        }

        var categories = await depreciation.ListCategoriesAsync(regulationId, cancellationToken).ConfigureAwait(false);
        var details = new DepreciationCategoryDetails(
            request.Code ?? string.Empty, request.Name ?? string.Empty, request.GroupName ?? string.Empty, request.LifeYears, request.RatePercent, request.SortOrder);
        var code = EquipmentText.NormalizeCode(details.Code);
        if (categories.Any(c => c.Id != categoryId && string.Equals(c.Code, code, StringComparison.Ordinal)))
        {
            return Error.Conflict("equipment.category_code_exists", $"Mã loại tài sản {code} đã có trong bộ quy định.");
        }

        try
        {
            if (categoryId is { } existingId)
            {
                if (categories.FirstOrDefault(c => c.Id == existingId) is not { } category)
                {
                    return Error.NotFound("equipment.category_not_found", "Không tìm thấy loại tài sản.");
                }

                category.Update(details);
            }
            else
            {
                depreciation.Add(DepreciationCategory.Create(regulationId, details));
            }
        }
        catch (DomainException exception)
        {
            return Error.Validation("equipment.category_invalid", exception.Message);
        }

        await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return await DetailAsync(found.Regulation!, found.Regulations, cancellationToken).ConfigureAwait(false);
    }

    public async Task<Result<DepreciationRegulationDetailDto>> DeleteCategoryAsync(Guid regulationId, Guid categoryId, CancellationToken cancellationToken)
    {
        var found = await EditableRegulationAsync(regulationId, cancellationToken).ConfigureAwait(false);
        if (found.Error is { } error)
        {
            return error;
        }

        var categories = await depreciation.ListCategoriesAsync(regulationId, cancellationToken).ConfigureAwait(false);
        if (categories.FirstOrDefault(c => c.Id == categoryId) is not { } category)
        {
            return Error.NotFound("equipment.category_not_found", "Không tìm thấy loại tài sản.");
        }

        foreach (var mapping in (await depreciation.ListMappingsAsync(regulationId, cancellationToken).ConfigureAwait(false)).Where(m => m.CategoryId == categoryId))
        {
            depreciation.Remove(mapping);
        }

        depreciation.Remove(category);
        await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return await DetailAsync(found.Regulation!, found.Regulations, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Gắn loại thiết bị vào loại tài sản của bộ quy định (loại tài sản trống là bỏ gắn).</summary>
    public async Task<Result<DepreciationRegulationDetailDto>> SaveMappingsAsync(Guid regulationId, SaveDepreciationMappingsRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var found = await EditableRegulationAsync(regulationId, cancellationToken).ConfigureAwait(false);
        if (found.Error is { } error)
        {
            return error;
        }

        var items = request.Items ?? [];
        var categoryIds = (await depreciation.ListCategoriesAsync(regulationId, cancellationToken).ConfigureAwait(false)).Select(c => c.Id).ToHashSet();
        var typeIds = (await equipment.ListTypesAsync(cancellationToken).ConfigureAwait(false)).Select(t => t.Id).ToHashSet();
        if (items.Any(i => !typeIds.Contains(i.TypeId) || (i.CategoryId is { } c && !categoryIds.Contains(c))))
        {
            return Error.Validation("equipment.mapping_invalid", "Loại thiết bị hoặc loại tài sản không có trong danh mục.");
        }

        var existing = (await depreciation.ListMappingsAsync(regulationId, cancellationToken).ConfigureAwait(false))
            .GroupBy(m => m.EquipmentTypeId)
            .ToDictionary(g => g.Key, g => g.First());
        foreach (var item in items.GroupBy(i => i.TypeId).Select(g => g.Last()))
        {
            existing.TryGetValue(item.TypeId, out var mapping);
            if (item.CategoryId is not { } categoryId)
            {
                if (mapping is not null)
                {
                    depreciation.Remove(mapping);
                }
            }
            else if (mapping is null)
            {
                depreciation.Add(DepreciationTypeMapping.Create(regulationId, item.TypeId, categoryId));
            }
            else
            {
                mapping.SetCategory(categoryId);
            }
        }

        await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return await DetailAsync(found.Regulation!, found.Regulations, cancellationToken).ConfigureAwait(false);
    }

    // ---------- Kỳ hao mòn năm ----------

    public async Task<Result<IReadOnlyList<DepreciationPeriodDto>>> ListPeriodsAsync(CancellationToken cancellationToken)
    {
        if (!CanView)
        {
            return NoAccess;
        }

        return (await depreciation.ListPeriodsAsync(cancellationToken).ConfigureAwait(false)).OrderByDescending(p => p.Year).Select(ToDto).ToList();
    }

    /// <summary>Bảng tính hao mòn một năm: kỳ đã tính, hoặc ước tính theo dữ liệu hiện tại khi chưa tính.</summary>
    public async Task<Result<DepreciationYearDto>> GetYearAsync(int year, CancellationToken cancellationToken)
    {
        if (!CanView)
        {
            return NoAccess;
        }

        var sheet = await SheetAsync(year, cancellationToken).ConfigureAwait(false);
        var blocked = ComputeBlockedReason(year, sheet.Periods, sheet.Regulation);
        return new DepreciationYearDto(
            year,
            sheet.Period is null ? null : ToDto(sheet.Period),
            sheet.Period?.RegulationId ?? sheet.Regulation?.Id,
            sheet.Period?.RegulationName ?? (sheet.Regulation is null ? null : RegulationLabel(sheet.Regulation)),
            sheet.Period is null,
            Total("Tổng cộng", sheet.Lines),
            Totals(sheet.Lines, l => l.CategoryGroup ?? UnclassifiedGroup),
            Totals(sheet.Lines, l => l.DepartmentName),
            sheet.ToolCount,
            sheet.Lines.Count(l => l.Basis == DepreciationBasis.Missing),
            CanManage,
            CanManage && blocked is null,
            blocked);
    }

    public async Task<Result<PagedResult<DepreciationLineDto>>> ListLinesAsync(int year, DepreciationLineQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        if (!CanView)
        {
            return NoAccess;
        }

        var sheet = await SheetAsync(year, cancellationToken).ConfigureAwait(false);
        var lines = Filter(sheet.Lines, query).ToList();
        var (page, pageSize) = Paging.Normalize(query.Page, query.PageSize);
        return new PagedResult<DepreciationLineDto>([.. lines.Skip((page - 1) * pageSize).Take(pageSize)], page, pageSize, lines.Count);
    }

    /// <summary>Mọi dòng của bảng tính một năm (xuất Excel, PDF), kèm thông tin kỳ.</summary>
    public async Task<Result<(DepreciationYearDto Year, IReadOnlyList<DepreciationLineDto> Lines)>> ExportYearAsync(int year, CancellationToken cancellationToken)
    {
        var header = await GetYearAsync(year, cancellationToken).ConfigureAwait(false);
        if (header.IsFailure)
        {
            return header.Error!;
        }

        var sheet = await SheetAsync(year, cancellationToken).ConfigureAwait(false);
        return (header.Value, sheet.Lines);
    }

    /// <summary>
    /// Tính (hoặc tính lại) hao mòn một năm theo bộ quy định áp dụng cho năm đó. Phải tính lần lượt: năm liền trước đã chốt (trừ năm đầu
    /// tiên tính trên phần mềm, lấy số dư đầu kỳ); không tính lại năm đã chốt hay năm đã có kỳ năm sau.
    /// </summary>
    public async Task<Result<DepreciationYearDto>> ComputeAsync(int year, CancellationToken cancellationToken)
    {
        if (!CanManage)
        {
            return ManageOnly;
        }

        var periods = await depreciation.ListPeriodsAsync(cancellationToken).ConfigureAwait(false);
        var regulations = await depreciation.ListRegulationsAsync(cancellationToken).ConfigureAwait(false);
        var regulation = DepreciationRegulation.For(regulations, year);
        if (ComputeBlockedReason(year, periods, regulation) is { } blocked)
        {
            return Error.BusinessRule("equipment.depreciation_blocked", blocked);
        }

        var built = await BuildAsync(year, regulation!, periods, cancellationToken).ConfigureAwait(false);
        var actor = await ActorAsync(cancellationToken).ConfigureAwait(false);
        var period = periods.FirstOrDefault(p => p.Year == year);
        try
        {
            if (period is null)
            {
                period = DepreciationPeriod.Create(year, regulation!, built.ToolCount, actor, clock.UtcNow);
                depreciation.Add(period);
            }
            else
            {
                depreciation.RemoveLines(await depreciation.ListLinesForUpdateAsync(period.Id, cancellationToken).ConfigureAwait(false));
                period.MarkComputed(regulation!, built.ToolCount, actor, clock.UtcNow);
            }
        }
        catch (DomainException exception)
        {
            return Error.BusinessRule("equipment.depreciation_blocked", exception.Message);
        }

        depreciation.AddLines(built.Lines.Select(data => DepreciationLine.Create(period, data)));
        await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return await GetYearAsync(year, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Chốt hao mòn năm: không còn dòng thiếu thông tin.</summary>
    public async Task<Result<DepreciationYearDto>> CloseAsync(int year, CancellationToken cancellationToken)
    {
        if (!CanManage)
        {
            return ManageOnly;
        }

        var periods = await depreciation.ListPeriodsAsync(cancellationToken).ConfigureAwait(false);
        if (periods.FirstOrDefault(p => p.Year == year) is not { } period)
        {
            return Error.BusinessRule("equipment.depreciation_not_computed", $"Chưa tính hao mòn năm {year}.");
        }

        var lines = await depreciation.ListLinesAsync(period.Id, cancellationToken).ConfigureAwait(false);
        var missing = lines.Count(l => l.Basis == DepreciationBasis.Missing);
        if (missing > 0)
        {
            return Error.BusinessRule(
                "equipment.depreciation_missing", $"Còn {missing} tài sản thiếu thông tin, chưa tính được hao mòn: bổ sung rồi tính lại trước khi chốt.");
        }

        try
        {
            period.Close(await ActorAsync(cancellationToken).ConfigureAwait(false), clock.UtcNow);
        }
        catch (DomainException exception)
        {
            return Error.BusinessRule("equipment.depreciation_closed", exception.Message);
        }

        await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return await GetYearAsync(year, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Mở chốt (ghi lý do): chỉ năm mới nhất, chưa có kỳ năm sau.</summary>
    public async Task<Result<DepreciationYearDto>> ReopenAsync(int year, ReopenDepreciationRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (!CanManage)
        {
            return ManageOnly;
        }

        var periods = await depreciation.ListPeriodsAsync(cancellationToken).ConfigureAwait(false);
        if (periods.FirstOrDefault(p => p.Year == year) is not { } period)
        {
            return Error.NotFound("equipment.depreciation_not_found", $"Chưa tính hao mòn năm {year}.");
        }

        if (periods.Any(p => p.Year > year))
        {
            return Error.BusinessRule("equipment.depreciation_later_exists", $"Đã tính hao mòn năm sau: xóa kỳ năm sau (chưa chốt) rồi mới mở chốt năm {year}.");
        }

        try
        {
            period.Reopen(request.Reason, await ActorAsync(cancellationToken).ConfigureAwait(false), clock.UtcNow);
        }
        catch (DomainException exception)
        {
            return Error.Validation("equipment.depreciation_reopen_invalid", exception.Message);
        }

        await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return await GetYearAsync(year, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Xóa kỳ chưa chốt (tính nhầm năm): số liệu năm đó trở lại ước tính.</summary>
    public async Task<Result> DeletePeriodAsync(int year, CancellationToken cancellationToken)
    {
        if (!CanManage)
        {
            return Result.Failure(ManageOnly);
        }

        var periods = await depreciation.ListPeriodsAsync(cancellationToken).ConfigureAwait(false);
        if (periods.FirstOrDefault(p => p.Year == year) is not { } period)
        {
            return Result.Failure(Error.NotFound("equipment.depreciation_not_found", $"Chưa tính hao mòn năm {year}."));
        }

        if (period.IsClosed)
        {
            return Result.Failure(Error.BusinessRule("equipment.depreciation_closed", $"Hao mòn năm {year} đã chốt: mở chốt (ghi lý do) trước khi xóa."));
        }

        depreciation.RemoveLines(await depreciation.ListLinesForUpdateAsync(period.Id, cancellationToken).ConfigureAwait(false));
        depreciation.Remove(period);
        await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return Result.Success();
    }

    /// <summary>Tài sản đã tính đủ hao mòn còn sử dụng và tài sản hết thời gian sử dụng trong năm nay, năm sau.</summary>
    public async Task<Result<DepreciationAlertsDto>> AlertsAsync(EquipmentGroup? group, CancellationToken cancellationToken)
    {
        if (!CanView)
        {
            return NoAccess;
        }

        var year = Today().Year;
        var sheet = await SheetAsync(year, cancellationToken).ConfigureAwait(false);
        var items = sheet.Lines
            .Where(l => l.Classification == AssetClassification.FixedAsset && l.Basis is not (DepreciationBasis.Disposed or DepreciationBasis.Missing))
            .Where(l => group is not { } g || l.Group == g)
            .Select(l =>
            {
                int? endYear = l.StartYear is { } start && l.LifeYears is { } life ? start + life - 1 : null;
                return new DepreciationAlertDto(
                    l.AssetId, l.AssetCode, l.AssetName, l.DepartmentName, l.TypeName, l.Group, l.CategoryName, l.StartYear, l.LifeYears, endYear, l.Cost, l.RemainingValue,
                    l.RemainingValue <= 0);
            })
            .Where(a => a.FullyDepreciated || a.EndYear <= year + ExpiringWithinYears)
            .OrderBy(a => a.FullyDepreciated ? 0 : 1)
            .ThenBy(a => a.EndYear)
            .ThenBy(a => a.AssetCode, StringComparer.Ordinal)
            .ToList();
        return new DepreciationAlertsDto(year, items.Count(a => a.FullyDepreciated), items.Count(a => !a.FullyDepreciated), items);
    }

    // ---------- Thông tin ghi sổ của một tài sản ----------

    public async Task<Result<AssetDepreciationDto>> GetAssetAsync(Guid assetId, CancellationToken cancellationToken)
    {
        if (!CanView)
        {
            return NoAccess;
        }

        return await equipment.GetAssetAsync(assetId, cancellationToken).ConfigureAwait(false) is { } asset
            ? await AssetDtoAsync(asset, cancellationToken).ConfigureAwait(false)
            : AssetNotFound;
    }

    /// <summary>
    /// Ghi thông tin ghi sổ: cách ghi sổ, loại tài sản riêng, thời gian sử dụng riêng, năm bắt đầu tính hao mòn, số dư đầu kỳ, nguyên giá
    /// theo sổ. Tài sản đã có năm chốt thì nguyên giá, năm bắt đầu và số dư đầu kỳ không sửa ở đây (nguyên giá đổi bằng Thay đổi nguyên giá).
    /// </summary>
    public async Task<Result<AssetDepreciationDto>> SaveFinanceAsync(Guid assetId, SaveAssetFinanceRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (!CanManage)
        {
            return ManageOnly;
        }

        if (await equipment.GetAssetAsync(assetId, cancellationToken).ConfigureAwait(false) is not { } asset)
        {
            return AssetNotFound;
        }

        var finance = await depreciation.GetFinanceAsync(assetId, cancellationToken).ConfigureAwait(false);
        var closedYears = await ClosedYearsOfAsync(assetId, cancellationToken).ConfigureAwait(false);
        var newCost = request.Cost ?? asset.Cost;
        if (closedYears.Count > 0
            && (newCost != asset.Cost
                || request.StartYear != finance?.StartYear
                || request.OpeningYear != finance?.OpeningYear
                || request.OpeningAccumulated != finance?.OpeningAccumulated))
        {
            return Error.BusinessRule(
                "equipment.finance_locked",
                $"Tài sản đã có hao mòn năm {closedYears.Max()} chốt: nguyên giá, năm bắt đầu và số dư đầu kỳ không sửa được. Nguyên giá thay đổi thì ghi ở Thay đổi nguyên giá; cần sửa số đã chốt thì mở chốt.");
        }

        if (request.OpeningAccumulated > newCost)
        {
            return Error.Validation("equipment.finance_invalid", "Hao mòn lũy kế đầu kỳ không lớn hơn nguyên giá.");
        }

        if (!string.IsNullOrWhiteSpace(request.CategoryCode))
        {
            var code = EquipmentText.NormalizeCode(request.CategoryCode);
            var regulations = await depreciation.ListRegulationsAsync(cancellationToken).ConfigureAwait(false);
            var known = false;
            foreach (var regulation in regulations)
            {
                known |= (await depreciation.ListCategoriesAsync(regulation.Id, cancellationToken).ConfigureAwait(false)).Any(c => c.Code == code);
            }

            if (!known)
            {
                return Error.Validation("equipment.finance_invalid", $"Mã loại tài sản {code} không có trong danh mục của bộ quy định nào.");
            }
        }

        var details = new AssetFinanceDetails(
            request.Kind, request.CategoryCode, request.LifeYears, request.StartYear, request.OpeningYear, request.OpeningAccumulated, request.Note);
        try
        {
            if (finance is null)
            {
                depreciation.Add(AssetFinance.Create(assetId, details, clock.UtcNow));
            }
            else
            {
                finance.Update(details, clock.UtcNow);
            }

            if (newCost != asset.Cost)
            {
                var actor = await ActorAsync(cancellationToken).ConfigureAwait(false);
                var before = asset.Cost;
                asset.SetCost(newCost, clock.UtcNow);
                equipment.Add(AssetEvent.Create(
                    asset.Id,
                    AssetEventKind.Updated,
                    $"Phòng TCKT ghi nguyên giá theo sổ kế toán: {Money(before)} → {Money(newCost)} đồng.",
                    actor.UserId,
                    actor.Name,
                    clock.UtcNow));
            }
        }
        catch (DomainException exception)
        {
            return Error.Validation("equipment.finance_invalid", exception.Message);
        }

        await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return await AssetDtoAsync(asset, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// Ghi một lần thay đổi nguyên giá theo biên bản: nguyên giá của tài sản đổi theo, hao mòn tính lại từ năm thay đổi. Ngày thay đổi
    /// không thuộc năm đã chốt và không trước lần thay đổi gần nhất.
    /// </summary>
    public async Task<Result<AssetDepreciationDto>> AddCostChangeAsync(Guid assetId, AddCostChangeRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (!CanManage)
        {
            return ManageOnly;
        }

        if (await equipment.GetAssetAsync(assetId, cancellationToken).ConfigureAwait(false) is not { } asset)
        {
            return AssetNotFound;
        }

        var periods = await depreciation.ListPeriodsAsync(cancellationToken).ConfigureAwait(false);
        if (periods.Where(p => p.IsClosed).Select(p => (int?)p.Year).Max() is { } closedYear && request.ChangedOn.Year <= closedYear)
        {
            return Error.BusinessRule("equipment.cost_change_closed", $"Hao mòn năm {closedYear} đã chốt: ngày thay đổi nguyên giá phải từ năm {closedYear + 1}, hoặc mở chốt trước.");
        }

        var changes = await depreciation.ListCostChangesAsync(assetId, cancellationToken).ConfigureAwait(false);
        if (changes.Count > 0 && request.ChangedOn < changes.Max(c => c.ChangedOn))
        {
            return Error.Validation("equipment.cost_change_invalid", "Ngày thay đổi không trước lần thay đổi nguyên giá gần nhất của tài sản.");
        }

        try
        {
            var actor = await ActorAsync(cancellationToken).ConfigureAwait(false);
            var change = AssetCostChange.Create(
                assetId, asset.Cost, new CostChangeDetails(request.ChangedOn, request.Reason, request.Amount, request.DocumentNumber, request.Note), actor, Today(), clock.UtcNow);
            asset.SetCost(change.CostAfter, clock.UtcNow);
            depreciation.Add(change);
            equipment.Add(AssetEvent.Create(
                asset.Id,
                AssetEventKind.Updated,
                $"Thay đổi nguyên giá ngày {change.ChangedOn:dd/MM/yyyy} ({EquipmentText.LowerFirst(DepreciationLabels.Reason(change.Reason))}): {Money(change.CostBefore)} → {Money(change.CostAfter)} đồng.",
                actor.UserId,
                actor.Name,
                clock.UtcNow));
        }
        catch (DomainException exception)
        {
            return Error.Validation("equipment.cost_change_invalid", exception.Message);
        }

        await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return await AssetDtoAsync(asset, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Xóa lần thay đổi nguyên giá ghi nhầm: chỉ lần gần nhất của tài sản, năm chưa chốt; nguyên giá trở về số trước đó.</summary>
    public async Task<Result<AssetDepreciationDto>> DeleteCostChangeAsync(Guid assetId, Guid changeId, CancellationToken cancellationToken)
    {
        if (!CanManage)
        {
            return ManageOnly;
        }

        var change = await depreciation.GetCostChangeAsync(changeId, cancellationToken).ConfigureAwait(false);
        if (change is null || change.AssetId != assetId || await equipment.GetAssetAsync(assetId, cancellationToken).ConfigureAwait(false) is not { } asset)
        {
            return Error.NotFound("equipment.cost_change_not_found", "Không tìm thấy lần thay đổi nguyên giá.");
        }

        var changes = await depreciation.ListCostChangesAsync(assetId, cancellationToken).ConfigureAwait(false);
        var periods = await depreciation.ListPeriodsAsync(cancellationToken).ConfigureAwait(false);
        if (!CanDelete(change, changes, periods))
        {
            return Error.BusinessRule("equipment.cost_change_locked", "Chỉ xóa được lần thay đổi nguyên giá gần nhất của tài sản, khi năm đó chưa chốt.");
        }

        try
        {
            var actor = await ActorAsync(cancellationToken).ConfigureAwait(false);
            asset.SetCost(change.CostBefore, clock.UtcNow);
            depreciation.Remove(change);
            equipment.Add(AssetEvent.Create(
                asset.Id,
                AssetEventKind.Updated,
                $"Xóa lần thay đổi nguyên giá ngày {change.ChangedOn:dd/MM/yyyy}: nguyên giá trở về {Money(change.CostBefore)} đồng.",
                actor.UserId,
                actor.Name,
                clock.UtcNow));
        }
        catch (DomainException exception)
        {
            return Error.BusinessRule("equipment.cost_change_locked", exception.Message);
        }

        await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return await AssetDtoAsync(asset, cancellationToken).ConfigureAwait(false);
    }

    internal DateOnly Today() => DateOnly.FromDateTime(clock.UtcNow.ToOffset(ConsentFormService.VietnamOffset).DateTime);

    internal static string Money(decimal value) => value.ToString("#,0", CultureInfo.GetCultureInfo("vi-VN"));

    internal static DepreciationLineDto ToDto(DepreciationLine l) => new(
        l.AssetId, l.AssetCode, l.AssetName, l.DepartmentId, l.DepartmentName, l.TypeName, l.Group, l.Classification, l.CategoryCode, l.CategoryName, l.CategoryGroup,
        l.StartYear, l.LifeYears, l.RatePercent, l.Cost, l.CostIncrease, l.CostDecrease, l.OpeningAccumulated, l.AnnualAmount, l.Amount, l.ClosingAccumulated,
        l.RemainingValue, l.Basis, l.Issue);

    internal static DepreciationLineDto ToDto(DepreciationLineData d)
    {
        var closing = d.OpeningAccumulated + d.Amount;
        return new DepreciationLineDto(
            d.AssetId, d.AssetCode, d.AssetName, d.DepartmentId, d.DepartmentName, d.TypeName, d.Group, d.Classification, d.CategoryCode, d.CategoryName, d.CategoryGroup,
            d.StartYear, d.LifeYears, d.RatePercent, d.Cost, d.CostIncrease, d.CostDecrease, d.OpeningAccumulated, d.AnnualAmount, d.Amount, closing,
            d.Basis == DepreciationBasis.Disposed ? 0 : d.Cost - closing, d.Basis, d.Issue);
    }

    private static IEnumerable<DepreciationLineDto> Filter(IEnumerable<DepreciationLineDto> lines, DepreciationLineQuery query)
    {
        var text = string.IsNullOrWhiteSpace(query.Search) ? null : query.Search.Trim();
        return lines.Where(l =>
            (text is null
                || l.AssetCode.Contains(text, StringComparison.OrdinalIgnoreCase)
                || l.AssetName.Contains(text, StringComparison.OrdinalIgnoreCase))
            && (query.Group is not { } group || l.Group == group)
            && (query.DepartmentId is not { } department || l.DepartmentId == department)
            && (string.IsNullOrWhiteSpace(query.CategoryGroup) || string.Equals(l.CategoryGroup, query.CategoryGroup, StringComparison.Ordinal))
            && (query.Basis is not { } basis || l.Basis == basis));
    }

    internal static DepreciationTotalDto Total(string name, IEnumerable<DepreciationLineDto> lines)
    {
        var list = lines.ToList();
        return new DepreciationTotalDto(
            name,
            list.Count,
            list.Where(l => l.Basis != DepreciationBasis.Disposed).Sum(l => l.Cost),
            list.Sum(l => l.OpeningAccumulated),
            list.Sum(l => l.Amount),
            list.Where(l => l.Basis != DepreciationBasis.Disposed).Sum(l => l.ClosingAccumulated),
            list.Sum(l => l.RemainingValue));
    }

    private static List<DepreciationTotalDto> Totals(IEnumerable<DepreciationLineDto> lines, Func<DepreciationLineDto, string> key) =>
        [.. lines.GroupBy(key, StringComparer.Ordinal).OrderBy(g => g.Key, StringComparer.Create(CultureInfo.GetCultureInfo("vi-VN"), ignoreCase: true)).Select(g => Total(g.Key, g))];

    private static string RegulationLabel(DepreciationRegulation regulation) =>
        regulation.DocumentNumber is { } number ? $"{regulation.Name} ({number})" : regulation.Name;

    private static DepreciationPeriodDto ToDto(DepreciationPeriod p) => new(
        p.Year, p.Status, p.RegulationId, p.RegulationName, p.ComputedAtUtc, p.ComputedByName, p.ClosedAtUtc, p.ClosedByName, p.ReopenedAtUtc, p.ReopenedByName,
        p.ReopenReason);

    private static DepreciationRegulationDto ToDto(
        DepreciationRegulation regulation, IReadOnlyList<DepreciationRegulation> all, IReadOnlyList<DepreciationPeriod> periods, int categoryCount)
    {
        var next = all.Where(r => r.AppliesFromYear > regulation.AppliesFromYear).Select(r => (int?)r.AppliesFromYear).Min();
        var closed = periods.Where(p => p.IsClosed && p.RegulationId == regulation.Id).Select(p => p.Year).Order().ToList();
        return new DepreciationRegulationDto(
            regulation.Id,
            regulation.Name,
            regulation.DocumentNumber,
            regulation.EffectiveFrom,
            regulation.AppliesFromYear,
            next - 1,
            regulation.MinCost,
            regulation.MinLifeYears,
            regulation.TransitionMethod,
            regulation.Note,
            categoryCount,
            closed.Count > 0,
            closed);
    }

    private static DepreciationRegulationDetails ToDetails(SaveDepreciationRegulationRequest r) => new(
        r.Name ?? string.Empty, r.DocumentNumber, r.EffectiveFrom, r.AppliesFromYear, r.MinCost, r.MinLifeYears, r.TransitionMethod, r.Note);

    private static bool CanDelete(AssetCostChange change, IReadOnlyList<AssetCostChange> changes, IReadOnlyList<DepreciationPeriod> periods) =>
        changes.Count > 0
        && changes.OrderBy(c => c.ChangedOn).ThenBy(c => c.RecordedAtUtc).Last().Id == change.Id
        && !periods.Any(p => p.IsClosed && p.Year >= change.ChangedOn.Year);

    private string? ComputeBlockedReason(int year, IReadOnlyList<DepreciationPeriod> periods, DepreciationRegulation? regulation)
    {
        if (regulation is null)
        {
            return $"Chưa có bộ quy định áp dụng cho năm {year}.";
        }

        if (year > Today().Year)
        {
            return $"Chưa đến năm {year}.";
        }

        if (periods.FirstOrDefault(p => p.Year == year) is { IsClosed: true })
        {
            return $"Hao mòn năm {year} đã chốt: mở chốt (ghi lý do) rồi mới tính lại.";
        }

        if (periods.Any(p => p.Year > year))
        {
            return $"Đã tính hao mòn năm sau năm {year}: xóa kỳ năm sau (chưa chốt) trước.";
        }

        if (periods.Any(p => p.Year < year) && periods.FirstOrDefault(p => p.Year == year - 1) is not { IsClosed: true })
        {
            return $"Chốt hao mòn năm {year - 1} trước khi tính năm {year}.";
        }

        return null;
    }

    private sealed record Sheet(
        IReadOnlyList<DepreciationPeriod> Periods,
        DepreciationPeriod? Period,
        DepreciationRegulation? Regulation,
        IReadOnlyList<DepreciationLineDto> Lines,
        int ToolCount);

    /// <summary>Dòng của kỳ đã tính; chưa tính thì dựng ước tính theo dữ liệu hiện tại (không lưu).</summary>
    private async Task<Sheet> SheetAsync(int year, CancellationToken cancellationToken)
    {
        var periods = await depreciation.ListPeriodsAsync(cancellationToken).ConfigureAwait(false);
        var regulations = await depreciation.ListRegulationsAsync(cancellationToken).ConfigureAwait(false);
        var period = periods.FirstOrDefault(p => p.Year == year);
        if (period is not null)
        {
            var lines = await depreciation.ListLinesAsync(period.Id, cancellationToken).ConfigureAwait(false);
            return new Sheet(
                periods,
                period,
                regulations.FirstOrDefault(r => r.Id == period.RegulationId),
                [.. lines.OrderBy(l => l.AssetCode, StringComparer.Ordinal).Select(ToDto)],
                period.ToolCount);
        }

        var regulation = DepreciationRegulation.For(regulations, year);
        if (regulation is null)
        {
            return new Sheet(periods, null, null, [], 0);
        }

        var built = await BuildAsync(year, regulation, periods, cancellationToken).ConfigureAwait(false);
        return new Sheet(periods, null, regulation, [.. built.Lines.Select(ToDto)], built.ToolCount);
    }

    private async Task<DepreciationSheet> BuildAsync(
        int year, DepreciationRegulation regulation, IReadOnlyList<DepreciationPeriod> periods, CancellationToken cancellationToken)
    {
        var previous = periods.FirstOrDefault(p => p.Year == year - 1);
        var previousLines = previous is null ? [] : await depreciation.ListLinesAsync(previous.Id, cancellationToken).ConfigureAwait(false);
        var context = new DepreciationContext(
            year,
            regulation,
            await depreciation.ListCategoriesAsync(regulation.Id, cancellationToken).ConfigureAwait(false),
            await depreciation.ListMappingsAsync(regulation.Id, cancellationToken).ConfigureAwait(false),
            (await equipment.ListTypesAsync(cancellationToken).ConfigureAwait(false)).ToDictionary(t => t.Id),
            (await departments.ListAsync(includeInactive: true, cancellationToken).ConfigureAwait(false)).ToDictionary(d => d.Id, d => d.Name),
            (await depreciation.ListFinancesAsync(cancellationToken).ConfigureAwait(false)).GroupBy(f => f.AssetId).ToDictionary(g => g.Key, g => g.First()),
            (await depreciation.ListCostChangesAsync(null, cancellationToken).ConfigureAwait(false)).ToLookup(c => c.AssetId),
            await depreciation.ListDisposedOnAsync(cancellationToken).ConfigureAwait(false),
            previousLines.GroupBy(l => l.AssetId).ToDictionary(g => g.Key, g => g.First()),
            previous?.RegulationId == regulation.Id);
        return DepreciationEngine.Build(context, await depreciation.ListAllAssetsAsync(cancellationToken).ConfigureAwait(false));
    }

    private async Task<AssetDepreciationDto> AssetDtoAsync(Asset asset, CancellationToken cancellationToken)
    {
        var year = Today().Year;
        var periods = await depreciation.ListPeriodsAsync(cancellationToken).ConfigureAwait(false);
        var regulations = await depreciation.ListRegulationsAsync(cancellationToken).ConfigureAwait(false);
        var regulation = DepreciationRegulation.For(regulations, year);
        var finance = await depreciation.GetFinanceAsync(asset.Id, cancellationToken).ConfigureAwait(false);
        var changes = await depreciation.ListCostChangesAsync(asset.Id, cancellationToken).ConfigureAwait(false);
        var stored = await depreciation.ListLinesForAssetAsync(asset.Id, cancellationToken).ConfigureAwait(false);
        var byYear = periods.ToDictionary(p => p.Year);
        var years = stored
            .Where(l => byYear.ContainsKey(l.Year))
            .OrderByDescending(l => l.Year)
            .Select(l => new AssetDepreciationYearDto(l.Year, byYear[l.Year].IsClosed, false, ToDto(l)))
            .ToList();
        var categories = regulation is null ? [] : await depreciation.ListCategoriesAsync(regulation.Id, cancellationToken).ConfigureAwait(false);
        DepreciationLineDto? current = years.FirstOrDefault(y => y.Year == year)?.Line;
        AssetClassification? classification = current?.Classification;
        if (current is null && regulation is not null && !byYear.ContainsKey(year))
        {
            var previous = stored.FirstOrDefault(l => l.Year == year - 1 && byYear.ContainsKey(year - 1));
            var context = new DepreciationContext(
                year,
                regulation,
                categories,
                await depreciation.ListMappingsAsync(regulation.Id, cancellationToken).ConfigureAwait(false),
                (await equipment.ListTypesAsync(cancellationToken).ConfigureAwait(false)).ToDictionary(t => t.Id),
                (await departments.ListAsync(includeInactive: true, cancellationToken).ConfigureAwait(false)).ToDictionary(d => d.Id, d => d.Name),
                finance is null ? new Dictionary<Guid, AssetFinance>() : new Dictionary<Guid, AssetFinance> { [asset.Id] = finance },
                changes.ToLookup(c => c.AssetId),
                await depreciation.ListDisposedOnAsync(cancellationToken).ConfigureAwait(false),
                previous is null ? new Dictionary<Guid, DepreciationLine>() : new Dictionary<Guid, DepreciationLine> { [asset.Id] = previous },
                previous is not null && byYear[year - 1].RegulationId == regulation.Id);
            var built = DepreciationEngine.Build(context, [asset]);
            if (built.Lines.Count > 0)
            {
                current = ToDto(built.Lines[0]);
                classification = current.Classification;
                years.Insert(0, new AssetDepreciationYearDto(year, false, true, current));
            }
            else if (built.ToolCount > 0)
            {
                classification = AssetClassification.Tool;
            }
        }

        return new AssetDepreciationDto(
            asset.Id,
            asset.Code,
            asset.Name,
            asset.Cost,
            year,
            regulation is null ? null : RegulationLabel(regulation),
            classification,
            current,
            new AssetFinanceDto(
                finance?.Kind ?? AssetAccountingKind.Auto,
                finance?.CategoryCode,
                finance?.LifeYears,
                finance?.StartYear,
                finance?.OpeningYear,
                finance?.OpeningAccumulated,
                finance?.Note),
            [
                .. changes.OrderByDescending(c => c.ChangedOn).ThenByDescending(c => c.RecordedAtUtc).Select(c => new AssetCostChangeDto(
                    c.Id, c.ChangedOn, c.Reason, c.Amount, c.CostBefore, c.CostAfter, c.DocumentNumber, c.Note, c.RecordedByName, c.RecordedAtUtc,
                    CanManage && !asset.IsDisposed && CanDelete(c, changes, periods))),
            ],
            years,
            [.. categories.OrderBy(c => c.SortOrder).ThenBy(c => c.Code, StringComparer.Ordinal).Select(ToDto)],
            years.Where(y => y.Closed).Select(y => (int?)y.Year).Max(),
            CanManage && !asset.IsDisposed);
    }

    private static DepreciationCategoryDto ToDto(DepreciationCategory c) => new(c.Id, c.Code, c.Name, c.GroupName, c.LifeYears, c.RatePercent, c.SortOrder);

    private async Task<List<int>> ClosedYearsOfAsync(Guid assetId, CancellationToken cancellationToken)
    {
        var closed = (await depreciation.ListPeriodsAsync(cancellationToken).ConfigureAwait(false)).Where(p => p.IsClosed).Select(p => p.Year).ToHashSet();
        return closed.Count == 0
            ? []
            : [.. (await depreciation.ListLinesForAssetAsync(assetId, cancellationToken).ConfigureAwait(false)).Where(l => closed.Contains(l.Year)).Select(l => l.Year)];
    }

    private sealed record Editable(DepreciationRegulation? Regulation, IReadOnlyList<DepreciationRegulation> Regulations, Error? Error);

    /// <summary>Bộ quy định để sửa: chỉ Phòng TCKT, và bộ chưa dùng cho năm đã chốt (đã dùng thì lập bộ mới).</summary>
    private async Task<Editable> EditableRegulationAsync(Guid id, CancellationToken cancellationToken)
    {
        if (!CanManage)
        {
            return new Editable(null, [], ManageOnly);
        }

        var regulations = await depreciation.ListRegulationsAsync(cancellationToken).ConfigureAwait(false);
        if (regulations.FirstOrDefault(r => r.Id == id) is not { } regulation)
        {
            return new Editable(null, regulations, RegulationNotFound);
        }

        var periods = await depreciation.ListPeriodsAsync(cancellationToken).ConfigureAwait(false);
        return periods.Where(p => p.IsClosed && p.RegulationId == id).Select(p => (int?)p.Year).Max() is { } closedYear
            ? new Editable(
                null,
                regulations,
                Error.BusinessRule(
                    "equipment.regulation_locked",
                    $"Bộ quy định đã dùng để chốt hao mòn năm {closedYear}, không sửa được. Quy định thay đổi thì lập bộ quy định mới áp dụng từ năm sau; cần sửa thì mở chốt trước."))
            : new Editable(regulation, regulations, null);
    }

    private async Task<DepreciationRegulationDetailDto> DetailAsync(
        DepreciationRegulation regulation, IReadOnlyList<DepreciationRegulation> regulations, CancellationToken cancellationToken)
    {
        var periods = await depreciation.ListPeriodsAsync(cancellationToken).ConfigureAwait(false);
        var categories = await depreciation.ListCategoriesAsync(regulation.Id, cancellationToken).ConfigureAwait(false);
        var mappings = (await depreciation.ListMappingsAsync(regulation.Id, cancellationToken).ConfigureAwait(false))
            .GroupBy(m => m.EquipmentTypeId)
            .ToDictionary(g => g.Key, g => g.First().CategoryId);
        var types = await equipment.ListTypesAsync(cancellationToken).ConfigureAwait(false);
        var dto = ToDto(regulation, regulations, periods, categories.Count);
        return new DepreciationRegulationDetailDto(
            dto,
            [.. categories.OrderBy(c => c.SortOrder).ThenBy(c => c.Code, StringComparer.Ordinal).Select(ToDto)],
            [
                .. types
                    .OrderBy(t => t.Group)
                    .ThenBy(t => t.Name, StringComparer.Create(CultureInfo.GetCultureInfo("vi-VN"), ignoreCase: true))
                    .Select(t => new DepreciationTypeMappingDto(
                        t.Id, t.Code, t.Name, t.Group, t.IsActive, mappings.TryGetValue(t.Id, out var categoryId) ? categoryId : null)),
            ],
            CanManage && !dto.Locked);
    }

    private async Task<RepairActor> ActorAsync(CancellationToken cancellationToken)
    {
        var user = currentUser.UserId is { } id ? await users.GetByIdAsync(id, cancellationToken).ConfigureAwait(false) : null;
        return new RepairActor(currentUser.UserId, user?.FullName ?? currentUser.UserName ?? "Không rõ");
    }
}
