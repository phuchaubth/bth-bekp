import { act, screen, waitFor, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { describe, expect, it } from 'vitest'
import type { SampleContext, SampleRegistration, SampleRegistrationListItem, SampleSettings, SampleUnit } from '../../api/sampleRegistrations'
import { Permissions } from '../../auth/permissions'
import { adminSession, baseRoutes, departments, roles, session } from '../../test/fixtures'
import { mockApi, problem, type ApiCall } from '../../test/mockApi'
import { renderApp } from '../../test/renderApp'
import { formatDateTime } from '../../utils/format'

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

/** Bộ phận nhận mẫu của bệnh viện (quyền mặc định của vai trò Nhận mẫu CLS). */
const receiverSession = (
  permissions: string[] = [Permissions.SamplesRead, Permissions.SamplesReceive, Permissions.SamplesManage, Permissions.LeaveRequest],
) =>
  session({
    id: 'u-nhanmau',
    userName: 'nhanmau.demo',
    fullName: 'Nhận mẫu Demo',
    title: null,
    roles: [{ id: 'r-receiver', code: 'SAMPLE_RECEIVER', name: 'Nhận mẫu CLS' }],
    permissions,
  })

const unitContext: SampleContext = { canRegister: true, canReadAll: false, canManage: false, unit, canReceive: false, validHours: 24 }
const hospitalContext: SampleContext = { canRegister: false, canReadAll: true, canManage: true, unit: null, canReceive: true, validHours: 24 }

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
  sampleUnitIsActive: true,
  status: 'Pending',
  receiveDeadlineUtc: '2026-12-13T02:00:00Z',
  receivedAtUtc: null,
  receivedByName: null,
  canReceive: false,
  canUndoReceive: false,
}

/** Phiếu đã thu hồi (quyết định 119; quyết định 118 gọi là hủy). */
const withdrawn = (overrides: Partial<SampleRegistration> = {}): SampleRegistration => ({
  ...registration,
  isCancelled: true,
  cancelledAtUtc: '2026-12-12T03:00:00Z',
  cancelledByName: 'Đơn vị gửi mẫu Demo',
  cancelReason: 'Lập trùng phiếu',
  status: 'Cancelled',
  canEdit: false,
  canCancel: false,
  ...overrides,
})

const DEADLINE = '2026-12-13T02:00:00Z'
const RECEIVED_AT = '2026-12-12T05:00:00Z'

/** Phiếu bệnh viện đã nhận mẫu (quyết định 119): không sửa, không thu hồi được; người quản lý hủy nhận mẫu ghi nhầm được. */
const receivedRegistration = (overrides: Partial<SampleRegistration> = {}): SampleRegistration => ({
  ...registration,
  status: 'Received',
  receivedAtUtc: RECEIVED_AT,
  receivedByName: 'Nhận mẫu Demo',
  canEdit: false,
  canCancel: false,
  canReceive: false,
  canUndoReceive: true,
  ...overrides,
})

/** Phiếu quá hạn nhận mẫu: đã qua hạn mà bệnh viện chưa nhận mẫu; không sửa, không nhận mẫu được, vẫn thu hồi được. */
const expiredRegistration = (overrides: Partial<SampleRegistration> = {}): SampleRegistration => ({
  ...registration,
  status: 'Expired',
  canEdit: false,
  ...overrides,
})

