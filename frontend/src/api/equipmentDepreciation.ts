import { keepPreviousData, useQuery } from '@tanstack/react-query'
import type { PagedResult } from './admin'
import type { AssetImportError, EquipmentGroup } from './equipment'
import { apiGetFile, apiRequest, type DownloadedFile } from './http'

/**
 * Hao mòn tài sản cố định theo Thông tư 141/2025/TT-BTC (quyết định 91): bộ quy định theo năm áp dụng (tiêu chuẩn tài sản cố định, danh
 * mục loại tài sản, gắn loại thiết bị), bảng tính hao mòn năm (tính, chốt, mở chốt), nguyên giá và số dư đầu kỳ, thay đổi nguyên giá,
 * tài sản đã tính đủ hao mòn. Phòng TCKT thao tác; phòng quản lý thiết bị và lãnh đạo chỉ xem.
 */
export type DepreciationTransitionMethod = 'RemainingValueOverRemainingYears' | 'CostTimesRate'
export type AssetAccountingKind = 'Auto' | 'Special'
export type AssetClassification = 'FixedAsset' | 'Tool' | 'Special'
export type DepreciationBasis =
  | 'Rate'
  | 'Transition'
  | 'FinalYear'
  | 'Expired'
  | 'FullyDepreciated'
  | 'NotUsable'
  | 'Special'
  | 'Disposed'
  | 'Missing'
export type DepreciationPeriodStatus = 'Draft' | 'Closed'
export type CostChangeReason = 'Upgrade' | 'Dismantle' | 'AddPart' | 'Damage' | 'Revaluation' | 'Other'

export const TRANSITION_METHODS: DepreciationTransitionMethod[] = ['RemainingValueOverRemainingYears', 'CostTimesRate']

export const TRANSITION_METHOD_LABELS: Record<DepreciationTransitionMethod, string> = {
  RemainingValueOverRemainingYears: 'Giá trị còn lại ÷ số năm sử dụng còn lại',
  CostTimesRate: 'Nguyên giá × tỷ lệ hao mòn',
}

export const CLASSIFICATION_LABELS: Record<AssetClassification, string> = {
  FixedAsset: 'Tài sản cố định',
  Tool: 'Công cụ, dụng cụ',
  Special: 'Tài sản cố định đặc thù',
}

export const CLASSIFICATION_COLORS: Record<AssetClassification, string> = {
  FixedAsset: 'blue',
  Tool: 'default',
  Special: 'purple',
}

export const BASIS_LABELS: Record<DepreciationBasis, string> = {
  Rate: 'Nguyên giá × tỷ lệ',
  Transition: 'Giá trị còn lại ÷ số năm còn lại',
  FinalYear: 'Năm cuối: bằng giá trị còn lại',
  Expired: 'Hết thời gian sử dụng: tính hết giá trị còn lại',
  FullyDepreciated: 'Đã tính đủ hao mòn',
  NotUsable: 'Hư hỏng, chờ thanh lý: không tính',
  Special: 'Tài sản đặc thù: không tính',
  Disposed: 'Thanh lý trong năm: không tính',
  Missing: 'Thiếu thông tin',
}

export const BASES = Object.keys(BASIS_LABELS) as DepreciationBasis[]

export const COST_CHANGE_REASONS: CostChangeReason[] = ['Upgrade', 'Dismantle', 'AddPart', 'Damage', 'Revaluation', 'Other']

export const COST_CHANGE_REASON_LABELS: Record<CostChangeReason, string> = {
  Upgrade: 'Nâng cấp, mở rộng',
  Dismantle: 'Tháo dỡ bộ phận',
  AddPart: 'Lắp đặt thêm bộ phận',
  Damage: 'Mất một phần, hư hỏng do thiên tai, sự cố',
  Revaluation: 'Đánh giá lại',
  Other: 'Điều chỉnh khác',
}

