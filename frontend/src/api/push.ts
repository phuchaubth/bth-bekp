import { showAppBadge } from '../utils/appBadge'
import { useQuery } from '@tanstack/react-query'
import { apiRequest } from './http'

/**
 * Thông báo đẩy về điện thoại (quyết định 98): mỗi người tự bật trên điện thoại, máy tính của mình và chọn loại muốn nhận; kết quả
 * nguy cấp luôn nhận. Trình duyệt đăng ký với dịch vụ thông báo của Google, Apple…; máy chủ gửi nội dung đã mã hóa (không có tên, mã
 * người bệnh). Service worker /sw.js chỉ nhận thông báo, không lưu dữ liệu.
 */
export type PushTopic = 'critical' | 'meetings' | 'personnel' | 'work' | 'chat'

export const PUSH_TOPICS: { value: PushTopic; label: string; hint: string }[] = [
  { value: 'critical', label: 'Kết quả nguy cấp', hint: 'Khoa có kết quả mới, kết quả bị trả lại. Luôn nhận.' },
  { value: 'meetings', label: 'Phòng họp', hint: 'Lời mời, đổi giờ, hủy họp, duyệt phòng, biên bản.' },
  { value: 'personnel', label: 'Nghỉ phép, làm thêm giờ, đổi trực', hint: 'Đơn chờ duyệt và kết quả duyệt.' },
  { value: 'work', label: 'Trình ký văn bản, việc sau họp', hint: 'Hồ sơ chờ ký, bị trả lại, đã ban hành; việc mới giao; phiếu chưa lên HIS (người phụ trách).' },
  { value: 'chat', label: 'Trao đổi nội bộ', hint: 'Có tin nhắn mới. Không ghi người gửi, nội dung.' },
]

export interface PushDevice {
  endpoint: string
  deviceName: string
  topics: PushTopic[]
  updatedAtUtc: string
}

export interface PushStatus {
  enabled: boolean
  publicKey: string | null
  devices: PushDevice[]
}

export type PushTestStatus = 'sent' | 'gone' | 'failed'

export const pushKeys = { status: ['push', 'status'] as const }

export const pushApi = {
  status: (signal?: AbortSignal) => apiRequest<PushStatus>('/api/v1/push', { signal }),
  subscribe: (body: { endpoint: string; p256dh: string; auth: string; deviceName: string; topics: PushTopic[] }) =>
    apiRequest<PushDevice>('/api/v1/push/subscriptions', { method: 'POST', body }),
  topics: (endpoint: string, topics: PushTopic[]) =>
    apiRequest<PushDevice>('/api/v1/push/subscriptions/topics', { method: 'PUT', body: { endpoint, topics } }),
  remove: (endpoint: string) => apiRequest<void>('/api/v1/push/subscriptions/remove', { method: 'POST', body: { endpoint } }),
  test: (endpoint: string) =>
    apiRequest<{ status: PushTestStatus }>('/api/v1/push/subscriptions/test', { method: 'POST', body: { endpoint } }),
}

export function usePushStatus() {
  return useQuery({ queryKey: pushKeys.status, queryFn: ({ signal }) => pushApi.status(signal) })
}

// ---- Trình duyệt ----

export const SERVICE_WORKER_URL = '/sw.js'

/** Trình duyệt nhận được thông báo đẩy (có service worker, PushManager, Notification). */
export function pushSupported(): boolean {
  return typeof window !== 'undefined' && 'serviceWorker' in navigator && 'PushManager' in window && 'Notification' in window
}

/** iPhone, iPad: chỉ nhận thông báo khi mở phần mềm từ biểu tượng trên màn hình chính (iOS 16.4 trở lên). */
export function isIos(userAgent = navigator.userAgent, touchPoints = navigator.maxTouchPoints): boolean {
  return /iPhone|iPad|iPod/.test(userAgent) || (/Macintosh/.test(userAgent) && touchPoints > 1)
}

/** Đang chạy như ứng dụng đã cài lên màn hình chính. */
export function isStandalone(): boolean {
  const iosStandalone = (navigator as Navigator & { standalone?: boolean }).standalone === true
  return iosStandalone || (typeof window.matchMedia === 'function' && window.matchMedia('(display-mode: standalone)').matches)
}

