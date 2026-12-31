using Consent.Domain.Common;

namespace Consent.Domain.Auditing;

/// <summary>Bản ghi nhật ký audit. Chỉ được ghi thêm, không sửa, không xóa.</summary>
public sealed class AuditLog : Entity
{
    public const int ActionMaxLength = 100;
    public const int EntityTypeMaxLength = 100;
    public const int EntityIdMaxLength = 200;
    public const int UserNameMaxLength = 100;
    public const int IpAddressMaxLength = 64;
    public const int UserAgentMaxLength = 512;
    public const int CorrelationIdMaxLength = 100;

    private AuditLog(Guid id, DateTimeOffset occurredAtUtc, string action)
        : base(id)
    {
        OccurredAtUtc = occurredAtUtc;
        Action = action;
    }

    public DateTimeOffset OccurredAtUtc { get; private set; }

    /// <summary>Hành động, ví dụ <c>Create</c>, <c>Update</c>, <c>Auth.LoginSucceeded</c>.</summary>
    public string Action { get; private set; }

    public string? EntityType { get; private set; }

    public string? EntityId { get; private set; }

    public Guid? UserId { get; private set; }

    public string? UserName { get; private set; }

    public string? IpAddress { get; private set; }

    public string? UserAgent { get; private set; }

    public string? CorrelationId { get; private set; }

    /// <summary>Chi tiết dạng JSON (giá trị trước/sau khi thay đổi, đã che dữ liệu nhạy cảm).</summary>
    public string? Details { get; private set; }

    public static AuditLog Create(
        DateTimeOffset occurredAtUtc,
        string action,
        AuditActor actor,
        string? entityType = null,
        string? entityId = null,
        string? details = null)
    {
        ArgumentNullException.ThrowIfNull(actor);
        if (string.IsNullOrWhiteSpace(action))
        {
            throw new DomainException("Hành động audit không được rỗng.");
        }

        return new AuditLog(Guid.CreateVersion7(), occurredAtUtc, Truncate(action, ActionMaxLength)!)
        {
            EntityType = Truncate(entityType, EntityTypeMaxLength),
            EntityId = Truncate(entityId, EntityIdMaxLength),
            UserId = actor.UserId,
            UserName = Truncate(actor.UserName, UserNameMaxLength),
            IpAddress = Truncate(actor.IpAddress, IpAddressMaxLength),
            UserAgent = Truncate(actor.UserAgent, UserAgentMaxLength),
            CorrelationId = Truncate(actor.CorrelationId, CorrelationIdMaxLength),
            Details = details,
        };
    }

    private static string? Truncate(string? value, int maxLength) =>
        value is { Length: > 0 } && value.Length > maxLength ? value[..maxLength] : value;
}

/// <summary>Ai thực hiện hành động và từ đâu.</summary>
public sealed record AuditActor(Guid? UserId, string? UserName, string? IpAddress, string? UserAgent, string? CorrelationId)
{
    public static AuditActor System { get; } = new(null, "system", null, null, null);
}

/// <summary>Tên hành động audit chuẩn.</summary>
public static class AuditActions
{
    public const string Create = "Create";
    public const string Update = "Update";
    public const string Delete = "Delete";
    public const string LoginSucceeded = "Auth.LoginSucceeded";
    public const string LoginFailed = "Auth.LoginFailed";
    public const string LockedOut = "Auth.LockedOut";
    public const string Logout = "Auth.Logout";
    public const string RefreshTokenReuseDetected = "Auth.RefreshTokenReuseDetected";
    public const string PasswordChanged = "Auth.PasswordChanged";
    public const string PatientViewed = "Patients.Viewed";
    public const string PatientLookedUp = "Patients.LookedUp";

    /// <summary>Quyết định 164: ngưng sử dụng (kèm lý do), mở lại, xóa hồ sơ người bệnh (kèm lý do).</summary>
    public const string PatientDeactivated = "Patients.Deactivated";
    public const string PatientReactivated = "Patients.Reactivated";
    public const string PatientDeleted = "Patients.Deleted";

