import { keepPreviousData, useQuery } from '@tanstack/react-query'
import type { PagedResult } from './admin'
import { apiDownload, apiRequest } from './http'

/**
 * Nghỉ phép năm (quyết định 78): nhân viên làm đơn bằng tài khoản của mình; Ban phụ trách khoa/phòng, Phòng Điều dưỡng (điều dưỡng
 * trưởng, KTV trưởng), Phòng TCCB, Giám đốc quyết định theo cấp (chú thích (*), (**) của mẫu Đơn xin nghỉ phép năm); Phòng TCCB ghi hồ
 * sơ nhân viên, chốt số phép năm, xuất đơn theo mẫu.
 */
export type LeaveTrack = 'Staff' | 'HeadNurse' | 'DepartmentLeader' | 'BoardMember'
export type LeaveStatus = 'PendingDepartment' | 'PendingNursing' | 'PendingHr' | 'PendingDirector' | 'Approved' | 'Rejected' | 'Cancelled'
export type LeaveStep = 'Department' | 'Nursing' | 'Hr' | 'Director'
export type LeaveStepState = 'Waiting' | 'Current' | 'Approved' | 'Declined'
export type LeaveEntryKind = 'Submitted' | 'Approved' | 'Declined' | 'Escalated' | 'Cancelled'
export type LeaveView = 'AwaitingMe' | 'All'

export const LEAVE_TRACK_LABELS: Record<LeaveTrack, string> = {
  Staff: 'Viên chức, người lao động',
  HeadNurse: 'Điều dưỡng trưởng, kỹ thuật viên trưởng',
  DepartmentLeader: 'Lãnh đạo khoa/phòng',
  BoardMember: 'Ban Giám đốc',
}

/** Các cấp duyệt của từng đối tượng (giải thích trên giao diện). */
export const LEAVE_TRACK_FLOWS: Record<LeaveTrack, string> = {
  Staff: 'Ban phụ trách khoa/phòng → Phòng TCCB xác nhận',
  HeadNurse: 'Ban phụ trách khoa/phòng → Phòng Điều dưỡng → Phòng TCCB xác nhận',
  DepartmentLeader: 'Phòng TCCB xác nhận → Giám đốc duyệt (kèm giấy ủy quyền)',
  BoardMember: 'Phòng TCCB xác nhận → Giám đốc duyệt',
}

export const LEAVE_STATUS_LABELS: Record<LeaveStatus, string> = {
  PendingDepartment: 'Chờ khoa/phòng duyệt',
  PendingNursing: 'Chờ Phòng Điều dưỡng',
  PendingHr: 'Chờ Phòng TCCB xác nhận',
  PendingDirector: 'Chờ Giám đốc duyệt',
  Approved: 'Đã duyệt',
  Rejected: 'Không được duyệt',
  Cancelled: 'Đã hủy',
}

export const LEAVE_STATUS_COLORS: Record<LeaveStatus, string> = {
  PendingDepartment: 'gold',
  PendingNursing: 'gold',
  PendingHr: 'gold',
  PendingDirector: 'orange',
  Approved: 'success',
  Rejected: 'error',
  Cancelled: 'default',
}

export const LEAVE_STEP_LABELS: Record<LeaveStep, string> = {
  Department: 'Ban phụ trách khoa/phòng',
  Nursing: 'Phòng Điều dưỡng',
  Hr: 'Phòng Tổ chức cán bộ',
  Director: 'Giám đốc',
}

/** Chữ của nút quyết định ở từng cấp (như cột ký của mẫu). */
export const LEAVE_DECISION_LABELS: Record<LeaveStep, { approve: string; decline: string }> = {
  Department: { approve: 'Đồng ý', decline: 'Không đồng ý' },
  Nursing: { approve: 'Đồng ý', decline: 'Không đồng ý' },
  Hr: { approve: 'Xác nhận', decline: 'Không xác nhận' },
  Director: { approve: 'Phê duyệt', decline: 'Không phê duyệt' },
}

export interface LeaveBalance {
  year: number
  /** Số phép năm: số Phòng TCCB chốt hoặc số tạm tính. */
  entitlement: number
  suggestedDays: number
  overridden: boolean
  entitlementNote: string | null
  usedDays: number
  pendingDays: number
  remainingDays: number
}

export interface EmployeeProfile {
  userId: string
  userName: string
  fullName: string
  title: string | null
  departmentId: string | null
  departmentName: string | null
  employeeCode: string | null
  position: string | null
  jobTitle: string | null
  hireDate: string | null
  annualLeaveDays: number
  leaveTrack: LeaveTrack
  /** Sai khi Phòng TCCB chưa ghi hồ sơ (đang dùng giá trị mặc định). */
  hasProfile: boolean
}

export interface LeaveRequestListItem {
  id: string
  number: string
  userId: string
  fullName: string
  departmentId: string | null
  departmentName: string | null
  year: number
  requestedOn: string
  fromDate: string
  toDate: string
  days: number
  reason: string
  track: LeaveTrack
  status: LeaveStatus
  currentStep: LeaveStep | null
  needsDirector: boolean
  escalated: boolean
  /** Người xem quyết định được cấp đang chờ. */
  canDecide: boolean
  /** Người xem (người làm đơn) trình Giám đốc được. */
  canEscalate: boolean
}

export interface LeaveStepInfo {
  step: LeaveStep
  state: LeaveStepState
  actorName: string | null
  atUtc: string | null
  note: string | null
}

export interface LeaveEntry {
  id: string
  kind: LeaveEntryKind
  step: LeaveStep | null
  text: string
  actorName: string
  atUtc: string
}

