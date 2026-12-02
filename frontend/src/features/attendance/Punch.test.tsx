import { screen, waitFor, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import dayjs from 'dayjs'
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'
import type {
  AttendanceCampus,
  AttendanceDepartmentRule,
  AttendanceDevice,
  AttendanceExplanation,
  AttendancePunchBoard,
  AttendancePunchDay,
  AttendancePunchMe,
  AttendanceStationCode,
} from '../../api/attendance'
import { Permissions } from '../../auth/permissions'
import { choose, dialogTitled, lastCall } from '../../test/equipmentFixtures'
import { baseRoutes, session } from '../../test/fixtures'
import { json, mockApi, problem } from '../../test/mockApi'
import { renderApp } from '../../test/renderApp'
import {
  nextCodeRefreshMs,
  parsePunchQr,
  punchDeviceStore,
  punchQrUrl,
  qrFromParams,
  secondsUntilChange,
  stationQrSize,
  suggestedDeviceName,
} from './punchDevice'

// Dữ liệu giả lập cho test (không phải dữ liệu thật).
const WARD = '0f8fad5b-d9cb-469f-a165-70867728950e'
const CODE = '0123456789abcdef0123'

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
    permissions: [Permissions.AttendanceSelf, Permissions.AttendanceManage],
  })

const stationSession = () =>
  session({
    id: 'u-mh',
    userName: 'manhinh.diemdanh',
    fullName: 'Màn hình điểm danh (giả lập)',
    roles: [{ id: 'r-station', code: 'ATTENDANCE_STATION', name: 'Màn hình điểm danh' }],
    permissions: [Permissions.AttendanceStation],
  })

const punchDay = (overrides: Partial<AttendancePunchDay> = {}): AttendancePunchDay => ({
  date: '2026-10-15',
  status: 'InProgress',
  in: null,
  out: null,
  morningPresent: false,
  afternoonPresent: false,
  lateMinutes: 0,
  earlyMinutes: 0,
  lateBeyondGrace: false,
  earlyBeyondGrace: false,
  lateExplanation: null,
  earlyExplanation: null,
  ...overrides,
})

const device = (overrides: Partial<AttendanceDevice> = {}): AttendanceDevice => ({
  id: 'dv-1',
  userId: 'u-dd',
  fullName: 'Điều dưỡng A (giả lập)',
  departmentName: 'Khoa Nội tổng hợp',
  name: 'Android · Chrome',
  status: 'Approved',
  registeredAtUtc: '2026-10-14T01:00:00Z',
  registeredFromAddress: '192.168.1.20',
  decidedByName: 'Phòng TCCB (giả lập)',
  decisionNote: null,
  decidedAtUtc: '2026-10-14T02:00:00Z',
  ...overrides,
})

const myPunch = (overrides: Partial<AttendancePunchMe> = {}): AttendancePunchMe => ({
  today: '2026-10-15',
  serverTimeUtc: '2026-10-15T00:28:00Z',
  canPunch: true,
  networksConfigured: true,
  insideNetwork: true,
  punchFromDate: '2026-10-12',
  exempt: false,
  device: device(),
  thisDevice: true,
  campusName: 'Cơ sở 1',
  morningStart: '07:30',
  morningEnd: '11:30',
  afternoonStart: '13:30',
  afternoonEnd: '17:00',
  graceMinutes: 5,
  requiredHalves: ['Morning', 'Afternoon'],
  day: punchDay(),
  punches: [],
  ...overrides,
})

