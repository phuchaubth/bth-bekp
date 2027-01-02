import type { SigningTimeStatus } from './signingTimes'
import { useQuery, useQueryClient } from '@tanstack/react-query'
import { apiBlob, apiRequest } from './http'

/** Chat nội bộ giữa nhân viên (quyết định 145). */
export type ChatKind = 'Direct' | 'Group' | 'Department'

export interface ChatPerson {
  id: string
  fullName: string
  title: string | null
  departmentName: string | null
  /** Có khi email thuộc tên miền Teams của bệnh viện: hiện nút "Mở Teams". */
  teamsEmail: string | null
  canChat: boolean
  /** Có khi người này đang bật Không làm phiền. */
  busyUntilUtc: string | null
}

export interface ChatConversation {
  id: string
  kind: ChatKind
  title: string
  other: ChatPerson | null
  lastText: string | null
  lastActivityAtUtc: string
  unread: number
  /** Có tin ưu tiên chưa đọc. */
  hasPriority: boolean
  canManage: boolean
  /** Mở ra từ một lần gọi nhóm cấp cứu. */
  isEmergency: boolean
}

/** Việc mà tin tự động về phiếu nhận định nhắc làm (quyết định 181, 184). */
export interface ChatExamination {
  patientId: string
  /** Đã có phiếu, hoặc phiếu đã ký. */
  done: boolean
  task?: 'DoctorMissing' | 'NurseMissing' | 'NurseUnsigned'
  /** Phiếu chưa ký. */
  assessmentId?: string | null
}

export interface ChatMessage {
  id: string
  sequence: number
  senderId: string
  senderName: string
  text: string | null
  imageId: string | null
  sentAtUtc: string
  recalled: boolean
  priority: boolean
  forwarded: boolean
  /** Có khi mở được phần che của hình: tới lúc này thì hình gốc bị xóa. */
  revealUntilUtc: string | null
  /** Phần mềm tự chuyển vì người nhận trước chưa đọc. */
  escalated: boolean
  /** Có khi tin này trả lời một tin khác (quyết định 154). `sequence` là null: tin gốc không còn, hoặc gửi trước khi mình vào nhóm. */
  replyTo?: { sequence: number | null; senderName: string | null; text: string } | null
  /** Có khi phần mềm tự gửi tin này cho một kết quả nguy cấp (quyết định 156). */
  critical?: ChatCritical | null
  /** Có khi phần mềm tự nhắc bác sĩ lập phiếu nhận định (quyết định 181). `done`: lượt đó đã có phiếu bác sĩ. */
  examination?: ChatExamination | null
  /** Có khi phần mềm tự nhắn người duyệt thời gian ký (quyết định 182): đề xuất đang ở bước nào. */
  signingTime?: SigningTimeStatus | null
}

export interface ChatCritical {
  resultId: string
  state: 'Waiting' | 'Received' | 'Returned' | 'Cancelled'
  /** Người đã nhận, trả lại hoặc hủy. */
  by: string | null
  atUtc: string | null
}

/** Một tin tìm thấy: chữ tìm nằm ở vị trí `matchAt` của `text`. */
export interface ChatFound {
  id: string
  sequence: number
  senderName: string
  sentAtUtc: string
  text: string
  matchAt: number
  /** Cần tải mấy tin mới nhất thì tới tin này; `null`: quá xa, không tải tới được. */
  openTake: number | null
}

export interface ChatSearch {
  items: ChatFound[]
  hasMore: boolean
  /** Sai khi cuộc trò chuyện quá dài, chưa tìm tới các tin cũ nhất. */
  complete: boolean
}

/** Tin ưu tiên của mình đã tự chuyển tới đâu (quyết định 152): bước 1 người trực còn lại, bước 2 Trưởng khoa, hết bước. */
export interface ChatEscalation {
  messageId: string
  step: number
  people: { fullName: string; step: number; read: boolean }[]
}

export interface ChatDutyGroup {
  title: string
  isHospital: boolean
  people: { person: ChatPerson; untilUtc: string }[]
}

export interface ChatEmergencyTeam {
  id: string
  name: string
  memberCount: number
}

export interface ChatEmergencyTeamDetail {
  id: string
  name: string
  members: ChatPerson[]
}

export interface ChatStatus {
  enabled: boolean
  unread: number
  priority: number
  allowReveal: boolean
  /** 0: không tự chuyển tin ưu tiên. */
  escalateMinutes: number
}

export interface ChatReader {
  userId: string
  fullName: string
  lastReadSequence: number
  /** Vào nhóm sau tin số này. */
  fromSequence: number
}

export interface ChatPreference {
  busyUntilUtc: string | null
  quickReplies: string[]
}

export interface ChatThread {
  version: number
  /** `null`: không có gì mới so với phiên bản đã gửi lên. */
  messages: ChatMessage[] | null
  hasMore: boolean
  readers: ChatReader[]
  escalations: ChatEscalation[]
}

export interface ChatMember {
  person: ChatPerson
  isAdmin: boolean
}

