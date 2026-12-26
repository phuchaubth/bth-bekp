import { keepPreviousData, useQuery } from '@tanstack/react-query'
import type { PagedResult } from './admin'
import { apiRequest } from './http'

/**
 * Điều chuyển thiết bị CNTT (quyết định 70, phần 70d; QĐ-02): phiếu nhiều tài sản cùng nơi đi, duyệt trưởng khoa đi → Phòng CNTT →
 * lãnh đạo (tổng nguyên giá từ ngưỡng tham số), bàn giao, biên bản.
 */
export type TransferStatus = 'PendingSourceHead' | 'PendingIt' | 'PendingDirector' | 'Approved' | 'Completed' | 'Rejected' | 'Cancelled'
export type TransferStep = 'SourceHead' | 'It' | 'Director'
export type TransferStepState = 'Waiting' | 'Current' | 'Approved' | 'Rejected'
export type TransferEntryKind = 'Created' | 'Approved' | 'Rejected' | 'Cancelled' | 'Completed'
export type TransferView = 'Mine' | 'Active' | 'AwaitingHandover' | 'Closed' | 'All'

export const TRANSFER_STATUS_LABELS: Record<TransferStatus, string> = {
  PendingSourceHead: 'Chờ trưởng khoa đi duyệt',
  PendingIt: 'Chờ phòng quản lý thiết bị duyệt',
  PendingDirector: 'Chờ lãnh đạo duyệt',
  Approved: 'Đã duyệt, chờ bàn giao',
  Completed: 'Đã bàn giao',
  Rejected: 'Bị từ chối',
  Cancelled: 'Đã hủy',
}

export const TRANSFER_STATUS_COLORS: Record<TransferStatus, string> = {
  PendingSourceHead: 'gold',
  PendingIt: 'gold',
  PendingDirector: 'orange',
  Approved: 'blue',
  Completed: 'success',
  Rejected: 'error',
  Cancelled: 'default',
}

export const TRANSFER_STEP_LABELS: Record<TransferStep, string> = {
  SourceHead: 'Trưởng khoa đi',
  It: 'Phòng quản lý thiết bị',
  Director: 'Lãnh đạo',
}

export const TRANSFER_VIEW_LABELS: Record<TransferView, string> = {
  Mine: 'Chờ tôi duyệt',
  Active: 'Đang xử lý',
  AwaitingHandover: 'Chờ bàn giao',
  Closed: 'Đã xong',
  All: 'Tất cả',
}

export interface TransferListItem {
  id: string
  number: string
  fromDepartmentId: string | null
  fromName: string
  toDepartmentId: string | null
  toName: string
  assetCount: number
  /** Vài mã tài sản đầu (và số tài sản còn lại). */
  assetSummary: string
  totalCost: number
  status: TransferStatus
  currentStep: TransferStep | null
  needsDirector: boolean
  expectedDate: string | null
  createdAtUtc: string
  createdByName: string
  completedAtUtc: string | null
  /** Người xem duyệt được cấp đang chờ. */
  canDecide: boolean
}

export interface TransferItem {
  assetId: string
  assetCode: string
  assetName: string
  serialNumber: string | null
  cost: number
  fromLocation: string | null
  /** Tình trạng ghi lúc bàn giao. */
  condition: string | null
}

export interface TransferStepInfo {
  step: TransferStep
  state: TransferStepState
  actorName: string | null
  atUtc: string | null
}

export interface TransferEntry {
  id: string
  kind: TransferEntryKind
  step: TransferStep | null
  text: string
  actorName: string
  atUtc: string
}

