import { act, screen, waitFor, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { afterEach, describe, expect, it, vi } from 'vitest'
import { baseRoutes, session } from '../../test/fixtures'
import { json, mockApi, noContent } from '../../test/mockApi'
import { renderApp } from '../../test/renderApp'

/** Khóa công khai VAPID giả lập (65 byte, Base64url). */
const PUBLIC_KEY = 'B' + 'A'.repeat(86)
const ENDPOINT = 'https://fcm.push.gia-lap.example/send/may-nay'
const OTHER = 'https://web.push.gia-lap.example/send/may-khac'

interface FakeBrowser {
  subscription: { endpoint: string; unsubscribe: ReturnType<typeof vi.fn> } | null
  listeners: ((event: MessageEvent) => void)[]
  requestPermission: ReturnType<typeof vi.fn>
  register: ReturnType<typeof vi.fn>
}

/** Trình duyệt có service worker, PushManager, Notification (jsdom không có): đăng ký giả lập, khóa giả lập. */
function fakeBrowser(permission: NotificationPermission = 'granted'): FakeBrowser {
  const browser: FakeBrowser = {
    subscription: null,
    listeners: [],
    requestPermission: vi.fn(async () => permission),
    register: vi.fn(),
  }
  const makeSubscription = () => ({
    endpoint: ENDPOINT,
    options: { applicationServerKey: null },
    getKey: (name: string) => new Uint8Array(name === 'p256dh' ? [4, ...Array<number>(64).fill(7)] : Array<number>(16).fill(9)).buffer,
    unsubscribe: vi.fn(async () => {
      browser.subscription = null
      return true
    }),
  })
  const registration = {
    pushManager: {
      getSubscription: vi.fn(async () => browser.subscription),
      subscribe: vi.fn(async () => {
        browser.subscription = makeSubscription()
        return browser.subscription
      }),
    },
  }
  browser.register.mockResolvedValue(registration)
  Object.defineProperty(navigator, 'serviceWorker', {
    configurable: true,
    value: {
      register: browser.register,
      ready: Promise.resolve(registration),
      getRegistration: vi.fn(async () => (browser.register.mock.calls.length > 0 ? registration : undefined)),
      addEventListener: (_: string, listener: (event: MessageEvent) => void) => browser.listeners.push(listener),
      removeEventListener: (_: string, listener: (event: MessageEvent) => void) =>
        (browser.listeners = browser.listeners.filter((l) => l !== listener)),
    },
  })
  vi.stubGlobal('PushManager', class {})
  vi.stubGlobal('Notification', { permission: 'default', requestPermission: browser.requestPermission })
  return browser
}

function pushRoutes() {
  const devices: { endpoint: string; deviceName: string; topics: string[]; updatedAtUtc: string }[] = [
    { endpoint: OTHER, deviceName: 'Windows · Edge', topics: ['critical', 'work'], updatedAtUtc: '2026-12-01T02:00:00Z' },
  ]
  return {
    devices,
    routes: {
      'GET /api/v1/push': () => json({ enabled: true, publicKey: PUBLIC_KEY, devices }),
      'POST /api/v1/push/subscriptions': (call: { body: unknown }) => {
        const body = call.body as { endpoint: string; deviceName: string; topics: string[] }
        const device = { endpoint: body.endpoint, deviceName: body.deviceName, topics: body.topics, updatedAtUtc: '2026-12-07T03:00:00Z' }
        devices.push(device)
        return json(device)
      },
      'PUT /api/v1/push/subscriptions/topics': (call: { body: unknown }) => {
        const body = call.body as { endpoint: string; topics: string[] }
        const device = devices.find((d) => d.endpoint === body.endpoint)!
        device.topics = body.topics
        return json(device)
      },
      'POST /api/v1/push/subscriptions/remove': (call: { body: unknown }) => {
        const endpoint = (call.body as { endpoint: string }).endpoint
        devices.splice(devices.findIndex((d) => d.endpoint === endpoint), 1)
        return noContent()
      },
      'POST /api/v1/push/subscriptions/test': { status: 'sent' },
    },
  }
}

afterEach(() => {
  vi.unstubAllGlobals()
  delete (navigator as { serviceWorker?: unknown }).serviceWorker
})

describe('Thông báo trên điện thoại (quyết định 98)', () => {
  it('chọn loại rồi bật trên máy này; kết quả nguy cấp luôn nhận; gửi thử; đổi loại; tắt', async () => {
    const browser = fakeBrowser()
    const { routes, devices } = pushRoutes()
    const { calls } = mockApi({ ...baseRoutes(session()), ...routes })
    renderApp('/tai-khoan')
    const user = userEvent.setup()
    const card = await screen.findByText('Thông báo trên điện thoại').then((t) => t.closest('.ant-card') as HTMLElement)

    // Kết quả nguy cấp khóa ở trạng thái chọn; bỏ chọn Phòng họp trước khi bật.
    const critical = await within(card).findByRole('checkbox', { name: /Kết quả nguy cấp/ })
    expect(critical).toBeChecked()
    expect(critical).toBeDisabled()
    await user.click(within(card).getByRole('checkbox', { name: /Phòng họp/ }))
    expect(within(card).getByText('Windows · Edge')).toBeInTheDocument()

    await user.click(within(card).getByRole('button', { name: /Bật thông báo trên máy này/ }))

    expect(await within(card).findByText('Đang bật trên máy này')).toBeInTheDocument()
    expect(browser.requestPermission).toHaveBeenCalled()
    expect(browser.register).toHaveBeenCalledWith('/sw.js', { scope: '/' })
    const subscribe = calls.find((c) => c.method === 'POST' && c.path === '/api/v1/push/subscriptions')!
    expect(subscribe.body).toMatchObject({ endpoint: ENDPOINT, topics: ['critical', 'personnel', 'work', 'chat'] })
    expect((subscribe.body as { p256dh: string }).p256dh).toMatch(/^BAcH/)
    expect((subscribe.body as { auth: string }).auth).toBe('CQkJCQkJCQkJCQkJCQkJCQ')

    await user.click(within(card).getByRole('button', { name: /Gửi thử/ }))
    expect(await screen.findByText(/Điện thoại sẽ kêu chuông/)).toBeInTheDocument()
    expect(calls.find((c) => c.path === '/api/v1/push/subscriptions/test')!.body).toEqual({ endpoint: ENDPOINT })

    // Đổi loại khi đã bật: lưu ngay cho máy này.
    await user.click(within(card).getByRole('checkbox', { name: /Trình ký văn bản/ }))
    await waitFor(() => expect(devices.find((d) => d.endpoint === ENDPOINT)!.topics).toEqual(['critical', 'personnel', 'chat']))

    await user.click(within(card).getByRole('button', { name: /Tắt trên máy này/ }))
    expect(await within(card).findByRole('button', { name: /Bật thông báo trên máy này/ })).toBeInTheDocument()
    expect(calls.some((c) => c.path === '/api/v1/push/subscriptions/remove')).toBe(true)
    expect(browser.subscription).toBeNull()
  })

  it('gỡ máy khác của mình; trình duyệt chặn thông báo thì hướng dẫn cho phép lại', async () => {
    fakeBrowser('denied')
    const { routes, devices } = pushRoutes()
    mockApi({ ...baseRoutes(session()), ...routes })
    renderApp('/tai-khoan')
    const user = userEvent.setup()

    await user.click(await screen.findByRole('button', { name: /Bật thông báo trên máy này/ }))
    expect(await screen.findByText('Trình duyệt đang chặn thông báo của phần mềm')).toBeInTheDocument()

    await user.click(screen.getByRole('button', { name: 'Gỡ Windows · Edge' }))
    await waitFor(() => expect(devices).toHaveLength(0))
    await waitFor(() => expect(screen.queryByText('Windows · Edge')).not.toBeInTheDocument())
  })

  it('máy chủ chưa bật thông báo; iPhone chưa cài lên màn hình chính thì hướng dẫn cài trước', async () => {
    mockApi(baseRoutes(session()))
    const { unmount } = renderApp('/tai-khoan')
    expect(await screen.findByText('Máy chủ chưa bật thông báo đẩy')).toBeInTheDocument()
    unmount()

    vi.spyOn(navigator, 'userAgent', 'get').mockReturnValue(
      'Mozilla/5.0 (iPhone; CPU iPhone OS 18_1 like Mac OS X) AppleWebKit/605.1.15 (KHTML, like Gecko) Version/18.1 Mobile/15E148 Safari/604.1',
    )
    const { routes } = pushRoutes()
    mockApi({ ...baseRoutes(session()), ...routes })
    renderApp('/tai-khoan')
    expect(await screen.findByText('iPhone, iPad: cài phần mềm lên màn hình chính trước')).toBeInTheDocument()
    expect(screen.queryByRole('button', { name: /Bật thông báo trên máy này/ })).not.toBeInTheDocument()
  })

  it('đăng xuất thì gỡ thông báo trên máy này trước khi đóng phiên', async () => {
    const browser = fakeBrowser()
    const { routes } = pushRoutes()
    const { calls } = mockApi({ ...baseRoutes(session()), ...routes })
    renderApp('/tai-khoan')
    const user = userEvent.setup()
    await user.click(await screen.findByRole('button', { name: /Bật thông báo trên máy này/ }))
    await screen.findByText('Đang bật trên máy này')

    await user.click(screen.getByRole('button', { name: 'Tài khoản' }))
    await user.click(await screen.findByText('Đăng xuất'))

    await screen.findByRole('button', { name: 'Đăng nhập' })
    const remove = calls.findIndex((c) => c.path === '/api/v1/push/subscriptions/remove')
    const logout = calls.findIndex((c) => c.path === '/api/v1/auth/logout')
    expect(remove).toBeGreaterThan(-1)
    expect(remove).toBeLessThan(logout)
    expect(browser.subscription).toBeNull()
  })

  it('bấm thông báo khi phần mềm đang mở: chuyển tới đúng màn hình, không mở trang ngoài', async () => {
    const browser = fakeBrowser()
    mockApi({ ...baseRoutes(session()), ...pushRoutes().routes, 'GET /api/v1/documents/summary': { todo: 0, canAssign: false } })
    const { router } = renderApp('/tai-khoan')
    await screen.findByText('Thông báo trên điện thoại')
    const send = (data: unknown) =>
      act(() => browser.listeners.forEach((listener) => listener(new MessageEvent('message', { data, origin: window.location.origin }))))

    await send({ type: 'open', path: '//trang-ngoai.example/lua-dao' })
    expect(router.state.location.pathname).toBe('/tai-khoan')
    await send({ type: 'open', path: '/kiem-thu' })
    await waitFor(() => expect(router.state.location.pathname).toBe('/kiem-thu'))
  })
})
