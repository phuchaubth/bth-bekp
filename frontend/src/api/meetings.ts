import { keepPreviousData, useQuery } from '@tanstack/react-query'
import { apiRequest } from './http'

/**
 * Phòng họp (quyết định 85a): mọi nhân viên tạo cuộc họp, đặt phòng (Phòng HCQT duyệt), mời từng người, cả khoa/phòng, nhóm đặt sẵn
 * hoặc vai trò; người được mời trả lời tham dự, vắng (ghi lý do) hoặc đề nghị cử người dự thay (chủ trì hoặc thư ký duyệt); họp mở
 * ai cũng đăng ký được; họp định kỳ lặp theo tuần, tháng; họp kín ẩn tên với người không có tên trong cuộc họp. Thông báo trong phần
 * mềm: số việc cần chú ý trên menu và dải nhắc ở trang Tổng quan.
 */
export type MeetingKind = 'Invited' | 'Open'
export type MeetingStatus = 'Scheduled' | 'Cancelled'
export type MeetingRoomStatus = 'None' | 'Pending' | 'Approved' | 'Rejected'
export type MeetingInviteSource = 'Lead' | 'Individual' | 'Department' | 'Group' | 'Role' | 'SelfRegistered' | 'Substitute'
export type MeetingResponse = 'Pending' | 'Accepted' | 'Declined' | 'Replaced'
export type MeetingSubstituteStatus = 'None' | 'Pending' | 'Approved' | 'Rejected'
export type MeetingRepeat = 'None' | 'Weekly' | 'Monthly'

export const MEETING_KIND_LABELS: Record<MeetingKind, string> = {
  Invited: 'Họp mời',
  Open: 'Họp mở',
}

export const MEETING_KIND_HELP: Record<MeetingKind, string> = {
  Invited: 'Chỉ người được mời dự họp.',
  Open: 'Ai cũng thấy và tự đăng ký dự họp (có thể giới hạn số chỗ).',
}

export const MEETING_RESPONSE_LABELS: Record<MeetingResponse, string> = {
  Pending: 'Chưa trả lời',
  Accepted: 'Tham dự',
  Declined: 'Vắng',
  Replaced: 'Cử người thay',
}

export const MEETING_RESPONSE_COLORS: Record<MeetingResponse, string> = {
  Pending: 'gold',
  Accepted: 'success',
  Declined: 'default',
  Replaced: 'blue',
}

export const MEETING_ROOM_STATUS_LABELS: Record<MeetingRoomStatus, string> = {
  None: 'Không dùng phòng họp',
  Pending: 'Chờ duyệt phòng',
  Approved: 'Đã duyệt phòng',
  Rejected: 'Không được duyệt phòng',
}

export const MEETING_ROOM_STATUS_COLORS: Record<MeetingRoomStatus, string> = {
  None: 'default',
  Pending: 'gold',
  Approved: 'success',
  Rejected: 'error',
}

export const MEETING_SOURCE_LABELS: Record<MeetingInviteSource, string> = {
  Lead: 'Chủ trì, thư ký',
  Individual: 'Mời từng người',
  Department: 'Mời cả khoa/phòng',
  Group: 'Mời theo nhóm',
  Role: 'Mời theo vai trò',
  SelfRegistered: 'Tự đăng ký',
  Substitute: 'Dự thay',
}

export const MEETING_SUBSTITUTE_LABELS: Record<Exclude<MeetingSubstituteStatus, 'None'>, string> = {
  Pending: 'Chờ duyệt người thay',
  Approved: 'Đã đồng ý người thay',
  Rejected: 'Không đồng ý người thay',
}

export const MEETING_REPEAT_LABELS: Record<MeetingRepeat, string> = {
  None: 'Không lặp lại',
  Weekly: 'Hằng tuần',
  Monthly: 'Hằng tháng',
}

/** Giới hạn của máy chủ (Meeting, MeetingRoom, MeetingGroup, MeetingSchedule). */
export const MEETING_LIMITS = {
  title: 200,
  content: 4000,
  location: 200,
  note: 500,
  capacity: 5000,
  maxHours: 12,
  repeatInterval: 4,
  repeatDays: 366,
  roomName: 100,
  roomLocation: 200,
  roomEquipment: 500,
  roomCapacity: 2000,
  groupName: 100,
  groupMembers: 500,
} as const

