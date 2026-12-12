import { screen, waitFor, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { afterEach, describe, expect, it, vi } from 'vitest'
import type {
  BonusFinanceImportInput,
  BonusFinanceImportResult,
  BonusGroup,
  BonusMonth,
  BonusOptions,
  BonusRow,
  BonusSheet,
  BonusStaff,
  BonusStaffInput,
} from '../../api/bonus'
import { Permissions } from '../../auth/permissions'
import { choose, dialogTitled, lastCall } from '../../test/equipmentFixtures'
import { baseRoutes, departments, session } from '../../test/fixtures'
import { mockApi, noContent, problem } from '../../test/mockApi'
import { renderApp } from '../../test/renderApp'

// Dữ liệu giả lập cho test (không phải dữ liệu thật).
const XLSX = 'application/vnd.openxmlformats-officedocument.spreadsheetml.sheet'
const base = '/api/v1/attendance/bonus'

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

const directorSession = () =>
  session({
    id: 'u-gd',
    userName: 'giamdoc',
    fullName: 'Giám đốc (giả lập)',
    title: 'Giám đốc',
    roles: [{ id: 'r-gd', code: 'DIRECTOR', name: 'Ban Giám đốc' }],
    permissions: [Permissions.AttendanceSelf, Permissions.AttendanceOverview],
  })

const options = (canManage = true): BonusOptions => ({ year: 2026, month: 12, periodStartDay: 1, canManage })

const row = (overrides: Partial<BonusRow> = {}): BonusRow => ({
  id: 'row-b',
  number: 1,
  userId: 'u-b',
  fullName: 'Điều dưỡng B (giả lập)',
  departmentId: 'd-noi',
  departmentName: 'Khoa Nội tổng hợp',
  employeeCode: 'NV002',
  financeCode: 'TC002',
  rate: 1,
  autoRate: 1,
  rateNote: null,
  excludedDays: 0,
  autoExcludedDays: 0,
  excludedReason: null,
  note: null,
  autoNote: null,
  noteEdited: false,
  fullPeriod: false,
  hiredOn: null,
  leftOn: null,
  editedByName: null,
  editedAtUtc: null,
  ...overrides,
})

const rows = (): BonusRow[] => [
  row(),
  row({
    id: 'row-c',
    number: 2,
    userId: 'u-c',
    fullName: 'Hộ lý C (giả lập)',
    employeeCode: 'NV003',
    financeCode: null,
    excludedDays: 1.5,
    autoExcludedDays: 1.5,
    note: 'Nghỉ không lương 1,5 ngày',
    autoNote: 'Nghỉ không lương 1,5 ngày',
  }),
  row({
    id: 'row-d',
    number: 3,
    userId: 'u-d',
    fullName: 'Bác sĩ D (giả lập)',
    employeeCode: 'NV004',
    financeCode: 'TC004',
    rate: 0.5,
    autoRate: 0.5,
    fullPeriod: true,
    note: 'Nghỉ thai sản cả kỳ',
    autoNote: 'Nghỉ thai sản cả kỳ',
  }),
]

const sheet = (list: BonusRow[], overrides: Partial<BonusSheet> = {}): BonusSheet => ({
  id: 'sheet-12',
  year: 2026,
  month: 12,
  fromDate: '2026-12-01',
  toDate: '2026-12-31',
  status: 'Draft',
  createdByName: 'Phòng TCCB (giả lập)',
  createdAtUtc: '2027-01-04T01:00:00Z',
  builtByName: 'Phòng TCCB (giả lập)',
  builtAtUtc: '2027-01-04T01:00:00Z',
  lockedByName: null,
  lockedAtUtc: null,
  unlockedByName: null,
  unlockedAtUtc: null,
  unlockReason: null,
  pages: [
    {
      page: 'Th1',
      groups: [{ groupId: 'g-ls', groupName: 'Khối lâm sàng (giả lập)', rows: list }],
      summary: {
        people: list.length,
        rates: [
          { rate: 1, people: list.filter((r) => r.rate === 1).length },
          { rate: 0.5, people: list.filter((r) => r.rate === 0.5).length },
        ],
        peopleWithExcludedDays: list.filter((r) => r.excludedDays > 0).length,
        excludedDays: list.reduce((sum, r) => sum + r.excludedDays, 0),
        hired: 0,
        left: 0,
      },
    },
    {
      page: 'Th2',
      groups: [
        {
          groupId: 'g-hd',
          groupName: 'Nhân viên hợp đồng (giả lập)',
          rows: [
            row({
              id: 'row-e',
              userId: 'u-e',
              fullName: 'Bác sĩ hợp đồng E (giả lập)',
              employeeCode: 'NV005',
              financeCode: 'TC005',
              rate: 0.7,
              autoRate: 0.7,
              note: 'Mới vào làm từ 10/12/2026',
              autoNote: 'Mới vào làm từ 10/12/2026',
              hiredOn: '2026-12-10',
            }),
          ],
        },
      ],
      summary: { people: 1, rates: [{ rate: 0.7, people: 1 }], peopleWithExcludedDays: 0, excludedDays: 0, hired: 1, left: 0 },
    },
  ],
  ...overrides,
})

const monthData = (overrides: Partial<BonusMonth> = {}): BonusMonth => ({
  year: 2026,
  month: 12,
  fromDate: '2026-12-01',
  toDate: '2026-12-31',
  canManage: true,
  pending: [],
  changed: [],
  sheet: null,
  ...overrides,
})

const groups: BonusGroup[] = [
  {
    id: 'g-ls',
    name: 'Khối lâm sàng (giả lập)',
    page: 'Th1',
    sortOrder: 10,
    isActive: true,
    departments: [{ departmentId: 'd-noi', departmentName: 'Khoa Nội tổng hợp' }],
    peopleCount: 0,
  },
  { id: 'g-hd', name: 'Nhân viên hợp đồng (giả lập)', page: 'Th2', sortOrder: 20, isActive: true, departments: [], peopleCount: 1 },
]

const staff: BonusStaff[] = [
  {
    userId: 'u-b',
    fullName: 'Điều dưỡng B (giả lập)',
    title: 'Điều dưỡng',
    departmentId: 'd-noi',
    departmentName: 'Khoa Nội tổng hợp',
    isActive: true,
    employeeCode: 'NV002',
    hireDate: '2020-03-01',
    financeCode: 'TC002',
    bonusRate: 1,
    terminationDate: null,
    bonusGroupId: null,
    bonusGroupName: null,
  },
  {
    userId: 'u-c',
    fullName: 'Hộ lý C (giả lập)',
    title: null,
    departmentId: 'd-noi',
    departmentName: 'Khoa Nội tổng hợp',
    isActive: true,
    employeeCode: 'NV003',
    hireDate: null,
    financeCode: null,
    bonusRate: 1,
    terminationDate: null,
    bonusGroupId: null,
    bonusGroupName: null,
  },
  {
    userId: 'u-e',
    fullName: 'Bác sĩ hợp đồng E (giả lập)',
    title: 'Bác sĩ',
    departmentId: 'd-kkb',
    departmentName: 'Khoa Khám bệnh',
    isActive: true,
    employeeCode: 'NV005',
    hireDate: '2026-12-10',
    financeCode: 'TC005',
    bonusRate: 0.7,
    terminationDate: null,
    bonusGroupId: 'g-hd',
    bonusGroupName: 'Nhân viên hợp đồng (giả lập)',
  },
]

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
const rowOf = (text: string, container: HTMLElement = document.body) => within(container).getAllByText(text)[0].closest('tr') as HTMLElement
const noDialog = () => waitFor(() => expect(screen.queryByRole('dialog')).not.toBeInTheDocument())

describe('Thu nhập tăng thêm', () => {
  afterEach(() => {
    vi.restoreAllMocks()
  })

  it('còn khoa/phòng chưa được duyệt bảng chấm công thì chưa lập được', { timeout: 30_000 }, async () => {
    mockApi({
      ...baseRoutes(hrSession()),
      [`GET ${base}/options`]: options(),
      [`GET ${base}/months/2026/11`]: monthData({
        month: 11,
        fromDate: '2026-11-01',
        toDate: '2026-11-30',
        pending: [
          { departmentId: 'd-noi', departmentName: 'Khoa Nội tổng hợp', status: 'Submitted' },
          { departmentId: 'd-kkb', departmentName: 'Khoa Khám bệnh', status: null },
        ],
      }),
    })
    renderApp('/cham-cong/thu-nhap-tang-them?thang=2026-11')

    expect(await screen.findByRole('heading', { name: 'Thu nhập tăng thêm' })).toBeInTheDocument()
    expect(await screen.findByText(/Còn 2 khoa\/phòng chưa có bảng chấm công được Phòng TCCB duyệt/)).toBeInTheDocument()
    expect(screen.getByText('Khoa Nội tổng hợp (đã gửi phòng tccb); Khoa Khám bệnh (chưa tạo bảng)')).toBeInTheDocument()
    expect(screen.getByText('Chưa lập')).toBeInTheDocument()
    expect(screen.getByRole('button', { name: /Lập bảng/ })).toBeDisabled()
    expect(screen.queryByRole('button', { name: /Xuất Excel/ })).not.toBeInTheDocument()
  })

  it('Phòng TCCB lập bảng, sửa dòng (bắt buộc lý do), chốt, xuất file, mở chốt', { timeout: 60_000 }, async () => {
    const user = userEvent.setup()
    const saved = captureDownloads()
    let current = monthData()
    let list = rows()
    let updates = 0
    const { calls } = mockApi({
      ...baseRoutes(hrSession()),
      [`GET ${base}/options`]: options(),
      [`GET ${base}/months/2026/12`]: () => current,
      [`POST ${base}/build`]: () => (current = monthData({ sheet: sheet(list) })),
      [`PUT ${base}/months/2026/12/rows/row-b`]: (call) => {
        updates += 1
        if (updates === 1) {
          return problem(400, 'Dữ liệu không hợp lệ.', { errors: { excludedDays: ['Số ngày không tính TNTT từ 0 đến 31, theo nửa ngày (ví dụ 1,5).'] } })
        }
        const body = call.body as { rate: number; rateNote: string; excludedDays: number; excludedReason: string; note: string }
        list = list.map((r) => (r.id === 'row-b' ? { ...r, ...body, noteEdited: true } : r))
        return (current = monthData({ sheet: sheet(list) }))
      },
      [`POST ${base}/months/2026/12/lock`]: () =>
        (current = monthData({
          sheet: sheet(list, { status: 'Locked', lockedByName: 'Phòng TCCB (giả lập)', lockedAtUtc: '2027-01-05T02:00:00Z' }),
        })),
      [`POST ${base}/months/2026/12/unlock`]: (call) =>
        (current = monthData({
          sheet: sheet(list, {
            unlockedByName: 'Phòng TCCB (giả lập)',
            unlockedAtUtc: '2027-01-06T02:00:00Z',
            unlockReason: (call.body as { reason: string }).reason,
          }),
        })),
      [`GET ${base}/months/2026/12/export`]: (call) =>
        call.search.includes('pdf')
          ? download('thu-nhap-tang-them-2026-12.pdf', 'application/pdf')
          : download('thu-nhap-tang-them-2026-12.xlsx', XLSX),
    })
    renderApp('/cham-cong/thu-nhap-tang-them')

    expect(await screen.findByText(/Tháng này chưa lập bảng thu nhập tăng thêm/)).toBeInTheDocument()
    expect(screen.getByText(/Kỳ chấm công tháng 12\/2026: từ 01\/12\/2026 đến 31\/12\/2026/)).toBeInTheDocument()
    await user.click(screen.getByRole('button', { name: /Lập bảng/ }))
    await waitFor(() => expect(lastCall(calls, 'POST', `${base}/build`)?.body).toEqual({ year: 2026, month: 12 }))

    // Trang TH1: một nhóm, ba người; người nghỉ cả kỳ hưởng 50%, người chưa có Mã TCKT được đánh dấu.
    const th1 = await screen.findByRole('region', { name: 'Khối lâm sàng (giả lập)' })
    expect(within(th1).getByText('Khối lâm sàng (giả lập) (3 người)')).toBeInTheDocument()
    expect(screen.getByText('Đang lập')).toBeInTheDocument()
    expect(within(rowOf('Hộ lý C (giả lập)', th1)).getByText('Chưa có')).toBeInTheDocument()
    expect(within(rowOf('Hộ lý C (giả lập)', th1)).getByText('1,5')).toBeInTheDocument()
    expect(within(rowOf('Bác sĩ D (giả lập)', th1)).getByText('50%')).toBeInTheDocument()
    expect(within(rowOf('Bác sĩ D (giả lập)', th1)).getByText('Nghỉ thai sản cả kỳ')).toBeInTheDocument()
    expect(screen.getByText('Tổng hợp trang TH1')).toBeInTheDocument()
    expect(within(rowOf('Hưởng mức 50%')).getByText('1 người')).toBeInTheDocument()
    expect(screen.getByText('File xuất khi chưa chốt có ghi rõ "bản chưa chốt".')).toBeInTheDocument()

    // Sửa dòng: đổi mức hưởng, số ngày khác số tự tính thì phải ghi lý do; lỗi máy chủ hiện theo ô.
    await user.click(screen.getByRole('button', { name: 'Sửa dòng Điều dưỡng B (giả lập)' }))
    const dialog = await dialogTitled('Sửa dòng: Điều dưỡng B (giả lập)')
    const rate = within(dialog).getByLabelText('Mức hưởng (%)')
    expect(rate).toHaveValue('100')
    await user.clear(rate)
    await user.type(rate, '80')
    const days = within(dialog).getByLabelText('Số ngày không tính thu nhập tăng thêm')
    await user.clear(days)
    await user.type(days, '2')
    await user.click(within(dialog).getByRole('button', { name: 'Lưu' }))
    expect(await within(dialog).findByText('Ghi lý do đổi mức hưởng khác số tự tính.')).toBeInTheDocument()
    expect(within(dialog).getByText('Ghi lý do sửa số ngày khác số tự tính.')).toBeInTheDocument()
    expect(lastCall(calls, 'PUT', `${base}/months/2026/12/rows/row-b`)).toBeUndefined()
    await user.type(within(dialog).getByLabelText('Lý do đổi mức hưởng'), 'Theo quyết định (giả lập)')
    await user.type(within(dialog).getByLabelText('Lý do sửa số ngày'), 'Nghỉ không phép 2 ngày (giả lập)')
    await user.type(within(dialog).getByLabelText('Ghi chú'), '  Ghi chú tay (giả lập)  ')
    await user.click(within(dialog).getByRole('button', { name: 'Lưu' }))
    expect(await within(dialog).findByText('Số ngày không tính TNTT từ 0 đến 31, theo nửa ngày (ví dụ 1,5).')).toBeInTheDocument()
    await user.click(within(dialog).getByRole('button', { name: 'Lưu' }))
    await waitFor(() =>
      expect(lastCall(calls, 'PUT', `${base}/months/2026/12/rows/row-b`)?.body).toEqual({
        rate: 0.8,
        rateNote: 'Theo quyết định (giả lập)',
        excludedDays: 2,
        excludedReason: 'Nghỉ không phép 2 ngày (giả lập)',
        note: 'Ghi chú tay (giả lập)',
      }),
    )
    await noDialog()
    const edited = rowOf('Điều dưỡng B (giả lập)', await screen.findByRole('region', { name: 'Khối lâm sàng (giả lập)' }))
    await waitFor(() => expect(within(edited).getByText('80%')).toBeInTheDocument())
    expect(within(edited).getAllByText('đã sửa')).toHaveLength(3)

    // Trang TH2.
    await user.click(screen.getByText('TH2 (1 người)'))
    const th2 = await screen.findByRole('region', { name: 'Nhân viên hợp đồng (giả lập)' })
    expect(within(rowOf('Bác sĩ hợp đồng E (giả lập)', th2)).getByText('70%')).toBeInTheDocument()
    expect(within(rowOf('Mới vào làm trong kỳ')).getByText('1 người')).toBeInTheDocument()

    // Chốt: không còn nút sửa, lập lại; xuất Excel, in PDF.
    await user.click(screen.getByRole('button', { name: /Chốt bảng/ }))
    await user.click(within(await popconfirm('Chốt bảng tháng 12/2026?')).getByRole('button', { name: 'Chốt' }))
    await waitFor(() => expect(lastCall(calls, 'POST', `${base}/months/2026/12/lock`)).toBeDefined())
    expect(await screen.findByText('Đã chốt')).toBeInTheDocument()
    await waitFor(() => expect(screen.queryByRole('button', { name: /Sửa dòng/ })).not.toBeInTheDocument())
    expect(screen.queryByRole('button', { name: /Lập lại/ })).not.toBeInTheDocument()
    expect(screen.queryByRole('button', { name: /Chốt bảng/ })).not.toBeInTheDocument()
    await user.click(screen.getByRole('button', { name: /Xuất Excel/ }))
    await waitFor(() => expect(saved).toContain('thu-nhap-tang-them-2026-12.xlsx'))
    expect(lastCall(calls, 'GET', `${base}/months/2026/12/export`)?.search).toBe('?format=xlsx')
    await user.click(screen.getByRole('button', { name: /In PDF/ }))
    await waitFor(() => expect(saved).toContain('thu-nhap-tang-them-2026-12.pdf'))
    expect(lastCall(calls, 'GET', `${base}/months/2026/12/export`)?.search).toBe('?format=pdf')

    // Mở chốt phải ghi lý do.
    await user.click(screen.getByRole('button', { name: /Mở chốt/ }))
    const unlock = await dialogTitled('Mở chốt bảng thu nhập tăng thêm')
    await user.click(within(unlock).getByRole('button', { name: 'Mở chốt' }))
    expect(await within(unlock).findByText('Ghi lý do mở chốt.')).toBeInTheDocument()
    await user.type(within(unlock).getByLabelText('Lý do mở chốt'), 'Bổ sung bảng chấm công (giả lập)')
    await user.click(within(unlock).getByRole('button', { name: 'Mở chốt' }))
    await waitFor(() =>
      expect(lastCall(calls, 'POST', `${base}/months/2026/12/unlock`)?.body).toEqual({ reason: 'Bổ sung bảng chấm công (giả lập)' }),
    )
    expect(await screen.findByText(/Bảng đã được mở chốt.*Lý do: Bổ sung bảng chấm công \(giả lập\)/)).toBeInTheDocument()
    expect(await screen.findByRole('button', { name: /Lập lại/ })).toBeEnabled()
  })

  it('bảng chấm công được duyệt sau lần lập: phải lập lại rồi mới chốt', { timeout: 30_000 }, async () => {
    const user = userEvent.setup()
    let current = monthData({
      sheet: sheet(rows()),
      changed: [{ departmentId: 'd-noi', departmentName: 'Khoa Nội tổng hợp', status: 'Approved' }],
    })
    const { calls } = mockApi({
      ...baseRoutes(hrSession()),
      [`GET ${base}/options`]: options(),
      [`GET ${base}/months/2026/12`]: () => current,
      [`POST ${base}/build`]: () => (current = monthData({ sheet: sheet(rows()) })),
    })
    renderApp('/cham-cong/thu-nhap-tang-them')

    expect(await screen.findByText(/Bảng chấm công của 1 khoa\/phòng được duyệt sau lần lập gần nhất: bấm Lập lại rồi mới chốt được/)).toBeInTheDocument()
    expect(screen.getByRole('button', { name: /Chốt bảng/ })).toBeDisabled()
    await user.click(screen.getByRole('button', { name: /Lập lại/ }))
    await user.click(within(await popconfirm('Lập lại bảng tháng 12/2026?')).getByRole('button', { name: 'Lập lại' }))
    await waitFor(() => expect(lastCall(calls, 'POST', `${base}/build`)?.body).toEqual({ year: 2026, month: 12 }))
    await waitFor(() => expect(screen.getByRole('button', { name: /Chốt bảng/ })).toBeEnabled())
    expect(screen.queryByText(/được duyệt sau lần lập gần nhất/)).not.toBeInTheDocument()
  })

  it('Ban Giám đốc chỉ xem và xuất file', { timeout: 30_000 }, async () => {
    const user = userEvent.setup()
    mockApi({
      ...baseRoutes(directorSession()),
      [`GET ${base}/options`]: options(false),
      [`GET ${base}/months/2026/12`]: monthData({ canManage: false, sheet: sheet(rows()) }),
      [`GET ${base}/staff`]: staff,
      [`GET ${base}/groups`]: groups,
    })
    renderApp('/cham-cong/thu-nhap-tang-them')

    expect(await screen.findByText(/Ban Giám đốc xem và xuất file/)).toBeInTheDocument()
    expect(await screen.findByRole('region', { name: 'Khối lâm sàng (giả lập)' })).toBeInTheDocument()
    expect(screen.getByRole('button', { name: /Xuất Excel/ })).toBeInTheDocument()
    expect(screen.getByRole('button', { name: /In PDF/ })).toBeInTheDocument()
    for (const name of [/Lập lại/, /Chốt bảng/, /Mở chốt/, /Sửa dòng/]) {
      expect(screen.queryByRole('button', { name })).not.toBeInTheDocument()
    }

    await user.click(screen.getByRole('tab', { name: 'Nhân viên' }))
    expect(await screen.findByText('Hộ lý C (giả lập)')).toBeInTheDocument()
    expect(screen.queryByRole('button', { name: /Nhập Mã TCKT từ Excel/ })).not.toBeInTheDocument()
    expect(screen.queryByRole('button', { name: /Sửa hồ sơ/ })).not.toBeInTheDocument()

    await user.click(screen.getByRole('tab', { name: 'Nhóm' }))
    expect(await screen.findByText('Khối lâm sàng (giả lập)')).toBeInTheDocument()
    expect(screen.queryByRole('button', { name: /Thêm nhóm/ })).not.toBeInTheDocument()
    expect(screen.queryByRole('button', { name: /Sửa nhóm/ })).not.toBeInTheDocument()
  })

  it('thẻ Nhân viên: lọc, sửa hồ sơ, nhập Mã TCKT từ Excel (kiểm tra trước, nhập sau)', { timeout: 60_000 }, async () => {
    const user = userEvent.setup({ applyAccept: false })
    let attempts = 0
    const importResult = (overrides: Partial<BonusFinanceImportResult>): BonusFinanceImportResult => ({
      imported: false,
      rowCount: 2,
      errors: [],
      rows: [],
      ...overrides,
    })
    const { calls } = mockApi({
      ...baseRoutes(hrSession()),
      [`GET ${base}/options`]: options(),
      [`GET ${base}/staff`]: staff,
      [`GET ${base}/groups`]: groups,
      [`PUT ${base}/staff/u-c`]: (call) => {
        attempts += 1
        return attempts === 1
          ? problem(400, 'Dữ liệu không hợp lệ.', { errors: { financeCode: ['Mã TCKT TC002 đang là của Điều dưỡng B (giả lập).'] } })
          : { ...staff[1], ...(call.body as BonusStaffInput) }
      },
      [`POST ${base}/staff/finance-codes/import`]: (call) => {
        const body = call.body as BonusFinanceImportInput
        if (body.fileName === 'ma-tckt-loi.xlsx') {
          return importResult({ errors: [{ row: 3, message: 'Không tìm thấy nhân viên có mã NV999.' }] })
        }
        return importResult({
          imported: body.commit,
          rows: [{ row: 2, employeeCode: 'NV003', fullName: 'Hộ lý C (giả lập)', oldFinanceCode: null, financeCode: 'TC003' }],
        })
      },
    })
    renderApp('/cham-cong/thu-nhap-tang-them?tab=nhan-vien')

    expect(await screen.findByText('Bác sĩ hợp đồng E (giả lập)')).toBeInTheDocument()
    expect(within(rowOf('Bác sĩ hợp đồng E (giả lập)')).getByText('70%')).toBeInTheDocument()
    expect(within(rowOf('Bác sĩ hợp đồng E (giả lập)')).getByText('Nhân viên hợp đồng (giả lập)')).toBeInTheDocument()
    expect(within(rowOf('Điều dưỡng B (giả lập)')).getByText('Theo khoa/phòng')).toBeInTheDocument()

    // Lọc: người chưa có Mã TCKT, khoa/phòng, tìm theo mã.
    await user.click(screen.getByLabelText('Chỉ người chưa có Mã TCKT (1)'))
    await waitFor(() => expect(screen.queryByText('Điều dưỡng B (giả lập)')).not.toBeInTheDocument())
    expect(screen.getByText('Hộ lý C (giả lập)')).toBeInTheDocument()
    await user.click(screen.getByLabelText('Chỉ người chưa có Mã TCKT (1)'))
    await user.type(screen.getByLabelText('Tìm nhân viên'), 'tc005')
    await waitFor(() => expect(screen.queryByText('Hộ lý C (giả lập)')).not.toBeInTheDocument())
    expect(screen.getByText('Bác sĩ hợp đồng E (giả lập)')).toBeInTheDocument()
    await user.clear(screen.getByLabelText('Tìm nhân viên'))
    await choose(user, document.body, 'Lọc khoa/phòng', 'Khoa Nội tổng hợp')
    await waitFor(() => expect(screen.queryByText('Bác sĩ hợp đồng E (giả lập)')).not.toBeInTheDocument())

    // Sửa hồ sơ: lỗi máy chủ theo ô, lưu lại được.
    await user.click(screen.getByRole('button', { name: 'Sửa hồ sơ Hộ lý C (giả lập)' }))
    const dialog = await dialogTitled('Thu nhập tăng thêm: Hộ lý C (giả lập)')
    const code = within(dialog).getByLabelText('Mã TCKT')
    await user.type(code, 'TC002')
    await user.click(within(dialog).getByRole('button', { name: 'Lưu' }))
    expect(await within(dialog).findByText('Mã TCKT TC002 đang là của Điều dưỡng B (giả lập).')).toBeInTheDocument()
    await user.clear(code)
    await user.type(code, 'TC003')
    const rate = within(dialog).getByLabelText('Mức hưởng mặc định (%)')
    await user.clear(rate)
    await user.type(rate, '70')
    await user.type(within(dialog).getByLabelText('Ngày nghỉ việc'), '15/12/2026{Enter}')
    await choose(user, dialog, 'Nhóm riêng', 'Nhân viên hợp đồng (giả lập) (TH2)')
    await user.click(within(dialog).getByRole('button', { name: 'Lưu' }))
    await waitFor(() =>
      expect(lastCall(calls, 'PUT', `${base}/staff/u-c`)?.body).toEqual({
        financeCode: 'TC003',
        bonusRate: 0.7,
        terminationDate: '2026-12-15',
        bonusGroupId: 'g-hd',
      }),
    )
    await noDialog()

    // Nhập Excel: sai loại file, file có lỗi theo dòng, file hợp lệ thì xem trước rồi nhập.
    await user.click(screen.getByRole('button', { name: /Nhập Mã TCKT từ Excel/ }))
    const importing = await dialogTitled('Nhập Mã TCKT từ Excel')
    const fileInput = within(importing).getByLabelText('Chọn file Excel')
    await user.upload(fileInput, new File(['cu'], 'ma-tckt-cu.xls', { type: 'application/vnd.ms-excel' }))
    expect(await within(importing).findByText(/Chọn file Excel dạng \.xlsx/)).toBeInTheDocument()
    await user.upload(fileInput, new File(['PK-gia-lap'], 'ma-tckt-loi.xlsx', { type: XLSX }))
    expect(await within(importing).findByText(/File có lỗi ở 1 dòng \(trên 2 dòng\); chưa nhập dòng nào/)).toBeInTheDocument()
    expect(within(importing).getByText('Không tìm thấy nhân viên có mã NV999.')).toBeInTheDocument()
    expect(within(importing).getByRole('button', { name: 'Nhập' })).toBeDisabled()
    await user.upload(fileInput, new File(['PK-gia-lap'], 'ma-tckt.xlsx', { type: XLSX }))
    expect(await within(importing).findByText(/File hợp lệ: 1 người/)).toBeInTheDocument()
    expect(within(rowOf('NV003', importing)).getByText('TC003')).toBeInTheDocument()
    const checked = lastCall(calls, 'POST', `${base}/staff/finance-codes/import`)?.body as BonusFinanceImportInput
    expect(checked.commit).toBe(false)
    expect(checked.fileName).toBe('ma-tckt.xlsx')
    expect(checked.contentBase64).toMatch(/^data:/)
    await user.click(within(importing).getByRole('button', { name: 'Nhập 1 mã' }))
    await waitFor(() => expect(lastCall(calls, 'POST', `${base}/staff/finance-codes/import`)?.body).toMatchObject({ commit: true }))
    await noDialog()
  })

  it('thẻ Nhóm: thêm, sửa, xóa nhóm', { timeout: 60_000 }, async () => {
    const user = userEvent.setup()
    const { calls } = mockApi({
      ...baseRoutes(hrSession()),
      [`GET ${base}/options`]: options(),
      [`GET ${base}/groups`]: groups,
      'GET /api/v1/departments': departments.filter((d) => d.isActive),
      [`POST ${base}/groups`]: (call) => ({ id: 'g-moi', peopleCount: 0, departments: [], ...(call.body as object) }),
      [`PUT ${base}/groups/g-hd`]: (call) => ({ ...groups[1], ...(call.body as object), departments: [] }),
      [`DELETE ${base}/groups/g-hd`]: () =>
        problem(422, '1 người đang có nhóm riêng là nhóm này: đổi nhóm của họ ở thẻ Nhân viên trước khi xóa, hoặc bỏ chọn Đang dùng.'),
      [`DELETE ${base}/groups/g-ls`]: () => noContent(),
    })
    renderApp('/cham-cong/thu-nhap-tang-them?tab=nhom')

    const clinical = (await screen.findByText('Khối lâm sàng (giả lập)')).closest('tr') as HTMLElement
    expect(within(clinical).getByText('TH1')).toBeInTheDocument()
    expect(within(clinical).getByText('Khoa Nội tổng hợp')).toBeInTheDocument()

    // Thêm nhóm: khoa đang thuộc nhóm khác không chọn được.
    await user.click(screen.getByRole('button', { name: /Thêm nhóm/ }))
    const adding = await dialogTitled('Thêm nhóm')
    await user.click(within(adding).getByRole('button', { name: 'Lưu' }))
    expect(await within(adding).findByText('Nhập tên nhóm.')).toBeInTheDocument()
    await user.type(within(adding).getByLabelText('Tên nhóm'), 'Khối cận lâm sàng (giả lập)')
    await user.click(within(adding).getByLabelText('TH2'))
    await user.click(within(adding).getByLabelText('Khoa/phòng mặc định'))
    expect(await screen.findByTitle('Khoa Nội tổng hợp (đang thuộc nhóm Khối lâm sàng (giả lập))')).toHaveAttribute('aria-disabled', 'true')
    await user.click(screen.getByTitle('Khoa Khám bệnh'))
    await user.click(within(adding).getByRole('button', { name: 'Lưu' }))
    await waitFor(() =>
      expect(lastCall(calls, 'POST', `${base}/groups`)?.body).toEqual({
        name: 'Khối cận lâm sàng (giả lập)',
        page: 'Th2',
        sortOrder: 30,
        departmentIds: ['d-kkb'],
        isActive: true,
      }),
    )
    await noDialog()

    // Sửa nhóm: ngưng dùng.
    await user.click(screen.getByRole('button', { name: 'Sửa nhóm Nhân viên hợp đồng (giả lập)' }))
    const editing = await dialogTitled('Sửa nhóm Nhân viên hợp đồng (giả lập)')
    await user.click(within(editing).getByLabelText('Đang dùng'))
    await user.click(within(editing).getByRole('button', { name: 'Lưu' }))
    await waitFor(() =>
      expect(lastCall(calls, 'PUT', `${base}/groups/g-hd`)?.body).toEqual({
        name: 'Nhân viên hợp đồng (giả lập)',
        page: 'Th2',
        sortOrder: 20,
        departmentIds: [],
        isActive: false,
      }),
    )
    await noDialog()

    // Xóa: nhóm còn người chọn làm nhóm riêng thì máy chủ từ chối, hiện câu báo.
    await user.click(screen.getByRole('button', { name: 'Xóa nhóm Nhân viên hợp đồng (giả lập)' }))
    await user.click(within(await popconfirm('Xóa nhóm Nhân viên hợp đồng (giả lập)?')).getByRole('button', { name: 'Xóa' }))
    expect(await screen.findByText(/1 người đang có nhóm riêng là nhóm này/)).toBeInTheDocument()
    await user.click(screen.getByRole('button', { name: 'Xóa nhóm Khối lâm sàng (giả lập)' }))
    await user.click(within(await popconfirm('Xóa nhóm Khối lâm sàng (giả lập)?')).getByRole('button', { name: 'Xóa' }))
    await waitFor(() => expect(lastCall(calls, 'DELETE', `${base}/groups/g-ls`)).toBeDefined())
    expect(await screen.findByText('Đã xóa nhóm.')).toBeInTheDocument()
  })
})
