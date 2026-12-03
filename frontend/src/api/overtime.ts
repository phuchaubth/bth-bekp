import { keepPreviousData, useQuery } from '@tanstack/react-query'
import dayjs from 'dayjs'
import type { AttendanceHalf, AttendanceSheetStatus } from './attendance'
import { apiGetFile, apiRequest } from './http'

/**
 * Làm thêm giờ (quyết định 81d): khoa/phòng (người chấm công, Trưởng khoa) lập đề nghị cho một hay nhiều nhân viên cùng một khoảng giờ,
 * thường trước khi làm; việc đột xuất lập sau (lập bù) đến khi khoa gửi bảng chấm công của kỳ cho Phòng TCCB. Trưởng khoa/phòng duyệt;
 * làm thêm giờ của Trưởng khoa (và khoa chưa có Trưởng khoa trên phần mềm) do Ban Giám đốc duyệt; không ai duyệt đề nghị của chính mình.
 * Giờ được tính lấy từ điểm danh: phần giao của khoảng được duyệt với thời gian có mặt (lần điểm danh đầu đến lần cuối), làm tròn xuống
 * 15 phút; tách ngày thường, ngày nghỉ hằng tuần, ngày lễ, Tết và ban ngày, ban đêm (22 giờ đến 6 giờ). Vượt mức cảnh báo (Phòng TCCB
 * đặt) hoặc trùng lịch trực vẫn duyệt được; vượt mức phải ghi lý do. Bảng tổng hợp theo kỳ chấm công: Excel, PDF có chỗ ký.
 */
export type OvertimeCompensation = 'Pay' | 'Rest'
export type OvertimeStatus = 'Pending' | 'Approved' | 'Rejected' | 'Cancelled'
export type OvertimeApprovalLevel = 'Department' | 'Director'
export type OvertimeCountState = 'Counted' | 'NoPunch' | 'NoPunchAfterStart' | 'ArrivedAfterEnd' | 'SinglePunch' | 'UnderRounding'
export type OvertimeLimitKind = 'Day' | 'Month' | 'Year'

export const OVERTIME_STATUS_LABELS: Record<OvertimeStatus, string> = {
  Pending: 'Chờ duyệt',
  Approved: 'Đã duyệt',
  Rejected: 'Không duyệt',
  Cancelled: 'Đã hủy',
}

export const OVERTIME_STATUS_COLORS: Record<OvertimeStatus, string> = {
  Pending: 'gold',
  Approved: 'success',
  Rejected: 'error',
  Cancelled: 'default',
}

export const OVERTIME_COMPENSATION_LABELS: Record<OvertimeCompensation, string> = {
  Pay: 'Thanh toán',
  Rest: 'Nghỉ bù',
}

export const OVERTIME_LEVEL_LABELS: Record<OvertimeApprovalLevel, string> = {
  Department: 'Trưởng khoa/phòng duyệt',
  Director: 'Ban Giám đốc duyệt',
}

/** Vì sao đề nghị đã duyệt chưa có giờ được tính. */
export const OVERTIME_COUNT_STATE_LABELS: Record<OvertimeCountState, string> = {
  Counted: 'Có giờ được tính',
  NoPunch: 'Không có lần điểm danh nào trong ngày',
  NoPunchAfterStart: 'Không có lần điểm danh nào sau giờ bắt đầu',
  ArrivedAfterEnd: 'Điểm danh lần đầu sau giờ kết thúc',
  SinglePunch: 'Chỉ có một lần điểm danh trong khoảng giờ được duyệt',
  UnderRounding: 'Có mặt dưới 15 phút trong khoảng giờ được duyệt',
}

/** Giới hạn như máy chủ. */
export const OVERTIME_CONTENT_MAX_LENGTH = 500
export const OVERTIME_NOTE_MAX_LENGTH = 500
export const OVERTIME_MAX_PEOPLE = 300
/** Lập trước tối đa bao nhiêu ngày (sớm nhất: lập bù từ đầu kỳ chấm công trước). */
export const OVERTIME_MAX_DAYS_AHEAD = 366
export const OVERTIME_LIMIT_MAX = { workdayHours: 24, restDayHours: 24, monthHours: 744, yearHours: 8784 } as const

/** Mức cảnh báo (giờ): mỗi ngày thường, mỗi ngày nghỉ hằng tuần hoặc lễ, Tết, mỗi kỳ chấm công, mỗi năm. */
export interface OvertimeLimits {
  workdayHours: number
  restDayHours: number
  monthHours: number
  yearHours: number
}

export interface OvertimeDepartment {
  id: string
  name: string
  /** Lập được đề nghị cho khoa/phòng này (người chấm công, Trưởng khoa của khoa). */
  canCreate: boolean
}

