/*
 * Service worker chỉ để nhận thông báo đẩy (quyết định 98). Không chặn yêu cầu mạng, không dùng bộ nhớ đệm: điện thoại không lưu
 * dữ liệu của phần mềm, cài gói mới là dùng giao diện mới ngay. Nội dung thông báo không có tên, mã người bệnh.
 * Thông báo kêu chuông và rung theo cài đặt âm thanh của điện thoại; kết quả nguy cấp rung dài, nằm lại trên màn hình đến khi bấm.
 */
'use strict'

const URGENT_VIBRATE = [600, 250, 600, 250, 600, 250, 600]
const NORMAL_VIBRATE = [300, 150, 300]

self.addEventListener('install', () => self.skipWaiting())
self.addEventListener('activate', (event) => event.waitUntil(self.clients.claim()))

/** Chỉ mở trang của chính phần mềm (đường dẫn bắt đầu bằng một dấu "/"). */
function safePath(url) {
  return typeof url === 'string' && url.startsWith('/') && !url.startsWith('//') && !url.includes('\\') ? url : '/'
}

function text(value, max) {
  return typeof value === 'string' ? value.slice(0, max) : ''
}

/** Số trên biểu tượng phần mềm (quyết định 150), 0 thì xóa số; máy không hỗ trợ thì bỏ qua. */
async function showBadge(count) {
  const nav = self.navigator
  if (!Number.isInteger(count) || count < 0 || !nav || !nav.setAppBadge) return
  try {
    await nav.setAppBadge(count)
  } catch {
    // Chưa cho phép: chỉ là không có số.
  }
}

/**
 * Tin Trao đổi nội bộ: hiện như thông báo mới rồi đóng thông báo cũ cùng loại. Không dựa vào tag vì iPhone không hỗ trợ renotify, thông
 * báo thay thế có thể không kêu.
 */
async function showChat(title, options) {
  const group = options.tag
  const old = (await self.registration.getNotifications()).filter((n) => n.data && n.data.group === group)
  await self.registration.showNotification(title, { ...options, tag: undefined, renotify: false, data: { ...options.data, group } })
  old.forEach((n) => n.close())
}

self.addEventListener('push', (event) => {
  let data = {}
  try {
    data = event.data ? event.data.json() : {}
  } catch {
    data = {}
  }
  const urgent = data.urgent === true
  const title = text(data.title, 100) || 'Thông báo mới'
  const options = {
    body: text(data.body, 300),
    tag: text(data.tag, 64) || undefined,
    // Thông báo cùng loại (cùng tag) thay thế thông báo cũ nhưng vẫn kêu chuông, rung lại.
    renotify: Boolean(data.tag),
    silent: false,
    requireInteraction: urgent,
    vibrate: urgent ? URGENT_VIBRATE : NORMAL_VIBRATE,
    icon: '/icon-192.png',
    badge: '/icon-192.png',
    timestamp: Date.now(),
    data: { url: safePath(data.url) },
  }
  event.waitUntil(
    Promise.all([
      data.topic === 'chat' && options.tag ? showChat(title, options) : self.registration.showNotification(title, options),
      showBadge(data.badge),
      // Phần mềm đang mở: báo cho trang để phát chuông trong phần mềm và tải lại số liệu.
      self.clients.matchAll({ type: 'window', includeUncontrolled: true }).then((windows) =>
        windows.forEach((client) => client.postMessage({ type: 'push', urgent, topic: text(data.topic, 20) })),
      ),
    ]),
  )
})

// Trang đang mở nhờ đặt lại số theo số tin còn chưa đọc: trên iPhone trang tự đặt không có tác dụng (quyết định 151).
self.addEventListener('message', (event) => {
  if (event.data && event.data.type === 'badge') event.waitUntil(showBadge(event.data.count))
})

self.addEventListener('notificationclick', (event) => {
  event.notification.close()
  const path = safePath(event.notification.data && event.notification.data.url)
  const target = new URL(path, self.location.origin).href
  event.waitUntil(
    self.clients.matchAll({ type: 'window', includeUncontrolled: true }).then((windows) => {
      const open = windows.find((client) => new URL(client.url).origin === self.location.origin)
      if (open) {
        // Phần mềm đang mở: đưa lên trước, trang tự chuyển tới đúng màn hình (không tải lại trang).
        open.postMessage({ type: 'open', path })
        return open.focus()
      }
      return self.clients.openWindow(target)
    }),
  )
})
