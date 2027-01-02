namespace Consent.Domain.Authorization;

/// <summary>Mã quyền (permission) dùng trong toàn hệ thống. Quyền được gán cho vai trò.</summary>
public static class Permissions
{
    public const string UsersRead = "users.read";
    public const string UsersManage = "users.manage";
    public const string RolesManage = "roles.manage";
    public const string DepartmentsManage = "departments.manage";
    public const string AuditRead = "audit.read";
    public const string SettingsManage = "settings.manage";

    public const string PatientsRead = "patients.read";
    public const string PatientsManage = "patients.manage";

    /// <summary>Ngưng sử dụng, mở lại và xóa hồ sơ người bệnh (quyết định 164).</summary>
    public const string PatientsDeactivate = "patients.deactivate";

    public const string TemplatesRead = "templates.read";
    public const string TemplatesManage = "templates.manage";

    public const string ConsentsRead = "consents.read";
    public const string ConsentsCreate = "consents.create";
    public const string ConsentsSign = "consents.sign";
    public const string ConsentsRevoke = "consents.revoke";

    /// <summary>
    /// Dùng màn hình kiosk cho người bệnh tự làm phiếu (quyết định 24): chỉ nhận diện người bệnh, lập và ký bộ phiếu của
    /// chính người đó; không xem được danh sách hay phiếu khác.
    /// </summary>
    public const string KioskUse = "kiosk.use";

    public const string ReportsRead = "reports.read";
    public const string ExportsRun = "exports.run";
    public const string ExportsSensitive = "exports.sensitive";

    /// <summary>
    /// Lập, sửa và gửi báo cáo điều dưỡng hằng ngày của khoa mình (quyết định 31); có thêm
    /// <see cref="ScopeAllDepartments"/> thì lập được cho mọi khoa.
    /// </summary>
    public const string NursingReportsSubmit = "nursingreports.submit";

    /// <summary>Xem báo cáo điều dưỡng của mọi khoa và bảng tổng hợp hằng ngày, in PDF, xuất Excel.</summary>
    public const string NursingReportsRead = "nursingreports.read";

    /// <summary>Phòng Điều dưỡng: mở lại báo cáo đã gửi, cài khoa báo cáo và số giường, lấy hoặc nhập số liệu HIS.</summary>
    public const string NursingReportsManage = "nursingreports.manage";

    /// <summary>
    /// Điều dưỡng: lập, sửa, ký hoàn tất, mở lại phiếu sàng lọc và nhận định ban đầu ngoại trú của khoa mình (quyết định 137).
    /// </summary>
    public const string AssessmentsRecord = "assessments.record";

    /// <summary>
    /// Bác sĩ: lập, sửa, ký hoàn tất, mở lại phiếu sàng lọc và nhận định ban đầu ngoại trú dành cho bác sĩ của khoa mình (quyết định 165).
    /// </summary>
    public const string AssessmentsRecordDoctor = "assessments.record_doctor";

    /// <summary>Xem, in phiếu sàng lọc và nhận định ban đầu ngoại trú của khoa mình (toàn viện khi có <see cref="ScopeAllDepartments"/>).</summary>
    public const string AssessmentsRead = "assessments.read";

    /// <summary>
    /// Đẩy PDF phiếu đã ký lên HIS (quyết định 196), trong các phiếu mình xem được; bệnh viện cấp cho vai trò cần dùng, mặc định chỉ ADMIN.
    /// </summary>
    public const string EmrSend = "emr.send";

    /// <summary>Đề xuất thời gian ký trên phiếu đang chờ mình ký (quyết định 176); bệnh viện cấp cho vai trò cần dùng, mặc định chỉ ADMIN.</summary>
    public const string SigningTimePropose = "signingtime.propose";

    /// <summary>Trưởng khoa: duyệt bước một thời gian ký do nhân viên đề xuất trên phiếu của khoa/phòng mình (quyết định 176).</summary>
    public const string SigningTimeApproveDepartment = "signingtime.approve_department";

    /// <summary>Phòng KHTH: duyệt bước hai thời gian ký trên phiếu của mọi khoa/phòng (quyết định 176).</summary>
    public const string SigningTimeApprovePlanning = "signingtime.approve_planning";

    /// <summary>Xem dữ liệu của mọi khoa (không giới hạn theo khoa của người dùng).</summary>
    public const string ScopeAllDepartments = "scope.all_departments";

    /// <summary>
    /// Phân công kiểm thử tính năng mới cho từng người, có thời gian; xem, ghi hướng xử lý và xuất báo cáo kiểm thử (quyết định 49).
    /// Người được phân công tự xem và báo cáo việc của mình, không cần quyền này.
    /// </summary>
    public const string TestingManage = "testing.manage";