export interface DepreciationCategory {
  id: string
  code: string
  name: string
  groupName: string
  /** Trống: từng tài sản có thời gian sử dụng riêng. */
  lifeYears: number | null
  ratePercent: number | null
  sortOrder: number
}

export interface DepreciationRegulation {
  id: string
  name: string
  documentNumber: string | null
  effectiveFrom: string
  appliesFromYear: number
  /** Trống: đang áp dụng (chưa có bộ sau). */
  appliesToYear: number | null
  minCost: number
  minLifeYears: number
  transitionMethod: DepreciationTransitionMethod
  note: string | null
  categoryCount: number
  /** Đã dùng để chốt một năm: không sửa được nữa. */
  locked: boolean
  closedYears: number[]
}

export interface DepreciationTypeMapping {
  typeId: string
  typeCode: string
  typeName: string
  group: EquipmentGroup
  isActive: boolean
  categoryId: string | null
}

export interface DepreciationRegulationDetail {
  regulation: DepreciationRegulation
  categories: DepreciationCategory[]
  mappings: DepreciationTypeMapping[]
  canManage: boolean
}

export interface SaveRegulationRequest {
  name: string
  documentNumber: string | null
  effectiveFrom: string
  appliesFromYear: number
  minCost: number
  minLifeYears: number
  transitionMethod: DepreciationTransitionMethod
  note: string | null
  copyFromId?: string | null
}

export interface SaveCategoryRequest {
  code: string
  name: string
  groupName: string
  lifeYears: number | null
  ratePercent: number | null
  sortOrder: number
}

export interface DepreciationPeriod {
  year: number
  status: DepreciationPeriodStatus
  regulationId: string
  regulationName: string
  computedAtUtc: string
  computedByName: string
  closedAtUtc: string | null
  closedByName: string | null
  reopenedAtUtc: string | null
  reopenedByName: string | null
  reopenReason: string | null
}

export interface DepreciationLine {
  assetId: string
  assetCode: string
  assetName: string
  departmentId: string | null
  departmentName: string
  typeName: string
  group: EquipmentGroup
  classification: AssetClassification
  categoryCode: string | null
  categoryName: string | null
  categoryGroup: string | null
  startYear: number | null
  lifeYears: number | null
  ratePercent: number | null
  /** Nguyên giá cuối năm. */
  cost: number
  costIncrease: number
  costDecrease: number
  openingAccumulated: number
  annualAmount: number
  amount: number
  closingAccumulated: number
  remainingValue: number
  basis: DepreciationBasis
  /** Lý do chưa tính được (dòng thiếu thông tin). */
  issue: string | null
}

export interface DepreciationTotal {
  name: string
  count: number
  cost: number
  openingAccumulated: number
  amount: number
  closingAccumulated: number
  remainingValue: number
}

export interface DepreciationYear {
  year: number
  /** Trống: chưa tính, số liệu là ước tính theo dữ liệu hiện tại. */
  period: DepreciationPeriod | null
  regulationId: string | null
  regulationName: string | null
  estimated: boolean
  total: DepreciationTotal
  byCategoryGroup: DepreciationTotal[]
  byDepartment: DepreciationTotal[]
  /** Thiết bị dưới tiêu chuẩn tài sản cố định (không vào sổ). */
  toolCount: number
  missingCount: number
  canManage: boolean
  canCompute: boolean
  computeBlockedReason: string | null
}

export interface DepreciationLineQuery {
  search?: string
  group?: EquipmentGroup
  departmentId?: string
  categoryGroup?: string
  basis?: DepreciationBasis
  page: number
  pageSize: number
}

export interface AssetCostChange {
  id: string
  changedOn: string
  reason: CostChangeReason
  amount: number
  costBefore: number
  costAfter: number
  documentNumber: string | null
  note: string | null
  recordedByName: string
  recordedAtUtc: string
  canDelete: boolean
}

export interface AssetFinance {
  kind: AssetAccountingKind
  categoryCode: string | null
  lifeYears: number | null
  startYear: number | null
  openingYear: number | null
  openingAccumulated: number | null
  note: string | null
}