export interface LeaveRequest extends Omit<LeaveRequestListItem, 'canDecide' | 'canEscalate'> {
  createdAtUtc: string
  closedAtUtc: string | null
  steps: LeaveStepInfo[]
  entries: LeaveEntry[]
  /** Thao tác người xem làm được (máy chủ quyết định). */
  actions: { canDecide: boolean; canCancel: boolean; canEscalate: boolean }
  /** Số phép của người làm đơn trong năm của đơn. */
  balance: LeaveBalance
}

export interface LeaveMe {
  profile: EmployeeProfile
  balance: LeaveBalance
  requests: LeaveRequestListItem[]
  canRequest: boolean
}

export interface StaffLeaveRow {
  profile: EmployeeProfile
  balance: LeaveBalance
}

export interface LeaveListQuery {
  view: LeaveView
  year?: number
  departmentId?: string
  status?: LeaveStatus
  search?: string
  page: number
  pageSize: number
}

export interface StaffLeaveQuery {
  year: number
  departmentId?: string
  search?: string
  page: number
  pageSize: number
}

export interface CreateLeaveInput {
  fromDate: string
  toDate: string
  days: number
  reason: string
}

export interface EmployeeProfileInput {
  employeeCode: string | null
  position: string | null
  jobTitle: string | null
  hireDate: string | null
  annualLeaveDays: number
  leaveTrack: LeaveTrack
}

const base = '/api/v1/leave'

function params(values: Record<string, string | number | undefined>): string {
  const search = new URLSearchParams()
  for (const [key, value] of Object.entries(values)) {
    if (value !== undefined && value !== '') search.set(key, String(value))
  }
  return search.toString()
}

export const leaveApi = {
  me: (year: number, signal?: AbortSignal) => apiRequest<LeaveMe>(`${base}/me?year=${year}`, { signal }),
  list: (query: LeaveListQuery, signal?: AbortSignal) =>
    apiRequest<PagedResult<LeaveRequestListItem>>(
      `${base}/requests?${params({ view: query.view, year: query.year, departmentId: query.departmentId, status: query.status, search: query.search, page: query.page, pageSize: query.pageSize })}`,
      { signal },
    ),
  counts: (signal?: AbortSignal) => apiRequest<{ awaitingMe: number }>(`${base}/requests/counts`, { signal }),
  get: (id: string, signal?: AbortSignal) => apiRequest<LeaveRequest>(`${base}/requests/${id}`, { signal }),
  create: (input: CreateLeaveInput) => apiRequest<LeaveRequest>(`${base}/requests`, { method: 'POST', body: input }),
  decide: (id: string, approve: boolean, note: string | null) =>
    apiRequest<LeaveRequest>(`${base}/requests/${id}/decision`, { method: 'POST', body: { approve, note } }),
  escalate: (id: string) => apiRequest<LeaveRequest>(`${base}/requests/${id}/escalate`, { method: 'POST' }),
  cancel: (id: string, reason: string | null) => apiRequest<LeaveRequest>(`${base}/requests/${id}/cancel`, { method: 'POST', body: { reason } }),
  staff: (query: StaffLeaveQuery, signal?: AbortSignal) =>
    apiRequest<PagedResult<StaffLeaveRow>>(
      `${base}/staff?${params({ year: query.year, departmentId: query.departmentId, search: query.search, page: query.page, pageSize: query.pageSize })}`,
      { signal },
    ),
  updateProfile: (userId: string, year: number, input: EmployeeProfileInput) =>
    apiRequest<StaffLeaveRow>(`${base}/staff/${userId}/profile?year=${year}`, { method: 'PUT', body: input }),
  setEntitlement: (userId: string, year: number, days: number | null, note: string | null) =>
    apiRequest<StaffLeaveRow>(`${base}/staff/${userId}/entitlements/${year}`, { method: 'PUT', body: { days, note } }),
  exportForms: (year: number, userIds: string[]) => apiDownload(`${base}/forms/export`, { year, userIds }),
}

export const leaveKeys = {
  all: ['leave'] as const,
  me: (year: number) => ['leave', 'me', year] as const,
  lists: ['leave', 'list'] as const,
  list: (query: LeaveListQuery) => ['leave', 'list', query] as const,
  counts: ['leave', 'counts'] as const,
  detail: (id: string) => ['leave', 'detail', id] as const,
  staff: (query: StaffLeaveQuery) => ['leave', 'staff', query] as const,
}

export function useLeaveMe(year: number) {
  return useQuery({ queryKey: leaveKeys.me(year), queryFn: ({ signal }) => leaveApi.me(year, signal), placeholderData: keepPreviousData })
}

export function useLeaveRequests(query: LeaveListQuery) {
  return useQuery({ queryKey: leaveKeys.list(query), queryFn: ({ signal }) => leaveApi.list(query, signal), placeholderData: keepPreviousData })
}

export function useLeaveCounts(enabled = true) {
  return useQuery({ queryKey: leaveKeys.counts, queryFn: ({ signal }) => leaveApi.counts(signal), enabled })
}

export function useLeaveRequest(id: string) {
  return useQuery({ queryKey: leaveKeys.detail(id), queryFn: ({ signal }) => leaveApi.get(id, signal), enabled: id !== '' })
}

export function useStaffLeave(query: StaffLeaveQuery) {
  return useQuery({ queryKey: leaveKeys.staff(query), queryFn: ({ signal }) => leaveApi.staff(query, signal), placeholderData: keepPreviousData })
}

/** Số ngày kiểu Việt Nam: 2, 1,5. */
export function formatDays(days: number): string {
  return days.toLocaleString('vi-VN', { maximumFractionDigits: 1 })
}

/** Đường dẫn trang chi tiết đơn. */
export const leaveRequestPath = (id: string) => `/nghi-phep/don/${id}`
