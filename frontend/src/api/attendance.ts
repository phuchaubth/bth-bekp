import { keepPreviousData, useQuery } from '@tanstack/react-query'
import { apiGetFile, apiRequest } from './http'

/**
 * Chấm công (quyết định 81a): danh mục ký hiệu, ngày lễ, kỳ chấm công (từ ngày 21 tháng trước đến ngày 20, Phòng TCCB đổi được);
 * bảng chấm công của khoa theo tháng (mỗi ngày hai ô Sáng, Chiều; người chấm công ghi, gửi Phòng TCCB duyệt); công của tôi (xác nhận
 * công hằng ngày, đề nghị sửa công); xuất Excel theo mẫu của Phòng TCCB.
 */
export type AttendanceCategory =
  | 'TimeWork'
  | 'Duty24'
  | 'DutyShift'
  | 'CompensatoryRest'
  | 'PaidPersonalLeave'
  | 'PaidOther'
  | 'StudyNoWork'
  | 'UnpaidLeave'
  | 'SocialInsurance'
  | 'NotCounted'
export type AttendanceDayKind = 'Any' | 'Weekday' | 'Weekend' | 'Holiday'
export type AttendanceHalf = 'Morning' | 'Afternoon'
/** Punch: ô tính theo điểm danh vào/ra (quyết định 81b); Duty: theo lịch trực đã duyệt (quyết định 81c). */
export type AttendanceCellSource = 'Default' | 'Holiday' | 'Leave' | 'Manual' | 'Punch' | 'Duty'
export type AttendanceSheetStatus = 'Draft' | 'Submitted' | 'Approved'
export type AttendanceCorrectionPart = 'Morning' | 'Afternoon' | 'WholeDay'
export type AttendanceCorrectionStatus = 'Pending' | 'Approved' | 'Rejected' | 'Cancelled'

/** Cột tổng của mẫu bảng chấm công mà ký hiệu được tính vào. */
export const ATTENDANCE_CATEGORY_LABELS: Record<AttendanceCategory, string> = {
  TimeWork: 'Ngày công hưởng lương thời gian',
  Duty24: 'Trực 24/24',
  DutyShift: 'Trực ca 1, 2 và trực hành chánh',
  CompensatoryRest: 'Nghỉ bù, bù lễ',
  PaidPersonalLeave: 'Nghỉ việc riêng hưởng nguyên lương (phép)',
  PaidOther: 'Hội nghị, công tác, ngày lễ, học có tham gia công tác',
  StudyNoWork: 'Đi học không làm việc',
  UnpaidLeave: 'Nghỉ việc riêng không lương',
  SocialInsurance: 'Nghỉ hưởng BHXH',
  NotCounted: 'Không tính công',
}

export const ATTENDANCE_DAY_KIND_LABELS: Record<AttendanceDayKind, string> = {
  Any: 'Mọi ngày',
  Weekday: 'Ngày thường',
  Weekend: 'Cuối tuần',
  Holiday: 'Ngày lễ',
}

export const ATTENDANCE_SHEET_STATUS_LABELS: Record<AttendanceSheetStatus, string> = {
  Draft: 'Khoa đang chấm',
  Submitted: 'Đã gửi Phòng TCCB',
  Approved: 'Phòng TCCB đã duyệt',
}

export const ATTENDANCE_SHEET_STATUS_COLORS: Record<AttendanceSheetStatus, string> = {
  Draft: 'processing',
  Submitted: 'gold',
  Approved: 'success',
}

export const ATTENDANCE_PART_LABELS: Record<AttendanceCorrectionPart, string> = {
  Morning: 'Buổi sáng',
  Afternoon: 'Buổi chiều',
  WholeDay: 'Cả ngày',
}

export const ATTENDANCE_CORRECTION_STATUS_LABELS: Record<AttendanceCorrectionStatus, string> = {
  Pending: 'Chờ duyệt',
  Approved: 'Đã duyệt',
  Rejected: 'Không duyệt',
  Cancelled: 'Đã hủy',
}

export const ATTENDANCE_CORRECTION_STATUS_COLORS: Record<AttendanceCorrectionStatus, string> = {
  Pending: 'gold',
  Approved: 'success',
  Rejected: 'error',
  Cancelled: 'default',
}

export interface AttendanceSymbol {
  id: string
  code: string
  name: string
  category: AttendanceCategory
  hazard: boolean
  /** Mã gốc của nhóm biến thể theo ngày (T, N, Đ, HC); null nếu ký hiệu không đổi theo ngày. */
  family: string | null
  dayKind: AttendanceDayKind
  sortOrder: number
  isActive: boolean
  /** Mức hưởng thu nhập tăng thêm khi nghỉ ký hiệu này cả kỳ (0 đến 1; quyết định 81e); null là không áp dụng. */
  fullPeriodBonusRate: number | null
}

export interface AttendanceSymbolInput {
  /** Chỉ dùng khi thêm: mã không đổi sau khi tạo. */
  code: string | null
  name: string
  category: AttendanceCategory
  hazard: boolean
  family: string | null
  dayKind: AttendanceDayKind
  sortOrder: number
  isActive: boolean
  /** Chỉ ký hiệu không tính thu nhập tăng thêm (đi học không làm việc, nghỉ không lương, hưởng BHXH); sửa mà không gửi là xóa. */
  fullPeriodBonusRate: number | null
}

