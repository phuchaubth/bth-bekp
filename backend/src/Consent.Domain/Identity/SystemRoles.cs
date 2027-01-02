using Consent.Domain.Authorization;

namespace Consent.Domain.Identity;

/// <summary>Định nghĩa vai trò mặc định được tạo khi khởi tạo hệ thống.</summary>
public sealed record SystemRoleDefinition(string Code, string Name, string Description, IReadOnlyList<string> Permissions);

public static class SystemRoles
{
    public const string Administrator = "ADMIN";
    public const string TemplateManager = "TEMPLATE_MANAGER";
    public const string Doctor = "DOCTOR";
    public const string Nurse = "NURSE";
    public const string Receptionist = "RECEPTIONIST";
    public const string DepartmentHead = "DEPARTMENT_HEAD";
    public const string Reporter = "REPORTER";
    public const string Auditor = "AUDITOR";

    /// <summary>Phòng Điều dưỡng (quyết định 31): tổng hợp báo cáo điều dưỡng hằng ngày của các khoa.</summary>
    public const string NursingOffice = "NURSING_OFFICE";

    /// <summary>Khoa Huyết học – Sinh hóa (quyết định 57): xem xét kết quả nội kiểm đường huyết của các khoa, khai báo máy đo và lô.</summary>
    public const string LabQualityControl = "LAB_QC";

    /// <summary>Khoa cận lâm sàng (quyết định 60): ghi và báo kết quả nguy cấp của khoa.</summary>
    public const string CriticalLab = "CRITICAL_LAB";

    /// <summary>QLCL (quyết định 60): danh mục, thông số, sổ và dashboard kết quả nguy cấp mọi khoa.</summary>
    public const string CriticalQuality = "CRITICAL_QA";

    /// <summary>Tài khoản của màn hình theo dõi kết quả nguy cấp đặt tại khoa (TV): chỉ xem, không thao tác.</summary>
    public const string CriticalDisplay = "CRITICAL_DISPLAY";

    /// <summary>Phòng CNTT (quyết định 70): quản lý tài sản CNTT, giao và xử lý phiếu sửa chữa, bảo trì, kiểm kê, điều chuyển, thanh lý.</summary>
    public const string ItEquipment = "IT_EQUIPMENT";

    /// <summary>Kỹ thuật viên Phòng CNTT (quyết định 70): xử lý phiếu sửa chữa được giao, lệnh bảo trì, quét kiểm kê.</summary>
    public const string ItTechnician = "IT_TECHNICIAN";

    /// <summary>Lãnh đạo bệnh viện (quyết định 70): duyệt điều chuyển giá trị lớn, phê duyệt thanh lý trang thiết bị.</summary>
    public const string EquipmentDirector = "EQUIPMENT_DIRECTOR";

    /// <summary>
    /// Phòng Vật tư – Thiết bị y tế (quyết định 74): quản lý thiết bị y tế trong cùng phân hệ, cùng quyền với Phòng CNTT (thiết bị);
    /// mỗi phòng lọc danh sách theo nhóm thiết bị của mình.
    /// </summary>
    public const string MedicalEquipment = "MEDICAL_EQUIPMENT";

    /// <summary>Kỹ thuật viên thiết bị y tế (quyết định 74): cùng quyền với kỹ thuật viên CNTT.</summary>
    public const string MedicalTechnician = "MEDICAL_TECHNICIAN";

    /// <summary>
    /// Phòng Hành chính quản trị (quyết định 76): quản lý tài sản, thiết bị nhóm HCQT trong cùng phân hệ, cùng quyền với Phòng CNTT
    /// (thiết bị) và Phòng VT-TBYT; lọc danh sách theo nhóm HCQT.
    /// </summary>
    public const string FacilityEquipment = "FACILITY_EQUIPMENT";

    /// <summary>Nhân viên kỹ thuật Phòng HCQT (quyết định 76): cùng quyền với kỹ thuật viên CNTT.</summary>
    public const string FacilityTechnician = "FACILITY_TECHNICIAN";

