import { screen, waitFor, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import dayjs from 'dayjs'
import { afterEach, describe, expect, it, vi } from 'vitest'
import type { LeaveBalance, LeaveMe, LeaveRequest, LeaveRequestListItem, StaffLeaveRow } from '../../api/leave'
import { Permissions } from '../../auth/permissions'
import { dialogTitled, lastCall } from '../../test/equipmentFixtures'
import { baseRoutes, departments, session } from '../../test/fixtures'
import { mockApi, problem, type ApiCall } from '../../test/mockApi'
import { renderApp } from '../../test/renderApp'

// Dữ liệu giả lập cho test (không phải dữ liệu thật).
const XLSX = 'application/vnd.openxmlformats-officedocument.spreadsheetml.sheet'

const nurseSession = () =>
  session({
    id: 'u-dd',
    userName: 'dieuduong.a',
    fullName: 'Điều dưỡng A (giả lập)',
    roles: [{ id: 'r-nurse', code: 'NURSE', name: 'Điều dưỡng' }],
    permissions: [Permissions.ConsentsRead, Permissions.LeaveRequest],
  })

const headSession = () =>
  session({
    id: 'u-tk',
    userName: 'truongkhoa.noi',
    fullName: 'Trưởng khoa (giả lập)',
    roles: [{ id: 'r-head', code: 'DEPARTMENT_HEAD', name: 'Trưởng khoa' }],
    permissions: [Permissions.ConsentsRead, Permissions.LeaveRequest, Permissions.LeaveApprove],
  })

const hrSession = () =>
  session({
    id: 'u-tccb',
    userName: 'tccb.lan',
    fullName: 'Phòng TCCB (giả lập)',
    departmentId: null,
    departmentName: null,
    roles: [{ id: 'r-hr', code: 'LEAVE_HR', name: 'Phòng TCCB (nghỉ phép)' }],
    permissions: [Permissions.LeaveRequest, Permissions.LeaveManage],
  })

const balance = (overrides: Partial<LeaveBalance> = {}): LeaveBalance => ({
  year: 2026,
  entitlement: 12,
  suggestedDays: 12,
  overridden: false,
  entitlementNote: null,
  usedDays: 2,
  pendingDays: 0,
  remainingDays: 10,
  ...overrides,
})

const listItem = (overrides: Partial<LeaveRequestListItem> = {}): LeaveRequestListItem => ({
  id: 'l-1',
  number: 'NP-2026-000001',
  userId: 'u-dd',
  fullName: 'Điều dưỡng A (giả lập)',
  departmentId: 'd-noi',
  departmentName: 'Khoa Nội tổng hợp',
  year: 2026,
  requestedOn: '2026-11-20',
  fromDate: '2026-11-23',
  toDate: '2026-11-24',
  days: 2,
  reason: 'Việc gia đình (giả lập)',
  track: 'Staff',
  status: 'Approved',
  currentStep: null,
  needsDirector: false,
  escalated: false,
  canDecide: false,
  canEscalate: false,
  ...overrides,
})

const request = (overrides: Partial<LeaveRequest> = {}): LeaveRequest => ({
  id: 'l-3',
  number: 'NP-2026-000003',
  userId: 'u-dd',
  fullName: 'Điều dưỡng A (giả lập)',
  departmentId: 'd-noi',
  departmentName: 'Khoa Nội tổng hợp',
  year: 2026,
  requestedOn: '2026-12-01',
  fromDate: '2026-12-21',
  toDate: '2026-12-22',
  days: 2,
  reason: 'Về quê (giả lập)',
  track: 'Staff',
  status: 'PendingDepartment',
  currentStep: 'Department',
  needsDirector: false,
  escalated: false,
  createdAtUtc: '2026-12-01T02:00:00Z',
  closedAtUtc: null,
  steps: [
    { step: 'Department', state: 'Current', actorName: null, atUtc: null, note: null },
    { step: 'Hr', state: 'Waiting', actorName: null, atUtc: null, note: null },
  ],
  entries: [
    {
      id: 'e-1',
      kind: 'Submitted',
      step: null,
      text: 'Làm đơn nghỉ 2 ngày, từ 21/12/2026 đến 22/12/2026: Về quê (giả lập)',
      actorName: 'Điều dưỡng A (giả lập)',
      atUtc: '2026-12-01T02:00:00Z',
    },
  ],
  actions: { canDecide: true, canCancel: false, canEscalate: false },
  balance: balance(),
  ...overrides,
})

const me = (overrides: Partial<LeaveMe> = {}): LeaveMe => ({
  profile: {
    userId: 'u-dd',
    userName: 'dieuduong.a',
    fullName: 'Điều dưỡng A (giả lập)',
    title: 'Điều dưỡng',
    departmentId: 'd-noi',
    departmentName: 'Khoa Nội tổng hợp',
    employeeCode: 'NV-0001',
    position: 'Điều dưỡng hạng IV',
    jobTitle: null,
    hireDate: '2015-03-01',
    annualLeaveDays: 12,
    leaveTrack: 'Staff',
    hasProfile: true,
  },
  balance: balance(),
  requests: [listItem()],
  canRequest: true,
  ...overrides,
})

const pageOf = <T,>(items: T[]) => ({ items, page: 1, pageSize: 20, totalCount: items.length, totalPages: 1 })

/** Tên các file được tải về (saveBlob bấm vào thẻ a có thuộc tính download). */
function captureDownloads() {
  const saved: string[] = []
  URL.createObjectURL = vi.fn(() => 'blob:test/tai-ve')
  URL.revokeObjectURL = vi.fn()
  vi.spyOn(HTMLAnchorElement.prototype, 'click').mockImplementation(function (this: HTMLAnchorElement) {
    saved.push(this.download)
  })
  return saved
}

const excel = (fileName: string) => () =>
  new Response('PK-gia-lap', {
    headers: { 'Content-Type': XLSX, 'Content-Disposition': `attachment; filename=${fileName}; filename*=UTF-8''${fileName}` },
  })

describe('Nghỉ phép năm', () => {
  afterEach(() => {
    vi.restoreAllMocks()
  })

  it('nhân viên xem số phép, làm đơn: gợi ý số ngày thứ Hai–thứ Sáu, sửa nửa ngày, lỗi theo ô, gửi xong mở đơn', { timeout: 30_000 }, async () => {
    const user = userEvent.setup()
    let attempts = 0
    const { calls } = mockApi({
      ...baseRoutes(nurseSession()),
      'GET /api/v1/leave/me': me(),
      'POST /api/v1/leave/requests': () =>
        ++attempts === 1
          ? problem(400, 'Dữ liệu không hợp lệ.', {
              errors: { fromDate: ['Trùng ngày nghỉ với đơn NP-2026-000001 (từ 07/12/2026 đến 07/12/2026, chờ khoa/phòng duyệt).'] },
            })
          : request({ id: 'l-2', number: 'NP-2026-000002', actions: { canDecide: false, canCancel: true, canEscalate: false } }),
      'GET /api/v1/leave/requests/l-2': request({ id: 'l-2', number: 'NP-2026-000002', actions: { canDecide: false, canCancel: true, canEscalate: false } }),
    })
    renderApp('/nghi-phep/don-cua-toi')

    expect(await screen.findByRole('heading', { name: 'Đơn nghỉ phép của tôi' })).toBeInTheDocument()
    expect(within(await screen.findByRole('group', { name: 'Số phép năm 2026' })).getByText('12')).toBeInTheDocument()
    expect(within(screen.getByRole('group', { name: 'Còn lại' })).getByText('10')).toBeInTheDocument()
    expect(screen.getByText('NP-2026-000001')).toBeInTheDocument()
    expect(screen.getByText('NV-0001')).toBeInTheDocument()
    expect(screen.getByText(/Các cấp duyệt: Ban phụ trách khoa\/phòng → Phòng TCCB xác nhận/)).toBeInTheDocument()

    await user.click(screen.getByRole('button', { name: /Làm đơn nghỉ phép/ }))
    const dialog = await dialogTitled('Làm đơn nghỉ phép')
    await user.type(within(dialog).getByLabelText('Từ ngày'), '07/12/2026{Enter}')
    // Chọn ngày bắt đầu thì đến ngày lấy cùng ngày, số ngày gợi ý 1.
    await waitFor(() => expect(within(dialog).getByLabelText('Đến ngày')).toHaveValue('07/12/2026'))
    expect(within(dialog).getByLabelText('Tổng số ngày nghỉ')).toHaveValue('1')
    await user.clear(within(dialog).getByLabelText('Đến ngày'))
    await user.type(within(dialog).getByLabelText('Đến ngày'), '13/12/2026{Enter}')
    // Thứ Hai 07/12 đến Chủ nhật 13/12: 5 ngày thứ Hai–thứ Sáu.
    await waitFor(() => expect(within(dialog).getByLabelText('Tổng số ngày nghỉ')).toHaveValue('5'))
    await user.clear(within(dialog).getByLabelText('Tổng số ngày nghỉ'))
    await user.type(within(dialog).getByLabelText('Tổng số ngày nghỉ'), '4,5')
    await user.type(within(dialog).getByLabelText('Lý do nghỉ phép'), 'Về quê (giả lập)')
    await user.click(within(dialog).getByRole('button', { name: 'Gửi đơn' }))
    expect(await within(dialog).findByText(/Trùng ngày nghỉ với đơn NP-2026-000001/)).toBeInTheDocument()

    await user.click(within(dialog).getByRole('button', { name: 'Gửi đơn' }))
    await waitFor(() =>
      expect(lastCall(calls, 'POST', '/api/v1/leave/requests')?.body).toEqual({
        fromDate: '2026-12-07',
        toDate: '2026-12-13',
        days: 4.5,
        reason: 'Về quê (giả lập)',
      }),
    )
    expect(await screen.findByRole('heading', { name: 'Đơn nghỉ phép NP-2026-000002' })).toBeInTheDocument()
    expect(screen.getByRole('button', { name: 'Hủy đơn' })).toBeInTheDocument()
  })

  it('số ngày xin vượt số phép còn có thể xin: cảnh báo, vẫn gửi được; hồ sơ chưa ghi thì báo đang tạm tính', { timeout: 30_000 }, async () => {
    const user = userEvent.setup()
    mockApi({
      ...baseRoutes(nurseSession()),
      'GET /api/v1/leave/me': me({
        balance: balance({ usedDays: 10, pendingDays: 1, remainingDays: 2 }),
        profile: { ...me().profile, hasProfile: false, employeeCode: null },
      }),
    })
    renderApp('/nghi-phep/don-cua-toi')

    expect(await screen.findByText(/Phòng TCCB chưa ghi hồ sơ của bạn/)).toBeInTheDocument()
    await user.click(screen.getByRole('button', { name: /Làm đơn nghỉ phép/ }))
    const dialog = await dialogTitled('Làm đơn nghỉ phép')
    expect(within(dialog).getByText(/Số phép còn có thể xin năm 2026: 1 ngày/)).toBeInTheDocument()
    await user.type(within(dialog).getByLabelText('Tổng số ngày nghỉ'), '2')
    expect(await within(dialog).findByText(/vượt số phép còn có thể xin/)).toBeInTheDocument()
  })

  it('trưởng khoa duyệt: đơn chờ quyết định, mở đơn, không đồng ý bắt buộc lý do', { timeout: 30_000 }, async () => {
    const user = userEvent.setup()
    let current = request()
    const { calls } = mockApi({
      ...baseRoutes(headSession()),
      'GET /api/v1/departments': departments,
      'GET /api/v1/leave/requests/counts': { awaitingMe: 1 },
      'GET /api/v1/leave/requests': (call: ApiCall) =>
        pageOf(call.search.includes('view=All') ? [] : [listItem({ id: 'l-3', number: 'NP-2026-000003', status: 'PendingDepartment', currentStep: 'Department', canDecide: true })]),
      'GET /api/v1/leave/requests/l-3': () => current,
      'POST /api/v1/leave/requests/l-3/decision': () => (current = request({
        status: 'Rejected',
        currentStep: null,
        closedAtUtc: '2026-12-01T03:00:00Z',
        steps: [
          { step: 'Department', state: 'Declined', actorName: 'Trưởng khoa (giả lập)', atUtc: '2026-12-01T03:00:00Z', note: 'Khoa đông bệnh (giả lập)' },
          { step: 'Hr', state: 'Waiting', actorName: null, atUtc: null, note: null },
        ],
        actions: { canDecide: false, canCancel: false, canEscalate: false },
      })),
    })
    renderApp('/nghi-phep/duyet')

    expect(await screen.findByText('NP-2026-000003')).toBeInTheDocument()
    expect(screen.getByText('Cần bạn quyết định')).toBeInTheDocument()
    expect(await screen.findByText('Chờ tôi quyết định (1)')).toBeInTheDocument()
    // Trưởng khoa chỉ xem khoa mình: không có ô chọn khoa/phòng.
    expect(screen.queryByLabelText('Khoa/phòng')).not.toBeInTheDocument()
    await user.click(screen.getByText('Tất cả đơn'))
    expect(await screen.findByText('Không có đơn nào.')).toBeInTheDocument()
    expect(lastCall(calls, 'GET', '/api/v1/leave/requests')?.search).toContain('view=All')
    await user.click(screen.getByText(/Chờ tôi quyết định/))
    await user.click(await screen.findByText('NP-2026-000003'))

    expect(await screen.findByRole('heading', { name: 'Đơn nghỉ phép NP-2026-000003' })).toBeInTheDocument()
    expect(screen.getByRole('button', { name: 'Đồng ý' })).toBeInTheDocument()
    await user.click(screen.getByRole('button', { name: 'Không đồng ý' }))
    const dialog = await dialogTitled('Ban phụ trách khoa/phòng: Không đồng ý')
    expect(within(dialog).getByText(/người làm đơn có thể trình Giám đốc/)).toBeInTheDocument()
    await user.click(within(dialog).getByRole('button', { name: 'Không đồng ý' }))
    expect(await within(dialog).findByText('Nhập lý do không đồng ý.')).toBeInTheDocument()
    expect(lastCall(calls, 'POST', '/api/v1/leave/requests/l-3/decision')).toBeUndefined()

    await user.type(within(dialog).getByLabelText('Lý do không đồng ý'), 'Khoa đông bệnh (giả lập)')
    await user.click(within(dialog).getByRole('button', { name: 'Không đồng ý' }))
    await waitFor(() => expect(lastCall(calls, 'POST', '/api/v1/leave/requests/l-3/decision')?.body).toEqual({ approve: false, note: 'Khoa đông bệnh (giả lập)' }))
    expect(await screen.findAllByText('Không được duyệt')).not.toHaveLength(0)
    expect(screen.getByText(/Không đồng ý: Trưởng khoa \(giả lập\)/)).toBeInTheDocument()
    expect(screen.queryByRole('button', { name: 'Đồng ý' })).not.toBeInTheDocument()
  })

  it('người làm đơn trình Giám đốc khi khoa không đồng ý, rồi rút đơn đang chờ (lý do không bắt buộc)', { timeout: 30_000 }, async () => {
    const user = userEvent.setup()
    const rejected = request({
      status: 'Rejected',
      currentStep: null,
      steps: [
        { step: 'Department', state: 'Declined', actorName: 'Trưởng khoa (giả lập)', atUtc: '2026-12-01T03:00:00Z', note: 'Khoa đông bệnh (giả lập)' },
        { step: 'Hr', state: 'Waiting', actorName: null, atUtc: null, note: null },
      ],
      actions: { canDecide: false, canCancel: false, canEscalate: true },
    })
    const escalated = request({
      status: 'PendingHr',
      currentStep: 'Hr',
      needsDirector: true,
      escalated: true,
      steps: [
        { step: 'Department', state: 'Declined', actorName: 'Trưởng khoa (giả lập)', atUtc: '2026-12-01T03:00:00Z', note: 'Khoa đông bệnh (giả lập)' },
        { step: 'Hr', state: 'Current', actorName: null, atUtc: null, note: null },
        { step: 'Director', state: 'Waiting', actorName: null, atUtc: null, note: null },
      ],
      actions: { canDecide: false, canCancel: true, canEscalate: false },
    })
    let current = rejected
    const { calls } = mockApi({
      ...baseRoutes(nurseSession()),
      'GET /api/v1/leave/requests/l-3': () => current,
      'POST /api/v1/leave/requests/l-3/escalate': () => (current = escalated),
      'POST /api/v1/leave/requests/l-3/cancel': () =>
        (current = { ...escalated, status: 'Cancelled', currentStep: null, actions: { canDecide: false, canCancel: false, canEscalate: false } }),
    })
    renderApp('/nghi-phep/don/l-3')

    expect(await screen.findByText(/bạn có thể trình Giám đốc duyệt/)).toBeInTheDocument()
    await user.click(screen.getByRole('button', { name: 'Trình Giám đốc' }))
    const dialog = await dialogTitled('Trình Giám đốc đơn NP-2026-000003')
    await user.click(within(dialog).getByRole('button', { name: 'Trình Giám đốc' }))
    await waitFor(() => expect(lastCall(calls, 'POST', '/api/v1/leave/requests/l-3/escalate')).toBeDefined())
    expect(await screen.findByText('Đơn đang chờ Phòng Tổ chức cán bộ.')).toBeInTheDocument()
    expect(screen.getByText('Giám đốc')).toBeInTheDocument()

    await user.click(screen.getByRole('button', { name: 'Hủy đơn' }))
    const cancel = await dialogTitled('Hủy đơn NP-2026-000003')
    expect(within(cancel).getByLabelText('Lý do hủy (không bắt buộc)')).toBeInTheDocument()
    await user.click(within(cancel).getByRole('button', { name: 'Hủy đơn' }))
    await waitFor(() => expect(lastCall(calls, 'POST', '/api/v1/leave/requests/l-3/cancel')?.body).toEqual({ reason: null }))
  })

  it('Phòng TCCB: danh sách phép năm, sửa hồ sơ, chốt số phép, chọn người xuất đơn Excel', { timeout: 30_000 }, async () => {
    const user = userEvent.setup()
    const downloads = captureDownloads()
    const year = dayjs().year()
    const row = (overrides: Partial<StaffLeaveRow['profile']> = {}, b: Partial<LeaveBalance> = {}): StaffLeaveRow => ({
      profile: { ...me().profile, hasProfile: false, employeeCode: null, position: null, ...overrides },
      balance: balance({ year, ...b }),
    })
    const rows = [row(), row({ userId: 'u-tk', userName: 'truongkhoa.noi', fullName: 'Trưởng khoa (giả lập)', hasProfile: true, leaveTrack: 'DepartmentLeader' }, { overridden: true, entitlement: 15 })]
    const { calls } = mockApi({
      ...baseRoutes(hrSession()),
      'GET /api/v1/departments': departments,
      'GET /api/v1/leave/staff': pageOf(rows),
      'PUT /api/v1/leave/staff/u-dd/profile': rows[0],
      [`PUT /api/v1/leave/staff/u-dd/entitlements/${year}`]: row({}, { overridden: true, entitlement: 14.5 }),
      'POST /api/v1/leave/forms/export': excel(`don-nghi-phep-${year}.xlsx`),
    })
    renderApp('/nghi-phep/phep-nam')

    expect(await screen.findByText('Trưởng khoa (giả lập)')).toBeInTheDocument()
    expect(screen.getByText('Chưa có hồ sơ')).toBeInTheDocument()
    expect(screen.getByText('đã chốt')).toBeInTheDocument()
    expect(screen.getByLabelText('Khoa/phòng')).toBeInTheDocument()

    await user.click(screen.getByRole('button', { name: 'Hồ sơ Điều dưỡng A (giả lập)' }))
    const profile = await dialogTitled('Hồ sơ nhân viên: Điều dưỡng A (giả lập)')
    // Vị trí lấy sẵn chức danh của tài khoản khi chưa có hồ sơ.
    expect(within(profile).getByLabelText('Vị trí')).toHaveValue('Điều dưỡng')
    await user.type(within(profile).getByLabelText('Mã nhân viên'), 'nv-01')
    await user.click(within(profile).getByLabelText(/Điều dưỡng trưởng, kỹ thuật viên trưởng/))
    await user.click(within(profile).getByRole('button', { name: 'Lưu' }))
    await waitFor(() =>
      expect(lastCall(calls, 'PUT', '/api/v1/leave/staff/u-dd/profile')?.body).toEqual({
        employeeCode: 'nv-01',
        position: 'Điều dưỡng',
        jobTitle: null,
        hireDate: '2015-03-01',
        annualLeaveDays: 12,
        leaveTrack: 'HeadNurse',
      }),
    )
    expect(lastCall(calls, 'PUT', '/api/v1/leave/staff/u-dd/profile')?.search).toBe(`?year=${year}`)

    await user.click(screen.getByRole('button', { name: 'Số phép Điều dưỡng A (giả lập)' }))
    const entitlement = await dialogTitled(`Số phép năm ${year}: Điều dưỡng A (giả lập)`)
    await user.type(within(entitlement).getByLabelText('Số phép năm (ngày)'), '14,5')
    await user.type(within(entitlement).getByLabelText('Ghi chú'), 'Cộng 2,5 ngày năm trước (giả lập)')
    await user.click(within(entitlement).getByRole('button', { name: 'Lưu' }))
    await waitFor(() =>
      expect(lastCall(calls, 'PUT', `/api/v1/leave/staff/u-dd/entitlements/${year}`)?.body).toEqual({ days: 14.5, note: 'Cộng 2,5 ngày năm trước (giả lập)' }),
    )

    expect(screen.getByRole('button', { name: /Xuất đơn \(Excel\)/ })).toBeDisabled()
    const checkboxes = screen.getAllByRole('checkbox')
    await user.click(checkboxes[0]!)
    await user.click(await screen.findByRole('button', { name: /Xuất đơn \(Excel\) – 2 người/ }))
    await waitFor(() => expect(downloads).toEqual([`don-nghi-phep-${year}.xlsx`]))
    expect(lastCall(calls, 'POST', '/api/v1/leave/forms/export')?.body).toEqual({ year, userIds: ['u-dd', 'u-tk'] })
  })
})
