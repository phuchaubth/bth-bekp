import { keepPreviousData, useQuery } from '@tanstack/react-query'
import { apiBlob, apiRequest } from './http'

/** HIS mà máy chủ này đẩy PDF tới: giả lập (không gửi đi đâu), HIS thử, HIS thật (quyết định 196). */
export type EmrTarget = 'Simulated' | 'Test' | 'Production'
export type EmrFormKind = 'ConsentForm' | 'Assessment'
export type EmrFormState = 'Ready' | 'NotReady' | 'Sending' | 'Failed' | 'Sent'
export type EmrSendOutcome = 'Sent' | 'AlreadySent' | 'InProgress' | 'NeedsConfirmation' | 'NotReady' | 'NotFound' | 'Failed'

/** Tài khoản HIS đã liên kết của người đang dùng: phần mềm chỉ giữ mã, tên nhân viên HIS trả về. */
export interface HisAccountLink {
  target: EmrTarget | null
  linked: boolean
  employeeId: string | null
  employeeName: string | null
  linkedAtUtc: string | null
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
}

export interface EmrFormQuery {
  from?: string
  to?: string
  departmentId?: string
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
  const params = new URLSearchParams(Object.entries(query).filter((entry): entry is [string, string] => Boolean(entry[1])))
  return params.size > 0 ? `?${params}` : ''
}

export const emrApi = {
  forms: (query: EmrFormQuery, signal?: AbortSignal) => apiRequest<EmrFormList>(`${base}/forms${queryString(query)}`, { signal }),
  send: (forms: { kind: EmrFormKind; formId: string }[], allowExisting: boolean) =>
    apiRequest<EmrSendResult>(`${base}/forms/send`, { method: 'POST', body: { forms, allowExisting } }),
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
  forms: ['emr', 'forms'] as const,
  account: ['emr', 'account'] as const,
  catalog: ['emr', 'catalog'] as const,
  places: ['emr', 'places'] as const,
}

export function useEmrForms(query: EmrFormQuery) {
  return useQuery({
    queryKey: [...emrKeys.forms, query],
    queryFn: ({ signal }) => emrApi.forms(query, signal),
    placeholderData: keepPreviousData,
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
