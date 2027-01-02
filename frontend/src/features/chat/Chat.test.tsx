import type { SigningTimeStatus } from '../../api/signingTimes'
import { fireEvent, screen, waitFor, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'
import type { ChatConversation, ChatMessage, ChatPerson, ChatThread } from '../../api/chat'
import { Permissions } from '../../auth/permissions'
import { adminSession, baseRoutes, session } from '../../test/fixtures'
import { mockApi, noContent, type ApiCall } from '../../test/mockApi'
import { renderApp } from '../../test/renderApp'
import * as imageFile from '../announcements/imageFile'
import { newClientId, readersOf, teamsLink } from './chatHelpers'

// Dữ liệu giả lập cho test. Người đang đăng nhập là "Bác sĩ Demo" (u-bacsi).
const nurse: ChatPerson = {
  id: 'u-dd', fullName: 'Điều dưỡng Demo', title: 'Điều dưỡng', departmentName: 'Khoa A (giả lập)', teamsEmail: 'dd@benhvien.example', canChat: true, busyUntilUtc: null,
}
const conversation = (overrides: Partial<ChatConversation> = {}): ChatConversation => ({
  id: 'c-1', kind: 'Direct', title: nurse.fullName, other: nurse, lastText: 'Chào bác sĩ', lastActivityAtUtc: '2026-12-25T02:00:00Z', unread: 2, hasPriority: false, canManage: false, isEmergency: false, ...overrides,
})
const msg = (sequence: number, overrides: Partial<ChatMessage> = {}): ChatMessage => ({
  id: `m-${sequence}`, sequence, senderId: 'u-dd', senderName: nurse.fullName, text: `Tin ${sequence}`, imageId: null, sentAtUtc: '2026-12-25T02:00:00Z', recalled: false, priority: false, forwarded: false, revealUntilUtc: null, escalated: false, ...overrides,
})
const thread = (messages: ChatMessage[], overrides: Partial<ChatThread> = {}): ChatThread => ({
  version: 1, messages, hasMore: false, readers: [{ userId: 'u-dd', fullName: nurse.fullName, lastReadSequence: 2, fromSequence: 0 }], escalations: [], ...overrides,
})
const T = '/api/v1/chat/conversations/c-1/messages'

const routes = (extra: Record<string, object | ((call: ApiCall) => unknown)> = {}) => ({
  ...baseRoutes(session()),
  'GET /api/v1/chat/status': { enabled: true, unread: 2, priority: 0, allowReveal: false, escalateMinutes: 5 },
  'GET /api/v1/chat/emergency-teams': [],
  'GET /api/v1/chat/conversations': [conversation()],
  'GET /api/v1/chat/people': [nurse],
  'GET /api/v1/chat/preferences': { busyUntilUtc: null, quickReplies: ['Đã nhận', 'Đang tới'] },
  [`GET ${T}`]: thread([msg(1), msg(2, { senderId: 'u-bacsi', text: 'Vâng ạ' })]),
  [`POST ${T}`]: () => noContent(),
  'POST /api/v1/chat/conversations/c-1/read': () => noContent(),
  ...extra,
})
const posted = (calls: ApiCall[], path: string) => calls.filter((c) => c.method === 'POST' && c.path === path).map((c) => c.body as Record<string, unknown>)
const openThread = async (user: ReturnType<typeof userEvent.setup>, title = nurse.fullName) => {
  await user.click(await screen.findByRole('button', { name: /^Trao đổi nội bộ/ }))
  await user.click(await screen.findByRole('button', { name: new RegExp(title) }))
  return screen.findByRole('textbox', { name: 'Nhập tin nhắn' })
}

/** Bộ đọc chữ cần trình duyệt thật: ở đây chỉ kiểm giao diện dùng kết quả của nó. */
const findPrivate = vi.hoisted(() => vi.fn())
vi.mock('./findPrivate', () => ({ findPrivate }))
beforeEach(() => {
  findPrivate.mockReset().mockResolvedValue({ boxes: [], complete: true })
})

const openThreadFromList = async () => {
  fireEvent.click(await screen.findByRole('button', { name: new RegExp(nurse.fullName) }))
}

describe('Nút Chat', () => {
  it('chỉ hiện khi đã bật; tài khoản đơn vị gửi mẫu không hỏi máy chủ', async () => {
    const off = mockApi(baseRoutes(session()))
    const view = renderApp('/')
    await waitFor(() => expect(off.calls.some((c) => c.path === '/api/v1/chat/status')).toBe(true))
    expect(screen.queryByRole('button', { name: /^Trao đổi nội bộ/ })).not.toBeInTheDocument()
    view.unmount()

    const outside = mockApi({ ...routes(), ...baseRoutes(session({ permissions: [Permissions.SamplesRegister] })) })
    renderApp('/tai-khoan')
    await screen.findAllByText('Bác sĩ Demo')
    expect(outside.calls.some((c) => c.path.startsWith('/api/v1/chat'))).toBe(false)
  })

  it('số trên biểu tượng phần mềm theo số tin chưa đọc; hết thì xóa, tắt thì xóa (quyết định 150)', async () => {
    const badge = { setAppBadge: vi.fn(async () => undefined) }
    const registration = { active: { postMessage: vi.fn() }, update: vi.fn(async () => undefined) }
    const serviceWorker = Object.assign(new EventTarget(), { getRegistration: vi.fn(async () => registration) })
    Object.assign(navigator, badge)
    Object.defineProperty(navigator, 'serviceWorker', { configurable: true, value: serviceWorker })
    try {
      mockApi(routes())
      const view = renderApp('/')
      await waitFor(() => expect(badge.setAppBadge).toHaveBeenCalledWith(2))
      // iPhone chỉ nhận số do service worker đặt; mỗi lần mở lấy service worker bản mới một lần (quyết định 151).
      await waitFor(() => expect(registration.active.postMessage).toHaveBeenCalledWith({ type: 'badge', count: 2 }))
      expect(registration.active.postMessage).not.toHaveBeenCalledWith({ type: 'badge', count: 0 })
      expect(registration.update).toHaveBeenCalledTimes(1)
      view.unmount()

      mockApi(routes({ 'GET /api/v1/chat/status': { enabled: false, unread: 5, priority: 0, allowReveal: false } }))
      renderApp('/')
      await waitFor(() => expect(registration.active.postMessage).toHaveBeenLastCalledWith({ type: 'badge', count: 0 }))
      expect(badge.setAppBadge).toHaveBeenLastCalledWith(0)
    } finally {
      Reflect.deleteProperty(navigator, 'setAppBadge')
      Reflect.deleteProperty(navigator, 'serviceWorker')
    }
  })

  it('mở từ thông báo đẩy; tin ưu tiên đứng đầu', async () => {
    mockApi(routes({ 'GET /api/v1/chat/conversations': [conversation(), conversation({ id: 'c-2', kind: 'Group', title: 'Nhóm gấp', other: null, hasPriority: true })] }))
    renderApp('/?chat=1')
    const dialog = await screen.findByRole('dialog')
    expect(within(dialog).getByText('Không gửi tên, mã hay hình hồ sơ của người bệnh.')).toBeInTheDocument()
    const rows = await within(dialog).findAllByRole('button', { name: /Chào bác sĩ/ })
    expect(rows.map((r) => within(r).queryByText('Ưu tiên') !== null)).toEqual([true, false])
  })
})

describe('Cuộc trò chuyện', () => {
  it('đọc, trả lời bằng Enter, trả lời nhanh, tin ưu tiên', async () => {
    const { calls } = mockApi(routes())
    const user = userEvent.setup()
    renderApp('/')
    const input = await openThread(user)
    expect(await screen.findByText('Tin 1')).toBeInTheDocument()
    expect(screen.getByText('· Đã xem')).toBeInTheDocument()
    await waitFor(() => expect(posted(calls, '/api/v1/chat/conversations/c-1/read')).toEqual([{ sequence: 2 }]))
    expect(screen.getByRole('link', { name: `Mở Teams với ${nurse.fullName}` })).toHaveAttribute('href', teamsLink('dd@benhvien.example'))

    fireEvent.change(input, { target: { value: 'Đang ghép dấu' } })
    fireEvent.keyDown(input, { key: 'Enter', isComposing: true })
    fireEvent.keyDown(input, { key: 'Enter', shiftKey: true })
    expect(posted(calls, T)).toHaveLength(0)
    fireEvent.keyDown(input, { key: 'Enter' })
    await waitFor(() => expect(input).toHaveValue(''))
    await user.click(screen.getByRole('button', { name: 'Đã nhận' }))
    fireEvent.change(input, { target: { value: 'Gấp' } })
    await user.click(screen.getByRole('button', { name: 'Tin ưu tiên' }))
    await user.click(screen.getByRole('button', { name: /Gửi ưu tiên/ }))
    await waitFor(() => expect(posted(calls, T)).toHaveLength(3))
    expect(posted(calls, T).map((b) => [b.text, b.priority])).toEqual([['Đang ghép dấu', false], ['Đã nhận', false], ['Gấp', true]])
    // Gửi xong thì trở về tin thường.
    expect(await screen.findByRole('button', { name: 'Tin ưu tiên' })).toHaveAttribute('aria-pressed', 'false')
  })

  it('gửi lỗi thì giữ nội dung và mã tin, gửi lại không thành hai tin', async () => {
    let fail = true
    const { calls } = mockApi(routes({ [`POST ${T}`]: () => (fail ? new Response(null, { status: 503 }) : noContent()) }))
    const user = userEvent.setup()
    renderApp('/')
    const input = await openThread(user)
    fireEvent.change(input, { target: { value: 'Tin giữ lại' } })
    await user.click(screen.getByRole('button', { name: /Gửi$/ }))
    await waitFor(() => expect(posted(calls, T)).toHaveLength(1))
    await waitFor(() => expect(input).toBeEnabled())
    expect(input).toHaveValue('Tin giữ lại')
    fail = false
    await user.click(screen.getByRole('button', { name: /Gửi$/ }))
    await waitFor(() => expect(input).toHaveValue(''))
    const [first, second] = posted(calls, T)
    expect(second.clientId).toBe(first.clientId)
  })

  it('thu hồi tin của mình, không có nút ở tin người khác; chuyển tiếp', async () => {
    const recall = `${T}/m-2/recall`
    const forward = `${T}/m-1/forward`
    const { calls } = mockApi(
      routes({
        [`POST ${recall}`]: () => noContent(),
        [`POST ${forward}`]: () => noContent(),
        'GET /api/v1/chat/conversations': [conversation(), conversation({ id: 'c-2', kind: 'Group', title: 'Nhóm khác', other: null })],
      }),
    )
    const user = userEvent.setup()
    renderApp('/')
    await openThread(user)
    await user.click((await screen.findAllByRole('button', { name: /^Thu hồi tin/ }))[0])
    expect(screen.getAllByRole('button', { name: /^Thu hồi tin/ })).toHaveLength(1)
    await user.click(await screen.findByRole('button', { name: 'Thu hồi' }))
    await waitFor(() => expect(calls.some((c) => c.path === recall)).toBe(true))

    await user.click(screen.getAllByRole('button', { name: /^Chuyển tiếp tin/ })[0])
    await user.click(await screen.findByRole('radio', { name: 'Nhóm khác' }))
    await user.click(screen.getByRole('button', { name: 'Chuyển tiếp' }))
    await waitFor(() => expect(posted(calls, forward)).toEqual([{ clientId: expect.any(String), targetId: 'c-2' }]))
  })

  it('nhóm: đếm số người đã đọc, không tính người vào sau', () => {
    const data = thread([], {
      readers: [
        { userId: 'a', fullName: 'A', lastReadSequence: 5, fromSequence: 0 },
        { userId: 'b', fullName: 'B', lastReadSequence: 2, fromSequence: 0 },
        { userId: 'c', fullName: 'C', lastReadSequence: 6, fromSequence: 6 },
      ],
    })
    expect(readersOf(data, msg(5))).toEqual({ read: ['A'], unread: ['B'] })
  })

  it('mã tin là UUID khác nhau', () => {
    const ids = [newClientId(), newClientId()]
    expect(ids[0]).toMatch(/^[0-9a-f]{8}-[0-9a-f]{4}-4[0-9a-f]{3}-[89ab][0-9a-f]{3}-[0-9a-f]{12}$/)
    expect(ids[0]).not.toBe(ids[1])
  })
})

describe('Che hình trước khi gửi', () => {
  const drawn: { canvas: HTMLCanvasElement; ops: unknown[][] }[] = []
  beforeEach(() => {
    drawn.length = 0
    // jsdom không vẽ được: ghi lại lệnh vẽ của từng khung.
    vi.spyOn(HTMLCanvasElement.prototype, 'getContext').mockImplementation(function (this: HTMLCanvasElement) {
      let entry = drawn.find((d) => d.canvas === this)
      if (!entry) drawn.push((entry = { canvas: this, ops: [] }))
      const { ops } = entry
      return { drawImage: () => ops.push(['image']), fillRect: (...a: number[]) => ops.push(a), save: () => {}, restore: () => {}, translate: () => {}, rotate: () => {} } as never
    } as never)
    vi.spyOn(HTMLCanvasElement.prototype, 'getBoundingClientRect').mockReturnValue({ left: 0, top: 0, width: 100, height: 50 } as DOMRect)
  })
  afterEach(() => vi.restoreAllMocks())

  it('phải xem lại; vùng che được vẽ vào hình gửi đi', async () => {
    const { calls } = mockApi(routes())
    const source = document.createElement('canvas')
    source.width = 200
    source.height = 100
    vi.spyOn(imageFile, 'openImage').mockResolvedValue(source)
    const encode = vi.spyOn(imageFile, 'encodeCanvas').mockResolvedValue('data:image/jpeg;base64,AAAA')
    const user = userEvent.setup()
    renderApp('/')
    await openThread(user)
    fireEvent.change(screen.getByLabelText('Chọn hình để gửi'), { target: { files: [new File(['x'], 'a.png', { type: 'image/png' })] } })
    const canvas = await screen.findByLabelText('Hình sắp gửi, kéo để che')
    const drag = (x1: number, y1: number, x2: number, y2: number) => {
      fireEvent(canvas, new MouseEvent('pointerdown', { bubbles: true, clientX: x1, clientY: y1 }))
      fireEvent(canvas, new MouseEvent('pointerup', { bubbles: true, clientX: x2, clientY: y2 }))
    }
    Object.defineProperty(MouseEvent.prototype, 'isPrimary', { configurable: true, value: true })
    drag(40, 30, 10, 10)
    drag(5, 5, 5, 5)
    drag(60, 10, 500, 20)
    expect(await screen.findByText(/^Đã che 2 chỗ/)).toBeInTheDocument()
    await user.click(screen.getByRole('button', { name: /Bỏ chỗ che vừa vẽ/ }))
    expect(posted(calls, T)).toHaveLength(0)
    await screen.findByText(/Máy có thể bỏ sót/)
    await user.click(screen.getByRole('button', { name: 'Đã kiểm tra, dùng hình này' }))
    expect(await screen.findByAltText('Hình sắp gửi')).toBeInTheDocument()
    const output = drawn.find((d) => d.canvas === encode.mock.calls[0][0])!
    expect([output.canvas.width, output.canvas.height, output.ops]).toEqual([200, 100, [['image'], [20, 20, 60, 40]]])
    await user.click(screen.getByRole('button', { name: /Gửi$/ }))
    await waitFor(() => expect(posted(calls, T)[0]).toMatchObject({ text: null, image: 'data:image/jpeg;base64,AAAA', original: null }))
    Reflect.deleteProperty(MouseEvent.prototype, 'isPrimary')
  })

  it('hình hiện ngay khi mở, chưa cần kéo', async () => {
    findPrivate.mockReturnValue(new Promise(() => {}))
    mockApi(routes())
    vi.spyOn(imageFile, 'openImage').mockResolvedValue(document.createElement('canvas'))
    const user = userEvent.setup()
    renderApp('/')
    await openThread(user)
    fireEvent.change(screen.getByLabelText('Chọn hình để gửi'), { target: { files: [new File(['x'], 'a.png', { type: 'image/png' })] } })
    const canvas = await screen.findByLabelText('Hình sắp gửi, kéo để che')
    await waitFor(() => expect(drawn.find((d) => d.canvas === canvas)?.ops).toEqual([['image']]))
  })

  it('máy che sẵn chỗ tìm được; chờ tìm xong mới dùng được hình, chạm vào chỗ che để bỏ', async () => {
    let finish: (r: unknown) => void = () => {}
    findPrivate.mockReturnValue(new Promise((resolve) => (finish = resolve)))
    mockApi(routes())
    const source = document.createElement('canvas')
    source.width = 200
    source.height = 100
    vi.spyOn(imageFile, 'openImage').mockResolvedValue(source)
    const encode = vi.spyOn(imageFile, 'encodeCanvas').mockResolvedValue('data:image/jpeg;base64,AAAA')
    const user = userEvent.setup()
    renderApp('/')
    await openThread(user)
    fireEvent.change(screen.getByLabelText('Chọn hình để gửi'), { target: { files: [new File(['x'], 'a.png', { type: 'image/png' })] } })
    const canvas = await screen.findByLabelText('Hình sắp gửi, kéo để che')
    expect(screen.getByText(/Máy đang tìm chỗ cần che/)).toBeInTheDocument()
    expect(screen.getByRole('button', { name: 'Đã kiểm tra, dùng hình này' })).toBeDisabled()
    finish({ boxes: [{ x: 10, y: 10, width: 60, height: 20 }, { x: 100, y: 50, width: 80, height: 20, angle: Math.PI / 2 }], complete: true })
    expect(await screen.findByText(/Máy đã che sẵn 2 chỗ\. Máy có thể bỏ sót/)).toBeInTheDocument()
    Object.defineProperty(MouseEvent.prototype, 'isPrimary', { configurable: true, value: true })
    const tap = (x: number, y: number) => {
      fireEvent(canvas, new MouseEvent('pointerdown', { bubbles: true, clientX: x, clientY: y }))
      fireEvent(canvas, new MouseEvent('pointerup', { bubbles: true, clientX: x, clientY: y }))
    }
    // Khung hiện nhỏ bằng nửa hình. Chỗ thứ hai nằm nghiêng 90 độ: cao 80, rộng 20 quanh điểm (140, 60).
    tap(55, 30)
    expect(screen.getByText(/^Đã che 2 chỗ/)).toBeInTheDocument()
    tap(70, 45)
    expect(screen.getByText(/^Đã che 1 chỗ/)).toBeInTheDocument()
    Reflect.deleteProperty(MouseEvent.prototype, 'isPrimary')
    await screen.findByText(/Máy có thể bỏ sót/)
    await user.click(screen.getByRole('button', { name: 'Đã kiểm tra, dùng hình này' }))
    expect(await screen.findByAltText('Hình sắp gửi')).toBeInTheDocument()
    expect(drawn.find((d) => d.canvas === encode.mock.calls[0][0])!.ops).toEqual([['image'], [10, 10, 60, 20]])
  })

  it('máy không đọc được hình thì báo, vẫn tự che và gửi được', async () => {
    findPrivate.mockRejectedValue(new Error('không chạy được'))
    mockApi(routes())
    vi.spyOn(imageFile, 'openImage').mockResolvedValue(document.createElement('canvas'))
    const user = userEvent.setup()
    renderApp('/')
    await openThread(user)
    fireEvent.change(screen.getByLabelText('Chọn hình để gửi'), { target: { files: [new File(['x'], 'a.png', { type: 'image/png' })] } })
    expect(await screen.findByText(/Máy chưa tìm xong\. Máy có thể bỏ sót/)).toBeInTheDocument()
    expect(screen.getByRole('button', { name: 'Đã kiểm tra, dùng hình này' })).toBeEnabled()
  })

  it('quản trị đã cho phép: chọn "Che, cho mở xem" thì gửi kèm hình gốc', async () => {
    const { calls } = mockApi(routes({ 'GET /api/v1/chat/status': { enabled: true, unread: 0, priority: 0, allowReveal: true } }))
    const source = document.createElement('canvas')
    vi.spyOn(imageFile, 'openImage').mockResolvedValue(source)
    vi.spyOn(imageFile, 'encodeCanvas').mockImplementation(async (c) => (c === source ? 'data:goc' : 'data:che'))
    const user = userEvent.setup()
    renderApp('/')
    await openThread(user)
    fireEvent.change(screen.getByLabelText('Chọn hình để gửi'), { target: { files: [new File(['x'], 'a.png', { type: 'image/png' })] } })
    const canvas = await screen.findByLabelText('Hình sắp gửi, kéo để che')
    expect(screen.queryByRole('radiogroup', { name: 'Phần đã che' })).not.toBeInTheDocument()
    Object.defineProperty(MouseEvent.prototype, 'isPrimary', { configurable: true, value: true })
    fireEvent(canvas, new MouseEvent('pointerdown', { bubbles: true, clientX: 10, clientY: 10 }))
    fireEvent(canvas, new MouseEvent('pointerup', { bubbles: true, clientX: 60, clientY: 30 }))
    Reflect.deleteProperty(MouseEvent.prototype, 'isPrimary')
    expect(await screen.findByRole('radio', { name: /^Che hẳn/ })).toBeChecked()
    await user.click(screen.getByRole('radio', { name: /^Che, cho mở xem/ }))
    await screen.findByText(/Máy có thể bỏ sót/)
    await user.click(screen.getByRole('button', { name: 'Đã kiểm tra, dùng hình này' }))
    expect(await screen.findByText('Cho mở phần che trong 7 ngày')).toBeInTheDocument()
    await user.click(screen.getByRole('button', { name: /Gửi$/ }))
    await waitFor(() => expect(posted(calls, T)[0]).toMatchObject({ image: 'data:che', original: 'data:goc' }))
  })

  it('mở phần che: sai mật khẩu thì báo, đúng thì hiện; chuyển cửa sổ thì che lại', async () => {
    const reveal = `${T}/m-1/reveal`
    const { calls } = mockApi(
      routes({
        [`GET ${T}`]: thread([msg(1, { revealUntilUtc: '2099-01-01T00:00:00Z' }), msg(2)]),
        [`POST ${reveal}`]: (c) =>
          (c.body as { password: string }).password === 'dung'
            ? { image: 'data:image/png;base64,AAAA' }
            : new Response(JSON.stringify({ title: 'Dữ liệu không hợp lệ.', errors: { password: ['Mật khẩu không đúng. Còn 4 lần thử.'] } }), {
                status: 400,
                headers: { 'content-type': 'application/problem+json' },
              }),
      }),
    )
    const user = userEvent.setup()
    renderApp('/')
    await openThread(user)
    await user.click(await screen.findByRole('button', { name: /Mở phần che/ }))
    const input = () => screen.getByLabelText('Mật khẩu đăng nhập của bạn')
    await waitFor(() => expect(input()).toBeInTheDocument())
    fireEvent.change(input(), { target: { value: 'sai' } })
    await user.click(screen.getByRole('button', { name: 'Mở xem 30 giây' }))
    expect(await screen.findByText('Mật khẩu không đúng. Còn 4 lần thử.')).toBeInTheDocument()
    expect(input()).toHaveValue('')
    fireEvent.change(input(), { target: { value: 'dung' } })
    await user.click(screen.getByRole('button', { name: 'Mở xem 30 giây' }))
    expect(await screen.findByRole('img', { name: 'Hình gốc' })).toBeInTheDocument()
    expect(posted(calls, reveal)).toEqual([{ password: 'sai' }, { password: 'dung' }])
    // Chuyển sang cửa sổ khác thì che lại ngay.
    const hidden = vi.spyOn(document, 'hidden', 'get').mockReturnValue(true)
    fireEvent(document, new Event('visibilitychange'))
    await waitFor(() => expect(screen.queryByRole('img', { name: 'Hình gốc' })).not.toBeInTheDocument())
    hidden.mockRestore()
  })

  it('từ chối file không phải hình', async () => {
    await expect(imageFile.openImage(new File(['x'], 'a.pdf', { type: 'application/pdf' }))).rejects.toThrow('PNG, JPG')
  })
})

describe('Nhóm và tùy chọn', () => {
  it('tạo nhóm; người quản lý bớt người', async () => {
    const group = conversation({ id: 'c-9', kind: 'Group', title: 'Nhóm thử', other: null, canManage: true })
    let created = false
    const { calls } = mockApi(
      routes({
        'GET /api/v1/chat/conversations': () => (created ? [group] : []),
        'POST /api/v1/chat/groups': () => {
          created = true
          return { id: 'c-9' }
        },
        'GET /api/v1/chat/conversations/c-9/messages': thread([]),
        'GET /api/v1/chat/conversations/c-9/members': [
          { person: { ...nurse, id: 'u-bacsi', fullName: 'Bác sĩ Demo' }, isAdmin: true },
          { person: nurse, isAdmin: false },
        ],
        'DELETE /api/v1/chat/groups/c-9/members/u-dd': () => noContent(),
      }),
    )
    const user = userEvent.setup()
    renderApp('/?chat=1')
    await user.click(await screen.findByRole('button', { name: 'Tạo nhóm' }))
    fireEvent.change(screen.getByRole('textbox', { name: 'Tên nhóm' }), { target: { value: ' Nhóm thử ' } })
    await user.click(await screen.findByRole('button', { name: /Điều dưỡng Demo/ }))
    await user.click(screen.getByRole('button', { name: 'Tạo nhóm (2 người)' }))
    await waitFor(() => expect(posted(calls, '/api/v1/chat/groups')).toEqual([{ name: 'Nhóm thử', memberIds: ['u-dd'] }]))
    await user.click(await screen.findByRole('button', { name: 'Thành viên' }))
    await user.click(await screen.findByRole('button', { name: 'Bớt Điều dưỡng Demo' }))
    await user.click(await screen.findByRole('button', { name: 'Bớt' }))
    await waitFor(() => expect(calls.some((c) => c.method === 'DELETE')).toBe(true))
  })

  it('bật Không làm phiền, đổi câu trả lời nhanh', async () => {
    const { calls } = mockApi(
      routes({
        'PUT /api/v1/chat/preferences/busy': { busyUntilUtc: '2099-01-01T00:00:00Z', quickReplies: ['Đã nhận'] },
        'PUT /api/v1/chat/preferences/quick-replies': (c) => ({ busyUntilUtc: null, quickReplies: (c.body as { replies: string[] }).replies }),
      }),
    )
    const user = userEvent.setup()
    renderApp('/?chat=1')
    await user.click(await screen.findByRole('button', { name: 'Không làm phiền, câu trả lời nhanh' }))
    await user.click(await screen.findByRole('button', { name: '4 giờ' }))
    expect(await screen.findByText(/Đang bật đến/)).toBeInTheDocument()
    fireEvent.change(screen.getByLabelText('Câu trả lời nhanh 2'), { target: { value: 'Tới ngay' } })
    await user.click(screen.getByRole('button', { name: 'Lưu' }))
    await waitFor(() => expect(calls.filter((c) => c.method === 'PUT').map((c) => c.body)).toEqual([{ hours: 4 }, { replies: ['Đã nhận', 'Tới ngay'] }]))
  })
})

describe('Cấu hình Chat', () => {
  it('bật, đặt số ngày và tên miền Teams', async () => {
    const { calls } = mockApi({
      ...baseRoutes(adminSession()),
      'GET /api/v1/settings/chat': { enabled: false, retentionDays: 90, teamsDomain: null, allowReveal: false, dayShiftStart: '07:00', nightShiftStart: '19:00', escalateMinutes: 5, criticalEnabled: false, criticalMinutes: 3, officeStart: '07:00', officeEnd: '17:00', leaderRoster: 'Trực lãnh đạo', updatedAtUtc: null },
      'GET /api/v1/chat/emergency-teams/manage': [],
      'PUT /api/v1/settings/chat': (c) => ({ ...(c.body as object), updatedAtUtc: '2026-12-25T02:00:00Z' }),
    })
    const user = userEvent.setup()
    renderApp('/quan-tri/cau-hinh')
    await user.click(await screen.findByRole('switch', { name: 'Bật Trao đổi nội bộ' }))
    await user.click(screen.getByRole('switch', { name: 'Tự báo kết quả nguy cấp' }))
    fireEvent.change(screen.getByLabelText('Tên miền email Teams'), { target: { value: 'benhvien.example' } })
    const card = screen.getByLabelText('Tên miền email Teams').closest('.ant-card') as HTMLElement
    await user.click(within(card).getByRole('button', { name: 'Lưu' }))
    expect(await screen.findByText('Đã lưu: Trao đổi nội bộ đang bật.')).toBeInTheDocument()
    expect(calls.find((c) => c.method === 'PUT')!.body).toEqual({ enabled: true, retentionDays: 90, teamsDomain: 'benhvien.example', allowReveal: false, dayShiftStart: '07:00', nightShiftStart: '19:00', escalateMinutes: 5, criticalEnabled: true, criticalMinutes: 3, officeStart: '07:00', officeEnd: '17:00', leaderRoster: 'Trực lãnh đạo' })
  })
})

describe('Người đang trực, tự chuyển, nhóm cấp cứu (quyết định 152)', () => {
  it('chọn người đang trực theo khoa rồi nhắn; báo trước là tin ưu tiên sẽ tự chuyển', async () => {
    const { calls } = mockApi(
      routes({
        'GET /api/v1/chat/on-duty': [
          { title: 'Trực lãnh đạo (giả lập)', isHospital: true, people: [{ person: { ...nurse, id: 'u-ld', fullName: 'Lãnh đạo Demo' }, untilUtc: '2026-12-26T00:00:00Z' }] },
          { title: 'Khoa Đông y (giả lập)', isHospital: false, people: [{ person: nurse, untilUtc: '2026-12-26T00:00:00Z' }] },
        ],
        'POST /api/v1/chat/direct/u-dd': { id: 'c-1' },
      }),
    )
    const user = userEvent.setup()
    renderApp('/?chat=1')
    await user.click(await screen.findByRole('button', { name: 'Nhắn người đang trực' }))
    expect(await screen.findByRole('button', { name: /Lãnh đạo Demo/ })).toBeInTheDocument()
    fireEvent.change(screen.getByLabelText('Tìm khoa/phòng đang trực'), { target: { value: 'dong y' } })
    expect(screen.queryByRole('button', { name: /Lãnh đạo Demo/ })).not.toBeInTheDocument()
    await user.click(screen.getByRole('button', { name: /Điều dưỡng Demo.*đến 07:00/ }))
    await screen.findByRole('textbox', { name: 'Nhập tin nhắn' })
    expect(posted(calls, '/api/v1/chat/direct/u-dd')).toHaveLength(1)
    expect(screen.queryByText(/tin tự chuyển/)).not.toBeInTheDocument()
    await user.click(screen.getByRole('button', { name: 'Tin ưu tiên' }))
    expect(screen.getByText('Sau 5 phút chưa đọc, tin tự chuyển cho người trực còn lại, rồi Trưởng khoa.')).toBeInTheDocument()
  })

  it('người gửi thấy tin đã chuyển cho ai; hết người mà chưa ai đọc thì nhắc gọi điện', async () => {
    const people = [{ fullName: 'Trực Hai Demo', step: 1, read: false }, { fullName: 'Trưởng khoa Demo', step: 2, read: false }]
    mockApi(
      routes({
        [`GET ${T}`]: thread(
          [msg(1, { escalated: true, priority: true }), msg(2, { senderId: 'u-bacsi', priority: true }), msg(3, { senderId: 'u-bacsi', priority: true }), msg(4, { senderId: 'u-bacsi', priority: true })],
          { escalations: [{ messageId: 'm-2', step: 1, people: [{ ...people[0], read: true }] }, { messageId: 'm-3', step: 2, people }, { messageId: 'm-4', step: 2, people: [] }] },
        ),
      }),
    )
    renderApp('/?chat=1')
    await openThreadFromList()
    expect(await screen.findByText('Tự chuyển cho bạn: người nhận trước chưa đọc')).toBeInTheDocument()
    expect(screen.getAllByRole('status').map((s) => s.textContent).filter((t) => t?.includes('huyển'))).toEqual([
      'Chưa đọc nên đã tự chuyển cho: Trực Hai Demo, đã xem. ',
      'Chưa đọc nên đã tự chuyển cho: Trực Hai Demo; Trưởng khoa Demo (Trưởng khoa). Không còn ai để chuyển. Hãy gọi điện thoại.',
      'Chưa đọc, không có người trực khác hay Trưởng khoa để chuyển. Hãy gọi điện thoại.',
    ])
  })

  it('đang mở cuộc trò chuyện thì chỗ tin đã chuyển tự hiện, dù không có tin mới', async () => {
    let polls = 0
    mockApi(
      routes({
        [`GET ${T}`]: () =>
          polls++ === 0
            ? thread([msg(2, { senderId: 'u-bacsi', priority: true })])
            : { ...thread([]), messages: null, escalations: [{ messageId: 'm-2', step: 1, people: [{ fullName: 'Trực Hai Demo', step: 1, read: false }] }] },
      }),
    )
    renderApp('/?chat=1')
    await openThreadFromList()
    expect(await screen.findByText(/tự chuyển cho: Trực Hai Demo/, undefined, { timeout: 6000 })).toBeInTheDocument()
    expect(screen.getAllByText('Tin 2').length).toBeGreaterThan(0)
  }, 15_000)

  it('gọi nhóm cấp cứu: phải ghi nơi, xác nhận mới gọi; lỗi thì gọi lại cùng mã', async () => {
    let fail = true
    const path = '/api/v1/chat/emergency-teams/t-1/call'
    const { calls } = mockApi(
      routes({
        'GET /api/v1/chat/emergency-teams': [{ id: 't-1', name: 'Cấp cứu nội viện (giả lập)', memberCount: 6 }],
        [`POST ${path}`]: () => (fail ? new Response(null, { status: 503 }) : { id: 'c-1' }),
      }),
    )
    const user = userEvent.setup()
    renderApp('/?chat=1')
    await user.click(await screen.findByRole('button', { name: /Gọi nhóm cấp cứu/ }))
    expect(screen.getByRole('button', { name: /Gọi nhóm cấp cứu/ })).toBeDisabled()
    fireEvent.change(screen.getByLabelText('Nơi cần hỗ trợ'), { target: { value: ' Phòng 101 ' } })
    await user.click(screen.getByRole('button', { name: /Gọi nhóm cấp cứu/ }))
    expect(posted(calls, path)).toHaveLength(0)
    await user.click(screen.getByRole('button', { name: 'Không gọi' }))
    await user.click(screen.getByRole('button', { name: /Gọi nhóm cấp cứu/ }))
    await user.click(screen.getByRole('button', { name: /Gọi ngay/ }))
    await waitFor(() => expect(posted(calls, path)).toHaveLength(1))
    fail = false
    await waitFor(() => expect(screen.getByRole('button', { name: /Gọi ngay/ })).not.toHaveClass('ant-btn-loading'))
    await user.click(screen.getByRole('button', { name: /Gọi ngay/ }))
    await screen.findByRole('textbox', { name: 'Nhập tin nhắn' })
    const sent = posted(calls, path)
    expect(sent).toEqual([{ clientId: sent[0].clientId, place: 'Phòng 101' }, { clientId: sent[0].clientId, place: 'Phòng 101' }])
  }, 15_000)

  it('quản trị lập, sửa, xóa nhóm cấp cứu', async () => {
    const { calls } = mockApi({
      ...baseRoutes(adminSession()),
      'GET /api/v1/settings/chat': { enabled: true, retentionDays: 90, teamsDomain: null, allowReveal: false, dayShiftStart: '07:00', nightShiftStart: '19:00', escalateMinutes: 5, criticalEnabled: false, criticalMinutes: 3, officeStart: '07:00', officeEnd: '17:00', leaderRoster: 'Trực lãnh đạo', updatedAtUtc: null },
      'GET /api/v1/chat/emergency-teams/manage': [{ id: 't-1', name: 'Nhóm một', members: [nurse] }],
      'GET /api/v1/chat/people': [nurse, { ...nurse, id: 'u-2', fullName: 'Bác sĩ Hai Demo' }],
      'POST /api/v1/chat/emergency-teams': { id: 't-2' },
      'PUT /api/v1/chat/emergency-teams/t-1': { id: 't-1' },
      'DELETE /api/v1/chat/emergency-teams/t-1': () => noContent(),
    })
    const user = userEvent.setup()
    renderApp('/quan-tri/cau-hinh')
    await user.click(await screen.findByRole('button', { name: 'Thêm nhóm cấp cứu' }))
    const adding = await screen.findByRole('dialog')
    expect(within(adding).getByRole('button', { name: 'Lưu (0 người)' })).toBeDisabled()
    fireEvent.change(within(adding).getByLabelText('Tên nhóm cấp cứu'), { target: { value: 'Nhóm hai' } })
    await user.click(await within(adding).findByRole('button', { name: /Bác sĩ Hai Demo/ }))
    await user.click(within(adding).getByRole('button', { name: 'Lưu (1 người)' }))
    await waitFor(() => expect(posted(calls, '/api/v1/chat/emergency-teams')).toEqual([{ name: 'Nhóm hai', memberIds: ['u-2'] }]))
    await user.click(screen.getByRole('button', { name: 'Sửa nhóm Nhóm một' }))
    const save = await screen.findByRole('button', { name: 'Lưu (1 người)' })
    await user.click(within(save.closest('[role="dialog"]') as HTMLElement).getByRole('button', { name: /Bác sĩ Hai Demo/ }))
    await user.click(screen.getByRole('button', { name: 'Lưu (2 người)' }))
    await waitFor(() => expect(calls.find((c) => c.method === 'PUT')?.body).toEqual({ name: 'Nhóm một', memberIds: ['u-dd', 'u-2'] }))
    await user.click(screen.getByRole('button', { name: 'Xóa nhóm Nhóm một' }))
    await user.click(await screen.findByRole('button', { name: 'Xóa' }))
    await waitFor(() => expect(calls.some((c) => c.method === 'DELETE')).toBe(true))
  }, 15_000)
})

describe('Trả lời, tìm tin (quyết định 154)', () => {
  const scrolled = vi.fn()
  beforeEach(() => {
    scrolled.mockReset()
    // jsdom không có scrollIntoView.
    Element.prototype.scrollIntoView = function (this: Element) {
      scrolled(this.getAttribute('data-sequence'))
    }
  })

  it('trả lời một tin: thấy tin đang trả lời, gửi kèm mã tin, gửi xong hoặc bấm bỏ thì hết', async () => {
    const { calls } = mockApi(routes())
    const user = userEvent.setup()
    renderApp('/')
    const box = await openThread(user)
    await user.click(screen.getAllByRole('button', { name: /^Trả lời tin lúc/ })[0])
    expect(screen.getByText(`Trả lời ${nurse.fullName}`)).toBeInTheDocument()
    expect(box).toHaveFocus()
    await user.click(screen.getByRole('button', { name: 'Bỏ trả lời' }))
    fireEvent.change(box, { target: { value: 'Tin thường' } })
    await user.click(screen.getByRole('button', { name: /Gửi$/ }))
    await waitFor(() => expect(posted(calls, T)).toHaveLength(1))

    await user.click(screen.getAllByRole('button', { name: /^Trả lời tin lúc/ })[0])
    await waitFor(() => expect(box).toBeEnabled())
    fireEvent.change(box, { target: { value: 'Đã rõ' } })
    await user.click(screen.getByRole('button', { name: /Gửi$/ }))
    await waitFor(() => expect(screen.queryByText(`Trả lời ${nurse.fullName}`)).not.toBeInTheDocument())

    await user.click(screen.getAllByRole('button', { name: /^Trả lời tin lúc/ })[0])
    await user.click(screen.getByRole('button', { name: 'Đã nhận' }))
    await waitFor(() => expect(posted(calls, T)).toHaveLength(3))
    expect(posted(calls, T).map((b) => [b.text, b.replyToId])).toEqual([['Tin thường', null], ['Đã rõ', 'm-1'], ['Đã nhận', 'm-1']])
  }, 15_000)

  it('bấm đoạn trích thì tới tin gốc; tin gốc không xem được thì không bấm được', async () => {
    mockApi(
      routes({
        [`GET ${T}`]: thread([
          msg(1),
          msg(2, { replyTo: { sequence: 1, senderName: nurse.fullName, text: 'Tin 1' } }),
          msg(3, { replyTo: { sequence: null, senderName: null, text: 'Tin gốc không còn' } }),
        ]),
      }),
    )
    const user = userEvent.setup()
    renderApp('/')
    await openThread(user)
    expect(screen.getByText('Tin gốc không còn').closest('button')).toBeNull()
    await user.click(screen.getByRole('button', { name: `Tới tin được trả lời của ${nurse.fullName}` }))
    expect(scrolled.mock.calls).toEqual([['1']])

    // Gửi xong thì về tin mới nhất.
    const log = screen.getByRole('log')
    log.scrollTop = -500
    expect(document.querySelector('.chat-target')).not.toBeNull()
    fireEvent.change(screen.getByRole('textbox', { name: 'Nhập tin nhắn' }), { target: { value: 'Đã xem' } })
    await user.click(screen.getByRole('button', { name: /Gửi$/ }))
    await waitFor(() => expect(log.scrollTop).toBe(0))
    expect(document.querySelector('.chat-target')).toBeNull()
  })

  it('tìm tin cũ: từ tìm nằm trong thân yêu cầu, bấm kết quả thì tải thêm tới tin đó rồi cuộn tới', async () => {
    const found = { id: 'm-20', sequence: 20, senderName: nurse.fullName, sentAtUtc: '2026-12-20T02:00:00Z', text: 'Dời giao ban', matchAt: 4, openTake: 81 }
    const all = Array.from({ length: 100 }, (_, i) => msg(i + 1))
    const { calls } = mockApi(
      routes({
        [`GET ${T}`]: (call: ApiCall) => thread(all.slice(-Number(new URLSearchParams(call.search).get('take')))),
        'POST /api/v1/chat/conversations/c-1/search': { items: [found, { ...found, id: 'm-x', sequence: 2, openTake: null }], hasMore: false, complete: true },
      }),
    )
    const user = userEvent.setup()
    renderApp('/')
    await openThread(user)
    await user.click(screen.getByRole('button', { name: 'Tìm tin trong cuộc trò chuyện' }))
    const box = await screen.findByRole('searchbox', { name: 'Chữ cần tìm trong cuộc trò chuyện' })
    await user.type(box, 'g{Enter}')
    expect(posted(calls, '/api/v1/chat/conversations/c-1/search')).toHaveLength(0)
    await user.type(box, 'iao{Enter}')
    const rows = within(await screen.findByRole('region', { name: 'Kết quả tìm' }))
    expect((await rows.findAllByText('giao'))[0].tagName).toBe('MARK')
    expect(posted(calls, '/api/v1/chat/conversations/c-1/search')).toEqual([{ text: 'giao' }])
    const [open, tooOld] = rows.getAllByRole('button')
    expect(tooOld).toBeDisabled()
    await user.click(open)
    await waitFor(() => expect(scrolled).toHaveBeenCalledWith('20'))
    expect(scrolled).toHaveBeenCalledTimes(1)
    expect(screen.getByText('Tin 20').closest('.chat-target')).not.toBeNull()
  }, 15_000)
})

describe('Kết quả nguy cấp trong Trao đổi nội bộ (quyết định 156)', () => {
  const alarm = (state: 'Waiting' | 'Received', sequence: number) =>
    msg(sequence, { senderId: 'u-bacsi', priority: state === 'Waiting', text: `KẾT QUẢ NGUY CẤP ${sequence}`, critical: { resultId: 'r-1', state, by: state === 'Received' ? 'Điều dưỡng Một Demo' : null, atUtc: state === 'Received' ? '2026-12-25T02:05:00Z' : null } })

  it('hiện khoa đã nhận hay chưa, không cho thu hồi; người không xem được hồ sơ thì không có nút mở', async () => {
    mockApi(routes({ [`GET ${T}`]: thread([alarm('Received', 1), alarm('Waiting', 2)]) }))
    const user = userEvent.setup()
    renderApp('/')
    await openThread(user)
    expect(await screen.findByText('Đã nhận: Điều dưỡng Một Demo, 09:05')).toBeInTheDocument()
    expect(screen.getByText('Khoa chưa xác nhận trong hồ sơ. Trả lời ở đây chưa tính là đã nhận.')).toBeInTheDocument()
    expect(screen.queryByRole('button', { name: /^Thu hồi/ })).not.toBeInTheDocument()
    expect(screen.queryByRole('button', { name: 'Mở hồ sơ' })).not.toBeInTheDocument()
  })

  it('người có quyền bấm Mở hồ sơ thì tới đúng hồ sơ', async () => {
    const { calls } = mockApi(routes({ 'POST /api/v1/auth/refresh': session({ permissions: [Permissions.CriticalReceive] }), [`GET ${T}`]: thread([alarm('Waiting', 1)]) }))
    const user = userEvent.setup()
    renderApp('/')
    await openThread(user)
    await user.click(await screen.findByRole('button', { name: 'Mở hồ sơ' }))
    await waitFor(() => expect(calls.some((c) => c.path === '/api/v1/critical-results/r-1')).toBe(true))
  })
})

describe('Nhắc bác sĩ lập phiếu nhận định (quyết định 181)', () => {
  const reminder = (sequence: number, done: boolean) =>
    msg(sequence, { senderId: 'u-bacsi', priority: true, text: `Tin tự động ${sequence}`, examination: { patientId: 'p-1', done } })

  it('bác sĩ bấm Lập phiếu nhận định thì tới trang lập phiếu bác sĩ của người bệnh đó; đã có phiếu thì chỉ ghi chú', async () => {
    mockApi(
      routes({
        'POST /api/v1/auth/refresh': session({ permissions: [Permissions.AssessmentsRecordDoctor] }),
        [`GET ${T}`]: thread([reminder(1, true), reminder(2, false)]),
      }),
    )
    const user = userEvent.setup()
    renderApp('/')
    await openThread(user)
    expect(await screen.findByText('Đã có phiếu nhận định của bác sĩ')).toBeInTheDocument()
    await user.click(screen.getByRole('button', { name: 'Lập phiếu nhận định' }))
    expect(await screen.findByRole('heading', { name: /bác sĩ/i })).toBeInTheDocument()
  })

  it('người không lập được phiếu bác sĩ thì không có nút', async () => {
    mockApi(routes({ [`GET ${T}`]: thread([reminder(1, false)]) }))
    const user = userEvent.setup()
    renderApp('/')
    await openThread(user)
    expect(await screen.findByText('Tin tự động 1')).toBeInTheDocument()
    expect(screen.queryByRole('button', { name: 'Lập phiếu nhận định' })).not.toBeInTheDocument()
  })
})

describe('Nhắc điều dưỡng về phiếu nhận định (quyết định 184)', () => {
  it('phiếu chưa ký thì bấm Mở phiếu tới đúng phiếu; lượt đã có phiếu thì chỉ ghi chú', async () => {
    const { calls } = mockApi(
      routes({
        'POST /api/v1/auth/refresh': session({ permissions: [Permissions.AssessmentsRecord, Permissions.AssessmentsRead] }),
        [`GET ${T}`]: thread([
          msg(1, { senderId: 'u-td', text: 'Nhắc 1', examination: { patientId: 'p-1', done: true, task: 'NurseMissing' } }),
          msg(2, { senderId: 'u-td', text: 'Nhắc 2', examination: { patientId: 'p-1', done: false, task: 'NurseUnsigned', assessmentId: 'a-9' } }),
        ]),
      }),
    )
    const user = userEvent.setup()
    renderApp('/')
    await openThread(user)
    expect(await screen.findByText('Đã có phiếu nhận định của điều dưỡng')).toBeInTheDocument()
    await user.click(screen.getByRole('button', { name: 'Mở phiếu' }))
    await waitFor(() => expect(calls.some((c) => c.path === '/api/v1/outpatient-assessments/a-9')).toBe(true))
  })
})

describe('Đề xuất thời gian ký trong Trao đổi nội bộ (quyết định 182)', () => {
  const proposal = (sequence: number, signingTime: SigningTimeStatus) => msg(sequence, { senderId: 'u-dd', text: `Đề xuất ${sequence}`, signingTime })

  it('người có quyền bấm Mở để duyệt thì tới trang duyệt; bước không thuộc quyền hoặc đã duyệt thì chỉ ghi trạng thái', async () => {
    const { calls } = mockApi(
      routes({
        'POST /api/v1/auth/refresh': session({ permissions: [Permissions.SigningTimeApproveDepartment] }),
        [`GET ${T}`]: thread([proposal(1, 'Approved'), proposal(2, 'PendingPlanning'), proposal(3, 'PendingDepartment')]),
        'GET /api/v1/signing-times': [],
      }),
    )
    const user = userEvent.setup()
    renderApp('/')
    await openThread(user)
    expect(await screen.findByText('Đã duyệt, chờ ký')).toBeInTheDocument()
    expect(screen.getByText('Chờ Phòng KHTH duyệt')).toBeInTheDocument()
    await user.click(screen.getByRole('button', { name: 'Mở để duyệt' }))
    await waitFor(() => expect(calls.some((c) => c.path.startsWith('/api/v1/signing-times'))).toBe(true))
  })
})

describe('Hình đại diện trong Trao đổi nội bộ (quyết định 157)', () => {
  it('đã chọn thì hiện hình, chưa chọn hoặc mã lạ thì chữ viết tắt', async () => {
    const group = conversation({ id: 'c-1', kind: 'Group', title: 'Nhóm thử', other: null })
    mockApi(
      routes({
        'GET /api/v1/chat/conversations': [conversation({ id: 'c-2' }), group],
        'GET /api/v1/avatars': { 'u-dd': 'nu-02', 'u-2': 'nam-99' },
        [`GET ${T}`]: thread([msg(1), msg(2, { senderId: 'u-2', senderName: 'Trần Thị Mẫu' })]),
      }),
    )
    const user = userEvent.setup()
    renderApp('/')
    await openThread(user, 'Nhóm thử')
    const log = await screen.findByRole('log')
    await waitFor(() => expect(log.querySelectorAll('[data-avatar="nu-02"]')).toHaveLength(1))
    expect(within(log).getByText('TM')).toBeInTheDocument()
  })
})

describe('Nút Trao đổi nội bộ (quyết định 158)', () => {
  it.each([
    [0, 'ant-btn-color-purple'],
    [1, 'ant-btn-color-dangerous'],
  ])('%i tin ưu tiên: nền đặc, màu %s', async (priority, color) => {
    mockApi(routes({ 'GET /api/v1/chat/status': { enabled: true, unread: 2, priority, allowReveal: false, escalateMinutes: 5 } }))
    renderApp('/')
    expect(await screen.findByRole('button', { name: /^Trao đổi nội bộ/ })).toHaveClass('ant-btn-variant-solid', color)
  })
})
