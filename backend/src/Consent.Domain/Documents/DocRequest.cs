using System.Globalization;
using Consent.Domain.Common;
using Consent.Domain.Personnel;

namespace Consent.Domain.Documents;

/// <summary>
/// Hồ sơ trình ký văn bản (quyết định 93). Lãnh đạo giao một nhân viên soạn (có hạn hoàn thành) hoặc nhân viên tự lập hồ sơ; người soạn
/// đính kèm bản thảo rồi trình ký, tự chọn lần lượt từng người ký theo thứ tự. Mỗi người ký Đồng ý hoặc Trả lại (ghi ý kiến) và có thể đính
/// kèm bản đã ký ở bước của mình; bị trả lại thì người soạn sửa và trình lại (lần trình 2, 3…). Ký đủ thì văn thư ghi số, ngày văn bản,
/// đính kèm bản đã đóng dấu và ban hành. Mỗi thao tác ghi một mốc thời gian vào nhật ký (<see cref="Events"/>).
/// </summary>
public sealed class DocRequest : Entity, IAuditableEntity
{
    public const int TitleMaxLength = 500;
    public const int SummaryMaxLength = 2000;
    public const int NoteMaxLength = 1000;

    /// <summary>Ghi chú của một mốc nhật ký (lời trình kèm đường đi ký).</summary>
    public const int EventNoteMaxLength = 3500;
    public const int NameMaxLength = 200;
    public const int SignerTitleMaxLength = 200;
    public const int IssuedNumberMaxLength = 50;

    /// <summary>Số người ký tối đa của một lần trình.</summary>
    public const int MaxSigners = 10;

    /// <summary>Số lần trình tối đa của một hồ sơ.</summary>
    public const int MaxRounds = 20;

    /// <summary>Hạn xa nhất: 2 năm sau ngày lập.</summary>
    public const int MaxDueDays = 730;

    private readonly List<DocStep> _steps = [];
    private readonly List<DocEvent> _events = [];

    private DocRequest(Guid id)
        : base(id)
    {
    }

    /// <summary>Năm lập hồ sơ (giờ Việt Nam) và số thứ tự trong năm: tạo thành mã <see cref="Code"/>.</summary>
    public int Year { get; private set; }

    public int Number { get; private set; }

    /// <summary>Mã hồ sơ: TK-2026-0001.</summary>
    public string Code => string.Create(CultureInfo.InvariantCulture, $"TK-{Year}-{Number:0000}");

    /// <summary>Tên (trích yếu) văn bản.</summary>
    public string Title { get; private set; } = string.Empty;

    public DocType DocType { get; private set; }

    /// <summary>Nội dung yêu cầu soạn, ghi chú.</summary>
    public string? Summary { get; private set; }

    /// <summary>Hạn văn bản được ký duyệt xong; bắt buộc khi lãnh đạo giao soạn.</summary>
    public DateOnly? DueDate { get; private set; }

    /// <summary>Khoa/phòng chính của người soạn lúc lập.</summary>
    public Guid? DepartmentId { get; private set; }

    /// <summary>Người giao soạn; trống khi người soạn tự lập hồ sơ.</summary>
    public Guid? RequestedByUserId { get; private set; }

    public string? RequestedByName { get; private set; }

    public Guid DrafterUserId { get; private set; }

    public string DrafterName { get; private set; } = string.Empty;

    public DocStatus Status { get; private set; }

    /// <summary>Lần trình gần nhất (0: chưa trình).</summary>
    public int Round { get; private set; }

    /// <summary>Người đang giữ lượt ký (để lọc "chờ tôi ký"); trống khi không ở trạng thái đang trình ký.</summary>
    public Guid? CurrentSignerUserId { get; private set; }

    public DateTimeOffset CreatedAtUtc { get; private set; }

    /// <summary>Lúc người soạn nhận việc (hồ sơ tự lập: lúc lập).</summary>
    public DateTimeOffset? AcceptedAtUtc { get; private set; }

    public DateTimeOffset? FirstSubmittedAtUtc { get; private set; }

    public DateTimeOffset? SubmittedAtUtc { get; private set; }

    /// <summary>Lúc người ký cuối đồng ý.</summary>
    public DateTimeOffset? ApprovedAtUtc { get; private set; }

    public DateTimeOffset? IssuedAtUtc { get; private set; }

    /// <summary>Số, ký hiệu văn bản do văn thư ghi khi ban hành.</summary>
    public string? IssuedNumber { get; private set; }

