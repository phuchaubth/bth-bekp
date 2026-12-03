import { act, screen, waitFor, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import dayjs from 'dayjs'
import { afterEach, describe, expect, it, vi } from 'vitest'
import type {
  AttendanceDashboard,
  AttendanceDashboardLogEntry,
  AttendanceDashboardPerson,
  AttendanceDashboardTotals,
  AttendanceDashboardTrend,
  AttendanceDepartmentRule,
  AttendanceExplanation,
  AttendancePunchBoard,
} from '../../api/attendance'
import { Permissions } from '../../auth/permissions'
import { lastCall } from '../../test/equipmentFixtures'
import { baseRoutes, session } from '../../test/fixtures'
import { mockApi, type ApiCall } from '../../test/mockApi'
import { renderApp } from '../../test/renderApp'

// Quyết định 89: thẻ Dashboard của trang Theo dõi điểm danh. Dữ liệu giả lập cho test (không phải dữ liệu thật).
const PAGE = '/cham-cong/theo-doi-diem-danh'
const TODAY = '2026-10-15'
const NOW = dayjs('2026-10-15T09:00:00').toDate()
const DASHBOARD = '/api/v1/attendance/dashboard'
const TREND = '/api/v1/attendance/dashboard/trend'

const keeperSession = () =>
  session({
    id: 'u-cc',
    userName: 'chamcong.noi',
    fullName: 'Người chấm công (giả lập)',
    roles: [{ id: 'r-keeper', code: 'ATTENDANCE_KEEPER', name: 'Người chấm công khoa/phòng' }],
    permissions: [Permissions.AttendanceSelf, Permissions.AttendanceDepartment],
    departments: [
      { id: 'd-noi', name: 'Khoa Nội tổng hợp' },
      { id: 'd-cc', name: 'Khoa Cấp cứu' },
    ],
  })

const hrSession = () =>
  session({
    id: 'u-tccb',
    userName: 'tccb.chamcong',
    fullName: 'Phòng TCCB (giả lập)',
    departmentId: null,
    departmentName: null,
    roles: [{ id: 'r-hr', code: 'ATTENDANCE_HR', name: 'Phòng TCCB (chấm công)' }],
    permissions: [Permissions.AttendanceSelf, Permissions.AttendanceManage],
  })

const directorSession = () =>
  session({
    id: 'u-bgd',
    userName: 'bangiamdoc',
    fullName: 'Ban Giám đốc (giả lập)',
    departmentId: 'd-bgd',
    departmentName: 'Ban Giám đốc',
    roles: [{ id: 'r-bgd', code: 'ATTENDANCE_DIRECTOR', name: 'Ban Giám đốc (chấm công)' }],
    permissions: [Permissions.AttendanceSelf, Permissions.AttendanceOverview, Permissions.LeaveRequest],
  })

const rules: AttendanceDepartmentRule[] = [
  { departmentId: 'd-cc', departmentName: 'Khoa Cấp cứu', isActive: true, campusId: null, campusName: 'Cơ sở 1', saturday: 'None' },
  { departmentId: 'd-noi', departmentName: 'Khoa Nội tổng hợp', isActive: true, campusId: null, campusName: 'Cơ sở 1', saturday: 'Morning' },
]

const totals = (overrides: Partial<AttendanceDashboardTotals> = {}): AttendanceDashboardTotals => ({
  staff: 0,
  required: 0,
  present: 0,
  late: 0,
  early: 0,
  excused: 0,
  missing: 0,
  notDueYet: 0,
  rate: null,
  ...overrides,
})

const person = (userId: string, fullName: string, overrides: Partial<AttendanceDashboardPerson> = {}): AttendanceDashboardPerson => ({
  userId,
  fullName,
  title: 'Điều dưỡng',
  group: 'Present',
  exempt: false,
  late: false,
  early: false,
  notDueYet: false,
  status: 'InProgress',
  in: null,
  out: null,
  lateMinutes: 0,
  earlyMinutes: 0,
  reasons: [],
  ...overrides,
})

const logEntry = (overrides: Partial<AttendanceDashboardLogEntry> = {}): AttendanceDashboardLogEntry => ({
  occurredAtUtc: '2026-10-15T00:25:00Z',
  time: '07:25:00',
  userId: 'u-b',
  fullName: 'Điều dưỡng B (giả lập)',
  homeDepartmentId: 'd-noi',
  homeDepartmentName: 'Khoa Nội tổng hợp',
  isIn: true,
  method: 'Phone',
  punchDepartmentId: null,
  punchDepartmentName: null,
  lateMinutes: 0,
  earlyMinutes: 0,
  ...overrides,
})

// Khoa Nội: 7 nhân viên, 6 phải điểm danh; đã vào 2 (1 đi trễ), vắng có lý do 2, chưa điểm danh 2 (1 chưa đến giờ làm); 2 ÷ (6 − 2) = 50%.
const wardTotals = totals({ staff: 7, required: 6, present: 2, late: 1, excused: 2, missing: 2, notDueYet: 1, rate: 50 })

const wardDashboard = (generatedAtUtc = '2026-10-15T02:00:05Z', date = TODAY): AttendanceDashboard => ({
  departmentId: 'd-noi',
  departmentName: 'Khoa Nội tổng hợp',
  date,
  isToday: date === TODAY,
  punchFromDate: '2026-10-12',
  generatedAtUtc,
  totals: wardTotals,
  departments: [],
  people: [
    person('u-d', 'Điều dưỡng D (giả lập)', { group: 'Missing', status: 'NoPunch' }),
    person('u-e', 'Điều dưỡng E (giả lập)', { group: 'Missing', status: 'Upcoming', notDueYet: true }),
    person('u-a', 'Điều dưỡng A (giả lập)', { late: true, lateMinutes: 20, in: '07:50:00' }),
    person('u-b', 'Điều dưỡng B (giả lập)', { in: '07:25:00' }),
    person('u-c', 'Điều dưỡng C (giả lập)', {
      group: 'Excused',
      status: 'NoPunch',
      reasons: [
        { half: 'Morning', code: 'P', name: 'Phép năm', source: 'Leave' },
        { half: 'Afternoon', code: 'P', name: 'Phép năm', source: 'Leave' },
      ],
    }),
    person('u-f', 'Bác sĩ F (giả lập)', {
      title: 'Bác sĩ',
      group: 'Excused',
      status: 'NoPunch',
      reasons: [
        { half: 'Morning', code: 'CT', name: 'Công tác', source: 'Manual' },
        { half: 'Afternoon', code: 'NB', name: 'Nghỉ bù', source: 'Duty' },
      ],
    }),
    person('u-cc', 'Người chấm công (giả lập)', { title: null, group: 'NotRequired', status: 'NotRequired', exempt: true }),
  ],
  log: [
    logEntry({ occurredAtUtc: '2026-10-15T01:55:00Z', time: '08:55:00', userId: 'u-a', fullName: 'Điều dưỡng A (giả lập)', isIn: false }),
    logEntry({
      occurredAtUtc: '2026-10-15T00:50:00Z',
      time: '07:50:00',
      userId: 'u-a',
      fullName: 'Điều dưỡng A (giả lập)',
      method: 'Qr',
      punchDepartmentId: 'd-noi',
      punchDepartmentName: 'Khoa Nội tổng hợp',
      lateMinutes: 20,
    }),
    logEntry(),
  ],
  logTotal: 3,
})

// Toàn viện: Khoa Cấp cứu 2/3, Khoa Nội như trên; 4 ÷ (9 − 2) = 57,1%. Nhật ký chỉ trả 2 lượt mới nhất trên 350 lượt.
const hospitalDashboard = (date = TODAY): AttendanceDashboard => ({
  departmentId: null,
  departmentName: null,
  date,
  isToday: date === TODAY,
  punchFromDate: '2026-10-12',
  generatedAtUtc: '2026-10-15T02:00:05Z',
  totals: totals({ staff: 10, required: 9, present: 4, late: 1, excused: 2, missing: 3, notDueYet: 1, rate: 57.1 }),
  departments: [
    { departmentId: 'd-cc', departmentName: 'Khoa Cấp cứu', totals: totals({ staff: 3, required: 3, present: 2, missing: 1, rate: 66.7 }) },
    { departmentId: 'd-noi', departmentName: 'Khoa Nội tổng hợp', totals: wardTotals },
  ],
  people: [],
  log: [
    logEntry({
      occurredAtUtc: '2026-10-15T00:40:00Z',
      time: '07:40:00',
      userId: 'u-bs',
      fullName: 'Bác sĩ Cấp cứu (giả lập)',
      homeDepartmentId: 'd-cc',
      homeDepartmentName: 'Khoa Cấp cứu',
      method: 'Qr',
      punchDepartmentId: 'd-noi',
      punchDepartmentName: 'Khoa Nội tổng hợp',
    }),
    logEntry(),
  ],
  logTotal: 350,
})

// 7 ngày đến hôm nay: Chủ nhật 11/10 không ai phải điểm danh.
const trend = (departmentId: string | null): AttendanceDashboardTrend => ({
  departmentId,
  days: [
    { date: '2026-10-09', totals: totals({ required: 6, present: 6, rate: 100 }) },
    { date: '2026-10-10', totals: totals({ required: 5, present: 4, late: 2, missing: 1, rate: 80 }) },
    { date: '2026-10-11', totals: totals() },
    { date: '2026-10-12', totals: totals({ required: 6, present: 3, early: 1, excused: 2, missing: 1, rate: 75 }) },
    { date: '2026-10-13', totals: totals({ required: 6, present: 4, missing: 2, rate: 66.7 }) },
    { date: '2026-10-14', totals: totals({ required: 6, present: 5, late: 1, missing: 1, rate: 83.3 }) },
    { date: TODAY, totals: wardTotals },
  ],
})

const explanation = (overrides: Partial<AttendanceExplanation> = {}): AttendanceExplanation => ({
  id: 'gt-1',
  userId: 'u-a',
  requestedByName: 'Điều dưỡng A (giả lập)',
  departmentId: 'd-noi',
  departmentName: 'Khoa Nội tổng hợp',
  date: TODAY,
  kind: 'Late',
  minutes: 20,
  reason: 'Kẹt xe (giả lập)',
  status: 'Pending',
  createdAtUtc: '2026-10-15T01:00:00Z',
  decidedByName: null,
  decisionNote: null,
  decidedAtUtc: null,
  canDecide: true,
  ...overrides,
})

const emptyBoard = (departmentId: string, departmentName: string): AttendancePunchBoard => ({
  departmentId,
  departmentName,
  date: TODAY,
  punchFromDate: '2026-10-12',
  rows: [],
})

const byDepartment = (call: ApiCall) => new URLSearchParams(call.search).get('departmentId')
const count = (calls: ApiCall[], path: string) => calls.filter((c) => c.method === 'GET' && c.path === path).length
const card = (title: string) => screen.getByText(title).closest('.ant-card') as HTMLElement
const tile = (label: string) => screen.getByRole('button', { name: new RegExp(`^${label}`) })
const at = (utc: string) => dayjs(utc).format('HH:mm:ss')

describe('Theo dõi điểm danh: Dashboard (quyết định 89)', () => {
  afterEach(() => {
    vi.useRealTimers()
    vi.restoreAllMocks()
  })

  it('người chấm công: mở sẵn Dashboard của khoa/phòng chính; ô số liệu, bấm ô để lọc, nhóm nhân viên, lý do vắng, nhật ký, giải trình của khoa', { timeout: 30_000 }, async () => {
    vi.useFakeTimers({ toFake: ['Date'], now: NOW, shouldAdvanceTime: true })
    const user = userEvent.setup()
    const { calls } = mockApi({
      ...baseRoutes(keeperSession()),
      'GET /api/v1/attendance/departments': rules,
      [`GET ${DASHBOARD}`]: wardDashboard(),
      [`GET ${TREND}`]: trend('d-noi'),
      'GET /api/v1/attendance/board': emptyBoard('d-noi', 'Khoa Nội tổng hợp'),
      'GET /api/v1/attendance/explanations': [
        explanation(),
        // Giải trình của khoa khác (người chấm công xem hai khoa): không hiện ở dashboard Khoa Nội.
        explanation({ id: 'gt-2', userId: 'u-bs', requestedByName: 'Bác sĩ Cấp cứu (giả lập)', departmentId: 'd-cc', departmentName: 'Khoa Cấp cứu', reason: 'Xe hỏng (giả lập)' }),
      ],
    })
    const { router } = renderApp(PAGE)

    expect(await screen.findByText('Khoa Nội tổng hợp, ngày 15/10/2026')).toBeInTheDocument()
    expect(screen.getByRole('tab', { name: 'Dashboard', selected: true })).toBeInTheDocument()
    expect(screen.getByRole('tab', { name: 'Bảng điểm danh', selected: false })).toBeInTheDocument()
    expect(lastCall(calls, 'GET', DASHBOARD)?.search).toBe(`?departmentId=d-noi&date=${TODAY}`)
    await waitFor(() => expect(lastCall(calls, 'GET', TREND)?.search).toBe(`?departmentId=d-noi&date=${TODAY}`))
    expect(count(calls, '/api/v1/attendance/board')).toBe(0)
    expect(screen.getByText(`Tự cập nhật mỗi 15 giây · Cập nhật lúc ${at('2026-10-15T02:00:05Z')}`)).toBeInTheDocument()
    expect(screen.queryByRole('button', { name: 'Xem toàn viện' })).not.toBeInTheDocument()

    // Ô số liệu; tỉ lệ có mặt không bấm được.
    expect(tile('Phải điểm danh')).toHaveTextContent(/^Phải điểm danh\s*6\s*trên 7 nhân viên$/)
    expect(tile('Phải điểm danh')).toHaveAttribute('aria-pressed', 'true')
    expect(tile('Đã vào')).toHaveTextContent(/^Đã vào\s*2/)
    expect(tile('Đi trễ')).toHaveTextContent(/^Đi trễ\s*1/)
    expect(tile('Về sớm')).toHaveTextContent(/^Về sớm\s*0/)
    expect(tile('Chưa điểm danh')).toHaveTextContent(/^Chưa điểm danh\s*2\s*1 người chưa đến giờ làm$/)
    expect(tile('Vắng có lý do')).toHaveTextContent(/^Vắng có lý do\s*2/)
    expect(screen.getByRole('group', { name: 'Tỉ lệ có mặt' })).toHaveTextContent('50%')

    // Nhân viên theo nhóm: đi trễ, về sớm là một phần của đã vào.
    expect(within(card('Chưa điểm danh (2)')).getByText('Điều dưỡng D (giả lập)')).toBeInTheDocument()
    const notYet = within(card('Chưa điểm danh (2)')).getByText('Điều dưỡng E (giả lập)').closest('tr')!
    expect(within(notYet).getByText('Chưa đến giờ làm')).toBeInTheDocument()
    const late = within(card('Đi trễ (1)')).getByText('Điều dưỡng A (giả lập)').closest('tr')!
    expect(within(late).getByText('07:50 – —')).toBeInTheDocument()
    expect(within(late).getByText('Trễ 20 phút')).toBeInTheDocument()
    expect(within(card('Về sớm (0)')).getByText('Không có ai.')).toBeInTheDocument()
    const excused = card('Vắng có lý do (2)')
    expect(within(within(excused).getByText('Điều dưỡng C (giả lập)').closest('tr')!).getByText('Cả ngày: Phép năm (đơn nghỉ phép)')).toBeInTheDocument()
    const doctor = within(excused).getByText('Bác sĩ F (giả lập)').closest('tr')!
    expect(within(doctor).getByText('Sáng: Công tác (người chấm công ghi)')).toBeInTheDocument()
    expect(within(doctor).getByText('Chiều: Nghỉ bù (lịch trực)')).toBeInTheDocument()
    expect(within(card('Đã vào (2)')).getByText('Điều dưỡng B (giả lập)')).toBeInTheDocument()
    expect(within(card('Đã vào (2)')).getByText('Điều dưỡng A (giả lập)')).toBeInTheDocument()
    expect(within(card('Không phải điểm danh (1)')).getByText('Miễn điểm danh')).toBeInTheDocument()

    // Bấm ô để chỉ xem một nhóm; bấm lại hoặc "Xem tất cả" để bỏ lọc; dùng được bằng bàn phím.
    await user.click(tile('Vắng có lý do'))
    expect(tile('Vắng có lý do')).toHaveAttribute('aria-pressed', 'true')
    expect(tile('Phải điểm danh')).toHaveAttribute('aria-pressed', 'false')
    expect(screen.getByText('Vắng có lý do (2)')).toBeInTheDocument()
    expect(screen.queryByText('Chưa điểm danh (2)')).not.toBeInTheDocument()
    expect(screen.queryByText('Đã vào (2)')).not.toBeInTheDocument()
    await user.click(within(card('Vắng có lý do (2)')).getByRole('button', { name: 'Xem tất cả' }))
    expect(screen.getByText('Chưa điểm danh (2)')).toBeInTheDocument()
    tile('Đi trễ').focus()
    await user.keyboard('{Enter}')
    expect(screen.getByText('Đi trễ (1)')).toBeInTheDocument()
    expect(screen.queryByText('Vắng có lý do (2)')).not.toBeInTheDocument()
    await user.click(tile('Đi trễ'))
    expect(screen.getByText('Vắng có lý do (2)')).toBeInTheDocument()
    await user.click(tile('Chưa điểm danh'))
    expect(screen.queryByText('Đi trễ (1)')).not.toBeInTheDocument()
    await user.click(tile('Phải điểm danh'))
    expect(screen.getByText('Đi trễ (1)')).toBeInTheDocument()

    // Nhật ký: mới nhất trước, lượt đầu là Vào, nơi quét mã QR, trễ.
    const log = card('Nhật ký điểm danh')
    expect(within(log).getByText('3 lượt')).toBeInTheDocument()
    expect(within(log).queryByText('Khoa/phòng chính')).not.toBeInTheDocument()
    const rows = within(log).getAllByRole('row').slice(1)
    expect(rows.map((r) => within(r).getAllByRole('cell')[0].textContent)).toEqual(['08:55', '07:50', '07:25'])
    expect(within(rows[0]).getByText('Ra')).toBeInTheDocument()
    expect(within(rows[0]).getByText('Bấm trên điện thoại')).toBeInTheDocument()
    expect(within(rows[1]).getByText('Vào')).toBeInTheDocument()
    expect(within(rows[1]).getByText('Quét mã QR tại Khoa Nội tổng hợp')).toBeInTheDocument()
    expect(within(rows[1]).getByText('Trễ 20 phút')).toBeInTheDocument()

    // Giải trình chờ duyệt của khoa đang xem.
    const pending = card('Giải trình chờ duyệt')
    expect(within(pending).getByText('Kẹt xe (giả lập)')).toBeInTheDocument()
    expect(within(pending).queryByText('Xe hỏng (giả lập)')).not.toBeInTheDocument()
    expect(within(within(pending).getByText('Kẹt xe (giả lập)').closest('tr')!).getByRole('button', { name: 'Chấp nhận' })).toBeInTheDocument()

    // Xu hướng 7 ngày: ngày không ai phải điểm danh không có số.
    await user.click(screen.getByRole('button', { name: 'Xem bảng: Tỉ lệ có mặt 7 ngày (%)' }))
    const rate = card('Tỉ lệ có mặt 7 ngày (%)')
    const sunday = within(rate).getByText('11/10/2026').closest('tr')!
    expect(within(sunday).getByText('—')).toBeInTheDocument()
    expect(within(sunday).getByText('Phải điểm danh: 0 · Đã vào: 0 · Vắng có lý do: 0 · Chưa điểm danh: 0')).toBeInTheDocument()
    expect(within(within(rate).getByText('13/10/2026').closest('tr')!).getByText('66,7')).toBeInTheDocument()
    await user.click(screen.getByRole('button', { name: 'Xem bảng: Đi trễ, về sớm 7 ngày (người)' }))
    const lateEarly = card('Đi trễ, về sớm 7 ngày (người)')
    expect(within(within(lateEarly).getByText('11/10/2026').closest('tr')!).getAllByText('—')).toHaveLength(2)
    expect(within(within(lateEarly).getByText('10/10/2026').closest('tr')!).getAllByRole('cell').map((c) => c.textContent)).toEqual(['10/10/2026', '2', '0'])

    // Người chấm công không có lựa chọn Toàn viện.
    await user.click(screen.getByRole('combobox', { name: 'Khoa/Phòng' }))
    await waitFor(() => expect(document.querySelectorAll('.ant-select-item-option').length).toBe(2))
    expect(Array.from(document.querySelectorAll('.ant-select-item-option'), (o) => o.getAttribute('title'))).toEqual(['Khoa Cấp cứu', 'Khoa Nội tổng hợp'])
    await user.keyboard('{Escape}')

    // Thẻ Bảng điểm danh: giữ khoa/phòng đang xem.
    await user.click(screen.getByRole('tab', { name: 'Bảng điểm danh' }))
    expect(await screen.findByText(/^Gồm nhân viên có khoa\/phòng chính là khoa\/phòng này\./)).toBeInTheDocument()
    expect(new URLSearchParams(router.state.location.search).get('the')).toBe('bang')
    expect(lastCall(calls, 'GET', '/api/v1/attendance/board')?.search).toBe(`?departmentId=d-noi&date=${TODAY}`)
    expect(screen.queryByText('Nhật ký điểm danh')).not.toBeInTheDocument()
  })

  it('hôm nay tự cập nhật mỗi 15 giây; sang thẻ Bảng điểm danh thì dừng', { timeout: 30_000 }, async () => {
    vi.useFakeTimers({ now: NOW, shouldAdvanceTime: true })
    const user = userEvent.setup({ advanceTimers: vi.advanceTimersByTime })
    let generatedAt = '2026-10-15T02:00:05Z'
    const { calls } = mockApi({
      ...baseRoutes(keeperSession()),
      'GET /api/v1/attendance/departments': rules,
      [`GET ${DASHBOARD}`]: () => wardDashboard(generatedAt),
      [`GET ${TREND}`]: trend('d-noi'),
      'GET /api/v1/attendance/board': emptyBoard('d-noi', 'Khoa Nội tổng hợp'),
      'GET /api/v1/attendance/explanations': [],
    })
    renderApp(PAGE)

    expect(await screen.findByText(`Tự cập nhật mỗi 15 giây · Cập nhật lúc ${at('2026-10-15T02:00:05Z')}`)).toBeInTheDocument()
    const before = count(calls, DASHBOARD)
    generatedAt = '2026-10-15T02:00:20Z'
    act(() => {
      vi.advanceTimersByTime(15_000)
    })
    expect(await screen.findByText(`Tự cập nhật mỗi 15 giây · Cập nhật lúc ${at('2026-10-15T02:00:20Z')}`)).toBeInTheDocument()
    expect(count(calls, DASHBOARD)).toBeGreaterThan(before)
    expect(lastCall(calls, 'GET', DASHBOARD)?.search).toBe(`?departmentId=d-noi&date=${TODAY}`)

    await user.click(screen.getByRole('tab', { name: 'Bảng điểm danh' }))
    expect(await screen.findByText(/^Gồm nhân viên có khoa\/phòng chính là khoa\/phòng này\./)).toBeInTheDocument()
    const hidden = count(calls, DASHBOARD)
    act(() => {
      vi.advanceTimersByTime(45_000)
    })
    await waitFor(() => expect(count(calls, '/api/v1/attendance/board')).toBeGreaterThan(0))
    expect(count(calls, DASHBOARD)).toBe(hidden)
  })

  it('Phòng TCCB: mở sẵn toàn viện; bảng các khoa/phòng, bấm khoa xem chi tiết, Xem toàn viện; nhật ký ghi khoa/phòng chính', { timeout: 30_000 }, async () => {
    vi.useFakeTimers({ toFake: ['Date'], now: NOW, shouldAdvanceTime: true })
    const user = userEvent.setup()
    const { calls } = mockApi({
      ...baseRoutes(hrSession()),
      'GET /api/v1/attendance/departments': rules,
      [`GET ${DASHBOARD}`]: (call: ApiCall) => (byDepartment(call) === 'd-noi' ? wardDashboard() : hospitalDashboard()),
      [`GET ${TREND}`]: (call: ApiCall) => trend(byDepartment(call)),
      'GET /api/v1/attendance/board': (call: ApiCall) =>
        byDepartment(call) === 'd-noi' ? emptyBoard('d-noi', 'Khoa Nội tổng hợp') : emptyBoard('d-cc', 'Khoa Cấp cứu'),
      'GET /api/v1/attendance/explanations': [
        explanation(),
        // Giải trình của chính mình: Phòng TCCB không tự duyệt (quyết định 88), dashboard toàn viện chỉ hiện giải trình được duyệt.
        explanation({ id: 'gt-3', userId: 'u-tccb', requestedByName: 'Phòng TCCB (giả lập)', departmentId: 'd-cc', departmentName: 'Khoa Cấp cứu', reason: 'Họp ở Sở (giả lập)', canDecide: false }),
      ],
    })
    const { router } = renderApp(PAGE)
    const query = () => new URLSearchParams(router.state.location.search)

    expect(await screen.findByText('Toàn viện, ngày 15/10/2026')).toBeInTheDocument()
    expect(lastCall(calls, 'GET', DASHBOARD)?.search).toBe(`?date=${TODAY}`)
    await waitFor(() => expect(lastCall(calls, 'GET', TREND)?.search).toBe(`?date=${TODAY}`))
    expect(screen.getByRole('combobox', { name: 'Khoa/Phòng' }).closest('.ant-select')).toHaveTextContent('Toàn viện')
    // Toàn viện: ô số liệu chỉ để xem, không lọc.
    expect(screen.queryByRole('button', { name: /^Đã vào/ })).not.toBeInTheDocument()
    expect(screen.getByRole('group', { name: 'Đã vào' })).toHaveTextContent(/^Đã vào\s*4/)
    expect(screen.getByRole('group', { name: 'Tỉ lệ có mặt' })).toHaveTextContent('57,1%')

    const departments = card('Các khoa/phòng')
    const emergency = within(departments).getByRole('button', { name: 'Khoa Cấp cứu' }).closest('tr')!
    expect(within(emergency).getAllByRole('cell').map((c) => c.textContent)).toEqual(['Khoa Cấp cứu', '3', '2', '0', '0', '1', '0', '66,7%'])
    const ward = within(departments).getByRole('button', { name: 'Khoa Nội tổng hợp' }).closest('tr')!
    expect(within(ward).getAllByRole('cell').map((c) => c.textContent)).toEqual(['Khoa Nội tổng hợp', '6', '2', '1', '0', '2 (1 chưa đến giờ)', '2', '50%'])

    const log = card('Nhật ký điểm danh')
    expect(within(log).getByText('2 lượt mới nhất trên 350 lượt')).toBeInTheDocument()
    const qr = within(log).getByText('Bác sĩ Cấp cứu (giả lập)').closest('tr')!
    expect(within(qr).getByText('Khoa Cấp cứu')).toBeInTheDocument()
    expect(within(qr).getByText('Quét mã QR tại Khoa Nội tổng hợp')).toBeInTheDocument()

    const pending = card('Giải trình chờ duyệt')
    expect(within(pending).getByText('Kẹt xe (giả lập)')).toBeInTheDocument()
    expect(within(pending).queryByText('Họp ở Sở (giả lập)')).not.toBeInTheDocument()

    // Bấm tên khoa: xem chi tiết khoa; "Xem toàn viện" quay lại.
    await user.click(within(departments).getByRole('button', { name: 'Khoa Nội tổng hợp' }))
    expect(await screen.findByText('Khoa Nội tổng hợp, ngày 15/10/2026')).toBeInTheDocument()
    expect(query().get('khoa')).toBe('d-noi')
    expect(lastCall(calls, 'GET', DASHBOARD)?.search).toBe(`?departmentId=d-noi&date=${TODAY}`)
    expect(screen.getByText('Chưa điểm danh (2)')).toBeInTheDocument()
    await user.click(tile('Vắng có lý do'))
    expect(screen.queryByText('Chưa điểm danh (2)')).not.toBeInTheDocument()
    await user.click(screen.getByRole('button', { name: 'Xem toàn viện' }))
    expect(await screen.findByText('Toàn viện, ngày 15/10/2026')).toBeInTheDocument()
    expect(query().get('khoa')).toBe('toan-vien')
    expect(lastCall(calls, 'GET', DASHBOARD)?.search).toBe(`?date=${TODAY}`)

    // Bảng điểm danh luôn xem một khoa/phòng: không có Toàn viện, mở khoa đầu danh sách (tài khoản không có khoa/phòng chính).
    await user.click(screen.getByRole('tab', { name: 'Bảng điểm danh' }))
    expect(await screen.findByText('Khoa Cấp cứu, ngày 15/10/2026')).toBeInTheDocument()
    expect(lastCall(calls, 'GET', '/api/v1/attendance/board')?.search).toBe(`?departmentId=d-cc&date=${TODAY}`)
    await user.click(screen.getByRole('combobox', { name: 'Khoa/Phòng' }))
    await waitFor(() => expect(document.querySelectorAll('.ant-select-item-option').length).toBe(2))
    expect(Array.from(document.querySelectorAll('.ant-select-item-option'), (o) => o.getAttribute('title'))).toEqual(['Khoa Cấp cứu', 'Khoa Nội tổng hợp'])
    await user.keyboard('{Escape}')
    // Quay lại Dashboard vẫn là toàn viện.
    await user.click(screen.getByRole('tab', { name: 'Dashboard' }))
    expect(await screen.findByText('Toàn viện, ngày 15/10/2026')).toBeInTheDocument()
  })

  it('ngày đã qua không tự cập nhật; không chọn được ngày tương lai, địa chỉ trang ghi ngày tương lai thì xem hôm nay', { timeout: 30_000 }, async () => {
    vi.useFakeTimers({ now: NOW, shouldAdvanceTime: true })
    const user = userEvent.setup({ advanceTimers: vi.advanceTimersByTime })
    const { calls } = mockApi({
      ...baseRoutes(hrSession()),
      'GET /api/v1/attendance/departments': rules,
      [`GET ${DASHBOARD}`]: (call: ApiCall) => hospitalDashboard(new URLSearchParams(call.search).get('date')!),
      [`GET ${TREND}`]: trend(null),
      'GET /api/v1/attendance/explanations': [],
    })
    const { router } = renderApp(`${PAGE}?ngay=2026-10-14`)

    expect(await screen.findByText('Toàn viện, ngày 14/10/2026')).toBeInTheDocument()
    expect(screen.getByText(`Ngày đã qua, không tự cập nhật · Số liệu lúc ${at('2026-10-15T02:00:05Z')}`)).toBeInTheDocument()
    expect(lastCall(calls, 'GET', DASHBOARD)?.search).toBe('?date=2026-10-14')
    const before = count(calls, DASHBOARD)
    act(() => {
      vi.advanceTimersByTime(90_000)
    })
    await waitFor(() => expect(lastCall(calls, 'GET', TREND)?.search).toBe('?date=2026-10-14'))
    expect(count(calls, DASHBOARD)).toBe(before)

    await user.click(screen.getByLabelText('Ngày'))
    await waitFor(() => expect(document.querySelector('td[title="2026-10-16"]')).toHaveClass('ant-picker-cell-disabled'))
    expect(document.querySelector('td[title="2026-10-15"]')).not.toHaveClass('ant-picker-cell-disabled')
    expect(document.querySelector('td[title="2026-10-01"]')).not.toHaveClass('ant-picker-cell-disabled')
    await user.keyboard('{Escape}')

    await act(() => router.navigate(`${PAGE}?ngay=2026-10-20`))
    expect(await screen.findByText('Toàn viện, ngày 15/10/2026')).toBeInTheDocument()
    expect(lastCall(calls, 'GET', DASHBOARD)?.search).toBe(`?date=${TODAY}`)
    expect(screen.getByText(/^Tự cập nhật mỗi 15 giây/)).toBeInTheDocument()
  })

  it('Ban Giám đốc: chỉ có Dashboard (không có Bảng điểm danh, không xem giải trình), mở sẵn toàn viện, xem được từng khoa', { timeout: 30_000 }, async () => {
    vi.useFakeTimers({ toFake: ['Date'], now: NOW, shouldAdvanceTime: true })
    const user = userEvent.setup()
    const { calls } = mockApi({
      ...baseRoutes(directorSession()),
      'GET /api/v1/attendance/departments': rules,
      [`GET ${DASHBOARD}`]: (call: ApiCall) => (byDepartment(call) === 'd-noi' ? wardDashboard() : hospitalDashboard()),
      [`GET ${TREND}`]: (call: ApiCall) => trend(byDepartment(call)),
    })
    // Địa chỉ trang trỏ thẻ Bảng điểm danh: Ban Giám đốc vẫn xem Dashboard.
    renderApp(`${PAGE}?the=bang`)

    expect(await screen.findByText('Toàn viện, ngày 15/10/2026')).toBeInTheDocument()
    expect(screen.queryByRole('tab')).not.toBeInTheDocument()
    expect(screen.getByText('Các khoa/phòng')).toBeInTheDocument()
    expect(screen.queryByText('Giải trình chờ duyệt')).not.toBeInTheDocument()

    await user.click(within(card('Các khoa/phòng')).getByRole('button', { name: 'Khoa Nội tổng hợp' }))
    expect(await screen.findByText('Khoa Nội tổng hợp, ngày 15/10/2026')).toBeInTheDocument()
    expect(screen.getByText('Vắng có lý do (2)')).toBeInTheDocument()
    expect(screen.getByRole('button', { name: 'Xem toàn viện' })).toBeInTheDocument()
    expect(screen.queryByText('Giải trình chờ duyệt')).not.toBeInTheDocument()
    expect(count(calls, '/api/v1/attendance/board')).toBe(0)
    expect(count(calls, '/api/v1/attendance/explanations')).toBe(0)
  })

  it('người chấm công: địa chỉ trang ghi toàn viện thì vẫn xem khoa/phòng chính của mình', async () => {
    vi.useFakeTimers({ toFake: ['Date'], now: NOW, shouldAdvanceTime: true })
    const { calls } = mockApi({
      ...baseRoutes(keeperSession()),
      'GET /api/v1/attendance/departments': rules,
      [`GET ${DASHBOARD}`]: wardDashboard(),
      [`GET ${TREND}`]: trend('d-noi'),
      'GET /api/v1/attendance/explanations': [],
    })
    renderApp(`${PAGE}?khoa=toan-vien`)

    expect(await screen.findByText('Khoa Nội tổng hợp, ngày 15/10/2026')).toBeInTheDocument()
    expect(calls.filter((c) => c.path === DASHBOARD).every((c) => c.search === `?departmentId=d-noi&date=${TODAY}`)).toBe(true)
  })
})