export interface ChatSettings {
  enabled: boolean
  retentionDays: number
  teamsDomain: string | null
  /** Cho người gửi chọn "Che, cho mở xem". */
  allowReveal: boolean
  /** Giờ bắt đầu ca trực ngày, đêm: "07:00". */
  dayShiftStart: string
  nightShiftStart: string
  /** Tin ưu tiên chưa đọc sau mấy phút thì tự chuyển; 0 là không chuyển. */
  escalateMinutes: number
  /** Tự báo kết quả nguy cấp vào nhóm khoa nhận, rồi chuyển dần khi khoa chưa nhận (quyết định 156). */
  criticalEnabled: boolean
  criticalMinutes: number
  officeStart: string
  officeEnd: string
  /** Tên lịch trực toàn viện của trực lãnh đạo. */
  leaderRoster: string
  updatedAtUtc: string | null
}

const base = '/api/v1/chat'

export const CHAT_TEXT_MAX = 4000
export const CHAT_NAME_MAX = 100
export const CHAT_PAGE = 50
/** Máy chủ trả về tối đa ngần này tin mới nhất của một cuộc trò chuyện. */
export const CHAT_MAX_TAKE = 1000
export const CHAT_SEARCH_MIN = 2
export const CHAT_SEARCH_MAX = 100
export const TEAM_NAME_MAX = 60
export const EMERGENCY_PLACE_MAX = 200

export const chatApi = {
  status: (signal?: AbortSignal) => apiRequest<ChatStatus>(`${base}/status`, { signal }),
  people: (search: string, signal?: AbortSignal) => apiRequest<ChatPerson[]>(`${base}/people?search=${encodeURIComponent(search)}`, { signal }),
  conversations: (signal?: AbortSignal) => apiRequest<ChatConversation[]>(`${base}/conversations`, { signal }),
  openDirect: (userId: string) => apiRequest<{ id: string }>(`${base}/direct/${userId}`, { method: 'POST' }),
  createGroup: (body: { name: string; memberIds: string[] }) => apiRequest<{ id: string }>(`${base}/groups`, { method: 'POST', body }),
  rename: (id: string, name: string) => apiRequest<void>(`${base}/groups/${id}`, { method: 'PUT', body: { name } }),
  addMembers: (id: string, memberIds: string[]) => apiRequest<void>(`${base}/groups/${id}/members`, { method: 'POST', body: { memberIds } }),
  removeMember: (id: string, userId: string) => apiRequest<void>(`${base}/groups/${id}/members/${userId}`, { method: 'DELETE' }),
  members: (id: string, signal?: AbortSignal) => apiRequest<ChatMember[]>(`${base}/conversations/${id}/members`, { signal }),
  thread: (id: string, take: number, version: number | undefined, signal?: AbortSignal) =>
    apiRequest<ChatThread>(`${base}/conversations/${id}/messages?take=${take}${version === undefined ? '' : `&version=${version}`}`, { signal }),
  send: (id: string, body: { clientId: string; text: string | null; image: string | null; original: string | null; priority: boolean; replyToId: string | null }) =>
    apiRequest<void>(`${base}/conversations/${id}/messages`, { method: 'POST', body }),
  search: (id: string, text: string) => apiRequest<ChatSearch>(`${base}/conversations/${id}/search`, { method: 'POST', body: { text } }),
  forward: (id: string, messageId: string, body: { clientId: string; targetId: string }) =>
    apiRequest<void>(`${base}/conversations/${id}/messages/${messageId}/forward`, { method: 'POST', body }),
  preference: (signal?: AbortSignal) => apiRequest<ChatPreference>(`${base}/preferences`, { signal }),
  setBusy: (hours: number | null) => apiRequest<ChatPreference>(`${base}/preferences/busy`, { method: 'PUT', body: { hours } }),
  setQuickReplies: (replies: string[] | null) =>
    apiRequest<ChatPreference>(`${base}/preferences/quick-replies`, { method: 'PUT', body: { replies } }),
  markRead: (id: string, sequence: number) => apiRequest<void>(`${base}/conversations/${id}/read`, { method: 'POST', body: { sequence } }),
  recall: (id: string, messageId: string) => apiRequest<void>(`${base}/conversations/${id}/messages/${messageId}/recall`, { method: 'POST' }),
  /** Mở phần che của hình bằng mật khẩu của chính mình. */
  reveal: (id: string, messageId: string, password: string) =>
    apiRequest<{ image: string }>(`${base}/conversations/${id}/messages/${messageId}/reveal`, { method: 'POST', body: { password } }),
  reveals: (id: string, messageId: string, signal?: AbortSignal) =>
    apiRequest<{ fullName: string; count: number; lastAtUtc: string }[]>(`${base}/conversations/${id}/messages/${messageId}/reveals`, { signal }),
  image: (id: string, signal?: AbortSignal) => apiBlob(`${base}/images/${id}`, signal),
  settings: (signal?: AbortSignal) => apiRequest<ChatSettings>('/api/v1/settings/chat', { signal }),
  onDuty: (signal?: AbortSignal) => apiRequest<ChatDutyGroup[]>(`${base}/on-duty`, { signal }),
  emergencyTeams: (signal?: AbortSignal) => apiRequest<ChatEmergencyTeam[]>(`${base}/emergency-teams`, { signal }),
  callEmergency: (teamId: string, body: { clientId: string; place: string }) =>
    apiRequest<{ id: string }>(`${base}/emergency-teams/${teamId}/call`, { method: 'POST', body }),
  manageTeams: (signal?: AbortSignal) => apiRequest<ChatEmergencyTeamDetail[]>(`${base}/emergency-teams/manage`, { signal }),
  saveTeam: (id: string | null, body: { name: string; memberIds: string[] }) =>
    apiRequest<{ id: string }>(`${base}/emergency-teams${id ? `/${id}` : ''}`, { method: id ? 'PUT' : 'POST', body }),
  deleteTeam: (id: string) => apiRequest<void>(`${base}/emergency-teams/${id}`, { method: 'DELETE' }),
  updateSettings: (body: Omit<ChatSettings, 'updatedAtUtc' | 'retentionDays' | 'escalateMinutes' | 'criticalMinutes'> & { retentionDays: number | null; escalateMinutes: number | null; criticalMinutes: number | null }) =>
    apiRequest<ChatSettings>('/api/v1/settings/chat', { method: 'PUT', body }),
}

