import { QueryClient, QueryClientProvider } from '@tanstack/react-query'
import { act, fireEvent, render, screen, waitFor, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import type { ComponentProps } from 'react'
import { afterEach, beforeEach, describe, expect, it, vi, type Mock } from 'vitest'
import type { TemplateDefinition } from '../../api/consentTemplates'
import {
  KIOSK_REQUEST_TIMEOUT_MS,
  kioskKeys,
  type KioskConfig,
  type KioskIdentity,
  type KioskSubmitRequest,
} from '../../api/kiosk'
import { Permissions } from '../../auth/permissions'
import {
  ANDROID_TABLET_UA,
  asUserAgent,
  FAKE_FINGERPRINT_PNG,
  helperCalls,
  helperCapture,
  helperReady,
  installLoopbackPermission,
  IPAD_UA,
  loopbackQueries,
  OTHER_FINGERPRINT_PNG,
  removePermissions,
  waitingForFinger,
  WINDOWS_KIOSK_UA,
} from '../../test/fakeFingerprint'
import { baseRoutes, session } from '../../test/fixtures'
import { json, mockApi, problem, type ApiCall } from '../../test/mockApi'
import { renderApp } from '../../test/renderApp'
import { helperPermissionGranted } from '../fingerprint/fingerprintHelper'
import { FINGERPRINT_HELPER_ORIGIN } from '../fingerprint/fingerprintOrigin'
import { SignScreen } from './AnswerScreens'
import { KioskFingerprintStatus } from './KioskFingerprintStatus'
import { SAVE_UNKNOWN_MESSAGE } from './kioskSession'

// Quyết định 130: điểm chỉ thay chữ ký trên kiosk Windows có máy đọc vân tay. Dữ liệu, ảnh vân tay đều giả lập.
const definition = (title: string): TemplateDefinition => ({
  title,
  signatures: { decision: 'none' },
  sections: [{ blocks: [{ type: 'paragraph', text: 'Nội dung phiếu thử (giả lập).' }] }],
})

/** Như máy chủ gửi: từng đoạn của câu đồng ý, không kèm số thứ tự (kiosk tự đánh số như Phụ lục A). */
const CONSENT_V1 = {
  consentVersion: '1',
  consentTitle: 'Đồng ý lấy dấu vân tay để điểm chỉ',
  consentParagraphs: [
    'Ông/bà có thể điểm chỉ thay cho chữ ký (câu đồng ý giả lập).',
    'Điểm chỉ là tự nguyện; ông/bà có thể bấm “Ký tay thay” (câu đồng ý giả lập).',
    'Bấm “Tôi đồng ý” nghĩa là ông/bà đồng ý cho chụp, lưu và in ảnh dấu vân tay (câu đồng ý giả lập).',
  ],
}

const CONSENT_V2 = {
  consentVersion: '2',
  consentTitle: 'Đồng ý lấy dấu vân tay (bản mới)',
  consentParagraphs: ['Câu đồng ý phiên bản 2 (giả lập).'],
}

/** Cấu hình kiosk như hiện nay (chưa có điểm chỉ). */
const baseConfig: KioskConfig = {
  departmentName: 'Khoa Khám bệnh',
  ready: true,
  templates: [
    { id: 't-mot', code: 'THU-DC1', name: 'Phiếu thử điểm chỉ 1', definition: definition('Phiếu thử điểm chỉ 1') },
    { id: 't-hai', code: 'THU-DC2', name: 'Phiếu thử điểm chỉ 2', definition: definition('Phiếu thử điểm chỉ 2') },
  ],
  statement: { label: 'Lời xác nhận của người ký', required: true, suggestions: ['Tôi đã nghe, hiểu và đồng ý', 'Tôi đồng ý'] },
}

const config: KioskConfig = { ...baseConfig, fingerprint: CONSENT_V1 }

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
  forms: [
    { id: 'f-1', formNo: 'PDT-2026-009911', templateName: 'Phiếu thử điểm chỉ 1', decision: null },
    { id: 'f-2', formNo: 'PDT-2026-009912', templateName: 'Phiếu thử điểm chỉ 2', decision: null },
  ],
  signedAtUtc: '2026-12-16T02:00:00Z',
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

type Route = object | ((call: ApiCall) => unknown)

/** Máy chủ và chương trình điểm chỉ giả lập; `overrides` thay từng đường dẫn. */
const routes = (overrides: Record<string, Route> = {}) => ({
  ...baseRoutes(kioskAccount()),
  'GET /api/v1/kiosk/config': config,
  'POST /api/v1/kiosk/identify': identity,
  'POST /api/v1/kiosk/submit': submitted,
  'GET /v1/status': helperReady,
  'POST /v1/capture': helperCapture(),
  ...overrides,
})

/** Chương trình điểm chỉ trả lỗi `{ error }` như giao kèo 1. */
const helperReply = (body: unknown, status: number) => () => json(body, status)

/**
 * Lỗi 400 đúng dạng máy chủ trả (Error.ValidationField → ValidationProblemDetails): tiêu đề chung “Dữ liệu không hợp lệ.”, mã
 * `validation`, câu báo người bệnh nằm ở trường trong `errors`.
 */
const validationProblem = (field: string, message: string) =>
  problem(400, 'Dữ liệu không hợp lệ.', { code: 'validation', traceId: '00-gia-lap-00', errors: { [field]: [message] } })

/** Như fetch thật: không có trả lời; yêu cầu bị hủy thì báo AbortError. */
const noAnswer = (call: ApiCall) =>
  new Promise<Response>((_, reject) => {
    call.signal?.addEventListener('abort', () => reject(new DOMException('Đã hủy.', 'AbortError')))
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

/** Ký một nét đủ dài vào khung ký. */
function sign() {
  const canvas = screen.getByRole('img', { name: /Khung ký tên/ })
  fireEvent.pointerDown(canvas, { clientX: 40, clientY: 120, pointerId: 1, pointerType: 'touch' })
  fireEvent.pointerMove(canvas, { clientX: 220, clientY: 140, pointerId: 1, pointerType: 'touch' })
  fireEvent.pointerUp(canvas, { clientX: 220, clientY: 140, pointerId: 1, pointerType: 'touch' })
}

type User = ReturnType<typeof userEvent.setup>

/** Từ trang đầu: nhập số CCCD, ngày sinh bằng bàn phím số của kiosk; xác nhận thông tin; tới màn hình ký. */
async function lookup(user: User) {
  await user.click(await screen.findByRole('button', { name: /Nhập mã y tế hoặc số CCCD/ }))
  const press = async (keys: string) => {
    for (const key of keys) {
      await user.click(within(screen.getByRole('group', { name: 'Bàn phím số' })).getByRole('button', { name: key }))
    }
  }
  await press('079085000123')
  await user.click(screen.getByRole('button', { name: 'Ô tiếp' }))
  await press('12031985')
  await user.click(screen.getByRole('button', { name: 'Lấy thông tin' }))
  await user.click(await screen.findByRole('button', { name: 'Đúng, tiếp tục' }))
  expect(await screen.findByRole('heading', { name: 'Ký tên cho các phiếu' })).toBeInTheDocument()
}

/** Mở trang kiosk rồi đi tới màn hình ký. */
async function toSign(user: User) {
  const app = renderApp('/kiosk')
  await lookup(user)
  return app
}

/** Từ màn hình ký: bấm "Điểm chỉ thay chữ ký", đồng ý, tới bước lấy dấu. */
async function toCapture(user: User) {
  await user.click(await screen.findByRole('button', { name: 'Điểm chỉ thay chữ ký' }))
  await user.click(await screen.findByRole('button', { name: 'Tôi đồng ý' }))
  expect(await screen.findByRole('heading', { name: 'Điểm chỉ cho các phiếu' })).toBeInTheDocument()
}

/** Bấm "Lấy dấu" (hoặc "Lấy lại") và chờ ảnh vừa lấy hiện ra. */
async function takeFingerprint(user: User, button = 'Lấy dấu') {
  await user.click(screen.getByRole('button', { name: button }))
  return screen.findByRole('img', { name: 'Dấu vân tay vừa lấy' })
}

const submitCalls = (calls: ApiCall[]) => calls.filter((c) => c.path === '/api/v1/kiosk/submit')
const configCalls = (calls: ApiCall[]) => calls.filter((c) => c.path === '/api/v1/kiosk/config')
const statusCalls = (calls: ApiCall[]) => helperCalls(calls).filter((c) => c.path === '/v1/status')
const captureCalls = (calls: ApiCall[]) => helperCalls(calls).filter((c) => c.path === '/v1/capture')
const confirmButton = () => screen.getByRole('button', { name: /^Xác nhận bằng điểm chỉ/ })
const preview = () => screen.queryByRole('img', { name: 'Dấu vân tay vừa lấy' })
const bodyOf = (call: ApiCall) => call.body as KioskSubmitRequest

/** Màn hình ký đứng riêng (ngoài trang kiosk, không có lượt người bệnh). */
function renderSign(cfg: KioskConfig, props: Partial<ComponentProps<typeof SignScreen>> = {}) {
  return render(
    <QueryClientProvider client={new QueryClient({ defaultOptions: { queries: { retry: false } } })}>
      <SignScreen
        config={cfg}
        signerName="Nguyễn Văn Giả Lập"
        request={{ method: 'LookupCode', citizenId: '079085000123', dateOfBirth: '1985-03-12' }}
        phone=""
        answers={{}}
        decisions={{}}
        prefilled={new Set()}
        onBack={vi.fn()}
        onDone={vi.fn()}
        {...props}
      />
    </QueryClientProvider>,
  )
}

/** Chờ các lời hứa đang chạy (hỏi quyền, gọi chương trình điểm chỉ giả lập) xong hết. */
const settle = () =>
  act(async () => {
    await new Promise((resolve) => setTimeout(resolve, 30))
  })

/** Nhân viên giữ biểu tượng bệnh viện 3 giây (cần đồng hồ giả): hộp dành cho nhân viên. */
async function openStaffDialog() {
  const logo = screen.getByRole('button', { name: /Biểu tượng bệnh viện/ })
  const finger = { pointerId: 1, pointerType: 'touch', isPrimary: true }
  fireEvent.pointerDown(logo, finger)
  act(() => {
    vi.advanceTimersByTime(3_000)
  })
  fireEvent.pointerUp(logo, finger)
  return screen.findByRole('dialog', { name: 'Dành cho nhân viên' })
}

let permission: ReturnType<typeof installLoopbackPermission>

beforeEach(() => {
  mockCanvas()
  asUserAgent(WINDOWS_KIOSK_UA)
  permission = installLoopbackPermission('granted')
})

afterEach(() => {
  removePermissions()
  vi.useRealTimers()
  vi.restoreAllMocks()
})

/**
 * Một trường hợp kiosk chưa điểm chỉ được: cách dựng, số lần hỏi quyền, số lần hỏi trạng thái máy đọc, và ở màn hình ngang khung ký
 * có thấp lại không (trình duyệt đã được phép kết nối máy kiosk thì khung thấp dù không có nút).
 */
type GateFailure = [
  name: string,
  arrange: () => { cfg?: KioskConfig; status?: Route } | void,
  permissionQueries: number,
  statusRequests: number,
  cappedInLandscape: boolean,
]

const gateFailures: GateFailure[] = [
  ['máy chủ chưa bật điểm chỉ', () => ({ cfg: { ...baseConfig, fingerprint: null } }), 0, 0, false],
  ['máy tính bảng Android', () => asUserAgent(ANDROID_TABLET_UA), 0, 0, false],
  ['iPad', () => asUserAgent(IPAD_UA), 0, 0, false],
  [
    'trình duyệt chưa được phép kết nối máy kiosk (chưa có chính sách)',
    () => {
      permission = installLoopbackPermission('prompt')
    },
    1,
    0,
    false,
  ],
  [
    'trình duyệt chặn kết nối máy kiosk',
    () => {
      permission = installLoopbackPermission('denied')
    },
    1,
    0,
    false,
  ],
  [
    'trình duyệt không biết tên quyền',
    () => {
      permission = installLoopbackPermission('throws')
    },
    2,
    0,
    false,
  ],
  ['chương trình điểm chỉ khác giao kèo', () => ({ status: { ...helperReady, contract: 2 } }), 1, 1, true],
  ['chưa cắm máy đọc', () => ({ status: { ...helperReady, ready: false, reader: null, problem: 'reader_missing' } }), 1, 1, true],
  ['không kết nối được chương trình điểm chỉ', () => ({ status: () => Promise.reject(new TypeError('Failed to fetch')) }), 1, 1, true],
]

/** HTML của màn hình ký đứng riêng, sau khi mọi việc kiểm tra đã xong. */
async function signScreenHtml(
  cfg: KioskConfig,
  ready?: () => Promise<unknown>,
  props: Partial<ComponentProps<typeof SignScreen>> = {},
) {
  const view = renderSign(cfg, props)
  await ready?.()
  await settle()
  const html = view.container.innerHTML
  view.unmount()
  return html
}

describe('nút “Điểm chỉ thay chữ ký” chỉ có khi kiosk điểm chỉ được (quyết định 130)', () => {
  it('kiosk Windows đủ điều kiện: dưới khung ký có thêm nút; ký tay vẫn là mặc định; gọi chương trình điểm chỉ không cookie, không token', async () => {
    const user = userEvent.setup()
    const { calls } = mockApi(routes())
    await toSign(user)

    const offer = await screen.findByRole('button', { name: 'Điểm chỉ thay chữ ký' })
    expect(screen.getByRole('img', { name: /Khung ký tên/ })).toBeInTheDocument()
    // Nút nằm dưới khung ký.
    expect(screen.getByRole('img', { name: /Khung ký tên/ }).compareDocumentPosition(offer) & Node.DOCUMENT_POSITION_FOLLOWING).toBeTruthy()
    // Hỏi quyền (không bao giờ hiện hộp hỏi quyền) lúc bắt đầu lượt, để biết cỡ khung ký trước khi mở màn hình ký, và một lần khi
    // mở màn hình ký, rồi mới hỏi trạng thái máy đọc.
    expect(loopbackQueries(permission).map(([d]) => d.name)).toEqual(['loopback-network', 'loopback-network'])
    expect(helperCalls(calls).map((c) => `${c.method} ${c.origin}${c.path}`)).toEqual([`GET ${FINGERPRINT_HELPER_ORIGIN}/v1/status`])
    const [status] = helperCalls(calls)
    expect(status.credentials).toBe('omit')
    expect(status.headers).toEqual({})
    // Yêu cầu tới máy chủ vẫn như trước (có phiên đăng nhập); chương trình điểm chỉ không nhận được gì của phiên.
    const identify = calls.find((c) => c.path === '/api/v1/kiosk/identify')!
    expect(identify.origin).toBe('http://localhost')
    expect(identify.headers.Authorization).toMatch(/^Bearer /)

    // Ký tay như thường: gửi ảnh chữ ký, không có dấu điểm chỉ.
    sign()
    await user.click(screen.getByRole('button', { name: 'Ký xác nhận cho cả 2 phiếu' }))
    expect(await screen.findByRole('heading', { name: 'Ông/bà đã ký xong 2 phiếu' })).toBeInTheDocument()
    const body = bodyOf(submitCalls(calls)[0])
    expect(body.image).toBe('S0lPU0tfS1k=')
    expect(body).not.toHaveProperty('fingerprint')
    expect(captureCalls(calls)).toHaveLength(0)
  })

  it.each(gateFailures)(
    '%s: không có nút điểm chỉ, màn hình ký giữ y như khi chưa có điểm chỉ',
    async (_, arrange, permissionQueries, statusRequests) => {
      const { cfg = config, status } = arrange() ?? {}
      const { calls } = mockApi(routes(status ? { 'GET /v1/status': status } : {}))
      // Màn hình ký như hiện nay: cấu hình không có điểm chỉ.
      const before = await signScreenHtml(baseConfig)
      const requestsBefore = calls.map((c) => `${c.method} ${c.origin}${c.path}`)
      expect(loopbackQueries(permission)).toHaveLength(0)
      calls.length = 0

      const html = await signScreenHtml(cfg, () =>
        waitFor(() => {
          expect(loopbackQueries(permission)).toHaveLength(permissionQueries)
          expect(helperCalls(calls)).toHaveLength(statusRequests)
        }),
      )
      expect(html).toBe(before)
      expect(html).not.toContain('Điểm chỉ')
      if (statusRequests === 0) {
        // Không hỏi chương trình điểm chỉ thì các yêu cầu giống hệt như khi chưa có điểm chỉ.
        expect(calls.map((c) => `${c.method} ${c.origin}${c.path}`)).toEqual(requestsBefore)
      }
    },
  )

  it('chương trình điểm chỉ quá 2 giây không trả lời: thôi chờ, không có nút, màn hình ký như cũ', async () => {
    vi.useFakeTimers({ shouldAdvanceTime: true })
    const { calls } = mockApi(routes({ 'GET /v1/status': noAnswer }))
    const before = await signScreenHtml(baseConfig)

    const view = renderSign(config)
    await waitFor(() => expect(helperCalls(calls)).toHaveLength(1))
    const [status] = helperCalls(calls)
    act(() => {
      vi.advanceTimersByTime(1_500)
    })
    expect(status.signal?.aborted).toBe(false)
    act(() => {
      vi.advanceTimersByTime(600)
    })
    expect(status.signal?.aborted).toBe(true)
    await settle()
    expect(view.container.innerHTML).toBe(before)
    expect(helperCalls(calls)).toHaveLength(1)
  })

  it('máy tính bảng: cả lượt người bệnh không hỏi quyền kết nối máy kiosk, không gọi 127.0.0.1', async () => {
    asUserAgent(ANDROID_TABLET_UA)
    const user = userEvent.setup()
    const { calls } = mockApi(routes())
    renderApp('/kiosk')
    await user.click(await screen.findByRole('button', { name: /Nhập mã y tế hoặc số CCCD/ }))
    // Máy tính bảng dùng bàn phím của máy (quyết định 128).
    await user.keyboard('079085000123{Enter}12031985{Enter}')
    await user.click(await screen.findByRole('button', { name: 'Đúng, tiếp tục' }))
    expect(await screen.findByRole('heading', { name: 'Ký tên cho các phiếu' })).toBeInTheDocument()
    await settle()
    sign()
    await user.click(screen.getByRole('button', { name: 'Ký xác nhận cho cả 2 phiếu' }))
    expect(await screen.findByRole('heading', { name: 'Ông/bà đã ký xong 2 phiếu' })).toBeInTheDocument()

    expect(screen.queryByText(/Điểm chỉ/)).not.toBeInTheDocument()
    expect(loopbackQueries(permission)).toHaveLength(0)
    expect(helperCalls(calls)).toHaveLength(0)
    expect(calls.every((c) => c.origin === 'http://localhost')).toBe(true)
  })

  it('máy chủ tắt rồi bật lại điểm chỉ lúc người bệnh ở màn hình ký: nút ẩn ngay; bật lại thì phải kiểm tra lại máy đọc mới có nút', async () => {
    const user = userEvent.setup()
    let fingerprintOn = true
    let readerPlugged = true
    const { calls } = mockApi(
      routes({
        'GET /api/v1/kiosk/config': () => json(fingerprintOn ? config : { ...baseConfig, fingerprint: null }),
        'GET /v1/status': () => json(readerPlugged ? helperReady : { ...helperReady, ready: false, reader: null, problem: 'reader_missing' }),
      }),
    )
    const app = await toSign(user)
    expect(await screen.findByRole('button', { name: 'Điểm chỉ thay chữ ký' })).toBeInTheDocument()

    fingerprintOn = false
    await act(() => app.queryClient.refetchQueries({ queryKey: kioskKeys.config }))
    await waitFor(() => expect(screen.queryByRole('button', { name: 'Điểm chỉ thay chữ ký' })).not.toBeInTheDocument())

    // Bật lại, nhưng máy đọc vừa bị rút: kiểm tra lại, không dùng kết quả kiểm tra cũ.
    fingerprintOn = true
    readerPlugged = false
    await act(() => app.queryClient.refetchQueries({ queryKey: kioskKeys.config }))
    await waitFor(() => expect(statusCalls(calls)).toHaveLength(2))
    await settle()
    expect(screen.queryByRole('button', { name: 'Điểm chỉ thay chữ ký' })).not.toBeInTheDocument()
    expect(screen.queryByRole('alert')).not.toBeInTheDocument()
  })
})

describe('kiosk màn hình ngang có thể có nút điểm chỉ: khung ký thấp lại để thấy hết mà không cuộn, cỡ khung chọn khi mở màn hình ký (quyết định 130)', () => {
  /** Chiều cao tối đa của khung ký với 2 phiếu (như `config`). */
  const CAPPED = 'max(160px, calc(100dvh - var(--k) * 1428 - 14px))'
  /** Trang kiosk đã biết (hỏi lúc bắt đầu lượt) trình duyệt cho phép trang kết nối máy kiosk. */
  const allowed = { loopbackGranted: true }
  const pad = () => screen.getByRole<HTMLCanvasElement>('img', { name: /Khung ký tên/ })
  const offer = () => screen.queryByRole('button', { name: 'Điểm chỉ thay chữ ký' })
  const canvasIn = (html: string) => {
    const box = document.createElement('div')
    box.innerHTML = html
    return box.querySelector('canvas')!.outerHTML
  }
  /** Nút điểm chỉ, kể cả khi chỉ là chỗ giữ sẵn (ẩn): truy vấn theo vai trò không thấy chỗ giữ sẵn. */
  const offerOrSlot = () => screen.queryByText('Điểm chỉ thay chữ ký')?.closest('button') ?? null
  /** Chỗ giữ sẵn cho nút điểm chỉ: ẩn mà vẫn chiếm chỗ, không bấm được, không nhận Tab, trình đọc màn hình không đọc. */
  const expectSlot = (slot: HTMLElement | null) => {
    expect(slot).not.toBeNull()
    expect(slot!.style.visibility).toBe('hidden')
    expect(slot).toHaveAttribute('aria-hidden', 'true')
    expect(slot).toBeDisabled()
    expect(slot!.tabIndex).toBe(-1)
    // Đúng chỗ của nút: ngay sau khối ký, trước dòng nhắc.
    expect(slot!.previousElementSibling).toHaveClass('kiosk-signature')
    expect(slot!.nextElementSibling).toHaveClass('kiosk-hint')
  }
  /** HTML của chỗ giữ sẵn cho nút điểm chỉ trong HTML của màn hình ký (đúng một chỗ). */
  const slotIn = (html: string) => {
    const box = document.createElement('div')
    box.innerHTML = html
    const slots = [...box.querySelectorAll('button')].filter((button) => button.textContent === 'Điểm chỉ thay chữ ký')
    expect(slots).toHaveLength(1)
    expectSlot(slots[0])
    return slots[0].outerHTML
  }
  let restoreScreen = () => {}

  /**
   * Màn hình kiosk giả lập: `(orientation: landscape)` khớp khi màn hình ngang; `rotate` xoay màn hình và báo cho trang như trình
   * duyệt (sự kiện change). Các truy vấn khác giữ như test/setup.ts.
   */
  function kioskScreen(landscape: boolean) {
    const original = window.matchMedia
    const listeners = new Set<() => void>()
    let now = landscape
    window.matchMedia = ((query: string) =>
      query === '(orientation: landscape)'
        ? {
            ...original(query),
            matches: now,
            addEventListener: (_: string, listener: () => void) => {
              listeners.add(listener)
            },
            removeEventListener: (_: string, listener: () => void) => {
              listeners.delete(listener)
            },
          }
        : original(query)) as typeof window.matchMedia
    restoreScreen = () => {
      window.matchMedia = original
    }
    return {
      listeners,
      rotate(next: boolean) {
        now = next
        act(() => listeners.forEach((listener) => listener()))
      },
    }
  }

  /**
   * Bố cục của khung ký ở 1366×768 với 2 phiếu như đo trên Chromium: rộng 1296,8px; có chiều cao tối đa thì cao 182,8px, không thì
   * 5:2 (518,72px). jsdom không tính bố cục nên cỡ khung lấy theo style của khung.
   */
  function padLayout() {
    vi.spyOn(HTMLCanvasElement.prototype, 'getBoundingClientRect').mockImplementation(function (this: HTMLCanvasElement) {
      const height = this.style.maxHeight ? 182.8 : 518.72
      return { left: 0, top: 0, right: 1296.8, bottom: height, width: 1296.8, height, x: 0, y: 0, toJSON: () => ({}) } as DOMRect
    })
  }

  afterEach(() => {
    restoreScreen()
    restoreScreen = () => {}
  })

  it('trình duyệt đã được phép (biết trước khi mở màn hình ký): khung ký thấp ngay từ đầu, không chờ chương trình điểm chỉ; nút hiện sau, khung giữ cỡ', async () => {
    kioskScreen(true)
    let answer: (response: Response) => void = () => {}
    const { calls } = mockApi(routes({ 'GET /v1/status': () => new Promise<Response>((resolve) => (answer = resolve)) }))
    renderSign(config, allowed)
    // Lần vẽ đầu tiên, chưa hỏi xong máy đọc, chưa có nút: khung đã thấp (không thấp hơn 160px), vẫn rộng hết chỗ như trước.
    expect(offer()).not.toBeInTheDocument()
    expect(pad().style.maxHeight).toBe(CAPPED)
    expect(pad().style.aspectRatio).toBe('5 / 2')
    expect(pad().style.width).toBe('100%')
    await waitFor(() => expect(statusCalls(calls)).toHaveLength(1))
    expect(pad().style.maxHeight).toBe(CAPPED)

    await act(async () => answer(json(helperReady)))
    expect(await screen.findByRole('button', { name: 'Điểm chỉ thay chữ ký' })).toBeInTheDocument()
    expect(pad().style.maxHeight).toBe(CAPPED)
  })

  it('người bệnh ký ngay khi màn hình ký mở, chương trình điểm chỉ trả lời sau 1,5 giây: nút hiện ra mà khung không đổi cỡ, nét đã ký không méo', async () => {
    vi.useFakeTimers({ shouldAdvanceTime: true })
    const user = userEvent.setup({ advanceTimers: vi.advanceTimersByTime })
    kioskScreen(true)
    padLayout()
    const onDone = vi.fn()
    const { calls } = mockApi(
      routes({ 'GET /v1/status': () => new Promise<Response>((resolve) => setTimeout(() => resolve(json(helperReady)), 1_500)) }),
    )
    renderSign(config, { ...allowed, onDone })
    const canvas = pad()
    const context = canvas.getContext('2d') as unknown as { lineTo: Mock }
    /** Các điểm của nét vừa vẽ lại (điểm ảnh của khung), làm tròn. */
    const drawn = () => context.lineTo.mock.calls.map(([x, y]: number[]) => [Math.round(x), Math.round(y)])

    // Ký một hình vuông 130 × 130 ngay khi màn hình ký hiện, chưa có nút.
    const square = [
      [200, 30],
      [330, 30],
      [330, 160],
      [200, 160],
      [200, 30],
    ]
    const touch = (x: number, y: number) => ({ clientX: x, clientY: y, pointerId: 1, pointerType: 'touch' })
    fireEvent.pointerDown(canvas, touch(200, 30))
    for (const [x, y] of square.slice(1)) {
      fireEvent.pointerMove(canvas, touch(x, y))
    }
    fireEvent.pointerUp(canvas, touch(200, 30))
    expect(offer()).not.toBeInTheDocument()
    const size = [canvas.width, canvas.height]
    expect(size).toEqual([1297, 183])
    expect(drawn().slice(-square.length)).toEqual(square)

    act(() => {
      vi.advanceTimersByTime(1_500)
    })
    expect(await screen.findByRole('button', { name: 'Điểm chỉ thay chữ ký' })).toBeInTheDocument()
    expect(statusCalls(calls)).toHaveLength(1)
    expect(statusCalls(calls)[0].signal?.aborted).toBe(false)

    // Gửi: ảnh vẽ lại theo cỡ khung lúc gửi. Khung vẫn cỡ cũ nên nét nằm đúng chỗ đã ký, hình vuông không bẹt lại.
    context.lineTo.mockClear()
    await user.click(screen.getByRole('button', { name: 'Ký xác nhận cho cả 2 phiếu' }))
    await waitFor(() => expect(onDone).toHaveBeenCalledTimes(1))
    expect([canvas.width, canvas.height]).toEqual(size)
    expect(drawn()).toEqual(square)
  })

  it('chương trình điểm chỉ quá 2 giây không trả lời: khung ký thấp từ đầu, giữ cỡ khi thôi chờ, không có nút', async () => {
    vi.useFakeTimers({ shouldAdvanceTime: true })
    kioskScreen(true)
    const { calls } = mockApi(routes({ 'GET /v1/status': noAnswer }))
    renderSign(config, allowed)
    expect(pad().style.maxHeight).toBe(CAPPED)
    await waitFor(() => expect(statusCalls(calls)).toHaveLength(1))
    act(() => {
      vi.advanceTimersByTime(2_100)
    })
    expect(statusCalls(calls)[0].signal?.aborted).toBe(true)
    await settle()
    expect(offer()).not.toBeInTheDocument()
    expect(pad().style.maxHeight).toBe(CAPPED)
    expectSlot(offerOrSlot())
  })

  it.each([
    ['ngang', true],
    ['dọc', false],
  ] as const)(
    'màn hình %s: chỗ của nút điểm chỉ giữ sẵn từ lúc mở màn hình ký, nút hiện ra đúng chỗ ấy nên khối ký không dịch chỗ dưới nét đang ký',
    async (_, landscape) => {
      kioskScreen(landscape)
      let answer: (response: Response) => void = () => {}
      const { calls } = mockApi(routes({ 'GET /v1/status': () => new Promise<Response>((resolve) => (answer = resolve)) }))
      renderSign(config, allowed)
      // Lần vẽ đầu tiên, chưa hỏi xong máy đọc: chưa có nút, nhưng chỗ của nút đã có (ẩn).
      const slot = offerOrSlot()
      expectSlot(slot)
      expect(offer()).not.toBeInTheDocument()
      await waitFor(() => expect(statusCalls(calls)).toHaveLength(1))
      expect(offerOrSlot()).toBe(slot)
      expectSlot(slot)

      await act(async () => answer(json(helperReady)))
      const button = await screen.findByRole('button', { name: 'Điểm chỉ thay chữ ký' })
      // Chính phần tử ấy hiện ra (không chèn thêm gì vào trang): bấm được, nhận Tab, trình đọc màn hình đọc.
      expect(button).toBe(slot)
      expect(button.style.visibility).toBe('')
      expect(button).not.toHaveAttribute('aria-hidden')
      expect(button).not.toHaveAttribute('tabindex')
      expect(button).toBeEnabled()
    },
  )

  it.each([
    [1, 'max(160px, calc(100dvh - var(--k) * 1310 - 12px))'],
    [2, CAPPED],
    [3, 'max(160px, calc(100dvh - var(--k) * 1546 - 16px))'],
  ])('%i phiếu: mỗi phiếu trong danh sách chiếm thêm chỗ, khung ký thấp lại tương ứng', async (forms, maxHeight) => {
    kioskScreen(true)
    mockApi(routes())
    const templates = [1, 2, 3].map((n) => ({
      id: `t-${n}`,
      code: `THU-DC${n}`,
      name: `Phiếu thử điểm chỉ ${n}`,
      definition: definition(`Phiếu thử điểm chỉ ${n}`),
    }))
    renderSign({ ...config, templates: templates.slice(0, forms) }, allowed)
    expect(pad().style.maxHeight).toBe(maxHeight)
    await screen.findByRole('button', { name: 'Điểm chỉ thay chữ ký' })
    expect(pad().style.maxHeight).toBe(maxHeight)
  })

  it('màn hình dọc (kiosk đứng): trình duyệt được phép, có nút, nhưng khung ký giữ y như trước', async () => {
    kioskScreen(false)
    mockApi(routes())
    const before = canvasIn(await signScreenHtml(baseConfig))
    renderSign(config, allowed)
    await screen.findByRole('button', { name: 'Điểm chỉ thay chữ ký' })
    expect(pad().outerHTML).toBe(before)
    expect(pad().style.maxHeight).toBe('')
  })

  it.each(gateFailures)(
    '%s: màn hình ngang không có nút; chưa được phép thì màn hình ký y như khi chưa có điểm chỉ, đã được phép thì chỉ khung ký thấp lại',
    async (_, arrange, permissionQueries, statusRequests, capped) => {
      const kiosk = kioskScreen(false)
      const { cfg = config, status } = arrange() ?? {}
      const { calls } = mockApi(routes(status ? { 'GET /v1/status': status } : {}))
      // Như hiện nay: chưa có điểm chỉ thì màn hình ngang hay dọc đều như nhau.
      const before = await signScreenHtml(baseConfig)
      kiosk.rotate(true)
      expect(await signScreenHtml(baseConfig)).toBe(before)
      calls.length = 0
      // Quyền kết nối máy kiosk như trình duyệt đang đặt, biết trước khi mở màn hình ký (trang kiosk hỏi lúc bắt đầu lượt).
      const granted = await helperPermissionGranted()
      permission.mockClear()

      const html = await signScreenHtml(
        cfg,
        () =>
          waitFor(() => {
            expect(loopbackQueries(permission)).toHaveLength(permissionQueries)
            expect(helperCalls(calls)).toHaveLength(statusRequests)
          }),
        { loopbackGranted: granted },
      )
      if (capped) {
        // Chương trình điểm chỉ, máy đọc chưa dùng được: không có nút, chỉ khung ký thấp lại và chỗ của nút giữ sẵn (chấp nhận được).
        expect(canvasIn(html)).toContain(`max-height: ${CAPPED};`)
        expect(html.replace(` max-height: ${CAPPED};`, '').replace(slotIn(html), '')).toBe(before)
      } else {
        expect(html).toBe(before)
        expect(html).not.toContain('Điểm chỉ')
        expect(canvasIn(html)).not.toContain('max-height')
      }
    },
  )

  it.each([
    ['chưa có chính sách', 'prompt'],
    ['bị chặn', 'denied'],
  ] as const)(
    'trình duyệt chưa được phép kết nối máy kiosk (%s): máy chủ bật điểm chỉ mà màn hình ký y như khi chưa bật',
    async (_, state) => {
      kioskScreen(true)
      permission = installLoopbackPermission(state)
      const user = userEvent.setup()
      let fingerprintOn = false
      const { calls } = mockApi(
        routes({ 'GET /api/v1/kiosk/config': () => json(fingerprintOn ? config : { ...baseConfig, fingerprint: null }) }),
      )
      const app = await toSign(user)
      await settle()
      const before = screen.getByRole('main').innerHTML
      expect(loopbackQueries(permission)).toHaveLength(0)

      // Máy chủ bật điểm chỉ; người bệnh kế tiếp.
      fingerprintOn = true
      await user.click(screen.getByRole('button', { name: 'Làm lại từ đầu' }))
      await act(() => app.queryClient.refetchQueries({ queryKey: kioskKeys.config }))
      await lookup(user)
      expect(pad().style.maxHeight).toBe('')
      await settle()
      expect(screen.getByRole('main').innerHTML).toBe(before)
      expect(offer()).not.toBeInTheDocument()
      // Hỏi quyền lúc bắt đầu lượt và khi mở màn hình ký; chưa được phép nên không gọi chương trình điểm chỉ.
      expect(loopbackQueries(permission).map(([d]) => d.name)).toEqual(['loopback-network', 'loopback-network'])
      expect(helperCalls(calls)).toHaveLength(0)
    },
  )

  it('trình duyệt chưa trả lời về quyền khi màn hình ký mở: màn hình ký đó giữ khung như trước, kể cả khi nút hiện ra sau; lượt sau khung thấp ngay', async () => {
    kioskScreen(true)
    const user = userEvent.setup()
    // Trình duyệt trả lời câu hỏi quyền chậm: giữ lại các câu trả lời tới khi test cho trả lời (được phép).
    const query = installLoopbackPermission('granted')
    const answerNow = query.getMockImplementation()!
    const held: (() => void)[] = []
    query.mockImplementation(
      (descriptor) => new Promise((resolve) => held.push(() => resolve(answerNow(descriptor)))),
    )
    permission = query
    mockApi(routes())
    await toSign(user)
    expect(pad().style.maxHeight).toBe('')
    // Câu hỏi lúc bắt đầu lượt và câu hỏi của màn hình ký đều đang chờ.
    expect(loopbackQueries(permission)).toHaveLength(2)

    await act(async () => held.splice(0).forEach((release) => release()))
    expect(await screen.findByRole('button', { name: 'Điểm chỉ thay chữ ký' })).toBeInTheDocument()
    expect(pad().style.maxHeight).toBe('')

    // Lượt sau: trang kiosk đã biết trình duyệt được phép, khung thấp ngay khi màn hình ký hiện.
    query.mockImplementation(answerNow)
    await user.click(screen.getByRole('button', { name: 'Làm lại từ đầu' }))
    await lookup(user)
    expect(pad().style.maxHeight).toBe(CAPPED)
    expect(await screen.findByRole('button', { name: 'Điểm chỉ thay chữ ký' })).toBeInTheDocument()
  })

  it('“Ký tay thay” từ bước đồng ý hay bước lấy dấu: về khung ký vẫn thấp như cũ, nút điểm chỉ vẫn còn', async () => {
    kioskScreen(true)
    const user = userEvent.setup()
    mockApi(routes())
    renderSign(config, allowed)
    await user.click(await screen.findByRole('button', { name: 'Điểm chỉ thay chữ ký' }))
    await user.click(screen.getByRole('button', { name: 'Ký tay thay' }))
    expect(offer()).toBeInTheDocument()
    expect(pad().style.maxHeight).toBe(CAPPED)

    await toCapture(user)
    await takeFingerprint(user)
    await user.click(screen.getByRole('button', { name: 'Ký tay thay' }))
    expect(offer()).toBeInTheDocument()
    expect(pad().style.maxHeight).toBe(CAPPED)
  })

  it('máy đọc lỗi khi lấy dấu: về khung ký tay không còn nút, khung giữ cỡ; quay lại rồi vào lại thì khung như trước (lượt này chỉ còn ký tay); lượt sau quyết định lại', async () => {
    kioskScreen(true)
    const user = userEvent.setup()
    const { calls } = mockApi(routes({ 'POST /v1/capture': helperReply({ error: 'reader_missing' }, 503) }))
    await toSign(user)
    // Trang kiosk đã hỏi quyền lúc bắt đầu lượt: khung thấp ngay khi màn hình ký hiện.
    expect(pad().style.maxHeight).toBe(CAPPED)
    await screen.findByRole('button', { name: 'Điểm chỉ thay chữ ký' })
    await toCapture(user)
    await user.click(screen.getByRole('button', { name: 'Lấy dấu' }))
    expect(await screen.findByRole('alert')).toHaveTextContent('Máy đọc vân tay chưa sẵn sàng. Vui lòng ký tay.')
    expect(screen.getByRole('heading', { name: 'Ký tên cho các phiếu' })).toBeInTheDocument()
    expect(offer()).not.toBeInTheDocument()
    expect(pad().style.maxHeight).toBe(CAPPED)
    // Chỗ của nút vẫn giữ (ẩn), khối ký đứng yên.
    expectSlot(offerOrSlot())

    await user.click(screen.getByRole('button', { name: 'Quay lại' }))
    await user.click(await screen.findByRole('button', { name: 'Đúng, tiếp tục' }))
    expect(await screen.findByRole('heading', { name: 'Ký tên cho các phiếu' })).toBeInTheDocument()
    expect(pad().style.maxHeight).toBe('')
    await settle()
    expect(offer()).not.toBeInTheDocument()
    expect(pad().style.maxHeight).toBe('')
    // Màn hình ký mới, lượt này chỉ còn ký tay: như trước quyết định 130, không giữ chỗ.
    expect(offerOrSlot()).toBeNull()
    expect(statusCalls(calls)).toHaveLength(1)

    await user.click(screen.getByRole('button', { name: 'Làm lại từ đầu' }))
    await lookup(user)
    expect(pad().style.maxHeight).toBe(CAPPED)
    expect(await screen.findByRole('button', { name: 'Điểm chỉ thay chữ ký' })).toBeInTheDocument()
    expect(statusCalls(calls)).toHaveLength(2)
  })

  it('máy chủ tắt rồi bật lại điểm chỉ khi người bệnh đang ở màn hình ký: nút ẩn rồi hiện lại, khung ký giữ cỡ', async () => {
    kioskScreen(true)
    const user = userEvent.setup()
    let fingerprintOn = true
    mockApi(routes({ 'GET /api/v1/kiosk/config': () => json(fingerprintOn ? config : { ...baseConfig, fingerprint: null }) }))
    const app = await toSign(user)
    const button = await screen.findByRole('button', { name: 'Điểm chỉ thay chữ ký' })
    expect(pad().style.maxHeight).toBe(CAPPED)

    fingerprintOn = false
    await act(() => app.queryClient.refetchQueries({ queryKey: kioskKeys.config }))
    await waitFor(() => expect(offer()).not.toBeInTheDocument())
    expect(pad().style.maxHeight).toBe(CAPPED)
    // Nút ẩn mà vẫn giữ chỗ: khối ký không dịch chỗ.
    expect(offerOrSlot()).toBe(button)
    expectSlot(button)

    fingerprintOn = true
    await act(() => app.queryClient.refetchQueries({ queryKey: kioskKeys.config }))
    expect(await screen.findByRole('button', { name: 'Điểm chỉ thay chữ ký' })).toBe(button)
    expect(pad().style.maxHeight).toBe(CAPPED)
  })

  it('xoay màn hình: ngang thì khung ký thấp lại, dọc thì như trước; đóng màn hình ký thì thôi theo dõi', async () => {
    const kiosk = kioskScreen(false)
    mockApi(routes())
    const view = renderSign(config, allowed)
    await screen.findByRole('button', { name: 'Điểm chỉ thay chữ ký' })
    expect(pad().style.maxHeight).toBe('')
    kiosk.rotate(true)
    expect(pad().style.maxHeight).toBe(CAPPED)
    kiosk.rotate(false)
    expect(pad().style.maxHeight).toBe('')

    view.unmount()
    expect(kiosk.listeners.size).toBe(0)
  })

  it('bệnh viện có ảnh khung chữ ký: khung giữ tỉ lệ ảnh, nhỏ lại theo cùng chiều cao tối đa; chưa có điểm chỉ thì như trước', async () => {
    kioskScreen(true)
    const frame = { contentType: 'image/png', width: 1000, height: 400, updatedAtUtc: '2026-12-01T00:00:00Z' }
    mockApi(routes({ 'GET /api/v1/branding/signature-frame': frame }))
    const before = canvasIn(
      await signScreenHtml(baseConfig, () => waitFor(() => expect(pad().style.backgroundImage).toContain('signature-frame'))),
    )
    // Như trước: khung không cao quá nửa màn hình (jsdom ghi 50vh × 2,5 thành 125vh).
    expect(before).toContain('max-width: calc(125vh)')

    renderSign(config, allowed)
    await screen.findByRole('button', { name: 'Điểm chỉ thay chữ ký' })
    await waitFor(() => expect(pad().style.backgroundImage).toContain('signature-frame'))
    expect(pad().style.maxWidth).toBe(`calc(${CAPPED} * 2.5)`)
    expect(pad().style.aspectRatio).toBe('1000 / 400')
  })

  it('màn hình ký đứng riêng không biết quyền của trình duyệt (null), hay lượt này đã thôi điểm chỉ: khung như trước', async () => {
    kioskScreen(true)
    mockApi(routes())
    const before = canvasIn(await signScreenHtml(baseConfig))
    expect(canvasIn(await signScreenHtml(config, () => screen.findByRole('button', { name: 'Điểm chỉ thay chữ ký' })))).toBe(before)
    expect(canvasIn(await signScreenHtml(config, undefined, { loopbackGranted: false }))).toBe(before)
    expect(canvasIn(await signScreenHtml(config, undefined, { ...allowed, fingerprintOff: true }))).toBe(before)
  })
})

describe('điểm chỉ thay chữ ký: đồng ý, lấy dấu, xác nhận cho cả bộ phiếu (quyết định 130)', () => {
  it('đồng ý (không có gì chọn sẵn), lấy dấu ngón trỏ phải, xem lại rồi xác nhận: gửi dấu điểm chỉ thay ảnh chữ ký', async () => {
    const user = userEvent.setup()
    const { calls } = mockApi(routes())
    await toSign(user)
    // Ký dở rồi đổi ý: nét đã ký bị bỏ, không gửi kèm.
    sign()
    await user.click(await screen.findByRole('button', { name: 'Điểm chỉ thay chữ ký' }))

    // Bước đồng ý: câu đồng ý của máy chủ; trình đọc màn hình bắt đầu từ tiêu đề; không có gì chọn sẵn.
    expect(screen.getByRole('heading', { name: CONSENT_V1.consentTitle })).toHaveFocus()
    // Các đoạn đánh số 1, 2, 3… như Phụ lục A: danh sách có thứ tự, mỗi đoạn một mục, đúng chữ máy chủ gửi.
    const main = screen.getByRole('main')
    const paragraphs = within(main).getByRole('list')
    expect(paragraphs.tagName).toBe('OL')
    expect(within(paragraphs).getAllByRole('listitem').map((item) => item.textContent)).toEqual(CONSENT_V1.consentParagraphs)
    // Vùng thông báo có sẵn (đang trống) để trình đọc màn hình đọc được khi có chữ.
    expect(within(main).getByRole('status')).toBeEmptyDOMElement()
    expect(screen.queryByRole('radio')).not.toBeInTheDocument()
    expect(screen.queryByRole('checkbox')).not.toBeInTheDocument()
    expect(screen.queryByRole('img', { name: /Khung ký tên/ })).not.toBeInTheDocument()
    expect(screen.getByRole('button', { name: 'Ký tay thay' })).toBeEnabled()
    expect(captureCalls(calls)).toHaveLength(0)
    await user.click(screen.getByRole('button', { name: 'Tôi đồng ý' }))

    // Bước lấy dấu: mặc định ngón trỏ phải; lời xác nhận như khi ký tay; chưa lấy dấu thì chưa xác nhận được.
    expect(screen.getByRole('heading', { name: 'Điểm chỉ cho các phiếu' })).toHaveFocus()
    expect(screen.getByText('ngón trỏ phải', { selector: 'strong' })).toBeInTheDocument()
    expect(screen.getByRole('button', { name: /Tôi đã nghe, hiểu và đồng ý/ })).toHaveAttribute('aria-pressed', 'true')
    expect(screen.getByText('Dấu vân tay sẽ hiện ở đây sau khi lấy dấu.')).toBeInTheDocument()
    expect(confirmButton()).toHaveTextContent('Xác nhận bằng điểm chỉ cho cả 2 phiếu')
    expect(confirmButton()).toBeDisabled()
    expect(
      screen.getByText('Dấu vân tay này dùng chung cho cả 2 phiếu. Mỗi phiếu in ra đều ghi “Điểm chỉ chung một lần cho 2 phiếu”.'),
    ).toBeInTheDocument()
    expect(captureCalls(calls)).toHaveLength(0)

    const image = await takeFingerprint(user)
    expect(image).toHaveAttribute('src', `data:image/png;base64,${FAKE_FINGERPRINT_PNG}`)
    expect(screen.getByText('Dấu vân tay đã lấy (ngón trỏ phải)')).toBeInTheDocument()
    expect(screen.getByRole('button', { name: 'Lấy lại' })).toBeEnabled()
    // Gọi chương trình điểm chỉ: không cookie, không token, không mã ghép nối; thân là {}.
    const [capture] = captureCalls(calls)
    expect(capture).toMatchObject({ method: 'POST', origin: FINGERPRINT_HELPER_ORIGIN, credentials: 'omit' })
    expect(capture.headers).toEqual({ 'Content-Type': 'application/json' })
    expect(capture.body).toEqual({})

    await user.click(confirmButton())
    expect(await screen.findByRole('heading', { name: 'Ông/bà đã ký xong 2 phiếu' })).toBeInTheDocument()
    const [submit] = submitCalls(calls)
    expect(submit.headers.Authorization).toMatch(/^Bearer /)
    const body = bodyOf(submit)
    expect(body.fingerprint).toEqual({ image: FAKE_FINGERPRINT_PNG, finger: 'RightIndex', consentVersion: '1' })
    expect(body).not.toHaveProperty('image')
    expect(body.statement).toBe('Tôi đã nghe, hiểu và đồng ý')
    expect(body.forms.map((form) => form.templateId)).toEqual(['t-mot', 't-hai'])
    expect(captureCalls(calls)).toHaveLength(1)
    expect(statusCalls(calls)).toHaveLength(1)
    expect(helperCalls(calls).every((c) => c.credentials === 'omit' && !('Authorization' in c.headers))).toBe(true)
    expect(preview()).not.toBeInTheDocument()
  })

  it('“Ký tay thay” ở bước nào cũng về khung ký tay, bỏ ảnh vân tay; muốn điểm chỉ lại thì phải đồng ý lại', async () => {
    const user = userEvent.setup()
    const { calls } = mockApi(routes())
    await toSign(user)

    // Từ bước đồng ý.
    await user.click(await screen.findByRole('button', { name: 'Điểm chỉ thay chữ ký' }))
    await user.click(screen.getByRole('button', { name: 'Ký tay thay' }))
    expect(screen.getByRole('heading', { name: 'Ký tên cho các phiếu' })).toHaveFocus()
    expect(screen.getByRole('button', { name: 'Ký xác nhận cho cả 2 phiếu' })).toBeDisabled()

    // Từ bước lấy dấu, sau khi đã lấy dấu.
    await toCapture(user)
    await takeFingerprint(user)
    await user.click(screen.getByRole('button', { name: 'Ký tay thay' }))
    expect(screen.getByRole('heading', { name: 'Ký tên cho các phiếu' })).toHaveFocus()
    expect(preview()).not.toBeInTheDocument()

    // Điểm chỉ lại: hỏi đồng ý lại; ảnh cũ không còn.
    await user.click(screen.getByRole('button', { name: 'Điểm chỉ thay chữ ký' }))
    expect(screen.getByRole('heading', { name: CONSENT_V1.consentTitle })).toBeInTheDocument()
    await user.click(screen.getByRole('button', { name: 'Tôi đồng ý' }))
    expect(preview()).not.toBeInTheDocument()
    expect(screen.getByRole('button', { name: 'Lấy dấu' })).toBeEnabled()
    expect(confirmButton()).toBeDisabled()

    // Ký tay: gửi ảnh chữ ký, không có dấu điểm chỉ.
    await user.click(screen.getByRole('button', { name: 'Ký tay thay' }))
    sign()
    await user.click(screen.getByRole('button', { name: 'Ký xác nhận cho cả 2 phiếu' }))
    expect(await screen.findByRole('heading', { name: 'Ông/bà đã ký xong 2 phiếu' })).toBeInTheDocument()
    const body = bodyOf(submitCalls(calls)[0])
    expect(body.image).toBe('S0lPU0tfS1k=')
    expect(body).not.toHaveProperty('fingerprint')
    // Đổi qua lại giữa các bước không hỏi lại trạng thái máy đọc.
    expect(statusCalls(calls)).toHaveLength(1)
  })

  it('lỗi còn hiện ở màn hình ký tay không theo sang bước điểm chỉ', async () => {
    const user = userEvent.setup()
    mockApi(routes({ 'POST /api/v1/kiosk/submit': () => problem(500, 'Đã xảy ra lỗi hệ thống') }))
    renderSign(config)
    await screen.findByRole('button', { name: 'Điểm chỉ thay chữ ký' })
    sign()
    await user.click(screen.getByRole('button', { name: 'Ký xác nhận cho cả 2 phiếu' }))
    expect(await screen.findByRole('alert')).toHaveTextContent(SAVE_UNKNOWN_MESSAGE)

    await user.click(screen.getByRole('button', { name: 'Điểm chỉ thay chữ ký' }))
    expect(screen.getByRole('heading', { name: CONSENT_V1.consentTitle })).toHaveFocus()
    expect(screen.queryByRole('alert')).not.toBeInTheDocument()
    await user.click(screen.getByRole('button', { name: 'Tôi đồng ý' }))
    expect(screen.queryByRole('alert')).not.toBeInTheDocument()
    expect(screen.queryByText(SAVE_UNKNOWN_MESSAGE)).not.toBeInTheDocument()
  })

  it('đang chờ ngón tay: lời gợi ý, ô tự nhập và bàn phím của lời xác nhận cũng tạm khóa; lấy dấu xong thì mở lại', async () => {
    const user = userEvent.setup()
    let answer: (response: Response) => void = () => {}
    mockApi(routes({ 'POST /v1/capture': () => new Promise<Response>((resolve) => (answer = resolve)) }))
    renderSign(config)
    await toCapture(user)
    await user.click(screen.getByRole('button', { name: /Tự nhập nội dung khác/ }))
    /** Các nút lời gợi ý, ô tự nhập, các phím của bàn phím tiếng Việt. */
    const statementControls = () => [
      ...within(screen.getByRole('group', { name: /^Lời xác nhận của ông\/bà/ })).getAllByRole('button'),
      screen.getByRole('textbox', { name: 'Lời xác nhận tự nhập' }),
      ...within(screen.getByRole('group', { name: 'Bàn phím tiếng Việt' })).getAllByRole('button'),
    ]
    expect(statementControls().length).toBeGreaterThan(30)
    expect(statementControls().filter((control) => control.matches(':disabled'))).toEqual([])

    await user.click(screen.getByRole('button', { name: 'Lấy dấu' }))
    expect(await screen.findByText('Đang chờ ngón tay… (tối đa 15 giây)')).toBeInTheDocument()
    expect(statementControls().filter((control) => !control.matches(':disabled'))).toEqual([])
    expect(screen.getByRole('button', { name: 'Ký tay thay' })).toBeEnabled()

    await act(async () => answer(json(helperCapture())))
    expect(await screen.findByRole('img', { name: 'Dấu vân tay vừa lấy' })).toBeInTheDocument()
    expect(statementControls().filter((control) => control.matches(':disabled'))).toEqual([])
    await user.click(within(screen.getByRole('group', { name: 'Bàn phím tiếng Việt' })).getByRole('button', { name: 'c' }))
    expect(screen.getByRole('textbox', { name: 'Lời xác nhận tự nhập' })).toHaveValue('c')
  })

  it('đang chờ ngón tay: chỉ còn “Ký tay thay” bấm được; bấm thì thôi lấy dấu (hủy yêu cầu), về khung ký tay', async () => {
    const user = userEvent.setup()
    const { calls } = mockApi(routes({ 'POST /v1/capture': waitingForFinger }))
    renderSign(config)
    await toCapture(user)
    await user.click(screen.getByRole('button', { name: 'Lấy dấu' }))

    expect(await screen.findByText('Đang chờ ngón tay… (tối đa 15 giây)')).toBeInTheDocument()
    expect(screen.getByRole('button', { name: 'Lấy dấu' })).toBeDisabled()
    expect(screen.getByRole('button', { name: 'Dùng ngón khác' })).toBeDisabled()
    expect(confirmButton()).toBeDisabled()
    expect(screen.getByRole('button', { name: 'Ký tay thay' })).toBeEnabled()
    const [capture] = captureCalls(calls)
    expect(capture.signal?.aborted).toBe(false)

    await user.click(screen.getByRole('button', { name: 'Ký tay thay' }))
    expect(capture.signal?.aborted).toBe(true)
    expect(screen.getByRole('heading', { name: 'Ký tên cho các phiếu' })).toBeInTheDocument()
    await settle()
    expect(screen.queryByRole('alert')).not.toBeInTheDocument()
    expect(captureCalls(calls)).toHaveLength(1)
  })

  it('“Dùng ngón khác”: chọn 1 trong 10 ngón; đổi ngón thì bỏ ảnh vừa lấy; gửi đúng ngón và lời xác nhận đã chọn', async () => {
    const user = userEvent.setup()
    let captures = 0
    const onDone = vi.fn()
    const { calls } = mockApi(
      routes({ 'POST /v1/capture': () => json(helperCapture(++captures === 1 ? FAKE_FINGERPRINT_PNG : OTHER_FINGERPRINT_PNG)) }),
    )
    renderSign(config, { onDone })
    await toCapture(user)
    await takeFingerprint(user)

    const toggle = screen.getByRole('button', { name: 'Dùng ngón khác' })
    expect(toggle).toHaveAttribute('aria-expanded', 'false')
    await user.click(toggle)
    expect(toggle).toHaveAttribute('aria-expanded', 'true')
    const picker = screen.getByRole('radiogroup', { name: 'Chọn ngón tay' })
    expect(toggle).toHaveAttribute('aria-controls', picker.id)
    const radios = within(picker).getAllByRole('radio')
    expect(radios.map((radio) => radio.getAttribute('aria-label'))).toEqual([
      'Ngón cái phải',
      'Ngón trỏ phải',
      'Ngón giữa phải',
      'Ngón áp út phải',
      'Ngón út phải',
      'Ngón cái trái',
      'Ngón trỏ trái',
      'Ngón giữa trái',
      'Ngón áp út trái',
      'Ngón út trái',
    ])
    expect(radios.filter((radio) => radio.getAttribute('aria-checked') === 'true')).toEqual([
      within(picker).getByRole('radio', { name: 'Ngón trỏ phải' }),
    ])
    // Mở bảng chọn chưa bỏ ảnh; chọn ngón khác mới bỏ.
    expect(preview()).toBeInTheDocument()
    await user.click(within(picker).getByRole('radio', { name: 'Ngón cái trái' }))

    expect(screen.queryByRole('radiogroup')).not.toBeInTheDocument()
    expect(preview()).not.toBeInTheDocument()
    expect(screen.getByText('ngón cái trái', { selector: 'strong' })).toBeInTheDocument()
    expect(confirmButton()).toBeDisabled()
    await takeFingerprint(user)
    expect(screen.getByText('Dấu vân tay đã lấy (ngón cái trái)')).toBeInTheDocument()

    // Lời xác nhận chọn ở bước lấy dấu (như khi ký tay); chọn lời khác không bỏ ảnh.
    await user.click(screen.getByRole('button', { name: 'Tôi đồng ý' }))
    expect(screen.getByRole('button', { name: /Tôi đồng ý/ })).toHaveAttribute('aria-pressed', 'true')
    expect(preview()).toBeInTheDocument()
    await user.click(confirmButton())
    await waitFor(() => expect(onDone).toHaveBeenCalledTimes(1))
    const body = bodyOf(submitCalls(calls)[0])
    expect(body.fingerprint).toEqual({ image: OTHER_FINGERPRINT_PNG, finger: 'LeftThumb', consentVersion: '1' })
    expect(body.statement).toBe('Tôi đồng ý')
  })

  it('bảng chọn ngón dùng bàn phím như nhóm radio: một điểm dừng Tab; mũi tên, Home, End chuyển và chọn ngón; Space chọn xong', async () => {
    const user = userEvent.setup()
    const onDone = vi.fn()
    const { calls } = mockApi(routes())
    renderSign(config, { onDone })
    await toCapture(user)
    await takeFingerprint(user)
    const toggle = screen.getByRole('button', { name: 'Dùng ngón khác' })
    await user.click(toggle)
    const picker = screen.getByRole('radiogroup', { name: 'Chọn ngón tay' })
    const radio = (name: string) => within(picker).getByRole('radio', { name })
    const checked = () => within(picker).getAllByRole('radio').filter((r) => r.getAttribute('aria-checked') === 'true')

    // Một điểm dừng Tab: Tab vào đúng ngón đang chọn; Tab tiếp là ra khỏi bảng chọn.
    expect(toggle).toHaveFocus()
    await user.tab()
    expect(radio('Ngón trỏ phải')).toHaveFocus()
    await user.tab()
    expect(screen.getByRole('button', { name: 'Ký tay thay' })).toHaveFocus()
    await user.tab({ shift: true })
    expect(radio('Ngón trỏ phải')).toHaveFocus()

    // Mũi tên: sang ngón kế bên và chọn luôn ngón đó; bảng chọn vẫn mở; đổi ngón thì bỏ ảnh vừa lấy.
    await user.keyboard('{ArrowRight}')
    expect(radio('Ngón giữa phải')).toHaveFocus()
    expect(checked()).toEqual([radio('Ngón giữa phải')])
    expect(screen.getByText('ngón giữa phải', { selector: 'strong' })).toBeInTheDocument()
    expect(preview()).not.toBeInTheDocument()
    await user.keyboard('{ArrowDown}')
    expect(radio('Ngón áp út phải')).toHaveFocus()
    expect(checked()).toEqual([radio('Ngón áp út phải')])
    await user.keyboard('{ArrowUp}{ArrowLeft}')
    expect(radio('Ngón trỏ phải')).toHaveFocus()
    expect(checked()).toEqual([radio('Ngón trỏ phải')])
    // Vẫn chỉ một điểm dừng Tab, ở ngón đang chọn.
    expect(within(picker).getAllByRole('radio').filter((r) => r.tabIndex === 0)).toEqual([radio('Ngón trỏ phải')])

    // End, Home; mũi tên đi vòng ở hai đầu.
    await user.keyboard('{End}')
    expect(radio('Ngón út trái')).toHaveFocus()
    expect(checked()).toEqual([radio('Ngón út trái')])
    await user.keyboard('{ArrowRight}')
    expect(radio('Ngón cái phải')).toHaveFocus()
    expect(checked()).toEqual([radio('Ngón cái phải')])
    await user.keyboard('{ArrowLeft}')
    expect(radio('Ngón út trái')).toHaveFocus()
    await user.keyboard('{Home}')
    expect(radio('Ngón cái phải')).toHaveFocus()
    expect(checked()).toEqual([radio('Ngón cái phải')])
    expect(screen.getByRole('radiogroup', { name: 'Chọn ngón tay' })).toBe(picker)

    // Alt + mũi tên là phím tắt của trình duyệt: không đổi ngón. Mũi tên đổi ngón thì không cuộn trang (chặn hành vi mặc định).
    await user.keyboard('{Alt>}{ArrowRight}{/Alt}')
    expect(radio('Ngón cái phải')).toHaveFocus()
    expect(checked()).toEqual([radio('Ngón cái phải')])
    expect(fireEvent.keyDown(radio('Ngón cái phải'), { key: 'ArrowDown' })).toBe(false)
    expect(radio('Ngón trỏ phải')).toHaveFocus()
    expect(checked()).toEqual([radio('Ngón trỏ phải')])

    // Space trên ngón đang chọn: chọn xong, bảng chọn đóng, con trỏ về nút “Dùng ngón khác”.
    await user.keyboard('{End}{ArrowLeft}')
    expect(radio('Ngón áp út trái')).toHaveFocus()
    await user.keyboard(' ')
    expect(screen.queryByRole('radiogroup')).not.toBeInTheDocument()
    expect(toggle).toHaveFocus()
    expect(screen.getByText('ngón áp út trái', { selector: 'strong' })).toBeInTheDocument()

    await takeFingerprint(user)
    await user.click(confirmButton())
    await waitFor(() => expect(onDone).toHaveBeenCalledTimes(1))
    const body = bodyOf(submitCalls(calls)[0])
    expect(body.fingerprint).toEqual({ image: FAKE_FINGERPRINT_PNG, finger: 'LeftRing', consentVersion: '1' })
  })

  it('“Lấy lại”: bỏ ảnh cũ ngay khi bấm, xem ảnh mới rồi gửi ảnh mới', async () => {
    const user = userEvent.setup()
    let answer: (response: Response) => void = () => {}
    let captures = 0
    const onDone = vi.fn()
    const { calls } = mockApi(
      routes({
        'POST /v1/capture': () => (++captures === 1 ? json(helperCapture()) : new Promise<Response>((resolve) => (answer = resolve))),
      }),
    )
    renderSign(config, { onDone })
    await toCapture(user)
    await takeFingerprint(user)

    await user.click(screen.getByRole('button', { name: 'Lấy lại' }))
    expect(preview()).not.toBeInTheDocument()
    expect(confirmButton()).toBeDisabled()
    await act(async () => answer(json(helperCapture(OTHER_FINGERPRINT_PNG))))
    expect(await screen.findByRole('img', { name: 'Dấu vân tay vừa lấy' })).toHaveAttribute(
      'src',
      `data:image/png;base64,${OTHER_FINGERPRINT_PNG}`,
    )
    await user.click(confirmButton())
    await waitFor(() => expect(onDone).toHaveBeenCalledTimes(1))
    expect(bodyOf(submitCalls(calls)[0]).fingerprint?.image).toBe(OTHER_FINGERPRINT_PNG)
  })

  it.each([
    [
      'không thấy ngón tay (422 no_finger)',
      helperReply({ error: 'no_finger' }, 422),
      'Chưa thấy ngón tay trên máy đọc. Đặt ngón tay lên mặt kính rồi bấm “Lấy dấu” lại, hoặc bấm “Ký tay thay”.',
    ],
    ['dấu chưa rõ (422 poor_quality)', helperReply({ error: 'poor_quality' }, 422), 'Dấu vân tay chưa rõ. Lau khô ngón tay, đặt phẳng rồi bấm “Lấy dấu” lại.'],
    ['máy đọc nghi ngón giả (422 fake_finger)', helperReply({ error: 'fake_finger' }, 422), 'Máy đọc chưa nhận được dấu vân tay. Vui lòng thử lại hoặc ký tay.'],
    ['máy đọc đang bận (409 busy)', helperReply({ error: 'busy' }, 409), 'Máy đọc đang bận. Vui lòng chờ vài giây rồi thử lại.'],
  ])('%s: ở lại bước lấy dấu, báo cách làm; lấy dấu lại được', async (_, failure, message) => {
    const user = userEvent.setup()
    let captures = 0
    const onFingerprintOff = vi.fn()
    mockApi(routes({ 'POST /v1/capture': () => (++captures === 1 ? failure() : json(helperCapture())) }))
    renderSign(config, { onFingerprintOff })
    await toCapture(user)
    await user.click(screen.getByRole('button', { name: 'Lấy dấu' }))

    expect(await screen.findByRole('alert')).toHaveTextContent(message)
    expect(screen.getByRole('heading', { name: 'Điểm chỉ cho các phiếu' })).toBeInTheDocument()
    expect(preview()).not.toBeInTheDocument()
    expect(confirmButton()).toBeDisabled()
    await takeFingerprint(user)
    expect(screen.queryByRole('alert')).not.toBeInTheDocument()
    expect(confirmButton()).toBeEnabled()
    expect(onFingerprintOff).not.toHaveBeenCalled()
  })

  it('lấy dấu quá 20 giây chưa có trả lời: thôi chờ, mời đặt ngón tay rồi lấy dấu lại', async () => {
    vi.useFakeTimers({ shouldAdvanceTime: true })
    const user = userEvent.setup({ advanceTimers: vi.advanceTimersByTime })
    const { calls } = mockApi(routes({ 'POST /v1/capture': waitingForFinger }))
    renderSign(config)
    await toCapture(user)
    await user.click(screen.getByRole('button', { name: 'Lấy dấu' }))
    await waitFor(() => expect(captureCalls(calls)).toHaveLength(1))

    act(() => {
      vi.advanceTimersByTime(19_000)
    })
    expect(captureCalls(calls)[0].signal?.aborted).toBe(false)
    act(() => {
      vi.advanceTimersByTime(1_500)
    })
    expect(await screen.findByRole('alert')).toHaveTextContent('Chưa thấy ngón tay trên máy đọc.')
    expect(captureCalls(calls)[0].signal?.aborted).toBe(true)
    expect(screen.getByRole('heading', { name: 'Điểm chỉ cho các phiếu' })).toBeInTheDocument()
    expect(screen.getByRole('button', { name: 'Lấy dấu' })).toBeEnabled()
  })

  it.each([
    ['chưa cắm máy đọc (503 reader_missing)', helperReply({ error: 'reader_missing' }, 503)],
    ['chưa cài thư viện máy đọc (503 sdk_missing)', helperReply({ error: 'sdk_missing' }, 503)],
    ['máy đọc báo lỗi (500 reader_error)', helperReply({ error: 'reader_error' }, 500)],
    [
      'mất kết nối chương trình điểm chỉ',
      () => {
        throw new TypeError('Failed to fetch')
      },
    ],
    ['trả lời sai giao kèo (ảnh JPEG)', () => json(helperCapture('/9j/4AAQSkZJRgABAQ=='))],
  ])('%s: về khung ký tay, báo máy đọc chưa sẵn sàng, không mời điểm chỉ nữa', async (_, failure) => {
    const user = userEvent.setup()
    const onFingerprintOff = vi.fn()
    mockApi(routes({ 'POST /v1/capture': failure }))
    renderSign(config, { onFingerprintOff })
    await toCapture(user)
    await user.click(screen.getByRole('button', { name: 'Lấy dấu' }))

    expect(await screen.findByRole('alert')).toHaveTextContent('Máy đọc vân tay chưa sẵn sàng. Vui lòng ký tay.')
    expect(screen.getByRole('heading', { name: 'Ký tên cho các phiếu' })).toBeInTheDocument()
    expect(screen.queryByRole('button', { name: 'Điểm chỉ thay chữ ký' })).not.toBeInTheDocument()
    expect(preview()).not.toBeInTheDocument()
    expect(onFingerprintOff).toHaveBeenCalledTimes(1)
  })

  it('máy đọc lỗi khi lấy dấu: cả lượt người bệnh này chỉ còn ký tay (kể cả quay lại rồi vào lại); lượt sau lại có nút điểm chỉ', async () => {
    const user = userEvent.setup()
    const { calls } = mockApi(routes({ 'POST /v1/capture': helperReply({ error: 'reader_missing' }, 503) }))
    await toSign(user)
    await toCapture(user)
    await user.click(screen.getByRole('button', { name: 'Lấy dấu' }))
    expect(await screen.findByRole('alert')).toHaveTextContent('Máy đọc vân tay chưa sẵn sàng. Vui lòng ký tay.')

    await user.click(screen.getByRole('button', { name: 'Quay lại' }))
    await user.click(await screen.findByRole('button', { name: 'Đúng, tiếp tục' }))
    expect(await screen.findByRole('heading', { name: 'Ký tên cho các phiếu' })).toBeInTheDocument()
    await settle()
    expect(screen.queryByRole('button', { name: 'Điểm chỉ thay chữ ký' })).not.toBeInTheDocument()
    // Lượt này không hỏi lại chương trình điểm chỉ.
    expect(statusCalls(calls)).toHaveLength(1)

    await user.click(screen.getByRole('button', { name: 'Làm lại từ đầu' }))
    await lookup(user)
    expect(await screen.findByRole('button', { name: 'Điểm chỉ thay chữ ký' })).toBeInTheDocument()
    expect(statusCalls(calls)).toHaveLength(2)
  })

  it('chỉ một phiếu: không nhắc “dùng chung” (PDF một phiếu không in dòng điểm chỉ chung), nút xác nhận không ghi số phiếu', async () => {
    const user = userEvent.setup()
    mockApi(routes())
    renderSign({ ...config, templates: config.templates.slice(0, 1) })
    await toCapture(user)
    await takeFingerprint(user)

    expect(screen.queryByText(/dùng chung/)).not.toBeInTheDocument()
    expect(confirmButton()).toHaveTextContent(/^Xác nhận bằng điểm chỉ$/)
    expect(confirmButton()).toBeEnabled()
  })

  it('mẫu bắt buộc lời xác nhận mà không có lời gợi ý: lấy dấu xong vẫn phải nhập lời xác nhận mới xác nhận được', async () => {
    const user = userEvent.setup()
    const onDone = vi.fn()
    const { calls } = mockApi(routes())
    renderSign({ ...config, statement: { label: 'Lời xác nhận của người ký', required: true, suggestions: [] } }, { onDone })
    await toCapture(user)
    // Ô lời xác nhận và bàn phím tiếng Việt của kiosk ở ngay bước lấy dấu.
    const statement = screen.getByRole('textbox', { name: 'Lời xác nhận tự nhập' })
    expect(screen.getByRole('group', { name: 'Bàn phím tiếng Việt' })).toBeInTheDocument()
    // Chưa lấy dấu thì chưa nhắc thiếu lời xác nhận (người bệnh chưa đặt ngón tay).
    expect(screen.queryByText(/Còn thiếu lời xác nhận/)).not.toBeInTheDocument()
    await takeFingerprint(user)

    expect(screen.getByText(/Còn thiếu lời xác nhận của ông\/bà ở trên/)).toBeInTheDocument()
    expect(confirmButton()).toBeDisabled()
    await user.type(statement, 'Tôi đồng ý')
    expect(screen.queryByText(/Còn thiếu lời xác nhận/)).not.toBeInTheDocument()
    expect(confirmButton()).toBeEnabled()
    await user.click(confirmButton())
    await waitFor(() => expect(onDone).toHaveBeenCalledTimes(1))
    expect(bodyOf(submitCalls(calls)[0]).statement).toBe('Tôi đồng ý')
  })
})

describe('máy chủ từ chối dấu điểm chỉ (quyết định 130)', () => {
  it.each([
    [
      'dấu vân tay mờ (422 consent_forms.fingerprint_blank)',
      () => problem(422, 'Dấu vân tay chưa rõ. Vui lòng lấy dấu lại.', { code: 'consent_forms.fingerprint_blank' }),
      'Dấu vân tay chưa rõ. Vui lòng lấy dấu lại.',
    ],
    [
      'ảnh điểm chỉ không hợp lệ (400 fingerprint.image)',
      () => validationProblem('fingerprint.image', 'Ảnh điểm chỉ không hợp lệ.'),
      'Ảnh điểm chỉ không hợp lệ.',
    ],
    [
      'chưa có ảnh điểm chỉ (400 fingerprint.image)',
      () => validationProblem('fingerprint.image', 'Chưa có ảnh điểm chỉ. Vui lòng lấy dấu lại.'),
      'Chưa có ảnh điểm chỉ. Vui lòng lấy dấu lại.',
    ],
    [
      'ngón tay không hợp lệ (400 fingerprint.finger)',
      () => validationProblem('fingerprint.finger', 'Ngón tay không hợp lệ.'),
      'Ngón tay không hợp lệ.',
    ],
    [
      'gửi cả chữ ký tay lẫn điểm chỉ (400 image)',
      () => validationProblem('image', 'Chỉ gửi chữ ký hoặc điểm chỉ, không gửi cả hai.'),
      'Chỉ gửi chữ ký hoặc điểm chỉ, không gửi cả hai.',
    ],
  ])('%s: ở lại bước lấy dấu, bỏ ảnh, báo đúng lý do; lấy dấu lại rồi gửi được', async (_, rejection, message) => {
    const user = userEvent.setup()
    let sent = 0
    const onDone = vi.fn()
    const { calls } = mockApi(routes({ 'POST /api/v1/kiosk/submit': () => (++sent === 1 ? rejection() : json(submitted)) }))
    renderSign(config, { onDone })
    await toCapture(user)
    await takeFingerprint(user)
    await user.click(confirmButton())

    // Đúng câu máy chủ báo (của trường, với lỗi 400), không phải tiêu đề chung “Dữ liệu không hợp lệ.”.
    expect((await screen.findByRole('alert')).textContent).toBe(message)
    expect(screen.getByRole('heading', { name: 'Điểm chỉ cho các phiếu' })).toBeInTheDocument()
    expect(preview()).not.toBeInTheDocument()
    expect(confirmButton()).toBeDisabled()
    await takeFingerprint(user)
    await user.click(confirmButton())
    await waitFor(() => expect(onDone).toHaveBeenCalledTimes(1))
    expect(submitCalls(calls)).toHaveLength(2)
  })

  it('câu đồng ý đã đổi phiên bản: tải lại câu đồng ý, mời đọc lại và đồng ý (chưa cho đồng ý câu cũ), lấy dấu lại, gửi phiên bản mới', async () => {
    const user = userEvent.setup()
    let outdated = false
    let releaseConfig = () => {}
    const { calls } = mockApi(
      routes({
        'GET /api/v1/kiosk/config': () =>
          outdated
            ? new Promise<Response>((resolve) => {
                releaseConfig = () => resolve(json({ ...baseConfig, fingerprint: CONSENT_V2 }))
              })
            : json(config),
        'POST /api/v1/kiosk/submit': (call: ApiCall) => {
          if (bodyOf(call).fingerprint?.consentVersion === '1') {
            outdated = true
            return problem(422, 'Nội dung đồng ý đã thay đổi. Vui lòng đọc lại và đồng ý.', { code: 'kiosk.fingerprint_consent_outdated' })
          }
          return json(submitted)
        },
      }),
    )
    await toSign(user)
    await toCapture(user)
    await takeFingerprint(user)
    // Ghi lại chữ đưa vào một vùng thông báo (role=status) đã có trong trang: trình đọc màn hình chỉ đọc chữ như vậy.
    const announced: string[] = []
    const observer = new MutationObserver((records) => {
      for (const record of records) {
        if (record.target instanceof Element && record.target.getAttribute('role') === 'status') {
          announced.push(...Array.from(record.addedNodes, (node) => node.textContent ?? ''))
        }
      }
    })
    observer.observe(document.body, { childList: true, subtree: true })
    await user.click(confirmButton())

    expect(await screen.findByRole('alert')).toHaveTextContent('Nội dung đồng ý đã thay đổi. Vui lòng đọc lại và đồng ý.')
    const live = within(screen.getByRole('main')).getByRole('status')
    await waitFor(() => expect(live).toHaveTextContent('Đang tải lại nội dung đồng ý…'))
    // Vùng thông báo có trước, chữ vào sau (không hiện cùng lúc với vùng như khi bước đồng ý vừa mở ra). Chữ đã hiện thì bản ghi
    // thay đổi đã có ngay, không cần chờ lâu.
    await waitFor(() => expect(announced).toContain('Đang tải lại nội dung đồng ý…'), { timeout: 1_000 })
    observer.disconnect()
    expect(screen.getByRole('button', { name: 'Tôi đồng ý' })).toBeDisabled()
    expect(screen.getByRole('button', { name: 'Ký tay thay' })).toBeEnabled()
    await waitFor(() => expect(configCalls(calls)).toHaveLength(2))

    await act(async () => releaseConfig())
    expect(await screen.findByRole('heading', { name: CONSENT_V2.consentTitle })).toBeInTheDocument()
    expect(screen.getByText(CONSENT_V2.consentParagraphs[0])).toBeInTheDocument()
    expect(screen.queryByText(CONSENT_V1.consentParagraphs[0])).not.toBeInTheDocument()
    await waitFor(() => expect(screen.getByRole('button', { name: 'Tôi đồng ý' })).toBeEnabled())
    expect(screen.queryByText('Đang tải lại nội dung đồng ý…')).not.toBeInTheDocument()
    // Vùng thông báo vẫn còn (chỉ hết chữ), sẵn cho lần sau.
    expect(live).toBeInTheDocument()
    expect(live).toBeEmptyDOMElement()
    await user.click(screen.getByRole('button', { name: 'Tôi đồng ý' }))

    // Ảnh của lần trước đã bỏ: lấy dấu lại.
    expect(preview()).not.toBeInTheDocument()
    await takeFingerprint(user)
    await user.click(confirmButton())
    expect(await screen.findByRole('heading', { name: 'Ông/bà đã ký xong 2 phiếu' })).toBeInTheDocument()
    expect(submitCalls(calls).map((c) => bodyOf(c).fingerprint?.consentVersion)).toEqual(['1', '2'])
  })

  /** Máy chủ từ chối câu đồng ý phiên bản 1; cấu hình tải lại sau đó trả `reload` (lỗi, hoặc vẫn phiên bản 1). */
  const outdatedRoutes = (reload: () => Response | Promise<Response>) => {
    let outdated = false
    return routes({
      'GET /api/v1/kiosk/config': () => (outdated ? reload() : json(config)),
      'POST /api/v1/kiosk/submit': (call: ApiCall) => {
        if (bodyOf(call).fingerprint) {
          outdated = true
          return problem(422, 'Nội dung đồng ý đã thay đổi. Vui lòng đọc lại và đồng ý.', { code: 'kiosk.fingerprint_consent_outdated' })
        }
        return json(submitted)
      },
    })
  }

  it.each([
    ['tải lại cấu hình lỗi', () => problem(500, 'Lỗi máy chủ.')],
    ['máy chủ vẫn trả phiên bản cũ', () => json(config)],
  ])(
    'câu đồng ý đã đổi phiên bản mà chưa tải được câu mới (%s): không cho đồng ý lại câu cũ, về ký tay, không mời điểm chỉ nữa',
    async (_, reload) => {
      const user = userEvent.setup()
      const { calls } = mockApi(outdatedRoutes(reload))
      await toSign(user)
      await toCapture(user)
      await takeFingerprint(user)
      await user.click(confirmButton())

      expect(await screen.findByText('Chưa tải được nội dung đồng ý mới. Vui lòng ký tay.')).toBeInTheDocument()
      expect(screen.getByRole('heading', { name: 'Ký tên cho các phiếu' })).toBeInTheDocument()
      // Không còn bước đồng ý với câu cũ (nút “Tôi đồng ý” cùng tên trên màn hình ký là gợi ý lời xác nhận, không phải nút đồng ý).
      expect(screen.queryByRole('heading', { name: CONSENT_V1.consentTitle })).not.toBeInTheDocument()
      expect(screen.queryByText(CONSENT_V1.consentParagraphs[0])).not.toBeInTheDocument()
      expect(screen.queryByRole('button', { name: 'Điểm chỉ thay chữ ký' })).not.toBeInTheDocument()
      expect(preview()).not.toBeInTheDocument()
      sign()
      await user.click(screen.getByRole('button', { name: 'Ký xác nhận cho cả 2 phiếu' }))
      expect(await screen.findByRole('heading', { name: 'Ông/bà đã ký xong 2 phiếu' })).toBeInTheDocument()
      expect(submitCalls(calls)).toHaveLength(2)
      expect(bodyOf(submitCalls(calls)[1])).toMatchObject({ image: 'S0lPU0tfS1k=' })
      expect(bodyOf(submitCalls(calls)[1])).not.toHaveProperty('fingerprint')
    },
  )

  it('đang tải lại câu đồng ý thì người bệnh bấm “Ký tay thay”: kết quả tải lại về sau (lỗi) không đổi màn hình ký tay, giữ chữ ký', async () => {
    const user = userEvent.setup()
    let failReload = () => {}
    const { calls } = mockApi(
      outdatedRoutes(
        () =>
          new Promise<Response>((resolve) => {
            failReload = () => resolve(problem(500, 'Lỗi máy chủ.'))
          }),
      ),
    )
    await toSign(user)
    await toCapture(user)
    await takeFingerprint(user)
    await user.click(confirmButton())
    expect(await screen.findByRole('alert')).toHaveTextContent('Nội dung đồng ý đã thay đổi. Vui lòng đọc lại và đồng ý.')
    await waitFor(() => expect(configCalls(calls)).toHaveLength(2))

    await user.click(screen.getByRole('button', { name: 'Ký tay thay' }))
    expect(await screen.findByRole('heading', { name: 'Ký tên cho các phiếu' })).toBeInTheDocument()
    sign()
    await act(async () => failReload())
    await settle()

    expect(screen.queryByText('Chưa tải được nội dung đồng ý mới. Vui lòng ký tay.')).not.toBeInTheDocument()
    expect(screen.getByRole('heading', { name: 'Ký tên cho các phiếu' })).toBeInTheDocument()
    expect(screen.getByRole('button', { name: 'Ký xác nhận cho cả 2 phiếu' })).toBeEnabled()
    await user.click(screen.getByRole('button', { name: 'Ký xác nhận cho cả 2 phiếu' }))
    expect(await screen.findByRole('heading', { name: 'Ông/bà đã ký xong 2 phiếu' })).toBeInTheDocument()
    expect(bodyOf(submitCalls(calls)[1])).toMatchObject({ image: 'S0lPU0tfS1k=' })
  })

  it('đang tải lại câu đồng ý thì “Làm lại từ đầu”: kết quả tải lại về muộn (lỗi) không tắt điểm chỉ của người bệnh kế tiếp', async () => {
    const user = userEvent.setup()
    let failReload = () => {}
    const { calls } = mockApi(
      outdatedRoutes(
        () =>
          new Promise<Response>((resolve) => {
            failReload = () => resolve(problem(500, 'Lỗi máy chủ.'))
          }),
      ),
    )
    await toSign(user)
    await toCapture(user)
    await takeFingerprint(user)
    await user.click(confirmButton())
    expect(await screen.findByRole('alert')).toHaveTextContent('Nội dung đồng ý đã thay đổi. Vui lòng đọc lại và đồng ý.')
    await waitFor(() => expect(configCalls(calls)).toHaveLength(2))

    await user.click(screen.getByRole('button', { name: 'Làm lại từ đầu' }))
    expect(await screen.findByRole('heading', { name: /Xin chào/ })).toBeInTheDocument()
    await lookup(user)
    expect(await screen.findByRole('button', { name: 'Điểm chỉ thay chữ ký' })).toBeInTheDocument()
    await act(async () => failReload())
    await settle()

    expect(screen.queryByText('Chưa tải được nội dung đồng ý mới. Vui lòng ký tay.')).not.toBeInTheDocument()
    expect(screen.getByRole('button', { name: 'Điểm chỉ thay chữ ký' })).toBeInTheDocument()
  })

  it('máy chủ chưa bật điểm chỉ (422 kiosk.fingerprint_disabled): về khung ký tay, báo, tải lại cấu hình, không mời điểm chỉ nữa', async () => {
    const user = userEvent.setup()
    let disabled = false
    const { calls } = mockApi(
      routes({
        'GET /api/v1/kiosk/config': () => json(disabled ? { ...baseConfig, fingerprint: null } : config),
        'POST /api/v1/kiosk/submit': (call: ApiCall) => {
          if (bodyOf(call).fingerprint) {
            disabled = true
            return problem(422, 'Kiosk chưa bật điểm chỉ. Vui lòng ký tay.', { code: 'kiosk.fingerprint_disabled' })
          }
          return json(submitted)
        },
      }),
    )
    await toSign(user)
    await toCapture(user)
    await takeFingerprint(user)
    const configsBefore = configCalls(calls).length
    await user.click(confirmButton())

    expect(await screen.findByRole('alert')).toHaveTextContent('Kiosk chưa bật điểm chỉ. Vui lòng ký tay.')
    expect(screen.getByRole('heading', { name: 'Ký tên cho các phiếu' })).toBeInTheDocument()
    expect(screen.queryByRole('button', { name: 'Điểm chỉ thay chữ ký' })).not.toBeInTheDocument()
    await waitFor(() => expect(configCalls(calls)).toHaveLength(configsBefore + 1))
    sign()
    await user.click(screen.getByRole('button', { name: 'Ký xác nhận cho cả 2 phiếu' }))
    expect(await screen.findByRole('heading', { name: 'Ông/bà đã ký xong 2 phiếu' })).toBeInTheDocument()
    expect(bodyOf(submitCalls(calls)[1])).toMatchObject({ image: 'S0lPU0tfS1k=' })
    expect(bodyOf(submitCalls(calls)[1])).not.toHaveProperty('fingerprint')
  })

  it('máy chủ tắt điểm chỉ lúc người bệnh đang lấy dấu (cấu hình tải lại không còn điểm chỉ): thôi lấy dấu, về khung ký tay', async () => {
    const user = userEvent.setup()
    let fingerprintOn = true
    const { calls } = mockApi(
      routes({
        'GET /api/v1/kiosk/config': () => json(fingerprintOn ? config : { ...baseConfig, fingerprint: null }),
        'POST /v1/capture': waitingForFinger,
      }),
    )
    const app = await toSign(user)
    await toCapture(user)
    await user.click(screen.getByRole('button', { name: 'Lấy dấu' }))
    await waitFor(() => expect(captureCalls(calls)).toHaveLength(1))

    fingerprintOn = false
    await act(() => app.queryClient.refetchQueries({ queryKey: kioskKeys.config }))
    expect(await screen.findByRole('heading', { name: 'Ký tên cho các phiếu' })).toBeInTheDocument()
    expect(screen.getByRole('alert')).toHaveTextContent('Kiosk chưa bật điểm chỉ. Vui lòng ký tay.')
    expect(captureCalls(calls)[0].signal?.aborted).toBe(true)
    expect(screen.queryByRole('button', { name: 'Điểm chỉ thay chữ ký' })).not.toBeInTheDocument()
  })

  it('máy chủ tắt điểm chỉ khi người bệnh đã lấy dấu, rồi bật lại trong cùng lượt: ảnh vừa lấy đã bỏ, phải lấy dấu lại mới xác nhận được', async () => {
    const user = userEvent.setup()
    let fingerprintOn = true
    const { calls } = mockApi(
      routes({ 'GET /api/v1/kiosk/config': () => json(fingerprintOn ? config : { ...baseConfig, fingerprint: null }) }),
    )
    const app = await toSign(user)
    await toCapture(user)
    await takeFingerprint(user)

    fingerprintOn = false
    await act(() => app.queryClient.refetchQueries({ queryKey: kioskKeys.config }))
    expect(await screen.findByRole('heading', { name: 'Ký tên cho các phiếu' })).toBeInTheDocument()
    expect(screen.getByRole('alert')).toHaveTextContent('Kiosk chưa bật điểm chỉ. Vui lòng ký tay.')

    // Bật lại: kiểm tra lại máy đọc, có nút; đồng ý lại rồi tới bước lấy dấu thì chưa có ảnh nào.
    fingerprintOn = true
    await act(() => app.queryClient.refetchQueries({ queryKey: kioskKeys.config }))
    await toCapture(user)
    expect(preview()).not.toBeInTheDocument()
    expect(screen.getByText('Dấu vân tay sẽ hiện ở đây sau khi lấy dấu.')).toBeInTheDocument()
    expect(screen.getByRole('button', { name: 'Lấy dấu' })).toBeEnabled()
    expect(confirmButton()).toBeDisabled()
    await user.click(confirmButton())
    expect(submitCalls(calls)).toHaveLength(0)
  })

  it('câu đồng ý đổi phiên bản khi người bệnh đang ở bước lấy dấu: gửi đúng phiên bản đã đồng ý, không gửi phiên bản chưa đọc; máy chủ từ chối thì mời đọc câu mới', async () => {
    const user = userEvent.setup()
    let consent = CONSENT_V1
    const { calls } = mockApi(
      routes({
        'GET /api/v1/kiosk/config': () => json({ ...baseConfig, fingerprint: consent }),
        // Như máy chủ: chỉ nhận phiên bản câu đồng ý đang dùng.
        'POST /api/v1/kiosk/submit': (call: ApiCall) =>
          bodyOf(call).fingerprint?.consentVersion === consent.consentVersion
            ? json(submitted)
            : problem(422, 'Nội dung đồng ý đã thay đổi. Vui lòng đọc lại và đồng ý.', { code: 'kiosk.fingerprint_consent_outdated' }),
      }),
    )
    const app = await toSign(user)
    await toCapture(user)
    await takeFingerprint(user)

    // Máy chủ đổi câu đồng ý sang phiên bản 2; kiosk tải lại cấu hình khi người bệnh còn ở bước lấy dấu.
    consent = CONSENT_V2
    await act(() => app.queryClient.refetchQueries({ queryKey: kioskKeys.config }))
    expect(screen.getByRole('heading', { name: 'Điểm chỉ cho các phiếu' })).toBeInTheDocument()
    await user.click(confirmButton())

    await waitFor(() => expect(submitCalls(calls)).toHaveLength(1))
    expect(bodyOf(submitCalls(calls)[0]).fingerprint).toMatchObject({ consentVersion: '1' })
    expect(await screen.findByRole('heading', { name: CONSENT_V2.consentTitle })).toBeInTheDocument()
    expect(screen.queryByRole('heading', { name: 'Ông/bà đã ký xong 2 phiếu' })).not.toBeInTheDocument()
  })

  it('máy chủ báo chưa bật điểm chỉ (422 kiosk.fingerprint_disabled) mà cấu hình tải lại vẫn có điểm chỉ: vẫn thôi điểm chỉ tới hết lượt', async () => {
    const user = userEvent.setup()
    const { calls } = mockApi(
      routes({
        'POST /api/v1/kiosk/submit': (call: ApiCall) =>
          bodyOf(call).fingerprint
            ? problem(422, 'Kiosk chưa bật điểm chỉ. Vui lòng ký tay.', { code: 'kiosk.fingerprint_disabled' })
            : json(submitted),
      }),
    )
    await toSign(user)
    await toCapture(user)
    await takeFingerprint(user)
    const configsBefore = configCalls(calls).length
    await user.click(confirmButton())

    expect(await screen.findByRole('alert')).toHaveTextContent('Kiosk chưa bật điểm chỉ. Vui lòng ký tay.')
    await waitFor(() => expect(configCalls(calls)).toHaveLength(configsBefore + 1))
    await settle()
    expect(screen.getByRole('heading', { name: 'Ký tên cho các phiếu' })).toBeInTheDocument()
    expect(screen.queryByRole('button', { name: 'Điểm chỉ thay chữ ký' })).not.toBeInTheDocument()

    // Tới hết lượt: quay lại rồi vào lại vẫn chỉ ký tay, không hỏi lại máy đọc.
    await user.click(screen.getByRole('button', { name: 'Quay lại' }))
    await user.click(await screen.findByRole('button', { name: 'Đúng, tiếp tục' }))
    expect(await screen.findByRole('heading', { name: 'Ký tên cho các phiếu' })).toBeInTheDocument()
    await settle()
    expect(screen.queryByRole('button', { name: 'Điểm chỉ thay chữ ký' })).not.toBeInTheDocument()
    expect(statusCalls(calls)).toHaveLength(1)
    sign()
    await user.click(screen.getByRole('button', { name: 'Ký xác nhận cho cả 2 phiếu' }))
    expect(await screen.findByRole('heading', { name: 'Ông/bà đã ký xong 2 phiếu' })).toBeInTheDocument()
    expect(bodyOf(submitCalls(calls)[1])).not.toHaveProperty('fingerprint')
  })
})

describe('lưu phiếu điểm chỉ không rõ kết quả (như quyết định 129)', () => {
  it('máy chủ không trả lời: hết 40 giây thì thôi chờ, bỏ ảnh vân tay, báo chưa rõ đã lưu; muốn gửi lại phải lấy dấu lại', async () => {
    vi.useFakeTimers({ shouldAdvanceTime: true })
    const user = userEvent.setup({ advanceTimers: vi.advanceTimersByTime })
    let sent = 0
    const { calls } = mockApi(routes({ 'POST /api/v1/kiosk/submit': (call: ApiCall) => (++sent === 1 ? noAnswer(call) : json(submitted)) }))
    await toSign(user)
    await toCapture(user)
    await takeFingerprint(user)
    await user.click(confirmButton())

    // Đang lưu: không đổi ảnh, không đổi ngón, không đổi lời xác nhận, không bỏ dở.
    expect(screen.getByRole('button', { name: 'Đang lưu…' })).toBeDisabled()
    expect(screen.getByRole('button', { name: 'Lấy lại' })).toBeDisabled()
    expect(screen.getByRole('button', { name: 'Dùng ngón khác' })).toBeDisabled()
    expect(screen.getByRole('button', { name: /Tôi đã nghe, hiểu và đồng ý/ })).toBeDisabled()
    expect(screen.getByRole('button', { name: /Tự nhập nội dung khác/ })).toBeDisabled()
    expect(screen.getByRole('button', { name: 'Ký tay thay' })).toBeDisabled()
    expect(screen.getByRole('button', { name: 'Làm lại từ đầu' })).toBeDisabled()
    act(() => {
      vi.advanceTimersByTime(KIOSK_REQUEST_TIMEOUT_MS - 1_000)
    })
    expect(submitCalls(calls)[0].signal?.aborted).toBe(false)
    act(() => {
      vi.advanceTimersByTime(2_000)
    })
    expect(await screen.findByRole('alert')).toHaveTextContent(SAVE_UNKNOWN_MESSAGE)
    expect(submitCalls(calls)[0].signal?.aborted).toBe(true)
    expect(preview()).not.toBeInTheDocument()
    expect(screen.getByRole('button', { name: 'Làm lại từ đầu' })).toBeEnabled()
    // Chạm lại nút không gửi lại phiếu.
    expect(confirmButton()).toBeDisabled()
    await user.click(confirmButton())
    expect(submitCalls(calls)).toHaveLength(1)

    // Nhân viên kiểm tra xong: lấy dấu lại rồi gửi lần hai bằng yêu cầu mới.
    await takeFingerprint(user)
    await user.click(confirmButton())
    expect(await screen.findByRole('heading', { name: 'Ông/bà đã ký xong 2 phiếu' })).toBeInTheDocument()
    expect(submitCalls(calls)).toHaveLength(2)
    expect(submitCalls(calls)[1].signal?.aborted).toBe(false)
  })

  it.each([
    ['lỗi hệ thống của máy chủ (500)', () => problem(500, 'Đã xảy ra lỗi hệ thống')],
    [
      'mất kết nối giữa chừng',
      () => {
        throw new TypeError('Failed to fetch')
      },
    ],
    ['trả lời 2xx không đúng dạng', () => json({})],
  ])('%s: chưa rõ đã lưu hay chưa, bỏ ảnh vân tay; chưa lấy dấu lại thì không gửi lại được', async (_, answer) => {
    const user = userEvent.setup()
    const onDone = vi.fn()
    const { calls } = mockApi(routes({ 'POST /api/v1/kiosk/submit': answer }))
    renderSign(config, { onDone })
    await toCapture(user)
    await takeFingerprint(user)
    await user.click(confirmButton())

    expect(await screen.findByRole('alert')).toHaveTextContent(SAVE_UNKNOWN_MESSAGE)
    expect(screen.getByRole('heading', { name: 'Điểm chỉ cho các phiếu' })).toBeInTheDocument()
    expect(preview()).not.toBeInTheDocument()
    expect(confirmButton()).toBeDisabled()
    await user.click(confirmButton())
    expect(submitCalls(calls)).toHaveLength(1)
    expect(onDone).not.toHaveBeenCalled()
  })
})

describe('ảnh vân tay không ở lại khi lượt người bệnh kết thúc (quyết định 130)', () => {
  it('60 giây không chạm màn hình khi đang chờ ngón tay: về trang đầu, hủy lấy dấu', async () => {
    vi.useFakeTimers({ shouldAdvanceTime: true })
    const user = userEvent.setup({ advanceTimers: vi.advanceTimersByTime })
    const { calls } = mockApi(routes({ 'POST /v1/capture': waitingForFinger }))
    await toSign(user)
    await toCapture(user)
    act(() => {
      vi.advanceTimersByTime(45_000)
    })
    // Lệnh bấm không kèm chạm màn hình (không tính là chạm).
    fireEvent.click(screen.getByRole('button', { name: 'Lấy dấu' }))
    await waitFor(() => expect(captureCalls(calls)).toHaveLength(1))
    expect(captureCalls(calls)[0].signal?.aborted).toBe(false)

    act(() => {
      vi.advanceTimersByTime(16_000)
    })
    await waitFor(() => expect(screen.getByRole('heading', { name: /Xin chào/ })).toBeInTheDocument())
    expect(captureCalls(calls)[0].signal?.aborted).toBe(true)
    expect(screen.queryByText('Nguyễn Văn Giả Lập')).not.toBeInTheDocument()
  })

  it('“Làm lại từ đầu” khi đã có ảnh hoặc đang chờ ngón tay: hủy lấy dấu, ảnh không còn ở lượt sau', async () => {
    const user = userEvent.setup()
    let captures = 0
    const { calls } = mockApi(
      routes({ 'POST /v1/capture': (call: ApiCall) => (++captures === 1 ? json(helperCapture()) : waitingForFinger(call)) }),
    )
    await toSign(user)
    await toCapture(user)
    await takeFingerprint(user)
    await user.click(screen.getByRole('button', { name: 'Lấy lại' }))
    await waitFor(() => expect(captureCalls(calls)).toHaveLength(2))

    await user.click(screen.getByRole('button', { name: 'Làm lại từ đầu' }))
    expect(captureCalls(calls)[1].signal?.aborted).toBe(true)
    expect(await screen.findByRole('heading', { name: /Xin chào/ })).toBeInTheDocument()
    await lookup(user)
    await toCapture(user)
    expect(preview()).not.toBeInTheDocument()
    expect(screen.getByRole('button', { name: 'Lấy dấu' })).toBeEnabled()
  })

  it('nhân viên đăng xuất máy kiosk khi đang chờ ngón tay: hủy lấy dấu ngay, về trang đăng nhập', async () => {
    vi.useFakeTimers({ shouldAdvanceTime: true })
    const user = userEvent.setup({ advanceTimers: vi.advanceTimersByTime })
    const { calls } = mockApi(routes({ 'POST /v1/capture': waitingForFinger }))
    await toSign(user)
    await toCapture(user)
    await user.click(screen.getByRole('button', { name: 'Lấy dấu' }))
    await waitFor(() => expect(captureCalls(calls)).toHaveLength(1))

    const dialog = await openStaffDialog()
    await user.click(within(dialog).getByRole('button', { name: 'Đăng xuất máy kiosk' }))
    expect(captureCalls(calls)[0].signal?.aborted).toBe(true)
    expect(await screen.findByRole('button', { name: 'Đăng nhập' })).toBeInTheDocument()
  })

  it('màn hình ký đóng lại khi đang chờ ngón tay: hủy lấy dấu', async () => {
    const user = userEvent.setup()
    const { calls } = mockApi(routes({ 'POST /v1/capture': waitingForFinger }))
    const view = renderSign(config)
    await toCapture(user)
    await user.click(screen.getByRole('button', { name: 'Lấy dấu' }))
    await waitFor(() => expect(captureCalls(calls)).toHaveLength(1))

    view.unmount()
    expect(captureCalls(calls)[0].signal?.aborted).toBe(true)
  })
})

describe('dòng “Máy đọc vân tay” trong hộp dành cho nhân viên (quyết định 130)', () => {
  it('chỉ kiểm tra khi nhân viên bấm “Kiểm tra”; sẵn sàng thì hiện tên máy đọc; không lấy dấu', async () => {
    vi.useFakeTimers({ shouldAdvanceTime: true })
    const user = userEvent.setup({ advanceTimers: vi.advanceTimersByTime })
    const { calls } = mockApi(routes())
    renderApp('/kiosk')
    await screen.findByRole('button', { name: /Nhập mã y tế hoặc số CCCD/ })
    const dialog = await openStaffDialog()

    const status = within(dialog).getByRole('status', { name: 'Máy đọc vân tay' })
    expect(status).toHaveTextContent('Bấm “Kiểm tra” để xem kiosk này điểm chỉ được chưa.')
    expect(helperCalls(calls)).toHaveLength(0)
    expect(loopbackQueries(permission)).toHaveLength(0)
    await user.click(within(dialog).getByRole('button', { name: 'Kiểm tra' }))
    await waitFor(() => expect(status).toHaveTextContent('Sẵn sàng (Máy đọc giả lập)'))
    expect(helperCalls(calls).map((c) => `${c.method} ${c.path}`)).toEqual(['GET /v1/status'])
  })

  it('máy chủ chưa bật điểm chỉ: hộp giữ nguyên như trước, không có dòng “Máy đọc vân tay”, không gọi chương trình điểm chỉ', async () => {
    vi.useFakeTimers({ shouldAdvanceTime: true })
    const { calls } = mockApi(routes({ 'GET /api/v1/kiosk/config': { ...baseConfig, fingerprint: null } }))
    renderApp('/kiosk')
    await screen.findByRole('button', { name: /Nhập mã y tế hoặc số CCCD/ })
    const dialog = await openStaffDialog()

    expect(within(dialog).getByRole('button', { name: 'Đăng xuất máy kiosk' })).toBeInTheDocument()
    expect(within(dialog).queryByRole('heading', { name: 'Máy đọc vân tay' })).not.toBeInTheDocument()
    expect(within(dialog).queryByRole('status', { name: 'Máy đọc vân tay' })).not.toBeInTheDocument()
    expect(within(dialog).queryByRole('button', { name: 'Kiểm tra' })).not.toBeInTheDocument()
    expect(within(dialog).queryByText(/vân tay|điểm chỉ/i)).not.toBeInTheDocument()
    await settle()
    expect(helperCalls(calls)).toHaveLength(0)
    expect(loopbackQueries(permission)).toHaveLength(0)
  })

  /** Trình duyệt chặn yêu cầu theo CSP của trang: báo sự kiện vi phạm CSP rồi yêu cầu thất bại như mất mạng. */
  const blockedByCsp = () => {
    document.dispatchEvent(Object.assign(new Event('securitypolicyviolation'), { blockedURI: `${FINGERPRINT_HELPER_ORIGIN}/v1/status` }))
    throw new TypeError('Failed to fetch')
  }

  type Reason = [name: string, enabled: boolean, arrange: () => Route | void, text: string, statusRequests: number]
  const reasons: Reason[] = [
    ['máy chủ chưa bật', false, () => {}, 'Chưa bật trên máy chủ', 0],
    ['máy tính bảng', true, () => asUserAgent(ANDROID_TABLET_UA), 'Chỉ dùng trên kiosk Windows', 0],
    [
      'chưa có chính sách trình duyệt',
      true,
      () => {
        installLoopbackPermission('prompt')
      },
      'Trình duyệt chưa được phép kết nối máy đọc (cần chính sách trình duyệt)',
      0,
    ],
    ['CSP của trang chặn', true, () => blockedByCsp, 'Trang web chưa cho phép kết nối máy đọc (CSP trên máy chủ)', 1],
    [
      'chương trình điểm chỉ chưa chạy',
      true,
      () => () => Promise.reject(new TypeError('Failed to fetch')),
      'Không kết nối được chương trình điểm chỉ trên máy này',
      1,
    ],
    ['khác phiên bản giao kèo', true, () => ({ ...helperReady, contract: 2 }), 'Chương trình điểm chỉ khác phiên bản', 1],
    [
      'đang lấy dấu',
      true,
      () => ({ ...helperReady, ready: false, busy: true }),
      'Máy đọc đang bận (đang lấy dấu), bấm “Kiểm tra” lại sau vài giây',
      1,
    ],
    ['chưa cắm máy đọc', true, () => ({ ...helperReady, ready: false, reader: null, problem: 'reader_missing' }), 'Chưa cắm máy đọc', 1],
    ['chưa cài thư viện', true, () => ({ ...helperReady, ready: false, reader: null, problem: 'sdk_missing' }), 'Chưa cài thư viện SecuGen', 1],
    ['máy đọc báo lỗi', true, () => ({ ...helperReady, ready: false, problem: 'reader_error' }), 'Máy đọc báo lỗi', 1],
  ]

  it.each(reasons)('%s: báo lý do đầu tiên chưa đạt', async (_, enabled, arrange, text, statusRequests) => {
    const status = arrange()
    const { calls } = mockApi(routes(status ? { 'GET /v1/status': status } : {}))
    const user = userEvent.setup()
    render(<KioskFingerprintStatus enabled={enabled} />)
    await user.click(screen.getByRole('button', { name: 'Kiểm tra' }))

    await waitFor(() => expect(screen.getByRole('status', { name: 'Máy đọc vân tay' })).toHaveTextContent(text))
    expect(helperCalls(calls)).toHaveLength(statusRequests)
    expect(captureCalls(calls)).toHaveLength(0)
  })
})