export interface OvertimeOptions {
  departments: OvertimeDepartment[]
  limits: OvertimeLimits
  currentYear: number
  currentMonth: number
  periodStartDay: number
  /** Trưởng khoa/phòng: duyệt đề nghị của nhân viên khoa/phòng mình. */
  canApprove: boolean
  /** Ban Giám đốc: duyệt làm thêm giờ của Trưởng khoa. */
  canApproveDirector: boolean
  /** Phòng TCCB: đặt mức cảnh báo. */
  canManage: boolean
  /** Phòng TCCB, Ban Giám đốc: xem mọi khoa/phòng, bảng tổng hợp toàn viện. */
  seesAll: boolean
}

export interface OvertimeStaff {
  userId: string
  fullName: string
  title: string | null
  level: OvertimeApprovalLevel
}

/** Số phút theo loại ngày và ban ngày, ban đêm. */
export interface OvertimeMinutes {
  workdayDay: number
  workdayNight: number
  restDayDay: number
  restDayNight: number
  holidayDay: number
  holidayNight: number
  total: number
}

/** Giờ được tính theo điểm danh; `final` false là tạm tính (còn nhận lượt điểm danh). `from`, `to` là giờ bệnh viện. */
export interface OvertimeCount {
  state: OvertimeCountState
  from: string | null
  to: string | null
  minutes: OvertimeMinutes
  final: boolean
}

export interface OvertimeDuty {
  date: string
  code: string
  name: string | null
}

export interface OvertimeRegularOverlap {
  date: string
  half: AttendanceHalf
  start: string
  end: string
}

/** Một mức cảnh báo bị vượt: tổng số phút dự kiến (đề nghị chờ duyệt, đã duyệt, kể cả đề nghị này) so với mức (giờ). */
export interface OvertimeExcess {
  kind: OvertimeLimitKind
  plannedMinutes: number
  limitHours: number
}

export interface OvertimeWarnings {
  excesses: OvertimeExcess[]
  duties: OvertimeDuty[]
  regularOverlap: OvertimeRegularOverlap | null
}

export interface OvertimeRequest {
  id: string
  batchId: string
  departmentId: string
  departmentName: string
  userId: string
  fullName: string
  title: string | null
  date: string
  /** Giờ "HH:mm:ss"; kết thúc trước hoặc bằng giờ bắt đầu là qua đêm (đến hôm sau). */
  startTime: string
  endTime: string
  plannedMinutes: number
  content: string
  compensation: OvertimeCompensation
  /** Lập sau khi đã bắt đầu làm (việc đột xuất). */
  isLate: boolean
  status: OvertimeStatus
  level: OvertimeApprovalLevel
  createdByName: string
  createdAtUtc: string
  decidedByName: string | null
  decisionNote: string | null
  decidedAtUtc: string | null
  /** Duyệt khi đang vượt mức cảnh báo (có lý do duyệt). */
  decidedOverLimit: boolean
  cancelledByName: string | null
  cancelledAtUtc: string | null
  count: OvertimeCount | null
  warnings: OvertimeWarnings | null
  canDecide: boolean
  canCancel: boolean
}

/** Đề nghị của khoa/phòng (hoặc của tôi) trong kỳ chấm công; `canCreate`: còn lập được (bảng chấm công của kỳ còn ở khoa). */
export interface OvertimeList {
  departmentId: string | null
  departmentName: string | null
  year: number
  month: number
  from: string
  to: string
  sheetStatus: AttendanceSheetStatus | null
  canCreate: boolean
  requests: OvertimeRequest[]
}

export interface OvertimeInput {
  departmentId: string
  date: string
  /** "HH:mm". */
  startTime: string
  endTime: string
  userIds: string[]
  content: string
  compensation: OvertimeCompensation
}

/** Kiểm tra từng người khi lập; `conflict`: đã có đề nghị trùng giờ (không lập được cho người này). */
export interface OvertimeCheckPerson {
  userId: string
  fullName: string
  level: OvertimeApprovalLevel
  excesses: OvertimeExcess[]
  duties: OvertimeDuty[]
  conflict: string | null
}

export interface OvertimeCheck {
  isLate: boolean
  plannedMinutes: number
  regularOverlap: OvertimeRegularOverlap | null
  people: OvertimeCheckPerson[]
}

export interface OvertimeSummaryRow {
  userId: string
  fullName: string
  title: string | null
  departmentId: string
  departmentName: string
  /** Số phút được thanh toán theo loại. */
  pay: OvertimeMinutes
  /** Số phút nghỉ bù. */
  restMinutes: number
  totalMinutes: number
  requestCount: number
  overMonthLimit: boolean
  hasOverLimitApproval: boolean
  hasProvisional: boolean
}