/** Cột tổng của ký hiệu không tính thu nhập tăng thêm: chỉ các ký hiệu này đặt được mức hưởng khi nghỉ cả kỳ. */
export const ATTENDANCE_BONUS_EXCLUDED_CATEGORIES: AttendanceCategory[] = ['StudyNoWork', 'UnpaidLeave', 'SocialInsurance']

export interface AttendanceHoliday {
  id: string
  date: string
  name: string
}

export interface AttendanceSettings {
  /** Ngày bắt đầu kỳ chấm công (1–28): 21 là từ ngày 21 tháng trước đến ngày 20 tháng này; 1 là tháng dương lịch. */
  periodStartDay: number
}

export interface AttendanceDay {
  date: string
  kind: AttendanceDayKind
}

export interface AttendanceCell {
  code: string | null
  source: AttendanceCellSource
  /** Ô của ngày nghỉ phép đã duyệt: không chấm công được. */
  locked: boolean
}

/** Các cột tổng của mẫu (đơn vị: ngày công). */
export interface AttendanceTotals {
  timeWork: number
  duty24: number
  dutyShift: number
  compensatoryRest: number
  paidPersonalLeave: number
  paidOther: number
  studyNoWork: number
  unpaidLeave: number
  socialInsurance: number
  hazard: number
  paid: number
  unpaid: number
  notCountedForBonus: number
  mealAllowance: number
}

export interface AttendanceRow {
  userId: string
  fullName: string
  title: string | null
  /** Theo thứ tự ngày, mỗi ngày Sáng rồi Chiều. */
  cells: AttendanceCell[]
  totals: AttendanceTotals
}

export interface AttendanceConfirmationSummary {
  userId: string
  confirmed: number
  late: number
  missing: number
}

export interface AttendanceSheet {
  id: string
  departmentId: string
  departmentName: string
  year: number
  month: number
  fromDate: string
  toDate: string
  status: AttendanceSheetStatus
  submittedByName: string | null
  submittedAtUtc: string | null
  approvedByName: string | null
  approvedAtUtc: string | null
  returnedByName: string | null
  returnedAtUtc: string | null
  returnReason: string | null
  days: AttendanceDay[]
  rows: AttendanceRow[]
  confirmations: AttendanceConfirmationSummary[]
  canEdit: boolean
  canSubmit: boolean
  canApprove: boolean
  canReturn: boolean
  /** Ngày bắt đầu tính công theo điểm danh (quyết định 81b); null là chưa dùng điểm danh. */
  punchFromDate: string | null
  punchSummaries: AttendancePunchSummary[]
}

export interface AttendanceSheetListItem {
  departmentId: string
  departmentName: string
  sheetId: string | null
  status: AttendanceSheetStatus | null
  memberCount: number
  submittedAtUtc: string | null
  approvedAtUtc: string | null
  returnReason: string | null
}

export interface AttendanceSheetList {
  year: number
  month: number
  fromDate: string
  toDate: string
  items: AttendanceSheetListItem[]
}

/** Ghi một ô: `clear` bỏ ô đã ghi (về giá trị mặc định); không thì ghi `code` (null là để trống ô). */
export interface AttendanceMarkInput {
  userId: string
  date: string
  half: AttendanceHalf
  code: string | null
  clear?: boolean
}

export interface AttendanceStaff {
  userId: string
  fullName: string
  title: string | null
  departmentId: string | null
  departmentName: string | null
}

export interface AttendanceMeDay {
  date: string
  kind: AttendanceDayKind
  morning: string | null
  afternoon: string | null
  /** Cả ngày nghỉ phép đã duyệt. */
  onLeave: boolean
  needsConfirmation: boolean
  /** Hạn xác nhận: hết ngày làm việc tiếp theo. */
  deadline: string
  confirmedAtUtc: string | null
  late: boolean
  /** Điểm danh của ngày; null khi chưa dùng điểm danh và ngày không có lượt điểm danh nào. */
  punch: AttendancePunchDay | null
  /** Thiếu điểm danh mà ô vẫn để trống theo điểm danh (chưa có ký hiệu khác, chưa sửa công): cần đề nghị sửa công. */
  punchMissing: boolean
}

export interface AttendanceCorrection {
  id: string
  userId: string
  requestedByName: string
  departmentId: string
  departmentName: string
  date: string
  part: AttendanceCorrectionPart
  /** Ký hiệu hai buổi lúc đề nghị, dạng "X/X". */
  currentCodes: string
  requestedCode: string
  reason: string
  status: AttendanceCorrectionStatus
  createdAtUtc: string
  decidedByName: string | null
  decisionNote: string | null
  decidedAtUtc: string | null
  canCancel: boolean
  canDecide: boolean
}

export interface AttendanceMe {
  year: number
  month: number
  fromDate: string
  toDate: string
  departmentId: string | null
  departmentName: string | null
  /** Trạng thái bảng chấm công của khoa; null khi khoa chưa tạo bảng (đang hiện công mặc định). */
  sheetStatus: AttendanceSheetStatus | null
  days: AttendanceMeDay[]
  totals: AttendanceTotals
  corrections: AttendanceCorrection[]
  punchFromDate: string | null
  explanations: AttendanceExplanation[]
}