    /// <summary>
    /// Bật/tắt chế độ bảo trì (quyết định 53) và vẫn đăng nhập, thao tác được khi đang bảo trì để điều chỉnh cấu hình, mẫu phiếu,
    /// dữ liệu. Người không có quyền này (kể cả kiosk, người bệnh ký qua mã QR) không đăng nhập, không thao tác được khi đang bảo trì.
    /// </summary>
    public const string SystemMaintenance = "system.maintenance";

    /// <summary>Soạn, đăng, dừng thông báo hiện cho toàn hệ thống (quyết định 144). Đọc thông báo thì không cần quyền.</summary>
    public const string AnnouncementsManage = "announcements.manage";

    /// <summary>Xem danh sách tài khoản HIS và quyền của từng tài khoản trên HIS (quyết định 149); chỉ đọc, có ghi nhật ký.</summary>
    public const string HisAccountsRead = "his_accounts.read";

    /// <summary>
    /// Dùng phần mềm từ ngoài mạng của bệnh viện (quyết định 80): khi quản trị bật giới hạn truy cập theo mạng, tài khoản không có quyền
    /// này chỉ đăng nhập, thao tác được trên máy dùng mạng của bệnh viện. Là nơi được dùng, không phải việc được làm: vai trò Quản trị hệ
    /// thống không tự có quyền này (<see cref="PermissionCatalog.AdministratorCodes"/>), ai cần thì gán thêm vai trò có quyền này.
    /// </summary>
    public const string AccessRemote = "access.remote";

    /// <summary>
    /// Khoa lâm sàng ghi kết quả nội kiểm đường huyết tại giường vào sổ của khoa mình, ghi điều chỉnh, gửi sổ tháng (quyết định 57);
    /// có thêm <see cref="ScopeAllDepartments"/> thì ghi được cho mọi khoa.
    /// </summary>
    public const string QcRecord = "qc.record";

    /// <summary>Khoa HSH: xem sổ nội kiểm của mọi khoa, xem xét từng ngày, trả lại ngày hoặc sổ, xác nhận sổ tháng, in PDF.</summary>
    public const string QcReview = "qc.review";

    /// <summary>
    /// Khai báo máy đo đường huyết, lô que thử, lô dung dịch chứng và ngưỡng chấp nhận của khoa mình (quyết định 138); có thêm
    /// <see cref="QcReview"/> (Khoa HSH) hoặc <see cref="ScopeAllDepartments"/> thì của mọi khoa.
    /// </summary>
    public const string QcManage = "qc.manage";

    /// <summary>
    /// Xem dashboard giám sát nội kiểm đường huyết của mọi khoa (quyết định 59), chỉ xem: dành cho lãnh đạo, Phòng Điều dưỡng, QLCL.
    /// Không ghi kết quả, không xem xét, không mở được sổ chi tiết.
    /// </summary>
    public const string QcMonitor = "qc.monitor";

    /// <summary>
    /// Khoa cận lâm sàng (xét nghiệm, vi sinh, giải phẫu bệnh, chẩn đoán hình ảnh) ghi kết quả nguy cấp và lần báo cho khoa điều
    /// trị, hủy hồ sơ báo nhầm của khoa mình (quyết định 60); có thêm <see cref="ScopeAllDepartments"/> thì ghi cho mọi khoa.
    /// </summary>
    public const string CriticalRecord = "critical.record";

    /// <summary>Khoa điều trị: xem kết quả nguy cấp gửi đến khoa mình, xác nhận đã nhận, trả lại lần báo không đúng khoa.</summary>
    public const string CriticalReceive = "critical.receive";

    /// <summary>Bác sĩ khoa điều trị: xác nhận đã nhận và ghi hướng xử trí ban đầu bằng tài khoản của mình (thay chữ ký sổ ST02).</summary>
    public const string CriticalTreat = "critical.treat";

    /// <summary>Màn hình theo dõi tại khoa (TV): chỉ xem kết quả nguy cấp gửi đến khoa mình, không thao tác.</summary>
    public const string CriticalDisplay = "critical.display";

    /// <summary>QLCL, KHTH: xem hồ sơ, sổ, dashboard kết quả nguy cấp của mọi khoa (chỉ xem).</summary>
    public const string CriticalMonitor = "critical.monitor";

    /// <summary>QLCL: quản lý danh mục kết quả nguy cấp và thông số vận hành (thời hạn, cảnh báo, mục tiêu, mã sổ).</summary>
    public const string CriticalManage = "critical.manage";

