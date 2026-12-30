using Consent.Domain.Common;
using Consent.Domain.ConsentForms;
using Consent.Domain.Exports;

namespace Consent.Domain.OutpatientAssessments;

public enum OutpatientAssessmentStatus
{
    /// <summary>Điều dưỡng đang ghi (hoặc phiếu đã được mở lại): sửa được.</summary>
    Draft,

    /// <summary>Điều dưỡng đã ký hoàn tất: khóa, muốn sửa phải mở lại kèm lý do.</summary>
    Completed,
}

/// <summary>Phiếu dành cho ai: cùng một lượt tiếp nhận có một phiếu của điều dưỡng và một phiếu của bác sĩ (quyết định 165).</summary>
public enum OutpatientAssessmentKind
{
    /// <summary>Phiếu dành cho điều dưỡng (quyết định 137).</summary>
    Nurse,

    /// <summary>Phiếu dành cho bác sĩ, lập trước khi khám: đánh giá dinh dưỡng, tư vấn chế độ ăn, giáo dục sức khỏe (quyết định 165).</summary>
    Doctor,
}

/// <summary>
/// Phiếu sàng lọc và nhận định ban đầu ngoại trú: dành cho điều dưỡng (quyết định 137) hoặc bác sĩ (quyết định 165), theo
/// <see cref="Kind"/>; hai loại có cùng cách lập, ký, khóa, mở lại. Phiếu điều dưỡng: điều dưỡng lập sau khi người bệnh đã được
/// tiếp nhận, mỗi lượt tiếp nhận một phiếu mỗi loại. Điều dưỡng lưu nháp, ký hoàn tất (xác nhận bằng tài khoản kèm ảnh chữ ký); hoàn tất
/// thì khóa, cần sửa thì mở lại kèm lý do rồi ký lại. Chỉ điều dưỡng ký, không có chữ ký người bệnh.
/// <para>
/// <see cref="DataJson"/> là câu trả lời theo nội dung phiếu ở tầng Application (phiên bản <see cref="DefinitionVersion"/>), có
/// thông tin sức khỏe của người bệnh: mã hóa khi lưu, che trong nhật ký. <see cref="PatientSnapshotJson"/> là thông tin người bệnh
/// in trên phiếu, đóng băng lúc hoàn tất.
/// </para>
/// </summary>
public sealed class OutpatientAssessment : Entity, IAuditableEntity
{
    public const int NumberMaxLength = 20;
    public const string NumberSequenceFormat = "000000";
    public const int DataMaxLength = 40_000;
    public const int ReasonMinLength = 5;
    public const int ReasonMaxLength = 500;
    public const int ActorNameMaxLength = 200;

    // Tên tham số trùng tên thuộc tính để EF Core dùng được hàm dựng này khi đọc từ CSDL.
    private OutpatientAssessment(
        Guid id, string number, Guid patientId, Guid departmentId, int definitionVersion, Guid createdByUserId, string createdByName,
        DateTimeOffset createdAtUtc, OutpatientAssessmentKind kind)
        : base(id)
    {
        Number = number;
        Kind = kind;
        PatientId = patientId;
        DepartmentId = departmentId;
        DefinitionVersion = definitionVersion;
        Status = OutpatientAssessmentStatus.Draft;
        DataJson = "{}";
        CreatedByUserId = createdByUserId;
        CreatedByName = createdByName;
        CreatedAtUtc = createdAtUtc;
        UpdatedByUserId = createdByUserId;
        UpdatedAtUtc = createdAtUtc;
    }

    /// <summary>Số phiếu <c>NDNT-{năm}-{số thứ tự}</c>, phiếu bác sĩ <c>NDBS-{năm}-{số thứ tự}</c>.</summary>
    public string Number { get; private set; }

    /// <summary>Phiếu của điều dưỡng hay của bác sĩ; không đổi sau khi lập.</summary>
    public OutpatientAssessmentKind Kind { get; private set; }

    public Guid PatientId { get; private set; }

    /// <summary>Khoa/phòng của người lập phiếu: phạm vi xem phiếu theo khoa.</summary>
    public Guid DepartmentId { get; private set; }

