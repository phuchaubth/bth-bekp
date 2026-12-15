using Consent.Domain.Attendance;

namespace Consent.Application.Attendance;

/// <summary>
/// Một lịch trực trong danh sách của tháng: lịch của khoa/phòng (khoa chưa lập lịch vẫn có dòng, mã lịch để trống) hoặc lịch toàn viện.
/// <paramref name="Name"/>: tên khoa/phòng hoặc tên lịch toàn viện.
/// </summary>
public sealed record DutyRosterListItemDto(
    Guid? RosterId,
    DutyRosterKind Kind,
    Guid? DepartmentId,
    string Name,
    DutyRosterStatus? Status,
    int MemberCount,
    int EntryCount,
    DateTimeOffset? SubmittedAtUtc,
    DateTimeOffset? ApprovedAtUtc,
    string? ReturnReason,
    bool CanCreate);

public sealed record DutyRosterListDto(
    int Year,
    int Month,
    DateOnly FromDate,
    DateOnly ToDate,
    IReadOnlyList<DutyRosterListItemDto> Departments,
    IReadOnlyList<DutyRosterListItemDto> Hospital,
    bool CanCreateHospital);

/// <summary>Một người trên lịch trực: ký hiệu theo thứ tự ngày của tháng (trống là không có lịch).</summary>
public sealed record DutyRosterRowDto(Guid UserId, string FullName, string? Title, string? DepartmentName, IReadOnlyList<string?> Codes);

/// <summary>Người trên lịch có ô trùng ngày với một lịch trực khác đã duyệt (không duyệt được lịch khi còn trùng).</summary>
public sealed record DutyConflictDto(Guid UserId, string FullName, DateOnly Date, string Code, string OtherRosterName, string OtherCode);

public sealed record DutyRosterDto(
    Guid Id,
    DutyRosterKind Kind,
    Guid? DepartmentId,
    string Name,
    int Year,
    int Month,
    DateOnly FromDate,
    DateOnly ToDate,
    DutyRosterStatus Status,
    string? SubmittedByName,
    DateTimeOffset? SubmittedAtUtc,
    string? ApprovedByName,
    DateTimeOffset? ApprovedAtUtc,
    string? ReturnedByName,
    DateTimeOffset? ReturnedAtUtc,
    string? ReturnReason,
    IReadOnlyList<AttendanceDayDto> Days,
    IReadOnlyList<DutyRosterRowDto> Rows,
    IReadOnlyList<DutyConflictDto> Conflicts,
    bool CanEdit,
    bool CanSubmit,
    bool CanApprove,
    bool CanReturn,
    bool CanDelete,
    bool CanRename,
    bool CanRequestSwap);

/// <summary>Lập lịch trực của tháng: lịch khoa/phòng (<paramref name="DepartmentId"/>) hoặc lịch toàn viện có tên (<paramref name="Title"/>).</summary>
public sealed record DutyCreateRosterRequest(Guid? DepartmentId, string? Title, int Year, int Month);

/// <summary>Ghi một ô (cả ngày): ký hiệu trực hoặc nghỉ bù; để trống là xóa ô.</summary>
public sealed record DutyEntryRequest(Guid UserId, DateOnly Date, string? Code);

public sealed record DutyEntriesRequest(IReadOnlyList<DutyEntryRequest>? Cells);

public sealed record DutyMemberRequest(Guid UserId);

public sealed record DutyReorderRequest(IReadOnlyList<Guid>? UserIds);

public sealed record DutyTitleRequest(string? Title);

public sealed record DutyReturnRequest(string? Reason);

/// <summary>Nhân viên tìm để thêm vào lịch trực (mọi khoa/phòng).</summary>
public sealed record DutyStaffDto(Guid UserId, string FullName, string? Title, string? DepartmentName);

/// <summary>Một ngày có lịch trực của tôi (lịch đã duyệt).</summary>
public sealed record DutyMyDayDto(DateOnly Date, string Code, Guid RosterId, string RosterName);

