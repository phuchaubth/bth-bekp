import { keepPreviousData, useQuery } from '@tanstack/react-query'
import type { PagedResult } from './admin'
import { apiBlob, apiGetFile, apiRequest, type DownloadedFile } from './http'

/**
 * Phiếu đăng ký thông tin người bệnh của đơn vị gửi mẫu cận lâm sàng (quyết định 118, mẫu QT-KNGT/BM03): đơn vị gửi mẫu lập phiếu
 * trước khi gửi mẫu; bệnh viện xem theo đơn vị, in theo mẫu, xuất danh sách. Quyết định 119: bệnh viện nhận mẫu theo phiếu, phiếu có
 * hạn nhận mẫu (tham số, mặc định 24 giờ kể từ lúc lập), đơn vị thu hồi phiếu khi bệnh viện chưa nhận mẫu.
 */
export type SampleGender = 'Male' | 'Female'

/**
 * Trạng thái của phiếu (máy chủ tính lúc trả về): chờ nhận mẫu (còn hạn), quá hạn (chưa nhận mẫu, đã qua hạn), đã nhận mẫu, đã thu
 * hồi.
 */
export type SampleRegistrationStatus = 'Pending' | 'Expired' | 'Received' | 'Cancelled'

/** Trạng thái khi lọc: chưa thu hồi (mặc định), hoặc từng trạng thái của phiếu; không chọn là tất cả. */
export type SampleRegistrationState = 'Active' | SampleRegistrationStatus

/** Dân tộc có ô chọn riêng trên mẫu; dân tộc khác ghi rõ. */
export const KINH_ETHNICITY = 'Kinh'

/** Tôn giáo có ô chọn riêng trên mẫu (đúng thứ tự trên mẫu); tôn giáo khác ghi rõ. */
export const LISTED_RELIGIONS = ['Phật giáo', 'Không', 'Thiên chúa giáo'] as const

export interface SampleUnitRef {
  id: string
  code: string
  name: string
  isActive: boolean
}

export interface SampleUnit extends SampleUnitRef {
  note: string | null
  /** Số tài khoản (chưa xóa) gắn với đơn vị. */
  accountCount: number
  updatedAtUtc: string
}

export interface SampleUnitInput {
  code: string
  name: string
  note: string | null
  isActive: boolean
}

/**
 * Việc tài khoản làm được: lập phiếu (tài khoản đơn vị), xem mọi đơn vị (bệnh viện), quản lý (danh mục đơn vị, hạn nhận mẫu, thu hồi
 * phiếu mọi đơn vị, hủy nhận mẫu), nhận mẫu.
 */
export interface SampleContext {
  canRegister: boolean
  canReadAll: boolean
  canManage: boolean
  /** Đơn vị của tài khoản đơn vị. */
  unit: SampleUnitRef | null
  canReceive: boolean
  /** Hạn nhận mẫu đang đặt: số giờ phiếu có giá trị kể từ lúc lập. */
  validHours: number
}

/** Dòng danh sách: số căn cước, số điện thoại đã che bớt. */
export interface SampleRegistrationListItem {
  id: string
  number: string
  sampleUnitId: string
  sampleUnitCode: string
  sampleUnitName: string
  fullName: string
  gender: SampleGender
  /** yyyy-MM-dd */
  dateOfBirth: string
  citizenIdMasked: string | null
  phoneNumberMasked: string
  createdByName: string
  createdAtUtc: string
  isCancelled: boolean
  status: SampleRegistrationStatus
  receiveDeadlineUtc: string
  receivedAtUtc: string | null
  receivedByName: string | null
}

