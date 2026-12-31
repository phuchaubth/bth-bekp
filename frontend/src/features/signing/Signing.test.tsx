import { act, fireEvent, screen, waitFor, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'
import type { ConsentFormDetail } from '../../api/consentForms'
import type { TemplateDefinition } from '../../api/consentTemplates'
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
import { anonymous, baseRoutes, session } from '../../test/fixtures'
import { json, mockApi, problem, type ApiCall } from '../../test/mockApi'
import { renderApp } from '../../test/renderApp'
import { FINGERPRINT_HELPER_ORIGIN } from '../fingerprint/fingerprintOrigin'
import { signingSession, type SigningSession } from './signingSession'

// Dữ liệu giả lập, không phải người thật.
const definition: TemplateDefinition = {
  title: 'Giấy cam kết',
  sections: [{ title: 'Nội dung', blocks: [{ type: 'confirm', key: 'acknowledged', label: 'Tôi đã đọc và hiểu nội dung cam kết.', required: true }] }],
}

const receptionist = () =>
  session({
    userName: 'tiepdon.demo',
    fullName: 'Tiếp đón Demo',
    roles: [{ id: 'r-rec', code: 'RECEPTIONIST', name: 'Tiếp đón' }],
    permissions: [Permissions.ConsentsRead, Permissions.ConsentsCreate, Permissions.ConsentsSign],
  })

const pending = (overrides: Partial<ConsentFormDetail> = {}): ConsentFormDetail => ({
  id: 'f-1',
  formNo: 'PDT-2026-000001',
  status: 'PendingSignature',
  templateId: 't-ck',
  templateCode: 'CK-01',
  templateName: 'Giấy cam kết sử dụng dịch vụ',
  templateVersionId: 'v-1',
  templateVersionNo: 1,
  hospitalSignerRoleCode: 'RECEPTIONIST',
  definition,
  data: { acknowledged: true },
  scores: {},
  issues: {},
  patient: {
    id: 'p-1',
    fullName: 'Phạm Thị Dung',
    dateOfBirth: '1988-04-05',
    gender: 'Female',
    citizenId: '036188000125',
    phoneNumber: null,
    address: null,
    patientCode: null,
  },
  signerKind: 'Patient',
  representative: null,
  departmentId: 'd-kkb',
  departmentName: 'Khoa Khám bệnh',
  createdByUserId: 'u-1',
  createdByName: 'Tiếp đón Demo',
  createdAtUtc: '2026-11-11T02:00:00Z',
  updatedAtUtc: '2026-11-11T02:05:00Z',
  submittedAtUtc: '2026-11-11T02:05:00Z',
  completedAtUtc: null,
  cancelledAtUtc: null,
  cancelReason: null,
  revokedAtUtc: null,
  revokeReason: null,
  decision: null,
  signatures: [],
  steps: [],
  signedPdfSha256: null,
  replacesForm: null,
  replacedBy: null,
  notices: [],
  actions: {
    canEdit: false,
    canSubmit: false,
    canReturnToDraft: true,
    canCancel: true,
    canStartSigning: true,
    canConfirmStep: false,
    canConfirm: false,
    canRevoke: false,
    canReplace: false,
  },
  ...overrides,
})

const future = () => new Date(Date.now() + 30 * 60_000).toISOString()

/** jsdom không vẽ được canvas: giả lập phần vẽ và ảnh xuất ra. */
function mockCanvas() {
  const context = { setTransform: vi.fn(), fillRect: vi.fn(), clearRect: vi.fn(), beginPath: vi.fn(), moveTo: vi.fn(), lineTo: vi.fn(), stroke: vi.fn() }
  vi.spyOn(HTMLCanvasElement.prototype, 'getContext').mockReturnValue(context as never)
  vi.spyOn(HTMLCanvasElement.prototype, 'toDataURL').mockReturnValue('data:image/png;base64,QU5IX0NIVV9LWQ==')
  vi.spyOn(HTMLCanvasElement.prototype, 'getBoundingClientRect').mockReturnValue(
    { left: 0, top: 0, right: 600, bottom: 200, width: 600, height: 200, x: 0, y: 0, toJSON: () => ({}) } as DOMRect,
  )
}

/** Ký một nét bằng ngón tay (Pointer Events kiểu cảm ứng). */
function drawStroke(canvas: HTMLElement) {
  fireEvent.pointerDown(canvas, { clientX: 40, clientY: 120, pointerId: 1, pointerType: 'touch' })
  fireEvent.pointerMove(canvas, { clientX: 120, clientY: 80, pointerId: 1, pointerType: 'touch' })
  fireEvent.pointerMove(canvas, { clientX: 220, clientY: 140, pointerId: 1, pointerType: 'touch' })
  fireEvent.pointerUp(canvas, { clientX: 220, clientY: 140, pointerId: 1, pointerType: 'touch' })
}

beforeEach(() => mockCanvas())

afterEach(() => signingSession.clear())

describe('Chuyển sang chế độ ký', () => {
  it('lấy token phiên ký, đóng phiên đăng nhập của nhân viên rồi mở màn hình ký', async () => {
    const { calls } = mockApi({
      ...baseRoutes(receptionist()),
      'GET /api/v1/consent-forms/f-1': pending(),
      'POST /api/v1/consent-forms/f-1/signing-session': { token: 'token-phien-ky', expiresAtUtc: future() },
    })
    const { router } = renderApp('/phieu-dong-thuan/f-1')
    const user = userEvent.setup()

    await user.click(await screen.findByRole('button', { name: /Ký trên điện thoại/ }))
    const dialog = await screen.findByRole('dialog', { name: 'Chuyển sang chế độ ký' })
    expect(within(dialog).getByText(/Phiên đăng nhập của bạn trên máy này sẽ được đóng/)).toBeInTheDocument()
    expect(within(dialog).getByText(/chọn Đồng ý hoặc Từ chối và ký tay/)).toBeInTheDocument()
    await user.click(within(dialog).getByRole('button', { name: 'Bắt đầu ký' }))

    await waitFor(() => expect(router.state.location.pathname).toBe('/ky-phieu'))
    expect(await screen.findByText('Nội dung phiếu (chỉ đọc)')).toBeInTheDocument()
    await waitFor(() => expect(calls.some((c) => c.path === '/api/v1/auth/logout')).toBe(true))
    expect(signingSession.get()?.token).toBe('token-phien-ky')
    expect(screen.queryByRole('menu')).not.toBeInTheDocument()

    // Quay lại trang cũ (nút Back): vẫn bị giữ ở màn hình ký.
    await router.navigate('/nguoi-benh')
    await waitFor(() => expect(router.state.location.pathname).toBe('/ky-phieu'))
  })

  it('mẫu chỉ ký xác nhận (không hỏi ý kiến): hộp thoại không nhắc chọn Đồng ý hoặc Từ chối', async () => {
    mockApi({
      ...baseRoutes(receptionist()),
      'GET /api/v1/consent-forms/f-1': pending({ definition: { ...definition, signatures: { decision: 'none' } } }),
    })
    renderApp('/phieu-dong-thuan/f-1')
    const user = userEvent.setup()

    await user.click(await screen.findByRole('button', { name: /Ký trên điện thoại/ }))
    const dialog = await screen.findByRole('dialog', { name: 'Chuyển sang chế độ ký' })

    expect(within(dialog).getByText(/đọc lại nội dung, rồi ký tay xác nhận/)).toBeInTheDocument()
    expect(within(dialog).queryByText(/Đồng ý|Từ chối/)).not.toBeInTheDocument()
  })
})

describe('Màn hình ký trên điện thoại (màn hình 6)', () => {
  const staffLogin = (call: { body: unknown }) =>
    (call.body as { password: string }).password === 'Mat-Khau-Dung-2026'
      ? receptionist()
      : problem(401, 'Tên đăng nhập hoặc mật khẩu không đúng.', { code: 'auth.invalid_credentials' })

  it('phải chọn ý kiến và ký mới xác nhận được; gửi bằng token phiên ký; nhân viên đăng nhập lại để thoát', async () => {
    signingSession.set({ token: 'token-phien-ky', expiresAtUtc: future(), form: pending(), staffUserName: 'tiepdon.demo' })
    const { calls } = mockApi({
      ...baseRoutes(anonymous),
      'POST /api/v1/consent-forms/f-1/patient-signature': { decision: 'Agreed', signedAtUtc: '2026-11-11T02:10:00Z' },
      'POST /api/v1/auth/login': staffLogin,
      'GET /api/v1/consent-forms/f-1': pending(),
    })
    const { router } = renderApp('/ky-phieu')
    const user = userEvent.setup()

    const confirm = await screen.findByRole('button', { name: 'Xác nhận chữ ký' })
    expect(screen.getByText(/Phạm Thị Dung \(người bệnh\)/)).toBeInTheDocument()
    expect(confirm).toBeDisabled()

    // Nút chọn kiểu nút bấm: ô radio thật bị ẩn, người dùng bấm vào nhãn.
    await user.click(screen.getByText('Đồng ý'))
    expect(confirm).toBeDisabled()
    drawStroke(screen.getByRole('img', { name: /Khung ký tên/ }))
    expect(confirm).toBeEnabled()
    await user.click(confirm)

    expect(await screen.findByText('Đã ghi nhận chữ ký')).toBeInTheDocument()
    const signature = calls.find((c) => c.path === '/api/v1/consent-forms/f-1/patient-signature')!
    expect(signature.headers.Authorization).toBe('Bearer token-phien-ky')
    expect(signature.body).toEqual({ decision: 'Agreed', image: 'QU5IX0NIVV9LWQ==' })

    // Mật khẩu sai: vẫn ở chế độ ký.
    expect(screen.getByLabelText('Tên đăng nhập')).toHaveValue('tiepdon.demo')
    await user.type(screen.getByLabelText('Mật khẩu'), 'sai-mat-khau')
    await user.click(screen.getByRole('button', { name: /Đăng nhập và thoát chế độ ký/ }))
    expect(await screen.findByText('Tên đăng nhập hoặc mật khẩu không đúng.')).toBeInTheDocument()
    expect(router.state.location.pathname).toBe('/ky-phieu')

    await user.clear(screen.getByLabelText('Mật khẩu'))
    await user.type(screen.getByLabelText('Mật khẩu'), 'Mat-Khau-Dung-2026')
    await user.click(screen.getByRole('button', { name: /Đăng nhập và thoát chế độ ký/ }))

    await waitFor(() => expect(router.state.location.pathname).toBe('/phieu-dong-thuan/f-1'))
    expect(signingSession.get()).toBeNull()
  })

  it('giấy cam kết nhập viện (quyết định 202): nhân viên đăng nhập lại thì về phiếu ở danh sách nội trú', async () => {
    const form = pending({ templateCode: '40-BV2', templateName: 'Giấy cam kết nhập viện (giả lập)' })
    signingSession.set({ token: 'token-phien-ky', expiresAtUtc: future(), form, staffUserName: 'tiepdon.demo' })
    mockApi({ ...baseRoutes(anonymous), 'POST /api/v1/auth/login': staffLogin, 'GET /api/v1/consent-forms/f-1': form })
    const { router } = renderApp('/ky-phieu')
    const visited: string[] = []
    router.subscribe(({ location }) => visited.push(location.pathname))
    const user = userEvent.setup()

    await user.click(await screen.findByRole('button', { name: /Nhân viên: thoát chế độ ký/ }))
    await user.type(screen.getByLabelText('Mật khẩu'), 'Mat-Khau-Dung-2026')
    await user.click(screen.getByRole('button', { name: /Đăng nhập và thoát chế độ ký/ }))

    expect(await screen.findByRole('heading', { name: form.templateName, level: 3 })).toBeInTheDocument()
    // Vào thẳng, không qua đường dẫn ngoại trú rồi mới sửa địa chỉ.
    expect(visited).toEqual(['/phieu-nhap-vien/f-1'])
  })

  it('câu người ký chọn khi ký (quyết định 105): phải chọn mới ký được, lựa chọn gửi kèm chữ ký', async () => {
    const withChoice: TemplateDefinition = {
      title: 'Phiếu đăng ký (giả lập)',
      signatures: { decision: 'none' },
      sections: [
        {
          blocks: [
            {
              type: 'choice',
              key: 'examType',
              label: 'Tôi đã hiểu rõ và lựa chọn khám chữa bệnh theo chế độ',
              required: true,
              signerChoice: true,
              options: [
                { value: 'insurance', label: 'Bảo hiểm y tế' },
                { value: 'onDemand', label: 'Khám theo yêu cầu' },
              ],
            },
          ],
        },
      ],
    }
    signingSession.set({
      token: 'token-phien-ky',
      expiresAtUtc: future(),
      form: pending({ definition: withChoice, data: {} }),
      staffUserName: 'tiepdon.demo',
    })
    const { calls } = mockApi({
      ...baseRoutes(anonymous),
      'POST /api/v1/consent-forms/f-1/patient-signature': { decision: null, signedAtUtc: '2026-11-11T02:10:00Z' },
    })
    renderApp('/ky-phieu')
    const user = userEvent.setup()

    const confirm = await screen.findByRole('button', { name: 'Xác nhận chữ ký' })
    // Trong nội dung phiếu (chỉ đọc) câu này ghi rõ do người ký chọn.
    expect(screen.getByText(/Người ký chọn khi ký/)).toBeInTheDocument()
    drawStroke(screen.getByRole('img', { name: /Khung ký tên/ }))
    expect(confirm).toBeDisabled()
    expect(screen.getByText(/Chọn câu trả lời ở trên/)).toBeInTheDocument()

    const group = screen.getByRole('radiogroup', { name: 'Tôi đã hiểu rõ và lựa chọn khám chữa bệnh theo chế độ' })
    await user.click(within(group).getByText('Khám theo yêu cầu'))
    expect(confirm).toBeEnabled()
    await user.click(confirm)

    expect(await screen.findByText('Đã ghi nhận chữ ký')).toBeInTheDocument()
    const signature = calls.find((c) => c.path === '/api/v1/consent-forms/f-1/patient-signature')!
    expect(signature.body).toEqual({ image: 'QU5IX0NIVV9LWQ==', choices: { examType: 'onDemand' } })
  })

  it('"Ký lại" xóa khung ký; máy chủ từ chối chữ ký thì báo lỗi và cho ký lại', async () => {
    signingSession.set({ token: 'token-phien-ky', expiresAtUtc: future(), form: pending(), staffUserName: 'tiepdon.demo' })
    mockApi({
      ...baseRoutes(anonymous),
      'POST /api/v1/consent-forms/f-1/patient-signature': () =>
        problem(422, 'Chưa có chữ ký: khung ký đang trống hoặc nét ký quá ngắn.', { code: 'consent_forms.signature_blank' }),
    })
    renderApp('/ky-phieu')
    const user = userEvent.setup()

    const confirm = await screen.findByRole('button', { name: 'Xác nhận chữ ký' })
    await user.click(screen.getByText('Từ chối'))
    const canvas = screen.getByRole('img', { name: /Khung ký tên/ })
    drawStroke(canvas)
    await user.click(screen.getByRole('button', { name: 'Ký lại' }))
    expect(confirm).toBeDisabled()

    drawStroke(canvas)
    await user.click(confirm)

    expect(await screen.findByText('Chưa có chữ ký: khung ký đang trống hoặc nét ký quá ngắn.')).toBeInTheDocument()
    // Vẫn ở màn hình ký và gửi lại được. jsdom không chạy hết hiệu ứng nên biểu tượng "đang gửi" còn trong tên nút.
    expect(screen.getByRole('button', { name: /Xác nhận chữ ký$/ })).toBeEnabled()
    expect(screen.getByRole('img', { name: /Khung ký tên/ })).toBeInTheDocument()
  })

  it('người đại diện ký: hiển thị đúng người ký và quan hệ', async () => {
    signingSession.set({
      token: 'token-phien-ky',
      expiresAtUtc: future(),
      form: pending({
        signerKind: 'Representative',
        representative: { id: 'r-1', fullName: 'Phạm Văn Chồng', relationship: 'Spouse', citizenId: '036085000777', phoneNumber: null },
      }),
      staffUserName: 'tiepdon.demo',
    })
    mockApi({ ...baseRoutes(anonymous) })
    renderApp('/ky-phieu')

    expect(await screen.findByText(/Phạm Văn Chồng \(Vợ\/Chồng\), ký thay cho người bệnh Phạm Thị Dung/)).toBeInTheDocument()
    expect(screen.getByText('Ý kiến của người đại diện')).toBeInTheDocument()
  })

  it('mẫu chỉ ký xác nhận (decision = none): không hỏi Đồng ý/Từ chối, ký là gửi được, không gửi ý kiến', async () => {
    const confirmOnly = pending({
      templateName: 'Phiếu thông tin người bệnh ngoại trú',
      definition: { ...definition, signatures: { patient: 'Người khai (Declarant)', decision: 'none' } },
    })
    signingSession.set({ token: 'token-phien-ky', expiresAtUtc: future(), form: confirmOnly, staffUserName: 'tiepdon.demo' })
    const { calls } = mockApi({
      ...baseRoutes(anonymous),
      'POST /api/v1/consent-forms/f-1/patient-signature': { decision: null, signedAtUtc: '2026-11-11T02:10:00Z' },
    })
    renderApp('/ky-phieu')
    const user = userEvent.setup()

    const confirm = await screen.findByRole('button', { name: 'Xác nhận chữ ký' })
    expect(screen.getByText('Chữ ký xác nhận của người bệnh')).toBeInTheDocument()
    expect(screen.queryByRole('radiogroup')).not.toBeInTheDocument()
    expect(screen.queryByText('Đồng ý')).not.toBeInTheDocument()
    expect(screen.getByText('Ký vào khung trên để xác nhận.')).toBeInTheDocument()
    expect(confirm).toBeDisabled()

    drawStroke(screen.getByRole('img', { name: /Khung ký tên/ }))
    expect(confirm).toBeEnabled()
    await user.click(confirm)

    expect(await screen.findByText('Đã ghi nhận chữ ký')).toBeInTheDocument()
    const signature = calls.find((c) => c.path === '/api/v1/consent-forms/f-1/patient-signature')!
    expect(signature.body).toEqual({ image: 'QU5IX0NIVV9LWQ==' })
  })

  it('mẫu có câu hỏi và nhãn riêng: hiển thị đúng câu hỏi, nhãn lựa chọn', async () => {
    const portal = pending({
      definition: {
        ...definition,
        signatures: {
          decisionLabel: 'Ông/bà đã xem và đồng ý tham gia sử dụng các Cổng thông tin chính thức tại bệnh viện?',
          agreeLabel: 'Đồng ý (Agree)',
          refuseLabel: 'Không đồng ý (Disagree)',
        },
      },
    })
    signingSession.set({ token: 'token-phien-ky', expiresAtUtc: future(), form: portal, staffUserName: 'tiepdon.demo' })
    const { calls } = mockApi({
      ...baseRoutes(anonymous),
      'POST /api/v1/consent-forms/f-1/patient-signature': { decision: 'Refused', signedAtUtc: '2026-11-11T02:10:00Z' },
    })
    renderApp('/ky-phieu')
    const user = userEvent.setup()

    expect(
      await screen.findByRole('radiogroup', { name: /Cổng thông tin chính thức tại bệnh viện\?/ }),
    ).toBeInTheDocument()
    expect(screen.getByText('Chọn Đồng ý (Agree) hoặc Không đồng ý (Disagree) và ký vào khung trên để xác nhận.')).toBeInTheDocument()
    // Phần tiếng Anh của nhãn hiển thị màu xanh, chữ nghiêng (giống PDF).
    expect(screen.getByText('(Disagree)')).toHaveClass('bilingual-en')
    await user.click(screen.getByText('(Disagree)'))
    drawStroke(screen.getByRole('img', { name: /Khung ký tên/ }))
    await user.click(screen.getByRole('button', { name: 'Xác nhận chữ ký' }))

    expect(await screen.findByText(/Không đồng ý \(Disagree\)\. Vui lòng đưa máy lại/)).toBeInTheDocument()
    const signature = calls.find((c) => c.path === '/api/v1/consent-forms/f-1/patient-signature')!
    expect(signature.body).toEqual({ decision: 'Refused', image: 'QU5IX0NIVV9LWQ==' })
  })

  it('lời xác nhận: bấm câu gợi ý để điền nhanh, bắt buộc trước khi ký, gửi kèm chữ ký', async () => {
    const portal = pending({
      definition: {
        ...definition,
        signatures: {
          decision: 'none',
          statement: {
            label: 'Lời xác nhận của người ký (Signer’s statement)',
            required: true,
            suggestions: ['Tôi đã nghe, hiểu và đồng ý', 'Tôi đã đọc, hiểu và đồng ý'],
          },
        },
      },
    })
    signingSession.set({ token: 'token-phien-ky', expiresAtUtc: future(), form: portal, staffUserName: 'tiepdon.demo' })
    const { calls } = mockApi({
      ...baseRoutes(anonymous),
      'POST /api/v1/consent-forms/f-1/patient-signature': { decision: null, signedAtUtc: '2026-11-11T02:10:00Z' },
    })
    renderApp('/ky-phieu')
    const user = userEvent.setup()

    const box = await screen.findByLabelText(/Lời xác nhận của người ký/)
    expect(box).toHaveClass('signer-statement')
    drawStroke(screen.getByRole('img', { name: /Khung ký tên/ }))
    // Đã ký nhưng chưa ghi lời xác nhận: chưa xác nhận được.
    expect(screen.getByRole('button', { name: 'Xác nhận chữ ký' })).toBeDisabled()
    expect(screen.getByText('Ghi lời xác nhận và ký vào khung trên để xác nhận.')).toBeInTheDocument()

    // Không đúng ý thì tự ghi; bấm câu gợi ý thì thay bằng câu đó.
    expect(screen.getByText(/Ghi nội dung của mình vào ô dưới/)).toBeInTheDocument()
    await user.type(box, 'Tôi đã nghe nhưng cần hỏi thêm bác sĩ')
    expect(box).toHaveValue('Tôi đã nghe nhưng cần hỏi thêm bác sĩ')
    await user.click(screen.getByRole('button', { name: 'Tôi đã nghe, hiểu và đồng ý' }))
    expect(box).toHaveValue('Tôi đã nghe, hiểu và đồng ý')
    expect(screen.getByRole('button', { name: /Tôi đã nghe, hiểu và đồng ý/ })).toHaveAttribute('aria-pressed', 'true')
    await user.click(screen.getByRole('button', { name: 'Xác nhận chữ ký' }))

    expect(await screen.findByText(/Vui lòng đưa máy lại/)).toBeInTheDocument()
    const signature = calls.find((c) => c.path === '/api/v1/consent-forms/f-1/patient-signature')!
    expect(signature.body).toEqual({ image: 'QU5IX0NIVV9LWQ==', statement: 'Tôi đã nghe, hiểu và đồng ý' })
  })

  it('điện thoại cầm dọc (màn hình hẹp): khung ký cao hơn và gợi ý xoay ngang', async () => {
    const original = window.matchMedia
    // Màn hình hẹp hơn mọi mốc của Ant Design (điện thoại cầm dọc).
    window.matchMedia = ((query: string) => ({ ...original(query), matches: false })) as typeof window.matchMedia
    try {
      signingSession.set({ token: 'token-phien-ky', expiresAtUtc: future(), form: pending(), staffUserName: 'tiepdon.demo' })
      mockApi({ ...baseRoutes(anonymous) })
      renderApp('/ky-phieu')

      const canvas = await screen.findByRole('img', { name: /Khung ký tên/ })
      expect(canvas.style.aspectRatio).toBe('2 / 1')
      expect(screen.getByText(/Có thể xoay ngang điện thoại để khung ký rộng hơn/)).toBeInTheDocument()
    } finally {
      window.matchMedia = original
    }
  })

  it('tải lại trang (mất phiên ký trong bộ nhớ): không ký được, phải đăng nhập lại', async () => {
    mockApi({ ...baseRoutes(anonymous) })
    renderApp('/ky-phieu')

    expect(await screen.findByText('Không có phiên ký đang mở')).toBeInTheDocument()
    expect(screen.queryByRole('img', { name: /Khung ký tên/ })).not.toBeInTheDocument()
  })

  it('phiên ký hết hạn: báo kết thúc, chỉ còn đăng nhập của nhân viên', async () => {
    signingSession.set({
      token: 'token-phien-ky',
      expiresAtUtc: new Date(Date.now() - 1000).toISOString(),
      form: pending(),
      staffUserName: 'tiepdon.demo',
    })
    mockApi({ ...baseRoutes(anonymous) })
    renderApp('/ky-phieu')

    expect(await screen.findByText('Phiên ký đã kết thúc')).toBeInTheDocument()
    expect(screen.queryByRole('img', { name: /Khung ký tên/ })).not.toBeInTheDocument()
    expect(screen.getByRole('button', { name: /Đăng nhập và thoát chế độ ký/ })).toBeInTheDocument()
  })
})

// Quyết định 132: điểm chỉ thay chữ ký ở chế độ ký trên máy tính Windows của bệnh viện. Câu đồng ý, ảnh vân tay đều giả lập.

/** Câu đồng ý lấy dấu vân tay máy chủ gửi cùng phiên ký (giả lập); màn hình ký tự đánh số từng đoạn. */
const CONSENT = {
  consentVersion: '1',
  consentTitle: 'Đồng ý lấy dấu vân tay để điểm chỉ (giả lập)',
  consentParagraphs: [
    'Ông/bà có thể điểm chỉ thay cho chữ ký (câu đồng ý giả lập).',
    'Điểm chỉ là tự nguyện; ông/bà có thể bấm “Ký tay thay” (câu đồng ý giả lập).',
    'Bấm “Tôi đồng ý” nghĩa là ông/bà đồng ý cho chụp, lưu và in ảnh dấu vân tay (câu đồng ý giả lập).',
  ],
}

const SIGN_PATH = '/api/v1/consent-forms/f-1/patient-signature'
const BUNDLE_SIGN_PATH = '/api/v1/consent-forms/signing-bundle/patient-signature'
/** Ảnh chữ ký tay giả lập (xem mockCanvas). */
const HAND_IMAGE = 'QU5IX0NIVV9LWQ=='
/** Dấu điểm chỉ gửi đi khi lấy dấu ngón trỏ phải với ảnh giả lập. */
const MARK = { image: FAKE_FINGERPRINT_PNG, finger: 'RightIndex', consentVersion: '1' }

type Route = object | ((call: ApiCall) => unknown)
type User = ReturnType<typeof userEvent.setup>

/** Máy chủ và chương trình điểm chỉ giả lập trên máy tính của nhân viên; `overrides` thay từng đường dẫn. */
const pcRoutes = (overrides: Record<string, Route> = {}) => ({
  ...baseRoutes(anonymous),
  [`POST ${SIGN_PATH}`]: { decision: 'Agreed', signedAtUtc: '2026-12-20T02:10:00Z' },
  'GET /v1/status': helperReady,
  'POST /v1/capture': helperCapture(),
  ...overrides,
})

/** Phiên ký đang mở trên máy của bệnh viện, máy chủ có gửi câu đồng ý lấy dấu vân tay; `overrides` thay từng phần. */
const openSession = (overrides: Partial<SigningSession> = {}) =>
  signingSession.set({
    token: 'token-phien-ky',
    expiresAtUtc: future(),
    form: pending(),
    staffUserName: 'tiepdon.demo',
    fingerprint: CONSENT,
    ...overrides,
  })

/** Người đại diện giả lập (cùng người ở test "người đại diện ký" phía trên), không phải người thật. */
const representative = { id: 'r-1', fullName: 'Phạm Văn Chồng', relationship: 'Spouse' as const, citizenId: '036085000777', phoneNumber: null }

/** Phiếu thứ hai của bộ (giả lập): chỉ ký xác nhận, không hỏi ý kiến. */
const second = (overrides: Partial<ConsentFormDetail> = {}) =>
  pending({
    id: 'f-2',
    formNo: 'PDT-2026-000002',
    templateName: 'Phiếu thử thứ hai (giả lập)',
    definition: { ...definition, signatures: { decision: 'none' } },
    ...overrides,
  })

const bundleSigned = {
  signedAtUtc: '2026-12-20T02:10:00Z',
  forms: [
    { id: 'f-1', formNo: 'PDT-2026-000001', decision: 'Agreed' },
    { id: 'f-2', formNo: 'PDT-2026-000002', decision: null },
  ],
}

const statusCalls = (calls: ApiCall[]) => helperCalls(calls).filter((c) => c.path === '/v1/status')
const captureCalls = (calls: ApiCall[]) => helperCalls(calls).filter((c) => c.path === '/v1/capture')
const signatureBodies = (calls: ApiCall[], path = SIGN_PATH) => calls.filter((c) => c.path === path).map((c) => c.body)
const preview = () => screen.queryByRole('img', { name: 'Dấu vân tay vừa lấy' })
// jsdom không chạy hết hiệu ứng nên sau một lần gửi, biểu tượng "đang gửi" còn trong tên nút: không neo đầu, cuối tên.
const confirmByMark = () => screen.getByRole('button', { name: /Xác nhận bằng điểm chỉ/ })
const signaturePad = () => screen.getByRole('img', { name: /Khung ký tên/ })
/** Nút "Điểm chỉ thay chữ ký" kể cả khi đang ẩn mà vẫn giữ chỗ; null: màn hình ký không có chỗ cho nút. */
const slot = () => screen.queryByText('Điểm chỉ thay chữ ký')?.closest('button') ?? null

/** Chờ các lời hứa đang chạy (hỏi quyền, gọi chương trình điểm chỉ giả lập) xong hết. */
const settle = () =>
  act(async () => {
    await new Promise((resolve) => setTimeout(resolve, 30))
  })

/** Chương trình điểm chỉ trả lỗi `{ error }` như giao kèo 1. */
const helperReply = (body: unknown, status: number) => () => json(body, status)

/** Lỗi 400 đúng dạng máy chủ trả: tiêu đề chung “Dữ liệu không hợp lệ.”, câu báo người bệnh nằm ở trường trong `errors`. */
const validationProblem = (field: string, message: string) =>
  problem(400, 'Dữ liệu không hợp lệ.', { code: 'validation', traceId: '00-gia-lap-00', errors: { [field]: [message] } })

/** Mọi thứ trang đã ghi vào bộ nhớ của trình duyệt, cookie và thanh địa chỉ. */
const persisted = () =>
  [window.localStorage, window.sessionStorage]
    .flatMap((storage) => Array.from({ length: storage.length }, (_, index) => storage.getItem(storage.key(index) ?? '') ?? ''))
    .concat(window.location.href, document.cookie)
    .join('\n')

/** HTML của trang, bỏ các mã React tự sinh (mỗi lần dựng một khác). */
const pageHtml = (container: HTMLElement) => container.innerHTML.replace(/_r_[0-9a-z]+_/g, '_r_')

/** Từ khung ký tay: bấm "Điểm chỉ thay chữ ký", tới bước đồng ý. */
async function toConsent(user: User) {
  await user.click(await screen.findByRole('button', { name: 'Điểm chỉ thay chữ ký' }))
  expect(await screen.findByRole('heading', { name: CONSENT.consentTitle })).toBeInTheDocument()
}

/** Từ khung ký tay: bấm "Điểm chỉ thay chữ ký", đồng ý, tới bước lấy dấu. */
async function toCapture(user: User, heading = 'Điểm chỉ cho phiếu này') {
  await toConsent(user)
  await user.click(screen.getByRole('button', { name: 'Tôi đồng ý' }))
  expect(await screen.findByRole('heading', { name: heading })).toBeInTheDocument()
}

/** Bấm "Lấy dấu" (hoặc "Lấy lại") và chờ ảnh vừa lấy hiện ra. */
async function takeFingerprint(user: User, button = 'Lấy dấu') {
  await user.click(screen.getByRole('button', { name: button }))
  return screen.findByRole('img', { name: 'Dấu vân tay vừa lấy' })
}

describe('Điểm chỉ thay chữ ký ở chế độ ký trên máy tính Windows của bệnh viện (quyết định 132)', () => {
  let permission: ReturnType<typeof installLoopbackPermission>

  beforeEach(() => {
    asUserAgent(WINDOWS_KIOSK_UA)
    permission = installLoopbackPermission('granted')
  })

  afterEach(() => removePermissions())

  it('máy đủ điều kiện: nút nằm dưới khung ký; đồng ý (không có gì chọn sẵn), lấy dấu ngón trỏ phải, xác nhận: gửi dấu điểm chỉ, không gửi ảnh chữ ký', async () => {
    const logged = (['log', 'info', 'warn', 'error', 'debug'] as const).map((method) => vi.spyOn(console, method))
    openSession()
    const { calls } = mockApi(pcRoutes())
    renderApp('/ky-phieu')
    const user = userEvent.setup()

    // Ký tay vẫn là mặc định; nút điểm chỉ nằm dưới khung ký, trên nút xác nhận.
    const offer = await screen.findByRole('button', { name: 'Điểm chỉ thay chữ ký' })
    expect(signaturePad().compareDocumentPosition(offer) & Node.DOCUMENT_POSITION_FOLLOWING).toBeTruthy()
    expect(
      offer.compareDocumentPosition(screen.getByRole('button', { name: 'Xác nhận chữ ký' })) & Node.DOCUMENT_POSITION_FOLLOWING,
    ).toBeTruthy()
    expect(loopbackQueries(permission).length).toBeGreaterThan(0)
    const [status] = statusCalls(calls)
    expect(status).toMatchObject({ method: 'GET', origin: FINGERPRINT_HELPER_ORIGIN, credentials: 'omit' })
    expect(status.headers).toEqual({})

    // Chọn ý kiến, ký dở rồi đổi ý sang điểm chỉ: nét đã ký bị bỏ, ý kiến đã chọn vẫn giữ.
    await user.click(screen.getByText('Đồng ý'))
    drawStroke(signaturePad())
    await user.click(offer)

    // Bước đồng ý trên màn hình riêng: câu đồng ý của máy chủ, trình đọc màn hình bắt đầu từ tiêu đề, không có gì chọn sẵn.
    const title = screen.getByRole('heading', { name: CONSENT.consentTitle })
    expect(title).toHaveFocus()
    const paragraphs = screen.getByRole('list')
    expect(paragraphs.tagName).toBe('OL')
    expect(within(paragraphs).getAllByRole('listitem').map((item) => item.textContent)).toEqual(CONSENT.consentParagraphs)
    expect(screen.queryByRole('radio')).not.toBeInTheDocument()
    expect(screen.queryByRole('checkbox')).not.toBeInTheDocument()
    expect(screen.queryByRole('img', { name: /Khung ký tên/ })).not.toBeInTheDocument()
    expect(screen.queryByText('Nội dung phiếu (chỉ đọc)')).not.toBeInTheDocument()
    expect(screen.getByRole('button', { name: 'Ký tay thay' })).toBeEnabled()
    expect(captureCalls(calls)).toHaveLength(0)
    await user.click(screen.getByRole('button', { name: 'Tôi đồng ý' }))

    // Bước lấy dấu nằm trong khối ký: mặc định ngón trỏ phải; ý kiến như khi ký tay; chưa lấy dấu thì chưa xác nhận được.
    expect(screen.getByRole('heading', { name: 'Điểm chỉ cho phiếu này' })).toHaveFocus()
    expect(screen.getByText('ngón trỏ phải', { selector: 'strong' })).toBeInTheDocument()
    expect(screen.getByText('Dấu vân tay sẽ hiện ở đây sau khi lấy dấu.')).toBeInTheDocument()
    expect(screen.getByText('Nội dung phiếu (chỉ đọc)')).toBeInTheDocument()
    expect(within(screen.getByRole('radiogroup', { name: 'Ý kiến của người bệnh' })).getByRole('radio', { name: 'Đồng ý' })).toBeChecked()
    expect(screen.queryByRole('img', { name: /Khung ký tên/ })).not.toBeInTheDocument()
    expect(screen.queryByRole('button', { name: 'Xác nhận chữ ký' })).not.toBeInTheDocument()
    expect(confirmByMark()).toHaveTextContent(/^Xác nhận bằng điểm chỉ$/)
    expect(confirmByMark()).toBeDisabled()
    expect(screen.getByText('Lấy dấu vân tay ở trên để xác nhận.')).toBeInTheDocument()
    // Một phiếu: không có câu "dùng chung cho cả … phiếu".
    expect(screen.queryByText(/Dấu vân tay này dùng chung/)).not.toBeInTheDocument()
    expect(captureCalls(calls)).toHaveLength(0)

    const image = await takeFingerprint(user)
    expect(image).toHaveAttribute('src', `data:image/png;base64,${FAKE_FINGERPRINT_PNG}`)
    expect(screen.getByText('Dấu vân tay đã lấy (ngón trỏ phải)')).toBeInTheDocument()
    expect(screen.getByRole('button', { name: 'Lấy lại' })).toBeEnabled()
    // Gọi chương trình điểm chỉ như kiosk: không cookie, không token; thân là {}.
    const [capture] = captureCalls(calls)
    expect(capture).toMatchObject({ method: 'POST', origin: FINGERPRINT_HELPER_ORIGIN, credentials: 'omit' })
    expect(capture.headers).toEqual({ 'Content-Type': 'application/json' })
    expect(capture.body).toEqual({})
    expect(confirmByMark()).toBeEnabled()

    await user.click(confirmByMark())
    expect(await screen.findByText('Đã ghi nhận điểm chỉ')).toBeInTheDocument()
    expect(screen.getByText(/^Điểm chỉ lúc .* · Đồng ý\. Vui lòng đưa máy lại cho nhân viên y tế\.$/)).toBeInTheDocument()
    const [signature] = calls.filter((c) => c.path === SIGN_PATH)
    expect(signature.headers.Authorization).toBe('Bearer token-phien-ky')
    expect(signature.body).toEqual({ decision: 'Agreed', fingerprint: MARK })
    expect(signature.body).not.toHaveProperty('image')
    expect(statusCalls(calls)).toHaveLength(1)
    expect(captureCalls(calls)).toHaveLength(1)
    expect(helperCalls(calls).every((c) => c.credentials === 'omit' && !('Authorization' in c.headers))).toBe(true)
    // Ký xong: ảnh không còn trên màn hình; không ghi vào bộ nhớ của trình duyệt, thanh địa chỉ hay nhật ký.
    expect(preview()).not.toBeInTheDocument()
    expect(document.body.innerHTML).not.toContain(FAKE_FINGERPRINT_PNG)
    expect(persisted()).not.toContain(FAKE_FINGERPRINT_PNG)
    expect(JSON.stringify(logged.flatMap((spy) => spy.mock.calls))).not.toContain(FAKE_FINGERPRINT_PNG)
  })

  it('“Dùng ngón khác” mở bảng 10 ngón; đổi ngón hay “Lấy lại” là bỏ ảnh cũ; câu người ký chọn và lời xác nhận bắt buộc như khi ký tay', async () => {
    const withRules: TemplateDefinition = {
      title: 'Phiếu đăng ký (giả lập)',
      signatures: { decision: 'none', statement: { required: true, suggestions: ['Tôi đã nghe, hiểu và đồng ý'] } },
      sections: [
        {
          blocks: [
            {
              type: 'choice',
              key: 'examType',
              label: 'Tôi lựa chọn khám chữa bệnh theo chế độ',
              required: true,
              signerChoice: true,
              options: [
                { value: 'insurance', label: 'Bảo hiểm y tế' },
                { value: 'onDemand', label: 'Khám theo yêu cầu' },
              ],
            },
          ],
        },
      ],
    }
    openSession({ form: pending({ definition: withRules, data: {} }) })
    const images = [FAKE_FINGERPRINT_PNG, OTHER_FINGERPRINT_PNG]
    const { calls } = mockApi(
      pcRoutes({
        'POST /v1/capture': () => helperCapture(images.shift()),
        [`POST ${SIGN_PATH}`]: { decision: null, signedAtUtc: '2026-12-20T02:10:00Z' },
      }),
    )
    renderApp('/ky-phieu')
    const user = userEvent.setup()
    await toCapture(user)

    // Bảng chọn: 10 ngón, đang chọn ngón trỏ phải; chọn ngón khác thì bảng đóng, câu hướng dẫn đổi theo.
    const toggle = screen.getByRole('button', { name: 'Dùng ngón khác' })
    expect(toggle).toHaveAttribute('aria-expanded', 'false')
    await user.click(toggle)
    const picker = screen.getByRole('radiogroup', { name: 'Chọn ngón tay' })
    expect(toggle).toHaveAttribute('aria-expanded', 'true')
    expect(within(picker).getAllByRole('radio')).toHaveLength(10)
    expect(within(picker).getByRole('radio', { name: 'Ngón trỏ phải' })).toBeChecked()
    await user.click(within(picker).getByRole('radio', { name: 'Ngón cái trái' }))
    expect(screen.queryByRole('radiogroup', { name: 'Chọn ngón tay' })).not.toBeInTheDocument()
    expect(screen.getByText('ngón cái trái', { selector: 'strong' })).toBeInTheDocument()
    expect(toggle).toHaveFocus()

    // Lấy dấu, rồi lấy lại: ảnh sau thay ảnh trước.
    expect(await takeFingerprint(user)).toHaveAttribute('src', `data:image/png;base64,${FAKE_FINGERPRINT_PNG}`)
    expect(screen.getByText('Dấu vân tay đã lấy (ngón cái trái)')).toBeInTheDocument()
    expect(await takeFingerprint(user, 'Lấy lại')).toHaveAttribute('src', `data:image/png;base64,${OTHER_FINGERPRINT_PNG}`)

    // Đã có dấu nhưng còn thiếu câu trả lời và lời xác nhận: chưa xác nhận được, câu nhắc nói về lấy dấu chứ không phải ký vào khung.
    expect(confirmByMark()).toBeDisabled()
    expect(screen.getByText('Chọn câu trả lời ở trên, ghi lời xác nhận và lấy dấu vân tay ở trên để xác nhận.')).toBeInTheDocument()
    await user.click(
      within(screen.getByRole('radiogroup', { name: 'Tôi lựa chọn khám chữa bệnh theo chế độ' })).getByText('Khám theo yêu cầu'),
    )
    expect(screen.getByText('Ghi lời xác nhận và lấy dấu vân tay ở trên để xác nhận.')).toBeInTheDocument()
    expect(confirmByMark()).toBeDisabled()
    await user.click(screen.getByRole('button', { name: 'Tôi đã nghe, hiểu và đồng ý' }))
    expect(confirmByMark()).toBeEnabled()

    // Đổi ngón sau khi đã lấy dấu: ảnh bị bỏ, phải lấy dấu lại bằng ngón mới.
    await user.click(toggle)
    await user.click(within(screen.getByRole('radiogroup', { name: 'Chọn ngón tay' })).getByRole('radio', { name: 'Ngón trỏ trái' }))
    expect(preview()).not.toBeInTheDocument()
    expect(confirmByMark()).toBeDisabled()
    images.push(OTHER_FINGERPRINT_PNG)
    await takeFingerprint(user)
    await user.click(confirmByMark())

    expect(await screen.findByText('Đã ghi nhận điểm chỉ')).toBeInTheDocument()
    expect(signatureBodies(calls)).toEqual([
      {
        fingerprint: { image: OTHER_FINGERPRINT_PNG, finger: 'LeftIndex', consentVersion: '1' },
        statement: 'Tôi đã nghe, hiểu và đồng ý',
        choices: { examType: 'onDemand' },
      },
    ])
    expect(signatureBodies(calls)[0]).not.toHaveProperty('image')
    expect(captureCalls(calls)).toHaveLength(3)
  })

  // Thiếu một điều kiện: không có nút, không giữ chỗ, không hỏi quyền, không gọi tới 127.0.0.1; trang giống hệt phiên ký không có
  // câu đồng ý.
  const notEligible: [name: string, arrange: () => Partial<SigningSession> | void][] = [
    ['máy chủ chưa bật (fingerprint = null)', () => ({ fingerprint: null })],
    ['máy chủ bản cũ (không có trường fingerprint)', () => ({ fingerprint: undefined })],
    ['phiên ký qua mã QR trên điện thoại của người bệnh', () => ({ remote: true })],
    ['người đại diện ký', () => ({ form: pending({ signerKind: 'Representative', representative }) })],
    ['phiếu ghi người đại diện ký mà chưa có thông tin người đại diện', () => ({ form: pending({ signerKind: 'Representative' }) })],
    ['máy tính bảng Android', () => asUserAgent(ANDROID_TABLET_UA)],
    ['iPad', () => asUserAgent(IPAD_UA)],
  ]

  it.each(notEligible)('%s: màn hình ký như cũ, không hỏi quyền, không gọi chương trình điểm chỉ', async (_, arrange) => {
    const overrides = arrange() ?? {}
    const opened = async (session: Partial<SigningSession>) => {
      openSession(session)
      const { calls } = mockApi(pcRoutes())
      const view = renderApp('/ky-phieu')
      await screen.findByRole('img', { name: /Khung ký tên/ })
      await settle()
      return { calls, view }
    }

    const { calls, view } = await opened(overrides)
    expect(slot()).toBeNull()
    expect(signaturePad().parentElement?.nextElementSibling).toBe(screen.getByRole('button', { name: 'Xác nhận chữ ký' }))
    expect(loopbackQueries(permission)).toHaveLength(0)
    expect(helperCalls(calls)).toHaveLength(0)
    const html = pageHtml(view.container)
    view.unmount()

    // Cùng phiếu, cùng máy, phiên ký không có câu đồng ý: trang giống hệt.
    const plain = await opened({ ...overrides, fingerprint: undefined })
    expect(html).toBe(pageHtml(plain.view.container))
  })

  it('phiên ký đã hết hạn: không hỏi quyền, không gọi chương trình điểm chỉ', async () => {
    openSession({ expiresAtUtc: new Date(Date.now() - 1000).toISOString() })
    const { calls } = mockApi(pcRoutes())
    renderApp('/ky-phieu')

    expect(await screen.findByText('Phiên ký đã kết thúc')).toBeInTheDocument()
    await settle()
    expect(slot()).toBeNull()
    expect(loopbackQueries(permission)).toHaveLength(0)
    expect(helperCalls(calls)).toHaveLength(0)
  })

  // Trình duyệt chưa được phép kết nối chính máy này (máy chưa cài chương trình điểm chỉ): dừng ở đó, không gọi tới 127.0.0.1.
  const noPermission: [name: string, arrange: () => void, queries: number][] = [
    ['chưa có chính sách trình duyệt (prompt)', () => (permission = installLoopbackPermission('prompt')), 1],
    ['trình duyệt chặn (denied)', () => (permission = installLoopbackPermission('denied')), 1],
    ['trình duyệt không biết tên quyền', () => (permission = installLoopbackPermission('throws')), 2],
    ['trình duyệt không có Permissions API', () => removePermissions(), 0],
  ]

  it.each(noPermission)('%s: không có nút, không giữ chỗ, không gọi chương trình điểm chỉ', async (_, arrange, queries) => {
    arrange()
    openSession()
    const { calls } = mockApi(pcRoutes())
    renderApp('/ky-phieu')

    await screen.findByRole('img', { name: /Khung ký tên/ })
    await settle()
    expect(slot()).toBeNull()
    expect(signaturePad().parentElement?.nextElementSibling).toBe(screen.getByRole('button', { name: 'Xác nhận chữ ký' }))
    expect(loopbackQueries(permission)).toHaveLength(queries)
    expect(helperCalls(calls)).toHaveLength(0)
  })

  // Trình duyệt được phép nhưng máy đọc chưa sẵn sàng: không mời điểm chỉ; chỗ của nút vẫn giữ (ẩn), người bệnh ký tay như thường.
  const helperNotReady: [name: string, status: Route][] = [
    ['chương trình điểm chỉ khác giao kèo', { ...helperReady, contract: 2 }],
    ['chưa cắm máy đọc', { ...helperReady, ready: false, reader: null, problem: 'reader_missing' }],
    ['máy đọc đang bận', { ...helperReady, ready: false, busy: true }],
    ['không kết nối được chương trình điểm chỉ', () => Promise.reject(new TypeError('Failed to fetch'))],
    ['chương trình điểm chỉ từ chối (403 không kèm CORS, trình duyệt báo như lỗi mạng)', () => Promise.reject(new TypeError('Failed to fetch'))],
  ]

  it.each(helperNotReady)('%s: không mời điểm chỉ, ký tay vẫn gửi được', async (_, status) => {
    openSession()
    const { calls } = mockApi(pcRoutes({ 'GET /v1/status': status }))
    renderApp('/ky-phieu')
    const user = userEvent.setup()

    await screen.findByRole('img', { name: /Khung ký tên/ })
    await waitFor(() => expect(statusCalls(calls)).toHaveLength(1))
    await settle()
    expect(screen.queryByRole('button', { name: 'Điểm chỉ thay chữ ký' })).not.toBeInTheDocument()
    expect(slot()).toBeDisabled()
    expect(slot()).toHaveAttribute('aria-hidden', 'true')
    expect(slot()).toHaveStyle({ visibility: 'hidden' })
    expect(captureCalls(calls)).toHaveLength(0)

    await user.click(screen.getByText('Đồng ý'))
    drawStroke(signaturePad())
    await user.click(screen.getByRole('button', { name: 'Xác nhận chữ ký' }))
    expect(await screen.findByText('Đã ghi nhận chữ ký')).toBeInTheDocument()
    expect(signatureBodies(calls)).toEqual([{ decision: 'Agreed', image: HAND_IMAGE }])
    expect(statusCalls(calls)).toHaveLength(1)
  })

  it('giữ chỗ cho nút từ lúc biết trình duyệt cho phép: máy đọc trả lời sau thì nút hiện ra đúng chỗ đó, không phần nào dịch chỗ', async () => {
    let answer: (status: unknown) => void = () => {}
    openSession()
    const { calls } = mockApi(
      pcRoutes({
        'GET /v1/status': () =>
          new Promise((resolve) => {
            answer = resolve
          }),
      }),
    )
    renderApp('/ky-phieu')

    await screen.findByRole('img', { name: /Khung ký tên/ })
    await waitFor(() => expect(statusCalls(calls)).toHaveLength(1))
    // Chương trình điểm chỉ chưa trả lời: nút chưa bấm được, trình đọc màn hình không thấy, nhưng đã chiếm chỗ ngay dưới khung ký.
    const kept = slot()!
    expect(kept).toBeDisabled()
    expect(kept).toHaveAttribute('aria-hidden', 'true')
    expect(kept).toHaveAttribute('tabindex', '-1')
    expect(kept).toHaveStyle({ visibility: 'hidden' })
    expect(screen.queryByRole('button', { name: 'Điểm chỉ thay chữ ký' })).not.toBeInTheDocument()
    const block = kept.parentElement!
    const before = [...block.children]
    expect(before.indexOf(kept)).toBe(before.indexOf(signaturePad().parentElement!) + 1)
    expect(before.indexOf(screen.getByRole('button', { name: 'Xác nhận chữ ký' }))).toBeGreaterThan(before.indexOf(kept))

    await act(async () => answer(helperReady))
    const offer = await screen.findByRole('button', { name: 'Điểm chỉ thay chữ ký' })
    // Vẫn là phần tử đó, cùng vị trí; các phần khác của khối ký giữ nguyên thứ tự.
    expect(offer).toBe(kept)
    expect(offer).toBeEnabled()
    expect(offer).not.toHaveAttribute('aria-hidden')
    expect(offer).not.toHaveAttribute('tabindex')
    expect(offer).not.toHaveStyle({ visibility: 'hidden' })
    const after = [...block.children]
    expect(after).toHaveLength(before.length)
    expect(after.every((child, index) => child === before[index])).toBe(true)
  })

  it('StrictMode (lúc phát triển gắn hiệu ứng hai lần): chỉ hỏi trạng thái máy đọc một lần, nút vẫn hiện', async () => {
    openSession()
    const { calls } = mockApi(pcRoutes())
    renderApp('/ky-phieu', { strictMode: true })

    expect(await screen.findByRole('button', { name: 'Điểm chỉ thay chữ ký' })).toBeEnabled()
    await settle()
    expect(statusCalls(calls)).toHaveLength(1)
  })

  it('“Ký tay thay” ở bước nào cũng về khung ký tay, bỏ ảnh vân tay; muốn điểm chỉ lại thì phải đồng ý lại', async () => {
    openSession()
    const { calls } = mockApi(pcRoutes())
    renderApp('/ky-phieu')
    const user = userEvent.setup()

    // Từ bước đồng ý: nét đã ký trước đó bị bỏ, con trỏ về tiêu đề của khối ký.
    await screen.findByRole('button', { name: 'Điểm chỉ thay chữ ký' })
    await user.click(screen.getByText('Đồng ý'))
    drawStroke(signaturePad())
    expect(screen.getByRole('button', { name: 'Xác nhận chữ ký' })).toBeEnabled()
    await toConsent(user)
    await user.click(screen.getByRole('button', { name: 'Ký tay thay' }))
    expect(screen.getByText('Ý kiến và chữ ký của người bệnh')).toHaveFocus()
    expect(screen.getByRole('button', { name: 'Xác nhận chữ ký' })).toBeDisabled()
    expect(screen.queryByRole('alert')).not.toBeInTheDocument()

    // Từ bước lấy dấu, sau khi đã lấy dấu.
    await toCapture(user)
    await takeFingerprint(user)
    await user.click(screen.getByRole('button', { name: 'Ký tay thay' }))
    expect(screen.getByText('Ý kiến và chữ ký của người bệnh')).toHaveFocus()
    expect(preview()).not.toBeInTheDocument()
    expect(document.body.innerHTML).not.toContain(FAKE_FINGERPRINT_PNG)

    // Điểm chỉ lại: hỏi đồng ý lại; ảnh cũ không còn.
    await toCapture(user)
    expect(preview()).not.toBeInTheDocument()
    expect(screen.getByRole('button', { name: 'Lấy dấu' })).toBeEnabled()
    expect(confirmByMark()).toBeDisabled()

    // Ký tay: gửi ảnh chữ ký, không có dấu điểm chỉ.
    await user.click(screen.getByRole('button', { name: 'Ký tay thay' }))
    drawStroke(signaturePad())
    await user.click(screen.getByRole('button', { name: 'Xác nhận chữ ký' }))
    expect(await screen.findByText('Đã ghi nhận chữ ký')).toBeInTheDocument()
    expect(signatureBodies(calls)).toEqual([{ decision: 'Agreed', image: HAND_IMAGE }])
    expect(signatureBodies(calls)[0]).not.toHaveProperty('fingerprint')
    // Đổi qua lại giữa các bước không hỏi lại trạng thái máy đọc.
    expect(statusCalls(calls)).toHaveLength(1)
    expect(captureCalls(calls)).toHaveLength(1)
  })

  it('đang chờ ngón tay mà bấm “Ký tay thay”, hoặc rời màn hình ký: hủy ngay yêu cầu lấy dấu', async () => {
    openSession()
    const { calls } = mockApi(pcRoutes({ 'POST /v1/capture': waitingForFinger }))
    const view = renderApp('/ky-phieu')
    const user = userEvent.setup()
    await toCapture(user)

    await user.click(screen.getByRole('button', { name: 'Lấy dấu' }))
    expect(await screen.findByText('Đang chờ ngón tay… (tối đa 15 giây)')).toBeInTheDocument()
    // Lúc chờ ngón tay chỉ còn “Ký tay thay” bấm được.
    expect(screen.getByRole('button', { name: 'Lấy dấu' })).toBeDisabled()
    expect(screen.getByRole('button', { name: 'Dùng ngón khác' })).toBeDisabled()
    expect(confirmByMark()).toBeDisabled()
    await user.click(screen.getByRole('button', { name: 'Ký tay thay' }))
    expect(captureCalls(calls)[0].signal?.aborted).toBe(true)
    expect(signaturePad()).toBeInTheDocument()
    expect(screen.queryByRole('alert')).not.toBeInTheDocument()

    // Rời màn hình ký khi đang chờ ngón tay.
    await toCapture(user)
    await user.click(screen.getByRole('button', { name: 'Lấy dấu' }))
    await waitFor(() => expect(captureCalls(calls)).toHaveLength(2))
    view.unmount()
    expect(captureCalls(calls)[1].signal?.aborted).toBe(true)
  })

  it.each([
    ['consent_forms.fingerprint_disabled', 'Phiên ký này không dùng được điểm chỉ. Vui lòng ký tay.'],
    ['consent_forms.fingerprint_patient_only', 'Chỉ người bệnh tự ký mới điểm chỉ được. Người đại diện vui lòng ký tay.'],
    ['consent_forms.fingerprint_consent_outdated', 'Nội dung đồng ý đã thay đổi. Vui lòng ký tay.'],
  ])('máy chủ từ chối điểm chỉ (%s): báo câu của máy chủ, về khung ký tay, thôi điểm chỉ tới hết phiên ký', async (code, message) => {
    openSession()
    const { calls } = mockApi(
      pcRoutes({
        [`POST ${SIGN_PATH}`]: (call) =>
          'fingerprint' in (call.body as object) ? problem(422, message, { code }) : { decision: 'Agreed', signedAtUtc: '2026-12-20T02:10:00Z' },
      }),
    )
    const view = renderApp('/ky-phieu')
    const user = userEvent.setup()
    await screen.findByRole('button', { name: 'Điểm chỉ thay chữ ký' })
    await user.click(screen.getByText('Đồng ý'))
    await toCapture(user)
    await takeFingerprint(user)
    await user.click(confirmByMark())

    expect(await screen.findByRole('alert')).toHaveTextContent(message)
    expect(signaturePad()).toBeInTheDocument()
    expect(screen.queryByRole('heading', { name: 'Điểm chỉ cho phiếu này' })).not.toBeInTheDocument()
    expect(screen.getByText('Ý kiến và chữ ký của người bệnh')).toHaveFocus()
    // Ảnh vân tay bị bỏ; không mời điểm chỉ nữa (chỗ của nút vẫn giữ, nút ẩn), phiên ký trong bộ nhớ cũng bỏ câu đồng ý.
    expect(preview()).not.toBeInTheDocument()
    expect(document.body.innerHTML).not.toContain(FAKE_FINGERPRINT_PNG)
    expect(screen.queryByRole('button', { name: 'Điểm chỉ thay chữ ký' })).not.toBeInTheDocument()
    expect(slot()).toHaveStyle({ visibility: 'hidden' })
    expect(signingSession.get()?.fingerprint).toBeNull()
    expect(signingSession.get()?.token).toBe('token-phien-ky')

    // Ký tay: ý kiến đã chọn còn nguyên; gửi ảnh chữ ký, không gửi lại dấu điểm chỉ.
    drawStroke(signaturePad())
    await user.click(screen.getByRole('button', { name: /Xác nhận chữ ký/ }))
    expect(await screen.findByText('Đã ghi nhận chữ ký')).toBeInTheDocument()
    expect(signatureBodies(calls)).toEqual([
      { decision: 'Agreed', fingerprint: MARK },
      { decision: 'Agreed', image: HAND_IMAGE },
    ])
    expect(signatureBodies(calls)[1]).not.toHaveProperty('fingerprint')
    expect(statusCalls(calls)).toHaveLength(1)

    // Màn hình ký mở lại trong cùng phiên ký: không mời điểm chỉ, không hỏi lại máy đọc.
    view.unmount()
    renderApp('/ky-phieu')
    await screen.findByRole('img', { name: /Khung ký tên/ })
    await settle()
    expect(slot()).toBeNull()
    expect(statusCalls(calls)).toHaveLength(1)
  })

  it('thôi điểm chỉ chỉ áp dụng cho đúng phiên ký đó: phiên ký khác mở sau trên máy này không bị ảnh hưởng', () => {
    openSession({ token: 'token-phien-moi' })

    // Màn hình ký của phiên cũ (đã đóng) nhận trả lời muộn của máy chủ: không đụng tới phiên đang mở.
    signingSession.dropFingerprint('token-phien-cu')
    expect(signingSession.get()?.fingerprint).toEqual(CONSENT)

    signingSession.dropFingerprint('token-phien-moi')
    expect(signingSession.get()).toMatchObject({ token: 'token-phien-moi', fingerprint: null })
  })

  it('máy chủ báo dấu vân tay chưa rõ: ở lại bước lấy dấu, bỏ ảnh, lấy dấu lại rồi gửi được', async () => {
    openSession()
    let attempts = 0
    const { calls } = mockApi(
      pcRoutes({
        [`POST ${SIGN_PATH}`]: () =>
          ++attempts === 1
            ? problem(422, 'Dấu vân tay chưa rõ. Vui lòng lấy dấu lại.', { code: 'consent_forms.fingerprint_blank' })
            : { decision: 'Refused', signedAtUtc: '2026-12-20T02:10:00Z' },
      }),
    )
    renderApp('/ky-phieu')
    const user = userEvent.setup()
    await screen.findByRole('button', { name: 'Điểm chỉ thay chữ ký' })
    await user.click(screen.getByText('Từ chối'))
    await toCapture(user)
    await takeFingerprint(user)
    await user.click(confirmByMark())

    expect(await screen.findByRole('alert')).toHaveTextContent('Dấu vân tay chưa rõ. Vui lòng lấy dấu lại.')
    expect(screen.getByRole('heading', { name: 'Điểm chỉ cho phiếu này' })).toBeInTheDocument()
    expect(screen.queryByRole('img', { name: /Khung ký tên/ })).not.toBeInTheDocument()
    expect(preview()).not.toBeInTheDocument()
    expect(confirmByMark()).toBeDisabled()
    // Phiên ký vẫn điểm chỉ được.
    expect(signingSession.get()?.fingerprint).toEqual(CONSENT)

    await takeFingerprint(user)
    expect(screen.queryByRole('alert')).not.toBeInTheDocument()
    await user.click(confirmByMark())
    expect(await screen.findByText('Đã ghi nhận điểm chỉ')).toBeInTheDocument()
    expect(screen.getByText(/^Điểm chỉ lúc .* · Từ chối\./)).toBeInTheDocument()
    expect(signatureBodies(calls)).toEqual([
      { decision: 'Refused', fingerprint: MARK },
      { decision: 'Refused', fingerprint: MARK },
    ])
    expect(captureCalls(calls)).toHaveLength(2)
  })

  it.each([
    ['fingerprint.image', 'Ảnh điểm chỉ không hợp lệ.'],
    ['fingerprint.finger', 'Ngón tay không hợp lệ.'],
    ['image', 'Chỉ gửi chữ ký hoặc điểm chỉ, không gửi cả hai.'],
  ])('lỗi 400 ở trường %s: báo đúng câu của trường, ở lại bước lấy dấu, bỏ ảnh', async (field, message) => {
    openSession()
    mockApi(pcRoutes({ [`POST ${SIGN_PATH}`]: () => validationProblem(field, message) }))
    renderApp('/ky-phieu')
    const user = userEvent.setup()
    await screen.findByRole('button', { name: 'Điểm chỉ thay chữ ký' })
    await user.click(screen.getByText('Đồng ý'))
    await toCapture(user)
    await takeFingerprint(user)
    await user.click(confirmByMark())

    const alert = await screen.findByRole('alert')
    expect(alert).toHaveTextContent(message)
    expect(alert).not.toHaveTextContent('Dữ liệu không hợp lệ.')
    expect(screen.getByRole('heading', { name: 'Điểm chỉ cho phiếu này' })).toBeInTheDocument()
    expect(preview()).not.toBeInTheDocument()
    expect(screen.getByRole('button', { name: 'Lấy dấu' })).toBeEnabled()
  })

  // Lấy dấu không được mà máy đọc vẫn dùng được: câu báo như ở kiosk, ở lại bước lấy dấu để thử lại.
  it.each([
    ['no_finger', 408, 'Chưa thấy ngón tay trên máy đọc. Đặt ngón tay lên mặt kính rồi bấm “Lấy dấu” lại, hoặc bấm “Ký tay thay”.'],
    ['poor_quality', 422, 'Dấu vân tay chưa rõ. Lau khô ngón tay, đặt phẳng rồi bấm “Lấy dấu” lại.'],
    ['fake_finger', 422, 'Máy đọc chưa nhận được dấu vân tay. Vui lòng thử lại hoặc ký tay.'],
    ['busy', 409, 'Máy đọc đang bận. Vui lòng chờ vài giây rồi thử lại.'],
  ])('chương trình điểm chỉ báo %s: báo câu như ở kiosk, thử lại được', async (error, status, message) => {
    openSession()
    let attempts = 0
    const { calls } = mockApi(
      pcRoutes({ 'POST /v1/capture': () => (++attempts === 1 ? json({ error }, status) : helperCapture()) }),
    )
    renderApp('/ky-phieu')
    const user = userEvent.setup()
    await toCapture(user)

    await user.click(screen.getByRole('button', { name: 'Lấy dấu' }))
    expect(await screen.findByRole('alert')).toHaveTextContent(message)
    expect(preview()).not.toBeInTheDocument()
    expect(screen.getByRole('heading', { name: 'Điểm chỉ cho phiếu này' })).toBeInTheDocument()
    expect(signingSession.get()?.fingerprint).toEqual(CONSENT)

    await takeFingerprint(user)
    expect(screen.queryByRole('alert')).not.toBeInTheDocument()
    expect(captureCalls(calls)).toHaveLength(2)
  })

  // Máy đọc hay chương trình điểm chỉ không dùng được nữa: về ký tay, thôi điểm chỉ tới hết phiên ký.
  it.each<[string, Route]>([
    ['rút máy đọc', helperReply({ error: 'reader_missing' }, 503)],
    ['chưa cài thư viện máy đọc', helperReply({ error: 'sdk_missing' }, 503)],
    ['máy đọc báo lỗi', helperReply({ error: 'reader_error' }, 500)],
    ['mất kết nối với chương trình điểm chỉ', () => Promise.reject(new TypeError('Failed to fetch'))],
    ['chương trình điểm chỉ trả lời sai giao kèo', { contract: 1, image: 'khong-phai-png' }],
  ])('%s khi lấy dấu: báo “Máy đọc vân tay chưa sẵn sàng”, về khung ký tay, không mời điểm chỉ nữa', async (_, reply) => {
    openSession()
    const { calls } = mockApi(pcRoutes({ 'POST /v1/capture': reply }))
    renderApp('/ky-phieu')
    const user = userEvent.setup()
    await screen.findByRole('button', { name: 'Điểm chỉ thay chữ ký' })
    await user.click(screen.getByText('Đồng ý'))
    await toCapture(user)

    await user.click(screen.getByRole('button', { name: 'Lấy dấu' }))
    expect(await screen.findByRole('alert')).toHaveTextContent('Máy đọc vân tay chưa sẵn sàng. Vui lòng ký tay.')
    expect(signaturePad()).toBeInTheDocument()
    expect(screen.queryByRole('button', { name: 'Điểm chỉ thay chữ ký' })).not.toBeInTheDocument()
    expect(slot()).toHaveStyle({ visibility: 'hidden' })
    expect(signingSession.get()?.fingerprint).toBeNull()

    drawStroke(signaturePad())
    await user.click(screen.getByRole('button', { name: 'Xác nhận chữ ký' }))
    expect(await screen.findByText('Đã ghi nhận chữ ký')).toBeInTheDocument()
    expect(signatureBodies(calls)).toEqual([{ decision: 'Agreed', image: HAND_IMAGE }])
  })

  it.each([
    [401, 'Phiên ký đã hết hạn. Nhân viên mở lại phiên ký.'],
    [409, 'Phiếu không còn ở trạng thái chờ ký.'],
  ])('phiên ký kết thúc khi gửi dấu điểm chỉ (%i): báo phiên ký đã kết thúc như khi ký tay, bỏ ảnh vân tay', async (status, message) => {
    openSession()
    mockApi(pcRoutes({ [`POST ${SIGN_PATH}`]: () => problem(status, message, { code: 'consent_forms.signing_ended' }) }))
    renderApp('/ky-phieu')
    const user = userEvent.setup()
    await screen.findByRole('button', { name: 'Điểm chỉ thay chữ ký' })
    await user.click(screen.getByText('Đồng ý'))
    await toCapture(user)
    await takeFingerprint(user)
    await user.click(confirmByMark())

    expect(await screen.findByText('Phiên ký đã kết thúc')).toBeInTheDocument()
    expect(screen.getByText(message)).toBeInTheDocument()
    expect(preview()).not.toBeInTheDocument()
    expect(document.body.innerHTML).not.toContain(FAKE_FINGERPRINT_PNG)
    expect(screen.queryByRole('heading', { name: 'Điểm chỉ cho phiếu này' })).not.toBeInTheDocument()
    expect(screen.getByRole('button', { name: /Đăng nhập và thoát chế độ ký/ })).toBeInTheDocument()
  })

  it('nhân viên thoát chế độ ký khi ảnh vân tay còn trên màn hình: ảnh mất theo màn hình ký, không lưu lại ở đâu', async () => {
    openSession()
    mockApi(
      pcRoutes({
        'POST /api/v1/auth/login': receptionist(),
        'GET /api/v1/consent-forms/f-1': pending(),
      }),
    )
    const { router } = renderApp('/ky-phieu')
    const user = userEvent.setup()
    await toCapture(user)
    await takeFingerprint(user)
    expect(document.body.innerHTML).toContain(FAKE_FINGERPRINT_PNG)

    await user.click(screen.getByRole('button', { name: /Nhân viên: thoát chế độ ký/ }))
    await user.type(screen.getByLabelText('Mật khẩu'), 'Mat-Khau-Dung-2026')
    await user.click(screen.getByRole('button', { name: /Đăng nhập và thoát chế độ ký/ }))

    await waitFor(() => expect(router.state.location.pathname).toBe('/phieu-dong-thuan/f-1'))
    expect(signingSession.get()).toBeNull()
    // Trang phiếu của nhân viên thay màn hình ký: ảnh vân tay không còn ở đâu trong trang.
    expect(await screen.findByText('Phiếu đang chờ ký')).toBeInTheDocument()
    expect(preview()).not.toBeInTheDocument()
    expect(document.body.innerHTML).not.toContain(FAKE_FINGERPRINT_PNG)
    expect(persisted()).not.toContain(FAKE_FINGERPRINT_PNG)
  })

  describe('ký cả bộ', () => {
    const openBundle = (forms = [pending(), second()]) => openSession({ token: 'token-bo-phieu', bundle: { bundleId: 'b-1', forms } })

    it('một dấu điểm chỉ cho cả bộ: gửi dấu điểm chỉ kèm ý kiến từng phiếu, không gửi ảnh chữ ký', async () => {
      openBundle()
      const { calls } = mockApi(pcRoutes({ [`POST ${BUNDLE_SIGN_PATH}`]: bundleSigned }))
      renderApp('/ky-phieu')
      const user = userEvent.setup()

      const offer = await screen.findByRole('button', { name: 'Điểm chỉ thay chữ ký' })
      expect(signaturePad().compareDocumentPosition(offer) & Node.DOCUMENT_POSITION_FOLLOWING).toBeTruthy()
      expect(
        offer.compareDocumentPosition(screen.getByRole('button', { name: 'Xác nhận chữ ký cho cả 2 phiếu' })) &
          Node.DOCUMENT_POSITION_FOLLOWING,
      ).toBeTruthy()
      await user.click(screen.getByText('Đồng ý'))
      await toCapture(user, 'Điểm chỉ cho các phiếu')

      // Danh sách phiếu và ý kiến đã chọn còn nguyên; câu nhắc nói về dấu vân tay dùng chung thay cho chữ ký dùng chung.
      expect(screen.getByText('1. Giấy cam kết sử dụng dịch vụ')).toBeInTheDocument()
      expect(screen.getByText('2. Phiếu thử thứ hai (giả lập)')).toBeInTheDocument()
      expect(screen.getByRole('radio', { name: 'Đồng ý' })).toBeChecked()
      expect(
        screen.getByText('Dấu vân tay này dùng chung cho cả 2 phiếu. Mỗi phiếu in ra đều ghi “Điểm chỉ chung một lần cho 2 phiếu”.'),
      ).toBeInTheDocument()
      expect(screen.queryByText(/Chữ ký và lời xác nhận này được dùng cho cả 2 phiếu/)).not.toBeInTheDocument()
      expect(confirmByMark()).toHaveTextContent(/^Xác nhận bằng điểm chỉ cho cả 2 phiếu$/)
      expect(confirmByMark()).toBeDisabled()

      await takeFingerprint(user)
      await user.click(confirmByMark())
      expect(await screen.findByText('Đã điểm chỉ xong 2 phiếu')).toBeInTheDocument()
      expect(screen.getByText(/^Điểm chỉ lúc .*\. Vui lòng đưa máy lại cho nhân viên y tế\.$/)).toBeInTheDocument()
      const [signature] = calls.filter((c) => c.path === BUNDLE_SIGN_PATH)
      expect(signature.headers.Authorization).toBe('Bearer token-bo-phieu')
      expect(signature.body).toEqual({ fingerprint: MARK, decisions: { 'f-1': 'Agreed' } })
      expect(signature.body).not.toHaveProperty('image')
      expect(captureCalls(calls)).toHaveLength(1)
      expect(preview()).not.toBeInTheDocument()
      expect(document.body.innerHTML).not.toContain(FAKE_FINGERPRINT_PNG)
    })

    it('bộ có một phiếu do người đại diện ký: không mời điểm chỉ, không gọi chương trình điểm chỉ', async () => {
      openBundle([pending(), second({ signerKind: 'Representative', representative })])
      const { calls } = mockApi(pcRoutes())
      renderApp('/ky-phieu')

      await screen.findByRole('img', { name: /Khung ký tên/ })
      await settle()
      expect(slot()).toBeNull()
      expect(loopbackQueries(permission)).toHaveLength(0)
      expect(helperCalls(calls)).toHaveLength(0)
    })

    it('máy chủ từ chối điểm chỉ cho bộ phiếu: về khung ký tay, ký tay một lần cho cả bộ vẫn gửi được', async () => {
      openBundle()
      const refusal = 'Chỉ người bệnh tự ký mới điểm chỉ được. Người đại diện vui lòng ký tay.'
      const { calls } = mockApi(
        pcRoutes({
          [`POST ${BUNDLE_SIGN_PATH}`]: (call) =>
            'fingerprint' in (call.body as object)
              ? problem(422, refusal, { code: 'consent_forms.fingerprint_patient_only' })
              : bundleSigned,
        }),
      )
      renderApp('/ky-phieu')
      const user = userEvent.setup()
      await screen.findByRole('button', { name: 'Điểm chỉ thay chữ ký' })
      await user.click(screen.getByText('Đồng ý'))
      await toCapture(user, 'Điểm chỉ cho các phiếu')
      await takeFingerprint(user)
      await user.click(confirmByMark())

      expect(await screen.findByRole('alert')).toHaveTextContent(refusal)
      expect(screen.getByText('Chữ ký của người bệnh cho cả 2 phiếu')).toHaveFocus()
      expect(preview()).not.toBeInTheDocument()
      expect(screen.queryByRole('button', { name: 'Điểm chỉ thay chữ ký' })).not.toBeInTheDocument()
      expect(signingSession.get()?.fingerprint).toBeNull()

      drawStroke(signaturePad())
      await user.click(screen.getByRole('button', { name: /Xác nhận chữ ký cho cả 2 phiếu/ }))
      expect(await screen.findByText('Đã ký xong 2 phiếu')).toBeInTheDocument()
      expect(signatureBodies(calls, BUNDLE_SIGN_PATH)).toEqual([
        { fingerprint: MARK, decisions: { 'f-1': 'Agreed' } },
        { image: HAND_IMAGE, decisions: { 'f-1': 'Agreed' } },
      ])
    })
  })
})

describe('Chuyển sang chế độ ký trên máy có thể điểm chỉ (quyết định 132)', () => {
  /** Trả lời của GET /api/v1/features; `signingFingerprint` bỏ trống: máy chủ bản cũ, không gửi trường này. */
  const features = (signingFingerprint?: boolean) => ({
    his: false,
    smartCa: false,
    patientSource: false,
    departmentsFromHis: false,
    ...(signingFingerprint === undefined ? {} : { signingFingerprint }),
  })

  const startRoutes = (overrides: Record<string, Route> = {}) => ({
    ...baseRoutes(receptionist()),
    'GET /api/v1/consent-forms/f-1': pending(),
    'POST /api/v1/consent-forms/f-1/signing-session': { token: 'token-phien-ky', expiresAtUtc: future(), fingerprint: CONSENT },
    ...overrides,
  })

  /** Mở trang phiếu, bấm "Ký trên điện thoại": hộp "Chuyển sang chế độ ký". */
  async function openDialog(user: User) {
    const app = renderApp('/phieu-dong-thuan/f-1')
    await user.click(await screen.findByRole('button', { name: /Ký trên điện thoại/ }))
    return { ...app, dialog: await screen.findByRole('dialog', { name: 'Chuyển sang chế độ ký' }) }
  }

  afterEach(() => removePermissions())

  it('máy chủ gửi câu đồng ý cùng phiên ký: giữ trong phiên ký (chỉ trong bộ nhớ) trước khi đóng phiên đăng nhập của nhân viên', async () => {
    let atLogout: unknown = 'chưa đăng xuất'
    mockApi(
      startRoutes({
        'POST /api/v1/auth/logout': () => {
          atLogout = signingSession.get()?.fingerprint
          return new Response(null, { status: 204 })
        },
      }),
    )
    const user = userEvent.setup()
    const { router, dialog } = await openDialog(user)
    // Máy đang dùng không phải máy tính Windows, máy chủ không báo bật: hộp như cũ.
    expect(within(dialog).queryByText('Máy đọc vân tay')).not.toBeInTheDocument()
    await user.click(within(dialog).getByRole('button', { name: 'Bắt đầu ký' }))

    await waitFor(() => expect(router.state.location.pathname).toBe('/ky-phieu'))
    expect(signingSession.get()?.fingerprint).toEqual(CONSENT)
    expect(atLogout).toEqual(CONSENT)
    // Câu đồng ý và token không nằm trong bộ nhớ của trình duyệt.
    expect(persisted()).not.toContain(CONSENT.consentTitle)
    expect(persisted()).not.toContain('token-phien-ky')
  })

  it.each([
    ['fingerprint = null (chưa bật, hoặc người đại diện ký)', { fingerprint: null }],
    ['không có trường fingerprint (máy chủ bản cũ)', {}],
  ])('máy chủ trả %s: phiên ký không có câu đồng ý, màn hình ký không mời điểm chỉ', async (_, extra) => {
    asUserAgent(WINDOWS_KIOSK_UA)
    const permission = installLoopbackPermission('granted')
    const { calls } = mockApi(
      startRoutes({
        'POST /api/v1/consent-forms/f-1/signing-session': { token: 'token-phien-ky', expiresAtUtc: future(), ...extra },
        'GET /v1/status': helperReady,
      }),
    )
    const user = userEvent.setup()
    const { router, dialog } = await openDialog(user)
    await user.click(within(dialog).getByRole('button', { name: 'Bắt đầu ký' }))

    await waitFor(() => expect(router.state.location.pathname).toBe('/ky-phieu'))
    await screen.findByRole('img', { name: /Khung ký tên/ })
    await settle()
    expect(signingSession.get()?.fingerprint).toBeNull()
    expect(slot()).toBeNull()
    expect(loopbackQueries(permission)).toHaveLength(0)
    expect(helperCalls(calls)).toHaveLength(0)
  })

  it('máy chủ bật điểm chỉ ở chế độ ký, máy tính Windows: hộp có dòng “Máy đọc vân tay”; bấm “Kiểm tra” mới gọi chương trình điểm chỉ; rồi ký có nút điểm chỉ', async () => {
    asUserAgent(WINDOWS_KIOSK_UA)
    const permission = installLoopbackPermission('granted')
    const { calls } = mockApi(startRoutes({ 'GET /api/v1/features': features(true), 'GET /v1/status': helperReady }))
    const user = userEvent.setup()
    const { router, dialog } = await openDialog(user)

    const status = await within(dialog).findByRole('status', { name: 'Máy đọc vân tay' })
    expect(within(dialog).getByRole('heading', { name: 'Máy đọc vân tay' })).toBeInTheDocument()
    expect(status).toHaveTextContent('Bấm “Kiểm tra” để xem máy này điểm chỉ được chưa.')
    expect(
      within(dialog).getByText(
        'Màn hình ký có thêm nút “Điểm chỉ thay chữ ký” khi máy tính Windows này đã cài chương trình điểm chỉ và cắm máy đọc SecuGen. Chỉ người bệnh tự ký mới điểm chỉ được; người đại diện ký tay. Kiểm tra không lấy dấu vân tay. Máy đọc chưa sẵn sàng vẫn bắt đầu ký được: người bệnh ký tay.',
      ),
    ).toBeInTheDocument()
    // Câu chữ nói về máy tính của nhân viên, không nhắc kiosk; phần còn lại của hộp giữ nguyên.
    expect(dialog.textContent).not.toMatch(/kiosk/i)
    expect(within(dialog).getByText(/chọn Đồng ý hoặc Từ chối và ký tay/)).toBeInTheDocument()
    // Chưa bấm "Kiểm tra" thì chưa hỏi quyền, chưa gọi chương trình điểm chỉ.
    expect(loopbackQueries(permission)).toHaveLength(0)
    expect(helperCalls(calls)).toHaveLength(0)

    await user.click(within(dialog).getByRole('button', { name: 'Kiểm tra' }))
    await waitFor(() => expect(status).toHaveTextContent('Sẵn sàng (Máy đọc giả lập)'))
    expect(helperCalls(calls).map((c) => `${c.method} ${c.path}`)).toEqual(['GET /v1/status'])
    expect(helperCalls(calls).every((c) => c.credentials === 'omit' && !('Authorization' in c.headers))).toBe(true)

    await user.click(within(dialog).getByRole('button', { name: 'Bắt đầu ký' }))
    await waitFor(() => expect(router.state.location.pathname).toBe('/ky-phieu'))
    expect(await screen.findByRole('button', { name: 'Điểm chỉ thay chữ ký' })).toBeEnabled()
    expect(signingSession.get()?.fingerprint).toEqual(CONSENT)
  })

  // Kết quả kiểm tra như ở kiosk; bắt đầu ký không phụ thuộc kết quả: máy đọc chưa sẵn sàng thì người bệnh ký tay.
  it.each<[string, () => Record<string, Route>, string, number]>([
    [
      'chưa có chính sách trình duyệt',
      () => {
        installLoopbackPermission('prompt')
        return {}
      },
      'Trình duyệt chưa được phép kết nối máy đọc (cần chính sách trình duyệt)',
      0,
    ],
    [
      'không kết nối được chương trình điểm chỉ',
      () => ({ 'GET /v1/status': () => Promise.reject(new TypeError('Failed to fetch')) }),
      'Không kết nối được chương trình điểm chỉ trên máy này',
      1,
    ],
    [
      'chưa cắm máy đọc',
      () => ({ 'GET /v1/status': { ...helperReady, ready: false, reader: null, problem: 'reader_missing' } }),
      'Chưa cắm máy đọc',
      1,
    ],
    [
      'chưa cài thư viện máy đọc',
      () => ({ 'GET /v1/status': { ...helperReady, ready: false, reader: null, problem: 'sdk_missing' } }),
      'Chưa cài thư viện SecuGen',
      1,
    ],
  ])('“Kiểm tra” báo %s: vẫn bắt đầu ký được, màn hình ký không mời điểm chỉ', async (_, arrange, text, requests) => {
    asUserAgent(WINDOWS_KIOSK_UA)
    installLoopbackPermission('granted')
    const { calls } = mockApi(startRoutes({ 'GET /api/v1/features': features(true), ...arrange() }))
    const user = userEvent.setup()
    const { router, dialog } = await openDialog(user)

    const status = await within(dialog).findByRole('status', { name: 'Máy đọc vân tay' })
    await user.click(within(dialog).getByRole('button', { name: 'Kiểm tra' }))
    await waitFor(() => expect(status).toHaveTextContent(text))
    expect(helperCalls(calls)).toHaveLength(requests)

    await user.click(within(dialog).getByRole('button', { name: 'Bắt đầu ký' }))
    await waitFor(() => expect(router.state.location.pathname).toBe('/ky-phieu'))
    await screen.findByRole('img', { name: /Khung ký tên/ })
    await settle()
    expect(signingSession.get()?.fingerprint).toEqual(CONSENT)
    expect(screen.queryByRole('button', { name: 'Điểm chỉ thay chữ ký' })).not.toBeInTheDocument()
    expect(screen.getByRole('button', { name: 'Xác nhận chữ ký' })).toBeInTheDocument()
  })

  it.each<[string, boolean | undefined, string | null]>([
    ['máy chủ bật nhưng máy đang dùng là máy tính bảng Android', true, ANDROID_TABLET_UA],
    ['máy chủ bật nhưng máy đang dùng là iPad', true, IPAD_UA],
    ['máy chủ bật nhưng máy đang dùng không phải Windows', true, null],
    ['máy tính Windows nhưng máy chủ chưa bật', false, WINDOWS_KIOSK_UA],
    ['máy tính Windows, máy chủ bản cũ không gửi signingFingerprint', undefined, WINDOWS_KIOSK_UA],
  ])('%s: hộp không có dòng “Máy đọc vân tay”, không gọi chương trình điểm chỉ', async (_, enabled, userAgent) => {
    if (userAgent) {
      asUserAgent(userAgent)
    }
    const permission = installLoopbackPermission('granted')
    const { calls } = mockApi(startRoutes({ 'GET /api/v1/features': features(enabled), 'GET /v1/status': helperReady }))
    const user = userEvent.setup()
    const { dialog } = await openDialog(user)

    await settle()
    expect(within(dialog).getByText(/Phiên đăng nhập của bạn trên máy này sẽ được đóng/)).toBeInTheDocument()
    expect(within(dialog).queryByText('Máy đọc vân tay')).not.toBeInTheDocument()
    expect(within(dialog).queryByRole('button', { name: 'Kiểm tra' })).not.toBeInTheDocument()
    expect(loopbackQueries(permission)).toHaveLength(0)
    expect(helperCalls(calls)).toHaveLength(0)
  })
})
