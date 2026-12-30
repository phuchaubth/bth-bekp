import { act, fireEvent, screen, waitFor, within } from '@testing-library/react'
import userEvent, { type UserEvent } from '@testing-library/user-event'
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'
import type { ConsentFormCopyInfo, ConsentFormListItem } from '../../api/consentForms'
import type { TemplateDefinition } from '../../api/consentTemplates'
import { maintenanceStore } from '../../api/maintenanceStore'
import { Permissions } from '../../auth/permissions'
import { baseRoutes, session } from '../../test/fixtures'
import { mockApi, problem, type ApiCall } from '../../test/mockApi'
import { renderApp } from '../../test/renderApp'

// Dữ liệu giả lập, không phải người thật.
const receptionist = (...extra: string[]) =>
  session({ userName: 'tiepdon.demo', fullName: 'Tiếp đón Demo', permissions: [Permissions.ConsentsRead, ...extra] })

const definition: TemplateDefinition = {
  title: 'Phiếu đăng ký khám bệnh',
  sections: [
    {
      blocks: [
        { type: 'text', key: 'occupation', label: 'Nghề nghiệp', prefill: 'patient.occupation' },
        { type: 'text', key: 'permanentAddress', label: 'Địa chỉ thường trú', prefill: 'patient.permanentAddress' },
        { type: 'text', key: 'contactPhone', label: 'Số điện thoại', prefill: 'patient.phoneNumber' },
        { type: 'text', key: 'healthInsuranceNumber', label: 'Mã thẻ BHYT', prefill: 'patient.healthInsuranceOrCitizenId' },
        { type: 'text', key: 'note', label: 'Ghi chú' },
      ],
    },
  ],
}

const listItem = (no: number, patientName: string, more: Partial<ConsentFormListItem> = {}): ConsentFormListItem => ({
  id: `f-${no}`,
  formNo: `PDT-2026-00000${no}`,
  status: 'Completed',
  templateId: 't-1',
  templateCode: 'QT-KNGT-BM03',
  templateName: 'Phiếu đăng ký khám bệnh ngoại trú',
  templateVersionNo: 1,
  patientId: `p-${no}`,
  patientName,
  patientCode: `BN00000${no}`,
  departmentId: 'd-kkb',
  departmentName: 'Khoa Khám bệnh',
  createdByName: 'Tiếp đón Demo',
  createdAtUtc: '2026-12-30T02:00:00Z',
  updatedAtUtc: '2026-12-30T02:00:00Z',
  awaitingHospital: false,
  ...more,
})

const copyInfo = (no: number, fullName: string): ConsentFormCopyInfo => ({
  id: `f-${no}`,
  formNo: `PDT-2026-00000${no}`,
  status: 'Completed',
  templateName: 'Phiếu đăng ký khám bệnh ngoại trú',
  definition,
  data: {
    occupation: 'Nông dân',
    permanentAddress: 'Số 5, Đường Thử, Phường Giả Lập, Tỉnh Mẫu',
    contactPhone: '0900 000 555',
    healthInsuranceNumber: '001085000123',
  },
  scores: {},
  patient: {
    id: `p-${no}`,
    fullName,
    dateOfBirth: '1985-03-12',
    gender: 'Male',
    citizenId: '001085000123',
    phoneNumber: '0900000555',
    address: null,
    patientCode: `BN00000${no}`,
  },
  representative: null,
  citizenIdIssueDate: '2022-06-15',
})

const page = <T,>(items: T[]) => ({ items, page: 1, pageSize: 20, totalCount: items.length, totalPages: 1 })
const COPY_INFO = '/api/v1/consent-forms/f-1/copy-info'

const routes = (user = receptionist()) => ({
  ...baseRoutes(user),
  'GET /api/v1/consent-forms': page([listItem(1, 'Nguyễn Văn Thử'), listItem(2, 'Trần Thị Mẫu')]),
  [`GET ${COPY_INFO}`]: copyInfo(1, 'Nguyễn Văn Thử'),
  'GET /api/v1/consent-forms/f-2/copy-info': copyInfo(2, 'Trần Thị Mẫu'),
})

/**
 * Đồng hồ chỉ nhảy nửa giây trước mỗi lần nhấn (`wait`): người dùng thật nhấn cách nhau lâu hơn mức chống bấm trùng, còn hai phím sát nhau
 * thì máy chạy test chậm mấy cũng vẫn là sát nhau.
 */
let clock = 0
const wait = () => (clock += 500)
/** Trong test mọi lần bấm chuột đều ở toạ độ 0, 0: dời chuột từ dòng của phiếu sang khung là hết một giây. */
const moveMouse = () => (clock += 1000)

beforeEach(() => {
  clock = 0
  vi.spyOn(performance, 'now').mockImplementation(() => clock)
  vi.spyOn(Event.prototype, 'timeStamp', 'get').mockImplementation(() => clock)
})
afterEach(() => {
  window.localStorage.clear()
  Reflect.deleteProperty(window, 'documentPictureInPicture')
})

const clipboard = () => navigator.clipboard.readText()
const panel = () => screen.getByRole('region', { name: /^Chép thông tin phiếu PDT/ })
const nextButton = () => within(panel()).getByRole('button', { name: /^(Chép tiếp|Đã chép hết)/ })
const press = async (user: UserEvent, keys: string) => {
  wait()
  await user.keyboard(keys)
}

async function openPanel(user: UserEvent, formNo = 'PDT-2026-000001') {
  await user.click(await screen.findByRole('button', { name: `Chép thông tin phiếu ${formNo}` }))
  await waitFor(() => expect(nextButton()).toHaveAttribute('aria-disabled', 'false'))
  moveMouse()
}

