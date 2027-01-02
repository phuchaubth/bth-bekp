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
  /** Ý kiến khi duyệt, không bắt buộc (quyết định 178). */
  departmentNote: string | null
  planningDecidedByName: string | null
  planningDecidedAtUtc: string | null
  planningNote: string | null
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
  /** Giờ đề xuất được lùi tối đa số phút này; 0 là không giới hạn. */
  backdateMinutes: number
  limit: SigningLimit | null
  /** Ký lúc này là sai thứ tự thời gian (quyết định 185). */
  orderIssue?: string | null
  /** Phải được duyệt mới ký được; không thì người ký xác nhận chịu trách nhiệm (quyết định 186). */
  orderBlocks?: boolean
}

/** Hạn ký của phiếu (quyết định 178); `null` khi bệnh viện không đặt hạn hoặc chưa đến lượt tôi ký. */
export interface SigningLimit {
  minutes: number
  startAtUtc: string
  /** Tính từ lúc tiếp nhận; `false`: từ lúc lập phiếu. */
  fromEncounter: boolean
  deadlineAtUtc: string
  overdue: boolean
  /** Quá hạn và chưa được duyệt: chưa ký được. Quá hạn mà chưa chặn là mới tính tạm theo lúc lập phiếu. */
  blocked: boolean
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

/** Chưa ký được: đề xuất của tôi đang chờ duyệt, hoặc quá hạn ký hoặc sai thứ tự thời gian bị chặn mà chưa được duyệt (máy chủ cũng chặn). */
export const cannotSignYet = (data: SubjectSigningTimes | undefined) => isSigningTimePending(data?.current) || !!data?.limit?.blocked || (!!data?.orderIssue && !!data.orderBlocks && !data.current)

/** Mã lỗi khi ký sai thứ tự thời gian mà quản trị đặt “Cảnh báo”: hỏi xác nhận rồi gửi lại kèm `acceptOutOfOrder`. */
export const ORDER_WARNING_CODE = 'signing_times.out_of_order_warning'

export const isSigningTimePending = (item: SigningTime | null | undefined) =>
  item?.status === 'PendingDepartment' || item?.status === 'PendingPlanning'
