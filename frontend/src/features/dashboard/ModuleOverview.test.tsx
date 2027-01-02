import { screen, waitFor, within } from '@testing-library/react'
import dayjs from 'dayjs'
import { describe, expect, it } from 'vitest'
import type { EmrAutoStatus, EmrSummary } from '../../api/emr'
import { filterNavItems, flattenNavItems, navItems } from '../../app/navigation'
import { Permissions, hasAnyPermission } from '../../auth/permissions'
import { adminSession, baseRoutes, session } from '../../test/fixtures'
import { mockApi, problem, type ApiCall } from '../../test/mockApi'
import { renderApp } from '../../test/renderApp'
import { OVERVIEW_SECTIONS } from './overviewSections'

// Dữ liệu giả lập.
const today = dayjs().format('YYYY-MM-DD')
const month = dayjs().format('YYYY-MM')
const total = (totalCount: number) => ({ items: [], page: 1, pageSize: 1, totalCount, totalPages: totalCount })
const param = (call: ApiCall, name: string) => new URLSearchParams(call.search).get(name)

const routes = {
  'GET /api/v1/dashboard': {
    drafts: 3,
    pendingSignature: 2,
    completedToday: 5,
    revokedLast30Days: 1,
    awaitingMyConfirmation: { total: 0, items: [] },
    myOpenForms: { total: 0, items: [] },
    last14Days: [],
  },
  'GET /api/v1/outpatient-assessments': (call: ApiCall) =>
    total(param(call, 'from') ? (param(call, 'status') === 'Completed' ? 6 : 9) : 4),
  'GET /api/v1/sample-registrations': (call: ApiCall) =>
    total(param(call, 'state') === 'Pending' ? 7 : param(call, 'state') === 'Expired' ? 1 : 8),
  'GET /api/v1/nursing-reports/dashboard': {
    from: today,
    to: today,
    reportingCount: 12,
    days: [{ date: today, submitted: 10, values: { currentPatients: 345 }, patientChange: null, beds: null, bedPatients: null, issueDepartments: 2, incidents: 0 }],
    departments: [],
    checks: [],
  },
  'GET /api/v1/qc/dashboard': {
    month,
    today,
    totals: {
      departments: 2,
      meters: 3,
      figures: { requiredDays: 60, recordedDays: 55, missingDays: 5, lateDays: 0, failedDays: 4, repeatPassedDays: 3, repeatFailedDays: 0, notRepeatedDays: 1, reviewedDays: 40, daysToReview: 15 },
      books: { open: 3, returned: 0, submitted: 0, confirmed: 0, notOpened: 0 },
    },
    departments: [],
    trend: [],
    alerts: { currentMonth: month, lots: [], lotShortages: [], metersWithoutBook: [], pendingBooks: [] },
  },
  'GET /api/v1/critical-results/alerts': {
    serverTimeUtc: new Date().toISOString(),
    settings: { warnMinutes: 5, pollSeconds: 15, soundEnabled: false, soundRepeatSeconds: 10, flashEnabled: false, flashPeriodMs: 1000 },
    receivingDepartmentNames: ['Toàn viện'],
    awaitingAcknowledgement: [],
    awaitingAction: [],
    recentlyCompleted: [],
    todayReceived: 11,
    todayActedOnTime: 9,
    todayActed: 10,
    awaitingNotification: 2,
    overdueNotification: 1,
  },
  'GET /api/v1/equipment/dashboard': {
    assets: 1250,
    repairsOpen: 6,
    repairsOverdue: 2,
    maintenanceOverdue: 3,
    inspections: { overdue: 4, due: 0, dueSoon: 0, failed: 0, missing: 0, active: 9, warnDays: 60, dueDays: 30 },
  },
  'GET /api/v1/attendance/dashboard': {
    totals: { staff: 100, required: 90, present: 80, late: 5, early: 0, excused: 4, missing: 6, notDueYet: 0, rate: 93 },
  },
  'GET /api/v1/leave/requests/counts': { awaitingMe: 3 },
  'GET /api/v1/leave/me': { balance: { remainingDays: 7.5 }, requests: [], canRequest: true },
  'GET /api/v1/overtime/requests/pending': [{}, {}],
  'GET /api/v1/duty/counts': { swapsToAnswer: 1, swapsToApprove: 2, rostersToApprove: 1 },
  'GET /api/v1/meetings/counts': {
    pendingInvitations: 2, today: 1, changed: 0, substitutesToDecide: 0, roomsRejected: 0, roomRequests: 5,
    tasksToDo: 3, tasksToConfirm: 0, minutesToApprove: 0, attendanceToLock: 0,
  },
  'GET /api/v1/signing-times': [{ canDecide: true }, { canDecide: false }],
  'GET /api/v1/documents/summary': { todo: 4, canAssign: false, canIssue: false, canSeeAll: false },
}

