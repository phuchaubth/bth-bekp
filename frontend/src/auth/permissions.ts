/** Mã quyền, khớp với backend (Consent.Domain.Authorization.Permissions). */
export const Permissions = {
  UsersRead: 'users.read',
  UsersManage: 'users.manage',
  RolesManage: 'roles.manage',
  DepartmentsManage: 'departments.manage',
  AuditRead: 'audit.read',
  SettingsManage: 'settings.manage',
  PatientsRead: 'patients.read',
  PatientsManage: 'patients.manage',
  /** Ngưng sử dụng, mở lại, xóa hồ sơ người bệnh (quyết định 164). */
  PatientsDeactivate: 'patients.deactivate',
  TemplatesRead: 'templates.read',
  TemplatesManage: 'templates.manage',
  ConsentsRead: 'consents.read',
  ConsentsCreate: 'consents.create',
  ConsentsSign: 'consents.sign',
  ConsentsRevoke: 'consents.revoke',
  /** Dùng màn hình kiosk cho người bệnh tự làm phiếu (quyết định 24). */
  KioskUse: 'kiosk.use',
  ReportsRead: 'reports.read',
  ExportsRun: 'exports.run',
  ExportsSensitive: 'exports.sensitive',
  /** Đẩy PDF phiếu đã ký lên HIS (quyết định 196). */
  EmrSend: 'emr.send',
  /** Lập và gửi báo cáo điều dưỡng hằng ngày của khoa mình (quyết định 31). */
  NursingReportsSubmit: 'nursingreports.submit',
  /** Xem báo cáo điều dưỡng mọi khoa và bảng tổng hợp, in PDF, xuất Excel. */
  NursingReportsRead: 'nursingreports.read',
  /** Phòng Điều dưỡng: mở lại báo cáo, cài khoa báo cáo và số giường, số liệu HIS. */
  NursingReportsManage: 'nursingreports.manage',
  ScopeAllDepartments: 'scope.all_departments',
  /** Phân công kiểm thử tính năng mới, xem và xử lý báo cáo kiểm thử (quyết định 49). */
  TestingManage: 'testing.manage',
  /** Bật/tắt chế độ bảo trì, vẫn vào hệ thống khi đang bảo trì (quyết định 53). */
  SystemMaintenance: 'system.maintenance',
  AnnouncementsManage: 'announcements.manage',
  HisAccountsRead: 'his_accounts.read',
  /** Dùng phần mềm từ ngoài mạng bệnh viện khi quản trị bật giới hạn truy cập theo mạng (quyết định 80). */
  AccessRemote: 'access.remote',
  /** Khoa ghi kết quả nội kiểm đường huyết của khoa mình, gửi sổ tháng (quyết định 57). */
  QcRecord: 'qc.record',
  /** Khoa HSH: xem xét kết quả nội kiểm các khoa, xác nhận sổ tháng. */
  QcReview: 'qc.review',
  /** Khai báo máy đo, lô que thử, lô dung dịch chứng của khoa mình (Khoa HSH: mọi khoa). */
  QcManage: 'qc.manage',
  /** Xem dashboard nội kiểm mọi khoa, chỉ xem (lãnh đạo, Phòng Điều dưỡng, QLCL; quyết định 59). */
  QcMonitor: 'qc.monitor',
  /** Khoa cận lâm sàng: ghi kết quả nguy cấp và lần báo của khoa mình, hủy hồ sơ báo nhầm (quyết định 60). */
  CriticalRecord: 'critical.record',
  /** Khoa điều trị: xem kết quả nguy cấp gửi đến khoa, xác nhận đã nhận cuộc gọi. */
  CriticalReceive: 'critical.receive',
  /** Bác sĩ: ghi hướng xử trí kết quả nguy cấp gửi đến khoa bằng tài khoản của mình. */
  CriticalTreat: 'critical.treat',
  /** Màn hình theo dõi kết quả nguy cấp tại khoa (chỉ xem, tên viết tắt). */
  CriticalDisplay: 'critical.display',
  /** Xem hồ sơ, sổ, dashboard kết quả nguy cấp mọi khoa (QLCL, KHTH). */
  CriticalMonitor: 'critical.monitor',
  /** QLCL: danh mục kết quả nguy cấp và thông số vận hành. */
  CriticalManage: 'critical.manage',
  /** Thiết bị CNTT (quyết định 70), nhân viên khoa: xem thiết bị của khoa, báo hỏng, nghiệm thu phiếu do mình báo. */
  EquipmentReport: 'equipment.report',
  /** Trưởng khoa: nghiệm thu phiếu sửa chữa của khoa, duyệt điều chuyển tài sản của khoa. */
  EquipmentApprove: 'equipment.approve',
  /** Kỹ thuật viên CNTT: xử lý phiếu sửa chữa, lệnh bảo trì, kiểm kê, cấu hình máy. */
  EquipmentRepair: 'equipment.repair',
  /** Phòng CNTT: tài sản, danh mục, tham số; giao phiếu; bảo trì; kiểm kê; điều chuyển; thanh lý. */
  EquipmentManage: 'equipment.manage',
  /** Lãnh đạo: duyệt điều chuyển giá trị lớn, phê duyệt thanh lý; xem toàn viện. */
  EquipmentDirector: 'equipment.director',
  /** Phòng TCKT (quyết định 91): bộ quy định hao mòn, nguyên giá, tính và chốt hao mòn tài sản cố định; xem thiết bị mọi khoa. */
  EquipmentFinance: 'equipment.finance',
  /** Nghỉ phép năm (quyết định 78): làm đơn nghỉ phép của mình. */
  LeaveRequest: 'leave.request',
  /** Ban phụ trách khoa/phòng: duyệt đơn nghỉ phép của khoa/phòng mình. */
  LeaveApprove: 'leave.approve',
  /** Phòng Điều dưỡng: ý kiến về đơn của điều dưỡng trưởng, kỹ thuật viên trưởng. */
  LeaveNursing: 'leave.nursing',
  /** Phòng TCCB: xác nhận đơn, hồ sơ nhân viên, số phép năm, xuất đơn. */
  LeaveManage: 'leave.manage',
  /** Giám đốc: duyệt đơn trình Giám đốc, xem toàn viện. */
  LeaveDirector: 'leave.director',
  /** Chấm công (quyết định 81a): xem công của mình, xác nhận công hằng ngày, đề nghị sửa công. */
  AttendanceSelf: 'attendance.self',
  /** Người chấm công khoa/phòng: bảng chấm công của khoa mình, duyệt đề nghị sửa công, gửi Phòng TCCB. */
  AttendanceDepartment: 'attendance.department',
  /** Phòng TCCB: danh mục ký hiệu, ngày lễ, kỳ chấm công; duyệt, trả lại bảng chấm công mọi khoa; xuất toàn viện. */
  AttendanceManage: 'attendance.manage',
  /** Màn hình điểm danh tại khoa/phòng (quyết định 81b): chỉ hiện mã QR điểm danh. */
  AttendanceStation: 'attendance.station',
  /** Ban Giám đốc (quyết định 89): xem dashboard chấm công toàn viện và từng khoa/phòng. */
  AttendanceOverview: 'attendance.overview',
  /** Lịch trực (quyết định 81c): lập lịch trực tháng của khoa/phòng mình, gửi Phòng KHTH duyệt. */
  DutyPlan: 'duty.plan',
  /** Phòng KHTH: duyệt, trả lại lịch trực mọi khoa; lập lịch trực toàn viện; in lịch trực toàn viện; duyệt đổi trực. */
  DutyApprove: 'duty.approve',
  /** Làm thêm giờ (quyết định 81d): Trưởng khoa/phòng duyệt đề nghị làm thêm giờ của nhân viên khoa/phòng mình. */
  OvertimeApprove: 'overtime.approve',
  /** Ban Giám đốc: duyệt làm thêm giờ của Trưởng khoa (và khoa/phòng chưa có Trưởng khoa trên phần mềm). */
  OvertimeDirector: 'overtime.director',
  /** Phòng họp (quyết định 85): tạo cuộc họp, đặt phòng, mời, trả lời lời mời, đăng ký họp mở, xem lịch phòng họp. */
  MeetingsUse: 'meetings.use',
  /** Phòng HCQT: danh mục phòng họp, duyệt đặt phòng, thu hồi phòng, nhóm mời dự họp. */
  MeetingsManage: 'meetings.manage',
  /** Màn hình đặt tại phòng họp (quyết định 85b): chỉ hiện mã QR điểm danh của cuộc họp đang diễn ra tại phòng. */
  MeetingsScreen: 'meetings.screen',
  /** Trình ký văn bản (quyết định 93): soạn, lập hồ sơ, trình ký; ký duyệt hồ sơ trình tới mình. */
  DocumentsUse: 'documents.use',
  /** Lãnh đạo, trưởng khoa/phòng: giao nhân viên soạn văn bản. */
  DocumentsAssign: 'documents.assign',
  /** Văn thư: ghi số, ngày văn bản, ban hành; xem mọi hồ sơ. */
  DocumentsIssue: 'documents.issue',
  /** Theo dõi trình ký toàn viện: xem mọi hồ sơ. */
  DocumentsMonitor: 'documents.monitor',
  /** Điều dưỡng lập, ký hoàn tất, mở lại phiếu nhận định ban đầu ngoại trú (quyết định 137); gồm cả quyền xem. */
  AssessmentsRecord: 'assessments.record',
  /** Bác sĩ lập, ký hoàn tất, mở lại phiếu nhận định ban đầu ngoại trú dành cho bác sĩ (quyết định 165); gồm cả quyền xem. */
  AssessmentsRecordDoctor: 'assessments.record_doctor',
  /** Xem, in phiếu nhận định ban đầu ngoại trú (bác sĩ, trưởng khoa). */
  AssessmentsRead: 'assessments.read',
  /** Đơn vị gửi mẫu (người ngoài bệnh viện, quyết định 118): lập, sửa, thu hồi phiếu đăng ký người bệnh của đơn vị mình, in, xuất danh sách. */
  SamplesRegister: 'samples.register',
  /** Bệnh viện: xem, in phiếu đăng ký người bệnh gửi mẫu của mọi đơn vị, xuất danh sách theo đơn vị. */
  SamplesRead: 'samples.read',
  /** Bệnh viện (quyết định 119): nhận mẫu theo phiếu đăng ký; gồm cả xem, in, xuất danh sách của mọi đơn vị. */
  SamplesReceive: 'samples.receive',
  /** Bộ phận nhận mẫu: danh mục đơn vị gửi mẫu, hạn nhận mẫu; thu hồi phiếu của mọi đơn vị; hủy nhận mẫu ghi nhầm. */
  SamplesManage: 'samples.manage',
  /** Đề xuất thời gian ký trên phiếu đang chờ mình ký (quyết định 176); máy chủ trả `canPropose` theo quyền này. */
  SigningTimePropose: 'signingtime.propose',
  /** Trưởng khoa duyệt thời gian ký do nhân viên khoa mình đề xuất (quyết định 176). */
  SigningTimeApproveDepartment: 'signingtime.approve_department',
  /** Phòng KHTH duyệt thời gian ký sau Trưởng khoa. */
  SigningTimeApprovePlanning: 'signingtime.approve_planning',
} as const

