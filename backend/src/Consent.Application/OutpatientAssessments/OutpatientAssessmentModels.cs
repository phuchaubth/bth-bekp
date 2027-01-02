using System.Text.Json.Nodes;
using Consent.Application.ConsentForms;
using Consent.Application.ConsentTemplates;
using Consent.Application.Exports;
using Consent.Domain.OutpatientAssessments;
using Consent.Shared;

namespace Consent.Application.OutpatientAssessments;

/// <summary>Bộ lọc danh sách phiếu nhận định (đã chuẩn hóa): khoa được xem (<c>null</c> = toàn viện), trạng thái, giờ lập, từ khóa.</summary>
public sealed record OutpatientAssessmentSearch(
    IReadOnlyList<Guid>? DepartmentIds,
    OutpatientAssessmentStatus? Status,
    DateTimeOffset? FromUtc,
    DateTimeOffset? ToUtc,
    string? Keyword,
    OutpatientAssessmentKind? Kind = null);

/// <summary>Một dòng danh sách: phiếu kèm họ tên, mã, ngày sinh người bệnh và tên khoa.</summary>
public sealed record OutpatientAssessmentRow(
    OutpatientAssessment Assessment, string PatientName, string? PatientCode, DateOnly DateOfBirth, string DepartmentName);

public interface IOutpatientAssessmentRepository
{
    void Add(OutpatientAssessment assessment);

    void Remove(OutpatientAssessment assessment);

    Task<OutpatientAssessment?> GetAsync(Guid id, CancellationToken cancellationToken);

    /// <summary>Phiếu loại <paramref name="kind"/> của người bệnh đã gắn các lượt tiếp nhận này (mỗi lượt tối đa một phiếu mỗi loại).</summary>
    Task<IReadOnlyList<OutpatientAssessment>> ListByEncountersAsync(
        Guid patientId, OutpatientAssessmentKind kind, IReadOnlyCollection<string> encounterNumbers, CancellationToken cancellationToken);

    /// <summary>Phiếu điều dưỡng đã hoàn tất gần nhất của người bệnh (ở mọi khoa), để điền sẵn các mục ít thay đổi.</summary>
    Task<OutpatientAssessment?> FindLatestCompletedAsync(Guid patientId, CancellationToken cancellationToken);

    /// <summary>Danh sách mới lập trước; từ khóa khớp số phiếu, mã người bệnh hoặc họ tên (đủ mọi chữ, không phân biệt dấu).</summary>
    Task<PagedResult<OutpatientAssessmentRow>> SearchAsync(
        OutpatientAssessmentSearch search, int page, int pageSize, CancellationToken cancellationToken);

    /// <summary>Các mốc thời gian của từng phiếu (quyết định 180); không xét từ khóa, không đọc nội dung phiếu.</summary>
    Task<IReadOnlyList<Reports.OutpatientTimelineRecord>> ListTimelineAsync(OutpatientAssessmentSearch search, CancellationToken cancellationToken);

    /// <summary>
    /// Phiếu hoàn tất trong khoảng thời gian, trong phạm vi khoa, theo thứ tự hoàn tất, để xuất PDF ra thư mục (quyết định 142). Phiếu ký
    /// lại sau lần xuất gần nhất tính là chưa xuất. Tên mẫu và mã nhận dạng PDF do tầng Application điền.
    /// </summary>
    Task<IReadOnlyList<PdfExportRecord>> ListForExportAsync(PdfExportSearch search, CancellationToken cancellationToken);

    /// <summary>Một phiếu hoàn tất để xuất PDF (không xét phạm vi: phía gọi đã kiểm tra).</summary>
    Task<PdfExportRecord?> GetForExportAsync(Guid id, CancellationToken cancellationToken);

    /// <summary>
    /// Trong các phiếu đã cho: phiếu hoàn tất trong phạm vi khoa (<c>null</c> = toàn viện), đã gắn lượt tiếp nhận, hồ sơ người bệnh chưa
    /// có mã y tế.
    /// </summary>
    Task<IReadOnlyList<PdfPatientCodeCandidate>> ListPatientCodeCandidatesAsync(
        IReadOnlyCollection<Guid> ids, IReadOnlyList<Guid>? departmentIds, CancellationToken cancellationToken);
}