/** Tên máy gợi ý theo trình duyệt, ví dụ "iPhone · Safari", "Android · Chrome". Không đọc thông tin nào khác của máy. */
export function deviceName(userAgent = navigator.userAgent, touchPoints = navigator.maxTouchPoints): string {
  const system = /iPhone/.test(userAgent)
    ? 'iPhone'
    : /iPad/.test(userAgent) || (/Macintosh/.test(userAgent) && touchPoints > 1)
      ? 'iPad'
      : /Android/.test(userAgent)
        ? 'Android'
        : /Windows/.test(userAgent)
          ? 'Windows'
          : /Macintosh/.test(userAgent)
            ? 'Mac'
            : /Linux/.test(userAgent)
              ? 'Linux'
              : 'Máy khác'
  const browser = /Edg\//.test(userAgent)
    ? 'Edge'
    : /SamsungBrowser/.test(userAgent)
      ? 'Samsung Internet'
      : /Firefox|FxiOS/.test(userAgent)
        ? 'Firefox'
        : /CriOS|Chrome/.test(userAgent)
          ? 'Chrome'
          : /Safari/.test(userAgent)
            ? 'Safari'
            : 'Trình duyệt'
  return `${system} · ${browser}`
}

/** Khóa VAPID Base64url sang byte cho PushManager.subscribe. */
export function base64UrlToBytes(value: string): Uint8Array<ArrayBuffer> {
  const base64 = value.replace(/-/g, '+').replace(/_/g, '/')
  const padded = base64 + '='.repeat((4 - (base64.length % 4)) % 4)
  const binary = atob(padded)
  const bytes = new Uint8Array(new ArrayBuffer(binary.length))
  for (let i = 0; i < binary.length; i++) bytes[i] = binary.charCodeAt(i)
  return bytes
}

function bytesToBase64Url(buffer: ArrayBuffer | null): string {
  if (!buffer) return ''
  let binary = ''
  for (const byte of new Uint8Array(buffer)) binary += String.fromCharCode(byte)
  return btoa(binary).replace(/\+/g, '-').replace(/\//g, '_').replace(/=+$/, '')
}

/** Đăng ký nhận thông báo của trình duyệt này (nếu đã bật), không tự đăng ký service worker. */
export async function currentSubscription(): Promise<PushSubscription | null> {
  if (!pushSupported()) return null
  const registration = await navigator.serviceWorker.getRegistration(SERVICE_WORKER_URL)
  return (await registration?.pushManager.getSubscription()) ?? null
}

export type EnableResult = { ok: true; device: PushDevice } | { ok: false; reason: 'unsupported' | 'denied' | 'dismissed' }

/** Bật thông báo trên trình duyệt này: xin phép, đăng ký service worker, đăng ký với dịch vụ thông báo, gửi về máy chủ. */
export async function enablePush(publicKey: string, topics: PushTopic[]): Promise<EnableResult> {
  if (!pushSupported()) return { ok: false, reason: 'unsupported' }
  const permission = await Notification.requestPermission()
  if (permission !== 'granted') return { ok: false, reason: permission === 'denied' ? 'denied' : 'dismissed' }
  const registration = await navigator.serviceWorker.register(SERVICE_WORKER_URL, { scope: '/' })
  await navigator.serviceWorker.ready
  const key = base64UrlToBytes(publicKey)
  let subscription = await registration.pushManager.getSubscription()
  // Máy chủ đổi khóa VAPID: đăng ký cũ không nhận được nữa, đăng ký lại.
  const oldKey = subscription?.options.applicationServerKey
  if (subscription && oldKey && bytesToBase64Url(oldKey) !== bytesToBase64Url(key.buffer)) {
    await subscription.unsubscribe()
    subscription = null
  }
  subscription ??= await registration.pushManager.subscribe({ userVisibleOnly: true, applicationServerKey: key })
  const device = await pushApi.subscribe({
    endpoint: subscription.endpoint,
    p256dh: bytesToBase64Url(subscription.getKey('p256dh')),
    auth: bytesToBase64Url(subscription.getKey('auth')),
    deviceName: deviceName(),
    topics,
  })
  return { ok: true, device }
}

/** Tắt thông báo trên trình duyệt này: báo máy chủ xóa địa chỉ nhận rồi hủy đăng ký với dịch vụ thông báo. */
export async function disablePush(): Promise<void> {
  const subscription = await currentSubscription()
  if (!subscription) return
  try {
    await pushApi.remove(subscription.endpoint)
  } finally {
    await subscription.unsubscribe()
  }
}

/** Khi đăng xuất: không để điện thoại tiếp tục nhận thông báo của tài khoản vừa đăng xuất. Không bao giờ ném lỗi. */
export async function forgetPushOnLogout(): Promise<void> {
  showAppBadge(0)
  try {
    await disablePush()
  } catch {
    // Mất mạng, phiên đã hết hạn: vẫn hủy đăng ký ở trình duyệt (disablePush luôn gọi unsubscribe).
  }
}
