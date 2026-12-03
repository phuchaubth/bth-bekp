import { screen, waitFor, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import dayjs from 'dayjs'
import { afterEach, describe, expect, it, vi } from 'vitest'
import type {
  OvertimeCheck,
  OvertimeInput,
  OvertimeLimits,
  OvertimeOptions,
  OvertimeRequest,
  OvertimeStaff,
  OvertimeSummary,
  OvertimeSummaryRow,
} from '../../api/overtime'
import { Permissions } from '../../auth/permissions'
import { choose, dialogTitled, lastCall } from '../../test/equipmentFixtures'
import { baseRoutes, session } from '../../test/fixtures'
import { mockApi, problem } from '../../test/mockApi'
import { overtimeList as list, overtimeMinutes as minutes, overtimeRequest as request } from '../../test/overtimeFixtures'
import { renderApp } from '../../test/renderApp'

// Dữ liệu giả lập cho test (không phải dữ liệu thật).
const XLSX = 'application/vnd.openxmlformats-officedocument.spreadsheetml.sheet'

const headSession = () =>
  session({
    id: 'u-tk',
    userName: 'truongkhoa.noi',
    fullName: 'Trưởng khoa Nội (giả lập)',
    title: 'Trưởng khoa',
    roles: [{ id: 'r-head', code: 'HEAD_OF_DEPARTMENT', name: 'Trưởng khoa' }],
    permissions: [Permissions.AttendanceSelf, Permissions.AttendanceDepartment, Permissions.OvertimeApprove],
  })

const hrSession = () =>
  session({
    id: 'u-tccb',
    userName: 'tccb.chamcong',
    fullName: 'Phòng TCCB (giả lập)',
    title: null,
    departmentId: 'd-tccb',
    departmentName: 'Phòng Tổ chức cán bộ',
    roles: [{ id: 'r-hr', code: 'HR_ATTENDANCE', name: 'Phòng TCCB (chấm công)' }],
    permissions: [Permissions.AttendanceSelf, Permissions.AttendanceManage],
  })

const defaultLimits: OvertimeLimits = { workdayHours: 4, restDayHours: 12, monthHours: 40, yearHours: 200 }

const options = (overrides: Partial<OvertimeOptions> = {}): OvertimeOptions => ({
  departments: [{ id: 'd-noi', name: 'Khoa Nội tổng hợp', canCreate: true }],
  limits: defaultLimits,
  currentYear: 2026,
  currentMonth: 12,
  periodStartDay: 1,
  canApprove: true,
  canApproveDirector: false,
  canManage: false,
  seesAll: false,
  ...overrides,
})

const staff: OvertimeStaff[] = [
  { userId: 'u-b', fullName: 'Điều dưỡng B (giả lập)', title: 'Điều dưỡng', level: 'Department' },
  { userId: 'u-c', fullName: 'Hộ lý C (giả lập)', title: null, level: 'Department' },
  { userId: 'u-tk', fullName: 'Trưởng khoa Nội (giả lập)', title: 'Trưởng khoa', level: 'Director' },
]

/** Kiểm tra trước khi lập theo người được chọn: B có lịch trực, C vượt mức kỳ, Trưởng khoa đã có đề nghị trùng giờ. */
const checkResult = (userIds: string[]): OvertimeCheck => ({
  isLate: true,
  plannedMinutes: 180,
  regularOverlap: null,
  people: userIds.map((userId) => {
    const person = staff.find((p) => p.userId === userId)!
    return {
      userId,
      fullName: person.fullName,
      level: person.level,
      excesses: userId === 'u-c' ? [{ kind: 'Month' as const, plannedMinutes: 2460, limitHours: 40 }] : [],
      duties: userId === 'u-b' ? [{ date: '2026-12-03', code: 'T', name: 'Trực 24/24 (giả lập)' }] : [],
      conflict: userId === 'u-tk' ? 'đã có đề nghị 17:00 – 19:00 ngày 03/12/2026' : null,
    }
  }),
})

const summaryRow = (overrides: Partial<OvertimeSummaryRow> = {}): OvertimeSummaryRow => ({
  userId: 'u-b',
  fullName: 'Điều dưỡng B (giả lập)',
  title: 'Điều dưỡng',
  departmentId: 'd-noi',
  departmentName: 'Khoa Nội tổng hợp',
  pay: minutes(),
  restMinutes: 0,
  totalMinutes: 0,
  requestCount: 1,
  overMonthLimit: false,
  hasOverLimitApproval: false,
  hasProvisional: false,
  ...overrides,
})

const summary = (rows: OvertimeSummaryRow[], overrides: Partial<OvertimeSummary> = {}): OvertimeSummary => {
  const payTotal = minutes(
    Object.fromEntries(
      (['workdayDay', 'workdayNight', 'restDayDay', 'restDayNight', 'holidayDay', 'holidayNight'] as const).map((key) => [
        key,
        rows.reduce((sum, row) => sum + row.pay[key], 0),
      ]),
    ),
  )
  const restTotal = rows.reduce((sum, row) => sum + row.restMinutes, 0)
  return {
    departmentId: null,
    departmentName: null,
    year: 2026,
    month: 12,
    from: '2026-12-01',
    to: '2026-12-31',
    sheetStatus: null,
    limits: defaultLimits,
    rows,
    payTotal,
    restTotal,
    total: payTotal.total + restTotal,
    pendingCount: 0,
    details: [],
    ...overrides,
  }
}

function captureDownloads() {
  const saved: string[] = []
  URL.createObjectURL = vi.fn(() => 'blob:test/tai-ve')
  URL.revokeObjectURL = vi.fn()
  vi.spyOn(HTMLAnchorElement.prototype, 'click').mockImplementation(function (this: HTMLAnchorElement) {
    saved.push(this.download)
  })
  return saved
}

const download = (fileName: string, type: string) =>
  new Response('tep-gia-lap', {
    headers: { 'Content-Type': type, 'Content-Disposition': `attachment; filename=${fileName}; filename*=UTF-8''${fileName}` },
  })

const popconfirm = async (title: string) => (await screen.findByText(title)).closest('.ant-popover') as HTMLElement

/** Dòng bảng chứa chữ (lấy dòng đầu tiên khi chữ có ở nhiều bảng). */
const rowOf = (text: string, container: HTMLElement = document.body) => within(container).getAllByText(text)[0].closest('tr') as HTMLElement

describe('Làm thêm giờ', () => {
  afterEach(() => {
    vi.useRealTimers()
    vi.restoreAllMocks()
  })

  it('khoa lập đề nghị cho nhiều người: kiểm tra trùng giờ, lịch trực, vượt mức, lập sau; lọc, hủy đề nghị', { timeout: 40_000 }, async () => {
    // 18:30 ngày 03/12: khoảng 17:00 – 20:00 hôm nay đã bắt đầu, đề nghị là lập sau.
    vi.useFakeTimers({ toFake: ['Date'], now: dayjs('2026-12-03T18:30:00').toDate(), shouldAdvanceTime: true })
    const user = userEvent.setup()
    let requests: OvertimeRequest[] = [
      request({
        id: 'ot-1',
        status: 'Approved',
        decidedByName: 'Trưởng khoa Nội (giả lập)',
        decidedAtUtc: '2026-12-02T01:00:00Z',
        count: { state: 'Counted', from: '2026-12-02T17:00:00', to: '2026-12-02T19:50:00', minutes: minutes({ workdayDay: 165 }), final: true },
        canCancel: true,
      }),
      request({
        id: 'ot-2',
        userId: 'u-c',
        fullName: 'Hộ lý C (giả lập)',
        title: null,
        date: '2026-12-05',
        startTime: '07:00:00',
        endTime: '19:00:00',
        plannedMinutes: 720,
        compensation: 'Rest',
        content: 'Tổng vệ sinh khoa (giả lập)',
        count: { state: 'NoPunch', from: null, to: null, minutes: minutes(), final: false },
        warnings: {
          excesses: [{ kind: 'Day', plannedMinutes: 780, limitHours: 12 }],
          duties: [{ date: '2026-12-05', code: 'T', name: 'Trực 24/24 (giả lập)' }],
          regularOverlap: null,
        },
        canDecide: true,
        canCancel: true,
      }),
    ]
    let attempts = 0
    const { calls } = mockApi({
      ...baseRoutes(headSession()),
      'GET /api/v1/overtime/options': options(),
      'GET /api/v1/overtime/requests/pending': [],
      'GET /api/v1/overtime/requests': () => list(requests),
      'GET /api/v1/overtime/staff': staff,
      'POST /api/v1/overtime/check': (call) => checkResult((call.body as OvertimeInput).userIds),
      'POST /api/v1/overtime/requests': (call) => {
        attempts += 1
        if (attempts === 1) {
          return problem(400, 'Dữ liệu không hợp lệ.', { errors: { userIds: ['Hộ lý C (giả lập) đã nghỉ việc từ 01/12/2026 (giả lập).'] } })
        }
        const body = call.body as OvertimeInput
        const made = body.userIds.map((userId, index) =>
          request({
            id: `ot-new-${index}`,
            batchId: 'b-new',
            userId,
            fullName: staff.find((p) => p.userId === userId)!.fullName,
            date: body.date,
            content: body.content,
            compensation: body.compensation,
            isLate: true,
            canDecide: true,
            canCancel: true,
          }),
        )
        requests = [...requests, ...made]
        return made
      },
      'POST /api/v1/overtime/requests/ot-1/cancel': () => {
        requests = requests.map((r) =>
          r.id === 'ot-1' ? { ...r, status: 'Cancelled' as const, cancelledByName: 'Trưởng khoa Nội (giả lập)', cancelledAtUtc: '2026-12-03T11:30:00Z', canCancel: false } : r,
        )
        return requests.find((r) => r.id === 'ot-1')!
      },
    })
    renderApp('/cham-cong/lam-them-gio')

    expect(await screen.findByRole('heading', { name: 'Làm thêm giờ' })).toBeInTheDocument()
    expect(
      await screen.findByText(
        'Mức cảnh báo: 4 giờ mỗi ngày thường; 12 giờ mỗi ngày nghỉ hằng tuần, lễ, Tết; 40 giờ mỗi kỳ chấm công; 200 giờ mỗi năm. Vượt mức vẫn duyệt được, người duyệt ghi lý do.',
      ),
    ).toBeInTheDocument()
    expect(await screen.findByText(/Kỳ chấm công tháng 12\/2026: từ 01\/12\/2026 đến 31\/12\/2026/)).toBeInTheDocument()
    expect(screen.getByText('Khoa đang chấm')).toBeInTheDocument()
    expect(lastCall(calls, 'GET', '/api/v1/overtime/requests')?.search).toBe('?departmentId=d-noi&year=2026&month=12')

    // Đề nghị đã duyệt: giờ được tính theo điểm danh (17:00 – 19:50 làm tròn xuống 2,75 giờ), tách loại ngày, ban ngày.
    const approved = rowOf('Bàn giao người bệnh nặng (giả lập)')
    expect(within(approved).getByText('T4 02/12/2026')).toBeInTheDocument()
    expect(within(approved).getByText('17:00 – 20:00')).toBeInTheDocument()
    expect(within(approved).getByText('Dự kiến 3 giờ')).toBeInTheDocument()
    expect(within(approved).getByText('Đã duyệt')).toBeInTheDocument()
    expect(within(approved).getByText(/^Duyệt: Trưởng khoa Nội \(giả lập\), /)).toBeInTheDocument()
    expect(within(approved).getByText('2,75 giờ')).toBeInTheDocument()
    expect(within(approved).getByText('Có mặt 17:00 – 19:50')).toBeInTheDocument()
    expect(within(approved).getByText('Ngày thường ban ngày 2,75 giờ')).toBeInTheDocument()
    expect(within(approved).getByText('Thanh toán')).toBeInTheDocument()
    expect(within(approved).queryByText('Tạm tính')).not.toBeInTheDocument()
    expect(within(approved).queryByRole('button', { name: 'Duyệt' })).not.toBeInTheDocument()

    // Đề nghị chờ duyệt: chưa có giờ, lịch trực chữ đỏ, vượt mức; Trưởng khoa duyệt, hủy được.
    const waiting = rowOf('Tổng vệ sinh khoa (giả lập)')
    expect(within(waiting).getByText('07:00 – 19:00')).toBeInTheDocument()
    expect(within(waiting).getByText('Dự kiến 12 giờ')).toBeInTheDocument()
    expect(within(waiting).getByText('Chờ duyệt')).toBeInTheDocument()
    expect(within(waiting).getByText('Trưởng khoa/phòng duyệt')).toBeInTheDocument()
    expect(within(waiting).getByText('Nghỉ bù')).toBeInTheDocument()
    expect(within(waiting).getByText('Chưa có giờ')).toBeInTheDocument()
    expect(within(waiting).getByText('Có lịch trực 05/12: T (Trực 24/24 (giả lập))').closest('.ant-typography')).toHaveClass('ant-typography-danger')
    expect(within(waiting).getByText('Vượt mức 12 giờ/ngày: tổng dự kiến 13 giờ')).toBeInTheDocument()
    expect(within(waiting).getByRole('button', { name: 'Duyệt' })).toBeInTheDocument()
    expect(within(waiting).getByRole('button', { name: 'Không duyệt' })).toBeInTheDocument()
    expect(within(waiting).getByRole('button', { name: 'Hủy' })).toBeInTheDocument()

    // Lập đề nghị: khoảng giờ, chọn tất cả người làm thêm, phần mềm kiểm tra ngay.
    await user.click(screen.getByRole('button', { name: /Lập đề nghị/ }))
    const dialog = await dialogTitled('Lập đề nghị làm thêm giờ: Khoa Nội tổng hợp')
    expect(within(dialog).getByLabelText('Ngày làm thêm')).toHaveValue('03/12/2026')
    await user.type(within(dialog).getByLabelText('Từ giờ'), '17:00{Enter}')
    await user.type(within(dialog).getByLabelText('Đến giờ'), '20:00{Enter}')
    expect(await within(dialog).findByText(/^Khoảng giờ: 17:00 – 20:00\./)).toBeInTheDocument()
    await user.click(await within(dialog).findByRole('button', { name: 'Chọn tất cả (3)' }))
    expect(lastCall(calls, 'GET', '/api/v1/overtime/staff')?.search).toBe('?departmentId=d-noi&date=2026-12-03')

    // Trưởng khoa đã có đề nghị trùng giờ: không lập được cho người này; làm thêm giờ của Trưởng khoa do Ban Giám đốc duyệt.
    expect(await within(dialog).findByText('Có người đã có đề nghị trùng giờ: không lập được cho người này', {}, { timeout: 3000 })).toBeInTheDocument()
    expect(
      within(dialog).getByText('Trưởng khoa Nội (giả lập): đã có đề nghị 17:00 – 19:00 ngày 03/12/2026. Bỏ chọn người này hoặc đổi giờ.'),
    ).toBeInTheDocument()
    expect(within(dialog).getByText('Trưởng khoa Nội (giả lập): Ban Giám đốc duyệt.')).toBeInTheDocument()

    // Bỏ chọn Trưởng khoa: còn cảnh báo lịch trực (chữ đỏ), vượt mức kỳ chấm công; vẫn lập được.
    await user.click(within(dialog).getByLabelText('Người làm thêm'))
    const headOption = screen
      .getAllByTitle('Trưởng khoa Nội (giả lập) – Trưởng khoa (Ban Giám đốc duyệt)')
      .find((element) => element.closest('.ant-select-item-option')) as HTMLElement
    await user.click(headOption)
    expect(await within(dialog).findByText('Cảnh báo (vẫn lập, duyệt được)', {}, { timeout: 3000 })).toBeInTheDocument()
    expect(within(dialog).getByText('Điều dưỡng B (giả lập): Có lịch trực 03/12: T (Trực 24/24 (giả lập))')).toHaveClass('ant-typography-danger')
    expect(within(dialog).getByText('Hộ lý C (giả lập): Vượt mức 40 giờ/kỳ chấm công: tổng dự kiến 41 giờ')).toBeInTheDocument()
    expect(within(dialog).getByText('Lập sau')).toBeInTheDocument()
    expect(within(dialog).getByText('Giờ bắt đầu đã qua: đề nghị ghi là lập sau (việc đột xuất).')).toBeInTheDocument()
    expect(within(dialog).queryByText(/Ban Giám đốc duyệt\.$/)).not.toBeInTheDocument()
    expect(lastCall(calls, 'POST', '/api/v1/overtime/check')?.body).toEqual({
      departmentId: 'd-noi',
      date: '2026-12-03',
      startTime: '17:00',
      endTime: '20:00',
      userIds: ['u-b', 'u-c'],
      content: '',
      compensation: 'Pay',
    })

    // Thiếu nội dung công việc thì chưa gửi.
    await user.click(within(dialog).getByRole('button', { name: 'Lập đề nghị' }))
    expect(await within(dialog).findByText('Nhập nội dung công việc làm thêm.')).toBeInTheDocument()
    expect(lastCall(calls, 'POST', '/api/v1/overtime/requests')).toBeUndefined()
    await user.type(within(dialog).getByLabelText('Nội dung công việc'), '  Hoàn thiện hồ sơ bệnh án cuối tháng (giả lập)  ')
    await user.click(within(dialog).getByRole('radio', { name: 'Nghỉ bù' }))

    // Lỗi máy chủ theo trường hiện dưới ô người làm thêm; gửi lại thì lập được.
    await user.click(within(dialog).getByRole('button', { name: 'Lập đề nghị' }))
    expect(await within(dialog).findByText('Hộ lý C (giả lập) đã nghỉ việc từ 01/12/2026 (giả lập).')).toBeInTheDocument()
    await user.click(within(dialog).getByRole('button', { name: 'Lập đề nghị' }))
    expect(await screen.findByText('Đã lập 2 đề nghị làm thêm giờ (lập sau): chờ duyệt.')).toBeInTheDocument()
    expect(lastCall(calls, 'POST', '/api/v1/overtime/requests')?.body).toEqual({
      departmentId: 'd-noi',
      date: '2026-12-03',
      startTime: '17:00',
      endTime: '20:00',
      userIds: ['u-b', 'u-c'],
      content: 'Hoàn thiện hồ sơ bệnh án cuối tháng (giả lập)',
      compensation: 'Rest',
    })
    await waitFor(() => expect(screen.queryByRole('dialog')).not.toBeInTheDocument())
    expect(await screen.findAllByText('Hoàn thiện hồ sơ bệnh án cuối tháng (giả lập)')).toHaveLength(2)

    // Lọc theo trạng thái; hủy đề nghị đã duyệt thì giờ làm thêm không còn được tính.
    await choose(user, document.body, 'Trạng thái đề nghị', 'Đã duyệt')
    await waitFor(() => expect(screen.queryByText('Hoàn thiện hồ sơ bệnh án cuối tháng (giả lập)')).not.toBeInTheDocument())
    expect(screen.queryByText('Tổng vệ sinh khoa (giả lập)')).not.toBeInTheDocument()
    await user.click(within(rowOf('Bàn giao người bệnh nặng (giả lập)')).getByRole('button', { name: 'Hủy' }))
    const confirm = await popconfirm('Hủy đề nghị làm thêm giờ này?')
    expect(within(confirm).getByText('Đề nghị đã duyệt: hủy thì giờ làm thêm không còn được tính.')).toBeInTheDocument()
    await user.click(within(confirm).getByRole('button', { name: 'Hủy đề nghị' }))
    expect(await screen.findByText('Đã hủy đề nghị làm thêm giờ.')).toBeInTheDocument()
    expect(lastCall(calls, 'POST', '/api/v1/overtime/requests/ot-1/cancel')).toBeDefined()
    expect(await screen.findByText('Không có đề nghị ở trạng thái này trong kỳ.')).toBeInTheDocument()
  })

  it('chờ tôi duyệt: chọn nhiều, duyệt vượt mức phải ghi lý do, không duyệt phải ghi lý do; số trên menu, trên thẻ', { timeout: 40_000 }, async () => {
    vi.useFakeTimers({ toFake: ['Date'], now: dayjs('2026-12-03T09:00:00').toDate(), shouldAdvanceTime: true })
    const user = userEvent.setup()
    let pending: OvertimeRequest[] = [
      request({
        id: 'p-1',
        date: '2026-12-04',
        endTime: '21:00:00',
        plannedMinutes: 240,
        content: 'Nhập số liệu báo cáo (giả lập)',
        warnings: { excesses: [{ kind: 'Day', plannedMinutes: 300, limitHours: 4 }], duties: [], regularOverlap: null },
        canDecide: true,
      }),
      request({
        id: 'p-2',
        userId: 'u-c',
        fullName: 'Hộ lý C (giả lập)',
        title: null,
        date: '2026-12-05',
        startTime: '07:00:00',
        endTime: '11:00:00',
        plannedMinutes: 240,
        compensation: 'Rest',
        content: 'Tổng vệ sinh khoa (giả lập)',
        warnings: { excesses: [], duties: [{ date: '2026-12-05', code: 'T', name: 'Trực 24/24 (giả lập)' }], regularOverlap: null },
        canDecide: true,
      }),
      request({
        id: 'p-3',
        userId: 'u-d',
        fullName: 'Kỹ thuật viên D (giả lập)',
        title: null,
        date: '2026-11-28',
        startTime: '22:00:00',
        endTime: '02:00:00',
        plannedMinutes: 240,
        isLate: true,
        content: 'Sửa máy xét nghiệm (giả lập)',
        canDecide: true,
      }),
      request({
        id: 'p-4',
        userId: 'u-e',
        fullName: 'Điều dưỡng E (giả lập)',
        title: null,
        date: '2026-12-07',
        endTime: '19:00:00',
        plannedMinutes: 120,
        content: 'Hướng dẫn sinh viên (giả lập)',
        canDecide: true,
      }),
    ]
    const { calls } = mockApi({
      ...baseRoutes(headSession()),
      'GET /api/v1/overtime/options': options(),
      'GET /api/v1/overtime/requests/pending': () => pending,
      'GET /api/v1/overtime/requests': list([]),
      'POST /api/v1/overtime/requests/decide': (call) => {
        const body = call.body as { ids: string[]; approve: boolean }
        const decided = pending
          .filter((r) => body.ids.includes(r.id))
          .map((r) => ({ ...r, status: body.approve ? ('Approved' as const) : ('Rejected' as const), canDecide: false }))
        pending = pending.filter((r) => !body.ids.includes(r.id))
        return decided
      },
    })
    renderApp('/cham-cong/lam-them-gio?tab=cho-duyet')

    // Đề nghị chờ tôi duyệt của mọi kỳ: số trên thẻ và trên menu.
    expect(await screen.findByText('Nhập số liệu báo cáo (giả lập)')).toBeInTheDocument()
    await waitFor(() => expect(within(screen.getByRole('tab', { name: /Chờ tôi duyệt/ })).getByTitle('4')).toBeInTheDocument())
    await waitFor(() => expect(screen.getAllByTitle('4 việc cần chú ý').length).toBeGreaterThan(0))
    const night = rowOf('Sửa máy xét nghiệm (giả lập)')
    expect(within(night).getByText('T7 28/11/2026')).toBeInTheDocument()
    expect(within(night).getByText('22:00 – 02:00 hôm sau')).toBeInTheDocument()
    expect(within(night).getByText('Lập sau')).toBeInTheDocument()
    expect(within(night).getByText('Khoa Nội tổng hợp')).toBeInTheDocument()
    expect(screen.getByRole('button', { name: 'Duyệt đề nghị đã chọn (0)' })).toBeDisabled()
    // Cột Nội dung công việc có độ rộng riêng: các cột khác không ép cột này còn vài chục px (chạy thật ở màn hình 1600 px).
    const table = night.closest('table') as HTMLTableElement
    const contentColumn = [...table.querySelectorAll('thead th')].findIndex((th) => th.textContent === 'Nội dung công việc')
    expect(parseFloat((table.querySelectorAll('colgroup col')[contentColumn] as HTMLElement).style.width)).toBeGreaterThanOrEqual(240)

    // Chọn hai đề nghị: một vượt mức cảnh báo, một trùng lịch trực.
    await user.click(screen.getByRole('checkbox', { name: 'Chọn đề nghị của Điều dưỡng B (giả lập) ngày T6 04/12/2026' }))
    await user.click(screen.getByRole('checkbox', { name: 'Chọn đề nghị của Hộ lý C (giả lập) ngày T7 05/12/2026' }))
    await user.click(screen.getByRole('button', { name: 'Duyệt đề nghị đã chọn (2)' }))
    const approveDialog = await dialogTitled('Duyệt 2 đề nghị làm thêm giờ')
    expect(within(approveDialog).getByText('Điều dưỡng B (giả lập): T6 04/12/2026, 17:00 – 21:00 (Thanh toán)')).toBeInTheDocument()
    expect(within(approveDialog).getByText('Hộ lý C (giả lập): T7 05/12/2026, 07:00 – 11:00 (Nghỉ bù)')).toBeInTheDocument()
    expect(within(approveDialog).getByText('Có lịch trực trùng ngày làm thêm (vẫn duyệt được)')).toBeInTheDocument()
    expect(within(approveDialog).getByText('Hộ lý C (giả lập): Có lịch trực 05/12: T (Trực 24/24 (giả lập))')).toBeInTheDocument()
    expect(within(approveDialog).getByText('1 đề nghị vượt mức cảnh báo: ghi lý do duyệt')).toBeInTheDocument()
    expect(within(approveDialog).getByText('Điều dưỡng B (giả lập): Vượt mức 4 giờ/ngày: tổng dự kiến 5 giờ')).toBeInTheDocument()
    await user.click(within(approveDialog).getByRole('button', { name: 'Duyệt' }))
    expect(await within(approveDialog).findByText('Nhập lý do duyệt vượt mức cảnh báo.')).toBeInTheDocument()
    expect(lastCall(calls, 'POST', '/api/v1/overtime/requests/decide')).toBeUndefined()
    await user.type(within(approveDialog).getByLabelText('Lý do duyệt vượt mức cảnh báo'), 'Khoa thiếu người cuối năm (giả lập)')
    await user.click(within(approveDialog).getByRole('button', { name: 'Duyệt' }))
    expect(await screen.findByText('Đã duyệt 2 đề nghị làm thêm giờ.')).toBeInTheDocument()
    expect(lastCall(calls, 'POST', '/api/v1/overtime/requests/decide')?.body).toEqual({
      ids: ['p-1', 'p-2'],
      approve: true,
      note: 'Khoa thiếu người cuối năm (giả lập)',
    })
    await waitFor(() => expect(screen.queryByText('Nhập số liệu báo cáo (giả lập)')).not.toBeInTheDocument())
    expect(screen.getByRole('button', { name: 'Duyệt đề nghị đã chọn (0)' })).toBeDisabled()
    await waitFor(() => expect(screen.getAllByTitle('2 việc cần chú ý').length).toBeGreaterThan(0))

    // Duyệt một đề nghị không vượt mức: ý kiến không bắt buộc.
    await user.click(within(rowOf('Hướng dẫn sinh viên (giả lập)')).getByRole('button', { name: 'Duyệt' }))
    const plainDialog = await dialogTitled('Duyệt 1 đề nghị làm thêm giờ')
    expect(within(plainDialog).getByLabelText('Ý kiến (không bắt buộc)')).toBeInTheDocument()
    expect(within(plainDialog).queryByText(/vượt mức cảnh báo/)).not.toBeInTheDocument()
    await user.click(within(plainDialog).getByRole('button', { name: 'Duyệt' }))
    expect(await screen.findByText('Đã duyệt 1 đề nghị làm thêm giờ.')).toBeInTheDocument()
    expect(lastCall(calls, 'POST', '/api/v1/overtime/requests/decide')?.body).toEqual({ ids: ['p-4'], approve: true, note: null })

    // Không duyệt phải ghi lý do.
    await user.click(within(rowOf('Sửa máy xét nghiệm (giả lập)')).getByRole('button', { name: 'Không duyệt' }))
    const rejectDialog = await dialogTitled('Không duyệt 1 đề nghị làm thêm giờ')
    await user.click(within(rejectDialog).getByRole('button', { name: 'Không duyệt' }))
    expect(await within(rejectDialog).findByText('Nhập lý do không duyệt.')).toBeInTheDocument()
    await user.type(within(rejectDialog).getByLabelText('Lý do không duyệt'), 'Không phải việc đột xuất (giả lập)')
    await user.click(within(rejectDialog).getByRole('button', { name: 'Không duyệt' }))
    expect(await screen.findByText('Đã ghi không duyệt 1 đề nghị làm thêm giờ.')).toBeInTheDocument()
    expect(lastCall(calls, 'POST', '/api/v1/overtime/requests/decide')?.body).toEqual({
      ids: ['p-3'],
      approve: false,
      note: 'Không phải việc đột xuất (giả lập)',
    })
    expect(await screen.findByText('Không có đề nghị chờ bạn duyệt.')).toBeInTheDocument()
    await waitFor(() => expect(screen.queryAllByTitle(/việc cần chú ý$/)).toHaveLength(0))
  })

  it('Phòng TCCB: bảng tổng hợp toàn viện, xuất Excel, Excel chi tiết; bảng của khoa in PDF; đặt mức cảnh báo', { timeout: 40_000 }, async () => {
    vi.useFakeTimers({ toFake: ['Date'], now: dayjs('2026-12-03T09:00:00').toDate(), shouldAdvanceTime: true })
    const user = userEvent.setup()
    const saved = captureDownloads()
    let limits = defaultLimits
    let limitAttempts = 0
    const nurse = summaryRow({
      pay: minutes({ workdayDay: 165, restDayDay: 240 }),
      restMinutes: 120,
      totalMinutes: 525,
      requestCount: 3,
      hasOverLimitApproval: true,
    })
    const aide = summaryRow({
      userId: 'u-c',
      fullName: 'Hộ lý C (giả lập)',
      title: null,
      departmentId: 'd-ngoai',
      departmentName: 'Khoa Ngoại tổng hợp',
      pay: minutes({ workdayNight: 90, holidayDay: 2400 }),
      totalMinutes: 2490,
      requestCount: 5,
      overMonthLimit: true,
      hasProvisional: true,
    })
    const detail = request({
      status: 'Approved',
      decidedByName: 'Trưởng khoa Nội (giả lập)',
      decidedAtUtc: '2026-12-02T01:00:00Z',
      count: { state: 'Counted', from: '2026-12-02T17:00:00', to: '2026-12-02T19:50:00', minutes: minutes({ workdayDay: 165 }), final: true },
    })
    const { calls } = mockApi({
      ...baseRoutes(hrSession()),
      'GET /api/v1/overtime/options': () =>
        options({
          departments: [
            { id: 'd-noi', name: 'Khoa Nội tổng hợp', canCreate: false },
            { id: 'd-ngoai', name: 'Khoa Ngoại tổng hợp', canCreate: false },
            { id: 'd-tccb', name: 'Phòng Tổ chức cán bộ', canCreate: true },
          ],
          limits,
          canApprove: false,
          canManage: true,
          seesAll: true,
        }),
      'GET /api/v1/overtime/requests': list([], { departmentId: 'd-tccb', departmentName: 'Phòng Tổ chức cán bộ' }),
      'GET /api/v1/overtime/summary': (call) =>
        call.search.includes('departmentId=d-noi')
          ? summary([nurse], { departmentId: 'd-noi', departmentName: 'Khoa Nội tổng hợp', sheetStatus: 'Submitted' })
          : summary([nurse, aide], { pendingCount: 2, details: [detail] }),
      'GET /api/v1/overtime/summary/export': (call) => {
        const query = new URLSearchParams(call.search)
        if (query.get('format') === 'pdf') {
          return download('lam-them-gio-2026-12-khoa-noi.pdf', 'application/pdf')
        }
        return download(query.get('detail') ? 'lam-them-gio-chi-tiet-2026-12.xlsx' : 'lam-them-gio-2026-12.xlsx', XLSX)
      },
      'PUT /api/v1/overtime/limits': (call) => {
        limitAttempts += 1
        if (limitAttempts === 1) {
          return problem(400, 'Dữ liệu không hợp lệ.', { errors: { monthHours: ['Mức mỗi kỳ chấm công không được lớn hơn mức mỗi năm (giả lập).'] } })
        }
        limits = call.body as OvertimeLimits
        return limits
      },
    })
    renderApp('/cham-cong/lam-them-gio?tab=tong-hop')

    // Mặc định toàn viện: mỗi người một dòng, có cột khoa/phòng; giờ ghi số thập phân; dòng tổng cộng.
    const table = (await screen.findByText('Giờ thanh toán')).closest('.ant-table-wrapper') as HTMLElement
    expect(await within(table).findByText('Hộ lý C (giả lập)')).toBeInTheDocument()
    expect(lastCall(calls, 'GET', '/api/v1/overtime/summary')?.search).toBe('?year=2026&month=12')
    expect(screen.getByTitle('Toàn viện')).toBeInTheDocument()
    expect(within(table).getByRole('columnheader', { name: 'Khoa/phòng' })).toBeInTheDocument()
    const nurseRow = rowOf('Điều dưỡng B (giả lập)', table)
    expect(within(nurseRow).getByText('Khoa Nội tổng hợp')).toBeInTheDocument()
    expect(within(nurseRow).getByText('2,75')).toBeInTheDocument()
    expect(within(nurseRow).getByText('6,75')).toBeInTheDocument()
    expect(within(nurseRow).getByText('8,75')).toBeInTheDocument()
    expect(within(nurseRow).getByText('3 lần làm thêm')).toBeInTheDocument()
    expect(within(nurseRow).getByText('Có lần duyệt vượt mức cảnh báo')).toBeInTheDocument()
    expect(within(nurseRow).queryByText(/^Vượt /)).not.toBeInTheDocument()
    const aideRow = rowOf('Hộ lý C (giả lập)', table)
    expect(within(aideRow).getByText('Khoa Ngoại tổng hợp')).toBeInTheDocument()
    expect(within(aideRow).getByText('1,5')).toBeInTheDocument()
    expect(within(aideRow).getAllByText('41,5')).toHaveLength(2)
    expect(within(aideRow).getByText('Vượt 40 giờ/kỳ chấm công')).toBeInTheDocument()
    expect(within(aideRow).getByText('Có giờ tạm tính (còn nhận điểm danh)')).toBeInTheDocument()
    const totalRow = within(table).getAllByText('Tổng cộng').at(-1)!.closest('tr') as HTMLElement
    expect(within(totalRow).getByText('48,25')).toBeInTheDocument()
    expect(within(totalRow).getByText('50,25')).toBeInTheDocument()
    expect(screen.getByText('Còn 2 đề nghị chờ duyệt chưa có trong bảng: duyệt xong rồi in, xuất lại.')).toBeInTheDocument()
    expect(screen.getByText(/^Kỳ chấm công tháng 12\/2026: từ 01\/12\/2026 đến 31\/12\/2026\. Chỉ gồm đề nghị đã duyệt/)).toBeInTheDocument()
    const details = screen.getByText('Chi tiết các lần làm thêm đã duyệt (1)').closest('.ant-card') as HTMLElement
    expect(within(details).getByText('Có mặt 17:00 – 19:50')).toBeInTheDocument()
    expect(within(details).queryByText('Cảnh báo')).not.toBeInTheDocument()
    // Toàn viện không in PDF (mẫu có chỗ ký theo khoa/phòng).
    expect(screen.queryByRole('button', { name: /In PDF/ })).not.toBeInTheDocument()

    await user.click(screen.getByRole('button', { name: /Xuất Excel/ }))
    await waitFor(() => expect(saved).toContain('lam-them-gio-2026-12.xlsx'))
    expect(lastCall(calls, 'GET', '/api/v1/overtime/summary/export')?.search).toBe('?year=2026&month=12&format=xlsx')
    await user.click(screen.getByRole('button', { name: /Excel chi tiết từng lần/ }))
    await waitFor(() => expect(saved).toContain('lam-them-gio-chi-tiet-2026-12.xlsx'))
    expect(lastCall(calls, 'GET', '/api/v1/overtime/summary/export')?.search).toBe('?year=2026&month=12&format=xlsx&detail=true')

    // Bảng của một khoa: trạng thái bảng chấm công, In PDF có chỗ ký.
    await choose(user, document.body, 'Khoa/phòng của bảng tổng hợp', 'Khoa Nội tổng hợp')
    expect(await screen.findByText('Đã gửi Phòng TCCB')).toBeInTheDocument()
    expect(lastCall(calls, 'GET', '/api/v1/overtime/summary')?.search).toBe('?departmentId=d-noi&year=2026&month=12')
    await waitFor(() => expect(screen.queryByText('Hộ lý C (giả lập)')).not.toBeInTheDocument())
    expect(screen.queryByText(/chờ duyệt chưa có trong bảng/)).not.toBeInTheDocument()
    await user.click(screen.getByRole('button', { name: /In PDF/ }))
    await waitFor(() => expect(saved).toContain('lam-them-gio-2026-12-khoa-noi.pdf'))
    expect(lastCall(calls, 'GET', '/api/v1/overtime/summary/export')?.search).toBe('?departmentId=d-noi&year=2026&month=12&format=pdf')

    // Mức cảnh báo: lỗi máy chủ theo ô; lưu lại được thì dòng mức cảnh báo đầu trang đổi theo.
    await user.click(screen.getByRole('tab', { name: 'Mức cảnh báo' }))
    const month = await screen.findByLabelText('Mỗi kỳ chấm công (giờ)')
    expect(month).toHaveValue('40')
    await user.clear(month)
    await user.type(month, '50')
    await user.click(screen.getByRole('button', { name: 'Lưu mức cảnh báo' }))
    expect(await screen.findByText('Mức mỗi kỳ chấm công không được lớn hơn mức mỗi năm (giả lập).')).toBeInTheDocument()
    await user.click(screen.getByRole('button', { name: 'Lưu mức cảnh báo' }))
    expect(await screen.findByText('Đã lưu mức cảnh báo làm thêm giờ.')).toBeInTheDocument()
    expect(lastCall(calls, 'PUT', '/api/v1/overtime/limits')?.body).toEqual({ workdayHours: 4, restDayHours: 12, monthHours: 50, yearHours: 200 })
    expect(await screen.findByText(/^Mức cảnh báo: 4 giờ mỗi ngày thường; 12 giờ mỗi ngày nghỉ hằng tuần, lễ, Tết; 50 giờ mỗi kỳ chấm công;/)).toBeInTheDocument()
  })

  it('Ban Giám đốc (không có quyền duyệt của Trưởng khoa): thẻ Chờ tôi duyệt có số, duyệt làm thêm giờ của Trưởng khoa', async () => {
    mockApi({
      ...baseRoutes(
        session({
          id: 'u-bgd',
          userName: 'bangiamdoc',
          fullName: 'Ban Giám đốc (giả lập)',
          title: null,
          departmentId: 'd-bgd',
          departmentName: 'Ban Giám đốc',
          roles: [{ id: 'r-bgd', code: 'ATTENDANCE_DIRECTOR', name: 'Ban Giám đốc (chấm công)' }],
          permissions: [Permissions.AttendanceSelf, Permissions.AttendanceOverview, Permissions.OvertimeDirector],
        }),
      ),
      'GET /api/v1/overtime/options': options({
        departments: [{ id: 'd-noi', name: 'Khoa Nội tổng hợp', canCreate: false }],
        canApprove: false,
        canApproveDirector: true,
        seesAll: true,
      }),
      'GET /api/v1/overtime/requests/pending': [
        request({
          id: 'p-head',
          userId: 'u-tk',
          fullName: 'Trưởng khoa Nội (giả lập)',
          title: 'Trưởng khoa',
          level: 'Director',
          content: 'Hội chẩn ca bệnh khó (giả lập)',
          canDecide: true,
        }),
      ],
      'GET /api/v1/overtime/requests': list([]),
    })
    renderApp('/cham-cong/lam-them-gio?tab=cho-duyet')

    expect(await screen.findByText('Hội chẩn ca bệnh khó (giả lập)')).toBeInTheDocument()
    expect(screen.getByRole('tab', { name: /Chờ tôi duyệt/, selected: true })).toBeInTheDocument()
    await waitFor(() => expect(within(screen.getByRole('tab', { name: /Chờ tôi duyệt/ })).getByTitle('1')).toBeInTheDocument())
    await waitFor(() => expect(screen.getAllByTitle('1 việc cần chú ý').length).toBeGreaterThan(0))
    expect(within(rowOf('Hội chẩn ca bệnh khó (giả lập)')).getByRole('button', { name: 'Duyệt' })).toBeEnabled()
  })

  it('tài khoản không duyệt, không đặt mức: không có thẻ Chờ tôi duyệt, Mức cảnh báo; bảng đã gửi thì không lập, hủy được nữa', async () => {
    const user = userEvent.setup()
    mockApi({
      ...baseRoutes(
        session({
          id: 'u-cc',
          userName: 'chamcong.noi',
          fullName: 'Người chấm công Nội (giả lập)',
          roles: [{ id: 'r-keeper', code: 'ATTENDANCE_KEEPER', name: 'Người chấm công' }],
          permissions: [Permissions.AttendanceSelf, Permissions.AttendanceDepartment],
        }),
      ),
      'GET /api/v1/overtime/options': options({ canApprove: false }),
      'GET /api/v1/overtime/requests': list([request({ status: 'Approved', canCancel: false })], { sheetStatus: 'Submitted', canCreate: false }),
      'GET /api/v1/overtime/summary': summary([summaryRow({ pay: minutes({ workdayDay: 165 }), totalMinutes: 165 })], {
        departmentId: 'd-noi',
        departmentName: 'Khoa Nội tổng hợp',
        sheetStatus: 'Submitted',
      }),
    })
    renderApp('/cham-cong/lam-them-gio?tab=muc-canh-bao')

    // Thẻ không được phép trên địa chỉ: về thẻ Đề nghị của khoa/phòng.
    expect(
      await screen.findByText(
        'Bảng chấm công của kỳ này đã gửi Phòng TCCB: không lập, hủy đề nghị của kỳ này được nữa (Phòng TCCB trả lại bảng thì làm tiếp được). Đề nghị chờ duyệt vẫn duyệt được đến khi Phòng TCCB duyệt bảng.',
      ),
    ).toBeInTheDocument()
    expect(screen.getByRole('tab', { name: 'Đề nghị của khoa/phòng', selected: true })).toBeInTheDocument()
    expect(screen.queryByRole('tab', { name: /Chờ tôi duyệt/ })).not.toBeInTheDocument()
    expect(screen.queryByRole('tab', { name: 'Mức cảnh báo' })).not.toBeInTheDocument()
    expect(within(rowOf('Bàn giao người bệnh nặng (giả lập)')).queryByRole('button')).not.toBeInTheDocument()

    // Bảng tổng hợp chỉ của khoa mình (không có Toàn viện).
    await user.click(screen.getByRole('tab', { name: 'Bảng tổng hợp' }))
    expect(await screen.findByRole('button', { name: /In PDF/ })).toBeEnabled()
    await user.click(screen.getByLabelText('Khoa/phòng của bảng tổng hợp'))
    expect(screen.queryByTitle('Toàn viện')).not.toBeInTheDocument()
  })
})