/// <summary>Số phiếu <c>NDNT-{năm}-{số thứ tự}</c> (bác sĩ: <c>NDBS-…</c>, cùng dãy số thứ tự), không trùng kể cả khi lập đồng thời.</summary>
public interface IOutpatientAssessmentNumberGenerator
{
    Task<string> NextAsync(OutpatientAssessmentKind kind, DateTimeOffset nowUtc, CancellationToken cancellationToken);
}

/// <summary>Bộ lọc danh sách trên API.</summary>
public sealed class OutpatientAssessmentQuery
{
    public string? Keyword { get; set; }

    public OutpatientAssessmentStatus? Status { get; set; }

    /// <summary>Phiếu của điều dưỡng hay của bác sĩ; bỏ trống là cả hai.</summary>
    public OutpatientAssessmentKind? Kind { get; set; }

    public Guid? DepartmentId { get; set; }

    /// <summary>Ngày lập (giờ bệnh viện), cả hai đầu.</summary>
    public DateOnly? From { get; set; }

    public DateOnly? To { get; set; }

    public int Page { get; set; } = 1;

    public int PageSize { get; set; } = 20;
}

public sealed record OutpatientAssessmentListItemDto(
    Guid Id,
    string Number,
    OutpatientAssessmentKind Kind,
    OutpatientAssessmentStatus Status,
    Guid PatientId,
    string PatientName,
    string? PatientCode,
    DateOnly DateOfBirth,
    string DepartmentName,
    string? EncounterNo,
    DateTimeOffset? EncounterReceivedAt,
    string CreatedByName,
    DateTimeOffset CreatedAtUtc,
    string? CompletedByName,
    DateTimeOffset? CompletedAtUtc);

/// <summary>Việc tài khoản làm được với phân hệ: lập phiếu điều dưỡng, xem, lập phiếu bác sĩ (giao diện chỉ hiện nút hợp lệ; API vẫn kiểm tra lại).</summary>
public sealed record OutpatientAssessmentContextDto(bool CanRecord, bool CanRead, bool EncountersRequired, bool CanRecordDoctor);

/// <summary>
/// Một lượt tiếp nhận để chọn khi lập phiếu; <see cref="AssessmentId"/> có giá trị khi lượt đã có phiếu nhận định cùng loại.
/// <see cref="PriorSteps"/>: các bước trước còn thiếu, để nhắc (quyết định 179). <see cref="Late"/>: lập lúc này phải ghi lý do lập trễ;
/// <see cref="TooOld"/>: quá số ngày được lập bù (quyết định 183).
/// </summary>
public sealed record AssessmentEncounterDto(
    string EncounterNo,
    DateTimeOffset ReceivedAt,
    string? Place,
    string? ReceivedBy,
    Guid? AssessmentId,
    string? AssessmentNumber,
    OutpatientAssessmentStatus? AssessmentStatus,
    EncounterHisPatientDto? HisPatient,
    IReadOnlyList<AssessmentPriorStepDto> PriorSteps,
    bool Late,
    bool TooOld);

/// <summary>
/// Lượt tiếp nhận của người bệnh trong ngày. <see cref="Status"/>: <c>found</c> (đã tra HIS, kể cả khi không có lượt nào),
/// <c>disabled</c> (bệnh viện tắt gắn lượt tiếp nhận: lập phiếu không cần lượt), <c>unavailable</c> (không lấy được từ HIS: lập
/// phiếu kèm lý do), <c>noPatientKey</c> (hồ sơ chưa có mã y tế hay số CCCD: bổ sung hồ sơ trước). <see cref="PriorSteps"/> dùng khi
/// lập phiếu không gắn lượt.
/// </summary>
public sealed record AssessmentEncounterListDto(
    string Status, DateOnly Date, IReadOnlyList<AssessmentEncounterDto> Items, bool SuggestedByName, string? Message,
    IReadOnlyList<AssessmentPriorStepDto> PriorSteps);

public static class AssessmentEncounterStatus
{
    public const string Found = "found";
    public const string Disabled = "disabled";
    public const string Unavailable = "unavailable";
    public const string NoPatientKey = "noPatientKey";
}

