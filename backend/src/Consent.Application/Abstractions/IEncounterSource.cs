namespace Consent.Application.Abstractions;

/// <summary>Một lượt tiếp nhận người bệnh trên HIS (quyết định 25). Thời gian là giờ của bệnh viện (UTC+7).</summary>
/// <param name="Patient">Người bệnh của lượt trên HIS: chỉ có khi tra theo họ tên (quyết định 126), để nhân viên đối chiếu.</param>
/// <param name="PatientCode">
/// Mã người bệnh trên HIS của lượt, với mọi cách tra (quyết định 127): dùng để điền mã y tế cho hồ sơ chưa có mã khi phiếu gắn
/// lượt này. Null khi câu truy vấn không trả cột PatientCode, hoặc API thông tin người bệnh bản trước quyết định 127 (bản đó chỉ
/// trả mã khi tra theo họ tên).
/// </param>
public sealed record ExternalEncounter(
    string EncounterNo,
    DateTime ReceivedAt,
    string? Place,
    string? ReceivedBy,
    ExternalEncounterPatient? Patient = null,
    string? PatientCode = null);

/// <summary>Mã người bệnh, họ tên và năm sinh trên HIS của một lượt tra theo họ tên (quyết định 126).</summary>
public sealed record ExternalEncounterPatient(string? PatientCode, string FullName, int BirthYear);

public enum EncounterSourceStatus
{
    Found,

    /// <summary>Không lấy được (lỗi mạng, quá thời gian, CSDL bệnh viện lỗi, chưa cấu hình truy vấn ở API thông tin người bệnh).</summary>
    Unavailable,

    /// <summary>Chưa cấu hình API thông tin người bệnh (<c>PatientSource:Provider</c> = <c>None</c>).</summary>
    Disabled,

    /// <summary>
    /// Nguồn chưa tra được theo họ tên (quyết định 126): API thông tin người bệnh bản cũ, hoặc câu truy vấn lượt tiếp nhận chưa
    /// dùng <c>@FullName</c>, <c>@BirthYear</c>.
    /// </summary>
    NotSupported,
}

public sealed record EncounterSourceResult(EncounterSourceStatus Status, IReadOnlyList<ExternalEncounter> Encounters)
{
    public static EncounterSourceResult Unavailable { get; } = new(EncounterSourceStatus.Unavailable, []);

    public static EncounterSourceResult Disabled { get; } = new(EncounterSourceStatus.Disabled, []);

    public static EncounterSourceResult NotSupported { get; } = new(EncounterSourceStatus.NotSupported, []);
}

/// <summary>
/// Lượt tiếp nhận của người bệnh trên HIS, lấy qua API thông tin người bệnh (quyết định 25): tra theo mã người bệnh hoặc số
/// CCCD (một trong hai) từ ngày đến ngày. Bắt buộc gắn lượt khi hoàn tất hay không do quản trị bật/tắt ở Cấu hình hệ thống.
/// </summary>
public interface IEncounterSource
{
    /// <summary>Đã cấu hình API thông tin người bệnh, tức là tra được lượt tiếp nhận (điều kiện để quản trị bật).</summary>
    bool IsEnabled { get; }

    Task<EncounterSourceResult> FindAsync(string? patientCode, string? citizenId, DateOnly from, DateOnly to, CancellationToken cancellationToken);

    /// <summary>
    /// Lượt tiếp nhận theo họ tên kèm năm sinh (quyết định 126), để gợi ý khi tra theo mã người bệnh và số CCCD không thấy lượt
    /// nào; mỗi lượt kèm <see cref="ExternalEncounter.Patient"/> (mã, họ tên, năm sinh trên HIS) để đối chiếu.
    /// </summary>
    Task<EncounterSourceResult> FindByNameAsync(string fullName, int birthYear, DateOnly from, DateOnly to, CancellationToken cancellationToken);
}