    /// <summary>Ngày văn bản.</summary>
    public DateOnly? IssuedDate { get; private set; }

    public Guid? IssuedByUserId { get; private set; }

    public string? IssuedByName { get; private set; }

    public DateTimeOffset? CancelledAtUtc { get; private set; }

    public string? CancelledByName { get; private set; }

    public string? CancelReason { get; private set; }

    /// <summary>Các bước ký của mọi lần trình.</summary>
    public IReadOnlyCollection<DocStep> Steps => _steps;

    public IReadOnlyCollection<DocEvent> Events => _events;

    /// <summary>Người quyết định nội dung hồ sơ: người giao soạn, hoặc người soạn khi tự lập.</summary>
    public Guid OwnerUserId => RequestedByUserId ?? DrafterUserId;

    /// <summary>Còn mở: chưa ban hành, chưa hủy.</summary>
    public bool IsOpen => Status is not (DocStatus.Issued or DocStatus.Cancelled);

    /// <summary>Người soạn đang giữ hồ sơ (đang soạn hoặc bị trả lại): được thêm, bỏ bản thảo và trình ký.</summary>
    public bool IsWithDrafter => Status is DocStatus.Drafting or DocStatus.Returned;

    /// <summary>Bước đang chờ ký của lần trình hiện tại.</summary>
    public DocStep? CurrentStep => Status == DocStatus.InReview ? _steps.FirstOrDefault(s => s.Round == Round && s.Status == DocStepStatus.Current) : null;

    /// <summary>Lãnh đạo giao một nhân viên soạn văn bản: chờ người soạn nhận việc.</summary>
    public static DocRequest Assign(int year, int number, DocContent content, DocPerson drafter, DocActor by, DateTimeOffset nowUtc, DateOnly today)
    {
        ArgumentNullException.ThrowIfNull(content);
        ArgumentNullException.ThrowIfNull(drafter);
        ArgumentNullException.ThrowIfNull(by);
        if (drafter.UserId == by.UserId)
        {
            throw new DomainException("Chọn người soạn khác mình: văn bản tự soạn thì lập hồ sơ trình ký.");
        }

        if (content.DueDate is null)
        {
            throw new DomainException("Nhập hạn hoàn thành.");
        }

        var request = New(year, number, drafter, nowUtc);
        request.SetContent(content, today, checkDue: true);
        request.RequestedByUserId = by.UserId;
        request.RequestedByName = PersonnelText.Clip(by.Name, NameMaxLength);
        request.Status = DocStatus.Requested;
        request.AddEvent(DocEventKind.Assigned, $"Giao {request.DrafterName} soạn, hạn {PersonnelText.Date(content.DueDate.Value)}.", by, nowUtc);
        return request;
    }

    /// <summary>Nhân viên tự lập hồ sơ trình ký: vào thẳng trạng thái đang soạn.</summary>
    public static DocRequest Draft(int year, int number, DocContent content, DocPerson drafter, DateTimeOffset nowUtc, DateOnly today)
    {
        ArgumentNullException.ThrowIfNull(content);
        ArgumentNullException.ThrowIfNull(drafter);
        var request = New(year, number, drafter, nowUtc);
        request.SetContent(content, today, checkDue: true);
        request.Status = DocStatus.Drafting;
        request.AcceptedAtUtc = nowUtc;
        request.AddEvent(DocEventKind.Created, null, new DocActor(drafter.UserId, drafter.Name), nowUtc);
        return request;
    }

    /// <summary>Người soạn nhận việc được giao.</summary>
    public void Accept(DocActor by, DateTimeOffset nowUtc)
    {
        ArgumentNullException.ThrowIfNull(by);
        RequireDrafter(by);
        if (Status != DocStatus.Requested)
        {
            throw new DomainException("Hồ sơ không ở trạng thái chờ nhận việc.");
        }

        Status = DocStatus.Drafting;
        AcceptedAtUtc = nowUtc;
        AddEvent(DocEventKind.Accepted, null, by, nowUtc);
    }

