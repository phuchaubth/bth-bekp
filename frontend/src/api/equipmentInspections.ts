import { keepPreviousData, useQuery } from '@tanstack/react-query'
import type { PagedResult } from './admin'
import type { AssetStatus, EquipmentGroup } from './equipment'
import { apiRequest } from './http'

/**
 * Kiểm định, hiệu chuẩn, kiểm xạ thiết bị (quyết định 74) và bảo hiểm xe máy, xe ô tô (quyết định 77): lịch theo thiết bị (loại, chu
 * kỳ, hạn tiếp theo), các lần ghi theo giấy chứng nhận, nhắc theo ba mức hết hạn, đến hạn, gần hạn và lịch không đạt; loại thiết bị
 * ghi các lịch cần theo dõi, thiết bị thuộc loại cần mà chưa có lịch là "chưa lập lịch" (quyết định 82).
 */
export type InspectionKind = 'Verification' | 'Calibration' | 'RadiationSafety' | 'CompulsoryInsurance' | 'VoluntaryInsurance'
export type InspectionResult = 'Pass' | 'Fail'
export type InspectionState = 'Valid' | 'DueSoon' | 'Due' | 'Overdue' | 'Failed' | 'Paused'
export type InspectionView = 'Attention' | 'Active' | 'Paused' | 'All'

export const INSPECTION_KINDS: InspectionKind[] = ['Verification', 'Calibration', 'RadiationSafety', 'CompulsoryInsurance', 'VoluntaryInsurance']

export const INSPECTION_KIND_LABELS: Record<InspectionKind, string> = {
  Verification: 'Kiểm định',
  Calibration: 'Hiệu chuẩn',
  RadiationSafety: 'Kiểm xạ',
  CompulsoryInsurance: 'Bảo hiểm bắt buộc',
  VoluntaryInsurance: 'Bảo hiểm tự nguyện',
}

/** Bảo hiểm xe (quyết định 77): mỗi lần ghi là một lần cấp mới, gia hạn; không có kết quả Đạt/Không đạt. */
export function isInsurance(kind: InspectionKind): boolean {
  return kind === 'CompulsoryInsurance' || kind === 'VoluntaryInsurance'
}

export const INSPECTION_RESULT_LABELS: Record<InspectionResult, string> = {
  Pass: 'Đạt',
  Fail: 'Không đạt',
}

/** Ba mức nhắc theo hạn (quyết định 82): gần hạn, đến hạn, hết hạn. */
export const INSPECTION_STATE_LABELS: Record<InspectionState, string> = {
  Valid: 'Còn hạn',
  DueSoon: 'Gần hạn',
  Due: 'Đến hạn',
  Overdue: 'Hết hạn',
  Failed: 'Không đạt',
  Paused: 'Tạm ngưng',
}

/** Màu nhãn tình trạng (màu nhãn có sẵn của Ant Design, đậm dần theo mức nhắc; luôn kèm chữ, không dùng màu một mình). */
export const INSPECTION_STATE_COLORS: Record<InspectionState, string> = {
  Valid: 'success',
  DueSoon: 'gold',
  Due: 'volcano',
  Overdue: 'error',
  Failed: 'error',
  Paused: 'default',
}

export const INSPECTION_VIEW_LABELS: Record<InspectionView, string> = {
  Attention: 'Cần xử lý',
  Active: 'Đang theo dõi',
  Paused: 'Tạm ngưng',
  All: 'Tất cả',
}

export interface InspectionListItem {
  id: string
  assetId: string
  assetCode: string
  assetName: string
  typeName: string
  group: EquipmentGroup
  /** Trống: thiết bị trong kho. */
  departmentId: string | null
  departmentName: string | null
  assetStatus: AssetStatus
  kind: InspectionKind
  intervalMonths: number
  dueDate: string
  /** Số ngày còn đến hạn; âm là quá hạn. */
  daysLeft: number
  state: InspectionState
  lastPerformedOn: string | null
  lastResult: InspectionResult | null
  lastCertificateNumber: string | null
  note: string | null
}

export interface InspectionListQuery {
  search?: string
  view: InspectionView
  departmentId?: string
  warehouse?: boolean
  group?: EquipmentGroup
  kind?: InspectionKind
  page: number
  pageSize: number
}

/**
 * Số lịch cần nhắc trong phạm vi người xem: hết hạn, đến hạn, gần hạn, không đạt, đang theo dõi; `missing`: lịch còn thiếu (thiết
 * bị thuộc loại cần lịch mà chưa lập, quyết định 82); `warnDays`, `dueDays`: số ngày báo trước của mức gần hạn, đến hạn (tham số).
 */
export interface InspectionSummary {
  overdue: number
  due: number
  dueSoon: number
  failed: number
  missing: number
  active: number
  warnDays: number
  dueDays: number
}

/** Một lịch còn thiếu: thiết bị thuộc loại cần lịch `kind` mà chưa lập lịch đó (quyết định 82). */
export interface MissingInspectionItem {
  assetId: string
  assetCode: string
  assetName: string
  typeName: string
  group: EquipmentGroup
  /** Trống: thiết bị trong kho. */
  departmentId: string | null
  departmentName: string | null
  assetStatus: AssetStatus
  kind: InspectionKind
}

export interface MissingInspectionQuery {
  search?: string
  departmentId?: string
  warehouse?: boolean
  group?: EquipmentGroup
  kind?: InspectionKind
  page: number
  pageSize: number
}

export interface InspectionScheduleItem {
  id: string
  kind: InspectionKind
  intervalMonths: number
  dueDate: string
  daysLeft: number
  state: InspectionState
  isActive: boolean
  note: string | null
  lastPerformedOn: string | null
  lastResult: InspectionResult | null
  lastCertificateNumber: string | null
  /** Đã ghi lần kiểm định nào chưa (chưa thì xóa được khi lập nhầm). */
  hasRecords: boolean
}