export interface AssetDepreciationYear {
  year: number
  closed: boolean
  estimated: boolean
  line: DepreciationLine
}

export interface AssetDepreciation {
  assetId: string
  assetCode: string
  assetName: string
  cost: number
  year: number
  regulationName: string | null
  /** Trống: năm nay chưa có bộ quy định áp dụng. */
  classification: AssetClassification | null
  current: DepreciationLine | null
  finance: AssetFinance
  costChanges: AssetCostChange[]
  years: AssetDepreciationYear[]
  categories: DepreciationCategory[]
  lastClosedYear: number | null
  canManage: boolean
}

export interface SaveAssetFinanceRequest extends AssetFinance {
  /** Nguyên giá theo sổ kế toán; trống là giữ nguyên. */
  cost: number | null
}

export interface AddCostChangeRequest {
  changedOn: string
  reason: CostChangeReason
  amount: number
  documentNumber: string | null
  note: string | null
}

export interface DepreciationAlert {
  assetId: string
  assetCode: string
  assetName: string
  departmentName: string
  typeName: string
  group: EquipmentGroup
  categoryName: string | null
  startYear: number | null
  lifeYears: number | null
  endYear: number | null
  cost: number
  remainingValue: number
  fullyDepreciated: boolean
}

export interface DepreciationAlerts {
  year: number
  fullyDepreciatedCount: number
  expiringCount: number
  items: DepreciationAlert[]
}

export interface AssetBalance {
  assetId: string
  assetCode: string
  assetName: string
  departmentName: string
  typeName: string
  group: EquipmentGroup
  cost: number
  startYear: number | null
  openingYear: number | null
  openingAccumulated: number | null
  categoryCode: string | null
  lifeYears: number | null
  special: boolean
  /** Đã có hao mòn năm chốt: nguyên giá, năm bắt đầu, số dư không sửa được. */
  locked: boolean
}

export interface BalanceImportRow {
  row: number
  assetCode: string
  assetName: string
  cost: number
  startYear: number | null
  openingAccumulated: number | null
  categoryCode: string | null
  lifeYears: number | null
  special: boolean
}

export interface BalanceImportResult {
  committed: boolean
  rowCount: number
  openingYear: number
  errors: AssetImportError[]
  rows: BalanceImportRow[]
}

export interface CategoryImportResult {
  committed: boolean
  rowCount: number
  added: number
  updated: number
  errors: AssetImportError[]
  rows: DepreciationCategory[]
}

export interface ImportFileRequest {
  fileName: string
  contentBase64: string
  commit: boolean
}

const BASE = '/api/v1/equipment'

function lineSearch(query: DepreciationLineQuery): string {
  const params = new URLSearchParams({ page: String(query.page), pageSize: String(query.pageSize) })
  if (query.search) params.set('search', query.search)
  if (query.group) params.set('group', query.group)
  if (query.departmentId) params.set('departmentId', query.departmentId)
  if (query.categoryGroup) params.set('categoryGroup', query.categoryGroup)
  if (query.basis) params.set('basis', query.basis)
  return params.toString()
}

const groupQuery = (group?: EquipmentGroup) => (group ? `?group=${group}` : '')

