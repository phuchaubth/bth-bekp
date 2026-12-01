import { useQuery } from '@tanstack/react-query'
import type { AssetStatus } from './equipment'
import { apiRequest } from './http'

/** Kiểm kê thiết bị CNTT bằng tem QR (quyết định 70, phần 70c): đợt kiểm kê, quét tem, đối chiếu, khóa sổ, biên bản. */
export type InventoryStatus = 'Open' | 'Closed'
export type InventoryCondition = 'Good' | 'Broken' | 'Unused'
export type InventoryResult = 'Pending' | 'Matched' | 'Missing' | 'Extra' | 'WrongLocation' | 'WrongCondition'

export const INVENTORY_CONDITION_LABELS: Record<InventoryCondition, string> = {
  Good: 'Tốt',
  Broken: 'Hỏng',
  Unused: 'Không sử dụng',
}

export const INVENTORY_RESULT_LABELS: Record<InventoryResult, string> = {
  Pending: 'Chưa kiểm',
  Matched: 'Khớp',
  Missing: 'Thiếu',
  Extra: 'Thừa',
  WrongLocation: 'Sai vị trí',
  WrongCondition: 'Sai tình trạng',
}

export const INVENTORY_RESULT_COLORS: Record<InventoryResult, string> = {
  Pending: 'default',
  Matched: 'success',
  Missing: 'error',
  Extra: 'purple',
  WrongLocation: 'warning',
  WrongCondition: 'orange',
}

export interface InventoryAuditListItem {
  id: string
  name: string
  scopeLabel: string
  status: InventoryStatus
  createdAtUtc: string
  createdByName: string
  closedAtUtc: string | null
  /** Tài sản trong danh sách sổ sách của đợt. */
  listed: number
  /** Số tài sản trong danh sách đã thấy. */
  found: number
  extra: number
}

export interface InventoryLine {
  id: string
  assetId: string | null
  code: string | null
  name: string
  listed: boolean
  bookDepartmentId: string | null
  bookDepartmentName: string | null
  bookLocation: string | null
  bookStatus: AssetStatus | null
  found: boolean
  foundDepartmentId: string | null
  foundDepartmentName: string | null
  condition: InventoryCondition | null
  needsRelabel: boolean
  note: string | null
  foundAtUtc: string | null
  foundByName: string | null
  result: InventoryResult
  wrongLocation: boolean
  wrongCondition: boolean
}

export interface InventoryProgress {
  key: string
  label: string
  listed: number
  found: number
}

export interface InventoryAudit {
  id: string
  name: string
  scopeLabel: string
  note: string | null
  status: InventoryStatus
  createdAtUtc: string
  createdByName: string
  closedAtUtc: string | null
  closedByName: string | null
  results: Record<InventoryResult, number>
  needsRelabel: number
  progress: InventoryProgress[]
  lines: InventoryLine[]
  actions: { scan: boolean; close: boolean }
}

export interface OpenInventoryInput {
  name: string
  departmentIds: string[]
  includeWarehouse: boolean
  note: string | null
}

/** Nơi thấy: kho Phòng CNTT, một khoa, hoặc không ghi (thấy đúng nơi trên sổ). */
export interface FoundPlace {
  foundDepartmentId: string | null
  foundInWarehouse: boolean
}

export interface ScanInventoryInput extends FoundPlace {
  code: string
  condition: InventoryCondition
  needsRelabel: boolean
  note: string | null
}

export interface UnknownInventoryInput extends FoundPlace {
  code: string | null
  description: string
  condition: InventoryCondition
  note: string | null
}

export interface InventoryScan {
  line: InventoryLine
  /** Tài sản đã ghi trước đó: lần quét này cập nhật kết quả. */
  again: boolean
}

const base = '/api/v1/equipment/inventories'

export const inventoryApi = {
  list: (signal?: AbortSignal) => apiRequest<InventoryAuditListItem[]>(base, { signal }),
  open: (input: OpenInventoryInput) => apiRequest<InventoryAudit>(base, { method: 'POST', body: input }),
  get: (id: string, signal?: AbortSignal) => apiRequest<InventoryAudit>(`${base}/${id}`, { signal }),
  scan: (id: string, input: ScanInventoryInput) => apiRequest<InventoryScan>(`${base}/${id}/scan`, { method: 'POST', body: input }),
  unknown: (id: string, input: UnknownInventoryInput) => apiRequest<InventoryScan>(`${base}/${id}/unknown`, { method: 'POST', body: input }),
  close: (id: string) => apiRequest<InventoryAudit>(`${base}/${id}/close`, { method: 'POST' }),
}

export const inventoryKeys = {
  all: ['equipment', 'inventories'] as const,
  list: ['equipment', 'inventories', 'list'] as const,
  audit: (id: string) => ['equipment', 'inventories', 'detail', id] as const,
}

export function useInventories() {
  return useQuery({ queryKey: inventoryKeys.list, queryFn: ({ signal }) => inventoryApi.list(signal) })
}

export function useInventory(id: string) {
  return useQuery({ queryKey: inventoryKeys.audit(id), queryFn: ({ signal }) => inventoryApi.get(id, signal), enabled: id !== '' })
}

/** Đường dẫn trang in biên bản kiểm kê (ngoài khung menu). */
export const inventoryReportPath = (id: string) => `/thiet-bi/kiem-ke/${id}/bien-ban`
