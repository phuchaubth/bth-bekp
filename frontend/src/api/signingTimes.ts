import { useQuery } from '@tanstack/react-query'
import { apiRequest } from './http'

/**
 * Đề xuất thời gian ký của nhân viên (quyết định 176): người đến lượt ký đề xuất, Trưởng khoa rồi Phòng KHTH duyệt, sau đó mới ký với giờ
 * đã duyệt. Máy chủ kiểm tra quyền, lượt ký và khoảng giờ được phép.
 */
export type SigningTimeSubject = 'ConsentForm' | 'Assessment'
export type SigningTimeStatus = 'PendingDepartment' | 'PendingPlanning' | 'Approved' | 'Rejected' | 'Closed' | 'Used'

export const SIGNING_TIME_STATUS_LABELS: Record<SigningTimeStatus, string> = {
  PendingDepartment: 'Chờ Trưởng khoa duyệt',
  PendingPlanning: 'Chờ Phòng KHTH duyệt',
  Approved: 'Đã duyệt, chờ ký',
  Rejected: 'Không duyệt',
  Closed: 'Đã đóng',
  Used: 'Đã ký với giờ được duyệt',
}

export const SIGNING_TIME_STATUS_COLORS: Record<SigningTimeStatus, string> = {
  PendingDepartment: 'gold',
  PendingPlanning: 'gold',
  Approved: 'blue',
  Rejected: 'error',
  Closed: 'default',
  Used: 'success',
}

/** Giới hạn như máy chủ. */
export const SIGNING_TIME_REASON_MIN = 5
export const SIGNING_TIME_REASON_MAX = 500

export interface SigningTime {
  id: string
  subject: SigningTimeSubject
  subjectId: string
  subjectNumber: string
  subjectTitle: string
  stepLabel: string
  departmentName: string
  requestedByName: string
  requestedAtUtc: string
  proposedAtUtc: string
  earliestAtUtc: string
  reason: string
  status: SigningTimeStatus
  departmentDecidedByName: string | null
  departmentDecidedAtUtc: string | null
  planningDecidedByName: string | null
  planningDecidedAtUtc: string | null
  rejectReason: string | null
  /** Giờ ký thực tế, khi giờ được duyệt đã được dùng để ký. */
  usedAtUtc: string | null
  canDecide: boolean
  canWithdraw: boolean
}

export interface SubjectSigningTimes {
  canPropose: boolean
  /** Chỉ có khi người đang đăng nhập đang đến lượt ký. */
  earliestAtUtc: string | null
  /** Đề xuất còn hiệu lực của người đang đăng nhập. */
  current: SigningTime | null
  items: SigningTime[]
}

const BASE = '/api/v1/signing-times'

export const signingTimesApi = {
  list: (pending: boolean, signal?: AbortSignal) => apiRequest<SigningTime[]>(`${BASE}?pending=${pending}`, { signal }),
  forSubject: (subject: SigningTimeSubject, subjectId: string, signal?: AbortSignal) =>
    apiRequest<SubjectSigningTimes>(`${BASE}/subject/${subject}/${subjectId}`, { signal }),
  create: (input: { subject: SigningTimeSubject; subjectId: string; proposedAt: string; reason: string }) =>
    apiRequest<SigningTime>(BASE, { method: 'POST', body: input }),
  decide: (id: string, approve: boolean, reason?: string) =>
    apiRequest<SigningTime>(`${BASE}/${id}/decide`, { method: 'POST', body: { approve, reason: reason ?? null } }),
  withdraw: (id: string) => apiRequest<SigningTime>(`${BASE}/${id}/withdraw`, { method: 'POST' }),
}

export const signingTimeKeys = {
  all: ['signing-times'] as const,
  list: (pending: boolean) => ['signing-times', 'list', pending] as const,
  subject: (subject: SigningTimeSubject, id: string, version: string) => ['signing-times', 'subject', subject, id, version] as const,
}

/** `version` là lần cập nhật của phiếu: phiếu vừa ký hay đổi trạng thái thì tải lại. */
export function useSubjectSigningTimes(subject: SigningTimeSubject, id: string, version: string, enabled = true) {
  return useQuery({
    queryKey: signingTimeKeys.subject(subject, id, version),
    queryFn: ({ signal }) => signingTimesApi.forSubject(subject, id, signal),
    enabled,
  })
}

export function useSigningTimeList(pending: boolean) {
  return useQuery({
    queryKey: signingTimeKeys.list(pending),
    queryFn: ({ signal }) => signingTimesApi.list(pending, signal),
    refetchInterval: pending ? 60_000 : false,
  })
}

export const isSigningTimePending = (item: SigningTime | null | undefined) =>
  item?.status === 'PendingDepartment' || item?.status === 'PendingPlanning'
