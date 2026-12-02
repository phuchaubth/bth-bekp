using Consent.Application.Abstractions;
using Consent.Application.Common;
using Consent.Domain.Authorization;
using Consent.Domain.Common;
using Consent.Domain.Equipment;
using Consent.Shared;

namespace Consent.Application.Equipment;

/// <summary>
/// Danh mục loại thiết bị (quyết định 70), nhóm CNTT hoặc y tế (quyết định 74), lịch kiểm định, bảo hiểm cần theo dõi (quyết định
/// 82): mọi tài khoản dùng phân hệ xem được (để lọc, chọn); chỉ phòng quản lý thiết bị thêm, sửa. Không xóa: hết dùng thì ngưng sử dụng.
/// </summary>
public sealed class EquipmentCatalogService(IEquipmentRepository equipment, IUnitOfWork unitOfWork, ICurrentUser currentUser, IClock clock)
{
    private static readonly Error Forbidden = Error.Forbidden("equipment.forbidden", "Chỉ phòng quản lý thiết bị được khai báo loại thiết bị.");

    public async Task<Result<IReadOnlyList<EquipmentTypeDto>>> ListTypesAsync(CancellationToken cancellationToken)
    {
        if (!EquipmentAccess.CanUse(currentUser))
        {
            return Error.Forbidden("equipment.forbidden", "Không có quyền phân hệ trang thiết bị.");
        }

        var counts = await equipment.CountAssetsByTypeAsync(cancellationToken).ConfigureAwait(false);
        var types = await equipment.ListTypesAsync(cancellationToken).ConfigureAwait(false);
        return types
            .OrderByDescending(t => t.IsActive)
            .ThenBy(t => t.Name, VietnameseComparer.Instance)
            .Select(t => ToDto(t, counts))
            .ToList();
    }

    public async Task<Result<EquipmentTypeDto>> CreateTypeAsync(SaveEquipmentTypeRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (!currentUser.HasPermission(Permissions.EquipmentManage))
        {
            return Forbidden;
        }

        if (await ValidateAsync(request, null, cancellationToken).ConfigureAwait(false) is { } invalid)
        {
            return invalid;
        }

        var type = EquipmentType.Create(
            request.Code!,
            request.Name!,
            request.HasStorage ?? false,
            request.LifespanYears ?? EquipmentType.DefaultLifespanYears,
            clock.UtcNow,
            request.Group ?? EquipmentGroup.It,
            request.InspectionKinds ?? []);
        equipment.Add(type);
        await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return ToDto(type, new Dictionary<Guid, int>());
    }

    public async Task<Result<EquipmentTypeDto>> UpdateTypeAsync(Guid id, SaveEquipmentTypeRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (!currentUser.HasPermission(Permissions.EquipmentManage))
        {
            return Forbidden;
        }

        if (await equipment.GetTypeAsync(id, cancellationToken).ConfigureAwait(false) is not { } type)
        {
            return Error.NotFound("equipment.type_not_found", "Không tìm thấy loại thiết bị.");
        }

        if (await ValidateAsync(request, id, cancellationToken).ConfigureAwait(false) is { } invalid)
        {
            return invalid;
        }

        type.Update(
            request.Code!,
            request.Name!,
            request.Group ?? type.Group,
            request.HasStorage ?? type.HasStorage,
            request.LifespanYears ?? type.LifespanYears,
            request.IsActive ?? type.IsActive,
            request.InspectionKinds ?? type.InspectionKinds);
        await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return ToDto(type, await equipment.CountAssetsByTypeAsync(cancellationToken).ConfigureAwait(false));
    }

    private async Task<Error?> ValidateAsync(SaveEquipmentTypeRequest request, Guid? id, CancellationToken cancellationToken)
    {
        var code = EquipmentText.NormalizeCode(request.Code);
        if (!EquipmentText.IsTypeCode(code))
        {
            return Error.ValidationField("code", $"Mã loại: 1 đến {EquipmentType.CodeMaxLength} chữ cái không dấu hoặc chữ số.");
        }

        if (string.IsNullOrWhiteSpace(request.Name) || request.Name.Trim().Length > EquipmentType.NameMaxLength)
        {
            return Error.ValidationField("name", $"Tên loại thiết bị: 1 đến {EquipmentType.NameMaxLength} ký tự.");
        }

        if (request.Group is { } group && !Enum.IsDefined(group))
        {
            return Error.ValidationField("group", EquipmentType.GroupRequiredMessage);
        }

        if (request.LifespanYears is < EquipmentType.MinLifespanYears or > EquipmentType.MaxLifespanYears)
        {
            return Error.ValidationField(
                "lifespanYears", $"Tuổi thọ dự kiến từ {EquipmentType.MinLifespanYears} đến {EquipmentType.MaxLifespanYears} năm.");
        }

        if (request.InspectionKinds is { } kinds && EquipmentType.NormalizeKinds(kinds) is null)
        {
            return Error.ValidationField("inspectionKinds", EquipmentType.InspectionKindsInvalidMessage);
        }

        return await equipment.TypeCodeExistsAsync(code, id, cancellationToken).ConfigureAwait(false)
            ? Error.ValidationField("code", "Mã loại thiết bị đã có.")
            : null;
    }

    private static EquipmentTypeDto ToDto(EquipmentType type, IReadOnlyDictionary<Guid, int> counts) =>
        new(
            type.Id,
            type.Code,
            type.Name,
            type.Group,
            type.HasStorage,
            type.LifespanYears,
            type.IsActive,
            counts.GetValueOrDefault(type.Id),
            type.InspectionKinds);
}

/// <summary>Lỗi quy tắc nghiệp vụ của phân hệ thiết bị từ <see cref="DomainException"/>.</summary>
internal static class EquipmentErrors
{
    public static Error Rule(DomainException exception) => Error.BusinessRule("equipment.rule", exception.Message);
}
