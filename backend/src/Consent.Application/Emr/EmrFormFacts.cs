using Consent.Domain.Emr;

namespace Consent.Application.Emr;

/// <summary>
/// Những điều quyết định một phiếu đã ký đang ở đâu trên đường lên HIS (quyết định 206). Danh sách, trang xem phiếu và bảng đối chiếu cùng dùng
/// một quy tắc này nên không nói khác nhau.
/// </summary>
/// <param name="Status">Lần gửi của đúng bản ký này; <c>null</c> khi chưa gửi lần nào.</param>
/// <param name="InProgress">Lần gửi đó đang chạy.</param>
/// <param name="Complete">Đủ điều kiện gửi (<see cref="EmrSender.MissingFor"/>).</param>
/// <param name="SendsItself">Thuộc diện tự gửi (<see cref="EmrAutoSettings.Covers"/>).</param>
/// <param name="SignerActive">Tài khoản người ký còn sử dụng.</param>
/// <param name="SignerLinked">Người ký đã liên kết tài khoản HIS.</param>
public readonly record struct EmrFormFacts(
    EmrSubmissionStatus? Status, bool InProgress, bool Complete, bool SendsItself, bool SignerActive, bool SignerLinked)
{
    public EmrFormState State => this switch
    {
        { Status: EmrSubmissionStatus.Sent } => EmrFormState.Sent,
        { InProgress: true } => EmrFormState.Sending,
        { Status: EmrSubmissionStatus.Skipped } => EmrFormState.Skipped,
        { Complete: false } => EmrFormState.NotReady,
        { Status: EmrSubmissionStatus.Failed } => EmrFormState.Failed,
        { SendsItself: true, SignerActive: true } => SignerLinked ? EmrFormState.Waiting : EmrFormState.AwaitingLink,

        // Phần mềm không tự gửi: chưa gửi lần nào thì chờ người bấm, đã thử dở dang thì coi là lỗi để có người xem.
        _ => Status is null ? EmrFormState.Ready : EmrFormState.Failed,
    };
}
