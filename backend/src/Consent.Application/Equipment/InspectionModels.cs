using Consent.Domain.Equipment;
using Consent.Shared;

namespace Consent.Application.Equipment;

/// <summary>Kho lịch kiểm định, bảo hiểm (quyết định 74, 77) và các lần ghi.</summary>
public interface IInspectionRepository
{
    void Add(InspectionSchedule schedule);

    void Add(InspectionRecord record);

    void Remove(InspectionSchedule schedule);

    /// <summary>Lịch để sửa, ghi kết quả (thay đổi được lưu khi ghi).</summary>
    Task<InspectionSchedule?> GetAsync(Guid id, CancellationToken cancellationToken);

    /// <summary>Các lịch của một thiết bị, chỉ đọc.</summary>
    Task<IReadOnlyList<InspectionSchedule>> ListForAssetAsync(Guid assetId, CancellationToken cancellationToken);

    /// <summary>Các lần kiểm định của một thiết bị, mới nhất trước, tối đa <paramref name="take"/> lần.</summary>
    Task<IReadOnlyList<InspectionRecord>> ListRecordsAsync(Guid assetId, int take, CancellationToken cancellationToken);

    Task<bool> HasRecordsAsync(Guid scheduleId, CancellationToken cancellationToken);

    /// <summary>Thiết bị nào trong <paramref name="assetIds"/> đã có lịch loại <paramref name="kind"/>.</summary>
    Task<IReadOnlyCollection<Guid>> AssetsWithKindAsync(IReadOnlyCollection<Guid> assetIds, InspectionKind kind, CancellationToken cancellationToken);

    /// <summary>Danh sách lịch kèm thiết bị theo điều kiện (bỏ thiết bị đã thanh lý), chia trang.</summary>
    Task<PagedResult<InspectionRow>> SearchAsync(InspectionSearch search, CancellationToken cancellationToken);

    /// <summary>Mọi lịch đang theo dõi kèm thiết bị trong phạm vi (số liệu nhắc, dashboard), chỉ đọc.</summary>
    Task<IReadOnlyList<InspectionRow>> ListActiveAsync(
        IReadOnlyCollection<Guid>? scope, EquipmentGroup? group, CancellationToken cancellationToken);

    /// <summary>
    /// Thiết bị chưa thanh lý thuộc các loại thiết bị đã cho (loại cần lịch, quyết định 82) theo điều kiện, kèm các loại lịch đã lập
    /// của từng thiết bị (cả lịch tạm ngưng), chỉ đọc: để tìm thiết bị chưa lập lịch cần theo dõi.
    /// </summary>
    Task<IReadOnlyList<InspectionCoverageRow>> ListCoverageAsync(InspectionCoverageSearch search, CancellationToken cancellationToken);
}

/// <summary>Một lịch kiểm định và thiết bị của lịch (danh sách, xuất Excel).</summary>
public sealed record InspectionRow(InspectionSchedule Schedule, Asset Asset);

/// <summary>Một thiết bị và các loại lịch đã lập cho thiết bị (cả lịch tạm ngưng).</summary>
public sealed record InspectionCoverageRow(Asset Asset, IReadOnlyCollection<InspectionKind> ScheduledKinds);

/// <summary>
/// Điều kiện tìm thiết bị theo loại thiết bị: <paramref name="TypeIds"/> các loại cần lịch, <paramref name="Scope"/> các khoa được xem
/// (<c>null</c> là mọi khoa và kho), <paramref name="Text"/> tìm theo mã, tên, serial.
/// </summary>
public sealed record InspectionCoverageSearch(
    IReadOnlyCollection<Guid> TypeIds, string? Text, IReadOnlyCollection<Guid>? Scope, Guid? DepartmentId, bool WarehouseOnly);

/// <summary>Nhóm lịch trên danh sách kiểm định.</summary>
public enum InspectionView
{
    /// <summary>Cần xử lý: hết hạn, đến hạn, gần hạn (theo số ngày nhắc), không đạt.</summary>
    Attention,

    /// <summary>Mọi lịch đang theo dõi.</summary>
    Active,

    /// <summary>Lịch tạm ngưng.</summary>
    Paused,

    All,
}

/// <summary>
/// Điều kiện tìm lịch; <paramref name="Scope"/> là các khoa được xem (<c>null</c> là mọi khoa và kho), <paramref name="AttentionUntil"/>
/// là ngày cuối của "gần hạn" (hôm nay cộng số ngày nhắc).
/// </summary>
public sealed record InspectionSearch(
    string? Text,
    IReadOnlyCollection<Guid>? Scope,
    InspectionView View,
    DateOnly AttentionUntil,
    Guid? DepartmentId,
    bool WarehouseOnly,
    EquipmentGroup? Group,
    InspectionKind? Kind,
    int Page,
    int PageSize);

public sealed record InspectionListQuery(
    string? Search,
    InspectionView View = InspectionView.Attention,
    Guid? DepartmentId = null,
    bool WarehouseOnly = false,
    EquipmentGroup? Group = null,
    InspectionKind? Kind = null,
    int Page = 1,
    int PageSize = 20);

/// <summary>Một dòng danh sách kiểm định: lịch, thiết bị, tình trạng và số ngày còn (âm là quá hạn).</summary>
public sealed record InspectionListItemDto(
    Guid Id,
    Guid AssetId,
    string AssetCode,
    string AssetName,
    string TypeName,
    EquipmentGroup Group,
    Guid? DepartmentId,
    string? DepartmentName,
    AssetStatus AssetStatus,
    InspectionKind Kind,
    int IntervalMonths,
    DateOnly DueDate,
    int DaysLeft,
    InspectionState State,
    DateOnly? LastPerformedOn,
    InspectionResult? LastResult,
    string? LastCertificateNumber,
    string? Note);

