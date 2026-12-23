using System.Text.Json;
using Consent.Application.Abstractions;
using Consent.Application.Common;
using Consent.Application.Patients;
using Consent.Application.Settings;
using Consent.Domain.Auditing;
using Consent.Domain.ConsentForms;
using Consent.Domain.Patients;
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
/// Hồ sơ chưa có mã y tế thì được điền mã người bệnh trên HIS của lượt đã gắn (quyết định 127): lúc hoàn tất phiếu, và lúc mở
/// trang xuất PDF cho phiếu đã gắn lượt từ trước. Mã phải khớp mọi lượt đã gắn vào các phiếu hoàn tất của hồ sơ; mỗi lần điền
/// lưu riêng, lưu không được (hồ sơ vừa được cập nhật cùng lúc) thì bỏ qua lần đó.
/// </summary>
public sealed class ConsentEncounterService(
    ConsentFormService formService,
    IConsentFormRepository forms,
    IPatientRepository patients,
    IEncounterSource source,
    EncounterSettingsService encounterSettings,
    IUnitOfWork unitOfWork,
    IClock clock,
    IOptions<HisOptions> timeouts)
{
    /// <summary>Khoảng ngày dài nhất được tra (bằng giới hạn của API thông tin người bệnh).</summary>
    public const int MaxDays = 366;

    private static readonly Error NotFound = Error.NotFound("consent_forms.not_found", "Không tìm thấy phiếu.");

    private static readonly Error BundleNotFound = Error.NotFound("consent_forms.bundle_not_found", "Không tìm thấy bộ phiếu.");

    internal const string DisabledCode = "consent_forms.encounters_disabled";
    internal const string UnavailableCode = "consent_forms.encounters_unavailable";
    internal const string NoPatientKeyCode = "consent_forms.encounters_no_patient_key";

    private static readonly Error Disabled = Error.BusinessRule(
        DisabledCode, "Gắn phiếu với lượt tiếp nhận đang tắt (Quản trị → Cấu hình hệ thống).");

    private static readonly Error Unavailable = Error.BusinessRule(
        UnavailableCode, "Không lấy được danh sách tiếp nhận từ HIS. Vui lòng thử lại sau ít phút.");

    private static readonly Error NoPatientKey = Error.BusinessRule(
        NoPatientKeyCode,
        "Hồ sơ người bệnh chưa có mã y tế hay số CCCD nên chưa tìm được lượt tiếp nhận. Hãy bổ sung hồ sơ rồi thử lại.");

    private DateOnly Today => DateOnly.FromDateTime(clock.UtcNow.ToOffset(ConsentFormService.VietnamOffset).DateTime);

    /// <summary>Đã cấu hình API thông tin người bệnh: tra được HIS để lấy mã y tế của lượt đã gắn (quyết định 127).</summary>
    internal bool CanLookUpHis => source.IsEnabled;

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
    /// Lượt tiếp nhận của một người bệnh trong khoảng ngày, cho phân hệ khác gắn hồ sơ với lượt tiếp nhận (phiếu nhận định ban đầu
    /// ngoại trú, quyết định 137). Người gọi tự kiểm tra quyền; lỗi dùng các mã <see cref="DisabledCode"/>,
    /// <see cref="UnavailableCode"/>, <see cref="NoPatientKeyCode"/>.
    /// </summary>
    internal Task<Result<EncounterListDto>> ListForPatientAsync(Guid patientId, DateOnly? from, DateOnly? to, CancellationToken cancellationToken) =>
        ListAsync(patientId, from, to, cancellationToken);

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
                new ConsentEncounter(match.EncounterNo, ToHospitalTime(match.ReceivedAt), match.Place, match.ReceivedBy),
                found.Value.ByName,
                HisPatientCodeOf(match));
    }

    /// <summary>
    /// Sau khi phiếu đã hoàn tất và đã lưu (quyết định 127): hồ sơ chưa có mã y tế thì điền mã người bệnh trên HIS của lượt vừa
    /// gắn, lưu riêng. Chỉ điền khi lượt đó là lượt duy nhất đã gắn vào các phiếu hoàn tất của hồ sơ; hồ sơ còn phiếu gắn lượt khác
    /// thì để trang xuất PDF tra lại HIS cho mọi lượt rồi mới điền. Hồ sơ đã có mã thì giữ nguyên; mã đã thuộc hồ sơ khác thì không
    /// điền. Lưu không được (hồ sơ vừa được cập nhật cùng lúc) thì bỏ qua: phiếu vẫn hoàn tất, trang xuất PDF điền sau.
    /// </summary>
    internal async Task FillPatientCodeAfterCompletionAsync(Guid patientId, ResolvedEncounter? resolved, CancellationToken cancellationToken)
    {
        if (resolved is not { HisPatientCode: { } hisPatientCode, Encounter: var attached })
        {
            return;
        }

        var patient = await patients.GetByIdAsync(patientId, cancellationToken).ConfigureAwait(false);
        if (patient is null || patient.PatientCode is not null)
        {
            return;
        }

        var day = HospitalDay(attached.ReceivedAt);
        var linked = await forms.ListLinkedEncountersAsync(patientId, cancellationToken).ConfigureAwait(false);
        if (linked.All(l => HospitalDay(l.ReceivedAt) == day
                            && string.Equals(l.EncounterNo.Trim(), attached.Number, StringComparison.OrdinalIgnoreCase)))
        {
            await FillAndSaveAsync(patient, hisPatientCode, attached.Number, "complete", cancellationToken).ConfigureAwait(false);
        }
    }

    /// <summary>
    /// Trang xuất PDF (quyết định 127): hồ sơ chưa có mã y tế mà phiếu đã gắn lượt tiếp nhận thì tra lại HIS để lấy mã người bệnh
    /// của mọi lượt đã gắn vào các phiếu hoàn tất của hồ sơ (cả phiếu ngoài khoảng ngày, ngoài khoa của người xuất). Lượt đã gắn
    /// tìm được theo số CCCD (quyết định 125) hoặc họ tên kèm năm sinh (quyết định 126) nên tra lần lượt theo hai cách, mỗi ngày
    /// tiếp nhận một lần, mỗi lần có thời gian chờ riêng; chỉ nhận lượt có đúng số tiếp nhận đã gắn trong đúng ngày đó (lượt tra theo
    /// họ tên còn phải đúng họ tên, năm sinh của hồ sơ). Mọi lượt đều tra được và mang cùng một mã thì điền mã đó và lưu ngay; có lượt
    /// không tra được thì không điền; thấy hai mã khác nhau thì dừng tra, không điền.
    /// </summary>
    internal async Task<PatientCodeFill> FillPatientCodeFromHisAsync(Guid patientId, CancellationToken cancellationToken)
    {
        var patient = await patients.GetByIdAsync(patientId, cancellationToken).ConfigureAwait(false);
        if (patient is null)
        {
            return PatientCodeFill.NotFound;
        }

        if (patient.PatientCode is not null)
        {
            return PatientCodeFill.AlreadyHasCode;
        }

        var linked = await forms.ListLinkedEncountersAsync(patientId, cancellationToken).ConfigureAwait(false);

        var searches = new List<Func<DateOnly, CancellationToken, Task<EncounterSourceResult>>>();
        if (patient.CitizenId is { } citizenId)
        {
            searches.Add((day, token) => source.FindAsync(null, citizenId, day, day, token));
        }

        var fullName = EncounterNameMatch.Normalize(patient.FullName);
        var birthYear = patient.DateOfBirth.Year;
        if (fullName is { Length: <= EncounterNameMatch.MaxLength })
        {
            // Như gợi ý theo họ tên (quyết định 126): chỉ nhận lượt mà người bệnh trên HIS đúng họ tên, năm sinh của hồ sơ.
            searches.Add(async (day, token) =>
            {
                var found = await source.FindByNameAsync(fullName, birthYear, day, day, token).ConfigureAwait(false);
                return found with { Encounters = [.. found.Encounters.Where(e => SamePerson(e, fullName, birthYear))] };
            });
        }

        // Số tiếp nhận đã gắn (chưa tìm được mã) theo ngày tiếp nhận, ngày sớm nhất tra trước; mã tìm được kèm số tiếp nhận đầu
        // tiên mang mã đó.
        var pending = linked
            .Select(l => (Number: l.EncounterNo.Trim(), Day: HospitalDay(l.ReceivedAt)))
            .Where(l => l.Number.Length > 0)
            .OrderBy(l => l.Day)
            .ThenBy(l => l.Number, StringComparer.OrdinalIgnoreCase)
            .DistinctBy(l => (l.Number.ToUpperInvariant(), l.Day))
            .ToList();
        var codes = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var search in searches)
        {
            foreach (var day in pending.Select(l => l.Day).Distinct().ToList())
            {
                var result = await SearchAsync(token => search(day, token), cancellationToken).ConfigureAwait(false);
                if (result.Status == EncounterSourceStatus.Unavailable)
                {
                    return PatientCodeFill.Unavailable;
                }

                if (result.Status != EncounterSourceStatus.Found)
                {
                    // Chưa tra được theo cách này (ví dụ câu truy vấn chưa có @FullName): thử cách sau.
                    break;
                }

                foreach (var encounter in result.Encounters)
                {
                    var index = pending.FindIndex(l => l.Day == day
                        && string.Equals(l.Number, encounter.EncounterNo.Trim(), StringComparison.OrdinalIgnoreCase));
                    if (index >= 0 && HisPatientCodeOf(encounter) is { } code)
                    {
                        codes.TryAdd(code, pending[index].Number);
                        pending.RemoveAt(index);
                    }
                }

                if (codes.Count > 1)
                {
                    // Đã có hai mã khác nhau: không điền, không cần tra tiếp.
                    return PatientCodeFill.Conflicting;
                }
            }

            if (pending.Count == 0)
            {
                break;
            }
        }

        // Lượt nào đã gắn mà không tra lại được mã thì không biết lượt đó của ai: không điền.
        return pending.Count > 0 || codes.Count == 0
            ? PatientCodeFill.NotFound
            : await FillAndSaveAsync(patient, codes.Keys.Single(), codes.Values.Single(), "pdfExport", cancellationToken).ConfigureAwait(false);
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
                .Where(e => SamePerson(e, fullName, birthYear))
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

    /// <summary>
    /// Điền mã cho hồ sơ chưa có mã (người gọi đã kiểm tra) và ghi nhật ký. Mã rỗng hoặc quá dài coi như HIS không trả mã; mã đã
    /// thuộc hồ sơ khác (có thể trùng hồ sơ) thì không điền.
    /// </summary>
    private async Task<PatientCodeFill> FillAsync(
        Patient patient, string hisPatientCode, string encounterNo, string trigger, CancellationToken cancellationToken)
    {
        var code = hisPatientCode.Trim();
        if (code.Length is 0 or > Patient.PatientCodeMaxLength)
        {
            return PatientCodeFill.NotFound;
        }

        if (await patients.PatientCodeExistsAsync(code, patient.Id, cancellationToken).ConfigureAwait(false))
        {
            return PatientCodeFill.UsedByAnother;
        }

        patient.FillPatientCodeFromHis(code, clock.UtcNow);
        formService.AddPatientAudit(
            AuditActions.PatientCodeFilledFromHis, patient.Id, JsonSerializer.Serialize(new { patientCode = code, encounter = encounterNo, trigger }));
        return PatientCodeFill.Filled;
    }

    /// <summary>
    /// Điền mã (<see cref="FillAsync"/>) rồi lưu riêng hồ sơ và nhật ký. Hồ sơ vừa được người khác cập nhật, hoặc mã vừa được điền
    /// cho hồ sơ khác (lưu báo xung đột), thì bỏ thay đổi để việc khác trong cùng yêu cầu vẫn lưu được.
    /// </summary>
    private async Task<PatientCodeFill> FillAndSaveAsync(
        Patient patient, string hisPatientCode, string encounterNo, string trigger, CancellationToken cancellationToken)
    {
        var outcome = await FillAsync(patient, hisPatientCode, encounterNo, trigger, cancellationToken).ConfigureAwait(false);
        if (outcome != PatientCodeFill.Filled)
        {
            return outcome;
        }

        try
        {
            await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
            return PatientCodeFill.Filled;
        }
        catch (ConflictException)
        {
            unitOfWork.RejectChanges();
            return PatientCodeFill.SaveConflict;
        }
    }

    /// <summary>Ngày tiếp nhận theo giờ bệnh viện (UTC+7).</summary>
    private static DateOnly HospitalDay(DateTimeOffset receivedAt) =>
        DateOnly.FromDateTime(receivedAt.ToOffset(ConsentFormService.VietnamOffset).DateTime);

    /// <summary>Mã người bệnh trên HIS của lượt (nguồn cũ chỉ có trong <see cref="ExternalEncounter.Patient"/> khi tra theo họ tên).</summary>
    private static string? HisPatientCodeOf(ExternalEncounter encounter) =>
        (encounter.PatientCode ?? encounter.Patient?.PatientCode)?.Trim() is { Length: > 0 } code ? code : null;

    /// <summary>Số tiếp nhận quá dài (dữ liệu HIS bất thường) không gắn được vào phiếu: không đưa lên danh sách để chọn.</summary>
    private static List<ExternalEncounter> Attachable(IReadOnlyList<ExternalEncounter> encounters) =>
        [.. encounters.Where(e => e.EncounterNo.Trim() is { Length: > 0 and <= ConsentEncounter.NumberMaxLength })];

    /// <summary>Người bệnh trên HIS của lượt tra theo họ tên đúng họ tên, năm sinh của hồ sơ (cùng quy tắc với API, quyết định 126).</summary>
    private static bool SamePerson(ExternalEncounter encounter, string? fullName, int birthYear) =>
        encounter.Patient is { } his && his.BirthYear == birthYear && EncounterNameMatch.Same(his.FullName, fullName);

    /// <summary>Giờ HIS là giờ bệnh viện (UTC+7, không có múi giờ trong CSDL).</summary>
    internal static DateTimeOffset ToHospitalTime(DateTime local) =>
        new(DateTime.SpecifyKind(local, DateTimeKind.Unspecified), ConsentFormService.VietnamOffset);

    /// <summary>Các lượt tra được, và đó có phải là gợi ý theo họ tên, năm sinh không (quyết định 126).</summary>
    private sealed record EncounterLookup(IReadOnlyList<ExternalEncounter> Encounters, bool ByName);
}

