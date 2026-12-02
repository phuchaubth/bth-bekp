import type { InspectionKind } from './equipmentInspections'
import { keepPreviousData, useQuery } from '@tanstack/react-query'
import type { PagedResult } from './admin'
import { apiGetFile, apiRequest } from './http'

/**
 * Trang thiết bị (quyết định 70; CNTT và y tế, quyết định 74): hồ sơ tài sản, cấu hình máy, dòng thời gian, tem QR, danh mục loại,
 * tham số.
 */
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
  | 'Inspection'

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
  Inspection: 'Kiểm định, bảo hiểm',
}

/**
 * Nhóm thiết bị: CNTT do Phòng CNTT quản lý, y tế do Phòng Vật tư – Thiết bị y tế quản lý (quyết định 74); HCQT là tài sản, thiết bị
 * do Phòng Hành chính quản trị quản lý: điều hòa, máy phát điện, thang máy, xe, bàn ghế… (quyết định 76).
 */
export type EquipmentGroup = 'It' | 'Medical' | 'Facility'

export const EQUIPMENT_GROUPS: EquipmentGroup[] = ['It', 'Medical', 'Facility']

export const EQUIPMENT_GROUP_LABELS: Record<EquipmentGroup, string> = {
  It: 'CNTT',
  Medical: 'Y tế',
  Facility: 'HCQT',
}

export interface EquipmentType {
  id: string
  code: string
  name: string
  group: EquipmentGroup
  /** Có ổ lưu trữ dữ liệu: thanh lý phải có biên bản tháo, hủy ổ. */
  hasStorage: boolean
  lifespanYears: number
  isActive: boolean
  /** Số tài sản chưa thanh lý thuộc loại này. */
  assetCount: number
  /**
   * Các lịch kiểm định, bảo hiểm cần theo dõi (quyết định 82): thiết bị thuộc loại này mới lập được lịch đó; thiết bị chưa có lịch
   * hiện ở Kiểm định, bảo hiểm → Chưa lập lịch. Rỗng: không cần lịch nào.
   */
  inspectionKinds: InspectionKind[]
}

export interface SaveEquipmentTypeInput {
  code: string
  name: string
  group: EquipmentGroup
  hasStorage: boolean
  lifespanYears: number
  isActive?: boolean
  inspectionKinds: InspectionKind[]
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
  /** Chi tiết cấu hình nhiều dòng (quyết định 72), thường dán từ công cụ lấy cấu hình máy. */
  detail: string | null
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
  { key: 'detail', label: 'Chi tiết cấu hình', maxLength: 4000, multiline: true },
]

export interface AssetListItem {
  id: string
  code: string
  name: string
  typeId: string
  typeName: string
  /** Nhóm của loại thiết bị. */
  group: EquipmentGroup
  model: string | null
  serialNumber: string | null
  /** Trống: tài sản trong kho thiết bị. */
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
  group: EquipmentGroup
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
  /** Phòng quản lý thiết bị sửa hồ sơ. */
  canEdit: boolean
  /** Phòng quản lý thiết bị, kỹ thuật viên sửa cấu hình máy. */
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
  /** Trống: trong kho thiết bị. */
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
  /** Hạn xử lý phiếu sửa chữa theo mức ưu tiên (giờ làm việc, QĐ-04). */
  slaEmergencyHours: number
  slaHighHours: number
  slaMediumHours: number
  slaLowHours: number
  /** Hệ số rút ngắn hạn cho khoa trọng yếu (0,5 là một nửa). */
  slaCriticalFactor: number
  /** Khoa trọng yếu tính hạn 24/7. */
  slaCritical24h: boolean
  /** Giờ hành chính (HH:mm). */
  workdayStart: string
  workdayEnd: string
  /** Thứ làm việc: "1,2,3,4,5,6" (1 là thứ Hai … 7 là Chủ nhật). */
  workDays: string
  /** Dừng đồng hồ SLA khi chờ linh kiện, gửi hãng. */
  pauseSlaOnWait: boolean
  /** Tự nghiệm thu sau bấy nhiêu ngày khoa không phản hồi; 0 là tắt. */
  autoAcceptDays: number
  /** Phiếu điều chuyển có tổng nguyên giá từ mức này (đồng) phải thêm cấp lãnh đạo duyệt (QĐ-02). */
  transferDirectorThreshold: number
  /** Nhắc kiểm định, hiệu chuẩn, kiểm xạ, bảo hiểm trước hạn bấy nhiêu ngày (quyết định 74): mức gần hạn; 0 là chỉ nhắc từ ngày đến hạn. */
  inspectionWarnDays: number
  /** Báo đến hạn trước bấy nhiêu ngày (quyết định 82), kể cả hôm nay; không lớn hơn `inspectionWarnDays`; 0 là chỉ ngày hết hạn. */
  inspectionDueDays: number
}