    /// <summary>
    /// Sửa nội dung khi hồ sơ chưa trình hoặc bị trả lại: người giao (hoặc người soạn tự lập) sửa mọi mục; người soạn của hồ sơ được giao
    /// chỉ sửa tên, loại, nội dung, không đổi hạn.
    /// </summary>
    public void Edit(DocContent content, DocActor by, DateTimeOffset nowUtc, DateOnly today)
    {
        ArgumentNullException.ThrowIfNull(content);
        ArgumentNullException.ThrowIfNull(by);
        if (by.UserId != OwnerUserId && by.UserId != DrafterUserId)
        {
            throw new DomainException("Chỉ người giao hoặc người soạn sửa hồ sơ.");
        }

        if (Status is not (DocStatus.Requested or DocStatus.Drafting or DocStatus.Returned))
        {
            throw new DomainException("Hồ sơ đã trình ký: không sửa nội dung.");
        }

        var isOwner = by.UserId == OwnerUserId;
        var due = isOwner ? content.DueDate : DueDate;
        if (isOwner && RequestedByUserId is not null && due is null)
        {
            throw new DomainException("Nhập hạn hoàn thành.");
        }

        var dueChanged = due != DueDate;
        SetContent(content with { DueDate = due }, today, checkDue: dueChanged);
        AddEvent(
            DocEventKind.Edited,
            dueChanged ? (due is { } d ? $"Hạn hoàn thành: {PersonnelText.Date(d)}." : "Bỏ hạn hoàn thành.") : null,
            by,
            nowUtc);
    }

    /// <summary>
    /// Người soạn trình ký: chọn lần lượt người ký theo thứ tự (khác mình, không trùng); người đầu nhận lượt ký ngay. Phải có bản thảo
    /// đính kèm.
    /// </summary>
    public void Submit(IReadOnlyList<DocSigner> signers, string? note, bool hasDraftFile, DocActor by, DateTimeOffset nowUtc)
    {
        ArgumentNullException.ThrowIfNull(signers);
        ArgumentNullException.ThrowIfNull(by);
        RequireDrafter(by);
        if (!IsWithDrafter)
        {
            throw new DomainException(Status == DocStatus.Requested ? "Nhận việc trước khi trình ký." : "Hồ sơ không ở trạng thái soạn thảo.");
        }

        if (!hasDraftFile)
        {
            throw new DomainException("Đính kèm bản thảo trước khi trình ký.");
        }

        if (signers.Count == 0)
        {
            throw new DomainException("Chọn người ký.");
        }

        if (signers.Count > MaxSigners)
        {
            throw new DomainException($"Chọn người ký: tối đa {MaxSigners} người một lần trình.");
        }

        if (signers.Any(s => s.UserId == DrafterUserId))
        {
            throw new DomainException("Chọn người ký khác người soạn.");
        }

        if (signers.Select(s => s.UserId).Distinct().Count() != signers.Count)
        {
            throw new DomainException("Chọn người ký: mỗi người chỉ một bước.");
        }

        if (Round >= MaxRounds)
        {
            throw new DomainException($"Hồ sơ đã trình {MaxRounds} lần: lập hồ sơ mới.");
        }

        var text = PersonnelText.Multiline(note, NoteMaxLength, "Lời trình");
        Round++;
        for (var i = 0; i < signers.Count; i++)
        {
            _steps.Add(DocStep.Create(Id, Round, i + 1, signers[i], i == 0 ? nowUtc : null));
        }

        Status = DocStatus.InReview;
        CurrentSignerUserId = signers[0].UserId;
        SubmittedAtUtc = nowUtc;
        FirstSubmittedAtUtc ??= nowUtc;
        var route = string.Join(" → ", signers.Select(s => s.Name.Trim()));
        AddEvent(DocEventKind.Submitted, text is null ? $"Trình: {route}." : $"Trình: {route}. {text}", by, nowUtc);
    }

    /// <summary>Người đang giữ lượt đồng ý: chuyển người kế tiếp; người cuối đồng ý thì hồ sơ đã ký duyệt.</summary>
    public void Approve(string? comment, DocActor by, DateTimeOffset nowUtc)
    {
        ArgumentNullException.ThrowIfNull(by);
        var step = RequireCurrentStep(by);
        step.Decide(DocStepStatus.Approved, PersonnelText.Multiline(comment, NoteMaxLength, "Ý kiến"), nowUtc);
        AddEvent(DocEventKind.StepApproved, step.Comment, by, nowUtc);
        var next = _steps.Where(s => s.Round == Round && s.Status == DocStepStatus.Waiting).OrderBy(s => s.Order).FirstOrDefault();
        if (next is not null)
        {
            next.Receive(nowUtc);
            CurrentSignerUserId = next.SignerUserId;
            return;
        }

        Status = DocStatus.Approved;
        CurrentSignerUserId = null;
        ApprovedAtUtc = nowUtc;
        AddEvent(DocEventKind.Completed, null, by, nowUtc);
    }

