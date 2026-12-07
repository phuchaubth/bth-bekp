import { screen, waitFor, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import dayjs from 'dayjs'
import { afterEach, describe, expect, it, vi } from 'vitest'
import type {
  Meeting,
  MeetingActions,
  MeetingCounts,
  MeetingGroup,
  MeetingInvitee,
  MeetingListItem,
  MeetingPerson,
  MeetingRoom,
  MeetingRoomSchedule,
} from '../../api/meetings'
import { Permissions } from '../../auth/permissions'
import { dialogTitled, lastCall } from '../../test/equipmentFixtures'
import { baseRoutes, departments, session } from '../../test/fixtures'
import { LIST_AFTER, NO_AFTER_ACTIONS, NO_AFTER_COUNTS, NO_AFTER_MEETING, NOT_LOCKED } from '../../test/meetingFixtures'
import { mockApi, noContent, problem, type ApiCall } from '../../test/mockApi'
import { renderApp } from '../../test/renderApp'
import { describeRepeat, meetingWhen, repeatDates, weekStart } from './meetingHelpers'

// Dữ liệu giả lập cho test (không phải dữ liệu thật).
const staffSession = () => session({ permissions: [Permissions.ConsentsRead, Permissions.MeetingsUse] })

const hcqtSession = () =>
  session({
    id: 'u-hcqt',
    userName: 'hcqt.demo',
    fullName: 'Phòng HCQT (giả lập)',
    title: null,
    departmentId: null,
    departmentName: null,
    roles: [{ id: 'r-rooms', code: 'MEETING_ROOMS', name: 'Phòng HCQT (phòng họp)' }],
    permissions: [Permissions.MeetingsUse, Permissions.MeetingsManage],
  })

/** Ngày họp: một tuần sau hôm nay (biểu mẫu không cho chọn ngày đã qua). */
const day = dayjs().add(7, 'day').startOf('day')
const at = (hour: number, minute = 0) => day.hour(hour).minute(minute).toISOString()

const counts = (overrides: Partial<MeetingCounts> = {}): MeetingCounts => ({
  pendingInvitations: 0,
  today: 0,
  changed: 0,
  substitutesToDecide: 0,
  roomsRejected: 0,
  roomRequests: 0,
  ...NO_AFTER_COUNTS,
  ...overrides,
})

const room: MeetingRoom = {
  id: 'r-1',
  name: 'Phòng họp A (giả lập)',
  location: 'Tầng 3 (giả lập)',
  capacity: 30,
  equipment: 'Máy chiếu',
  note: null,
  isActive: true,
  screenUserId: null,
}

const people: MeetingPerson[] = [
  { userId: 'u-tk', fullName: 'Trưởng khoa Demo (giả lập)', userName: 'truongkhoa.demo', title: 'Trưởng khoa', departmentId: 'd-noi', departmentName: 'Khoa Nội tổng hợp' },
  { userId: 'u-dd', fullName: 'Điều dưỡng Demo (giả lập)', userName: 'dieuduong.demo', title: 'Điều dưỡng', departmentId: 'd-noi', departmentName: 'Khoa Nội tổng hợp' },
  { userId: 'u-ktv', fullName: 'Kỹ thuật viên Demo (giả lập)', userName: 'ktv.demo', title: 'Kỹ thuật viên', departmentId: 'd-kkb', departmentName: 'Khoa Khám bệnh' },
]

const groups: MeetingGroup[] = [{ id: 'g-1', name: 'Ban Giám đốc (giả lập)', note: null, isActive: true, members: people.slice(0, 2) }]

const item = (overrides: Partial<MeetingListItem> = {}): MeetingListItem => ({
  id: 'm-1',
  title: 'Giao ban chuyên môn (giả lập)',
  hidden: false,
  kind: 'Invited',
  isConfidential: false,
  startsAtUtc: at(8),
  endsAtUtc: at(9),
  roomId: 'r-1',
  roomName: room.name,
  location: null,
  roomStatus: 'Approved',
  status: 'Scheduled',
  ended: false,
  organizerName: 'Trưởng khoa Demo (giả lập)',
  departmentId: 'd-noi',
  departmentName: 'Khoa Nội tổng hợp',
  chairName: 'Trưởng khoa Demo (giả lập)',
  secretaryName: 'Điều dưỡng Demo (giả lập)',
  seriesId: null,
  seriesRule: null,
  attendingCount: 2,
  inviteeCount: 4,
  capacity: null,
  me: {
    organizer: false,
    chair: false,
    secretary: false,
    invited: true,
    response: 'Pending',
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
  id: 'i-1',
  userId: 'u-bacsi',
  fullName: 'Bác sĩ Demo',
  departmentId: 'd-noi',
  departmentName: 'Khoa Nội tổng hợp',
  source: 'Individual',
  sourceName: null,
  isChair: false,
  isSecretary: false,
  response: 'Pending',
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

const actions = (overrides: Partial<MeetingActions> = {}): MeetingActions => ({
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
  ...overrides,
})

const meeting = (overrides: Partial<Meeting> = {}, summary: Partial<MeetingListItem> = {}): Meeting => ({
  summary: item(summary),
  content: 'Rà soát hồ sơ bệnh án (giả lập)',
  organizerUserId: 'u-tk',
  chairUserId: 'u-tk',
  secretaryUserId: 'u-dd',
  cancelReason: null,
  cancelledByName: null,
  cancelledAtUtc: null,
  roomDecidedByName: 'Phòng HCQT (giả lập)',
  roomDecisionNote: null,
  roomDecidedAtUtc: '2026-12-01T02:00:00Z',
  seriesIndex: null,
  seriesTotal: null,
  invitees: [
    // Chủ trì, thư ký có tên sẵn, coi như tham dự (như máy chủ).
    invitee({ id: 'i-tk', userId: 'u-tk', fullName: 'Trưởng khoa Demo (giả lập)', source: 'Lead', isChair: true, response: 'Accepted' }),
    invitee({ id: 'i-dd', userId: 'u-dd', fullName: 'Điều dưỡng Demo (giả lập)', source: 'Lead', isSecretary: true, response: 'Accepted' }),
    invitee(),
  ],
  actions: actions(),
  checkIn: { lateAfterMinutes: 10, opensAtUtc: at(7, 45), open: false, expected: null, present: null, late: null, absent: null, ...NOT_LOCKED },
  ...NO_AFTER_MEETING,
  ...overrides,
})

/** Gõ vào ô chọn người (tìm trên máy chủ) rồi chọn người theo tên hiện trong danh sách. */
async function pickPerson(user: ReturnType<typeof userEvent.setup>, input: HTMLElement, search: string, option: string) {
  await user.click(input)
  await user.type(input, search)
  await user.click(await screen.findByTitle(option))
}

/** Hộp xác nhận nhỏ (Popconfirm) theo câu hỏi. */
const popconfirm = async (title: string) => (await screen.findByText(title)).closest('.ant-popover') as HTMLElement

const peopleRoute = (call: ApiCall) => {
  const search = new URLSearchParams(call.search).get('search') ?? ''
  return people.filter((p) => p.fullName.includes(search))
}

describe('Phòng họp – hàm dùng chung', () => {
  it('ngày các buổi họp định kỳ như máy chủ tính: hằng tuần, mỗi 2 tuần, hằng tháng (tháng thiếu ngày lấy ngày cuối tháng)', () => {
    const monday = dayjs('2026-12-07T08:00:00')
    const weekly = repeatDates(monday, 'Weekly', 1, dayjs('2026-12-21'))
    expect(Array.isArray(weekly) && weekly.map((d) => d.format('DD/MM HH:mm'))).toEqual(['07/12 08:00', '14/12 08:00', '21/12 08:00'])
    const biweekly = repeatDates(monday, 'Weekly', 2, dayjs('2026-12-20'))
    expect(Array.isArray(biweekly) && biweekly.map((d) => d.format('DD/MM'))).toEqual(['07/12'])
    const monthly = repeatDates(dayjs('2027-01-31T14:00:00'), 'Monthly', 1, dayjs('2027-04-30'))
    expect(Array.isArray(monthly) && monthly.map((d) => d.format('DD/MM HH:mm'))).toEqual(['31/01 14:00', '28/02 14:00', '31/03 14:00', '30/04 14:00'])
    expect(repeatDates(monday, 'None', 1, monday)).toHaveLength(1)
    expect(describeRepeat(monday, 'Weekly', 1, dayjs('2026-12-21'))).toBe('Hằng tuần, thứ Hai, đến 21/12/2026')
    expect(describeRepeat(monday, 'Weekly', 2, dayjs('2026-12-21'))).toBe('2 tuần một lần, thứ Hai, đến 21/12/2026')
    expect(describeRepeat(dayjs('2027-01-31'), 'Monthly', 1, dayjs('2027-04-30'))).toBe('Hằng tháng, ngày 31, đến 30/04/2027')
  })

  it('họp định kỳ sai điều kiện: báo như máy chủ', () => {
    const monday = dayjs('2026-12-07T08:00:00')
    expect(repeatDates(monday, 'Weekly', 5, dayjs('2026-12-21'))).toBe('Lặp lại mỗi 1 đến 4 tuần.')
    expect(repeatDates(monday, 'Monthly', 0, dayjs('2027-02-21'))).toBe('Lặp lại mỗi 1 đến 4 tháng.')
    expect(repeatDates(monday, 'Weekly', 1, dayjs('2026-12-06'))).toBe('Ngày kết thúc lặp lại phải từ ngày họp đầu tiên trở đi.')
    expect(repeatDates(monday, 'Weekly', 1, monday.add(367, 'day'))).toBe('Họp định kỳ lặp lại tối đa một năm.')
    // Lặp tối đa 366 ngày nên hằng tuần nhiều nhất 53 buổi (đúng số buổi tối đa): thứ Hai 07/12/2026 + 52 tuần = thứ Hai 06/12/2027.
    expect(repeatDates(monday, 'Weekly', 1, monday.add(364, 'day'))).toHaveLength(53)
  })

  it('giờ họp, thứ Hai của tuần', () => {
    expect(meetingWhen('2026-12-10T08:00:00', '2026-12-10T09:30:00')).toBe('08:00–09:30, thứ Năm 10/12/2026')
    expect(meetingWhen('2026-12-13T22:00:00', '2026-12-14T02:00:00')).toBe('22:00 13/12/2026 – 02:00 14/12/2026')
    expect(weekStart(dayjs('2026-12-13T10:00:00')).format('DD/MM/YYYY HH:mm')).toBe('07/12/2026 00:00')
    expect(weekStart(dayjs('2026-12-07T10:00:00')).format('DD/MM/YYYY')).toBe('07/12/2026')
  })
})

describe('Phòng họp', () => {
  afterEach(() => {
    vi.restoreAllMocks()
  })

  it('cuộc họp của tôi: số việc cần chú ý trên menu, dải nhắc; họp mở đăng ký ngay trên danh sách', { timeout: 30_000 }, async () => {
    const user = userEvent.setup()
    const open = item({
      id: 'm-2',
      title: 'Sinh hoạt khoa học (giả lập)',
      kind: 'Open',
      capacity: 50,
      attendingCount: 10,
      inviteeCount: 10,
      me: { ...item().me, invited: false, response: null, substituteStatus: null },
    })
    const { calls } = mockApi({
      ...baseRoutes(staffSession()),
      'GET /api/v1/meetings/counts': counts({ pendingInvitations: 1, substitutesToDecide: 1, changed: 1, today: 1 }),
      'GET /api/v1/meetings/mine': [
        item({ changed: true }),
        item({ id: 'm-3', title: 'Họp hội đồng (giả lập)', roomStatus: 'Pending', me: { ...item().me, invited: true, chair: true }, pendingSubstitutes: 1 }),
      ],
      'GET /api/v1/meetings/open': [open],
      'POST /api/v1/meetings/m-2/registration': meeting({}, { ...open, me: { ...open.me, invited: true, response: 'Accepted', selfRegistered: true } }),
    })
    renderApp('/phong-hop/cua-toi')

    expect(await screen.findByRole('heading', { name: 'Cuộc họp của tôi' })).toBeInTheDocument()
    expect(await screen.findByText('Giao ban chuyên môn (giả lập)')).toBeInTheDocument()
    expect(screen.getByText('Có thay đổi')).toBeInTheDocument()
    expect(screen.getByText('Chờ duyệt phòng')).toBeInTheDocument()
    expect(screen.getByText('1 đề nghị cử người thay chờ duyệt')).toBeInTheDocument()
    expect(await screen.findByText(/Cần chú ý: 1 lời mời chưa trả lời; 1 đề nghị cử người thay chờ bạn duyệt; 1 cuộc họp có thay đổi/)).toBeInTheDocument()
    // Menu: lời mời + người thay chờ duyệt + có thay đổi = 3 (cả mục và nhóm Phòng họp).
    expect(screen.getAllByTitle('3 việc cần chú ý').length).toBeGreaterThan(0)
    const mine = lastCall(calls, 'GET', '/api/v1/meetings/mine')!
    expect(new URLSearchParams(mine.search).get('from')).toBe(dayjs().format('YYYY-MM-DD'))
    expect(new URLSearchParams(mine.search).get('to')).toBe(dayjs().add(60, 'day').format('YYYY-MM-DD'))

    await user.click(screen.getByRole('tab', { name: 'Họp mở để đăng ký' }))
    expect(await screen.findByText('Sinh hoạt khoa học (giả lập)')).toBeInTheDocument()
    expect(screen.getByText('Đã có 10/50 người (còn 40 chỗ)')).toBeInTheDocument()
    await user.click(screen.getByRole('button', { name: 'Đăng ký dự họp' }))
    expect(await screen.findByText('Đã đăng ký dự họp.')).toBeInTheDocument()
    expect(lastCall(calls, 'POST', '/api/v1/meetings/m-2/registration')).toBeDefined()
  })

  it('quyết định 95: nhân viên chưa có quyền dùng phòng họp thấy cuộc họp của mình, không tạo cuộc họp, không có lịch phòng, họp mở', { timeout: 30_000 }, async () => {
    mockApi({
      ...baseRoutes(session({ permissions: [Permissions.LeaveRequest] })),
      'GET /api/v1/meetings/counts': counts({ pendingInvitations: 1 }),
      'GET /api/v1/meetings/mine': [item()],
    })
    renderApp('/phong-hop/cua-toi')

    expect(await screen.findByRole('heading', { name: 'Cuộc họp của tôi' })).toBeInTheDocument()
    expect(await screen.findByText('Giao ban chuyên môn (giả lập)')).toBeInTheDocument()
    expect(screen.queryByRole('button', { name: /Tạo cuộc họp/ })).not.toBeInTheDocument()
    expect(screen.queryByRole('button', { name: /Lịch phòng họp/ })).not.toBeInTheDocument()
    expect(screen.queryByRole('tab', { name: 'Họp mở để đăng ký' })).not.toBeInTheDocument()
  })

  it('tạo cuộc họp định kỳ từ lịch phòng: lịch phòng trong ngày, chủ trì, mời theo khoa và nhóm, lỗi trùng phòng hiện ở ô Phòng họp', { timeout: 40_000 }, async () => {
    const user = userEvent.setup()
    let attempts = 0
    const created = meeting({ seriesIndex: 1, seriesTotal: 3 }, { id: 'm-new', title: 'Giao ban tuần (giả lập)', seriesId: 's-1', seriesRule: 'Hằng tuần' })
    const schedule: MeetingRoomSchedule = {
      rooms: [room],
      bookings: [
        {
          meetingId: 'm-x',
          roomId: 'r-1',
          startsAtUtc: at(14),
          endsAtUtc: at(15),
          title: 'Họp kín',
          hidden: true,
          departmentName: 'Khoa Khám bệnh',
          organizerName: null,
          roomStatus: 'Pending',
          mine: false,
        },
      ],
    }
    const { calls } = mockApi({
      ...baseRoutes(staffSession()),
      'GET /api/v1/meetings/counts': counts(),
      'GET /api/v1/meetings/rooms': [room],
      'GET /api/v1/meetings/rooms/schedule': schedule,
      'GET /api/v1/meetings/people': peopleRoute,
      'GET /api/v1/meetings/groups': groups,
      'GET /api/v1/meetings/roles': [{ id: 'ro-1', name: 'Bác sĩ', memberCount: 12 }],
      'GET /api/v1/departments': departments,
      'POST /api/v1/meetings': () =>
        ++attempts === 1
          ? problem(400, 'Dữ liệu không hợp lệ.', { errors: { roomId: ['Phòng Phòng họp A (giả lập) đã có cuộc họp: 08:00–09:00 (họp kín).'] } })
          : created,
      'GET /api/v1/meetings/m-new': created,
    })
    renderApp(`/phong-hop/cua-toi/tao-moi?phong=r-1&ngay=${day.format('YYYY-MM-DD')}`)

    expect(await screen.findByRole('heading', { name: 'Tạo cuộc họp' })).toBeInTheDocument()
    expect(await screen.findByText(`Phòng đã có lịch ngày ${day.format('DD/MM/YYYY')}:`)).toBeInTheDocument()
    expect(screen.getByText('14:00–15:00 Họp kín (Khoa Khám bệnh) – Chờ duyệt phòng')).toBeInTheDocument()

    await user.type(screen.getByLabelText('Tên cuộc họp'), 'Giao ban tuần (giả lập)')
    // Quyết định 95: mở ô chọn chưa gõ đã có danh sách nhân viên.
    await user.click(screen.getByLabelText('Chủ trì'))
    expect(await screen.findByTitle('Kỹ thuật viên Demo (giả lập) – Kỹ thuật viên – Khoa Khám bệnh')).toBeInTheDocument()
    expect(new URLSearchParams(lastCall(calls, 'GET', '/api/v1/meetings/people')!.search).get('search') ?? '').toBe('')
    await user.keyboard('{Escape}')
    await pickPerson(user, screen.getByLabelText('Chủ trì'), 'Trưởng', 'Trưởng khoa Demo (giả lập) – Trưởng khoa – Khoa Nội tổng hợp')
    // Thư ký mặc định là người tạo.
    expect(screen.getAllByTitle('Bác sĩ Demo – Bác sĩ – Khoa Nội tổng hợp').length).toBeGreaterThan(0)

    await user.click(screen.getByText('Hằng tuần'))
    const until = day.add(14, 'day')
    await user.type(await screen.findByLabelText('Đến ngày'), `${until.format('DD/MM/YYYY')}{Enter}`)
    expect(await screen.findByText(`${describeRepeat(day.hour(8), 'Weekly', 1, until)}: 3 buổi.`)).toBeInTheDocument()

    await user.click(screen.getByLabelText('Mời cả khoa/phòng'))
    await user.click(await screen.findByTitle('Khoa Khám bệnh'))
    await user.click(screen.getByLabelText('Mời theo nhóm'))
    await user.click(await screen.findByTitle('Ban Giám đốc (giả lập) (2 người)'))
    // Số phút tính đi trễ khác mặc định (10) được gửi đi.
    const late = screen.getByLabelText('Tính đi trễ sau (phút)')
    await user.clear(late)
    await user.type(late, '15')

    await user.click(screen.getByRole('button', { name: 'Tạo cuộc họp' }))
    // Lỗi trùng phòng hiện ngay dưới ô Phòng họp (không chỉ ở đầu biểu mẫu).
    const roomError = await screen.findByText('Phòng Phòng họp A (giả lập) đã có cuộc họp: 08:00–09:00 (họp kín).')
    expect(roomError.closest('.ant-form-item')).toHaveTextContent('Phòng họp')
    expect(lastCall(calls, 'POST', '/api/v1/meetings')?.body).toEqual({
      title: 'Giao ban tuần (giả lập)',
      content: null,
      kind: 'Invited',
      isConfidential: false,
      capacity: null,
      startsAt: day.hour(8).toISOString(),
      endsAt: day.hour(9).toISOString(),
      roomId: 'r-1',
      location: null,
      chairUserId: 'u-tk',
      secretaryUserId: 'u-bacsi',
      lateAfterMinutes: 15,
      departmentId: 'd-noi',
      repeat: 'Weekly',
      repeatInterval: 1,
      repeatUntil: until.format('YYYY-MM-DD'),
      invitees: { userIds: [], departmentIds: ['d-kkb'], groupIds: ['g-1'], roleIds: [] },
    })

    await user.click(screen.getByRole('button', { name: 'Tạo cuộc họp' }))
    expect(await screen.findByRole('heading', { name: 'Giao ban tuần (giả lập)' })).toBeInTheDocument()
    expect(screen.getByText('Đã tạo 3 buổi họp.')).toBeInTheDocument()
    // Nhấn Enter trong ô ngày không gửi biểu mẫu: đúng 2 lần bấm Tạo cuộc họp.
    expect(calls.filter((c) => c.method === 'POST' && c.path === '/api/v1/meetings')).toHaveLength(2)
    expect(screen.getByText('Buổi 1/3 – Hằng tuần')).toBeInTheDocument()
  })

  it('người được mời: mở cuộc họp có thay đổi thì báo đã xem; tham dự, báo vắng phải có lý do, cử người thay', { timeout: 40_000 }, async () => {
    const user = userEvent.setup()
    let current = meeting({ actions: actions({ respond: true }) }, { changed: true })
    const answered = (response: 'Accepted' | 'Declined', note: string | null) =>
      (current = meeting(
        { actions: actions({ respond: true }), invitees: [...current.invitees.slice(0, 2), invitee({ response, responseNote: note })] },
        { me: { ...item().me, response } },
      ))
    const { calls } = mockApi({
      ...baseRoutes(staffSession()),
      'GET /api/v1/meetings/counts': counts({ changed: 1, pendingInvitations: 1 }),
      'GET /api/v1/meetings/m-1': () => current,
      'POST /api/v1/meetings/m-1/seen': () => noContent(),
      'POST /api/v1/meetings/m-1/answer': (call: ApiCall) => {
        const body = call.body as { response: 'Accepted' | 'Declined'; note: string | null }
        return answered(body.response, body.note)
      },
      'GET /api/v1/meetings/people': peopleRoute,
      'POST /api/v1/meetings/m-1/substitute': () =>
        (current = meeting(
          { actions: actions({ respond: true }) },
          { me: { ...item().me, response: 'Pending', substituteStatus: 'Pending', substituteName: 'Kỹ thuật viên Demo (giả lập)' } },
        )),
    })
    renderApp('/phong-hop/cua-toi/m-1')

    expect(await screen.findByRole('heading', { name: 'Giao ban chuyên môn (giả lập)' })).toBeInTheDocument()
    await waitFor(() => expect(lastCall(calls, 'POST', '/api/v1/meetings/m-1/seen')).toBeDefined())
    expect(screen.getByText('Bạn chưa trả lời lời mời.')).toBeInTheDocument()
    expect(screen.getByText(meetingWhen(at(8), at(9)))).toBeInTheDocument()
    expect(screen.getByText('Rà soát hồ sơ bệnh án (giả lập)')).toBeInTheDocument()
    // Chủ trì, thư ký không trả lời: ghi rõ vai trò.
    expect(screen.getByText('Người có tên (3)')).toBeInTheDocument()
    expect(screen.getByText('2 tham dự · 0 vắng · 1 chưa trả lời')).toBeInTheDocument()
    // Chủ trì, thư ký coi như tham dự; số người của họp mời là số người có tên.
    const people = screen.getByText('Người có tên (3)').closest('.ant-card') as HTMLElement
    expect(within(people).getAllByText('Tham dự')).toHaveLength(2)
    expect(screen.getByText('4 người có tên')).toBeInTheDocument()

    await user.click(screen.getByRole('button', { name: /Tham dự/ }))
    expect(await screen.findByText('Đã báo tham dự.')).toBeInTheDocument()
    expect(lastCall(calls, 'POST', '/api/v1/meetings/m-1/answer')?.body).toEqual({ response: 'Accepted', note: null })

    await user.click(screen.getByRole('button', { name: /Vắng/ }))
    const decline = await dialogTitled('Báo vắng')
    await user.click(within(decline).getByRole('button', { name: 'Báo vắng' }))
    expect(await within(decline).findByText('Nhập lý do vắng.')).toBeInTheDocument()
    await user.type(within(decline).getByLabelText('Lý do vắng'), 'Trực cấp cứu (giả lập)')
    await user.click(within(decline).getByRole('button', { name: 'Báo vắng' }))
    expect(await screen.findByText('Đã báo vắng.')).toBeInTheDocument()
    expect(lastCall(calls, 'POST', '/api/v1/meetings/m-1/answer')?.body).toEqual({ response: 'Declined', note: 'Trực cấp cứu (giả lập)' })

    await user.click(screen.getByRole('button', { name: /Cử người thay/ }))
    const substitute = await dialogTitled('Cử người dự thay')
    // Thư ký (Điều dưỡng Demo) đã có tên nên không có trong kết quả tìm.
    await user.type(within(substitute).getByLabelText('Người dự thay'), 'Demo')
    expect(await screen.findByTitle('Kỹ thuật viên Demo (giả lập) – Kỹ thuật viên – Khoa Khám bệnh')).toBeInTheDocument()
    expect(screen.queryByTitle('Điều dưỡng Demo (giả lập) – Điều dưỡng – Khoa Nội tổng hợp')).toBeNull()
    await user.click(screen.getByTitle('Kỹ thuật viên Demo (giả lập) – Kỹ thuật viên – Khoa Khám bệnh'))
    await user.type(within(substitute).getByLabelText('Lý do cử người thay'), 'Đi công tác (giả lập)')
    await user.click(within(substitute).getByRole('button', { name: 'Gửi đề nghị' }))
    expect(await screen.findByText('Đã gửi đề nghị cử người thay, chờ chủ trì hoặc thư ký duyệt.')).toBeInTheDocument()
    expect(lastCall(calls, 'POST', '/api/v1/meetings/m-1/substitute')?.body).toEqual({ substituteUserId: 'u-ktv', note: 'Đi công tác (giả lập)' })
    expect(await screen.findByText('Chờ duyệt người thay: Kỹ thuật viên Demo (giả lập)')).toBeInTheDocument()
  })

  it('chủ trì, thư ký: duyệt người dự thay (không đồng ý phải có lý do), bỏ tên, mời thêm theo vai trò, hủy cuộc họp', { timeout: 40_000 }, async () => {
    const user = userEvent.setup()
    const pending = invitee({ substituteStatus: 'Pending', substituteUserId: 'u-x', substituteName: 'Bác sĩ Thay (giả lập)', substituteForInviteeId: null })
    const lead = (extra: Partial<Meeting> = {}, summary: Partial<MeetingListItem> = {}) =>
      meeting(
        { actions: actions({ edit: true, cancel: true, invite: true, decideSubstitutes: true }), invitees: [...meeting().invitees.slice(0, 2), pending], ...extra },
        { me: { ...item().me, chair: true, organizer: true }, pendingSubstitutes: 1, ...summary },
      )
    let current = lead()
    const { calls } = mockApi({
      ...baseRoutes(staffSession()),
      'GET /api/v1/meetings/counts': counts({ substitutesToDecide: 1 }),
      'GET /api/v1/meetings/m-1': () => current,
      'POST /api/v1/meetings/m-1/invitees/i-1/substitute-decision': () => current,
      'DELETE /api/v1/meetings/m-1/invitees/i-1': () => (current = lead({ invitees: meeting().invitees.slice(0, 2) }, { pendingSubstitutes: 0 })),
      'GET /api/v1/meetings/roles': [{ id: 'ro-1', name: 'Bác sĩ', memberCount: 12 }],
      'GET /api/v1/meetings/groups': groups,
      'GET /api/v1/departments': departments,
      'POST /api/v1/meetings/m-1/invitees': () => current,
      'POST /api/v1/meetings/m-1/cancel': () =>
        (current = lead(
          { cancelReason: 'Đổi lịch công tác (giả lập)', cancelledByName: 'Trưởng khoa Demo (giả lập)', cancelledAtUtc: '2026-12-02T03:00:00Z', actions: actions() },
          { status: 'Cancelled' },
        )),
    })
    renderApp('/phong-hop/cua-toi/m-1')

    expect(await screen.findByText('Bác sĩ Thay (giả lập)')).toBeInTheDocument()
    expect(screen.getByText('Chờ duyệt')).toBeInTheDocument()
    await user.click(screen.getByRole('button', { name: 'Đồng ý' }))
    expect(await screen.findByText('Đã đồng ý Bác sĩ Thay (giả lập) dự thay.')).toBeInTheDocument()
    expect(lastCall(calls, 'POST', '/api/v1/meetings/m-1/invitees/i-1/substitute-decision')?.body).toEqual({ approve: true, note: null })

    await user.click(screen.getByRole('button', { name: 'Không đồng ý' }))
    const reject = await dialogTitled('Không đồng ý người dự thay Bác sĩ Thay (giả lập)')
    await user.click(within(reject).getByRole('button', { name: 'Không đồng ý' }))
    expect(await within(reject).findByText('Nhập lý do không đồng ý.')).toBeInTheDocument()
    await user.type(within(reject).getByLabelText('Lý do không đồng ý'), 'Cần người có chuyên môn (giả lập)')
    await user.click(within(reject).getByRole('button', { name: 'Không đồng ý' }))
    await waitFor(() =>
      expect(lastCall(calls, 'POST', '/api/v1/meetings/m-1/invitees/i-1/substitute-decision')?.body).toEqual({
        approve: false,
        note: 'Cần người có chuyên môn (giả lập)',
      }),
    )

    // Chủ trì, thư ký không bỏ tên được: chỉ người được mời có nút Bỏ tên.
    expect(screen.getAllByRole('button', { name: 'Bỏ tên' })).toHaveLength(1)
    await user.click(screen.getByRole('button', { name: 'Bỏ tên' }))
    await user.click(within(await popconfirm('Bỏ tên Bác sĩ Demo khỏi cuộc họp?')).getByRole('button', { name: 'Bỏ tên' }))
    await waitFor(() => expect(lastCall(calls, 'DELETE', '/api/v1/meetings/m-1/invitees/i-1')).toBeDefined())

    await user.click(screen.getByRole('button', { name: /Mời thêm/ }))
    const invite = await dialogTitled('Mời thêm')
    await user.click(within(invite).getByLabelText('Mời theo vai trò'))
    await user.click(await screen.findByTitle('Bác sĩ (12 người)'))
    await user.click(within(invite).getByRole('button', { name: 'Mời' }))
    await waitFor(() =>
      expect(lastCall(calls, 'POST', '/api/v1/meetings/m-1/invitees')?.body).toEqual({ userIds: [], departmentIds: [], groupIds: [], roleIds: ['ro-1'] }),
    )

    await user.click(screen.getByRole('button', { name: /Hủy cuộc họp/ }))
    const cancel = await dialogTitled('Hủy cuộc họp')
    await user.type(within(cancel).getByLabelText('Lý do hủy họp'), 'Đổi lịch công tác (giả lập)')
    await user.click(within(cancel).getByRole('button', { name: 'Hủy cuộc họp' }))
    expect(await screen.findByText(/Cuộc họp đã hủy \(Trưởng khoa Demo \(giả lập\)/)).toBeInTheDocument()
    expect(screen.getByText('Lý do: Đổi lịch công tác (giả lập)')).toBeInTheDocument()
    expect(lastCall(calls, 'POST', '/api/v1/meetings/m-1/cancel')?.body).toEqual({ reason: 'Đổi lịch công tác (giả lập)' })
  })

  it('Phòng HCQT duyệt đặt phòng: từng buổi, cả chuỗi họp định kỳ, không duyệt phải có lý do; họp kín chỉ thấy "Họp kín"', { timeout: 40_000 }, async () => {
    const user = userEvent.setup()
    const single = item({ id: 'm-1', roomStatus: 'Pending', me: { ...item().me, invited: false, response: null, substituteStatus: null } })
    const series = item({
      id: 'm-2',
      title: 'Họp kín',
      hidden: true,
      isConfidential: true,
      roomStatus: 'Pending',
      seriesId: 's-1',
      seriesRule: 'Hằng tuần, thứ Hai, đến 28/12/2026',
      chairName: '',
      secretaryName: '',
      me: { ...item().me, invited: false, response: null, substituteStatus: null },
    })
    const { calls } = mockApi({
      ...baseRoutes(hcqtSession()),
      'GET /api/v1/meetings/counts': counts({ roomRequests: 4 }),
      'GET /api/v1/meetings/room-requests': [
        { meeting: single, seriesPending: 1 },
        { meeting: series, seriesPending: 3 },
        // Buổi sau của cùng chuỗi: chỉ buổi sớm nhất có nút duyệt cả chuỗi.
        { meeting: { ...series, id: 'm-3', startsAtUtc: day.add(7, 'day').hour(8).toISOString(), endsAtUtc: day.add(7, 'day').hour(9).toISOString() }, seriesPending: 3 },
      ],
      'POST /api/v1/meetings/m-1/room-decision': () => meeting({}, single),
      'POST /api/v1/meetings/series/s-1/room-decision': { count: 3 },
    })
    renderApp('/phong-hop/duyet-phong')

    expect(await screen.findByRole('heading', { name: 'Duyệt đặt phòng' })).toBeInTheDocument()
    expect(await screen.findByText('Giao ban chuyên môn (giả lập)')).toBeInTheDocument()
    // Họp kín: tên là "Họp kín", không lặp thẻ Họp kín; số người, đơn vị vẫn có để xếp phòng.
    expect(screen.getAllByText('Họp kín', { selector: 'a' })).toHaveLength(2)
    expect(screen.queryByText('Họp kín', { selector: '.ant-tag' })).toBeNull()
    expect(screen.getAllByText('4 người có tên')).toHaveLength(3)
    expect(screen.getAllByRole('button', { name: 'Duyệt cả 3 buổi' })).toHaveLength(1)
    expect(screen.getAllByRole('button', { name: 'Không duyệt cả chuỗi' })).toHaveLength(1)
    expect(screen.getAllByText('Hằng tuần, thứ Hai, đến 28/12/2026 – 3 buổi đang chờ duyệt')).toHaveLength(2)
    expect(screen.getAllByTitle('4 việc cần chú ý').length).toBeGreaterThan(0)

    await user.click(screen.getAllByRole('button', { name: 'Duyệt' })[0])
    expect(await screen.findByText('Đã duyệt phòng.')).toBeInTheDocument()
    expect(lastCall(calls, 'POST', '/api/v1/meetings/m-1/room-decision')?.body).toEqual({ approve: true, note: null })

    await user.click(screen.getByRole('button', { name: 'Duyệt cả 3 buổi' }))
    await user.click(within(await popconfirm('Duyệt phòng cho cả 3 buổi đang chờ?')).getByRole('button', { name: 'Duyệt' }))
    await waitFor(() => expect(lastCall(calls, 'POST', '/api/v1/meetings/series/s-1/room-decision')?.body).toEqual({ approve: true, note: null }))

    await user.click(screen.getAllByRole('button', { name: 'Không duyệt' })[0])
    const reject = await dialogTitled('Không duyệt đặt phòng')
    await user.type(within(reject).getByLabelText('Lý do không duyệt'), 'Phòng đang sửa máy lạnh (giả lập)')
    await user.click(within(reject).getByRole('button', { name: 'Không duyệt' }))
    await waitFor(() =>
      expect(lastCall(calls, 'POST', '/api/v1/meetings/m-1/room-decision')?.body).toEqual({ approve: false, note: 'Phòng đang sửa máy lạnh (giả lập)' }),
    )
  })

  it('Phòng HCQT: thêm phòng họp, thêm nhóm mời có thành viên', { timeout: 40_000 }, async () => {
    const user = userEvent.setup()
    const { calls } = mockApi({
      ...baseRoutes(hcqtSession()),
      'GET /api/v1/meetings/counts': counts(),
      'GET /api/v1/meetings/rooms': [room, { ...room, id: 'r-2', name: 'Hội trường cũ (giả lập)', isActive: false }],
      'POST /api/v1/meetings/rooms': (call: ApiCall) => ({ ...room, id: 'r-3', ...(call.body as object) }),
      'GET /api/v1/meetings/groups': groups,
      'GET /api/v1/meetings/people': peopleRoute,
      'POST /api/v1/meetings/groups': (call: ApiCall) => ({ ...groups[0], id: 'g-2', ...(call.body as object) }),
    })
    renderApp('/phong-hop/danh-muc')

    expect(await screen.findByText('Hội trường cũ (giả lập)')).toBeInTheDocument()
    expect(screen.getByText('Ngưng sử dụng')).toBeInTheDocument()
    expect(new URLSearchParams(lastCall(calls, 'GET', '/api/v1/meetings/rooms')!.search).get('includeInactive')).toBe('true')

    await user.click(screen.getByRole('button', { name: /Thêm phòng họp/ }))
    const add = await dialogTitled('Thêm phòng họp')
    await user.type(within(add).getByLabelText('Tên phòng họp'), 'Phòng họp B (giả lập)')
    await user.type(within(add).getByLabelText('Vị trí'), 'Tầng 2 (giả lập)')
    await user.type(within(add).getByLabelText('Số chỗ ngồi'), '20')
    await user.click(within(add).getByRole('button', { name: 'Lưu' }))
    expect(await screen.findByText('Đã thêm Phòng họp B (giả lập).')).toBeInTheDocument()
    expect(lastCall(calls, 'POST', '/api/v1/meetings/rooms')?.body).toEqual({
      name: 'Phòng họp B (giả lập)',
      location: 'Tầng 2 (giả lập)',
      capacity: 20,
      equipment: null,
      note: null,
      isActive: true,
      screenUserId: null,
    })

    await user.click(screen.getByRole('tab', { name: 'Nhóm mời dự họp' }))
    expect(await screen.findByText('Ban Giám đốc (giả lập)')).toBeInTheDocument()
    await user.click(screen.getByRole('button', { name: /Thêm nhóm/ }))
    const group = await dialogTitled('Thêm nhóm mời dự họp')
    await user.type(within(group).getByLabelText('Tên nhóm'), 'Hội đồng thuốc (giả lập)')
    await user.click(within(group).getByRole('button', { name: 'Lưu' }))
    expect(await within(group).findByText('Chọn thành viên của nhóm.')).toBeInTheDocument()
    await pickPerson(user, within(group).getByLabelText('Thành viên'), 'Trưởng', 'Trưởng khoa Demo (giả lập) – Trưởng khoa – Khoa Nội tổng hợp')
    await user.click(within(group).getByRole('button', { name: 'Lưu' }))
    await waitFor(() =>
      expect(lastCall(calls, 'POST', '/api/v1/meetings/groups')?.body).toEqual({ name: 'Hội đồng thuốc (giả lập)', note: null, memberIds: ['u-tk'], isActive: true }),
    )
  })

  it('lịch phòng họp theo tuần: ô đã đặt, họp kín, sang tuần sau; bấm + đặt phòng ngày đó', { timeout: 40_000 }, async () => {
    const user = userEvent.setup()
    const monday = weekStart(day)
    const schedule: MeetingRoomSchedule = {
      rooms: [room, { ...room, id: 'r-2', name: 'Phòng họp B (giả lập)', capacity: 12, location: null }],
      bookings: [
        { meetingId: 'm-1', roomId: 'r-1', startsAtUtc: at(8), endsAtUtc: at(9), title: 'Giao ban chuyên môn (giả lập)', hidden: false, departmentName: 'Khoa Nội tổng hợp', organizerName: 'Trưởng khoa Demo (giả lập)', roomStatus: 'Approved', mine: true },
        { meetingId: 'm-2', roomId: 'r-2', startsAtUtc: at(14), endsAtUtc: at(16), title: 'Họp kín', hidden: true, departmentName: 'Ban Giám đốc', organizerName: null, roomStatus: 'Pending', mine: false },
      ],
    }
    const { calls } = mockApi({
      ...baseRoutes(staffSession()),
      'GET /api/v1/meetings/counts': counts(),
      'GET /api/v1/meetings/rooms/schedule': (call: ApiCall) =>
        new URLSearchParams(call.search).get('from') === monday.format('YYYY-MM-DD') ? schedule : { rooms: schedule.rooms, bookings: [] },
      'GET /api/v1/meetings/rooms': [room],
      'GET /api/v1/meetings/groups': [],
      'GET /api/v1/meetings/roles': [],
      'GET /api/v1/departments': departments,
    })
    renderApp(`/phong-hop/lich-phong?tuan=${monday.format('YYYY-MM-DD')}`)

    const table = await screen.findByRole('table', { name: 'Lịch phòng họp trong tuần' })
    expect(await within(table).findByText('Giao ban chuyên môn (giả lập)')).toBeInTheDocument()
    expect(within(table).getByText('Họp kín')).toBeInTheDocument()
    expect(within(table).getByText('Ban Giám đốc')).toBeInTheDocument()
    // Cuộc họp của tôi mở được chi tiết; họp kín của người khác thì không.
    expect(within(table).getByText('Giao ban chuyên môn (giả lập)').closest('a')).toHaveAttribute('href', '/phong-hop/cua-toi/m-1')
    expect(within(table).getByText('Họp kín').closest('a')).toBeNull()
    expect(within(table).getByRole('columnheader', { name: new RegExp(`Thứ Hai.*${monday.format('DD/MM')}`) })).toBeInTheDocument()
    const call = lastCall(calls, 'GET', '/api/v1/meetings/rooms/schedule')!
    expect(new URLSearchParams(call.search).get('to')).toBe(monday.add(6, 'day').format('YYYY-MM-DD'))

    await user.click(screen.getByRole('button', { name: 'Tuần sau' }))
    await waitFor(() =>
      expect(new URLSearchParams(lastCall(calls, 'GET', '/api/v1/meetings/rooms/schedule')!.search).get('from')).toBe(monday.add(7, 'day').format('YYYY-MM-DD')),
    )
    await waitFor(() => expect(screen.queryByText('Giao ban chuyên môn (giả lập)')).toBeNull())

    const target = monday.add(8, 'day')
    await user.click(screen.getByRole('button', { name: `Đặt Phòng họp B (giả lập) ngày ${target.format('DD/MM/YYYY')}` }))
    expect(await screen.findByRole('heading', { name: 'Tạo cuộc họp' })).toBeInTheDocument()
    expect(await screen.findByText(`Phòng còn trống cả ngày ${target.format('DD/MM/YYYY')}.`)).toBeInTheDocument()
  })

  it('trang Tổng quan nhắc cuộc họp hôm nay, lời mời chưa trả lời; không có gì thì không hiện', { timeout: 30_000 }, async () => {
    mockApi({
      ...baseRoutes(session({ permissions: [Permissions.MeetingsUse] })),
      'GET /api/v1/meetings/counts': counts({ today: 1, pendingInvitations: 2 }),
    })
    renderApp('/')
    expect(await screen.findByText('Phòng họp: 1 cuộc họp hôm nay, 2 lời mời chưa trả lời.')).toBeInTheDocument()
    expect(screen.getByRole('link', { name: 'Cuộc họp của tôi' })).toHaveAttribute('href', '/phong-hop/cua-toi')
  })
})
