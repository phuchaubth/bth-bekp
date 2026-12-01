import { keepPreviousData, useQuery } from '@tanstack/react-query'
import type { PagedResult } from './admin'
import type { RepairCount } from './equipment'
import { apiRequest } from './http'

/** Bảo trì định kỳ thiết bị CNTT (quyết định 70, phần 70c): kế hoạch theo loại thiết bị, phiếu sinh theo kỳ, checklist. */
export type MaintenanceStatus = 'Open' | 'Done' | 'Skipped'
export type MaintenanceItemResult = 'Pass' | 'Fail'
export type MaintenanceView = 'Open' | 'Overdue' | 'Closed' | 'All'

export const MAINTENANCE_STATUS_LABELS: Record<MaintenanceStatus, string> = {
  Open: 'Chưa làm',
  Done: 'Đã làm',
  Skipped: 'Bỏ qua',
}

export const MAINTENANCE_STATUS_COLORS: Record<MaintenanceStatus, string> = {
  Open: 'blue',
  Done: 'success',
  Skipped: 'default',
}

export const MAINTENANCE_VIEW_LABELS: Record<MaintenanceView, string> = {
  Open: 'Chưa làm',
  Overdue: 'Quá hạn',
  Closed: 'Đã làm, bỏ qua',
  All: 'Tất cả',
}

/** Chu kỳ dạng chữ: 1 hằng tháng, 3 hằng quý, 12 hằng năm, còn lại "n tháng một lần". */
export function intervalLabel(months: number): string {
  switch (months) {
    case 1:
      return 'Hằng tháng'
    case 3:
      return 'Hằng quý'
    case 12:
      return 'Hằng năm'
    default:
      return months % 12 === 0 ? `${months / 12} năm một lần` : `${months} tháng một lần`
  }
}

export interface MaintenancePlan {
  id: string
  name: string
  typeId: string
  typeName: string
  /** Trống là thiết bị của mọi khoa. */
  departmentId: string | null
  departmentName: string | null
  intervalMonths: number
  /** Kỳ đầu đến hạn (yyyy-MM-dd). */
  startDate: string
  endDate: string | null
  /** Sinh phiếu trước ngày đến hạn bấy nhiêu ngày. */
  leadDays: number
  isActive: boolean
  items: string[]
  /** Số thiết bị đang sử dụng thuộc kế hoạch. */
  assetCount: number
  openOrders: number
  updatedAtUtc: string
}

export interface SaveMaintenancePlanInput {
  name: string
  typeId: string
  departmentId: string | null
  intervalMonths: number
  startDate: string
  endDate: string | null
  leadDays: number
  items: string[]
  isActive: boolean
}

export interface MaintenanceListItem {
  id: string
  number: string
  planId: string
  planName: string
  assetId: string
  assetCode: string
  assetName: string
  departmentId: string | null
  departmentName: string | null
  dueDate: string
  status: MaintenanceStatus
  overdue: boolean
  closedAtUtc: string | null
  closedByName: string | null
  failedItems: number
}

export interface MaintenanceItem {
  position: number
  text: string
  result: MaintenanceItemResult | null
  note: string | null
}

export interface MaintenanceOrder extends Omit<MaintenanceListItem, 'failedItems'> {
  onTime: boolean
  items: MaintenanceItem[]
  note: string | null
  laborHours: number
  skipReason: string | null
  repairTicketId: string | null
  repairTicketNumber: string | null
  createdAtUtc: string
  actions: { complete: boolean; skip: boolean }
}

export interface MaintenanceListQuery {
  search?: string
  view: MaintenanceView
  departmentId?: string
  planId?: string
  assetId?: string
  page: number
  pageSize: number
}

export interface CompleteMaintenanceInput {
  items: { result: MaintenanceItemResult; note: string | null }[]
  note: string | null
  laborHours: number | null
  createRepair: boolean
}

export interface MaintenanceSummary {
  from: string
  to: string
  open: number
  overdue: number
  /** Phiếu đến hạn trong khoảng (tới hôm nay). */
  due: number
  doneOnTime: number
  /** Tỷ lệ tuân thủ (%): làm đúng hạn / đến hạn. */
  complianceRate: number | null
  done: number
  skipped: number
  failedItems: number
  overdueByDepartment: RepairCount[]
}

function queryString(query: MaintenanceListQuery): string {
  const params = new URLSearchParams({ view: query.view, page: String(query.page), pageSize: String(query.pageSize) })
  if (query.search?.trim()) params.set('search', query.search.trim())
  if (query.departmentId) params.set('departmentId', query.departmentId)
  if (query.planId) params.set('planId', query.planId)
  if (query.assetId) params.set('assetId', query.assetId)
  return params.toString()
}

const base = '/api/v1/equipment'

export const maintenanceApi = {
  plans: (signal?: AbortSignal) => apiRequest<MaintenancePlan[]>(`${base}/maintenance-plans`, { signal }),
  createPlan: (input: SaveMaintenancePlanInput) =>
    apiRequest<MaintenancePlan>(`${base}/maintenance-plans`, { method: 'POST', body: input }),
  updatePlan: (id: string, input: SaveMaintenancePlanInput) =>
    apiRequest<MaintenancePlan>(`${base}/maintenance-plans/${id}`, { method: 'PUT', body: input }),
  orders: (query: MaintenanceListQuery, signal?: AbortSignal) =>
    apiRequest<PagedResult<MaintenanceListItem>>(`${base}/maintenance?${queryString(query)}`, { signal }),
  order: (id: string, signal?: AbortSignal) => apiRequest<MaintenanceOrder>(`${base}/maintenance/${id}`, { signal }),
  complete: (id: string, input: CompleteMaintenanceInput) =>
    apiRequest<MaintenanceOrder>(`${base}/maintenance/${id}/complete`, { method: 'POST', body: input }),
  skip: (id: string, reason: string) =>
    apiRequest<MaintenanceOrder>(`${base}/maintenance/${id}/skip`, { method: 'POST', body: { reason } }),
  summary: (signal?: AbortSignal) => apiRequest<MaintenanceSummary>(`${base}/maintenance/summary`, { signal }),
}

export const maintenanceKeys = {
  /** Mọi dữ liệu bảo trì: làm phiếu, sửa kế hoạch thì tải lại danh sách, số liệu. */
  all: ['equipment', 'maintenance'] as const,
  plans: ['equipment', 'maintenance', 'plans'] as const,
  lists: ['equipment', 'maintenance', 'list'] as const,
  list: (query: MaintenanceListQuery) => ['equipment', 'maintenance', 'list', query] as const,
  order: (id: string) => ['equipment', 'maintenance', 'detail', id] as const,
  summary: ['equipment', 'maintenance', 'summary'] as const,
}

export function useMaintenancePlans(enabled = true) {
  return useQuery({ queryKey: maintenanceKeys.plans, queryFn: ({ signal }) => maintenanceApi.plans(signal), enabled })
}

export function useMaintenanceOrders(query: MaintenanceListQuery, enabled = true) {
  return useQuery({
    queryKey: maintenanceKeys.list(query),
    queryFn: ({ signal }) => maintenanceApi.orders(query, signal),
    placeholderData: keepPreviousData,
    enabled,
  })
}

export function useMaintenanceOrder(id: string) {
  return useQuery({ queryKey: maintenanceKeys.order(id), queryFn: ({ signal }) => maintenanceApi.order(id, signal), enabled: id !== '' })
}

export function useMaintenanceSummary() {
  return useQuery({ queryKey: maintenanceKeys.summary, queryFn: ({ signal }) => maintenanceApi.summary(signal) })
}
