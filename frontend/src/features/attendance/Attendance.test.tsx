import { screen, waitFor, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import dayjs from 'dayjs'
import { afterEach, describe, expect, it, vi } from 'vitest'
import type {
  AttendanceCategory,
  AttendanceCell,
  AttendanceCorrection,
  AttendanceMe,
  AttendanceMeDay,
  AttendancePunchDay,
  AttendanceSheet,
  AttendanceSheetListItem,
  AttendanceSymbol,
  AttendanceTotals,
} from '../../api/attendance'
import type { OvertimeRequest } from '../../api/overtime'
import { Permissions } from '../../auth/permissions'
import { choose, dialogTitled, lastCall } from '../../test/equipmentFixtures'
import { baseRoutes, session } from '../../test/fixtures'
import { json, mockApi, noContent, problem } from '../../test/mockApi'
import { overtimeList, overtimeMinutes, overtimeRequest } from '../../test/overtimeFixtures'
import { renderApp } from '../../test/renderApp'

// Dữ liệu giả lập cho test (không phải dữ liệu thật).
const XLSX = 'application/vnd.openxmlformats-officedocument.spreadsheetml.sheet'

const nurseSession = () =>
  session({
    id: 'u-dd',
    userName: 'dieuduong.a',
    fullName: 'Điều dưỡng A (giả lập)',
    roles: [{ id: 'r-nurse', code: 'NURSE', name: 'Điều dưỡng' }],
    permissions: [Permissions.AttendanceSelf, Permissions.LeaveRequest],
  })

const keeperSession = () =>
  session({
    id: 'u-cc',
    userName: 'chamcong.noi',
    fullName: 'Người chấm công (giả lập)',
    roles: [{ id: 'r-keeper', code: 'ATTENDANCE_KEEPER', name: 'Người chấm công khoa/phòng' }],
    permissions: [Permissions.AttendanceSelf, Permissions.AttendanceDepartment],
  })

const hrSession = () =>
  session({
    id: 'u-tccb',
    userName: 'tccb.chamcong',
    fullName: 'Phòng TCCB (giả lập)',
    departmentId: null,
    departmentName: null,
    roles: [{ id: 'r-hr', code: 'ATTENDANCE_HR', name: 'Phòng TCCB (chấm công)' }],
    permissions: [Permissions.AttendanceSelf, Permissions.AttendanceManage, Permissions.LeaveRequest],
  })

const symbol = (code: string, name: string, category: AttendanceCategory, extra: Partial<AttendanceSymbol> = {}): AttendanceSymbol => ({
  id: `sym-${code}`,
  code,
  name,
  category,
  hazard: false,
  family: null,
  dayKind: 'Any',
  sortOrder: 10,
  isActive: true,
  fullPeriodBonusRate: null,
  ...extra,
})

const symbols: AttendanceSymbol[] = [
  symbol('X', 'Đi làm hành chính ngày thường', 'TimeWork', { sortOrder: 10 }),
  symbol('T', 'Trực 24g/24g ngày thường', 'Duty24', { family: 'T', dayKind: 'Weekday', sortOrder: 20 }),
  symbol('P', 'Phép năm', 'PaidPersonalLeave', { sortOrder: 30 }),
  symbol('CT', 'Đi công tác', 'PaidOther', { sortOrder: 40 }),
  symbol('Z9', 'Ký hiệu cũ (giả lập)', 'PaidOther', { sortOrder: 50, isActive: false }),
]

const totals = (overrides: Partial<AttendanceTotals> = {}): AttendanceTotals => ({
  timeWork: 20,
  duty24: 1,
  dutyShift: 0.5,
  compensatoryRest: 0,
  paidPersonalLeave: 1,
  paidOther: 0,
  studyNoWork: 0,
  unpaidLeave: 0,
  socialInsurance: 0,
  hazard: 0,
  paid: 22.5,
  unpaid: 0,
  notCountedForBonus: 0,
  mealAllowance: 22.5,
  ...overrides,
})

const correction = (overrides: Partial<AttendanceCorrection> = {}): AttendanceCorrection => ({
  id: 'c-1',
  userId: 'u-dd',
  requestedByName: 'Điều dưỡng A (giả lập)',
  departmentId: 'd-noi',
  departmentName: 'Khoa Nội tổng hợp',
  date: '2026-10-08',
  part: 'Morning',
  currentCodes: 'X/X',
  requestedCode: 'CT',
  reason: 'Đi công tác Sở Y tế (giả lập)',
  status: 'Pending',
  createdAtUtc: '2026-10-09T01:00:00Z',
  decidedByName: null,
  decisionNote: null,
  decidedAtUtc: null,
  canCancel: true,
  canDecide: false,
  ...overrides,
})

const meDay = (date: string, overrides: Partial<AttendanceMeDay> = {}): AttendanceMeDay => ({
  date,
  kind: 'Weekday',
  morning: 'X',
  afternoon: 'X',
  onLeave: false,
  needsConfirmation: false,
  deadline: date,
  confirmedAtUtc: null,
  late: false,
  punch: null,
  punchMissing: false,
  ...overrides,
})

const me = (overrides: Partial<AttendanceMe> = {}): AttendanceMe => ({
  year: 2026,
  month: 10,
  fromDate: '2026-09-21',
  toDate: '2026-10-20',
  departmentId: 'd-noi',
  departmentName: 'Khoa Nội tổng hợp',
  sheetStatus: 'Draft',
  days: [
    meDay('2026-10-05', { morning: 'P', afternoon: 'P', onLeave: true }),
    meDay('2026-10-09', { confirmedAtUtc: '2026-10-13T02:00:00Z', late: true, deadline: '2026-10-12' }),
    meDay('2026-10-10', { kind: 'Weekend', morning: null, afternoon: null }),
    meDay('2026-10-12', { needsConfirmation: true, deadline: '2026-10-13' }),
    meDay('2026-10-13', { needsConfirmation: true, deadline: '2026-10-14' }),
  ],
  totals: totals(),
  corrections: [correction()],
  punchFromDate: null,
  explanations: [],
  ...overrides,
})

const cell = (code: string | null, overrides: Partial<AttendanceCell> = {}): AttendanceCell => ({ code, source: 'Default', locked: false, ...overrides })

/** Bảng ba ngày (thứ Năm 15/10, thứ Sáu 16/10, thứ Bảy 17/10); điều dưỡng nghỉ phép thứ Sáu (ô khóa). */
const sheet = (overrides: Partial<AttendanceSheet> = {}): AttendanceSheet => ({
  id: 's-1',
  departmentId: 'd-noi',
  departmentName: 'Khoa Nội tổng hợp',
  year: 2026,
  month: 10,
  fromDate: '2026-09-21',
  toDate: '2026-10-20',
  status: 'Draft',
  submittedByName: null,
  submittedAtUtc: null,
  approvedByName: null,
  approvedAtUtc: null,
  returnedByName: null,
  returnedAtUtc: null,
  returnReason: null,
  days: [
    { date: '2026-10-15', kind: 'Weekday' },
    { date: '2026-10-16', kind: 'Weekday' },
    { date: '2026-10-17', kind: 'Weekend' },
  ],
  rows: [
    {
      userId: 'u-dd',
      fullName: 'Điều dưỡng A (giả lập)',
      title: 'Điều dưỡng',
      cells: [
        cell('X'),
        cell('X'),
        cell('P', { source: 'Leave', locked: true }),
        cell('P', { source: 'Leave', locked: true }),
        cell(null),
        cell(null),
      ],
      totals: totals(),
    },
    {
      userId: 'u-cc',
      fullName: 'Người chấm công (giả lập)',
      title: null,
      cells: [cell('X'), cell('X'), cell('X'), cell('X'), cell('T1', { source: 'Manual' }), cell('T1', { source: 'Manual' })],
      totals: totals({ duty24: 2 }),
    },
  ],
  confirmations: [
    { userId: 'u-dd', confirmed: 1, late: 1, missing: 2 },
    { userId: 'u-cc', confirmed: 3, late: 0, missing: 0 },
  ],
  canEdit: true,
  canSubmit: true,
  canApprove: false,
  canReturn: false,
  punchFromDate: null,
  punchSummaries: [],
  ...overrides,
})

const listItem = (overrides: Partial<AttendanceSheetListItem> = {}): AttendanceSheetListItem => ({
  departmentId: 'd-noi',
  departmentName: 'Khoa Nội tổng hợp',
  sheetId: 's-1',
  status: 'Draft',
  memberCount: 2,
  submittedAtUtc: null,
  approvedAtUtc: null,
  returnReason: null,
  ...overrides,
})

const sheetList = (items: AttendanceSheetListItem[]) => ({ year: 2026, month: 10, fromDate: '2026-09-21', toDate: '2026-10-20', items })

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

const popconfirm = async (title: string) => (await screen.findByText(title)).closest('.ant-popover') as HTMLElement

describe('Chấm công', () => {
  afterEach(() => {
    vi.useRealTimers()
    vi.restoreAllMocks()
  })

  it('công của tôi: công từng ngày, xác nhận, đề nghị sửa công, hủy đề nghị', { timeout: 30_000 }, async () => {
    vi.useFakeTimers({ toFake: ['Date'], now: dayjs('2026-10-14T09:00:00').toDate(), shouldAdvanceTime: true })
    const user = userEvent.setup()
    const { calls } = mockApi({
      ...baseRoutes(nurseSession()),
      'GET /api/v1/attendance/me': me(),
      'GET /api/v1/attendance/symbols': symbols,
      'POST /api/v1/attendance/me/confirmations': me({
        days: [meDay('2026-10-12', { confirmedAtUtc: '2026-10-14T02:00:00Z', late: true, deadline: '2026-10-13' })],
      }),
      'POST /api/v1/attendance/me/corrections': correction({ id: 'c-2', date: '2026-10-12', part: 'WholeDay' }),
      'POST /api/v1/attendance/corrections/c-1/cancel': correction({ status: 'Cancelled', canCancel: false }),
    })
    renderApp('/cham-cong/cua-toi')

    expect(await screen.findByRole('heading', { name: 'Công của tôi' })).toBeInTheDocument()
    expect(within(await screen.findByRole('group', { name: 'Ngày công hưởng lương' })).getByText('22,5')).toBeInTheDocument()
    expect(within(screen.getByRole('group', { name: 'Ngày công trực' })).getByText('1,5')).toBeInTheDocument()
    expect(within(screen.getByRole('group', { name: 'Ngày chưa xác nhận' })).getByText('2')).toBeInTheDocument()
    expect(screen.getByText('Khoa đang chấm')).toBeInTheDocument()

    // Ngày nghỉ phép không cần xác nhận, không đề nghị sửa; ngày đã xác nhận muộn; ngày quá hạn chưa xác nhận; ngày hạn là hôm nay
    // chưa quá hạn.
    const leaveRow = screen.getByText('T2, 05/10').closest('tr')!
    expect(within(leaveRow).getByText('Nghỉ phép đã duyệt')).toBeInTheDocument()
    expect(within(leaveRow).queryByRole('button')).not.toBeInTheDocument()
    const friday = screen.getByText('T6, 09/10').closest('tr')!
    expect(within(friday).getByText('Xác nhận muộn')).toBeInTheDocument()
    expect(within(friday).queryByRole('button', { name: /Xác nhận/ })).not.toBeInTheDocument()
    const monday = screen.getByText('T2, 12/10').closest('tr')!
    expect(within(monday).getByText('Quá hạn, chưa xác nhận')).toBeInTheDocument()
    expect(within(monday).getByText('Hạn 13/10/2026')).toBeInTheDocument()
    const tuesday = screen.getByText('T3, 13/10').closest('tr')!
    expect(within(tuesday).getByText('Chưa xác nhận')).toBeInTheDocument()
    expect(within(tuesday).getByText('Hạn 14/10/2026')).toBeInTheDocument()
    expect(within(tuesday).getByRole('button', { name: /Xác nhận/ })).toBeInTheDocument()

    await user.click(within(monday).getByRole('button', { name: /Xác nhận/ }))
    await waitFor(() => expect(lastCall(calls, 'POST', '/api/v1/attendance/me/confirmations')?.body).toEqual({ date: '2026-10-12' }))

    // Đề nghị sửa cả ngày 12/10 thành CT (chỉ ký hiệu đang dùng trong danh sách chọn).
    await user.click(within(screen.getByText('T2, 12/10').closest('tr')!).getByRole('button', { name: /Đề nghị sửa/ }))
    const dialog = await dialogTitled('Đề nghị sửa công')
    expect(within(dialog).getByText('X/X')).toBeInTheDocument()
    await user.click(within(dialog).getByLabelText('Ký hiệu đúng'))
    expect(screen.queryByTitle('Z9 – Ký hiệu cũ (giả lập)')).not.toBeInTheDocument()
    await user.click(await screen.findByTitle('CT – Đi công tác'))
    await user.click(within(dialog).getByRole('button', { name: 'Gửi đề nghị' }))
    expect(await within(dialog).findByText('Nhập lý do đề nghị sửa công.')).toBeInTheDocument()
    await user.type(within(dialog).getByLabelText('Lý do'), 'Đi công tác (giả lập)')
    await user.click(within(dialog).getByRole('button', { name: 'Gửi đề nghị' }))
    await waitFor(() =>
      expect(lastCall(calls, 'POST', '/api/v1/attendance/me/corrections')?.body).toEqual({
        date: '2026-10-12',
        part: 'WholeDay',
        code: 'CT',
        reason: 'Đi công tác (giả lập)',
      }),
    )

    // Hủy đề nghị còn chờ.
    const pendingRow = screen.getByText('Đi công tác Sở Y tế (giả lập)').closest('tr')!
    await user.click(within(pendingRow).getByRole('button', { name: 'Hủy' }))
    await user.click(within(await popconfirm('Hủy đề nghị sửa công này?')).getByRole('button', { name: 'Hủy đề nghị' }))
    await waitFor(() => expect(lastCall(calls, 'POST', '/api/v1/attendance/corrections/c-1/cancel')).toBeDefined())
  })

  it('công của tôi: làm thêm giờ của tôi (giờ theo điểm danh, tổng đã duyệt tách thanh toán, nghỉ bù), hủy đề nghị chờ duyệt', { timeout: 30_000 }, async () => {
    vi.useFakeTimers({ toFake: ['Date'], now: dayjs('2026-10-14T09:00:00').toDate(), shouldAdvanceTime: true })
    const user = userEvent.setup()
    const mine = (overrides: Partial<OvertimeRequest>) =>
      overtimeRequest({ userId: 'u-dd', fullName: 'Điều dưỡng A (giả lập)', title: null, warnings: null, ...overrides })
    let requests = [
      mine({
        id: 'ot-a',
        date: '2026-10-05',
        status: 'Approved',
        decidedByName: 'Trưởng khoa Nội (giả lập)',
        decidedAtUtc: '2026-10-05T01:00:00Z',
        count: { state: 'Counted', from: '2026-10-05T17:00:00', to: '2026-10-05T19:50:00', minutes: overtimeMinutes({ workdayDay: 165 }), final: true },
      }),
      mine({
        id: 'ot-b',
        date: '2026-10-10',
        startTime: '20:00:00',
        endTime: '23:30:00',
        plannedMinutes: 210,
        compensation: 'Rest',
        content: 'Chăm sóc người bệnh nặng (giả lập)',
        status: 'Approved',
        decidedByName: 'Trưởng khoa Nội (giả lập)',
        decidedAtUtc: '2026-10-09T01:00:00Z',
        count: {
          state: 'Counted',
          from: '2026-10-10T20:00:00',
          to: '2026-10-10T23:30:00',
          minutes: overtimeMinutes({ restDayDay: 120, restDayNight: 90 }),
          final: false,
        },
      }),
      mine({
        id: 'ot-c',
        date: '2026-10-07',
        content: 'Họp giao ban mở rộng (giả lập)',
        status: 'Approved',
        decidedByName: 'Trưởng khoa Nội (giả lập)',
        decidedAtUtc: '2026-10-06T01:00:00Z',
        count: { state: 'NoPunch', from: null, to: null, minutes: overtimeMinutes(), final: true },
      }),
      mine({ id: 'ot-d', date: '2026-10-16', content: 'Kiểm kê thuốc tủ trực (giả lập)', canCancel: true }),
      // Lập sau, chưa duyệt: đã có giờ tính theo điểm danh nhưng không cộng vào tổng đã duyệt.
      mine({
        id: 'ot-e',
        date: '2026-10-12',
        isLate: true,
        content: 'Hỗ trợ cấp cứu đột xuất (giả lập)',
        count: { state: 'Counted', from: '2026-10-12T17:00:00', to: '2026-10-12T18:00:00', minutes: overtimeMinutes({ workdayDay: 60 }), final: false },
      }),
    ]
    const { calls } = mockApi({
      ...baseRoutes(nurseSession()),
      'GET /api/v1/attendance/me': me(),
      'GET /api/v1/attendance/symbols': symbols,
      'GET /api/v1/overtime/mine': () => overtimeList(requests, { departmentId: null, departmentName: null, year: 2026, month: 10, from: '2026-09-21', to: '2026-10-20' }),
      'POST /api/v1/overtime/requests/ot-d/cancel': () => {
        requests = requests.map((r) => (r.id === 'ot-d' ? { ...r, status: 'Cancelled' as const, cancelledByName: 'Điều dưỡng A (giả lập)', canCancel: false } : r))
        return requests.find((r) => r.id === 'ot-d')!
      },
    })
    renderApp('/cham-cong/cua-toi')

    const card = (await screen.findByText('Làm thêm giờ của tôi')).closest('.ant-card') as HTMLElement
    expect(await within(card).findByText('Kiểm kê thuốc tủ trực (giả lập)')).toBeInTheDocument()
    expect(lastCall(calls, 'GET', '/api/v1/overtime/mine')?.search).toBe('?year=2026&month=10')
    // Tổng đã duyệt: 2,75 giờ thanh toán (đề nghị không điểm danh là 0 giờ, đề nghị chờ duyệt không cộng), 3,5 giờ nghỉ bù.
    expect(
      within(card).getByText(
        (_, element) =>
          element?.tagName === 'DIV' &&
          element.textContent === 'Đã duyệt: 2,75 giờ thanh toán, 3,5 giờ nghỉ bù (giờ được tính theo điểm danh, làm tròn xuống 15 phút)',
      ),
    ).toBeInTheDocument()
    expect(within(card).queryByText('Người làm thêm')).not.toBeInTheDocument()
    expect(within(card).queryByRole('button', { name: 'Duyệt' })).not.toBeInTheDocument()

    const weekend = within(card).getByText('Chăm sóc người bệnh nặng (giả lập)').closest('tr')!
    expect(within(weekend).getByText('T7 10/10/2026')).toBeInTheDocument()
    expect(within(weekend).getByText('Khoa Nội tổng hợp')).toBeInTheDocument()
    expect(within(weekend).getByText('3,5 giờ')).toBeInTheDocument()
    expect(within(weekend).getByText('Tạm tính')).toBeInTheDocument()
    expect(within(weekend).getByText('Ngày nghỉ hằng tuần ban ngày 2 giờ')).toBeInTheDocument()
    expect(within(weekend).getByText('Ngày nghỉ hằng tuần ban đêm 1,5 giờ')).toBeInTheDocument()
    const noPunch = within(card).getByText('Họp giao ban mở rộng (giả lập)').closest('tr')!
    expect(within(noPunch).getByText('0 giờ')).toBeInTheDocument()
    expect(within(noPunch).getByText('Không có lần điểm danh nào trong ngày')).toBeInTheDocument()

    // Đề nghị chờ duyệt hủy được khi bảng chấm công của kỳ còn ở khoa.
    const waiting = within(card).getByText('Kiểm kê thuốc tủ trực (giả lập)').closest('tr')!
    expect(within(waiting).getByText('Chờ duyệt')).toBeInTheDocument()
    await user.click(within(waiting).getByRole('button', { name: 'Hủy' }))
    const confirm = await popconfirm('Hủy đề nghị làm thêm giờ này?')
    expect(within(confirm).queryByText(/hủy thì giờ làm thêm không còn được tính/)).not.toBeInTheDocument()
    await user.click(within(confirm).getByRole('button', { name: 'Hủy đề nghị' }))
    expect(await screen.findByText('Đã hủy đề nghị làm thêm giờ.')).toBeInTheDocument()
    expect(lastCall(calls, 'POST', '/api/v1/overtime/requests/ot-d/cancel')).toBeDefined()
    await waitFor(() => expect(within(within(card).getByText('Kiểm kê thuốc tủ trực (giả lập)').closest('tr')!).getByText('Đã hủy')).toBeInTheDocument())
  })

  it('bảng chấm công của khoa: chọn ô (Shift chọn vùng, bỏ qua ô nghỉ phép), ghi ký hiệu, đổi thứ tự, bỏ nhân viên', { timeout: 30_000 }, async () => {
    const user = userEvent.setup()
    // Người chấm công hai khoa: mặc định mở khoa chính (Khoa Nội), dù danh sách xếp Khoa Khám bệnh trước.
    const twoDepartments = keeperSession()
    twoDepartments.user.departments = [
      { id: 'd-noi', name: 'Khoa Nội tổng hợp' },
      { id: 'd-kkb', name: 'Khoa Khám bệnh' },
    ]
    const { calls } = mockApi({
      ...baseRoutes(twoDepartments),
      'GET /api/v1/attendance/settings': { periodStartDay: 21 },
      'GET /api/v1/attendance/sheets': sheetList([listItem({ departmentId: 'd-kkb', departmentName: 'Khoa Khám bệnh', sheetId: 's-9' }), listItem()]),
      'GET /api/v1/attendance/sheets/d-noi/2026/10': sheet(),
      'GET /api/v1/attendance/symbols': symbols,
      'GET /api/v1/attendance/corrections': [],
      'PUT /api/v1/attendance/sheets/s-1/marks': sheet(),
      'PUT /api/v1/attendance/sheets/s-1/members/order': sheet(),
      'DELETE /api/v1/attendance/sheets/s-1/members/u-dd': sheet(),
    })
    renderApp('/cham-cong/bang?thang=2026-10')

    expect(await screen.findByRole('heading', { name: 'Bảng chấm công' })).toBeInTheDocument()
    const grid = await screen.findByRole('table', { name: 'Bảng chấm công Khoa Nội tổng hợp' })
    // Ô ngày nghỉ phép khóa (không phải nút), ô người chấm công đã ghi in đậm; cột xác nhận công.
    expect(within(grid).queryByRole('button', { name: 'Điều dưỡng A (giả lập), 16/10 sáng' })).not.toBeInTheDocument()
    expect(within(grid).getByLabelText('Điều dưỡng A (giả lập), 16/10 sáng')).toHaveTextContent('P')
    expect(within(grid).getByRole('button', { name: 'Người chấm công (giả lập), 17/10 sáng' }).closest('td')).toHaveClass('attendance-manual')
    expect(within(grid).getByText(/chưa 2/)).toBeInTheDocument()

    // Bấm ô thứ Năm sáng của điều dưỡng rồi giữ Shift bấm ô thứ Sáu chiều của người chấm công: chọn cả vùng hai người × hai ngày, bỏ qua
    // hai ô nghỉ phép (khóa) của điều dưỡng: 6 ô.
    await user.click(within(grid).getByRole('button', { name: 'Điều dưỡng A (giả lập), 15/10 sáng' }))
    await user.keyboard('{Shift>}')
    await user.click(within(grid).getByRole('button', { name: 'Người chấm công (giả lập), 16/10 chiều' }))
    await user.keyboard('{/Shift}')
    expect(screen.getByText('Đã chọn 6 ô.')).toBeInTheDocument()
    expect(within(grid).getByRole('button', { name: 'Điều dưỡng A (giả lập), 15/10 chiều' })).toHaveAttribute('aria-pressed', 'true')

    await user.click(screen.getByLabelText('Ký hiệu ghi vào ô đã chọn'))
    await user.click(await screen.findByTitle('CT – Đi công tác'))
    await user.click(screen.getByRole('button', { name: 'Ghi ký hiệu' }))
    await waitFor(() => expect(lastCall(calls, 'PUT', '/api/v1/attendance/sheets/s-1/marks')).toBeDefined())
    const cells = (lastCall(calls, 'PUT', '/api/v1/attendance/sheets/s-1/marks')!.body as { cells: unknown[] }).cells
    expect(cells).toHaveLength(6)
    expect(cells).toContainEqual({ userId: 'u-dd', date: '2026-10-15', half: 'Afternoon', code: 'CT', clear: false })
    expect(cells).toContainEqual({ userId: 'u-cc', date: '2026-10-16', half: 'Morning', code: 'CT', clear: false })
    expect(cells).not.toContainEqual(expect.objectContaining({ userId: 'u-dd', date: '2026-10-16' }))
    await waitFor(() => expect(screen.getByText('Đã chọn 0 ô.')).toBeInTheDocument())

    // Về mặc định: bỏ ô đã ghi.
    await user.click(within(grid).getByRole('button', { name: 'Người chấm công (giả lập), 17/10 sáng' }))
    await user.click(screen.getByRole('button', { name: 'Về mặc định' }))
    await waitFor(() =>
      expect(lastCall(calls, 'PUT', '/api/v1/attendance/sheets/s-1/marks')?.body).toEqual({
        cells: [{ userId: 'u-cc', date: '2026-10-17', half: 'Morning', code: null, clear: true }],
      }),
    )

    await user.click(within(grid).getByRole('button', { name: 'Đưa Người chấm công (giả lập) lên' }))
    await waitFor(() => expect(lastCall(calls, 'PUT', '/api/v1/attendance/sheets/s-1/members/order')?.body).toEqual({ userIds: ['u-cc', 'u-dd'] }))
    await user.click(within(grid).getByRole('button', { name: 'Bỏ Điều dưỡng A (giả lập) khỏi bảng' }))
    await user.click(within(await popconfirm('Bỏ Điều dưỡng A (giả lập) khỏi bảng chấm công?')).getByRole('button', { name: 'Bỏ khỏi bảng' }))
    await waitFor(() => expect(lastCall(calls, 'DELETE', '/api/v1/attendance/sheets/s-1/members/u-dd')).toBeDefined())
  })

  it('bảng chấm công: duyệt đề nghị sửa công, gửi Phòng TCCB, xuất Excel; khoa chưa có bảng thì tạo bảng', { timeout: 30_000 }, async () => {
    const user = userEvent.setup()
    const saved = captureDownloads()
    let created = false
    const { calls } = mockApi({
      ...baseRoutes(keeperSession()),
      'GET /api/v1/attendance/sheets': sheetList([listItem({ sheetId: null, status: null })]),
      'GET /api/v1/attendance/sheets/d-noi/2026/10': () =>
        created ? json(sheet()) : problem(404, 'Khoa/phòng chưa tạo bảng chấm công tháng này.'),
      'POST /api/v1/attendance/sheets': () => {
        created = true
        return json(sheet())
      },
      'GET /api/v1/attendance/symbols': symbols,
      'GET /api/v1/attendance/corrections': [
        correction({ canDecide: true, canCancel: false }),
        correction({ id: 'c-2', date: '2026-10-13', part: 'Afternoon', requestedCode: 'H', reason: 'Đi học (giả lập)', canDecide: true, canCancel: false }),
        // Quyết định 88: đề nghị của chính người chấm công không có nút duyệt, ghi rõ ai duyệt.
        correction({ id: 'c-3', userId: 'u-cc', requestedByName: 'Người chấm công (giả lập)', reason: 'Họp ở Sở (giả lập)', canDecide: false }),
        correction({ id: 'c-4', userId: 'u-ks', requestedByName: 'Kỹ thuật viên (giả lập)', reason: 'Xe hỏng (giả lập)', canDecide: false }),
      ],
      'POST /api/v1/attendance/corrections/c-1/approve': correction({ status: 'Approved', canDecide: false }),
      'POST /api/v1/attendance/corrections/c-2/reject': correction({ id: 'c-2', status: 'Rejected', canDecide: false }),
      'POST /api/v1/attendance/sheets/s-1/submit': sheet({ status: 'Submitted', canEdit: false, canSubmit: false }),
      'GET /api/v1/attendance/sheets/d-noi/2026/10/export': excel('bang-cham-cong-2026-10-noi.xlsx'),
    })
    renderApp('/cham-cong/bang?thang=2026-10')

    expect(await screen.findByText('Khoa/phòng chưa tạo bảng chấm công tháng 10/2026.')).toBeInTheDocument()
    await user.click(screen.getByRole('button', { name: /Tạo bảng chấm công/ }))
    await waitFor(() => expect(lastCall(calls, 'POST', '/api/v1/attendance/sheets')?.body).toEqual({ departmentId: 'd-noi', year: 2026, month: 10 }))
    expect(await screen.findByRole('table', { name: 'Bảng chấm công Khoa Nội tổng hợp' })).toBeInTheDocument()

    // Đề nghị sửa công của khoa chờ duyệt: duyệt (ghi chú không bắt buộc).
    const pending = (await screen.findByText('Đi công tác Sở Y tế (giả lập)')).closest('tr')!
    const own = screen.getByText('Họp ở Sở (giả lập)').closest('tr')!
    expect(within(own).queryByRole('button')).not.toBeInTheDocument()
    expect(within(own).getByText('Của bạn: người chấm công khác, Trưởng khoa hoặc Phòng TCCB duyệt.')).toBeInTheDocument()
    expect(within(pending).queryByText(/^Của bạn:/)).not.toBeInTheDocument()
    expect(within(screen.getByText('Xe hỏng (giả lập)').closest('tr')!).queryByText(/^Của bạn:/)).not.toBeInTheDocument()
    await user.click(within(pending).getByRole('button', { name: 'Duyệt' }))
    const decision = await dialogTitled('Duyệt đề nghị sửa công')
    await user.click(within(decision).getByRole('button', { name: 'Duyệt' }))
    await waitFor(() => expect(lastCall(calls, 'POST', '/api/v1/attendance/corrections/c-1/approve')?.body).toEqual({ note: null }))

    // Không duyệt phải ghi lý do.
    await user.click(within(screen.getByText('Đi học (giả lập)').closest('tr')!).getByRole('button', { name: 'Không duyệt' }))
    const rejection = await dialogTitled('Không duyệt đề nghị sửa công')
    await user.click(within(rejection).getByRole('button', { name: 'Không duyệt' }))
    expect(await within(rejection).findByText('Nhập lý do không duyệt.')).toBeInTheDocument()
    expect(lastCall(calls, 'POST', '/api/v1/attendance/corrections/c-2/reject')).toBeUndefined()
    await user.type(within(rejection).getByLabelText('Lý do không duyệt'), 'Chưa có quyết định cử đi học (giả lập)')
    await user.click(within(rejection).getByRole('button', { name: 'Không duyệt' }))
    await waitFor(() =>
      expect(lastCall(calls, 'POST', '/api/v1/attendance/corrections/c-2/reject')?.body).toEqual({ note: 'Chưa có quyết định cử đi học (giả lập)' }),
    )

    await user.click(screen.getByRole('button', { name: /Gửi Phòng TCCB/ }))
    await user.click(within(await popconfirm('Gửi bảng chấm công cho Phòng TCCB?')).getByRole('button', { name: 'Gửi' }))
    await waitFor(() => expect(lastCall(calls, 'POST', '/api/v1/attendance/sheets/s-1/submit')).toBeDefined())

    await user.click(screen.getByRole('button', { name: /Xuất Excel/ }))
    await waitFor(() => expect(saved).toEqual(['bang-cham-cong-2026-10-noi.xlsx']))
  })

  it('Phòng TCCB: bảng đã gửi chỉ xem, duyệt hoặc trả lại khoa kèm lý do', { timeout: 30_000 }, async () => {
    const user = userEvent.setup()
    const submitted = sheet({
      status: 'Submitted',
      submittedByName: 'Người chấm công (giả lập)',
      submittedAtUtc: '2026-10-20T03:00:00Z',
      canEdit: false,
      canSubmit: false,
      canApprove: true,
      canReturn: true,
    })
    const { calls } = mockApi({
      ...baseRoutes(hrSession()),
      'GET /api/v1/attendance/sheets': sheetList([listItem({ status: 'Submitted' })]),
      'GET /api/v1/attendance/sheets/d-noi/2026/10': submitted,
      'GET /api/v1/attendance/symbols': symbols,
      'GET /api/v1/attendance/corrections': [],
      'POST /api/v1/attendance/sheets/s-1/approve': sheet({ status: 'Approved', canEdit: false, canSubmit: false, canReturn: true }),
      'POST /api/v1/attendance/sheets/s-1/return': () => problem(400, 'Dữ liệu không hợp lệ.', { errors: { reason: ['Nhập lý do trả lại.'] } }),
    })
    renderApp('/cham-cong/bang?thang=2026-10&khoa=d-noi')

    const grid = await screen.findByRole('table', { name: 'Bảng chấm công Khoa Nội tổng hợp' })
    expect(within(grid).queryAllByRole('button')).toHaveLength(0)
    expect(screen.queryByLabelText('Ký hiệu ghi vào ô đã chọn')).not.toBeInTheDocument()
    expect(screen.getByText('Đã gửi Phòng TCCB')).toBeInTheDocument()

    await user.click(screen.getByRole('button', { name: /Duyệt/ }))
    await user.click(within(await popconfirm('Duyệt bảng chấm công này?')).getByRole('button', { name: 'Duyệt' }))
    await waitFor(() => expect(lastCall(calls, 'POST', '/api/v1/attendance/sheets/s-1/approve')).toBeDefined())

    await user.click(screen.getByRole('button', { name: 'Trả lại khoa' }))
    const dialog = await dialogTitled('Lý do trả lại')
    await user.type(within(dialog).getByLabelText('Lý do trả lại'), 'Thiếu công trực (giả lập)')
    await user.click(within(dialog).getByRole('button', { name: 'Trả lại khoa' }))
    await waitFor(() => expect(lastCall(calls, 'POST', '/api/v1/attendance/sheets/s-1/return')?.body).toEqual({ reason: 'Thiếu công trực (giả lập)' }))
    expect(await within(dialog).findByText('Nhập lý do trả lại.')).toBeInTheDocument()
  })

  it('tổng hợp chấm công: đếm theo trạng thái, mở bảng của khoa, xuất Excel toàn viện', { timeout: 30_000 }, async () => {
    const user = userEvent.setup()
    const saved = captureDownloads()
    mockApi({
      ...baseRoutes(hrSession()),
      'GET /api/v1/attendance/sheets': sheetList([
        listItem({ departmentId: 'd-kkb', departmentName: 'Khoa Khám bệnh', sheetId: null, status: null, memberCount: 0 }),
        listItem({ status: 'Draft', returnReason: 'Thiếu công trực (giả lập)' }),
        listItem({ departmentId: 'd-ngoai', departmentName: 'Khoa Ngoại', sheetId: 's-2', status: 'Submitted', submittedAtUtc: '2026-10-20T03:00:00Z' }),
      ]),
      'GET /api/v1/attendance/sheets/export': excel('bang-cham-cong-2026-10.xlsx'),
    })
    renderApp('/cham-cong/tong-hop?thang=2026-10')

    expect(await screen.findByRole('heading', { name: 'Tổng hợp chấm công' })).toBeInTheDocument()
    expect(within(await screen.findByRole('group', { name: 'Chưa tạo bảng' })).getByText('1')).toBeInTheDocument()
    expect(within(screen.getByRole('group', { name: 'Chờ duyệt' })).getByText('1')).toBeInTheDocument()
    expect(within(screen.getByRole('group', { name: 'Đã duyệt' })).getByText('0')).toBeInTheDocument()
    expect(screen.getByText('Đã trả lại: Thiếu công trực (giả lập)')).toBeInTheDocument()
    expect(screen.getByRole('link', { name: 'Khoa Ngoại' })).toHaveAttribute('href', '/cham-cong/bang?khoa=d-ngoai&thang=2026-10')

    await user.click(screen.getByRole('button', { name: /Xuất Excel toàn viện/ }))
    await waitFor(() => expect(saved).toEqual(['bang-cham-cong-2026-10.xlsx']))
  })

  it('danh mục chấm công: thêm ký hiệu, thêm và xóa ngày lễ, đổi kỳ chấm công', { timeout: 30_000 }, async () => {
    const user = userEvent.setup()
    const year = dayjs().year()
    const maternity = symbol('TS', 'Nghỉ thai sản (giả lập)', 'SocialInsurance', { sortOrder: 60, fullPeriodBonusRate: 0.5 })
    const { calls } = mockApi({
      ...baseRoutes(hrSession()),
      'GET /api/v1/attendance/symbols': [...symbols, maternity],
      'POST /api/v1/attendance/symbols': symbol('TQ', 'Trực thay (giả lập)', 'DutyShift'),
      'PUT /api/v1/attendance/symbols/sym-TS': (call) =>
        (call.body as { fullPeriodBonusRate: number | null }).fullPeriodBonusRate === 1
          ? problem(400, 'Dữ liệu không hợp lệ.', { errors: { fullPeriodBonusRate: ['Mức hưởng khi nghỉ cả kỳ (giả lập lỗi).'] } })
          : maternity,
      'GET /api/v1/attendance/holidays': [{ id: 'h-1', date: `${year}-09-02`, name: 'Quốc khánh' }],
      'POST /api/v1/attendance/holidays': { id: 'h-2', date: `${year}-01-01`, name: 'Tết Dương lịch' },
      'DELETE /api/v1/attendance/holidays/h-1': () => noContent(),
      'GET /api/v1/attendance/settings': { periodStartDay: 21 },
      'PUT /api/v1/attendance/settings': { periodStartDay: 1 },
    })
    renderApp('/cham-cong/danh-muc')

    expect(await screen.findByRole('heading', { name: 'Danh mục chấm công' })).toBeInTheDocument()
    const ct = (await screen.findByText('Đi công tác')).closest('tr')!
    expect(within(ct).getByText('Hội nghị, công tác, ngày lễ, học có tham gia công tác')).toBeInTheDocument()
    expect(within(screen.getByText('Ký hiệu cũ (giả lập)').closest('tr')!).getByText('Ngưng dùng')).toBeInTheDocument()

    await user.click(screen.getByRole('button', { name: /Thêm ký hiệu/ }))
    const dialog = await dialogTitled('Thêm ký hiệu')
    await user.type(within(dialog).getByLabelText('Ký hiệu'), 'TQ')
    await user.type(within(dialog).getByLabelText('Nội dung'), 'Trực thay (giả lập)')
    await choose(user, dialog, 'Tính vào cột tổng', 'Trực ca 1, 2 và trực hành chánh')
    await user.click(within(dialog).getByRole('button', { name: 'Lưu' }))
    await waitFor(() =>
      expect(lastCall(calls, 'POST', '/api/v1/attendance/symbols')?.body).toEqual({
        code: 'TQ',
        name: 'Trực thay (giả lập)',
        category: 'DutyShift',
        hazard: false,
        family: null,
        dayKind: 'Any',
        sortOrder: 1000,
        isActive: true,
        fullPeriodBonusRate: null,
      }),
    )

    // Quyết định 81e: mức hưởng thu nhập tăng thêm khi nghỉ cả kỳ chỉ đặt được cho ký hiệu không tính thu nhập tăng thêm.
    await waitFor(() => expect(screen.queryByRole('dialog')).not.toBeInTheDocument())
    expect(within(screen.getByText('Nghỉ thai sản (giả lập)').closest('tr')!).getByText('50%')).toBeInTheDocument()
    await user.click(screen.getByRole('button', { name: 'Sửa ký hiệu X' }))
    const working = await dialogTitled('Sửa ký hiệu X')
    expect(within(working).queryByLabelText('Mức hưởng thu nhập tăng thêm khi nghỉ cả kỳ (%)')).not.toBeInTheDocument()
    await user.click(within(working).getAllByRole('button', { name: 'Đóng' }).at(-1)!)
    await waitFor(() => expect(screen.queryByRole('dialog')).not.toBeInTheDocument())
    await user.click(screen.getByRole('button', { name: 'Sửa ký hiệu TS' }))
    const leave = await dialogTitled('Sửa ký hiệu TS')
    const rate = within(leave).getByLabelText('Mức hưởng thu nhập tăng thêm khi nghỉ cả kỳ (%)')
    expect(rate).toHaveValue('50')
    await user.clear(rate)
    await user.type(rate, '100')
    await user.click(within(leave).getByRole('button', { name: 'Lưu' }))
    expect(await within(leave).findByText('Mức hưởng khi nghỉ cả kỳ (giả lập lỗi).')).toBeInTheDocument()
    await user.clear(rate)
    await user.type(rate, '70')
    await user.click(within(leave).getByRole('button', { name: 'Lưu' }))
    await waitFor(() =>
      expect(lastCall(calls, 'PUT', '/api/v1/attendance/symbols/sym-TS')?.body).toEqual({
        code: null,
        name: 'Nghỉ thai sản (giả lập)',
        category: 'SocialInsurance',
        hazard: false,
        family: null,
        dayKind: 'Any',
        sortOrder: 60,
        isActive: true,
        fullPeriodBonusRate: 0.7,
      }),
    )
    await waitFor(() => expect(screen.queryByRole('dialog')).not.toBeInTheDocument())

    await user.click(screen.getByRole('tab', { name: 'Ngày lễ' }))
    expect(await screen.findByText('Quốc khánh')).toBeInTheDocument()
    await user.click(screen.getByRole('button', { name: `Xóa ngày lễ 02/09/${year}` }))
    await user.click(within(await popconfirm(`Xóa ngày lễ 02/09/${year}?`)).getByRole('button', { name: 'Xóa' }))
    await waitFor(() => expect(lastCall(calls, 'DELETE', '/api/v1/attendance/holidays/h-1')).toBeDefined())
    await user.click(screen.getByRole('button', { name: /Thêm ngày lễ/ }))
    const holiday = await dialogTitled('Thêm ngày lễ')
    await user.type(within(holiday).getByLabelText('Ngày'), `01/01/${year}{Enter}`)
    await user.type(within(holiday).getByLabelText('Tên ngày lễ'), 'Tết Dương lịch')
    await user.click(within(holiday).getByRole('button', { name: 'Thêm' }))
    await waitFor(() => expect(lastCall(calls, 'POST', '/api/v1/attendance/holidays')?.body).toEqual({ date: `${year}-01-01`, name: 'Tết Dương lịch' }))

    await user.click(screen.getByRole('tab', { name: 'Kỳ chấm công' }))
    const day = await screen.findByLabelText('Ngày bắt đầu kỳ')
    await waitFor(() => expect(day).toHaveValue('21'))
    await user.clear(day)
    await user.type(day, '1')
    await user.click(screen.getByRole('button', { name: 'Lưu' }))
    await waitFor(() => expect(lastCall(calls, 'PUT', '/api/v1/attendance/settings')?.body).toEqual({ periodStartDay: 1 }))
  })

  it('công của tôi theo điểm danh: giờ vào – ra, thiếu giờ ra, giải trình đi trễ', { timeout: 30_000 }, async () => {
    vi.useFakeTimers({ toFake: ['Date'], now: dayjs('2026-10-15T09:00:00').toDate(), shouldAdvanceTime: true })
    const user = userEvent.setup()
    const punch = (overrides: Partial<AttendancePunchDay>): AttendancePunchDay => ({
      date: '2026-10-12',
      status: 'Complete',
      in: '07:28:00',
      out: '17:02:00',
      morningPresent: true,
      afternoonPresent: true,
      lateMinutes: 0,
      earlyMinutes: 0,
      lateBeyondGrace: false,
      earlyBeyondGrace: false,
      lateExplanation: null,
      earlyExplanation: null,
      ...overrides,
    })
    const { calls } = mockApi({
      ...baseRoutes(nurseSession()),
      'GET /api/v1/attendance/me': me({
        punchFromDate: '2026-10-12',
        days: [
          meDay('2026-10-11', { kind: 'Weekend', morning: null, afternoon: null, punch: punch({ date: '2026-10-11', status: 'NotRequired', in: null, out: null }) }),
          meDay('2026-10-12', { punch: punch({}) }),
          meDay('2026-10-13', { punch: punch({ date: '2026-10-13', in: '07:50:00', lateMinutes: 20, lateBeyondGrace: true }) }),
          meDay('2026-10-14', { morning: null, afternoon: null, punch: punch({ date: '2026-10-14', status: 'MissingOut', out: null }), punchMissing: true }),
          // Không điểm danh nhưng người chấm công đã ghi nghỉ bù: không báo thiếu.
          meDay('2026-10-15', { morning: 'B', afternoon: 'B', punch: punch({ date: '2026-10-15', status: 'NoPunch', in: null, out: null }) }),
        ],
      }),
      'GET /api/v1/attendance/symbols': symbols,
      'POST /api/v1/attendance/me/explanations': {},
    })
    renderApp('/cham-cong/cua-toi')

    expect(await screen.findByRole('columnheader', { name: 'Vào – ra' })).toBeInTheDocument()
    expect(screen.getByText(/Tính công theo điểm danh từ/)).toHaveTextContent('Tính công theo điểm danh từ 12/10/2026')
    expect(within(screen.getByText('T2, 12/10').closest('tr')!).getByText('07:28 – 17:02')).toBeInTheDocument()
    expect(within(screen.getByText('T2, 12/10').closest('tr')!).getByText('Đủ giờ vào, ra')).toBeInTheDocument()
    expect(within(screen.getByText('CN, 11/10').closest('tr')!).queryByText('Không cần điểm danh')).not.toBeInTheDocument()
    const missing = screen.getByText('T4, 14/10').closest('tr')!
    expect(within(missing).getByText('Thiếu giờ ra')).toBeInTheDocument()
    expect(within(missing).queryByRole('button', { name: /Giải trình/ })).not.toBeInTheDocument()
    expect(within(screen.getByText('T5, 15/10').closest('tr')!).queryByText('Không điểm danh')).not.toBeInTheDocument()
    const late = screen.getByText('T3, 13/10').closest('tr')!
    expect(within(late).getByText('Trễ 20 phút')).toBeInTheDocument()
    await user.click(within(late).getByRole('button', { name: 'Giải trình trễ' }))
    const dialog = await dialogTitled('Giải trình đi trễ')
    await user.type(within(dialog).getByLabelText('Lý do'), 'Kẹt xe (giả lập)')
    await user.click(within(dialog).getByRole('button', { name: 'Gửi giải trình' }))
    await waitFor(() =>
      expect(lastCall(calls, 'POST', '/api/v1/attendance/me/explanations')?.body).toEqual({
        date: '2026-10-13',
        kind: 'Late',
        reason: 'Kẹt xe (giả lập)',
      }),
    )
  })

  it('bảng chấm công theo điểm danh: ô theo điểm danh gạch chân, cột Điểm danh đếm trễ, sớm chưa chấp nhận và ngày thiếu', { timeout: 30_000 }, async () => {
    const byPunch = sheet({
      punchFromDate: '2026-10-12',
      punchSummaries: [
        { userId: 'u-dd', lateDays: 1, earlyDays: 1, unaccepted: 1, incomplete: 2 },
        { userId: 'u-cc', lateDays: 0, earlyDays: 0, unaccepted: 0, incomplete: 0 },
      ],
    })
    byPunch.rows[0].cells[0] = cell('X', { source: 'Punch' })
    byPunch.rows[0].cells[1] = cell(null, { source: 'Punch' })
    mockApi({
      ...baseRoutes(keeperSession()),
      'GET /api/v1/attendance/settings': { periodStartDay: 21 },
      'GET /api/v1/attendance/sheets': sheetList([listItem()]),
      'GET /api/v1/attendance/sheets/d-noi/2026/10': byPunch,
      'GET /api/v1/attendance/symbols': symbols,
      'GET /api/v1/attendance/corrections': [],
    })
    renderApp('/cham-cong/bang?thang=2026-10')

    const grid = await screen.findByRole('table', { name: 'Bảng chấm công Khoa Nội tổng hợp' })
    expect(within(grid).getByText('Điểm danh')).toBeInTheDocument()
    const present = within(grid).getByRole('button', { name: 'Điều dưỡng A (giả lập), 15/10 sáng' })
    expect(present.closest('td')).toHaveClass('attendance-punch')
    expect(present).toHaveAttribute('title', 'Đi làm hành chính ngày thường (theo điểm danh)')
    expect(within(grid).getByRole('button', { name: 'Điều dưỡng A (giả lập), 15/10 chiều' })).toHaveAttribute(
      'title',
      'Không có điểm danh đủ vào, ra (theo điểm danh)',
    )
    expect(within(grid).getByRole('button', { name: 'Người chấm công (giả lập), 15/10 sáng' }).closest('td')).not.toHaveClass('attendance-punch')
    const nurseRow = within(grid).getByText('Điều dưỡng A (giả lập)').closest('tr')!
    expect(within(nurseRow).getByText('1 trễ/sớm')).toBeInTheDocument()
    expect(within(nurseRow).getByText('thiếu 2')).toBeInTheDocument()
    expect(within(within(grid).getByText('Người chấm công (giả lập)').closest('tr')!).getByText('Đủ')).toBeInTheDocument()
  })
})
