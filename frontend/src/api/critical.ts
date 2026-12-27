import { keepPreviousData, useQuery } from '@tanstack/react-query'
import { apiBlob, apiRequest } from './http'
import type { HisStatus } from './patients'

/** Kết quả nguy cấp (quyết định 60, QT-KQNC lần 04): khoa cận lâm sàng báo, khoa điều trị nhận, bác sĩ xử trí. */
export type CriticalStatus = 'AwaitingNotification' | 'AwaitingAcknowledgement' | 'AwaitingAction' | 'Completed' | 'Cancelled'
export type CriticalLogbook = 'Laboratory' | 'Microbiology'
export type CriticalLogbookForm = 'Laboratory' | 'Clinical' | 'Microbiology'
/** Cách gọi báo, cũng là cách xác nhận người nhận khi đã báo trên phần mềm. */
export type CriticalCallMethod = 'Phone' | 'InPerson'
/** App: đã báo trên phần mềm ("Lưu, gọi sau", quyết định 68), khoa báo chưa gọi xác nhận người nhận thông tin. */
export type CriticalMethod = CriticalCallMethod | 'App'
export type CriticalPatientSource = 'His' | 'Manual'
export type Gender = 'Male' | 'Female'

export const CRITICAL_STATUS_LABELS: Record<CriticalStatus, string> = {
  AwaitingNotification: 'Chờ gọi báo',
  AwaitingAcknowledgement: 'Chờ khoa xác nhận',
  AwaitingAction: 'Chờ bác sĩ xử trí',
  Completed: 'Hoàn tất',
  Cancelled: 'Đã hủy',
}

export const CRITICAL_METHOD_LABELS: Record<CriticalMethod, string> = {
  Phone: 'Gọi điện',
  InPerson: 'Trực tiếp tại khoa',
  App: 'Báo trên phần mềm',
}

/** Cách báo chọn được khi ghi cuộc gọi (báo trên phần mềm là nút "Lưu, gọi sau", không phải một lựa chọn trong ô này). */
export const CRITICAL_CALL_METHODS: CriticalCallMethod[] = ['Phone', 'InPerson']

export const CRITICAL_LOGBOOK_LABELS: Record<CriticalLogbook, string> = {
  Laboratory: 'Sổ khoa cận lâm sàng (ST01)',
  Microbiology: 'Sổ Khoa Vi sinh',
}

export const CRITICAL_FORM_LABELS: Record<CriticalLogbookForm, string> = {
  Laboratory: 'ST01 · khoa cận lâm sàng báo',
  Clinical: 'ST02 · khoa điều trị nhận',
  Microbiology: 'Sổ Vi sinh · báo qua điện thoại',
}

export const GENDER_LABELS: Record<Gender, string> = { Male: 'Nam', Female: 'Nữ' }

export interface CriticalTest {
  id: string
  name: string
  adultRange: string
  childRange: string | null
  unit: string | null
  section: string | null
  logbook: CriticalLogbook
  textResult: boolean
  sortOrder: number
  isActive: boolean
}

export interface SaveCriticalTestInput {
  name: string
  adultRange: string
  childRange: string | null
  unit: string | null
  section: string | null
  logbook: CriticalLogbook
  textResult: boolean
  sortOrder: number
  isActive: boolean
}

/** Thông số vận hành (chỉnh khi vận hành, không cần cài bản mới); hồ sơ giữ thời hạn áp dụng lúc ghi. */
export interface CriticalSettingsValues {
  notifyMinutes: number
  actionMinutes: number
  warnMinutes: number
  pollSeconds: number
  soundEnabled: boolean
  soundRepeatSeconds: number
  flashEnabled: boolean
  flashPeriodMs: number
  keepHours: number
  lateEntryMinutes: number
  requireAddress: boolean
  displayFullName: boolean
  targetNotifyPercent: number
  targetActionPercent: number
  targetReadBackPercent: number
  targetCompletePercent: number
  codeLaboratory: string
  codeClinical: string
  codeMicrobiology: string
  /** Bác sĩ kết thúc phải chọn y lệnh điều trị trên HIS, không chọn được thì ghi lý do (quyết định 135; mặc định tắt). */
  requireTreatmentOrder: boolean
}