export interface EquipmentSettings {
  values: EquipmentSettingsValues
  updatedAtUtc: string | null
  updatedBy: string | null
}

/** Bộ lọc danh sách tài sản; `warehouse` chỉ lấy tài sản trong kho thiết bị; `group` là nhóm CNTT, y tế hoặc HCQT. */
export interface AssetFilter {
  search?: string
  departmentId?: string
  warehouse?: boolean
  typeId?: string
  status?: AssetStatus
  group?: EquipmentGroup
}

export interface AssetListQuery extends AssetFilter {
  page: number
  pageSize: number
}

/** Nhập danh sách tài sản từ Excel (quyết định 72): `commit` sai là chỉ kiểm tra. */
export interface ImportAssetsInput {
  fileName: string
  /** Nội dung file .xlsx dạng data URL (data:…;base64,…) hoặc Base64. */
  contentBase64: string
  commit: boolean
}

export interface AssetImportError {
  /** Số dòng trên Excel. */
  row: number
  /** Tên cột như trên file; null là lỗi chung của dòng. */
  column: string | null
  message: string
}

export interface AssetImportRow {
  row: number
  /** Null: mã sẽ tự sinh khi nhập. */
  code: string | null
  name: string
  typeName: string
  /** Null: kho thiết bị. */
  departmentName: string | null
  status: AssetStatus
}

export interface AssetImportResult {
  /** Đúng khi đã lưu mọi tài sản (khi đó `rows` có mã đã sinh). */
  committed: boolean
  /** Số dòng có dữ liệu dưới dòng tiêu đề. */
  rowCount: number
  errors: AssetImportError[]
  /** Các dòng hợp lệ. */
  rows: AssetImportRow[]
}

/** Phiếu sửa chữa (phần 70b). */
export type RepairPriority = 'Low' | 'Medium' | 'High' | 'Emergency'
export type RepairStatus =
  | 'New'
  | 'Received'
  | 'InProgress'
  | 'WaitingParts'
  | 'SentToVendor'
  | 'Completed'
  | 'Accepted'
  | 'Cancelled'
export type RepairMethod = 'InHouse' | 'Warranty' | 'Outsourced'
export type RepairCause =
  | 'Hardware'
  | 'Software'
  | 'User'
  | 'Power'
  | 'Network'
  | 'Malware'
  | 'Environment'
  | 'Consumables'
  | 'Other'
export type RepairAction =
  | 'FixOnSite'
  | 'ReplacePart'
  | 'Reinstall'
  | 'Reconfigure'
  | 'Clean'
  | 'Guide'
  | 'SendToVendor'
  | 'ReplaceDevice'
  | 'Other'
export type RepairEntryKind = 'Reported' | 'Received' | 'Started' | 'Paused' | 'Completed' | 'Accepted' | 'Returned' | 'Cancelled'
export type RepairView = 'Open' | 'Overdue' | 'AwaitingAcceptance' | 'Closed' | 'All'

export const REPAIR_PRIORITY_LABELS: Record<RepairPriority, string> = {
  Low: 'Thấp',
  Medium: 'Trung bình',
  High: 'Cao',
  Emergency: 'Khẩn cấp',
}

export const REPAIR_PRIORITY_COLORS: Record<RepairPriority, string> = {
  Low: 'default',
  Medium: 'blue',
  High: 'orange',
  Emergency: 'red',
}

export const REPAIR_STATUS_LABELS: Record<RepairStatus, string> = {
  New: 'Mới',
  Received: 'Đã tiếp nhận',
  InProgress: 'Đang xử lý',
  WaitingParts: 'Chờ linh kiện',
  SentToVendor: 'Gửi hãng/bảo hành',
  Completed: 'Hoàn thành',
  Accepted: 'Đã nghiệm thu',
  Cancelled: 'Đã hủy',
}

export const REPAIR_STATUS_COLORS: Record<RepairStatus, string> = {
  New: 'blue',
  Received: 'cyan',
  InProgress: 'processing',
  WaitingParts: 'gold',
  SentToVendor: 'purple',
  Completed: 'lime',
  Accepted: 'success',
  Cancelled: 'default',
}