export interface SampleRegistration {
  id: string
  number: string
  sampleUnitId: string
  sampleUnitCode: string
  sampleUnitName: string
  fullName: string
  gender: SampleGender
  /** yyyy-MM-dd */
  dateOfBirth: string
  ethnicity: string
  religion: string
  educationLevel: string | null
  citizenId: string | null
  healthInsuranceNumber: string | null
  occupation: string | null
  permanentAddress: string
  currentAddress: string | null
  phoneNumber: string
  createdByName: string
  createdAtUtc: string
  updatedAtUtc: string
  isCancelled: boolean
  cancelledAtUtc: string | null
  cancelledByName: string | null
  cancelReason: string | null
  canEdit: boolean
  /** Thu hồi được (đơn vị lập phiếu, hoặc người quản lý), khi chưa thu hồi và bệnh viện chưa nhận mẫu. */
  canCancel: boolean
  /** Đơn vị gửi mẫu còn dùng (bệnh viện vẫn nhận mẫu của phiếu đã lập khi đơn vị ngưng dùng). */
  sampleUnitIsActive: boolean
  status: SampleRegistrationStatus
  /** Hạn nhận mẫu: giờ lập cộng hạn nhận mẫu đang đặt. */
  receiveDeadlineUtc: string
  receivedAtUtc: string | null
  receivedByName: string | null
  canReceive: boolean
  canUndoReceive: boolean
}

/** Hạn nhận mẫu (tham số của phân hệ): giá trị đang dùng, giới hạn, mặc định, lần sửa cuối. */
export interface SampleSettings {
  validHours: number
  minValidHours: number
  maxValidHours: number
  defaultValidHours: number
  updatedAtUtc: string | null
  updatedBy: string | null
}

/** 12 mục của mẫu. */
export interface SampleRegistrationInput {
  fullName: string
  gender: SampleGender
  /** yyyy-MM-dd */
  dateOfBirth: string
  ethnicity: string
  religion: string
  educationLevel: string | null
  citizenId: string | null
  healthInsuranceNumber: string | null
  occupation: string | null
  permanentAddress: string
  currentAddress: string | null
  phoneNumber: string
}

/** Bộ lọc danh sách, xuất Excel, danh sách PDF, in nhiều phiếu (ngày theo giờ Việt Nam, yyyy-MM-dd). */
export interface SampleRegistrationFilter {
  unitId?: string
  from?: string
  to?: string
  keyword?: string
  state?: SampleRegistrationState
}

export interface SampleRegistrationQuery extends SampleRegistrationFilter {
  page: number
  pageSize: number
}

const BASE = '/api/v1/sample-registrations'
const UNITS = '/api/v1/sample-units'
const SETTINGS = '/api/v1/sample-settings'

function queryString(params: object): string {
  const search = new URLSearchParams()
  for (const [key, value] of Object.entries(params)) {
    if (value !== undefined && value !== null && value !== '') {
      search.set(key, String(value))
    }
  }
  const text = search.toString()
  return text ? `?${text}` : ''
}

/** Chỉ các trường lọc (bỏ trang, cỡ trang) cho xuất Excel, danh sách PDF và in. */
export function filterOf(query: SampleRegistrationFilter): SampleRegistrationFilter {
  return { unitId: query.unitId, from: query.from, to: query.to, keyword: query.keyword, state: query.state }
}

