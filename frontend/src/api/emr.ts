import { keepPreviousData, useQuery } from '@tanstack/react-query'
import { apiBlob, apiRequest } from './http'

/** HIS mà máy chủ này đẩy PDF tới: giả lập (không gửi đi đâu), HIS thử, HIS thật (quyết định 196). */
export type EmrTarget = 'Simulated' | 'Test' | 'Production'
export type EmrFormKind = 'ConsentForm' | 'Assessment'
/**
 * `Waiting`: đang chờ, phần mềm sẽ tự gửi (quyết định 206). `AwaitingLink`: chờ người ký liên kết tài khoản HIS. `Skipped`: đã đánh dấu không gửi,
 * hoặc phiếu mở lại, thu hồi trước khi lên HIS.
 */
export type EmrFormState = 'Ready' | 'NotReady' | 'Sending' | 'Failed' | 'Sent' | 'Waiting' | 'AwaitingLink' | 'Skipped'
export type EmrSendOutcome =
  | 'Sent'
  | 'AlreadySent'
  | 'InProgress'
  | 'NeedsConfirmation'
  | 'NotReady'
  | 'NotFound'
  | 'Failed'
  | 'Skipped'

/** Tài khoản HIS đã liên kết của người đang dùng: phần mềm chỉ giữ mã, tên nhân viên HIS trả về. */
export interface HisAccountLink {
  target: EmrTarget | null
  /** Công tắc đẩy PDF lên HIS ở Cấu hình hệ thống đang bật. */
  enabled: boolean
  linked: boolean
  employeeId: string | null
  employeeName: string | null
  linkedAtUtc: string | null
  /** Số phiếu mình đã ký đang chờ mình liên kết để phần mềm tự gửi (quyết định 206). */
  waitingForms: number
}

export interface EmrFormItem {
  kind: EmrFormKind
  formId: string
  formNo: string
  patientName: string
  patientCode: string | null
  templateCode: string
  templateName: string
  departmentName: string
  completedAtUtc: string
  encounterNo: string | null
  /** Phiếu đã gửi: chỗ file đang nằm trên HIS. Phiếu khác: nơi lưu đang chọn của mẫu. `null` khi chưa có nơi lưu. */
  documentTypeName: string | null
  folderName: string | null
  /** Thư mục đó nằm ở cây bệnh án nội trú. */
  folderInpatient: boolean | null
  state: EmrFormState
  /** Lý do chưa gửi được, lỗi lần gửi gần nhất. */
  note: string | null
  submissionId: string | null
  /** Mã đối chiếu của bản đính kèm trên HIS. */
  attachmentId: string | null
  sentAtUtc: string | null
  sentByName: string | null
  /** HIS còn bản của lần ký trước (phiếu đã mở lại rồi ký lại). */
  earlierVersionSent: boolean
  /** Bản trên HIS do phần mềm tự gửi, không phải có người bấm gửi. */
  automatic: boolean
  /** Lúc sớm nhất phần mềm tự gửi phiếu đang chờ. */
  plannedAtUtc: string | null
}

/** Việc tự gửi đang chạy (quyết định 206). */
export interface EmrAutoStatus {
  /** Chỉ tự gửi phiếu ký từ lúc này; phiếu ký trước đó gửi tay. */
  startsAtUtc: string
  waitMinutes: number
  /** Lượt chạy gần nhất kể từ khi máy chủ khởi động (mỗi phút một lượt). */
  lastRunAtUtc: string | null
  /**
   * Hàng đang tạm nghỉ vì HIS lỗi. `nextTryAtUtc` là `null` khi đã tới giờ: thử lại lúc có phiếu tới lượt. `needsFix`: sai cấu hình hoặc thiếu
   * quyền, phải báo Phòng CNTT.
   */
  stopped: { sinceUtc: string; nextTryAtUtc: string | null; reason: string; needsFix: boolean } | null
}

export interface EmrFormList {
  /** `null`: máy chủ chưa cấu hình. */
  target: EmrTarget | null
  /** Công tắc ở Cấu hình hệ thống. */
  enabled: boolean
  account: HisAccountLink
  from: string
  to: string
  items: EmrFormItem[]
  truncated: boolean
  /** Số phiếu tối đa mỗi lần gọi gửi: giao diện chia lô. */
  maxBatch: number
  /** `null`: không tự gửi, chỉ gửi tay. */
  auto: EmrAutoStatus | null
}

/** Khoảng ngày ký xong và khoa/phòng, dùng chung cho danh sách phiếu và bảng đối chiếu. */
export interface EmrRange {
  from?: string
  to?: string
  departmentId?: string
}

export interface EmrFormQuery extends EmrRange {
  /** Chỉ phiếu chưa có trên HIS: lọc ở máy chủ vì danh sách có giới hạn số phiếu. */
  unsent?: boolean
}

