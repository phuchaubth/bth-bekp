import { keepPreviousData, useQuery } from '@tanstack/react-query'
import { apiGetFile, apiRequest } from './http'

/**
 * Chấm công (quyết định 81a): danh mục ký hiệu, ngày lễ, kỳ chấm công (từ ngày 21 tháng trước đến ngày 20, Phòng TCCB đổi được);
 * bảng chấm công của khoa theo tháng (mỗi ngày hai ô Sáng, Chiều; người chấm công ghi, gửi Phòng TCCB duyệt); công của tôi (xác nhận
 * công hằng ngày, đề nghị sửa công); xuất Excel theo mẫu của Phòng TCCB.
 */
export type AttendanceCategory =
  | 'TimeWork'
  | 'Duty24'
  | 'DutyShift'
  | 'CompensatoryRest'
  | 'PaidPersonalLeave'
  | 'PaidOther'
  | 'StudyNoWork'
  | 'UnpaidLeave'
  | 'SocialInsurance'
  | 'NotCounted'
export type AttendanceDayKind = 'Any' | 'Weekday' | 'Weekend' | 'Holiday'
export type AttendanceHalf = 'Morning' | 'Afternoon'
export type AttendanceCellSource = 'Default' | 'Holiday' | 'Leave' | 'Manual'
export type AttendanceSheetStatus = 'Draft' | 'Submitted' | 'Approved'
export type AttendanceCorrectionPart = 'Morning' | 'Afternoon' | 'WholeDay'
export type AttendanceCorrectionStatus = 'Pending' | 'Approved' | 'Rejected' | 'Cancelled'

/** Cột tổng của mẫu bảng chấm công mà ký hiệu được tính vào. */
export const ATTENDANCE_CATEGORY_LABELS: Record<AttendanceCategory, string> = {
  TimeWork: 'Ngày công hưởng lương thời gian',
  Duty24: 'Trực 24/24',
  DutyShift: 'Trực ca 1, 2 và trực hành chánh',
  CompensatoryRest: 'Nghỉ bù, bù lễ',
  PaidPersonalLeave: 'Nghỉ việc riêng hưởng nguyên lương (phép)',
  PaidOther: 'Hội nghị, công tác, ngày lễ, học có tham gia công tác',
  StudyNoWork: 'Đi học không làm việc',
  UnpaidLeave: 'Nghỉ việc riêng không lương',
  SocialInsurance: 'Nghỉ hưởng BHXH',
  NotCounted: 'Không tính công',
}

export const ATTENDANCE_DAY_KIND_LABELS: Record<AttendanceDayKind, string> = {
  Any: 'Mọi ngày',
  Weekday: 'Ngày thường',
  Weekend: 'Cuối tuần',
  Holiday: 'Ngày lễ',
}

export const ATTENDANCE_SHEET_STATUS_LABELS: Record<AttendanceSheetStatus, string> = {
  Draft: 'Khoa đang chấm',
  Submitted: 'Đã gửi Phòng TCCB',
  Approved: 'Phòng TCCB đã duyệt',
}

export const ATTENDANCE_SHEET_STATUS_COLORS: Record<AttendanceSheetStatus, string> = {
  Draft: 'processing',
  Submitted: 'gold',
  Approved: 'success',
}

export const ATTENDANCE_PART_LABELS: Record<AttendanceCorrectionPart, string> = {
  Morning: 'Buổi sáng',
  Afternoon: 'Buổi chiều',
  WholeDay: 'Cả ngày',
}

export const ATTENDANCE_CORRECTION_STATUS_LABELS: Record<AttendanceCorrectionStatus, string> = {
  Pending: 'Chờ duyệt',
  Approved: 'Đã duyệt',
  Rejected: 'Không duyệt',
  Cancelled: 'Đã hủy',
}

export const ATTENDANCE_CORRECTION_STATUS_COLORS: Record<AttendanceCorrectionStatus, string> = {
  Pending: 'gold',
  Approved: 'success',
  Rejected: 'error',
  Cancelled: 'default',
}

export interface AttendanceSymbol {
  id: string
  code: string
  name: string
  category: AttendanceCategory
  hazard: boolean
  /** Mã gốc của nhóm biến thể theo ngày (T, N, Đ, HC); null nếu ký hiệu không đổi theo ngày. */
  family: string | null
  dayKind: AttendanceDayKind
  sortOrder: number
  isActive: boolean
}

