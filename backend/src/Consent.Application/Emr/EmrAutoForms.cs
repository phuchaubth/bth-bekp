using Consent.Application.Abstractions;
using Consent.Application.ConsentForms;

namespace Consent.Application.Emr;

/// <summary>Phiếu nào đang thuộc diện tự gửi, theo cấu hình lúc hỏi (quyết định 206).</summary>
public sealed class EmrAutoForms(
    IEmrGateway gateway, IEmrRepository emr, EmrSettingsService settings, ConsentEncounterService encounters, IClock clock)
{
    /// <summary>Cách tìm phiếu tự gửi được, kèm số phút chờ sau khi ký; <c>null</c> khi không tự gửi hoặc chưa mẫu nào có nơi lưu.</summary>
    internal async Task<(EmrAutoSearch Search, int WaitMinutes)?> CurrentAsync(CancellationToken cancellationToken)
    {
        if (gateway.Target is not { } target
            || await settings.ActiveAutoAsync(cancellationToken).ConfigureAwait(false) is not { } auto
            || auto.EarliestSigning(clock.UtcNow) is not { } from)
        {
            return null;
        }

        var templates = (await emr.ListPlacesAsync(target, cancellationToken).ConfigureAwait(false))
            .Where(p => !p.FolderInpatient && EmrPlaceService.WrongTree(p.FormKind, p.TemplateCode, p.FolderInpatient) is null)
            .Select(p => (p.FormKind, p.TemplateCode))
            .ToList();
        return templates.Count == 0
            ? null
            : (new EmrAutoSearch(target, from, templates, NeedsPatientCode: !encounters.CanLookUpHis), auto.WaitMinutes);
    }
}