    /// <summary>Phiên bản nội dung phiếu dùng khi lập (phiếu cũ vẫn hiển thị, in theo đúng phiên bản của nó).</summary>
    public int DefinitionVersion { get; private set; }

    public OutpatientAssessmentStatus Status { get; private set; }

    [SensitiveData]
    public string DataJson { get; private set; }

    /// <summary>Thông tin người bệnh in trên phiếu, đóng băng lúc hoàn tất; phiếu nháp lấy theo hồ sơ hiện tại.</summary>
    [SensitiveData]
    public string? PatientSnapshotJson { get; private set; }

    /// <summary>
    /// Số tháng tuổi phân nhóm bệnh nhi áp dụng lúc ký (quyết định 141), để bản in của phiếu đã ký không đổi khi bệnh viện đổi
    /// tham số; <c>null</c> khi phiếu còn nháp hoặc ký trước khi có tham số.
    /// </summary>
    public int? PediatricMonths { get; private set; }

    /// <summary>Lượt tiếp nhận trên HIS mà phiếu thuộc về; <c>null</c> khi không gắn (xem <see cref="NoEncounterReason"/>).</summary>
    public string? EncounterNo { get; private set; }

    public DateTimeOffset? EncounterReceivedAt { get; private set; }

    public string? EncounterPlace { get; private set; }

    public string? EncounterReceivedBy { get; private set; }

    /// <summary>Lý do lập phiếu khi không lấy được lượt tiếp nhận từ HIS.</summary>
    public string? NoEncounterReason { get; private set; }

    /// <summary>Lý do lập trễ hoặc lập bù cho lượt đã qua (quyết định 183); <c>null</c> khi lập đúng hạn.</summary>
    public string? LateReason { get; private set; }

    /// <summary>Phiếu lần trước của người bệnh đã dùng để điền sẵn các mục ít thay đổi (nếu có).</summary>
    public Guid? InheritedFromId { get; private set; }

    public Guid CreatedByUserId { get; private set; }

    public string CreatedByName { get; private set; }

    public DateTimeOffset CreatedAtUtc { get; private set; }

    public Guid UpdatedByUserId { get; private set; }

    public DateTimeOffset UpdatedAtUtc { get; private set; }

    /// <summary>Điều dưỡng (bác sĩ) ký hoàn tất: tài khoản, họ tên và chức danh lúc ký, thời điểm, ảnh chữ ký.</summary>
    public Guid? CompletedByUserId { get; private set; }

    public string? CompletedByName { get; private set; }

    public string? CompletedByTitle { get; private set; }

    /// <summary>Giờ ký thực tế của máy chủ.</summary>
    public DateTimeOffset? CompletedAtUtc { get; private set; }

    /// <summary>Giờ ký đã được Trưởng khoa và Phòng KHTH duyệt (quyết định 176), in trên phiếu thay giờ thực tế.</summary>
    public DateTimeOffset? ApprovedSigningAtUtc { get; private set; }

    /// <summary>Mốc sớm nhất được ghi giờ ký: lúc lập phiếu, hoặc lúc mở lại để sửa.</summary>
    public DateTimeOffset EarliestSigningAtUtc => ReopenedAtUtc ?? CreatedAtUtc;

    [SensitiveData]
    public byte[]? SignaturePng { get; private set; }

    /// <summary>Lần mở lại gần nhất (nếu có): người mở, lúc mở, lý do.</summary>
    public Guid? ReopenedByUserId { get; private set; }

    public string? ReopenedByName { get; private set; }

    public DateTimeOffset? ReopenedAtUtc { get; private set; }

    public string? ReopenReason { get; private set; }

    /// <summary>
    /// Lần xuất PDF ra thư mục gần nhất (quyết định 142): lúc nào, ai, ghi vào đâu, tổng số lần. Giữ nguyên khi mở lại phiếu; phiếu ký
    /// lại sau lần xuất này thì file đã xuất không còn đúng, phiếu được coi là chưa xuất.
    /// </summary>
    public DateTimeOffset? LastExportedAtUtc { get; private set; }

    public Guid? LastExportedByUserId { get; private set; }

