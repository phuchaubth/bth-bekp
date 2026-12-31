using Consent.Domain.Emr;

namespace Consent.Application.Emr;

/// <summary>Bộ lọc trang đẩy PDF lên HIS: phiếu ký hoàn tất từ ngày đến ngày (giờ Việt Nam, tính cả hai ngày; chưa chọn là hôm nay).</summary>
public sealed record EmrFormQuery(DateOnly? From = null, DateOnly? To = null, Guid? DepartmentId = null);

public enum EmrFormState
{
    /// <summary>Đủ điều kiện, chưa gửi.</summary>
    Ready,

    /// <summary>Còn thiếu gì đó nên chưa gửi được (xem <see cref="EmrFormDto.Note"/>).</summary>
    NotReady,

    /// <summary>Đang có người gửi.</summary>
    Sending,

    /// <summary>Lần gửi gần nhất lỗi hoặc bị gián đoạn; gửi lại được.</summary>
    Failed,

    /// <summary>Đã có trên HIS.</summary>
    Sent,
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
    bool EarlierVersionSent);

/// <param name="Target">HIS đang nối tới; <c>null</c> khi máy chủ chưa cấu hình (danh sách trống).</param>
/// <param name="Enabled">Công tắc ở Cấu hình hệ thống đang bật.</param>
/// <param name="Truncated">Có nhiều phiếu hơn số hiện được: thu hẹp khoảng ngày hoặc chọn khoa.</param>
public sealed record EmrFormListDto(
    EmrTarget? Target,
    bool Enabled,
    HisAccountLinkDto Account,
    DateOnly From,
    DateOnly To,
    IReadOnlyList<EmrFormDto> Items,
    bool Truncated,
    int MaxBatch);

public sealed record EmrFormKey(EmrFormKind Kind, Guid FormId);

/// <param name="AllowExisting">Người gửi đã xác nhận vẫn gửi dù HIS có sẵn file cùng loại ở lượt tiếp nhận đó.</param>
public sealed record SendEmrFormsRequest(IReadOnlyList<EmrFormKey>? Forms, bool AllowExisting = false);

public enum EmrSendOutcome
{
    /// <summary>Đã ghi vào HIS (hoặc HIS đã có từ lần gửi trước bị gián đoạn).</summary>
    Sent,
    AlreadySent,

    /// <summary>Người khác đang gửi phiếu này.</summary>
    InProgress,

    /// <summary>HIS đã có file cùng loại ở lượt tiếp nhận này: gửi lại kèm xác nhận thì mới ghi thêm.</summary>
    NeedsConfirmation,
    NotReady,
    NotFound,
    Failed,
}

public sealed record EmrSendItemDto(EmrFormKind Kind, Guid FormId, string? FormNo, EmrSendOutcome Outcome, string Message);

/// <param name="StoppedReason">Lô dừng giữa chừng vì lỗi mà các phiếu sau chắc chắn cũng gặp; các phiếu sau chưa gửi.</param>
public sealed record EmrSendResultDto(IReadOnlyList<EmrSendItemDto> Items, string? StoppedReason);