export const REPAIR_METHOD_LABELS: Record<RepairMethod, string> = {
  InHouse: 'Bệnh viện tự sửa',
  Warranty: 'Bảo hành hãng',
  Outsourced: 'Thuê ngoài',
}

export const REPAIR_CAUSE_LABELS: Record<RepairCause, string> = {
  Hardware: 'Phần cứng hỏng, hao mòn',
  Software: 'Phần mềm, hệ điều hành',
  User: 'Thao tác người dùng',
  Power: 'Nguồn điện',
  Network: 'Mạng, kết nối',
  Malware: 'Virus, mã độc',
  Environment: 'Môi trường (nhiệt, ẩm, bụi)',
  Consumables: 'Vật tư tiêu hao (mực, giấy…)',
  Other: 'Khác, không xác định',
}

export const REPAIR_ACTION_LABELS: Record<RepairAction, string> = {
  FixOnSite: 'Sửa, cân chỉnh tại chỗ',
  ReplacePart: 'Thay linh kiện',
  Reinstall: 'Cài đặt lại, cập nhật phần mềm',
  Reconfigure: 'Cấu hình lại',
  Clean: 'Vệ sinh, bảo dưỡng',
  Guide: 'Hướng dẫn người dùng',
  SendToVendor: 'Gửi hãng, bảo hành',
  ReplaceDevice: 'Thay thiết bị khác',
  Other: 'Khác',
}

export const REPAIR_VIEW_LABELS: Record<RepairView, string> = {
  Open: 'Còn việc',
  Overdue: 'Quá hạn',
  AwaitingAcceptance: 'Chờ nghiệm thu',
  Closed: 'Đã đóng',
  All: 'Tất cả',
}

export interface RepairListItem {
  id: string
  number: string
  assetId: string
  assetCode: string
  assetName: string
  departmentId: string | null
  departmentName: string | null
  critical: boolean
  reporterName: string
  description: string
  priority: RepairPriority
  status: RepairStatus
  reportedAtUtc: string
  dueAtUtc: string
  overdue: boolean
  paused: boolean
  technicianName: string | null
  completedAtUtc: string | null
}

export interface RepairEntry {
  id: string
  kind: RepairEntryKind
  atUtc: string
  text: string
  actorName: string
}

/** Thao tác người xem làm được trên phiếu. */
export interface RepairActions {
  receive: boolean
  assign: boolean
  start: boolean
  pause: boolean
  complete: boolean
  accept: boolean
  return: boolean
  cancel: boolean
}

export interface RepairDetail {
  id: string
  number: string
  assetId: string
  assetCode: string
  assetName: string
  departmentId: string | null
  departmentName: string | null
  critical: boolean
  reporterName: string
  contactPhone: string | null
  description: string
  priority: RepairPriority
  status: RepairStatus
  reportedAtUtc: string
  dueAtUtc: string
  overdue: boolean
  paused: boolean
  receivedAtUtc: string | null
  startedAtUtc: string | null
  completedAtUtc: string | null
  acceptedAtUtc: string | null
  cancelledAtUtc: string | null
  technicianUserId: string | null
  technicianName: string | null
  method: RepairMethod | null
  vendorTicketNumber: string | null
  vendorPromisedDate: string | null
  vendorLate: boolean
  fixed: boolean | null
  cause: RepairCause | null
  causeNote: string | null
  resolution: string | null
  action: RepairAction | null
  laborHours: number
  externalCost: number
  acceptedByName: string | null
  autoAccepted: boolean
  rating: number | null
  feedback: string | null
  returnCount: number
  cancelReason: string | null
  /** Thời gian xử lý hiệu dụng (giờ), trừ thời gian tạm dừng. */
  resolutionHours: number | null
  entries: RepairEntry[]
  actions: RepairActions
}

export interface RepairListQuery {
  search?: string
  view: RepairView
  departmentId?: string
  mine?: boolean
  assetId?: string
  priority?: RepairPriority
  /** Nhóm CNTT, y tế (quyết định 74) hoặc HCQT (quyết định 76) của thiết bị. */
  group?: EquipmentGroup
  page: number
  pageSize: number
}

export interface ReportRepairInput {
  assetId: string
  description: string
  priority: RepairPriority
  contactPhone: string | null
}

export interface ReceiveRepairInput {
  technicianUserId: string | null
  method: RepairMethod
  priority: RepairPriority
}

