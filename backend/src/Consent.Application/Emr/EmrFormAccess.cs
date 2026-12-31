using Consent.Application.Abstractions;
using Consent.Application.ConsentForms;
using Consent.Application.OutpatientAssessments;
using Consent.Domain.Authorization;
using Consent.Domain.Emr;

namespace Consent.Application.Emr;

/// <summary>Phiếu người đang đăng nhập xem được, theo quyền và khoa của họ như ở danh sách phiếu.</summary>
public sealed class EmrFormAccess(
    ConsentFormService formService, OutpatientAssessmentService assessmentService, EmrFormReader reader, ICurrentUser currentUser)
{
    internal EmrFormScope ScopeOf(EmrTarget target, Guid? departmentId = null) => new(
        target,
        currentUser.HasPermission(Permissions.ConsentsRead),
        assessmentService.CanRead,
        currentUser.HasPermission(Permissions.ScopeAllDepartments),
        currentUser.DepartmentIds,
        currentUser.UserId,
        departmentId);

    /// <summary><c>null</c> khi không có phiếu hoặc người dùng không xem được.</summary>
    internal async Task<EmrSourceForm?> LoadAsync(EmrFormKey key, CancellationToken cancellationToken)
    {
        if (key.Kind == EmrFormKind.Assessment)
        {
            var loaded = await assessmentService.LoadAsync(key.FormId, cancellationToken).ConfigureAwait(false);
            return loaded.IsFailure ? null : reader.Read(loaded.Value);
        }

        return currentUser.HasPermission(Permissions.ConsentsRead)
            && await formService.LoadInScopeAsync(key.FormId, cancellationToken).ConfigureAwait(false) is { } form
                ? await reader.ReadAsync(form, cancellationToken).ConfigureAwait(false)
                : null;
    }
}