    /// <summary>Người đang giữ lượt trả lại (bắt buộc ghi ý kiến): hồ sơ về người soạn, các bước sau bỏ qua.</summary>
    public void Return(string? comment, DocActor by, DateTimeOffset nowUtc)
    {
        ArgumentNullException.ThrowIfNull(by);
        var step = RequireCurrentStep(by);
        step.Decide(DocStepStatus.Returned, PersonnelText.RequiredMultiline(comment, NoteMaxLength, "Ý kiến trả lại"), nowUtc);
        SkipRest();
        Status = DocStatus.Returned;
        CurrentSignerUserId = null;
        AddEvent(DocEventKind.StepReturned, step.Comment, by, nowUtc);
    }

    /// <summary>Người soạn rút hồ sơ đang trình (chọn nhầm người ký, cần sửa): các bước chưa ký bỏ qua, hồ sơ về đang soạn.</summary>
    public void Withdraw(string? reason, DocActor by, DateTimeOffset nowUtc)
    {
        ArgumentNullException.ThrowIfNull(by);
        RequireDrafter(by);
        if (Status != DocStatus.InReview)
        {
            throw new DomainException("Chỉ rút hồ sơ đang trình ký.");
        }

        var text = PersonnelText.RequiredMultiline(reason, NoteMaxLength, "Lý do rút");
        SkipRest();
        Status = DocStatus.Drafting;
        CurrentSignerUserId = null;
        AddEvent(DocEventKind.Withdrawn, text, by, nowUtc);
    }

    /// <summary>Văn thư ban hành hồ sơ đã ký duyệt: ghi số, ngày văn bản; phải có bản ban hành đính kèm.</summary>
    public void Issue(string? number, DateOnly? issuedDate, bool hasIssuedFile, DocActor by, DateTimeOffset nowUtc, DateOnly today)
    {
        ArgumentNullException.ThrowIfNull(by);
        if (Status != DocStatus.Approved)
        {
            throw new DomainException("Chỉ ban hành hồ sơ đã ký duyệt đủ.");
        }

        var text = PersonnelText.Required(number, IssuedNumberMaxLength, "Số, ký hiệu văn bản");
        if (issuedDate is not { } date)
        {
            throw new DomainException("Nhập ngày văn bản.");
        }

        if (date > today)
        {
            throw new DomainException("Ngày văn bản không sau hôm nay.");
        }

        if (date < today.AddDays(-MaxDueDays))
        {
            throw new DomainException("Ngày văn bản quá xa: kiểm tra lại.");
        }

        if (!hasIssuedFile)
        {
            throw new DomainException("Đính kèm bản ban hành (đã ký, đóng dấu) trước khi ban hành.");
        }

        Status = DocStatus.Issued;
        IssuedNumber = text;
        IssuedDate = date;
        IssuedByUserId = by.UserId;
        IssuedByName = PersonnelText.Clip(by.Name, NameMaxLength);
        IssuedAtUtc = nowUtc;
        AddEvent(DocEventKind.Issued, $"Số {text}, ngày {PersonnelText.Date(date)}.", by, nowUtc);
    }

    /// <summary>Người giao (hoặc người soạn tự lập) hủy hồ sơ chưa ban hành, ghi lý do.</summary>
    public void Cancel(string? reason, DocActor by, DateTimeOffset nowUtc)
    {
        ArgumentNullException.ThrowIfNull(by);
        if (by.UserId != OwnerUserId)
        {
            throw new DomainException(RequestedByUserId is null ? "Chỉ người lập hủy hồ sơ." : "Chỉ người giao hủy hồ sơ.");
        }

        if (!IsOpen)
        {
            throw new DomainException(Status == DocStatus.Issued ? "Văn bản đã ban hành: không hủy." : "Hồ sơ đã hủy.");
        }

        var text = PersonnelText.RequiredMultiline(reason, NoteMaxLength, "Lý do hủy");
        SkipRest();
        Status = DocStatus.Cancelled;
        CurrentSignerUserId = null;
        CancelReason = text;
        CancelledByName = PersonnelText.Clip(by.Name, NameMaxLength);
        CancelledAtUtc = nowUtc;
        AddEvent(DocEventKind.Cancelled, text, by, nowUtc);
    }

    /// <summary>Người có tên trong hồ sơ: người giao, người soạn, người ký của bất kỳ lần trình nào.</summary>
    public bool Involves(Guid userId) =>
        userId == DrafterUserId || userId == RequestedByUserId || _steps.Any(s => s.SignerUserId == userId);

