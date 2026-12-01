import { keepPreviousData, useQuery } from '@tanstack/react-query'
import type { PagedResult } from './admin'
import { apiRequest } from './http'

/** Thiết bị CNTT (quyết định 70): hồ sơ tài sản, cấu hình máy, dòng thời gian, tem QR, danh mục loại, tham số. */
export type AssetStatus = 'InStock' | 'InUse' | 'Broken' | 'UnderRepair' | 'PendingDisposal' | 'Disposed'

export type AssetEventKind =
  | 'Created'
  | 'Updated'
  | 'ConfigurationChanged'
  | 'StatusChanged'
  | 'Repair'
  | 'Maintenance'
  | 'Transfer'
  | 'Disposal'
  | 'Inventory'

export const ASSET_STATUS_LABELS: Record<AssetStatus, string> = {
  InStock: 'Trong kho',
  InUse: 'Đang sử dụng',
  Broken: 'Hỏng',
  UnderRepair: 'Đang sửa chữa',
  PendingDisposal: 'Chờ thanh lý',
  Disposed: 'Đã thanh lý',
}

export const ASSET_STATUS_COLORS: Record<AssetStatus, string> = {
  InStock: 'default',
  InUse: 'success',
  Broken: 'error',
  UnderRepair: 'processing',
  PendingDisposal: 'warning',
  Disposed: 'default',
}

/** Trạng thái chọn được khi lập, sửa hồ sơ; các trạng thái khác do phiếu sửa chữa, thanh lý quyết định. */
export const MANUAL_ASSET_STATUSES: AssetStatus[] = ['InStock', 'InUse', 'Broken']

export const ASSET_EVENT_LABELS: Record<AssetEventKind, string> = {
  Created: 'Lập hồ sơ',
  Updated: 'Sửa hồ sơ',
  ConfigurationChanged: 'Đổi cấu hình',
  StatusChanged: 'Đổi trạng thái',
  Repair: 'Sửa chữa',
  Maintenance: 'Bảo trì',
  Transfer: 'Điều chuyển',
  Disposal: 'Thanh lý',
  Inventory: 'Kiểm kê',
}

export interface EquipmentType {
  id: string
  code: string
  name: string
  /** Có ổ lưu trữ dữ liệu: thanh lý phải có biên bản tháo, hủy ổ. */
  hasStorage: boolean
  lifespanYears: number
  isActive: boolean
  /** Số tài sản chưa thanh lý thuộc loại này. */
  assetCount: number
}

export interface SaveEquipmentTypeInput {
  code: string
  name: string
  hasStorage: boolean
  lifespanYears: number
  isActive?: boolean
}

export interface AssetConfiguration {
  hostname: string | null
  ipAddress: string | null
  macAddress: string | null
  cpu: string | null
  ram: string | null
  storage: string | null
  operatingSystem: string | null
  license: string | null
  software: string | null
}

/** Các trường cấu hình theo thứ tự trên màn hình, độ dài tối đa như máy chủ. */
export const CONFIGURATION_FIELDS: { key: keyof AssetConfiguration; label: string; maxLength: number; multiline?: boolean }[] = [
  { key: 'hostname', label: 'Tên máy', maxLength: 63 },
  { key: 'ipAddress', label: 'Địa chỉ IP', maxLength: 45 },
  { key: 'macAddress', label: 'Địa chỉ MAC', maxLength: 17 },
  { key: 'cpu', label: 'CPU', maxLength: 150 },
  { key: 'ram', label: 'RAM', maxLength: 50 },
  { key: 'storage', label: 'Ổ cứng', maxLength: 150 },
  { key: 'operatingSystem', label: 'Hệ điều hành', maxLength: 100 },
  { key: 'license', label: 'Bản quyền HĐH/Office', maxLength: 100 },
  { key: 'software', label: 'Phần mềm cài đặt', maxLength: 500, multiline: true },
]

export interface AssetListItem {
  id: string
  code: string
  name: string
  typeId: string
  typeName: string
  model: string | null
  serialNumber: string | null
  /** Trống: tài sản trong kho Phòng CNTT. */
  departmentId: string | null
  departmentName: string | null
  location: string | null
  assignedTo: string | null
  status: AssetStatus
  warrantyUntil: string | null
  warrantyExpiringSoon: boolean
  hostname: string | null
  ipAddress: string | null
}

export interface AssetEvent {
  id: string
  kind: AssetEventKind
  atUtc: string
  description: string
  actorName: string
  referenceId: string | null
  referenceNumber: string | null
}