public sealed record CreateOutpatientAssessmentRequest(
    Guid PatientId,
    Guid? DepartmentId,
    string? EncounterNo,
    DateOnly? EncounterDate,
    string? NoEncounterReason,
    OutpatientAssessmentKind Kind = OutpatientAssessmentKind.Nurse,
    string? LateReason = null);

public sealed record SaveOutpatientAssessmentRequest(JsonObject? Data);

/// <summary>
/// Ký hoàn tất: gửi kèm nội dung đang nhập (như lưu nháp) và chữ ký: <see cref="UseSpecimen"/> dùng chữ ký mẫu đã lưu của tài
/// khoản, hoặc <see cref="Image"/> là ảnh PNG (Base64) ký tay trên màn hình.
/// </summary>
/// <param name="AcceptOutOfOrder">Đã được cảnh báo sai thứ tự thời gian và chịu trách nhiệm (quyết định 186).</param>
public sealed record CompleteOutpatientAssessmentRequest(JsonObject? Data, string? Image, bool UseSpecimen, bool AcceptOutOfOrder = false);

public sealed record ReopenOutpatientAssessmentRequest(string? Reason);

/// <summary>Phiếu lần trước đã dùng để điền sẵn và các mục đã điền (khóa trường), để điều dưỡng kiểm tra lại.</summary>
public sealed record AssessmentInheritedDto(Guid Id, string Number, DateTimeOffset CompletedAtUtc, IReadOnlyList<string> Keys);

/// <summary>
/// Phiếu điều dưỡng cùng lượt tiếp nhận, để bác sĩ đối chiếu trên phiếu nháp của mình (quyết định 165). <see cref="Id"/> chỉ có khi tài
/// khoản xem được phiếu đó; <see cref="SuggestedLevel"/> là mức nguy cơ dinh dưỡng suy ra từ phiếu đã ký, trống khi điều dưỡng chưa ký
/// hoặc phiếu xếp nhóm tuổi khác.
/// </summary>
public sealed record AssessmentNurseFormDto(
    Guid? Id,
    string Number,
    OutpatientAssessmentStatus Status,
    string? CompletedByName,
    DateTimeOffset? CompletedAtUtc,
    int? Score,
    string? Bmi,
    string? SuggestedLevel);

/// <summary>Căn cứ xếp nhóm sàng lọc dinh dưỡng của phiếu nháp: số tháng tuổi lúc lập phiếu và số tháng phân nhóm đang đặt.</summary>
public sealed record AssessmentAgeGroupDto(int AgeMonths, int PediatricMonths);

public sealed record AssessmentActionsDto(bool CanEdit, bool CanComplete, bool CanReopen, bool CanDelete);

public sealed record OutpatientAssessmentDetailDto(
    Guid Id,
    string Number,
    OutpatientAssessmentKind Kind,
    OutpatientAssessmentStatus Status,
    int DefinitionVersion,
    TemplateDefinition Definition,
    JsonObject Data,
    IReadOnlyDictionary<string, ScoreResult> Scores,
    ConsentPatientInfo Patient,
    Guid DepartmentId,
    string DepartmentName,
    string? EncounterNo,
    DateTimeOffset? EncounterReceivedAt,
    string? EncounterPlace,
    string? EncounterReceivedBy,
    string? NoEncounterReason,
    string? LateReason,
    AssessmentInheritedDto? Inherited,
    AssessmentNurseFormDto? NurseForm,
    IReadOnlyList<AssessmentPriorStepDto> PriorSteps,
    AssessmentAgeGroupDto? AgeGroup,
    string CreatedByName,
    DateTimeOffset CreatedAtUtc,
    DateTimeOffset UpdatedAtUtc,
    string? CompletedByName,
    string? CompletedByTitle,
    DateTimeOffset? CompletedAtUtc,
    DateTimeOffset? ApprovedSigningAtUtc,
    string? ReopenedByName,
    DateTimeOffset? ReopenedAtUtc,
    string? ReopenReason,
    bool HasSpecimen,
    AssessmentActionsDto Actions);
