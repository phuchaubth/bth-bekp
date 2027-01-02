import { keepPreviousData, useQuery } from '@tanstack/react-query'
import type { AttendanceDay, AttendanceDayKind } from './attendance'
import { apiGetFile, apiRequest } from './http'

/**
 * Lịch trực (quyết định 81c): lịch tháng (tháng dương lịch) của khoa/phòng do người lập lịch của khoa lập (trưởng khoa hoặc người được
 * giao), gửi Phòng KHTH duyệt hoặc trả lại có lý do; Phòng KHTH lập thêm lịch trực toàn viện có tên (trực lãnh đạo…), xem và in lịch
 * trực toàn viện theo ngày để Giám đốc ký, xuất Excel. Mỗi người mỗi ngày một ký hiệu cả ngày (trực T, N, Đ, HC, T16 hoặc nghỉ bù B,
 * B1, BL; ký hiệu trực tự đổi theo ngày như bảng chấm công). Lịch đã duyệt điền sẵn vào bảng chấm công ở ô chưa ghi tay. Đổi trực:
 * người trên lịch đã duyệt đề nghị đổi với người cùng lịch, người được đề nghị đồng ý, Phòng KHTH duyệt thì lịch đổi theo.
 */
export type DutyRosterKind = 'Department' | 'Hospital'
export type DutyRosterStatus = 'Draft' | 'Submitted' | 'Approved'
export type DutySwapStatus = 'PendingCounterpart' | 'PendingApproval' | 'Approved' | 'Declined' | 'Rejected' | 'Cancelled'

export const DUTY_ROSTER_STATUS_LABELS: Record<DutyRosterStatus, string> = {
  Draft: 'Khoa đang lập',
  Submitted: 'Đã gửi Phòng KHTH',
  Approved: 'Phòng KHTH đã duyệt',
}

/** Lịch toàn viện do Phòng KHTH lập: trạng thái nháp gọi khác lịch khoa. */
export const DUTY_HOSPITAL_DRAFT_LABEL = 'Phòng KHTH đang lập'

export const DUTY_ROSTER_STATUS_COLORS: Record<DutyRosterStatus, string> = {
  Draft: 'processing',
  Submitted: 'gold',
  Approved: 'success',
}

export const DUTY_SWAP_STATUS_LABELS: Record<DutySwapStatus, string> = {
  PendingCounterpart: 'Chờ người được đề nghị đồng ý',
  PendingApproval: 'Chờ Phòng KHTH duyệt',
  Approved: 'Đã duyệt',
  Declined: 'Người được đề nghị không đồng ý',
  Rejected: 'Phòng KHTH không duyệt',
  Cancelled: 'Đã hủy',
}

export const DUTY_SWAP_STATUS_COLORS: Record<DutySwapStatus, string> = {
  PendingCounterpart: 'gold',
  PendingApproval: 'processing',
  Approved: 'success',
  Declined: 'default',
  Rejected: 'error',
  Cancelled: 'default',
}

/** Giới hạn như máy chủ. */
export const DUTY_TITLE_MAX_LENGTH = 100
export const DUTY_REASON_MAX_LENGTH = 500
export const DUTY_SWAP_MAX_DAYS = 31

/** Một lịch trong danh sách của tháng: lịch khoa/phòng (khoa chưa lập lịch vẫn có dòng, `rosterId` trống) hoặc lịch toàn viện. */
export interface DutyRosterListItem {
  rosterId: string | null
  kind: DutyRosterKind
  departmentId: string | null
  /** Tên khoa/phòng hoặc tên lịch toàn viện. */
  name: string
  status: DutyRosterStatus | null
  memberCount: number
  entryCount: number
  submittedAtUtc: string | null
  approvedAtUtc: string | null
  returnReason: string | null
  /** Người lập lịch của khoa lập được lịch tháng này (khoa chưa có lịch). */
  canCreate: boolean
}

export interface DutyRosterList {
  year: number
  month: number
  fromDate: string
  toDate: string
  departments: DutyRosterListItem[]
  hospital: DutyRosterListItem[]
  /** Phòng KHTH: lập lịch trực toàn viện. */
  canCreateHospital: boolean
}

/** Một người trên lịch: ký hiệu theo thứ tự ngày của tháng (null là không có lịch ngày đó). */
export interface DutyRosterRow {
  userId: string
  fullName: string
  title: string | null
  departmentName: string | null
  codes: (string | null)[]
}

/** Ô trùng ngày với một lịch trực khác đã duyệt: không duyệt được lịch khi còn trùng. */
export interface DutyConflict {
  userId: string
  fullName: string
  date: string
  code: string
  otherRosterName: string
  otherCode: string
}

export interface DutyRoster {
  id: string
  kind: DutyRosterKind
  departmentId: string | null
  name: string
  year: number
  month: number
  fromDate: string
  toDate: string
  status: DutyRosterStatus
  submittedByName: string | null
  submittedAtUtc: string | null
  approvedByName: string | null
  approvedAtUtc: string | null
  returnedByName: string | null
  returnedAtUtc: string | null
  returnReason: string | null
  days: AttendanceDay[]
  rows: DutyRosterRow[]
  conflicts: DutyConflict[]
  canEdit: boolean
  canSubmit: boolean
  canApprove: boolean
  canReturn: boolean
  canDelete: boolean
  canRename: boolean
  /** Tôi có trên lịch đã duyệt: đề nghị đổi trực được. */
  canRequestSwap: boolean
}

