import { screen, waitFor, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { describe, expect, it } from 'vitest'
import type { SampleContext, SampleRegistration, SampleRegistrationListItem, SampleUnit } from '../../api/sampleRegistrations'
import { Permissions } from '../../auth/permissions'
import { adminSession, baseRoutes, departments, roles, session } from '../../test/fixtures'
import { mockApi, problem, type ApiCall } from '../../test/mockApi'
import { renderApp } from '../../test/renderApp'

// Quyết định 118: phiếu đăng ký thông tin người bệnh của đơn vị gửi mẫu cận lâm sàng. Mọi dữ liệu trong test là giả lập.
const BASE = '/api/v1/sample-registrations'

const unit = { id: 'dv-1', code: 'DV01', name: 'Phòng khám Minh Họa (giả lập)', isActive: true }
const otherUnit = { id: 'dv-2', code: 'DV02', name: 'Phòng xét nghiệm Ví Dụ (giả lập)', isActive: true }

const units: SampleUnit[] = [
  { ...unit, note: 'Hợp đồng mẫu (giả lập)', accountCount: 1, updatedAtUtc: '2026-12-01T02:00:00Z' },
  { ...otherUnit, isActive: false, note: null, accountCount: 0, updatedAtUtc: '2026-12-02T02:00:00Z' },
]

/** Tài khoản của đơn vị gửi mẫu: người ngoài bệnh viện, chỉ có quyền lập phiếu và dùng từ ngoài mạng bệnh viện. */
const unitSession = () =>
  session({
    id: 'u-donvi',
    userName: 'donvi.demo',
    fullName: 'Đơn vị gửi mẫu Demo',
    title: null,
    departmentId: null,
    departmentName: null,
    roles: [{ id: 'r-unit', code: 'SAMPLE_UNIT', name: 'Đơn vị gửi mẫu CLS' }],
    permissions: [Permissions.SamplesRegister, Permissions.AccessRemote],
  })

/** Bộ phận nhận mẫu của bệnh viện. */
const receiverSession = (permissions: string[] = [Permissions.SamplesRead, Permissions.SamplesManage, Permissions.LeaveRequest]) =>
  session({
    id: 'u-nhanmau',
    userName: 'nhanmau.demo',
    fullName: 'Nhận mẫu Demo',
    title: null,
    roles: [{ id: 'r-receiver', code: 'SAMPLE_RECEIVER', name: 'Nhận mẫu CLS' }],
    permissions,
  })

const unitContext: SampleContext = { canRegister: true, canReadAll: false, canManage: false, unit }
const hospitalContext: SampleContext = { canRegister: false, canReadAll: true, canManage: true, unit: null }

const registration: SampleRegistration = {
  id: 'p-1',
  number: 'CLS-2026-000001',
  sampleUnitId: unit.id,
  sampleUnitCode: unit.code,
  sampleUnitName: unit.name,
  fullName: 'Nguyễn Văn An (giả lập)',
  gender: 'Male',
  dateOfBirth: '1985-03-12',
  ethnicity: 'Kinh',
  religion: 'Không',
  educationLevel: '12/12',
  citizenId: '079085000123',
  healthInsuranceNumber: 'DN4797912345678',
  occupation: 'Công nhân',
  permanentAddress: '12 Đường Số 1, Phường Giả Lập',
  currentAddress: null,
  phoneNumber: '0900000001',
  createdByName: 'Đơn vị gửi mẫu Demo',
  createdAtUtc: '2026-12-12T02:00:00Z',
  updatedAtUtc: '2026-12-12T02:00:00Z',
  isCancelled: false,
  cancelledAtUtc: null,
  cancelledByName: null,
  cancelReason: null,
  canEdit: true,
  canCancel: true,
}

const listItem = (overrides: Partial<SampleRegistrationListItem> = {}): SampleRegistrationListItem => ({
  id: 'p-1',
  number: 'CLS-2026-000001',
  sampleUnitId: unit.id,
  sampleUnitCode: unit.code,
  sampleUnitName: unit.name,
  fullName: 'Nguyễn Văn An (giả lập)',
  gender: 'Male',
  dateOfBirth: '1985-03-12',
  citizenIdMasked: '0790******23',
  phoneNumberMasked: '090*****01',
  createdByName: 'Đơn vị gửi mẫu Demo',
  createdAtUtc: '2026-12-12T02:00:00Z',
  isCancelled: false,
  ...overrides,
})

const paged = (items: SampleRegistrationListItem[], totalCount = items.length) => ({
  items,
  page: 1,
  pageSize: 20,
  totalCount,
  totalPages: Math.max(1, Math.ceil(totalCount / 20)),
})

const unitRoutes = (overrides: Record<string, unknown> = {}) => ({
  ...baseRoutes(unitSession()),
  [`GET ${BASE}/context`]: unitContext,
  [`GET ${BASE}`]: paged([listItem()]),
  ...overrides,
})

/**
 * API tài khoản đơn vị gửi mẫu được gọi: phần Gửi mẫu, phiên đăng nhập, và các API không cần đăng nhập (logo, môi trường, bảo trì).
 * Máy chủ từ chối mọi API khác với mã samples.unit_scope.
 */
const ALLOWED_FOR_UNIT = [
  BASE,
  '/api/v1/auth/',
  '/api/v1/features',
  '/api/v1/branding/',
  '/api/v1/environment',
  '/api/v1/maintenance',
  '/health',
]

const outsideUnitScope = (calls: ApiCall[]) => calls.map((c) => c.path).filter((path) => !ALLOWED_FOR_UNIT.some((allowed) => path.startsWith(allowed)))

describe('Gửi mẫu CLS: tài khoản đơn vị gửi mẫu', () => {
  it('mở phần mềm là vào thẳng danh sách phiếu của đơn vị; menu chỉ có Gửi mẫu CLS và Hỗ trợ', async () => {
    const { calls } = mockApi(unitRoutes())
    const { router } = renderApp('/')
    const user = userEvent.setup()

    expect(await screen.findByRole('heading', { name: 'Phiếu đăng ký gửi mẫu' })).toBeInTheDocument()
    expect(router.state.location.pathname).toBe('/gui-mau-cls/phieu')
    const nav = screen.getByRole('navigation', { name: 'Điều hướng chính' })
    expect(within(nav).getByText('Phiếu đăng ký').closest('li')).toHaveClass('ant-menu-item-selected')
    expect(within(nav).getByText('Hỗ trợ')).toBeInTheDocument()
    expect(within(nav).queryByText('Tổng quan')).not.toBeInTheDocument()
    expect(within(nav).queryByText('Đơn vị gửi mẫu')).not.toBeInTheDocument()
    expect(within(nav).queryByText('Phiếu đồng thuận')).not.toBeInTheDocument()
    // Đường dẫn vị trí không có Tổng quan; dưới tên phần mềm là tên đơn vị thay cho khoa/phòng.
    expect(within(screen.getByRole('navigation', { name: 'Vị trí' })).queryByText('Tổng quan')).not.toBeInTheDocument()
    expect(await screen.findByTitle(unit.name)).toHaveTextContent(unit.name)

    // Danh sách: số căn cước, số điện thoại đã che; không có cột, ô lọc đơn vị (chỉ thấy đơn vị mình).
    const row = (await screen.findByRole('link', { name: 'CLS-2026-000001' })).closest('tr')!
    expect(within(row).getByText('Nguyễn Văn An (giả lập)')).toBeInTheDocument()
    expect(within(row).getByText('Nam · 12/03/1985')).toBeInTheDocument()
    expect(within(row).getByText('0790******23')).toBeInTheDocument()
    expect(within(row).getByText('090*****01')).toBeInTheDocument()
    expect(screen.queryByRole('columnheader', { name: 'Đơn vị gửi mẫu' })).not.toBeInTheDocument()
    expect(screen.queryByRole('combobox', { name: 'Lọc theo đơn vị gửi mẫu' })).not.toBeInTheDocument()
    expect(screen.getByRole('button', { name: /Lập phiếu/ })).toBeInTheDocument()
    // Mặc định chỉ hiện phiếu chưa hủy.
    expect(calls.find((c) => c.path === BASE)!.search).toContain('state=Active')

    // Menu tài khoản không có Việc kiểm thử của tôi (việc của nhân viên bệnh viện).
    await user.click(screen.getByRole('button', { name: 'Tài khoản' }))
    expect(await screen.findByRole('menuitem', { name: /Tài khoản của tôi/ })).toBeInTheDocument()
    expect(screen.queryByRole('menuitem', { name: /Việc kiểm thử của tôi/ })).not.toBeInTheDocument()

    // Không gọi API nào ngoài phần của tài khoản đơn vị.
    expect(outsideUnitScope(calls)).toEqual([])
  })

  it('lập phiếu: 12 mục theo mẫu, ngày sinh gõ số liền nhau, tôn giáo Khác ghi rõ; lưu xong mở phiếu vừa lập', { timeout: 30_000 }, async () => {
    const saved = { ...registration, id: 'p-9', number: 'CLS-2026-000009', religion: 'Cao Đài', educationLevel: null, healthInsuranceNumber: null, occupation: null }
    const { calls } = mockApi(unitRoutes({ [`POST ${BASE}`]: saved }))
    const { router } = renderApp('/gui-mau-cls/phieu/tao-moi')
    const user = userEvent.setup()

    expect(await screen.findByRole('heading', { name: 'Lập phiếu đăng ký' })).toBeInTheDocument()
    expect(screen.getByText(/Đơn vị gửi mẫu: Phòng khám Minh Họa \(giả lập\)\./)).toBeInTheDocument()

    // Bấm Lưu khi chưa nhập: báo đủ 7 mục bắt buộc của mẫu, không gửi lên máy chủ.
    await user.click(screen.getByRole('button', { name: /Lưu phiếu/ }))
    expect(await screen.findByText('Nhập họ và tên.')).toBeInTheDocument()
    expect(screen.getByText('Chọn giới tính.')).toBeInTheDocument()
    expect(screen.getByText('Nhập ngày sinh.')).toBeInTheDocument()
    expect(screen.getByText('Chọn dân tộc.')).toBeInTheDocument()
    expect(screen.getByText('Chọn tôn giáo.')).toBeInTheDocument()
    expect(screen.getByText('Nhập địa chỉ thường trú.')).toBeInTheDocument()
    expect(screen.getByText('Nhập số điện thoại liên lạc.')).toBeInTheDocument()
    expect(calls.some((c) => c.method === 'POST' && c.path === BASE)).toBe(false)

    await user.type(screen.getByLabelText(/1\. Họ và tên/), 'Nguyễn Văn An (giả lập)')
    await user.click(screen.getByRole('radio', { name: 'Nam' }))
    const birth = screen.getByLabelText(/3\. Ngày sinh/)
    await user.type(birth, '12031985')
    expect(birth).toHaveValue('12/03/1985')
    await user.click(within(screen.getByRole('radiogroup', { name: 'Dân tộc' })).getByRole('radio', { name: 'Kinh' }))
    // Tôn giáo Khác: hiện ô ghi rõ, bắt buộc nhập.
    const religion = screen.getByRole('radiogroup', { name: 'Tôn giáo' })
    expect(within(religion).getAllByRole('radio').map((r) => r.closest('label')!.textContent)).toEqual(['Phật giáo', 'Không', 'Thiên chúa giáo', 'Khác'])
    await user.click(within(religion).getByRole('radio', { name: 'Khác' }))
    await user.type(await screen.findByRole('textbox', { name: 'Tôn giáo khác, ghi rõ' }), 'Cao Đài')
    // Số căn cước không khớp giới tính (số thứ 4 là 1: nữ sinh thế kỷ 20): báo ngay.
    const idNumber = screen.getByLabelText(/7\. Số căn cước/)
    await user.type(idNumber, '079185000123')
    expect(await screen.findByText('Số CCCD không khớp với giới tính.')).toBeInTheDocument()
    await user.clear(idNumber)
    await user.type(idNumber, '079085000123')
    await waitFor(() => expect(screen.queryByText('Số CCCD không khớp với giới tính.')).not.toBeInTheDocument())
    await user.type(screen.getByLabelText(/10\. Địa chỉ thường trú/), '12 Đường Số 1, Phường Giả Lập')
    await user.type(screen.getByLabelText(/12\. Số điện thoại liên lạc/), '0900000001')

    await user.click(screen.getByRole('button', { name: /Lưu phiếu/ }))

    // Lưu xong mở phiếu vừa lập bằng dữ liệu máy chủ trả về, không tải lại (mỗi lần tải chi tiết có ghi nhật ký).
    expect(await screen.findByRole('heading', { name: 'Phiếu CLS-2026-000009' })).toBeInTheDocument()
    expect(router.state.location.pathname).toBe('/gui-mau-cls/phieu/p-9')
    expect(calls.find((c) => c.method === 'POST' && c.path === BASE)!.body).toEqual({
      fullName: 'Nguyễn Văn An (giả lập)',
      gender: 'Male',
      dateOfBirth: '1985-03-12',
      ethnicity: 'Kinh',
      religion: 'Cao Đài',
      educationLevel: null,
      citizenId: '079085000123',
      healthInsuranceNumber: null,
      occupation: null,
      permanentAddress: '12 Đường Số 1, Phường Giả Lập',
      currentAddress: null,
      phoneNumber: '0900000001',
    })
    expect(calls.some((c) => c.method === 'GET' && c.path === `${BASE}/p-9`)).toBe(false)
    expect(outsideUnitScope(calls)).toEqual([])
  })

  it('máy chủ từ chối khi lưu (đơn vị vừa bị ngưng dùng): báo lý do, giữ nguyên dữ liệu đã nhập', { timeout: 20_000 }, async () => {
    mockApi(
      unitRoutes({
        [`GET ${BASE}/p-1`]: registration,
        [`PUT ${BASE}/p-1`]: () =>
          problem(422, 'Đơn vị gửi mẫu đã ngưng dùng, không lập được phiếu mới. Liên hệ bệnh viện.', { code: 'samples.unit_inactive' }),
      }),
    )
    renderApp('/gui-mau-cls/phieu/p-1/sua')
    const user = userEvent.setup()

    expect(await screen.findByRole('heading', { name: 'Sửa phiếu CLS-2026-000001' })).toBeInTheDocument()
    // Form mở sẵn dữ liệu của phiếu.
    expect(screen.getByLabelText(/1\. Họ và tên/)).toHaveValue('Nguyễn Văn An (giả lập)')
    expect(screen.getByLabelText(/3\. Ngày sinh/)).toHaveValue('12/03/1985')
    expect(screen.getByRole('radio', { name: 'Nam' })).toBeChecked()
    expect(within(screen.getByRole('radiogroup', { name: 'Tôn giáo' })).getByRole('radio', { name: 'Không' })).toBeChecked()
    expect(screen.getByLabelText(/8\. Mã thẻ Bảo hiểm y tế/)).toHaveValue('DN4797912345678')

    await user.click(screen.getByRole('button', { name: /Lưu thay đổi/ }))

    expect(await screen.findByText('Đơn vị gửi mẫu đã ngưng dùng, không lập được phiếu mới. Liên hệ bệnh viện.')).toBeInTheDocument()
    expect(screen.getByLabelText(/1\. Họ và tên/)).toHaveValue('Nguyễn Văn An (giả lập)')
  })

  it('trang sửa của phiếu không sửa được (đã hủy, hoặc máy chủ báo không được sửa): báo lý do, không mở form', async () => {
    mockApi(
      unitRoutes({
        [`GET ${BASE}/p-1`]: {
          ...registration,
          isCancelled: true,
          cancelledAtUtc: '2026-12-12T03:00:00Z',
          cancelledByName: 'Đơn vị gửi mẫu Demo',
          cancelReason: 'Lập trùng phiếu',
          canEdit: false,
          canCancel: false,
        },
        [`GET ${BASE}/p-2`]: { ...registration, id: 'p-2', number: 'CLS-2026-000002', canEdit: false },
      }),
    )
    const { router } = renderApp('/gui-mau-cls/phieu/p-1/sua')

    expect(await screen.findByRole('heading', { name: 'Sửa phiếu CLS-2026-000001' })).toBeInTheDocument()
    expect(await screen.findByText('Phiếu đã hủy, không sửa được.')).toBeInTheDocument()
    expect(screen.queryByLabelText(/1\. Họ và tên/)).not.toBeInTheDocument()
    expect(screen.queryByRole('button', { name: /Lưu thay đổi/ })).not.toBeInTheDocument()

    await router.navigate('/gui-mau-cls/phieu/p-2/sua')
    expect(await screen.findByRole('heading', { name: 'Sửa phiếu CLS-2026-000002' })).toBeInTheDocument()
    expect(await screen.findByText('Phiếu này không sửa được bằng tài khoản đang đăng nhập.')).toBeInTheDocument()
    expect(screen.queryByLabelText(/1\. Họ và tên/)).not.toBeInTheDocument()
    expect(screen.queryByRole('button', { name: /Lưu thay đổi/ })).not.toBeInTheDocument()
  })

  it('xem phiếu: đủ 12 mục, in theo mẫu; hủy phiếu phải ghi lý do, phiếu đã hủy không còn nút Sửa, Hủy', { timeout: 20_000 }, async () => {
    const cancelled: SampleRegistration = {
      ...registration,
      isCancelled: true,
      cancelledAtUtc: '2026-12-12T03:00:00Z',
      cancelledByName: 'Đơn vị gửi mẫu Demo',
      cancelReason: 'Lập trùng phiếu',
      canEdit: false,
      canCancel: false,
    }
    const { calls } = mockApi(
      unitRoutes({
        [`GET ${BASE}/p-1`]: registration,
        [`POST ${BASE}/p-1/cancel`]: cancelled,
        [`GET ${BASE}/p-1/pdf`]: () => new Response('PDF-gia-lap', { headers: { 'Content-Type': 'application/pdf' } }),
      }),
    )
    URL.createObjectURL = () => 'blob:phieu-dang-ky'
    URL.revokeObjectURL = () => undefined
    renderApp('/gui-mau-cls/phieu/p-1')
    const user = userEvent.setup()

    expect(await screen.findByRole('heading', { name: 'Phiếu CLS-2026-000001' })).toBeInTheDocument()
    // Chi tiết hiện đủ số căn cước, số điện thoại (danh sách thì che).
    const row = (label: string) => screen.getByText(label).closest('.ant-descriptions-item')!
    expect(row('1. Họ và tên')).toHaveTextContent('Nguyễn Văn An (giả lập)')
    expect(row('3. Ngày sinh')).toHaveTextContent('12/03/1985')
    expect(row('7. Số căn cước/số hộ chiếu')).toHaveTextContent('079085000123')
    expect(row('11. Chỗ ở hiện nay')).toHaveTextContent('—')
    expect(row('12. Số điện thoại liên lạc')).toHaveTextContent('0900000001')
    expect(row('Đơn vị gửi mẫu')).toHaveTextContent('DV01 – Phòng khám Minh Họa (giả lập)')
    expect(screen.getByText(/Ghi số phiếu CLS-2026-000001 kèm mẫu gửi tới bệnh viện/)).toBeInTheDocument()

    // Hủy phiếu: chưa ghi lý do thì chưa bấm được.
    await user.click(screen.getByRole('button', { name: /Hủy phiếu/ }))
    const dialog = await screen.findByRole('dialog', { name: 'Hủy phiếu CLS-2026-000001' })
    const confirm = within(dialog).getByRole('button', { name: 'Hủy phiếu' })
    expect(confirm).toBeDisabled()
    await user.type(within(dialog).getByRole('textbox', { name: 'Lý do hủy' }), '  Lập trùng phiếu ')
    await user.click(confirm)

    expect(await screen.findByText(/Phiếu đã hủy lúc .* bởi Đơn vị gửi mẫu Demo\./)).toBeInTheDocument()
    expect(screen.getByText('Lý do: Lập trùng phiếu')).toBeInTheDocument()
    expect(calls.find((c) => c.method === 'POST' && c.path === `${BASE}/p-1/cancel`)!.body).toEqual({ reason: 'Lập trùng phiếu' })
    expect(screen.queryByRole('button', { name: /Sửa/ })).not.toBeInTheDocument()
    expect(screen.queryByRole('button', { name: /Hủy phiếu/ })).not.toBeInTheDocument()

    // In phiếu (phiếu đã hủy vẫn in được, bản in ghi đã hủy): PDF theo mẫu tải có xác thực khi mở, có nút tải về.
    await user.click(screen.getByRole('button', { name: /In phiếu/ }))
    expect(await screen.findByTitle('Phiếu đăng ký CLS-2026-000001')).toHaveAttribute('src', 'blob:phieu-dang-ky')
    const pdf = screen.getByRole('dialog', { name: 'Phiếu đăng ký CLS-2026-000001' })
    expect(within(pdf).getByRole('button', { name: /Tải PDF/ }).closest('a')).toHaveAttribute('download', 'CLS-2026-000001.pdf')
    expect(calls.filter((c) => c.path === `${BASE}/p-1/pdf`)).toHaveLength(1)
    // Cả lượt xem, hủy, in chỉ tải chi tiết phiếu một lần (mỗi lần tải có ghi nhật ký người xem).
    expect(calls.filter((c) => c.method === 'GET' && c.path === `${BASE}/p-1`)).toHaveLength(1)
    expect(outsideUnitScope(calls)).toEqual([])
  })

  it('trình duyệt không hiện được PDF trong trang (điện thoại): hộp in phiếu nhắc tải file thay cho khung trống, vẫn có nút Tải PDF', { timeout: 20_000 }, async () => {
    mockApi(
      unitRoutes({
        [`GET ${BASE}/p-1`]: registration,
        [`GET ${BASE}/p-1/pdf`]: () => new Response('PDF-gia-lap', { headers: { 'Content-Type': 'application/pdf' } }),
      }),
    )
    URL.createObjectURL = () => 'blob:phieu-dang-ky'
    URL.revokeObjectURL = () => undefined
    Object.defineProperty(navigator, 'pdfViewerEnabled', { value: false, configurable: true })
    try {
      renderApp('/gui-mau-cls/phieu/p-1')
      const user = userEvent.setup()

      await user.click(await screen.findByRole('button', { name: /In phiếu/ }))
      const pdf = await screen.findByRole('dialog', { name: 'Phiếu đăng ký CLS-2026-000001' })
      expect(await within(pdf).findByText('Trình duyệt trên thiết bị này không hiện được PDF ngay trong trang.')).toBeInTheDocument()
      expect(within(pdf).getByText(/Bấm Tải PDF để tải file về máy/)).toBeInTheDocument()
      // Không còn khung xem trống.
      expect(screen.queryByTitle('Phiếu đăng ký CLS-2026-000001')).not.toBeInTheDocument()
      expect(within(pdf).getByRole('button', { name: /Tải PDF/ }).closest('a')).toHaveAttribute('download', 'CLS-2026-000001.pdf')
    } finally {
      Reflect.deleteProperty(navigator, 'pdfViewerEnabled')
    }
  })

  it('đơn vị đã ngưng gửi mẫu: vẫn xem được phiếu cũ, không có nút Lập phiếu, mở trang lập phiếu thì báo lý do', async () => {
    const stopped: SampleContext = { canRegister: false, canReadAll: false, canManage: false, unit: { ...unit, isActive: false } }
    mockApi(unitRoutes({ [`GET ${BASE}/context`]: stopped }))
    const { router } = renderApp('/gui-mau-cls/phieu')

    expect(await screen.findByText(/Đơn vị Phòng khám Minh Họa \(giả lập\) đã ngưng gửi mẫu/)).toBeInTheDocument()
    expect(await screen.findByRole('link', { name: 'CLS-2026-000001' })).toBeInTheDocument()
    expect(screen.queryByRole('button', { name: /Lập phiếu/ })).not.toBeInTheDocument()

    await router.navigate('/gui-mau-cls/phieu/tao-moi')
    expect(await screen.findByRole('heading', { name: 'Lập phiếu đăng ký' })).toBeInTheDocument()
    expect(await screen.findByText(/Đơn vị Phòng khám Minh Họa \(giả lập\) đã ngưng gửi mẫu/)).toBeInTheDocument()
    expect(screen.queryByRole('button', { name: /Lưu phiếu/ })).not.toBeInTheDocument()
  })

  it('điện thoại: mỗi phiếu một dòng bấm được thay cho bảng', async () => {
    const original = window.matchMedia
    window.matchMedia = ((query: string) => ({ ...original(query), matches: false })) as typeof window.matchMedia
    try {
      mockApi(unitRoutes({ [`GET ${BASE}`]: paged([listItem(), listItem({ id: 'p-2', number: 'CLS-2026-000002', fullName: 'Trần Thị Bình (giả lập)', gender: 'Female', isCancelled: true })]) }))
      renderApp('/gui-mau-cls/phieu')

      const list = await screen.findByRole('list', { name: 'Danh sách phiếu đăng ký' })
      const items = await within(list).findAllByRole('listitem')
      expect(items).toHaveLength(2)
      expect(within(items[0]).getByRole('link')).toHaveAttribute('href', '/gui-mau-cls/phieu/p-1')
      expect(items[0]).toHaveTextContent('Nguyễn Văn An (giả lập)')
      expect(items[0]).toHaveTextContent('CLS-2026-000001')
      expect(within(items[1]).getByText('Đã hủy')).toBeInTheDocument()
      expect(screen.queryByRole('table')).not.toBeInTheDocument()
    } finally {
      window.matchMedia = original
    }
  })

  it('Tài khoản của tôi: có đơn vị gửi mẫu và đổi mật khẩu; không có chữ ký mẫu, thông báo của bệnh viện', async () => {
    const { calls } = mockApi(unitRoutes())
    renderApp('/tai-khoan')

    expect(await screen.findByRole('heading', { name: 'Tài khoản của tôi' })).toBeInTheDocument()
    expect(await screen.findByText('Phòng khám Minh Họa (giả lập) (DV01)')).toBeInTheDocument()
    expect(screen.getByRole('button', { name: 'Đổi mật khẩu' })).toBeInTheDocument()
    expect(screen.queryByText('Khoa/phòng chính')).not.toBeInTheDocument()
    expect(screen.queryByText('Chữ ký mẫu')).not.toBeInTheDocument()
    expect(screen.queryByText('Thông báo trên điện thoại')).not.toBeInTheDocument()
    expect(outsideUnitScope(calls)).toEqual([])
  })

  it('trang của nhân viên bệnh viện: không mở được (403), không gọi API của trang đó', async () => {
    const { calls } = mockApi(unitRoutes())
    renderApp('/phieu-dong-thuan')

    expect(await screen.findByText(/không có quyền/i)).toBeInTheDocument()
    expect(outsideUnitScope(calls)).toEqual([])
  })

  it('Hỗ trợ: chỉ có phần Gửi mẫu cận lâm sàng; nút Hướng dẫn của mọi trang mở trong phần này', async () => {
    mockApi(unitRoutes())
    const { router } = renderApp('/ho-tro')

    const toc = await screen.findByRole('navigation', { name: 'Mục lục hướng dẫn' })
    expect(within(toc).getByRole('link', { name: '18. Gửi mẫu cận lâm sàng' })).toHaveAttribute('aria-current', 'page')
    expect(within(toc).getByRole('link', { name: /^18\.2\. / })).toHaveAttribute('href', '/ho-tro?muc=18.2')
    expect(within(toc).queryByRole('link', { name: /Quản trị hệ thống/ })).not.toBeInTheDocument()
    expect(within(toc).queryByRole('link', { name: 'Giới thiệu, mục lục' })).not.toBeInTheDocument()
    expect(screen.getByRole('heading', { name: '18. Gửi mẫu cận lâm sàng' })).toBeInTheDocument()
    // Chỉ có một phần: không có nút sang phần trước, phần sau.
    expect(screen.queryByRole('navigation', { name: 'Phần trước, phần sau' })).not.toBeInTheDocument()

    await router.navigate('/tai-khoan')
    expect(await screen.findByRole('link', { name: /Hướng dẫn/ })).toHaveAttribute('href', '/ho-tro?muc=18.1')
    await router.navigate('/gui-mau-cls/phieu/tao-moi')
    await waitFor(() => expect(screen.getByRole('link', { name: /Hướng dẫn/ })).toHaveAttribute('href', '/ho-tro?muc=18.2'))
  })
})

describe('Gửi mẫu CLS: bệnh viện', () => {
  const hospitalRoutes = (overrides: Record<string, unknown> = {}) => ({
    ...baseRoutes(receiverSession()),
    [`GET ${BASE}/context`]: hospitalContext,
    [`GET ${BASE}`]: paged([listItem(), listItem({ id: 'p-2', number: 'CLS-2026-000002', sampleUnitId: otherUnit.id, sampleUnitCode: otherUnit.code, sampleUnitName: otherUnit.name })]),
    'GET /api/v1/sample-units': units,
    ...overrides,
  })

  it('danh sách mọi đơn vị, lọc theo đơn vị, tìm theo từ khóa; xuất Excel theo đúng bộ lọc; không có nút Lập phiếu', { timeout: 30_000 }, async () => {
    const { calls } = mockApi(
      hospitalRoutes({
        [`GET ${BASE}/export`]: () =>
          new Response('XLSX-gia-lap', {
            headers: {
              'Content-Type': 'application/vnd.openxmlformats-officedocument.spreadsheetml.sheet',
              'Content-Disposition': 'attachment; filename="phieu-dang-ky-gui-mau-20261212-0900.xlsx"',
            },
          }),
      }),
    )
    URL.createObjectURL = () => 'blob:danh-sach'
    URL.revokeObjectURL = () => undefined
    renderApp('/gui-mau-cls/phieu')
    const user = userEvent.setup()

    expect(await screen.findByRole('heading', { name: 'Phiếu đăng ký gửi mẫu' })).toBeInTheDocument()
    const first = (await screen.findByRole('link', { name: 'CLS-2026-000001' })).closest('tr')!
    expect(within(first).getByText('DV01 – Phòng khám Minh Họa (giả lập)')).toBeInTheDocument()
    expect(within(screen.getByRole('link', { name: 'CLS-2026-000002' }).closest('tr')!).getByText('DV02 – Phòng xét nghiệm Ví Dụ (giả lập)')).toBeInTheDocument()
    expect(screen.queryByRole('button', { name: /Lập phiếu/ })).not.toBeInTheDocument()

    // Lọc theo đơn vị (đơn vị ngưng dùng vẫn chọn được để xem phiếu cũ).
    await user.click(screen.getByRole('combobox', { name: 'Lọc theo đơn vị gửi mẫu' }))
    await user.click(await screen.findByTitle('DV02 – Phòng xét nghiệm Ví Dụ (giả lập) (ngưng dùng)'))
    await waitFor(() => expect(calls.some((c) => c.path === BASE && c.search.includes('unitId=dv-2'))).toBe(true))

    await user.type(screen.getByRole('searchbox', { name: 'Tìm phiếu' }), ' an nguyen {Enter}')
    await waitFor(() => expect(calls.some((c) => c.path === BASE && c.search.includes('keyword=an+nguyen'))).toBe(true))
    const lastSearch = calls.filter((c) => c.path === BASE).at(-1)!.search
    expect(lastSearch).toContain('unitId=dv-2')
    expect(lastSearch).toContain('state=Active')
    expect(lastSearch).toContain('page=1')

    await user.click(screen.getByRole('button', { name: /Xuất Excel/ }))
    await waitFor(() => expect(calls.some((c) => c.path === `${BASE}/export`)).toBe(true))
    const exported = calls.find((c) => c.path === `${BASE}/export`)!.search
    expect(exported).toContain('unitId=dv-2')
    expect(exported).toContain('keyword=an+nguyen')
    expect(exported).toContain('state=Active')
    // Xuất mọi phiếu khớp bộ lọc, không theo trang đang xem.
    expect(exported).not.toContain('page')
  })

  it('in các phiếu theo bộ lọc; quá 200 phiếu thì không in được, phải lọc hẹp hơn', { timeout: 20_000 }, async () => {
    let total = 201
    const { calls } = mockApi(
      hospitalRoutes({
        [`GET ${BASE}`]: () => paged([listItem()], total),
        [`GET ${BASE}/pdf`]: () => new Response('PDF-gia-lap', { headers: { 'Content-Type': 'application/pdf' } }),
      }),
    )
    URL.createObjectURL = () => 'blob:cac-phieu'
    URL.revokeObjectURL = () => undefined
    renderApp('/gui-mau-cls/phieu')
    const user = userEvent.setup()

    const print = await screen.findByRole('button', { name: /In các phiếu/ })
    await screen.findByRole('link', { name: 'CLS-2026-000001' })
    expect(print).toBeDisabled()
    expect(print).toHaveAttribute('title', expect.stringContaining('tối đa 200 phiếu'))

    // Chọn xem cả phiếu đã hủy: danh sách tải lại, còn 2 phiếu thì in được.
    total = 2
    await user.click(screen.getByRole('combobox', { name: 'Lọc theo trạng thái' }))
    await user.click(await screen.findByTitle('Đã hủy'))
    await waitFor(() => expect(screen.getByRole('button', { name: /In các phiếu/ })).toBeEnabled())
    await user.click(screen.getByRole('button', { name: /In các phiếu/ }))

    expect(await screen.findByTitle('In 2 phiếu đăng ký theo bộ lọc')).toHaveAttribute('src', 'blob:cac-phieu')
    expect(calls.find((c) => c.path === `${BASE}/pdf`)!.search).toBe('?state=Cancelled')
  })

  it('bộ phận nhận mẫu hủy được phiếu lập nhầm của đơn vị, không sửa được', async () => {
    mockApi(hospitalRoutes({ [`GET ${BASE}/p-1`]: { ...registration, canEdit: false, canCancel: true } }))
    renderApp('/gui-mau-cls/phieu/p-1')

    expect(await screen.findByRole('heading', { name: 'Phiếu CLS-2026-000001' })).toBeInTheDocument()
    expect(screen.getByRole('button', { name: /Hủy phiếu/ })).toBeInTheDocument()
    expect(screen.queryByRole('button', { name: /Sửa/ })).not.toBeInTheDocument()
    expect(screen.queryByRole('button', { name: /Lập phiếu khác/ })).not.toBeInTheDocument()
  })

  it('trang lập phiếu chỉ dành cho tài khoản đơn vị gửi mẫu', async () => {
    mockApi(hospitalRoutes())
    renderApp('/gui-mau-cls/phieu/tao-moi')

    expect(await screen.findByText(/không có quyền/i)).toBeInTheDocument()
    expect(screen.queryByRole('heading', { name: 'Lập phiếu đăng ký' })).not.toBeInTheDocument()
  })

  it('đơn vị gửi mẫu: thêm đơn vị (mã viết hoa), sửa để ngưng dùng', { timeout: 30_000 }, async () => {
    const { calls } = mockApi(
      hospitalRoutes({
        'POST /api/v1/sample-units': (call: ApiCall) => ({ ...units[0], id: 'dv-3', ...(call.body as object), accountCount: 0 }),
        'PUT /api/v1/sample-units/dv-1': (call: ApiCall) => ({ ...units[0], ...(call.body as object) }),
      }),
    )
    renderApp('/gui-mau-cls/don-vi')
    const user = userEvent.setup()

    expect(await screen.findByRole('heading', { name: 'Đơn vị gửi mẫu' })).toBeInTheDocument()
    const row = (await screen.findByText('DV01')).closest('tr')!
    expect(within(row).getByText('Phòng khám Minh Họa (giả lập)')).toBeInTheDocument()
    expect(within(row).getByText('Đang dùng')).toBeInTheDocument()
    expect(within(screen.getByText('DV02').closest('tr')!).getByText('Ngưng dùng')).toBeInTheDocument()

    await user.click(screen.getByRole('button', { name: /Thêm đơn vị/ }))
    const dialog = await screen.findByRole('dialog', { name: 'Thêm đơn vị gửi mẫu' })
    await user.type(within(dialog).getByLabelText('Mã đơn vị'), 'dv03')
    expect(within(dialog).getByLabelText('Mã đơn vị')).toHaveValue('DV03')
    await user.type(within(dialog).getByLabelText('Tên đơn vị'), ' Phòng khám Thử Nghiệm (giả lập) ')
    await user.click(within(dialog).getByRole('button', { name: 'Lưu' }))
    await waitFor(() => expect(calls.some((c) => c.method === 'POST' && c.path === '/api/v1/sample-units')).toBe(true))
    expect(calls.find((c) => c.method === 'POST' && c.path === '/api/v1/sample-units')!.body).toEqual({
      code: 'DV03',
      name: 'Phòng khám Thử Nghiệm (giả lập)',
      note: null,
      isActive: true,
    })
    await waitFor(() => expect(screen.queryByRole('dialog', { name: 'Thêm đơn vị gửi mẫu' })).not.toBeInTheDocument())

    await user.click(within(row).getByRole('button', { name: /Sửa/ }))
    const edit = await screen.findByRole('dialog', { name: 'Sửa đơn vị DV01' })
    expect(within(edit).getByLabelText('Tên đơn vị')).toHaveValue('Phòng khám Minh Họa (giả lập)')
    await user.click(within(edit).getByRole('switch', { name: 'Đang dùng' }))
    await user.click(within(edit).getByRole('button', { name: 'Lưu' }))
    await waitFor(() => expect(calls.some((c) => c.method === 'PUT')).toBe(true))
    expect(calls.find((c) => c.method === 'PUT')!.body).toEqual({
      code: 'DV01',
      name: 'Phòng khám Minh Họa (giả lập)',
      note: 'Hợp đồng mẫu (giả lập)',
      isActive: false,
    })
  })

  it('người chỉ có quyền xem: thấy danh mục đơn vị, không có nút thêm, sửa', async () => {
    mockApi({
      ...hospitalRoutes(),
      ...baseRoutes(receiverSession([Permissions.SamplesRead, Permissions.LeaveRequest])),
    })
    renderApp('/gui-mau-cls/don-vi')

    expect(await screen.findByText('DV01')).toBeInTheDocument()
    expect(screen.queryByRole('button', { name: /Thêm đơn vị/ })).not.toBeInTheDocument()
    expect(screen.queryByRole('button', { name: /Sửa/ })).not.toBeInTheDocument()
  })
})

describe('Quản trị người dùng: tài khoản đơn vị gửi mẫu', () => {
  const unitRole = {
    id: 'r-unit',
    code: 'SAMPLE_UNIT',
    name: 'Đơn vị gửi mẫu CLS',
    description: 'Tài khoản của đơn vị gửi mẫu',
    isSystem: true,
    isAdministrator: false,
    isLocked: true,
    permissions: [Permissions.SamplesRegister, Permissions.AccessRemote],
  }
  const account = {
    id: 'u-donvi',
    userName: 'donvi.demo',
    fullName: 'Đơn vị gửi mẫu Demo',
    title: null,
    departmentId: null,
    departmentName: null,
    sampleUnitName: unit.name,
    roleNames: ['Đơn vị gửi mẫu CLS'],
    isActive: true,
    isLockedOut: false,
    lastLoginAtUtc: null,
  }
  const adminRoutes = (overrides: Record<string, unknown> = {}) => ({
    ...baseRoutes(adminSession()),
    'GET /api/v1/users': { items: [account], page: 1, pageSize: 20, totalCount: 1, totalPages: 1 },
    'GET /api/v1/departments': departments,
    'GET /api/v1/roles': [...roles, unitRole],
    'GET /api/v1/sample-units': units,
    ...overrides,
  })

  it('thêm tài khoản: chọn vai trò Đơn vị gửi mẫu CLS thì chọn đơn vị thay cho khoa/phòng; không gán thêm vai trò khác', { timeout: 40_000 }, async () => {
    const { calls } = mockApi(adminRoutes({ 'POST /api/v1/users': { id: 'u-moi' } }))
    renderApp('/quan-tri/nguoi-dung')
    const user = userEvent.setup()

    // Danh sách: tài khoản đơn vị ghi tên đơn vị ở cột khoa/phòng.
    const row = (await screen.findByText('donvi.demo')).closest('tr')!
    expect(within(row).getByText('Đơn vị gửi mẫu: Phòng khám Minh Họa (giả lập)')).toBeInTheDocument()

    await user.click(screen.getByRole('button', { name: /Thêm người dùng/ }))
    const dialog = await screen.findByRole('dialog')
    await waitFor(() => expect(within(dialog).getByLabelText('Tên đăng nhập')).toBeInTheDocument())
    expect(within(dialog).getByRole('combobox', { name: 'Khoa/phòng chính' })).toBeInTheDocument()
    expect(within(dialog).queryByRole('combobox', { name: 'Đơn vị gửi mẫu' })).not.toBeInTheDocument()

    await user.type(within(dialog).getByLabelText('Tên đăng nhập'), 'donvi.moi')
    await user.type(within(dialog).getByLabelText('Họ tên'), 'Nhân viên đơn vị (giả lập)')
    await user.type(within(dialog).getByLabelText('Mật khẩu ban đầu'), 'Thu-nghiem#2026')
    await user.click(within(dialog).getByRole('combobox', { name: 'Vai trò' }))
    await user.click(await screen.findByTitle('Đơn vị gửi mẫu CLS'))

    // Chọn vai trò đơn vị: ô khoa/phòng ẩn, ô đơn vị gửi mẫu hiện và bắt buộc.
    const unitSelect = await within(dialog).findByRole('combobox', { name: 'Đơn vị gửi mẫu' })
    expect(within(dialog).queryByRole('combobox', { name: 'Khoa/phòng chính' })).not.toBeInTheDocument()
    expect(within(dialog).queryByRole('combobox', { name: 'Khoa/phòng khác' })).not.toBeInTheDocument()

    // Gán thêm vai trò khác: báo ngay.
    await user.click(await screen.findByTitle('Bác sĩ'))
    await user.click(within(dialog).getByRole('button', { name: 'Lưu' }))
    expect(await within(dialog).findByText(/chỉ có vai trò Đơn vị gửi mẫu CLS/)).toBeInTheDocument()
    expect(within(dialog).getByText('Chọn đơn vị gửi mẫu của tài khoản.')).toBeInTheDocument()
    expect(calls.some((c) => c.method === 'POST' && c.path === '/api/v1/users')).toBe(false)
    await user.click(within(within(dialog).getByTitle('Bác sĩ')).getByRole('img', { name: 'close', hidden: true }))

    // Đơn vị đã ngưng dùng không chọn được cho tài khoản mới.
    await user.click(unitSelect)
    const option = await screen.findByTitle('DV01 – Phòng khám Minh Họa (giả lập)')
    expect(screen.queryByTitle(/DV02/)).not.toBeInTheDocument()
    await user.click(option)
    await user.click(within(dialog).getByRole('button', { name: 'Lưu' }))

    await waitFor(() => expect(calls.some((c) => c.method === 'POST' && c.path === '/api/v1/users')).toBe(true))
    expect(calls.find((c) => c.method === 'POST' && c.path === '/api/v1/users')!.body).toMatchObject({
      userName: 'donvi.moi',
      fullName: 'Nhân viên đơn vị (giả lập)',
      departmentId: null,
      additionalDepartmentIds: [],
      sampleUnitId: 'dv-1',
      roleIds: ['r-unit'],
    })
  })

  const accountDetail = {
    id: 'u-donvi',
    userName: 'donvi.demo',
    fullName: 'Đơn vị gửi mẫu Demo',
    email: null,
    phoneNumber: null,
    title: null,
    departmentId: null,
    departmentName: null,
    additionalDepartments: [],
    smartCaUserId: null,
    roles: [{ id: 'r-unit', code: 'SAMPLE_UNIT', name: 'Đơn vị gửi mẫu CLS' }],
    isActive: true,
    isLockedOut: false,
    lockoutEndUtc: null,
    mustChangePassword: false,
    lastLoginAtUtc: null,
    createdAtUtc: '2026-12-01T00:00:00Z',
    sampleUnitId: otherUnit.id,
    sampleUnitName: otherUnit.name,
  }

  it('sửa tài khoản của đơn vị đã ngưng dùng: vẫn hiện tên đơn vị đang gán, không chọn lại được; đổi sang đơn vị đang dùng', { timeout: 30_000 }, async () => {
    const { calls } = mockApi(adminRoutes({ 'GET /api/v1/users/u-donvi': accountDetail, 'PUT /api/v1/users/u-donvi': accountDetail }))
    renderApp('/quan-tri/nguoi-dung')
    const user = userEvent.setup()

    const row = (await screen.findByText('donvi.demo')).closest('tr')!
    await user.click(within(row).getByRole('button', { name: /Sửa/ }))
    const dialog = await screen.findByRole('dialog')
    await waitFor(() => expect(within(dialog).getByLabelText('Họ tên')).toHaveValue('Đơn vị gửi mẫu Demo'))

    // Tài khoản đơn vị: ô đơn vị gửi mẫu thay cho khoa/phòng. Đơn vị đang gán đã ngưng dùng vẫn hiện đúng tên.
    const unitSelect = await within(dialog).findByRole('combobox', { name: 'Đơn vị gửi mẫu' })
    expect(within(dialog).queryByRole('combobox', { name: 'Khoa/phòng chính' })).not.toBeInTheDocument()
    expect(await within(dialog).findByText('DV02 – Phòng xét nghiệm Ví Dụ (giả lập) (ngưng dùng)')).toBeInTheDocument()

    // Đơn vị ngưng dùng (máy chủ không cho lưu) không chọn lại được; đổi sang đơn vị đang dùng.
    await user.click(unitSelect)
    const activeOption = await screen.findByTitle('DV01 – Phòng khám Minh Họa (giả lập)')
    const dropdown = activeOption.closest<HTMLElement>('.ant-select-dropdown')!
    expect(within(dropdown).getByTitle('DV02 – Phòng xét nghiệm Ví Dụ (giả lập) (ngưng dùng)').closest('.ant-select-item')).toHaveClass(
      'ant-select-item-option-disabled',
    )
    expect(activeOption.closest('.ant-select-item')).not.toHaveClass('ant-select-item-option-disabled')
    await user.click(activeOption)
    await user.click(within(dialog).getByRole('button', { name: 'Lưu' }))

    await waitFor(() => expect(calls.some((c) => c.method === 'PUT')).toBe(true))
    expect(calls.find((c) => c.method === 'PUT')!.body).toMatchObject({
      fullName: 'Đơn vị gửi mẫu Demo',
      departmentId: null,
      additionalDepartmentIds: [],
      sampleUnitId: 'dv-1',
      roleIds: ['r-unit'],
    })
  })

  it('đổi nhân viên thành tài khoản đơn vị, và ngược lại: chỉ gửi khoa/phòng hoặc đơn vị gửi mẫu, không gửi cả hai', { timeout: 40_000 }, async () => {
    const doctor = {
      ...accountDetail,
      id: 'u-bacsi',
      userName: 'bacsi.demo',
      fullName: 'Bác sĩ Demo',
      title: 'Bác sĩ',
      departmentId: 'd-noi',
      departmentName: 'Khoa Nội tổng hợp',
      additionalDepartments: [{ id: 'd-kkb', name: 'Khoa Khám bệnh' }],
      roles: [{ id: 'r-doctor', code: 'DOCTOR', name: 'Bác sĩ' }],
      sampleUnitId: null,
      sampleUnitName: null,
    }
    const { calls } = mockApi(
      adminRoutes({
        'GET /api/v1/users': {
          items: [account, { ...account, id: 'u-bacsi', userName: 'bacsi.demo', fullName: 'Bác sĩ Demo', title: 'Bác sĩ', departmentId: 'd-noi', departmentName: 'Khoa Nội tổng hợp', sampleUnitName: null, roleNames: ['Bác sĩ'] }],
          page: 1,
          pageSize: 20,
          totalCount: 2,
          totalPages: 1,
        },
        'GET /api/v1/users/u-bacsi': doctor,
        'PUT /api/v1/users/u-bacsi': doctor,
        'GET /api/v1/users/u-donvi': { ...accountDetail, sampleUnitId: unit.id, sampleUnitName: unit.name },
        'PUT /api/v1/users/u-donvi': accountDetail,
      }),
    )
    renderApp('/quan-tri/nguoi-dung')
    const user = userEvent.setup()
    const lastPut = (path: string) => calls.filter((c) => c.method === 'PUT' && c.path === path).at(-1)?.body

    // Nhân viên có khoa chính và khoa khác đổi thành tài khoản đơn vị.
    await user.click(within((await screen.findByText('bacsi.demo')).closest('tr')!).getByRole('button', { name: /Sửa/ }))
    let dialog = await screen.findByRole('dialog')
    await waitFor(() => expect(within(dialog).getByLabelText('Họ tên')).toHaveValue('Bác sĩ Demo'))
    expect(within(dialog).getByTitle('Khoa Khám bệnh')).toBeInTheDocument()
    await user.click(within(within(dialog).getByTitle('Bác sĩ')).getByRole('img', { name: 'close', hidden: true }))
    await user.click(within(dialog).getByRole('combobox', { name: 'Vai trò' }))
    await user.click(await screen.findByTitle('Đơn vị gửi mẫu CLS'))
    const unitSelect = await within(dialog).findByRole('combobox', { name: 'Đơn vị gửi mẫu' })
    expect(within(dialog).queryByRole('combobox', { name: 'Khoa/phòng chính' })).not.toBeInTheDocument()
    await user.click(unitSelect)
    await user.click(await screen.findByTitle('DV01 – Phòng khám Minh Họa (giả lập)'))
    await user.click(within(dialog).getByRole('button', { name: 'Lưu' }))

    await waitFor(() => expect(lastPut('/api/v1/users/u-bacsi')).toBeDefined())
    expect(lastPut('/api/v1/users/u-bacsi')).toMatchObject({ departmentId: null, additionalDepartmentIds: [], sampleUnitId: 'dv-1', roleIds: ['r-unit'] })
    await waitFor(() => expect(screen.queryByRole('dialog')).not.toBeInTheDocument())

    // Tài khoản đơn vị đổi thành nhân viên: bỏ đơn vị gửi mẫu, chọn khoa/phòng.
    await user.click(within((await screen.findByText('donvi.demo')).closest('tr')!).getByRole('button', { name: /Sửa/ }))
    dialog = await screen.findByRole('dialog')
    await waitFor(() => expect(within(dialog).getByLabelText('Họ tên')).toHaveValue('Đơn vị gửi mẫu Demo'))
    expect(await within(dialog).findByText('DV01 – Phòng khám Minh Họa (giả lập)')).toBeInTheDocument()
    await user.click(within(within(dialog).getByTitle('Đơn vị gửi mẫu CLS')).getByRole('img', { name: 'close', hidden: true }))
    await user.click(within(dialog).getByRole('combobox', { name: 'Vai trò' }))
    await user.click(await screen.findByTitle('Bác sĩ'))
    const departmentSelect = await within(dialog).findByRole('combobox', { name: 'Khoa/phòng chính' })
    expect(within(dialog).queryByRole('combobox', { name: 'Đơn vị gửi mẫu' })).not.toBeInTheDocument()
    await user.click(departmentSelect)
    await user.click(await screen.findByTitle('Khoa Nội tổng hợp'))
    await user.click(within(dialog).getByRole('button', { name: 'Lưu' }))

    await waitFor(() => expect(lastPut('/api/v1/users/u-donvi')).toBeDefined())
    expect(lastPut('/api/v1/users/u-donvi')).toMatchObject({ departmentId: 'd-noi', additionalDepartmentIds: [], sampleUnitId: null, roleIds: ['r-doctor'] })
  })

  it('vai trò Đơn vị gửi mẫu CLS có quyền cố định, không sửa được', async () => {
    mockApi(
      adminRoutes({
        'GET /api/v1/permissions': [
          { code: Permissions.SamplesRegister, name: 'Đơn vị gửi mẫu: lập phiếu của đơn vị mình', group: 'Gửi mẫu cận lâm sàng' },
          { code: Permissions.AccessRemote, name: 'Dùng phần mềm từ ngoài mạng bệnh viện', group: 'Hệ thống' },
          { code: Permissions.SamplesRead, name: 'Xem phiếu đăng ký của mọi đơn vị', group: 'Gửi mẫu cận lâm sàng' },
        ],
      }),
    )
    renderApp('/quan-tri/vai-tro')
    const user = userEvent.setup()

    await user.click(await screen.findByRole('menuitem', { name: /Đơn vị gửi mẫu CLS/ }))
    expect(await screen.findByText(/có quyền cố định và không thể thay đổi \(tài khoản đơn vị gửi mẫu là người ngoài bệnh viện/)).toBeInTheDocument()
    for (const box of screen.getAllByRole('checkbox')) {
      expect(box).toBeDisabled()
    }
    expect(screen.getByRole('checkbox', { name: /Đơn vị gửi mẫu: lập phiếu của đơn vị mình/ })).toBeChecked()
    expect(screen.getByRole('checkbox', { name: /Xem phiếu đăng ký của mọi đơn vị/ })).not.toBeChecked()
    expect(screen.queryByRole('button', { name: 'Lưu thay đổi' })).not.toBeInTheDocument()

    // Vai trò khác: quyền lập phiếu gửi mẫu không đánh dấu được (chỉ dành cho vai trò Đơn vị gửi mẫu CLS); quyền của bệnh viện thì được.
    await user.click(screen.getByRole('menuitem', { name: /Bác sĩ/ }))
    const register = await screen.findByRole('checkbox', { name: /lập phiếu của đơn vị mình.*chỉ dành cho vai trò Đơn vị gửi mẫu CLS/ })
    expect(register).toBeDisabled()
    expect(register).not.toBeChecked()
    expect(screen.getByRole('checkbox', { name: /Xem phiếu đăng ký của mọi đơn vị/ })).toBeEnabled()
  })
})