export interface CriticalSettings {
  values: CriticalSettingsValues
  updatedAtUtc: string | null
  updatedBy: string | null
}

export interface CriticalPatientLookup {
  status: HisStatus
  code: string | null
  fullName: string | null
  dateOfBirth: string | null
  gender: Gender | null
  address: string | null
}

export interface CriticalPatientInput {
  code: string
  fullName: string
  dateOfBirth: string | null
  gender: Gender | null
  address: string | null
  source: CriticalPatientSource
}

export interface CriticalNotificationInput {
  receivingDepartmentId: string
  method: CriticalCallMethod
  notifiedAtUtc: string
  receiverName: string
  readBackCorrect: boolean
  incorrectReadBacks: number
  repeatedTwice: boolean
}

/** "Lưu, gọi sau" (quyết định 68): báo khoa nhận trên phần mềm ngay lúc lưu; gọi sau để ghi người nhận. */
export interface CriticalAppNotificationInput {
  receivingDepartmentId: string
  method: 'App'
}

/** Cuộc gọi xác nhận người nhận thông tin cho hồ sơ đã báo trên phần mềm. */
export interface CriticalCallInput {
  method: CriticalCallMethod
  calledAtUtc: string
  receiverName: string
  readBackCorrect: boolean
  incorrectReadBacks: number
  repeatedTwice: boolean
}

/** Một chỉ số ghi thêm của hồ sơ (sau chỉ số đầu), quyết định 134. */
export interface CriticalResultItem {
  testId: string
  testName: string
  testAdultRange: string
  testChildRange: string | null
  textResult: boolean
  value: string
  unit: string | null
}

/** Một chỉ số ghi thêm khi ghi kết quả. */
export interface CriticalResultItemInput {
  testId: string
  value: string
  unit: string | null
}

export interface CreateCriticalResultInput {
  sendingDepartmentId: string
  testId: string
  patient: CriticalPatientInput
  value: string
  unit: string | null
  orderDate: string
  resultAtUtc: string
  sampleId: string | null
  urgent: boolean
  notification: CriticalNotificationInput | CriticalAppNotificationInput | null
  /** Các chỉ số ghi thêm của cùng lần ghi nhận (cùng mẫu sổ với chỉ số đầu); bỏ trống: hồ sơ một chỉ số. */
  additionalItems?: CriticalResultItemInput[]
}

/**
 * Bác sĩ kết thúc bước xử trí. Có `orderIds` (mã y lệnh điều trị trên HIS) thì máy chủ đọc lại HIS: hướng xử trí là nội dung các y
 * lệnh, giờ xử trí là giờ y lệnh sớm nhất, `note` là ghi chú thêm. Không có y lệnh thì nhập `summary`, `actionAtUtc`, và
 * `noOrderReason` khi thông số bắt buộc chọn y lệnh đang bật.
 */
export interface CriticalActionInput {
  summary: string | null
  actionAtUtc: string | null
  recordedInMedicalRecord: boolean
  orderIds?: string[]
  note?: string | null
  noOrderReason?: string | null
}

/** Một y lệnh điều trị: đọc từ HIS để bác sĩ chọn, hoặc đã chép vào hồ sơ. */
export interface CriticalTreatmentOrder {
  orderId: string
  orderedAtUtc: string
  content: string
  orderedBy: string | null
}

/** Found: đọc được (có thể chưa có y lệnh nào); Unavailable: HIS lỗi hoặc chưa cấu hình truy vấn y lệnh; Disabled: chưa kết nối HIS. */
export interface CriticalTreatmentOrders {
  status: 'Found' | 'Unavailable' | 'Disabled'
  items: CriticalTreatmentOrder[]
}

