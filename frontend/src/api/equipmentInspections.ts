import { keepPreviousData, useQuery } from '@tanstack/react-query'
import type { PagedResult } from './admin'
import type { AssetStatus, EquipmentGroup } from './equipment'
import { apiRequest } from './http'

/**
 * Kiểm định, hiệu chuẩn, kiểm xạ thiết bị (quyết định 74) và bảo hiểm xe máy, xe ô tô (quyết định 77): lịch theo thiết bị (loại, chu
 * kỳ, hạn tiếp theo), các lần ghi theo giấy chứng nhận, nhắc quá hạn, không đạt, sắp đến hạn.
 */
export type InspectionKind = 'Verification' | 'Calibration' | 'RadiationSafety' | 'CompulsoryInsurance' | 'VoluntaryInsurance'
export type InspectionResult = 'Pass' | 'Fail'
export type InspectionState = 'Valid' | 'DueSoon' | 'Overdue' | 'Failed' | 'Paused'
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

export const INSPECTION_STATE_LABELS: Record<InspectionState, string> = {
  Valid: 'Còn hạn',
  DueSoon: 'Sắp đến hạn',
  Overdue: 'Quá hạn',
  Failed: 'Không đạt',
  Paused: 'Tạm ngưng',
}

/** Màu nhãn tình trạng (màu nhãn có sẵn của Ant Design; luôn kèm chữ, không dùng màu một mình). */
export const INSPECTION_STATE_COLORS: Record<InspectionState, string> = {
  Valid: 'success',
  DueSoon: 'warning',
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

/** Số lịch cần nhắc trong phạm vi người xem; `warnDays`: nhắc trước bấy nhiêu ngày (tham số). */
export interface InspectionSummary {
  overdue: number
  failed: number
  dueSoon: number
  active: number
  warnDays: number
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

function queryString(query: InspectionListQuery): string {
  const params = new URLSearchParams({ view: query.view, page: String(query.page), pageSize: String(query.pageSize) })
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
  summary: (group?: EquipmentGroup) => ['equipment', 'inspections', 'summary', group ?? 'all'] as const,
  asset: (assetId: string) => ['equipment', 'inspections', 'asset', assetId] as const,
}

export function useInspections(query: InspectionListQuery) {
  return useQuery({
    queryKey: inspectionKeys.list(query),
    queryFn: ({ signal }) => inspectionApi.list(query, signal),
    placeholderData: keepPreviousData,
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