    /// <summary>
    /// Trang thiết bị (quyết định 70; CNTT và y tế, quyết định 74; HCQT, quyết định 76), nhân viên khoa: xem thiết bị của khoa mình,
    /// báo hỏng, nghiệm thu hoặc trả lại phiếu sửa chữa do mình báo. Có thêm <see cref="ScopeAllDepartments"/> thì xem thiết bị mọi khoa.
    /// </summary>
    public const string EquipmentReport = "equipment.report";

    /// <summary>Trưởng khoa: nghiệm thu, trả lại phiếu sửa chữa của khoa; duyệt điều chuyển tài sản của khoa (bước khoa giao).</summary>
    public const string EquipmentApprove = "equipment.approve";

    /// <summary>
    /// Kỹ thuật viên (CNTT, thiết bị y tế hoặc HCQT): xem mọi thiết bị, xử lý phiếu sửa chữa được giao, làm lệnh bảo trì, quét kiểm
    /// kê, cập nhật cấu hình máy.
    /// </summary>
    public const string EquipmentRepair = "equipment.repair";

    /// <summary>
    /// Phòng quản lý thiết bị (Phòng CNTT, Phòng Vật tư – Thiết bị y tế, Phòng Hành chính quản trị): quản lý tài sản, loại thiết bị,
    /// tham số; tiếp nhận và giao phiếu sửa chữa; kế hoạch bảo trì; đợt kiểm kê; duyệt điều chuyển bước phòng quản lý; lập và hoàn tất
    /// thanh lý.
    /// </summary>
    public const string EquipmentManage = "equipment.manage";

    /// <summary>Lãnh đạo: duyệt điều chuyển giá trị lớn, phê duyệt thanh lý; xem thiết bị và dashboard toàn viện (chỉ xem).</summary>
    public const string EquipmentDirector = "equipment.director";

    /// <summary>
    /// Phòng Tài chính kế toán (quyết định 91): bộ quy định hao mòn tài sản cố định, loại tài sản, nguyên giá và số dư đầu kỳ, thay đổi
    /// nguyên giá; tính, chốt, mở chốt hao mòn năm; sổ và báo cáo tài sản cố định. Xem mọi thiết bị (chỉ xem hồ sơ).
    /// </summary>
    public const string EquipmentFinance = "equipment.finance";

    /// <summary>
    /// Nghỉ phép năm (quyết định 78), mọi nhân viên: làm đơn nghỉ phép của mình, rút đơn, trình Giám đốc khi Ban phụ trách khoa/phòng
    /// không đồng ý, xem số phép còn lại, xuất đơn của mình.
    /// </summary>
    public const string LeaveRequest = "leave.request";

    /// <summary>Ban phụ trách khoa/phòng: đồng ý hoặc không đồng ý đơn nghỉ phép của nhân viên các khoa/phòng của mình.</summary>
    public const string LeaveApprove = "leave.approve";

    /// <summary>Phòng Điều dưỡng: ý kiến về đơn nghỉ phép của điều dưỡng trưởng, kỹ thuật viên trưởng (chú thích (*) của mẫu).</summary>
    public const string LeaveNursing = "leave.nursing";

    /// <summary>
    /// Phòng Tổ chức cán bộ: xác nhận đơn (tham mưu với đơn trình Giám đốc), hồ sơ nhân viên, số phép năm, xem và xuất đơn của mọi người,
    /// hủy đơn.
    /// </summary>
    public const string LeaveManage = "leave.manage";

    /// <summary>Giám đốc: duyệt đơn nghỉ phép trình Giám đốc; xem đơn nghỉ phép toàn viện.</summary>
    public const string LeaveDirector = "leave.director";

    /// <summary>
    /// Chấm công (quyết định 81), mọi nhân viên: xem công của mình theo bảng chấm công của khoa, xác nhận công hằng ngày, đề nghị sửa
    /// công.
    /// </summary>
    public const string AttendanceSelf = "attendance.self";

    /// <summary>
    /// Người chấm công của khoa/phòng (trưởng, phó khoa hoặc người được phân công): bảng chấm công của các khoa/phòng của mình (ghi ô,
    /// nhân viên trên bảng), duyệt đề nghị sửa công, theo dõi xác nhận công, gửi Phòng TCCB, xuất Excel của khoa/phòng.
    /// </summary>
    public const string AttendanceDepartment = "attendance.department";

    /// <summary>
    /// Phòng Tổ chức cán bộ: danh mục ký hiệu, ngày lễ, tham số chấm công; xem bảng chấm công mọi khoa, duyệt (khóa) hoặc trả lại; xuất
    /// bảng chấm công toàn viện.
    /// </summary>
    public const string AttendanceManage = "attendance.manage";