export interface CriticalNotification {
  id: string
  attemptNo: number
  receivingDepartmentId: string
  receivingDepartmentName: string
  method: CriticalMethod
  notifiedAtUtc: string
  /** null khi đã báo trên phần mềm, chưa gọi xác nhận. */
  receiverName: string | null
  incorrectReadBacks: number
  repeatedTwice: boolean
  notifiedByName: string
  recordedAtUtc: string
  rejectedAtUtc: string | null
  rejectedByName: string | null
  rejectReason: string | null
  /** Giờ gọi xác nhận, khi đã báo trên phần mềm trước rồi gọi sau. */
  calledAtUtc: string | null
  callRecordedByName: string | null
  callRecordedAtUtc: string | null
  /** Đã báo trên phần mềm, chưa gọi xác nhận, lần báo chưa bị trả lại. */
  callPending: boolean
  /** Các bước phần mềm đã tự báo qua Trao đổi nội bộ khi khoa chưa xác nhận (quyết định 156). */
  escalations?: { step: 'Department' | 'OnDuty' | 'Head' | 'Leadership'; atUtc: string; recipients: string | null }[]
}

/** Người đang xem làm được gì (giao diện ẩn nút; máy chủ vẫn kiểm tra). */
export interface CriticalPermissions {
  notify: boolean
  acknowledge: boolean
  reject: boolean
  act: boolean
  cancel: boolean
  /** Ghi cuộc gọi xác nhận người nhận (khoa báo, hồ sơ chưa gọi xác nhận). */
  confirmCall: boolean
}

export interface CriticalResult {
  id: string
  number: string
  status: CriticalStatus
  sendingDepartmentId: string
  sendingDepartmentName: string
  receivingDepartmentId: string | null
  receivingDepartmentName: string | null
  patientCode: string
  patientName: string
  patientInitials: string
  patientDateOfBirth: string
  patientGender: Gender | null
  patientAddress: string | null
  patientSource: CriticalPatientSource
  testId: string
  testName: string
  testAdultRange: string
  testChildRange: string | null
  logbook: CriticalLogbook
  textResult: boolean
  value: string
  unit: string | null
  /** Các chỉ số ghi thêm sau chỉ số đầu (testName, value, unit ở trên), theo thứ tự ghi. */
  additionalItems: CriticalResultItem[]
  orderDate: string
  resultAtUtc: string
  sampleId: string | null
  urgent: boolean
  notifyDeadlineMinutes: number
  actionDeadlineMinutes: number
  notifyDueAtUtc: string
  notifiedAtUtc: string | null
  actionDueAtUtc: string | null
  recordedByName: string
  recordedAtUtc: string
  acknowledgedByName: string | null
  acknowledgedAtUtc: string | null
  actionByName: string | null
  actionAtUtc: string | null
  actionSummary: string | null
  recordedInMedicalRecord: boolean
  actionRecordedAtUtc: string | null
  cancelledByName: string | null
  cancelledAtUtc: string | null
  cancelReason: string | null
  receivingDepartmentInformed: boolean
  notifiedOnTime: boolean | null
  actedOnTime: boolean | null
  lateEntry: boolean
  /** Đã báo khoa nhận trên phần mềm, khoa báo chưa gọi xác nhận người nhận (hồ sơ chưa hủy). */
  callPending: boolean
  notifications: CriticalNotification[]
  can: CriticalPermissions
  /** Bác sĩ đầu tiên ghi nhận đã nhận thông tin (lưu tạm hoặc kết thúc) và giờ ghi nhận (quyết định 135). */
  doctorReceivedByName: string | null
  doctorReceivedAtUtc: string | null
  /** Ghi chú của bác sĩ lúc lưu tạm, hoặc ghi chú thêm bên cạnh các y lệnh đã chọn. */
  actionNote: string | null
  /** Lý do kết thúc mà không chọn y lệnh điều trị trên HIS. */
  noOrderReason: string | null
  /** Các y lệnh điều trị trên HIS đã chọn khi kết thúc, cũ trước. */
  orders: CriticalTreatmentOrder[]
}

export interface CriticalResultList {
  serverTimeUtc: string
  items: CriticalResult[]
}