/** Ghi một ô (cả ngày): ký hiệu trực hoặc nghỉ bù; null là xóa ô. */
export interface DutyEntryInput {
  userId: string
  date: string
  code: string | null
}

export interface DutyStaff {
  userId: string
  fullName: string
  title: string | null
  departmentName: string | null
}

export interface DutyMyDay {
  date: string
  code: string
  rosterId: string
  rosterName: string
}

export interface DutyMyRoster {
  rosterId: string
  kind: DutyRosterKind
  name: string
}

export interface DutyMyMonth {
  year: number
  month: number
  fromDate: string
  toDate: string
  days: DutyMyDay[]
  /** Lịch đã duyệt có tôi trên lịch (đề nghị đổi trực trên các lịch này). */
  rosters: DutyMyRoster[]
}

export interface DutyPerson {
  userId: string
  fullName: string
  title: string | null
  code: string
}

/** Một lịch trong một ngày của lịch trực toàn viện: người trực, người nghỉ bù. */
export interface DutyHospitalGroup {
  rosterId: string
  kind: DutyRosterKind
  name: string
  duty: DutyPerson[]
  rest: DutyPerson[]
}

export interface DutyHospitalDay {
  date: string
  kind: AttendanceDayKind
  groups: DutyHospitalGroup[]
}

/** Lịch của tháng chưa duyệt: chưa có trong lịch trực toàn viện. */
export interface DutyPendingRoster {
  rosterId: string
  kind: DutyRosterKind
  name: string
  status: DutyRosterStatus
}

export interface DutyHospital {
  year: number
  month: number
  fromDate: string
  toDate: string
  approvedCount: number
  days: DutyHospitalDay[]
  pending: DutyPendingRoster[]
}

export interface DutySwapItem {
  date: string
  requesterCode: string | null
  counterpartCode: string | null
}

export interface DutySwap {
  id: string
  rosterId: string
  rosterName: string
  year: number
  month: number
  requesterUserId: string
  requesterName: string
  counterpartUserId: string
  counterpartName: string
  reason: string
  status: DutySwapStatus
  items: DutySwapItem[]
  createdAtUtc: string
  answeredAtUtc: string | null
  answerNote: string | null
  decidedByName: string | null
  decidedAtUtc: string | null
  decisionNote: string | null
  canAccept: boolean
  canDecline: boolean
  canCancel: boolean
  canApprove: boolean
  canReject: boolean
}

export interface DutySwapInput {
  rosterId: string
  counterpartUserId: string
  dates: string[]
  reason: string
}

/** Số việc cần chú ý trên menu: đổi trực chờ tôi trả lời; Phòng KHTH: đổi trực chờ duyệt, lịch khoa chờ duyệt. */
export interface DutyCounts {
  swapsToAnswer: number
  swapsToApprove: number
  rostersToApprove: number
}

const base = '/api/v1/duty'
const monthQuery = (year: number, month: number) => `year=${year}&month=${month}`

