import type { ChatMessage, ChatPerson, ChatThread } from '../../api/chat'

/** Địa chỉ mở Teams với một người; chỉ có email, không có nội dung nào của Chat. */
export const teamsLink = (email: string) => `https://teams.microsoft.com/l/chat/0/0?users=${encodeURIComponent(email)}`

/** Tới tin có số `sequence`; tin đó nằm trong `take` tin mới nhất. */
export interface ChatJump {
  sequence: number
  take: number
}

/** Mã của một lần gửi: gửi lại vì mất mạng thì máy chủ nhận ra, không thành hai tin. */
export function newClientId(): string {
  // crypto.randomUUID chỉ có trên trang HTTPS; getRandomValues có ở mọi nơi.
  const b = crypto.getRandomValues(new Uint8Array(16))
  b[6] = (b[6] & 0x0f) | 0x40
  b[8] = (b[8] & 0x3f) | 0x80
  const hex = [...b].map((x) => x.toString(16).padStart(2, '0')).join('')
  return `${hex.slice(0, 8)}-${hex.slice(8, 12)}-${hex.slice(12, 16)}-${hex.slice(16, 20)}-${hex.slice(20)}`
}

const dayFormat = new Intl.DateTimeFormat('vi-VN', { timeZone: 'Asia/Ho_Chi_Minh', day: '2-digit', month: '2-digit', year: 'numeric' })
const timeFormat = new Intl.DateTimeFormat('vi-VN', { timeZone: 'Asia/Ho_Chi_Minh', hour: '2-digit', minute: '2-digit' })

export const chatTime = (utc: string) => timeFormat.format(new Date(utc))
export function chatDay(utc: string): string {
  const day = dayFormat.format(new Date(utc))
  return day === dayFormat.format(new Date()) ? 'Hôm nay' : day
}
export const chatWhen = (utc: string) => (chatDay(utc) === 'Hôm nay' ? chatTime(utc) : chatDay(utc))

export const describePerson = (p: ChatPerson) => [p.title, p.departmentName].filter(Boolean).join(' · ')

/** Ai đã đọc, ai chưa đọc một tin của nhóm. Người vào nhóm sau tin này thì không tính. */
export function readersOf(thread: ChatThread, message: ChatMessage): { read: string[]; unread: string[] } {
  const counted = thread.readers.filter((r) => r.fromSequence < message.sequence)
  return {
    read: counted.filter((r) => r.lastReadSequence >= message.sequence).map((r) => r.fullName),
    unread: counted.filter((r) => r.lastReadSequence < message.sequence).map((r) => r.fullName),
  }
}
