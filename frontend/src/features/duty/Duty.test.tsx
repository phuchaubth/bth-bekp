import { act, screen, waitFor, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { afterEach, describe, expect, it, vi } from 'vitest'
import type { AttendanceCategory, AttendanceDay, AttendanceSymbol } from '../../api/attendance'
import type {
  DutyConflict,
  DutyCounts,
  DutyEntryInput,
  DutyHospital,
  DutyMyMonth,
  DutyRoster,
  DutyRosterList,
  DutyRosterListItem,
  DutyRosterRow,
  DutyStaff,
  DutySwap,
} from '../../api/duty'
import { Permissions } from '../../auth/permissions'
import { dialogTitled, lastCall } from '../../test/equipmentFixtures'
import { baseRoutes, session } from '../../test/fixtures'
import { mockApi, noContent, problem, type ApiCall } from '../../test/mockApi'
import { renderApp } from '../../test/renderApp'

// Dữ liệu giả lập cho test (không phải dữ liệu thật).
const XLSX = 'application/vnd.openxmlformats-officedocument.spreadsheetml.sheet'

const plannerSession = (overrides: Parameters<typeof session>[0] = {}) =>
  session({
    id: 'u-a',
    userName: 'bacsi.a',
    fullName: 'Bác sĩ A (giả lập)',
    roles: [{ id: 'r-head', code: 'HEAD_OF_DEPARTMENT', name: 'Trưởng khoa' }],
    permissions: [Permissions.AttendanceSelf, Permissions.DutyPlan],
    ...overrides,
  })

const staffSession = () =>
  session({
    id: 'u-a',
    userName: 'bacsi.a',
    fullName: 'Bác sĩ A (giả lập)',
    roles: [{ id: 'r-doctor', code: 'DOCTOR', name: 'Bác sĩ' }],
    permissions: [Permissions.AttendanceSelf],
  })

const officeSession = () =>
  session({
    id: 'u-khth',
    userName: 'khth.lichtruc',
    fullName: 'Phòng KHTH (giả lập)',
    title: null,
    departmentId: null,
    departmentName: null,
    roles: [{ id: 'r-duty-office', code: 'DUTY_OFFICE', name: 'Phòng KHTH (lịch trực)' }],
    permissions: [Permissions.AttendanceSelf, Permissions.DutyApprove],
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
  symbol('N', 'Trực 24g/24g ngày thường (giả lập)', 'Duty24', { family: 'N', dayKind: 'Weekday', sortOrder: 20 }),
  symbol('N1', 'Trực 24g/24g thứ Bảy, Chủ nhật (giả lập)', 'Duty24', { family: 'N', dayKind: 'Weekend', sortOrder: 21 }),
  symbol('Đ', 'Trực ca (giả lập)', 'DutyShift', { sortOrder: 30 }),
  symbol('B1', 'Nghỉ bù sau trực (giả lập)', 'CompensatoryRest', { sortOrder: 40 }),
  symbol('T16', 'Trực 16 giờ (ngưng dùng, giả lập)', 'DutyShift', { sortOrder: 50, isActive: false }),
]

/** Bốn ngày của tháng 11/2026: thứ Sáu 06/11, thứ Bảy 07/11, Chủ nhật 08/11, thứ Hai 09/11. */
const days: AttendanceDay[] = [
  { date: '2026-11-06', kind: 'Weekday' },
  { date: '2026-11-07', kind: 'Weekend' },
  { date: '2026-11-08', kind: 'Weekend' },
  { date: '2026-11-09', kind: 'Weekday' },
]

const people = [
  { userId: 'u-a', fullName: 'Bác sĩ A (giả lập)', title: 'Bác sĩ', departmentName: 'Khoa Nội tổng hợp' },
  { userId: 'u-b', fullName: 'Bác sĩ B (giả lập)', title: 'Bác sĩ', departmentName: 'Khoa Nội tổng hợp' },
  // Người khoa khác trực cùng khoa: dòng ghi thêm khoa của người đó.
  { userId: 'u-c', fullName: 'Điều dưỡng C (giả lập)', title: 'Điều dưỡng', departmentName: 'Khoa Ngoại tổng hợp' },
]

const blank = (): (string | null)[] => [null, null, null, null]

/** Dòng của lịch theo thứ tự người A, B, C. */
const rows = (codes: (string | null)[][]): DutyRosterRow[] => codes.map((c, i) => ({ ...people[i], codes: c }))

const roster = (overrides: Partial<DutyRoster> = {}): DutyRoster => ({
  id: 'r-1',
  kind: 'Department',
  departmentId: 'd-noi',
  name: 'Khoa Nội tổng hợp',
  year: 2026,
  month: 11,
  fromDate: '2026-11-01',
  toDate: '2026-11-30',
  status: 'Draft',
  submittedByName: null,
  submittedAtUtc: null,
  approvedByName: null,
  approvedAtUtc: null,
  returnedByName: null,
  returnedAtUtc: null,
  returnReason: null,
  days,
  rows: rows([blank(), blank(), blank()]),
  conflicts: [],
  canEdit: true,
  canSubmit: true,
  canApprove: false,
  canReturn: false,
  canDelete: true,
  canRename: false,
  canRequestSwap: false,
  ...overrides,
})

/** Lịch trực toàn viện do Phòng KHTH lập (lập xong duyệt luôn, không qua gửi). */
const hospitalRoster = (overrides: Partial<DutyRoster> = {}): DutyRoster =>
  roster({
    id: 'r-h1',
    kind: 'Hospital',
    departmentId: null,
    name: 'Trực lãnh đạo (giả lập)',
    rows: [
      { userId: 'u-gd', fullName: 'Lãnh đạo G (giả lập)', title: 'Phó Giám đốc', departmentName: 'Ban Giám đốc', codes: ['N', null, null, 'N'] },
      { userId: 'u-h', fullName: 'Lãnh đạo H (giả lập)', title: 'Trưởng phòng', departmentName: 'Phòng Kế hoạch tổng hợp', codes: [null, 'N1', 'N1', null] },
    ],
    canSubmit: false,
    canApprove: true,
    canRename: true,
    ...overrides,
  })

const listItem = (overrides: Partial<DutyRosterListItem> = {}): DutyRosterListItem => ({
  rosterId: 'r-1',
  kind: 'Department',
  departmentId: 'd-noi',
  name: 'Khoa Nội tổng hợp',
  status: 'Draft',
  memberCount: 3,
  entryCount: 0,
  submittedAtUtc: null,
  approvedAtUtc: null,
  returnReason: null,
  canCreate: false,
  ...overrides,
})

const rosterList = (
  departments: DutyRosterListItem[],
  hospital: DutyRosterListItem[] = [],
  canCreateHospital = false,
  month = 11,
): DutyRosterList => ({
  year: 2026,
  month,
  fromDate: `2026-${month}-01`,
  toDate: `2026-${month}-30`,
  departments,
  hospital,
  canCreateHospital,
})

const counts = (overrides: Partial<DutyCounts> = {}): DutyCounts => ({ swapsToAnswer: 0, swapsToApprove: 0, rostersToApprove: 0, ...overrides })

const swap = (overrides: Partial<DutySwap> = {}): DutySwap => ({
  id: 's-1',
  rosterId: 'r-1',
  rosterName: 'Khoa Nội tổng hợp',
  year: 2026,
  month: 11,
  requesterUserId: 'u-a',
  requesterName: 'Bác sĩ A (giả lập)',
  counterpartUserId: 'u-b',
  counterpartName: 'Bác sĩ B (giả lập)',
  reason: 'Việc gia đình (giả lập)',
  status: 'PendingCounterpart',
  items: [{ date: '2026-11-07', requesterCode: 'Đ', counterpartCode: 'B1' }],
  createdAtUtc: '2026-11-02T01:00:00Z',
  answeredAtUtc: null,
  answerNote: null,
  decidedByName: null,
  decidedAtUtc: null,
  decisionNote: null,
  canAccept: false,
  canDecline: false,
  canCancel: false,
  canApprove: false,
  canReject: false,
  ...overrides,
})

/** Máy chủ giả lập ghi các ô vào lịch (code null là xóa ô). */
const applyCells = (base: DutyRoster, cells: DutyEntryInput[]): DutyRoster => ({
  ...base,
  rows: base.rows.map((row) => ({
    ...row,
    codes: row.codes.map((code, i) => {
      const cell = cells.find((c) => c.userId === row.userId && c.date === base.days[i].date)
      return cell ? cell.code : code
    }),
  })),
})

const cellsOf = (call: ApiCall | undefined) => (call?.body as { cells: DutyEntryInput[] } | undefined)?.cells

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

const file = (fileName: string, contentType: string) => () =>
  new Response('tep-gia-lap', {
    headers: { 'Content-Type': contentType, 'Content-Disposition': `attachment; filename=${fileName}; filename*=UTF-8''${fileName}` },
  })

const popconfirm = async (title: string) => (await screen.findByText(title)).closest('.ant-popover') as HTMLElement

/** Số đếm trên nút, mục menu: các dòng tổng của một dòng lịch (Ngày trực, Nghỉ bù). */
const totalsOf = (table: HTMLElement, fullName: string) =>
  Array.from(within(table).getByText(fullName).closest('tr')!.querySelectorAll('td.attendance-total')).map((td) => td.textContent)

describe('Lịch trực', () => {
  afterEach(() => {
    vi.restoreAllMocks()
  })

  it(
    'người lập lịch của khoa: lập lịch tháng, chọn ô (Shift, Ctrl), ghi ký hiệu, điền ca xoay vòng, ô trùng, gửi Phòng KHTH',
    { timeout: 40_000 },
    async () => {
      const user = userEvent.setup()
      let current: DutyRoster | null = null
      let conflicts: DutyConflict[] = []
      // Tài khoản hai khoa: khoa chính (Khoa Nội) đứng sau khoa kiêm nhiệm trong danh sách, trang vẫn mở khoa chính.
      const secondary = listItem({ rosterId: null, departmentId: 'd-cc', name: 'Khoa Cấp cứu', status: null, memberCount: 0, canCreate: true })
      const { calls } = mockApi({
        ...baseRoutes(
          plannerSession({
            departments: [
              { id: 'd-noi', name: 'Khoa Nội tổng hợp' },
              { id: 'd-cc', name: 'Khoa Cấp cứu' },
            ],
          }),
        ),
        'GET /api/v1/attendance/symbols': symbols,
        'GET /api/v1/duty/counts': counts(),
        'GET /api/v1/duty/rosters': () =>
          rosterList([
            secondary,
            current ? listItem({ status: current.status }) : listItem({ rosterId: null, status: null, memberCount: 0, canCreate: true }),
          ]),
        'POST /api/v1/duty/rosters': () => {
          current = roster()
          return current
        },
        'GET /api/v1/duty/rosters/r-1': () => current ?? problem(404, 'Không tìm thấy lịch trực.'),
        'PUT /api/v1/duty/rosters/r-1/entries': (call) => {
          current = { ...applyCells(current!, cellsOf(call)!), conflicts }
          return current
        },
        'POST /api/v1/duty/rosters/r-1/submit': () => {
          current = {
            ...current!,
            status: 'Submitted',
            submittedByName: 'Bác sĩ A (giả lập)',
            submittedAtUtc: '2026-10-28T02:00:00Z',
            canEdit: false,
            canSubmit: false,
            canDelete: false,
          }
          return current
        },
      })
      const { router } = renderApp('/cham-cong/lich-truc?thang=2026-11')

      expect(await screen.findByRole('heading', { name: 'Lịch trực' })).toBeInTheDocument()
      expect(await screen.findByText('Khoa Nội tổng hợp chưa lập lịch trực tháng 11/2026.')).toBeInTheDocument()
      await user.click(screen.getByRole('button', { name: /Lập lịch trực/ }))
      await waitFor(() =>
        expect(lastCall(calls, 'POST', '/api/v1/duty/rosters')?.body).toEqual({ departmentId: 'd-noi', year: 2026, month: 11 }),
      )
      expect(await screen.findByText('Đã lập lịch trực của tháng: chọn ô rồi ghi ký hiệu.')).toBeInTheDocument()
      const table = await screen.findByRole('table', { name: 'Lịch trực Khoa Nội tổng hợp' })
      expect(router.state.location.search).toContain('lich=r-1')
      expect(screen.getByText('Khoa đang lập')).toBeInTheDocument()
      expect(screen.getByText('3 người, 0 ô đã xếp')).toBeInTheDocument()

      // Dòng của tôi in đậm, ghi "(tôi)"; người khoa khác ghi thêm khoa; thứ Bảy, Chủ nhật tô nền.
      expect(within(table).getByText('Bác sĩ A (giả lập)').closest('tr')).toHaveClass('duty-me')
      expect(within(table).getByText('(tôi)')).toBeInTheDocument()
      expect(within(table).getByText('Điều dưỡng · Khoa Ngoại tổng hợp')).toBeInTheDocument()
      expect(within(table).getByRole('columnheader', { name: '07' })).toHaveClass('attendance-off')
      expect(within(table).getByRole('columnheader', { name: 'CN' })).toHaveClass('attendance-off')
      expect(within(table).getByRole('columnheader', { name: '06' })).not.toHaveClass('attendance-off')

      const cell = (name: string) => within(table).getByRole('button', { name })

      // Bấm ô A 07/11 rồi giữ Shift bấm ô B 08/11: chọn cả vùng hai người × hai ngày.
      await user.click(cell('Bác sĩ A (giả lập), 07/11'))
      expect(screen.getByText('Đã chọn 1 ô.')).toBeInTheDocument()
      await user.keyboard('{Shift>}')
      await user.click(cell('Bác sĩ B (giả lập), 08/11'))
      await user.keyboard('{/Shift}')
      expect(screen.getByText('Đã chọn 4 ô.')).toBeInTheDocument()
      // Giữ Ctrl: thêm ô C 09/11, bỏ ô A 07/11.
      await user.keyboard('{Control>}')
      await user.click(cell('Điều dưỡng C (giả lập), 09/11'))
      await user.click(cell('Bác sĩ A (giả lập), 07/11'))
      await user.keyboard('{/Control}')
      expect(screen.getByText('Đã chọn 4 ô.')).toBeInTheDocument()
      expect(cell('Bác sĩ A (giả lập), 07/11')).toHaveAttribute('aria-pressed', 'false')
      expect(cell('Điều dưỡng C (giả lập), 09/11')).toHaveAttribute('aria-pressed', 'true')
      expect(cell('Điều dưỡng C (giả lập), 09/11').closest('td')).toHaveClass('attendance-selected')

      // Chỉ ký hiệu trực, nghỉ bù đang dùng; nhóm biến thể theo ngày chỉ có mã gốc (N, không có N1).
      await user.click(screen.getByLabelText('Ký hiệu ghi vào ô đã chọn'))
      expect(await screen.findByTitle('Đ – Trực ca (giả lập)')).toBeInTheDocument()
      expect(screen.getByTitle('B1 – Nghỉ bù sau trực (giả lập)')).toBeInTheDocument()
      expect(screen.queryByTitle(/^N1 – /)).toBeNull()
      expect(screen.queryByTitle(/^X – /)).toBeNull()
      expect(screen.queryByTitle(/^T16 – /)).toBeNull()
      await user.click(screen.getByTitle('N – Trực 24g/24g ngày thường (giả lập)'))
      await user.click(screen.getByRole('button', { name: 'Ghi ký hiệu' }))
      await waitFor(() => expect(lastCall(calls, 'PUT', '/api/v1/duty/rosters/r-1/entries')).toBeDefined())
      // Ô gửi theo thứ tự dòng rồi theo ngày.
      expect(cellsOf(lastCall(calls, 'PUT', '/api/v1/duty/rosters/r-1/entries'))).toEqual([
        { userId: 'u-a', date: '2026-11-08', code: 'N' },
        { userId: 'u-b', date: '2026-11-07', code: 'N' },
        { userId: 'u-b', date: '2026-11-08', code: 'N' },
        { userId: 'u-c', date: '2026-11-09', code: 'N' },
      ])
      expect(await screen.findByText('Đã chọn 0 ô.')).toBeInTheDocument()
      expect(cell('Bác sĩ B (giả lập), 07/11')).toHaveTextContent('N')
      expect(totalsOf(table, 'Bác sĩ B (giả lập)')).toEqual(['2', '0'])

      // Chọn cả lưới (12 ô), điền xoay vòng N → Đ → B1, người sau lệch một ngày; mẫu có ký hiệu lạ thì không điền được.
      await user.click(cell('Bác sĩ A (giả lập), 06/11'))
      await user.keyboard('{Shift>}')
      await user.click(cell('Điều dưỡng C (giả lập), 09/11'))
      await user.keyboard('{/Shift}')
      expect(screen.getByText('Đã chọn 12 ô.')).toBeInTheDocument()
      const pattern = screen.getByLabelText('Mẫu ca xoay vòng')
      await user.type(pattern, 'N, ZZ')
      expect(screen.getByText('Không có ký hiệu trực, nghỉ bù: ZZ')).toBeInTheDocument()
      expect(screen.getByRole('button', { name: 'Điền xoay vòng' })).toBeDisabled()
      await user.clear(pattern)
      await user.type(pattern, 'N, Đ, B1')
      expect(screen.queryByText(/Không có ký hiệu trực, nghỉ bù/)).toBeNull()
      expect(screen.getByRole('checkbox', { name: 'Người sau lệch một ngày' })).toBeChecked()
      conflicts = [
        { userId: 'u-b', fullName: 'Bác sĩ B (giả lập)', date: '2026-11-08', code: 'N', otherRosterName: 'Trực lãnh đạo (giả lập)', otherCode: 'N1' },
      ]
      await user.click(screen.getByRole('button', { name: 'Điền xoay vòng' }))
      await waitFor(() => expect(calls.filter((c) => c.method === 'PUT' && c.path === '/api/v1/duty/rosters/r-1/entries')).toHaveLength(2))
      const rotation = (userId: string, codes: string[]) => codes.map((code, i) => ({ userId, date: days[i].date, code }))
      expect(cellsOf(lastCall(calls, 'PUT', '/api/v1/duty/rosters/r-1/entries'))).toEqual([
        ...rotation('u-a', ['N', 'Đ', 'B1', 'N']),
        ...rotation('u-b', ['Đ', 'B1', 'N', 'Đ']),
        ...rotation('u-c', ['B1', 'N', 'Đ', 'B1']),
      ])
      expect(await screen.findByText('3 người, 12 ô đã xếp')).toBeInTheDocument()
      expect(totalsOf(table, 'Bác sĩ A (giả lập)')).toEqual(['3', '1'])

      // Ô trùng ngày với lịch khác đã duyệt: viền đỏ, liệt kê trong cảnh báo.
      expect(
        screen.getByText('Có 1 ô trùng ngày với lịch trực khác đã duyệt (ô tô đỏ): Phòng KHTH chỉ duyệt được khi hết trùng.'),
      ).toBeInTheDocument()
      expect(screen.getByText('Bác sĩ B (giả lập), 08/11: N trùng N1 ở Trực lãnh đạo (giả lập)')).toBeInTheDocument()
      expect(cell('Bác sĩ B (giả lập), 08/11').closest('td')).toHaveClass('duty-conflict')
      expect(cell('Bác sĩ B (giả lập), 08/11')).toHaveAttribute(
        'title',
        'Trực 24g/24g ngày thường (giả lập): trùng ngày với N1 ở lịch Trực lãnh đạo (giả lập)',
      )
      expect(cell('Bác sĩ B (giả lập), 07/11').closest('td')).not.toHaveClass('duty-conflict')

      await user.click(screen.getByRole('button', { name: /Gửi Phòng KHTH/ }))
      await user.click(within(await popconfirm('Gửi lịch trực cho Phòng KHTH?')).getByRole('button', { name: 'Gửi' }))
      expect(await screen.findByText('Đã gửi lịch trực cho Phòng KHTH.')).toBeInTheDocument()
      expect(lastCall(calls, 'POST', '/api/v1/duty/rosters/r-1/submit')).toBeDefined()
      // Đã gửi: khoa không sửa được (không còn thanh ghi ký hiệu, ô không bấm được).
      expect(await screen.findByText('Đã gửi Phòng KHTH')).toBeInTheDocument()
      expect(screen.queryByRole('button', { name: 'Ghi ký hiệu' })).toBeNull()
      expect(screen.queryByRole('button', { name: /Xóa lịch/ })).toBeNull()
      expect(within(table).queryByRole('button', { name: 'Bác sĩ A (giả lập), 06/11' })).toBeNull()
      expect(within(table).getByLabelText('Bác sĩ A (giả lập), 06/11')).toHaveTextContent('N')
    },
  )

  it('người lập lịch: đổi thứ tự, bỏ người, cập nhật nhân viên của khoa, thêm người khoa khác, xóa lịch', { timeout: 40_000 }, async () => {
    const user = userEvent.setup()
    let current: DutyRoster | null = roster({ rows: rows([['N', null, null, null], [null, 'Đ', null, null], blank()]) })
    const staff: DutyStaff[] = [
      { userId: 'u-b', fullName: 'Bác sĩ B (giả lập)', title: 'Bác sĩ', departmentName: 'Khoa Nội tổng hợp' },
      { userId: 'u-d', fullName: 'Điều dưỡng D (giả lập)', title: 'Điều dưỡng', departmentName: 'Khoa Khám bệnh' },
    ]
    // Sau khi xóa lịch, danh sách tháng tải lại chậm: chỉ trả về khi test mở cổng.
    const listGate: { open?: () => void } = {}
    const { calls } = mockApi({
      ...baseRoutes(plannerSession()),
      'GET /api/v1/attendance/symbols': symbols,
      'GET /api/v1/duty/counts': counts(),
      'GET /api/v1/duty/rosters': () =>
        current
          ? rosterList([listItem({ entryCount: 2 })])
          : new Promise((resolve) => {
              listGate.open = () => resolve(rosterList([listItem({ rosterId: null, status: null, memberCount: 0, canCreate: true })]))
            }),
      'GET /api/v1/duty/rosters/r-1': () => current ?? problem(404, 'Không tìm thấy lịch trực.'),
      'PUT /api/v1/duty/rosters/r-1/members/order': (call) => {
        const ids = (call.body as { userIds: string[] }).userIds
        current = { ...current!, rows: ids.map((id) => current!.rows.find((r) => r.userId === id)!) }
        return current
      },
      'DELETE /api/v1/duty/rosters/r-1/members/u-c': () => {
        current = { ...current!, rows: current!.rows.filter((r) => r.userId !== 'u-c') }
        return current
      },
      'POST /api/v1/duty/rosters/r-1/members/refresh': () => current,
      'GET /api/v1/duty/staff': staff,
      'POST /api/v1/duty/rosters/r-1/members': (call) => {
        const added = staff.find((s) => s.userId === (call.body as { userId: string }).userId)!
        current = { ...current!, rows: [...current!.rows, { ...added, codes: blank() }] }
        return current
      },
      'DELETE /api/v1/duty/rosters/r-1': () => {
        current = null
        return noContent()
      },
    })
    const { router } = renderApp('/cham-cong/lich-truc?thang=2026-11&lich=r-1')

    const table = await screen.findByRole('table', { name: 'Lịch trực Khoa Nội tổng hợp' })
    expect(screen.getByRole('button', { name: 'Đưa Bác sĩ A (giả lập) lên' })).toBeDisabled()
    expect(screen.getByRole('button', { name: 'Đưa Điều dưỡng C (giả lập) xuống' })).toBeDisabled()
    await user.click(screen.getByRole('button', { name: 'Đưa Bác sĩ B (giả lập) lên' }))
    await waitFor(() =>
      expect(lastCall(calls, 'PUT', '/api/v1/duty/rosters/r-1/members/order')?.body).toEqual({ userIds: ['u-b', 'u-a', 'u-c'] }),
    )
    await waitFor(() => expect(screen.getByRole('button', { name: 'Đưa Bác sĩ B (giả lập) lên' })).toBeDisabled())
    // Thứ tự dòng mới: B, A, C (Stt đánh lại).
    const names = () => within(table).getAllByRole('row').slice(2).map((row) => row.querySelector('.attendance-name div')?.firstChild?.textContent)
    expect(names()).toEqual(['Bác sĩ B (giả lập)', 'Bác sĩ A (giả lập)', 'Điều dưỡng C (giả lập)'])

    await user.click(screen.getByRole('button', { name: 'Bỏ Điều dưỡng C (giả lập) khỏi lịch' }))
    await user.click(within(await popconfirm('Bỏ Điều dưỡng C (giả lập) khỏi lịch trực?')).getByRole('button', { name: 'Bỏ khỏi lịch' }))
    await waitFor(() => expect(lastCall(calls, 'DELETE', '/api/v1/duty/rosters/r-1/members/u-c')).toBeDefined())
    await waitFor(() => expect(within(table).queryByText('Điều dưỡng C (giả lập)')).toBeNull())

    await user.click(screen.getByRole('button', { name: /Cập nhật nhân viên của khoa/ }))
    await waitFor(() => expect(lastCall(calls, 'POST', '/api/v1/duty/rosters/r-1/members/refresh')).toBeDefined())

    // Thêm người khoa khác: tìm theo tên (người đã có trên lịch không hiện).
    await user.click(screen.getByRole('button', { name: /Thêm người/ }))
    const dialog = await dialogTitled('Thêm người vào lịch trực')
    expect(within(dialog).getByRole('button', { name: 'Thêm' })).toBeDisabled()
    await user.type(within(dialog).getByLabelText('Nhân viên'), 'giả lập')
    expect(await screen.findByTitle('Điều dưỡng D (giả lập) – Điều dưỡng – Khoa Khám bệnh')).toBeInTheDocument()
    expect(screen.queryByTitle('Bác sĩ B (giả lập) – Bác sĩ – Khoa Nội tổng hợp')).toBeNull()
    expect(new URLSearchParams(lastCall(calls, 'GET', '/api/v1/duty/staff')!.search).get('search')).toBe('giả lập')
    await user.click(screen.getByTitle('Điều dưỡng D (giả lập) – Điều dưỡng – Khoa Khám bệnh'))
    await user.click(within(dialog).getByRole('button', { name: 'Thêm' }))
    expect(await screen.findByText('Đã thêm người vào lịch trực.')).toBeInTheDocument()
    expect(lastCall(calls, 'POST', '/api/v1/duty/rosters/r-1/members')?.body).toEqual({ userId: 'u-d' })
    expect(await within(table).findByText('Điều dưỡng · Khoa Khám bệnh')).toBeInTheDocument()

    // Xóa lịch: về ngay trang khoa chưa lập lịch (không chờ danh sách tải lại), không tải lại lịch đã xóa.
    await user.click(screen.getByRole('button', { name: /Xóa lịch/ }))
    const confirm = await popconfirm('Xóa lịch trực này?')
    const loads = calls.filter((c) => c.method === 'GET' && c.path === '/api/v1/duty/rosters/r-1').length
    const lists = calls.filter((c) => c.method === 'GET' && c.path === '/api/v1/duty/rosters').length
    await user.click(within(confirm).getByRole('button', { name: 'Xóa' }))
    expect(await screen.findByText('Đã xóa lịch trực.')).toBeInTheDocument()
    expect(lastCall(calls, 'DELETE', '/api/v1/duty/rosters/r-1')).toBeDefined()
    expect(await screen.findByText('Khoa Nội tổng hợp chưa lập lịch trực tháng 11/2026.')).toBeInTheDocument()
    expect(screen.queryByRole('table', { name: 'Lịch trực Khoa Nội tổng hợp' })).toBeNull()
    expect(router.state.location.search).not.toContain('lich=')
    // Danh sách đang tải lại; tải xong vẫn là khoa chưa lập lịch.
    await waitFor(() => expect(listGate.open).toBeDefined())
    expect(calls.filter((c) => c.method === 'GET' && c.path === '/api/v1/duty/rosters').length).toBeGreaterThan(lists)
    act(() => listGate.open!())
    expect(await screen.findByRole('button', { name: /Lập lịch trực/ })).toBeEnabled()
    expect(screen.getByText('Khoa Nội tổng hợp chưa lập lịch trực tháng 11/2026.')).toBeInTheDocument()
    expect(calls.filter((c) => c.method === 'GET' && c.path === '/api/v1/duty/rosters/r-1')).toHaveLength(loads)
  })

  it(
    'Phòng KHTH: tình hình lịch các khoa, lịch trực toàn viện theo ngày, in PDF, xuất Excel, mở lịch khoa có ô trùng, trả lại khoa',
    { timeout: 40_000 },
    async () => {
      const user = userEvent.setup()
      const saved = captureDownloads()
      let r1 = roster({
        status: 'Submitted',
        rows: rows([
          ['N', 'Đ', 'B1', null],
          ['Đ', 'B1', 'N', null],
          [null, null, null, 'N'],
        ]),
        conflicts: [
          { userId: 'u-b', fullName: 'Bác sĩ B (giả lập)', date: '2026-11-08', code: 'N', otherRosterName: 'Khoa Cấp cứu', otherCode: 'Đ' },
        ],
        submittedByName: 'Bác sĩ A (giả lập)',
        submittedAtUtc: '2026-10-28T02:00:00Z',
        canEdit: false,
        canSubmit: false,
        canDelete: false,
        canApprove: true,
        canReturn: true,
      })
      const hospital: DutyHospital = {
        year: 2026,
        month: 11,
        fromDate: '2026-11-01',
        toDate: '2026-11-30',
        approvedCount: 1,
        days: [
          {
            date: '2026-11-06',
            kind: 'Weekday',
            groups: [
              {
                rosterId: 'r-3',
                kind: 'Department',
                name: 'Khoa Cấp cứu',
                duty: [{ userId: 'u-e', fullName: 'Bác sĩ E (giả lập)', title: 'Bác sĩ', code: 'N' }],
                rest: [{ userId: 'u-f', fullName: 'Điều dưỡng F (giả lập)', title: null, code: 'B1' }],
              },
            ],
          },
          { date: '2026-11-07', kind: 'Weekend', groups: [] },
        ],
        pending: [
          { rosterId: 'r-1', kind: 'Department', name: 'Khoa Nội tổng hợp', status: 'Submitted' },
          { rosterId: 'r-2', kind: 'Department', name: 'Khoa Ngoại tổng hợp', status: 'Draft' },
          { rosterId: 'r-h1', kind: 'Hospital', name: 'Trực lãnh đạo (giả lập)', status: 'Draft' },
        ],
      }
      const { calls } = mockApi({
        ...baseRoutes(officeSession()),
        'GET /api/v1/attendance/symbols': symbols,
        'GET /api/v1/duty/counts': counts({ swapsToApprove: 2, rostersToApprove: 1 }),
        'GET /api/v1/duty/rosters': () =>
          rosterList(
            [
              listItem({ status: r1.status, entryCount: 7, submittedAtUtc: r1.submittedAtUtc, returnReason: r1.returnReason }),
              listItem({ rosterId: null, departmentId: 'd-kkb', name: 'Khoa Khám bệnh', status: null, memberCount: 0 }),
              listItem({
                rosterId: 'r-2',
                departmentId: 'd-ngoai',
                name: 'Khoa Ngoại tổng hợp',
                returnReason: 'Thiếu người trực đêm 07/11 (giả lập)',
              }),
              listItem({ rosterId: 'r-3', departmentId: 'd-cc', name: 'Khoa Cấp cứu', status: 'Approved', approvedAtUtc: '2026-10-29T03:00:00Z' }),
            ],
            [listItem({ rosterId: 'r-h1', kind: 'Hospital', departmentId: null, name: 'Trực lãnh đạo (giả lập)', memberCount: 2 })],
            true,
          ),
        'GET /api/v1/duty/hospital': hospital,
        'GET /api/v1/duty/hospital/pdf': file('lich-truc-toan-vien-2026-11.pdf', 'application/pdf'),
        'GET /api/v1/duty/hospital/export': file('lich-truc-toan-vien-2026-11.xlsx', XLSX),
        'GET /api/v1/duty/rosters/r-1': () => r1,
        'POST /api/v1/duty/rosters/r-1/return': (call) => {
          r1 = {
            ...r1,
            status: 'Draft',
            returnReason: (call.body as { reason: string }).reason,
            returnedByName: 'Phòng KHTH (giả lập)',
            returnedAtUtc: '2026-10-30T02:00:00Z',
            canApprove: false,
            canReturn: false,
          }
          return r1
        },
      })
      const { router } = renderApp('/cham-cong/lich-truc?thang=2026-11&tab=toan-vien')

      // Số việc chờ: lịch khoa chờ duyệt trên tab Toàn viện, đổi trực chờ duyệt trên tab Đổi trực, tổng trên menu.
      expect(await screen.findByText('Chưa lập lịch: 1')).toBeInTheDocument()
      expect(screen.getByText('Đang lập: 2')).toBeInTheDocument()
      expect(screen.getByText('Đã gửi Phòng KHTH, chờ duyệt: 1')).toBeInTheDocument()
      expect(screen.getByText('Đã duyệt: 1')).toBeInTheDocument()
      await waitFor(() => expect(within(screen.getByRole('tab', { name: /Toàn viện/ })).getByTitle('1')).toBeInTheDocument())
      expect(within(screen.getByRole('tab', { name: /Đổi trực/ })).getByTitle('2')).toBeInTheDocument()
      expect(screen.getAllByTitle('3 việc cần chú ý').length).toBeGreaterThan(0)

      const overview = screen.getByText('Lịch trực các khoa/phòng tháng 11/2026').closest('.ant-card') as HTMLElement
      const kkb = within(overview).getByText('Khoa Khám bệnh').closest('tr')!
      expect(within(kkb).getByText('Chưa lập lịch')).toBeInTheDocument()
      expect(within(kkb).queryByRole('button')).toBeNull()
      const ngoai = within(overview).getByRole('button', { name: 'Khoa Ngoại tổng hợp' }).closest('tr')!
      expect(within(ngoai).getByText('Khoa đang lập')).toBeInTheDocument()
      expect(within(ngoai).getByText('Thiếu người trực đêm 07/11 (giả lập)')).toBeInTheDocument()
      const leaders = within(overview).getByRole('button', { name: 'Trực lãnh đạo (giả lập)' }).closest('tr')!
      expect(within(leaders).getByText('Toàn viện')).toBeInTheDocument()
      expect(within(leaders).getByText('Phòng KHTH đang lập')).toBeInTheDocument()

      const byDay = screen.getByText('Lịch trực toàn viện theo ngày tháng 11/2026').closest('.ant-card') as HTMLElement
      expect(
        within(byDay).getByText(
          '3 lịch chưa duyệt chưa có trong lịch trực toàn viện: Khoa Nội tổng hợp, Khoa Ngoại tổng hợp, Trực lãnh đạo (giả lập).',
        ),
      ).toBeInTheDocument()
      expect(within(byDay).getByText('Gồm 1 lịch trực đã duyệt. Bản in PDF có chỗ Giám đốc ký.')).toBeInTheDocument()
      expect(within(byDay).getByText('T6, 06/11').closest('tr')).toHaveTextContent(
        'Khoa Cấp cứu: Bác sĩ E (giả lập) (N); nghỉ bù: Điều dưỡng F (giả lập) (B1)',
      )
      const saturday = within(byDay).getByText('T7, 07/11').closest('tr')!
      expect(saturday).toHaveClass('attendance-day-off')
      expect(within(saturday).getByText('Không có lịch trực đã duyệt.')).toBeInTheDocument()

      await user.click(within(byDay).getByRole('button', { name: /In PDF/ }))
      await waitFor(() => expect(saved).toEqual(['lich-truc-toan-vien-2026-11.pdf']))
      expect(lastCall(calls, 'GET', '/api/v1/duty/hospital/pdf')?.search).toBe('?year=2026&month=11')
      await user.click(within(byDay).getByRole('button', { name: /Xuất Excel/ }))
      await waitFor(() => expect(saved).toEqual(['lich-truc-toan-vien-2026-11.pdf', 'lich-truc-toan-vien-2026-11.xlsx']))
      expect(lastCall(calls, 'GET', '/api/v1/duty/hospital/export')?.search).toBe('?year=2026&month=11')

      // Mở lịch khoa đã gửi: còn ô trùng thì chưa duyệt được; trả lại khoa phải ghi lý do.
      await user.click(within(overview).getByRole('button', { name: 'Khoa Nội tổng hợp' }))
      const table = await screen.findByRole('table', { name: 'Lịch trực Khoa Nội tổng hợp' })
      expect(router.state.location.search).toContain('khoa=d-noi')
      expect(router.state.location.search).not.toContain('tab=')
      expect(screen.getByText('Đã gửi Phòng KHTH')).toBeInTheDocument()
      expect(screen.getByText(/^Gửi: Bác sĩ A \(giả lập\)/)).toBeInTheDocument()
      expect(screen.getByText('Bác sĩ B (giả lập), 08/11: N trùng Đ ở Khoa Cấp cứu')).toBeInTheDocument()
      expect(within(table).getByLabelText('Bác sĩ B (giả lập), 08/11').closest('td')).toHaveClass('duty-conflict')
      expect(within(table).queryByRole('button', { name: 'Bác sĩ B (giả lập), 08/11' })).toBeNull()
      expect(screen.queryByRole('button', { name: 'Ghi ký hiệu' })).toBeNull()
      expect(screen.getByRole('button', { name: /Duyệt$/ })).toBeDisabled()

      await user.click(screen.getByRole('button', { name: /Trả lại khoa/ }))
      const dialog = await dialogTitled('Trả lại khoa: Khoa Nội tổng hợp')
      await user.click(within(dialog).getByRole('button', { name: 'Trả lại khoa' }))
      expect(await within(dialog).findByText('Nhập lý do trả lại.')).toBeInTheDocument()
      await user.type(within(dialog).getByLabelText('Lý do trả lại'), 'Bỏ ô trùng ngày 08/11 (giả lập)')
      await user.click(within(dialog).getByRole('button', { name: 'Trả lại khoa' }))
      expect(await screen.findByText('Đã trả lịch trực về khoa.')).toBeInTheDocument()
      expect(lastCall(calls, 'POST', '/api/v1/duty/rosters/r-1/return')?.body).toEqual({ reason: 'Bỏ ô trùng ngày 08/11 (giả lập)' })
      expect(await screen.findByText('Phòng KHTH trả lại: Bỏ ô trùng ngày 08/11 (giả lập)')).toBeInTheDocument()
      expect(screen.getByText('Khoa đang lập')).toBeInTheDocument()
      expect(screen.queryByRole('button', { name: /Trả lại khoa/ })).toBeNull()
    },
  )

  it('Phòng KHTH: lập lịch trực toàn viện, đổi tên; duyệt khi chưa xếp ngày nào thì báo lỗi của máy chủ', { timeout: 40_000 }, async () => {
    const user = userEvent.setup()
    let created: DutyRoster | null = null
    const { calls } = mockApi({
      ...baseRoutes(officeSession()),
      'GET /api/v1/attendance/symbols': symbols,
      'GET /api/v1/duty/counts': counts(),
      'GET /api/v1/duty/rosters': () =>
        rosterList(
          [listItem({ rosterId: null, status: null, memberCount: 0 })],
          created ? [listItem({ rosterId: 'r-h2', kind: 'Hospital', departmentId: null, name: created.name, memberCount: 0 })] : [],
          true,
        ),
      'POST /api/v1/duty/rosters': (call) => {
        created = hospitalRoster({ id: 'r-h2', name: (call.body as { title: string }).title, rows: [] })
        return created
      },
      'GET /api/v1/duty/rosters/r-h2': () => created,
      'PUT /api/v1/duty/rosters/r-h2/title': (call) => {
        created = { ...created!, name: (call.body as { title: string }).title }
        return created
      },
      'POST /api/v1/duty/rosters/r-h2/approve': () => problem(400, 'Lịch trực chưa xếp ngày trực nào.'),
    })
    const { router } = renderApp('/cham-cong/lich-truc?thang=2026-11')

    // Phòng KHTH không lập lịch khoa: khoa chưa lập lịch không có nút Lập lịch trực.
    expect(await screen.findByText('Khoa Nội tổng hợp chưa lập lịch trực tháng 11/2026.')).toBeInTheDocument()
    expect(screen.queryByRole('button', { name: /Lập lịch trực/ })).toBeNull()

    await user.click(screen.getByRole('button', { name: /Lập lịch toàn viện/ }))
    const dialog = await dialogTitled('Lập lịch trực toàn viện tháng 11/2026')
    await user.click(within(dialog).getByRole('button', { name: 'Lập lịch' }))
    expect(await within(dialog).findByText('Nhập tên lịch trực.')).toBeInTheDocument()
    await user.type(within(dialog).getByLabelText('Tên lịch trực'), 'Trực hành chính (giả lập)')
    await user.click(within(dialog).getByRole('button', { name: 'Lập lịch' }))
    expect(await screen.findByText('Đã lập lịch trực toàn viện: thêm người rồi xếp lịch.')).toBeInTheDocument()
    expect(lastCall(calls, 'POST', '/api/v1/duty/rosters')?.body).toEqual({ title: 'Trực hành chính (giả lập)', year: 2026, month: 11 })
    await waitFor(() => expect(router.state.location.search).toContain('lich=r-h2'))

    // Lịch toàn viện mới: chưa có người, thêm từng người (không có Cập nhật nhân viên của khoa), không qua bước gửi.
    expect(await screen.findByText(/Lịch chưa có người\. Bấm “Thêm người” để thêm từng người\./)).toBeInTheDocument()
    expect(screen.getByText('Phòng KHTH đang lập')).toBeInTheDocument()
    expect(screen.queryByRole('button', { name: /Cập nhật nhân viên của khoa/ })).toBeNull()
    expect(screen.queryByRole('button', { name: /Gửi Phòng KHTH/ })).toBeNull()
    expect(screen.getByRole('button', { name: /Thêm người/ })).toBeInTheDocument()

    await user.click(screen.getByRole('button', { name: /Đổi tên/ }))
    const rename = await dialogTitled('Đổi tên lịch trực')
    const title = within(rename).getByLabelText('Tên lịch trực')
    expect(title).toHaveValue('Trực hành chính (giả lập)')
    await user.clear(title)
    await user.type(title, 'Trực hành chính toàn viện (giả lập)')
    await user.click(within(rename).getByRole('button', { name: 'Lưu' }))
    expect(await screen.findByText('Đã đổi tên lịch trực.')).toBeInTheDocument()
    expect(lastCall(calls, 'PUT', '/api/v1/duty/rosters/r-h2/title')?.body).toEqual({ title: 'Trực hành chính toàn viện (giả lập)' })
    expect(await screen.findByText('Trực hành chính toàn viện (giả lập)', { selector: 'strong, span' })).toBeInTheDocument()

    await user.click(screen.getByRole('button', { name: /Duyệt$/ }))
    await user.click(within(await popconfirm('Duyệt lịch trực này?')).getByRole('button', { name: 'Duyệt' }))
    expect(await screen.findByText('Lịch trực chưa xếp ngày trực nào.')).toBeInTheDocument()
    expect(screen.getByText('Phòng KHTH đang lập')).toBeInTheDocument()
  })

  it(
    'Phòng KHTH: duyệt lịch toàn viện (không qua gửi), mở lại để sửa có lý do; duyệt, không duyệt đề nghị đổi trực',
    { timeout: 40_000 },
    async () => {
      const user = userEvent.setup()
      let leaders = hospitalRoster()
      let swaps = [
        swap({
          id: 's-1',
          status: 'PendingApproval',
          answerNote: 'Đồng ý đổi (giả lập)',
          answeredAtUtc: '2026-11-02T03:00:00Z',
          canApprove: true,
          canReject: true,
        }),
        swap({
          id: 's-2',
          requesterUserId: 'u-c',
          requesterName: 'Điều dưỡng C (giả lập)',
          counterpartUserId: 'u-a',
          counterpartName: 'Bác sĩ A (giả lập)',
          reason: 'Đi học lớp ngắn hạn (giả lập)',
          status: 'PendingApproval',
          items: [
            { date: '2026-11-06', requesterCode: 'N', counterpartCode: null },
            { date: '2026-11-09', requesterCode: null, counterpartCode: 'Đ' },
          ],
          canApprove: true,
          canReject: true,
        }),
      ]
      const { calls } = mockApi({
        ...baseRoutes(officeSession()),
        'GET /api/v1/attendance/symbols': symbols,
        'GET /api/v1/duty/counts': () => counts({ swapsToApprove: swaps.filter((s) => s.status === 'PendingApproval').length }),
        'GET /api/v1/duty/rosters': () =>
          rosterList(
            [listItem({ status: 'Approved' })],
            [listItem({ rosterId: 'r-h1', kind: 'Hospital', departmentId: null, name: leaders.name, status: leaders.status })],
            true,
          ),
        'GET /api/v1/duty/rosters/r-h1': () => leaders,
        'POST /api/v1/duty/rosters/r-h1/approve': () => {
          leaders = {
            ...leaders,
            status: 'Approved',
            approvedByName: 'Phòng KHTH (giả lập)',
            approvedAtUtc: '2026-10-30T02:00:00Z',
            canEdit: false,
            canApprove: false,
            canReturn: true,
            canDelete: false,
            canRename: false,
          }
          return leaders
        },
        'POST /api/v1/duty/rosters/r-h1/return': (call) => {
          leaders = {
            ...leaders,
            status: 'Draft',
            returnReason: (call.body as { reason: string }).reason,
            returnedByName: 'Phòng KHTH (giả lập)',
            returnedAtUtc: '2026-10-31T02:00:00Z',
            canEdit: true,
            canApprove: true,
            canReturn: false,
            canDelete: true,
            canRename: true,
          }
          return leaders
        },
        'GET /api/v1/duty/swaps': () => swaps,
        'POST /api/v1/duty/swaps/s-1/reject': (call) => {
          swaps = swaps.map((s) =>
            s.id === 's-1'
              ? {
                  ...s,
                  status: 'Rejected' as const,
                  decisionNote: (call.body as { note: string }).note,
                  decidedByName: 'Phòng KHTH (giả lập)',
                  decidedAtUtc: '2026-11-03T02:00:00Z',
                  canApprove: false,
                  canReject: false,
                }
              : s,
          )
          return swaps[0]
        },
        'POST /api/v1/duty/swaps/s-2/approve': () => {
          swaps = swaps.map((s) =>
            s.id === 's-2' ? { ...s, status: 'Approved' as const, decidedByName: 'Phòng KHTH (giả lập)', canApprove: false, canReject: false } : s,
          )
          return swaps[1]
        },
      })
      renderApp('/cham-cong/lich-truc?thang=2026-11&lich=r-h1')

      const table = await screen.findByRole('table', { name: 'Lịch trực Trực lãnh đạo (giả lập)' })
      // Lịch toàn viện có người nhiều khoa: dòng ghi chức danh và khoa/phòng.
      expect(within(table).getByText('Phó Giám đốc · Ban Giám đốc')).toBeInTheDocument()
      expect(screen.getByRole('combobox', { name: 'Lịch trực' }).closest('.ant-select')).toHaveTextContent('Trực lãnh đạo (giả lập)')
      await user.click(screen.getByRole('button', { name: /Duyệt$/ }))
      await user.click(within(await popconfirm('Duyệt lịch trực này?')).getByRole('button', { name: 'Duyệt' }))
      expect(await screen.findByText('Đã duyệt lịch trực: bảng chấm công tự điền theo lịch (ô chưa ghi tay).')).toBeInTheDocument()
      expect(lastCall(calls, 'POST', '/api/v1/duty/rosters/r-h1/approve')).toBeDefined()
      expect(await screen.findByText('Phòng KHTH đã duyệt')).toBeInTheDocument()
      expect(screen.getByText(/^Duyệt: Phòng KHTH \(giả lập\)/)).toBeInTheDocument()

      await user.click(screen.getByRole('button', { name: /Mở lại để sửa/ }))
      const reopen = await dialogTitled('Mở lại để sửa: Trực lãnh đạo (giả lập)')
      expect(within(reopen).getByText(/bảng chấm công không còn tự điền theo lịch này/)).toBeInTheDocument()
      await user.click(within(reopen).getByRole('button', { name: 'Mở lại để sửa' }))
      expect(await within(reopen).findByText('Nhập lý do mở lại.')).toBeInTheDocument()
      await user.type(within(reopen).getByLabelText('Lý do mở lại'), 'Đổi người trực ngày 09/11 (giả lập)')
      await user.click(within(reopen).getByRole('button', { name: 'Mở lại để sửa' }))
      expect(await screen.findByText('Đã mở lại lịch trực để sửa.')).toBeInTheDocument()
      expect(lastCall(calls, 'POST', '/api/v1/duty/rosters/r-h1/return')?.body).toEqual({ reason: 'Đổi người trực ngày 09/11 (giả lập)' })
      expect(await screen.findByText('Phòng KHTH mở lại để sửa: Đổi người trực ngày 09/11 (giả lập)')).toBeInTheDocument()
      expect(screen.getByRole('button', { name: 'Ghi ký hiệu' })).toBeInTheDocument()

      // Đổi trực: không duyệt phải có lý do; duyệt thì ghi chú không bắt buộc.
      await user.click(screen.getByRole('tab', { name: /Đổi trực/ }))
      const first = (await screen.findByText('Việc gia đình (giả lập)')).closest('tr')!
      expect(within(first).getByText('07/11: Đ ⇄ B1')).toBeInTheDocument()
      expect(within(first).getByText('Chờ Phòng KHTH duyệt')).toBeInTheDocument()
      expect(within(first).getByText('Ghi chú người được đề nghị: Đồng ý đổi (giả lập)')).toBeInTheDocument()
      await user.click(within(first).getByRole('button', { name: 'Không duyệt' }))
      const reject = await dialogTitled('Không duyệt đổi trực')
      expect(within(reject).getByText(/Việc gia đình \(giả lập\)$/)).toBeInTheDocument()
      await user.click(within(reject).getByRole('button', { name: 'Không duyệt' }))
      expect(await within(reject).findByText('Nhập lý do không duyệt.')).toBeInTheDocument()
      await user.type(within(reject).getByLabelText('Lý do không duyệt'), 'Trùng lịch trực lãnh đạo (giả lập)')
      await user.click(within(reject).getByRole('button', { name: 'Không duyệt' }))
      expect(await screen.findByText('Đã không duyệt đề nghị đổi trực.')).toBeInTheDocument()
      expect(lastCall(calls, 'POST', '/api/v1/duty/swaps/s-1/reject')?.body).toEqual({ note: 'Trùng lịch trực lãnh đạo (giả lập)' })
      expect(await screen.findByText('Phòng KHTH: Trùng lịch trực lãnh đạo (giả lập)')).toBeInTheDocument()

      const second = screen.getByText('Đi học lớp ngắn hạn (giả lập)').closest('tr')!
      expect(within(second).getByText('06/11: N ⇄ –')).toBeInTheDocument()
      expect(within(second).getByText('09/11: – ⇄ Đ')).toBeInTheDocument()
      await user.click(within(second).getByRole('button', { name: 'Duyệt' }))
      const approve = await dialogTitled('Duyệt đổi trực')
      await user.click(within(approve).getByRole('button', { name: 'Duyệt' }))
      expect(await screen.findByText('Đã duyệt: lịch trực và bảng chấm công đổi theo.')).toBeInTheDocument()
      expect(lastCall(calls, 'POST', '/api/v1/duty/swaps/s-2/approve')?.body).toEqual({ note: null })
      await waitFor(() => expect(within(screen.getByText('Đi học lớp ngắn hạn (giả lập)').closest('tr')!).getByText('Đã duyệt')).toBeInTheDocument())
    },
  )

  it(
    'nhân viên: chỉ thấy lịch đã duyệt, không sửa được; đề nghị đổi trực (chỉ ngày hai người khác ký hiệu)',
    { timeout: 40_000 },
    async () => {
      const user = userEvent.setup()
      const approved = roster({
        status: 'Approved',
        approvedByName: 'Phòng KHTH (giả lập)',
        approvedAtUtc: '2026-10-29T02:00:00Z',
        rows: rows([
          ['N', 'Đ', 'B1', null],
          ['N', 'B1', null, null],
          ['Đ', null, 'N', null],
        ]),
        canEdit: false,
        canSubmit: false,
        canDelete: false,
        canRequestSwap: true,
      })
      const me: DutyMyMonth = {
        year: 2026,
        month: 11,
        fromDate: '2026-11-01',
        toDate: '2026-11-30',
        days: [],
        rosters: [{ rosterId: 'r-1', kind: 'Department', name: 'Khoa Nội tổng hợp' }],
      }
      const { calls } = mockApi({
        ...baseRoutes(staffSession()),
        'GET /api/v1/attendance/symbols': symbols,
        'GET /api/v1/duty/counts': counts(),
        'GET /api/v1/duty/rosters': (call) =>
          call.search.includes('month=12')
            ? rosterList([listItem({ rosterId: null, status: null, memberCount: 0 })], [], false, 12)
            : rosterList([listItem({ status: 'Approved', entryCount: 7 })]),
        'GET /api/v1/duty/rosters/r-1': approved,
        'GET /api/v1/duty/me': me,
        'POST /api/v1/duty/swaps': (call) => swap({ ...(call.body as object), id: 's-9' }),
      })
      const { router } = renderApp('/cham-cong/lich-truc?thang=2026-12&tab=toan-vien')

      // Tháng chưa có lịch đã duyệt: nhân viên không lập lịch; không có tab Toàn viện (địa chỉ tab Toàn viện về tab Lịch trực).
      expect(await screen.findByText('Chưa có lịch trực đã duyệt của Khoa Nội tổng hợp tháng 12/2026.')).toBeInTheDocument()
      expect(screen.queryByRole('button', { name: /Lập lịch/ })).toBeNull()
      expect(screen.queryByRole('tab', { name: /Toàn viện/ })).toBeNull()
      expect(screen.getByRole('tab', { name: 'Lịch trực' })).toHaveAttribute('aria-selected', 'true')

      await router.navigate('/cham-cong/lich-truc?thang=2026-11')
      const table = await screen.findByRole('table', { name: 'Lịch trực Khoa Nội tổng hợp' })
      expect(screen.getByText('Phòng KHTH đã duyệt')).toBeInTheDocument()
      expect(within(table).queryAllByRole('button')).toHaveLength(0)
      expect(within(table).getByLabelText('Bác sĩ A (giả lập), 07/11')).toHaveTextContent('Đ')
      expect(within(table).getByLabelText('Bác sĩ A (giả lập), 07/11')).toHaveAttribute('title', 'Trực ca (giả lập)')
      expect(within(table).getByText('Bác sĩ A (giả lập)').closest('tr')).toHaveClass('duty-me')
      expect(totalsOf(table, 'Bác sĩ A (giả lập)')).toEqual(['2', '1'])
      expect(screen.queryByRole('button', { name: 'Ghi ký hiệu' })).toBeNull()
      expect(screen.queryByRole('button', { name: /Thêm người/ })).toBeNull()
      expect(screen.queryByRole('button', { name: /Xóa lịch/ })).toBeNull()
      expect(screen.getByRole('button', { name: /In lịch trực/ })).toBeInTheDocument()

      await user.click(screen.getByRole('button', { name: /Đề nghị đổi trực/ }))
      const dialog = await dialogTitled('Đề nghị đổi trực')
      expect(within(dialog).getByRole('combobox', { name: 'Lịch trực' }).closest('.ant-select')).toHaveTextContent('Khoa Nội tổng hợp')
      await user.click(within(dialog).getByRole('button', { name: 'Gửi đề nghị' }))
      expect(await within(dialog).findByText('Chọn người đổi trực.')).toBeInTheDocument()
      expect(within(dialog).getByText('Chọn ngày đổi trực.')).toBeInTheDocument()
      expect(within(dialog).getByText('Nhập lý do đổi trực.')).toBeInTheDocument()

      // Người cùng lịch (không có tôi); ngày đổi chỉ là ngày hai người khác ký hiệu (06/11 cùng N, 09/11 cùng trống thì không có).
      await user.click(within(dialog).getByLabelText('Đổi với'))
      expect(await screen.findByTitle('Điều dưỡng C (giả lập)')).toBeInTheDocument()
      expect(screen.queryByTitle('Bác sĩ A (giả lập)')).toBeNull()
      await user.click(screen.getByTitle('Bác sĩ B (giả lập)'))
      await user.click(within(dialog).getByLabelText('Ngày đổi'))
      expect(await screen.findByTitle('07/11 (T7): bạn Đ, Bác sĩ B (giả lập) B1')).toBeInTheDocument()
      expect(screen.getByTitle('08/11 (CN): bạn B1, Bác sĩ B (giả lập) –')).toBeInTheDocument()
      expect(screen.queryByTitle(/^06\/11/)).toBeNull()
      expect(screen.queryByTitle(/^09\/11/)).toBeNull()
      await user.click(screen.getByTitle('08/11 (CN): bạn B1, Bác sĩ B (giả lập) –'))
      await user.click(screen.getByTitle('07/11 (T7): bạn Đ, Bác sĩ B (giả lập) B1'))
      await user.type(within(dialog).getByLabelText('Lý do'), 'Việc gia đình (giả lập)')
      await user.click(within(dialog).getByRole('button', { name: 'Gửi đề nghị' }))
      expect(await screen.findByText('Đã gửi đề nghị đổi trực cho Bác sĩ B (giả lập).')).toBeInTheDocument()
      // Ngày đổi gửi theo thứ tự ngày.
      expect(lastCall(calls, 'POST', '/api/v1/duty/swaps')?.body).toEqual({
        rosterId: 'r-1',
        counterpartUserId: 'u-b',
        dates: ['2026-11-07', '2026-11-08'],
        reason: 'Việc gia đình (giả lập)',
      })
    },
  )

  it('nhân viên: lịch trực của tôi (ngày trực, nghỉ bù), đồng ý, không đồng ý, rút đề nghị đổi trực', { timeout: 40_000 }, async () => {
    const user = userEvent.setup()
    const me: DutyMyMonth = {
      year: 2026,
      month: 11,
      fromDate: '2026-11-01',
      toDate: '2026-11-30',
      days: [
        { date: '2026-11-06', code: 'N', rosterId: 'r-1', rosterName: 'Khoa Nội tổng hợp' },
        { date: '2026-11-07', code: 'Đ', rosterId: 'r-1', rosterName: 'Khoa Nội tổng hợp' },
        { date: '2026-11-08', code: 'B1', rosterId: 'r-1', rosterName: 'Khoa Nội tổng hợp' },
      ],
      rosters: [{ rosterId: 'r-1', kind: 'Department', name: 'Khoa Nội tổng hợp' }],
    }
    let swaps = [
      swap({ id: 's-1', canCancel: true }),
      swap({
        id: 's-2',
        requesterUserId: 'u-c',
        requesterName: 'Điều dưỡng C (giả lập)',
        counterpartUserId: 'u-a',
        counterpartName: 'Bác sĩ A (giả lập)',
        reason: 'Con ốm (giả lập)',
        items: [{ date: '2026-11-09', requesterCode: 'N', counterpartCode: null }],
        canAccept: true,
        canDecline: true,
      }),
      swap({
        id: 's-3',
        requesterUserId: 'u-b',
        requesterName: 'Bác sĩ B (giả lập)',
        counterpartUserId: 'u-a',
        counterpartName: 'Bác sĩ A (giả lập)',
        reason: 'Đi tập huấn (giả lập)',
        items: [{ date: '2026-11-06', requesterCode: null, counterpartCode: 'N' }],
        canAccept: true,
        canDecline: true,
      }),
    ]
    const answer = (id: string, changes: Partial<DutySwap>) => () => {
      swaps = swaps.map((s) => (s.id === id ? { ...s, ...changes, canAccept: false, canDecline: false, canCancel: false } : s))
      return swaps.find((s) => s.id === id)!
    }
    const { calls } = mockApi({
      ...baseRoutes(staffSession()),
      'GET /api/v1/attendance/symbols': symbols,
      'GET /api/v1/duty/counts': () => counts({ swapsToAnswer: swaps.filter((s) => s.canAccept).length }),
      'GET /api/v1/duty/rosters': rosterList([listItem({ status: 'Approved' })]),
      'GET /api/v1/duty/rosters/r-1': roster({ status: 'Approved', canEdit: false, canSubmit: false, canDelete: false, canRequestSwap: true }),
      'GET /api/v1/duty/me': me,
      'GET /api/v1/duty/swaps': () => swaps,
      'POST /api/v1/duty/swaps/s-1/cancel': answer('s-1', { status: 'Cancelled' }),
      'POST /api/v1/duty/swaps/s-2/accept': answer('s-2', { status: 'PendingApproval' }),
      'POST /api/v1/duty/swaps/s-3/decline': answer('s-3', { status: 'Declined' }),
    })
    const { router } = renderApp('/cham-cong/lich-truc?thang=2026-11&tab=cua-toi')

    const mine = (await screen.findByText('Lịch trực của tôi tháng 11/2026')).closest('.ant-card') as HTMLElement
    await waitFor(() => expect(within(mine).getByText(/Chỉ tính lịch trực đã được Phòng KHTH duyệt/)).toHaveTextContent('Ngày trực: 2. Nghỉ bù: 1.'))
    const saturday = within(mine).getByText('T7, 07/11/2026').closest('tr')!
    expect(within(saturday).getByText('Đ')).toBeInTheDocument()
    expect(within(saturday).getByText('Trực ca (giả lập)')).toBeInTheDocument()
    expect(within(mine).getByText('Nghỉ bù sau trực (giả lập)')).toBeInTheDocument()
    // Số đề nghị chờ tôi trả lời trên tab Đổi trực và trên menu.
    await waitFor(() => expect(within(screen.getByRole('tab', { name: /Đổi trực/ })).getByTitle('2')).toBeInTheDocument())
    expect(screen.getAllByTitle('2 việc cần chú ý').length).toBeGreaterThan(0)

    await user.click(screen.getByRole('tab', { name: /Đổi trực/ }))
    const row = async (reason: string) => (await screen.findByText(reason)).closest('tr')!

    await user.click(within(await row('Việc gia đình (giả lập)')).getByRole('button', { name: 'Rút đề nghị' }))
    await user.click(within(await popconfirm('Rút đề nghị đổi trực này?')).getByRole('button', { name: 'Rút đề nghị' }))
    expect(await screen.findByText('Đã rút đề nghị đổi trực.')).toBeInTheDocument()
    expect(lastCall(calls, 'POST', '/api/v1/duty/swaps/s-1/cancel')).toBeDefined()
    await waitFor(async () => expect(within(await row('Việc gia đình (giả lập)')).getByText('Đã hủy')).toBeInTheDocument())

    expect(within(await row('Con ốm (giả lập)')).getByText('Chờ người được đề nghị đồng ý')).toBeInTheDocument()
    await user.click(within(await row('Con ốm (giả lập)')).getByRole('button', { name: 'Đồng ý' }))
    await user.click(within(await popconfirm('Đồng ý đổi trực?')).getByRole('button', { name: 'Đồng ý' }))
    expect(await screen.findByText('Đã đồng ý: đề nghị chuyển Phòng KHTH duyệt.')).toBeInTheDocument()
    expect(lastCall(calls, 'POST', '/api/v1/duty/swaps/s-2/accept')).toBeDefined()
    await waitFor(async () => expect(within(await row('Con ốm (giả lập)')).getByText('Chờ Phòng KHTH duyệt')).toBeInTheDocument())

    await user.click(within(await row('Đi tập huấn (giả lập)')).getByRole('button', { name: 'Không đồng ý' }))
    const decline = await dialogTitled('Không đồng ý đổi trực')
    await user.click(within(decline).getByRole('button', { name: 'Không đồng ý' }))
    expect(await screen.findByText('Đã trả lời không đồng ý đổi trực.')).toBeInTheDocument()
    expect(lastCall(calls, 'POST', '/api/v1/duty/swaps/s-3/decline')?.body).toEqual({ note: null })
    await waitFor(async () => expect(within(await row('Đi tập huấn (giả lập)')).getByText('Người được đề nghị không đồng ý')).toBeInTheDocument())

    // Từ lịch của tôi mở lịch trực.
    await user.click(screen.getByRole('tab', { name: 'Lịch của tôi' }))
    await user.click((await screen.findAllByRole('button', { name: 'Khoa Nội tổng hợp' }))[0])
    expect(await screen.findByRole('table', { name: 'Lịch trực Khoa Nội tổng hợp' })).toBeInTheDocument()
    expect(router.state.location.search).toContain('lich=r-1')
    expect(router.state.location.search).not.toContain('tab=')
  })
})