export interface AttendanceSymbolInput {
  /** Chỉ dùng khi thêm: mã không đổi sau khi tạo. */
  code: string | null
  name: string
  category: AttendanceCategory
  hazard: boolean
  family: string | null
  dayKind: AttendanceDayKind
  sortOrder: number
  isActive: boolean
}

export interface AttendanceHoliday {
  id: string
  date: string
  name: string
}

export interface AttendanceSettings {
  /** Ngày bắt đầu kỳ chấm công (1–28): 21 là từ ngày 21 tháng trước đến ngày 20 tháng này; 1 là tháng dương lịch. */
  periodStartDay: number
}

export interface AttendanceDay {
  date: string
  kind: AttendanceDayKind
}

export interface AttendanceCell {
  code: string | null
  source: AttendanceCellSource
  /** Ô của ngày nghỉ phép đã duyệt: không chấm công được. */
  locked: boolean
}

/** Các cột tổng của mẫu (đơn vị: ngày công). */
export interface AttendanceTotals {
  timeWork: number
  duty24: number
  dutyShift: number
  compensatoryRest: number
  paidPersonalLeave: number
  paidOther: number
  studyNoWork: number
  unpaidLeave: number
  socialInsurance: number
  hazard: number
  paid: number
  unpaid: number
  notCountedForBonus: number
  mealAllowance: number
}

export interface AttendanceRow {
  userId: string
  fullName: string
  title: string | null
  /** Theo thứ tự ngày, mỗi ngày Sáng rồi Chiều. */
  cells: AttendanceCell[]
  totals: AttendanceTotals
}

export interface AttendanceConfirmationSummary {
  userId: string
  confirmed: number
  late: number
  missing: number
}

export interface AttendanceSheet {
  id: string
  departmentId: string
  departmentName: string
  year: number
  month: number
  fromDate: string
  toDate: string
  status: AttendanceSheetStatus
  submittedByName: string | null
  submittedAtUtc: string | null
  approvedByName: string | null
  approvedAtUtc: string | null
  returnedByName: string | null
  returnedAtUtc: string | null
  returnReason: string | null
  days: AttendanceDay[]
  rows: AttendanceRow[]
  confirmations: AttendanceConfirmationSummary[]
  canEdit: boolean
  canSubmit: boolean
  canApprove: boolean
  canReturn: boolean
}

export interface AttendanceSheetListItem {
  departmentId: string
  departmentName: string
  sheetId: string | null
  status: AttendanceSheetStatus | null
  memberCount: number
  submittedAtUtc: string | null
  approvedAtUtc: string | null
  returnReason: string | null
}

export interface AttendanceSheetList {
  year: number
  month: number
  fromDate: string
  toDate: string
  items: AttendanceSheetListItem[]
}

/** Ghi một ô: `clear` bỏ ô đã ghi (về giá trị mặc định); không thì ghi `code` (null là để trống ô). */
export interface AttendanceMarkInput {
  userId: string
  date: string
  half: AttendanceHalf
  code: string | null
  clear?: boolean
}

export interface AttendanceStaff {
  userId: string
  fullName: string
  title: string | null
  departmentId: string | null
  departmentName: string | null
}

export interface AttendanceMeDay {
  date: string
  kind: AttendanceDayKind
  morning: string | null
  afternoon: string | null
  /** Cả ngày nghỉ phép đã duyệt. */
  onLeave: boolean
  needsConfirmation: boolean
  /** Hạn xác nhận: hết ngày làm việc tiếp theo. */
  deadline: string
  confirmedAtUtc: string | null
  late: boolean
}

export interface AttendanceCorrection {
  id: string
  userId: string
  requestedByName: string
  departmentId: string
  departmentName: string
  date: string
  part: AttendanceCorrectionPart
  /** Ký hiệu hai buổi lúc đề nghị, dạng "X/X". */
  currentCodes: string
  requestedCode: string
  reason: string
  status: AttendanceCorrectionStatus
  createdAtUtc: string
  decidedByName: string | null
  decisionNote: string | null
  decidedAtUtc: string | null
  canCancel: boolean
  canDecide: boolean
}