    /// <summary>
    /// Màn hình điểm danh đặt tại khoa/phòng (quyết định 81b): chỉ hiện mã QR điểm danh của khoa/phòng chính của tài khoản, đổi mỗi 30
    /// giây; không xem, không sửa dữ liệu nào khác.
    /// </summary>
    public const string AttendanceStation = "attendance.station";

    /// <summary>
    /// Ban Giám đốc (quyết định 89): xem dashboard chấm công toàn viện và từng khoa/phòng (đã vào, đi trễ, về sớm, chưa điểm danh, vắng
    /// có lý do, nhật ký điểm danh, xu hướng 7 ngày); không ghi, không duyệt gì.
    /// </summary>
    public const string AttendanceOverview = "attendance.overview";

    /// <summary>
    /// Lập lịch trực (quyết định 81c): trưởng khoa hoặc người được giao lập lịch trực tháng của các khoa/phòng của mình (người trên lịch,
    /// ký hiệu trực, nghỉ bù), gửi Phòng KHTH duyệt, in lịch của khoa.
    /// </summary>
    public const string DutyPlan = "duty.plan";

    /// <summary>
    /// Phòng Kế hoạch tổng hợp (quyết định 81c): xem lịch trực mọi khoa/phòng, duyệt hoặc trả lại kèm lý do, lập và duyệt lịch trực toàn
    /// viện (trực lãnh đạo…), duyệt đề nghị đổi trực, in lịch trực toàn viện trình Giám đốc ký.
    /// </summary>
    public const string DutyApprove = "duty.approve";

    /// <summary>
    /// Trưởng khoa (quyết định 81d): duyệt hoặc không duyệt đề nghị làm thêm giờ của nhân viên các khoa/phòng của mình (không duyệt của
    /// chính mình; làm thêm giờ của người có quyền này trong khoa/phòng do Ban Giám đốc duyệt).
    /// </summary>
    public const string OvertimeApprove = "overtime.approve";

    /// <summary>
    /// Ban Giám đốc (quyết định 81d): duyệt làm thêm giờ của Trưởng khoa (người có quyền <see cref="OvertimeApprove"/> của khoa/phòng đó)
    /// và của khoa/phòng chưa có tài khoản Trưởng khoa; xem làm thêm giờ, bảng tổng hợp mọi khoa/phòng.
    /// </summary>
    public const string OvertimeDirector = "overtime.director";

    /// <summary>
    /// Phòng họp (quyết định 85), mọi nhân viên: tạo cuộc họp, đặt phòng họp (Phòng HCQT duyệt), mời dự họp, trả lời lời mời, đề nghị cử
    /// người thay, đăng ký họp mở, xem lịch phòng họp. Người tổ chức, chủ trì, thư ký của cuộc họp có thêm quyền trên cuộc họp đó.
    /// </summary>
    public const string MeetingsUse = "meetings.use";

    /// <summary>
    /// Phòng Hành chính quản trị: danh mục phòng họp, duyệt hoặc không duyệt đặt phòng, thu hồi phòng đã duyệt, nhóm mời dự họp đặt sẵn.
    /// </summary>
    public const string MeetingsManage = "meetings.manage";

    /// <summary>
    /// Màn hình đặt tại phòng họp (quyết định 85b): chỉ hiện lịch trong ngày của phòng họp được gán cho tài khoản và mã QR điểm danh (đổi
    /// mỗi 30 giây) của cuộc họp đang mở điểm danh tại phòng; không xem, không sửa dữ liệu nào khác.
    /// </summary>
    public const string MeetingsScreen = "meetings.screen";

    /// <summary>
    /// Trình ký văn bản (quyết định 93), mọi nhân viên: nhận việc soạn được giao, tự lập hồ sơ trình ký, đính kèm bản thảo, chọn người ký
    /// và trình; ký duyệt (Đồng ý, Trả lại) hồ sơ được trình tới mình, đính kèm bản đã ký. Chỉ thấy hồ sơ có tên mình.
    /// </summary>
    public const string DocumentsUse = "documents.use";

    /// <summary>Lãnh đạo, trưởng khoa/phòng: giao nhân viên soạn văn bản (có hạn hoàn thành), theo dõi việc đã giao.</summary>
    public const string DocumentsAssign = "documents.assign";

    /// <summary>Văn thư: ghi số, ngày văn bản, đính kèm bản đã đóng dấu, ban hành hồ sơ đã ký duyệt; xem mọi hồ sơ, sổ văn bản đã ban hành.</summary>
    public const string DocumentsIssue = "documents.issue";

    /// <summary>Theo dõi trình ký toàn viện: xem mọi hồ sơ trình ký và nhật ký, không thao tác.</summary>
    public const string DocumentsMonitor = "documents.monitor";