export interface CriticalAlertItem {
  id: string
  number: string
  status: CriticalStatus
  receivingDepartmentId: string
  receivingDepartmentName: string
  sendingDepartmentName: string
  /** Họ tên đầy đủ, hoặc tên viết tắt với tài khoản màn hình theo dõi (trừ khi cấu hình cho hiện đầy đủ). */
  patientName: string
  patientBirthYear: number
  patientCodeTail: string
  testName: string
  value: string
  unit: string | null
  additionalItems: CriticalResultItem[]
  notifiedAtUtc: string
  actionDueAtUtc: string
  /** null khi khoa báo đã báo trên phần mềm, chưa gọi xác nhận. */
  receiverName: string | null
  callPending: boolean
  notifiedByName: string
  acknowledgedByName: string | null
  acknowledgedAtUtc: string | null
  actionByName: string | null
  actionAtUtc: string | null
  actedOnTime: boolean | null
  /** Giờ bác sĩ đã nhận thông tin (lưu tạm), khi hồ sơ còn chờ xử trí. */
  doctorReceivedAtUtc: string | null
}

export interface CriticalAlertSettings {
  warnMinutes: number
  pollSeconds: number
  soundEnabled: boolean
  soundRepeatSeconds: number
  flashEnabled: boolean
  flashPeriodMs: number
}

export interface CriticalAlerts {
  serverTimeUtc: string
  settings: CriticalAlertSettings
  receivingDepartmentNames: string[]
  awaitingAcknowledgement: CriticalAlertItem[]
  awaitingAction: CriticalAlertItem[]
  recentlyCompleted: CriticalAlertItem[]
  todayReceived: number
  todayActedOnTime: number
  todayActed: number
  awaitingNotification: number
  overdueNotification: number
}

export interface CriticalRate {
  numerator: number
  denominator: number
  /** Phần trăm (1 chữ số thập phân); null khi mẫu số bằng 0. */
  percent: number | null
}

export interface CriticalDashboardKpis {
  total: number
  cancelled: number
  notifyOnTime: CriticalRate
  actionOnTime: CriticalRate
  readBackFirstTime: CriticalRate
  complete: CriticalRate
  medianNotifyMinutes: number | null
  notifyQ1Minutes: number | null
  notifyQ3Minutes: number | null
  medianActionMinutes: number | null
  actionQ1Minutes: number | null
  actionQ3Minutes: number | null
}

export interface CriticalDashboardMonth {
  month: string
  total: number
  notifyOnTimePercent: number | null
  actionOnTimePercent: number | null
}

export interface CriticalDashboardDepartment {
  departmentId: string
  name: string
  total: number
  onTime: CriticalRate
  medianMinutes: number | null
  open: number
}

export interface CriticalDashboardLate {
  id: string
  number: string
  resultAtUtc: string
  patientInitials: string
  patientCode: string
  testName: string
  value: string
  unit: string | null
  additionalItems: CriticalResultItem[]
  sendingDepartmentName: string
  receivingDepartmentName: string | null
  miss: string
}

export interface CriticalDashboard {
  period: 'month' | 'quarter'
  month: string
  label: string
  from: string
  to: string
  serverTimeUtc: string
  targets: {
    notifyPercent: number
    actionPercent: number
    readBackPercent: number
    completePercent: number
    notifyMinutes: number
    actionMinutes: number
  }
  kpis: CriticalDashboardKpis
  /** 12 tháng, tháng đang xem ở cuối. */
  trend: CriticalDashboardMonth[]
  senders: CriticalDashboardDepartment[]
  receivers: CriticalDashboardDepartment[]
  late: CriticalDashboardLate[]
  /** Dashboard của một khoa (quyết định 64): hồ sơ khoa đó báo đi và hồ sơ gửi đến khoa đó; null là toàn viện. */
  departmentId?: string | null
  departmentName?: string | null
}

export interface CriticalLogbookRow {
  cells: string[]
  cancelled: boolean
  note: string | null
}

