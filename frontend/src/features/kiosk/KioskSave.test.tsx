import { QueryClient, QueryClientProvider } from '@tanstack/react-query'
import { act, fireEvent, render, screen, waitFor, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'
import type { TemplateDefinition } from '../../api/consentTemplates'
import {
  KIOSK_REQUEST_TIMEOUT_MS,
  kioskApi,
  kioskKeys,
  type KioskConfig,
  type KioskIdentity,
  type KioskSubmitResult,
} from '../../api/kiosk'
import { Permissions } from '../../auth/permissions'
import { baseRoutes, session } from '../../test/fixtures'
import { json, mockApi, noContent, problem, type ApiCall } from '../../test/mockApi'
import { renderApp } from '../../test/renderApp'
import { SignScreen } from './AnswerScreens'
import { LookupScreen } from './IdentifyScreens'
import { SAVE_UNKNOWN_MESSAGE } from './kioskSession'

// Quyết định 129: kiosk đứng ở "Đang lưu…" sau khi ký. Dữ liệu giả lập, không phải người thật.
const definition: TemplateDefinition = {
  title: 'Phiếu thử lưu',
  signatures: { decision: 'none' },
  sections: [{ blocks: [{ type: 'paragraph', text: 'Nội dung phiếu thử (giả lập).' }] }],
}

const config: KioskConfig = {
  departmentName: 'Khoa Khám bệnh',
  ready: true,
  templates: [{ id: 't-thu', code: 'THU-LUU', name: 'Phiếu thử lưu', definition }],
  statement: { label: 'Lời xác nhận của người ký', required: true, suggestions: ['Tôi đã nghe, hiểu và đồng ý'] },
}

const identity: KioskIdentity = {
  method: 'LookupCode',
  foundRecord: true,
  fullName: 'Nguyễn Văn Giả Lập',
  dateOfBirth: '1985-03-12',
  gender: 'Male',
  citizenIdMasked: '0790******23',
  patientCode: '20249999',
  permanentAddress: null,
  hasAddressOnFile: true,
  hasPhoneNumber: true,
  missingFields: [],
  prefilledSources: [],
}

const submitted = {
  patientName: 'Nguyễn Văn Giả Lập',
  patientCode: '20249999',
  bundleId: 'b-1',
  forms: [{ id: 'f-1', formNo: 'PDT-2026-009901', templateName: 'Phiếu thử lưu', decision: null }],
  signedAtUtc: '2026-12-15T02:00:00Z',
}

const kioskAccount = () =>
  session({
    id: 'u-kiosk',
    userName: 'kiosk.thu',
    fullName: 'Kiosk thử',
    title: null,
    departmentId: 'd-kkb',
    departmentName: 'Khoa Khám bệnh',
    roles: [{ id: 'r-kiosk', code: 'KIOSK', name: 'Kiosk người bệnh' }],
    permissions: [Permissions.KioskUse],
  })

/** Như fetch thật: không có trả lời; yêu cầu bị hủy thì báo AbortError. */
const noAnswer = (call: ApiCall) =>
  new Promise<Response>((_, reject) => {
    call.signal?.addEventListener('abort', () => reject(new DOMException('Đã hủy.', 'AbortError')))
  })

const routes = (submit: unknown) => ({
  ...baseRoutes(kioskAccount()),
  'GET /api/v1/kiosk/config': config,
  'POST /api/v1/kiosk/identify': identity,
  'POST /api/v1/kiosk/submit': submit as object,
})

/** jsdom không vẽ được canvas: giả lập phần vẽ và ảnh xuất ra. */
function mockCanvas() {
  const context = { setTransform: vi.fn(), fillRect: vi.fn(), clearRect: vi.fn(), beginPath: vi.fn(), moveTo: vi.fn(), lineTo: vi.fn(), stroke: vi.fn() }
  vi.spyOn(HTMLCanvasElement.prototype, 'getContext').mockReturnValue(context as never)
  vi.spyOn(HTMLCanvasElement.prototype, 'toDataURL').mockReturnValue('data:image/png;base64,S0lPU0tfS1k=')
  vi.spyOn(HTMLCanvasElement.prototype, 'getBoundingClientRect').mockReturnValue(
    { left: 0, top: 0, right: 600, bottom: 240, width: 600, height: 240, x: 0, y: 0, toJSON: () => ({}) } as DOMRect,
  )
}

/** Nhập số CCCD, ngày sinh bằng bàn phím số của kiosk. */
async function enterCode(user: ReturnType<typeof userEvent.setup>) {
  const press = async (keys: string) => {
    for (const key of keys) {
      await user.click(within(screen.getByRole('group', { name: 'Bàn phím số' })).getByRole('button', { name: key }))
    }
  }
  await press('079085000123')
  await user.click(screen.getByRole('button', { name: 'Ô tiếp' }))
  await press('12031985')
}

/** Ứng dụng vừa render trong test (để gọi queryClient). */
let app: ReturnType<typeof renderApp>

/** Nhập mã, ngày sinh; xác nhận thông tin; ký vào khung. Trả về nút ký. */
async function toSign(user: ReturnType<typeof userEvent.setup>, options?: Parameters<typeof renderApp>[1]) {
  app = renderApp('/kiosk', options)
  await user.click(await screen.findByRole('button', { name: /Nhập mã y tế hoặc số CCCD/ }))
  await enterCode(user)
  await user.click(screen.getByRole('button', { name: 'Lấy thông tin' }))
  await user.click(await screen.findByRole('button', { name: 'Đúng, tiếp tục' }))
  expect(await screen.findByRole('heading', { name: 'Ký tên cho các phiếu' })).toBeInTheDocument()
  sign()
  return screen.getByRole('button', { name: 'Ký xác nhận' })
}

/** Ký một nét đủ dài vào khung ký. */
function sign() {
  const canvas = screen.getByRole('img', { name: /Khung ký tên/ })
  fireEvent.pointerDown(canvas, { clientX: 40, clientY: 120, pointerId: 1, pointerType: 'touch' })
  fireEvent.pointerMove(canvas, { clientX: 220, clientY: 140, pointerId: 1, pointerType: 'touch' })
  fireEvent.pointerUp(canvas, { clientX: 220, clientY: 140, pointerId: 1, pointerType: 'touch' })
}

beforeEach(() => mockCanvas())

afterEach(() => {
  vi.useRealTimers()
  vi.restoreAllMocks()
})

describe('Kiosk lưu phiếu sau khi ký (quyết định 129)', () => {
  it('máy chủ không trả lời: hết 40 giây thì hủy yêu cầu, báo chưa rõ đã lưu hay chưa, mời hỏi nhân viên trước khi ký lại', async () => {
    vi.useFakeTimers({ shouldAdvanceTime: true })
    const user = userEvent.setup({ advanceTimers: vi.advanceTimersByTime })
    // Lần gửi đầu không có trả lời; lần sau (người bệnh ký lại sau khi nhân viên kiểm tra) lưu được.
    let sent = 0
    const { calls } = mockApi(routes((call: ApiCall) => (++sent === 1 ? noAnswer(call) : json(submitted))))
    await user.click(await toSign(user))
    const submits = () => calls.filter((c) => c.path === '/api/v1/kiosk/submit')

    expect(screen.getByRole('button', { name: 'Đang lưu…' })).toBeDisabled()
    // Đang lưu thì không bỏ dở giữa chừng được (như nút Quay lại).
    expect(screen.getByRole('button', { name: 'Làm lại từ đầu' })).toBeDisabled()
    expect(screen.getByRole('button', { name: 'Quay lại' })).toBeDisabled()
    act(() => {
      vi.advanceTimersByTime(KIOSK_REQUEST_TIMEOUT_MS - 1_000)
    })
    // Giây 39: vẫn chờ (hẹn giờ hủy chạy ngay khi tới hạn, nên hạn ngắn hơn thì yêu cầu đã bị hủy ở đây).
    expect(submits()[0].signal?.aborted).toBe(false)
    expect(screen.getByRole('button', { name: 'Đang lưu…' })).toBeInTheDocument()

    act(() => {
      vi.advanceTimersByTime(2_000)
    })
    expect(await screen.findByRole('alert')).toHaveTextContent(SAVE_UNKNOWN_MESSAGE)
    expect(screen.getByRole('button', { name: 'Làm lại từ đầu' })).toBeEnabled()
    // Trình duyệt thôi chờ yêu cầu (không giữ kết nối treo), và thông báo hiện trước lúc kiosk đếm ngược về trang đầu.
    expect(submits()[0].signal?.aborted).toBe(true)
    expect(screen.queryByText(/tự về trang đầu/)).not.toBeInTheDocument()
    // Chữ ký đã được xóa: chạm tiếp vào nút không gửi lại phiếu; muốn gửi lại thì phải ký lại.
    const button = screen.getByRole('button', { name: 'Ký xác nhận' })
    expect(button).toBeDisabled()
    await user.click(button)
    expect(submits()).toHaveLength(1)
    // Nhân viên kiểm tra xong, người bệnh ký lại: gửi lần hai bằng yêu cầu mới (không bị hủy theo lần trước), lưu được.
    sign()
    expect(button).toBeEnabled()
    await user.click(button)
    expect(await screen.findByRole('heading', { name: 'Ông/bà đã ký xong 1 phiếu' })).toBeInTheDocument()
    expect(submits()).toHaveLength(2)
    expect(submits()[1].signal?.aborted).toBe(false)
  })

  it('máy chủ trả lời ở giây thứ 39: vẫn sang màn hình đã ký xong', async () => {
    vi.useFakeTimers({ shouldAdvanceTime: true })
    const user = userEvent.setup({ advanceTimers: vi.advanceTimersByTime })
    let answer: (response: Response) => void = () => {}
    mockApi(routes(() => new Promise<Response>((resolve) => (answer = resolve))))
    await user.click(await toSign(user))

    act(() => {
      vi.advanceTimersByTime(KIOSK_REQUEST_TIMEOUT_MS - 1_000)
    })
    await act(async () => {
      answer(json(submitted))
    })
    expect(await screen.findByRole('heading', { name: 'Ông/bà đã ký xong 1 phiếu' })).toBeInTheDocument()
    expect(screen.queryByRole('alert')).not.toBeInTheDocument()
  })

  it('access token hết hạn lúc lưu và lời làm mới phiên không có trả lời: vẫn thôi chờ sau 40 giây', async () => {
    vi.useFakeTimers({ shouldAdvanceTime: true })
    const user = userEvent.setup({ advanceTimers: vi.advanceTimersByTime })
    let refreshes = 0
    const { calls } = mockApi({
      ...routes(() => problem(401, 'Phiên đăng nhập đã hết hạn.')),
      // Lần đầu (mở kiosk) được; lần sau (làm mới vì 401) không bao giờ trả lời.
      'POST /api/v1/auth/refresh': () => (++refreshes === 1 ? json(kioskAccount()) : new Promise<Response>(() => {})),
    })
    await user.click(await toSign(user))
    await waitFor(() => expect(refreshes).toBe(2))
    expect(screen.getByRole('button', { name: 'Đang lưu…' })).toBeDisabled()

    act(() => {
      vi.advanceTimersByTime(KIOSK_REQUEST_TIMEOUT_MS + 1_000)
    })
    expect(await screen.findByRole('alert')).toHaveTextContent(SAVE_UNKNOWN_MESSAGE)
    expect(screen.getByRole('button', { name: 'Ký xác nhận' })).toBeDisabled()
    expect(calls.filter((c) => c.path === '/api/v1/kiosk/submit')).toHaveLength(1)
  })

  it('kết quả đến sau khi kiosk đã về trang đầu: bỏ qua, người sau không thấy màn hình "đã ký xong" của người trước', async () => {
    vi.useFakeTimers({ shouldAdvanceTime: true })
    const user = userEvent.setup({ advanceTimers: vi.advanceTimersByTime })
    // Máy chủ vẫn trả lời dù trình duyệt đã thôi chờ (bỏ qua tín hiệu hủy).
    let answer: (response: Response) => void = () => {}
    const { calls } = mockApi(routes(() => new Promise<Response>((resolve) => (answer = resolve))))
    const sign = await toSign(user)

    // Kiosk về trang đầu khi đang lưu: lần chạm cuối đã 30 giây trước lúc nút được bấm (lệnh bấm không kèm sự kiện chạm, ví dụ từ
    // dịch vụ hỗ trợ tiếp cận của máy).
    act(() => {
      vi.advanceTimersByTime(30_000)
    })
    fireEvent.click(sign)
    expect(await screen.findByRole('button', { name: 'Đang lưu…' })).toBeDisabled()
    act(() => {
      vi.advanceTimersByTime(31_000)
    })
    await waitFor(() => expect(screen.getByRole('heading', { name: /Xin chào/ })).toBeInTheDocument())
    expect(calls.find((c) => c.path === '/api/v1/kiosk/submit')!.signal?.aborted).toBe(true)

    await act(async () => {
      answer(json(submitted))
      await new Promise((resolve) => setTimeout(resolve, 50))
    })
    expect(screen.getByRole('heading', { name: /Xin chào/ })).toBeInTheDocument()
    expect(screen.queryByText(/đã ký xong/)).not.toBeInTheDocument()
    expect(screen.queryByText('Nguyễn Văn Giả Lập')).not.toBeInTheDocument()
    // Người sau bắt đầu: nút "Làm lại từ đầu" dùng được (màn hình ký đã báo thôi lưu khi đóng lại).
    await user.click(screen.getByRole('button', { name: /Nhập mã y tế hoặc số CCCD/ }))
    expect(screen.getByRole('button', { name: 'Làm lại từ đầu' })).toBeEnabled()
  })

  it.each([
    ['', false],
    [' (StrictMode)', true],
  ])(
    'kết quả lưu tới đúng lúc kiosk về trang đầu, màn hình ký chưa kịp đóng: vẫn bỏ, người sau không thấy màn hình đã ký xong%s',
    async (_, strictMode) => {
      vi.useFakeTimers({ shouldAdvanceTime: true })
      const user = userEvent.setup({ advanceTimers: vi.advanceTimersByTime })
      mockApi(routes(submitted))
      // Kết quả tới lúc nào cũng được, không theo tín hiệu hủy (như trả lời đã trên đường về).
      let finish: (result: KioskSubmitResult) => void = () => {}
      const submit = vi.spyOn(kioskApi, 'submit').mockImplementation(() => new Promise((resolve) => (finish = resolve)))
      const button = await toSign(user, { strictMode })
      act(() => {
        vi.advanceTimersByTime(30_000)
      })
      fireEvent.click(button)
      expect(await screen.findByRole('button', { name: 'Đang lưu…' })).toBeDisabled()

      await act(async () => {
        // Đủ 60 giây không chạm: kiosk về trang đầu. Yêu cầu bị hủy ngay lúc đó, trước khi React kịp vẽ lại, đóng màn hình ký;
        // kết quả tới ngay sau (vẫn trước khi vẽ lại) cũng bị bỏ.
        vi.advanceTimersByTime(31_000)
        expect(submit.mock.calls[0][1]?.aborted).toBe(true)
        finish(submitted)
        await Promise.resolve()
      })
      expect(screen.getByRole('heading', { name: /Xin chào/ })).toBeInTheDocument()
      expect(screen.queryByText(/đã ký xong/)).not.toBeInTheDocument()
      expect(screen.queryByText('Nguyễn Văn Giả Lập')).not.toBeInTheDocument()

      // Lượt sau dùng tín hiệu mới (tín hiệu của lượt trước đã hủy): lấy thông tin, lưu được như thường.
      let abortedWhenSent: boolean | undefined
      submit.mockImplementation((_, signal) => {
        abortedWhenSent = signal?.aborted
        return Promise.resolve(submitted)
      })
      await user.click(screen.getByRole('button', { name: /Nhập mã y tế hoặc số CCCD/ }))
      await enterCode(user)
      await user.click(screen.getByRole('button', { name: 'Lấy thông tin' }))
      await user.click(await screen.findByRole('button', { name: 'Đúng, tiếp tục' }))
      expect(await screen.findByRole('heading', { name: 'Ký tên cho các phiếu' })).toBeInTheDocument()
      sign()
      await user.click(screen.getByRole('button', { name: 'Ký xác nhận' }))
      expect(await screen.findByRole('heading', { name: 'Ông/bà đã ký xong 1 phiếu' })).toBeInTheDocument()
      expect(abortedWhenSent).toBe(false)
    },
  )

  it('nhân viên đăng xuất máy kiosk khi đang lưu: hủy ngay yêu cầu, đóng màn hình người bệnh, rồi về trang đăng nhập', async () => {
    vi.useFakeTimers({ shouldAdvanceTime: true })
    const user = userEvent.setup({ advanceTimers: vi.advanceTimersByTime })
    // Máy chủ trả lời đăng xuất chậm (Wi-Fi chập chờn): kiosk không đợi đăng xuất xong mới kết thúc lượt người bệnh.
    let signedOut = () => {}
    const { calls } = mockApi({
      ...routes(noAnswer),
      'POST /api/v1/auth/logout': () =>
        new Promise<Response>((resolve) => {
          signedOut = () => resolve(noContent())
        }),
    })
    await user.click(await toSign(user))
    expect(screen.getByRole('button', { name: 'Đang lưu…' })).toBeDisabled()

    // Giữ logo 3 giây: hộp dành cho nhân viên.
    const logo = screen.getByRole('button', { name: /Biểu tượng bệnh viện/ })
    const finger = { pointerId: 1, pointerType: 'touch', isPrimary: true }
    fireEvent.pointerDown(logo, finger)
    act(() => {
      vi.advanceTimersByTime(3_000)
    })
    fireEvent.pointerUp(logo, finger)
    const dialog = await screen.findByRole('dialog', { name: 'Dành cho nhân viên' })
    await user.click(within(dialog).getByRole('button', { name: 'Đăng xuất máy kiosk' }))

    // Máy chủ chưa trả lời đăng xuất: yêu cầu lưu đã hủy, màn hình ký của người bệnh đã đóng.
    await waitFor(() => expect(calls.some((c) => c.method === 'POST' && c.path === '/api/v1/auth/logout')).toBe(true))
    expect(calls.find((c) => c.path === '/api/v1/kiosk/submit')!.signal?.aborted).toBe(true)
    expect(screen.queryByRole('heading', { name: 'Ký tên cho các phiếu' })).not.toBeInTheDocument()
    expect(screen.queryByRole('button', { name: 'Đang lưu…' })).not.toBeInTheDocument()
    expect(screen.queryByRole('button', { name: 'Đăng nhập' })).not.toBeInTheDocument()

    act(() => signedOut())
    expect(await screen.findByRole('button', { name: 'Đăng nhập' })).toBeInTheDocument()
  })

  it('máy chủ từ chối (lỗi 4xx): báo lý do như trước, giữ chữ ký, bấm lại được ngay; cuộn tới thông báo', async () => {
    // jsdom không có scrollIntoView: gắn tạm để biết màn hình có cuộn tới thông báo (kiosk cầm ngang phải cuộn mới thấy).
    const scroll = vi.fn()
    HTMLElement.prototype.scrollIntoView = scroll
    try {
      const user = userEvent.setup()
      mockApi(routes(() => problem(400, 'Ảnh chữ ký không hợp lệ.')))
      await user.click(await toSign(user))

      const alert = await screen.findByRole('alert')
      expect(alert).toHaveTextContent('Ảnh chữ ký không hợp lệ.')
      expect(screen.getByRole('button', { name: 'Ký xác nhận' })).toBeEnabled()
      expect(scroll).toHaveBeenCalledWith({ block: 'nearest' })
      expect(scroll.mock.contexts).toContain(alert)
    } finally {
      delete (HTMLElement.prototype as Partial<HTMLElement>).scrollIntoView
    }
  })

  it.each([
    ['JSON rỗng', () => json({})],
    ['không có nội dung (204)', () => noContent()],
    ['trang HTML của thiết bị mạng', () => new Response('<html>Wi-Fi</html>', { status: 200, headers: { 'Content-Type': 'text/html' } })],
  ])('máy chủ trả 2xx không đúng dạng (%s): báo chưa rõ kết quả, không mở màn hình đã ký xong, phải ký lại', async (_, answer) => {
    const user = userEvent.setup()
    const { calls } = mockApi(routes(answer))
    await user.click(await toSign(user))

    expect(await screen.findByRole('alert')).toHaveTextContent(SAVE_UNKNOWN_MESSAGE)
    expect(screen.queryByText(/đã ký xong/)).not.toBeInTheDocument()
    expect(screen.getByRole('heading', { name: 'Ký tên cho các phiếu' })).toBeInTheDocument()
    expect(screen.getByRole('button', { name: 'Ký xác nhận' })).toBeDisabled()
    expect(calls.filter((c) => c.path === '/api/v1/kiosk/submit')).toHaveLength(1)
  })

  it.each([
    ['cổng trung gian báo lỗi (502 của ARR)', () => new Response('<html>502 - Bad Gateway</html>', { status: 502, headers: { 'Content-Type': 'text/html' } })],
    ['lỗi hệ thống của máy chủ (500, ví dụ CSDL bị khóa quá 30 giây)', () => problem(500, 'Đã xảy ra lỗi hệ thống')],
    [
      'mất kết nối giữa chừng',
      () => {
        throw new TypeError('Failed to fetch')
      },
    ],
  ])('%s: chưa rõ đã lưu hay chưa, mời hỏi nhân viên, phải ký lại mới gửi lại được', async (_, answer) => {
    const user = userEvent.setup()
    const { calls } = mockApi(routes(answer))
    await user.click(await toSign(user))

    expect(await screen.findByRole('alert')).toHaveTextContent(SAVE_UNKNOWN_MESSAGE)
    const button = screen.getByRole('button', { name: 'Ký xác nhận' })
    expect(button).toBeDisabled()
    await user.click(button)
    expect(calls.filter((c) => c.path === '/api/v1/kiosk/submit')).toHaveLength(1)
    sign()
    expect(button).toBeEnabled()
  })

  it('máy chủ đang bảo trì (503): chưa nhận xử lý nên giữ chữ ký, báo như trước; màn hình bảo trì che kiosk', async () => {
    const user = userEvent.setup()
    const { calls } = mockApi({
      ...routes(() => problem(503, 'Hệ thống đang bảo trì.', { code: 'system.maintenance' })),
      'GET /api/v1/maintenance': { enabled: true, reason: 'Nâng cấp (giả lập)', expectedEndAtUtc: null },
    })
    await user.click(await toSign(user))

    expect(await screen.findByText(/Hệ thống đang bảo trì/)).toBeInTheDocument()
    // Kiosk nằm dưới màn hình bảo trì (không bị gỡ): hết bảo trì thì người bệnh bấm lại được ngay, không phải ký lại.
    expect(await screen.findByText('Máy đang gặp sự cố kết nối. Mời ông/bà thử lại hoặc đến quầy tiếp đón.')).toBeInTheDocument()
    expect(screen.queryByText(SAVE_UNKNOWN_MESSAGE)).not.toBeInTheDocument()
    expect(screen.getByRole('button', { name: 'Ký xác nhận', hidden: true })).toBeEnabled()
    expect(calls.filter((c) => c.path === '/api/v1/kiosk/submit')).toHaveLength(1)
  })

  it('lấy thông tin không có trả lời: hết 40 giây thì báo sự cố kết nối, bấm lại được', async () => {
    vi.useFakeTimers({ shouldAdvanceTime: true })
    const user = userEvent.setup({ advanceTimers: vi.advanceTimersByTime })
    const { calls } = mockApi({ ...routes(submitted), 'POST /api/v1/kiosk/identify': noAnswer })
    renderApp('/kiosk')
    await user.click(await screen.findByRole('button', { name: /Nhập mã y tế hoặc số CCCD/ }))
    await enterCode(user)
    await user.click(screen.getByRole('button', { name: 'Lấy thông tin' }))
    expect(screen.getByRole('button', { name: 'Đang lấy thông tin…' })).toBeDisabled()

    act(() => {
      vi.advanceTimersByTime(KIOSK_REQUEST_TIMEOUT_MS - 1_000)
    })
    expect(calls.find((c) => c.path === '/api/v1/kiosk/identify')!.signal?.aborted).toBe(false)
    act(() => {
      vi.advanceTimersByTime(2_000)
    })
    expect(await screen.findByRole('alert')).toHaveTextContent('Máy đang gặp sự cố kết nối.')
    expect(screen.getByRole('button', { name: 'Lấy thông tin' })).toBeEnabled()
    expect(calls.find((c) => c.path === '/api/v1/kiosk/identify')!.signal?.aborted).toBe(true)
  })

  it('kết quả lấy thông tin đến sau khi kiosk đã về trang đầu: bỏ qua, người sau không thấy thông tin của người trước', async () => {
    vi.useFakeTimers({ shouldAdvanceTime: true })
    const user = userEvent.setup({ advanceTimers: vi.advanceTimersByTime })
    let answer: (response: Response) => void = () => {}
    const { calls } = mockApi({
      ...routes(submitted),
      'POST /api/v1/kiosk/identify': () => new Promise<Response>((resolve) => (answer = resolve)),
    })
    renderApp('/kiosk')
    await user.click(await screen.findByRole('button', { name: /Nhập mã y tế hoặc số CCCD/ }))
    await enterCode(user)

    act(() => {
      vi.advanceTimersByTime(30_000)
    })
    fireEvent.click(screen.getByRole('button', { name: 'Lấy thông tin' }))
    act(() => {
      vi.advanceTimersByTime(31_000)
    })
    await waitFor(() => expect(screen.getByRole('heading', { name: /Xin chào/ })).toBeInTheDocument())
    // Màn hình đóng thì hủy luôn yêu cầu (mới chờ 31 giây, chưa tới hạn 40 giây).
    expect(calls.find((c) => c.path === '/api/v1/kiosk/identify')!.signal?.aborted).toBe(true)

    await act(async () => {
      answer(json(identity))
      await new Promise((resolve) => setTimeout(resolve, 50))
    })
    expect(screen.getByRole('heading', { name: /Xin chào/ })).toBeInTheDocument()
    expect(screen.queryByText(/Đây có phải thông tin/)).not.toBeInTheDocument()
    expect(screen.queryByText(/NGUYỄN VĂN GIẢ LẬP/i)).not.toBeInTheDocument()
  })

  it('kết quả lấy thông tin tới đúng lúc kiosk về trang đầu (quét thẻ không tính là chạm): vẫn bỏ, người sau không thấy thông tin', async () => {
    vi.useFakeTimers({ shouldAdvanceTime: true })
    const user = userEvent.setup({ advanceTimers: vi.advanceTimersByTime })
    mockApi(routes(submitted))
    let finish: (found: KioskIdentity) => void = () => {}
    const identify = vi.spyOn(kioskApi, 'identify').mockImplementation(() => new Promise((resolve) => (finish = resolve)))
    renderApp('/kiosk')
    await user.click(await screen.findByRole('button', { name: /Nhập mã y tế hoặc số CCCD/ }))
    await enterCode(user)
    act(() => {
      vi.advanceTimersByTime(30_000)
    })
    fireEvent.click(screen.getByRole('button', { name: 'Lấy thông tin' }))
    expect(screen.getByRole('button', { name: 'Đang lấy thông tin…' })).toBeDisabled()

    await act(async () => {
      vi.advanceTimersByTime(31_000)
      expect(identify.mock.calls[0][1]?.aborted).toBe(true)
      finish(identity)
      await Promise.resolve()
    })
    expect(screen.getByRole('heading', { name: /Xin chào/ })).toBeInTheDocument()
    expect(screen.queryByText(/Đây có phải thông tin/)).not.toBeInTheDocument()
    expect(screen.queryByText(/NGUYỄN VĂN GIẢ LẬP/i)).not.toBeInTheDocument()
  })

  it('tải lại cấu hình kiosk bị lỗi khi đang lưu (mạng chập chờn): vẫn ở màn hình ký, lưu xong sang màn hình đã ký xong; về trang đầu mới báo kiosk chưa dùng được', async () => {
    const user = userEvent.setup()
    let configFails = false
    let answer: (response: Response) => void = () => {}
    mockApi({
      ...routes(() => new Promise<Response>((resolve) => (answer = resolve))),
      'GET /api/v1/kiosk/config': () => (configFails ? problem(500, 'Lỗi giả lập.') : json(config)),
    })
    await user.click(await toSign(user))
    expect(screen.getByRole('button', { name: 'Đang lưu…' })).toBeDisabled()

    configFails = true
    await act(() => app.queryClient.refetchQueries({ queryKey: kioskKeys.config }))
    expect(app.queryClient.getQueryState(kioskKeys.config)?.status).toBe('error')
    expect(screen.getByRole('heading', { name: 'Ký tên cho các phiếu' })).toBeInTheDocument()
    expect(screen.getByRole('button', { name: 'Đang lưu…' })).toBeDisabled()

    await act(async () => {
      answer(json(submitted))
    })
    expect(await screen.findByRole('heading', { name: 'Ông/bà đã ký xong 1 phiếu' })).toBeInTheDocument()
    await user.click(screen.getByRole('button', { name: 'Về trang đầu' }))
    expect(await screen.findByRole('heading', { name: 'Kiosk tạm chưa dùng được' })).toBeInTheDocument()
  })

  it('lưu được: sang màn hình đã ký xong như trước', async () => {
    const user = userEvent.setup()
    mockApi(routes(submitted))
    await user.click(await toSign(user))

    expect(await screen.findByRole('heading', { name: 'Ông/bà đã ký xong 1 phiếu' })).toBeInTheDocument()
    expect(screen.getByText('PDT-2026-009901')).toBeInTheDocument()
  })
})

// Màn hình ký, màn hình lấy thông tin tự hủy yêu cầu của mình khi đóng, kể cả khi không nằm trong trang kiosk (không có tín hiệu
// của lượt người bệnh): trang kiosk hủy theo lượt, màn hình hủy theo chính nó, mất một trong hai vẫn không nhận kết quả về muộn.
describe('Màn hình ký, màn hình lấy thông tin đóng lại khi yêu cầu còn chạy (quyết định 129)', () => {
  it('màn hình ký đóng khi đang lưu: hủy yêu cầu, báo hết bận, kết quả về sau bị bỏ', async () => {
    let finish: (result: KioskSubmitResult) => void = () => {}
    const submit = vi.spyOn(kioskApi, 'submit').mockImplementation(() => new Promise((resolve) => (finish = resolve)))
    const onDone = vi.fn()
    const onBusyChange = vi.fn()
    // Khung ký đọc ảnh khung chữ ký của bệnh viện qua TanStack Query (máy chủ giả lập).
    mockApi(routes(submitted))
    const view = render(
      <QueryClientProvider client={new QueryClient({ defaultOptions: { queries: { retry: false } } })}>
        <SignScreen
          config={config}
          signerName="Nguyễn Văn Giả Lập"
          request={{ method: 'LookupCode', citizenId: '079085000123', dateOfBirth: '1985-03-12' }}
          phone=""
          answers={{}}
          decisions={{}}
          prefilled={new Set()}
          onBack={vi.fn()}
          onDone={onDone}
          onBusyChange={onBusyChange}
        />
      </QueryClientProvider>,
    )
    sign()
    fireEvent.click(screen.getByRole('button', { name: 'Ký xác nhận' }))
    expect(onBusyChange).toHaveBeenLastCalledWith(true)
    const signal = submit.mock.calls[0][1]
    expect(signal?.aborted).toBe(false)

    view.unmount()
    expect(signal?.aborted).toBe(true)
    expect(onBusyChange).toHaveBeenLastCalledWith(false)
    await act(async () => {
      finish(submitted)
    })
    expect(onDone).not.toHaveBeenCalled()
  })

  it('màn hình lấy thông tin đóng khi đang chờ: hủy yêu cầu, kết quả về sau bị bỏ', async () => {
    const user = userEvent.setup()
    let finish: (found: KioskIdentity) => void = () => {}
    const identify = vi.spyOn(kioskApi, 'identify').mockImplementation(() => new Promise((resolve) => (finish = resolve)))
    const onIdentified = vi.fn()
    const view = render(<LookupScreen onIdentified={onIdentified} onBack={vi.fn()} />)
    await enterCode(user)
    await user.click(screen.getByRole('button', { name: 'Lấy thông tin' }))
    const signal = identify.mock.calls[0][1]
    expect(signal?.aborted).toBe(false)

    view.unmount()
    expect(signal?.aborted).toBe(true)
    await act(async () => {
      finish(identity)
    })
    expect(onIdentified).not.toHaveBeenCalled()
  })
})
