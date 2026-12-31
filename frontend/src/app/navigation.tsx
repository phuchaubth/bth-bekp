import {
  AlertOutlined,
  AuditOutlined,
  CalendarOutlined,
  DashboardOutlined,
  ExperimentOutlined,
  FileDoneOutlined,
  FileProtectOutlined,
  MedicineBoxOutlined,
  QuestionCircleOutlined,
  SendOutlined,
  SettingOutlined,
  SolutionOutlined,
  TeamOutlined,
  ToolOutlined,
} from '@ant-design/icons'
import type { ReactNode } from 'react'
import type { Features } from '../api/features'
import { Permissions, STAFF_ACCESS, hasAnyPermission } from '../auth/permissions'
import { ASSESSMENT_LIST_PATH, ASSESSMENT_PERMISSIONS } from '../features/assessments/assessmentAccess'
import { INPATIENT_FORMS_PATH } from '../features/consents/formPaths'
import { DEPRECIATION_PERMISSIONS, EQUIPMENT_PERMISSIONS, EQUIPMENT_STAFF_PERMISSIONS } from '../features/equipment/equipmentAccess'
import {
  SAMPLE_HOSPITAL_PERMISSIONS,
  SAMPLE_LIST_PATH,
  SAMPLE_PERMISSIONS,
  SAMPLE_RECEIVE_PATH,
  SAMPLE_UNITS_PATH,
} from '../features/samples/sampleAccess'
import { EMR_FILING_PATH } from '../features/emr/emrAccess'
import { SIGNING_TIME_PATH, SIGNING_TIME_PERMISSIONS } from '../features/signingTimes/signingTimeAccess'

/** Tính năng của máy chủ (`/features`) có mục menu riêng. */
export type NavFeature = 'emrFiling' | 'inpatientForms'

export interface NavItem {
  /** Đường dẫn trang; với nhóm (có children) chỉ là khóa menu, không phải trang. */
  path: string
  label: string
  /** Mục chung của hệ thống (Nhật ký, Quản trị): đứng cuối menu, dưới nhãn "Hệ thống" (quyết định 73). */
  section?: 'system'
  icon?: ReactNode
  /** Sprint dự kiến hoàn thành chức năng (hiển thị trên trang đang phát triển). */
  sprint?: number
  /** Quyền cần có để thấy mục menu và mở trang; danh sách là cần một trong các quyền. */
  permission?: string | readonly string[]
  /** Chỉ hiện khi máy chủ đã có tính năng này (`/features`). */
  feature?: NavFeature
  children?: NavItem[]
}

/** Trang Làm thêm giờ (quyết định 81d): người chấm công khoa/phòng, Trưởng khoa, Ban Giám đốc, Phòng TCCB. */
export const OVERTIME_PERMISSIONS = [
  Permissions.AttendanceDepartment,
  Permissions.OvertimeApprove,
  Permissions.OvertimeDirector,
  Permissions.AttendanceManage,
  Permissions.AttendanceOverview,
]

/** Quyền mở trang chi tiết đơn nghỉ phép (quyết định 78): người làm đơn và các cấp duyệt. */
export const LEAVE_PERMISSIONS = [
  Permissions.LeaveRequest,
  Permissions.LeaveApprove,
  Permissions.LeaveNursing,
  Permissions.LeaveManage,
  Permissions.LeaveDirector,
] as const

/** Quyền dùng phân hệ phòng họp (quyết định 85a): nhân viên (dùng) và Phòng HCQT (quản lý). */
export const MEETING_PERMISSIONS = [Permissions.MeetingsUse, Permissions.MeetingsManage] as const
/** Tham gia cuộc họp của mình (quyết định 95): người dùng phòng họp hoặc mọi nhân viên (tài khoản không phải màn hình). */
export const MEETING_PARTICIPANT_PERMISSIONS = [...MEETING_PERMISSIONS, STAFF_ACCESS] as const
/** Trình ký văn bản (quyết định 93): người soạn, người ký, người giao, văn thư, người theo dõi. */
export const DOCUMENT_PERMISSIONS = [
  Permissions.DocumentsUse,
  Permissions.DocumentsAssign,
  Permissions.DocumentsIssue,
  Permissions.DocumentsMonitor,
] as const