/** Bảng tổng hợp của khoa/phòng (hoặc toàn viện khi `departmentId` null): chỉ đề nghị đã duyệt, giờ tính theo điểm danh. */
export interface OvertimeSummary {
  departmentId: string | null
  departmentName: string | null
  year: number
  month: number
  from: string
  to: string
  sheetStatus: AttendanceSheetStatus | null
  limits: OvertimeLimits
  rows: OvertimeSummaryRow[]
  payTotal: OvertimeMinutes
  restTotal: number
  total: number
  /** Đề nghị còn chờ duyệt (chưa có trong bảng). */
  pendingCount: number
  details: OvertimeRequest[]
}

export type OvertimeExportFormat = 'xlsx' | 'pdf'

const base = '/api/v1/overtime'
const monthQuery = (year: number, month: number) => `year=${year}&month=${month}`
const departmentQuery = (departmentId: string | null) => (departmentId ? `departmentId=${encodeURIComponent(departmentId)}&` : '')

export const overtimeApi = {
  options: (signal?: AbortSignal) => apiRequest<OvertimeOptions>(`${base}/options`, { signal }),
  staff: (departmentId: string, date: string, signal?: AbortSignal) =>
    apiRequest<OvertimeStaff[]>(`${base}/staff?${departmentQuery(departmentId)}date=${date}`, { signal }),
  check: (input: OvertimeInput, signal?: AbortSignal) => apiRequest<OvertimeCheck>(`${base}/check`, { method: 'POST', body: input, signal }),
  create: (input: OvertimeInput) => apiRequest<OvertimeRequest[]>(`${base}/requests`, { method: 'POST', body: input }),
  list: (departmentId: string, year: number, month: number, signal?: AbortSignal) =>
    apiRequest<OvertimeList>(`${base}/requests?${departmentQuery(departmentId)}${monthQuery(year, month)}`, { signal }),
  pending: (signal?: AbortSignal) => apiRequest<OvertimeRequest[]>(`${base}/requests/pending`, { signal }),
  decide: (ids: string[], approve: boolean, note: string | null) =>
    apiRequest<OvertimeRequest[]>(`${base}/requests/decide`, { method: 'POST', body: { ids, approve, note } }),
  cancel: (id: string) => apiRequest<OvertimeRequest>(`${base}/requests/${id}/cancel`, { method: 'POST' }),
  mine: (year: number, month: number, signal?: AbortSignal) => apiRequest<OvertimeList>(`${base}/mine?${monthQuery(year, month)}`, { signal }),
  summary: (departmentId: string | null, year: number, month: number, signal?: AbortSignal) =>
    apiRequest<OvertimeSummary>(`${base}/summary?${departmentQuery(departmentId)}${monthQuery(year, month)}`, { signal }),
  exportFile: (departmentId: string | null, year: number, month: number, format: OvertimeExportFormat, detail: boolean) =>
    apiGetFile(`${base}/summary/export?${departmentQuery(departmentId)}${monthQuery(year, month)}&format=${format}${detail ? '&detail=true' : ''}`),
  updateLimits: (limits: OvertimeLimits) => apiRequest<OvertimeLimits>(`${base}/limits`, { method: 'PUT', body: limits }),
}

export const overtimeKeys = {
  all: ['overtime'] as const,
  options: ['overtime', 'options'] as const,
  staff: (departmentId: string, date: string) => ['overtime', 'staff', departmentId, date] as const,
  /** Kiểm tra trước khi lập; khóa là nội dung đề nghị đang lập (chuỗi JSON). */
  check: (input: string) => ['overtime', 'check', input] as const,
  list: (departmentId: string, year: number, month: number) => ['overtime', 'list', departmentId, year, month] as const,
  pending: ['overtime', 'pending'] as const,
  mine: (year: number, month: number) => ['overtime', 'mine', year, month] as const,
  summary: (departmentId: string | null, year: number, month: number) => ['overtime', 'summary', departmentId ?? 'toan-vien', year, month] as const,
}

/** Số đề nghị chờ tôi duyệt trên menu tự cập nhật mỗi phút (như lịch trực, phòng họp). */
export const OVERTIME_PENDING_REFRESH_MS = 60_000

export function useOvertimeOptions(enabled = true) {
  return useQuery({ queryKey: overtimeKeys.options, queryFn: ({ signal }) => overtimeApi.options(signal), enabled })
}

export function useOvertimeStaff(departmentId: string, date: string | null) {
  return useQuery({
    queryKey: overtimeKeys.staff(departmentId, date ?? ''),
    queryFn: ({ signal }) => overtimeApi.staff(departmentId, date!, signal),
    enabled: date !== null,
    placeholderData: keepPreviousData,
  })
}

export function useOvertimeList(departmentId: string | null, year: number, month: number) {
  return useQuery({
    queryKey: overtimeKeys.list(departmentId ?? '', year, month),
    queryFn: ({ signal }) => overtimeApi.list(departmentId!, year, month, signal),
    enabled: departmentId !== null,
    placeholderData: keepPreviousData,
  })
}