export interface MeetingMyRole {
  organizer: boolean
  chair: boolean
  secretary: boolean
  invited: boolean
  response: MeetingResponse | null
  substituteStatus: MeetingSubstituteStatus | null
  substituteName: string | null
  selfRegistered: boolean
}

export interface MeetingListItem {
  id: string
  /** Họp kín với người không có tên trong cuộc họp: "Họp kín" (`hidden`). */
  title: string
  hidden: boolean
  kind: MeetingKind
  isConfidential: boolean
  startsAtUtc: string
  endsAtUtc: string
  roomId: string | null
  roomName: string | null
  location: string | null
  roomStatus: MeetingRoomStatus
  status: MeetingStatus
  ended: boolean
  organizerName: string
  departmentId: string | null
  departmentName: string | null
  chairName: string
  secretaryName: string
  seriesId: string | null
  seriesRule: string | null
  attendingCount: number
  inviteeCount: number
  capacity: number | null
  me: MeetingMyRole
  /** Cuộc họp đổi giờ, phòng, địa điểm hoặc bị hủy sau lần xem trước của người có tên trong cuộc họp. */
  changed: boolean
  /** Đề nghị cử người thay chờ người xem (chủ trì, thư ký) duyệt. */
  pendingSubstitutes: number
}

export interface MeetingInvitee {
  id: string
  userId: string
  fullName: string
  departmentId: string | null
  departmentName: string | null
  source: MeetingInviteSource
  sourceName: string | null
  isChair: boolean
  isSecretary: boolean
  response: MeetingResponse
  responseNote: string | null
  respondedAtUtc: string | null
  substituteStatus: MeetingSubstituteStatus
  substituteUserId: string | null
  substituteName: string | null
  substituteDecidedByName: string | null
  substituteDecisionNote: string | null
  substituteForInviteeId: string | null
}

/** Thao tác người xem làm được (máy chủ quyết định). */
export interface MeetingActions {
  edit: boolean
  cancel: boolean
  invite: boolean
  respond: boolean
  register: boolean
  unregister: boolean
  decideSubstitutes: boolean
  decideRoom: boolean
  revokeRoom: boolean
}

export interface Meeting {
  summary: MeetingListItem
  content: string | null
  organizerUserId: string
  chairUserId: string
  secretaryUserId: string
  cancelReason: string | null
  cancelledByName: string | null
  cancelledAtUtc: string | null
  roomDecidedByName: string | null
  roomDecisionNote: string | null
  roomDecidedAtUtc: string | null
  /** Buổi thứ mấy / tổng số buổi của cuộc họp định kỳ. */
  seriesIndex: number | null
  seriesTotal: number | null
  invitees: MeetingInvitee[]
  actions: MeetingActions
}

export interface MeetingPerson {
  userId: string
  fullName: string
  userName: string
  title: string | null
  departmentId: string | null
  departmentName: string | null
}

export interface MeetingRole {
  id: string
  name: string
  memberCount: number
}

export interface MeetingRoom {
  id: string
  name: string
  location: string | null
  capacity: number | null
  equipment: string | null
  note: string | null
  isActive: boolean
}

export interface MeetingGroup {
  id: string
  name: string
  note: string | null
  isActive: boolean
  members: MeetingPerson[]
}

export interface MeetingRoomBooking {
  meetingId: string
  roomId: string
  startsAtUtc: string
  endsAtUtc: string
  title: string
  hidden: boolean
  departmentName: string | null
  organizerName: string | null
  roomStatus: MeetingRoomStatus
  mine: boolean
}

export interface MeetingRoomSchedule {
  rooms: MeetingRoom[]
  bookings: MeetingRoomBooking[]
}

export interface MeetingRoomRequest {
  meeting: MeetingListItem
  /** Số buổi đang chờ duyệt của cùng cuộc họp định kỳ (gồm buổi này). */
  seriesPending: number
}

export interface MeetingCounts {
  pendingInvitations: number
  today: number
  changed: number
  substitutesToDecide: number
  roomsRejected: number
  roomRequests: number
}

export interface MeetingInviteeSelection {
  userIds: string[]
  departmentIds: string[]
  groupIds: string[]
  roleIds: string[]
}

export interface MeetingDetailsInput {
  title: string
  content: string | null
  kind: MeetingKind
  isConfidential: boolean
  capacity: number | null
  /** Thời gian ISO (UTC). */
  startsAt: string
  endsAt: string
  roomId: string | null
  location: string | null
  chairUserId: string
  secretaryUserId: string
}