export interface AttendanceCorrectionInput {
  date: string
  part: AttendanceCorrectionPart
  code: string
  reason: string
}

// ----- Điểm danh vào/ra (quyết định 81b) -----

export type AttendancePunchMethod = 'Qr' | 'Phone'
export type AttendanceDeviceStatus = 'Pending' | 'Approved' | 'Rejected' | 'Revoked'
export type AttendanceSaturday = 'None' | 'Morning' | 'FullDay'
export type AttendanceExplanationKind = 'Late' | 'Early'
export type AttendanceExplanationStatus = 'Pending' | 'Accepted' | 'Rejected'
export type AttendancePunchDayStatus = 'NotRequired' | 'Upcoming' | 'InProgress' | 'NoPunch' | 'MissingOut' | 'MissingIn' | 'Complete'

export const ATTENDANCE_PUNCH_METHOD_LABELS: Record<AttendancePunchMethod, string> = {
  Qr: 'Quét mã QR',
  Phone: 'Bấm trên điện thoại',
}

export const ATTENDANCE_DEVICE_STATUS_LABELS: Record<AttendanceDeviceStatus, string> = {
  Pending: 'Chờ Phòng TCCB duyệt',
  Approved: 'Đã duyệt',
  Rejected: 'Không duyệt',
  Revoked: 'Đã gỡ',
}

export const ATTENDANCE_DEVICE_STATUS_COLORS: Record<AttendanceDeviceStatus, string> = {
  Pending: 'gold',
  Approved: 'success',
  Rejected: 'error',
  Revoked: 'default',
}

export const ATTENDANCE_SATURDAY_LABELS: Record<AttendanceSaturday, string> = {
  None: 'Không làm thứ Bảy',
  Morning: 'Làm sáng thứ Bảy',
  FullDay: 'Làm cả ngày thứ Bảy',
}

export const ATTENDANCE_EXPLANATION_KIND_LABELS: Record<AttendanceExplanationKind, string> = {
  Late: 'Đi trễ',
  Early: 'Về sớm',
}

export const ATTENDANCE_EXPLANATION_STATUS_LABELS: Record<AttendanceExplanationStatus, string> = {
  Pending: 'Chờ duyệt giải trình',
  Accepted: 'Đã chấp nhận giải trình',
  Rejected: 'Không chấp nhận giải trình',
}

/**
 * Giải trình, đề nghị sửa công của chính mình đang chờ duyệt (quyết định 88): không ai tự duyệt được; người chấm công khác, Trưởng khoa
 * của khoa/phòng hoặc Phòng TCCB duyệt.
 */
export const ATTENDANCE_OWN_REQUEST_HINT = 'Của bạn: người chấm công khác, Trưởng khoa hoặc Phòng TCCB duyệt.'

export const ATTENDANCE_EXPLANATION_STATUS_COLORS: Record<AttendanceExplanationStatus, string> = {
  Pending: 'gold',
  Accepted: 'success',
  Rejected: 'error',
}

export const ATTENDANCE_PUNCH_DAY_LABELS: Record<AttendancePunchDayStatus, string> = {
  NotRequired: 'Không cần điểm danh',
  Upcoming: 'Chưa đến ngày',
  InProgress: 'Trong ngày',
  NoPunch: 'Không điểm danh',
  MissingOut: 'Thiếu giờ ra',
  MissingIn: 'Thiếu giờ vào',
  Complete: 'Đủ giờ vào, ra',
}

export const ATTENDANCE_PUNCH_DAY_COLORS: Record<AttendancePunchDayStatus, string> = {
  NotRequired: 'default',
  Upcoming: 'default',
  InProgress: 'processing',
  NoPunch: 'error',
  MissingOut: 'warning',
  MissingIn: 'warning',
  Complete: 'success',
}

export interface AttendanceCampus {
  id: string
  name: string
  /** Giờ dạng "HH:mm". */
  morningStart: string
  morningEnd: string
  afternoonStart: string
  afternoonEnd: string
  graceMinutes: number
  sortOrder: number
  /** Số khoa/phòng đang thuộc cơ sở này. */
  departmentCount: number
}

export interface AttendanceCampusInput {
  name: string
  morningStart: string
  morningEnd: string
  afternoonStart: string
  afternoonEnd: string
  graceMinutes: number
  sortOrder: number
}

export interface AttendanceDepartmentRule {
  departmentId: string
  departmentName: string
  isActive: boolean
  /** Cơ sở đã gán; null là chưa gán (dùng cơ sở đầu danh mục). */
  campusId: string | null
  /** Cơ sở đang áp dụng. */
  campusName: string | null
  saturday: AttendanceSaturday
}

export interface AttendanceExemption {
  userId: string
  fullName: string
  departmentName: string | null
  note: string | null
  createdByName: string
  createdAtUtc: string
}

export interface AttendancePunchSettings {
  punchFromDate: string | null
  /** Quản trị đã khai báo dải mạng của bệnh viện (không có thì chưa điểm danh được). */
  networksConfigured: boolean
}

export interface AttendanceDevice {
  id: string
  userId: string
  fullName: string
  departmentName: string | null
  name: string
  status: AttendanceDeviceStatus
  registeredAtUtc: string
  registeredFromAddress: string | null
  decidedByName: string | null
  decisionNote: string | null
  decidedAtUtc: string | null
}