const sampleSettings: SampleSettings = {
  validHours: 24,
  minValidHours: 1,
  maxValidHours: 720,
  defaultValidHours: 24,
  updatedAtUtc: null,
  updatedBy: null,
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
  status: 'Pending',
  receiveDeadlineUtc: '2026-12-13T02:00:00Z',
  receivedAtUtc: null,
  receivedByName: null,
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
    // Mặc định chỉ hiện phiếu chưa thu hồi; mỗi phiếu có trạng thái và hạn nhận mẫu.
    expect(calls.find((c) => c.path === BASE)!.search).toContain('state=Active')
    expect(within(row).getByText('Chờ nhận mẫu')).toBeInTheDocument()
    expect(within(row).getByText(`Hạn ${formatDateTime('2026-12-13T02:00:00Z')}`)).toBeInTheDocument()
    // Quyết định 119: nhắc lập phiếu không quá hạn nhận mẫu trước khi gửi; không có nút, menu Nhận mẫu (việc của bệnh viện).
    expect(screen.getByText(/không quá/).textContent).toMatch(/không quá 24 giờ trước khi gửi: quá 24 giờ kể từ lúc lập, bệnh viện không nhận mẫu/)
    expect(screen.queryByRole('button', { name: /Nhận mẫu/ })).not.toBeInTheDocument()
    expect(within(nav).queryByText('Nhận mẫu')).not.toBeInTheDocument()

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

  it('trang sửa của phiếu không sửa được (đã thu hồi, hoặc máy chủ báo không được sửa): báo lý do, không mở form', async () => {
    mockApi(
      unitRoutes({
        [`GET ${BASE}/p-1`]: withdrawn(),
        [`GET ${BASE}/p-2`]: { ...registration, id: 'p-2', number: 'CLS-2026-000002', canEdit: false },
        [`GET ${BASE}/p-3`]: expiredRegistration({ id: 'p-3', number: 'CLS-2026-000003' }),
        [`GET ${BASE}/p-4`]: receivedRegistration({ id: 'p-4', number: 'CLS-2026-000004', canUndoReceive: false }),
      }),
    )
    const { router } = renderApp('/gui-mau-cls/phieu/p-1/sua')

    expect(await screen.findByRole('heading', { name: 'Sửa phiếu CLS-2026-000001' })).toBeInTheDocument()
    expect(await screen.findByText('Phiếu đã thu hồi, không sửa được.')).toBeInTheDocument()
    expect(screen.queryByLabelText(/1\. Họ và tên/)).not.toBeInTheDocument()
    expect(screen.queryByRole('button', { name: /Lưu thay đổi/ })).not.toBeInTheDocument()

    await router.navigate('/gui-mau-cls/phieu/p-2/sua')
    expect(await screen.findByRole('heading', { name: 'Sửa phiếu CLS-2026-000002' })).toBeInTheDocument()
    expect(await screen.findByText('Phiếu này không sửa được bằng tài khoản đang đăng nhập.')).toBeInTheDocument()
    expect(screen.queryByLabelText(/1\. Họ và tên/)).not.toBeInTheDocument()
    expect(screen.queryByRole('button', { name: /Lưu thay đổi/ })).not.toBeInTheDocument()

    // Quyết định 119: phiếu quá hạn, phiếu bệnh viện đã nhận mẫu cũng không sửa được.
    await router.navigate('/gui-mau-cls/phieu/p-3/sua')
    expect(await screen.findByText('Phiếu đã quá hạn nhận mẫu, không sửa được. Lập phiếu mới nếu vẫn gửi mẫu.')).toBeInTheDocument()
    expect(screen.queryByRole('button', { name: /Lưu thay đổi/ })).not.toBeInTheDocument()
    await router.navigate('/gui-mau-cls/phieu/p-4/sua')
    expect(await screen.findByText('Bệnh viện đã nhận mẫu, phiếu không sửa được.')).toBeInTheDocument()
    expect(screen.queryByRole('button', { name: /Lưu thay đổi/ })).not.toBeInTheDocument()
  })

  it('xem phiếu: đủ 12 mục, in theo mẫu; thu hồi phiếu phải ghi lý do, phiếu đã thu hồi không còn nút Sửa, Thu hồi', { timeout: 20_000 }, async () => {
    const cancelled = withdrawn()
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
    // Phiếu còn chờ nhận mẫu: hạn nhận mẫu tính từ lúc lập; tài khoản đơn vị không có nút Nhận mẫu.
    expect(row('Hạn nhận mẫu')).toHaveTextContent(`${formatDateTime('2026-12-13T02:00:00Z')} (24 giờ kể từ lúc lập phiếu)`)
    expect(screen.getByText('Chờ nhận mẫu')).toBeInTheDocument()
    expect(screen.queryByRole('button', { name: /Nhận mẫu/ })).not.toBeInTheDocument()

    // Thu hồi phiếu: chưa ghi lý do thì chưa bấm được.
    await user.click(screen.getByRole('button', { name: /Thu hồi phiếu/ }))
    const dialog = await screen.findByRole('dialog', { name: 'Thu hồi phiếu CLS-2026-000001' })
    const confirm = within(dialog).getByRole('button', { name: 'Thu hồi phiếu' })
    expect(confirm).toBeDisabled()
    await user.type(within(dialog).getByRole('textbox', { name: 'Lý do thu hồi' }), '  Lập trùng phiếu ')
    await user.click(confirm)

    expect(await screen.findByText(/Phiếu đã thu hồi lúc .* bởi Đơn vị gửi mẫu Demo\./)).toBeInTheDocument()
    expect(screen.getByText('Lý do: Lập trùng phiếu')).toBeInTheDocument()
    expect(screen.getByText('Đã thu hồi')).toBeInTheDocument()
    expect(calls.find((c) => c.method === 'POST' && c.path === `${BASE}/p-1/cancel`)!.body).toEqual({ reason: 'Lập trùng phiếu' })
    expect(screen.queryByRole('button', { name: /Sửa/ })).not.toBeInTheDocument()
    expect(screen.queryByRole('button', { name: /Thu hồi phiếu/ })).not.toBeInTheDocument()
    expect(screen.queryByText(/Ghi số phiếu CLS-2026-000001 kèm mẫu/)).not.toBeInTheDocument()

    // In phiếu (phiếu đã thu hồi vẫn in được, bản in ghi đã thu hồi): PDF theo mẫu tải có xác thực khi mở, có nút tải về.
    await user.click(screen.getByRole('button', { name: /In phiếu/ }))
    expect(await screen.findByTitle('Phiếu đăng ký CLS-2026-000001')).toHaveAttribute('src', 'blob:phieu-dang-ky')
    const pdf = screen.getByRole('dialog', { name: 'Phiếu đăng ký CLS-2026-000001' })
    expect(within(pdf).getByRole('button', { name: /Tải PDF/ }).closest('a')).toHaveAttribute('download', 'CLS-2026-000001.pdf')
    expect(calls.filter((c) => c.path === `${BASE}/p-1/pdf`)).toHaveLength(1)
    // Cả lượt xem, thu hồi, in chỉ tải chi tiết phiếu một lần (mỗi lần tải có ghi nhật ký người xem).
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

  it('phiếu quá hạn nhận mẫu: không sửa được, vẫn thu hồi được; lập phiếu mới từ phiếu này điền sẵn 12 mục, lưu thành phiếu mới', { timeout: 30_000 }, async () => {
    const renewed = { ...registration, id: 'p-10', number: 'CLS-2026-000010', createdAtUtc: '2026-12-14T02:00:00Z', receiveDeadlineUtc: '2026-12-15T02:00:00Z' }
    const { calls } = mockApi(
      unitRoutes({
        [`GET ${BASE}/p-1`]: expiredRegistration(),
        [`POST ${BASE}`]: renewed,
      }),
    )
    const { router } = renderApp('/gui-mau-cls/phieu/p-1')
    const user = userEvent.setup()

    expect(await screen.findByRole('heading', { name: 'Phiếu CLS-2026-000001' })).toBeInTheDocument()
    expect(screen.getByText(`Phiếu đã quá hạn nhận mẫu từ ${formatDateTime(DEADLINE)}: bệnh viện không nhận mẫu theo phiếu này.`)).toBeInTheDocument()
    expect(screen.getByText(/Nếu vẫn gửi mẫu: bấm Lập phiếu mới từ phiếu này/)).toBeInTheDocument()
    expect(screen.getByText('Quá hạn', { selector: '.ant-tag' })).toBeInTheDocument()
    expect(screen.queryByRole('button', { name: /Sửa/ })).not.toBeInTheDocument()
    expect(screen.getByRole('button', { name: /Thu hồi phiếu/ })).toBeInTheDocument()
    // Phiếu quá hạn không còn dùng để gửi mẫu: không nhắc ghi số phiếu kèm mẫu.
    expect(screen.queryByText(/Ghi số phiếu CLS-2026-000001 kèm mẫu/)).not.toBeInTheDocument()

    await user.click(screen.getByRole('button', { name: /Lập phiếu mới từ phiếu này/ }))
    expect(await screen.findByRole('heading', { name: 'Lập phiếu đăng ký' })).toBeInTheDocument()
    expect(router.state.location.pathname).toBe('/gui-mau-cls/phieu/tao-moi')
    expect(screen.getByText('Lập phiếu mới từ phiếu CLS-2026-000001: kiểm tra lại thông tin rồi bấm Lưu phiếu.')).toBeInTheDocument()
    expect(screen.getByText(/Lập phiếu không quá 24 giờ trước khi gửi mẫu/)).toBeInTheDocument()
    expect(screen.getByLabelText(/1\. Họ và tên/)).toHaveValue('Nguyễn Văn An (giả lập)')
    expect(screen.getByLabelText(/3\. Ngày sinh/)).toHaveValue('12/03/1985')
    expect(screen.getByRole('radio', { name: 'Nam' })).toBeChecked()
    expect(screen.getByLabelText(/7\. Số căn cước/)).toHaveValue('079085000123')
    expect(screen.getByLabelText(/8\. Mã thẻ Bảo hiểm y tế/)).toHaveValue('DN4797912345678')

    await user.click(screen.getByRole('button', { name: /Lưu phiếu/ }))

    expect(await screen.findByRole('heading', { name: 'Phiếu CLS-2026-000010' })).toBeInTheDocument()
    expect(router.state.location.pathname).toBe('/gui-mau-cls/phieu/p-10')
    // Phiếu mới: lập bằng POST với 12 mục của phiếu cũ; phiếu cũ giữ nguyên (không sửa, không tự thu hồi).
    expect(calls.find((c) => c.method === 'POST' && c.path === BASE)!.body).toEqual({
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
    })
    expect(calls.some((c) => c.method !== 'GET' && c.path.startsWith(`${BASE}/p-1`))).toBe(false)
    // Dữ liệu điền sẵn lấy từ phiếu đang mở, không tải lại phiếu cũ.
    expect(calls.filter((c) => c.method === 'GET' && c.path === `${BASE}/p-1`)).toHaveLength(1)
    expect(outsideUnitScope(calls)).toEqual([])
  })

  it('phiếu đã nhận mẫu: đơn vị chỉ xem, in; không sửa, không thu hồi, không hủy nhận mẫu', async () => {
    mockApi(unitRoutes({ [`GET ${BASE}/p-1`]: receivedRegistration({ canUndoReceive: false }) }))
    renderApp('/gui-mau-cls/phieu/p-1')

    expect(await screen.findByRole('heading', { name: 'Phiếu CLS-2026-000001' })).toBeInTheDocument()
    expect(screen.getByText(`Bệnh viện đã nhận mẫu lúc ${formatDateTime(RECEIVED_AT)} (Nhận mẫu Demo).`)).toBeInTheDocument()
    expect(screen.getByText('Phiếu đã nhận mẫu không sửa, không thu hồi được nữa.')).toBeInTheDocument()
    expect(screen.getByText('Nhận mẫu', { selector: '.ant-descriptions-item-label' }).closest('.ant-descriptions-item')).toHaveTextContent(
      `${formatDateTime(RECEIVED_AT)}, Nhận mẫu Demo`,
    )
    expect(screen.queryByText('Hạn nhận mẫu')).not.toBeInTheDocument()
    expect(screen.getByRole('button', { name: /In phiếu/ })).toBeInTheDocument()
    for (const name of [/Sửa/, /Thu hồi phiếu/, /Hủy nhận mẫu/, /Lập phiếu mới từ phiếu này/]) {
      expect(screen.queryByRole('button', { name })).not.toBeInTheDocument()
    }
  })

  it('đơn vị đã ngưng gửi mẫu: vẫn xem được phiếu cũ, không có nút Lập phiếu, mở trang lập phiếu thì báo lý do', async () => {
    const stopped: SampleContext = { ...unitContext, canRegister: false, unit: { ...unit, isActive: false } }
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
      mockApi(
        unitRoutes({
          [`GET ${BASE}`]: paged([
            listItem(),
            listItem({ id: 'p-2', number: 'CLS-2026-000002', fullName: 'Trần Thị Bình (giả lập)', gender: 'Female', isCancelled: true, status: 'Cancelled' }),
          ]),
        }),
      )
      renderApp('/gui-mau-cls/phieu')

      const list = await screen.findByRole('list', { name: 'Danh sách phiếu đăng ký' })
      const items = await within(list).findAllByRole('listitem')
      expect(items).toHaveLength(2)
      expect(within(items[0]).getByRole('link')).toHaveAttribute('href', '/gui-mau-cls/phieu/p-1')
      expect(items[0]).toHaveTextContent('Nguyễn Văn An (giả lập)')
      expect(items[0]).toHaveTextContent('CLS-2026-000001')
      expect(within(items[0]).getByText('Chờ nhận mẫu')).toBeInTheDocument()
      expect(within(items[1]).getByText('Đã thu hồi')).toBeInTheDocument()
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
    const { router } = renderApp('/phieu-dong-thuan')

    expect(await screen.findByText(/không có quyền/i)).toBeInTheDocument()
    // Nhận mẫu, danh mục đơn vị gửi mẫu và hạn nhận mẫu là việc của bệnh viện.
    for (const path of ['/gui-mau-cls/nhan-mau', '/gui-mau-cls/don-vi']) {
      await router.navigate(path)
      expect(await screen.findByText(/không có quyền/i)).toBeInTheDocument()
      expect(screen.queryByRole('searchbox', { name: 'Số phiếu ghi kèm mẫu' })).not.toBeInTheDocument()
    }
    expect(calls.some((c) => c.path === `${BASE}/by-number`)).toBe(false)
    expect(outsideUnitScope(calls)).toEqual([])
  })

  it('Hỗ trợ: chỉ có phần Gửi mẫu cận lâm sàng; menu có mục Hỗ trợ, thanh trên không có nút Hướng dẫn', async () => {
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

    expect(within(screen.getByRole('navigation', { name: 'Điều hướng chính' })).getByText('Hỗ trợ')).toBeInTheDocument()
    await act(() => router.navigate('/tai-khoan'))
    await screen.findByRole('heading', { name: 'Tài khoản của tôi' })
    expect(screen.queryByRole('link', { name: /Hướng dẫn/ })).not.toBeInTheDocument()
  })
})

describe('Gửi mẫu CLS: bệnh viện', () => {
  const hospitalRoutes = (overrides: Record<string, unknown> = {}) => ({
    ...baseRoutes(receiverSession()),
    [`GET ${BASE}/context`]: hospitalContext,
    [`GET ${BASE}`]: paged([listItem(), listItem({ id: 'p-2', number: 'CLS-2026-000002', sampleUnitId: otherUnit.id, sampleUnitCode: otherUnit.code, sampleUnitName: otherUnit.name })]),
    'GET /api/v1/sample-units': units,
    'GET /api/v1/sample-settings': sampleSettings,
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

    // Chọn xem phiếu đã thu hồi: danh sách tải lại, còn 2 phiếu thì in được.
    total = 2
    await user.click(screen.getByRole('combobox', { name: 'Lọc theo trạng thái' }))
    await user.click(await screen.findByTitle('Đã thu hồi'))
    await waitFor(() => expect(screen.getByRole('button', { name: /In các phiếu/ })).toBeEnabled())
    await user.click(screen.getByRole('button', { name: /In các phiếu/ }))

    expect(await screen.findByTitle('In 2 phiếu đăng ký theo bộ lọc')).toHaveAttribute('src', 'blob:cac-phieu')
    expect(calls.find((c) => c.path === `${BASE}/pdf`)!.search).toBe('?state=Cancelled')
  })

  it('bộ phận nhận mẫu thu hồi được phiếu lập nhầm của đơn vị, không sửa được', async () => {
    mockApi(hospitalRoutes({ [`GET ${BASE}/p-1`]: { ...registration, canEdit: false, canCancel: true } }))
    renderApp('/gui-mau-cls/phieu/p-1')

    expect(await screen.findByRole('heading', { name: 'Phiếu CLS-2026-000001' })).toBeInTheDocument()
    expect(screen.getByRole('button', { name: /Thu hồi phiếu/ })).toBeInTheDocument()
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

  it('nhận mẫu: tra theo số ghi kèm mẫu, đối chiếu thông tin rồi nhận; xong thì ô số phiếu trống lại cho mẫu tiếp theo', { timeout: 30_000 }, async () => {
    const { calls } = mockApi(
      hospitalRoutes({
        [`GET ${BASE}/by-number`]: { ...registration, canEdit: false, canReceive: true },
        [`POST ${BASE}/p-1/receive`]: receivedRegistration(),
      }),
    )
    const { router } = renderApp('/gui-mau-cls/nhan-mau')
    const user = userEvent.setup()

    expect(await screen.findByRole('heading', { name: 'Nhận mẫu' })).toBeInTheDocument()
    const nav = screen.getByRole('navigation', { name: 'Điều hướng chính' })
    expect(within(nav).getByText('Nhận mẫu').closest('li')).toHaveClass('ant-menu-item-selected')
    expect(await screen.findByText(/đã quá hạn \(24 giờ kể từ lúc lập phiếu\) không nhận được/)).toBeInTheDocument()
    const input = screen.getByRole('searchbox', { name: 'Số phiếu ghi kèm mẫu' })
    expect(input).toHaveFocus()

    // Ô trống: không tra.
    await user.click(screen.getByRole('button', { name: /Tìm phiếu/ }))
    expect(calls.some((c) => c.path === `${BASE}/by-number`)).toBe(false)

    await user.type(input, ' cls-2026-000001 {Enter}')
    expect(await screen.findByText(`Phiếu còn hạn nhận mẫu đến ${formatDateTime(DEADLINE)}.`)).toBeInTheDocument()
    expect(calls.find((c) => c.path === `${BASE}/by-number`)!.search).toBe('?number=cls-2026-000001')
    // Thông tin để đối chiếu với mẫu: đủ số căn cước, mã thẻ BHYT (tra phiếu có ghi nhật ký người xem).
    const details = screen.getByText('Phiếu CLS-2026-000001').closest('.ant-descriptions') as HTMLElement
    const row = (label: string) => within(details).getByText(label).closest('.ant-descriptions-item')!
    expect(row('Đơn vị gửi mẫu')).toHaveTextContent('DV01 – Phòng khám Minh Họa (giả lập)')
    expect(row('Họ và tên')).toHaveTextContent('Nguyễn Văn An (giả lập)')
    expect(row('Giới tính, ngày sinh')).toHaveTextContent('Nam, 12/03/1985')
    expect(row('Số căn cước/số hộ chiếu')).toHaveTextContent('079085000123')
    expect(row('Mã thẻ Bảo hiểm y tế')).toHaveTextContent('DN4797912345678')
    expect(within(details).getByText('Chờ nhận mẫu')).toBeInTheDocument()
    expect(within(details).getByRole('link', { name: 'Mở phiếu' })).toHaveAttribute('href', '/gui-mau-cls/phieu/p-1')

    await user.click(screen.getByRole('button', { name: /Nhận mẫu/ }))

    expect(await screen.findByText('Đã nhận mẫu theo phiếu CLS-2026-000001.')).toBeInTheDocument()
    expect(calls.filter((c) => c.method === 'POST' && c.path === `${BASE}/p-1/receive`)).toHaveLength(1)
    // Sẵn sàng cho mẫu tiếp theo: ô số phiếu trống, con trỏ ở ô; phiếu vừa nhận hiện kết luận đã nhận mẫu, không nhận lần nữa.
    expect(input).toHaveValue('')
    expect(input).toHaveFocus()
    expect(screen.getByText(`Phiếu này đã được nhận mẫu lúc ${formatDateTime(RECEIVED_AT)} (Nhận mẫu Demo).`)).toBeInTheDocument()
    expect(screen.queryByRole('button', { name: /Nhận mẫu/ })).not.toBeInTheDocument()
    const recent = screen.getByRole('list', { name: 'Phiếu đã nhận mẫu' })
    expect(within(recent).getAllByRole('listitem')).toHaveLength(1)
    expect(within(recent).getByRole('link', { name: 'CLS-2026-000001' })).toHaveAttribute('href', '/gui-mau-cls/phieu/p-1')
    expect(within(recent).getByRole('listitem')).toHaveTextContent(`DV01 · ${formatDateTime(RECEIVED_AT)}`)

    // Mở phiếu vừa nhận: dùng dữ liệu vừa tra, không tải lại; người quản lý thấy nút Hủy nhận mẫu.
    await user.click(within(recent).getByRole('link', { name: 'CLS-2026-000001' }))
    expect(await screen.findByRole('heading', { name: 'Phiếu CLS-2026-000001' })).toBeInTheDocument()
    expect(router.state.location.pathname).toBe('/gui-mau-cls/phieu/p-1')
    expect(screen.getByRole('button', { name: /Hủy nhận mẫu/ })).toBeInTheDocument()
    expect(calls.some((c) => c.method === 'GET' && c.path === `${BASE}/p-1`)).toBe(false)
  })

  it('nhận mẫu: không có phiếu, nhiều phiếu cùng số cuối, phiếu quá hạn, đã thu hồi, đã nhận mẫu thì không nhận; máy chủ từ chối thì báo lý do', { timeout: 40_000 }, async () => {
    const byNumber = (call: ApiCall) => {
      switch (new URLSearchParams(call.search).get('number')) {
        case '7':
          return problem(422, 'Có nhiều phiếu có số cuối 7. Nhập đủ số phiếu, ví dụ CLS-2026-000007.', { code: 'samples.number_ambiguous' })
        case '3':
          return expiredRegistration({ id: 'p-3', number: 'CLS-2026-000003', canCancel: true })
        case '4':
          return withdrawn({ id: 'p-4', number: 'CLS-2026-000004' })
        case '5':
          return receivedRegistration({ id: 'p-5', number: 'CLS-2026-000005', receivedByName: 'Nhận mẫu Khác (giả lập)' })
        case '6':
          return { ...registration, id: 'p-6', number: 'CLS-2026-000006', sampleUnitIsActive: false, canEdit: false, canReceive: true }
        default:
          return problem(404, 'Không tìm thấy phiếu đăng ký.', { code: 'samples.not_found' })
      }
    }
    const { calls } = mockApi(
      hospitalRoutes({
        [`GET ${BASE}/by-number`]: byNumber,
        [`POST ${BASE}/p-6/receive`]: () =>
          problem(422, 'Phiếu đã quá hạn nhận mẫu (24 giờ kể từ lúc lập phiếu): không nhận mẫu. Đơn vị gửi mẫu lập phiếu mới.', {
            code: 'samples.expired',
          }),
      }),
    )
    renderApp('/gui-mau-cls/nhan-mau')
    const user = userEvent.setup()
    const input = await screen.findByRole('searchbox', { name: 'Số phiếu ghi kèm mẫu' })
    const lookup = async (text: string) => {
      await user.clear(input)
      await user.type(input, `${text}{Enter}`)
    }
    const receiveButton = () => screen.queryByRole('button', { name: /Nhận mẫu/ })

    // Mẫu không có phiếu: không nhận.
    await lookup('CLS-2026-000099')
    expect(await screen.findByText('Không có phiếu đăng ký số "CLS-2026-000099": không nhận mẫu.')).toBeInTheDocument()
    expect(screen.getByText(/Mẫu chưa có phiếu đăng ký thì đề nghị đơn vị gửi mẫu lập phiếu/)).toBeInTheDocument()
    expect(receiveButton()).not.toBeInTheDocument()

    // Nhiều phiếu cùng số cuối: báo gõ đủ số phiếu.
    await lookup('7')
    expect(await screen.findByText('Có nhiều phiếu có số cuối 7. Nhập đủ số phiếu, ví dụ CLS-2026-000007.')).toBeInTheDocument()
    expect(screen.queryByText(/Không có phiếu đăng ký số/)).not.toBeInTheDocument()

    await lookup('3')
    expect(
      await screen.findByText(`Không nhận mẫu: phiếu đã quá hạn nhận mẫu từ ${formatDateTime(DEADLINE)} (24 giờ kể từ lúc lập phiếu).`),
    ).toBeInTheDocument()
    expect(screen.getByText('Đề nghị đơn vị gửi mẫu lập phiếu mới, ghi số phiếu mới kèm mẫu.')).toBeInTheDocument()
    expect(screen.queryByText(/Có nhiều phiếu/)).not.toBeInTheDocument()
    expect(receiveButton()).not.toBeInTheDocument()

    await lookup('4')
    expect(
      await screen.findByText(`Không nhận mẫu: phiếu đã thu hồi lúc ${formatDateTime('2026-12-12T03:00:00Z')} (Đơn vị gửi mẫu Demo).`),
    ).toBeInTheDocument()
    expect(screen.getByText('Lý do: Lập trùng phiếu')).toBeInTheDocument()
    expect(receiveButton()).not.toBeInTheDocument()

    await lookup('5')
    expect(await screen.findByText(`Phiếu này đã được nhận mẫu lúc ${formatDateTime(RECEIVED_AT)} (Nhận mẫu Khác (giả lập)).`)).toBeInTheDocument()
    expect(screen.getByText('Ghi nhận nhầm thì mở phiếu, bấm Hủy nhận mẫu (ghi lý do).')).toBeInTheDocument()
    expect(receiveButton()).not.toBeInTheDocument()

    // Phiếu của đơn vị đã ngưng dùng: còn hạn thì vẫn nhận được, có nhắc; máy chủ từ chối (vừa quá hạn) thì báo lý do.
    await lookup('6')
    expect(await screen.findByText('Đơn vị gửi mẫu đã ngưng dùng. Phiếu lập trước khi ngưng vẫn nhận mẫu được khi còn hạn.')).toBeInTheDocument()
    const details = screen.getByText('Phiếu CLS-2026-000006').closest('.ant-descriptions') as HTMLElement
    expect(within(details).getByText('DV01 – Phòng khám Minh Họa (giả lập) (ngưng dùng)')).toBeInTheDocument()
    await user.click(receiveButton()!)
    expect(
      await screen.findByText('Phiếu đã quá hạn nhận mẫu (24 giờ kể từ lúc lập phiếu): không nhận mẫu. Đơn vị gửi mẫu lập phiếu mới.'),
    ).toBeInTheDocument()
    expect(input).toHaveValue('6')
    expect(screen.queryByRole('list', { name: 'Phiếu đã nhận mẫu' })).not.toBeInTheDocument()

    // Tra lại thì bỏ lỗi cũ.
    await lookup('5')
    expect(await screen.findByText(/Phiếu này đã được nhận mẫu lúc/)).toBeInTheDocument()
    expect(screen.queryByText(/Phiếu đã quá hạn nhận mẫu \(24 giờ/)).not.toBeInTheDocument()
    expect(calls.filter((c) => c.path === `${BASE}/by-number`).map((c) => new URLSearchParams(c.search).get('number'))).toEqual([
      'CLS-2026-000099',
      '7',
      '3',
      '4',
      '5',
      '6',
      '5',
    ])
  })

  it('menu, nút Nhận mẫu chỉ có khi có quyền nhận mẫu; người chỉ có quyền xem không mở được trang nhận mẫu', { timeout: 20_000 }, async () => {
    mockApi(hospitalRoutes())
    const { router, unmount } = renderApp('/gui-mau-cls/phieu')
    const user = userEvent.setup()

    const nav = await screen.findByRole('navigation', { name: 'Điều hướng chính' })
    expect(within(nav).getByText('Nhận mẫu')).toBeInTheDocument()
    await screen.findByRole('link', { name: 'CLS-2026-000001' })
    await user.click(screen.getByRole('button', { name: /Nhận mẫu/ }))
    expect(await screen.findByRole('searchbox', { name: 'Số phiếu ghi kèm mẫu' })).toBeInTheDocument()
    expect(router.state.location.pathname).toBe('/gui-mau-cls/nhan-mau')
    unmount()

    const reader = mockApi({
      ...hospitalRoutes({ [`GET ${BASE}/context`]: { ...hospitalContext, canManage: false, canReceive: false } }),
      ...baseRoutes(receiverSession([Permissions.SamplesRead, Permissions.LeaveRequest])),
    })
    const second = renderApp('/gui-mau-cls/phieu')
    await screen.findByRole('link', { name: 'CLS-2026-000001' })
    expect(within(screen.getByRole('navigation', { name: 'Điều hướng chính' })).queryByText('Nhận mẫu')).not.toBeInTheDocument()
    expect(screen.queryByRole('button', { name: /Nhận mẫu/ })).not.toBeInTheDocument()
    await second.router.navigate('/gui-mau-cls/nhan-mau')
    expect(await screen.findByText(/không có quyền/i)).toBeInTheDocument()
    expect(reader.calls.some((c) => c.path === `${BASE}/by-number`)).toBe(false)
  })

  it('trang phiếu: nhận mẫu phải bấm xác nhận; người quản lý hủy nhận mẫu ghi nhầm phải ghi lý do, phiếu trở lại chờ nhận mẫu', { timeout: 30_000 }, async () => {
    const pending = { ...registration, canEdit: false, canReceive: true }
    const { calls } = mockApi(
      hospitalRoutes({
        [`GET ${BASE}/p-1`]: pending,
        [`POST ${BASE}/p-1/receive`]: receivedRegistration(),
        [`POST ${BASE}/p-1/undo-receive`]: pending,
      }),
    )
    renderApp('/gui-mau-cls/phieu/p-1')
    const user = userEvent.setup()

    expect(await screen.findByRole('heading', { name: 'Phiếu CLS-2026-000001' })).toBeInTheDocument()
    expect(screen.getByText('Hạn nhận mẫu', { selector: '.ant-descriptions-item-label' }).closest('.ant-descriptions-item')).toHaveTextContent(
      `${formatDateTime(DEADLINE)} (24 giờ kể từ lúc lập phiếu)`,
    )
    expect(screen.queryByRole('button', { name: /Hủy nhận mẫu/ })).not.toBeInTheDocument()

    // Bấm Nhận mẫu: hỏi lại trước khi ghi nhận; Đóng thì không ghi.
    const receive = screen.getByRole('button', { name: /Nhận mẫu/ })
    await user.click(receive)
    const confirm = (await screen.findByText('Ghi nhận đã nhận mẫu theo phiếu này?')).closest('.ant-popover') as HTMLElement
    expect(within(confirm).getByText('Nguyễn Văn An (giả lập) · DV01')).toBeInTheDocument()
    await user.click(within(confirm).getByRole('button', { name: 'Đóng' }))
    expect(calls.some((c) => c.path === `${BASE}/p-1/receive`)).toBe(false)

    await user.click(receive)
    const again = (await screen.findByText('Ghi nhận đã nhận mẫu theo phiếu này?')).closest('.ant-popover') as HTMLElement
    await user.click(within(again).getByRole('button', { name: 'Nhận mẫu' }))

    expect(await screen.findByText(`Bệnh viện đã nhận mẫu lúc ${formatDateTime(RECEIVED_AT)} (Nhận mẫu Demo).`)).toBeInTheDocument()
    expect(calls.filter((c) => c.method === 'POST' && c.path === `${BASE}/p-1/receive`)).toHaveLength(1)
    expect(screen.getByText('Đã nhận mẫu', { selector: '.ant-tag' })).toBeInTheDocument()
    expect(screen.queryByRole('button', { name: /Thu hồi phiếu/ })).not.toBeInTheDocument()

    // Hủy nhận mẫu: chưa ghi lý do thì chưa bấm được.
    await user.click(screen.getByRole('button', { name: /Hủy nhận mẫu/ }))
    const dialog = await screen.findByRole('dialog', { name: 'Hủy nhận mẫu phiếu CLS-2026-000001' })
    const ok = within(dialog).getByRole('button', { name: 'Hủy nhận mẫu' })
    expect(ok).toBeDisabled()
    await user.type(within(dialog).getByRole('textbox', { name: 'Lý do hủy nhận mẫu' }), ' Ghi nhầm phiếu  ')
    await user.click(ok)

    expect(await screen.findByText(/Ghi số phiếu CLS-2026-000001 kèm mẫu/)).toBeInTheDocument()
    expect(calls.find((c) => c.method === 'POST' && c.path === `${BASE}/p-1/undo-receive`)!.body).toEqual({ reason: 'Ghi nhầm phiếu' })
    expect(screen.getByText('Chờ nhận mẫu', { selector: '.ant-tag' })).toBeInTheDocument()
    expect(screen.queryByText(/Bệnh viện đã nhận mẫu lúc/)).not.toBeInTheDocument()
    expect(screen.getByRole('button', { name: /Thu hồi phiếu/ })).toBeInTheDocument()
    // Cả lượt chỉ tải chi tiết phiếu một lần.
    expect(calls.filter((c) => c.method === 'GET' && c.path === `${BASE}/p-1`)).toHaveLength(1)
  })

  it('lọc phiếu quá hạn, đã nhận mẫu; danh sách PDF theo bộ lọc, quá 2.000 phiếu thì không xuất được', { timeout: 30_000 }, async () => {
    let total = 2_001
    const { calls } = mockApi(
      hospitalRoutes({
        [`GET ${BASE}`]: () =>
          paged(
            [
              listItem({ status: 'Expired' }),
              listItem({ id: 'p-2', number: 'CLS-2026-000002', status: 'Received', receivedAtUtc: RECEIVED_AT, receivedByName: 'Nhận mẫu Demo' }),
            ],
            total,
          ),
        [`GET ${BASE}/export-pdf`]: () => new Response('PDF-gia-lap', { headers: { 'Content-Type': 'application/pdf' } }),
      }),
    )
    URL.createObjectURL = () => 'blob:danh-sach-pdf'
    URL.revokeObjectURL = () => undefined
    renderApp('/gui-mau-cls/phieu')
    const user = userEvent.setup()

    const first = (await screen.findByRole('link', { name: 'CLS-2026-000001' })).closest('tr')!
    expect(within(first).getByText('Quá hạn')).toBeInTheDocument()
    expect(within(first).getByText(`Từ ${formatDateTime(DEADLINE)}`)).toBeInTheDocument()
    const second = screen.getByRole('link', { name: 'CLS-2026-000002' }).closest('tr')!
    expect(within(second).getByText('Đã nhận mẫu')).toBeInTheDocument()
    expect(within(second).getByText(`${formatDateTime(RECEIVED_AT)} · Nhận mẫu Demo`)).toBeInTheDocument()

    const listPdf = screen.getByRole('button', { name: /Danh sách PDF/ })
    expect(listPdf).toBeDisabled()
    expect(listPdf).toHaveAttribute('title', expect.stringContaining('Danh sách PDF tối đa 2.000 phiếu một lần'))

    // Trạng thái: đủ các lựa chọn; chọn Quá hạn thì danh sách tải lại, còn ít phiếu thì xuất được.
    total = 3
    await user.click(screen.getByRole('combobox', { name: 'Lọc theo trạng thái' }))
    // Lựa chọn đang chọn (Chưa thu hồi) hiện cả ở ô chọn và trong danh sách.
    expect(await screen.findAllByTitle('Chưa thu hồi')).toHaveLength(2)
    for (const label of ['Chờ nhận mẫu', 'Đã nhận mẫu', 'Đã thu hồi']) {
      expect(await screen.findByTitle(label)).toBeInTheDocument()
    }
    await user.click(await screen.findByTitle('Quá hạn'))
    await waitFor(() => expect(calls.filter((c) => c.path === BASE).at(-1)!.search).toContain('state=Expired'))
    await waitFor(() => expect(screen.getByRole('button', { name: /Danh sách PDF/ })).toBeEnabled())
    await user.click(screen.getByRole('button', { name: /Danh sách PDF/ }))

    const frame = await screen.findByTitle('Danh sách 3 phiếu đăng ký theo bộ lọc')
    expect(frame).toHaveAttribute('src', 'blob:danh-sach-pdf')
    // Hộp thoại tìm theo khung PDF: trong môi trường test mọi id tự sinh của antd trùng nhau nên không tìm theo tên hộp thoại được.
    const dialog = frame.closest('[role="dialog"]') as HTMLElement
    expect(dialog).toHaveTextContent('Danh sách 3 phiếu đăng ký theo bộ lọc')
    expect(within(dialog).getByRole('button', { name: /Tải PDF/ }).closest('a')).toHaveAttribute('download', 'danh-sach-phieu-gui-mau.pdf')
    expect(calls.find((c) => c.path === `${BASE}/export-pdf`)!.search).toBe('?state=Expired')
  })

  it('hạn nhận mẫu: người quản lý đổi 24 → 48 giờ; ô trống, giá trị cũ thì chưa lưu được', { timeout: 30_000 }, async () => {
    const { calls } = mockApi(
      hospitalRoutes({
        'PUT /api/v1/sample-settings': (call: ApiCall) => ({
          ...sampleSettings,
          ...(call.body as object),
          updatedAtUtc: '2026-12-12T06:00:00Z',
          updatedBy: 'Nhận mẫu Demo (nhanmau.demo)',
        }),
      }),
    )
    renderApp('/gui-mau-cls/don-vi')
    const user = userEvent.setup()

    expect(await screen.findByText(/Phiếu đăng ký có giá trị nhận mẫu trong/)).toHaveTextContent(
      'Phiếu đăng ký có giá trị nhận mẫu trong 24 giờ kể từ lúc lập.',
    )
    expect(screen.getByText('Từ 1 đến 720 giờ, mặc định 24 giờ.')).toBeInTheDocument()
    expect(screen.queryByText(/Sửa lần cuối/)).not.toBeInTheDocument()
    const hours = screen.getByRole('spinbutton', { name: 'Hạn nhận mẫu (giờ)' })
    expect(hours).toHaveValue('24')
    const save = screen.getByRole('button', { name: 'Lưu hạn nhận mẫu' })
    expect(save).toBeDisabled()

    await user.clear(hours)
    expect(save).toBeDisabled()
    await user.type(hours, '48')
    expect(save).toBeEnabled()
    await user.click(save)

    expect(await screen.findByText('Đã đặt hạn nhận mẫu 48 giờ.')).toBeInTheDocument()
    expect(calls.find((c) => c.method === 'PUT' && c.path === '/api/v1/sample-settings')!.body).toEqual({ validHours: 48 })
    expect(screen.getByText(/Phiếu đăng ký có giá trị nhận mẫu trong/)).toHaveTextContent('trong 48 giờ kể từ lúc lập')
    expect(screen.getByText(`Sửa lần cuối: ${formatDateTime('2026-12-12T06:00:00Z')}, Nhận mẫu Demo (nhanmau.demo)`)).toBeInTheDocument()
    expect(screen.getByRole('spinbutton', { name: 'Hạn nhận mẫu (giờ)' })).toHaveValue('48')
    expect(screen.getByRole('button', { name: 'Lưu hạn nhận mẫu' })).toBeDisabled()
  })

  it('hạn nhận mẫu: máy chủ từ chối giá trị thì báo lý do; người không có quyền quản lý chỉ xem', { timeout: 30_000 }, async () => {
    mockApi(
      hospitalRoutes({
        'PUT /api/v1/sample-settings': () =>
          problem(400, 'Dữ liệu không hợp lệ.', { code: 'validation', errors: { validHours: ['Hạn nhận mẫu từ 1 đến 720 giờ.'] } }),
      }),
    )
    const { unmount } = renderApp('/gui-mau-cls/don-vi')
    const user = userEvent.setup()
    const hours = await screen.findByRole('spinbutton', { name: 'Hạn nhận mẫu (giờ)' })
    await user.clear(hours)
    await user.type(hours, '30')
    await user.click(screen.getByRole('button', { name: 'Lưu hạn nhận mẫu' }))
    expect(await screen.findByText('Hạn nhận mẫu từ 1 đến 720 giờ.')).toBeInTheDocument()
    unmount()

    mockApi({
      ...hospitalRoutes({
        'GET /api/v1/sample-settings': { ...sampleSettings, validHours: 36, updatedAtUtc: '2026-12-11T01:00:00Z', updatedBy: 'Quản trị Demo (admin)' },
      }),
      ...baseRoutes(receiverSession([Permissions.SamplesRead, Permissions.SamplesReceive, Permissions.LeaveRequest])),
    })
    renderApp('/gui-mau-cls/don-vi')
    expect(await screen.findByText(/Phiếu đăng ký có giá trị nhận mẫu trong/)).toHaveTextContent('trong 36 giờ kể từ lúc lập')
    expect(screen.getByText(`Sửa lần cuối: ${formatDateTime('2026-12-11T01:00:00Z')}, Quản trị Demo (admin)`)).toBeInTheDocument()
    expect(screen.queryByRole('spinbutton', { name: 'Hạn nhận mẫu (giờ)' })).not.toBeInTheDocument()
    expect(screen.queryByRole('button', { name: 'Lưu hạn nhận mẫu' })).not.toBeInTheDocument()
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