export interface EmrSendItem {
  kind: EmrFormKind
  formId: string
  formNo: string | null
  outcome: EmrSendOutcome
  message: string
}

export interface EmrSendResult {
  items: EmrSendItem[]
  /** Dừng giữa chừng vì lỗi mà các phiếu sau cũng gặp: các phiếu sau chưa gửi. */
  stoppedReason: string | null
}

/** Bản đã lên HIS mà phiếu đã thu hồi, mở lại hoặc ký lại: người phụ trách gỡ trên HIS rồi đánh dấu, phần mềm không tự gỡ được. */
export interface EmrRemoval {
  submissionId: string
  kind: EmrFormKind
  formId: string
  formNo: string
  patientName: string
  patientCode: string | null
  templateCode: string
  templateName: string
  departmentName: string
  encounterNo: string | null
  documentTypeName: string | null
  folderName: string | null
  folderInpatient: boolean | null
  /** Mã đối chiếu trên HIS, để tìm đúng file. */
  attachmentId: string
  sentAtUtc: string
  sentByName: string
  cause: 'Revoked' | 'Reopened' | 'SignedAgain'
  causedAtUtc: string | null
  causedByName: string | null
  causeNote: string | null
}

/** Phiếu ký xong trong một ngày: `signed` bằng tổng các cột còn lại. */
export interface EmrDay {
  date: string
  signed: number
  sent: number
  /** Đang chờ phần mềm tự gửi, gồm cả phiếu đang gửi. */
  waiting: number
  awaitingLink: number
  /** Chưa gửi, phải có người bấm gửi. */
  ready: number
  failed: number
  notReady: number
  skipped: number
}

export interface EmrSummary {
  target: EmrTarget | null
  enabled: boolean
  auto: EmrAutoStatus | null
  from: string
  to: string
  /** Ngày mới trước. */
  days: EmrDay[]
  /** Số bản cần gỡ trên HIS, mọi ngày. */
  removals: number
}

/** Trạng thái trên HIS của một phiếu, cho trang chi tiết phiếu. */
export interface EmrFormStatus {
  /** `null`: không hiện dòng trạng thái (chưa dùng chức năng, phiếu chưa ký xong, mẫu chưa chọn nơi lưu…). */
  state: EmrFormState | null
  note: string | null
  plannedAtUtc: string | null
  sentAtUtc: string | null
  sentByName: string | null
  automatic: boolean
  /** HIS còn bản cũ phải gỡ, kể cả khi phiếu đang mở lại hoặc đã thu hồi. */
  earlierVersionOnHis: boolean
  /** Người đang xem là người ký và chưa liên kết tài khoản HIS. */
  canLink: boolean
}

export interface EmrDocumentType {
  id: string
  code: string
  name: string
}

/** Một thư mục trên cây bệnh án của HIS; `parentId` trống khi là gốc hoặc máy chủ chưa đặt cột này trong câu truy vấn. */
export interface EmrFolder {
  id: string
  name: string
  groupName: string | null
  parentId: string | null
  /** Nằm ở cây bệnh án nội trú; `false` là cây ngoại trú. */
  inpatient: boolean
}

export interface EmrCatalog {
  documentTypes: EmrDocumentType[]
  folders: EmrFolder[]
  /** Vì sao chưa có cây nội trú; `null` khi đã đọc được. */
  inpatientProblem: string | null
}

export interface EmrPlace {
  documentTypeId: string
  documentTypeCode: string
  documentTypeName: string
  folderId: string
  folderName: string
  folderInpatient: boolean
  updatedAtUtc: string
}

export interface EmrTemplatePlace {
  kind: EmrFormKind
  templateCode: string
  templateName: string
  isActive: boolean
  /** Mẫu chỉ được nằm ở cây nội trú (`true`), chỉ ở cây ngoại trú (`false`), hay chọn được cả hai (`null`). */
  inpatient: boolean | null
  place: EmrPlace | null
}

const base = '/api/v1/emr'

const queryString = (query: EmrFormQuery) => {
  const params = new URLSearchParams()
  for (const [name, value] of Object.entries(query)) {
    if (value) params.set(name, String(value))
  }
  return params.size > 0 ? `?${params}` : ''
}