    /// <summary>Nơi ghi file tính từ thư mục người dùng chọn, như <see cref="ConsentFormPdfExport.LastPath"/>.</summary>
    public string? LastExportedPath { get; private set; }

    public int ExportCount { get; private set; }

    public bool IsCompleted => Status == OutpatientAssessmentStatus.Completed;

    public ConsentEncounter? Encounter =>
        EncounterNo is { } number && EncounterReceivedAt is { } receivedAt
            ? new ConsentEncounter(number, receivedAt, EncounterPlace, EncounterReceivedBy)
            : null;

    /// <summary>
    /// Lập phiếu nháp. Phiếu gắn với <paramref name="encounter"/>; không lấy được lượt tiếp nhận từ HIS thì phải có
    /// <paramref name="noEncounterReason"/>; cả hai cùng trống chỉ khi bệnh viện tắt việc gắn lượt tiếp nhận.
    /// </summary>
    public static OutpatientAssessment Create(
        string number,
        Guid patientId,
        Guid departmentId,
        int definitionVersion,
        string dataJson,
        ConsentEncounter? encounter,
        string? noEncounterReason,
        Guid? inheritedFromId,
        Guid userId,
        string userName,
        DateTimeOffset nowUtc,
        OutpatientAssessmentKind kind = OutpatientAssessmentKind.Nurse,
        string? lateReason = null)
    {
        var cleanNumber = (number ?? string.Empty).Trim();
        if (cleanNumber.Length is 0 or > NumberMaxLength)
        {
            throw new DomainException("Số phiếu nhận định không hợp lệ.");
        }

        if (patientId == Guid.Empty || departmentId == Guid.Empty || userId == Guid.Empty)
        {
            throw new DomainException("Phiếu nhận định phải có người bệnh, khoa/phòng và người lập.");
        }

        if (!Enum.IsDefined(kind))
        {
            throw new DomainException("Loại phiếu nhận định không hợp lệ.");
        }

        if (definitionVersion <= 0)
        {
            throw new DomainException("Phiên bản nội dung phiếu không hợp lệ.");
        }

        var reason = string.IsNullOrWhiteSpace(noEncounterReason) ? null : noEncounterReason.Trim();
        if (encounter is not null && reason is not null)
        {
            throw new DomainException("Phiếu đã gắn lượt tiếp nhận thì không ghi lý do không gắn.");
        }

        if (reason is { Length: < ReasonMinLength or > ReasonMaxLength })
        {
            throw new DomainException($"Lý do chưa gắn lượt tiếp nhận từ {ReasonMinLength} đến {ReasonMaxLength} ký tự.");
        }

        var late = string.IsNullOrWhiteSpace(lateReason) ? null : lateReason.Trim();
        if (late is { Length: < ReasonMinLength or > ReasonMaxLength })
        {
            throw new DomainException($"Lý do lập trễ từ {ReasonMinLength} đến {ReasonMaxLength} ký tự.");
        }

        var assessment = new OutpatientAssessment(
            Guid.CreateVersion7(), cleanNumber, patientId, departmentId, definitionVersion, userId, RequireName(userName), nowUtc, kind)
        {
            EncounterNo = encounter?.Number,
            EncounterReceivedAt = encounter?.ReceivedAt,
            EncounterPlace = encounter?.Place,
            EncounterReceivedBy = encounter?.ReceivedBy,
            NoEncounterReason = reason,
            LateReason = late,
            InheritedFromId = inheritedFromId,
        };
        assessment.SetData(dataJson);
        return assessment;
    }

    /// <summary>Lưu nháp nội dung phiếu.</summary>
    public void UpdateDraft(string dataJson, Guid userId, DateTimeOffset nowUtc)
    {
        EnsureDraft();
        SetData(dataJson);
        Touch(userId, nowUtc);
    }