export type Permission = (typeof Permissions)[keyof typeof Permissions]

/** Quyền của tài khoản màn hình (khớp PermissionCatalog.ScreenCodes của máy chủ). */
export const SCREEN_PERMISSION_CODES: readonly string[] = [
  Permissions.KioskUse,
  Permissions.CriticalDisplay,
  Permissions.AttendanceStation,
  Permissions.MeetingsScreen,
]

/**
 * Quyền không làm nên nhân viên (khớp PermissionCatalog.NonStaffCodes của máy chủ): quyền của tài khoản màn hình, quyền của tài khoản
 * đơn vị gửi mẫu (người ngoài bệnh viện, quyết định 118) và quyền dùng phần mềm từ ngoài mạng bệnh viện.
 */
export const NON_STAFF_PERMISSION_CODES: readonly string[] = [
  ...SCREEN_PERMISSION_CODES,
  Permissions.SamplesRegister,
  Permissions.AccessRemote,
]

/**
 * "Quyền" giả của nhân viên: tài khoản có ít nhất một quyền không thuộc NON_STAFF_PERMISSION_CODES (quyết định 95, 118). Dùng cho mục
 * menu mở cho mọi nhân viên, ví dụ Cuộc họp của tôi: người được mời là mọi nhân viên, kể cả vai trò chưa có quyền dùng phòng họp.
 */