export interface AttendanceDeviceRegistration {
  device: AttendanceDevice
  /** Khóa cấp cho điện thoại, chỉ trả về một lần: lưu trên trình duyệt của điện thoại. */
  token: string
}

export interface AttendancePunchItem {
  occurredAtUtc: string
  /** Giờ bệnh viện "HH:mm:ss". */
  time: string
  method: AttendancePunchMethod
  departmentId: string | null
  departmentName: string | null
}

export interface AttendanceExplanation {
  id: string
  userId: string
  requestedByName: string
  departmentId: string
  departmentName: string
  date: string
  kind: AttendanceExplanationKind
  minutes: number
  reason: string
  status: AttendanceExplanationStatus
  createdAtUtc: string
  decidedByName: string | null
  decisionNote: string | null
  decidedAtUtc: string | null
  canDecide: boolean
}

export interface AttendancePunchDay {
  date: string
  status: AttendancePunchDayStatus
  in: string | null
  out: string | null
  morningPresent: boolean
  afternoonPresent: boolean
  lateMinutes: number
  earlyMinutes: number
  lateBeyondGrace: boolean
  earlyBeyondGrace: boolean
  lateExplanation: AttendanceExplanation | null
  earlyExplanation: AttendanceExplanation | null
}

export interface AttendancePunchResult {
  punch: AttendancePunchItem
  /** Bấm lại trong vòng 1 phút: không ghi thêm lượt. */
  duplicate: boolean
  day: AttendancePunchDay
}

export interface AttendancePunchMe {
  today: string
  serverTimeUtc: string
  canPunch: boolean
  networksConfigured: boolean
  insideNetwork: boolean
  punchFromDate: string | null
  exempt: boolean
  device: AttendanceDevice | null
  /** Điện thoại đang mở trang là điện thoại đã đăng ký. */
  thisDevice: boolean
  campusName: string | null
  morningStart: string
  morningEnd: string
  afternoonStart: string
  afternoonEnd: string
  graceMinutes: number
  requiredHalves: AttendanceHalf[]
  day: AttendancePunchDay
  punches: AttendancePunchItem[]
}

export interface AttendanceQrInput {
  departmentId: string
  step: number
  code: string
  /** Số thứ tự mã trong bước 30 giây (mã dùng một lần, quyết định 94); mã cũ không có thì 0. */
  seq: number
}

export interface AttendanceStationCode {
  departmentId: string
  departmentName: string
  step: number
  code: string
  expiresAtUtc: string
  serverTimeUtc: string
  stepSeconds: number
  /** Số thứ tự mã trong bước: tăng ngay khi có người điểm danh bằng mã đang hiện (quyết định 94). */
  seq: number
}

/**
 * Một nhân viên trên thẻ Bảng điểm danh. `group`, `notDueYet`, `reasons` tính như Dashboard (quyết định 90): vắng có lý do khi chưa
 * điểm danh và mọi buổi phải làm đều có lý do (nghỉ phép, lịch trực, người chấm công ghi); chưa đến giờ làm khi hôm nay chưa đến giờ
 * buổi phải làm đầu tiên không có lý do.
 */
export interface AttendancePunchBoardRow {
  userId: string
  fullName: string
  title: string | null
  exempt: boolean
  day: AttendancePunchDay
  punches: AttendancePunchItem[]
  group: AttendancePresenceGroup
  notDueYet: boolean
  reasons: AttendanceDashboardReason[]
}

export interface AttendancePunchBoard {
  departmentId: string
  departmentName: string
  date: string
  punchFromDate: string | null
  rows: AttendancePunchBoardRow[]
}

/** Điểm danh trong kỳ của một người trên bảng chấm công (đến hôm nay). */
export interface AttendancePunchSummary {
  userId: string
  lateDays: number
  earlyDays: number
  /** Số lần trễ, sớm chưa được chấp nhận giải trình. */
  unaccepted: number
  /** Số ngày thiếu điểm danh (không điểm danh, chỉ một lần) chưa được sửa công. */
  incomplete: number
}

/** Nhóm của một nhân viên trong ngày trên dashboard chấm công (quyết định 89). */
export type AttendancePresenceGroup = 'NotRequired' | 'Present' | 'Excused' | 'Missing'

/**
 * Số liệu một ngày của dashboard chấm công: số nhân viên, phải điểm danh, đã vào (trong đó đi trễ, về sớm quá số phút cho phép), vắng
 * có lý do, chưa điểm danh (trong đó chưa đến giờ làm); tỉ lệ có mặt (%) = đã vào ÷ (phải điểm danh − vắng có lý do), null khi không
 * ai phải có mặt.
 */
export interface AttendanceDashboardTotals {
  staff: number
  required: number
  present: number
  late: number
  early: number
  excused: number
  missing: number
  notDueYet: number
  rate: number | null
}

export interface AttendanceDashboardDepartment {
  departmentId: string
  departmentName: string
  totals: AttendanceDashboardTotals
}

/** Lý do vắng một buổi: ký hiệu, tên, nguồn (đơn nghỉ phép, lịch trực, người chấm công ghi). */
export interface AttendanceDashboardReason {
  half: AttendanceHalf
  code: string
  name: string
  source: AttendanceCellSource
}