    /// <summary>
    /// Phòng Tài chính kế toán (quyết định 91): quản lý bộ quy định hao mòn, nguyên giá, số dư đầu kỳ, tính và chốt hao mòn tài sản cố
    /// định hằng năm, xuất sổ và báo cáo; xem hồ sơ mọi thiết bị.
    /// </summary>
    public const string FinanceAssets = "FINANCE_ASSETS";

    /// <summary>
    /// Phòng Tổ chức cán bộ (quyết định 78): hồ sơ nhân viên, số phép năm; xác nhận đơn nghỉ phép, tham mưu đơn trình Giám đốc; xem, xuất
    /// đơn của mọi người.
    /// </summary>
    public const string LeaveHr = "LEAVE_HR";

    /// <summary>Giám đốc (quyết định 78): duyệt đơn nghỉ phép trình Giám đốc, xem đơn toàn viện.</summary>
    public const string LeaveDirector = "LEAVE_DIRECTOR";

    /// <summary>
    /// Phòng Tổ chức cán bộ (chấm công, quyết định 81): danh mục ký hiệu, ngày lễ, tham số chấm công; duyệt, trả lại bảng chấm công của
    /// các khoa; xuất toàn viện.
    /// </summary>
    public const string AttendanceHr = "ATTENDANCE_HR";

    /// <summary>
    /// Người chấm công của khoa/phòng (quyết định 81): gán cho người được trưởng khoa phân công chấm công (trưởng khoa đã có quyền này).
    /// </summary>
    public const string AttendanceKeeper = "ATTENDANCE_KEEPER";

    /// <summary>
    /// Ban Giám đốc (chấm công, quyết định 89): xem dashboard chấm công toàn viện và từng khoa/phòng. Vai trò mới được tạo khi cập nhật
    /// phần mềm; quản trị gán cho tài khoản Ban Giám đốc.
    /// </summary>
    public const string AttendanceDirector = "ATTENDANCE_DIRECTOR";

    /// <summary>
    /// Tài khoản của màn hình điểm danh đặt tại khoa/phòng (quyết định 81b): chỉ hiện mã QR điểm danh của khoa/phòng chính của tài khoản;
    /// không phải nhân viên (không có trên bảng chấm công).
    /// </summary>
    public const string AttendanceStation = "ATTENDANCE_STATION";

    /// <summary>
    /// Phòng Kế hoạch tổng hợp (lịch trực, quyết định 81c): duyệt, trả lại lịch trực của các khoa; lập, duyệt lịch trực toàn viện; duyệt
    /// đổi trực; in lịch trực toàn viện trình Giám đốc ký.
    /// </summary>
    public const string DutyOffice = "DUTY_OFFICE";

    /// <summary>
    /// Người lập lịch trực của khoa/phòng (quyết định 81c): gán cho người được trưởng khoa giao lập lịch trực (trưởng khoa đã có quyền
    /// này khi cài mới).
    /// </summary>
    public const string DutyPlanner = "DUTY_PLANNER";

    /// <summary>
    /// Truy cập từ ngoài bệnh viện (quyết định 80): chỉ có quyền <see cref="Permissions.AccessRemote"/>, gán thêm cho người được dùng phần
    /// mềm từ ngoài mạng bệnh viện (lãnh đạo, quản lý theo dõi, giám sát; cả quản trị nếu cần) khi đang giới hạn truy cập theo mạng.
    /// </summary>
    public const string RemoteAccess = "REMOTE_ACCESS";

    /// <summary>Văn thư (quyết định 93): ban hành hồ sơ trình ký đã ký duyệt.</summary>
    public const string DocumentClerk = "DOC_CLERK";

    /// <summary>Lãnh đạo giao soạn văn bản, theo dõi trình ký toàn viện (quyết định 93).</summary>
    public const string DocumentLeader = "DOC_LEADER";

    /// <summary>
    /// Phòng Hành chính quản trị quản lý phòng họp (quyết định 85): danh mục phòng họp, duyệt hoặc không duyệt đặt phòng, thu hồi phòng đã
    /// duyệt, nhóm mời dự họp đặt sẵn.
    /// </summary>
    public const string MeetingRooms = "MEETING_ROOMS";