    /// <summary>
    /// Điều dưỡng ký hoàn tất: nội dung đã kiểm tra đầy đủ ở tầng Application; phiếu khóa lại, thông tin người bệnh được đóng băng.
    /// </summary>
    public void Complete(
        string dataJson,
        string patientSnapshotJson,
        int pediatricMonths,
        Guid userId,
        string userName,
        string? userTitle,
        byte[] signaturePng,
        DateTimeOffset nowUtc,
        DateTimeOffset? approvedAtUtc = null)
    {
        EnsureDraft();
        if (userId == Guid.Empty)
        {
            throw new DomainException("Thiếu người ký hoàn tất.");
        }

        if (signaturePng is not { Length: > 0 })
        {
            throw new DomainException("Thiếu chữ ký của người thực hiện.");
        }

        if (string.IsNullOrWhiteSpace(patientSnapshotJson))
        {
            throw new DomainException("Thiếu thông tin người bệnh của phiếu.");
        }

        SetData(dataJson);
        PatientSnapshotJson = patientSnapshotJson;
        PediatricMonths = pediatricMonths;
        Status = OutpatientAssessmentStatus.Completed;
        CompletedByUserId = userId;
        CompletedByName = RequireName(userName);
        CompletedByTitle = string.IsNullOrWhiteSpace(userTitle) ? null : userTitle.Trim();
        CompletedAtUtc = nowUtc;
        ApprovedSigningAtUtc = approvedAtUtc;
        SignaturePng = signaturePng;
        Touch(userId, nowUtc);
    }

    /// <summary>Mở lại phiếu đã hoàn tất để sửa (bắt buộc ghi lý do); chữ ký cũ bị bỏ, sửa xong phải ký lại.</summary>
    public void Reopen(string reason, Guid userId, string userName, DateTimeOffset nowUtc)
    {
        if (!IsCompleted)
        {
            throw new DomainException("Chỉ phiếu đã hoàn tất mới mở lại được.");
        }

        var normalized = (reason ?? string.Empty).Trim();
        if (normalized.Length is < ReasonMinLength or > ReasonMaxLength)
        {
            throw new DomainException($"Lý do mở lại từ {ReasonMinLength} đến {ReasonMaxLength} ký tự.");
        }

        Status = OutpatientAssessmentStatus.Draft;
        PatientSnapshotJson = null;
        PediatricMonths = null;
        CompletedByUserId = null;
        CompletedByName = null;
        CompletedByTitle = null;
        CompletedAtUtc = null;
        ApprovedSigningAtUtc = null;
        SignaturePng = null;
        ReopenedByUserId = userId;
        ReopenedByName = RequireName(userName);
        ReopenedAtUtc = nowUtc;
        ReopenReason = normalized;
        Touch(userId, nowUtc);
    }

    /// <summary>
    /// Ghi nhận phiếu đã hoàn tất được xuất PDF ra thư mục (quyết định 142). Không đổi nội dung nên không tính là sửa phiếu.
    /// </summary>
    public void RecordPdfExport(Guid userId, string path, DateTimeOffset nowUtc)
    {
        if (!IsCompleted)
        {
            throw new DomainException("Chỉ xuất được phiếu đã hoàn tất.");
        }

        if (userId == Guid.Empty)
        {
            throw new DomainException("Thiếu người xuất.");
        }

        if (ConsentFormPdfExport.ValidatePath(path, out var normalized) is { } error)
        {
            throw new DomainException(error);
        }

        LastExportedAtUtc = nowUtc;
        LastExportedByUserId = userId;
        LastExportedPath = normalized;
        ExportCount++;
    }

    private void EnsureDraft()
    {
        if (IsCompleted)
        {
            throw new DomainException("Phiếu đã hoàn tất, không sửa được. Cần sửa thì mở lại phiếu (ghi lý do).");
        }
    }

    private void SetData(string dataJson)
    {
        var data = (dataJson ?? string.Empty).Trim();
        if (data.Length == 0 || data.Length > DataMaxLength)
        {
            throw new DomainException("Nội dung phiếu nhận định không hợp lệ.");
        }

        DataJson = data;
    }

    private void Touch(Guid userId, DateTimeOffset nowUtc)
    {
        UpdatedByUserId = userId;
        UpdatedAtUtc = nowUtc;
    }

    private static string RequireName(string name)
    {
        var value = (name ?? string.Empty).Trim();
        if (value.Length is 0 or > ActorNameMaxLength)
        {
            throw new DomainException("Họ tên người thao tác không hợp lệ.");
        }

        return value;
    }
}
