using Consent.Domain.Emr;

namespace Consent.Application.Emr;

/// <summary>Bộ lọc trang đẩy PDF lên HIS: phiếu ký hoàn tất từ ngày đến ngày (giờ Việt Nam, tính cả hai ngày; chưa chọn là hôm nay).</summary>
/// <param name="Unsent">Chỉ phiếu chưa có trên HIS.</param>
public sealed record EmrFormQuery(DateOnly? From = null, DateOnly? To = null, Guid? DepartmentId = null, bool Unsent = false);

public enum EmrFormState
{
    /// <summary>Đủ điều kiện, chưa gửi, phải có người bấm gửi.</summary>
    Ready,

    /// <summary>Còn thiếu gì đó nên chưa gửi được (xem <see cref="EmrFormDto.Note"/>).</summary>
    NotReady,

    /// <summary>Đang có người gửi.</summary>
    Sending,

    /// <summary>Lần gửi gần nhất lỗi hoặc bị gián đoạn; gửi lại được.</summary>
    Failed,

    /// <summary>Đã có trên HIS.</summary>
    Sent,

    /// <summary>Đang chờ, phần mềm sẽ tự gửi (quyết định 206).</summary>
    Waiting,

    /// <summary>Chờ người ký liên kết tài khoản HIS thì phần mềm mới tự gửi được; người khác vẫn gửi tay được.</summary>
    AwaitingLink,

    /// <summary>Có người đánh dấu không gửi.</summary>
    Skipped,
}

/// <param name="FolderName">
/// Thư mục trên cây bệnh án: phiếu đã gửi thì là chỗ file đang nằm, phiếu khác là nơi lưu đang chọn của mẫu. Loại tài liệu cũng vậy. Trống khi
/// chưa có nơi lưu, hoặc phiếu gửi trước quyết định 205.
/// </param>
/// <param name="FolderInpatient">Thư mục đó ở cây bệnh án nội trú (<c>false</c>: ngoại trú).</param>
/// <param name="Note">Lý do chưa gửi được, lỗi lần gửi gần nhất, hoặc điều cần biết trước khi gửi.</param>
/// <param name="SubmissionId">Lần gửi của bản ký này, để mở đúng bản PDF đã gửi.</param>
/// <param name="AttachmentId">Mã đối chiếu của bản đính kèm trên HIS.</param>
/// <param name="EarlierVersionSent">HIS còn bản của lần ký trước (phiếu đã mở lại rồi ký lại): cần gỡ bản cũ trên HIS.</param>
/// <param name="Automatic">Bản trên HIS do phần mềm tự gửi.</param>
/// <param name="PlannedAtUtc">Sớm nhất lúc nào thì phần mềm tự gửi; chỉ có khi đang chờ.</param>
public sealed record EmrFormDto(
    EmrFormKind Kind,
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
    bool? FolderInpatient,
    EmrFormState State,
    string? Note,
    Guid? SubmissionId,
    string? AttachmentId,
    DateTimeOffset? SentAtUtc,
    string? SentByName,
    bool EarlierVersionSent,
    bool Automatic,
    DateTimeOffset? PlannedAtUtc);

/// <summary>Hàng tự gửi đang tạm nghỉ vì HIS lỗi.</summary>
/// <param name="NextTryAtUtc">Lúc thử lại; <c>null</c> khi đã tới lúc mà chưa có phiếu nào tới lượt.</param>
/// <param name="NeedsFix">Sai cấu hình hoặc thiếu quyền trên HIS, phải có người sửa; <c>false</c> là HIS không trả lời.</param>
public sealed record EmrQueueStopDto(DateTimeOffset SinceUtc, DateTimeOffset? NextTryAtUtc, string Reason, bool NeedsFix);

/// <summary>Việc tự gửi đang chạy ra sao (quyết định 206).</summary>
/// <param name="StartsAtUtc">Chỉ tự gửi phiếu ký từ lúc này.</param>
/// <param name="LastRunAtUtc">Lượt chạy gần nhất kể từ khi máy chủ khởi động (mỗi phút một lượt); <c>null</c> khi chưa chạy lượt nào.</param>
public sealed record EmrAutoStatusDto(DateTimeOffset StartsAtUtc, int WaitMinutes, DateTimeOffset? LastRunAtUtc, EmrQueueStopDto? Stopped);

/// <param name="Target">HIS đang nối tới; <c>null</c> khi máy chủ chưa cấu hình (danh sách trống).</param>
/// <param name="Enabled">Công tắc ở Cấu hình hệ thống đang bật.</param>
/// <param name="Auto">Việc tự gửi; <c>null</c> khi không tự gửi.</param>
/// <param name="Truncated">Có nhiều phiếu hơn số hiện được: thu hẹp khoảng ngày hoặc chọn khoa.</param>
public sealed record EmrFormListDto(
    EmrTarget? Target,
    bool Enabled,
    EmrAutoStatusDto? Auto,
    HisAccountLinkDto Account,
    DateOnly From,
    DateOnly To,
    IReadOnlyList<EmrFormDto> Items,
    bool Truncated,
    int MaxBatch);