const emrFeatures = { his: false, smartCa: false, patientSource: false, departmentsFromHis: false, emrFiling: true }
const emrSummary = (overrides: Partial<EmrSummary> = {}): EmrSummary => ({
  target: 'Test',
  enabled: true,
  auto: null,
  from: today,
  to: today,
  days: [],
  removals: 0,
  ...overrides,
})

const card = (label: string) => screen.findByRole('group', { name: `Tổng quan ${label}` })
const cardNames = () => screen.getAllByRole('group', { name: /^Tổng quan / }).map((c) => c.getAttribute('aria-label')!.replace('Tổng quan ', ''))
const value = (box: HTMLElement, label: string) => within(box).getByText(label).closest('.ant-statistic')!.querySelector('.ant-statistic-content')
const expectFigures = async (label: string, figures: Record<string, string>) => {
  const box = await card(label)
  for (const [name, text] of Object.entries(figures)) {
    await waitFor(() => expect(value(box, name)).toHaveTextContent(new RegExp(`^${text}$`)))
  }
}

describe('Tổng quan các chức năng (quyết định 143)', () => {
  it('mọi chức năng trên menu đều có trên trang Tổng quan, đúng thứ tự menu', () => {
    // Thêm nhóm menu mới mà chưa có số liệu tổng quan thì test này báo để bổ sung.
    const modules = navItems.filter((item) => item.section !== 'system' && item.path !== '/').map((item) => item.path)

    // Nhóm Ngoại trú có nhiều thẻ, mỗi thẻ mang tên một mục trong nhóm (quyết định 176).
    const groupOf = (path: string) => navItems.find((item) => item.path === path || item.children?.some((c) => c.path === path))!.path
    expect([...new Set(OVERVIEW_SECTIONS.map((s) => groupOf(s.navPath)))]).toEqual(modules)
  })

  it('quyền nào thấy thẻ thì cũng thấy chức năng đó trên menu và mở được một trang từ thẻ', () => {
    for (const section of OVERVIEW_SECTIONS) {
      for (const permission of [section.permission].flat()) {
        const visible = filterNavItems(navItems, (p) => p === permission, section.feature && { [section.feature]: true })
        const pages = flattenNavItems(visible).map((item) => item.path)

        expect([...visible, ...flattenNavItems(visible)].map((item) => item.path), `${section.navPath} ${permission}`).toContain(section.navPath)
        expect(section.links.some((path) => pages.includes(path)), `${section.navPath} ${permission}`).toBe(true)
      }
    }
  })

  it('tài khoản đủ quyền thấy số liệu của mọi chức năng', async () => {
    mockApi({ ...baseRoutes(adminSession()), ...routes })
    renderApp('/')

    await expectFigures('Phiếu đăng ký khám bệnh ngoại trú', { 'Phiếu nháp': '3', 'Chờ ký': '2', 'Hoàn tất hôm nay': '5', 'Thu hồi 30 ngày qua': '1' })
    await expectFigures('Duyệt thời gian ký', { 'Chờ tôi duyệt': '1', 'Đang chờ duyệt': '2' })
    await expectFigures('Nhận định ban đầu', { 'Phiếu nháp': '4', 'Lập hôm nay': '9', 'Lập hôm nay, đã hoàn tất': '6' })
    await expectFigures('Gửi mẫu CLS', { 'Chờ nhận mẫu': '7', 'Quá hạn nhận mẫu': '1', 'Phiếu lập hôm nay': '8' })
    await expectFigures('Báo cáo điều dưỡng', { 'Khoa đã gửi hôm nay': '10/12', 'Số NB hiện tại': '345', 'Khoa có nội dung không ổn': '2' })
    await expectFigures('Nội kiểm đường huyết', { 'Ngày đã ghi / phải ghi': '55/60', 'Ngày không đạt': '4', 'Không đạt chưa chạy lại': '1', 'Ngày chờ xem xét': '15' })
    await expectFigures('Kết quả nguy cấp', { 'Chờ khoa xác nhận nhận': '0', 'Đã báo hôm nay': '11', 'Chưa báo khoa điều trị': '2', 'Quá hạn báo': '1' })
    await expectFigures('Trang thiết bị', { 'Tài sản': '1\\.250', 'Sửa chữa quá hạn': '2', 'Bảo trì quá hạn': '3', 'Kiểm định, bảo hiểm hết hạn': '4' })
    await expectFigures('Chấm công, nghỉ phép', {
      'Đã vào / phải điểm danh': '80/90',
      'Tỉ lệ có mặt': '93%',
      'Đơn nghỉ phép chờ tôi duyệt': '3',
      'Làm thêm giờ chờ tôi duyệt': '2',
      'Việc lịch trực chờ tôi': '4',
    })
    await expectFigures('Phòng họp', { 'Cuộc họp hôm nay': '1', 'Lời mời chưa trả lời': '2', 'Việc sau họp cần làm': '3', 'Đặt phòng chờ duyệt': '5' })
    await expectFigures('Trình ký văn bản', { 'Hồ sơ chờ tôi xử lý': '4' })
    expect(within(await card('Trang thiết bị')).getByRole('link')).toHaveAttribute('href', '/thiet-bi/dashboard')
  })

  it('quyết định 202: thẻ giấy cam kết nhập viện ngay sau thẻ phiếu ngoại trú, số đếm riêng, mở danh sách nội trú', async () => {
    mockApi({
      ...baseRoutes(session({ permissions: [Permissions.ConsentsRead] })),
      ...routes,
      'GET /api/v1/features': { his: false, smartCa: false, patientSource: false, departmentsFromHis: false, inpatientForms: true },
      'GET /api/v1/dashboard/inpatient': { drafts: 13, pendingSignature: 12, completedToday: 15, revokedLast30Days: 11 },
    })
    renderApp('/')

    await expectFigures('Giấy cam kết nhập viện nội trú', {
      'Phiếu nháp': '13',
      'Chờ ký': '12',
      'Hoàn tất hôm nay': '15',
      'Thu hồi 30 ngày qua': '11',
    })
    await expectFigures('Phiếu đăng ký khám bệnh ngoại trú', { 'Phiếu nháp': '3', 'Chờ ký': '2', 'Hoàn tất hôm nay': '5', 'Thu hồi 30 ngày qua': '1' })
    expect(cardNames()).toEqual(['Phiếu đăng ký khám bệnh ngoại trú', 'Giấy cam kết nhập viện nội trú', 'Phòng họp'])
    expect(within(await card('Giấy cam kết nhập viện nội trú')).getByRole('link')).toHaveAttribute('href', '/phieu-nhap-vien')
  })

  it.each([
    ['máy chủ chưa có mẫu giấy cam kết nhập viện', [Permissions.ConsentsRead], undefined, ['Phiếu đăng ký khám bệnh ngoại trú', 'Phòng họp']],
    ['tài khoản không được xem phiếu', [Permissions.EquipmentReport], true, ['Trang thiết bị', 'Phòng họp']],
  ])('quyết định 202: %s thì không có thẻ, không xin số đếm giấy cam kết nhập viện', async (_, permissions, inpatientForms, names) => {
    const { calls } = mockApi({
      ...baseRoutes(session({ permissions })),
      ...routes,
      'GET /api/v1/features': { his: false, smartCa: false, patientSource: false, departmentsFromHis: false, inpatientForms },
    })
    const { queryClient } = renderApp('/')

    await waitFor(() => expect(queryClient.getQueryData(['features'])).toBeDefined())
    await expectFigures('Phòng họp', { 'Cuộc họp hôm nay': '1' })
    expect(cardNames()).toEqual(names)
    expect(calls.map((c) => c.path)).not.toContain('/api/v1/dashboard/inpatient')
  })

  it('quyết định 206: thẻ Đẩy lên HIS cộng số các ngày; bấm vào số thì mở đúng mục của trang', async () => {
    const { calls } = mockApi({
      ...baseRoutes(session({ permissions: [Permissions.EmrSend] })),
      ...routes,
      'GET /api/v1/features': emrFeatures,
      'GET /api/v1/emr/summary': emrSummary({
        days: [
          { date: today, signed: 23, sent: 10, waiting: 3, awaitingLink: 2, ready: 1, failed: 1, notReady: 1, skipped: 5 },
          { date: today, signed: 6, sent: 2, waiting: 1, awaitingLink: 1, ready: 1, failed: 0, notReady: 1, skipped: 0 },
        ],
        removals: 2,
      }),
    })
    renderApp('/')

    await expectFigures('Đẩy lên HIS', {
      'Đã lên HIS': '12',
      'Đang chờ': '9',
      Lỗi: '1',
      'Chưa đủ điều kiện': '2',
      'Cần gỡ': '2',
    })
    const box = await card('Đẩy lên HIS')
    const link = (name: string) => within(box).getByRole('link', { name })
    expect(link('Đã lên HIS: 12')).toHaveAttribute('href', '/day-len-his?tab=phieu&xem=sent')
    expect(link('Đang chờ: 9')).toHaveAttribute('href', '/day-len-his?tab=phieu&xem=waiting')
    expect(link('Lỗi: 1')).toHaveAttribute('href', '/day-len-his?tab=phieu&xem=failed')
    expect(link('Chưa đủ điều kiện: 2')).toHaveAttribute('href', '/day-len-his?tab=phieu&xem=notReady')
    expect(link('Cần gỡ: 2')).toHaveAttribute('href', '/day-len-his?tab=can-go')
    expect(link('Xem Đẩy lên HIS')).toHaveAttribute('href', '/day-len-his')
    // Không gửi ngày: máy chủ tự lấy hôm nay.
    expect(calls.find((c) => c.path === '/api/v1/emr/summary')!.search).toBe('')
    expect(within(box).queryByRole('alert')).not.toBeInTheDocument()
  })

  const stopped = (needsFix: boolean, nextTry: string | null = `${today}T09:30:00`): EmrAutoStatus => ({
    startsAtUtc: dayjs(`${today}T00:00:00`).toISOString(),
    waitMinutes: 15,
    lastRunAtUtc: dayjs(`${today}T09:05:00`).toISOString(),
    stopped: {
      sinceUtc: dayjs(`${today}T09:00:00`).toISOString(),
      nextTryAtUtc: nextTry && dayjs(nextTry).toISOString(),
      reason: 'Lý do (giả lập)',
      needsFix,
    },
  })

  it.each<[string, Partial<EmrSummary>, string]>([
    ['HIS không trả lời', { auto: stopped(false) }, 'HIS chưa nhận phiếu, phần mềm tự thử lại từ 09:30.'],
    ['đã tới giờ thử lại', { auto: stopped(false, null) }, 'HIS chưa nhận phiếu, phần mềm tự thử lại khi có phiếu tới lượt.'],
    ['việc tự gửi phải có người sửa', { auto: stopped(true) }, 'Tạm ngừng tự gửi lên HIS. Báo Phòng CNTT kiểm tra.'],
    ['công tắc đang tắt', { enabled: false }, 'Việc đẩy PDF lên HIS đang tắt.'],
  ])('quyết định 206: %s thì thẻ có câu báo', async (_, overrides, text) => {
    mockApi({
      ...baseRoutes(session({ permissions: [Permissions.EmrSend] })),
      ...routes,
      'GET /api/v1/features': emrFeatures,
      'GET /api/v1/emr/summary': emrSummary(overrides),
    })
    renderApp('/')

    expect(await within(await card('Đẩy lên HIS')).findByRole('alert')).toHaveTextContent(text)
  })

  it.each([
    ['máy chủ chưa nối HIS', [Permissions.EmrSend], false],
    ['tài khoản không có quyền đẩy PDF lên HIS', [Permissions.ConsentsRead], true],
  ])('quyết định 206: %s thì không có thẻ Đẩy lên HIS, không xin số liệu', async (_, permissions, emrFiling) => {
    const { calls } = mockApi({
      ...baseRoutes(session({ permissions })),
      ...routes,
      'GET /api/v1/features': { ...emrFeatures, emrFiling },
      'GET /api/v1/emr/summary': emrSummary(),
    })
    const { queryClient } = renderApp('/')

    await waitFor(() => expect(queryClient.getQueryData(['features'])).toBeDefined())
    await expectFigures('Phòng họp', { 'Cuộc họp hôm nay': '1' })
    expect(cardNames()).not.toContain('Đẩy lên HIS')
    expect(calls.map((c) => c.path).filter((path) => path.startsWith('/api/v1/emr'))).toEqual([])
  })

  it('chỉ hiện chức năng tài khoản có quyền, không gọi API của chức năng khác', async () => {
    const { calls } = mockApi({ ...baseRoutes(session({ permissions: [Permissions.EquipmentReport] })), ...routes })
    renderApp('/')

    await expectFigures('Trang thiết bị', { 'Phiếu sửa chữa đang mở': '6' })
    // Phòng họp: mọi nhân viên đều có trên menu (quyết định 95).
    expect(cardNames()).toEqual(['Trang thiết bị', 'Phòng họp'])
    expect(within(await card('Phòng họp')).queryByText('Đặt phòng chờ duyệt')).not.toBeInTheDocument()
    const others = /\/(dashboard|outpatient-assessments|sample-registrations|nursing-reports|qc|critical-results|attendance|leave|overtime|duty|documents)(\/|$)/
    expect(calls.map((c) => c.path).filter((p) => others.test(p) && p !== '/api/v1/equipment/dashboard')).toEqual([])
  })

  it('trong một thẻ cũng chỉ hiện và chỉ tải phần đúng quyền', async () => {
    const { calls } = mockApi({
      ...baseRoutes(session({ permissions: [Permissions.LeaveRequest, Permissions.CriticalRecord] })),
      ...routes,
    })
    renderApp('/')

    await expectFigures('Chấm công, nghỉ phép', { 'Phép năm còn lại của tôi': '7,5( ngày)?' })
    const attendance = await card('Chấm công, nghỉ phép')
    expect(within(attendance).queryByText('Tỉ lệ có mặt')).not.toBeInTheDocument()
    expect(within(attendance).queryByText(/chờ tôi/)).not.toBeInTheDocument()
    expect(within(attendance).getByRole('link')).toHaveAttribute('href', '/nghi-phep/don-cua-toi')
    // Khoa báo: chỉ việc báo của khoa mình.
    await expectFigures('Kết quả nguy cấp', { 'Chưa báo khoa điều trị': '2' })
    expect(within(await card('Kết quả nguy cấp')).queryByText('Chờ xử trí')).not.toBeInTheDocument()
    expect(calls.some((c) => /attendance\/dashboard|requests\/counts|overtime|duty/.test(c.path))).toBe(false)
    expect(calls.filter((c) => c.path.endsWith('/critical-results/alerts')).every((c) => c.search === '')).toBe(true)
  })

  it('người chấm công của khoa: điểm danh khoa mình; người lập báo cáo điều dưỡng: khoa mình đã gửi chưa', async () => {
    const { calls } = mockApi({
      ...baseRoutes(session({ permissions: [Permissions.AttendanceDepartment, Permissions.NursingReportsSubmit] })),
      ...routes,
      'GET /api/v1/nursing-reports/daily': { status: 'Draft', isReportingDepartment: true },
    })
    renderApp('/')

    await expectFigures('Chấm công, nghỉ phép', { 'Đi trễ': '5', 'Chưa điểm danh': '6' })
    expect(await screen.findByText('Điểm danh hôm nay: Khoa Nội tổng hợp.')).toBeInTheDocument()
    expect(calls.find((c) => c.path === '/api/v1/attendance/dashboard')!.search).toBe(`?departmentId=d-noi&date=${today}`)
    await expectFigures('Báo cáo điều dưỡng', { 'Khoa Nội tổng hợp': 'Đang nháp' })
    expect(within(await card('Báo cáo điều dưỡng')).getByRole('link')).toHaveAttribute('href', '/dieu-duong/bao-cao-khoa')
    expect(calls.some((c) => c.path === '/api/v1/nursing-reports/dashboard')).toBe(false)
  })

  it('một chức năng lỗi thì chỉ thẻ đó báo lỗi, các thẻ khác vẫn có số', async () => {
    mockApi({
      ...baseRoutes(session({ permissions: [Permissions.EquipmentReport, Permissions.DocumentsUse] })),
      ...routes,
      'GET /api/v1/equipment/dashboard': () => problem(500, 'Máy chủ gặp lỗi (giả lập).'),
    })
    renderApp('/')

    await expectFigures('Trình ký văn bản', { 'Hồ sơ chờ tôi xử lý': '4' })
    const equipment = await card('Trang thiết bị')
    expect(await within(equipment).findByRole('alert', {}, { timeout: 5000 })).toHaveTextContent('Máy chủ gặp lỗi (giả lập).')
    expect(value(equipment, 'Tài sản')).toHaveTextContent('—')
    expect(within(await card('Trình ký văn bản')).queryByRole('alert')).not.toBeInTheDocument()
  })

  it('tài khoản đơn vị gửi mẫu (người ngoài bệnh viện) không có thẻ nào', () => {
    const sampleUnit = (p: string) => p === Permissions.SamplesRegister

    expect(OVERVIEW_SECTIONS.filter((s) => hasAnyPermission(s.permission, sampleUnit))).toEqual([])
  })
})