    /// <summary>
    /// Được thêm file loại <paramref name="kind"/> lúc này: bản thảo (người soạn, khi đang soạn/bị trả lại); bản đã ký (người ký của bước
    /// đang giữ lượt hoặc đã đồng ý; người soạn, văn thư cho bước đã đồng ý; trong lần trình hiện tại, hồ sơ đang trình hoặc đã ký duyệt);
    /// bản ban hành (văn thư, hồ sơ đã ký duyệt).
    /// </summary>
    public bool CanAddFile(DocFileKind kind, Guid? stepId, Guid userId, bool isClerk)
    {
        switch (kind)
        {
            case DocFileKind.Draft:
                return stepId is null && userId == DrafterUserId && IsWithDrafter;
            case DocFileKind.Issued:
                return stepId is null && isClerk && Status == DocStatus.Approved;
            case DocFileKind.Signed:
                if (Status is not (DocStatus.InReview or DocStatus.Approved))
                {
                    return false;
                }

                var step = _steps.FirstOrDefault(s => s.Id == stepId && s.Round == Round);
                return step is not null && (step.Status == DocStepStatus.Approved
                    ? step.SignerUserId == userId || userId == DrafterUserId || isClerk
                    : step.Status == DocStepStatus.Current && step.SignerUserId == userId);
            default:
                return false;
        }
    }

    /// <summary>Được bỏ file: người tải lên (văn thư bỏ được bản ban hành của nhau), khi còn được thêm loại file đó vào đúng chỗ đó và
    /// bản thảo chưa nằm trong lần trình nào.</summary>
    public bool CanRemoveFile(DocFile file, Guid userId, bool isClerk)
    {
        ArgumentNullException.ThrowIfNull(file);
        if (file.RequestId != Id || (file.UploadedByUserId != userId && !(isClerk && file.Kind == DocFileKind.Issued)))
        {
            return false;
        }

        return file.Kind == DocFileKind.Draft
            ? file.Round > Round && CanAddFile(DocFileKind.Draft, null, userId, isClerk)
            : CanAddFile(file.Kind, file.StepId, userId, isClerk);
    }

    /// <summary>Ghi vào nhật ký việc thêm, bỏ file.</summary>
    public void RecordFile(DocFile file, bool added, DocActor by, DateTimeOffset nowUtc)
    {
        ArgumentNullException.ThrowIfNull(file);
        ArgumentNullException.ThrowIfNull(by);
        var kind = file.Kind switch
        {
            DocFileKind.Draft => "Bản thảo",
            DocFileKind.Signed => "Bản đã ký",
            _ => "Bản ban hành",
        };
        AddEvent(added ? DocEventKind.FileAdded : DocEventKind.FileRemoved, $"{kind}: {file.FileName}", by, nowUtc);
    }

    /// <summary>Quá hạn: còn đang soạn, đang trình mà đã qua hạn hoàn thành.</summary>
    public bool IsOverdue(DateOnly today) =>
        DueDate is { } due && today > due && Status is DocStatus.Requested or DocStatus.Drafting or DocStatus.InReview or DocStatus.Returned;

    private static DocRequest New(int year, int number, DocPerson drafter, DateTimeOffset nowUtc)
    {
        if (year is < 2000 or > 9999 || number <= 0)
        {
            throw new DomainException("Mã hồ sơ không hợp lệ.");
        }

        return new DocRequest(Guid.CreateVersion7())
        {
            Year = year,
            Number = number,
            DrafterUserId = drafter.UserId,
            DrafterName = PersonnelText.Clip(drafter.Name, NameMaxLength),
            DepartmentId = drafter.DepartmentId,
            CreatedAtUtc = nowUtc,
        };
    }

    private void SetContent(DocContent content, DateOnly today, bool checkDue)
    {
        var title = PersonnelText.Required(content.Title, TitleMaxLength, "Tên văn bản");
        if (!Enum.IsDefined(content.DocType))
        {
            throw new DomainException("Chọn loại văn bản.");
        }

        var summary = PersonnelText.Multiline(content.Summary, SummaryMaxLength, "Nội dung yêu cầu");
        if (checkDue && content.DueDate is { } due)
        {
            if (due < today)
            {
                throw new DomainException("Hạn hoàn thành không trước hôm nay.");
            }

            if (due > today.AddDays(MaxDueDays))
            {
                throw new DomainException("Hạn hoàn thành tối đa 2 năm.");
            }
        }

        Title = title;
        DocType = content.DocType;
        Summary = summary;
        DueDate = content.DueDate;
    }