export interface AttendanceDashboardPerson {
  userId: string
  fullName: string
  title: string | null
  group: AttendancePresenceGroup
  exempt: boolean
  late: boolean
  early: boolean
  notDueYet: boolean
  status: AttendancePunchDayStatus
  in: string | null
  out: string | null
  lateMinutes: number
  earlyMinutes: number
  reasons: AttendanceDashboardReason[]
}

/** Một lượt trong nhật ký điểm danh: lượt vào hay ra, nơi quét mã QR (hoặc bấm trên điện thoại), trễ ở lượt vào, sớm ở lượt ra cuối. */
export interface AttendanceDashboardLogEntry {
  occurredAtUtc: string
  /** Giờ bệnh viện "HH:mm:ss". */
  time: string
  userId: string
  fullName: string
  homeDepartmentId: string | null
  homeDepartmentName: string | null
  isIn: boolean
  method: AttendancePunchMethod
  punchDepartmentId: string | null
  punchDepartmentName: string | null
  lateMinutes: number
  earlyMinutes: number
}

/** Dashboard một ngày: toàn viện (departmentId null, kèm bảng các khoa/phòng) hoặc một khoa/phòng (kèm nhân viên). */
export interface AttendanceDashboard {
  departmentId: string | null
  departmentName: string | null
  date: string
  isToday: boolean
  punchFromDate: string | null
  generatedAtUtc: string
  totals: AttendanceDashboardTotals
  departments: AttendanceDashboardDepartment[]
  people: AttendanceDashboardPerson[]
  log: AttendanceDashboardLogEntry[]
  logTotal: number
}

export interface AttendanceDashboardTrend {
  departmentId: string | null
  days: { date: string; totals: AttendanceDashboardTotals }[]
}

/** Dashboard hôm nay tự làm mới mỗi 15 giây (quyết định 89); ngày đã qua không tự làm mới. */
export const ATTENDANCE_DASHBOARD_REFRESH_MS = 15_000

/** Xu hướng 7 ngày của hôm nay đổi chậm: làm mới mỗi phút. */
export const ATTENDANCE_DASHBOARD_TREND_REFRESH_MS = 60_000

/** Nguồn của lý do vắng. */
export const ATTENDANCE_REASON_SOURCE_LABELS: Partial<Record<AttendanceCellSource, string>> = {
  Leave: 'đơn nghỉ phép',
  Duty: 'lịch trực',
  Manual: 'người chấm công ghi',
}

export interface AttendanceExplanationInput {
  date: string
  kind: AttendanceExplanationKind
  reason: string
}

/** Header điện thoại gửi khóa đã cấp lúc đăng ký. */
export const ATTENDANCE_DEVICE_HEADER = 'X-Attendance-Device'

const deviceHeaders = (token: string | null): Record<string, string> | undefined =>
  token ? { [ATTENDANCE_DEVICE_HEADER]: token } : undefined

const base = '/api/v1/attendance'

const monthQuery = (year?: number, month?: number) => (year && month ? `?year=${year}&month=${month}` : '')

