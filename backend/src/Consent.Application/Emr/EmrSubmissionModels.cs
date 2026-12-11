using Consent.Domain.ConsentForms;

namespace Consent.Application.Emr;

/// <summary>Khung giờ hoàn tất phiếu cần gửi (giờ có múi, giao diện gửi theo giờ Việt Nam).</summary>
public sealed record EmrQueueQuery(DateTimeOffset? From = null, DateTimeOffset? To = null);

/// <summary>Truy vấn đã chuẩn hóa: phiếu hoàn tất trong [<see cref="FromUtc"/>, <see cref="ToUtc"/>), trong phạm vi khoa của người dùng.</summary>
public sealed record EmrQueueSearch(
    DateTimeOffset FromUtc,
    DateTimeOffset ToUtc,
    bool ScopeAll,
    IReadOnlyList<Guid> ScopeDepartmentIds,
    Guid? ScopeUserId,
    int Limit);

/// <summary>Một phiếu đã hoàn tất kèm nơi lưu EMR của mẫu và lần gửi gần nhất (đọc từ CSDL, chưa đánh giá).</summary>
public sealed record EmrQueueRecord(
    Guid FormId,
    string FormNo,
    string PatientName,
    string? PatientCode,
    string TemplateCode,
    string TemplateName,
    string DepartmentName,
    DateTimeOffset CompletedAtUtc,
    string? EncounterNo,
    bool HasSignedPdf,
    string? DocumentTypeName,
    string? FolderName,
    EmrSubmissionStatus? Status,
    DateTimeOffset? StartedAtUtc,
    DateTimeOffset? SentAtUtc,
    string? SentByName,
    string? Error);

/// <summary>Phiếu gửi được hay thiếu gì.</summary>
public enum EmrReadiness
{
    Ready,

    /// <summary>Mẫu phiếu chưa chọn nơi lưu EMR (quyết định 101).</summary>
    NoMapping,

    /// <summary>Phiếu chưa gắn lượt tiếp nhận (quyết định 25).</summary>
    NoEncounter,

    /// <summary>Hồ sơ người bệnh chưa có mã y tế.</summary>
    NoPatientCode,

    /// <summary>Phiếu chưa có PDF đã ký.</summary>
    NoPdf,
}

public sealed record EmrQueueItemDto(
    Guid FormId,
    string FormNo,
    string PatientName,
    string? PatientCode,
    string TemplateCode,
    string TemplateName,
    string DepartmentName,
    DateTimeOffset CompletedAtUtc,
    string? EncounterNo,
    string? DocumentTypeName,
    string? FolderName,
    EmrReadiness Readiness,
    string? NotReadyReason,
    EmrSubmissionStatus? Status,
    bool InProgress,
    DateTimeOffset? SentAtUtc,
    string? SentByName,
    string? Error);

/// <param name="Enabled">Máy chủ đã cấu hình gửi EMR.</param>
/// <param name="DigitalSigning">Máy chủ bật ký số: người gửi nhập số serial và mã PIN chứng thư số.</param>
/// <param name="Truncated">Có nhiều hơn <paramref name="MaxItems"/> phiếu: thu hẹp khung giờ.</param>
public sealed record EmrQueueDto(
    bool Enabled,
    bool DigitalSigning,
    DateTimeOffset From,
    DateTimeOffset To,
    IReadOnlyList<EmrQueueItemDto> Items,
    bool Truncated,
    int MaxItems,
    int MaxBatch);

/// <summary>
/// Gửi một lô phiếu: tài khoản HIS của người gửi (mật khẩu chỉ dùng để xác thực lần này, không lưu); số serial và mã PIN chứng thư
/// số khi máy chủ bật ký số.
/// </summary>
public sealed record SendToEmrRequest(
    IReadOnlyList<Guid>? FormIds, string? HisUsername, string? HisPassword, string? Serial = null, string? Pin = null)
{
    public const int UsernameMaxLength = 100;
    public const int PasswordMaxLength = 200;
    public const int SerialMaxLength = 64;
    public const int PinMaxLength = 32;

    /// <summary>Không in mật khẩu, mã PIN khi ghi nhật ký hay báo lỗi.</summary>
    public override string ToString() =>
        $"{nameof(SendToEmrRequest)} {{ FormIds = {FormIds?.Count ?? 0} phiếu, HisUsername = {HisUsername}, Serial = {Serial} }}";
}

public enum EmrSendOutcome
{
    /// <summary>Đã ghi vào HIS (hoặc HIS đã có từ lần gửi trước bị gián đoạn).</summary>
    Sent,
    AlreadySent,

    /// <summary>Người khác đang gửi phiếu này.</summary>
    InProgress,
    NotReady,
    NotFound,
    Failed,
}

public sealed record EmrSendItemDto(Guid FormId, string? FormNo, EmrSendOutcome Outcome, string Message);

/// <param name="HisEmployeeName">Họ tên nhân viên HIS trả về khi xác thực.</param>
/// <param name="StoppedReason">Lô dừng giữa chừng (dịch vụ HIS lỗi, sai mã PIN…): các phiếu sau không gửi.</param>
/// <param name="StoppedField">Ô nhập gây dừng (ví dụ <c>pin</c>) để giao diện đánh dấu.</param>
public sealed record EmrSendResultDto(
    string? HisEmployeeName, IReadOnlyList<EmrSendItemDto> Items, string? StoppedReason, string? StoppedField);
