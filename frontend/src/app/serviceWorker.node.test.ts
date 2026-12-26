import { readFileSync } from 'node:fs'
import { dirname, join } from 'node:path'
import { fileURLToPath } from 'node:url'
import { runInNewContext } from 'node:vm'
import { describe, expect, it, vi } from 'vitest'

/**
 * Service worker nhận thông báo đẩy (quyết định 98, public/sw.js): hiện thông báo kêu chuông, rung (nguy cấp rung dài, nằm lại trên
 * màn hình), báo cho phần mềm đang mở để kêu chuông trong phần mềm; bấm thông báo chỉ mở trang của phần mềm. Không có sự kiện fetch,
 * không dùng bộ nhớ đệm.
 */
const SOURCE = readFileSync(join(dirname(fileURLToPath(import.meta.url)), '..', '..', 'public', 'sw.js'), 'utf8')
const ORIGIN = 'https://phieu.gia-lap.example'

type Listener = (event: Record<string, unknown>) => void

function load(
  windows: { url: string; postMessage: ReturnType<typeof vi.fn>; focus: ReturnType<typeof vi.fn> }[] = [],
  { shown = [], navigator = {} }: { shown?: { data: unknown; close: () => void }[]; navigator?: object } = {},
) {
  const listeners: Record<string, Listener> = {}
  const showNotification = vi.fn(async () => undefined)
  const openWindow = vi.fn(async () => null)
  const self = {
    location: { origin: ORIGIN },
    navigator,
    registration: { showNotification, getNotifications: vi.fn(async () => shown) },
    clients: { claim: vi.fn(async () => undefined), matchAll: vi.fn(async () => windows), openWindow },
    skipWaiting: vi.fn(),
    addEventListener: (type: string, listener: Listener) => (listeners[type] = listener),
  }
  runInNewContext(SOURCE, { self, URL, Date, Promise })
  const dispatch = async (type: string, extra: Record<string, unknown>) => {
    let pending: Promise<unknown> = Promise.resolve()
    listeners[type]!({ ...extra, waitUntil: (p: Promise<unknown>) => (pending = p) })
    await pending
  }
  return { listeners, showNotification, openWindow, dispatch }
}

const payload = (data: unknown) => ({ data: { json: () => data } })