export const attendanceApi = {
  symbols: (signal?: AbortSignal) => apiRequest<AttendanceSymbol[]>(`${base}/symbols`, { signal }),
  createSymbol: (input: AttendanceSymbolInput) => apiRequest<AttendanceSymbol>(`${base}/symbols`, { method: 'POST', body: input }),
  updateSymbol: (id: string, input: AttendanceSymbolInput) =>
    apiRequest<AttendanceSymbol>(`${base}/symbols/${id}`, { method: 'PUT', body: input }),
  holidays: (year: number, signal?: AbortSignal) => apiRequest<AttendanceHoliday[]>(`${base}/holidays?year=${year}`, { signal }),
  addHoliday: (date: string, name: string) => apiRequest<AttendanceHoliday>(`${base}/holidays`, { method: 'POST', body: { date, name } }),
  deleteHoliday: (id: string) => apiRequest<void>(`${base}/holidays/${id}`, { method: 'DELETE' }),
  settings: (signal?: AbortSignal) => apiRequest<AttendanceSettings>(`${base}/settings`, { signal }),
  updateSettings: (settings: AttendanceSettings) => apiRequest<AttendanceSettings>(`${base}/settings`, { method: 'PUT', body: settings }),
  sheets: (year: number, month: number, signal?: AbortSignal) =>
    apiRequest<AttendanceSheetList>(`${base}/sheets?year=${year}&month=${month}`, { signal }),
  sheet: (departmentId: string, year: number, month: number, signal?: AbortSignal) =>
    apiRequest<AttendanceSheet>(`${base}/sheets/${departmentId}/${year}/${month}`, { signal }),
  createSheet: (departmentId: string, year: number, month: number) =>
    apiRequest<AttendanceSheet>(`${base}/sheets`, { method: 'POST', body: { departmentId, year, month } }),
  setMarks: (sheetId: string, cells: AttendanceMarkInput[]) =>
    apiRequest<AttendanceSheet>(`${base}/sheets/${sheetId}/marks`, { method: 'PUT', body: { cells } }),
  staff: (search: string, signal?: AbortSignal) =>
    apiRequest<AttendanceStaff[]>(`${base}/staff?search=${encodeURIComponent(search)}`, { signal }),
  addMember: (sheetId: string, userId: string) =>
    apiRequest<AttendanceSheet>(`${base}/sheets/${sheetId}/members`, { method: 'POST', body: { userId } }),
  removeMember: (sheetId: string, userId: string) =>
    apiRequest<AttendanceSheet>(`${base}/sheets/${sheetId}/members/${userId}`, { method: 'DELETE' }),
  reorderMembers: (sheetId: string, userIds: string[]) =>
    apiRequest<AttendanceSheet>(`${base}/sheets/${sheetId}/members/order`, { method: 'PUT', body: { userIds } }),
  refreshMembers: (sheetId: string) => apiRequest<AttendanceSheet>(`${base}/sheets/${sheetId}/members/refresh`, { method: 'POST' }),
  submit: (sheetId: string) => apiRequest<AttendanceSheet>(`${base}/sheets/${sheetId}/submit`, { method: 'POST' }),
  approve: (sheetId: string) => apiRequest<AttendanceSheet>(`${base}/sheets/${sheetId}/approve`, { method: 'POST' }),
  returnSheet: (sheetId: string, reason: string) =>
    apiRequest<AttendanceSheet>(`${base}/sheets/${sheetId}/return`, { method: 'POST', body: { reason } }),
  exportSheet: (departmentId: string, year: number, month: number) => apiGetFile(`${base}/sheets/${departmentId}/${year}/${month}/export`),
  exportMonth: (year: number, month: number) => apiGetFile(`${base}/sheets/export?year=${year}&month=${month}`),
  me: (year?: number, month?: number, signal?: AbortSignal) => apiRequest<AttendanceMe>(`${base}/me${monthQuery(year, month)}`, { signal }),
  confirm: (date: string) => apiRequest<AttendanceMe>(`${base}/me/confirmations`, { method: 'POST', body: { date } }),
  createCorrection: (input: AttendanceCorrectionInput) =>
    apiRequest<AttendanceCorrection>(`${base}/me/corrections`, { method: 'POST', body: input }),
  corrections: (status: AttendanceCorrectionStatus | null, signal?: AbortSignal) =>
    apiRequest<AttendanceCorrection[]>(`${base}/corrections${status ? `?status=${status}` : ''}`, { signal }),
  approveCorrection: (id: string, note: string | null) =>
    apiRequest<AttendanceCorrection>(`${base}/corrections/${id}/approve`, { method: 'POST', body: { note } }),
  rejectCorrection: (id: string, note: string) =>
    apiRequest<AttendanceCorrection>(`${base}/corrections/${id}/reject`, { method: 'POST', body: { note } }),
  cancelCorrection: (id: string) => apiRequest<AttendanceCorrection>(`${base}/corrections/${id}/cancel`, { method: 'POST' }),
  campuses: (signal?: AbortSignal) => apiRequest<AttendanceCampus[]>(`${base}/campuses`, { signal }),
  createCampus: (input: AttendanceCampusInput) => apiRequest<AttendanceCampus>(`${base}/campuses`, { method: 'POST', body: input }),
  updateCampus: (id: string, input: AttendanceCampusInput) =>
    apiRequest<AttendanceCampus>(`${base}/campuses/${id}`, { method: 'PUT', body: input }),
  deleteCampus: (id: string) => apiRequest<boolean>(`${base}/campuses/${id}`, { method: 'DELETE' }),
  departmentRules: (signal?: AbortSignal) => apiRequest<AttendanceDepartmentRule[]>(`${base}/departments`, { signal }),
  updateDepartmentRule: (departmentId: string, campusId: string | null, saturday: AttendanceSaturday) =>
    apiRequest<AttendanceDepartmentRule>(`${base}/departments/${departmentId}`, { method: 'PUT', body: { campusId, saturday } }),
  exemptions: (signal?: AbortSignal) => apiRequest<AttendanceExemption[]>(`${base}/exemptions`, { signal }),
  addExemption: (userId: string, note: string | null) =>
    apiRequest<AttendanceExemption>(`${base}/exemptions`, { method: 'POST', body: { userId, note } }),
  removeExemption: (userId: string) => apiRequest<boolean>(`${base}/exemptions/${userId}`, { method: 'DELETE' }),
  punchSettings: (signal?: AbortSignal) => apiRequest<AttendancePunchSettings>(`${base}/punch-settings`, { signal }),
  updatePunchSettings: (punchFromDate: string | null) =>
    apiRequest<AttendancePunchSettings>(`${base}/punch-settings`, { method: 'PUT', body: { punchFromDate } }),
  devices: (status: AttendanceDeviceStatus | null, signal?: AbortSignal) =>
    apiRequest<AttendanceDevice[]>(`${base}/devices${status ? `?status=${status}` : ''}`, { signal }),
  approveDevice: (id: string) => apiRequest<AttendanceDevice>(`${base}/devices/${id}/approve`, { method: 'POST' }),
  rejectDevice: (id: string, note: string) =>
    apiRequest<AttendanceDevice>(`${base}/devices/${id}/reject`, { method: 'POST', body: { note } }),
  revokeDevice: (id: string, note: string | null) =>
    apiRequest<AttendanceDevice>(`${base}/devices/${id}/revoke`, { method: 'POST', body: { note } }),
  registerDevice: (name: string) =>
    apiRequest<AttendanceDeviceRegistration>(`${base}/me/device`, { method: 'POST', body: { name } }),
  revokeMyDevice: (id: string) => apiRequest<AttendanceDevice>(`${base}/me/device/${id}`, { method: 'DELETE' }),
  myPunch: (deviceToken: string | null, signal?: AbortSignal) =>
    apiRequest<AttendancePunchMe>(`${base}/me/punch`, { signal, headers: deviceHeaders(deviceToken) }),
  punch: (deviceToken: string | null, qr: AttendanceQrInput | null) =>
    apiRequest<AttendancePunchResult>(`${base}/me/punch`, { method: 'POST', body: { qr }, headers: deviceHeaders(deviceToken) }),
  stationCode: (signal?: AbortSignal) => apiRequest<AttendanceStationCode>(`${base}/station/code`, { signal }),
  board: (departmentId: string, date: string, signal?: AbortSignal) =>
    apiRequest<AttendancePunchBoard>(`${base}/board?departmentId=${departmentId}&date=${date}`, { signal }),
  dashboard: (departmentId: string | null, date: string, signal?: AbortSignal) =>
    apiRequest<AttendanceDashboard>(`${base}/dashboard?${departmentId ? `departmentId=${departmentId}&` : ''}date=${date}`, { signal }),
  dashboardTrend: (departmentId: string | null, date: string, signal?: AbortSignal) =>
    apiRequest<AttendanceDashboardTrend>(`${base}/dashboard/trend?${departmentId ? `departmentId=${departmentId}&` : ''}date=${date}`, { signal }),
  explain: (input: AttendanceExplanationInput) =>
    apiRequest<AttendanceExplanation>(`${base}/me/explanations`, { method: 'POST', body: input }),
  explanations: (status: AttendanceExplanationStatus | null, signal?: AbortSignal) =>
    apiRequest<AttendanceExplanation[]>(`${base}/explanations${status ? `?status=${status}` : ''}`, { signal }),
  acceptExplanation: (id: string, note: string | null) =>
    apiRequest<AttendanceExplanation>(`${base}/explanations/${id}/accept`, { method: 'POST', body: { note } }),
  rejectExplanation: (id: string, note: string) =>
    apiRequest<AttendanceExplanation>(`${base}/explanations/${id}/reject`, { method: 'POST', body: { note } }),
}