export interface CriticalLogbookView {
  form: CriticalLogbookForm
  code: string
  departmentId: string
  departmentName: string
  month: string
  columns: string[]
  rows: CriticalLogbookRow[]
}

const base = '/api/v1/critical-results'

/**
 * Hạn chờ của các lượt tự cập nhật (quyết định 139): một lượt bị treo (Wi-Fi chập chờn, điện thoại vừa mở khóa) thì bỏ, lượt sau
 * hỏi lại. Không có hạn chờ thì mọi lượt sau đứng đợi theo lượt bị treo, trang không hiện hồ sơ mới.
 */
const LIVE_TIMEOUT_MS = 20_000
const REPORT_TIMEOUT_MS = 60_000

export const criticalApi = {
  settings: (signal?: AbortSignal) => apiRequest<CriticalSettings>(`${base}/settings`, { signal }),
  updateSettings: (values: CriticalSettingsValues) => apiRequest<CriticalSettings>(`${base}/settings`, { method: 'PUT', body: values }),
  tests: (signal?: AbortSignal) => apiRequest<CriticalTest[]>(`${base}/tests`, { signal }),
  createTest: (input: SaveCriticalTestInput) => apiRequest<CriticalTest>(`${base}/tests`, { method: 'POST', body: input }),
  updateTest: (id: string, input: SaveCriticalTestInput) => apiRequest<CriticalTest>(`${base}/tests/${id}`, { method: 'PUT', body: input }),
  lookupPatient: (code: string) => apiRequest<CriticalPatientLookup>(`${base}/patient?code=${encodeURIComponent(code)}`),
  sent: (departmentId: string | undefined, signal?: AbortSignal) =>
    apiRequest<CriticalResultList>(`${base}/sent${departmentId ? `?departmentId=${departmentId}` : ''}`, { signal, timeoutMs: LIVE_TIMEOUT_MS }),
  received: (departmentId: string | undefined, signal?: AbortSignal) =>
    apiRequest<CriticalResultList>(`${base}/received${departmentId ? `?departmentId=${departmentId}` : ''}`, {
      signal,
      timeoutMs: LIVE_TIMEOUT_MS,
    }),
  /**
   * Cảnh báo của tài khoản (dải đỏ, màn hình theo dõi). Màn hình theo dõi (quyết định 66): `departmentId` là một khoa,
   * `allDepartments` là mọi khoa (QLCL, tài khoản xem mọi khoa); bỏ trống là các khoa của mình.
   */
  alerts: (view: CriticalAlertsView, signal?: AbortSignal) => {
    const query = view.departmentId
      ? `?departmentId=${encodeURIComponent(view.departmentId)}`
      : view.allDepartments
        ? '?allDepartments=true'
        : ''
    return apiRequest<CriticalAlerts>(`${base}/alerts${query}`, { signal, timeoutMs: LIVE_TIMEOUT_MS })
  },
  /** departmentId: dashboard của một khoa (quyết định 64), bỏ trống là toàn viện. */
  dashboard: (month: string, period: 'month' | 'quarter', departmentId: string | undefined, signal?: AbortSignal) =>
    apiRequest<CriticalDashboard>(
      `${base}/dashboard?month=${month}&period=${period}${departmentId ? `&departmentId=${encodeURIComponent(departmentId)}` : ''}`,
      { signal, timeoutMs: REPORT_TIMEOUT_MS },
    ),
  logbook: (form: CriticalLogbookForm, departmentId: string, month: string, signal?: AbortSignal) =>
    apiRequest<CriticalLogbookView>(`${base}/logbook?form=${form}&departmentId=${departmentId}&month=${month}`, {
      signal,
      timeoutMs: REPORT_TIMEOUT_MS,
    }),
  logbookPdf: (form: CriticalLogbookForm, departmentId: string, month: string) =>
    apiBlob(`${base}/logbook/pdf?form=${form}&departmentId=${departmentId}&month=${month}`),
  get: (id: string, signal?: AbortSignal) => apiRequest<CriticalResult>(`${base}/${id}`, { signal, timeoutMs: LIVE_TIMEOUT_MS }),
  create: (input: CreateCriticalResultInput) => apiRequest<CriticalResult>(base, { method: 'POST', body: input }),
  notify: (id: string, input: CriticalNotificationInput | CriticalAppNotificationInput) =>
    apiRequest<CriticalResult>(`${base}/${id}/notifications`, { method: 'POST', body: input }),
  /** Ghi cuộc gọi xác nhận người nhận thông tin (quyết định 68). */
  confirmCall: (id: string, input: CriticalCallInput) => apiRequest<CriticalResult>(`${base}/${id}/call`, { method: 'POST', body: input }),
  acknowledge: (id: string) => apiRequest<CriticalResult>(`${base}/${id}/acknowledge`, { method: 'POST' }),
  reject: (id: string, reason: string) => apiRequest<CriticalResult>(`${base}/${id}/reject`, { method: 'POST', body: { reason } }),
  act: (id: string, input: CriticalActionInput) => apiRequest<CriticalResult>(`${base}/${id}/action`, { method: 'POST', body: input }),
  /** Y lệnh điều trị của người bệnh trên HIS từ giờ báo khoa nhận, để bác sĩ chọn làm hướng xử trí (quyết định 135). */
  treatmentOrders: (id: string, signal?: AbortSignal) => apiRequest<CriticalTreatmentOrders>(`${base}/${id}/treatment-orders`, { signal }),
  /** Bác sĩ lưu tạm: ghi nhận giờ đã nhận thông tin, chọn y lệnh điều trị sau (quyết định 135). */
  saveActionDraft: (id: string, note: string | null) =>
    apiRequest<CriticalResult>(`${base}/${id}/action-draft`, { method: 'POST', body: { note } }),
  cancel: (id: string, reason: string, receivingDepartmentInformed: boolean) =>
    apiRequest<CriticalResult>(`${base}/${id}/cancel`, { method: 'POST', body: { reason, receivingDepartmentInformed } }),
}

