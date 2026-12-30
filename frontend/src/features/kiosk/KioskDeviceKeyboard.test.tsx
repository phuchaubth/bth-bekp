import { act, fireEvent, screen, waitFor, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'
import type { TemplateDefinition } from '../../api/consentTemplates'
import type { KioskConfig, KioskIdentity, KioskSubmitRequest } from '../../api/kiosk'
import { Permissions } from '../../auth/permissions'
import { baseRoutes, session } from '../../test/fixtures'
import { mockApi, problem, type ApiCall } from '../../test/mockApi'
import { renderApp } from '../../test/renderApp'
import { saveKeyboard } from './kioskKeyboard'

// Quyết định 128: kiosk là điện thoại, máy tính bảng thì người bệnh gõ bằng bàn phím của máy. Dữ liệu giả lập, không phải người thật.
const ANDROID_TABLET = 'Mozilla/5.0 (Linux; Android 10; K) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/141.0.0.0 Safari/537.36'

const questions: TemplateDefinition = {
  title: 'Phiếu thử bàn phím của máy',
  signatures: { decision: 'none' },
  sections: [
    {
      blocks: [
        {
          type: 'text',
          key: 'insuranceNumber',
          label: 'Số thẻ BHYT',
          required: true,
          pattern: '^[A-Z]{2}[0-9]{13}$',
          patternMessage: 'Số thẻ BHYT gồm 2 chữ cái và 13 chữ số.',
        },
        { type: 'text', key: 'temperature', label: 'Nhiệt độ (°C)', required: true, pattern: '^[0-9]{2}(,[0-9])?$' },
        { type: 'text', key: 'bloodPressure', label: 'Huyết áp (mmHg)', required: true, pattern: '^[0-9]{2,3}/[0-9]{2,3}$' },
        { type: 'date', key: 'lastVisit', label: 'Ngày khám gần nhất', required: true },
        { type: 'text', key: 'contactName', label: 'Họ tên người nhà', required: true },
      ],
    },
  ],
}

const config: KioskConfig = {
  departmentName: 'Khoa Khám bệnh',
  ready: true,
  templates: [{ id: 't-thu', code: 'THU-BANPHIM', name: 'Phiếu thử bàn phím của máy', definition: questions }],
  statement: { label: 'Lời xác nhận của người ký', required: true, suggestions: ['Tôi đã nghe, hiểu và đồng ý'] },
}

const found: KioskIdentity = {
  method: 'LookupCode',
  foundRecord: true,
  fullName: 'Nguyễn Văn Kiosk',
  dateOfBirth: '1985-03-12',
  gender: 'Male',
  citizenIdMasked: '0790******23',
  patientCode: '20240015',
  permanentAddress: 'Số 1 Đường Thử Nghiệm, Phường Mẫu',
  hasAddressOnFile: true,
  hasPhoneNumber: false,
  missingFields: ['phoneNumber'],
  prefilledSources: [],
}

const submitted = {
  patientName: 'Nguyễn Văn Kiosk',
  patientCode: '20240015',
  bundleId: 'b-1',
  forms: [{ id: 'f-1', formNo: 'PDT-2026-000401', templateName: 'Phiếu thử bàn phím của máy', decision: null }],
  signedAtUtc: '2026-12-14T02:00:00Z',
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
  fireEvent.pointerUp(canvas, { clientX: 120, clientY: 80, pointerId: 1, pointerType: 'touch' })
}

/** Ô nhập khi dùng bàn phím của máy: không tự điền, không gợi ý, không tự sửa (máy dùng chung cho nhiều người bệnh). */
function expectPrivate(input: HTMLElement) {
  expect(input).toHaveAttribute('autocomplete', 'off')
  expect(input).toHaveAttribute('autocorrect', 'off')
  expect(input).toHaveAttribute('spellcheck', 'false')
}

const noAppKeyboards = () => {
  expect(screen.queryByRole('group', { name: 'Bàn phím số' })).not.toBeInTheDocument()
  expect(screen.queryByRole('group', { name: /Bàn phím tiếng Việt|Bàn phím nhập mã/ })).not.toBeInTheDocument()
}

beforeEach(() => mockCanvas())

afterEach(() => {
  vi.useRealTimers()
  vi.restoreAllMocks()
  localStorage.clear()
})

/** Chưa có hồ sơ: tìm theo số CCCD không thấy, tự khai thì nhận. */
const noRecord = (call: ApiCall) =>
  (call.body as { method: string }).method === 'LookupCode'
    ? problem(422, 'Không tìm thấy hồ sơ khớp.', { code: 'kiosk.lookup_failed', remainingAttempts: 4 })
    : { ...found, method: 'SelfReported', foundRecord: false, patientCode: null, missingFields: [] }

describe('kiosk trên điện thoại, máy tính bảng dùng bàn phím của máy (quyết định 128)', () => {
  it('máy tính bảng: không có bàn phím của kiosk; ô mã, ngày sinh mở bàn phím số của máy; phím Tiếp sang ô sau, phím Đi lấy thông tin', async () => {
    vi.spyOn(navigator, 'userAgent', 'get').mockReturnValue(ANDROID_TABLET)
    const user = userEvent.setup()
    let answer = () => {}
    const answered = new Promise<void>((resolve) => {
      answer = resolve
    })
    const { calls } = mockApi({
      ...baseRoutes(kioskAccount()),
      'GET /api/v1/kiosk/config': config,
      'POST /api/v1/kiosk/identify': async () => {
        await answered
        return found
      },
    })
    const { container } = renderApp('/kiosk')

    await user.click(await screen.findByRole('button', { name: /Nhập mã y tế hoặc số CCCD/ }))
    expect(container.querySelector('.kiosk')).toHaveClass('device-keyboard')
    noAppKeyboards()

    // Ô mã tự nhận con trỏ (Android mở bàn phím của máy luôn); giữ đúng chữ số đã gõ, không chèn dấu cách nhóm số.
    const code = screen.getByLabelText('Số CCCD (12 chữ số)')
    expect(code).toHaveFocus()
    expect(code).toHaveAttribute('inputmode', 'numeric')
    expect(code).toHaveAttribute('enterkeyhint', 'next')
    expectPrivate(code)
    await user.keyboard('0790 8500-0123')
    expect(code).toHaveValue('079085000123')

    await user.keyboard('{Enter}')
    const dob = screen.getByLabelText(/Ngày sinh/)
    expect(dob).toHaveFocus()
    expect(dob).toHaveAttribute('inputmode', 'numeric')
    expect(dob).toHaveAttribute('enterkeyhint', 'go')
    expect(dob).toHaveAttribute('placeholder', 'ngày/tháng/năm')
    expect(dob).toHaveValue('')

    // Ngày hiện đúng phần đã gõ; phím xóa của máy xóa được từng chữ số.
    await user.keyboard('1203198')
    expect(dob).toHaveValue('12/03/198')
    await user.keyboard('{Backspace}{Backspace}')
    expect(dob).toHaveValue('12/03/1')
    await user.keyboard('{Backspace}')
    expect(dob).toHaveValue('12/03')
    await user.keyboard('1985')
    expect(dob).toHaveValue('12/03/1985')

    await user.keyboard('{Enter}')
    await waitFor(() => expect(calls.some((c) => c.path === '/api/v1/kiosk/identify')).toBe(true))
    expect(calls.find((c) => c.path === '/api/v1/kiosk/identify')!.body).toEqual({
      method: 'LookupCode',
      dateOfBirth: '1985-03-12',
      patientCode: null,
      citizenId: '079085000123',
    })
    // Bàn phím của máy đóng lại để thấy cả màn hình (nút đang lấy thông tin) ngay khi gửi, lúc máy chủ chưa trả lời.
    expect(screen.getByRole('button', { name: 'Đang lấy thông tin…' })).toBeDisabled()
    expect(dob).toBeInTheDocument()
    expect(dob).not.toHaveFocus()
    answer()
    expect(await screen.findByRole('heading', { name: 'Đây có phải thông tin của ông/bà?' })).toBeInTheDocument()
  })

  it('ngày sinh chưa đủ: phím Đi báo lỗi và đóng bàn phím của máy để thấy lỗi; ngày, tháng một chữ số gõ kèm dấu ngăn được thêm số 0', async () => {
    // Máy tính (không phải điện thoại, máy tính bảng) mà nhân viên chọn Bàn phím của máy.
    saveKeyboard('device')
    const user = userEvent.setup()
    const { calls } = mockApi({ ...baseRoutes(kioskAccount()), 'GET /api/v1/kiosk/config': config, 'POST /api/v1/kiosk/identify': found })
    renderApp('/kiosk')

    await user.click(await screen.findByRole('button', { name: /Nhập mã y tế hoặc số CCCD/ }))
    noAppKeyboards()
    // Chạm chọn Mã y tế: con trỏ về ô mã (mở bàn phím của máy).
    await user.click(screen.getByRole('radio', { name: /Mã y tế/ }))
    const code = screen.getByLabelText('Mã y tế')
    expect(code).toHaveFocus()
    await user.keyboard('BN-20240015{Enter}')
    expect(code).toHaveValue('20240015')
    const dob = screen.getByLabelText(/Ngày sinh/)
    await user.keyboard('1203{Enter}')

    expect(screen.getByRole('alert')).toHaveTextContent('Vui lòng nhập đủ ngày, tháng, năm sinh.')
    expect(dob).not.toHaveFocus()
    expect(calls.some((c) => c.path === '/api/v1/kiosk/identify')).toBe(false)

    await user.clear(dob)
    await user.type(dob, '1/3/1985')
    expect(dob).toHaveValue('01/03/1985')
    await user.click(screen.getByRole('button', { name: 'Lấy thông tin' }))
    await waitFor(() => expect(calls.some((c) => c.path === '/api/v1/kiosk/identify')).toBe(true))
    expect(calls.find((c) => c.path === '/api/v1/kiosk/identify')!.body).toMatchObject({
      dateOfBirth: '1985-03-01',
      patientCode: '20240015',
    })
  })

  it('tự khai: họ tên, địa chỉ mở bàn phím chữ, viết hoa chữ đầu khi xong ô; số điện thoại mở bàn phím điện thoại; phím Xong ở ô cuối gửi', async () => {
    vi.spyOn(navigator, 'userAgent', 'get').mockReturnValue(ANDROID_TABLET)
    const user = userEvent.setup()
    const { calls } = mockApi({
      ...baseRoutes(kioskAccount()),
      'GET /api/v1/kiosk/config': config,
      'POST /api/v1/kiosk/identify': noRecord,
    })
    renderApp('/kiosk')

    await user.click(await screen.findByRole('button', { name: /Nhập thông tin/ }))
    noAppKeyboards()
    // Số CCCD, ngày sinh ở đầu (quyết định 192): đủ hai ô thì tự tìm hồ sơ; chưa có thì nhập tiếp.
    const citizenId = screen.getByLabelText(/Số CCCD/)
    expect(citizenId).toHaveFocus()
    await user.keyboard('079085000123{Enter}')
    expect(citizenId).toHaveValue('079085000123')
    const dob = screen.getByLabelText(/Ngày sinh/)
    expect(dob).toHaveFocus()
    await user.keyboard('12031985{Enter}')
    expect(dob).toHaveValue('12/03/1985')
    expect(await screen.findByText(/Chưa tìm thấy hồ sơ khớp số CCCD và ngày sinh này/)).toBeInTheDocument()

    const name = screen.getByLabelText(/Họ và tên/)
    expect(name).toHaveFocus()
    expect(name).toHaveAttribute('inputmode', 'text')
    expect(name).toHaveAttribute('autocapitalize', 'words')
    expect(name).toHaveAttribute('maxlength', '200')
    expectPrivate(name)

    await user.click(screen.getByRole('radio', { name: 'Nam' }))
    await user.click(name)
    // Chữ thường, dấu cách thừa: chuẩn hóa khi rời ô (không sửa lúc đang gõ).
    await user.keyboard('  nguyễn   văn  thử ')
    expect(name).toHaveValue('  nguyễn   văn  thử ')
    await user.keyboard('{Enter}')
    expect(name).toHaveValue('Nguyễn Văn Thử')

    const phone = screen.getByLabelText(/Số điện thoại/)
    expect(phone).toHaveFocus()
    expect(phone).toHaveAttribute('inputmode', 'tel')
    // Bàn phím điện thoại của máy gõ được dấu +: đủ +84 và 10 chữ số (số máy bàn, 13 ký tự).
    await user.keyboard('+84 28 3812 3456{Enter}')
    expect(phone).toHaveValue('+842838123456')

    const address = screen.getByLabelText(/Địa chỉ thường trú/)
    expect(address).toHaveFocus()
    expect(address).toHaveAttribute('enterkeyhint', 'done')
    expect(address).toHaveAttribute('maxlength', '500')
    await user.keyboard('số 1 đường thử nghiệm{Enter}')

    await waitFor(() => expect(calls.filter((c) => c.path === '/api/v1/kiosk/identify')).toHaveLength(2))
    expect(calls.filter((c) => c.path === '/api/v1/kiosk/identify')[1].body).toEqual({
      method: 'SelfReported',
      dateOfBirth: '1985-03-12',
      citizenId: '079085000123',
      selfReport: { fullName: 'Nguyễn Văn Thử', gender: 'Male', phoneNumber: '+842838123456', permanentAddress: 'Số 1 Đường Thử Nghiệm' },
    })
  })

  it('số điện thoại, câu hỏi, lời xác nhận gõ bằng bàn phím của máy: phím Tiếp sang câu sau, mã viết hoa, dấu thập phân theo ô, chuẩn hóa khi xong câu', async () => {
    vi.spyOn(navigator, 'userAgent', 'get').mockReturnValue(ANDROID_TABLET)
    const user = userEvent.setup()
    const { calls } = mockApi({
      ...baseRoutes(kioskAccount()),
      'GET /api/v1/kiosk/config': config,
      'POST /api/v1/kiosk/identify': found,
      'POST /api/v1/kiosk/submit': submitted,
    })
    renderApp('/kiosk')

    await user.click(await screen.findByRole('button', { name: /Nhập mã y tế hoặc số CCCD/ }))
    await user.keyboard('079085000123{Enter}12031985{Enter}')
    expect(await screen.findByRole('heading', { name: 'Đây có phải thông tin của ông/bà?' })).toBeInTheDocument()

    // Hồ sơ chưa có số điện thoại: bàn phím điện thoại của máy, không tự mở; phím Xong chỉ đóng bàn phím, không tự xác nhận.
    noAppKeyboards()
    const phone = screen.getByLabelText(/Số điện thoại để bệnh viện liên hệ/)
    expect(phone).not.toHaveFocus()
    expect(phone).toHaveAttribute('inputmode', 'tel')
    expect(phone).toHaveAttribute('enterkeyhint', 'done')
    await user.click(phone)
    await user.keyboard('0900000555{Enter}')
    expect(phone).not.toHaveFocus()
    expect(screen.getByRole('heading', { name: 'Đây có phải thông tin của ông/bà?' })).toBeInTheDocument()
    await user.click(screen.getByRole('button', { name: 'Đúng, tiếp tục' }))

    // Ô mã (số thẻ BHYT): bàn phím chữ in hoa; viết hoa khi xong câu.
    expect(await screen.findByRole('heading', { name: 'Số thẻ BHYT' })).toBeInTheDocument()
    noAppKeyboards()
    const card = screen.getByRole('textbox', { name: 'Số thẻ BHYT' })
    expect(card).toHaveFocus()
    expect(card).toHaveClass('code')
    expect(card).toHaveAttribute('inputmode', 'text')
    expect(card).toHaveAttribute('autocapitalize', 'characters')
    expect(card).toHaveAttribute('enterkeyhint', 'next')
    await user.keyboard('dn4790123456789')
    expect(card).toHaveValue('dn4790123456789')
    await user.keyboard('{Enter}')

    // Số thập phân: bàn phím số thập phân; máy có dấu "." thì đổi thành dấu "," ô nhận.
    expect(await screen.findByRole('heading', { name: 'Nhiệt độ (°C)' })).toBeInTheDocument()
    const temperature = screen.getByRole('textbox', { name: 'Nhiệt độ (°C)' })
    expect(temperature).toHaveFocus()
    expect(temperature).toHaveAttribute('inputmode', 'decimal')
    await user.keyboard('37.5{Enter}')

    // Ô có "/" (huyết áp): bàn phím chữ của máy như màn hình nhân viên (bàn phím số của máy không có "/").
    expect(await screen.findByRole('heading', { name: 'Huyết áp (mmHg)' })).toBeInTheDocument()
    const pressure = screen.getByRole('textbox', { name: 'Huyết áp (mmHg)' })
    expect(pressure).not.toHaveAttribute('inputmode')
    await user.keyboard('120/80{Enter}')

    // Câu ngày: ô gõ được (không chỉ đọc), bàn phím số của máy, hiện đúng phần đã gõ.
    expect(await screen.findByRole('heading', { name: 'Ngày khám gần nhất' })).toBeInTheDocument()
    const visit = screen.getByRole('textbox', { name: 'Ngày khám gần nhất' })
    expect(visit).toHaveFocus()
    expect(visit).not.toHaveAttribute('readonly')
    expect(visit).toHaveAttribute('inputmode', 'numeric')
    await user.keyboard('0102202{Backspace}24')
    expect(visit).toHaveValue('01/02/2024')
    await user.keyboard('{Enter}')

    // Câu bắt buộc còn trống: phím Tiếp báo lỗi, đóng bàn phím của máy để thấy lỗi.
    expect(await screen.findByRole('heading', { name: 'Họ tên người nhà' })).toBeInTheDocument()
    const contact = screen.getByRole('textbox', { name: 'Họ tên người nhà' })
    expect(contact).toHaveAttribute('autocapitalize', 'words')
    await user.keyboard('{Enter}')
    expect(screen.getByRole('alert')).toHaveTextContent('Vui lòng trả lời câu này.')
    expect(contact).not.toHaveFocus()
    await user.click(contact)
    await user.keyboard('trần thị b{Enter}')

    // Lời xác nhận tự nhập: chạm "Tự nhập nội dung khác" thì mở bàn phím của máy; phím Xong đóng bàn phím để ký.
    expect(await screen.findByRole('heading', { name: 'Ký tên cho các phiếu' })).toBeInTheDocument()
    await user.click(screen.getByRole('button', { name: /Tự nhập nội dung khác/ }))
    noAppKeyboards()
    const statement = screen.getByRole('textbox', { name: 'Lời xác nhận tự nhập' })
    expect(statement).toHaveFocus()
    expect(statement).toHaveAttribute('enterkeyhint', 'done')
    await user.keyboard('  tôi   đồng ý {Enter}')
    expect(statement).not.toHaveFocus()
    expect(statement).toHaveValue('tôi đồng ý')
    // Gõ thêm rồi ký, chạm Ký xác nhận ngay mà ô vẫn giữ con trỏ (Safari trên iPhone, iPad): lời gửi đi vẫn được chuẩn hóa.
    await user.click(statement)
    ;(statement as HTMLInputElement).setSelectionRange(10, 10)
    await user.keyboard('  ạ')
    drawStroke(screen.getByRole('img', { name: /Khung ký tên/ }))
    fireEvent.click(screen.getByRole('button', { name: 'Ký xác nhận' }))
    expect(statement).toHaveValue('tôi đồng ý  ạ')
    expect(await screen.findByRole('heading', { name: 'Ông/bà đã ký xong 1 phiếu' })).toBeInTheDocument()
    const submit = calls.find((c) => c.path === '/api/v1/kiosk/submit')!.body as KioskSubmitRequest
    expect(submit.phoneNumber).toBe('0900000555')
    expect(submit.statement).toBe('tôi đồng ý ạ')
    expect(submit.forms).toEqual([
      {
        templateId: 't-thu',
        data: {
          insuranceNumber: 'DN4790123456789',
          temperature: '37,5',
          bloodPressure: '120/80',
          lastVisit: '2024-02-01',
          contactName: 'Trần Thị B',
        },
        decision: null,
      },
    ])
  })

  it('nhân viên chọn bàn phím trong hộp dành cho nhân viên; máy nhớ lựa chọn; máy tính bảng chọn Bàn phím trên màn hình thì dùng bàn phím của kiosk', async () => {
    vi.useFakeTimers({ shouldAdvanceTime: true })
    const user = userEvent.setup({ advanceTimers: vi.advanceTimersByTime })
    mockApi({ ...baseRoutes(kioskAccount()), 'GET /api/v1/kiosk/config': config })
    const view = renderApp('/kiosk')
    await user.click(await screen.findByRole('button', { name: /Nhập mã y tế hoặc số CCCD/ }))
    // Máy tính (kiosk màn hình lớn): mặc định bàn phím của kiosk như cũ.
    expect(screen.getByRole('group', { name: 'Bàn phím số' })).toBeInTheDocument()
    expect(screen.getByLabelText('Số CCCD (12 chữ số)')).toHaveAttribute('inputmode', 'none')
    const keypad = screen.getByRole('group', { name: 'Bàn phím số' })
    for (const digit of '0790') await user.click(within(keypad).getByRole('button', { name: digit }))
    expect(screen.getByLabelText('Số CCCD (12 chữ số)')).toHaveValue('0790')

    const holdLogo = async () => {
      const logo = screen.getByRole('button', { name: /Biểu tượng bệnh viện/ })
      fireEvent.pointerDown(logo, { pointerId: 1, pointerType: 'touch', isPrimary: true })
      act(() => {
        vi.advanceTimersByTime(3000)
      })
      fireEvent.pointerUp(logo, { pointerId: 1, pointerType: 'touch', isPrimary: true })
      return screen.findByRole('dialog', { name: 'Dành cho nhân viên' })
    }
    let dialog = await holdLogo()
    const choices = await screen.findByRole('radiogroup', { name: 'Bàn phím cho người bệnh' })
    expect(screen.getByRole('radio', { name: 'Tự động' })).toBeChecked()
    expect(dialog).toHaveTextContent('Máy này được nhận là máy tính.')
    expect(choices).toBeInTheDocument()

    await user.click(screen.getByText('Bàn phím của máy'))
    expect(screen.getByRole('radio', { name: 'Bàn phím của máy' })).toBeChecked()
    expect(localStorage.getItem('consent.kioskKeyboard')).toBe('device')
    await user.click(within(dialog).getByText('Đóng'))
    // Màn hình đang mở đổi ngay, chữ số đã nhập vẫn giữ.
    noAppKeyboards()
    expect(screen.getByLabelText('Số CCCD (12 chữ số)')).toHaveAttribute('inputmode', 'numeric')
    expect(screen.getByLabelText('Số CCCD (12 chữ số)')).toHaveValue('0790')

    dialog = await holdLogo()
    await user.click(screen.getByText('Tự động'))
    expect(localStorage.getItem('consent.kioskKeyboard')).toBeNull()
    expect(dialog).toBeInTheDocument()
    await user.click(within(dialog).getByText('Đóng'))
    expect(screen.getByRole('group', { name: 'Bàn phím số' })).toBeInTheDocument()
    view.unmount()

    // Máy tính bảng có gắn máy quét: nhân viên đã chọn Bàn phím trên màn hình.
    saveKeyboard('app')
    vi.spyOn(navigator, 'userAgent', 'get').mockReturnValue(ANDROID_TABLET)
    renderApp('/kiosk')
    await user.click(await screen.findByRole('button', { name: /Nhập mã y tế hoặc số CCCD/ }))
    expect(screen.getByRole('group', { name: 'Bàn phím số' })).toBeInTheDocument()
    expect(screen.getByLabelText('Số CCCD (12 chữ số)')).not.toHaveFocus()
    dialog = await holdLogo()
    expect(await screen.findByRole('radio', { name: 'Bàn phím trên màn hình' })).toBeChecked()
    expect(dialog).toHaveTextContent('Máy này được nhận là điện thoại hoặc máy tính bảng.')
  })

  it('sửa ngày sinh giữa ô: chỉ đổi chữ số đang sửa, con trỏ ở đúng chỗ (không thành một ngày khác); phím xóa sau dấu "/" xóa chữ số trước dấu', async () => {
    vi.spyOn(navigator, 'userAgent', 'get').mockReturnValue(ANDROID_TABLET)
    const user = userEvent.setup()
    const { calls } = mockApi({ ...baseRoutes(kioskAccount()), 'GET /api/v1/kiosk/config': config, 'POST /api/v1/kiosk/identify': found })
    renderApp('/kiosk')
    await user.click(await screen.findByRole('button', { name: /Nhập mã y tế hoặc số CCCD/ }))
    await user.keyboard('079085000123{Enter}12031985')
    const dob = screen.getByLabelText(/Ngày sinh/) as HTMLInputElement
    expect(dob).toHaveValue('12/03/1985')

    // Con trỏ sau số 2 của ngày, phím xóa: còn 7 chữ số (chưa đủ ngày), con trỏ vẫn ở đó; gõ 5 thành ngày 15.
    dob.setSelectionRange(2, 2)
    await user.keyboard('{Backspace}')
    expect(dob).toHaveValue('10/31/985')
    expect(dob.selectionStart).toBe(1)
    await user.keyboard('5')
    expect(dob).toHaveValue('15/03/1985')
    expect(dob.selectionStart).toBe(2)

    // Chọn cả tháng rồi gõ 11.
    dob.setSelectionRange(3, 5)
    await user.keyboard('11')
    expect(dob).toHaveValue('15/11/1985')
    expect(dob.selectionStart).toBe(5)

    // Phím xóa ngay sau dấu "/" tự thêm: xóa chữ số trước dấu (không đứng yên, không nhảy về cuối ô); gõ 2 thành ngày 12.
    dob.setSelectionRange(3, 3)
    await user.keyboard('{Backspace}')
    expect(dob).toHaveValue('11/11/985')
    expect(dob.selectionStart).toBe(1)
    await user.keyboard('2')
    expect(dob).toHaveValue('12/11/1985')

    // Bàn phím rời: phím Delete ngay trước dấu "/" xóa chữ số sau dấu; gõ 0 thành tháng 01.
    dob.setSelectionRange(2, 2)
    await user.keyboard('{Delete}')
    expect(dob).toHaveValue('12/11/985')
    expect(dob.selectionStart).toBe(2)
    await user.keyboard('0')
    expect(dob).toHaveValue('12/01/1985')

    await user.keyboard('{Enter}')
    await waitFor(() => expect(calls.some((c) => c.path === '/api/v1/kiosk/identify')).toBe(true))
    expect(calls.find((c) => c.path === '/api/v1/kiosk/identify')!.body).toMatchObject({ dateOfBirth: '1985-01-12' })
  })

  it('tự khai: quay lại từ câu hỏi đầu tiên, chọn ngày sinh đã nhập rồi gõ lại thì gửi đúng ngày đã sửa; lỗi thì đóng bàn phím', async () => {
    vi.spyOn(navigator, 'userAgent', 'get').mockReturnValue(ANDROID_TABLET)
    const user = userEvent.setup()
    const { calls } = mockApi({
      ...baseRoutes(kioskAccount()),
      'GET /api/v1/kiosk/config': config,
      'POST /api/v1/kiosk/identify': noRecord,
    })
    renderApp('/kiosk')
    await user.click(await screen.findByRole('button', { name: /Nhập thông tin/ }))
    await user.keyboard('{Enter}12031985{Enter}nguyễn văn thử{Enter}0900000555{Enter}số 1{Enter}')
    // Chưa chọn giới tính: phím Xong ở ô cuối báo lỗi và đóng bàn phím để thấy lỗi.
    expect(screen.getByRole('alert')).toHaveTextContent('Vui lòng chọn giới tính.')
    expect(screen.getByLabelText(/Địa chỉ thường trú/)).not.toHaveFocus()
    expect(calls.some((c) => c.path === '/api/v1/kiosk/identify')).toBe(false)
    await user.click(screen.getByRole('radio', { name: 'Nam' }))
    await user.click(screen.getByRole('button', { name: 'Tiếp tục' }))
    expect(await screen.findByRole('heading', { name: 'Số thẻ BHYT' })).toBeInTheDocument()
    await user.click(screen.getByRole('button', { name: 'Quay lại' }))

    const dob = (await screen.findByLabelText(/Ngày sinh/)) as HTMLInputElement
    expect(dob).toHaveValue('12/03/1985')
    await user.click(dob)
    dob.setSelectionRange(0, 2)
    await user.keyboard('2')
    expect(dob).toHaveValue('20/31/985')
    await user.keyboard('5')
    expect(dob).toHaveValue('25/03/1985')
    // Sửa họ tên rồi chạm Tiếp tục ngay, ô vẫn giữ con trỏ (Safari trên iPhone, iPad): họ tên gửi đi vẫn được chuẩn hóa.
    const name = screen.getByLabelText(/Họ và tên/)
    await user.clear(name)
    await user.keyboard('trần   thị mới')
    fireEvent.click(screen.getByRole('button', { name: 'Tiếp tục' }))
    // Gửi đi thì bàn phím đóng, ô hiện họ tên đã chuẩn hóa.
    expect(name).not.toHaveFocus()
    expect(name).toHaveValue('Trần Thị Mới')
    await waitFor(() => expect(calls.filter((c) => c.path === '/api/v1/kiosk/identify')).toHaveLength(2))
    expect(calls.filter((c) => c.path === '/api/v1/kiosk/identify')[1].body).toMatchObject({
      dateOfBirth: '1985-03-25',
      selfReport: { fullName: 'Trần Thị Mới' },
    })
  })

  it('phím Enter lúc bộ gõ tiếng Việt đang ghép chữ chỉ chốt chữ: không sang ô sau, không lấy thông tin, không sang câu sau', async () => {
    vi.spyOn(navigator, 'userAgent', 'get').mockReturnValue(ANDROID_TABLET)
    const user = userEvent.setup()
    const { calls } = mockApi({
      ...baseRoutes(kioskAccount()),
      'GET /api/v1/kiosk/config': config,
      'POST /api/v1/kiosk/identify': { ...found, missingFields: [] },
    })
    renderApp('/kiosk')
    const composingEnter = (input: HTMLElement) => {
      fireEvent.keyDown(input, { key: 'Enter', keyCode: 229 })
      fireEvent.keyDown(input, { key: 'Enter', isComposing: true })
    }

    await user.click(await screen.findByRole('button', { name: /Nhập thông tin/ }))
    const name = screen.getByLabelText(/Họ và tên/)
    await user.click(name)
    await user.keyboard('nguyễn')
    composingEnter(name)
    expect(name).toHaveFocus()
    const address = screen.getByLabelText(/Địa chỉ thường trú/)
    await user.click(address)
    composingEnter(address)
    expect(address).toHaveFocus()
    expect(screen.queryByRole('alert')).not.toBeInTheDocument()
    await user.click(screen.getByRole('button', { name: 'Quay lại' }))

    await user.click(await screen.findByRole('button', { name: /Nhập mã y tế hoặc số CCCD/ }))
    const code = screen.getByLabelText('Số CCCD (12 chữ số)')
    await user.keyboard('079085000123')
    composingEnter(code)
    expect(code).toHaveFocus()
    const dob = screen.getByLabelText(/Ngày sinh/)
    await user.click(dob)
    await user.keyboard('12031985')
    composingEnter(dob)
    expect(dob).toHaveFocus()
    expect(screen.getByRole('button', { name: 'Lấy thông tin' })).toBeEnabled()
    expect(calls.some((c) => c.path === '/api/v1/kiosk/identify')).toBe(false)

    await user.keyboard('{Enter}')
    await user.click(await screen.findByRole('button', { name: 'Đúng, tiếp tục' }))
    const card = await screen.findByRole('textbox', { name: 'Số thẻ BHYT' })
    await user.keyboard('DN4790123456789')
    composingEnter(card)
    expect(card).toHaveFocus()
    expect(screen.getByRole('heading', { name: 'Số thẻ BHYT' })).toBeInTheDocument()
    await user.keyboard('{Enter}')
    expect(await screen.findByRole('heading', { name: 'Nhiệt độ (°C)' })).toBeInTheDocument()
  })

  it('xác nhận thông tin: số điện thoại chưa đúng thì báo lỗi và đóng bàn phím của máy (iPhone, iPad chạm nút không tự đóng)', async () => {
    vi.spyOn(navigator, 'userAgent', 'get').mockReturnValue(ANDROID_TABLET)
    const user = userEvent.setup()
    mockApi({ ...baseRoutes(kioskAccount()), 'GET /api/v1/kiosk/config': config, 'POST /api/v1/kiosk/identify': found })
    renderApp('/kiosk')
    await user.click(await screen.findByRole('button', { name: /Nhập mã y tế hoặc số CCCD/ }))
    await user.keyboard('079085000123{Enter}12031985{Enter}')
    const phone = await screen.findByLabelText(/Số điện thoại để bệnh viện liên hệ/)
    await user.click(phone)
    await user.keyboard('09000')
    // Chạm nút mà ô vẫn giữ con trỏ (như Safari trên iPhone, iPad).
    fireEvent.click(screen.getByRole('button', { name: 'Đúng, tiếp tục' }))
    expect(screen.getByRole('alert')).toHaveTextContent('Vui lòng nhập số điện thoại (ví dụ 0912345678).')
    expect(phone).not.toHaveFocus()
  })

  it('sắp hết giờ (đếm ngược 10 giây): đóng bàn phím của máy để người bệnh thấy dòng báo sắp về trang đầu', async () => {
    vi.useFakeTimers({ shouldAdvanceTime: true })
    vi.spyOn(navigator, 'userAgent', 'get').mockReturnValue(ANDROID_TABLET)
    const user = userEvent.setup({ advanceTimers: vi.advanceTimersByTime })
    mockApi({ ...baseRoutes(kioskAccount()), 'GET /api/v1/kiosk/config': config })
    renderApp('/kiosk')
    await user.click(await screen.findByRole('button', { name: /Nhập thông tin/ }))
    const first = screen.getByLabelText(/Số CCCD/)
    expect(first).toHaveFocus()
    act(() => {
      vi.advanceTimersByTime(45_000)
    })
    expect(first).toHaveFocus()
    act(() => {
      vi.advanceTimersByTime(7_000)
    })
    expect(await screen.findByText(/tự về trang đầu sau/)).toBeInTheDocument()
    expect(first).not.toHaveFocus()
  })

  it('kiosk màn hình lớn (bàn phím của kiosk): lúc đếm ngược vẫn giữ ô đang chọn, bàn phím rời (bàn phím USB) gõ tiếp vào ô như cũ', async () => {
    vi.useFakeTimers({ shouldAdvanceTime: true })
    const user = userEvent.setup({ advanceTimers: vi.advanceTimersByTime })
    mockApi({ ...baseRoutes(kioskAccount()), 'GET /api/v1/kiosk/config': config })
    renderApp('/kiosk')
    await user.click(await screen.findByRole('button', { name: /Nhập thông tin/ }))
    expect(screen.getByRole('group', { name: 'Bàn phím số' })).toBeInTheDocument()
    const name = screen.getByLabelText(/Họ và tên/)
    expect(name).not.toHaveFocus()
    await user.click(name)
    expect(name).toHaveFocus()
    expect(screen.getByRole('group', { name: 'Bàn phím tiếng Việt' })).toBeInTheDocument()
    act(() => {
      vi.advanceTimersByTime(45_000)
    })
    act(() => {
      vi.advanceTimersByTime(7_000)
    })
    expect(await screen.findByText(/tự về trang đầu sau/)).toBeInTheDocument()
    expect(name).toHaveFocus()
    await user.keyboard('An')
    expect(name).toHaveValue('An')
  })

  it('mẫu không có lời gợi ý: ô lời xác nhận hiện sẵn nhưng không tự mở bàn phím của máy (để thấy khung ký); chạm vào ô mới mở, phím Xong đóng lại', async () => {
    vi.spyOn(navigator, 'userAgent', 'get').mockReturnValue(ANDROID_TABLET)
    const user = userEvent.setup()
    const signOnly: TemplateDefinition = { title: 'Phiếu thử chỉ ký', signatures: { decision: 'none' }, sections: [{ blocks: [] }] }
    const { calls } = mockApi({
      ...baseRoutes(kioskAccount()),
      'GET /api/v1/kiosk/config': {
        ...config,
        templates: [{ id: 't-ky', code: 'THU-KY', name: 'Phiếu thử chỉ ký', definition: signOnly }],
        statement: { label: 'Lời xác nhận của người ký', required: true, suggestions: [] },
      },
      'POST /api/v1/kiosk/identify': { ...found, hasPhoneNumber: true, missingFields: [] },
      'POST /api/v1/kiosk/submit': submitted,
    })
    renderApp('/kiosk')
    await user.click(await screen.findByRole('button', { name: /Nhập mã y tế hoặc số CCCD/ }))
    await user.keyboard('079085000123{Enter}12031985{Enter}')
    await user.click(await screen.findByRole('button', { name: 'Đúng, tiếp tục' }))

    expect(await screen.findByRole('heading', { name: 'Ký tên cho các phiếu' })).toBeInTheDocument()
    noAppKeyboards()
    const statement = screen.getByRole('textbox', { name: 'Lời xác nhận tự nhập' })
    expect(statement).not.toHaveFocus()
    await user.click(statement)
    expect(statement).toHaveFocus()
    await user.keyboard('tôi  đồng ý{Enter}')
    expect(statement).not.toHaveFocus()
    expect(statement).toHaveValue('tôi đồng ý')
    drawStroke(screen.getByRole('img', { name: /Khung ký tên/ }))
    await user.click(screen.getByRole('button', { name: 'Ký xác nhận' }))
    expect(await screen.findByRole('heading', { name: 'Ông/bà đã ký xong 1 phiếu' })).toBeInTheDocument()
    expect((calls.find((c) => c.path === '/api/v1/kiosk/submit')!.body as KioskSubmitRequest).statement).toBe('tôi đồng ý')
  })

  it('rời ô câu hỏi (chạm ra ngoài, chưa bấm Tiếp) thì chữ được chuẩn hóa ngay: mã viết hoa, bỏ dấu cách', async () => {
    vi.spyOn(navigator, 'userAgent', 'get').mockReturnValue(ANDROID_TABLET)
    const user = userEvent.setup()
    mockApi({
      ...baseRoutes(kioskAccount()),
      'GET /api/v1/kiosk/config': config,
      'POST /api/v1/kiosk/identify': { ...found, hasPhoneNumber: true, missingFields: [] },
    })
    renderApp('/kiosk')
    await user.click(await screen.findByRole('button', { name: /Nhập mã y tế hoặc số CCCD/ }))
    await user.keyboard('079085000123{Enter}12031985{Enter}')
    await user.click(await screen.findByRole('button', { name: 'Đúng, tiếp tục' }))
    const card = await screen.findByRole('textbox', { name: 'Số thẻ BHYT' })
    expect(card).toHaveFocus()
    await user.keyboard('dn 479 0123 456 789')
    expect(card).toHaveValue('dn 479 0123 456 789')
    await user.click(screen.getByRole('heading', { name: 'Số thẻ BHYT' }))
    expect(card).not.toHaveFocus()
    expect(card).toHaveValue('DN4790123456789')
    expect(screen.queryByRole('alert')).not.toBeInTheDocument()
  })
})

/** Phiếu thử các câu sửa sau rà soát (quyết định 128). Dữ liệu giả lập. */
const reviewed: TemplateDefinition = {
  title: 'Phiếu thử sau rà soát',
  signatures: { decision: 'none' },
  sections: [
    {
      blocks: [
        { type: 'date', key: 'lastVisit', label: 'Ngày khám gần nhất' },
        { type: 'date', key: 'injuryDate', label: 'Ngày bị thương', required: true },
        {
          type: 'text',
          key: 'insuranceNumber',
          label: 'Số thẻ BHYT',
          required: true,
          maxLength: 17,
          pattern: '^[A-Z]{2}([0-9]{15}|[0-9]{13})$',
          patternMessage: 'Số thẻ BHYT gồm 2 chữ in hoa và 13 hoặc 15 chữ số.',
        },
        { type: 'text', key: 'weight', label: 'Cân nặng (kg)', required: true, pattern: '^[0-9]{1,3}(\\.[0-9])?$' },
        { type: 'text', key: 'unitCode', label: 'Mã khoa', required: true, pattern: '^[A-Z]{3}$' },
        {
          type: 'choice',
          key: 'checkupKind',
          label: 'Loại khám sức khỏe',
          required: true,
          visibleWhen: { field: 'unitCode', in: ['KSK'] },
          options: [
            { value: 'work', label: 'Đi làm' },
            { value: 'study', label: 'Đi học' },
          ],
        },
      ],
    },
  ],
}

describe('câu hỏi gõ bằng bàn phím của máy, sửa sau rà soát (quyết định 128)', () => {
  it('ngày gõ chưa đủ (năm 2 chữ số): báo rõ, không bỏ qua câu; ô mã gõ có dấu cách; dấu "," ở ô chỉ nhận "."; câu vừa viết hoa làm hiện câu sau', async () => {
    vi.spyOn(navigator, 'userAgent', 'get').mockReturnValue(ANDROID_TABLET)
    const user = userEvent.setup()
    const { calls } = mockApi({
      ...baseRoutes(kioskAccount()),
      'GET /api/v1/kiosk/config': { ...config, templates: [{ id: 't-sua', code: 'THU-SUA', name: 'Phiếu thử sau rà soát', definition: reviewed }] },
      'POST /api/v1/kiosk/identify': { ...found, missingFields: [] },
      'POST /api/v1/kiosk/submit': submitted,
    })
    renderApp('/kiosk')
    await user.click(await screen.findByRole('button', { name: /Nhập mã y tế hoặc số CCCD/ }))
    await user.keyboard('079085000123{Enter}12031985{Enter}')
    await user.click(await screen.findByRole('button', { name: 'Đúng, tiếp tục' }))

    // Câu không bắt buộc: "12/03/85" trông như đủ nhưng thiếu năm; báo rõ, đóng bàn phím, giữ chữ đã gõ, không sang câu sau.
    expect(await screen.findByRole('heading', { name: 'Ngày khám gần nhất' })).toBeInTheDocument()
    const lastVisit = screen.getByRole('textbox', { name: 'Ngày khám gần nhất' })
    await user.keyboard('120385{Enter}')
    expect(screen.getByRole('alert')).toHaveTextContent('Vui lòng nhập đủ ngày, tháng, năm (năm có 4 chữ số).')
    expect(lastVisit).toHaveValue('12/03/85')
    expect(lastVisit).not.toHaveFocus()
    await user.clear(lastVisit)
    await user.keyboard('12031985{Enter}')

    // Câu bắt buộc: cùng lời báo rõ (không phải "Vui lòng trả lời câu này." khi ô đang hiện ngày).
    expect(await screen.findByRole('heading', { name: 'Ngày bị thương' })).toBeInTheDocument()
    const injury = screen.getByRole('textbox', { name: 'Ngày bị thương' })
    await user.keyboard('311226{Enter}')
    expect(screen.getByRole('alert')).toHaveTextContent('Vui lòng nhập đủ ngày, tháng, năm (năm có 4 chữ số).')
    await user.clear(injury)
    await user.keyboard('1/3/2025{Enter}')

    // Số thẻ BHYT gõ theo nhóm có dấu cách: không bị cắt mất số cuối; xong câu bỏ dấu cách, viết hoa.
    expect(await screen.findByRole('heading', { name: 'Số thẻ BHYT' })).toBeInTheDocument()
    const card = screen.getByRole('textbox', { name: 'Số thẻ BHYT' })
    expect(card).not.toHaveAttribute('maxlength')
    // Chưa đủ số: viết hoa, bỏ dấu cách rồi báo lỗi; lỗi còn nguyên sau khi bàn phím đóng.
    await user.keyboard('gd 4{Enter}')
    expect(screen.getByRole('alert')).toHaveTextContent('Số thẻ BHYT gồm 2 chữ in hoa và 13 hoặc 15 chữ số.')
    expect(card).toHaveValue('GD4')
    expect(card).not.toHaveFocus()
    await user.click(card)
    ;(card as HTMLInputElement).setSelectionRange(3, 3)
    await user.keyboard(' 79 792 001 234 5')
    expect(card).toHaveValue('GD4 79 792 001 234 5')
    await user.keyboard('{Enter}')
    expect(await screen.findByRole('heading', { name: 'Cân nặng (kg)' })).toBeInTheDocument()
    await user.click(screen.getByRole('button', { name: 'Quay lại' }))
    expect(await screen.findByRole('textbox', { name: 'Số thẻ BHYT' })).toHaveValue('GD4797920012345')
    await user.keyboard('{Enter}')

    // Ô chỉ nhận dấu ".": bàn phím số của máy có dấu "," (máy cài tiếng Việt) thì đổi thành ".".
    expect(await screen.findByRole('heading', { name: 'Cân nặng (kg)' })).toBeInTheDocument()
    const weight = screen.getByRole('textbox', { name: 'Cân nặng (kg)' })
    expect(weight).toHaveAttribute('inputmode', 'decimal')
    await user.keyboard('62,5')
    expect(weight).toHaveValue('62.5')
    await user.keyboard('{Enter}')

    // Câu cuối có câu sau chỉ hiện khi mã là "KSK": gõ chữ thường rồi phím Tiếp, viết hoa xong mới tính câu sau.
    expect(await screen.findByRole('heading', { name: 'Mã khoa' })).toBeInTheDocument()
    await user.keyboard('ksk{Enter}')
    expect(await screen.findByRole('heading', { name: 'Loại khám sức khỏe' })).toBeInTheDocument()
    await user.click(screen.getByRole('radio', { name: 'Đi làm' }))
    expect(await screen.findByRole('heading', { name: 'Ký tên cho các phiếu' })).toBeInTheDocument()
    drawStroke(screen.getByRole('img', { name: /Khung ký tên/ }))
    await user.click(screen.getByRole('button', { name: 'Ký xác nhận' }))
    expect(await screen.findByRole('heading', { name: 'Ông/bà đã ký xong 1 phiếu' })).toBeInTheDocument()
    const submit = calls.find((c) => c.path === '/api/v1/kiosk/submit')!.body as KioskSubmitRequest
    expect(submit.forms[0].data).toEqual({
      lastVisit: '1985-03-12',
      injuryDate: '2025-03-01',
      insuranceNumber: 'GD4797920012345',
      weight: '62.5',
      unitCode: 'KSK',
      checkupKind: 'work',
    })
  })

  it('kiosk màn hình lớn (máy tính): mọi ô giữ bàn phím của kiosk, không mở bàn phím của máy; câu ngày chỉ đọc', async () => {
    const user = userEvent.setup()
    mockApi({
      ...baseRoutes(kioskAccount()),
      'GET /api/v1/kiosk/config': config,
      'POST /api/v1/kiosk/identify': found,
    })
    const { container } = renderApp('/kiosk')
    const appInput = (input: HTMLElement) => {
      expect(input).toHaveAttribute('inputmode', 'none')
      expect(input).not.toHaveAttribute('enterkeyhint')
      expect(input).not.toHaveAttribute('autocapitalize')
      expect(input).not.toHaveFocus()
    }
    const keypad = () => screen.getByRole('group', { name: 'Bàn phím số' })
    const press = async (keys: string) => {
      for (const key of keys) await user.click(within(keypad()).getByRole('button', { name: key }))
    }
    const footerNext = () => within(container.querySelector('.kiosk-footer') as HTMLElement).getByRole('button', { name: 'Tiếp tục' })

    await user.click(await screen.findByRole('button', { name: /Nhập thông tin/ }))
    expect(container.querySelector('.kiosk')).not.toHaveClass('device-keyboard')
    for (const label of [/Họ và tên/, /Ngày sinh/, /Số điện thoại/, /Số CCCD/, /Địa chỉ thường trú/]) appInput(screen.getByLabelText(label))
    // Ô đầu là số CCCD (quyết định 192).
    expect(screen.getByRole('group', { name: 'Bàn phím số' })).toBeInTheDocument()
    await user.click(screen.getByRole('button', { name: 'Quay lại' }))

    await user.click(await screen.findByRole('button', { name: /Nhập mã y tế hoặc số CCCD/ }))
    appInput(screen.getByLabelText('Số CCCD (12 chữ số)'))
    appInput(screen.getByLabelText(/Ngày sinh/))
    await press('079085000123')
    await user.click(within(keypad()).getByRole('button', { name: 'Ô tiếp' }))
    await press('12031985')
    expect(screen.getByLabelText(/Ngày sinh/)).toHaveValue('12/03/1985')
    await user.click(screen.getByRole('button', { name: 'Lấy thông tin' }))

    appInput(await screen.findByLabelText(/Số điện thoại để bệnh viện liên hệ/))
    await press('0900000555')
    await user.click(screen.getByRole('button', { name: 'Đúng, tiếp tục' }))

    const card = await screen.findByRole('textbox', { name: 'Số thẻ BHYT' })
    appInput(card)
    expect(screen.getByRole('group', { name: 'Bàn phím nhập mã' })).toBeInTheDocument()
    await user.type(card, 'DN4790123456789')
    await user.click(footerNext())

    const temperature = await screen.findByRole('textbox', { name: 'Nhiệt độ (°C)' })
    appInput(temperature)
    // Bàn phím rời (bàn phím USB) gõ thẳng vào ô: giữ nguyên như cũ, không đổi dấu như khi gõ bằng bàn phím của máy.
    await user.type(temperature, '37.5')
    expect(temperature).toHaveValue('37.5')
    await user.clear(temperature)
    await press('37,5')
    expect(screen.getByRole('textbox', { name: 'Nhiệt độ (°C)' })).toHaveValue('37,5')
    await user.click(footerNext())

    appInput(await screen.findByRole('textbox', { name: 'Huyết áp (mmHg)' }))
    await press('120/80')
    await user.click(footerNext())

    const visit = await screen.findByRole('textbox', { name: 'Ngày khám gần nhất' })
    appInput(visit)
    expect(visit).toHaveAttribute('readonly')
    await press('01022024')
    expect(visit).toHaveValue('01/02/2024')
    await user.click(footerNext())

    appInput(await screen.findByRole('textbox', { name: 'Họ tên người nhà' }))
    expect(screen.getByRole('group', { name: 'Bàn phím tiếng Việt' })).toBeInTheDocument()
    await user.click(screen.getByRole('button', { name: 'Quay lại' }))
    expect(await screen.findByRole('textbox', { name: 'Ngày khám gần nhất' })).toHaveValue('01/02/2024')
    await user.click(footerNext())
    await user.type(await screen.findByRole('textbox', { name: 'Họ tên người nhà' }), 'Trần Thị B')
    await user.click(footerNext())

    expect(await screen.findByRole('heading', { name: 'Ký tên cho các phiếu' })).toBeInTheDocument()
    await user.click(screen.getByRole('button', { name: /Tự nhập nội dung khác/ }))
    appInput(screen.getByRole('textbox', { name: 'Lời xác nhận tự nhập' }))
    expect(screen.getByRole('group', { name: 'Bàn phím tiếng Việt' })).toBeInTheDocument()
  })
})