/// <summary>
/// Lượt tiếp nhận gắn khi hoàn tất, lượt đó có được chọn từ danh sách gợi ý theo họ tên không (ghi nhật ký), và mã người bệnh trên
/// HIS của lượt (quyết định 127: điền cho hồ sơ chưa có mã; null khi HIS không trả).
/// </summary>
internal sealed record ResolvedEncounter(ConsentEncounter Encounter, bool SuggestedByName, string? HisPatientCode = null);

/// <summary>Kết quả điền mã y tế từ HIS cho hồ sơ người bệnh (quyết định 127).</summary>
internal enum PatientCodeFill
{
    /// <summary>Đã điền và đã lưu.</summary>
    Filled,

    /// <summary>Hồ sơ đã có mã: giữ nguyên, không tra HIS.</summary>
    AlreadyHasCode,

    /// <summary>Có lượt đã gắn không thấy trên HIS, hoặc HIS không trả mã người bệnh của lượt.</summary>
    NotFound,

    /// <summary>Các lượt đã gắn mang mã người bệnh khác nhau trên HIS.</summary>
    Conflicting,

    /// <summary>Mã trên HIS đã thuộc một hồ sơ người bệnh khác.</summary>
    UsedByAnother,

    /// <summary>Không tra được HIS (lỗi, quá thời gian).</summary>
    Unavailable,

    /// <summary>Đã điền nhưng lưu không được (hồ sơ vừa được cập nhật cùng lúc): đã bỏ thay đổi, thử lại sau.</summary>
    SaveConflict,
}