export const attendanceKeys = {
  all: ['attendance'] as const,
  symbols: ['attendance', 'symbols'] as const,
  holidays: (year: number) => ['attendance', 'holidays', year] as const,
  settings: ['attendance', 'settings'] as const,
  sheets: (year: number, month: number) => ['attendance', 'sheets', year, month] as const,
  sheet: (departmentId: string, year: number, month: number) => ['attendance', 'sheet', departmentId, year, month] as const,
  me: (year?: number, month?: number) => ['attendance', 'me', year ?? null, month ?? null] as const,
  corrections: (status: AttendanceCorrectionStatus | null) => ['attendance', 'corrections', status] as const,
  staff: (search: string) => ['attendance', 'staff', search] as const,
  campuses: ['attendance', 'campuses'] as const,
  departmentRules: ['attendance', 'department-rules'] as const,
  exemptions: ['attendance', 'exemptions'] as const,
  punchSettings: ['attendance', 'punch-settings'] as const,
  devices: (status: AttendanceDeviceStatus | null) => ['attendance', 'devices', status] as const,
  myPunch: ['attendance', 'my-punch'] as const,
  stationCode: ['attendance', 'station-code'] as const,
  board: (departmentId: string, date: string) => ['attendance', 'board', departmentId, date] as const,
  explanations: (status: AttendanceExplanationStatus | null) => ['attendance', 'explanations', status] as const,
  dashboard: (departmentId: string | null, date: string) => ['attendance', 'dashboard', departmentId ?? 'all', date] as const,
  dashboardTrend: (departmentId: string | null, date: string) => ['attendance', 'dashboard-trend', departmentId ?? 'all', date] as const,
}

export function useAttendanceSymbols() {
  return useQuery({ queryKey: attendanceKeys.symbols, queryFn: ({ signal }) => attendanceApi.symbols(signal), staleTime: 60_000 })
}

export function useAttendanceHolidays(year: number) {
  return useQuery({ queryKey: attendanceKeys.holidays(year), queryFn: ({ signal }) => attendanceApi.holidays(year, signal) })
}

export function useAttendanceSettings() {
  return useQuery({ queryKey: attendanceKeys.settings, queryFn: ({ signal }) => attendanceApi.settings(signal) })
}

export function useAttendanceSheets(year: number, month: number, enabled = true) {
  return useQuery({
    queryKey: attendanceKeys.sheets(year, month),
    queryFn: ({ signal }) => attendanceApi.sheets(year, month, signal),
    placeholderData: keepPreviousData,
    enabled,
  })
}

export function useAttendanceSheet(departmentId: string | null, year: number, month: number) {
  return useQuery({
    queryKey: attendanceKeys.sheet(departmentId ?? '', year, month),
    queryFn: ({ signal }) => attendanceApi.sheet(departmentId!, year, month, signal),
    enabled: departmentId !== null,
    retry: false,
  })
}

export function useAttendanceMe(year?: number, month?: number) {
  return useQuery({
    queryKey: attendanceKeys.me(year, month),
    queryFn: ({ signal }) => attendanceApi.me(year, month, signal),
    placeholderData: keepPreviousData,
  })
}