export interface CreateMeetingInput extends MeetingDetailsInput {
  departmentId: string | null
  repeat: MeetingRepeat
  repeatInterval: number
  /** Ngày cuối cùng lặp lại (yyyy-MM-dd). */
  repeatUntil: string | null
  invitees: MeetingInviteeSelection
}

export interface MeetingRoomInput {
  name: string
  location: string | null
  capacity: number | null
  equipment: string | null
  note: string | null
  isActive: boolean
}

export interface MeetingGroupInput {
  name: string
  note: string | null
  memberIds: string[]
  isActive: boolean
}

const base = '/api/v1/meetings'

function params(values: Record<string, string | boolean | undefined>): string {
  const search = new URLSearchParams()
  for (const [key, value] of Object.entries(values)) {
    if (value !== undefined && value !== '' && value !== false) search.set(key, String(value))
  }
  const text = search.toString()
  return text ? `?${text}` : ''
}

export const meetingsApi = {
  rooms: (includeInactive: boolean, signal?: AbortSignal) =>
    apiRequest<MeetingRoom[]>(`${base}/rooms${params({ includeInactive })}`, { signal }),
  createRoom: (input: MeetingRoomInput) => apiRequest<MeetingRoom>(`${base}/rooms`, { method: 'POST', body: input }),
  updateRoom: (id: string, input: MeetingRoomInput) => apiRequest<MeetingRoom>(`${base}/rooms/${id}`, { method: 'PUT', body: input }),
  schedule: (from: string, to: string, signal?: AbortSignal) =>
    apiRequest<MeetingRoomSchedule>(`${base}/rooms/schedule${params({ from, to })}`, { signal }),
  groups: (includeInactive: boolean, signal?: AbortSignal) =>
    apiRequest<MeetingGroup[]>(`${base}/groups${params({ includeInactive })}`, { signal }),
  createGroup: (input: MeetingGroupInput) => apiRequest<MeetingGroup>(`${base}/groups`, { method: 'POST', body: input }),
  updateGroup: (id: string, input: MeetingGroupInput) => apiRequest<MeetingGroup>(`${base}/groups/${id}`, { method: 'PUT', body: input }),
  people: (search: string, signal?: AbortSignal) => apiRequest<MeetingPerson[]>(`${base}/people${params({ search })}`, { signal }),
  roles: (signal?: AbortSignal) => apiRequest<MeetingRole[]>(`${base}/roles`, { signal }),
  mine: (from: string, to: string, signal?: AbortSignal) => apiRequest<MeetingListItem[]>(`${base}/mine${params({ from, to })}`, { signal }),
  open: (signal?: AbortSignal) => apiRequest<MeetingListItem[]>(`${base}/open`, { signal }),
  counts: (signal?: AbortSignal) => apiRequest<MeetingCounts>(`${base}/counts`, { signal }),
  roomRequests: (signal?: AbortSignal) => apiRequest<MeetingRoomRequest[]>(`${base}/room-requests`, { signal }),
  get: (id: string, signal?: AbortSignal) => apiRequest<Meeting>(`${base}/${id}`, { signal }),
  create: (input: CreateMeetingInput) => apiRequest<Meeting>(base, { method: 'POST', body: input }),
  update: (id: string, input: MeetingDetailsInput) => apiRequest<Meeting>(`${base}/${id}`, { method: 'PUT', body: input }),
  cancel: (id: string, reason: string) => apiRequest<Meeting>(`${base}/${id}/cancel`, { method: 'POST', body: { reason } }),
  cancelSeries: (seriesId: string, fromMeetingId: string, reason: string) =>
    apiRequest<Meeting>(`${base}/series/${seriesId}/cancel`, { method: 'POST', body: { fromMeetingId, reason } }),
  invite: (id: string, selection: MeetingInviteeSelection) =>
    apiRequest<Meeting>(`${base}/${id}/invitees`, { method: 'POST', body: selection }),
  removeInvitee: (id: string, inviteeId: string) => apiRequest<Meeting>(`${base}/${id}/invitees/${inviteeId}`, { method: 'DELETE' }),
  answer: (id: string, response: 'Accepted' | 'Declined', note: string | null) =>
    apiRequest<Meeting>(`${base}/${id}/answer`, { method: 'POST', body: { response, note } }),
  substitute: (id: string, substituteUserId: string, note: string | null) =>
    apiRequest<Meeting>(`${base}/${id}/substitute`, { method: 'POST', body: { substituteUserId, note } }),
  decideSubstitute: (id: string, inviteeId: string, approve: boolean, note: string | null) =>
    apiRequest<Meeting>(`${base}/${id}/invitees/${inviteeId}/substitute-decision`, { method: 'POST', body: { approve, note } }),
  register: (id: string) => apiRequest<Meeting>(`${base}/${id}/registration`, { method: 'POST' }),
  unregister: (id: string) => apiRequest<Meeting>(`${base}/${id}/registration`, { method: 'DELETE' }),
  seen: (id: string) => apiRequest<void>(`${base}/${id}/seen`, { method: 'POST' }),
  decideRoom: (id: string, approve: boolean, note: string | null) =>
    apiRequest<Meeting>(`${base}/${id}/room-decision`, { method: 'POST', body: { approve, note } }),
  decideSeriesRoom: (seriesId: string, approve: boolean, note: string | null) =>
    apiRequest<{ count: number }>(`${base}/series/${seriesId}/room-decision`, { method: 'POST', body: { approve, note } }),
  revokeRoom: (id: string, reason: string) => apiRequest<Meeting>(`${base}/${id}/room-revoke`, { method: 'POST', body: { reason } }),
}