export const emrApi = {
  forms: (query: EmrFormQuery, signal?: AbortSignal) => apiRequest<EmrFormList>(`${base}/forms${queryString(query)}`, { signal }),
  send: (forms: { kind: EmrFormKind; formId: string }[], allowExisting: boolean) =>
    apiRequest<EmrSendResult>(`${base}/forms/send`, { method: 'POST', body: { forms, allowExisting } }),
  skip: (forms: { kind: EmrFormKind; formId: string }[], reason: string) =>
    apiRequest<EmrSendResult>(`${base}/forms/skip`, { method: 'POST', body: { forms, reason } }),
  status: (kind: EmrFormKind, formId: string, signal?: AbortSignal) =>
    apiRequest<EmrFormStatus>(`${base}/forms/${kind}/${formId}/status`, { signal }),
  summary: (range: EmrRange, signal?: AbortSignal) => apiRequest<EmrSummary>(`${base}/summary${queryString(range)}`, { signal }),
  removals: (signal?: AbortSignal) => apiRequest<EmrRemoval[]>(`${base}/removals`, { signal }),
  markRemoved: (submissionId: string) => apiRequest<void>(`${base}/submissions/${submissionId}/removed`, { method: 'POST' }),
  sentPdf: (submissionId: string) => apiBlob(`${base}/submissions/${submissionId}/pdf`),
  account: (signal?: AbortSignal) => apiRequest<HisAccountLink>(`${base}/account-link`, { signal }),
  /** Mật khẩu HIS chỉ đi kèm yêu cầu này để HIS xác nhận một lần; không lưu ở trình duyệt hay máy chủ. */
  link: (username: string, password: string) =>
    apiRequest<HisAccountLink>(`${base}/account-link`, { method: 'POST', body: { username, password } }),
  unlink: () => apiRequest<HisAccountLink>(`${base}/account-link`, { method: 'DELETE' }),
  catalog: (signal?: AbortSignal) => apiRequest<EmrCatalog>(`${base}/catalog`, { signal }),
  places: (signal?: AbortSignal) => apiRequest<EmrTemplatePlace[]>(`${base}/places`, { signal }),
  setPlace: (input: { kind: EmrFormKind; templateCode: string; documentTypeId: string; folderId: string }) =>
    apiRequest<EmrTemplatePlace>(`${base}/places`, { method: 'PUT', body: input }),
  clearPlace: (kind: EmrFormKind, templateCode: string) =>
    apiRequest<void>(`${base}/places/${kind}/${encodeURIComponent(templateCode)}`, { method: 'DELETE' }),
}

export const emrKeys = {
  /** Mọi thứ đọc từ máy chủ về nối HIS: tài khoản, HIS đang nối, danh mục, nơi lưu, danh sách phiếu. */
  all: ['emr'] as const,
  /** Trạng thái các phiếu trên HIS: danh sách, bản cần gỡ, bảng đối chiếu, dòng trạng thái ở trang phiếu. */
  forms: ['emr', 'forms'] as const,
  removals: ['emr', 'forms', 'removals'] as const,
  summary: ['emr', 'forms', 'summary'] as const,
  status: ['emr', 'forms', 'status'] as const,
  account: ['emr', 'account'] as const,
  catalog: ['emr', 'catalog'] as const,
  places: ['emr', 'places'] as const,
}

/** Phần mềm tự gửi từng phút: mở lại trang hay mục thì hỏi lại ngay, danh sách và bảng đối chiếu của hai lúc khác nhau thì số không khớp. */
const FILING_STALE_TIME = 0

export function useEmrForms(query: EmrFormQuery) {
  return useQuery({
    queryKey: [...emrKeys.forms, 'list', query],
    queryFn: ({ signal }) => emrApi.forms(query, signal),
    placeholderData: keepPreviousData,
    staleTime: FILING_STALE_TIME,
  })
}

export function useEmrRemovals(enabled = true) {
  return useQuery({ queryKey: emrKeys.removals, queryFn: ({ signal }) => emrApi.removals(signal), enabled })
}

export function useEmrSummary(range: EmrRange, enabled = true) {
  return useQuery({
    queryKey: [...emrKeys.summary, range],
    queryFn: ({ signal }) => emrApi.summary(range, signal),
    enabled,
    placeholderData: keepPreviousData,
    staleTime: FILING_STALE_TIME,
  })
}

export function useEmrFormStatus(kind: EmrFormKind, formId: string, enabled: boolean) {
  return useQuery({
    queryKey: [...emrKeys.status, kind, formId],
    queryFn: ({ signal }) => emrApi.status(kind, formId, signal),
    enabled,
  })
}

export function useHisAccountLink(enabled: boolean) {
  return useQuery({ queryKey: emrKeys.account, queryFn: ({ signal }) => emrApi.account(signal), enabled })
}

/** Danh mục đọc thẳng từ HIS, chỉ khi người dùng đã xác thực với HIS; không thử lại để báo lỗi HIS ngay. */
export function useEmrCatalog(enabled: boolean) {
  return useQuery({ queryKey: emrKeys.catalog, queryFn: ({ signal }) => emrApi.catalog(signal), enabled, retry: false, staleTime: 60_000 })
}

export function useEmrPlaces() {
  return useQuery({ queryKey: emrKeys.places, queryFn: ({ signal }) => emrApi.places(signal) })
}