describe('Khung chép thông tin phiếu (quyết định 197)', () => {
  it('chỉ cần quyền xem phiếu; mở khung là nhấn Enter chép lần lượt từng ô, chỉ chép nội dung', async () => {
    const { calls } = mockApi(routes())
    renderApp('/phieu-dong-thuan')
    const user = userEvent.setup()

    await openPanel(user)
    expect(nextButton()).toHaveFocus()
    const copied: string[] = []
    for (let step = 0; step < 7; step++) {
      await press(user, '{Enter}')
      copied.push(await clipboard())
    }
    expect(copied).toEqual(['BN000001', 'NGUYỄN VĂN THỬ', 'Nam', '12/03/1985', 'Số 5, Đường Thử', 'Phường Giả Lập, Mẫu', '0900000555'])
    expect(within(panel()).getByText('Vừa chép: Điện thoại (7/11 ô)')).toBeInTheDocument()
    expect(within(panel()).getAllByRole('img', { name: 'Đã chép' })).toHaveLength(8)

    for (let step = 7; step < 11; step++) {
      await press(user, '{Enter}')
    }
    expect(nextButton()).toHaveTextContent('Đã chép hết phiếu này')
    expect(await clipboard()).toBe('001085000123')
    await press(user, '{Enter}')
    expect(calls.filter((call) => call.path === COPY_INFO)).toHaveLength(1)
  })

  it('bấm đúp chuột vào nút Chép tiếp, kể cả đúp chậm, chỉ chép một ô', async () => {
    mockApi(routes())
    renderApp('/phieu-dong-thuan')
    const user = userEvent.setup()

    await openPanel(user)
    // Cột nút cố định bên phải che bớt cột cuối: Trạng thái đứng trước Khoa/phòng để màn hình 1366 vẫn thấy.
    expect(screen.getAllByRole('columnheader').map((header) => header.textContent).slice(0, 7)).toEqual(
      ['Số phiếu', 'Người bệnh', 'Mẫu phiếu', 'Trạng thái', 'Khoa/phòng', 'Người lập', 'Ngày lập'],
    )
    for (const detail of [1, 2]) {
      wait()
      await act(async () => void fireEvent.click(nextButton(), { detail }))
    }
    expect(await clipboard()).toBe('BN000001')
    expect(nextButton()).toHaveTextContent('Chép tiếp: Họ và tên')
  })

  it('giữ phím hoặc nhấn hai lần sát nhau chỉ chép một ô; ↑ ↓ đổi ô; Esc đóng khung và bỏ dữ liệu', async () => {
    mockApi(routes())
    const { queryClient } = renderApp('/phieu-dong-thuan')
    const user = userEvent.setup()

    await openPanel(user)
    await press(user, '{Enter}')
    await user.keyboard('{Enter}')
    await press(user, '{Enter>3/}')
    // Windows bắt đầu lặp phím sau khoảng nửa giây, lâu hơn mức chống bấm trùng.
    wait()
    fireEvent.keyDown(nextButton(), { key: 'Enter', code: 'Enter', repeat: true })
    expect(await clipboard()).toBe('NGUYỄN VĂN THỬ')
    expect(nextButton()).toHaveTextContent('Chép tiếp: Giới tính')

    await press(user, '{ArrowDown}{ArrowDown}')
    expect(nextButton()).toHaveTextContent('Chép tiếp: Số nhà, đường')
    await press(user, '{ArrowUp}')
    await press(user, '{Enter}')
    expect(await clipboard()).toBe('12/03/1985')
    await press(user, '{ArrowUp>9/}')
    expect(nextButton()).toHaveTextContent('Chép tiếp: Mã người bệnh')
    await press(user, '{ArrowDown>20/}')
    expect(nextButton()).toHaveTextContent('Chép tiếp: Mã thẻ BHYT')

    await press(user, '{Escape}')
    expect(screen.queryByRole('region', { name: /^Chép thông tin phiếu/ })).not.toBeInTheDocument()
    expect(screen.getByRole('button', { name: 'Chép thông tin phiếu PDT-2026-000001' })).toHaveFocus()
    await waitFor(() => expect(queryClient.getQueryCache().findAll({ queryKey: ['consent-form-copy'] })).toEqual([]))
  })

  it('lùi về ô đã chép rồi Enter thì đi lại từng ô từ đó; bấm riêng một ô đã chép thì xong về chỗ đang dở', async () => {
    mockApi(routes())
    renderApp('/phieu-dong-thuan')
    const user = userEvent.setup()

    await openPanel(user)
    for (let step = 0; step < 4; step++) {
      await press(user, '{Enter}')
    }
    await press(user, '{ArrowUp}{ArrowUp}{ArrowUp}')
    await press(user, '{Enter}')
    expect(await clipboard()).toBe('NGUYỄN VĂN THỬ')
    expect(nextButton()).toHaveTextContent('Chép tiếp: Giới tính')
    await user.click(within(panel()).getByRole('button', { name: /^Mã người bệnh/ }))
    expect(nextButton()).toHaveTextContent('Chép tiếp: Số nhà, đường')

    // Phiếu đã chép hết: bấm ô đầu tiên là chép lại từ đầu.
    await user.click(within(panel()).getByRole('button', { name: 'Chép cả phiếu' }))
    await user.click(within(panel()).getByRole('button', { name: /^Mã người bệnh/ }))
    await press(user, '{Enter}')
    expect(await clipboard()).toBe('NGUYỄN VĂN THỬ')
    expect(nextButton()).toHaveTextContent('Chép tiếp: Giới tính')
  })

  it('phiếu tải chậm: nhấn Enter lúc chờ không làm lỡ lần nhấn sau; đã sang gõ ở ô tìm thì không giành con trỏ', async () => {
    const waiting: (() => void)[] = []
    const slow = (info: ConsentFormCopyInfo) => () => new Promise((resolve) => waiting.push(() => resolve(info)))
    mockApi({
      ...routes(),
      [`GET ${COPY_INFO}`]: slow(copyInfo(1, 'Nguyễn Văn Thử')),
      'GET /api/v1/consent-forms/f-2/copy-info': slow(copyInfo(2, 'Trần Thị Mẫu')),
    })
    renderApp('/phieu-dong-thuan')
    const user = userEvent.setup()

    await user.click(await screen.findByRole('button', { name: 'Chép thông tin phiếu PDT-2026-000001' }))
    await press(user, '{Enter}')
    await waitFor(() => expect(waiting).toHaveLength(1))
    waiting[0]()
    await waitFor(() => expect(nextButton()).toHaveAttribute('aria-disabled', 'false'))
    await user.keyboard('{Enter}')
    expect(await clipboard()).toBe('BN000001')

    await user.click(screen.getByRole('button', { name: 'Chép thông tin phiếu PDT-2026-000002' }))
    const search = screen.getByRole('searchbox', { name: 'Tìm phiếu' })
    await user.type(search, 'ma')
    await waitFor(() => expect(waiting).toHaveLength(2))
    waiting[1]()
    await waitFor(() => expect(nextButton()).toHaveAttribute('aria-disabled', 'false'))
    await user.keyboard('u')
    expect(search).toHaveValue('mau')
  })

  it('bấm vào ô nào chép ngay ô đó; số bị che trên khung vẫn chép đủ; hiện đủ số khi bấm', async () => {
    mockApi(routes())
    renderApp('/phieu-dong-thuan')
    const user = userEvent.setup()

    await openPanel(user)
    const citizenId = within(panel()).getByRole('button', { name: /^Số CCCD/ })
    expect(citizenId).toHaveTextContent('0010******23')
    expect(within(panel()).getByRole('button', { name: /^Mã thẻ BHYT/ })).toHaveTextContent('00*******123')
    expect(panel()).not.toHaveTextContent('001085000123')
    // Bàn phím đang ở nút khác của trang: bấm chuột vào một ô thì Enter lại là chép tiếp, không phải nút kia.
    act(() => screen.getByRole('button', { name: /Quét CCCD/ }).focus())
    await user.click(citizenId)
    expect(await clipboard()).toBe('001085000123')
    expect(nextButton()).toHaveFocus()
    expect(nextButton()).toHaveTextContent('Chép tiếp: Ngày cấp CCCD')

    await user.click(within(panel()).getByRole('button', { name: /^Địa chỉ thường trú/ }))
    expect(await clipboard()).toBe('Số 5, Đường Thử, Phường Giả Lập, Tỉnh Mẫu')
    await user.click(within(panel()).getByRole('button', { name: 'Hiện đủ số' }))
    expect(citizenId).toHaveTextContent('001085000123')

    // Bấm chuột phải vào một ô thì Enter vẫn là chép tiếp, không chép ô dưới con trỏ.
    await user.pointer({ keys: '[MouseRight]', target: within(panel()).getByRole('button', { name: /^Họ và tên/ }) })
    await press(user, '{Enter}')
    expect(await clipboard()).toBe('0900000555')
    // Hết các ô phía sau thì quay lại ô bỏ sót, không báo là đã chép hết.
    await user.click(within(panel()).getByRole('button', { name: /^Mã thẻ BHYT/ }))
    expect(nextButton()).toHaveTextContent('Chép tiếp: Mã người bệnh')
  })

  it('chép cả khối, cả phiếu: mỗi ô một dòng hoặc một hàng Excel giữ ô trống; ô chưa có nội dung ghi ở cuối khối', async () => {
    mockApi(routes())
    renderApp('/phieu-dong-thuan')
    const user = userEvent.setup()

    await openPanel(user)
    await user.click(within(within(panel()).getByRole('region', { name: 'Hành chính' })).getByRole('button', { name: 'Chép cả khối' }))
    const block = ['BN000001', 'NGUYỄN VĂN THỬ', 'Nam', '12/03/1985', 'Số 5, Đường Thử, Phường Giả Lập, Tỉnh Mẫu', '0900000555', 'Nông dân', '001085000123', '15/06/2022']
    expect(await clipboard()).toBe(block.join('\n'))
    expect(nextButton()).toHaveTextContent('Chép tiếp: Mã thẻ BHYT')
    expect(within(panel()).getByText('Chưa có: Ghi chú.')).toBeInTheDocument()

    await user.selectOptions(within(panel()).getByRole('combobox', { name: 'Kiểu chép khối' }), 'Một hàng Excel')
    expect(nextButton()).toHaveFocus()
    await user.click(within(panel()).getByRole('button', { name: 'Chép cả phiếu' }))
    expect(await clipboard()).toBe([...block, '001085000123', ''].join('\t'))
    expect(nextButton()).toHaveTextContent('Đã chép hết phiếu này')
  })

  it('đặt phím tắt cho từng ô, dùng được ngay và nhớ cho lần sau; đang gõ trong ô tìm thì chữ cái không phải phím tắt', async () => {
    mockApi(routes())
    renderApp('/phieu-dong-thuan')
    const user = userEvent.setup()

    await openPanel(user)
    await user.click(within(panel()).getByRole('button', { name: 'Phím tắt' }))
    const dialog = (await screen.findByText('Phím tắt của khung chép')).closest<HTMLElement>('[role="dialog"]')!
    const keyFor = (name: string) => within(dialog).getByRole('button', { name: new RegExp(`^Phím của ${name}:`) })
    await user.click(keyFor('Họ và tên'))
    await user.keyboard('{F5}')
    expect(within(dialog).getByText(/Không đặt được phím F5/)).toBeInTheDocument()
    // Esc lúc đang chờ phím chỉ là thôi đặt, không đóng hộp.
    await user.keyboard('{Escape}')
    expect(keyFor('Họ và tên')).toHaveTextContent('Đặt phím')
    await user.click(keyFor('Họ và tên'))
    await user.keyboard('{F2}')
    await user.click(keyFor('Số CCCD'))
    await user.keyboard('k')
    await user.click(keyFor('Chép cả khối Hành chính'))
    await user.keyboard('{F2}')
    expect(within(dialog).getByText('Phím F2 chuyển từ “Họ và tên” sang “Chép cả khối Hành chính”.')).toBeInTheDocument()
    expect(keyFor('Họ và tên')).toHaveTextContent('Đặt phím')
    await user.click(within(dialog).getByRole('button', { name: 'Xong' }))

    await press(user, 'k')
    expect(await clipboard()).toBe('001085000123')
    const search = screen.getByRole('searchbox', { name: 'Tìm phiếu' })
    await user.type(search, 'khoa')
    expect(search).toHaveValue('khoa')
    await press(user, '{F2}')
    expect(await clipboard()).toMatch(/^BN000001\nNGUYỄN VĂN THỬ\n/)

    // Kiểu "Một hàng Excel" áp dụng ngay cho phím tắt; phím vẫn còn khi mở phiếu khác.
    await user.selectOptions(within(panel()).getByRole('combobox', { name: 'Kiểu chép khối' }), 'Một hàng Excel')
    await openPanel(user, 'PDT-2026-000002')
    await press(user, '{F2}')
    expect(await clipboard()).toMatch(/^BN000002\tTRẦN THỊ MẪU\t/)
  })

  it('phím tắt của Chép tiếp, Chép cả phiếu, từng phần địa chỉ', async () => {
    const keys = { next: 'F9', all: 'F8', 'field:permanentAddress.street': 'F3' }
    window.localStorage.setItem('consent.copyPanel.u-bacsi', JSON.stringify({ keys }))
    mockApi(routes())
    renderApp('/phieu-dong-thuan')
    const user = userEvent.setup()

    await openPanel(user)
    await press(user, '{F9}')
    expect(await clipboard()).toBe('BN000001')
    await press(user, '{F3}')
    expect(await clipboard()).toBe('Số 5, Đường Thử')
    await press(user, '{F8}')
    expect(await clipboard()).toMatch(/^BN000001\n[^]*001085000123$/)
  })

  it('Enter ở nút khác, ở ô tìm không chép ô kế tiếp; đang bôi chữ thì Ctrl+C để trình duyệt chép chữ đó', async () => {
    mockApi(routes())
    renderApp('/phieu-dong-thuan')
    const user = userEvent.setup()

    await openPanel(user)
    await press(user, '{Enter}')
    act(() => within(panel()).getByRole('button', { name: 'Hiện đủ số' }).focus())
    await press(user, '{Enter}')
    expect(within(panel()).getByRole('button', { name: 'Che số' })).toBeInTheDocument()
    document.getSelection()!.selectAllChildren(within(panel()).getByRole('heading', { level: 2 }))
    await press(user, '{Control>}c{/Control}')
    document.getSelection()!.removeAllRanges()
    await user.click(screen.getByRole('searchbox', { name: 'Tìm phiếu' }))
    await press(user, '{Control>}c{/Control}')
    expect(nextButton()).toHaveTextContent('Chép tiếp: Họ và tên')
    await press(user, '{Enter}')
    expect(await clipboard()).toBe('BN000001')
  })

  it('con trỏ đang ở ô tìm mà bấm chuột nút Chép tiếp: Enter sau đó chép ô kế tiếp, không gửi tìm kiếm', async () => {
    mockApi(routes())
    renderApp('/phieu-dong-thuan')
    const user = userEvent.setup()

    await openPanel(user)
    await user.click(screen.getByRole('searchbox', { name: 'Tìm phiếu' }))
    wait()
    await user.click(nextButton())
    expect(await clipboard()).toBe('BN000001')
    expect(nextButton()).toHaveFocus()
    await press(user, '{Enter}')
    expect(await clipboard()).toBe('NGUYỄN VĂN THỬ')
  })

  it('phím của ô, của khối mà phiếu này không có hoặc để trống thì báo, không chép gì', async () => {
    const keys = { 'field:form.note': 'F3', 'field:form.religion': 'F4', 'group:insurance': 'F6' }
    window.localStorage.setItem('consent.copyPanel.u-bacsi', JSON.stringify({ keys }))
    const info = copyInfo(1, 'Nguyễn Văn Thử')
    mockApi({ ...routes(), [`GET ${COPY_INFO}`]: { ...info, data: { ...info.data, healthInsuranceNumber: '' } } })
    renderApp('/phieu-dong-thuan')
    const user = userEvent.setup()

    await openPanel(user)
    await press(user, '{Enter}')
    await press(user, '{F3}')
    expect(within(panel()).getByRole('status')).toHaveTextContent('Phiếu này không có Ghi chú. Chưa chép gì.')
    await press(user, '{F4}')
    expect(within(panel()).getByRole('status')).toHaveTextContent('Phiếu này không có ô của phím vừa nhấn. Chưa chép gì.')
    await press(user, '{F6}')
    expect(within(panel()).getByRole('status')).toHaveTextContent('Phiếu này không có nội dung khối Thẻ BHYT. Chưa chép gì.')
    expect(await clipboard()).toBe('BN000001')
  })

  it('đổi sang người bệnh khác bằng chuột: nhắc bộ nhớ tạm còn của người trước, kể cả khi đã đóng khung; mỗi phiếu mở một lần gọi máy chủ', async () => {
    const { calls } = mockApi(routes())
    renderApp('/phieu-dong-thuan')
    const user = userEvent.setup()

    await openPanel(user)
    await press(user, '{Enter}{ArrowDown}')
    wait()
    await user.keyboard('{Enter}')
    await user.click(within(panel()).getByRole('button', { name: 'Phiếu sau' }))
    expect(await within(panel()).findByRole('heading', { name: 'Trần Thị Mẫu' })).toBeInTheDocument()
    await waitFor(() => expect(nextButton()).toHaveTextContent('Chép tiếp: Mã người bệnh'))
    expect(within(panel()).getByRole('status')).toHaveTextContent('Bộ nhớ tạm vẫn là Giới tính của Nguyễn Văn Thử.')
    // Hai người cùng giới tính: ô đã chép của người trước không phải là đã chép của người này.
    expect(within(panel()).queryByRole('img', { name: 'Đã chép' })).not.toBeInTheDocument()
    expect(within(panel()).getByRole('button', { name: 'Phiếu sau' })).toBeDisabled()
    expect(calls.filter((call) => call.path.endsWith('/copy-info')).map((call) => call.path)).toEqual([
      COPY_INFO,
      '/api/v1/consent-forms/f-2/copy-info',
    ])

    // Lỡ bấm sang người khác thì quay lại đi tiếp chỗ đang dở; đóng khung thì bàn phím về nút của phiếu vừa xem.
    await user.click(within(panel()).getByRole('button', { name: 'Phiếu trước' }))
    await waitFor(() => expect(nextButton()).toHaveTextContent('Chép tiếp: Họ và tên'))
    expect(within(panel()).getAllByRole('img', { name: 'Đã chép' })).toHaveLength(2)
    await user.click(within(panel()).getByRole('button', { name: 'Phiếu sau' }))
    await user.click(within(panel()).getByRole('button', { name: 'Đóng khung chép' }))
    expect(screen.getByRole('button', { name: 'Chép thông tin phiếu PDT-2026-000002' })).toHaveFocus()
    for (const formNo of ['PDT-2026-000002', 'PDT-2026-000001']) {
      await openPanel(user, formNo)
      expect(within(panel()).getByRole('status')).toHaveTextContent('Bộ nhớ tạm vẫn là Giới tính của Nguyễn Văn Thử.')
    }
  })

  it('tìm người khác thì khung thôi hiện người trước, nhấn Enter không chép, bộ nhớ tạm vẫn được nhắc là của ai', async () => {
    const { calls } = mockApi(routes())
    renderApp('/phieu-dong-thuan')
    const user = userEvent.setup()

    await openPanel(user)
    await press(user, '{Enter}')
    await user.type(screen.getByRole('searchbox', { name: 'Tìm phiếu' }), 'mau{Enter}')
    const waiting = await screen.findByRole('region', { name: 'Chép thông tin phiếu' })
    expect(waiting).toHaveTextContent('Bấm “Chép thông tin” ở dòng của phiếu cần chép.')
    expect(waiting).toHaveTextContent('Bộ nhớ tạm vẫn là Mã người bệnh của Nguyễn Văn Thử.')
    expect(waiting).not.toHaveTextContent('NGUYỄN VĂN THỬ')
    await waitFor(() => expect(calls.at(-1)?.search).toContain('keyword=mau'))
    await press(user, '{Enter}')
    expect(await clipboard()).toBe('BN000001')

    await openPanel(user, 'PDT-2026-000002')
    await press(user, '{Enter}')
    expect(await clipboard()).toBe('BN000002')
  })

  it('sang trang khác của danh sách: khung vẫn của người đang chép, không nhảy sang người ở trang mới', async () => {
    const pages = { page: 1, pageSize: 20, totalCount: 22, totalPages: 2 }
    mockApi({
      ...routes(),
      'GET /api/v1/consent-forms': (call: ApiCall) =>
        new URLSearchParams(call.search).get('page') === '2'
          ? { ...pages, page: 2, items: [listItem(3, 'Lê Văn Giả')] }
          : { ...pages, items: [listItem(1, 'Nguyễn Văn Thử'), listItem(2, 'Trần Thị Mẫu')] },
    })
    renderApp('/phieu-dong-thuan')
    const user = userEvent.setup()

    await openPanel(user)
    await user.click(screen.getByRole('button', { name: 'Trang 2' }))
    await screen.findByText('Lê Văn Giả')
    expect(within(panel()).getByRole('heading', { name: 'Nguyễn Văn Thử' })).toBeInTheDocument()
    expect(within(panel()).getByRole('button', { name: 'Phiếu trước' })).toBeDisabled()
    expect(within(panel()).getByRole('button', { name: 'Phiếu sau' })).toBeDisabled()
  })

  it('quét CCCD người khác: đang mở hộp quét thì phím không chép; quét xong khung thôi hiện người trước', async () => {
    mockApi(routes())
    renderApp('/phieu-dong-thuan')
    const user = userEvent.setup()

    await openPanel(user)
    await press(user, '{Enter}')
    await user.click(screen.getByRole('button', { name: /Quét CCCD/ }))
    const code = await screen.findByRole('textbox', { name: 'Mã QR trên CCCD' })
    wait()
    fireEvent.keyDown(code.closest('[role="dialog"]')!, { key: 'Enter', code: 'Enter' })
    await user.click(code)
    await user.paste('001186000999||Trần Thị Mẫu|01011986|Nữ|Phường Giả Lập|01012022')
    await press(user, '{Enter}')
    expect(await screen.findByRole('region', { name: 'Chép thông tin phiếu' })).toHaveTextContent('Bộ nhớ tạm vẫn là Mã người bệnh của Nguyễn Văn Thử.')
    await press(user, '{Enter}')
    expect(await clipboard()).toBe('BN000001')
  })

  it('màn hình hẹp: ngăn kéo không che mờ danh sách; tìm người khác thì ngăn kéo đóng để chọn dòng', async () => {
    const original = window.matchMedia
    window.matchMedia = ((query: string) => ({ ...original(query), matches: false })) as typeof window.matchMedia
    try {
      mockApi(routes())
      renderApp('/phieu-dong-thuan')
      const user = userEvent.setup()

      await openPanel(user)
      expect(document.querySelector('.ant-drawer-mask')).toBeNull()
      expect(nextButton()).toHaveFocus()
      // Bấm vào chỗ trống của khung thì ngăn kéo nhận phím: mũi tên, Ctrl+C vẫn chạy.
      document.querySelector<HTMLElement>('.ant-drawer')!.focus()
      await press(user, '{ArrowDown}{ArrowUp}{Control>}c{/Control}')
      expect(await clipboard()).toBe('BN000001')
      await user.type(screen.getByRole('searchbox', { name: 'Tìm phiếu' }), 'mau{Enter}')
      expect(screen.queryByRole('region', { name: /^Chép thông tin phiếu/ })).not.toBeInTheDocument()

      await openPanel(user, 'PDT-2026-000002')
      expect(within(panel()).getByText('Bộ nhớ tạm vẫn là Mã người bệnh của Nguyễn Văn Thử.')).toBeInTheDocument()
    } finally {
      window.matchMedia = original
    }
  })

  it('máy quét thẻ gõ cả chuỗi vào khung thì không chép gì; Ctrl+C khi không bôi chữ là chép tiếp', async () => {
    mockApi(routes())
    window.localStorage.setItem('consent.copyPanel.u-bacsi', JSON.stringify({ keys: { 'field:gender': '8' } }))
    renderApp('/phieu-dong-thuan')
    const user = userEvent.setup({ delay: null })

    await openPanel(user)
    await press(user, '{Control>}c{/Control}')
    expect(await clipboard()).toBe('BN000001')
    await press(user, '001085000999|Tran Van Khac{Enter}')
    expect(await clipboard()).toBe('BN000001')
    expect(nextButton()).toHaveTextContent('Chép tiếp: Họ và tên')
  })

  it('bấm đúp nút đóng khung: lần thứ hai rơi vào nút vừa giãn ra chỗ đó thì không tính', async () => {
    mockApi(routes(receptionist(Permissions.ConsentsCreate)))
    const { router } = renderApp('/phieu-dong-thuan')
    const user = userEvent.setup()

    await openPanel(user)
    await user.click(within(panel()).getByRole('button', { name: 'Đóng khung chép' }))
    const create = screen.getByRole('button', { name: /Lập phiếu/ })
    fireEvent.click(create, { detail: 2 })
    fireEvent.doubleClick(screen.getByText('Trần Thị Mẫu'), { detail: 2 })
    expect(router.state.location.pathname).toBe('/phieu-dong-thuan')
    wait()
    wait()
    fireEvent.click(create, { detail: 2 })
    expect(router.state.location.pathname).toBe('/phieu-dong-thuan/tao-moi')
  })

  it('bấm đúp vào nút không mở trang phiếu, không sang hai người; dữ liệu tải lại không gọi thêm nhật ký', async () => {
    const { calls } = mockApi(routes(receptionist(Permissions.ConsentsSign)))
    const { router, queryClient } = renderApp('/phieu-dong-thuan')
    const user = userEvent.setup()

    await user.dblClick(await screen.findByRole('button', { name: 'Chép thông tin phiếu PDT-2026-000001' }))
    await waitFor(() => expect(nextButton()).toHaveTextContent('Chép tiếp: Mã người bệnh'))
    expect(router.state.location.pathname).toBe('/phieu-dong-thuan')
    // Ký xác nhận ngay trên danh sách, hết bảo trì đều làm mới dữ liệu.
    await act(() => queryClient.invalidateQueries())
    expect(calls.filter((call) => call.path === '/api/v1/consent-forms').length).toBeGreaterThan(1)
    expect(calls.filter((call) => call.path === COPY_INFO)).toHaveLength(1)

    // Khung vẽ lại cho người mới: lần bấm sau rơi vào nút nằm đúng chỗ đó.
    moveMouse()
    await user.click(within(panel()).getByRole('button', { name: 'Phiếu sau' }))
    fireEvent.click(within(panel()).getByRole('button', { name: 'Phiếu trước' }), { detail: 2 })
    fireEvent.click(screen.getByRole('button', { name: 'Chép thông tin phiếu PDT-2026-000001' }), { detail: 2 })
    expect(await within(panel()).findByRole('heading', { name: 'Trần Thị Mẫu' })).toBeInTheDocument()

    // Máy chủ trả lời trước lần bấm thứ hai: lần đó kéo bàn phím về nút của dòng, Enter sau đó vẫn là chép ô, không mở lại phiếu.
    await waitFor(() => expect(nextButton()).toHaveTextContent('BN000002'))
    const button = screen.getByRole('button', { name: 'Chép thông tin phiếu PDT-2026-000002' })
    act(() => button.focus())
    fireEvent.click(button, { detail: 2 })
    await press(user, '{Enter}')
    expect(await clipboard()).toBe('BN000002')
    expect(calls.filter((call) => call.path.endsWith('/f-2/copy-info'))).toHaveLength(1)
  })

  it('bấm hai lần chậm vào nút: lần sau trúng khung vừa mở ra dưới con trỏ thì không chép ô nào, không sang người khác', async () => {
    mockApi(routes())
    renderApp('/phieu-dong-thuan')
    const place = { detail: 1, clientX: 900, clientY: 700 }
    fireEvent.click(await screen.findByRole('button', { name: 'Chép thông tin phiếu PDT-2026-000001' }), place)
    await waitFor(() => expect(nextButton()).toHaveTextContent('BN000001'))

    clock += 700
    fireEvent.click(within(panel()).getByRole('button', { name: 'Phiếu sau' }), { ...place, clientX: 903 })
    fireEvent.click(within(panel()).getByRole('button', { name: /^Giới tính/ }), place)
    fireEvent.click(nextButton(), place)
    expect(within(panel()).getByRole('heading', { name: 'Nguyễn Văn Thử' })).toBeInTheDocument()
    // Chuột đã dời sang ô khác thì chép ngay; quá một giây thì chỗ cũ cũng bấm được.
    fireEvent.click(within(panel()).getByRole('button', { name: /^Điện thoại/ }), { ...place, clientY: 300 })
    await waitFor(async () => expect(await clipboard()).toBe('0900000555'))
    expect(within(panel()).getAllByRole('img', { name: 'Đã chép' })).toHaveLength(1)
    clock += 400
    fireEvent.click(within(panel()).getByRole('button', { name: 'Phiếu sau' }), place)
    expect(await within(panel()).findByRole('heading', { name: 'Trần Thị Mẫu' })).toBeInTheDocument()
  })

  it('bấm lại nút của phiếu đang mở thì tải bản mới, đi tiếp chỗ đang dở; phiếu đã thu hồi, đã hủy, nháp ghi rõ trên khung', async () => {
    let info: ConsentFormCopyInfo = copyInfo(1, 'Nguyễn Văn Thử')
    const { calls } = mockApi({ ...routes(), [`GET ${COPY_INFO}`]: () => info })
    renderApp('/phieu-dong-thuan')
    const user = userEvent.setup()

    await openPanel(user)
    expect(within(panel()).queryByText('Đã thu hồi')).not.toBeInTheDocument()
    await user.click(within(panel()).getByRole('button', { name: /^Giới tính/ }))
    await user.click(within(panel()).getByRole('button', { name: /^Điện thoại/ }))
    info = { ...info, status: 'Revoked', data: { ...info.data, contactPhone: '0900 000 777' } }
    await user.click(screen.getByRole('button', { name: 'Chép thông tin phiếu PDT-2026-000001' }))
    moveMouse()
    expect(await within(panel()).findByText('Đã thu hồi')).toBeInTheDocument()
    expect(nextButton()).toHaveTextContent('Chép tiếp: Nghề nghiệp')
    // Số điện thoại vừa được sửa thì không còn là ô đã chép.
    expect(within(panel()).getAllByRole('img', { name: 'Đã chép' })).toHaveLength(1)
    await user.click(within(panel()).getByRole('button', { name: /^Điện thoại/ }))
    expect(await clipboard()).toBe('0900000777')
    expect(within(panel()).getAllByRole('img', { name: 'Đã chép' })).toHaveLength(2)
    expect(calls.filter((call) => call.path === COPY_INFO)).toHaveLength(2)
  })

  it('phiếu vừa thêm nội dung ở ô phía trước: tải lại vẫn đi tiếp đúng ô đang dở, không lùi về ô đã chép', async () => {
    const full = copyInfo(1, 'Nguyễn Văn Thử')
    let info: ConsentFormCopyInfo = { ...full, data: { ...full.data, occupation: '' } }
    mockApi({ ...routes(), [`GET ${COPY_INFO}`]: () => info })
    renderApp('/phieu-dong-thuan')
    const user = userEvent.setup()

    await openPanel(user)
    await user.click(within(panel()).getByRole('button', { name: /^Số CCCD/ }))
    expect(nextButton()).toHaveTextContent('Chép tiếp: Ngày cấp CCCD')
    info = full
    await user.click(screen.getByRole('button', { name: 'Chép thông tin phiếu PDT-2026-000001' }))
    expect(await within(panel()).findByRole('button', { name: /^Nghề nghiệp/ })).toBeInTheDocument()
    expect(nextButton()).toHaveTextContent('Chép tiếp: Ngày cấp CCCD')
  })

  it('hồ sơ đã sửa họ tên sau khi trình ký thì nói rõ khung chép theo phiếu', async () => {
    mockApi({ ...routes(), 'GET /api/v1/consent-forms': page([listItem(1, 'Nguyễn Văn Thử Mới')]) })
    renderApp('/phieu-dong-thuan')
    const user = userEvent.setup()

    await openPanel(user)
    expect(within(panel()).getByRole('heading', { name: 'Nguyễn Văn Thử' })).toBeInTheDocument()
    expect(within(panel()).getByText('Hồ sơ hiện nay ghi tên Nguyễn Văn Thử Mới; khung này chép theo phiếu.')).toBeInTheDocument()
  })

  it('không mở được phiếu thì báo lỗi, thử lại được; trình duyệt không cho chép thì không báo là đã chép', async () => {
    let allowed = false
    const { calls } = mockApi({
      ...routes(),
      [`GET ${COPY_INFO}`]: () => (allowed ? copyInfo(1, 'Nguyễn Văn Thử') : problem(404, 'Không tìm thấy phiếu.')),
    })
    renderApp('/phieu-dong-thuan')
    const user = userEvent.setup()

    await user.click(await screen.findByRole('button', { name: 'Chép thông tin phiếu PDT-2026-000001' }))
    expect(await within(panel()).findByRole('alert')).toHaveTextContent('Không tìm thấy phiếu.')
    expect(within(panel()).getByRole('button', { name: 'Chưa mở được phiếu' })).toHaveAttribute('aria-disabled', 'true')
    // Không tự gọi lại: mỗi lần gọi là một dòng nhật ký.
    expect(calls.filter((call) => call.path === COPY_INFO)).toHaveLength(1)
    allowed = true
    moveMouse()
    await user.click(within(panel()).getByRole('button', { name: 'Thử lại' }))
    await waitFor(() => expect(nextButton()).toHaveTextContent('Chép tiếp: Mã người bệnh'))

    vi.spyOn(navigator.clipboard, 'writeText').mockRejectedValue(new DOMException('x', 'NotAllowedError'))
    await press(user, '{Enter}')
    expect(await within(panel()).findByText('Trình duyệt chưa cho chép. Bấm lại một lần nữa.')).toBeInTheDocument()
    expect(nextButton()).toHaveTextContent('Chép tiếp: Mã người bệnh')
    expect(within(panel()).queryByRole('img', { name: 'Đã chép' })).not.toBeInTheDocument()
  })
})