    /// <summary>
    /// Đơn vị gửi mẫu cận lâm sàng (quyết định 118): tài khoản của nhân viên đơn vị (gắn với một đơn vị gửi mẫu) lập, sửa, hủy phiếu
    /// đăng ký thông tin người bệnh của đơn vị mình, in phiếu, xuất danh sách của đơn vị. Chỉ vai trò Đơn vị gửi mẫu CLS có quyền này;
    /// tài khoản có quyền này là người ngoài bệnh viện, không phải nhân viên (<see cref="PermissionCatalog.NonStaffCodes"/>).
    /// </summary>
    public const string SamplesRegister = "samples.register";

    /// <summary>Bệnh viện: xem, in phiếu đăng ký người bệnh gửi mẫu của mọi đơn vị, xuất danh sách theo đơn vị.</summary>
    public const string SamplesRead = "samples.read";

    /// <summary>
    /// Bệnh viện: danh mục đơn vị gửi mẫu (thêm, sửa, ngưng dùng); thu hồi phiếu đăng ký lập nhầm của mọi đơn vị; hủy nhận mẫu ghi nhầm;
    /// đặt hạn nhận mẫu (quyết định 119).
    /// </summary>
    public const string SamplesManage = "samples.manage";

    /// <summary>
    /// Bệnh viện: ghi nhận mẫu theo phiếu đăng ký của đơn vị gửi mẫu (quyết định 119); xem, in phiếu, xuất danh sách của mọi đơn vị để
    /// đối chiếu khi nhận mẫu.
    /// </summary>
    public const string SamplesReceive = "samples.receive";
}

/// <summary>Mô tả một quyền để hiển thị trên ma trận phân quyền.</summary>
public sealed record PermissionDefinition(string Code, string Name, string Group);

/// <summary>Danh mục quyền đầy đủ, kèm tên tiếng Việt và nhóm.</summary>
public static class PermissionCatalog
{
    private const string SystemGroup = "Hệ thống";
    private const string PatientGroup = "Người bệnh";
    private const string TemplateGroup = "Mẫu phiếu";
    private const string ConsentGroup = "Phiếu đăng ký khám, cam kết nhập viện";
    private const string ReportGroup = "Báo cáo và xuất dữ liệu";
    private const string NursingGroup = "Báo cáo điều dưỡng";
    private const string AssessmentGroup = "Phiếu nhận định ban đầu ngoại trú";
    private const string SigningTimeGroup = "Thời gian ký";
    private const string EmrGroup = "Đẩy PDF lên HIS";
    private const string ScopeGroup = "Phạm vi dữ liệu";
    private const string TestingGroup = "Kiểm thử";
    private const string QcGroup = "Nội kiểm đường huyết";
    private const string CriticalGroup = "Kết quả nguy cấp";
    private const string EquipmentGroup = "Trang thiết bị";
    private const string LeaveGroup = "Nghỉ phép";
    private const string AttendanceGroup = "Chấm công";
    private const string MeetingGroup = "Phòng họp";
    private const string DocumentGroup = "Trình ký văn bản";
    private const string SampleGroup = "Gửi mẫu cận lâm sàng";