export interface Transfer {
  id: string
  number: string
  fromDepartmentId: string | null
  fromName: string
  toDepartmentId: string | null
  toName: string
  toLocation: string | null
  receiverName: string | null
  reason: string
  expectedDate: string | null
  totalCost: number
  directorThreshold: number
  needsDirector: boolean
  status: TransferStatus
  currentStep: TransferStep | null
  createdAtUtc: string
  createdByName: string
  approvedAtUtc: string | null
  completedAtUtc: string | null
  completedByName: string | null
  handoverNote: string | null
  closedAtUtc: string | null
  closeReason: string | null
  items: TransferItem[]
  steps: TransferStepInfo[]
  entries: TransferEntry[]
  /** Thao tác người xem làm được (máy chủ quyết định). */
  actions: { decide: boolean; cancel: boolean; complete: boolean }
}

export interface TransferCounts {
  /** Phiếu chờ người xem duyệt. */
  mine: number
  awaitingHandover: number
  active: number
}

export interface TransferListQuery {
  view: TransferView
  search?: string
  departmentId?: string
  assetId?: string
  page: number
  pageSize: number
}

export interface CreateTransferInput {
  assetIds: string[]
  /** Khoa nhận; trống khi về kho thiết bị. */
  toDepartmentId: string | null
  toWarehouse: boolean
  toLocation: string | null
  receiverName: string | null
  reason: string
  expectedDate: string | null
}

export interface CompleteTransferInput {
  items: { assetId: string; condition: string | null }[]
  note: string | null
}

const base = '/api/v1/equipment/transfers'

function queryString(query: TransferListQuery): string {
  const params = new URLSearchParams({ view: query.view, page: String(query.page), pageSize: String(query.pageSize) })
  if (query.search) params.set('search', query.search)
  if (query.departmentId) params.set('departmentId', query.departmentId)
  if (query.assetId) params.set('assetId', query.assetId)
  return params.toString()
}

export const transferApi = {
  list: (query: TransferListQuery, signal?: AbortSignal) => apiRequest<PagedResult<TransferListItem>>(`${base}?${queryString(query)}`, { signal }),
  counts: (signal?: AbortSignal) => apiRequest<TransferCounts>(`${base}/counts`, { signal }),
  get: (id: string, signal?: AbortSignal) => apiRequest<Transfer>(`${base}/${id}`, { signal }),
  create: (input: CreateTransferInput) => apiRequest<Transfer>(base, { method: 'POST', body: input }),
  approve: (id: string, comment: string | null) => apiRequest<Transfer>(`${base}/${id}/approve`, { method: 'POST', body: { comment } }),
  reject: (id: string, reason: string) => apiRequest<Transfer>(`${base}/${id}/reject`, { method: 'POST', body: { reason } }),
  cancel: (id: string, reason: string) => apiRequest<Transfer>(`${base}/${id}/cancel`, { method: 'POST', body: { reason } }),
  complete: (id: string, input: CompleteTransferInput) => apiRequest<Transfer>(`${base}/${id}/complete`, { method: 'POST', body: input }),
}

export const transferKeys = {
  all: ['equipment', 'transfers'] as const,
  lists: ['equipment', 'transfers', 'list'] as const,
  list: (query: TransferListQuery) => ['equipment', 'transfers', 'list', query] as const,
  counts: ['equipment', 'transfers', 'counts'] as const,
  detail: (id: string) => ['equipment', 'transfers', 'detail', id] as const,
}

export function useTransfers(query: TransferListQuery, enabled = true) {
  return useQuery({
    queryKey: transferKeys.list(query),
    queryFn: ({ signal }) => transferApi.list(query, signal),
    placeholderData: keepPreviousData,
    enabled,
  })
}

export function useTransferCounts() {
  return useQuery({ queryKey: transferKeys.counts, queryFn: ({ signal }) => transferApi.counts(signal) })
}

export function useTransfer(id: string) {
  return useQuery({ queryKey: transferKeys.detail(id), queryFn: ({ signal }) => transferApi.get(id, signal), enabled: id !== '' })
}

/** Đường dẫn trang in biên bản bàn giao (ngoài khung menu). */
export const transferReportPath = (id: string) => `/thiet-bi/dieu-chuyen/${id}/bien-ban`