export interface AssetDetail {
  id: string
  code: string
  name: string
  typeId: string
  typeName: string
  typeHasStorage: boolean
  manufacturer: string | null
  model: string | null
  serialNumber: string | null
  departmentId: string | null
  departmentName: string | null
  location: string | null
  assignedTo: string | null
  status: AssetStatus
  purchaseDate: string | null
  inServiceDate: string | null
  cost: number
  supplier: string | null
  warrantyUntil: string | null
  underWarranty: boolean
  warrantyExpiringSoon: boolean
  /** Số năm đã dùng (từ ngày đưa vào sử dụng, hoặc ngày mua). */
  ageYears: number | null
  lifespanYears: number
  contractNumber: string | null
  notes: string | null
  configuration: AssetConfiguration
  createdAtUtc: string
  updatedAtUtc: string
  /** Mới nhất trước. */
  events: AssetEvent[]
  /** Phòng CNTT sửa hồ sơ. */
  canEdit: boolean
  /** Phòng CNTT, kỹ thuật viên sửa cấu hình máy. */
  canEditConfiguration: boolean
}

export interface SaveAssetInput {
  /** Trống khi lập: tự sinh theo mẫu (tham số cho phép); khi sửa, mã không đổi. */
  code?: string | null
  name: string
  typeId: string
  manufacturer: string | null
  model: string | null
  serialNumber: string | null
  /** Trống: trong kho Phòng CNTT. */
  departmentId: string | null
  location: string | null
  assignedTo: string | null
  status: AssetStatus
  purchaseDate: string | null
  inServiceDate: string | null
  cost: number | null
  supplier: string | null
  warrantyUntil: string | null
  contractNumber: string | null
  notes: string | null
  configuration?: AssetConfiguration | null
}

export interface AssetLabel {
  id: string
  code: string
  name: string
  typeName: string
  departmentName: string | null
  location: string | null
}

export interface EquipmentSettingsValues {
  /** Mẫu mã tài sản tự sinh, ví dụ {LOAI}-{KHOA}-{NAM}-{STT:5}. */
  assetCodePattern: string
  /** Để trống mã khi lập hồ sơ thì tự sinh; tắt thì bắt buộc nhập mã. */
  autoAssetCode: boolean
  /** Báo sắp hết bảo hành trước bấy nhiêu ngày; 0 là không báo. */
  warrantyWarnDays: number
}

export interface EquipmentSettings {
  values: EquipmentSettingsValues
  updatedAtUtc: string | null
  updatedBy: string | null
}

/** Bộ lọc danh sách tài sản; `warehouse` chỉ lấy tài sản trong kho Phòng CNTT. */
export interface AssetListQuery {
  search?: string
  departmentId?: string
  warehouse?: boolean
  typeId?: string
  status?: AssetStatus
  page: number
  pageSize: number
}

const base = '/api/v1/equipment'

function assetQueryString(query: AssetListQuery): string {
  const params = new URLSearchParams({ page: String(query.page), pageSize: String(query.pageSize) })
  if (query.search?.trim()) params.set('search', query.search.trim())
  if (query.departmentId) params.set('departmentId', query.departmentId)
  if (query.warehouse) params.set('warehouse', 'true')
  if (query.typeId) params.set('typeId', query.typeId)
  if (query.status) params.set('status', query.status)
  return params.toString()
}

export const equipmentApi = {
  types: (signal?: AbortSignal) => apiRequest<EquipmentType[]>(`${base}/types`, { signal }),
  createType: (input: SaveEquipmentTypeInput) => apiRequest<EquipmentType>(`${base}/types`, { method: 'POST', body: input }),
  updateType: (id: string, input: SaveEquipmentTypeInput) =>
    apiRequest<EquipmentType>(`${base}/types/${id}`, { method: 'PUT', body: input }),
  settings: (signal?: AbortSignal) => apiRequest<EquipmentSettings>(`${base}/settings`, { signal }),
  updateSettings: (values: EquipmentSettingsValues) =>
    apiRequest<EquipmentSettings>(`${base}/settings`, { method: 'PUT', body: values }),
  assets: (query: AssetListQuery, signal?: AbortSignal) =>
    apiRequest<PagedResult<AssetListItem>>(`${base}/assets?${assetQueryString(query)}`, { signal }),
  asset: (id: string, signal?: AbortSignal) => apiRequest<AssetDetail>(`${base}/assets/${id}`, { signal }),
  lookup: (code: string, signal?: AbortSignal) =>
    apiRequest<AssetDetail>(`${base}/assets/lookup?code=${encodeURIComponent(code)}`, { signal }),
  createAsset: (input: SaveAssetInput) => apiRequest<AssetDetail>(`${base}/assets`, { method: 'POST', body: input }),
  updateAsset: (id: string, input: SaveAssetInput) => apiRequest<AssetDetail>(`${base}/assets/${id}`, { method: 'PUT', body: input }),
  updateConfiguration: (id: string, input: AssetConfiguration) =>
    apiRequest<AssetDetail>(`${base}/assets/${id}/configuration`, { method: 'PUT', body: input }),
  labels: (ids: string[]) => apiRequest<AssetLabel[]>(`${base}/assets/labels`, { method: 'POST', body: { ids } }),
}