export function useAttendanceCorrections(status: AttendanceCorrectionStatus | null, enabled = true) {
  return useQuery({
    queryKey: attendanceKeys.corrections(status),
    queryFn: ({ signal }) => attendanceApi.corrections(status, signal),
    enabled,
  })
}

export function useAttendanceStaff(search: string, enabled: boolean) {
  return useQuery({
    queryKey: attendanceKeys.staff(search),
    queryFn: ({ signal }) => attendanceApi.staff(search, signal),
    enabled,
    placeholderData: keepPreviousData,
  })
}

/** Số ngày công: bỏ ",0" (21 thay vì 21,0), nửa ngày ghi 0,5. */
export function formatWorkDays(days: number): string {
  return days.toLocaleString('vi-VN', { maximumFractionDigits: 1 })
}

/** Tháng chấm công dạng "10/2026". */
export function formatPeriodMonth(year: number, month: number): string {
  return `${String(month).padStart(2, '0')}/${year}`
}

export function useAttendanceCampuses(enabled = true) {
  return useQuery({ queryKey: attendanceKeys.campuses, queryFn: ({ signal }) => attendanceApi.campuses(signal), enabled })
}

export function useAttendanceDepartmentRules(enabled = true) {
  return useQuery({ queryKey: attendanceKeys.departmentRules, queryFn: ({ signal }) => attendanceApi.departmentRules(signal), enabled })
}

export function useAttendanceExemptions(enabled = true) {
  return useQuery({ queryKey: attendanceKeys.exemptions, queryFn: ({ signal }) => attendanceApi.exemptions(signal), enabled })
}

export function useAttendancePunchSettings(enabled = true) {
  return useQuery({ queryKey: attendanceKeys.punchSettings, queryFn: ({ signal }) => attendanceApi.punchSettings(signal), enabled })
}

export function useAttendanceDevices(status: AttendanceDeviceStatus | null, enabled = true) {
  return useQuery({
    queryKey: attendanceKeys.devices(status),
    queryFn: ({ signal }) => attendanceApi.devices(status, signal),
    placeholderData: keepPreviousData,
    enabled,
  })
}

export function useAttendanceExplanations(status: AttendanceExplanationStatus | null, enabled = true) {
  return useQuery({
    queryKey: attendanceKeys.explanations(status),
    queryFn: ({ signal }) => attendanceApi.explanations(status, signal),
    enabled,
  })
}

export function useAttendanceBoard(departmentId: string | null, date: string) {
  return useQuery({
    queryKey: attendanceKeys.board(departmentId ?? '', date),
    queryFn: ({ signal }) => attendanceApi.board(departmentId!, date, signal),
    enabled: departmentId !== null,
    placeholderData: keepPreviousData,
  })
}

/**
 * Dashboard chấm công (quyết định 89) của khoa/phòng, hoặc toàn viện khi `departmentId` null. `live` (đang xem hôm nay): tự làm mới mỗi
 * 15 giây; ngày đã qua không tự làm mới.
 */
export function useAttendanceDashboard(departmentId: string | null, date: string, live: boolean) {
  return useQuery({
    queryKey: attendanceKeys.dashboard(departmentId, date),
    queryFn: ({ signal }) => attendanceApi.dashboard(departmentId, date, signal),
    placeholderData: keepPreviousData,
    refetchInterval: live ? ATTENDANCE_DASHBOARD_REFRESH_MS : false,
  })
}

/** Xu hướng 7 ngày đến ngày đang xem; hôm nay làm mới mỗi phút. */
export function useAttendanceDashboardTrend(departmentId: string | null, date: string, live: boolean) {
  return useQuery({
    queryKey: attendanceKeys.dashboardTrend(departmentId, date),
    queryFn: ({ signal }) => attendanceApi.dashboardTrend(departmentId, date, signal),
    placeholderData: keepPreviousData,
    refetchInterval: live ? ATTENDANCE_DASHBOARD_TREND_REFRESH_MS : false,
  })
}

/** Lý do vắng trong ngày: hai buổi cùng lý do thì "Cả ngày: Phép năm (đơn nghỉ phép)", khác nhau thì từng buổi "Sáng: Ốm (người chấm công ghi)". */
export function describeAbsenceReasons(reasons: AttendanceDashboardReason[]): string[] {
  const text = (reason: AttendanceDashboardReason) => {
    const source = ATTENDANCE_REASON_SOURCE_LABELS[reason.source]
    return source ? `${reason.name} (${source})` : reason.name
  }
  const [first, second] = reasons
  if (reasons.length === 2 && first.code === second.code && first.source === second.source) {
    return [`Cả ngày: ${text(first)}`]
  }
  return reasons.map((reason) => `${reason.half === 'Morning' ? 'Sáng' : 'Chiều'}: ${text(reason)}`)
}

/** Tỉ lệ có mặt "93,3%"; không ai phải có mặt thì "—". */
export function formatPresenceRate(rate: number | null): string {
  return rate === null ? '—' : `${rate.toLocaleString('vi-VN', { maximumFractionDigits: 1 })}%`
}

/** Giờ "HH:mm:ss" của máy chủ dạng "07:30". */
export function formatPunchTime(time: string | null): string {
  return time ? time.slice(0, 5) : '—'
}