export const criticalKeys = {
  all: ['critical'] as const,
  settings: ['critical', 'settings'] as const,
  tests: ['critical', 'tests'] as const,
  // Hồ sơ thay đổi (ghi, báo, xác nhận, xử trí, hủy) thì mọi danh sách, cảnh báo, sổ, dashboard dưới "records" tải lại.
  records: ['critical', 'records'] as const,
  sent: (departmentId: string | undefined) => ['critical', 'records', 'sent', departmentId ?? ''] as const,
  received: (departmentId: string | undefined) => ['critical', 'records', 'received', departmentId ?? ''] as const,
  alerts: (view: CriticalAlertsView = {}) =>
    ['critical', 'records', 'alerts', view.departmentId ?? (view.allDepartments ? 'all' : 'mine')] as const,
  detail: (id: string) => ['critical', 'records', 'detail', id] as const,
  // Không nằm dưới "records": hồ sơ đổi thì không tự đọc lại HIS, bác sĩ bấm "Tải lại y lệnh".
  treatmentOrders: (id: string) => ['critical', 'treatment-orders', id] as const,
  dashboard: (month: string, period: string, departmentId: string | undefined) =>
    ['critical', 'records', 'dashboard', month, period, departmentId ?? 'all'] as const,
  logbook: (form: string, departmentId: string, month: string) => ['critical', 'records', 'logbook', form, departmentId, month] as const,
}

export function useCriticalSettings(enabled = true) {
  return useQuery({ queryKey: criticalKeys.settings, queryFn: ({ signal }) => criticalApi.settings(signal), enabled })
}

export function useCriticalTests(enabled = true) {
  return useQuery({ queryKey: criticalKeys.tests, queryFn: ({ signal }) => criticalApi.tests(signal), enabled })
}

