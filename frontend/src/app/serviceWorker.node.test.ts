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

function load(windows: { url: string; postMessage: ReturnType<typeof vi.fn>; focus: ReturnType<typeof vi.fn> }[] = []) {
  const listeners: Record<string, Listener> = {}
  const showNotification = vi.fn(async () => undefined)
  const openWindow = vi.fn(async () => null)
  const self = {
    location: { origin: ORIGIN },
    registration: { showNotification },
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
  it('chỉ nghe install, activate, push, notificationclick: không có fetch, không có bộ nhớ đệm', () => {
    expect(Object.keys(load().listeners).sort()).toEqual(['activate', 'install', 'notificationclick', 'push'])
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