export interface InspectionRecordItem {
  id: string
  scheduleId: string
  kind: InspectionKind
  performedOn: string
  result: InspectionResult
  validUntil: string | null
  organization: string
  certificateNumber: string | null
  note: string | null
  recordedByName: string
  recordedAtUtc: string
}

export interface AssetInspections {
  assetId: string
  schedules: InspectionScheduleItem[]
  /** Mới nhất trước. */
  records: InspectionRecordItem[]
  /** Phòng quản lý thiết bị: thêm, sửa, xóa lịch. */
  canManage: boolean
  /** Phòng quản lý thiết bị, kỹ thuật viên: ghi kết quả. */
  canRecord: boolean
  warnDays: number
  /** Các lịch loại thiết bị cần theo dõi (quyết định 82): chỉ lập được lịch các loại này; loại chưa có lịch là còn thiếu. */
  requiredKinds: InspectionKind[]
  dueDays: number
}

export interface CreateInspectionSchedulesInput {
  assetIds: string[]
  kind: InspectionKind
  intervalMonths: number
  dueDate: string
  note: string | null
}

export interface UpdateInspectionScheduleInput {
  intervalMonths: number
  dueDate: string
  isActive: boolean
  note: string | null
}

export interface RecordInspectionInput {
  performedOn: string
  result: InspectionResult
  validUntil: string | null
  organization: string
  certificateNumber: string | null
  note: string | null
  /** Không đạt: chuyển thiết bị đang sử dụng, trong kho sang Hỏng. */
  markBroken: boolean
}

function queryString(query: InspectionListQuery | MissingInspectionQuery): string {
  const params = new URLSearchParams({ page: String(query.page), pageSize: String(query.pageSize) })
  if ('view' in query) params.set('view', query.view)
  if (query.search?.trim()) params.set('search', query.search.trim())
  if (query.departmentId) params.set('departmentId', query.departmentId)
  if (query.warehouse) params.set('warehouse', 'true')
  if (query.group) params.set('group', query.group)
  if (query.kind) params.set('kind', query.kind)
  return params.toString()
}

const base = '/api/v1/equipment'

export const inspectionApi = {
  list: (query: InspectionListQuery, signal?: AbortSignal) =>
    apiRequest<PagedResult<InspectionListItem>>(`${base}/inspections?${queryString(query)}`, { signal }),
  missing: (query: MissingInspectionQuery, signal?: AbortSignal) =>
    apiRequest<PagedResult<MissingInspectionItem>>(`${base}/inspections/missing?${queryString(query)}`, { signal }),
  summary: (group: EquipmentGroup | undefined, signal?: AbortSignal) =>
    apiRequest<InspectionSummary>(`${base}/inspections/summary${group ? `?group=${group}` : ''}`, { signal }),
  forAsset: (assetId: string, signal?: AbortSignal) => apiRequest<AssetInspections>(`${base}/assets/${assetId}/inspections`, { signal }),
  create: (input: CreateInspectionSchedulesInput) =>
    apiRequest<{ created: number }>(`${base}/inspections`, { method: 'POST', body: input }),
  update: (id: string, input: UpdateInspectionScheduleInput) =>
    apiRequest<AssetInspections>(`${base}/inspections/${id}`, { method: 'PUT', body: input }),
  remove: (id: string) => apiRequest<AssetInspections>(`${base}/inspections/${id}`, { method: 'DELETE' }),
  record: (id: string, input: RecordInspectionInput) =>
    apiRequest<AssetInspections>(`${base}/inspections/${id}/results`, { method: 'POST', body: input }),
}

export const inspectionKeys = {
  /** Mọi dữ liệu kiểm định: lập, sửa lịch, ghi kết quả thì tải lại danh sách, số liệu, thẻ trên hồ sơ. */
  all: ['equipment', 'inspections'] as const,
  list: (query: InspectionListQuery) => ['equipment', 'inspections', 'list', query] as const,
  missing: (query: MissingInspectionQuery) => ['equipment', 'inspections', 'missing', query] as const,
  summary: (group?: EquipmentGroup) => ['equipment', 'inspections', 'summary', group ?? 'all'] as const,
  asset: (assetId: string) => ['equipment', 'inspections', 'asset', assetId] as const,
}

export function useInspections(query: InspectionListQuery, enabled = true) {
  return useQuery({
    queryKey: inspectionKeys.list(query),
    queryFn: ({ signal }) => inspectionApi.list(query, signal),
    placeholderData: keepPreviousData,
    enabled,
  })
}

/** Thiết bị chưa lập lịch cần theo dõi (quyết định 82); `enabled`: chỉ tải khi đang xem hoặc đang chọn thiết bị. */
export function useMissingInspections(query: MissingInspectionQuery, enabled = true) {
  return useQuery({
    queryKey: inspectionKeys.missing(query),
    queryFn: ({ signal }) => inspectionApi.missing(query, signal),
    placeholderData: keepPreviousData,
    enabled,
  })
}

export function useInspectionSummary(enabled = true, group?: EquipmentGroup) {
  return useQuery({
    queryKey: inspectionKeys.summary(group),
    queryFn: ({ signal }) => inspectionApi.summary(group, signal),
    enabled,
  })
}

export function useAssetInspections(assetId: string) {
  return useQuery({
    queryKey: inspectionKeys.asset(assetId),
    queryFn: ({ signal }) => inspectionApi.forAsset(assetId, signal),
    enabled: assetId !== '',
  })
}