/**
 * Tự cập nhật (quyết định 139): số giây mỗi lần, hoặc false khi người dùng tắt trên trang. Đang bật thì mở lại màn hình (mở khóa
 * điện thoại, quay lại thẻ trình duyệt) là tải ngay, không chờ hết chu kỳ. networkMode "always": mạng nội bộ không có Internet, có
 * thiết bị báo "ngoại tuyến" dù vẫn tới được máy chủ.
 */
export type PollSeconds = number | false

const liveOptions = (pollSeconds: PollSeconds) => ({
  refetchInterval: pollSeconds === false ? (false as const) : pollSeconds * 1000,
  refetchOnWindowFocus: pollSeconds === false ? (false as const) : ('always' as const),
  networkMode: 'always' as const,
})

/** Bàn làm việc tự làm mới theo chu kỳ cấu hình (mặc định 15 giây); mở trang là tải số mới, không dùng lại số cũ. */
export function useCriticalSent(departmentId: string | undefined, pollSeconds: PollSeconds) {
  return useQuery({
    queryKey: criticalKeys.sent(departmentId),
    queryFn: ({ signal }) => criticalApi.sent(departmentId, signal),
    ...liveOptions(pollSeconds),
    staleTime: 0,
    placeholderData: keepPreviousData,
  })
}

export function useCriticalReceived(departmentId: string | undefined, pollSeconds: PollSeconds) {
  return useQuery({
    queryKey: criticalKeys.received(departmentId),
    queryFn: ({ signal }) => criticalApi.received(departmentId, signal),
    ...liveOptions(pollSeconds),
    staleTime: 0,
    placeholderData: keepPreviousData,
  })
}

/** Phạm vi cảnh báo của màn hình theo dõi (quyết định 66); bỏ trống là các khoa của mình như dải cảnh báo. */
export interface CriticalAlertsView {
  departmentId?: string
  allDepartments?: boolean
}

/**
 * Cảnh báo của tài khoản đang đăng nhập. Chu kỳ hỏi lại lấy từ lần trả lời trước (thông số cấu hình), 15 giây khi chưa có;
 * vẫn hỏi khi thẻ trình duyệt ở nền (màn hình theo dõi, máy trực).
 */
export function useCriticalAlerts(enabled: boolean, view: CriticalAlertsView = {}) {
  return useQuery({
    queryKey: criticalKeys.alerts(view),
    queryFn: ({ signal }) => criticalApi.alerts(view, signal),
    // Màn hình theo dõi chạy lướt từng khoa: giữ số của khoa trước tới khi có số của khoa mới (không nháy trống).
    placeholderData: keepPreviousData,
    enabled,
    refetchInterval: (query) => (query.state.data?.settings.pollSeconds ?? 15) * 1000,
    refetchIntervalInBackground: true,
    refetchOnWindowFocus: 'always',
    networkMode: 'always',
    retry: false,
  })
}

export function useCriticalResult(id: string, pollSeconds = 15) {
  return useQuery({
    queryKey: criticalKeys.detail(id),
    queryFn: ({ signal }) => criticalApi.get(id, signal),
    ...liveOptions(pollSeconds),
  })
}

/** Dashboard toàn viện, hoặc của một khoa khi có departmentId (quyết định 64); tài khoản của khoa không tải toàn viện (65). */
export function useCriticalDashboard(month: string, period: 'month' | 'quarter', departmentId?: string, enabled = true, pollSeconds: PollSeconds = false) {
  return useQuery({
    queryKey: criticalKeys.dashboard(month, period, departmentId),
    queryFn: ({ signal }) => criticalApi.dashboard(month, period, departmentId, signal),
    ...liveOptions(pollSeconds),
    placeholderData: keepPreviousData,
    enabled,
  })
}

export function useCriticalLogbook(form: CriticalLogbookForm, departmentId: string | undefined, month: string, pollSeconds: PollSeconds = false) {
  return useQuery({
    queryKey: criticalKeys.logbook(form, departmentId ?? '', month),
    queryFn: ({ signal }) => criticalApi.logbook(form, departmentId!, month, signal),
    ...liveOptions(pollSeconds),
    enabled: Boolean(departmentId),
    placeholderData: keepPreviousData,
  })
}