/// <summary>Lịch đã duyệt có tôi trên lịch (để đề nghị đổi trực).</summary>
public sealed record DutyMyRosterDto(Guid RosterId, DutyRosterKind Kind, string Name);

public sealed record DutyMyMonthDto(
    int Year,
    int Month,
    DateOnly FromDate,
    DateOnly ToDate,
    IReadOnlyList<DutyMyDayDto> Days,
    IReadOnlyList<DutyMyRosterDto> Rosters);

/// <summary>Một người trực trong ngày của lịch trực toàn viện.</summary>
public sealed record DutyPersonDto(Guid UserId, string FullName, string? Title, string Code);

/// <summary>Một lịch (khoa/phòng hoặc lịch toàn viện) trong một ngày của lịch trực toàn viện: người trực, người nghỉ bù.</summary>
public sealed record DutyHospitalGroupDto(
    Guid RosterId,
    DutyRosterKind Kind,
    string Name,
    IReadOnlyList<DutyPersonDto> Duty,
    IReadOnlyList<DutyPersonDto> Rest);

public sealed record DutyHospitalDayDto(DateOnly Date, AttendanceDayKind Kind, IReadOnlyList<DutyHospitalGroupDto> Groups);

/// <summary>Lịch của tháng chưa duyệt (đang ở khoa hoặc đã gửi chờ duyệt): chưa có trong lịch trực toàn viện.</summary>
public sealed record DutyPendingRosterDto(Guid RosterId, DutyRosterKind Kind, string Name, DutyRosterStatus Status);

/// <summary>Lịch trực toàn viện của tháng: các lịch đã duyệt theo ngày (lịch toàn viện trước, rồi các khoa/phòng).</summary>
public sealed record DutyHospitalDto(
    int Year,
    int Month,
    DateOnly FromDate,
    DateOnly ToDate,
    int ApprovedCount,
    IReadOnlyList<DutyHospitalDayDto> Days,
    IReadOnlyList<DutyPendingRosterDto> Pending);

/// <summary>Đề nghị đổi trực tạo mới: người được đề nghị (cùng lịch), các ngày đổi, lý do.</summary>
public sealed record DutySwapCreateRequest(Guid RosterId, Guid CounterpartUserId, IReadOnlyList<DateOnly>? Dates, string? Reason);

/// <summary>Ý kiến khi trả lời, duyệt, không duyệt đề nghị đổi trực.</summary>
public sealed record DutySwapNoteRequest(string? Note);

public sealed record DutySwapItemDto(DateOnly Date, string? RequesterCode, string? CounterpartCode);

public sealed record DutySwapDto(
    Guid Id,
    Guid RosterId,
    string RosterName,
    int Year,
    int Month,
    Guid RequesterUserId,
    string RequesterName,
    Guid CounterpartUserId,
    string CounterpartName,
    string Reason,
    DutySwapStatus Status,
    IReadOnlyList<DutySwapItemDto> Items,
    DateTimeOffset CreatedAtUtc,
    DateTimeOffset? AnsweredAtUtc,
    string? AnswerNote,
    string? DecidedByName,
    DateTimeOffset? DecidedAtUtc,
    string? DecisionNote,
    bool CanAccept,
    bool CanDecline,
    bool CanCancel,
    bool CanApprove,
    bool CanReject);

/// <summary>Số việc cần chú ý về lịch trực trên menu: đề nghị đổi trực chờ tôi trả lời; Phòng KHTH: đổi trực chờ duyệt, lịch khoa chờ duyệt.</summary>
public sealed record DutyCountsDto(int SwapsToAnswer, int SwapsToApprove, int RostersToApprove);

/// <summary>File tải về: lịch trực (PDF), lịch trực toàn viện (PDF, Excel).</summary>
public sealed record DutyFile(byte[] Content, string ContentType, string FileName);
