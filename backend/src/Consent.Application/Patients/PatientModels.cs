using Consent.Application.Abstractions;
using Consent.Domain.Patients;

namespace Consent.Application.Patients;

/// <param name="IncludeInactive">Kèm hồ sơ ngưng sử dụng (quyết định 164); chỉ có tác dụng với người có quyền ngưng, xóa hồ sơ.</param>
public sealed record PatientQuery(string? Keyword = null, int Page = 1, int PageSize = 20, bool IncludeInactive = false);

/// <summary>Lý do ngưng sử dụng hoặc xóa hồ sơ (quyết định 164), bắt buộc.</summary>
public sealed record PatientReasonRequest(string? Reason);

/// <summary>
/// Phạm vi danh sách người bệnh (quyết định 41). <see cref="All"/> = xem toàn viện; ngược lại danh sách và tìm theo họ tên chỉ
/// gồm người bệnh có phiếu ở các khoa <see cref="DepartmentIds"/>, có phiếu do <see cref="UserId"/> lập, hoặc hồ sơ do
/// <see cref="UserId"/> tạo. Tìm đúng mã người bệnh hoặc đủ số CCCD thì ra mọi người bệnh (để lập phiếu).
/// </summary>
public sealed record PatientScope(bool All, IReadOnlyList<Guid> DepartmentIds, Guid? UserId);

/// <summary>Dòng dữ liệu tối thiểu cho danh sách (đã giải mã ở tầng Persistence, sẽ được che ở tầng Application).</summary>
public sealed record PatientSummary(
    Guid Id,
    string? PatientCode,
    string FullName,
    DateOnly DateOfBirth,
    Gender Gender,
    string? CitizenId,
    DateTimeOffset? HisVerifiedAtUtc,
    DateTimeOffset UpdatedAtUtc,
    DateTimeOffset? DeactivatedAtUtc);

/// <summary>Dòng danh sách người bệnh: số CCCD đã được che.</summary>
public sealed record PatientListItemDto(
    Guid Id,
    string? PatientCode,
    string FullName,
    DateOnly DateOfBirth,
    Gender Gender,
    string? CitizenIdMasked,
    bool HisVerified,
    DateTimeOffset UpdatedAtUtc,
    DateTimeOffset? DeactivatedAtUtc);

public sealed record RepresentativeDto(
    Guid Id,
    string FullName,
    RepresentativeRelationship Relationship,
    string? CitizenId,
    DateOnly? DateOfBirth,
    Gender? Gender,
    string? PhoneNumber,
    string? Address);

public sealed record PatientDetailDto(
    Guid Id,
    string? PatientCode,
    string FullName,
    DateOnly DateOfBirth,
    Gender Gender,
    string? CitizenId,
    string? OldIdNumber,
    DateOnly? CitizenIdIssueDate,
    string? PermanentAddress,
    string? CurrentAddress,
    string? PhoneNumber,
    string? Ethnicity,
    string? Occupation,
    string? Nationality,
    string? HealthInsuranceNumber,
    bool HisVerified,
    DateTimeOffset? HisVerifiedAtUtc,
    IReadOnlyList<RepresentativeDto> Representatives,
    DateTimeOffset CreatedAtUtc,
    DateTimeOffset UpdatedAtUtc,
    DateTimeOffset? DeactivatedAtUtc,
    string? DeactivationReason)
{
    public static PatientDetailDto From(Patient patient)
    {
        ArgumentNullException.ThrowIfNull(patient);
        return new PatientDetailDto(
            patient.Id,
            patient.PatientCode,
            patient.FullName,
            patient.DateOfBirth,
            patient.Gender,
            patient.CitizenId,
            patient.OldIdNumber,
            patient.CitizenIdIssueDate,
            patient.PermanentAddress,
            patient.CurrentAddress,
            patient.PhoneNumber,
            patient.Ethnicity,
            patient.Occupation,
            patient.Nationality,
            patient.HealthInsuranceNumber,
            patient.HisVerifiedAtUtc is not null,
            patient.HisVerifiedAtUtc,
            [.. patient.Representatives.OrderBy(r => r.CreatedAtUtc).Select(r => new RepresentativeDto(
                r.Id, r.FullName, r.Relationship, r.CitizenId, r.DateOfBirth, r.Gender, r.PhoneNumber, r.Address))],
            patient.CreatedAtUtc,
            patient.UpdatedAtUtc,
            patient.DeactivatedAtUtc,
            patient.DeactivationReason);
    }
}

/// <summary>Dữ liệu tạo/cập nhật người bệnh.</summary>
public sealed record PatientRequest(
    string FullName,
    DateOnly DateOfBirth,
    Gender Gender,
    string? CitizenId = null,
    string? OldIdNumber = null,
    DateOnly? CitizenIdIssueDate = null,
    string? PermanentAddress = null,
    string? CurrentAddress = null,
    string? PhoneNumber = null,
    string? Ethnicity = null,
    string? Occupation = null,
    string? Nationality = null,
    string? HealthInsuranceNumber = null,
    string? PatientCode = null)
{
    public PatientDetails ToDetails() => new(
        FullName, DateOfBirth, Gender, CitizenId, OldIdNumber, CitizenIdIssueDate, PermanentAddress, CurrentAddress,
        PhoneNumber, Ethnicity, Occupation, Nationality, HealthInsuranceNumber, PatientCode);
}

public sealed record RepresentativeRequest(
    string FullName,
    RepresentativeRelationship Relationship,
    string? CitizenId = null,
    DateOnly? DateOfBirth = null,
    Gender? Gender = null,
    string? PhoneNumber = null,
    string? Address = null)
{
    public RepresentativeDetails ToDetails() => new(FullName, Relationship, CitizenId, DateOfBirth, Gender, PhoneNumber, Address);
}

public sealed record PatientLookupRequest(string CitizenId);

/// <summary>Kết quả tra cứu khi quét CCCD: hồ sơ đã có (nếu có) và thông tin từ HIS.</summary>
public sealed record PatientLookupResult(PatientDetailDto? ExistingPatient, HisLookupStatus HisStatus, HisPatient? HisPatient);