export const sampleApi = {
  context: (signal?: AbortSignal) => apiRequest<SampleContext>(`${BASE}/context`, { signal }),
  search: (query: SampleRegistrationQuery, signal?: AbortSignal) =>
    apiRequest<PagedResult<SampleRegistrationListItem>>(`${BASE}${queryString(query)}`, { signal }),
  get: (id: string, signal?: AbortSignal) => apiRequest<SampleRegistration>(`${BASE}/${id}`, { signal }),
  create: (input: SampleRegistrationInput) => apiRequest<SampleRegistration>(BASE, { method: 'POST', body: input }),
  update: (id: string, input: SampleRegistrationInput) =>
    apiRequest<SampleRegistration>(`${BASE}/${id}`, { method: 'PUT', body: input }),
  /** Thu hồi phiếu (đường dẫn giữ tên cancel của quyết định 118). */
  cancel: (id: string, reason: string) =>
    apiRequest<SampleRegistration>(`${BASE}/${id}/cancel`, { method: 'POST', body: { reason } }),
  /** Tra phiếu theo số ghi kèm mẫu: đủ số phiếu, hoặc chỉ số ở cuối (bệnh viện). */
  byNumber: (number: string, signal?: AbortSignal) =>
    apiRequest<SampleRegistration>(`${BASE}/by-number${queryString({ number })}`, { signal }),
  receive: (id: string) => apiRequest<SampleRegistration>(`${BASE}/${id}/receive`, { method: 'POST' }),
  undoReceive: (id: string, reason: string) =>
    apiRequest<SampleRegistration>(`${BASE}/${id}/undo-receive`, { method: 'POST', body: { reason } }),
  /** PDF một phiếu theo mẫu. */
  pdf: (id: string) => apiBlob(`${BASE}/${id}/pdf`),
  /** PDF mọi phiếu khớp bộ lọc, mỗi phiếu một trang. */
  pdfMany: (filter: SampleRegistrationFilter) => apiBlob(`${BASE}/pdf${queryString(filterOf(filter))}`),
  /** Excel danh sách theo bộ lọc. */
  export: (filter: SampleRegistrationFilter): Promise<DownloadedFile> => apiGetFile(`${BASE}/export${queryString(filterOf(filter))}`),
  /** Danh sách PDF theo bộ lọc (A4 ngang, mỗi đơn vị gửi mẫu một bảng). */
  exportPdf: (filter: SampleRegistrationFilter) => apiBlob(`${BASE}/export-pdf${queryString(filterOf(filter))}`),

  listUnits: (signal?: AbortSignal) => apiRequest<SampleUnit[]>(UNITS, { signal }),
  createUnit: (input: SampleUnitInput) => apiRequest<SampleUnit>(UNITS, { method: 'POST', body: input }),
  updateUnit: (id: string, input: SampleUnitInput) => apiRequest<SampleUnit>(`${UNITS}/${id}`, { method: 'PUT', body: input }),

  settings: (signal?: AbortSignal) => apiRequest<SampleSettings>(SETTINGS, { signal }),
  saveSettings: (validHours: number) => apiRequest<SampleSettings>(SETTINGS, { method: 'PUT', body: { validHours } }),
}

export const sampleKeys = {
  context: ['sample-registrations', 'context'] as const,
  /** Mọi danh sách: làm mới sau khi lập, sửa, thu hồi phiếu, nhận mẫu (không tải lại chi tiết: mỗi lần xem chi tiết có ghi nhật ký). */
  lists: ['sample-registrations', 'list'] as const,
  list: (query: SampleRegistrationQuery) => ['sample-registrations', 'list', query] as const,
  detail: (id: string) => ['sample-registrations', 'detail', id] as const,
  units: ['sample-units'] as const,
  settings: ['sample-settings'] as const,
}

export function useSampleContext(enabled = true) {
  return useQuery({ queryKey: sampleKeys.context, queryFn: ({ signal }) => sampleApi.context(signal), enabled })
}

export function useSampleRegistrations(query: SampleRegistrationQuery) {
  return useQuery({
    queryKey: sampleKeys.list(query),
    queryFn: ({ signal }) => sampleApi.search(query, signal),
    placeholderData: keepPreviousData,
  })
}

/**
 * Mỗi lần tải chi tiết phiếu có ghi nhật ký người xem: trong khoảng này không tải lại dữ liệu vừa có (vừa lập, sửa, thu hồi, nhận mẫu,
 * vừa mở).
 */
const DETAIL_STALE_MS = 30_000

export function useSampleRegistration(id: string | undefined) {
  return useQuery({
    queryKey: sampleKeys.detail(id ?? ''),
    queryFn: ({ signal }) => sampleApi.get(id!, signal),
    enabled: !!id,
    staleTime: DETAIL_STALE_MS,
  })
}

/** Danh mục đơn vị gửi mẫu (bệnh viện, quản trị người dùng). */
export function useSampleUnits(enabled = true) {
  return useQuery({ queryKey: sampleKeys.units, queryFn: ({ signal }) => sampleApi.listUnits(signal), enabled })
}

/** Hạn nhận mẫu (bệnh viện: xem; người quản lý: sửa). */
export function useSampleSettings(enabled = true) {
  return useQuery({ queryKey: sampleKeys.settings, queryFn: ({ signal }) => sampleApi.settings(signal), enabled })
}