describe('Cửa sổ nhỏ (quyết định 197)', () => {
  /** Cửa sổ nhỏ giả: một khung iframe, có trang và sự kiện riêng như cửa sổ thật. */
  function fakeSmallWindow() {
    const frame = document.body.appendChild(document.createElement('iframe'))
    const small = frame.contentWindow!
    const close = vi.fn(() => small.dispatchEvent(new Event('pagehide')))
    small.close = close
    const focus = vi.fn()
    small.focus = focus
    vi.spyOn(window.screen, 'availHeight', 'get').mockReturnValue(1040)
    // Lệnh chép của trình duyệt: bắn sự kiện copy ở trang của cửa sổ nhỏ, giữ lại chữ được ghi vào.
    const copied: string[] = []
    small.document.execCommand = (command) => {
      const event = new Event(command, { bubbles: true, cancelable: true })
      Object.assign(event, { clipboardData: { setData: (_: string, value: string) => copied.push(value) } })
      return !small.document.body.dispatchEvent(event)
    }
    const requestWindow = vi.fn(() => Promise.resolve(small))
    Object.assign(window, { documentPictureInPicture: { requestWindow } })
    return { small, body: small.document.body, close, focus, requestWindow, copied }
  }

  afterEach(() => document.querySelectorAll('iframe').forEach((frame) => frame.remove()))

  it('trình duyệt không mở được cửa sổ nhỏ thì không hiện nút', async () => {
    mockApi(routes())
    renderApp('/phieu-dong-thuan')
    const user = userEvent.setup()
    await openPanel(user)
    expect(within(panel()).queryByRole('button', { name: 'Cửa sổ nhỏ' })).not.toBeInTheDocument()
  })

  it('chuyển khung sang cửa sổ nhỏ rồi chép bằng phím ở đó; đưa về trang được; vẫn một lần mở phiếu', async () => {
    const { calls } = mockApi({ ...routes(), 'GET /api/v1/environment': { label: 'UAT' } })
    renderApp('/phieu-dong-thuan')
    const user = userEvent.setup()
    await openPanel(user)
    const { small, body, close, requestWindow, copied } = fakeSmallWindow()
    await press(user, '{Enter}')
    await user.click(within(panel()).getByRole('button', { name: 'Hiện đủ số' }))
    await user.click(await within(panel()).findByRole('button', { name: 'Cửa sổ nhỏ' }))

    expect(requestWindow).toHaveBeenCalledWith({ width: 400, height: 640 })
    const next = await within(body).findByRole('button', { name: /^Chép tiếp: Họ và tên/ })
    expect(small.document.title).toBe('Chép thông tin phiếu')
    expect(screen.queryByRole('region', { name: /^Chép thông tin phiếu PDT/ })).not.toBeInTheDocument()
    expect(within(body).getByRole('button', { name: /^Số CCCD/ })).toHaveTextContent('001085000123')
    // Mờ tên tài khoản như trên trang chính; cửa sổ nằm trên phần mềm khác nên tự ghi môi trường kiểm thử.
    expect(body.querySelector('.screen-watermark')).not.toBeNull()
    expect(within(body).getByText('UAT: môi trường kiểm thử, không dùng cho người bệnh thật.')).toBeInTheDocument()

    wait()
    await act(async () => void next.dispatchEvent(new KeyboardEvent('keydown', { key: 'Enter', code: 'Enter', bubbles: true, cancelable: true })))
    expect(copied).toEqual(['NGUYỄN VĂN THỬ'])
    // Esc chỉ đóng khung ở trang, không đóng cửa sổ nhỏ đang nổi.
    await act(async () => void next.dispatchEvent(new KeyboardEvent('keydown', { key: 'Escape', code: 'Escape', bubbles: true, cancelable: true })))
    expect(within(body).getByText('Vừa chép: Họ và tên (2/11 ô)')).toBeInTheDocument()
    // Bàn phím đang ở trang thì phím vẫn chép.
    wait()
    fireEvent.keyDown(document.body, { key: 'Enter', code: 'Enter' })
    await waitFor(async () => expect(await clipboard()).toBe('Nam'))

    await user.click(screen.getByRole('button', { name: 'Đưa khung về trang' }))
    expect(close).toHaveBeenCalled()
    expect(nextButton()).toHaveTextContent('Chép tiếp: Ngày sinh')
    expect(calls.filter((call) => call.path === COPY_INFO)).toHaveLength(1)
  })

  it('rời trang danh sách hoặc hệ thống vào bảo trì thì cửa sổ nhỏ đóng, không để lại thông tin người bệnh', async () => {
    mockApi(routes())
    const { router } = renderApp('/phieu-dong-thuan')
    const user = userEvent.setup()
    await openPanel(user)
    const first = fakeSmallWindow()
    await press(user, '{Enter}')
    await user.click(await within(panel()).findByRole('button', { name: 'Cửa sổ nhỏ' }))
    await within(first.body).findByRole('button', { name: /^Chép tiếp/ })
    act(() => maintenanceStore.report({ kind: 'maintenance', reason: 'Cài gói mới', expectedEndAtUtc: null }))
    await waitFor(() => expect(first.close).toHaveBeenCalled())
    expect(first.body).toBeEmptyDOMElement()
    act(() => maintenanceStore.clear())

    const second = fakeSmallWindow()
    await user.click(await within(panel()).findByRole('button', { name: 'Cửa sổ nhỏ' }))
    await within(second.body).findByRole('button', { name: /^Chép tiếp/ })
    await act(() => router.navigate('/tai-khoan'))
    expect(second.close).toHaveBeenCalled()
    expect(second.body).toBeEmptyDOMElement()
  })

  it('chọn phiếu khác ở trang khi khung đang ở cửa sổ nhỏ: bàn phím sang cửa sổ nhỏ, chỉ lúc bấm', async () => {
    mockApi(routes())
    renderApp('/phieu-dong-thuan')
    const user = userEvent.setup()
    await openPanel(user)
    const { body, focus } = fakeSmallWindow()
    await press(user, '{Enter}')
    await user.click(await within(panel()).findByRole('button', { name: 'Cửa sổ nhỏ' }))
    await within(body).findByRole('button', { name: /^Chép tiếp/ })
    focus.mockClear()

    await user.click(screen.getByRole('button', { name: 'Chép thông tin phiếu PDT-2026-000002' }))
    expect(await within(body).findByRole('button', { name: /^Chép tiếp: Mã người bệnh/ })).toHaveTextContent('BN000002')
    expect(focus).toHaveBeenCalledOnce()
  })

  it('màn hình hẹp: chọn người khác ở trang, bấm "Về trang" rồi Enter thì chép ngay ô đầu tiên của người đó', async () => {
    const original = window.matchMedia
    window.matchMedia = ((query: string) => ({ ...original(query), matches: false })) as typeof window.matchMedia
    try {
      const { calls } = mockApi(routes())
      renderApp('/phieu-dong-thuan')
      const user = userEvent.setup()
      await openPanel(user)
      const { body } = fakeSmallWindow()
      await press(user, '{Enter}')
      await user.click(await within(panel()).findByRole('button', { name: 'Cửa sổ nhỏ' }))
      await within(body).findByRole('button', { name: /^Chép tiếp/ })
      await user.click(screen.getByRole('button', { name: 'Chép thông tin phiếu PDT-2026-000002' }))
      await waitFor(() => expect(within(body).getByRole('button', { name: /^Chép tiếp/ })).toHaveTextContent('BN000002'))

      // Ngăn kéo gắn nội dung sau một nhịp; tới lúc đó bàn phím còn ở nút của dòng vừa bấm.
      moveMouse()
      fireEvent.click(within(body).getByRole('button', { name: 'Về trang' }))
      await waitFor(() => expect(nextButton()).toHaveFocus())
      await press(user, '{Enter}')
      expect(await clipboard()).toBe('BN000002')
      expect(calls.filter((call) => call.path.endsWith('/f-2/copy-info'))).toHaveLength(1)
    } finally {
      window.matchMedia = original
    }
  })

  it('vừa gõ ở trang rồi sang cửa sổ nhỏ nhấn Enter thì vẫn chép: đồng hồ sự kiện của hai cửa sổ khác nhau', async () => {
    mockApi(routes())
    renderApp('/phieu-dong-thuan')
    const user = userEvent.setup()
    await openPanel(user)
    const { body, copied } = fakeSmallWindow()
    await press(user, '{Enter}')
    await user.click(await within(panel()).findByRole('button', { name: 'Cửa sổ nhỏ' }))
    const next = await within(body).findByRole('button', { name: /^Chép tiếp: Họ và tên/ })

    // Trang đã mở một phút, cửa sổ nhỏ mới mở hai giây.
    clock = 60_000
    await user.type(screen.getByRole('searchbox', { name: 'Tìm phiếu' }), 'mau')
    const enter = new KeyboardEvent('keydown', { key: 'Enter', code: 'Enter', bubbles: true, cancelable: true })
    Object.defineProperty(enter, 'timeStamp', { value: 2000 })
    await act(async () => void next.dispatchEvent(enter))
    expect(copied).toEqual(['NGUYỄN VĂN THỬ'])
  })

  it('trình duyệt từ chối mở cửa sổ nhỏ thì báo, khung vẫn ở trang', async () => {
    mockApi(routes())
    Object.assign(window, { documentPictureInPicture: { requestWindow: () => Promise.reject(new DOMException('x', 'NotAllowedError')) } })
    renderApp('/phieu-dong-thuan')
    const user = userEvent.setup()
    await openPanel(user)
    await user.click(within(panel()).getByRole('button', { name: 'Cửa sổ nhỏ' }))
    expect(await within(panel()).findByText('Trình duyệt chưa cho mở cửa sổ nhỏ. Bấm lại một lần nữa.')).toBeInTheDocument()
  })
})