    /// <summary>Tra cứu nguồn thông tin người bệnh bên ngoài (CSDL bệnh viện) theo mã người bệnh hoặc CCCD.</summary>
    public const string PatientSourceLookedUp = "Patients.SourceLookedUp";

    /// <summary>
    /// Hồ sơ chưa có mã y tế được điền mã người bệnh trên HIS của lượt tiếp nhận đã gắn vào phiếu (quyết định 127), lúc hoàn tất phiếu
    /// hoặc lúc mở trang xuất PDF; chi tiết ghi mã, số tiếp nhận và lúc điền.
    /// </summary>
    public const string PatientCodeFilledFromHis = "Patients.CodeFilledFromHis";
    public const string ConsentFormViewed = "ConsentForms.Viewed";

    /// <summary>Mở khung chép thông tin của một phiếu ở danh sách phiếu (quyết định 197); chỉ ghi lần mở, không ghi ô nào được chép.</summary>
    public const string ConsentFormCopyOpened = "ConsentForms.CopyOpened";

    /// <summary>Phiếu mới được điền sẵn theo phiếu lần trước (quyết định 27); chi tiết ghi số phiếu nguồn.</summary>
    public const string ConsentFormInherited = "ConsentForms.Inherited";
    public const string ConsentFormPdfViewed = "ConsentForms.PdfViewed";
    public const string ConsentFormSigningStarted = "ConsentForms.SigningStarted";

    /// <summary>Nhân viên tạo mã QR để người bệnh ký trên điện thoại riêng (quyết định 32).</summary>
    public const string ConsentFormRemoteSigningCreated = "ConsentForms.RemoteSigningCreated";

    /// <summary>Người bệnh mở mã trên điện thoại riêng (đã nhập đúng ngày sinh); nhật ký giữ địa chỉ IP và trình duyệt của máy.</summary>
    public const string ConsentFormRemoteSigningOpened = "ConsentForms.RemoteSigningOpened";

    /// <summary>Nhập sai ngày sinh khi mở mã ký trên điện thoại riêng.</summary>
    public const string ConsentFormRemoteSigningFailed = "ConsentForms.RemoteSigningFailed";

    /// <summary>Mã ký trên điện thoại riêng bị hủy (nhân viên hủy, hoặc nhập sai ngày sinh quá số lần).</summary>
    public const string ConsentFormRemoteSigningCancelled = "ConsentForms.RemoteSigningCancelled";
    public const string ConsentFormPatientSigned = "ConsentForms.PatientSigned";
    public const string ConsentFormStepConfirmed = "ConsentForms.StepConfirmed";
    public const string ConsentFormCompleted = "ConsentForms.Completed";
    public const string ConsentFormRevoked = "ConsentForms.Revoked";

    /// <summary>
    /// PDF phiếu đã ký được tải để xuất ra thư mục theo quy tắc đặt tên (quyết định 113); mỗi phiếu một dòng, chi tiết ghi tên file.
    /// </summary>
    public const string ConsentFormPdfExported = "ConsentForms.PdfExported";
    public const string ConsentFormsExported = "Exports.ConsentForms";

    /// <summary>Kiosk: người bệnh tự nhận diện thành công (ghi cách nhận diện, không ghi mã hay số CCCD).</summary>
    public const string KioskIdentified = "Kiosk.Identified";

    /// <summary>Kiosk: tra cứu không khớp (mã/CCCD và ngày sinh) hoặc không có hồ sơ.</summary>
    public const string KioskLookupFailed = "Kiosk.LookupFailed";

    /// <summary>Kiosk: tra cứu bị tạm khóa do sai nhiều lần.</summary>
    public const string KioskLookupLocked = "Kiosk.LookupLocked";

    /// <summary>Kiosk: người bệnh nộp và ký bộ phiếu.</summary>
    public const string KioskSubmitted = "Kiosk.Submitted";

    /// <summary>Quản trị bật chế độ bảo trì (quyết định 53); chi tiết ghi lý do và giờ dự kiến xong.</summary>
    public const string MaintenanceEnabled = "Maintenance.Enabled";