/** Menu chính. Dùng chung cho thanh điều hướng và định nghĩa route. */
export const navItems: NavItem[] = [
  // Tổng quan là trang của nhân viên; tài khoản đơn vị gửi mẫu (người ngoài bệnh viện, quyết định 118) vào thẳng phần Gửi mẫu CLS.
  { path: '/', label: 'Tổng quan', icon: <DashboardOutlined />, permission: STAFF_ACCESS },
  {
    // Quyết định 62, 176: phiếu đăng ký khám bệnh (và các phiếu người bệnh ký khác) và phiếu nhận định ban đầu chung menu "Ngoại trú".
    // Đường dẫn và quyền từng trang giữ nguyên (liên kết đã lưu vẫn mở được); "/dong-thuan" chỉ là khóa của nhóm, không có trang riêng.
    path: '/dong-thuan',
    label: 'Ngoại trú',
    icon: <FileProtectOutlined />,
    children: [
      { path: '/phieu-dong-thuan', label: 'Phiếu đăng ký khám bệnh ngoại trú', permission: Permissions.ConsentsRead },
      // Quyết định 137: điều dưỡng, bác sĩ lập phiếu nhận định ban đầu sau khi người bệnh đã được tiếp nhận; trưởng khoa xem. Trang lập
      // phiếu và trang phiếu (/nhan-dinh-ngoai-tru/...) nằm ở routes.tsx.
      { path: ASSESSMENT_LIST_PATH, label: 'Nhận định ban đầu', permission: ASSESSMENT_PERMISSIONS },
      // Quyết định 176: Trưởng khoa rồi Phòng KHTH duyệt thời gian ký nhân viên đề xuất.
      { path: SIGNING_TIME_PATH, label: 'Duyệt thời gian ký', permission: SIGNING_TIME_PERMISSIONS },
      { path: '/nguoi-benh', label: 'Người bệnh', permission: Permissions.PatientsRead },
      { path: '/mau-phieu', label: 'Mẫu phiếu', permission: Permissions.TemplatesRead },
      { path: '/xuat-du-lieu', label: 'Xuất dữ liệu', permission: Permissions.ExportsRun },
      // Quyết định 113: xuất PDF phiếu đã ký ra thư mục, tên file theo quy tắc cấu hình (thay gửi EMR).
      { path: '/xuat-pdf', label: 'Xuất PDF', permission: Permissions.ExportsRun },
      // Quyết định 196: đẩy PDF phiếu đã ký vào bệnh án của lượt tiếp nhận trên HIS.
      { path: EMR_FILING_PATH, label: 'Đẩy lên HIS', permission: Permissions.EmrSend, feature: 'emrFiling' },
      { path: '/bao-cao', label: 'Báo cáo thống kê', permission: Permissions.ReportsRead },
    ],
  },
  {
    // Quyết định 202: giấy cam kết nhập viện của Khoa Cấp cứu, lập và ký như phiếu đăng ký khám bệnh nhưng có danh sách riêng. Trang lập
    // giấy và trang một giấy (/phieu-nhap-vien/...) nằm ở routes.tsx; "/noi-tru" chỉ là khóa của nhóm.
    path: '/noi-tru',
    label: 'Nội trú',
    icon: <SolutionOutlined />,
    children: [
      {
        path: INPATIENT_FORMS_PATH,
        label: 'Giấy cam kết nhập viện nội trú',
        permission: Permissions.ConsentsRead,
        feature: 'inpatientForms',
      },
    ],
  },
  {
    // Quyết định 118: đơn vị gửi mẫu cận lâm sàng (người bệnh không tới khám) lập phiếu đăng ký thông tin người bệnh trước khi gửi mẫu;
    // bệnh viện xem theo đơn vị, in theo mẫu, xuất danh sách, nhận mẫu theo phiếu (quyết định 119). "/gui-mau-cls" chỉ là khóa của
    // nhóm; trang lập, sửa, chi tiết phiếu (/gui-mau-cls/phieu/...) nằm ở routes.tsx.
    path: '/gui-mau-cls',
    label: 'Gửi mẫu CLS',
    icon: <SendOutlined />,
    children: [
      { path: SAMPLE_LIST_PATH, label: 'Phiếu đăng ký', permission: SAMPLE_PERMISSIONS },
      { path: SAMPLE_RECEIVE_PATH, label: 'Nhận mẫu', permission: Permissions.SamplesReceive },
      { path: SAMPLE_UNITS_PATH, label: 'Đơn vị gửi mẫu', permission: SAMPLE_HOSPITAL_PERMISSIONS },
    ],
  },
  {
    // Quyết định 31: khoa lập báo cáo hằng ngày, Phòng Điều dưỡng tổng hợp.
    path: '/dieu-duong',
    label: 'Báo cáo điều dưỡng',
    icon: <MedicineBoxOutlined />,
    children: [
      { path: '/dieu-duong/bao-cao-khoa', label: 'Báo cáo của khoa', permission: Permissions.NursingReportsSubmit },
      // Quyết định 47: số liệu nhiều ngày dạng biểu đồ cho Phòng Điều dưỡng. Quyết định 58: bảng tổng hợp hằng ngày nằm trong
      // Dashboard, bỏ mục "Tổng hợp hằng ngày" (đường dẫn cũ chuyển sang Dashboard, xem routes.tsx).
      { path: '/dieu-duong/dashboard', label: 'Dashboard', permission: Permissions.NursingReportsRead },
      // Quyết định 48: người lập báo cáo ủy quyền khi vắng; Phòng Điều dưỡng xem mọi ủy quyền.
      {
        path: '/dieu-duong/uy-quyen',
        label: 'Ủy quyền báo cáo',
        permission: [Permissions.NursingReportsSubmit, Permissions.NursingReportsRead],
      },
    ],
  },
  {
    // Quyết định 57: khoa ghi kết quả nội kiểm đường huyết tại giường, Khoa HSH xem xét và xác nhận sổ tháng.
    path: '/noi-kiem',
    label: 'Nội kiểm đường huyết',
    icon: <ExperimentOutlined />,
    children: [
      { path: '/noi-kiem/so', label: 'Sổ nội kiểm', permission: [Permissions.QcRecord, Permissions.QcReview] },
      // Quyết định 59: giám sát nội kiểm; quyền chỉ xem dashboard (lãnh đạo, Phòng Điều dưỡng, QLCL) chỉ thấy mục này.
      {
        path: '/noi-kiem/dashboard',
        label: 'Dashboard',
        permission: [Permissions.QcRecord, Permissions.QcReview, Permissions.QcMonitor],
      },
      { path: '/noi-kiem/danh-muc', label: 'Máy đo và lô vật tư', permission: Permissions.QcManage },
    ],
  },
  {
    // Quyết định 60: khoa cận lâm sàng báo kết quả nguy cấp, khoa điều trị nhận, bác sĩ xử trí, QLCL giám sát. Màn hình theo
    // dõi tại khoa (TV) mở từ trang "Gửi đến khoa tôi", toàn màn hình (routes.tsx).
    path: '/ket-qua-nguy-cap',
    label: 'Kết quả nguy cấp',
    icon: <AlertOutlined />,
    children: [
      { path: '/ket-qua-nguy-cap/khoa-bao', label: 'Khoa tôi báo', permission: [Permissions.CriticalRecord, Permissions.CriticalMonitor] },
      {
        path: '/ket-qua-nguy-cap/khoa-nhan',
        label: 'Gửi đến khoa tôi',
        permission: [Permissions.CriticalReceive, Permissions.CriticalTreat, Permissions.CriticalMonitor],
      },
      {
        path: '/ket-qua-nguy-cap/so',
        label: 'Sổ kết quả nguy cấp',
        permission: [Permissions.CriticalRecord, Permissions.CriticalReceive, Permissions.CriticalTreat, Permissions.CriticalMonitor],
      },
      // QLCL xem mọi khoa; khoa báo, khoa nhận xem dashboard của khoa mình (quyết định 65).
      {
        path: '/ket-qua-nguy-cap/dashboard',
        label: 'Dashboard',
        permission: [Permissions.CriticalRecord, Permissions.CriticalReceive, Permissions.CriticalTreat, Permissions.CriticalMonitor],
      },
      { path: '/ket-qua-nguy-cap/danh-muc', label: 'Danh mục và cấu hình', permission: Permissions.CriticalManage },
    ],
  },
  {
    // Quyết định 70: thiết bị CNTT; quyết định 74: cả thiết bị y tế, tên nhóm menu thành "Trang thiết bị". Khoa xem thiết bị, phiếu
    // sửa chữa của khoa mình; phòng quản lý thiết bị, kỹ thuật viên, lãnh đạo xem mọi khoa. Hồ sơ tài sản (/thiet-bi/tai-san/:id), phiếu sửa chữa (/thiet-bi/sua-chua/:id), phiếu bảo trì (/thiet-bi/bao-tri/:id),
    // đợt kiểm kê (/thiet-bi/kiem-ke/:id), phiếu điều chuyển (/thiet-bi/dieu-chuyen/:id), hồ sơ thanh lý (/thiet-bi/thanh-ly/:id), trang
    // tra mã từ tem QR (/thiet-bi/ma), trang in tem, in biên bản kiểm kê, biên bản bàn giao, hồ sơ thanh lý nằm ở routes.tsx.
    path: '/thiet-bi',
    label: 'Trang thiết bị',
    icon: <ToolOutlined />,
    children: [
      // Quyết định 75: số liệu thiết bị, sửa chữa, kiểm định, bảo trì theo phạm vi khoa, lọc nhóm CNTT / Y tế.
      { path: '/thiet-bi/dashboard', label: 'Dashboard', permission: EQUIPMENT_PERMISSIONS },
      { path: '/thiet-bi/tai-san', label: 'Tài sản', permission: EQUIPMENT_PERMISSIONS },
      { path: '/thiet-bi/sua-chua', label: 'Sửa chữa', permission: EQUIPMENT_PERMISSIONS },
      { path: '/thiet-bi/bao-tri', label: 'Bảo trì định kỳ', permission: EQUIPMENT_PERMISSIONS },
      // Quyết định 74: kiểm định, hiệu chuẩn, kiểm xạ; khoa xem lịch của thiết bị khoa mình.
      // Quyết định 77: trang Kiểm định theo dõi cả hạn bảo hiểm xe.
      { path: '/thiet-bi/kiem-dinh', label: 'Kiểm định, bảo hiểm', permission: EQUIPMENT_PERMISSIONS },
      { path: '/thiet-bi/dieu-chuyen', label: 'Điều chuyển', permission: EQUIPMENT_PERMISSIONS },
      { path: '/thiet-bi/kiem-ke', label: 'Kiểm kê', permission: EQUIPMENT_STAFF_PERMISSIONS },
      { path: '/thiet-bi/thanh-ly', label: 'Thanh lý', permission: EQUIPMENT_STAFF_PERMISSIONS },
      // Quyết định 91: hao mòn tài sản cố định theo Thông tư 141/2025/TT-BTC; Phòng TCKT thao tác, phòng quản lý thiết bị và lãnh đạo xem.
      { path: '/thiet-bi/hao-mon', label: 'Hao mòn tài sản', permission: DEPRECIATION_PERMISSIONS },
      { path: '/thiet-bi/danh-muc', label: 'Danh mục và tham số', permission: Permissions.EquipmentManage },
    ],
  },
  {
    // Quyết định 81a: chấm công và nghỉ phép chung một menu (anh yêu cầu 02/12/2026). "/cham-cong" chỉ là khóa của nhóm. Nghỉ phép năm
    // (quyết định 78) giữ đường dẫn /nghi-phep/... (liên kết đã lưu vẫn mở được); đơn chi tiết (/nghi-phep/don/:id) nằm ở routes.tsx.
    path: '/cham-cong',
    label: 'Chấm công, nghỉ phép',
    icon: <CalendarOutlined />,
    children: [
      // Quyết định 81b: điểm danh vào/ra trên điện thoại; khoa theo dõi điểm danh trong ngày; Phòng TCCB cài đặt, duyệt điện thoại.
      { path: '/cham-cong/diem-danh', label: 'Điểm danh', permission: Permissions.AttendanceSelf },
      { path: '/cham-cong/cua-toi', label: 'Công của tôi', permission: Permissions.AttendanceSelf },
      // Quyết định 81c: lịch trực tháng (khoa lập, Phòng KHTH duyệt), lịch trực toàn viện, đổi trực, lịch trực của tôi.
      {
        path: '/cham-cong/lich-truc',
        label: 'Lịch trực',
        permission: [Permissions.AttendanceSelf, Permissions.DutyPlan, Permissions.DutyApprove],
      },
      {
        path: '/cham-cong/bang',
        label: 'Bảng chấm công',
        permission: [Permissions.AttendanceDepartment, Permissions.AttendanceManage],
      },
      {
        path: '/cham-cong/theo-doi-diem-danh',
        label: 'Theo dõi điểm danh',
        permission: [Permissions.AttendanceDepartment, Permissions.AttendanceManage, Permissions.AttendanceOverview],
      },
      // Quyết định 81d: khoa lập đề nghị làm thêm giờ, Trưởng khoa duyệt (Trưởng khoa làm thêm thì Ban Giám đốc duyệt), bảng tổng hợp
      // theo kỳ chấm công. Nhân viên xem làm thêm giờ của mình ở Công của tôi.
      {
        path: '/cham-cong/lam-them-gio',
        label: 'Làm thêm giờ',
        permission: OVERTIME_PERMISSIONS,
      },
      { path: '/cham-cong/tong-hop', label: 'Tổng hợp chấm công', permission: Permissions.AttendanceManage },
      // Quyết định 81e: Phòng TCCB lập, chốt bảng thu nhập tăng thêm (trang TH1, TH2) từ bảng chấm công đã duyệt; Ban Giám đốc xem, xuất file.
      {
        path: '/cham-cong/thu-nhap-tang-them',
        label: 'Thu nhập tăng thêm',
        permission: [Permissions.AttendanceManage, Permissions.AttendanceOverview],
      },
      { path: '/cham-cong/danh-muc', label: 'Danh mục chấm công', permission: Permissions.AttendanceManage },
      { path: '/cham-cong/cai-dat-diem-danh', label: 'Cài đặt điểm danh', permission: Permissions.AttendanceManage },
      { path: '/nghi-phep/don-cua-toi', label: 'Đơn nghỉ phép của tôi', permission: Permissions.LeaveRequest },
      {
        path: '/nghi-phep/duyet',
        label: 'Duyệt nghỉ phép',
        permission: [Permissions.LeaveApprove, Permissions.LeaveNursing, Permissions.LeaveManage, Permissions.LeaveDirector],
      },
      { path: '/nghi-phep/phep-nam', label: 'Phép năm', permission: [Permissions.LeaveManage, Permissions.LeaveDirector] },
    ],
  },
  {
    // Quyết định 85a: cuộc họp (mời, trả lời, cử người thay, họp mở, họp định kỳ), lịch phòng họp; Phòng HCQT duyệt đặt phòng, quản lý
    // phòng họp và nhóm mời. Quyết định 85c: việc giao sau họp. "/phong-hop" chỉ là khóa của nhóm; trang tạo, sửa, chi tiết cuộc họp
    // (/phong-hop/cua-toi/...) nằm ở routes.tsx.
    path: '/phong-hop',
    label: 'Phòng họp',
    icon: <TeamOutlined />,
    children: [
      { path: '/phong-hop/cua-toi', label: 'Cuộc họp của tôi', permission: MEETING_PARTICIPANT_PERMISSIONS },
      { path: '/phong-hop/viec-sau-hop', label: 'Việc sau họp', permission: MEETING_PARTICIPANT_PERMISSIONS },
      { path: '/phong-hop/lich-phong', label: 'Lịch phòng họp', permission: MEETING_PERMISSIONS },
      { path: '/phong-hop/diem-danh', label: 'Điểm danh họp', permission: MEETING_PARTICIPANT_PERMISSIONS },
      { path: '/phong-hop/duyet-phong', label: 'Duyệt đặt phòng', permission: Permissions.MeetingsManage },
      { path: '/phong-hop/danh-muc', label: 'Phòng họp và nhóm mời', permission: Permissions.MeetingsManage },
    ],
  },
  // Quyết định 93: giao soạn văn bản, trình ký từng bước, văn thư ban hành; trang chi tiết hồ sơ (/trinh-ky/:id) nằm ở routes.tsx.
  { path: '/trinh-ky', label: 'Trình ký văn bản', icon: <FileDoneOutlined />, permission: DOCUMENT_PERMISSIONS },
  // Nhật ký ghi thao tác của mọi phân hệ nên đứng riêng, cạnh Quản trị (quyết định 62), trong nhóm Hệ thống (quyết định 73).
  { path: '/nhat-ky', label: 'Nhật ký hệ thống', section: 'system', icon: <AuditOutlined />, permission: Permissions.AuditRead },
  {
    path: '/quan-tri',
    label: 'Quản trị',
    section: 'system',
    icon: <SettingOutlined />,
    children: [
      { path: '/quan-tri/nguoi-dung', label: 'Người dùng', permission: Permissions.UsersRead },
      { path: '/quan-tri/vai-tro', label: 'Vai trò và quyền', permission: Permissions.RolesManage },
      { path: '/quan-tri/khoa-phong', label: 'Khoa/phòng', permission: Permissions.DepartmentsManage },
      { path: '/quan-tri/cau-hinh', label: 'Cấu hình hệ thống', permission: Permissions.SettingsManage },
      // Quyết định 53: chế độ bảo trì.
      { path: '/quan-tri/bao-tri', label: 'Bảo trì hệ thống', permission: Permissions.SystemMaintenance },
      // Quyết định 144: thông báo hiện cho toàn hệ thống.
      { path: '/quan-tri/thong-bao', label: 'Thông báo hệ thống', permission: Permissions.AnnouncementsManage },
      // Quyết định 149: xem tài khoản HIS và quyền của từng tài khoản.
      { path: '/quan-tri/tai-khoan-his', label: 'Tài khoản HIS', permission: Permissions.HisAccountsRead },
      // Quyết định 49: phân công kiểm thử tính năng mới, báo cáo kiểm thử.
      { path: '/quan-tri/kiem-thu', label: 'Phân công kiểm thử', permission: Permissions.TestingManage },
    ],
  },
  // Quyết định 79: hướng dẫn sử dụng trong phần mềm, ai đăng nhập cũng mở được (không cần quyền riêng). Trang chỉ hiện phần, mục
  // hướng dẫn của tính năng tài khoản được cấp quyền (quyết định 122, features/help/helpAccess.ts); tài khoản đơn vị gửi mẫu chỉ thấy
  // phần hướng dẫn của mình (quyết định 118).
  { path: '/ho-tro', label: 'Hỗ trợ', section: 'system', icon: <QuestionCircleOutlined /> },
]