export const depreciationApi = {
  regulations: (signal?: AbortSignal) => apiRequest<DepreciationRegulation[]>(`${BASE}/depreciation/regulations`, { signal }),
  regulation: (id: string, signal?: AbortSignal) => apiRequest<DepreciationRegulationDetail>(`${BASE}/depreciation/regulations/${id}`, { signal }),
  createRegulation: (body: SaveRegulationRequest) =>
    apiRequest<DepreciationRegulationDetail>(`${BASE}/depreciation/regulations`, { method: 'POST', body }),
  updateRegulation: (id: string, body: SaveRegulationRequest) =>
    apiRequest<DepreciationRegulationDetail>(`${BASE}/depreciation/regulations/${id}`, { method: 'PUT', body }),
  deleteRegulation: (id: string) => apiRequest<void>(`${BASE}/depreciation/regulations/${id}`, { method: 'DELETE' }),
  saveCategory: (regulationId: string, categoryId: string | null, body: SaveCategoryRequest) =>
    apiRequest<DepreciationRegulationDetail>(
      `${BASE}/depreciation/regulations/${regulationId}/categories${categoryId ? `/${categoryId}` : ''}`,
      { method: categoryId ? 'PUT' : 'POST', body },
    ),
  deleteCategory: (regulationId: string, categoryId: string) =>
    apiRequest<DepreciationRegulationDetail>(`${BASE}/depreciation/regulations/${regulationId}/categories/${categoryId}`, { method: 'DELETE' }),
  saveMappings: (regulationId: string, items: { typeId: string; categoryId: string | null }[]) =>
    apiRequest<DepreciationRegulationDetail>(`${BASE}/depreciation/regulations/${regulationId}/mappings`, { method: 'PUT', body: { items } }),
  categoryFile: (regulationId: string): Promise<DownloadedFile> => apiGetFile(`${BASE}/depreciation/regulations/${regulationId}/categories/export`),
  importCategories: (regulationId: string, body: ImportFileRequest) =>
    apiRequest<CategoryImportResult>(`${BASE}/depreciation/regulations/${regulationId}/categories/import`, { method: 'POST', body }),

  periods: (signal?: AbortSignal) => apiRequest<DepreciationPeriod[]>(`${BASE}/depreciation/periods`, { signal }),
  year: (year: number, signal?: AbortSignal) => apiRequest<DepreciationYear>(`${BASE}/depreciation/years/${year}`, { signal }),
  lines: (year: number, query: DepreciationLineQuery, signal?: AbortSignal) =>
    apiRequest<PagedResult<DepreciationLine>>(`${BASE}/depreciation/years/${year}/lines?${lineSearch(query)}`, { signal }),
  compute: (year: number) => apiRequest<DepreciationYear>(`${BASE}/depreciation/years/${year}/compute`, { method: 'POST' }),
  close: (year: number) => apiRequest<DepreciationYear>(`${BASE}/depreciation/years/${year}/close`, { method: 'POST' }),
  reopen: (year: number, reason: string) =>
    apiRequest<DepreciationYear>(`${BASE}/depreciation/years/${year}/reopen`, { method: 'POST', body: { reason } }),
  deletePeriod: (year: number) => apiRequest<void>(`${BASE}/depreciation/years/${year}`, { method: 'DELETE' }),
  yearExcel: (year: number): Promise<DownloadedFile> => apiGetFile(`${BASE}/depreciation/years/${year}/export`),
  yearPdf: (year: number): Promise<DownloadedFile> => apiGetFile(`${BASE}/depreciation/years/${year}/pdf`),
  ledger: (year: number): Promise<DownloadedFile> => apiGetFile(`${BASE}/depreciation/years/${year}/ledger`),

  alerts: (group?: EquipmentGroup, signal?: AbortSignal) =>
    apiRequest<DepreciationAlerts>(`${BASE}/depreciation/alerts${groupQuery(group)}`, { signal }),
  alertsExcel: (group?: EquipmentGroup): Promise<DownloadedFile> => apiGetFile(`${BASE}/depreciation/alerts/export${groupQuery(group)}`),

  balances: (signal?: AbortSignal) => apiRequest<AssetBalance[]>(`${BASE}/depreciation/balances`, { signal }),
  balanceFile: (): Promise<DownloadedFile> => apiGetFile(`${BASE}/depreciation/balances/export`),
  importBalances: (body: ImportFileRequest & { openingYear: number }) =>
    apiRequest<BalanceImportResult>(`${BASE}/depreciation/balances/import`, { method: 'POST', body }),

  asset: (assetId: string, signal?: AbortSignal) => apiRequest<AssetDepreciation>(`${BASE}/assets/${assetId}/depreciation`, { signal }),
  saveFinance: (assetId: string, body: SaveAssetFinanceRequest) =>
    apiRequest<AssetDepreciation>(`${BASE}/assets/${assetId}/depreciation`, { method: 'PUT', body }),
  addCostChange: (assetId: string, body: AddCostChangeRequest) =>
    apiRequest<AssetDepreciation>(`${BASE}/assets/${assetId}/cost-changes`, { method: 'POST', body }),
  deleteCostChange: (assetId: string, changeId: string) =>
    apiRequest<AssetDepreciation>(`${BASE}/assets/${assetId}/cost-changes/${changeId}`, { method: 'DELETE' }),
  assetCard: (assetId: string): Promise<DownloadedFile> => apiGetFile(`${BASE}/assets/${assetId}/depreciation/card`),
}