export interface AttendanceMe {
  year: number
  month: number
  fromDate: string
  toDate: string
  departmentId: string | null
  departmentName: string | null
  /** Trạng thái bảng chấm công của khoa; null khi khoa chưa tạo bảng (đang hiện công mặc định). */
  sheetStatus: AttendanceSheetStatus | null
  days: AttendanceMeDay[]
  totals: AttendanceTotals
  corrections: AttendanceCorrection[]
  canConfirm: boolean
}

export interface AttendanceCorrectionInput {
  date: string
  part: AttendanceCorrectionPart
  code: string
  reason: string
}

const base = '/api/v1/attendance'

const monthQuery = (year?: number, month?: number) => (year && month ? `?year=${year}&month=${month}` : '')

export const attendanceApi = {
  symbols: (signal?: AbortSignal) => apiRequest<AttendanceSymbol[]>(`${base}/symbols`, { signal }),
  createSymbol: (input: AttendanceSymbolInput) => apiRequest<AttendanceSymbol>(`${base}/symbols`, { method: 'POST', body: input }),
  updateSymbol: (id: string, input: AttendanceSymbolInput) =>
    apiRequest<AttendanceSymbol>(`${base}/symbols/${id}`, { method: 'PUT', body: input }),
  holidays: (year: number, signal?: AbortSignal) => apiRequest<AttendanceHoliday[]>(`${base}/holidays?year=${year}`, { signal }),
  addHoliday: (date: string, name: string) => apiRequest<AttendanceHoliday>(`${base}/holidays`, { method: 'POST', body: { date, name } }),
  deleteHoliday: (id: string) => apiRequest<void>(`${base}/holidays/${id}`, { method: 'DELETE' }),
  settings: (signal?: AbortSignal) => apiRequest<AttendanceSettings>(`${base}/settings`, { signal }),
  updateSettings: (settings: AttendanceSettings) => apiRequest<AttendanceSettings>(`${base}/settings`, { method: 'PUT', body: settings }),
  sheets: (year: number, month: number, signal?: AbortSignal) =>
    apiRequest<AttendanceSheetList>(`${base}/sheets?year=${year}&month=${month}`, { signal }),
  sheet: (departmentId: string, year: number, month: number, signal?: AbortSignal) =>
    apiRequest<AttendanceSheet>(`${base}/sheets/${departmentId}/${year}/${month}`, { signal }),
  createSheet: (departmentId: string, year: number, month: number) =>
    apiRequest<AttendanceSheet>(`${base}/sheets`, { method: 'POST', body: { departmentId, year, month } }),
  setMarks: (sheetId: string, cells: AttendanceMarkInput[]) =>
    apiRequest<AttendanceSheet>(`${base}/sheets/${sheetId}/marks`, { method: 'PUT', body: { cells } }),
  staff: (search: string, signal?: AbortSignal) =>
    apiRequest<AttendanceStaff[]>(`${base}/staff?search=${encodeURIComponent(search)}`, { signal }),
  addMember: (sheetId: string, userId: string) =>
    apiRequest<AttendanceSheet>(`${base}/sheets/${sheetId}/members`, { method: 'POST', body: { userId } }),
  removeMember: (sheetId: string, userId: string) =>
    apiRequest<AttendanceSheet>(`${base}/sheets/${sheetId}/members/${userId}`, { method: 'DELETE' }),
  reorderMembers: (sheetId: string, userIds: string[]) =>
    apiRequest<AttendanceSheet>(`${base}/sheets/${sheetId}/members/order`, { method: 'PUT', body: { userIds } }),
  refreshMembers: (sheetId: string) => apiRequest<AttendanceSheet>(`${base}/sheets/${sheetId}/members/refresh`, { method: 'POST' }),
  submit: (sheetId: string) => apiRequest<AttendanceSheet>(`${base}/sheets/${sheetId}/submit`, { method: 'POST' }),
  approve: (sheetId: string) => apiRequest<AttendanceSheet>(`${base}/sheets/${sheetId}/approve`, { method: 'POST' }),
  returnSheet: (sheetId: string, reason: string) =>
    apiRequest<AttendanceSheet>(`${base}/sheets/${sheetId}/return`, { method: 'POST', body: { reason } }),
  exportSheet: (departmentId: string, year: number, month: number) => apiGetFile(`${base}/sheets/${departmentId}/${year}/${month}/export`),
  exportMonth: (year: number, month: number) => apiGetFile(`${base}/sheets/export?year=${year}&month=${month}`),
  me: (year?: number, month?: number, signal?: AbortSignal) => apiRequest<AttendanceMe>(`${base}/me${monthQuery(year, month)}`, { signal }),
  confirm: (date: string) => apiRequest<AttendanceMe>(`${base}/me/confirmations`, { method: 'POST', body: { date } }),
  createCorrection: (input: AttendanceCorrectionInput) =>
    apiRequest<AttendanceCorrection>(`${base}/me/corrections`, { method: 'POST', body: input }),
  corrections: (status: AttendanceCorrectionStatus | null, signal?: AbortSignal) =>
    apiRequest<AttendanceCorrection[]>(`${base}/corrections${status ? `?status=${status}` : ''}`, { signal }),
  approveCorrection: (id: string, note: string | null) =>
    apiRequest<AttendanceCorrection>(`${base}/corrections/${id}/approve`, { method: 'POST', body: { note } }),
  rejectCorrection: (id: string, note: string) =>
    apiRequest<AttendanceCorrection>(`${base}/corrections/${id}/reject`, { method: 'POST', body: { note } }),
  cancelCorrection: (id: string) => apiRequest<AttendanceCorrection>(`${base}/corrections/${id}/cancel`, { method: 'POST' }),
}