/** Lọc menu theo quyền và tính năng máy chủ đã có; bỏ nhóm không còn mục con nào. */
export function filterNavItems(
  items: NavItem[],
  hasPermission: (permission: string) => boolean,
  features: Pick<Features, NavFeature> = {},
): NavItem[] {
  return items.flatMap((item) => {
    if (item.feature && !features[item.feature]) {
      return []
    }
    if (item.permission && !hasAnyPermission(item.permission, hasPermission)) {
      return []
    }
    if (!item.children) {
      return [item]
    }
    const children = filterNavItems(item.children, hasPermission, features)
    return children.length > 0 ? [{ ...item, children }] : []
  })
}

/** Danh sách phẳng các mục có trang riêng (bỏ nhóm cha). */
export function flattenNavItems(items: NavItem[] = navItems): NavItem[] {
  return items.flatMap((item) => (item.children ? flattenNavItems(item.children) : [item]))
}

/** Trang đang mở là trang của mục menu hoặc trang con của nó (/mau-phieu/... thuộc /mau-phieu, /bao-cao-x thì không). */
export function matchesNavPath(path: string, pathname: string): boolean {
  return path === '/' ? pathname === '/' : pathname === path || pathname.startsWith(`${path}/`)
}

/** Mục menu đang chọn: mục có đường dẫn dài nhất khớp với trang đang mở. */
export function selectedNavKey(items: NavItem[], pathname: string): string {
  return (
    flattenNavItems(items)
      .map((item) => item.path)
      .filter((path) => matchesNavPath(path, pathname))
      .sort((a, b) => b.length - a.length)[0] ?? pathname
  )
}

/** Nhóm mở sẵn trên menu: nhóm chứa trang đang mở. */
export function openNavKeys(items: NavItem[], pathname: string): string[] {
  return items
    .filter((item) => item.children?.some((child) => matchesNavPath(child.path, pathname)))
    .map((item) => item.path)
}

/**
 * Đường dẫn vị trí trên thanh trên (quyết định 73): nhóm menu (nếu có) rồi mục menu của trang đang mở; trang con (hồ sơ, phiếu…)
 * thuộc mục menu của nó. Trang không thuộc mục menu nào (tài khoản của tôi, …) thì rỗng.
 */
export function navTrail(items: NavItem[], pathname: string): NavItem[] {
  const key = selectedNavKey(items, pathname)
  for (const item of items) {
    if (!item.children && item.path === key) {
      return [item]
    }
    const child = item.children?.find((c) => c.path === key)
    if (child) {
      return [item, child]
    }
  }
  return []
}