export const equipmentKeys = {
  all: ['equipment'] as const,
  types: ['equipment', 'types'] as const,
  settings: ['equipment', 'settings'] as const,
  assets: ['equipment', 'assets'] as const,
  /** Mọi trang danh sách tài sản (tải lại sau khi lập, sửa; không tải lại hồ sơ vừa nhận về). */
  lists: ['equipment', 'assets', 'list'] as const,
  list: (query: AssetListQuery) => ['equipment', 'assets', 'list', query] as const,
  asset: (id: string) => ['equipment', 'assets', 'detail', id] as const,
  lookup: (code: string) => ['equipment', 'assets', 'lookup', code] as const,
  labels: (ids: readonly string[]) => ['equipment', 'assets', 'labels', ...ids] as const,
}

export function useEquipmentTypes(enabled = true) {
  return useQuery({ queryKey: equipmentKeys.types, queryFn: ({ signal }) => equipmentApi.types(signal), enabled })
}

export function useEquipmentSettings(enabled = true) {
  return useQuery({ queryKey: equipmentKeys.settings, queryFn: ({ signal }) => equipmentApi.settings(signal), enabled })
}

export function useAssets(query: AssetListQuery) {
  return useQuery({
    queryKey: equipmentKeys.list(query),
    queryFn: ({ signal }) => equipmentApi.assets(query, signal),
    placeholderData: keepPreviousData,
  })
}

export function useAsset(id: string) {
  return useQuery({ queryKey: equipmentKeys.asset(id), queryFn: ({ signal }) => equipmentApi.asset(id, signal) })
}

/** Trang mở từ mã QR trên tem: tra mã tài sản rồi chuyển sang hồ sơ (mã có thể chứa "/", nên nằm ở tham số `ma`). */
export const ASSET_CODE_PATH = '/thiet-bi/ma'

/** Trang in tem QR (ngoài khung menu, khổ A4). */
export const ASSET_LABELS_PATH = '/thiet-bi/in-tem'

/** Nội dung mã QR trên tem: đường dẫn trang tra mã của phần mềm này. */
export const assetCodeUrl = (code: string, origin: string = window.location.origin) =>
  `${origin}${ASSET_CODE_PATH}?ma=${encodeURIComponent(code)}`

const ASSET_CODE = /^[A-Z0-9][A-Z0-9._/-]{0,39}$/

/** Chuẩn hóa mã do người dùng gõ hoặc quét như máy chủ (bỏ khoảng trắng đầu cuối, chữ in hoa); sai dạng thì null. */
export function normalizeAssetCode(value: string | null | undefined): string | null {
  const code = (value ?? '').trim().toUpperCase()
  return ASSET_CODE.test(code) ? code : null
}

/**
 * Mã tài sản đọc từ mã QR hoặc máy quét 2D: đường dẫn tem của phần mềm này (…/thiet-bi/ma?ma=MÃ), đường dẫn tem của ứng dụng
 * Quản lý trang thiết bị CNTT cũ (…/qr/MÃ), hoặc chính mã tài sản. Không nhận ra thì null.
 */
export function assetCodeFromScan(text: string): string | null {
  const value = text.trim()
  if (!/^https?:\/\//i.test(value)) {
    return normalizeAssetCode(value)
  }
  let url: URL
  try {
    url = new URL(value)
  } catch {
    return null
  }
  const fromQuery = url.searchParams.get('ma')
  if (fromQuery !== null) {
    return normalizeAssetCode(fromQuery)
  }
  const legacy = /\/qr\/(.+)$/i.exec(url.pathname)
  if (!legacy) {
    return null
  }
  try {
    return normalizeAssetCode(decodeURIComponent(legacy[1]))
  } catch {
    return null
  }
}

/** Tiền Việt Nam: 12.500.000 đ. */
export function formatMoney(value: number | null | undefined): string {
  return value === null || value === undefined ? '—' : `${value.toLocaleString('vi-VN', { maximumFractionDigits: 0 })} đ`
}