export const STAFF_ACCESS = '@staff'

export function isStaffPermissions(permissions: readonly string[]): boolean {
  return permissions.some((p) => !NON_STAFF_PERMISSION_CODES.includes(p))
}

/** Mã vai trò Kiosk: tài khoản máy kiosk chỉ dùng màn hình kiosk. */
export const KIOSK_ROLE_CODE = 'KIOSK'

/** Mã vai trò Đơn vị gửi mẫu CLS (quyết định 118): tài khoản gắn với một đơn vị gửi mẫu, không thuộc khoa/phòng, không có vai trò khác. */
export const SAMPLE_UNIT_ROLE_CODE = 'SAMPLE_UNIT'

/** Tài khoản đơn vị gửi mẫu (quyết định 118): người ngoài bệnh viện, chỉ dùng phần Gửi mẫu cận lâm sàng. */
export function isSampleUnitAccount(permissions: readonly string[] | undefined): boolean {
  return permissions?.includes(Permissions.SamplesRegister) ?? false
}

/** Có quyền, hoặc có một trong các quyền khi truyền danh sách (mục menu mở cho nhiều nhóm người dùng). */
export function hasAnyPermission(permission: string | readonly string[], hasPermission: (permission: string) => boolean): boolean {
  return typeof permission === 'string' ? hasPermission(permission) : permission.some((p) => hasPermission(p))
}
