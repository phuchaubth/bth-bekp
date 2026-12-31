import { fireEvent, screen, waitFor, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'
import type { HisAccountLink } from '../../api/emr'
import { Permissions } from '../../auth/permissions'
import { baseRoutes, session } from '../../test/fixtures'
import { mockApi, noContent } from '../../test/mockApi'
import { renderApp } from '../../test/renderApp'
import { SIGNATURE_INK, strokeWidth } from '../signing/signatureStyle'
import { grayToPngBase64, readPhotoAsGray, type GrayImage } from './signaturePhoto'

// jsdom không giải mã được ảnh: giả lập phần đọc ảnh và xuất PNG, giữ nguyên phần tách nét ký (test riêng ở signaturePhoto.test).
vi.mock('./signaturePhoto', async (importOriginal) => ({
  ...(await importOriginal<typeof import('./signaturePhoto')>()),
  readPhotoAsGray: vi.fn(),
  grayToPngBase64: vi.fn(),
}))

/** Ảnh chụp giả lập: giấy xám nhạt, một nét ký ngang đậm. */
function fakePhoto(withInk = true): GrayImage {
  const pixels = new Uint8ClampedArray(200 * 100).fill(225)
  if (withInk) for (let y = 48; y < 52; y++) for (let x = 30; x < 170; x++) pixels[y * 200 + x] = 40
  return { width: 200, height: 100, pixels }
}

/** jsdom không vẽ được canvas: giả lập phần vẽ và ảnh xuất ra của khung ký. */
function mockCanvas() {
  const context = { setTransform: vi.fn(), fillRect: vi.fn(), clearRect: vi.fn(), beginPath: vi.fn(), moveTo: vi.fn(), lineTo: vi.fn(), stroke: vi.fn() }
  vi.spyOn(HTMLCanvasElement.prototype, 'getContext').mockReturnValue(context as never)
  vi.spyOn(HTMLCanvasElement.prototype, 'toDataURL').mockReturnValue('data:image/png;base64,Q0hVX0tZX01BVQ==')
  vi.spyOn(HTMLCanvasElement.prototype, 'getBoundingClientRect').mockReturnValue(
    { left: 0, top: 0, right: 600, bottom: 200, width: 600, height: 200, x: 0, y: 0, toJSON: () => ({}) } as DOMRect,
  )
  return context as typeof context & { strokeStyle?: string; lineWidth?: number }
}

function drawStroke(canvas: HTMLElement) {
  fireEvent.pointerDown(canvas, { clientX: 40, clientY: 120, pointerId: 1, pointerType: 'mouse' })
  fireEvent.pointerMove(canvas, { clientX: 160, clientY: 80, pointerId: 1, pointerType: 'mouse' })
  fireEvent.pointerMove(canvas, { clientX: 260, clientY: 140, pointerId: 1, pointerType: 'mouse' })
  fireEvent.pointerUp(canvas, { clientX: 260, clientY: 140, pointerId: 1, pointerType: 'mouse' })
}

describe('Tài khoản của tôi: chữ ký mẫu', () => {
  beforeEach(() => {
    mockCanvas()
    URL.createObjectURL = vi.fn(() => 'blob:chu-ky-mau')
    URL.revokeObjectURL = vi.fn()
  })
  afterEach(() => vi.restoreAllMocks())

  it('ký chữ ký mẫu trong khung rồi lưu; xóa sau khi xác nhận', async () => {
    let saved = false
    const { calls } = mockApi({
      ...baseRoutes(session()),
      'GET /api/v1/account/signature-specimen': () =>
        saved ? new Response('PNG-gia-lap', { headers: { 'Content-Type': 'image/png' } }) : new Response(null, { status: 404 }),
      'PUT /api/v1/account/signature-specimen': () => {
        saved = true
        return { updatedAtUtc: '2026-11-14T08:00:00Z' }
      },
      'DELETE /api/v1/account/signature-specimen': () => {
        saved = false
        return noContent()
      },
    })
    renderApp('/tai-khoan')
    const user = userEvent.setup()

    expect(await screen.findByText('Chưa có chữ ký mẫu')).toBeInTheDocument()
    await user.click(screen.getByRole('button', { name: /Ký chữ ký mẫu/ }))
    const dialog = await screen.findByRole('dialog', { name: 'Ký chữ ký mẫu' })
    expect(within(dialog).getByRole('button', { name: 'Lưu chữ ký mẫu' })).toBeDisabled()
    drawStroke(within(dialog).getByRole('img', { name: /Khung ký tên/ }))
    await user.click(within(dialog).getByRole('button', { name: 'Lưu chữ ký mẫu' }))

    expect(await screen.findByRole('img', { name: 'Chữ ký mẫu của bạn' })).toHaveAttribute('src', 'blob:chu-ky-mau')
    expect(calls.find((c) => c.method === 'PUT')!.body).toEqual({ image: 'Q0hVX0tZX01BVQ==' })

    await user.click(screen.getByRole('button', { name: /Xóa/ }))
    await user.click(await screen.findByRole('button', { name: 'Xóa' }))
    await waitFor(() => expect(screen.getByText('Chưa có chữ ký mẫu')).toBeInTheDocument())
  })

  it('có khung chữ ký của bệnh viện: chữ ký mẫu và khung vẽ nằm trong khung; nét mực xanh, dày gấp đôi', async () => {
    const context = mockCanvas()
    mockApi({
      ...baseRoutes(session()),
      // Khung giả lập (kích thước ảnh khung thật của bệnh viện: ngang 4:3).
      'GET /api/v1/branding/signature-frame': { contentType: 'image/png', width: 1440, height: 1080, updatedAtUtc: '2026-11-15T09:00:00Z' },
      'GET /api/v1/account/signature-specimen': () => new Response('PNG-gia-lap', { headers: { 'Content-Type': 'image/png' } }),
    })
    renderApp('/tai-khoan')
    const user = userEvent.setup()
    const frameUrl = '/api/v1/branding/signature-frame/image?v=2026-11-15T09%3A00%3A00Z'

    const specimen = await screen.findByRole('img', { name: 'Chữ ký mẫu của bạn' })
    const box = await screen.findByTestId('signature-frame')
    expect(box).toContainElement(specimen)
    expect(box.style.backgroundImage).toContain(frameUrl)

    await user.click(screen.getByRole('button', { name: /Ký lại chữ ký mẫu/ }))
    const dialog = await screen.findByRole('dialog', { name: 'Ký chữ ký mẫu' })
    const canvas = within(dialog).getByRole('img', { name: /Khung ký tên/ })
    expect(canvas.style.backgroundImage).toContain(frameUrl)
    expect(within(dialog).getByText(/Ký vào khoảng trống trong khung/)).toBeInTheDocument()
    drawStroke(canvas)
    expect(context.strokeStyle).toBe(SIGNATURE_INK)
    // Khung giả lập rộng 600 điểm ảnh, devicePixelRatio = 1: nét 5 (gấp đôi nét cũ 2,5).
    expect(context.lineWidth).toBe(5)
  })

  it('nét ký to dần theo bề rộng khung để cân đối: điện thoại 5, kiosk 32 inch khoảng 9', () => {
    expect(strokeWidth(343)).toBe(5)
    expect(strokeWidth(600)).toBe(5)
    expect(strokeWidth(1080)).toBe(9)
  })

  it('tải ảnh chụp chữ ký: xem trước đã xóa nền, chỉnh độ đậm, xoay; lưu ảnh đã xử lý làm chữ ký mẫu', async () => {
    vi.mocked(readPhotoAsGray).mockResolvedValue(fakePhoto())
    vi.mocked(grayToPngBase64).mockImplementation((image, tint) => `${tint ? 'XEM' : 'LUU'}-${image.width}x${image.height}`)
    let saved = false
    const { calls } = mockApi({
      ...baseRoutes(session()),
      'GET /api/v1/account/signature-specimen': () =>
        saved ? new Response('PNG-gia-lap', { headers: { 'Content-Type': 'image/png' } }) : new Response(null, { status: 404 }),
      'PUT /api/v1/account/signature-specimen': () => {
        saved = true
        return { updatedAtUtc: '2026-12-10T08:00:00Z' }
      },
    })
    renderApp('/tai-khoan')
    const user = userEvent.setup({ applyAccept: false })

    await user.click(await screen.findByRole('button', { name: /Tải ảnh chữ ký/ }))
    const dialog = await screen.findByRole('dialog', { name: 'Tải ảnh chữ ký' })
    const save = within(dialog).getByRole('button', { name: 'Lưu chữ ký mẫu' })
    expect(save).toBeDisabled()

    // File không phải ảnh: báo lỗi, không đọc.
    await user.upload(within(dialog).getByLabelText('Chọn ảnh chữ ký'), new File(['x'], 'chu-ky.pdf', { type: 'application/pdf' }))
    expect(await within(dialog).findByText('Chỉ nhận ảnh JPG, PNG hoặc WebP.')).toBeInTheDocument()
    expect(readPhotoAsGray).not.toHaveBeenCalled()

    const file = new File(['anh-gia-lap'], 'chu-ky.jpg', { type: 'image/jpeg' })
    await user.upload(within(dialog).getByLabelText('Chọn ảnh chữ ký'), file)
    // Xem trước: đã cắt sát nét ký (140 × 4 cộng lề 8) và tô mực xanh.
    expect(await within(dialog).findByRole('img', { name: 'Xem trước chữ ký mẫu' })).toHaveAttribute('src', 'data:image/png;base64,XEM-156x20')
    expect(readPhotoAsGray).toHaveBeenLastCalledWith(file, 0)
    expect(within(dialog).getByRole('slider', { name: 'Độ đậm nét' })).toBeInTheDocument()

    await user.click(within(dialog).getByRole('button', { name: /Xoay ảnh/ }))
    await waitFor(() => expect(readPhotoAsGray).toHaveBeenLastCalledWith(file, 90))

    await user.click(within(dialog).getByRole('button', { name: 'Lưu chữ ký mẫu' }))
    expect(await screen.findByRole('img', { name: 'Chữ ký mẫu của bạn' })).toHaveAttribute('src', 'blob:chu-ky-mau')
    // Gửi ảnh đã xử lý (xám, không tô màu), không gửi ảnh gốc.
    expect(calls.find((c) => c.method === 'PUT')!.body).toEqual({ image: 'LUU-156x20' })
  })

  it('ảnh không tách được chữ ký: báo cách chụp lại, không cho lưu', async () => {
    vi.mocked(readPhotoAsGray).mockResolvedValue(fakePhoto(false))
    vi.mocked(grayToPngBase64).mockReturnValue('KHONG-DUNG')
    mockApi({ ...baseRoutes(session()), 'GET /api/v1/account/signature-specimen': () => new Response(null, { status: 404 }) })
    renderApp('/tai-khoan')
    const user = userEvent.setup()

    await user.click(await screen.findByRole('button', { name: /Tải ảnh chữ ký/ }))
    const dialog = await screen.findByRole('dialog', { name: 'Tải ảnh chữ ký' })
    await user.upload(within(dialog).getByLabelText('Chọn ảnh chữ ký'), new File(['x'], 'trang.png', { type: 'image/png' }))
    expect(await within(dialog).findByText(/Không tách được chữ ký khỏi nền/)).toBeInTheDocument()
    expect(within(dialog).getByRole('button', { name: 'Lưu chữ ký mẫu' })).toBeDisabled()
  })
})

// Phiếu tự gửi lên HIS đứng tên người ký nên người ký cũng liên kết tài khoản HIS được ở trang này (quyết định 206).
describe('Tài khoản của tôi: tài khoản HIS', () => {
  const ACCOUNT = '/api/v1/emr/account-link'
  const account = (overrides: Partial<HisAccountLink> = {}): HisAccountLink => ({
    target: 'Test',
    enabled: true,
    linked: false,
    employeeId: null,
    employeeName: null,
    linkedAtUtc: null,
    waitingForms: 0,
    ...overrides,
  })
  const open = (permissions: string[], routes: Parameters<typeof mockApi>[0], emrFiling = true) => {
    const { calls } = mockApi({
      ...baseRoutes(session({ permissions })),
      'GET /api/v1/features': { his: false, smartCa: false, patientSource: false, departmentsFromHis: false, emrFiling },
      ...routes,
    })
    const { queryClient, unmount } = renderApp('/tai-khoan')
    return {
      calls,
      unmount,
      asked: () => calls.some((c) => c.path === ACCOUNT),
      /** Trang đã hiện, máy chủ đã trả lời hết: từ đây thẻ không hiện thêm nữa. */
      settled: async () => {
        expect(await screen.findByRole('heading', { name: 'Tài khoản của tôi' })).toBeInTheDocument()
        await waitFor(() => expect(queryClient.getQueryData(['features'])).toBeDefined())
        await waitFor(() => expect(queryClient.isFetching()).toBe(0))
      },
    }
  }

  it('người ký có phiếu đang chờ: thẻ nói rõ số phiếu; liên kết xong thì hết nhắc', async () => {
    let saved = account({ waitingForms: 4 })
    const { calls } = open([Permissions.ConsentsRead, Permissions.ConsentsSign], {
      [`GET ${ACCOUNT}`]: () => saved,
      [`POST ${ACCOUNT}`]: () =>
        (saved = account({ linked: true, employeeId: 'GL-01', employeeName: 'Nhân viên HIS (giả lập)', linkedAtUtc: '2026-12-31T01:00:00Z' })),
    })
    const user = userEvent.setup()

    expect(await screen.findByText('4 phiếu bạn đã ký đang chờ bạn liên kết để lên HIS.')).toBeInTheDocument()
    expect(screen.getByText('Tài khoản HIS')).toBeInTheDocument()
    await user.click(screen.getByRole('button', { name: 'Liên kết tài khoản HIS' }))
    const dialog = await screen.findByRole('dialog')
    await user.type(within(dialog).getByLabelText('Tài khoản HIS'), 'nv.gialap')
    await user.type(within(dialog).getByLabelText('Mật khẩu HIS'), 'mat-khau-gia-lap')
    await user.click(within(dialog).getByRole('button', { name: 'Liên kết' }))

    expect(await screen.findByText('Nhân viên HIS (giả lập)')).toBeInTheDocument()
    expect(screen.queryByText(/đang chờ bạn liên kết/)).not.toBeInTheDocument()
    expect(calls.find((c) => c.method === 'POST' && c.path === ACCOUNT)?.body).toEqual({ username: 'nv.gialap', password: 'mat-khau-gia-lap' })
  })

  it.each([
    ['nhận định của điều dưỡng', Permissions.AssessmentsRecord],
    ['nhận định của bác sĩ', Permissions.AssessmentsRecordDoctor],
  ])('người ký phiếu %s cũng có thẻ; chưa có phiếu chờ thì không nói số phiếu', async (_, permission) => {
    open([permission], { [`GET ${ACCOUNT}`]: account() })

    expect(await screen.findByRole('button', { name: 'Liên kết tài khoản HIS' })).toBeInTheDocument()
    expect(screen.queryByText(/phiếu bạn đã ký/)).not.toBeInTheDocument()
  })

  it.each<[string, Partial<HisAccountLink>]>([
    ['việc đẩy PDF lên HIS đang tắt', { enabled: false }],
    ['máy chủ chưa cấu hình nối HIS', { target: null }],
  ])('%s: người ký không có thẻ, người đẩy PDF lên HIS vẫn có như trước', async (_, overrides) => {
    const routes = { [`GET ${ACCOUNT}`]: account(overrides) }
    const signer = open([Permissions.ConsentsSign], routes)
    await signer.settled()
    expect(signer.asked()).toBe(true)
    expect(screen.queryByText('Tài khoản HIS')).not.toBeInTheDocument()
    signer.unmount()

    open([Permissions.EmrSend], routes)
    expect(await screen.findByRole('button', { name: 'Liên kết tài khoản HIS' })).toBeInTheDocument()
  })

  it.each([
    ['tài khoản không ký phiếu, không đẩy PDF lên HIS', [Permissions.ConsentsRead], true],
    ['máy chủ chưa nối HIS', [Permissions.ConsentsSign, Permissions.EmrSend], false],
  ])('%s: không có thẻ, không hỏi tài khoản HIS', async (_, permissions, emrFiling) => {
    const { asked, settled } = open(permissions, { [`GET ${ACCOUNT}`]: account() }, emrFiling)

    await settled()
    expect(asked()).toBe(false)
    expect(screen.queryByText('Tài khoản HIS')).not.toBeInTheDocument()
  })
})
