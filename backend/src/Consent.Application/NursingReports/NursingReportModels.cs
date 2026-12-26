using Consent.Domain.NursingReports;

namespace Consent.Application.NursingReports;

/// <summary>Trạng thái báo cáo khoa trên màn hình: <see cref="New"/> là chưa lưu lần nào (đang hiện mẫu trống/điền sẵn).</summary>
public enum NursingReportState
{
    New,
    Draft,
    Submitted,
}

/// <summary>
/// Báo cáo điều dưỡng của một khoa trong một ngày. <paramref name="CarriedOverKeys"/>: các dòng điền sẵn theo báo cáo đã gửi
/// gần nhất (chỉ khi báo cáo còn là <see cref="NursingReportState.New"/>). <paramref name="IsReportingDepartment"/>: khoa có
/// trong danh sách khoa báo cáo do Phòng Điều dưỡng cài (chưa có thì chưa lập được). <paramref name="HisEntry"/>: số liệu HIS
/// khoa nhập khi HIS lỗi (quyết định 35); <c>null</c> khi khoa không có dòng nào phải nhập. <paramref name="SubmittedBy"/>: người
/// gửi, gửi theo ủy quyền thì ghi kèm người ủy quyền (quyết định 48). <paramref name="ReportVisible"/> <c>false</c>: người xem
/// chỉ được ủy quyền nhập số liệu HIS của khoa, không xem báo cáo (các ô báo cáo để trống). <paramref name="CarriedOverFrom"/>:
/// ngày của báo cáo đã gửi dùng để điền sẵn (có khi <paramref name="CarriedOverKeys"/> không trống); trước ngày hôm trước khi
/// khoa chưa gửi báo cáo ngày hôm trước (quyết định 69). <see cref="FormKind"/>: mẫu của báo cáo (quyết định 131), giao diện
/// lấy mẫu này để dựng màn hình. <see cref="Wards"/>: các dòng của hai bảng theo khoa (mẫu Khám bệnh; mẫu khác thì rỗng).
/// </summary>
public sealed record NursingReportDto(
    Guid? Id,
    Guid DepartmentId,
    string DepartmentName,
    DateOnly ReportDate,
    NursingReportState Status,
    IReadOnlyDictionary<string, int> Values,
    IReadOnlyDictionary<string, string> Checks,
    string? Notes,
    bool CanEdit,
    bool CanReopen,
    string? UpdatedBy,
    DateTimeOffset? UpdatedAtUtc,
    string? SubmittedBy,
    DateTimeOffset? SubmittedAtUtc,
    string? ReopenedBy,
    DateTimeOffset? ReopenedAtUtc,
    string? ReopenReason,
    IReadOnlyList<string> CarriedOverKeys,
    bool IsReportingDepartment,
    NursingHisEntryDto? HisEntry,
    bool ReportVisible = true,
    DateOnly? CarriedOverFrom = null)
{
    public NursingReportFormKind FormKind { get; init; } = NursingReportFormKind.Clinical;

    public IReadOnlyList<NursingReportWardDto> Wards { get; init; } = [];
}

/// <summary>
/// Một dòng (khoa) của hai bảng theo khoa trên báo cáo mẫu Khám bệnh (quyết định 131): tên viết tắt của khoa và số của bảng
/// "BN chờ nhập viện", "NB chưa có giường"; ô để trống là <c>null</c>.
/// </summary>
public sealed record NursingReportWardDto(Guid DepartmentId, string Name, int? Waiting, int? NoBed)
{
    /// <summary>Số của khoa ở bảng <paramref name="tableKey"/> (<see cref="NursingReportWardTable.Key"/>).</summary>
    public int? Value(string tableKey) => tableKey switch
    {
        NursingReportForms.WaitingWardTable => Waiting,
        NursingReportForms.NoBedWardTable => NoBed,
        _ => null,
    };
}

/// <summary>Số khoa Khám bệnh nhập cho một khoa ở hai bảng theo khoa; ô để trống gửi <c>null</c>.</summary>
public sealed record SaveNursingReportWard(Guid DepartmentId, int? Waiting, int? NoBed);