    private void RequireDrafter(DocActor by)
    {
        if (by.UserId != DrafterUserId)
        {
            throw new DomainException("Chỉ người soạn thực hiện thao tác này.");
        }
    }

    private DocStep RequireCurrentStep(DocActor by)
    {
        var step = CurrentStep ?? throw new DomainException("Hồ sơ không ở trạng thái đang trình ký.");
        return step.SignerUserId == by.UserId ? step : throw new DomainException("Chưa tới lượt bạn ký hồ sơ này.");
    }

    private void SkipRest()
    {
        foreach (var step in _steps.Where(s => s.Round == Round && s.Status is DocStepStatus.Waiting or DocStepStatus.Current))
        {
            step.Skip();
        }
    }

    private void AddEvent(DocEventKind kind, string? note, DocActor by, DateTimeOffset nowUtc) =>
        _events.Add(DocEvent.Create(Id, _events.Count + 1, kind, Round, note, by, nowUtc));
}

/// <summary>Một bước ký của một lần trình: người ký, lúc nhận lượt, lúc quyết định, ý kiến.</summary>
public sealed class DocStep : Entity
{
    private DocStep(Guid id)
        : base(id)
    {
    }

    public Guid RequestId { get; private set; }

    public int Round { get; private set; }

    public int Order { get; private set; }

    public Guid SignerUserId { get; private set; }

    public string SignerName { get; private set; } = string.Empty;

    /// <summary>Chức danh người ký lúc trình.</summary>
    public string? SignerTitle { get; private set; }

    public DocStepStatus Status { get; private set; }

    /// <summary>Lúc nhận lượt ký (người đầu: lúc trình; người sau: lúc người trước đồng ý).</summary>
    public DateTimeOffset? ReceivedAtUtc { get; private set; }

    public DateTimeOffset? DecidedAtUtc { get; private set; }

    public string? Comment { get; private set; }

    internal static DocStep Create(Guid requestId, int round, int order, DocSigner signer, DateTimeOffset? receivedAtUtc)
    {
        ArgumentNullException.ThrowIfNull(signer);
        return new DocStep(Guid.CreateVersion7())
        {
            RequestId = requestId,
            Round = round,
            Order = order,
            SignerUserId = signer.UserId,
            SignerName = PersonnelText.Clip(signer.Name, DocRequest.NameMaxLength),
            SignerTitle = string.IsNullOrWhiteSpace(signer.Title) ? null : PersonnelText.Clip(signer.Title, DocRequest.SignerTitleMaxLength),
            Status = receivedAtUtc is null ? DocStepStatus.Waiting : DocStepStatus.Current,
            ReceivedAtUtc = receivedAtUtc,
        };
    }

    internal void Receive(DateTimeOffset nowUtc)
    {
        Status = DocStepStatus.Current;
        ReceivedAtUtc = nowUtc;
    }

    internal void Decide(DocStepStatus status, string? comment, DateTimeOffset nowUtc)
    {
        Status = status;
        Comment = comment;
        DecidedAtUtc = nowUtc;
    }

    internal void Skip() => Status = DocStepStatus.Skipped;
}

/// <summary>Một mốc trong nhật ký trình ký: ai, lúc nào, làm gì, ở lần trình nào.</summary>
public sealed class DocEvent : Entity
{
    private DocEvent(Guid id)
        : base(id)
    {
    }

    public Guid RequestId { get; private set; }

    /// <summary>Thứ tự trong nhật ký của hồ sơ (từ 1).</summary>
    public int Sequence { get; private set; }

    public DocEventKind Kind { get; private set; }

    public int Round { get; private set; }

    public string? Note { get; private set; }

    public Guid ByUserId { get; private set; }

    public string ByName { get; private set; } = string.Empty;

    public DateTimeOffset AtUtc { get; private set; }

    internal static DocEvent Create(Guid requestId, int sequence, DocEventKind kind, int round, string? note, DocActor by, DateTimeOffset nowUtc) =>
        new(Guid.CreateVersion7())
        {
            RequestId = requestId,
            Sequence = sequence,
            Kind = kind,
            Round = round,
            Note = note is null ? null : PersonnelText.Clip(note, DocRequest.EventNoteMaxLength),
            ByUserId = by.UserId,
            ByName = PersonnelText.Clip(by.Name, DocRequest.NameMaxLength),
            AtUtc = nowUtc,
        };
}