export interface PauseRepairInput {
  reason: 'WaitingParts' | 'SentToVendor'
  vendorTicketNumber: string | null
  vendorPromisedDate: string | null
  note: string | null
}

export interface CompleteRepairInput {
  fixed: boolean
  cause: RepairCause | null
  causeNote: string | null
  resolution: string
  action: RepairAction | null
  laborHours: number | null
  externalCost: number | null
}

export interface Technician {
  id: string
  fullName: string
  userName: string
}

export interface Holiday {
  date: string
  name: string
}

export interface RepairCount {
  key: string
  label: string
  count: number
}

export interface RepairSummary {
  from: string
  to: string
  open: number
  overdue: number
  paused: number
  awaitingAcceptance: number
  openByStatus: RepairCount[]
  reported: number
  completed: number
  completedOnTime: number
  onTimeRate: number | null
  averageResolutionHours: number | null
  averageRating: number | null
  byDepartment: RepairCount[]
  byCause: RepairCount[]
  byTechnician: RepairCount[]
}

function repairQueryString(query: RepairListQuery): string {
  const params = new URLSearchParams({ view: query.view, page: String(query.page), pageSize: String(query.pageSize) })
  if (query.search?.trim()) params.set('search', query.search.trim())
  if (query.departmentId) params.set('departmentId', query.departmentId)
  if (query.mine) params.set('mine', 'true')
  if (query.assetId) params.set('assetId', query.assetId)
  if (query.priority) params.set('priority', query.priority)
  if (query.group) params.set('group', query.group)
  return params.toString()
}

const base = '/api/v1/equipment'

function assetQueryString(query: AssetListQuery): string {
  const params = assetFilterParams(query)
  params.set('page', String(query.page))
  params.set('pageSize', String(query.pageSize))
  return params.toString()
}

function assetFilterParams(query: AssetFilter): URLSearchParams {
  const params = new URLSearchParams()
  if (query.search?.trim()) params.set('search', query.search.trim())
  if (query.departmentId) params.set('departmentId', query.departmentId)
  if (query.warehouse) params.set('warehouse', 'true')
  if (query.typeId) params.set('typeId', query.typeId)
  if (query.status) params.set('status', query.status)
  if (query.group) params.set('group', query.group)
  return params
}