    /// <summary>
    /// Tài khoản của màn hình đặt tại phòng họp (quyết định 85b): Phòng HCQT gán tài khoản cho một phòng họp; màn hình hiện lịch trong
    /// ngày của phòng và mã QR điểm danh của cuộc họp đang mở điểm danh. Không phải nhân viên (không có trên bảng chấm công).
    /// </summary>
    public const string MeetingScreen = "MEETING_SCREEN";

    /// <summary>
    /// Máy kiosk cho người bệnh tự làm phiếu (quyết định 24). Chỉ có đúng quyền dùng kiosk (không sửa được), và tài khoản
    /// mang vai trò này không được có vai trò khác: máy đặt ở nơi công cộng không được xem dữ liệu nào khác.
    /// </summary>
    public const string Kiosk = "KIOSK";

    /// <summary>
    /// Tài khoản của nhân viên đơn vị gửi mẫu cận lâm sàng (quyết định 118): người ngoài bệnh viện, gắn với một đơn vị gửi mẫu; chỉ lập,
    /// sửa, hủy, in phiếu đăng ký người bệnh và xuất danh sách của đơn vị mình, dùng được từ ngoài mạng bệnh viện. Quyền cố định (không
    /// sửa được); tài khoản mang vai trò này không có vai trò khác, không thuộc khoa/phòng nào.
    /// </summary>
    public const string SampleUnit = "SAMPLE_UNIT";

    /// <summary>
    /// Bộ phận nhận mẫu của bệnh viện (quyết định 118, 119): ghi nhận mẫu theo phiếu đăng ký; xem, in phiếu đăng ký người bệnh gửi mẫu
    /// của mọi đơn vị, xuất danh sách theo đơn vị; danh mục đơn vị gửi mẫu; thu hồi phiếu lập nhầm, hủy nhận mẫu ghi nhầm, đặt hạn nhận
    /// mẫu.
    /// </summary>
    public const string SampleReceiver = "SAMPLE_RECEIVER";

    private static readonly string[] ClinicalStaff =
    [
        Permissions.PatientsRead,
        Permissions.PatientsManage,
        Permissions.TemplatesRead,
        Permissions.ConsentsRead,
        Permissions.ConsentsCreate,
        Permissions.ConsentsSign,
        Permissions.EquipmentReport,
        Permissions.LeaveRequest,
        Permissions.AttendanceSelf,
        Permissions.MeetingsUse, Permissions.DocumentsUse,
    ];

    /// <summary>Quyền cố định của vai trò Kiosk (khai báo trước <see cref="Defaults"/> vì khởi tạo tĩnh chạy theo thứ tự).</summary>
    public static IReadOnlyList<string> KioskPermissions { get; } = [Permissions.KioskUse];

    /// <summary>
    /// Quyền cố định của vai trò Đơn vị gửi mẫu CLS (quyết định 118): lập phiếu của đơn vị mình và dùng phần mềm từ ngoài mạng bệnh viện
    /// (đơn vị làm tại cơ sở của mình). Khai báo trước <see cref="Defaults"/>.
    /// </summary>
    public static IReadOnlyList<string> SampleUnitPermissions { get; } = [Permissions.SamplesRegister, Permissions.AccessRemote];