    public static IReadOnlyList<PermissionDefinition> All { get; } =
    [
        new(Permissions.UsersRead, "Xem người dùng", SystemGroup),
        new(Permissions.UsersManage, "Quản lý người dùng", SystemGroup),
        new(Permissions.RolesManage, "Quản lý vai trò và phân quyền", SystemGroup),
        new(Permissions.DepartmentsManage, "Quản lý khoa/phòng", SystemGroup),
        new(Permissions.AuditRead, "Xem nhật ký hệ thống", SystemGroup),
        new(Permissions.SettingsManage, "Cấu hình hệ thống", SystemGroup),
        new(Permissions.SystemMaintenance, "Bảo trì hệ thống: bật/tắt, vào hệ thống khi đang bảo trì", SystemGroup),
        new(Permissions.AnnouncementsManage, "Soạn, đăng thông báo hiện cho toàn hệ thống", SystemGroup),
        new(Permissions.HisAccountsRead, "Kiểm soát tài khoản HIS: xem tài khoản và quyền trên HIS", SystemGroup),
        new(Permissions.AccessRemote, "Dùng phần mềm từ ngoài mạng bệnh viện (khi đang giới hạn truy cập theo mạng)", SystemGroup),
        new(Permissions.PatientsRead, "Xem người bệnh", PatientGroup),
        new(Permissions.PatientsManage, "Thêm/sửa người bệnh", PatientGroup),
        new(Permissions.PatientsDeactivate, "Ngưng sử dụng, mở lại, xóa hồ sơ người bệnh", PatientGroup),
        new(Permissions.TemplatesRead, "Xem mẫu phiếu", TemplateGroup),
        new(Permissions.TemplatesManage, "Quản lý mẫu phiếu", TemplateGroup),
        new(Permissions.ConsentsRead, "Xem phiếu", ConsentGroup),
        new(Permissions.ConsentsCreate, "Lập phiếu", ConsentGroup),
        new(Permissions.ConsentsSign, "Ký phiếu phía bệnh viện", ConsentGroup),
        new(Permissions.ConsentsRevoke, "Thu hồi phiếu", ConsentGroup),
        new(Permissions.KioskUse, "Dùng kiosk người bệnh tự làm phiếu", ConsentGroup),
        new(Permissions.ReportsRead, "Xem báo cáo thống kê", ReportGroup),
        new(Permissions.ExportsRun, "Xuất dữ liệu", ReportGroup),
        new(Permissions.ExportsSensitive, "Xuất dữ liệu nhạy cảm (CCCD đầy đủ)", ReportGroup),
        new(Permissions.NursingReportsSubmit, "Lập và gửi báo cáo điều dưỡng của khoa", NursingGroup),
        new(Permissions.NursingReportsRead, "Xem báo cáo điều dưỡng mọi khoa và bảng tổng hợp", NursingGroup),
        new(Permissions.NursingReportsManage, "Phòng Điều dưỡng: mở lại báo cáo, cài khoa báo cáo, số liệu HIS", NursingGroup),
        new(Permissions.AssessmentsRecord, "Điều dưỡng: lập, sửa, ký hoàn tất, mở lại phiếu nhận định ban đầu ngoại trú", AssessmentGroup),
        new(Permissions.AssessmentsRecordDoctor, "Bác sĩ: lập, sửa, ký hoàn tất, mở lại phiếu nhận định ban đầu ngoại trú dành cho bác sĩ", AssessmentGroup),
        new(Permissions.AssessmentsRead, "Xem, in phiếu nhận định ban đầu ngoại trú", AssessmentGroup),
        new(Permissions.EmrSend, "Đẩy PDF phiếu đã ký lên HIS (phiếu trong phạm vi mình xem được)", EmrGroup),
        new(Permissions.SigningTimePropose, "Đề xuất thời gian ký trên phiếu đang chờ mình ký", SigningTimeGroup),
        new(Permissions.SigningTimeApproveDepartment, "Trưởng khoa: duyệt thời gian ký trên phiếu của khoa/phòng mình", SigningTimeGroup),
        new(Permissions.SigningTimeApprovePlanning, "Phòng KHTH: duyệt thời gian ký trên phiếu của mọi khoa/phòng", SigningTimeGroup),
        new(Permissions.ScopeAllDepartments, "Xem dữ liệu toàn viện", ScopeGroup),
        new(Permissions.TestingManage, "Phân công kiểm thử, xem và xử lý báo cáo kiểm thử", TestingGroup),
        new(Permissions.QcRecord, "Ghi kết quả nội kiểm đường huyết của khoa, gửi sổ tháng", QcGroup),
        new(Permissions.QcReview, "Khoa HSH: xem xét kết quả nội kiểm các khoa, xác nhận sổ tháng", QcGroup),
        new(Permissions.QcManage, "Khai báo máy đo, lô que thử, lô dung dịch chứng của khoa mình (Khoa HSH: mọi khoa)", QcGroup),
        new(Permissions.QcMonitor, "Xem dashboard nội kiểm đường huyết mọi khoa (chỉ xem)", QcGroup),
        new(Permissions.CriticalRecord, "Khoa cận lâm sàng: ghi kết quả nguy cấp và lần báo của khoa, hủy hồ sơ báo nhầm", CriticalGroup),
        new(Permissions.CriticalReceive, "Khoa điều trị: xem kết quả nguy cấp gửi đến khoa, xác nhận đã nhận", CriticalGroup),
        new(Permissions.CriticalTreat, "Bác sĩ: ghi hướng xử trí kết quả nguy cấp gửi đến khoa", CriticalGroup),
        new(Permissions.CriticalDisplay, "Màn hình theo dõi kết quả nguy cấp tại khoa (chỉ xem)", CriticalGroup),
        new(Permissions.CriticalMonitor, "Xem hồ sơ, sổ, dashboard kết quả nguy cấp mọi khoa (chỉ xem)", CriticalGroup),
        new(Permissions.CriticalManage, "QLCL: danh mục và thông số vận hành kết quả nguy cấp", CriticalGroup),
        new(Permissions.EquipmentReport, "Khoa: xem thiết bị của khoa, báo hỏng, nghiệm thu phiếu sửa chữa do mình báo", EquipmentGroup),
        new(Permissions.EquipmentApprove, "Trưởng khoa: nghiệm thu phiếu sửa chữa của khoa, duyệt điều chuyển tài sản của khoa", EquipmentGroup),
        new(Permissions.EquipmentRepair, "Kỹ thuật viên (CNTT, thiết bị y tế, HCQT): xử lý phiếu sửa chữa, lệnh bảo trì, kiểm kê, cấu hình máy", EquipmentGroup),
        new(Permissions.EquipmentManage, "Phòng quản lý thiết bị (CNTT, VT-TBYT, HCQT): quản lý tài sản, danh mục, tham số; giao phiếu; bảo trì; kiểm kê; điều chuyển; thanh lý", EquipmentGroup),
        new(Permissions.EquipmentDirector, "Lãnh đạo: duyệt điều chuyển giá trị lớn, phê duyệt thanh lý; xem toàn viện", EquipmentGroup),
        new(Permissions.EquipmentFinance, "Phòng TCKT: bộ quy định hao mòn, nguyên giá, số dư đầu kỳ; tính, chốt hao mòn năm; sổ tài sản cố định", EquipmentGroup),
        new(Permissions.LeaveRequest, "Làm đơn nghỉ phép năm của mình", LeaveGroup),
        new(Permissions.LeaveApprove, "Ban phụ trách khoa/phòng: duyệt đơn nghỉ phép của khoa/phòng", LeaveGroup),
        new(Permissions.LeaveNursing, "Phòng Điều dưỡng: ý kiến về đơn nghỉ phép của điều dưỡng trưởng, KTV trưởng", LeaveGroup),
        new(Permissions.LeaveManage, "Phòng TCCB: xác nhận đơn, hồ sơ nhân viên, số phép năm, xem và xuất đơn mọi người", LeaveGroup),
        new(Permissions.LeaveDirector, "Giám đốc: duyệt đơn nghỉ phép trình Giám đốc, xem đơn toàn viện", LeaveGroup),
        new(Permissions.AttendanceSelf, "Xem công của mình, xác nhận công hằng ngày, đề nghị sửa công", AttendanceGroup),
        new(Permissions.AttendanceDepartment, "Người chấm công khoa/phòng: bảng chấm công của khoa/phòng, duyệt đề nghị sửa công, gửi Phòng TCCB", AttendanceGroup),
        new(Permissions.AttendanceManage, "Phòng TCCB: danh mục ký hiệu, ngày lễ, tham số chấm công; duyệt, trả lại bảng chấm công mọi khoa, xuất toàn viện", AttendanceGroup),
        new(Permissions.AttendanceStation, "Màn hình điểm danh tại khoa/phòng: chỉ hiện mã QR điểm danh", AttendanceGroup),
        new(Permissions.AttendanceOverview, "Ban Giám đốc: xem dashboard chấm công toàn viện và từng khoa/phòng", AttendanceGroup),
        new(Permissions.DutyPlan, "Lập lịch trực của khoa/phòng, gửi Phòng KHTH duyệt", AttendanceGroup),
        new(Permissions.DutyApprove, "Phòng KHTH: duyệt, trả lại lịch trực mọi khoa; lập lịch trực toàn viện; duyệt đổi trực", AttendanceGroup),
        new(Permissions.OvertimeApprove, "Trưởng khoa: duyệt đề nghị làm thêm giờ của nhân viên khoa/phòng (làm thêm giờ của Trưởng khoa do Ban Giám đốc duyệt)", AttendanceGroup),
        new(Permissions.OvertimeDirector, "Ban Giám đốc: duyệt làm thêm giờ của Trưởng khoa, khoa/phòng chưa có Trưởng khoa; xem làm thêm giờ mọi khoa/phòng", AttendanceGroup),
        new(Permissions.MeetingsUse, "Tạo cuộc họp, đặt phòng họp, mời dự họp, trả lời lời mời, đăng ký họp mở, xem lịch phòng họp", MeetingGroup),
        new(Permissions.MeetingsManage, "Phòng HCQT: danh mục phòng họp, duyệt đặt phòng, thu hồi phòng, nhóm mời dự họp", MeetingGroup),
        new(Permissions.MeetingsScreen, "Màn hình phòng họp: chỉ hiện mã QR điểm danh của cuộc họp đang diễn ra tại phòng", MeetingGroup),
        new(Permissions.DocumentsUse, "Soạn văn bản được giao, lập hồ sơ trình ký, chọn người ký; ký duyệt hồ sơ trình tới mình, đính kèm bản đã ký", DocumentGroup),
        new(Permissions.DocumentsAssign, "Lãnh đạo, trưởng khoa/phòng: giao nhân viên soạn văn bản, theo dõi việc đã giao", DocumentGroup),
        new(Permissions.DocumentsIssue, "Văn thư: ghi số, ngày văn bản, đính kèm bản đóng dấu, ban hành; xem mọi hồ sơ, sổ văn bản đã ban hành", DocumentGroup),
        new(Permissions.DocumentsMonitor, "Theo dõi trình ký toàn viện: xem mọi hồ sơ và nhật ký trình ký, không thao tác", DocumentGroup),
        new(Permissions.SamplesRegister, "Đơn vị gửi mẫu (người ngoài bệnh viện): lập, sửa, thu hồi phiếu đăng ký người bệnh của đơn vị mình, in phiếu, xuất danh sách của đơn vị", SampleGroup),
        new(Permissions.SamplesRead, "Xem, in phiếu đăng ký người bệnh gửi mẫu của mọi đơn vị, xuất danh sách theo đơn vị", SampleGroup),
        new(Permissions.SamplesReceive, "Nhận mẫu: ghi nhận mẫu theo phiếu đăng ký; xem, in phiếu, xuất danh sách của mọi đơn vị", SampleGroup),
        new(Permissions.SamplesManage, "Danh mục đơn vị gửi mẫu; thu hồi phiếu đăng ký của mọi đơn vị; hủy nhận mẫu ghi nhầm; đặt hạn nhận mẫu", SampleGroup),
    ];