export const equipmentApi = {
  types: (signal?: AbortSignal) => apiRequest<EquipmentType[]>(`${base}/types`, { signal }),
  createType: (input: SaveEquipmentTypeInput) => apiRequest<EquipmentType>(`${base}/types`, { method: 'POST', body: input }),
  updateType: (id: string, input: SaveEquipmentTypeInput) =>
    apiRequest<EquipmentType>(`${base}/types/${id}`, { method: 'PUT', body: input }),
  settings: (signal?: AbortSignal) => apiRequest<EquipmentSettings>(`${base}/settings`, { signal }),
  /** Lưu một phần tham số (máy chủ giữ nguyên các tham số không gửi). */
  updateSettings: (values: Partial<EquipmentSettingsValues>) =>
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
  /** Excel danh sách tài sản theo bộ lọc (không chia trang), cùng cột với file mẫu nhập. */
  exportAssets: (filter: AssetFilter) => apiGetFile(`${base}/assets/export?${assetFilterParams(filter).toString()}`),
  importTemplate: () => apiGetFile(`${base}/assets/import-template`),
  importAssets: (input: ImportAssetsInput) =>
    apiRequest<AssetImportResult>(`${base}/assets/import`, { method: 'POST', body: input }),
  repairs: (query: RepairListQuery, signal?: AbortSignal) =>
    apiRequest<PagedResult<RepairListItem>>(`${base}/repairs?${repairQueryString(query)}`, { signal }),
  repair: (id: string, signal?: AbortSignal) => apiRequest<RepairDetail>(`${base}/repairs/${id}`, { signal }),
  repairSummary: (signal?: AbortSignal) => apiRequest<RepairSummary>(`${base}/repairs/summary`, { signal }),
  report: (input: ReportRepairInput) => apiRequest<RepairDetail>(`${base}/repairs`, { method: 'POST', body: input }),
  receive: (id: string, input: ReceiveRepairInput) =>
    apiRequest<RepairDetail>(`${base}/repairs/${id}/receive`, { method: 'POST', body: input }),
  start: (id: string) => apiRequest<RepairDetail>(`${base}/repairs/${id}/start`, { method: 'POST' }),
  pause: (id: string, input: PauseRepairInput) => apiRequest<RepairDetail>(`${base}/repairs/${id}/pause`, { method: 'POST', body: input }),
  complete: (id: string, input: CompleteRepairInput) =>
    apiRequest<RepairDetail>(`${base}/repairs/${id}/complete`, { method: 'POST', body: input }),
  accept: (id: string, input: { rating: number | null; feedback: string | null }) =>
    apiRequest<RepairDetail>(`${base}/repairs/${id}/accept`, { method: 'POST', body: input }),
  returnRepair: (id: string, reason: string) =>
    apiRequest<RepairDetail>(`${base}/repairs/${id}/return`, { method: 'POST', body: { reason } }),
  cancel: (id: string, reason: string) => apiRequest<RepairDetail>(`${base}/repairs/${id}/cancel`, { method: 'POST', body: { reason } }),
  technicians: (signal?: AbortSignal) => apiRequest<Technician[]>(`${base}/technicians`, { signal }),
  holidays: (signal?: AbortSignal) => apiRequest<Holiday[]>(`${base}/holidays`, { signal }),
  addHolidays: (input: { from: string; to: string | null; name: string }) =>
    apiRequest<Holiday[]>(`${base}/holidays`, { method: 'POST', body: input }),
  removeHoliday: (date: string) => apiRequest<Holiday[]>(`${base}/holidays/${date}`, { method: 'DELETE' }),
  criticalDepartments: (signal?: AbortSignal) => apiRequest<string[]>(`${base}/critical-departments`, { signal }),
  setCriticalDepartments: (departmentIds: string[]) =>
    apiRequest<string[]>(`${base}/critical-departments`, { method: 'PUT', body: { departmentIds } }),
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
  /** Phiếu sửa chữa: đổi phiếu thì tải lại danh sách, dashboard (cùng tiền tố). */
  repairs: ['equipment', 'repairs'] as const,
  repairList: (query: RepairListQuery) => ['equipment', 'repairs', 'list', query] as const,
  repair: (id: string) => ['equipment', 'repairs', 'detail', id] as const,
  repairSummary: ['equipment', 'repairs', 'summary'] as const,
  technicians: ['equipment', 'technicians'] as const,
  holidays: ['equipment', 'holidays'] as const,
  criticalDepartments: ['equipment', 'critical-departments'] as const,
}

export function useEquipmentTypes(enabled = true) {
  return useQuery({ queryKey: equipmentKeys.types, queryFn: ({ signal }) => equipmentApi.types(signal), enabled })
}

export function useEquipmentSettings(enabled = true) {
  return useQuery({ queryKey: equipmentKeys.settings, queryFn: ({ signal }) => equipmentApi.settings(signal), enabled })
}

export function useAssets(query: AssetListQuery, enabled = true) {
  return useQuery({
    queryKey: equipmentKeys.list(query),
    queryFn: ({ signal }) => equipmentApi.assets(query, signal),
    placeholderData: keepPreviousData,
    enabled,
  })
}

export function useAsset(id: string) {
  return useQuery({ queryKey: equipmentKeys.asset(id), queryFn: ({ signal }) => equipmentApi.asset(id, signal) })
}

export function useRepairs(query: RepairListQuery, enabled = true) {
  return useQuery({
    queryKey: equipmentKeys.repairList(query),
    queryFn: ({ signal }) => equipmentApi.repairs(query, signal),
    placeholderData: keepPreviousData,
    enabled,
  })
}

export function useRepair(id: string) {
  return useQuery({ queryKey: equipmentKeys.repair(id), queryFn: ({ signal }) => equipmentApi.repair(id, signal) })
}

export function useRepairSummary() {
  return useQuery({ queryKey: equipmentKeys.repairSummary, queryFn: ({ signal }) => equipmentApi.repairSummary(signal) })
}

export function useTechnicians(enabled = true) {
  return useQuery({ queryKey: equipmentKeys.technicians, queryFn: ({ signal }) => equipmentApi.technicians(signal), enabled })
}

export function useHolidays(enabled = true) {
  return useQuery({ queryKey: equipmentKeys.holidays, queryFn: ({ signal }) => equipmentApi.holidays(signal), enabled })
}

export function useCriticalDepartments(enabled = true) {
  return useQuery({
    queryKey: equipmentKeys.criticalDepartments,
    queryFn: ({ signal }) => equipmentApi.criticalDepartments(signal),
    enabled,
  })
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