    /// <summary>Quản trị sửa lý do hoặc giờ dự kiến xong khi đang bảo trì.</summary>
    public const string MaintenanceUpdated = "Maintenance.Updated";

    /// <summary>Quản trị tắt chế độ bảo trì; chi tiết ghi thời điểm đã bật.</summary>
    public const string MaintenanceDisabled = "Maintenance.Disabled";

    /// <summary>
    /// Quản trị lưu cấu hình truy cập theo mạng (quyết định 80): chi tiết ghi bật/tắt và các dải trước, sau khi lưu, địa chỉ máy đã lưu.
    /// </summary>
    public const string NetworkAccessUpdated = "Settings.NetworkAccessUpdated";

    /// <summary>
    /// Yêu cầu dùng từ ngoài mạng bệnh viện (quyết định 92): gửi (chi tiết ghi địa chỉ máy), gửi không thành vì sai tên hoặc mật khẩu,
    /// duyệt (thời hạn), không duyệt, thu hồi.
    /// </summary>
    public const string RemoteAccessRequested = "RemoteAccess.Requested";
    public const string RemoteAccessRequestFailed = "RemoteAccess.RequestFailed";
    public const string RemoteAccessApproved = "RemoteAccess.Approved";
    public const string RemoteAccessRejected = "RemoteAccess.Rejected";
    public const string RemoteAccessRevoked = "RemoteAccess.Revoked";

    /// <summary>Sửa thông số vận hành kết quả nguy cấp (quyết định 60); chi tiết ghi từng thông số: giá trị cũ, giá trị mới.</summary>
    public const string CriticalSettingsUpdated = "CriticalResults.SettingsUpdated";

    /// <summary>Tải sổ kết quả nguy cấp (PDF); chi tiết ghi mẫu sổ, khoa, tháng (sổ có thông tin người bệnh).</summary>
    public const string CriticalLogbookPrinted = "CriticalResults.LogbookPrinted";

    /// <summary>Sửa tham số phân hệ thiết bị CNTT (quyết định 70); chi tiết ghi từng tham số: giá trị cũ, giá trị mới.</summary>
    public const string EquipmentSettingsUpdated = "Equipment.SettingsUpdated";

    /// <summary>
    /// Xem chi tiết phiếu đăng ký người bệnh của đơn vị gửi mẫu (quyết định 118): phiếu có đủ số căn cước, số thẻ BHYT, số điện thoại.
    /// </summary>
    public const string SampleRegistrationViewed = "SampleRegistrations.Viewed";

    /// <summary>In PDF phiếu đăng ký gửi mẫu (một phiếu, hoặc các phiếu khớp bộ lọc); chi tiết ghi số phiếu hoặc bộ lọc và số phiếu.</summary>
    public const string SampleRegistrationsPrinted = "SampleRegistrations.Printed";

    /// <summary>
    /// Xuất danh sách phiếu đăng ký gửi mẫu (Excel, hoặc PDF từ quyết định 119); chi tiết ghi bộ lọc (đơn vị, ngày, trạng thái), số dòng
    /// và dạng file.
    /// </summary>
    public const string SampleRegistrationsExported = "SampleRegistrations.Exported";

    /// <summary>Bệnh viện ghi nhận mẫu theo phiếu đăng ký (quyết định 119); chi tiết ghi số phiếu.</summary>
    public const string SampleRegistrationReceived = "SampleRegistrations.Received";

    /// <summary>Hủy nhận mẫu ghi nhầm (quyết định 119); chi tiết ghi số phiếu, lý do, người và giờ đã nhận.</summary>
    public const string SampleRegistrationReceiptUndone = "SampleRegistrations.ReceiptUndone";

    /// <summary>Sửa tham số gửi mẫu cận lâm sàng (quyết định 119); chi tiết ghi tham số: giá trị cũ, giá trị mới.</summary>
    public const string SampleSettingsUpdated = "SampleRegistrations.SettingsUpdated";

    /// <summary>
    /// Xem chi tiết phiếu sàng lọc và nhận định ban đầu ngoại trú (quyết định 137): phiếu có thông tin sức khỏe của người bệnh.
    /// </summary>
    public const string OutpatientAssessmentViewed = "OutpatientAssessments.Viewed";