    private static readonly HashSet<string> Codes = new(All.Select(p => p.Code), StringComparer.Ordinal);

    /// <summary>
    /// Không thuộc "toàn quyền" của vai trò Quản trị hệ thống: quyền về nơi được dùng phần mềm, không phải việc được làm (quyết định
    /// 80), để tài khoản quản trị cũng chỉ dùng được trong bệnh viện trừ khi được gán thêm; quyền của tài khoản đơn vị gửi mẫu (quyết
    /// định 118), dành riêng cho người ngoài bệnh viện thuộc một đơn vị gửi mẫu.
    /// </summary>
    private static readonly HashSet<string> NotGrantedToAdministrator =
        new([Permissions.AccessRemote, Permissions.SamplesRegister], StringComparer.Ordinal);

    private static readonly HashSet<string> AdministratorSet =
        new(Codes.Where(code => !NotGrantedToAdministrator.Contains(code)), StringComparer.Ordinal);

    public static IReadOnlyCollection<string> AllCodes => Codes;

    /// <summary>
    /// Quyền của vai trò Quản trị hệ thống ("toàn quyền"): mọi quyền trừ dùng phần mềm từ ngoài mạng bệnh viện và quyền của tài khoản
    /// đơn vị gửi mẫu.
    /// </summary>
    public static IReadOnlyCollection<string> AdministratorCodes => AdministratorSet;