    public static IReadOnlyList<SystemRoleDefinition> Defaults { get; } =
    [
        new(Administrator, "Quản trị hệ thống", "Phòng CNTT: toàn quyền quản trị.", [.. PermissionCatalog.AdministratorCodes]),
        new(TemplateManager, "Quản lý mẫu phiếu", "Phòng KHTH/QLCL: quản lý mẫu phiếu.",
            [Permissions.TemplatesRead, Permissions.TemplatesManage, Permissions.ConsentsRead, Permissions.ScopeAllDepartments, Permissions.LeaveRequest, Permissions.AttendanceSelf, Permissions.MeetingsUse, Permissions.DocumentsUse]),
        new(Doctor, "Bác sĩ", "Lập phiếu, ký phiếu phía bệnh viện theo cấu hình mẫu; nhận và ghi hướng xử trí kết quả nguy cấp gửi đến khoa; lập và ký phiếu nhận định ban đầu ngoại trú dành cho bác sĩ.",
            [.. ClinicalStaff, Permissions.CriticalReceive, Permissions.CriticalTreat, Permissions.AssessmentsRecordDoctor, Permissions.AssessmentsRead]),
        new(Nurse, "Điều dưỡng", "Quét CCCD, lập phiếu, ký phía bệnh viện theo cấu hình mẫu; lập và gửi báo cáo điều dưỡng của khoa; ghi kết quả nội kiểm đường huyết của khoa; xác nhận đã nhận kết quả nguy cấp gửi đến khoa; lập và ký phiếu nhận định ban đầu ngoại trú.",
            [.. ClinicalStaff, Permissions.NursingReportsSubmit, Permissions.QcRecord, Permissions.CriticalReceive, Permissions.AssessmentsRecord, Permissions.AssessmentsRead]),
        new(Receptionist, "Tiếp đón", "Tiếp nhận, quét CCCD, lập phiếu cam kết DV/BHYT.", ClinicalStaff),
        new(DepartmentHead, "Trưởng khoa", "Xem, thống kê, xuất dữ liệu trong khoa; thu hồi phiếu đã ký; nghiệm thu sửa chữa, duyệt điều chuyển thiết bị CNTT của khoa; duyệt đơn nghỉ phép của khoa (Ban phụ trách khoa/phòng); lập lịch trực của khoa; duyệt làm thêm giờ của nhân viên khoa; giao nhân viên soạn văn bản; duyệt thời gian ký do nhân viên khoa đề xuất.",
            [.. ClinicalStaff, Permissions.ConsentsRevoke, Permissions.ReportsRead, Permissions.ExportsRun, Permissions.EquipmentApprove, Permissions.LeaveApprove, Permissions.AttendanceDepartment, Permissions.DutyPlan, Permissions.OvertimeApprove, Permissions.DocumentsAssign, Permissions.AssessmentsRead, Permissions.SigningTimeApproveDepartment]),
        new(Reporter, "Báo cáo / Xuất dữ liệu", "Phòng KHTH: tra cứu, xuất dữ liệu toàn viện.",
            [Permissions.PatientsRead, Permissions.TemplatesRead, Permissions.ConsentsRead, Permissions.ReportsRead,
             Permissions.ExportsRun, Permissions.ScopeAllDepartments, Permissions.LeaveRequest, Permissions.AttendanceSelf, Permissions.MeetingsUse, Permissions.DocumentsUse]),
        new(Auditor, "Kiểm tra", "Thanh tra, pháp chế, QLCL: chỉ đọc phiếu và nhật ký.",
            [Permissions.AuditRead, Permissions.UsersRead, Permissions.PatientsRead, Permissions.TemplatesRead,
             Permissions.ConsentsRead, Permissions.ReportsRead, Permissions.ScopeAllDepartments, Permissions.LeaveRequest, Permissions.AttendanceSelf, Permissions.MeetingsUse, Permissions.DocumentsUse]),
        new(NursingOffice, "Phòng Điều dưỡng", "Tổng hợp báo cáo điều dưỡng hằng ngày của các khoa; mở lại báo cáo, cài khoa báo cáo và số giường; ý kiến về đơn nghỉ phép của điều dưỡng trưởng, kỹ thuật viên trưởng.",
            [Permissions.NursingReportsRead, Permissions.NursingReportsManage, Permissions.LeaveRequest, Permissions.AttendanceSelf, Permissions.MeetingsUse, Permissions.DocumentsUse, Permissions.LeaveNursing]),
        new(LabQualityControl, "Khoa HSH (nội kiểm)", "Khoa Huyết học – Sinh hóa: xem xét kết quả nội kiểm đường huyết của các khoa, xác nhận sổ tháng; khai báo máy đo, lô que thử, lô dung dịch chứng.",
            [Permissions.QcReview, Permissions.QcManage, Permissions.LeaveRequest, Permissions.AttendanceSelf, Permissions.MeetingsUse, Permissions.DocumentsUse]),
        new(CriticalLab, "Khoa cận lâm sàng (KQNC)", "Khoa xét nghiệm, vi sinh, giải phẫu bệnh, chẩn đoán hình ảnh: ghi kết quả nguy cấp và lần báo cho khoa điều trị, in sổ của khoa.",
            [Permissions.CriticalRecord, Permissions.LeaveRequest, Permissions.AttendanceSelf, Permissions.MeetingsUse, Permissions.DocumentsUse]),
        new(CriticalQuality, "QLCL (kết quả nguy cấp)", "Phòng Quản lý chất lượng: danh mục, thông số vận hành, sổ và dashboard kết quả nguy cấp mọi khoa.",
            [Permissions.CriticalMonitor, Permissions.CriticalManage, Permissions.LeaveRequest, Permissions.AttendanceSelf, Permissions.MeetingsUse, Permissions.DocumentsUse]),
        new(CriticalDisplay, "Màn hình theo dõi KQNC", "Tài khoản của màn hình đặt tại khoa: chỉ xem kết quả nguy cấp gửi đến khoa, không thao tác.",
            [Permissions.CriticalDisplay]),
        new(ItEquipment, "Phòng CNTT (thiết bị)", "Quản lý tài sản CNTT, loại thiết bị, tham số; tiếp nhận, giao và xử lý phiếu sửa chữa; bảo trì định kỳ; kiểm kê; duyệt điều chuyển; lập thanh lý.",
            [Permissions.EquipmentManage, Permissions.EquipmentRepair, Permissions.EquipmentReport, Permissions.LeaveRequest, Permissions.AttendanceSelf, Permissions.MeetingsUse, Permissions.DocumentsUse]),
        new(ItTechnician, "Kỹ thuật viên CNTT", "Xử lý phiếu sửa chữa được giao, lệnh bảo trì, quét kiểm kê, cập nhật cấu hình máy.",
            [Permissions.EquipmentRepair, Permissions.EquipmentReport, Permissions.LeaveRequest, Permissions.AttendanceSelf, Permissions.MeetingsUse, Permissions.DocumentsUse]),
        new(MedicalEquipment, "Phòng VT-TBYT (thiết bị y tế)", "Phòng Vật tư – Thiết bị y tế: quản lý thiết bị y tế, loại thiết bị, tham số; tiếp nhận, giao và xử lý phiếu sửa chữa; bảo trì định kỳ; kiểm kê; duyệt điều chuyển; lập thanh lý.",
            [Permissions.EquipmentManage, Permissions.EquipmentRepair, Permissions.EquipmentReport, Permissions.LeaveRequest, Permissions.AttendanceSelf, Permissions.MeetingsUse, Permissions.DocumentsUse]),
        new(MedicalTechnician, "Kỹ thuật viên thiết bị y tế", "Xử lý phiếu sửa chữa thiết bị y tế được giao, lệnh bảo trì, quét kiểm kê.",
            [Permissions.EquipmentRepair, Permissions.EquipmentReport, Permissions.LeaveRequest, Permissions.AttendanceSelf, Permissions.MeetingsUse, Permissions.DocumentsUse]),
        new(FacilityEquipment, "Phòng HCQT (tài sản)", "Phòng Hành chính quản trị: quản lý tài sản, thiết bị nhóm HCQT (điều hòa, máy phát điện, thang máy, xe, bàn ghế…), loại thiết bị, tham số; tiếp nhận, giao và xử lý phiếu sửa chữa; bảo trì định kỳ; kiểm định; kiểm kê; duyệt điều chuyển; lập thanh lý.",
            [Permissions.EquipmentManage, Permissions.EquipmentRepair, Permissions.EquipmentReport, Permissions.LeaveRequest, Permissions.AttendanceSelf, Permissions.MeetingsUse, Permissions.DocumentsUse]),
        new(FacilityTechnician, "Nhân viên kỹ thuật HCQT", "Xử lý phiếu sửa chữa tài sản, thiết bị nhóm HCQT được giao, lệnh bảo trì, quét kiểm kê.",
            [Permissions.EquipmentRepair, Permissions.EquipmentReport, Permissions.LeaveRequest, Permissions.AttendanceSelf, Permissions.MeetingsUse, Permissions.DocumentsUse]),
        new(FinanceAssets, "Phòng TCKT (tài sản)", "Phòng Tài chính kế toán: bộ quy định hao mòn tài sản cố định theo ngày hiệu lực, danh mục loại tài sản; nguyên giá, số dư đầu kỳ, thay đổi nguyên giá; tính, chốt, mở chốt hao mòn năm; sổ tài sản cố định, thẻ tài sản, bảng tính hao mòn. Xem hồ sơ mọi thiết bị.",
            [Permissions.EquipmentFinance, Permissions.LeaveRequest, Permissions.AttendanceSelf, Permissions.MeetingsUse, Permissions.DocumentsUse]),
        new(EquipmentDirector, "Lãnh đạo (trang thiết bị)", "Duyệt điều chuyển thiết bị giá trị lớn, phê duyệt thanh lý; xem thiết bị và dashboard toàn viện.",
            [Permissions.EquipmentDirector, Permissions.LeaveRequest, Permissions.AttendanceSelf, Permissions.MeetingsUse, Permissions.DocumentsUse]),
        new(LeaveHr, "Phòng TCCB (nghỉ phép)", "Phòng Tổ chức cán bộ: hồ sơ nhân viên (mã nhân viên, vị trí, chức vụ, ngày vào làm), số phép năm; xác nhận đơn nghỉ phép, tham mưu đơn trình Giám đốc; xem, xuất đơn nghỉ phép của mọi người.",
            [Permissions.LeaveRequest, Permissions.AttendanceSelf, Permissions.MeetingsUse, Permissions.DocumentsUse, Permissions.LeaveManage]),
        new(LeaveDirector, "Giám đốc (nghỉ phép)", "Duyệt đơn nghỉ phép trình Giám đốc (lãnh đạo khoa/phòng, Ban Giám đốc, đơn khoa/phòng hoặc Phòng Điều dưỡng không đồng ý); xem đơn nghỉ phép toàn viện.",
            [Permissions.LeaveRequest, Permissions.AttendanceSelf, Permissions.MeetingsUse, Permissions.DocumentsUse, Permissions.LeaveDirector]),
        new(AttendanceHr, "Phòng TCCB (chấm công)", "Phòng Tổ chức cán bộ: danh mục ký hiệu chấm công, ngày lễ, tham số; xem bảng chấm công mọi khoa/phòng, duyệt (khóa) hoặc trả lại kèm lý do; xuất bảng chấm công toàn viện.",
            [Permissions.LeaveRequest, Permissions.AttendanceSelf, Permissions.MeetingsUse, Permissions.DocumentsUse, Permissions.AttendanceManage]),
        new(AttendanceKeeper, "Người chấm công khoa/phòng", "Người được phân công chấm công của khoa/phòng: ghi bảng chấm công, nhân viên trên bảng, duyệt đề nghị sửa công, theo dõi xác nhận công, gửi Phòng TCCB, xuất Excel của khoa/phòng.",
            [Permissions.AttendanceSelf, Permissions.AttendanceDepartment]),
        new(AttendanceDirector, "Ban Giám đốc (chấm công)", "Ban Giám đốc: xem dashboard chấm công toàn viện và từng khoa/phòng (đã vào, đi trễ, về sớm, chưa điểm danh, vắng có lý do, nhật ký điểm danh, xu hướng 7 ngày); duyệt làm thêm giờ của Trưởng khoa; xem bảng tổng hợp làm thêm giờ mọi khoa/phòng; không ghi, không duyệt bảng chấm công.",
            [Permissions.LeaveRequest, Permissions.AttendanceSelf, Permissions.MeetingsUse, Permissions.DocumentsUse, Permissions.AttendanceOverview, Permissions.OvertimeDirector]),
        new(DutyOffice, "Phòng KHTH (lịch trực)", "Phòng Kế hoạch tổng hợp: xem lịch trực mọi khoa/phòng, duyệt hoặc trả lại kèm lý do; lập, duyệt lịch trực toàn viện (trực lãnh đạo…); duyệt đổi trực; in lịch trực toàn viện trình Giám đốc ký; duyệt thời gian ký sau Trưởng khoa.",
            [Permissions.LeaveRequest, Permissions.AttendanceSelf, Permissions.MeetingsUse, Permissions.DocumentsUse, Permissions.DutyApprove, Permissions.SigningTimeApprovePlanning]),
        new(DutyPlanner, "Người lập lịch trực khoa/phòng", "Người được trưởng khoa giao lập lịch trực tháng của khoa/phòng: xếp người trực, nghỉ bù, gửi Phòng KHTH duyệt, in lịch của khoa.",
            [Permissions.AttendanceSelf, Permissions.DutyPlan]),
        new(AttendanceStation, "Màn hình điểm danh", "Tài khoản của màn hình (máy tính bảng, TV) đặt tại khoa/phòng: chỉ hiện mã QR điểm danh của khoa/phòng chính của tài khoản, đổi mỗi 30 giây và ngay khi có người điểm danh (mã dùng một lần); nhân viên quét mã bằng điện thoại đã đăng ký.",
            [Permissions.AttendanceStation]),
        new(MeetingRooms, "Phòng HCQT (phòng họp)", "Phòng Hành chính quản trị: danh mục phòng họp, duyệt hoặc không duyệt đặt phòng họp, thu hồi phòng đã duyệt, nhóm mời dự họp đặt sẵn.",
            [Permissions.LeaveRequest, Permissions.AttendanceSelf, Permissions.MeetingsUse, Permissions.DocumentsUse, Permissions.MeetingsManage]),
        new(MeetingScreen, "Màn hình phòng họp", "Tài khoản của màn hình (máy tính bảng, TV) đặt tại phòng họp: Phòng HCQT gán cho một phòng họp; chỉ hiện lịch trong ngày của phòng và mã QR điểm danh của cuộc họp đang diễn ra, đổi mỗi 30 giây và ngay khi có người điểm danh (mã dùng một lần).",
            [Permissions.MeetingsScreen]),
        new(DocumentClerk, "Văn thư", "Văn thư: ghi số, ngày văn bản, đính kèm bản đã đóng dấu và ban hành hồ sơ trình ký đã ký duyệt đủ; xem mọi hồ sơ trình ký, sổ văn bản đã ban hành.",
            [Permissions.LeaveRequest, Permissions.AttendanceSelf, Permissions.MeetingsUse, Permissions.DocumentsUse, Permissions.DocumentsIssue]),
        new(DocumentLeader, "Lãnh đạo (trình ký văn bản)", "Lãnh đạo bệnh viện, trưởng khoa/phòng: giao nhân viên soạn văn bản có hạn hoàn thành, theo dõi việc đã giao; xem mọi hồ sơ trình ký của bệnh viện.",
            [Permissions.LeaveRequest, Permissions.AttendanceSelf, Permissions.MeetingsUse, Permissions.DocumentsUse, Permissions.DocumentsAssign, Permissions.DocumentsMonitor]),
        new(RemoteAccess, "Truy cập từ ngoài bệnh viện", "Gán thêm cho người được dùng phần mềm từ ngoài mạng bệnh viện (lãnh đạo, quản lý theo dõi, giám sát) khi quản trị bật giới hạn truy cập theo mạng ở Cấu hình hệ thống.",
            [Permissions.AccessRemote]),
        new(Kiosk, "Kiosk người bệnh", "Máy kiosk cho người bệnh tự làm phiếu: chỉ dùng được màn hình kiosk.", KioskPermissions),
        new(SampleUnit, "Đơn vị gửi mẫu CLS", "Tài khoản của nhân viên đơn vị gửi mẫu cận lâm sàng (người ngoài bệnh viện, gắn với một đơn vị gửi mẫu): lập, sửa, thu hồi, in phiếu đăng ký thông tin người bệnh và xuất danh sách của đơn vị mình trên web, máy tính bảng, điện thoại; dùng được từ ngoài mạng bệnh viện. Quyền cố định.",
            SampleUnitPermissions),
        new(SampleReceiver, "Nhận mẫu CLS", "Bộ phận nhận mẫu của bệnh viện: ghi nhận mẫu theo phiếu đăng ký; xem, in phiếu đăng ký người bệnh gửi mẫu của mọi đơn vị, xuất danh sách theo đơn vị; danh mục đơn vị gửi mẫu; thu hồi phiếu lập nhầm, hủy nhận mẫu ghi nhầm, đặt hạn nhận mẫu.",
            [Permissions.SamplesRead, Permissions.SamplesReceive, Permissions.SamplesManage, Permissions.LeaveRequest, Permissions.AttendanceSelf, Permissions.MeetingsUse, Permissions.DocumentsUse]),
    ];
}
