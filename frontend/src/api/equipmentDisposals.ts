import { keepPreviousData, useQuery } from '@tanstack/react-query'
import type { PagedResult } from './admin'
import type { AssetStatus } from './equipment'
import { apiRequest } from './http'

/**
 * Thanh lý thiết bị CNTT (quyết định 70, phần 70d; QĐ-03): hồ sơ thanh lý, ghi nhận tháo ổ lưu trữ, lãnh đạo duyệt theo quyết định, ghi
 * giảm; danh sách ổ lưu trữ thu hồi.
 */
export type DisposalStatus = 'PendingApproval' | 'Approved' | 'Completed' | 'Rejected' | 'Cancelled'
export type DisposalMethod = 'Sale' | 'Destruction' | 'Handover' | 'Other'
export type DiskHandling = 'Stored' | 'Destroyed'
export type DisposalView = 'Active' | 'Closed' | 'All'

export const DISPOSAL_STATUS_LABELS: Record<DisposalStatus, string> = {
  PendingApproval: 'Chờ lãnh đạo duyệt',
  Approved: 'Đã duyệt, chờ thực hiện',
  Completed: 'Đã thanh lý',
  Rejected: 'Không được duyệt',
  Cancelled: 'Đã hủy',
}

export const DISPOSAL_STATUS_COLORS: Record<DisposalStatus, string> = {
  PendingApproval: 'gold',
  Approved: 'blue',
  Completed: 'default',
  Rejected: 'error',
  Cancelled: 'default',
}

export const DISPOSAL_METHOD_LABELS: Record<DisposalMethod, string> = {
  Sale: 'Bán',
  Destruction: 'Tiêu hủy',
  Handover: 'Chuyển giao cho đơn vị khác',
  Other: 'Khác',
}

export const DISK_HANDLING_LABELS: Record<DiskHandling, string> = {
  Stored: 'Lưu kho',
  Destroyed: 'Hủy vật lý',
}

export const DISPOSAL_VIEW_LABELS: Record<DisposalView, string> = {
  Active: 'Đang xử lý',
  Closed: 'Đã xong',
  All: 'Tất cả',
}

export interface DisposalListItem {
  id: string
  number: string
  reason: string
  assetCount: number
  assetSummary: string
  totalCost: number
  status: DisposalStatus
  /** Số tài sản có ổ lưu trữ chưa ghi nhận tháo ổ. */
  missingDisks: number
  createdAtUtc: string
  createdByName: string
  decisionNumber: string | null
  completedAtUtc: string | null
}

export interface DisposalItem {
  assetId: string
  assetCode: string
  assetName: string
  serialNumber: string | null
  cost: number
  departmentName: string | null
  previousStatus: AssetStatus
  /** Loại có ổ lưu trữ: bắt buộc ghi nhận tháo ổ trước khi ghi giảm. */
  hasStorage: boolean
  diskSerial: string | null
  diskRemovedBy: string | null
  diskRemovedOn: string | null
  diskStoragePlace: string | null
  diskHandling: DiskHandling | null
  destroyedOn: string | null
  destructionMinutes: string | null
}

export interface DisposalEntry {
  id: string
  kind: string
  text: string
  actorName: string
  atUtc: string
}

export interface Disposal {
  id: string
  number: string
  reason: string
  status: DisposalStatus
  totalCost: number
  createdAtUtc: string
  createdByName: string
  decisionNumber: string | null
  decisionDate: string | null
  approvedByName: string | null
  approvedAtUtc: string | null
  method: DisposalMethod | null
  disposedOn: string | null
  recipient: string | null
  proceeds: number
  completionNote: string | null
  completedByName: string | null
  completedAtUtc: string | null
  closeReason: string | null
  closedAtUtc: string | null
  missingDisks: number
  items: DisposalItem[]
  entries: DisposalEntry[]
  /** Thao tác người xem làm được (máy chủ quyết định). */
  actions: { recordDisk: boolean; decide: boolean; cancel: boolean; complete: boolean }
}