/** Đề nghị chờ tôi duyệt; `live`: tự làm mới mỗi phút (số trên menu). */
export function useOvertimePending(enabled: boolean, live = false) {
  return useQuery({
    queryKey: overtimeKeys.pending,
    queryFn: ({ signal }) => overtimeApi.pending(signal),
    enabled,
    refetchInterval: live ? OVERTIME_PENDING_REFRESH_MS : false,
  })
}

export function useOvertimeMine(year: number, month: number, enabled = true) {
  return useQuery({
    queryKey: overtimeKeys.mine(year, month),
    queryFn: ({ signal }) => overtimeApi.mine(year, month, signal),
    enabled,
    placeholderData: keepPreviousData,
  })
}

export function useOvertimeSummary(departmentId: string | null, year: number, month: number, enabled = true) {
  return useQuery({
    queryKey: overtimeKeys.summary(departmentId, year, month),
    queryFn: ({ signal }) => overtimeApi.summary(departmentId, year, month, signal),
    enabled,
    placeholderData: keepPreviousData,
  })
}

/** Số giờ thập phân như bảng tổng hợp: 165 phút là "2,75"; 0 là "0". */
export function formatOvertimeHours(minutes: number): string {
  return (Math.round((minutes / 60) * 100) / 100).toLocaleString('vi-VN', { maximumFractionDigits: 2 })
}

/** Thời lượng dễ đọc: "2 giờ 45 phút", "3 giờ", "45 phút", "0 phút". */
export function formatOvertimeDuration(minutes: number): string {
  const hours = Math.floor(minutes / 60)
  const rest = minutes % 60
  if (hours === 0) {
    return `${rest} phút`
  }
  return rest === 0 ? `${hours} giờ` : `${hours} giờ ${rest} phút`
}

/** Giờ "HH:mm:ss" hoặc "HH:mm" dạng "17:00". */
export function formatClock(time: string): string {
  return time.slice(0, 5)
}

/** Khoảng giờ đề nghị: "17:00 – 20:00"; giờ kết thúc trước hoặc bằng giờ bắt đầu là qua đêm: "22:00 – 06:00 hôm sau". */
export function formatOvertimeWindow(startTime: string, endTime: string): string {
  const start = formatClock(startTime)
  const end = formatClock(endTime)
  return end <= start ? `${start} – ${end} hôm sau` : `${start} – ${end}`
}

/** Khoảng được tính theo điểm danh: "17:00 – 19:50"; khác ngày bắt đầu thì ghi ngày: "22:00 – 02:30 (03/12)". */
export function formatCountedRange(from: string, to: string): string {
  const start = dayjs(from)
  const end = dayjs(to)
  return end.isSame(start, 'day') ? `${start.format('HH:mm')} – ${end.format('HH:mm')}` : `${start.format('HH:mm')} – ${end.format('HH:mm (DD/MM)')}`
}

/** Cảnh báo vượt mức: "Vượt mức 4 giờ/ngày: tổng dự kiến 5 giờ". */
export function describeOvertimeExcess(excess: OvertimeExcess): string {
  const unit = excess.kind === 'Day' ? 'ngày' : excess.kind === 'Month' ? 'kỳ chấm công' : 'năm'
  return `Vượt mức ${excess.limitHours} giờ/${unit}: tổng dự kiến ${formatOvertimeDuration(excess.plannedMinutes)}`
}

/** Trùng lịch trực đã duyệt: "Có lịch trực 02/12: T (Trực 24/24)". */
export function describeOvertimeDuty(duty: OvertimeDuty): string {
  return `Có lịch trực ${dayjs(duty.date).format('DD/MM')}: ${duty.code}${duty.name ? ` (${duty.name})` : ''}`
}

/** Trùng giờ hành chính: "Trùng giờ hành chính buổi chiều 03/12 (13:30 – 17:00)". */
export function describeRegularOverlap(overlap: OvertimeRegularOverlap): string {
  return `Trùng giờ hành chính buổi ${overlap.half === 'Morning' ? 'sáng' : 'chiều'} ${dayjs(overlap.date).format('DD/MM')} (${formatClock(overlap.start)} – ${formatClock(overlap.end)})`
}

/** Mức cảnh báo đang dùng: "4 giờ mỗi ngày thường; 12 giờ mỗi ngày nghỉ, lễ, Tết; 40 giờ mỗi kỳ; 200 giờ mỗi năm". */
export function describeOvertimeLimits(limits: OvertimeLimits): string {
  return `${limits.workdayHours} giờ mỗi ngày thường; ${limits.restDayHours} giờ mỗi ngày nghỉ hằng tuần, lễ, Tết; ${limits.monthHours} giờ mỗi kỳ chấm công; ${limits.yearHours} giờ mỗi năm`
}