/// <summary>
/// Một dòng số liệu HIS khoa nhập. <paramref name="Value"/>: số khoa đã nhập. <paramref name="HisValue"/>: số lấy từ HIS của
/// ngày (nếu có, bảng tổng hợp dùng số này thay số khoa nhập).
/// </summary>
public sealed record NursingHisEntryLineDto(string Key, string Label, int? Value, int? HisValue);

/// <summary>
/// Số liệu HIS khoa nhập tay khi HIS lỗi (quyết định 35): "NB PK chờ nhập viện" của khoa (khoa phải báo cáo) và chỉ số toàn
/// viện Phòng Điều dưỡng giao cho khoa. Không khóa theo báo cáo của khoa. <paramref name="HisHasValues"/>: ngày này đã có số
/// liệu lấy từ HIS.
/// </summary>
public sealed record NursingHisEntryDto(
    IReadOnlyList<NursingHisEntryLineDto> Lines,
    bool CanEdit,
    bool HisHasValues,
    DateTimeOffset? HisUpdatedAtUtc,
    string? UpdatedBy,
    DateTimeOffset? UpdatedAtUtc);

/// <summary>
/// Khoa lưu số liệu HIS của khoa trong ngày (<paramref name="DepartmentId"/> bỏ trống là khoa của người dùng). Khóa là mã
/// dòng (<c>waitingAdmission</c>, <c>outpatientVisits</c>, <c>ultrasound</c>…); ô để trống gửi <c>null</c> (xóa số đã nhập).
/// </summary>
public sealed record SaveNursingHisEntryRequest(Guid? DepartmentId, DateOnly ReportDate, IReadOnlyDictionary<string, int?>? Values);

/// <summary>
/// Lưu báo cáo của khoa trong ngày (tạo mới nếu chưa có). <paramref name="DepartmentId"/> bỏ trống là khoa của người dùng.
/// Ô để trống gửi <c>null</c> hoặc bỏ khỏi <paramref name="Values"/>. <paramref name="Submit"/>: lưu rồi gửi luôn (khóa lại).
/// <paramref name="FormKind"/>: mẫu màn hình đang hiện (quyết định 131); khác mẫu của báo cáo thì từ chối (409) để người dùng
/// tải lại trang, bỏ trống thì không kiểm tra. <paramref name="Wards"/>: số của hai bảng theo khoa (chỉ mẫu Khám bệnh); khoa
/// không gửi lên là để trống.
/// </summary>
public sealed record SaveNursingReportRequest(
    Guid? DepartmentId,
    DateOnly ReportDate,
    IReadOnlyDictionary<string, int?>? Values,
    IReadOnlyDictionary<string, string?>? Checks,
    string? Notes,
    bool Submit,
    NursingReportFormKind? FormKind = null,
    IReadOnlyList<SaveNursingReportWard>? Wards = null);

public sealed record ReopenNursingReportRequest(string? Reason);

/// <summary>
/// Một dòng (khoa) của bảng A. <paramref name="DepartmentCode"/>: mã khoa (tên viết tắt) in ở cột khoa phòng (quyết định 44).
/// <paramref name="SubmittedBy"/>: người gửi báo cáo, in ở cột "Người báo cáo". <paramref name="Cells"/>: theo khóa cột,
/// <c>null</c> là ô trống.
/// </summary>
public sealed record NursingSummaryRowDto(
    Guid DepartmentId,
    string DepartmentCode,
    string DepartmentName,
    bool IsReporting,
    Guid? ReportId,
    NursingReportState Status,
    string? SubmittedBy,
    DateTimeOffset? SubmittedAtUtc,
    IReadOnlyDictionary<string, int?> Cells);

/// <summary>Một dòng mục B, C, D. <paramref name="EnteredBy"/>: mã khoa đã nhập tay số này khi HIS lỗi (mục B, D).</summary>
public sealed record NursingSummaryLineDto(string Key, string Label, int? Value, string? EnteredBy = null);

