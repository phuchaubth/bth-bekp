using Consent.Application.Abstractions;
using Consent.Application.Patients;
using Consent.Application.Settings;
using Consent.Domain.ConsentForms;
using Consent.Shared;
using Microsoft.Extensions.Options;

namespace Consent.Application.ConsentForms;

/// <summary>
/// Gắn phiếu với lượt tiếp nhận trên HIS (quyết định 25): khi quản trị bật (Cấu hình hệ thống), người ký hoàn tất phiếu (tiếp
/// nhận, bác sĩ…) bắt buộc chọn một lượt tiếp nhận của người bệnh — mặc định các lượt trong ngày, mới nhất trước, hoặc từ
/// ngày đến ngày — kèm các phiếu đã gắn vào từng lượt. Lượt chọn được máy chủ tra lại HIS (đúng người bệnh, đúng ngày) rồi mới
/// gắn. Trạng thái bật/tắt được đọc lại ở mỗi yêu cầu nên tắt là có hiệu lực ngay (HIS lỗi thì tắt để hoàn tất tiếp).
/// HIS được tra theo mã y tế; hồ sơ chưa có mã, hoặc tra theo mã không thấy lượt nào, thì tra theo số CCCD (quyết định 125).
/// Theo mã và CCCD vẫn không thấy (hoặc hồ sơ chưa có cả hai) thì gợi ý các lượt theo họ tên kèm năm sinh trong hồ sơ (quyết
/// định 126); danh sách gợi ý có đánh dấu và kèm mã, họ tên, năm sinh trên HIS để nhân viên đối chiếu trước khi chọn.
/// </summary>
public sealed class ConsentEncounterService(
    ConsentFormService formService,
    IConsentFormRepository forms,
    IPatientRepository patients,
    IEncounterSource source,
    EncounterSettingsService encounterSettings,
    IClock clock,
    IOptions<HisOptions> timeouts)
{
    /// <summary>Khoảng ngày dài nhất được tra (bằng giới hạn của API thông tin người bệnh).</summary>
    public const int MaxDays = 366;

    private static readonly Error NotFound = Error.NotFound("consent_forms.not_found", "Không tìm thấy phiếu.");

    private static readonly Error BundleNotFound = Error.NotFound("consent_forms.bundle_not_found", "Không tìm thấy bộ phiếu.");

    private static readonly Error Disabled = Error.BusinessRule(
        "consent_forms.encounters_disabled", "Gắn phiếu với lượt tiếp nhận đang tắt (Quản trị → Cấu hình hệ thống).");

    private static readonly Error Unavailable = Error.BusinessRule(
        "consent_forms.encounters_unavailable", "Không lấy được danh sách tiếp nhận từ HIS. Vui lòng thử lại sau ít phút.");

    private static readonly Error NoPatientKey = Error.BusinessRule(
        "consent_forms.encounters_no_patient_key",
        "Hồ sơ người bệnh chưa có mã y tế hay số CCCD nên chưa tìm được lượt tiếp nhận. Hãy bổ sung hồ sơ rồi thử lại.");

    private DateOnly Today => DateOnly.FromDateTime(clock.UtcNow.ToOffset(ConsentFormService.VietnamOffset).DateTime);

    public async Task<Result<EncounterListDto>> ListForFormAsync(Guid formId, DateOnly? from, DateOnly? to, CancellationToken cancellationToken)
    {
        var form = await formService.LoadInScopeAsync(formId, cancellationToken).ConfigureAwait(false);
        return form is null ? NotFound : await ListAsync(form.PatientId, from, to, cancellationToken).ConfigureAwait(false);
    }

    public async Task<Result<EncounterListDto>> ListForBundleAsync(Guid bundleId, DateOnly? from, DateOnly? to, CancellationToken cancellationToken)
    {
        var bundle = await formService.LoadBundleInScopeAsync(bundleId, cancellationToken).ConfigureAwait(false);
        return bundle.Count == 0 ? BundleNotFound : await ListAsync(bundle[0].PatientId, from, to, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// Lượt tiếp nhận gắn khi hoàn tất: đang tắt thì không gắn (null); đang bật thì bắt buộc chọn, và lượt phải có trên HIS
    /// trong ngày đã chọn của đúng người bệnh.
    /// </summary>
    internal async Task<Result<ResolvedEncounter?>> ResolveAsync(
        Guid patientId, string? encounterNo, DateOnly? encounterDate, CancellationToken cancellationToken)
    {
        if (!await encounterSettings.IsActiveAsync(cancellationToken).ConfigureAwait(false))
        {
            return (ResolvedEncounter?)null;
        }

        var number = encounterNo?.Trim();
        if (string.IsNullOrEmpty(number) || encounterDate is not { } date)
        {
            return Error.ValidationField("encounterNo", "Vui lòng chọn lượt tiếp nhận của người bệnh mà phiếu thuộc về.");
        }

        var found = await FindAsync(patientId, date, date, cancellationToken).ConfigureAwait(false);
        if (found.IsFailure)
        {
            return found.Error!;
        }

        var match = found.Value.Encounters.FirstOrDefault(e => string.Equals(e.EncounterNo, number, StringComparison.OrdinalIgnoreCase));
        return match is null
            ? Error.ValidationField("encounterNo", "Lượt tiếp nhận đã chọn không còn trên HIS hoặc không thuộc người bệnh này; hãy tải lại danh sách.")
            : new ResolvedEncounter(
                new ConsentEncounter(match.EncounterNo, ToHospitalTime(match.ReceivedAt), match.Place, match.ReceivedBy), found.Value.ByName);
    }

    private async Task<Result<EncounterListDto>> ListAsync(Guid patientId, DateOnly? from, DateOnly? to, CancellationToken cancellationToken)
    {
        if (!await encounterSettings.IsActiveAsync(cancellationToken).ConfigureAwait(false))
        {
            return Disabled;
        }

        var start = from ?? Today;
        var end = to ?? start;
        if (end < start || end.DayNumber - start.DayNumber >= MaxDays)
        {
            return Error.ValidationField("from", $"Khoảng ngày không hợp lệ (từ ngày không sau đến ngày, tối đa {MaxDays} ngày).");
        }

        var found = await FindAsync(patientId, start, end, cancellationToken).ConfigureAwait(false);
        if (found.IsFailure)
        {
            return found.Error!;
        }

        var (encounters, byName) = found.Value;
        var numbers = encounters.Select(e => e.EncounterNo).ToList();
        var attached = await forms.ListByEncountersAsync(patientId, numbers, cancellationToken).ConfigureAwait(false);

        List<EncounterOptionDto> items =
        [
            .. encounters
                .OrderByDescending(e => e.ReceivedAt)
                .Select(e => new EncounterOptionDto(
                    e.EncounterNo,
                    ToHospitalTime(e.ReceivedAt),
                    e.Place,
                    e.ReceivedBy,
                    [.. attached
                        .Where(f => string.Equals(f.EncounterNo, e.EncounterNo, StringComparison.OrdinalIgnoreCase))
                        .Select(f => new EncounterFormDto(f.Id, f.FormNo, f.TemplateName, f.Status))],
                    byName && e.Patient is { } his ? new EncounterHisPatientDto(his.PatientCode, his.FullName, his.BirthYear) : null)),
        ];
        return new EncounterListDto(start, end, items, byName);
    }

    /// <summary>
    /// Tra HIS theo mã y tế trong hồ sơ người bệnh. Hồ sơ chưa có mã, hoặc tra theo mã không thấy lượt nào trong khoảng ngày (ví dụ
    /// HIS cấp mã mới cho người bệnh mà hồ sơ còn giữ mã cũ), thì tra theo số CCCD (quyết định 125). Vẫn không thấy (hoặc hồ sơ
    /// chưa có cả mã lẫn CCCD) thì tra theo họ tên kèm năm sinh trong hồ sơ, chỉ giữ lượt có họ tên (không phân biệt hoa thường,
    /// dấu) và năm sinh trên HIS khớp hồ sơ (quyết định 126). Mỗi lần tra một khóa, mỗi lần có thời gian chờ riêng; lỗi hay quá
    /// thời gian thì báo không lấy được. Nguồn chưa tra được theo họ tên thì như trước: danh sách trống, hoặc báo hồ sơ chưa có mã
    /// y tế hay số CCCD.
    /// </summary>
    private async Task<Result<EncounterLookup>> FindAsync(Guid patientId, DateOnly from, DateOnly to, CancellationToken cancellationToken)
    {
        var patient = await patients.GetByIdAsync(patientId, cancellationToken).ConfigureAwait(false);
        if (patient is null)
        {
            return NoPatientKey;
        }

        (string? PatientCode, string? CitizenId)[] keys = [(patient.PatientCode, null), (null, patient.CitizenId)];
        foreach (var (patientCode, citizenId) in keys.Where(k => k.PatientCode is not null || k.CitizenId is not null))
        {
            var result = await SearchAsync(token => source.FindAsync(patientCode, citizenId, from, to, token), cancellationToken)
                .ConfigureAwait(false);
            if (result.Status != EncounterSourceStatus.Found)
            {
                return Unavailable;
            }

            if (Attachable(result.Encounters) is { Count: > 0 } found)
            {
                return new EncounterLookup(found, ByName: false);
            }
        }

        var fullName = EncounterNameMatch.Normalize(patient.FullName);
        var birthYear = patient.DateOfBirth.Year;
        var byName = fullName is { Length: <= EncounterNameMatch.MaxLength }
            ? await SearchAsync(token => source.FindByNameAsync(fullName, birthYear, from, to, token), cancellationToken).ConfigureAwait(false)
            : EncounterSourceResult.NotSupported;
        if (byName.Status == EncounterSourceStatus.Unavailable)
        {
            return Unavailable;
        }

        if (byName.Status == EncounterSourceStatus.Found
            && Attachable(byName.Encounters)
                .Where(e => e.Patient is { } his && his.BirthYear == birthYear && EncounterNameMatch.Same(his.FullName, fullName))
                .ToList() is { Count: > 0 } suggested)
        {
            return new EncounterLookup(suggested, ByName: true);
        }

        return patient.PatientCode is null && patient.CitizenId is null ? NoPatientKey : new EncounterLookup([], ByName: false);
    }

    /// <summary>
    /// Một lần tra HIS với thời gian chờ riêng; lỗi hay quá thời gian (không phải người dùng hủy) thì trả về
    /// <see cref="EncounterSourceResult.Unavailable"/>.
    /// </summary>
    private async Task<EncounterSourceResult> SearchAsync(
        Func<CancellationToken, Task<EncounterSourceResult>> search, CancellationToken cancellationToken)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(TimeSpan.FromSeconds(Math.Max(1, timeouts.Value.TimeoutSeconds)));
        try
        {
            return await search(timeout.Token).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            return EncounterSourceResult.Unavailable;
        }
#pragma warning disable CA1031 // Nguồn lỗi bất kỳ chỉ báo "không lấy được", không làm hỏng màn hình xác nhận.
        catch (Exception ex) when (ex is not OperationCanceledException)
#pragma warning restore CA1031
        {
            return EncounterSourceResult.Unavailable;
        }
    }

    /// <summary>Số tiếp nhận quá dài (dữ liệu HIS bất thường) không gắn được vào phiếu: không đưa lên danh sách để chọn.</summary>
    private static List<ExternalEncounter> Attachable(IReadOnlyList<ExternalEncounter> encounters) =>
        [.. encounters.Where(e => e.EncounterNo.Trim() is { Length: > 0 and <= ConsentEncounter.NumberMaxLength })];

    /// <summary>Giờ HIS là giờ bệnh viện (UTC+7, không có múi giờ trong CSDL).</summary>
    internal static DateTimeOffset ToHospitalTime(DateTime local) =>
        new(DateTime.SpecifyKind(local, DateTimeKind.Unspecified), ConsentFormService.VietnamOffset);

    /// <summary>Các lượt tra được, và đó có phải là gợi ý theo họ tên, năm sinh không (quyết định 126).</summary>
    private sealed record EncounterLookup(IReadOnlyList<ExternalEncounter> Encounters, bool ByName);
}

/// <summary>Lượt tiếp nhận gắn khi hoàn tất, và lượt đó có được chọn từ danh sách gợi ý theo họ tên không (ghi nhật ký).</summary>
internal sealed record ResolvedEncounter(ConsentEncounter Encounter, bool SuggestedByName);
