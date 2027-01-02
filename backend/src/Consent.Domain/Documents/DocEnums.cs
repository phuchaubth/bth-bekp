namespace Consent.Domain.Documents;

/// <summary>Loại văn bản trình ký (quyết định 93).</summary>
public enum DocType
{
    Proposal = 0,
    Plan = 1,
    Decision = 2,
    OfficialLetter = 3,
    Report = 4,
    Notice = 5,
    Other = 6,
}

/// <summary>
/// Trạng thái hồ sơ trình ký: chờ nhận việc soạn → đang soạn → đang trình ký → (bị trả lại → trình lại) → đã ký duyệt → đã ban hành;
/// hoặc đã hủy.
/// </summary>
public enum DocStatus
{
    Requested = 0,
    Drafting = 1,
    InReview = 2,
    Returned = 3,
    Approved = 4,
    Issued = 5,
    Cancelled = 6,
}

/// <summary>Trạng thái một bước ký: chờ tới lượt, đang chờ ký, đã đồng ý, đã trả lại, bỏ qua (lần trình dừng trước khi tới lượt).</summary>
public enum DocStepStatus
{
    Waiting = 0,
    Current = 1,
    Approved = 2,
    Returned = 3,
    Skipped = 4,
}

/// <summary>Loại file của hồ sơ: bản thảo (người soạn), bản đã ký (từng bước ký), bản ban hành (văn thư, đã đóng dấu).</summary>
public enum DocFileKind
{
    Draft = 0,
    Signed = 1,
    Issued = 2,
}

/// <summary>Mốc trong nhật ký trình ký.</summary>
public enum DocEventKind
{
    Assigned = 0,
    Created = 1,
    Accepted = 2,
    Edited = 3,
    Submitted = 4,
    StepApproved = 5,
    StepReturned = 6,
    Completed = 7,
    Withdrawn = 8,
    Issued = 9,
    Cancelled = 10,
    FileAdded = 11,
    FileRemoved = 12,
}

/// <summary>Người thao tác: tài khoản và họ tên lúc thao tác.</summary>
public sealed record DocActor(Guid UserId, string Name);

/// <summary>Người soạn: tài khoản, họ tên, khoa/phòng chính lúc lập hồ sơ.</summary>
public sealed record DocPerson(Guid UserId, string Name, Guid? DepartmentId);

/// <summary>Người ký được chọn khi trình: tài khoản, họ tên, chức danh lúc trình.</summary>
public sealed record DocSigner(Guid UserId, string Name, string? Title);

/// <summary>Nội dung hồ sơ: tên văn bản, loại, nội dung yêu cầu, hạn hoàn thành.</summary>
public sealed record DocContent(string? Title, DocType DocType, string? Summary, DateOnly? DueDate);
