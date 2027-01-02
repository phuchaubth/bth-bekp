import { act, fireEvent, screen, waitFor, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'
import type { TemplateDefinition } from '../../api/consentTemplates'
import type { KioskConfig, KioskIdentity, KioskSubmitRequest } from '../../api/kiosk'
import { Permissions } from '../../auth/permissions'
import { fakeCameras, installFakeMediaDevices, type FakeDevice } from '../../test/fakeCamera'
import { saveCamera, savedCamera } from '../patients/cameraChoice'
import { baseRoutes, session } from '../../test/fixtures'
import { mockApi, problem } from '../../test/mockApi'
import { renderApp } from '../../test/renderApp'

vi.mock('@zxing/browser', () => import('../../test/fakeCamera').then((m) => m.fakeZxing))
// Quyết định 108: chụp ảnh mã QR trên kiosk. jsdom không chụp, không đọc ảnh được: giả lập ảnh và kết quả đọc.
const photoText = vi.fn<() => Promise<string | null>>()
const photoClosed = vi.fn()
vi.mock('../patients/stillCapture', () => ({ captureStill: async () => ({ close: photoClosed }) }))
vi.mock('../patients/qrPhotoDecoder', () => ({ decodeQrImage: () => photoText() }))

// Dữ liệu giả lập, không phải người thật.
const bm02: TemplateDefinition = {
  title: 'Giấy đồng thuận',
  signatures: { decision: 'none', statement: { required: true, suggestions: ['Tôi đã nghe, hiểu và đồng ý'] } },
  sections: [
    {
      blocks: [
        {
          type: 'choice',
          key: 'careScheme',
          label: 'Chế độ khám chữa bệnh (Medical care scheme)',
          required: true,
          options: [
            { value: 'insurance', label: 'Khám BHYT' },
            { value: 'nonInsurance', label: 'Khám dịch vụ' },
          ],
        },
        {
          type: 'text',
          key: 'insuranceNumber',
          label: 'Số thẻ BHYT',
          required: true,
          prefill: 'patient.healthInsuranceNumber',
          visibleWhen: { field: 'careScheme', in: ['insurance'] },
        },
      ],
    },
  ],
}

const ttnb: TemplateDefinition = {
  title: 'Phiếu thông tin người bệnh',
  signatures: { decision: 'none' },
  sections: [
    {
      blocks: [
        { type: 'text', key: 'ethnicity', label: 'Dân tộc (Ethnicity)', required: true, prefill: 'patient.ethnicity' },
        { type: 'text', key: 'permanentAddress', label: 'Địa chỉ thường trú', required: true, prefill: 'patient.permanentAddress' },
        {
          type: 'text',
          key: 'familyPhone',
          label: 'Số điện thoại người nhà',
          required: true,
          pattern: '^\\+?[0-9][0-9 .-]{7,18}$',
          patternMessage: 'Số điện thoại chưa đúng.',
        },
      ],
    },
  ],
}

const tuvan: TemplateDefinition = {
  title: 'Phiếu tư vấn cổng thông tin',
  signatures: {
    decisionLabel: 'Ông/bà đồng ý tham gia cổng thông tin?',
    agreeLabel: 'Đồng ý (Agree)',
    refuseLabel: 'Không đồng ý (Disagree)',
  },
  sections: [{ blocks: [{ type: 'paragraph', text: 'Nội dung tư vấn cổng thông tin.' }] }],
}

const config: KioskConfig = {
  departmentName: 'Khoa Khám bệnh',
  ready: true,
  templates: [
    { id: 't-bm02', code: 'QT-KNGT-BM02', name: 'Giấy đồng thuận BHYT', definition: bm02 },
    { id: 't-ttnb', code: 'TTNB-NGOAITRU', name: 'Phiếu thông tin người bệnh', definition: ttnb },
    { id: 't-tuvan', code: 'TUVAN-CONGTT', name: 'Phiếu tư vấn cổng thông tin', definition: tuvan },
  ],
  statement: { label: 'Lời xác nhận của người ký', required: true, suggestions: ['Tôi đã nghe, hiểu và đồng ý'] },
}

const QR = '079085000123|123456789|Nguyễn Văn Kiosk|12031985|Nam|Số 1 Đường Thử Nghiệm, Phường Mẫu|15062021'

const cardIdentity: KioskIdentity = {
  method: 'CitizenIdCard',
  foundRecord: false,
  fullName: 'Nguyễn Văn Kiosk',
  dateOfBirth: '1985-03-12',
  gender: 'Male',
  citizenIdMasked: '0790******23',
  patientCode: null,
  permanentAddress: 'Số 1 Đường Thử Nghiệm, Phường Mẫu',
  hasAddressOnFile: true,
  hasPhoneNumber: false,
  missingFields: ['phoneNumber'],
  prefilledSources: ['patient.permanentAddress', 'patient.currentAddress'],
}

const kioskAccount = () =>
  session({
    id: 'u-kiosk',
    userName: 'kiosk.kkb',
    fullName: 'Kiosk Khoa Khám bệnh',
    title: null,
    departmentId: 'd-kkb',
    departmentName: 'Khoa Khám bệnh',
    roles: [{ id: 'r-kiosk', code: 'KIOSK', name: 'Kiosk người bệnh' }],
    permissions: [Permissions.KioskUse],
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

function drawStroke(canvas: HTMLElement) {
  fireEvent.pointerDown(canvas, { clientX: 40, clientY: 120, pointerId: 1, pointerType: 'touch' })
  fireEvent.pointerMove(canvas, { clientX: 120, clientY: 80, pointerId: 1, pointerType: 'touch' })
  fireEvent.pointerMove(canvas, { clientX: 220, clientY: 140, pointerId: 1, pointerType: 'touch' })
  fireEvent.pointerUp(canvas, { clientX: 220, clientY: 140, pointerId: 1, pointerType: 'touch' })
}

const pressKeys = async (user: ReturnType<typeof userEvent.setup>, keys: string) => {
  const pad = screen.getByRole('group', { name: 'Bàn phím số' })
  for (const key of keys) {
    await user.click(within(pad).getByRole('button', { name: key }))
  }
}

beforeEach(() => mockCanvas())

afterEach(() => {
  vi.useRealTimers()
  vi.restoreAllMocks()
})

describe('Kiosk người bệnh tự làm phiếu', () => {
  it('tài khoản kiosk đăng nhập vào thẳng màn hình kiosk; nhân viên không mở được kiosk', async () => {
    mockApi({ ...baseRoutes(kioskAccount()), 'GET /api/v1/kiosk/config': config })
    const { router } = renderApp('/phieu-dong-thuan')

    expect(await screen.findByRole('heading', { name: /Xin chào/ })).toBeInTheDocument()
    expect(router.state.location.pathname).toBe('/kiosk')
    expect(screen.getByRole('button', { name: /Quét CCCD/ })).toBeInTheDocument()
    expect(screen.queryByRole('navigation')).not.toBeInTheDocument()
  })

  it('nhân viên thường mở trang kiosk thì bị chặn', async () => {
    mockApi({ ...baseRoutes(session()), 'GET /api/v1/kiosk/config': config })
    renderApp('/kiosk')
    expect(await screen.findByText('Bạn không có quyền truy cập')).toBeInTheDocument()
  })

  it('quét CCCD → xác nhận, thêm số điện thoại → trả lời từng câu → ký một lần cho cả bộ → hoàn tất', async () => {
    const user = userEvent.setup()
    const { calls } = mockApi({
      ...baseRoutes(kioskAccount()),
      'GET /api/v1/kiosk/config': config,
      'POST /api/v1/kiosk/identify': cardIdentity,
      'POST /api/v1/kiosk/submit': {
        patientName: 'Nguyễn Văn Kiosk',
        patientCode: null,
        bundleId: 'b-1',
        forms: [
          { id: 'f-1', formNo: 'PDT-2026-000201', templateName: 'Giấy đồng thuận BHYT', decision: null },
          { id: 'f-2', formNo: 'PDT-2026-000202', templateName: 'Phiếu thông tin người bệnh', decision: null },
          { id: 'f-3', formNo: 'PDT-2026-000203', templateName: 'Phiếu tư vấn cổng thông tin', decision: 'Agreed' },
        ],
        signedAtUtc: '2026-11-15T02:00:00Z',
      },
    })
    renderApp('/kiosk')

    await user.click(await screen.findByRole('button', { name: /Quét CCCD/ }))
    expect(screen.getByText('Đang chờ quét thẻ…')).toBeInTheDocument()
    await user.type(screen.getByLabelText('Mã QR trên CCCD (máy quét tự nhập)'), `${QR}{Enter}`)

    expect(await screen.findByRole('heading', { name: 'Đây có phải thông tin của ông/bà?' })).toBeInTheDocument()
    const identify = calls.find((c) => c.path === '/api/v1/kiosk/identify')!
    expect(identify.body).toMatchObject({
      method: 'CitizenIdCard',
      dateOfBirth: '1985-03-12',
      citizenId: '079085000123',
      card: { fullName: 'Nguyễn Văn Kiosk', gender: 'Male', issueDate: '2021-06-15', oldIdNumber: '123456789' },
    })
    expect(screen.getByText('NGUYỄN VĂN KIOSK')).toBeInTheDocument()
    expect(screen.getByText('0790******23')).toBeInTheDocument()

    // Hồ sơ chưa có số điện thoại: bắt buộc nhập trước khi tiếp tục.
    await user.click(screen.getByRole('button', { name: 'Đúng, tiếp tục' }))
    expect(screen.getByRole('alert')).toHaveTextContent('Vui lòng nhập số điện thoại')
    await pressKeys(user, '0900000555')
    await user.click(screen.getByRole('button', { name: 'Đúng, tiếp tục' }))

    // Câu 1: chọn bằng nút lớn; số thẻ BHYT bị ẩn khi khám dịch vụ.
    expect(await screen.findByRole('heading', { name: /Chế độ khám chữa bệnh/ })).toBeInTheDocument()
    await user.click(screen.getByRole('button', { name: 'Tiếp tục' }))
    expect(screen.getByRole('alert')).toHaveTextContent('Vui lòng chọn một câu trả lời.')
    await user.click(screen.getByRole('radio', { name: /Khám dịch vụ/ }))
    await user.click(screen.getByRole('button', { name: 'Tiếp tục' }))

    // Câu 2: dân tộc gõ bằng bàn phím tiếng Việt (địa chỉ đã có từ thẻ nên không hỏi).
    expect(await screen.findByRole('heading', { name: /Dân tộc/ })).toBeInTheDocument()
    const keyboard = screen.getByRole('group', { name: 'Bàn phím tiếng Việt' })
    for (const key of ['k', 'i', 'n', 'h']) {
      await user.click(within(keyboard).getByRole('button', { name: key }))
    }
    expect(screen.getByRole('textbox', { name: /Dân tộc/ })).toHaveValue('Kinh')
    await user.click(screen.getByRole('button', { name: 'Tiếp tục' }))

    // Câu 3: trường chỉ nhận số dùng bàn phím số.
    expect(await screen.findByRole('heading', { name: /Số điện thoại người nhà/ })).toBeInTheDocument()
    await pressKeys(user, '0900000111')
    await user.click(screen.getAllByRole('button', { name: 'Tiếp tục' })[0])

    // Câu cuối: Đồng ý/Không đồng ý của phiếu tư vấn.
    expect(await screen.findByRole('heading', { name: /cổng thông tin/ })).toBeInTheDocument()
    await user.click(screen.getByRole('radio', { name: /^Đồng ý/ }))
    await user.click(screen.getByRole('button', { name: 'Tiếp tục' }))

    // Ký một lần cho cả bộ.
    expect(await screen.findByRole('heading', { name: 'Ký tên cho các phiếu' })).toBeInTheDocument()
    const sign = screen.getByRole('button', { name: 'Ký xác nhận cho cả 3 phiếu' })
    expect(sign).toBeDisabled()
    drawStroke(screen.getByRole('img', { name: /Khung ký tên/ }))
    await user.click(sign)

    expect(await screen.findByRole('heading', { name: 'Ông/bà đã ký xong 3 phiếu' })).toBeInTheDocument()
    expect(screen.getByText('PDT-2026-000201 → 000203')).toBeInTheDocument()
    const submit = calls.find((c) => c.path === '/api/v1/kiosk/submit')!.body as KioskSubmitRequest
    expect(submit.identity).toEqual(identify.body)
    expect(submit.phoneNumber).toBe('0900000555')
    expect(submit.statement).toBe('Tôi đã nghe, hiểu và đồng ý')
    expect(submit.image).toBe('S0lPU0tfS1k=')
    expect(submit.forms).toEqual([
      { templateId: 't-bm02', data: { careScheme: 'nonInsurance' }, decision: null },
      { templateId: 't-ttnb', data: { ethnicity: 'Kinh', familyPhone: '0900000111' }, decision: null },
      { templateId: 't-tuvan', data: {}, decision: 'Agreed' },
    ])
  })

  describe('phiếu lần trước (quyết định 27)', () => {
    // Hồ sơ có sẵn, đã làm BM02 và TTNB gần đây: máy chủ chỉ báo tên các câu đã trả lời, không gửi câu trả lời.
    const returning: KioskIdentity = {
      ...cardIdentity,
      foundRecord: true,
      hasPhoneNumber: true,
      missingFields: [],
      inherited: [
        { templateId: 't-bm02', keys: ['careScheme'] },
        { templateId: 't-ttnb', keys: ['ethnicity', 'familyPhone'] },
      ],
    }
    const submitted = {
      patientName: 'Nguyễn Văn Kiosk',
      patientCode: 'BN000125',
      bundleId: 'b-1',
      forms: [
        { id: 'f-1', formNo: 'PDT-2026-000301', templateName: 'Giấy đồng thuận BHYT', decision: null },
        { id: 'f-2', formNo: 'PDT-2026-000302', templateName: 'Phiếu thông tin người bệnh', decision: null },
        { id: 'f-3', formNo: 'PDT-2026-000303', templateName: 'Phiếu tư vấn cổng thông tin', decision: 'Agreed' },
      ],
      signedAtUtc: '2026-11-15T02:00:00Z',
    }

    const identifyByCard = async (user: ReturnType<typeof userEvent.setup>) => {
      await user.click(await screen.findByRole('button', { name: /Quét CCCD/ }))
      await user.type(screen.getByLabelText('Mã QR trên CCCD (máy quét tự nhập)'), `${QR}{Enter}`)
      await user.click(await screen.findByRole('button', { name: 'Đúng, tiếp tục' }))
    }

    it('hỏi một câu "giữ như lần trước", không hiện câu trả lời cũ; giữ thì chỉ còn câu Đồng ý và ký', async () => {
      const user = userEvent.setup()
      const { calls } = mockApi({
        ...baseRoutes(kioskAccount()),
        'GET /api/v1/kiosk/config': config,
        'POST /api/v1/kiosk/identify': returning,
        'POST /api/v1/kiosk/submit': submitted,
      })
      renderApp('/kiosk')

      await identifyByCard(user)
      expect(await screen.findByRole('heading', { name: /có thay đổi so với lần trước/ })).toBeInTheDocument()
      expect(screen.queryByText(/Khám dịch vụ|Khám BHYT/)).not.toBeInTheDocument()
      await user.click(screen.getByRole('button', { name: /Không thay đổi/ }))

      expect(await screen.findByRole('heading', { name: /cổng thông tin/ })).toBeInTheDocument()
      await user.click(screen.getByRole('radio', { name: /^Đồng ý/ }))
      await user.click(screen.getByRole('button', { name: 'Tiếp tục' }))

      expect(await screen.findByRole('heading', { name: 'Ký tên cho các phiếu' })).toBeInTheDocument()
      expect(screen.getAllByText('✓ Giữ như lần trước')).toHaveLength(2)
      drawStroke(screen.getByRole('img', { name: /Khung ký tên/ }))
      await user.click(screen.getByRole('button', { name: 'Ký xác nhận cho cả 3 phiếu' }))

      expect(await screen.findByRole('heading', { name: 'Ông/bà đã ký xong 3 phiếu' })).toBeInTheDocument()
      const submit = calls.find((c) => c.path === '/api/v1/kiosk/submit')!.body as KioskSubmitRequest
      expect(submit.keepPrevious).toBe(true)
      expect(submit.forms).toEqual([
        { templateId: 't-bm02', data: {}, decision: null },
        { templateId: 't-ttnb', data: {}, decision: null },
        { templateId: 't-tuvan', data: {}, decision: 'Agreed' },
      ])
    })

    it('"có thay đổi" thì hỏi lại đủ các câu; quay lại từ câu đầu về câu hỏi giữ như lần trước', async () => {
      const user = userEvent.setup()
      mockApi({ ...baseRoutes(kioskAccount()), 'GET /api/v1/kiosk/config': config, 'POST /api/v1/kiosk/identify': returning })
      renderApp('/kiosk')

      await identifyByCard(user)
      await user.click(await screen.findByRole('button', { name: /Có thay đổi/ }))

      expect(await screen.findByRole('heading', { name: /Chế độ khám chữa bệnh/ })).toBeInTheDocument()
      await user.click(screen.getByRole('button', { name: 'Quay lại' }))
      expect(await screen.findByRole('heading', { name: /có thay đổi so với lần trước/ })).toBeInTheDocument()
    })

    it('không có phiếu lần trước thì không hỏi, vào thẳng câu đầu', async () => {
      const user = userEvent.setup()
      mockApi({
        ...baseRoutes(kioskAccount()),
        'GET /api/v1/kiosk/config': config,
        'POST /api/v1/kiosk/identify': { ...returning, inherited: [] },
      })
      renderApp('/kiosk')

      await identifyByCard(user)
      expect(await screen.findByRole('heading', { name: /Chế độ khám chữa bệnh/ })).toBeInTheDocument()
      expect(screen.queryByRole('heading', { name: /có thay đổi so với lần trước/ })).not.toBeInTheDocument()
    })
  })

  it('nhập mã sai ngày sinh: báo chung và cho biết còn bao nhiêu lần thử', async () => {
    const user = userEvent.setup()
    mockApi({
      ...baseRoutes(kioskAccount()),
      'GET /api/v1/kiosk/config': config,
      'POST /api/v1/kiosk/identify': () =>
        problem(422, 'Không tìm thấy hồ sơ khớp với mã và ngày sinh đã nhập.', { code: 'kiosk.lookup_failed', remainingAttempts: 4 }),
    })
    renderApp('/kiosk')

    await user.click(await screen.findByRole('button', { name: /Nhập mã y tế hoặc số CCCD/ }))
    await pressKeys(user, '079085000123')
    await user.click(screen.getByRole('button', { name: 'Ô tiếp' }))
    await pressKeys(user, '12031985')
    expect(screen.getByLabelText(/Ngày sinh/)).toHaveValue('12/03/1985')
    await user.click(screen.getByRole('button', { name: 'Lấy thông tin' }))

    expect(await screen.findByRole('alert')).toHaveTextContent('Còn 4 lần thử.')
  })

  it('mã y tế chỉ nhập được chữ số: bàn phím số, chữ gõ từ bàn phím rời bị bỏ qua', async () => {
    const user = userEvent.setup()
    const { calls } = mockApi({
      ...baseRoutes(kioskAccount()),
      'GET /api/v1/kiosk/config': config,
      'POST /api/v1/kiosk/identify': { ...cardIdentity, method: 'LookupCode', foundRecord: true, patientCode: '20240015' },
    })
    renderApp('/kiosk')

    await user.click(await screen.findByRole('button', { name: /Nhập mã y tế hoặc số CCCD/ }))
    await user.click(screen.getByRole('radio', { name: /Mã y tế/ }))
    expect(screen.queryByRole('group', { name: 'Bàn phím nhập mã' })).not.toBeInTheDocument()
    const input = screen.getByLabelText('Mã y tế')
    await user.type(input, 'BN-2024')
    expect(input).toHaveValue('2024')
    await pressKeys(user, '0015')
    expect(input).toHaveValue('20240015')
    await user.click(screen.getByRole('button', { name: 'Ô tiếp' }))
    await pressKeys(user, '12031985')
    await user.click(screen.getByRole('button', { name: 'Lấy thông tin' }))

    await waitFor(() => expect(calls.some((c) => c.path === '/api/v1/kiosk/identify')).toBe(true))
    expect(calls.find((c) => c.path === '/api/v1/kiosk/identify')!.body).toEqual({
      method: 'LookupCode',
      dateOfBirth: '1985-03-12',
      patientCode: '20240015',
      citizenId: null,
    })
  })

  describe('Nhập thông tin: tìm hồ sơ theo số CCCD (quyết định 192)', () => {
    const openManual = async (identify: Parameters<typeof mockApi>[0][string]) => {
      const user = userEvent.setup()
      const { calls } = mockApi({ ...baseRoutes(kioskAccount()), 'GET /api/v1/kiosk/config': config, 'POST /api/v1/kiosk/identify': identify })
      renderApp('/kiosk')
      await user.click(await screen.findByRole('button', { name: /Nhập thông tin/ }))
      return { user, identifyCalls: () => calls.filter((c) => c.path === '/api/v1/kiosk/identify') }
    }

    it('số CCCD ở đầu; đủ số CCCD và ngày sinh thì tự tìm, có hồ sơ thì sang màn hình xác nhận', async () => {
      const { user, identifyCalls } = await openManual({
        ...cardIdentity, method: 'LookupCode', foundRecord: true, patientCode: '20240015',
      })
      expect(screen.getAllByRole('textbox')[0]).toBe(screen.getByLabelText(/Số CCCD/))

      await pressKeys(user, '079085000123')
      expect(identifyCalls()).toHaveLength(0)
      await user.click(screen.getByRole('button', { name: 'Ô tiếp' }))
      await pressKeys(user, '12031985')

      expect(await screen.findByRole('heading', { name: 'Đây có phải thông tin của ông/bà?' })).toBeInTheDocument()
      expect(identifyCalls().map((c) => c.body)).toEqual([
        { method: 'LookupCode', dateOfBirth: '1985-03-12', patientCode: null, citizenId: '079085000123' },
      ])
    })

    it('chưa có hồ sơ thì mời nhập tiếp, giữ số đã nhập, không tra lại cùng một cặp; sửa ngày sinh thì tra lại', async () => {
      const { user, identifyCalls } = await openManual(() =>
        problem(422, 'Không tìm thấy hồ sơ.', { code: 'kiosk.lookup_failed', remainingAttempts: 4 }),
      )
      await user.type(screen.getByLabelText(/Số CCCD/), '079085000123')
      await user.type(screen.getByLabelText(/Ngày sinh/), '12031985')
      expect(await screen.findByText(/đúng rồi thì nhập tiếp các ô bên dưới/)).toBeInTheDocument()
      expect(screen.getByRole('button', { name: 'Tiếp tục' })).toBeEnabled()
      await user.type(screen.getByLabelText(/Số điện thoại/), '0900000555')
      expect(screen.getByLabelText(/Số CCCD/)).toHaveValue('0790 8500 0123')
      expect(identifyCalls()).toHaveLength(1)

      await user.clear(screen.getByLabelText(/Ngày sinh/))
      expect(screen.queryByText(/Chưa tìm thấy hồ sơ/)).not.toBeInTheDocument()
      await user.type(screen.getByLabelText(/Ngày sinh/), '13031985')
      await waitFor(() => expect(identifyCalls()).toHaveLength(2))
      expect(identifyCalls()[1].body).toMatchObject({ dateOfBirth: '1985-03-13' })
    })

    it('số CCCD không khớp năm sinh thì báo ngay, không tra; không có CCCD thì không tra', async () => {
      const { user, identifyCalls } = await openManual(cardIdentity)
      await user.type(screen.getByLabelText(/Ngày sinh/), '12031990')
      expect(screen.queryByRole('status')).not.toBeInTheDocument()
      await user.type(screen.getByLabelText(/Số CCCD/), '079085000123')
      expect(await screen.findByText('Số CCCD không khớp với năm sinh.')).toBeInTheDocument()
      expect(identifyCalls()).toHaveLength(0)
    })

    it('đang tìm mà sửa số thì bỏ kết quả của số cũ', async () => {
      const answers: ((response: Response) => void)[] = []
      const { user, identifyCalls } = await openManual(() => new Promise<Response>((resolve) => answers.push(resolve)))
      await user.type(screen.getByLabelText(/Số CCCD/), '079085000123')
      await user.type(screen.getByLabelText(/Ngày sinh/), '12031985')
      expect(await screen.findByText('Đang tìm hồ sơ của ông/bà…')).toBeInTheDocument()
      expect(screen.getByRole('button', { name: 'Đang tìm hồ sơ…' })).toBeDisabled()

      await user.clear(screen.getByLabelText(/Số CCCD/))
      await waitFor(() => expect(identifyCalls()[0].signal?.aborted).toBe(true))
      await act(async () => answers[0](new Response(JSON.stringify({ ...cardIdentity, foundRecord: true }), { headers: { 'Content-Type': 'application/json' } })))
      expect(screen.getByRole('heading', { name: 'Nhập thông tin của ông/bà' })).toBeInTheDocument()
      expect(screen.getByRole('button', { name: 'Tiếp tục' })).toBeEnabled()
    })

    it.each([
      [() => problem(422, 'Chưa kết nối.', { code: 'kiosk.source_unavailable' }), /Máy chưa tra được hồ sơ ở bệnh viện/],
      [() => problem(500, 'Lỗi.'), /Máy chưa tra được hồ sơ ở bệnh viện/],
      [() => problem(422, 'Máy tạm khóa tra cứu 5 phút.', { code: 'kiosk.lookup_locked' }), /tạm khóa.*để trống ô Số CCCD/],
    ])('HIS lỗi hoặc máy đang khóa tra cứu: nói cách làm tiếp', async (answer, text) => {
      const { user } = await openManual(answer)
      await user.type(screen.getByLabelText(/Số CCCD/), '079085000123')
      await user.type(screen.getByLabelText(/Ngày sinh/), '12031985')
      expect(await screen.findByText(text)).toBeInTheDocument()
      expect(screen.getByRole('button', { name: 'Tiếp tục' })).toBeEnabled()
    })
  })

  it('60 giây không ai chạm thì xóa thông tin và về trang đầu', async () => {
    vi.useFakeTimers({ shouldAdvanceTime: true })
    const user = userEvent.setup({ advanceTimers: vi.advanceTimersByTime })
    mockApi({ ...baseRoutes(kioskAccount()), 'GET /api/v1/kiosk/config': config })
    renderApp('/kiosk')

    await user.click(await screen.findByRole('button', { name: /Nhập thông tin/ }))
    expect(screen.getByRole('heading', { name: 'Nhập thông tin của ông/bà' })).toBeInTheDocument()

    act(() => {
      vi.advanceTimersByTime(52_000)
    })
    expect(await screen.findByText(/tự về trang đầu sau/)).toBeInTheDocument()
    act(() => {
      vi.advanceTimersByTime(9_000)
    })
    await waitFor(() => expect(screen.getByRole('heading', { name: /Xin chào/ })).toBeInTheDocument())
  })
})

describe('Kiosk quét CCCD bằng camera', () => {
  const CAMERA_HEADING = 'Đưa mã QR trên thẻ căn cước vào trước camera'
  const SCANNER_HEADING = 'Đưa mã QR trên thẻ căn cước vào máy quét'
  let removeCamera: (() => void) | undefined

  afterEach(() => {
    removeCamera?.()
    removeCamera = undefined
    localStorage.clear()
  })

  const openScan = async (identify: object | (() => Response) = cardIdentity, user = userEvent.setup()) => {
    const api = mockApi({ ...baseRoutes(kioskAccount()), 'GET /api/v1/kiosk/config': config, 'POST /api/v1/kiosk/identify': identify })
    renderApp('/kiosk')
    await user.click(await screen.findByRole('button', { name: /Quét CCCD/ }))
    return { user, identifyCalls: () => api.calls.filter((c) => c.path === '/api/v1/kiosk/identify') }
  }

  it('kiosk có camera: hiện khung hình camera, đọc mã trên thẻ → lấy thông tin, sang bước xác nhận, tắt camera', async () => {
    removeCamera = installFakeMediaDevices()
    const { identifyCalls } = await openScan()

    expect(await screen.findByRole('heading', { name: CAMERA_HEADING })).toBeInTheDocument()
    await waitFor(() => expect(fakeCameras).toHaveLength(1))
    const [camera] = fakeCameras
    expect(camera.constraints).toMatchObject({ video: { facingMode: 'user' } })
    expect(screen.getByRole('status')).toHaveTextContent('Đang mở camera…')
    expect(screen.getByText(/không lưu và không gửi đi/)).toBeInTheDocument()

    await act(async () => camera.start())
    expect(screen.getByRole('status')).toHaveTextContent('Đang chờ quét thẻ…')
    // Camera hướng về người bệnh, hình lật như soi gương.
    expect(camera.video).toHaveStyle({ transform: 'scaleX(-1)' })

    // Mã QR không phải của CCCD: nhắc đưa lại, camera vẫn đọc tiếp.
    act(() => camera.read('https://vi-du.test/khong-phai-cccd'))
    expect(screen.getByRole('alert')).toHaveTextContent('Chưa đọc được mã QR trên thẻ căn cước')

    act(() => {
      camera.read(QR)
      camera.read(QR)
    })
    expect(await screen.findByRole('heading', { name: 'Đây có phải thông tin của ông/bà?' })).toBeInTheDocument()
    expect(identifyCalls()).toHaveLength(1)
    expect(identifyCalls()[0].body).toMatchObject({ method: 'CitizenIdCard', dateOfBirth: '1985-03-12', citizenId: '079085000123' })
    // Camera tắt khi React dọn khung hình cũ, việc này chạy sau khi màn hình mới hiện.
    await waitFor(() => expect(camera.stop).toHaveBeenCalled())
  })

  it('quét lâu chưa được: hiện nút chụp ảnh mã QR, đếm ngược rồi chụp ngay trên kiosk; đọc được thì lấy thông tin', async () => {
    vi.useFakeTimers({ shouldAdvanceTime: true })
    removeCamera = installFakeMediaDevices()
    photoText.mockReset().mockResolvedValueOnce(null).mockResolvedValueOnce(QR)
    const user = userEvent.setup({ advanceTimers: vi.advanceTimersByTime })
    const api = mockApi({
      ...baseRoutes(kioskAccount()),
      'GET /api/v1/kiosk/config': { ...config, photoAfterSeconds: 5 },
      'POST /api/v1/kiosk/identify': cardIdentity,
    })
    renderApp('/kiosk')
    await user.click(await screen.findByRole('button', { name: /Quét CCCD/ }))
    await waitFor(() => expect(fakeCameras).toHaveLength(1))
    await act(async () => fakeCameras[0].start())

    // Người quét bình thường không thấy nút; quét lâu chưa được mới hiện.
    expect(screen.queryByRole('button', { name: /chụp ảnh mã QR/ })).not.toBeInTheDocument()
    act(() => {
      vi.advanceTimersByTime(4_000)
    })
    // Quản trị đặt 5 giây (cấu hình kiosk): 4 giây chưa hiện.
    expect(screen.queryByRole('button', { name: /chụp ảnh mã QR/ })).not.toBeInTheDocument()
    act(() => {
      vi.advanceTimersByTime(1_000)
    })
    await user.click(await screen.findByRole('button', { name: /chụp ảnh mã QR/ }))
    expect(screen.getByText('Giữ yên thẻ trước camera')).toBeInTheDocument()
    act(() => {
      vi.advanceTimersByTime(3_000)
    })

    // Ảnh không có mã đọc được: hướng dẫn chụp lại.
    expect(await screen.findByRole('alert')).toHaveTextContent('Chưa đọc được mã QR trong ảnh')
    expect(photoClosed).toHaveBeenCalled()
    await user.click(screen.getByRole('button', { name: /chụp ảnh mã QR/ }))
    act(() => {
      vi.advanceTimersByTime(3_000)
    })

    expect(await screen.findByRole('heading', { name: 'Đây có phải thông tin của ông/bà?' })).toBeInTheDocument()
    expect(api.calls.filter((c) => c.path === '/api/v1/kiosk/identify')).toHaveLength(1)
    vi.useRealTimers()
  })

  it('thẻ còn trong khung hình thì không gửi lại; đưa thẻ ra rồi đưa lại mới thử lại (tránh tự tính nhiều lần sai)', async () => {
    removeCamera = installFakeMediaDevices()
    const now = vi.spyOn(Date, 'now')
    const start = Date.now()
    const { identifyCalls } = await openScan(() =>
      problem(422, 'Hồ sơ cần nhân viên kiểm tra. Mời ông/bà đến quầy tiếp đón.', { code: 'kiosk.needs_staff' }),
    )
    await waitFor(() => expect(fakeCameras).toHaveLength(1))
    const [camera] = fakeCameras
    await act(async () => camera.start())

    now.mockReturnValue(start)
    act(() => camera.read(QR))
    expect(await screen.findByRole('alert')).toHaveTextContent('Hồ sơ cần nhân viên kiểm tra')

    // Thẻ vẫn trong khung hình: camera đọc lại liên tục nhưng không gửi lại.
    for (const elapsed of [500, 1000, 1500, 2000, 2500]) {
      now.mockReturnValue(start + elapsed)
      act(() => camera.read(QR))
    }
    expect(identifyCalls()).toHaveLength(1)

    // Thẻ rời khung hình hơn 2 giây rồi đưa lại: thử lại.
    now.mockReturnValue(start + 5000)
    act(() => camera.read(QR))
    await waitFor(() => expect(identifyCalls()).toHaveLength(2))
  })

  it('máy quét 2D vẫn dùng được khi camera đang bật', async () => {
    removeCamera = installFakeMediaDevices()
    const { user } = await openScan()
    await waitFor(() => expect(fakeCameras).toHaveLength(1))
    await act(async () => fakeCameras[0].start())

    await user.type(screen.getByLabelText('Mã QR trên CCCD (máy quét tự nhập)'), `${QR}{Enter}`)

    expect(await screen.findByRole('heading', { name: 'Đây có phải thông tin của ông/bà?' })).toBeInTheDocument()
    await waitFor(() => expect(fakeCameras[0].stop).toHaveBeenCalled())
  })

  it.each([
    ['sửa lại họ tên và địa chỉ', false, 'Số 1 Đường Thử Nghiệm, Phường Mẫu'],
    ['địa chỉ không sửa được thì không gửi', true, null],
  ])('máy quét gõ chữ có dấu thành ký tự lạ (Windows-1252): %s', async (_, dropUnassigned, permanentAddress) => {
    removeCamera = installFakeMediaDevices(['audioinput'])
    const { user, identifyCalls } = await openScan()
    // Máy quét chưa cài đọc tiếng Việt gõ từng byte UTF-8 thành một ký tự Windows-1252; có máy bỏ mất byte chưa gán ký tự.
    const decoder = new TextDecoder('windows-1252')
    const typed = [...new TextEncoder().encode(QR)]
      .map((byte) => decoder.decode(Uint8Array.of(byte)))
      .filter((char) => !dropUnassigned || !/[\u0080-\u009f]/.test(char))
      .join('')
    expect(typed).toContain('Nguyá»…n')

    await user.type(screen.getByLabelText('Mã QR trên CCCD (máy quét tự nhập)'), `${typed}{Enter}`)

    expect(await screen.findByRole('heading', { name: 'Đây có phải thông tin của ông/bà?' })).toBeInTheDocument()
    expect(identifyCalls()[0].body).toMatchObject({
      citizenId: '079085000123',
      card: { fullName: 'Nguyễn Văn Kiosk', permanentAddress },
    })
  })

  it.each([
    ['bệnh viện đã có hồ sơ: dùng họ tên trong hồ sơ, không gửi địa chỉ hỏng', true],
    ['chưa có hồ sơ: không lập hồ sơ bằng họ tên hỏng, mời nhập thông tin', false],
  ])('máy quét bỏ hẳn chữ có dấu: %s', async (_, foundRecord) => {
    removeCamera = installFakeMediaDevices(['audioinput'])
    const { user, identifyCalls } = await openScan({ ...cardIdentity, foundRecord })
    // Máy quét không gõ được ký tự ngoài bảng chữ ASCII: "Nguyễn" thành "Nguyn", "Đường" thành "ng".
    const typed = QR.replace(/[^\u0020-\u007e]/g, '')

    await user.type(screen.getByLabelText('Mã QR trên CCCD (máy quét tự nhập)'), `${typed}{Enter}`)

    await waitFor(() => expect(identifyCalls()).toHaveLength(1))
    expect(identifyCalls()[0].body).toMatchObject({ citizenId: '079085000123', card: { permanentAddress: null } })
    if (foundRecord) {
      expect(await screen.findByRole('heading', { name: 'Đây có phải thông tin của ông/bà?' })).toBeInTheDocument()
    } else {
      expect(await screen.findByRole('alert')).toHaveTextContent('Máy chưa đọc đúng họ tên có dấu trên thẻ')
      expect(screen.queryByRole('heading', { name: 'Đây có phải thông tin của ông/bà?' })).not.toBeInTheDocument()
    }
  })

  it('kiosk không có camera: chỉ dùng máy quét như trước, không bật camera', async () => {
    removeCamera = installFakeMediaDevices(['audioinput'])
    await openScan()

    expect(await screen.findByRole('heading', { name: SCANNER_HEADING })).toBeInTheDocument()
    expect(screen.getByRole('status')).toHaveTextContent('Đang chờ quét thẻ…')
    expect(screen.queryByText(/Camera của kiosk chưa dùng được/)).not.toBeInTheDocument()
    expect(fakeCameras).toHaveLength(0)
  })

  it('trình duyệt của kiosk chặn camera (chủ ý chỉ dùng máy quét dù máy có webcam): màn hình máy quét, không bật camera, không báo lỗi', async () => {
    removeCamera = installFakeMediaDevices(['videoinput'], 'denied')
    await openScan()

    expect(await screen.findByRole('heading', { name: SCANNER_HEADING })).toBeInTheDocument()
    expect(screen.getByRole('status')).toHaveTextContent('Đang chờ quét thẻ…')
    expect(screen.queryByText(/Camera của kiosk chưa dùng được/)).not.toBeInTheDocument()
    expect(fakeCameras).toHaveLength(0)
  })

  it('camera không mở được: về màn hình máy quét, ghi lý do để bộ phận CNTT xử lý; máy quét vẫn dùng được', async () => {
    removeCamera = installFakeMediaDevices()
    const { user } = await openScan()
    await waitFor(() => expect(fakeCameras).toHaveLength(1))

    await act(async () => fakeCameras[0].fail('NotAllowedError'))

    expect(screen.getByRole('heading', { name: SCANNER_HEADING })).toBeInTheDocument()
    expect(screen.getByText(/Camera của kiosk chưa dùng được \(trình duyệt chưa cho phép dùng camera\)/)).toBeInTheDocument()
    await user.type(screen.getByLabelText('Mã QR trên CCCD (máy quét tự nhập)'), `${QR}{Enter}`)
    expect(await screen.findByRole('heading', { name: 'Đây có phải thông tin của ông/bà?' })).toBeInTheDocument()
  })

  it('trang không chạy HTTPS: không có camera, dùng máy quét như trước', async () => {
    await openScan()

    expect(screen.getByRole('heading', { name: SCANNER_HEADING })).toBeInTheDocument()
    expect(screen.getByRole('status')).toHaveTextContent('Đang chờ quét thẻ…')
    expect(fakeCameras).toHaveLength(0)
  })

  // Quyết định 123: kiosk là máy tính bảng thì nhân viên chọn được camera sau trong hộp dành cho nhân viên (giữ logo 3 giây);
  // kiosk nhớ lựa chọn cho các lượt sau, người bệnh không đổi được camera.
  const TABLET: FakeDevice[] = [
    { deviceId: 'cam-truoc', label: 'Front Camera', facingMode: 'user' },
    { deviceId: 'cam-sau', label: 'Back Camera', facingMode: 'environment' },
  ]

  /** Một ngón chạm màn hình, không còn ngón nào khác (con trỏ chính). */
  const oneFinger = { pointerId: 1, pointerType: 'touch', isPrimary: true }
  /** Nhân viên giữ logo 3 giây: mở hộp dành cho nhân viên. */
  const holdLogo = async () => {
    const logo = screen.getByRole('button', { name: /Biểu tượng bệnh viện/ })
    fireEvent.pointerDown(logo, oneFinger)
    act(() => {
      vi.advanceTimersByTime(3000)
    })
    fireEvent.pointerUp(logo, oneFinger)
    return screen.findByRole('dialog', { name: 'Dành cho nhân viên' })
  }

  it('kiosk là máy tính bảng: mở camera trước, người bệnh không có nút đổi camera; nhân viên chọn Camera sau thì dùng ngay camera sau, vẫn đọc mã, các lượt sau vẫn camera sau', async () => {
    vi.useFakeTimers({ shouldAdvanceTime: true })
    removeCamera = installFakeMediaDevices(TABLET)
    const { user, identifyCalls } = await openScan(cardIdentity, userEvent.setup({ advanceTimers: vi.advanceTimersByTime }))
    await waitFor(() => expect(fakeCameras).toHaveLength(1))
    const [front] = fakeCameras
    expect(front.constraints).toMatchObject({ video: { facingMode: 'user' } })
    await act(async () => front.start('user'))
    expect(front.video).toHaveStyle({ transform: 'scaleX(-1)' })
    // Lần đầu: dò có camera hay không; lần hai: danh sách camera sau khi camera bật.
    await waitFor(() => expect(navigator.mediaDevices.enumerateDevices).toHaveBeenCalledTimes(2))
    await act(async () => undefined)
    expect(screen.queryByRole('button', { name: /Đổi sang camera|Đổi camera/ })).not.toBeInTheDocument()

    // Giữ logo chưa đủ 3 giây: không mở hộp.
    const logo = screen.getByRole('button', { name: /Biểu tượng bệnh viện/ })
    fireEvent.pointerDown(logo, oneFinger)
    act(() => {
      vi.advanceTimersByTime(2000)
    })
    fireEvent.pointerUp(logo, oneFinger)
    act(() => {
      vi.advanceTimersByTime(2000)
    })
    expect(screen.queryByRole('dialog')).not.toBeInTheDocument()

    const dialog = await holdLogo()
    expect(await within(dialog).findByRole('radiogroup', { name: 'Camera quét thẻ căn cước' })).toBeInTheDocument()
    expect(within(dialog).getByRole('radio', { name: 'Camera trước' })).toBeChecked()
    expect(within(dialog).getByRole('radio', { name: 'Camera sau' })).not.toBeChecked()

    // Nút chọn kiểu nút bấm: ô radio thật bị ẩn, nhân viên chạm vào nhãn.
    await user.click(within(dialog).getByText('Camera sau'))

    expect(within(dialog).getByRole('radio', { name: 'Camera sau' })).toBeChecked()
    expect(savedCamera('kiosk')).toBe('cam-sau')
    expect(savedCamera('staff')).toBeNull()
    // Màn hình quét mở lại với camera sau.
    await waitFor(() => expect(front.stop).toHaveBeenCalled())
    await waitFor(() => expect(fakeCameras).toHaveLength(2))
    const rear = fakeCameras[1]
    expect(rear.constraints).toEqual({ video: { deviceId: { exact: 'cam-sau' }, width: { ideal: 1920 }, height: { ideal: 1080 } } })

    await user.click(within(dialog).getByText('Đóng'))
    expect(screen.queryByRole('dialog')).not.toBeInTheDocument()
    await act(async () => rear.start())
    expect(rear.video.style.transform).toBe('')
    expect(screen.getByRole('status')).toHaveTextContent('Đang chờ quét thẻ…')
    expect(screen.queryByRole('button', { name: /Đổi sang camera|Đổi camera/ })).not.toBeInTheDocument()

    act(() => rear.read(QR))
    expect(await screen.findByRole('heading', { name: 'Đây có phải thông tin của ông/bà?' })).toBeInTheDocument()
    expect(identifyCalls()).toHaveLength(1)
    await waitFor(() => expect(rear.stop).toHaveBeenCalled())

    // Người bệnh sau: kiosk mở thẳng camera sau đã chọn.
    await user.click(screen.getByRole('button', { name: 'Làm lại từ đầu' }))
    await user.click(await screen.findByRole('button', { name: /Quét CCCD/ }))
    await waitFor(() => expect(fakeCameras).toHaveLength(3))
    expect(fakeCameras[2].constraints).toMatchObject({ video: { deviceId: { exact: 'cam-sau' } } })
    await act(async () => fakeCameras[2].start())

    // Nhân viên chọn lại Camera trước.
    const again = await holdLogo()
    expect(await within(again).findByRole('radio', { name: 'Camera sau' })).toBeChecked()
    await user.click(within(again).getByText('Camera trước'))
    expect(savedCamera('kiosk')).toBe('cam-truoc')
    await waitFor(() => expect(fakeCameras).toHaveLength(4))
    expect(fakeCameras[3].constraints).toMatchObject({ video: { deviceId: { exact: 'cam-truoc' } } })
  })

  it('Chrome trên Android liệt kê camera sau chính sau cùng: hộp nhân viên chỉ có camera trước chính và camera sau chính', async () => {
    vi.useFakeTimers({ shouldAdvanceTime: true })
    removeCamera = installFakeMediaDevices([
      { deviceId: 'a1', label: 'camera2 1, facing front', facingMode: 'user' },
      { deviceId: 'a3', label: 'camera2 3, facing front', facingMode: 'user' },
      { deviceId: 'a2', label: 'camera2 2, facing back', facingMode: 'environment' },
      { deviceId: 'a0', label: 'camera2 0, facing back', facingMode: 'environment' },
    ])
    mockApi({ ...baseRoutes(kioskAccount()), 'GET /api/v1/kiosk/config': config })
    renderApp('/kiosk')
    const user = userEvent.setup({ advanceTimers: vi.advanceTimersByTime })
    await screen.findByRole('button', { name: /Quét CCCD/ })

    const dialog = await holdLogo()
    await within(dialog).findByRole('radio', { name: 'Camera sau' })
    const cameras = within(dialog).getByRole('radiogroup', { name: 'Camera quét thẻ căn cước' })
    expect(within(cameras).getAllByRole('radio').map((radio) => radio.closest('label')?.textContent)).toEqual([
      'Camera trước',
      'Camera sau',
    ])
    await user.click(within(dialog).getByText('Camera sau'))
    expect(savedCamera('kiosk')).toBe('a0')
  })

  it('nhân viên mở hộp trước khi trình duyệt cho phép dùng camera: nhắc mở Quét CCCD trước; vẫn đăng xuất được', async () => {
    vi.useFakeTimers({ shouldAdvanceTime: true })
    removeCamera = installFakeMediaDevices(['videoinput', 'videoinput'])
    const { calls } = mockApi({ ...baseRoutes(kioskAccount()), 'GET /api/v1/kiosk/config': config })
    renderApp('/kiosk')
    const user = userEvent.setup({ advanceTimers: vi.advanceTimersByTime })
    await screen.findByRole('button', { name: /Quét CCCD/ })

    const dialog = await holdLogo()
    expect(await within(dialog).findByText(/trình duyệt chưa cho biết máy có những camera nào/)).toBeInTheDocument()
    expect(within(dialog).queryByRole('radio', { name: /Camera/ })).not.toBeInTheDocument()

    await user.click(within(dialog).getByRole('button', { name: 'Đăng xuất máy kiosk' }))
    expect(await screen.findByRole('button', { name: 'Đăng nhập' })).toBeInTheDocument()
    expect(calls.some((c) => c.method === 'POST' && c.path === '/api/v1/auth/logout')).toBe(true)
  })

  it('kiosk chỉ có một camera (màn hình 32 inch có webcam) hoặc chặn camera: hộp nhân viên không có phần chọn camera', async () => {
    vi.useFakeTimers({ shouldAdvanceTime: true })
    removeCamera = installFakeMediaDevices([
      { deviceId: 'webcam', label: 'USB Camera' },
      { deviceId: 'ir', label: 'Integrated IR Camera' },
    ])
    mockApi({ ...baseRoutes(kioskAccount()), 'GET /api/v1/kiosk/config': config })
    const view = renderApp('/kiosk')
    const user = userEvent.setup({ advanceTimers: vi.advanceTimersByTime })
    await screen.findByRole('button', { name: /Quét CCCD/ })

    let dialog = await holdLogo()
    await waitFor(() => expect(navigator.mediaDevices.enumerateDevices).toHaveBeenCalledTimes(2))
    await act(async () => undefined)
    expect(within(dialog).queryByRole('radio', { name: /Camera/ })).not.toBeInTheDocument()
    expect(within(dialog).queryByText(/Camera quét thẻ|chưa cho biết/)).not.toBeInTheDocument()
    expect(within(dialog).getByText(/cần đăng nhập lại tài khoản kiosk/)).toBeInTheDocument()
    await user.click(within(dialog).getByText('Đóng'))
    expect(screen.queryByRole('dialog')).not.toBeInTheDocument()
    view.unmount()
    removeCamera()

    // Trình duyệt của kiosk chặn camera (chủ ý chỉ dùng máy quét): không có gì để chọn.
    removeCamera = installFakeMediaDevices(TABLET, 'denied')
    renderApp('/kiosk')
    await screen.findByRole('button', { name: /Quét CCCD/ })
    dialog = await holdLogo()
    await waitFor(() => expect(navigator.permissions.query).toHaveBeenCalled())
    await act(async () => undefined)
    expect(within(dialog).queryByRole('radio', { name: /Camera/ })).not.toBeInTheDocument()
    expect(within(dialog).queryByText(/Camera quét thẻ|chưa cho biết/)).not.toBeInTheDocument()
  })

  it('camera nhân viên đã chọn đang bị ứng dụng khác dùng: lượt này mở camera trước, không báo lỗi, vẫn nhớ lựa chọn', async () => {
    saveCamera('kiosk', 'cam-sau')
    removeCamera = installFakeMediaDevices(TABLET)
    await openScan()
    await waitFor(() => expect(fakeCameras).toHaveLength(1))
    expect(fakeCameras[0].constraints).toMatchObject({ video: { deviceId: { exact: 'cam-sau' } } })

    await act(async () => fakeCameras[0].fail('NotReadableError'))

    await waitFor(() => expect(fakeCameras).toHaveLength(2))
    expect(fakeCameras[1].constraints).toMatchObject({ video: { facingMode: 'user' } })
    expect(fakeCameras[1].constraints.video).not.toHaveProperty('deviceId')
    await act(async () => fakeCameras[1].start('user'))
    expect(screen.getByRole('status')).toHaveTextContent('Đang chờ quét thẻ…')
    expect(screen.queryByText(/Camera của kiosk chưa dùng được|Không mở được/)).not.toBeInTheDocument()
    expect(savedCamera('kiosk')).toBe('cam-sau')
  })

  /** Màn hình quét của máy tính bảng, camera trước đã bật. */
  const openTabletScan = async () => {
    vi.useFakeTimers({ shouldAdvanceTime: true })
    removeCamera = installFakeMediaDevices(TABLET)
    const scan = await openScan(cardIdentity, userEvent.setup({ advanceTimers: vi.advanceTimersByTime }))
    await waitFor(() => expect(fakeCameras).toHaveLength(1))
    await act(async () => fakeCameras[0].start('user'))
    return scan
  }
  const READER = 'Mã QR trên CCCD (máy quét tự nhập)'

  it('hộp nhân viên mở trên màn hình quét: ô nhận mã của máy quét không giành con trỏ, chọn camera được bằng bàn phím', async () => {
    const { user } = await openTabletScan()
    expect(screen.getByLabelText(READER)).toHaveFocus()

    const dialog = await holdLogo()
    const front = await within(dialog).findByRole('radio', { name: 'Camera trước' })
    // Trình duyệt thật đưa con trỏ vào hộp đang mở (jsdom không làm): con trỏ phải ở lại trong hộp.
    act(() => front.focus())
    act(() => {
      vi.advanceTimersByTime(50)
    })
    expect(front).toHaveFocus()

    await user.keyboard('{ArrowRight}')
    expect(savedCamera('kiosk')).toBe('cam-sau')
    await waitFor(() => expect(fakeCameras).toHaveLength(2))
    act(() => {
      vi.advanceTimersByTime(50)
    })
    expect(within(dialog).getByRole('radio', { name: 'Camera sau' })).toHaveFocus()
  })

  it('đóng hộp nhân viên: ô nhận mã lấy lại con trỏ, máy quét đọc thẻ ngay không cần chạm màn hình', async () => {
    const { user, identifyCalls } = await openTabletScan()
    const dialog = await holdLogo()
    await user.click(await within(dialog).findByText('Camera sau'))
    await waitFor(() => expect(fakeCameras).toHaveLength(2))
    // Trình duyệt thật giữ con trỏ trong hộp đang mở (jsdom không làm): đưa con trỏ vào hộp như trình duyệt.
    act(() => within(dialog).getByRole('radio', { name: 'Camera sau' }).focus())
    act(() => {
      vi.advanceTimersByTime(50)
    })

    await user.click(within(dialog).getByText('Đóng'))
    expect(screen.queryByRole('dialog')).not.toBeInTheDocument()
    await act(async () => fakeCameras[1].start())
    act(() => {
      vi.advanceTimersByTime(50)
    })

    expect(screen.getByLabelText(READER)).toHaveFocus()
    await user.keyboard(`${QR}{Enter}`)
    await waitFor(() => expect(identifyCalls()).toHaveLength(1))
  })

  it('hộp nhân viên bị bỏ quên tự đóng sau 60 giây không chạm, kể cả ở trang đầu: người bệnh sau không thấy hộp', async () => {
    const { user } = await openTabletScan()

    // Trên màn hình quét: chọn camera rồi bỏ đi, không bấm Đóng.
    let dialog = await holdLogo()
    await user.click(await within(dialog).findByText('Camera sau'))
    act(() => {
      vi.advanceTimersByTime(61_000)
    })
    expect(await screen.findByRole('heading', { name: /Xin chào/ })).toBeInTheDocument()
    expect(screen.queryByRole('dialog')).not.toBeInTheDocument()
    expect(savedCamera('kiosk')).toBe('cam-sau')

    // Ở trang đầu (trang đầu không tự đếm giờ khi không có hộp): mở hộp rồi bỏ đi cũng tự đóng.
    dialog = await holdLogo()
    expect(await within(dialog).findByRole('radio', { name: 'Camera sau' })).toBeChecked()
    act(() => {
      vi.advanceTimersByTime(30_000)
    })
    expect(screen.getByRole('dialog', { name: 'Dành cho nhân viên' })).toBeInTheDocument()
    act(() => {
      vi.advanceTimersByTime(31_000)
    })
    await waitFor(() => expect(screen.queryByRole('dialog')).not.toBeInTheDocument())
    expect(screen.getByRole('heading', { name: /Xin chào/ })).toBeInTheDocument()
  })

  it('nhấc ngón sau khi giữ logo: cú bấm và menu chuột phải rơi vào lớp phủ không đóng hộp, kiosk không có menu chuột phải của trình duyệt', async () => {
    vi.useFakeTimers({ shouldAdvanceTime: true })
    const user = userEvent.setup({ advanceTimers: vi.advanceTimersByTime })
    mockApi({ ...baseRoutes(kioskAccount()), 'GET /api/v1/kiosk/config': config })
    renderApp('/kiosk')
    const logo = await screen.findByRole('button', { name: /Biểu tượng bệnh viện/ })
    const finger = { pointerId: 1, pointerType: 'touch', isPrimary: true }
    fireEvent.pointerDown(logo, finger)
    act(() => {
      vi.advanceTimersByTime(3000)
    })
    const dialog = await screen.findByRole('dialog', { name: 'Dành cho nhân viên' })
    fireEvent.pointerUp(logo, finger)

    // iPad bấm thay, Windows cảm ứng mở menu chuột phải ngay chỗ ngón nhấc: lúc đó chỗ đó là lớp phủ của hộp vừa hiện ra.
    const wrap = document.querySelector('.ant-modal-wrap')!
    expect(fireEvent.contextMenu(wrap)).toBe(false)
    fireEvent.mouseDown(wrap)
    fireEvent.mouseUp(wrap)
    fireEvent.click(wrap)
    expect(screen.getByRole('dialog', { name: 'Dành cho nhân viên' })).toBe(dialog)
    expect(fireEvent.contextMenu(screen.getByRole('heading', { name: /Xin chào/ }))).toBe(false)

    // Đóng hộp bằng nút Đóng như trước.
    await user.click(within(dialog).getByText('Đóng'))
    await waitFor(() => expect(screen.queryByRole('dialog')).not.toBeInTheDocument())
  })

  it('camera đã chọn của kiosk không còn trên máy: mở camera trước như mặc định, quên lựa chọn, không báo lỗi', async () => {
    saveCamera('kiosk', 'cam-da-thao')
    removeCamera = installFakeMediaDevices(TABLET)
    await openScan()
    await waitFor(() => expect(fakeCameras).toHaveLength(1))
    expect(fakeCameras[0].constraints).toMatchObject({ video: { deviceId: { exact: 'cam-da-thao' } } })

    await act(async () => fakeCameras[0].fail('OverconstrainedError'))

    await waitFor(() => expect(fakeCameras).toHaveLength(2))
    expect(fakeCameras[1].constraints).toMatchObject({ video: { facingMode: 'user' } })
    expect(fakeCameras[1].constraints.video).not.toHaveProperty('deviceId')
    expect(screen.getByRole('heading', { name: CAMERA_HEADING })).toBeInTheDocument()
    expect(screen.queryByText(/Camera của kiosk chưa dùng được/)).not.toBeInTheDocument()
    expect(savedCamera('kiosk')).toBeNull()
  })
})