export const meetingKeys = {
  all: ['meetings'] as const,
  rooms: (includeInactive: boolean) => ['meetings', 'rooms', includeInactive] as const,
  schedule: (from: string, to: string) => ['meetings', 'schedule', from, to] as const,
  groups: (includeInactive: boolean) => ['meetings', 'groups', includeInactive] as const,
  people: (search: string) => ['meetings', 'people', search] as const,
  roles: ['meetings', 'roles'] as const,
  mine: (from: string, to: string) => ['meetings', 'mine', from, to] as const,
  open: ['meetings', 'open'] as const,
  counts: ['meetings', 'counts'] as const,
  roomRequests: ['meetings', 'room-requests'] as const,
  detail: (id: string) => ['meetings', 'detail', id] as const,
}

/** Số việc cần chú ý: cập nhật mỗi phút để số trên menu và dải nhắc ở trang Tổng quan theo kịp lời mời mới. */
export const MEETING_COUNTS_REFRESH_MS = 60_000

export function useMeetingCounts(enabled: boolean) {
  return useQuery({
    queryKey: meetingKeys.counts,
    queryFn: ({ signal }) => meetingsApi.counts(signal),
    enabled,
    refetchInterval: MEETING_COUNTS_REFRESH_MS,
  })
}

export function useMeetingRooms(includeInactive = false, enabled = true) {
  return useQuery({ queryKey: meetingKeys.rooms(includeInactive), queryFn: ({ signal }) => meetingsApi.rooms(includeInactive, signal), enabled })
}

export function useMeetingGroups(includeInactive = false, enabled = true) {
  return useQuery({ queryKey: meetingKeys.groups(includeInactive), queryFn: ({ signal }) => meetingsApi.groups(includeInactive, signal), enabled })
}

export function useMeetingRoles(enabled = true) {
  return useQuery({ queryKey: meetingKeys.roles, queryFn: ({ signal }) => meetingsApi.roles(signal), enabled })
}

export function useMeetingPeople(search: string, enabled = true) {
  return useQuery({
    queryKey: meetingKeys.people(search),
    queryFn: ({ signal }) => meetingsApi.people(search, signal),
    enabled,
    placeholderData: keepPreviousData,
  })
}

export function useMyMeetings(from: string, to: string) {
  return useQuery({ queryKey: meetingKeys.mine(from, to), queryFn: ({ signal }) => meetingsApi.mine(from, to, signal), placeholderData: keepPreviousData })
}

export function useOpenMeetings(enabled = true) {
  return useQuery({ queryKey: meetingKeys.open, queryFn: ({ signal }) => meetingsApi.open(signal), enabled })
}

export function useRoomSchedule(from: string, to: string) {
  return useQuery({
    queryKey: meetingKeys.schedule(from, to),
    queryFn: ({ signal }) => meetingsApi.schedule(from, to, signal),
    placeholderData: keepPreviousData,
  })
}

export function useRoomRequests(enabled = true) {
  return useQuery({ queryKey: meetingKeys.roomRequests, queryFn: ({ signal }) => meetingsApi.roomRequests(signal), enabled })
}

export function useMeeting(id: string) {
  return useQuery({ queryKey: meetingKeys.detail(id), queryFn: ({ signal }) => meetingsApi.get(id, signal) })
}