export const chatKeys = {
  all: ['chat'] as const,
  status: ['chat', 'status'] as const,
  conversations: ['chat', 'conversations'] as const,
  people: (search: string) => ['chat', 'people', search] as const,
  thread: (id: string) => ['chat', 'thread', id] as const,
  threadPage: (id: string, take: number) => ['chat', 'thread', id, take] as const,
  members: (id: string) => ['chat', 'members', id] as const,
  preference: ['chat', 'preference'] as const,
  onDuty: ['chat', 'on-duty'] as const,
  teams: ['chat', 'teams'] as const,
  manageTeams: ['chat', 'teams', 'manage'] as const,
  reveals: (messageId: string) => ['chat', 'reveals', messageId] as const,
  image: (id: string) => ['chat-image', id] as const,
  settings: ['settings', 'chat'] as const,
}

/** Bao lâu hỏi máy chủ một lần: số chưa đọc trên mọi trang, danh sách khi mở Chat, tin khi mở cuộc trò chuyện. Trang ẩn thì ngừng hỏi. */
export const CHAT_STATUS_MS = 15_000
export const CHAT_LIST_MS = 5_000
export const CHAT_THREAD_MS = 3_000

export function useChatStatus(allowed: boolean) {
  return useQuery({
    queryKey: chatKeys.status,
    queryFn: ({ signal }) => chatApi.status(signal),
    enabled: allowed,
    // Đang tắt thì thỉnh thoảng mới hỏi lại, để khi quản trị bật thì nút tự hiện.
    refetchInterval: (query) => (query.state.data?.enabled === false ? 5 * 60_000 : CHAT_STATUS_MS),
  })
}

export function useChatConversations() {
  return useQuery({ queryKey: chatKeys.conversations, queryFn: ({ signal }) => chatApi.conversations(signal), refetchInterval: CHAT_LIST_MS })
}

export function useChatPeople(search: string) {
  return useQuery({ queryKey: chatKeys.people(search), queryFn: ({ signal }) => chatApi.people(search, signal), placeholderData: (previous) => previous })
}

export function useChatOnDuty() {
  return useQuery({ queryKey: chatKeys.onDuty, queryFn: ({ signal }) => chatApi.onDuty(signal), refetchInterval: 60_000 })
}

export function useChatTeams() {
  return useQuery({ queryKey: chatKeys.teams, queryFn: ({ signal }) => chatApi.emergencyTeams(signal) })
}

export function useChatMembers(id: string) {
  return useQuery({ queryKey: chatKeys.members(id), queryFn: ({ signal }) => chatApi.members(id, signal) })
}

export function useChatPreference() {
  return useQuery({ queryKey: chatKeys.preference, queryFn: ({ signal }) => chatApi.preference(signal), staleTime: 60_000 })
}

/** Tin của cuộc trò chuyện đang mở. Gửi phiên bản đang giữ để máy chủ chỉ trả lại tin khi có thay đổi. */
export function useChatThread(id: string, take: number) {
  const queryClient = useQueryClient()
  return useQuery({
    queryKey: chatKeys.threadPage(id, take),
    queryFn: async ({ signal }) => {
      const held = queryClient.getQueryData<ChatThread>(chatKeys.threadPage(id, take))
      const next = await chatApi.thread(id, take, held?.version, signal)
      return next.messages === null && held ? { ...held, readers: next.readers, escalations: next.escalations } : next
    },
    placeholderData: (previous) => previous,
    refetchInterval: CHAT_THREAD_MS,
  })
}

/** Hình không đổi theo mã nên giữ trong bộ nhớ, không tải lại. */
export function useChatImage(id: string) {
  return useQuery({ queryKey: chatKeys.image(id), queryFn: ({ signal }) => chatApi.image(id, signal), staleTime: Infinity })
}