public sealed record EmrFormKey(EmrFormKind Kind, Guid FormId);

/// <param name="AllowExisting">Người gửi đã xác nhận vẫn gửi dù lượt tiếp nhận đó trên HIS có sẵn file cùng loại, cùng vị trí.</param>
public sealed record SendEmrFormsRequest(IReadOnlyList<EmrFormKey>? Forms, bool AllowExisting = false);

/// <summary>Đánh dấu không gửi (HIS đã có file, người bệnh bỏ khám…). Đổi ý thì bấm gửi như phiếu khác.</summary>
public sealed record SkipEmrFormsRequest(IReadOnlyList<EmrFormKey>? Forms, string? Reason)
{
    public const int ReasonMaxLength = 200;
}

public enum EmrSendOutcome
{
    /// <summary>Đã ghi vào HIS (hoặc HIS đã có từ lần gửi trước bị gián đoạn).</summary>
    Sent,
    AlreadySent,

    /// <summary>Người khác đang gửi phiếu này.</summary>
    InProgress,

    /// <summary>Lượt tiếp nhận này trên HIS đã có file cùng loại, cùng vị trí: gửi lại kèm xác nhận thì mới ghi thêm.</summary>
    NeedsConfirmation,
    NotReady,
    NotFound,
    Failed,

    /// <summary>Đã đánh dấu không gửi.</summary>
    Skipped,
}

public sealed record EmrSendItemDto(EmrFormKind Kind, Guid FormId, string? FormNo, EmrSendOutcome Outcome, string Message);

/// <param name="StoppedReason">Lô dừng giữa chừng vì lỗi mà các phiếu sau chắc chắn cũng gặp; các phiếu sau chưa gửi.</param>
public sealed record EmrSendResultDto(IReadOnlyList<EmrSendItemDto> Items, string? StoppedReason);

/// <summary>Một phiếu đang ở đâu trên đường lên HIS, cho trang xem phiếu.</summary>
/// <param name="State"><c>null</c>: không có gì để nói (chưa dùng chức năng, phiếu chưa ký xong, mẫu chưa chọn nơi lưu).</param>
/// <param name="EarlierVersionOnHis">HIS còn bản cũ phải gỡ, kể cả khi phiếu đang mở lại hoặc đã thu hồi.</param>
/// <param name="CanLink">Chính người đang xem là người ký và phiếu đang chờ họ liên kết tài khoản HIS.</param>
public sealed record EmrFormStatusDto(
    EmrFormState? State,
    string? Note,
    DateTimeOffset? PlannedAtUtc,
    DateTimeOffset? SentAtUtc,
    string? SentByName,
    bool Automatic,
    bool EarlierVersionOnHis,
    bool CanLink)
{
    internal static EmrFormStatusDto Nothing { get; } = new(null, null, null, null, null, false, false, false);
}

/// <summary>Vì sao bản đã lên HIS không còn dùng.</summary>
public enum EmrRemovalCause
{
    Revoked,
    Reopened,
    SignedAgain,
}

/// <summary>Bản đã lên HIS mà phiếu không còn đúng bản đó: người phụ trách gỡ trên HIS rồi đánh dấu, phần mềm không tự gỡ được.</summary>
/// <param name="AttachmentId">Mã đối chiếu trên HIS, để tìm đúng file.</param>
public sealed record EmrRemovalDto(
    Guid SubmissionId,
    EmrFormKind Kind,
    Guid FormId,
    string FormNo,
    string PatientName,
    string? PatientCode,
    string TemplateCode,
    string TemplateName,
    string DepartmentName,
    string? EncounterNo,
    string? DocumentTypeName,
    string? FolderName,
    bool? FolderInpatient,
    string AttachmentId,
    DateTimeOffset SentAtUtc,
    string SentByName,
    EmrRemovalCause Cause,
    DateTimeOffset? CausedAtUtc,
    string? CausedByName,
    string? CauseNote);

/// <summary>Số phiếu ký trong một ngày theo trạng thái trên HIS; <paramref name="Signed"/> là tổng các số còn lại.</summary>
/// <param name="Waiting">Phần mềm sẽ tự gửi, kể cả phiếu đang gửi.</param>
/// <param name="Ready">Chưa gửi, phải có người bấm gửi.</param>
public sealed record EmrDayDto(
    DateOnly Date, int Signed, int Sent, int Waiting, int AwaitingLink, int Ready, int Failed, int NotReady, int Skipped);

/// <summary>Đối chiếu hằng ngày: bao nhiêu phiếu ký xong, bao nhiêu đã lên HIS.</summary>
/// <param name="Days">Mọi ngày trong khoảng, ngày mới trước.</param>
/// <param name="Removals">Số bản cần gỡ trên HIS, của mọi ngày.</param>
public sealed record EmrSummaryDto(
    EmrTarget? Target, bool Enabled, EmrAutoStatusDto? Auto, DateOnly From, DateOnly To, IReadOnlyList<EmrDayDto> Days, int Removals);