/// <summary>
/// Số lịch cần nhắc trong phạm vi người xem: hết hạn, đến hạn, gần hạn, không đạt (quyết định 74, 82), đang theo dõi; số lịch còn
/// thiếu (thiết bị thuộc loại cần lịch mà chưa lập lịch đó, quyết định 82); kèm số ngày nhắc trước của mức gần hạn, đến hạn.
/// </summary>
public sealed record InspectionSummaryDto(
    int Overdue, int Due, int DueSoon, int Failed, int Missing, int Active, int WarnDays, int DueDays);

/// <summary>Tìm thiết bị chưa lập lịch cần theo dõi (quyết định 82); <paramref name="Kind"/> chỉ một loại lịch.</summary>
public sealed record MissingInspectionQuery(
    string? Search,
    Guid? DepartmentId = null,
    bool WarehouseOnly = false,
    EquipmentGroup? Group = null,
    InspectionKind? Kind = null,
    int Page = 1,
    int PageSize = 20);

/// <summary>Một lịch còn thiếu: thiết bị thuộc loại cần lịch <paramref name="Kind"/> mà chưa lập lịch đó.</summary>
public sealed record MissingInspectionDto(
    Guid AssetId,
    string AssetCode,
    string AssetName,
    string TypeName,
    EquipmentGroup Group,
    Guid? DepartmentId,
    string? DepartmentName,
    AssetStatus AssetStatus,
    InspectionKind Kind);

public sealed record InspectionRecordDto(
    Guid Id,
    Guid ScheduleId,
    InspectionKind Kind,
    DateOnly PerformedOn,
    InspectionResult Result,
    DateOnly? ValidUntil,
    string Organization,
    string? CertificateNumber,
    string? Note,
    string RecordedByName,
    DateTimeOffset RecordedAtUtc);

public sealed record InspectionScheduleDto(
    Guid Id,
    InspectionKind Kind,
    int IntervalMonths,
    DateOnly DueDate,
    int DaysLeft,
    InspectionState State,
    bool IsActive,
    string? Note,
    DateOnly? LastPerformedOn,
    InspectionResult? LastResult,
    string? LastCertificateNumber,
    bool HasRecords);

/// <summary>
/// Kiểm định của một thiết bị (thẻ trên hồ sơ): các lịch, các lần đã ghi, thao tác người xem làm được; <paramref name="RequiredKinds"/>
/// là các lịch loại thiết bị cần theo dõi (quyết định 82): chỉ lập được lịch các loại này, loại chưa có lịch là còn thiếu.
/// </summary>
public sealed record AssetInspectionsDto(
    Guid AssetId,
    IReadOnlyList<InspectionScheduleDto> Schedules,
    IReadOnlyList<InspectionRecordDto> Records,
    bool CanManage,
    bool CanRecord,
    int WarnDays,
    IReadOnlyList<InspectionKind> RequiredKinds,
    int DueDays);

/// <summary>Thêm lịch cùng loại, chu kỳ, hạn cho một hoặc nhiều thiết bị (ví dụ mọi máy X-quang cùng kỳ kiểm định).</summary>
public sealed record CreateInspectionSchedulesRequest(
    IReadOnlyList<Guid>? AssetIds, InspectionKind? Kind, int? IntervalMonths, DateOnly? DueDate, string? Note);

public sealed record UpdateInspectionScheduleRequest(int? IntervalMonths, DateOnly? DueDate, bool? IsActive, string? Note);

/// <summary>
/// Ghi kết quả một lần kiểm định; <paramref name="MarkBroken"/>: không đạt thì chuyển thiết bị sang Hỏng (thiết bị đang sử dụng
/// hoặc trong kho) để khoa ngừng dùng. Bảo hiểm (quyết định 77): ghi lần cấp mới, gia hạn; <paramref name="PerformedOn"/> là ngày
/// cấp giấy chứng nhận, <paramref name="Organization"/> là công ty bảo hiểm, <paramref name="Result"/> không cần gửi (không có Không đạt).
/// </summary>
public sealed record RecordInspectionRequest(
    DateOnly? PerformedOn,
    InspectionResult? Result,
    DateOnly? ValidUntil,
    string? Organization,
    string? CertificateNumber,
    string? Note,
    bool? MarkBroken);

/// <summary>Kết quả thêm lịch: số lịch đã thêm.</summary>
public sealed record CreateInspectionSchedulesResult(int Created);

/// <summary>Tên tiếng Việt của loại kiểm định, kết quả, tình trạng (lịch sử, Excel).</summary>
public static class InspectionLabels
{
    public static string Kind(InspectionKind kind) => InspectionSchedule.KindLabel(kind);

    public static string Result(InspectionResult result) => InspectionSchedule.ResultLabel(result);

    public static string State(InspectionState state) => state switch
    {
        InspectionState.Valid => "Còn hạn",
        InspectionState.DueSoon => "Gần hạn",
        InspectionState.Due => "Đến hạn",
        InspectionState.Overdue => "Hết hạn",
        InspectionState.Failed => "Không đạt",
        InspectionState.Paused => "Tạm ngưng",
        _ => state.ToString(),
    };
}