    /// <summary>Lập phiếu nhận định; chi tiết ghi số phiếu, loại phiếu (điều dưỡng, bác sĩ), số tiếp nhận hoặc lý do chưa gắn, phiếu lần trước đã kế thừa.</summary>
    public const string OutpatientAssessmentCreated = "OutpatientAssessments.Created";

    /// <summary>Điều dưỡng, bác sĩ ký hoàn tất phiếu nhận định của mình; chi tiết ghi số phiếu và nguồn chữ ký (chữ ký mẫu hay ký tay).</summary>
    public const string OutpatientAssessmentCompleted = "OutpatientAssessments.Completed";

    /// <summary>Mở lại phiếu nhận định đã hoàn tất; chi tiết ghi số phiếu, lý do, người và giờ đã ký.</summary>
    public const string OutpatientAssessmentReopened = "OutpatientAssessments.Reopened";

    /// <summary>Xóa phiếu nhận định còn nháp (lập nhầm); chi tiết ghi số phiếu, số tiếp nhận.</summary>
    public const string OutpatientAssessmentDeleted = "OutpatientAssessments.Deleted";

    /// <summary>In PDF phiếu nhận định; chi tiết ghi số phiếu.</summary>
    public const string OutpatientAssessmentPrinted = "OutpatientAssessments.Printed";

    /// <summary>Tải PDF phiếu nhận định để xuất ra thư mục (quyết định 142); chi tiết ghi số phiếu, tên file.</summary>
    public const string OutpatientAssessmentPdfExported = "OutpatientAssessments.PdfExported";

    /// <summary>Đề xuất thời gian ký (quyết định 176); chi tiết ghi số phiếu, phần ký, giờ đề xuất, lý do.</summary>
    public const string SigningTimeRequested = "SigningTimes.Requested";

    /// <summary>Trưởng khoa hoặc Phòng KHTH duyệt thời gian ký; chi tiết ghi số phiếu, bước duyệt, giờ đề xuất.</summary>
    public const string SigningTimeApproved = "SigningTimes.Approved";

    /// <summary>Không duyệt thời gian ký; chi tiết ghi số phiếu, bước duyệt, giờ đề xuất, lý do.</summary>
    public const string SigningTimeRejected = "SigningTimes.Rejected";

    /// <summary>Đóng đề xuất thời gian ký: người đề xuất rút, hoặc phiếu đã thay đổi.</summary>
    public const string SigningTimeClosed = "SigningTimes.Closed";

    /// <summary>Người ký đã được cảnh báo sai thứ tự thời gian, xác nhận chịu trách nhiệm rồi ký (quyết định 186).</summary>
    public const string SigningOrderAccepted = "SigningTimes.OrderAccepted";

    /// <summary>PDF của phiếu đã được ghi vào bệnh án trên HIS (quyết định 196); chi tiết ghi số phiếu, mã đối chiếu, HIS nào, nơi lưu.</summary>
    public const string EmrFormSent = "Emr.FormSent";

    /// <summary>Có người quyết định không gửi phiếu lên HIS (quyết định 206); chi tiết ghi số phiếu, lý do.</summary>
    public const string EmrFormSkipped = "Emr.FormSkipped";

    /// <summary>Có người ghi nhận đã gỡ trên HIS bản của phiếu đã thu hồi hoặc mở lại (quyết định 206); chi tiết ghi số phiếu, mã đối chiếu.</summary>
    public const string EmrCopyRemoved = "Emr.CopyRemoved";

    /// <summary>Mở lại đúng bản PDF đã gửi lên HIS để đối chiếu; chi tiết ghi số phiếu, mã đối chiếu.</summary>
    public const string EmrPdfViewed = "Emr.PdfViewed";

    /// <summary>HIS từ chối tài khoản khi nhân viên liên kết (sai tài khoản hoặc mật khẩu); không ghi tên đăng nhập HIS.</summary>
    public const string HisAccountLinkRejected = "Emr.AccountLinkRejected";
}
