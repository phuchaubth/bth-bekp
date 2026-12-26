using Consent.Application.Notifications;
using Consent.Domain.Authorization;
using Consent.Domain.Documents;
using Consent.Domain.Notifications;

namespace Consent.Application.Documents;

/// <summary>
/// Thông báo đẩy của trình ký văn bản (quyết định 98), gửi sau khi đã lưu: việc soạn mới giao (người soạn), hồ sơ tới lượt ký (người ký),
/// hồ sơ bị trả lại, đã ký duyệt, đã ban hành, đã hủy (người soạn, người giao), hồ sơ chờ ban hành (văn thư). Chỉ ghi mã hồ sơ
/// (TK-năm-số), không ghi tên văn bản: thông báo đi qua dịch vụ của Google, Apple… Người đang thao tác không tự nhận.
/// </summary>
public sealed partial class DocService
{
    private Task PushAsync(DocRequest doc, CancellationToken cancellationToken)
    {
        var url = $"/trinh-ky/{doc.Id}";
        var tag = $"doc-{doc.Id:N}";
        var owners = new[] { doc.DrafterUserId, doc.OwnerUserId }.Distinct();
        PushPayload Payload(string title, string body) => new(PushTopics.Work, title, body, url, tag);

        switch (doc.Status)
        {
            case DocStatus.Requested:
                push.Notify(doc.DrafterUserId, Payload("Việc soạn văn bản mới", $"Hồ sơ {doc.Code}: {doc.RequestedByName} giao soạn văn bản. Mở phần mềm để nhận việc."));
                break;
            case DocStatus.InReview when doc.CurrentSignerUserId is { } signer:
                push.Notify(signer, Payload("Văn bản chờ ký", $"Hồ sơ {doc.Code} do {doc.DrafterName} trình đang chờ anh/chị ký duyệt."));
                break;
            case DocStatus.Returned:
                push.Notify(owners, Payload("Văn bản bị trả lại", $"Hồ sơ {doc.Code} bị trả lại. Mở phần mềm để xem ý kiến."));
                break;
            case DocStatus.Approved:
                push.Notify(owners, Payload("Văn bản đã ký duyệt", $"Hồ sơ {doc.Code} đã ký duyệt đủ, chờ văn thư ban hành."));
                return push.NotifyAsync(
                    [Permissions.DocumentsIssue],
                    _ => true,
                    Payload("Văn bản chờ ban hành", $"Hồ sơ {doc.Code} đã ký duyệt đủ, chờ ghi số và ban hành."),
                    cancellationToken);
            case DocStatus.Issued:
                push.Notify(owners, Payload("Văn bản đã ban hành", $"Hồ sơ {doc.Code} đã ban hành, số {doc.IssuedNumber}."));
                break;
            case DocStatus.Cancelled:
                push.Notify(owners, Payload("Hồ sơ trình ký đã hủy", $"Hồ sơ {doc.Code} đã hủy. Mở phần mềm để xem lý do."));
                break;
        }

        return Task.CompletedTask;
    }
}