export interface RecoveredDisk {
  disposalId: string
  disposalNumber: string
  disposalStatus: DisposalStatus
  assetId: string
  assetCode: string
  assetName: string
  serial: string
  removedBy: string
  removedOn: string
  storagePlace: string
  handling: DiskHandling
  destroyedOn: string | null
  destructionMinutes: string | null
}

export interface DisposalListQuery {
  view: DisposalView
  search?: string
  assetId?: string
  page: number
  pageSize: number
}

export interface RecordDiskInput {
  serial: string
  removedBy: string
  removedOn: string
  storagePlace: string | null
  handling: DiskHandling
  destroyedOn: string | null
  destructionMinutes: string | null
}

export interface CompleteDisposalInput {
  method: DisposalMethod
  disposedOn: string
  recipient: string | null
  proceeds: number | null
  note: string | null
}

const base = '/api/v1/equipment/disposals'

function queryString(query: DisposalListQuery): string {
  const params = new URLSearchParams({ view: query.view, page: String(query.page), pageSize: String(query.pageSize) })
  if (query.search) params.set('search', query.search)
  if (query.assetId) params.set('assetId', query.assetId)
  return params.toString()
}

export const disposalApi = {
  list: (query: DisposalListQuery, signal?: AbortSignal) => apiRequest<PagedResult<DisposalListItem>>(`${base}?${queryString(query)}`, { signal }),
  disks: (storedOnly: boolean, signal?: AbortSignal) => apiRequest<RecoveredDisk[]>(`${base}/disks?stored=${storedOnly}`, { signal }),
  get: (id: string, signal?: AbortSignal) => apiRequest<Disposal>(`${base}/${id}`, { signal }),
  create: (assetIds: string[], reason: string) => apiRequest<Disposal>(base, { method: 'POST', body: { assetIds, reason } }),
  recordDisk: (id: string, assetId: string, input: RecordDiskInput) =>
    apiRequest<Disposal>(`${base}/${id}/disks/${assetId}`, { method: 'POST', body: input }),
  approve: (id: string, decisionNumber: string, decisionDate: string) =>
    apiRequest<Disposal>(`${base}/${id}/approve`, { method: 'POST', body: { decisionNumber, decisionDate } }),
  reject: (id: string, reason: string) => apiRequest<Disposal>(`${base}/${id}/reject`, { method: 'POST', body: { reason } }),
  cancel: (id: string, reason: string) => apiRequest<Disposal>(`${base}/${id}/cancel`, { method: 'POST', body: { reason } }),
  complete: (id: string, input: CompleteDisposalInput) => apiRequest<Disposal>(`${base}/${id}/complete`, { method: 'POST', body: input }),
}

export const disposalKeys = {
  all: ['equipment', 'disposals'] as const,
  lists: ['equipment', 'disposals', 'list'] as const,
  list: (query: DisposalListQuery) => ['equipment', 'disposals', 'list', query] as const,
  disks: (storedOnly: boolean) => ['equipment', 'disposals', 'disks', storedOnly] as const,
  detail: (id: string) => ['equipment', 'disposals', 'detail', id] as const,
}

export function useDisposals(query: DisposalListQuery) {
  return useQuery({ queryKey: disposalKeys.list(query), queryFn: ({ signal }) => disposalApi.list(query, signal), placeholderData: keepPreviousData })
}

export function useRecoveredDisks(storedOnly: boolean, enabled = true) {
  return useQuery({ queryKey: disposalKeys.disks(storedOnly), queryFn: ({ signal }) => disposalApi.disks(storedOnly, signal), enabled })
}

export function useDisposal(id: string) {
  return useQuery({ queryKey: disposalKeys.detail(id), queryFn: ({ signal }) => disposalApi.get(id, signal), enabled: id !== '' })
}

/** Đường dẫn trang in hồ sơ thanh lý (ngoài khung menu). */
export const disposalReportPath = (id: string) => `/thiet-bi/thanh-ly/${id}/ho-so`
