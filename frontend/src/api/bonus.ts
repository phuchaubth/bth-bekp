import { keepPreviousData, useQuery } from '@tanstack/react-query'
import type { AttendanceSheetStatus } from './attendance'
import { apiGetFile, apiRequest } from './http'

/**
 * Thu nhập tăng thêm, trang TH1 và TH2 (quyết định 81e): Phòng TCCB lập bảng của tháng từ các bảng chấm công đã duyệt của mọi
 * khoa/phòng, sửa mức hưởng (ghi lý do), số ngày không tính (bắt buộc ghi lý do), ghi chú, rồi chốt; mở chốt phải ghi lý do. Ban Giám
 * đốc xem và xuất file. Nhóm (tên, trang, thứ tự, khoa/phòng mặc định) và hồ sơ nhân viên (Mã TCKT, mức hưởng, ngày nghỉ việc, nhóm
 * riêng) do Phòng TCCB quản lý. Mức hưởng là số từ 0 đến 1 (0,7 là 70%).
 */
export type BonusPageCode = 'Th1' | 'Th2'
export type BonusSheetStatus = 'Draft' | 'Locked'
export type BonusExportFormat = 'xlsx' | 'pdf'

export const BONUS_PAGE_LABELS: Record<BonusPageCode, string> = { Th1: 'TH1', Th2: 'TH2' }
export const BONUS_PAGES = Object.keys(BONUS_PAGE_LABELS) as BonusPageCode[]

export const BONUS_STATUS_LABELS: Record<BonusSheetStatus, string> = { Draft: 'Đang lập', Locked: 'Đã chốt' }
export const BONUS_STATUS_COLORS: Record<BonusSheetStatus, string> = { Draft: 'gold', Locked: 'success' }

/** Giới hạn như máy chủ. */
export const BONUS_NOTE_MAX_LENGTH = 500
export const BONUS_GROUP_NAME_MAX_LENGTH = 200
export const BONUS_GROUP_SORT_MAX = 9999
export const BONUS_FINANCE_CODE_MAX_LENGTH = 20

export interface BonusOptions {
  year: number
  month: number
  periodStartDay: number
  /** Phòng TCCB: lập, sửa, chốt, quản lý nhóm và hồ sơ. Ban Giám đốc chỉ xem, xuất file. */
  canManage: boolean
}

export interface BonusDepartmentState {
  departmentId: string
  departmentName: string
  status: AttendanceSheetStatus | null
}

export interface BonusRow {
  id: string
  number: number
  userId: string
  fullName: string
  departmentId: string | null
  departmentName: string | null
  employeeCode: string | null
  financeCode: string | null
  rate: number
  /** Mức hưởng phần mềm tự tính (hồ sơ; nghỉ cả kỳ theo ký hiệu). */
  autoRate: number
  rateNote: string | null
  excludedDays: number
  autoExcludedDays: number
  excludedReason: string | null
  note: string | null
  autoNote: string | null
  noteEdited: boolean
  /** Nghỉ cả kỳ bằng ký hiệu có mức hưởng riêng (thai sản, đi học không làm việc). */
  fullPeriod: boolean
  hiredOn: string | null
  leftOn: string | null
  editedByName: string | null
  editedAtUtc: string | null
}

export interface BonusGroupBlock {
  groupId: string | null
  groupName: string
  rows: BonusRow[]
}

export interface BonusSummary {
  people: number
  rates: { rate: number; people: number }[]
  peopleWithExcludedDays: number
  excludedDays: number
  hired: number
  left: number
}

export interface BonusSheetPage {
  page: BonusPageCode
  groups: BonusGroupBlock[]
  summary: BonusSummary
}

export interface BonusSheet {
  id: string
  year: number
  month: number
  fromDate: string
  toDate: string
  status: BonusSheetStatus
  createdByName: string | null
  createdAtUtc: string
  builtByName: string | null
  builtAtUtc: string
  lockedByName: string | null
  lockedAtUtc: string | null
  unlockedByName: string | null
  unlockedAtUtc: string | null
  unlockReason: string | null
  pages: BonusSheetPage[]
}

export interface BonusMonth {
  year: number
  month: number
  fromDate: string
  toDate: string
  canManage: boolean
  /** Khoa/phòng chưa có bảng chấm công được Phòng TCCB duyệt. */
  pending: BonusDepartmentState[]
  /** Khoa/phòng có bảng chấm công được duyệt sau lần lập gần nhất. */
  changed: BonusDepartmentState[]
  sheet: BonusSheet | null
}

export interface BonusRowInput {
  rate: number
  rateNote: string | null
  excludedDays: number
  excludedReason: string | null
  note: string | null
}

export interface BonusGroup {
  id: string
  name: string
  page: BonusPageCode
  sortOrder: number
  isActive: boolean
  departments: { departmentId: string; departmentName: string }[]
  /** Số người chọn nhóm này làm nhóm riêng. */
  peopleCount: number
}

