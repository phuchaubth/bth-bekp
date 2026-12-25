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
  updatedAtUtc: string | null
}

const base = '/api/v1/chat'

export const CHAT_TEXT_MAX = 4000
export const CHAT_NAME_MAX = 100
export const CHAT_PAGE = 50

export const chatApi = {
  status: (signal?: AbortSignal) => apiRequest<{ enabled: boolean; unread: number; priority: number; allowReveal: boolean }>(`${base}/status`, { signal }),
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
  send: (id: string, body: { clientId: string; text: string | null; image: string | null; original: string | null; priority: boolean }) =>
    apiRequest<void>(`${base}/conversations/${id}/messages`, { method: 'POST', body }),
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
  updateSettings: (body: { enabled: boolean; retentionDays: number | null; teamsDomain: string | null; allowReveal: boolean }) =>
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
      return next.messages === null && held ? { ...held, readers: next.readers } : next
    },
    placeholderData: (previous) => previous,
    refetchInterval: CHAT_THREAD_MS,
  })
}

/** Hình không đổi theo mã nên giữ trong bộ nhớ, không tải lại. */
export function useChatImage(id: string) {
  return useQuery({ queryKey: chatKeys.image(id), queryFn: ({ signal }) => chatApi.image(id, signal), staleTime: Infinity })
}