export const dutyApi = {
  rosters: (year: number, month: number, signal?: AbortSignal) =>
    apiRequest<DutyRosterList>(`${base}/rosters?${monthQuery(year, month)}`, { signal }),
  roster: (id: string, signal?: AbortSignal) => apiRequest<DutyRoster>(`${base}/rosters/${id}`, { signal }),
  createDepartment: (departmentId: string, year: number, month: number) =>
    apiRequest<DutyRoster>(`${base}/rosters`, { method: 'POST', body: { departmentId, year, month } }),
  createHospital: (title: string, year: number, month: number) =>
    apiRequest<DutyRoster>(`${base}/rosters`, { method: 'POST', body: { title, year, month } }),
  setEntries: (id: string, cells: DutyEntryInput[]) => apiRequest<DutyRoster>(`${base}/rosters/${id}/entries`, { method: 'PUT', body: { cells } }),
  addMember: (id: string, userId: string) => apiRequest<DutyRoster>(`${base}/rosters/${id}/members`, { method: 'POST', body: { userId } }),
  removeMember: (id: string, userId: string) => apiRequest<DutyRoster>(`${base}/rosters/${id}/members/${userId}`, { method: 'DELETE' }),
  reorderMembers: (id: string, userIds: string[]) =>
    apiRequest<DutyRoster>(`${base}/rosters/${id}/members/order`, { method: 'PUT', body: { userIds } }),
  refreshMembers: (id: string) => apiRequest<DutyRoster>(`${base}/rosters/${id}/members/refresh`, { method: 'POST' }),
  rename: (id: string, title: string) => apiRequest<DutyRoster>(`${base}/rosters/${id}/title`, { method: 'PUT', body: { title } }),
  remove: (id: string) => apiRequest<void>(`${base}/rosters/${id}`, { method: 'DELETE' }),
  submit: (id: string) => apiRequest<DutyRoster>(`${base}/rosters/${id}/submit`, { method: 'POST' }),
  approve: (id: string) => apiRequest<DutyRoster>(`${base}/rosters/${id}/approve`, { method: 'POST' }),
  returnRoster: (id: string, reason: string) => apiRequest<DutyRoster>(`${base}/rosters/${id}/return`, { method: 'POST', body: { reason } }),
  rosterPdf: (id: string) => apiGetFile(`${base}/rosters/${id}/pdf`),
  staff: (search: string, signal?: AbortSignal) => apiRequest<DutyStaff[]>(`${base}/staff?search=${encodeURIComponent(search)}`, { signal }),
  hospital: (year: number, month: number, signal?: AbortSignal) =>
    apiRequest<DutyHospital>(`${base}/hospital?${monthQuery(year, month)}`, { signal }),
  hospitalPdf: (year: number, month: number) => apiGetFile(`${base}/hospital/pdf?${monthQuery(year, month)}`),
  hospitalExcel: (year: number, month: number) => apiGetFile(`${base}/hospital/export?${monthQuery(year, month)}`),
  me: (year: number, month: number, signal?: AbortSignal) => apiRequest<DutyMyMonth>(`${base}/me?${monthQuery(year, month)}`, { signal }),
  swaps: (year: number, month: number, signal?: AbortSignal) =>
    apiRequest<DutySwap[]>(`${base}/swaps?${monthQuery(year, month)}`, { signal }),
  createSwap: (input: DutySwapInput) => apiRequest<DutySwap>(`${base}/swaps`, { method: 'POST', body: input }),
  acceptSwap: (id: string) => apiRequest<DutySwap>(`${base}/swaps/${id}/accept`, { method: 'POST' }),
  declineSwap: (id: string, note: string | null) => apiRequest<DutySwap>(`${base}/swaps/${id}/decline`, { method: 'POST', body: { note } }),
  cancelSwap: (id: string) => apiRequest<DutySwap>(`${base}/swaps/${id}/cancel`, { method: 'POST' }),
  approveSwap: (id: string, note: string | null) => apiRequest<DutySwap>(`${base}/swaps/${id}/approve`, { method: 'POST', body: { note } }),
  rejectSwap: (id: string, note: string) => apiRequest<DutySwap>(`${base}/swaps/${id}/reject`, { method: 'POST', body: { note } }),
  counts: (signal?: AbortSignal) => apiRequest<DutyCounts>(`${base}/counts`, { signal }),
}

export const dutyKeys = {
  all: ['duty'] as const,
  rosters: (year: number, month: number) => ['duty', 'rosters', year, month] as const,
  roster: (id: string) => ['duty', 'roster', id] as const,
  staff: (search: string) => ['duty', 'staff', search] as const,
  hospital: (year: number, month: number) => ['duty', 'hospital', year, month] as const,
  me: (year: number, month: number) => ['duty', 'me', year, month] as const,
  swaps: (year: number, month: number) => ['duty', 'swaps', year, month] as const,
  counts: ['duty', 'counts'] as const,
}

/** Số việc cần chú ý trên menu tự cập nhật mỗi phút (như phòng họp). */
export const DUTY_COUNTS_REFRESH_MS = 60_000

export function useDutyRosters(year: number, month: number) {
  return useQuery({
    queryKey: dutyKeys.rosters(year, month),
    queryFn: ({ signal }) => dutyApi.rosters(year, month, signal),
    placeholderData: keepPreviousData,
  })
}

export function useDutyRoster(id: string | null) {
  return useQuery({
    queryKey: dutyKeys.roster(id ?? ''),
    queryFn: ({ signal }) => dutyApi.roster(id!, signal),
    enabled: id !== null,
    retry: false,
  })
}

export function useDutyStaff(search: string, enabled: boolean) {
  return useQuery({
    queryKey: dutyKeys.staff(search),
    queryFn: ({ signal }) => dutyApi.staff(search, signal),
    enabled,
    placeholderData: keepPreviousData,
  })
}

export function useDutyHospital(year: number, month: number, enabled: boolean) {
  return useQuery({
    queryKey: dutyKeys.hospital(year, month),
    queryFn: ({ signal }) => dutyApi.hospital(year, month, signal),
    enabled,
    placeholderData: keepPreviousData,
  })
}

export function useDutyMe(year: number, month: number) {
  return useQuery({
    queryKey: dutyKeys.me(year, month),
    queryFn: ({ signal }) => dutyApi.me(year, month, signal),
    placeholderData: keepPreviousData,
  })
}

export function useDutySwaps(year: number, month: number) {
  return useQuery({
    queryKey: dutyKeys.swaps(year, month),
    queryFn: ({ signal }) => dutyApi.swaps(year, month, signal),
    placeholderData: keepPreviousData,
  })
}

export function useDutyCounts(enabled: boolean) {
  return useQuery({
    queryKey: dutyKeys.counts,
    queryFn: ({ signal }) => dutyApi.counts(signal),
    enabled,
    refetchInterval: DUTY_COUNTS_REFRESH_MS,
  })
}