    /// <summary>
    /// Quyền của tài khoản màn hình: kiosk người bệnh, màn hình theo dõi KQNC, màn hình điểm danh, màn hình phòng họp. Tài khoản
    /// <b>chỉ</b> có các quyền này là tài khoản màn hình, không phải nhân viên (không có trên bảng chấm công, lịch trực); tài khoản có
    /// thêm quyền khác là nhân viên, kể cả tài khoản có vai trò Quản trị hệ thống (vai trò này có mọi quyền, gồm cả quyền màn hình).
    /// </summary>
    public static IReadOnlyList<string> ScreenCodes { get; } =
        [Permissions.KioskUse, Permissions.CriticalDisplay, Permissions.AttendanceStation, Permissions.MeetingsScreen];

    /// <summary>
    /// Quyền không làm tài khoản thành nhân viên bệnh viện: quyền màn hình (<see cref="ScreenCodes"/>), quyền của tài khoản đơn vị gửi
    /// mẫu (quyết định 118, người ngoài bệnh viện) và quyền dùng phần mềm từ ngoài mạng bệnh viện (nơi được dùng, không phải việc được
    /// làm). Tài khoản chỉ có các quyền này không có trên bảng chấm công, danh sách mời họp, bảng thu nhập tăng thêm.
    /// </summary>
    public static IReadOnlyList<string> NonStaffCodes { get; } =
        [.. ScreenCodes, Permissions.SamplesRegister, Permissions.AccessRemote];

    public static bool IsDefined(string code) => Codes.Contains(code);

    /// <summary>Nhân viên: có ít nhất một quyền không thuộc <see cref="NonStaffCodes"/>.</summary>
    public static bool IsStaff(IEnumerable<string> codes) => codes.Any(code => !NonStaffCodes.Contains(code));
}
