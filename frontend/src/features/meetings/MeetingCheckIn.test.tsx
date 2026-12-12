import { screen, waitFor, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import dayjs from 'dayjs'
import { afterEach, describe, expect, it, vi } from 'vitest'
import type {
  Meeting,
  MeetingCheckInResult,
  MeetingCode,
  MeetingInvitee,
  MeetingListItem,
  MeetingPersonalCode,
  MeetingRoom,
  MeetingScreen,
} from '../../api/meetings'
import { Permissions } from '../../auth/permissions'
import { lastCall } from '../../test/equipmentFixtures'
import { baseRoutes, session } from '../../test/fixtures'
import { LIST_AFTER, NO_AFTER_ACTIONS, NO_AFTER_MEETING, NOT_LOCKED } from '../../test/meetingFixtures'
import { mockApi, problem } from '../../test/mockApi'
import { renderApp } from '../../test/renderApp'
import { punchDeviceStore } from '../attendance/punchDevice'
import {
  checkInText,
  codeSecondsLeft,
  meetingQrFromParams,
  meetingQrUrl,
  nextMeetingCodeRefreshMs,
  parseMeetingQr,
  parsePersonalQr,
  personalQrText,
} from './meetingCheckIn'

// Dữ liệu giả lập cho test (không phải dữ liệu thật).
const MEETING_ID = '0193a1b2-c3d4-7e5f-8a9b-0c1d2e3f4a5b'
const USER_ID = '0193a1b2-c3d4-7e5f-8a9b-0c1d2e3f4a6c'
const CODE = '0123456789abcdef0123'

const staffSession = () => session({ id: 'u-dd', fullName: 'Điều dưỡng Demo (giả lập)', permissions: [Permissions.MeetingsUse, Permissions.AttendanceSelf] })
const secretarySession = () => session({ id: 'u-tk', fullName: 'Trưởng khoa Demo (giả lập)', permissions: [Permissions.MeetingsUse] })
const screenSession = () =>
  session({
    id: 'u-screen',
    userName: 'manhinh.phonghop',
    fullName: 'Màn hình phòng họp A (giả lập)',
    roles: [{ id: 'r-screen', code: 'MEETING_SCREEN', name: 'Màn hình phòng họp' }],
    permissions: [Permissions.MeetingsScreen],
  })

/** Cuộc họp bắt đầu sau 5 phút (đang trong giờ điểm danh). */
const start = dayjs().add(5, 'minute').second(0).millisecond(0)

const item = (overrides: Partial<MeetingListItem> = {}): MeetingListItem => ({
  id: MEETING_ID,
  title: 'Giao ban chuyên môn (giả lập)',
  hidden: false,
  kind: 'Invited',
  isConfidential: false,
  startsAtUtc: start.toISOString(),
  endsAtUtc: start.add(1, 'hour').toISOString(),
  roomId: 'r-1',
  roomName: 'Phòng họp A (giả lập)',
  location: null,
  roomStatus: 'Approved',
  status: 'Scheduled',
  ended: false,
  organizerName: 'Trưởng khoa Demo (giả lập)',
  departmentId: 'd-noi',
  departmentName: 'Khoa Nội tổng hợp',
  chairName: 'Bác sĩ Demo (giả lập)',
  secretaryName: 'Trưởng khoa Demo (giả lập)',
  seriesId: null,
  seriesRule: null,
  attendingCount: 4,
  inviteeCount: 4,
  capacity: null,
  me: {
    organizer: false,
    chair: false,
    secretary: false,
    invited: true,
    response: 'Accepted',
    substituteStatus: 'None',
    substituteName: null,
    selfRegistered: false,
    attendance: 'NotChecked',
    checkedInAtUtc: null,
    lateMinutes: 0,
  },
  changed: false,
  pendingSubstitutes: 0,
  ...LIST_AFTER,
  ...overrides,
})

const invitee = (overrides: Partial<MeetingInvitee> = {}): MeetingInvitee => ({
  id: 'i-dd',
  userId: 'u-dd',
  fullName: 'Điều dưỡng Demo (giả lập)',
  departmentId: 'd-noi',
  departmentName: 'Khoa Nội tổng hợp',
  source: 'Individual',
  sourceName: null,
  isChair: false,
  isSecretary: false,
  response: 'Accepted',
  responseNote: null,
  respondedAtUtc: null,
  substituteStatus: 'None',
  substituteUserId: null,
  substituteName: null,
  substituteDecidedByName: null,
  substituteDecisionNote: null,
  substituteForInviteeId: null,
  attendance: null,
  ...overrides,
})

const meeting = (overrides: Partial<Meeting> = {}, summary: Partial<MeetingListItem> = {}): Meeting => ({
  summary: item(summary),
  content: null,
  organizerUserId: 'u-tk',
  chairUserId: 'u-bs',
  secretaryUserId: 'u-tk',
  cancelReason: null,
  cancelledByName: null,
  cancelledAtUtc: null,
  roomDecidedByName: 'Phòng HCQT (giả lập)',
  roomDecisionNote: null,
  roomDecidedAtUtc: null,
  seriesIndex: null,
  seriesTotal: null,
  invitees: [invitee()],
  actions: {
    edit: false,
    cancel: false,
    invite: false,
    respond: false,
    register: false,
    unregister: false,
    decideSubstitutes: false,
    decideRoom: false,
    revokeRoom: false,
    checkInCode: false,
    markAttendance: false,
    ...NO_AFTER_ACTIONS,
  },
  checkIn: {
    lateAfterMinutes: 10,
    opensAtUtc: start.subtract(15, 'minute').toISOString(),
    open: true,
    expected: null,
    present: null,
    late: null,
    absent: null,
    ...NOT_LOCKED,
  },
  ...NO_AFTER_MEETING,
  ...overrides,
})

const code = (overrides: Partial<MeetingCode> = {}): MeetingCode => {
  const now = dayjs()
  return {
    meetingId: MEETING_ID,
    title: 'Giao ban chuyên môn (giả lập)',
    hidden: false,
    departmentName: 'Khoa Nội tổng hợp',
    startsAtUtc: start.toISOString(),
    endsAtUtc: start.add(1, 'hour').toISOString(),
    roomName: 'Phòng họp A (giả lập)',
    location: null,
    lateAfterMinutes: 10,
    opensAtUtc: start.subtract(15, 'minute').toISOString(),
    open: true,
    step: 59_000_000,
    code: CODE,
    expiresAtUtc: now.add(20, 'second').toISOString(),
    serverTimeUtc: now.toISOString(),
    stepSeconds: 30,
    present: 3,
    expected: 12,
    seq: 0,
    startedAtUtc: null,
    ...overrides,
  }
}

const room: MeetingRoom = {
  id: 'r-1',
  name: 'Phòng họp A (giả lập)',
  location: 'Tầng 3 (giả lập)',
  capacity: 30,
  equipment: null,
  note: null,
  isActive: true,
  screenUserId: null,
}

describe('Điểm danh họp – hàm dùng chung', () => {
  it('mã của cuộc họp: địa chỉ trang Điểm danh họp, đọc lại đúng; mã sai dạng, trang khác thì bỏ qua', () => {
    const url = meetingQrUrl({ meetingId: MEETING_ID, step: 59_000_000, code: CODE, seq: 4 }, 'https://pdt.example')
    expect(url).toBe(`https://pdt.example/phong-hop/diem-danh?h=${MEETING_ID}&s=59000000&m=${CODE}&n=4`)
    expect(parseMeetingQr(url)).toEqual({ meetingId: MEETING_ID, step: 59_000_000, code: CODE, seq: 4 })
    // Mã cũ không có số thứ tự: 0; số thứ tự sai dạng thì bỏ qua.
    expect(meetingQrFromParams(new URLSearchParams(`h=${MEETING_ID}&s=59000000&m=${CODE}`))).toEqual({ meetingId: MEETING_ID, step: 59_000_000, code: CODE, seq: 0 })
    expect(meetingQrFromParams(new URLSearchParams(`h=${MEETING_ID}&s=59000000&m=${CODE}&n=abc`))).toBeNull()
    expect(meetingQrFromParams(new URLSearchParams(`h=${MEETING_ID}&s=59000000&m=${CODE}&n=10000`))).toBeNull()
    // Mã điểm danh tại khoa (trang khác) không phải mã họp.
    expect(parseMeetingQr(`https://pdt.example/cham-cong/diem-danh?h=${MEETING_ID}&s=1&m=${CODE}`)).toBeNull()
    expect(parseMeetingQr(`https://pdt.example/phong-hop/diem-danh?h=khong-phai-guid&s=1&m=${CODE}`)).toBeNull()
    expect(parseMeetingQr(`https://pdt.example/phong-hop/diem-danh?h=${MEETING_ID}&s=0&m=${CODE}`)).toBeNull()
    expect(parseMeetingQr(`https://pdt.example/phong-hop/diem-danh?h=${MEETING_ID}&s=1&m=123`)).toBeNull()
    expect(parseMeetingQr('chữ bất kỳ')).toBeNull()
  })

  it('mã cá nhân: DDHOP:tài khoản:bước:mã:số thứ tự; chuỗi khác thì bỏ qua', () => {
    const text = personalQrText({ userId: USER_ID, step: 59_000_001, code: CODE, seq: 5 })
    expect(text).toBe(`DDHOP:${USER_ID}:59000001:${CODE}:5`)
    expect(parsePersonalQr(` ${text} `)).toEqual({ userId: USER_ID, step: 59_000_001, code: CODE, seq: 5 })
    // Mã cá nhân cũ (4 phần): số thứ tự 0.
    expect(parsePersonalQr(`DDHOP:${USER_ID}:59000001:${CODE}`)).toEqual({ userId: USER_ID, step: 59_000_001, code: CODE, seq: 0 })
    expect(parsePersonalQr(`DDHOP:${USER_ID}:59000001:${CODE}:x`)).toBeNull()
    expect(parsePersonalQr(`DDHOP:${USER_ID}:59000001:${CODE}:1:2`)).toBeNull()
    expect(parsePersonalQr(`KHAC:${USER_ID}:59000001:${CODE}`)).toBeNull()
    expect(parsePersonalQr(`DDHOP:${USER_ID}:59000001`)).toBeNull()
    expect(parsePersonalQr(`DDHOP:${USER_ID}:-3:${CODE}`)).toBeNull()
    expect(parsePersonalQr(meetingQrUrl({ meetingId: MEETING_ID, step: 1, code: CODE, seq: 0 }))).toBeNull()
  })

  it('chữ điểm danh: có mặt, đi trễ, vắng, chưa điểm danh', () => {
    const at = dayjs().hour(7).minute(42).second(0)
    expect(checkInText('Present', at.toISOString(), 0)).toBe('Có mặt 07:42')
    expect(checkInText('Present', at.toISOString(), 12)).toBe('Đi trễ 12 phút (07:42)')
    expect(checkInText('Absent', null, 0)).toBe('Vắng')
    expect(checkInText('NotChecked', null, 0)).toBe('Chưa điểm danh')
    expect(checkInText(null, null, 0)).toBe('Chưa điểm danh')
  })

  it('tải lại mã: đang mở điểm danh thì mỗi giây (mã dùng một lần); chưa mở điểm danh thì lúc mở (nhiều nhất 30 giây)', () => {
    const server = '2026-12-07T00:15:00Z'
    expect(nextMeetingCodeRefreshMs({ open: true, expiresAtUtc: '2026-12-07T00:15:12Z', serverTimeUtc: server, stepSeconds: 30 })).toBe(1000)
    expect(nextMeetingCodeRefreshMs({ open: true, expiresAtUtc: '2026-12-07T00:15:00Z', serverTimeUtc: server, stepSeconds: 30 })).toBe(1000)
    expect(nextMeetingCodeRefreshMs({ open: false, expiresAtUtc: null, serverTimeUtc: server, stepSeconds: 30, opensAtUtc: '2026-12-07T00:15:08Z' })).toBe(8300)
    expect(nextMeetingCodeRefreshMs({ open: false, expiresAtUtc: null, serverTimeUtc: server, stepSeconds: 30, opensAtUtc: '2026-12-07T02:00:00Z' })).toBe(30_000)
    expect(nextMeetingCodeRefreshMs(null)).toBe(5000)
    expect(codeSecondsLeft({ expiresAtUtc: '2026-12-07T00:15:12Z', serverTimeUtc: server }, 1000, 3500)).toBe(10)
    expect(codeSecondsLeft({ expiresAtUtc: null, serverTimeUtc: server }, 0, 0)).toBe(0)
  })
})

describe('Điểm danh họp', () => {
  afterEach(() => {
    vi.restoreAllMocks()
    window.localStorage.clear()
  })

  it('quét mã bằng camera điện thoại: mở trang có mã thì điểm danh ngay bằng khóa điện thoại, bỏ mã khỏi địa chỉ', { timeout: 30_000 }, async () => {
    punchDeviceStore.set('u-dd', 'khoa-dien-thoai')
    const arrived = dayjs().second(0).millisecond(0)
    const result: MeetingCheckInResult = {
      meeting: item({ me: { ...item().me, attendance: 'Present', checkedInAtUtc: arrived.toISOString() } }),
      checkedInAtUtc: arrived.toISOString(),
      lateMinutes: 0,
      duplicate: false,
      registered: false,
    }
    const { calls } = mockApi({
      ...baseRoutes(staffSession()),
      'GET /api/v1/meetings/mine': [item({ me: { ...item().me, attendance: 'Present', checkedInAtUtc: arrived.toISOString() } })],
      'POST /api/v1/meetings/checkin': result,
    })
    const { router } = renderApp(`/phong-hop/diem-danh?h=${MEETING_ID}&s=59000000&m=${CODE}&n=1`)

    expect(await screen.findByText(`Đã điểm danh lúc ${arrived.format('HH:mm')}.`)).toBeInTheDocument()
    const post = lastCall(calls, 'POST', '/api/v1/meetings/checkin')!
    expect(post.body).toEqual({ meetingId: MEETING_ID, step: 59_000_000, code: CODE, seq: 1 })
    expect(post.headers['X-Attendance-Device']).toBe('khoa-dien-thoai')
    expect(router.state.location.search).toBe('')
    expect(screen.getByText('Đã điểm danh: Giao ban chuyên môn (giả lập)')).toBeInTheDocument()
    expect(screen.queryByText(/Điện thoại này chưa đăng ký điểm danh/)).not.toBeInTheDocument()
    // Cuộc họp hôm nay: điểm danh của tôi.
    const today = await screen.findByLabelText('Cuộc họp hôm nay')
    expect(within(today).getByText(`Có mặt ${arrived.format('HH:mm')}`)).toBeInTheDocument()
  })

  it('danh sách hôm nay đang tải dở lúc điểm danh xong: tải lại, không giữ "Chưa điểm danh"', { timeout: 30_000 }, async () => {
    punchDeviceStore.set('u-dd', 'khoa-dien-thoai')
    const arrived = dayjs().second(0).millisecond(0)
    const present = item({ me: { ...item().me, attendance: 'Present', checkedInAtUtc: arrived.toISOString() } })
    let checkedIn = () => {}
    const done = new Promise<void>((resolve) => (checkedIn = resolve))
    let mineCalls = 0
    mockApi({
      ...baseRoutes(staffSession()),
      // Lần tải đầu gửi đi trước khi điểm danh xong nhưng trả về sau: còn "Chưa điểm danh".
      'GET /api/v1/meetings/mine': async () => {
        mineCalls += 1
        if (mineCalls === 1) {
          await done
          await new Promise((resolve) => setTimeout(resolve, 100))
          return [item()]
        }
        return [present]
      },
      'POST /api/v1/meetings/checkin': () => {
        checkedIn()
        return { meeting: present, checkedInAtUtc: arrived.toISOString(), lateMinutes: 0, duplicate: false, registered: false }
      },
    })
    renderApp(`/phong-hop/diem-danh?h=${MEETING_ID}&s=59000000&m=${CODE}`)

    expect(await screen.findByText(`Đã điểm danh lúc ${arrived.format('HH:mm')}.`)).toBeInTheDocument()
    const today = await screen.findByLabelText('Cuộc họp hôm nay')
    expect(await within(today).findByText(`Có mặt ${arrived.format('HH:mm')}`)).toBeInTheDocument()
    expect(within(today).queryByText('Chưa điểm danh')).not.toBeInTheDocument()
    expect(mineCalls).toBeGreaterThanOrEqual(2)
  })

  it('máy chủ báo lỗi (chưa đăng ký điện thoại): hiện câu báo; trang nhắc đăng ký hoặc dùng mã cá nhân', { timeout: 30_000 }, async () => {
    mockApi({
      ...baseRoutes(staffSession()),
      'GET /api/v1/meetings/mine': [],
      'POST /api/v1/meetings/checkin': problem(422, 'Điện thoại này chưa đăng ký điểm danh cho tài khoản của bạn: bấm Đăng ký điện thoại này, chờ Phòng TCCB duyệt.'),
    })
    renderApp(`/phong-hop/diem-danh?h=${MEETING_ID}&s=59000000&m=${CODE}`)

    expect(await screen.findByText(/bấm Đăng ký điện thoại này, chờ Phòng TCCB duyệt\.$/)).toBeInTheDocument()
    expect(screen.getByText('Điện thoại này chưa đăng ký điểm danh cho tài khoản của bạn.')).toBeInTheDocument()
    expect(screen.getByRole('link', { name: 'Điểm danh' })).toHaveAttribute('href', '/cham-cong/diem-danh')
    expect(await screen.findByText('Hôm nay bạn không có cuộc họp nào.')).toBeInTheDocument()
  })

  it('mã cá nhân: bấm Hiện mã cá nhân thì có mã khung thẻ, tên, thời gian đổi mã', { timeout: 30_000 }, async () => {
    const user = userEvent.setup()
    const now = dayjs()
    const personal: MeetingPersonalCode = {
      userId: USER_ID,
      fullName: 'Điều dưỡng Demo (giả lập)',
      step: 59_000_002,
      code: CODE,
      expiresAtUtc: now.add(25, 'second').toISOString(),
      serverTimeUtc: now.toISOString(),
      stepSeconds: 30,
      seq: 0,
    }
    const { calls } = mockApi({ ...baseRoutes(staffSession()), 'GET /api/v1/meetings/mine': [], 'GET /api/v1/meetings/my-code': personal })
    renderApp('/phong-hop/diem-danh')

    expect(await screen.findByRole('heading', { name: 'Điểm danh họp' })).toBeInTheDocument()
    expect(lastCall(calls, 'GET', '/api/v1/meetings/my-code')).toBeUndefined()
    await user.click(screen.getByRole('button', { name: /Hiện mã cá nhân/ }))
    const qr = await screen.findByRole('img', { name: 'Mã cá nhân điểm danh họp của Điều dưỡng Demo (giả lập)' })
    expect(within(qr).getByText('MÃ CÁ NHÂN')).toBeInTheDocument()
    expect(within(qr).getByText('Đưa thư ký quét để điểm danh')).toBeInTheDocument()
    expect(screen.getByText(/Mã đổi sau \d+ giây/)).toBeInTheDocument()
  })

  it('thư ký: thẻ Điểm danh có số người, nút máy chiếu, quét mã cá nhân; ghi vắng có ghi chú, có mặt với giờ đến', { timeout: 30_000 }, async () => {
    const user = userEvent.setup()
    const late = start.add(12, 'minute')
    let current = meeting(
      {
        organizerUserId: 'u-tk',
        invitees: [
          invitee({ id: 'i-tk', userId: 'u-tk', fullName: 'Trưởng khoa Demo (giả lập)', source: 'Lead', isSecretary: true, attendance: { status: 'Present', checkedInAtUtc: start.subtract(5, 'minute').toISOString(), method: 'RoomCode', lateMinutes: 0, byName: null, note: null } }),
          invitee({ attendance: { status: 'Present', checkedInAtUtc: late.toISOString(), method: 'PersonalCode', lateMinutes: 12, byName: 'Trưởng khoa Demo (giả lập)', note: null } }),
          invitee({ id: 'i-tp', userId: 'u-tp', fullName: 'Tiếp đón Demo (giả lập)', attendance: { status: 'NotChecked', checkedInAtUtc: null, method: 'None', lateMinutes: 0, byName: null, note: null } }),
        ],
        actions: { ...meeting().actions, checkInCode: true, markAttendance: true, edit: true, cancel: true, invite: true },
        checkIn: { ...meeting().checkIn, expected: 3, present: 2, late: 1, absent: 0 },
      },
      { me: { ...item().me, organizer: true, secretary: true } },
    )
    const { calls } = mockApi({
      ...baseRoutes(secretarySession()),
      [`GET /api/v1/meetings/${MEETING_ID}`]: () => current,
      [`PUT /api/v1/meetings/${MEETING_ID}/invitees/i-tp/attendance`]: () => {
        current = {
          ...current,
          invitees: current.invitees.map((i) =>
            i.id === 'i-tp' ? { ...i, attendance: { status: 'Absent', checkedInAtUtc: null, method: 'None', lateMinutes: 0, byName: 'Trưởng khoa Demo (giả lập)', note: 'Có phép (giả lập)' } } : i,
          ),
          checkIn: { ...current.checkIn, absent: 1 },
        }
        return current
      },
    })
    renderApp(`/phong-hop/cua-toi/${MEETING_ID}`)

    expect(await screen.findByText('Có mặt 2/3 người (đi trễ 1) · Vắng 0 · Chưa điểm danh 1')).toBeInTheDocument()
    expect(screen.getByRole('button', { name: /Mở mã điểm danh \(máy chiếu\)/ })).toBeInTheDocument()
    expect(screen.getByRole('button', { name: /Quét mã cá nhân/ })).toBeInTheDocument()
    expect(screen.getByText(`Đi trễ 12 phút (${late.format('HH:mm')})`)).toBeInTheDocument()
    expect(screen.getByText('Thư ký quét mã cá nhân – Trưởng khoa Demo (giả lập)')).toBeInTheDocument()
    expect(screen.getByText('Quét mã tại phòng')).toBeInTheDocument()

    const row = screen.getByText('Tiếp đón Demo (giả lập)').closest('tr') as HTMLElement
    await user.click(within(row).getByRole('button', { name: 'Điểm danh' }))
    const dialog = await screen.findByRole('dialog', { name: 'Điểm danh: Tiếp đón Demo (giả lập)' })
    await user.click(within(dialog).getByText('Vắng'))
    expect(within(dialog).queryByLabelText('Giờ đến')).not.toBeInTheDocument()
    await user.type(within(dialog).getByLabelText('Ghi chú'), 'Có phép (giả lập)')
    await user.click(within(dialog).getByRole('button', { name: 'Lưu' }))

    expect(await screen.findByText('Đã ghi điểm danh Tiếp đón Demo (giả lập).')).toBeInTheDocument()
    expect(lastCall(calls, 'PUT', `/api/v1/meetings/${MEETING_ID}/invitees/i-tp/attendance`)?.body).toEqual({
      attendance: 'Absent',
      arrivedAt: null,
      note: 'Có phép (giả lập)',
    })
    expect(await screen.findByText('Có phép (giả lập)')).toBeInTheDocument()
    expect(screen.getByText('Có mặt 2/3 người (đi trễ 1) · Vắng 1 · Chưa điểm danh 0')).toBeInTheDocument()

    // Ghi có mặt: giờ đến gợi ý (bây giờ, trong giờ điểm danh) gửi kèm theo ngày họp.
    await user.click(within(screen.getByText('Tiếp đón Demo (giả lập)').closest('tr') as HTMLElement).getByRole('button', { name: 'Điểm danh' }))
    const again = await screen.findByRole('dialog', { name: 'Điểm danh: Tiếp đón Demo (giả lập)' })
    await user.click(within(again).getByText('Có mặt'))
    expect(within(again).getByLabelText('Giờ đến')).toBeInTheDocument()
    await user.click(within(again).getByRole('button', { name: 'Lưu' }))
    await waitFor(() => expect(lastCall(calls, 'PUT', `/api/v1/meetings/${MEETING_ID}/invitees/i-tp/attendance`)?.body).toMatchObject({ attendance: 'Present' }))
    const sent = lastCall(calls, 'PUT', `/api/v1/meetings/${MEETING_ID}/invitees/i-tp/attendance`)!.body as { arrivedAt: string }
    // Giờ đến gợi ý là phút hiện tại khi mở hộp; test có thể chạy qua mốc đổi phút nên cho lệch tối đa 1 phút.
    const minutesAgo = dayjs().startOf('minute').diff(dayjs(sent.arrivedAt).startOf('minute'), 'minute')
    expect(minutesAgo).toBeGreaterThanOrEqual(0)
    expect(minutesAgo).toBeLessThanOrEqual(1)
  })

  it('người dự: thấy điểm danh của mình và đường dẫn Điểm danh, không có nút của thư ký', { timeout: 30_000 }, async () => {
    mockApi({ ...baseRoutes(staffSession()), [`GET /api/v1/meetings/${MEETING_ID}`]: meeting() })
    renderApp(`/phong-hop/cua-toi/${MEETING_ID}`)

    expect(await screen.findByText('Điểm danh của tôi:')).toBeInTheDocument()
    expect(screen.getAllByText('Chưa điểm danh').length).toBeGreaterThan(0)
    expect(screen.getByRole('link', { name: 'Điểm danh' })).toHaveAttribute('href', '/phong-hop/diem-danh')
    expect(screen.queryByRole('button', { name: /Quét mã cá nhân/ })).not.toBeInTheDocument()
    expect(screen.queryByRole('button', { name: /Mở mã điểm danh/ })).not.toBeInTheDocument()
    expect(screen.queryByText(/Có mặt \d+\/\d+ người/)).not.toBeInTheDocument()
  })

  it('máy chiếu: chưa đến giờ thì ghi giờ mở điểm danh; đến giờ thì có mã QR, số người đã điểm danh', { timeout: 30_000 }, async () => {
    const opens = dayjs().add(40, 'minute')
    let current = code({ open: false, step: null, code: null, expiresAtUtc: null, opensAtUtc: opens.toISOString() })
    mockApi({ ...baseRoutes(secretarySession()), [`GET /api/v1/meetings/${MEETING_ID}/checkin-code`]: () => current })
    const { queryClient } = renderApp(`/phong-hop/ma-diem-danh/${MEETING_ID}`)

    expect(await screen.findByText(`Điểm danh mở lúc ${opens.format('HH:mm')} (15 phút trước giờ họp).`)).toBeInTheDocument()
    expect(screen.queryByRole('img', { name: /Mã QR điểm danh họp/ })).not.toBeInTheDocument()

    current = code()
    await queryClient.invalidateQueries()
    const qr = await screen.findByRole('img', { name: 'Mã QR điểm danh họp Giao ban chuyên môn (giả lập)' })
    expect(within(qr).getByText('ĐIỂM DANH HỌP')).toBeInTheDocument()
    expect(
      screen.getByText(/Mã dùng một lần, có người quét là đổi mã mới · Mã đổi sau \d+ giây · Đã điểm danh 3\/12 người · Chờ thư ký bấm Bắt đầu họp$/),
    ).toBeInTheDocument()
    expect(screen.getByRole('button', { name: 'Quay lại cuộc họp' })).toBeInTheDocument()

    // Quyết định 95: thư ký bấm Bắt đầu thì đi trễ tính từ lúc bấm cộng số phút cho phép.
    const started = dayjs().subtract(2, 'minute')
    current = code({ startedAtUtc: started.toISOString() })
    await queryClient.invalidateQueries()
    expect(await screen.findByText(new RegExp(`Đến sau ${started.add(10, 'minute').format('HH:mm')} là đi trễ$`))).toBeInTheDocument()
  })

  it('màn hình phòng họp: tài khoản màn hình mở trang nào cũng về màn hình; họp kín chỉ ghi Họp kín; phòng trống', { timeout: 30_000 }, async () => {
    let current: MeetingScreen = {
      roomId: 'r-1',
      roomName: 'Phòng họp A (giả lập)',
      roomLocation: 'Tầng 3 (giả lập)',
      serverTimeUtc: dayjs().toISOString(),
      current: code({ title: 'Họp kín', hidden: true, departmentName: 'Phòng Kế hoạch tổng hợp' }),
      today: [
        {
          meetingId: MEETING_ID,
          title: 'Họp kín',
          hidden: true,
          departmentName: 'Phòng Kế hoạch tổng hợp',
          startsAtUtc: start.toISOString(),
          endsAtUtc: start.add(1, 'hour').toISOString(),
        },
      ],
    }
    mockApi({ ...baseRoutes(screenSession()), 'GET /api/v1/meetings/screen': () => current })
    const { router, queryClient } = renderApp('/')

    expect(await screen.findByRole('img', { name: 'Mã QR điểm danh họp Họp kín' })).toBeInTheDocument()
    expect(router.state.location.pathname).toBe('/man-hinh-phong-hop')
    expect(screen.getByText('Phòng họp A (giả lập)')).toBeInTheDocument()
    expect(within(screen.getByLabelText('Lịch phòng hôm nay')).getByText('Họp kín')).toBeInTheDocument()
    expect(screen.queryByText('Giao ban chuyên môn (giả lập)')).not.toBeInTheDocument()
    expect(screen.getByRole('button', { name: 'Thoát tài khoản màn hình' })).toBeInTheDocument()

    current = { ...current, current: null, today: [] }
    await queryClient.invalidateQueries()
    expect(await screen.findByText('Phòng đang trống')).toBeInTheDocument()
  })

  it('Phòng HCQT gán tài khoản màn hình cho phòng; tài khoản đang gán phòng khác không chọn được', { timeout: 30_000 }, async () => {
    const user = userEvent.setup()
    const hcqt = session({ id: 'u-hcqt', permissions: [Permissions.MeetingsUse, Permissions.MeetingsManage] })
    const { calls } = mockApi({
      ...baseRoutes(hcqt),
      'GET /api/v1/meetings/rooms': [room],
      'GET /api/v1/meetings/groups': [],
      'GET /api/v1/meetings/screen-accounts': [
        { userId: 'u-screen', fullName: 'Màn hình phòng họp A (giả lập)', userName: 'manhinh.a', roomId: null, roomName: null },
        { userId: 'u-screen-b', fullName: 'Màn hình phòng họp B (giả lập)', userName: 'manhinh.b', roomId: 'r-2', roomName: 'Phòng họp B (giả lập)' },
      ],
      'PUT /api/v1/meetings/rooms/r-1': { ...room, screenUserId: 'u-screen' },
    })
    renderApp('/phong-hop/danh-muc')

    const row = (await screen.findByText('Phòng họp A (giả lập)')).closest('tr') as HTMLElement
    await user.click(within(row).getByRole('button', { name: /Sửa/ }))
    const dialog = await screen.findByRole('dialog', { name: 'Sửa Phòng họp A (giả lập)' })
    await user.click(within(dialog).getByLabelText('Tài khoản màn hình tại phòng'))
    const taken = await screen.findByTitle('Màn hình phòng họp B (giả lập) (manhinh.b) – đang gán Phòng họp B (giả lập)')
    expect(taken.closest('.ant-select-item')).toHaveClass('ant-select-item-option-disabled')
    await user.click(screen.getByTitle('Màn hình phòng họp A (giả lập) (manhinh.a)'))
    await user.click(within(dialog).getByRole('button', { name: 'Lưu' }))

    expect(await screen.findByText('Đã lưu Phòng họp A (giả lập).')).toBeInTheDocument()
    expect(lastCall(calls, 'PUT', '/api/v1/meetings/rooms/r-1')?.body).toMatchObject({ screenUserId: 'u-screen' })
  })
})