export const depreciationKeys = {
  /** Mọi số liệu hao mòn (tải lại sau mỗi thao tác của Phòng TCKT). */
  all: ['equipment', 'depreciation'] as const,
  regulations: ['equipment', 'depreciation', 'regulations'] as const,
  regulation: (id: string) => ['equipment', 'depreciation', 'regulations', id] as const,
  periods: ['equipment', 'depreciation', 'periods'] as const,
  year: (year: number) => ['equipment', 'depreciation', 'years', year] as const,
  lines: (year: number, query: DepreciationLineQuery) => ['equipment', 'depreciation', 'years', year, 'lines', query] as const,
  alerts: (group?: EquipmentGroup) => ['equipment', 'depreciation', 'alerts', group ?? 'all'] as const,
  balances: ['equipment', 'depreciation', 'balances'] as const,
  asset: (assetId: string) => ['equipment', 'depreciation', 'asset', assetId] as const,
}

export function useDepreciationRegulations(enabled = true) {
  return useQuery({ queryKey: depreciationKeys.regulations, queryFn: ({ signal }) => depreciationApi.regulations(signal), enabled })
}

export function useDepreciationRegulation(id: string | null) {
  return useQuery({
    queryKey: depreciationKeys.regulation(id ?? ''),
    queryFn: ({ signal }) => depreciationApi.regulation(id!, signal),
    enabled: id !== null,
  })
}

export function useDepreciationPeriods() {
  return useQuery({ queryKey: depreciationKeys.periods, queryFn: ({ signal }) => depreciationApi.periods(signal) })
}

export function useDepreciationYear(year: number) {
  return useQuery({ queryKey: depreciationKeys.year(year), queryFn: ({ signal }) => depreciationApi.year(year, signal), placeholderData: keepPreviousData })
}

export function useDepreciationLines(year: number, query: DepreciationLineQuery) {
  return useQuery({
    queryKey: depreciationKeys.lines(year, query),
    queryFn: ({ signal }) => depreciationApi.lines(year, query, signal),
    placeholderData: keepPreviousData,
  })
}

export function useDepreciationAlerts(group?: EquipmentGroup, enabled = true) {
  return useQuery({ queryKey: depreciationKeys.alerts(group), queryFn: ({ signal }) => depreciationApi.alerts(group, signal), enabled })
}

export function useAssetBalances() {
  return useQuery({ queryKey: depreciationKeys.balances, queryFn: ({ signal }) => depreciationApi.balances(signal) })
}

export function useAssetDepreciation(assetId: string, enabled = true) {
  return useQuery({ queryKey: depreciationKeys.asset(assetId), queryFn: ({ signal }) => depreciationApi.asset(assetId, signal), enabled })
}

/** Số tiền không kèm đơn vị (cột số trong bảng), ví dụ 3.000.900. */
export function formatAmount(value: number | null | undefined): string {
  return value === null || value === undefined ? '—' : value.toLocaleString('vi-VN', { maximumFractionDigits: 0 })
}

/** Tỷ lệ hao mòn, ví dụ 14,29%. */
export function formatRate(value: number | null | undefined): string {
  return value === null || value === undefined ? '—' : `${value.toLocaleString('vi-VN', { maximumFractionDigits: 2 })}%`
}