describe('service worker thông báo đẩy (quyết định 98)', () => {
  it('chỉ nghe install, activate, push, message, notificationclick: không có fetch, không có bộ nhớ đệm', () => {
    expect(Object.keys(load().listeners).sort()).toEqual(['activate', 'install', 'message', 'notificationclick', 'push'])
    expect(SOURCE).not.toMatch(/caches|fetch|importScripts|indexedDB/)
  })

  it('kết quả nguy cấp: kêu chuông, rung dài, nằm lại trên màn hình; báo cho phần mềm đang mở', async () => {
    const page = { url: `${ORIGIN}/`, postMessage: vi.fn(), focus: vi.fn(async () => page) }
    const sw = load([page])
    await sw.dispatch(
      'push',
      payload({ title: 'Kết quả nguy cấp mới', body: 'Khoa Nội tổng hợp có 1 kết quả.', url: '/ket-qua-nguy-cap/nhan', tag: 'critical-1', topic: 'critical', urgent: true }),
    )
    expect(sw.showNotification).toHaveBeenCalledWith(
      'Kết quả nguy cấp mới',
      expect.objectContaining({
        body: 'Khoa Nội tổng hợp có 1 kết quả.',
        tag: 'critical-1',
        renotify: true,
        silent: false,
        requireInteraction: true,
        icon: '/icon-192.png',
        data: { url: '/ket-qua-nguy-cap/nhan' },
      }),
    )
    const options = (sw.showNotification.mock.calls[0] as unknown[])[1] as { vibrate: number[] }
    expect(options.vibrate.reduce((a, b) => a + b, 0)).toBeGreaterThan(2500)
    expect(page.postMessage).toHaveBeenCalledWith({ type: 'push', urgent: true, topic: 'critical' })
  })

  it('thông báo thường rung ngắn, tự ẩn; nội dung lạ không làm hỏng, đường dẫn ngoài thành trang chủ', async () => {
    const sw = load()
    await sw.dispatch('push', payload({ title: 'Đơn nghỉ phép chờ duyệt', body: 'x'.repeat(500), url: '//trang-ngoai.example', urgent: 'true' }))
    const [title, options] = sw.showNotification.mock.calls[0] as unknown as [string, Record<string, unknown>]
    expect(title).toBe('Đơn nghỉ phép chờ duyệt')
    expect(options).toMatchObject({ requireInteraction: false, renotify: false, data: { url: '/' } })
    expect((options.body as string).length).toBe(300)
    expect((options.vibrate as number[]).reduce((a, b) => a + b, 0)).toBeLessThan(1000)

    await sw.dispatch('push', { data: { json: () => JSON.parse('{') } })
    expect(sw.showNotification).toHaveBeenLastCalledWith('Thông báo mới', expect.objectContaining({ data: { url: '/' } }))
  })

  it('tin nhắn: luôn là thông báo mới, đóng thông báo cũ cùng loại, hiện số trên biểu tượng (quyết định 150)', async () => {
    const [old, priority] = [{ data: { group: 'chat' }, close: vi.fn() }, { data: { group: 'chat-uu-tien' }, close: vi.fn() }]
    const navigator = { setAppBadge: vi.fn(async () => undefined) }
    const sw = load([], { shown: [old, priority, { data: null, close: vi.fn() }], navigator })
    const chat = { title: 'Trao đổi nội bộ', body: 'Bạn có tin nhắn mới.', url: '/?chat=1', tag: 'chat', topic: 'chat', urgent: false }
    await sw.dispatch('push', payload({ ...chat, badge: 3 }))
    expect(sw.showNotification).toHaveBeenCalledWith('Trao đổi nội bộ', expect.objectContaining({ tag: undefined, data: { url: '/?chat=1', group: 'chat' } }))
    expect(old.close).toHaveBeenCalled()
    expect(priority.close).not.toHaveBeenCalled()
    expect(navigator.setAppBadge).toHaveBeenCalledWith(3)

    await sw.dispatch('push', payload({ ...chat, badge: 0 }))
    expect(navigator.setAppBadge).toHaveBeenLastCalledWith(0)
    // Loại khác không kèm số: giữ nguyên số đang hiện. Máy không hỗ trợ hoặc chưa cho phép thì vẫn hiện thông báo.
    await sw.dispatch('push', payload({ title: 'Đơn nghỉ phép', tag: 'leave-1', topic: 'personnel', badge: null }))
    expect(navigator.setAppBadge).toHaveBeenCalledTimes(2)
    navigator.setAppBadge.mockRejectedValueOnce(new Error('chưa cho phép'))
    await sw.dispatch('push', payload({ ...chat, badge: 4 }))
    const plain = load()
    await plain.dispatch('push', payload({ ...chat, badge: 4 }))
    expect(plain.showNotification).toHaveBeenCalledTimes(1)
  })

  it('trang đang mở nhờ đặt, xóa số trên biểu tượng; tin lạ thì bỏ qua (quyết định 151)', async () => {
    const navigator = { setAppBadge: vi.fn(async () => undefined) }
    const sw = load([], { navigator })
    for (const data of [{ type: 'badge', count: 2 }, { type: 'badge', count: 0 }, { type: 'badge', count: -1 }, { type: 'badge', count: '5' }, { type: 'khac', count: 7 }, null]) {
      await sw.dispatch('message', { data })
    }
    expect(navigator.setAppBadge.mock.calls).toEqual([[2], [0]])
    expect(sw.showNotification).not.toHaveBeenCalled()
  })

  it('bấm thông báo: phần mềm đang mở thì đưa lên trước và chuyển màn hình; chưa mở thì mở đúng trang của phần mềm', async () => {
    const page = { url: `${ORIGIN}/tai-khoan`, postMessage: vi.fn(), focus: vi.fn(async () => page) }
    const close = vi.fn()
    const opened = load([page])
    await opened.dispatch('notificationclick', { notification: { close, data: { url: '/phong-hop/duyet-phong' } } })
    expect(close).toHaveBeenCalled()
    expect(page.postMessage).toHaveBeenCalledWith({ type: 'open', path: '/phong-hop/duyet-phong' })
    expect(page.focus).toHaveBeenCalled()
    expect(opened.openWindow).not.toHaveBeenCalled()

    const closed = load([{ url: 'https://trang-khac.example/', postMessage: vi.fn(), focus: vi.fn() }])
    await closed.dispatch('notificationclick', { notification: { close, data: { url: 'https://trang-ngoai.example/' } } })
    expect(closed.openWindow).toHaveBeenCalledWith(`${ORIGIN}/`)
    await closed.dispatch('notificationclick', { notification: { close, data: { url: '/trinh-ky/abc' } } })
    expect(closed.openWindow).toHaveBeenLastCalledWith(`${ORIGIN}/trinh-ky/abc`)
  })
})