export const attendanceKeys = {
  all: ['attendance'] as const,
  symbols: ['attendance', 'symbols'] as const,
  holidays: (year: number) => ['attendance', 'holidays', year] as const,
  settings: ['attendance', 'settings'] as const,
  sheets: (year: number, month: number) => ['attendance', 'sheets', year, month] as const,
  sheet: (departmentId: string, year: number, month: number) => ['attendance', 'sheet', departmentId, year, month] as const,
  me: (year?: number, month?: number) => ['attendance', 'me', year ?? null, month ?? null] as const,
  corrections: (status: AttendanceCorrectionStatus | null) => ['attendance', 'corrections', status] as const,
  staff: (search: string) => ['attendance', 'staff', search] as const,
}

export function useAttendanceSymbols() {
  return useQuery({ queryKey: attendanceKeys.symbols, queryFn: ({ signal }) => attendanceApi.symbols(signal), staleTime: 60_000 })
}

export function useAttendanceHolidays(year: number) {
  return useQuery({ queryKey: attendanceKeys.holidays(year), queryFn: ({ signal }) => attendanceApi.holidays(year, signal) })
}

export function useAttendanceSettings() {
  return useQuery({ queryKey: attendanceKeys.settings, queryFn: ({ signal }) => attendanceApi.settings(signal) })
}

export function useAttendanceSheets(year: number, month: number, enabled = true) {
  return useQuery({
    queryKey: attendanceKeys.sheets(year, month),
    queryFn: ({ signal }) => attendanceApi.sheets(year, month, signal),
    placeholderData: keepPreviousData,
    enabled,
  })
}

export function useAttendanceSheet(departmentId: string | null, year: number, month: number) {
  return useQuery({
    queryKey: attendanceKeys.sheet(departmentId ?? '', year, month),
    queryFn: ({ signal }) => attendanceApi.sheet(departmentId!, year, month, signal),
    enabled: departmentId !== null,
    retry: false,
  })
}

export function useAttendanceMe(year?: number, month?: number) {
  return useQuery({
    queryKey: attendanceKeys.me(year, month),
    queryFn: ({ signal }) => attendanceApi.me(year, month, signal),
    placeholderData: keepPreviousData,
  })
}

export function useAttendanceCorrections(status: AttendanceCorrectionStatus | null, enabled = true) {
  return useQuery({
    queryKey: attendanceKeys.corrections(status),
    queryFn: ({ signal }) => attendanceApi.corrections(status, signal),
    enabled,
  })
}

export function useAttendanceStaff(search: string, enabled: boolean) {
  return useQuery({
    queryKey: attendanceKeys.staff(search),
    queryFn: ({ signal }) => attendanceApi.staff(search, signal),
    enabled,
    placeholderData: keepPreviousData,
  })
}

/** Số ngày công: bỏ ",0" (21 thay vì 21,0), nửa ngày ghi 0,5. */
export function formatWorkDays(days: number): string {
  return days.toLocaleString('vi-VN', { maximumFractionDigits: 1 })
}

/** Tháng chấm công dạng "10/2026". */
export function formatPeriodMonth(year: number, month: number): string {
  return `${String(month).padStart(2, '0')}/${year}`
}