const explanation = (overrides: Partial<AttendanceExplanation> = {}): AttendanceExplanation => ({
  id: 'gt-1',
  userId: 'u-dd',
  requestedByName: 'Điều dưỡng A (giả lập)',
  departmentId: 'd-noi',
  departmentName: 'Khoa Nội tổng hợp',
  date: '2026-10-15',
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

const stationCode = (overrides: Partial<AttendanceStationCode> = {}): AttendanceStationCode => ({
  departmentId: WARD,
  departmentName: 'Khoa Nội tổng hợp',
  step: 59_200_000,
  code: CODE,
  expiresAtUtc: '2026-10-15T00:28:30Z',
  serverTimeUtc: '2026-10-15T00:28:12Z',
  stepSeconds: 30,
  ...overrides,
})

describe('Điểm danh: tiện ích', () => {
  afterEach(() => window.localStorage.clear())

  it('đọc mã QR trong địa chỉ trang và nội dung mã quét được; sai dạng thì bỏ qua', () => {
    expect(qrFromParams(new URLSearchParams(`k=${WARD}&s=123&m=${CODE}`))).toEqual({ departmentId: WARD, step: 123, code: CODE })
    expect(qrFromParams(new URLSearchParams(`k=${WARD}&s=123&m=${CODE.toUpperCase()}`))).not.toBeNull()
    expect(qrFromParams(new URLSearchParams(`k=khoa&s=123&m=${CODE}`))).toBeNull()
    expect(qrFromParams(new URLSearchParams(`k=${WARD}&s=0&m=${CODE}`))).toBeNull()
    expect(qrFromParams(new URLSearchParams(`k=${WARD}&s=1.5&m=${CODE}`))).toBeNull()
    expect(qrFromParams(new URLSearchParams(`k=${WARD}&s=123&m=${CODE}0`))).toBeNull()
    // Mã đủ 20 ký tự nhưng không phải số hex (mã giả, gõ tay): bỏ qua, không gửi lên máy chủ.
    expect(qrFromParams(new URLSearchParams(`k=${WARD}&s=123&m=${'z'.repeat(20)}`))).toBeNull()
    expect(qrFromParams(new URLSearchParams(`k=${WARD}&s=123&m=${CODE.slice(0, 19)}%20`))).toBeNull()
    expect(qrFromParams(new URLSearchParams(`k=${WARD}&m=${CODE}`))).toBeNull()
    expect(qrFromParams(new URLSearchParams(''))).toBeNull()
    expect(parsePunchQr(`https://may-chu.test/cham-cong/diem-danh?k=${WARD}&s=9&m=${CODE}`)).toEqual({ departmentId: WARD, step: 9, code: CODE })
    expect(parsePunchQr(`  /cham-cong/diem-danh?k=${WARD}&s=9&m=${CODE}  `)).toEqual({ departmentId: WARD, step: 9, code: CODE })
    expect(parsePunchQr('079123456789|Nguyễn Văn A (giả lập)')).toBeNull()
    expect(parsePunchQr('http://[')).toBeNull()
  })

  it('địa chỉ trong mã QR, giây còn lại, lúc tải lại mã', () => {
    expect(punchQrUrl(stationCode(), 'https://may-chu.test')).toBe(`https://may-chu.test/cham-cong/diem-danh?k=${WARD}&s=59200000&m=${CODE}`)
    expect(secondsUntilChange(stationCode(), 1000, 1000)).toBe(18)
    expect(secondsUntilChange(stationCode(), 1000, 6500)).toBe(13)
    expect(secondsUntilChange(stationCode(), 1000, 60_000)).toBe(0)
    expect(nextCodeRefreshMs(undefined)).toBe(5000)
    expect(nextCodeRefreshMs(stationCode())).toBe(18_300)
    expect(nextCodeRefreshMs(stationCode({ serverTimeUtc: '2026-10-15T00:28:30Z' }))).toBe(1000)
    expect(nextCodeRefreshMs(stationCode({ serverTimeUtc: '2026-10-15T00:27:00Z' }))).toBe(30_300)
    // Mã QR vừa chiều ngang và chiều cao còn lại sau các dòng chữ: TV 1920×1080, máy tính bảng nằm ngang, điện thoại dựng đứng.
    expect(stationQrSize(1920, 1080)).toBe(520)
    expect(stationQrSize(1280, 800)).toBe(360)
    expect(stationQrSize(1024, 768)).toBe(328)
    expect(stationQrSize(390, 844)).toBe(234)
    expect(stationQrSize(320, 480)).toBe(200)
  })

  it('tên gợi ý của điện thoại theo trình duyệt', () => {
    expect(suggestedDeviceName('Mozilla/5.0 (Linux; Android 14) AppleWebKit/537.36 Chrome/120.0 Mobile Safari/537.36')).toBe('Android · Chrome')
    expect(suggestedDeviceName('Mozilla/5.0 (iPhone; CPU iPhone OS 17_0 like Mac OS X) AppleWebKit Version/17.0 Mobile Safari/604.1')).toBe(
      'iPhone · Safari',
    )
    expect(suggestedDeviceName('Mozilla/5.0 (iPhone; CPU iPhone OS 17_0) CriOS/120.0 Mobile Safari/604.1')).toBe('iPhone · Chrome')
    expect(suggestedDeviceName('Mozilla/5.0 (Linux; Android 13; SM-A) SamsungBrowser/23.0 Chrome/115.0 Mobile Safari/537.36')).toBe(
      'Android · Samsung Internet',
    )
    expect(suggestedDeviceName('Mozilla/5.0 (Windows NT 10.0) Chrome/120.0 Safari/537.36 Edg/120.0')).toBe('Máy tính Windows · Edge')
    expect(suggestedDeviceName('Mozilla/5.0 (Macintosh; Intel Mac OS X 10_15) Gecko/20100101 Firefox/121.0')).toBe('Máy Mac · Firefox')
    expect(suggestedDeviceName('trinh-duyet-la')).toBe('Điện thoại · Trình duyệt')
  })

  it('khóa điện thoại: mỗi trình duyệt giữ khóa của một tài khoản', () => {
    expect(punchDeviceStore.get('u-dd')).toBeNull()
    expect(punchDeviceStore.heldByOther('u-dd')).toBe(false)
    punchDeviceStore.set('u-dd', 'khoa-1')
    expect(punchDeviceStore.get('u-dd')).toBe('khoa-1')
    expect(punchDeviceStore.get('u-khac')).toBeNull()
    expect(punchDeviceStore.get(undefined)).toBeNull()
    expect(punchDeviceStore.heldByOther('u-khac')).toBe(true)
    expect(punchDeviceStore.heldByOther('u-dd')).toBe(false)
    punchDeviceStore.set('u-khac', 'khoa-2')
    expect(punchDeviceStore.get('u-dd')).toBeNull()
    punchDeviceStore.clear()
    expect(punchDeviceStore.get('u-khac')).toBeNull()
    window.localStorage.setItem('attendance-device', '{hỏng')
    expect(punchDeviceStore.get('u-dd')).toBeNull()
    window.localStorage.setItem('attendance-device', '"chuỗi"')
    expect(punchDeviceStore.heldByOther('u-dd')).toBe(false)
  })
})

describe('Điểm danh', () => {
  beforeEach(() => window.localStorage.clear())
  afterEach(() => {
    vi.useRealTimers()
    vi.restoreAllMocks()
    window.localStorage.clear()
  })

  it('đăng ký điện thoại trong mạng bệnh viện, lưu khóa trên trình duyệt, chờ Phòng TCCB duyệt', { timeout: 30_000 }, async () => {
    const user = userEvent.setup()
    let registered = false
    const { calls } = mockApi({
      ...baseRoutes(nurseSession()),
      'GET /api/v1/attendance/me/punch': (call) =>
        registered
          ? myPunch({
              device: device({ status: 'Pending', decidedByName: null, decidedAtUtc: null }),
              thisDevice: call.headers['X-Attendance-Device'] === 'khoa-moi',
              canPunch: false,
            })
          : myPunch({ device: null, thisDevice: false, canPunch: false }),
      'POST /api/v1/attendance/me/device': () => {
        registered = true
        return { device: device({ status: 'Pending' }), token: 'khoa-moi' }
      },
    })
    renderApp('/cham-cong/diem-danh')

    expect(await screen.findByRole('heading', { name: 'Điểm danh' })).toBeInTheDocument()
    expect(await screen.findByText(/Điện thoại chưa đăng ký điểm danh/)).toBeInTheDocument()
    expect(screen.getByRole('button', { name: /Điểm danh$/ })).toBeDisabled()
    expect(screen.getByText('Đang dùng mạng của bệnh viện')).toBeInTheDocument()
    expect(screen.getByText(/Cơ sở 1: sáng 07:30–11:30, chiều 13:30–17:00; cho phép trễ, sớm 5 phút/)).toBeInTheDocument()
    expect(lastCall(calls, 'GET', '/api/v1/attendance/me/punch')?.headers['X-Attendance-Device']).toBeUndefined()

    const name = screen.getByLabelText('Tên điện thoại')
    await user.clear(name)
    await user.type(name, 'Điện thoại của tôi')
    await user.click(screen.getByRole('button', { name: /Đăng ký điện thoại này/ }))
    await waitFor(() => expect(lastCall(calls, 'POST', '/api/v1/attendance/me/device')?.body).toEqual({ name: 'Điện thoại của tôi' }))
    expect(punchDeviceStore.get('u-dd')).toBe('khoa-moi')
    expect(await screen.findByText('Điện thoại đang chờ Phòng TCCB duyệt.')).toBeInTheDocument()
    expect(lastCall(calls, 'GET', '/api/v1/attendance/me/punch')?.headers['X-Attendance-Device']).toBe('khoa-moi')
    expect(screen.getByText('Chờ Phòng TCCB duyệt')).toBeInTheDocument()
    expect(screen.getByText('Điện thoại đang dùng')).toBeInTheDocument()
    expect(screen.queryByRole('button', { name: /Đăng ký điện thoại này/ })).not.toBeInTheDocument()
  })

  it('bấm điểm danh gửi khóa điện thoại; đi trễ quá số phút cho phép thì giải trình', { timeout: 30_000 }, async () => {
    const user = userEvent.setup()
    punchDeviceStore.set('u-dd', 'khoa-1')
    let punched = false
    const late = punchDay({ in: '07:50:12', lateMinutes: 20, lateBeyondGrace: true })
    const { calls } = mockApi({
      ...baseRoutes(nurseSession()),
      'GET /api/v1/attendance/me/punch': () =>
        punched
          ? myPunch({
              day: late,
              punches: [{ occurredAtUtc: '2026-10-15T00:50:12Z', time: '07:50:12', method: 'Phone', departmentId: null, departmentName: null }],
            })
          : myPunch(),
      'POST /api/v1/attendance/me/punch': () => {
        punched = true
        return {
          punch: { occurredAtUtc: '2026-10-15T00:50:12Z', time: '07:50:12', method: 'Phone', departmentId: null, departmentName: null },
          duplicate: false,
          day: late,
        }
      },
      'POST /api/v1/attendance/me/explanations': explanation(),
    })
    renderApp('/cham-cong/diem-danh')

    expect(await screen.findByText('Chưa điểm danh')).toBeInTheDocument()
    expect(screen.getByText('Chưa điểm danh lần nào hôm nay.')).toBeInTheDocument()
    await user.click(screen.getByRole('button', { name: /Điểm danh$/ }))
    await waitFor(() => expect(lastCall(calls, 'POST', '/api/v1/attendance/me/punch')?.body).toEqual({ qr: null }))
    expect(lastCall(calls, 'POST', '/api/v1/attendance/me/punch')?.headers['X-Attendance-Device']).toBe('khoa-1')
    expect((await screen.findAllByText('Đã điểm danh lúc 07:50.')).length).toBeGreaterThan(0)
    expect(await screen.findByText('Trễ 20 phút')).toBeInTheDocument()
    expect(within(screen.getByRole('list', { name: 'Các lần điểm danh hôm nay' })).getByText('Bấm trên điện thoại')).toBeInTheDocument()

    await user.click(screen.getByRole('button', { name: 'Giải trình đi trễ' }))
    const dialog = await dialogTitled('Giải trình đi trễ')
    expect(within(dialog).getByText(/Ngày 15\/10\/2026: đi trễ 20 phút/)).toBeInTheDocument()
    await user.click(within(dialog).getByRole('button', { name: 'Gửi giải trình' }))
    expect(await within(dialog).findByText('Nhập lý do.')).toBeInTheDocument()
    await user.type(within(dialog).getByLabelText('Lý do'), 'Kẹt xe (giả lập)')
    await user.click(within(dialog).getByRole('button', { name: 'Gửi giải trình' }))
    await waitFor(() =>
      expect(lastCall(calls, 'POST', '/api/v1/attendance/me/explanations')?.body).toEqual({
        date: '2026-10-15',
        kind: 'Late',
        reason: 'Kẹt xe (giả lập)',
      }),
    )
    expect(await screen.findByText('Đã gửi giải trình cho người chấm công của khoa/phòng.')).toBeInTheDocument()
  })

  it('mã QR trong địa chỉ trang (quét bằng camera điện thoại): điểm danh một lần, bỏ mã khỏi địa chỉ; lỗi thì báo lý do', async () => {
    punchDeviceStore.set('u-dd', 'khoa-1')
    const { calls } = mockApi({
      ...baseRoutes(nurseSession()),
      'GET /api/v1/attendance/me/punch': myPunch(),
      'POST /api/v1/attendance/me/punch': () =>
        problem(422, 'Mã QR đã hết hạn: quét lại mã đang hiện trên màn hình điểm danh.', { code: 'attendance.punch.qr_expired' }),
    })
    const { router } = renderApp(`/cham-cong/diem-danh?k=${WARD}&s=59200000&m=${CODE}`)

    expect(await screen.findByText('Mã QR đã hết hạn: quét lại mã đang hiện trên màn hình điểm danh.')).toBeInTheDocument()
    expect(lastCall(calls, 'POST', '/api/v1/attendance/me/punch')?.body).toEqual({ qr: { departmentId: WARD, step: 59_200_000, code: CODE } })
    expect(lastCall(calls, 'POST', '/api/v1/attendance/me/punch')?.headers['X-Attendance-Device']).toBe('khoa-1')
    await waitFor(() => expect(router.state.location.search).toBe(''))
    expect(calls.filter((c) => c.method === 'POST' && c.path === '/api/v1/attendance/me/punch')).toHaveLength(1)
  })

  it('ghi lý do chưa điểm danh được: chưa khai báo mạng, ngoài mạng bệnh viện, không phải điện thoại đã đăng ký', async () => {
    punchDeviceStore.set('u-khac', 'khoa-cua-nguoi-khac')
    let state = myPunch({ networksConfigured: false, insideNetwork: false, canPunch: false, device: null, thisDevice: false })
    mockApi({ ...baseRoutes(nurseSession()), 'GET /api/v1/attendance/me/punch': () => state })
    const { queryClient } = renderApp('/cham-cong/diem-danh')

    expect(await screen.findByText(/Phần mềm chưa khai báo dải mạng của bệnh viện/)).toBeInTheDocument()
    expect(screen.getByText('Chưa dùng mạng của bệnh viện')).toBeInTheDocument()
    expect(screen.getByRole('button', { name: /Đăng ký điện thoại này/ })).toBeDisabled()

    state = myPunch({ insideNetwork: false, canPunch: false })
    await queryClient.invalidateQueries()
    expect(await screen.findByText(/Điện thoại chưa dùng Wi-Fi của bệnh viện/)).toBeInTheDocument()

    state = myPunch({ thisDevice: false, canPunch: false, exempt: true, punchFromDate: null })
    await queryClient.invalidateQueries()
    expect(await screen.findByText(/không phải điện thoại đã đăng ký điểm danh/)).toBeInTheDocument()
    expect(screen.getByText(/Đổi điện thoại hoặc trình duyệt: đăng ký lại bên dưới/)).toBeInTheDocument()
    expect(screen.getByText(/Trình duyệt này đang đăng ký điểm danh cho tài khoản khác/)).toBeInTheDocument()
    expect(screen.getByText('Bạn được miễn điểm danh: ngày làm việc tự tính công.')).toBeInTheDocument()
    expect(screen.getByText(/Phòng TCCB chưa chọn ngày bắt đầu tính công theo điểm danh/)).toBeInTheDocument()
    expect(screen.getByRole('button', { name: /Quét mã QR tại khoa/ })).toBeDisabled()
  })

  it('màn hình điểm danh tại khoa: tài khoản màn hình mở trang nào cũng về màn hình mã QR', async () => {
    vi.useFakeTimers({ toFake: ['Date'], now: new Date('2026-10-15T00:28:12Z'), shouldAdvanceTime: true })
    const { calls } = mockApi({ ...baseRoutes(stationSession()), 'GET /api/v1/attendance/station/code': stationCode() })
    const { router } = renderApp('/')

    expect(await screen.findByText('Điểm danh – Khoa Nội tổng hợp')).toBeInTheDocument()
    expect(router.state.location.pathname).toBe('/man-hinh-diem-danh')
    expect(await screen.findByText(/Mã đổi sau 1[0-9] giây/)).toBeInTheDocument()
    expect(document.querySelector('.ant-qrcode svg')).not.toBeNull()
    expect(lastCall(calls, 'GET', '/api/v1/attendance/station/code')).toBeDefined()
    expect(screen.getByRole('button', { name: 'Thoát tài khoản màn hình' })).toBeInTheDocument()
  })

  it('theo dõi điểm danh của khoa; chấp nhận, không chấp nhận giải trình', { timeout: 30_000 }, async () => {
    const user = userEvent.setup()
    const board: AttendancePunchBoard = {
      departmentId: 'd-noi',
      departmentName: 'Khoa Nội tổng hợp',
      date: dayjs().format('YYYY-MM-DD'),
      punchFromDate: '2026-10-12',
      rows: [
        {
          userId: 'u-dd',
          fullName: 'Điều dưỡng A (giả lập)',
          title: 'Điều dưỡng',
          exempt: false,
          day: punchDay({ status: 'Complete', in: '07:50:00', out: '17:01:00', lateMinutes: 20, lateBeyondGrace: true, lateExplanation: explanation() }),
          punches: [
            { occurredAtUtc: '2026-10-15T00:50:00Z', time: '07:50:00', method: 'Qr', departmentId: 'd-noi', departmentName: 'Khoa Nội tổng hợp' },
            { occurredAtUtc: '2026-10-15T10:01:00Z', time: '17:01:00', method: 'Phone', departmentId: null, departmentName: null },
          ],
        },
        { userId: 'u-cc', fullName: 'Người chấm công (giả lập)', title: null, exempt: true, day: punchDay({ status: 'NotRequired' }), punches: [] },
      ],
    }
    const rules: AttendanceDepartmentRule[] = [
      { departmentId: 'd-noi', departmentName: 'Khoa Nội tổng hợp', isActive: true, campusId: null, campusName: 'Cơ sở 1', saturday: 'Morning' },
    ]
    const { calls } = mockApi({
      ...baseRoutes(keeperSession()),
      'GET /api/v1/attendance/departments': rules,
      'GET /api/v1/attendance/board': board,
      'GET /api/v1/attendance/explanations': [explanation(), explanation({ id: 'gt-2', kind: 'Early', minutes: 30, reason: 'Việc nhà (giả lập)' })],
      'POST /api/v1/attendance/explanations/gt-1/accept': explanation({ status: 'Accepted' }),
      'POST /api/v1/attendance/explanations/gt-2/reject': explanation({ id: 'gt-2', status: 'Rejected' }),
    })
    renderApp('/cham-cong/theo-doi-diem-danh')

    const nurseRow = (await screen.findByText('Điều dưỡng A (giả lập)', { selector: 'td span' })).closest('tr')!
    expect(within(nurseRow).getByText('07:50 – 17:01')).toBeInTheDocument()
    expect(within(nurseRow).getByText('Đủ giờ vào, ra')).toBeInTheDocument()
    expect(within(nurseRow).getByText('Trễ 20 phút')).toBeInTheDocument()
    expect(within(nurseRow).getByText('Chờ duyệt giải trình')).toBeInTheDocument()
    expect(within(nurseRow).getByText('Quét mã QR tại Khoa Nội tổng hợp')).toBeInTheDocument()
    expect(within(nurseRow).getByText('Bấm trên điện thoại')).toBeInTheDocument()
    expect(within(screen.getByText('Người chấm công (giả lập)', { selector: 'td span' }).closest('tr')!).getByText('Miễn điểm danh')).toBeInTheDocument()
    expect(lastCall(calls, 'GET', '/api/v1/attendance/board')?.search).toBe(`?departmentId=d-noi&date=${dayjs().format('YYYY-MM-DD')}`)
    expect(lastCall(calls, 'GET', '/api/v1/attendance/explanations')?.search).toBe('?status=Pending')

    const pending = screen.getByText('Việc nhà (giả lập)').closest('tr')!
    await user.click(within(pending).getByRole('button', { name: 'Không chấp nhận' }))
    const reject = await dialogTitled('Không chấp nhận giải trình')
    await user.click(within(reject).getByRole('button', { name: 'Không chấp nhận' }))
    expect(await within(reject).findByText('Nhập lý do không chấp nhận.')).toBeInTheDocument()
    await user.type(within(reject).getByLabelText('Lý do không chấp nhận'), 'Không báo trước (giả lập)')
    await user.click(within(reject).getByRole('button', { name: 'Không chấp nhận' }))
    await waitFor(() =>
      expect(lastCall(calls, 'POST', '/api/v1/attendance/explanations/gt-2/reject')?.body).toEqual({ note: 'Không báo trước (giả lập)' }),
    )

    await user.click(within(screen.getByText('Kẹt xe (giả lập)', { selector: 'td' }).closest('tr')!).getByRole('button', { name: 'Chấp nhận' }))
    const accept = await dialogTitled('Chấp nhận giải trình')
    await user.click(within(accept).getByRole('button', { name: 'Chấp nhận' }))
    await waitFor(() => expect(lastCall(calls, 'POST', '/api/v1/attendance/explanations/gt-1/accept')?.body).toEqual({ note: null }))
  })

  it('Phòng TCCB: duyệt, không duyệt điện thoại; ngày áp dụng; cơ sở; khoa/phòng; miễn điểm danh', { timeout: 60_000 }, async () => {
    vi.useFakeTimers({ toFake: ['Date'], now: dayjs('2026-10-15T09:00:00').toDate(), shouldAdvanceTime: true })
    const user = userEvent.setup()
    const campus: AttendanceCampus = {
      id: 'cs-1',
      name: 'Cơ sở 1',
      morningStart: '07:30',
      morningEnd: '11:30',
      afternoonStart: '13:30',
      afternoonEnd: '17:00',
      graceMinutes: 5,
      sortOrder: 1,
      departmentCount: 1,
    }
    const pendingDevice = device({ id: 'dv-2', status: 'Pending', decidedByName: null, decidedAtUtc: null })
    const { calls } = mockApi({
      ...baseRoutes(hrSession()),
      'GET /api/v1/attendance/devices': [pendingDevice, device({ id: 'dv-3', fullName: 'Hộ sinh B (giả lập)', status: 'Pending' })],
      'POST /api/v1/attendance/devices/dv-2/approve': device({ id: 'dv-2' }),
      'POST /api/v1/attendance/devices/dv-3/reject': device({ id: 'dv-3', status: 'Rejected' }),
      'GET /api/v1/attendance/punch-settings': { punchFromDate: null, networksConfigured: false },
      'PUT /api/v1/attendance/punch-settings': { punchFromDate: '2026-10-20', networksConfigured: false },
      'GET /api/v1/attendance/campuses': [campus],
      'POST /api/v1/attendance/campuses': () =>
        problem(400, 'Dữ liệu không hợp lệ.', { errors: { afternoonStart: ['Giờ làm việc không hợp lệ (giả lập).'] } }),
      'GET /api/v1/attendance/departments': [
        { departmentId: 'd-noi', departmentName: 'Khoa Nội tổng hợp', isActive: true, campusId: null, campusName: 'Cơ sở 1', saturday: 'None' },
      ],
      'PUT /api/v1/attendance/departments/d-noi': {
        departmentId: 'd-noi',
        departmentName: 'Khoa Nội tổng hợp',
        isActive: true,
        campusId: null,
        campusName: 'Cơ sở 1',
        saturday: 'Morning',
      },
      'GET /api/v1/attendance/exemptions': [
        { userId: 'u-ld', fullName: 'Lãnh đạo khoa (giả lập)', departmentName: 'Khoa Nội tổng hợp', note: null, createdByName: 'Phòng TCCB (giả lập)', createdAtUtc: '2026-10-14T01:00:00Z' },
      ],
      'DELETE /api/v1/attendance/exemptions/u-ld': () => json(true),
    })
    renderApp('/cham-cong/cai-dat-diem-danh')

    // Duyệt điện thoại (thẻ đầu).
    const first = (await screen.findByText('Điều dưỡng A (giả lập)')).closest('tr')!
    expect(within(first).getByText('Mạng 192.168.1.20')).toBeInTheDocument()
    await user.click(within(first).getByRole('button', { name: 'Duyệt' }))
    await waitFor(() => expect(lastCall(calls, 'POST', '/api/v1/attendance/devices/dv-2/approve')).toBeDefined())
    expect(lastCall(calls, 'GET', '/api/v1/attendance/devices')?.search).toBe('?status=Pending')
    await user.click(within(screen.getByText('Hộ sinh B (giả lập)').closest('tr')!).getByRole('button', { name: 'Không duyệt' }))
    const reject = await dialogTitled('Không duyệt điện thoại')
    await user.click(within(reject).getByRole('button', { name: 'Không duyệt' }))
    expect(await within(reject).findByText('Nhập lý do không duyệt.')).toBeInTheDocument()
    await user.type(within(reject).getByLabelText('Lý do không duyệt'), 'Một máy cho nhiều người (giả lập)')
    await user.click(within(reject).getByRole('button', { name: 'Không duyệt' }))
    await waitFor(() =>
      expect(lastCall(calls, 'POST', '/api/v1/attendance/devices/dv-3/reject')?.body).toEqual({ note: 'Một máy cho nhiều người (giả lập)' }),
    )
    await user.click(screen.getByText('Tất cả'))
    await waitFor(() => expect(lastCall(calls, 'GET', '/api/v1/attendance/devices')?.search).toBe(''))

    // Ngày áp dụng: cảnh báo chưa khai báo dải mạng; chọn ngày rồi lưu.
    await user.click(screen.getByRole('tab', { name: 'Ngày áp dụng' }))
    expect(await screen.findByText(/Chưa khai báo dải mạng của bệnh viện/)).toBeInTheDocument()
    const save = screen.getByRole('button', { name: 'Lưu' })
    expect(save).toBeDisabled()
    await user.click(screen.getByLabelText('Ngày áp dụng điểm danh'))
    await user.type(screen.getByLabelText('Ngày áp dụng điểm danh'), '20/10/2026{Enter}')
    await user.click(save)
    await waitFor(() => expect(lastCall(calls, 'PUT', '/api/v1/attendance/punch-settings')?.body).toEqual({ punchFromDate: '2026-10-20' }))

    // Cơ sở: lỗi giờ của máy chủ hiện ở ô buổi chiều.
    await user.click(screen.getByRole('tab', { name: 'Cơ sở, giờ làm việc' }))
    const campusRow = (await screen.findByText('07:30 – 11:30')).closest('tr')!
    expect(within(campusRow).getByText('5 phút')).toBeInTheDocument()
    await user.click(screen.getByRole('button', { name: /Thêm cơ sở/ }))
    const add = await dialogTitled('Thêm cơ sở')
    await user.type(within(add).getByLabelText('Tên cơ sở'), 'Cơ sở 2 (giả lập)')
    await user.click(within(add).getByRole('button', { name: 'Lưu' }))
    expect(await within(add).findByText('Giờ làm việc không hợp lệ (giả lập).')).toBeInTheDocument()
    expect(lastCall(calls, 'POST', '/api/v1/attendance/campuses')?.body).toEqual({
      name: 'Cơ sở 2 (giả lập)',
      morningStart: '07:30',
      morningEnd: '11:30',
      afternoonStart: '13:30',
      afternoonEnd: '17:00',
      graceMinutes: 5,
      sortOrder: 2,
    })
    await user.click(within(add).getAllByRole('button', { name: 'Đóng' }).at(-1)!)

    // Khoa/phòng: đổi thứ Bảy.
    await user.click(screen.getByRole('tab', { name: 'Khoa/phòng' }))
    const departmentRow = (await screen.findByText('Khoa Nội tổng hợp', { selector: 'td span' })).closest('tr')!
    await choose(user, departmentRow, 'Thứ Bảy của Khoa Nội tổng hợp', 'Làm sáng thứ Bảy')
    await waitFor(() =>
      expect(lastCall(calls, 'PUT', '/api/v1/attendance/departments/d-noi')?.body).toEqual({ campusId: null, saturday: 'Morning' }),
    )

    // Miễn điểm danh: bỏ miễn.
    await user.click(screen.getByRole('tab', { name: 'Miễn điểm danh' }))
    await user.click(within((await screen.findByText('Lãnh đạo khoa (giả lập)')).closest('tr')!).getByRole('button', { name: 'Bỏ miễn' }))
    await user.click(within((await screen.findByText('Bỏ miễn điểm danh cho Lãnh đạo khoa (giả lập)?')).closest('.ant-popover') as HTMLElement).getByRole('button', { name: 'Bỏ miễn' }))
    await waitFor(() => expect(lastCall(calls, 'DELETE', '/api/v1/attendance/exemptions/u-ld')).toBeDefined())
  })
})