/// <summary>Một dòng mục E: "Ổn", "Không ổn: mã khoa…" hoặc trống khi chưa khoa nào gửi.</summary>
public sealed record NursingSummaryCheckDto(string Key, string Label, string? Text, IReadOnlyList<string> IssueDepartments);

/// <summary>Một dòng mục F: phần báo cáo nhập thêm của khoa (mã khoa in ở cột khoa).</summary>
public sealed record NursingSummaryNoteDto(Guid DepartmentId, string DepartmentCode, string DepartmentName, string Text);

/// <summary>
/// Người báo cáo từng mục B–F (quyết định 44), dạng "Họ tên (mã khoa)" cách nhau bởi dấu chấm phẩy; <c>null</c> khi mục chưa
/// có số liệu. B, D: người khoa nhập tay khi HIS lỗi, hoặc người lấy số liệu từ HIS. C, E, F: người gửi báo cáo của các khoa có
/// số liệu PTTT, báo "Không ổn", báo cáo sự cố; không khoa nào có thì là <see cref="NursingReportForm.AllSubmittedReporters"/>.
/// </summary>
public sealed record NursingSummaryReportersDto(string? Outpatient, string? Procedures, string? Imaging, string? Situation, string? Incidents);

/// <summary>
/// Số liệu HIS của ngày: số lấy từ HIS (lúc lấy, người bấm; <paramref name="Source"/> <c>Manual</c> là số Phòng Điều dưỡng
/// nhập trước quyết định 35); <paramref name="HisAvailable"/>: đã cấu hình HIS. <paramref name="Entries"/>: các khoa phải
/// nhập tay khi HIS lỗi và đã nhập chưa. <paramref name="UsesDepartmentEntries"/>: bảng có số do khoa nhập.
/// </summary>
public sealed record NursingStatisticsInfoDto(
    bool HisAvailable,
    bool HasValues,
    NursingStatisticsSource? Source,
    DateTimeOffset? UpdatedAtUtc,
    string? UpdatedBy,
    IReadOnlyList<NursingHisEntryStatusDto> Entries,
    bool UsesDepartmentEntries);

/// <summary>
/// Một khoa phải nhập số liệu HIS khi HIS lỗi: các dòng (mã chỉ số) của khoa, đã nhập lúc nào, bởi ai.
/// <paramref name="EnteredByDelegator"/>: người ủy quyền khi người nhập làm theo ủy quyền (quyết định 48).
/// </summary>
public sealed record NursingHisEntryStatusDto(
    Guid DepartmentId,
    string DepartmentName,
    IReadOnlyList<string> Keys,
    DateTimeOffset? EnteredAtUtc,
    string? EnteredBy,
    string? EnteredByDelegator = null);

/// <summary>
/// Một ủy quyền báo cáo điều dưỡng có hiệu lực trong ngày của bảng tổng hợp (quyết định 48): khoa (tên viết tắt), người được ủy
/// quyền, người ủy quyền, thời gian, nội dung (<c>report</c>, <c>hisEntry</c>).
/// </summary>
public sealed record NursingSummaryDelegationDto(
    Guid DepartmentId,
    string DepartmentCode,
    string DepartmentName,
    string DelegateName,
    string DelegatorName,
    DateOnly StartDate,
    DateOnly EndDate,
    IReadOnlyList<string> Contents);

/// <summary>Bảng "Tổng kết báo cáo Phòng Điều dưỡng hằng ngày" của một ngày (mục A–F như bản giấy).</summary>
public sealed record NursingSummaryDto(
    DateOnly ReportDate,
    IReadOnlyList<NursingSummaryColumn> Columns,
    IReadOnlyList<NursingSummaryRowDto> Rows,
    IReadOnlyDictionary<string, int?> Totals,
    IReadOnlyList<NursingSummaryLineDto> Outpatient,
    IReadOnlyList<NursingSummaryLineDto> Procedures,
    IReadOnlyList<NursingSummaryLineDto> Imaging,
    IReadOnlyList<NursingSummaryCheckDto> Situation,
    IReadOnlyList<NursingSummaryNoteDto> Incidents,
    NursingStatisticsInfoDto Statistics,
    int SubmittedCount,
    int ReportingCount,
    NursingSummaryReportersDto Reporters,
    IReadOnlyList<NursingSummaryDelegationDto>? Delegations = null);