export interface BonusGroupInput {
  name: string
  page: BonusPageCode
  sortOrder: number
  departmentIds: string[]
  isActive: boolean
}

export interface BonusStaff {
  userId: string
  fullName: string
  title: string | null
  departmentId: string | null
  departmentName: string | null
  isActive: boolean
  employeeCode: string | null
  hireDate: string | null
  financeCode: string | null
  bonusRate: number
  terminationDate: string | null
  bonusGroupId: string | null
  bonusGroupName: string | null
}

export interface BonusStaffInput {
  financeCode: string | null
  bonusRate: number
  terminationDate: string | null
  bonusGroupId: string | null
}

export interface BonusFinanceImportError {
  row: number
  message: string
}

export interface BonusFinanceImportRow {
  row: number
  employeeCode: string
  fullName: string
  oldFinanceCode: string | null
  financeCode: string
}

export interface BonusFinanceImportResult {
  imported: boolean
  rowCount: number
  errors: BonusFinanceImportError[]
  rows: BonusFinanceImportRow[]
}

export interface BonusFinanceImportInput {
  fileName: string
  /** Nội dung file dạng base64 (nhận cả chuỗi data URL). */
  contentBase64: string
  /** false: chỉ kiểm tra và xem trước; true: lưu tất cả hoặc không lưu dòng nào. */
  commit: boolean
}

/** Mức hưởng dạng phần trăm: 0,7 → "70%", 0,125 → "12,5%". */
export function formatBonusRate(rate: number): string {
  return `${(Math.round(rate * 10000) / 100).toLocaleString('vi-VN')}%`
}

/** Số ngày: 1,5 → "1,5". */
export function formatBonusDays(days: number): string {
  return days.toLocaleString('vi-VN')
}

const base = '/api/v1/attendance/bonus'
const monthPath = (year: number, month: number) => `${base}/months/${year}/${month}`

export const bonusApi = {
  options: (signal?: AbortSignal) => apiRequest<BonusOptions>(`${base}/options`, { signal }),
  month: (year: number, month: number, signal?: AbortSignal) => apiRequest<BonusMonth>(monthPath(year, month), { signal }),
  build: (year: number, month: number) => apiRequest<BonusMonth>(`${base}/build`, { method: 'POST', body: { year, month } }),
  updateRow: (year: number, month: number, rowId: string, input: BonusRowInput) =>
    apiRequest<BonusMonth>(`${monthPath(year, month)}/rows/${rowId}`, { method: 'PUT', body: input }),
  lock: (year: number, month: number) => apiRequest<BonusMonth>(`${monthPath(year, month)}/lock`, { method: 'POST' }),
  unlock: (year: number, month: number, reason: string) =>
    apiRequest<BonusMonth>(`${monthPath(year, month)}/unlock`, { method: 'POST', body: { reason } }),
  exportFile: (year: number, month: number, format: BonusExportFormat) => apiGetFile(`${monthPath(year, month)}/export?format=${format}`),
  groups: (signal?: AbortSignal) => apiRequest<BonusGroup[]>(`${base}/groups`, { signal }),
  createGroup: (input: BonusGroupInput) => apiRequest<BonusGroup>(`${base}/groups`, { method: 'POST', body: input }),
  updateGroup: (id: string, input: BonusGroupInput) => apiRequest<BonusGroup>(`${base}/groups/${id}`, { method: 'PUT', body: input }),
  deleteGroup: (id: string) => apiRequest<void>(`${base}/groups/${id}`, { method: 'DELETE' }),
  staff: (signal?: AbortSignal) => apiRequest<BonusStaff[]>(`${base}/staff`, { signal }),
  updateStaff: (userId: string, input: BonusStaffInput) => apiRequest<BonusStaff>(`${base}/staff/${userId}`, { method: 'PUT', body: input }),
  importFinanceCodes: (input: BonusFinanceImportInput) =>
    apiRequest<BonusFinanceImportResult>(`${base}/staff/finance-codes/import`, { method: 'POST', body: input }),
}

export const bonusKeys = {
  all: ['bonus'] as const,
  options: ['bonus', 'options'] as const,
  month: (year: number, month: number) => ['bonus', 'month', year, month] as const,
  groups: ['bonus', 'groups'] as const,
  staff: ['bonus', 'staff'] as const,
}

export function useBonusOptions() {
  return useQuery({ queryKey: bonusKeys.options, queryFn: ({ signal }) => bonusApi.options(signal) })
}

export function useBonusMonth(year: number, month: number) {
  return useQuery({
    queryKey: bonusKeys.month(year, month),
    queryFn: ({ signal }) => bonusApi.month(year, month, signal),
    placeholderData: keepPreviousData,
  })
}

export function useBonusGroups(enabled = true) {
  return useQuery({ queryKey: bonusKeys.groups, queryFn: ({ signal }) => bonusApi.groups(signal), enabled })
}

export function useBonusStaff() {
  return useQuery({ queryKey: bonusKeys.staff, queryFn: ({ signal }) => bonusApi.staff(signal) })
}
