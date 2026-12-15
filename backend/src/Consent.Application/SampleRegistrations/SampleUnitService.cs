using Consent.Application.Abstractions;
using Consent.Application.Common;
using Consent.Domain.Authorization;
using Consent.Domain.Common;
using Consent.Domain.SampleRegistrations;
using Consent.Shared;

namespace Consent.Application.SampleRegistrations;

/// <summary>
/// Danh mục đơn vị gửi mẫu (quyết định 118): người quản lý (<see cref="Permissions.SamplesManage"/>) thêm, sửa, ngưng dùng; bệnh
/// viện (xem, nhận mẫu) xem để lọc, xuất theo đơn vị; quản trị người dùng xem để gắn tài khoản với đơn vị. Không xóa (phiếu đã lập
/// vẫn ghi đơn vị).
/// </summary>
public sealed class SampleUnitService(
    ISampleUnitRepository units,
    IUnitOfWork unitOfWork,
    ICurrentUser currentUser,
    IClock clock)
{
    private static readonly Error Forbidden = Error.Forbidden(
        "samples.forbidden", "Chỉ bộ phận nhận mẫu của bệnh viện được thêm, sửa đơn vị gửi mẫu.");

    private static readonly Error NotFound = Error.NotFound("samples.unit_not_found", "Không tìm thấy đơn vị gửi mẫu.");

    private bool CanList =>
        currentUser.HasPermission(Permissions.SamplesManage)
        || currentUser.HasPermission(Permissions.SamplesRead)
        || currentUser.HasPermission(Permissions.SamplesReceive)
        || currentUser.HasPermission(Permissions.UsersRead)
        || currentUser.HasPermission(Permissions.UsersManage);

    /// <summary>Mọi đơn vị (cả đơn vị ngưng dùng), xếp theo tên: bệnh viện, quản trị người dùng.</summary>
    public async Task<Result<IReadOnlyList<SampleUnitDto>>> ListAsync(CancellationToken cancellationToken)
    {
        if (!CanList)
        {
            return Error.Forbidden("samples.forbidden", "Không có quyền xem danh mục đơn vị gửi mẫu.");
        }

        var all = await units.ListAsync(cancellationToken).ConfigureAwait(false);
        var accounts = await units.CountAccountsAsync(cancellationToken).ConfigureAwait(false);
        return all
            .OrderBy(u => u.Name, VietnameseComparer.Instance)
            .ThenBy(u => u.Code, StringComparer.Ordinal)
            .Select(u => ToDto(u, accounts.GetValueOrDefault(u.Id)))
            .ToList();
    }

    public async Task<Result<SampleUnitDto>> CreateAsync(SaveSampleUnitRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (!currentUser.HasPermission(Permissions.SamplesManage))
        {
            return Forbidden;
        }

        SampleUnit unit;
        try
        {
            unit = SampleUnit.Create(request.Code, request.Name, request.Note, clock.UtcNow);
            if (!request.IsActive)
            {
                unit.Update(request.Code, request.Name, request.Note, isActive: false, clock.UtcNow);
            }
        }
        catch (DomainException ex)
        {
            return Error.BusinessRule("samples.unit_rule", ex.Message);
        }

        if (await units.CodeExistsAsync(unit.Code, null, cancellationToken).ConfigureAwait(false))
        {
            return DuplicateCode(unit.Code);
        }

        units.Add(unit);
        await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return ToDto(unit, 0);
    }

    public async Task<Result<SampleUnitDto>> UpdateAsync(Guid id, SaveSampleUnitRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (!currentUser.HasPermission(Permissions.SamplesManage))
        {
            return Forbidden;
        }

        if (await units.GetAsync(id, cancellationToken).ConfigureAwait(false) is not { } unit)
        {
            return NotFound;
        }

        var code = SampleUnit.NormalizeCode(request.Code);
        if (code != unit.Code && await units.CodeExistsAsync(code, unit.Id, cancellationToken).ConfigureAwait(false))
        {
            return DuplicateCode(code);
        }

        try
        {
            unit.Update(request.Code, request.Name, request.Note, request.IsActive, clock.UtcNow);
        }
        catch (DomainException ex)
        {
            return Error.BusinessRule("samples.unit_rule", ex.Message);
        }

        await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        var accounts = await units.CountAccountsAsync(cancellationToken).ConfigureAwait(false);
        return ToDto(unit, accounts.GetValueOrDefault(unit.Id));
    }

    internal static SampleUnitRefDto ToRef(SampleUnit unit) => new(unit.Id, unit.Code, unit.Name, unit.IsActive);

    private static SampleUnitDto ToDto(SampleUnit unit, int accounts) =>
        new(unit.Id, unit.Code, unit.Name, unit.Note, unit.IsActive, accounts, unit.UpdatedAtUtc);

    private static Error DuplicateCode(string code) =>
        Error.Conflict("samples.unit_code_exists", $"Mã đơn vị \"{code}\" đã có. Chọn mã khác.");
}