/// <summary>
/// Một khoa trên màn hình cài khoa báo cáo: có phải báo cáo không, số giường thực kê, các chỉ số toàn viện khoa nhập tay khi
/// HIS lỗi (quyết định 35). <paramref name="IsActive"/> <c>false</c>: khoa đã ngừng sử dụng (ví dụ không còn trong danh mục khoa lấy
/// từ HIS, quyết định 42) nhưng còn trong danh sách báo cáo hoặc còn được giao chỉ số; lưu lại thì phải bỏ khoa này.
/// <paramref name="ShortName"/>: tên viết tắt in trên bảng tổng hợp (<c>null</c> là dùng mã khoa, quyết định 45). Danh sách trả về
/// theo thứ tự: khoa phải báo cáo theo thứ tự trên bảng tổng hợp, rồi các khoa khác theo tên. <paramref name="FormKind"/>: mẫu
/// báo cáo của khoa; <paramref name="ListedInOutpatientTables"/>: khoa là một dòng của hai bảng theo khoa trên mẫu Khám bệnh
/// (quyết định 131); khoa không phải báo cáo thì là mẫu Lâm sàng, không có trong bảng.
/// </summary>
public sealed record NursingReportDepartmentDto(
    Guid DepartmentId,
    string Code,
    string Name,
    string? ShortName,
    bool IsActive,
    bool IsReporting,
    int? BedCount,
    IReadOnlyList<string> HisIndicators,
    NursingReportFormKind FormKind = NursingReportFormKind.Clinical,
    bool ListedInOutpatientTables = false);

/// <summary>
/// Một khoa phải báo cáo. <paramref name="FormKind"/>, <paramref name="ListedInOutpatientTables"/> (quyết định 131): bỏ trống
/// thì khoa đang có trong danh sách giữ nguyên, khoa mới thêm dùng mẫu Lâm sàng và không có trong bảng của mẫu Khám bệnh.
/// </summary>
public sealed record NursingReportDepartmentItem(
    Guid DepartmentId,
    int BedCount,
    NursingReportFormKind? FormKind = null,
    bool? ListedInOutpatientTables = null);

/// <summary>
/// Đặt danh sách khoa phải báo cáo (khoa không có trong danh sách thì bỏ ra) và số giường từng khoa; thứ tự trong
/// <paramref name="Items"/> là thứ tự các khoa trên bảng tổng hợp (quyết định 45). <paramref name="HisEntry"/>: khoa nhập tay từng
/// chỉ số toàn viện khi HIS lỗi (quyết định 35), đủ cả bảng (chỉ số không có hoặc <c>null</c> là chưa giao); bỏ trống thì giữ
/// nguyên. <paramref name="ShortNames"/>: tên viết tắt của các khoa cần đổi (rỗng hoặc <c>null</c> là dùng lại mã khoa); khoa
/// không có trong đây giữ nguyên.
/// </summary>
public sealed record UpdateNursingReportDepartmentsRequest(
    IReadOnlyList<NursingReportDepartmentItem>? Items,
    IReadOnlyDictionary<string, Guid?>? HisEntry = null,
    IReadOnlyDictionary<Guid, string?>? ShortNames = null);

public sealed record RefreshNursingStatisticsRequest(DateOnly ReportDate);

/// <summary>Kết quả lấy số liệu HIS: bảng tổng hợp mới, và mã khoa HIS trả về mà không khớp khoa nào (để CNTT sửa câu truy vấn).</summary>
public sealed record NursingStatisticsRefreshDto(NursingSummaryDto Summary, IReadOnlyList<string> UnmatchedDepartmentCodes);

/// <summary>File tải về (PDF, Excel).</summary>
public sealed record NursingReportFile(byte[] Content, string ContentType, string FileName);
