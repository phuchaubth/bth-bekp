import { render, screen, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import dayjs from 'dayjs'
import { afterEach, describe, expect, it, vi } from 'vitest'
import type { Meeting, MeetingActions, MeetingInvitee, MeetingListItem, MeetingMyRole, MeetingProgress } from '../../api/meetings'
import { Permissions } from '../../auth/permissions'
import { lastCall } from '../../test/equipmentFixtures'
import { baseRoutes, session } from '../../test/fixtures'
import { LIST_AFTER, NO_AFTER_ACTIONS, NO_AFTER_MEETING, NOT_LOCKED } from '../../test/meetingFixtures'
import { mockApi, type ApiCall } from '../../test/mockApi'
import { renderApp } from '../../test/renderApp'
import { lateRuleText } from './meetingHelpers'
import { ProgressTag } from './MeetingParts'

/**
 * Quyết định 95b, 95c: thư ký bấm Bắt đầu họp, Kết thúc họp; đến giờ mà chưa bấm thì "Chờ bắt đầu"; đi trễ tính từ lúc bấm Bắt đầu;
 * đổi giờ họp mọi lúc trước khi kết thúc, phải ghi lý do, người được mời thấy lý do. Dữ liệu giả lập cho test (không phải dữ liệu thật).
 */
const MEETING_ID = 'm-1'
const MEETING_PATH = `/api/v1/meetings/${MEETING_ID}`
const secretarySession = () => session({ id: 'u-tk', fullName: 'Trưởng khoa Demo (giả lập)', permissions: [Permissions.MeetingsUse] })
const staffSession = () => session({ id: 'u-dd', fullName: 'Điều dưỡng Demo (giả lập)', permissions: [Permissions.LeaveRequest] })

/** Giờ họp: 5 phút trước (đã đến giờ, điểm danh đang mở). */
const start = dayjs().subtract(5, 'minute').second(0).millisecond(0)

const role = (overrides: Partial<MeetingMyRole> = {}): MeetingMyRole => ({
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
  ...overrides,
})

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
  attendingCount: 3,
  inviteeCount: 3,
  capacity: null,
  me: role(),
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

const NO_ACTIONS: MeetingActions = {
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
}

const NO_PROGRESS: MeetingProgress = {
  startedAtUtc: null,
  startedByName: null,
  endedAtUtc: null,
  endedByName: null,
  rescheduleNote: null,
  rescheduledByName: null,
  rescheduledAtUtc: null,
}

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
  invitees: [
    invitee({ id: 'i-bs', userId: 'u-bs', fullName: 'Bác sĩ Demo (giả lập)', source: 'Lead', isChair: true }),
    invitee({ id: 'i-tk', userId: 'u-tk', fullName: 'Trưởng khoa Demo (giả lập)', source: 'Lead', isSecretary: true }),
    invitee(),
  ],
  actions: NO_ACTIONS,
  checkIn: {
    lateAfterMinutes: 10,
    opensAtUtc: start.subtract(15, 'minute').toISOString(),
    open: true,
    expected: 3,
    present: 0,
    late: 0,
    absent: 0,
    ...NOT_LOCKED,
  },
  ...NO_AFTER_MEETING,
  progress: NO_PROGRESS,
  ...overrides,
})

const secretaryRole = role({ organizer: true, secretary: true })
const popconfirm = async (title: string) => (await screen.findByText(title)).closest('.ant-popover') as HTMLElement
const dialogTitled = async (title: string) => (await screen.findByText(title, { selector: '.ant-modal-title' })).closest<HTMLElement>('[role="dialog"]')!

afterEach(() => vi.restoreAllMocks())

describe('Bắt đầu, kết thúc, đổi giờ họp (quyết định 95)', () => {
  it('nhãn trạng thái: chưa đến giờ không có nhãn; đến giờ chưa bấm Bắt đầu là Chờ bắt đầu; đã bấm là Đang họp', () => {
    const { rerender } = render(<ProgressTag item={item({ startsAtUtc: dayjs().add(30, 'minute').toISOString() })} />)
    expect(screen.queryByText('Chờ bắt đầu')).not.toBeInTheDocument()
    rerender(<ProgressTag item={item()} />)
    expect(screen.getByText('Chờ bắt đầu')).toBeInTheDocument()
    rerender(<ProgressTag item={item({ startedAtUtc: start.toISOString() })} />)
    expect(screen.getByText('Đang họp')).toBeInTheDocument()
    rerender(<ProgressTag item={item({ startedAtUtc: start.toISOString(), ended: true })} />)
    expect(screen.queryByText('Đang họp')).not.toBeInTheDocument()
    rerender(<ProgressTag item={item({ status: 'Cancelled' })} />)
    expect(screen.queryByText('Chờ bắt đầu')).not.toBeInTheDocument()
  })

  it('câu báo đi trễ tính từ lúc bấm Bắt đầu, chưa bấm thì chưa ai đi trễ', () => {
    const started = dayjs('2026-12-07T07:32:00')
    expect(lateRuleText(started.toISOString(), 10)).toBe('Đến sau 07:42 là đi trễ')
    expect(lateRuleText(null, 10)).toBe('Chưa bắt đầu họp: đi trễ tính từ lúc thư ký bấm Bắt đầu thêm 10 phút')
  })

  it('thư ký: Bắt đầu họp rồi Kết thúc họp; diễn biến ghi ai bấm, lúc nào', { timeout: 30_000 }, async () => {
    const user = userEvent.setup()
    let current = meeting({ actions: { ...NO_ACTIONS, start: true, reschedule: true, markAttendance: true } }, { me: secretaryRole })
    const startedAt = dayjs().second(0).millisecond(0)
    const { calls } = mockApi({
      ...baseRoutes(secretarySession()),
      [`GET ${MEETING_PATH}`]: () => current,
      [`POST ${MEETING_PATH}/seen`]: {},
      [`POST ${MEETING_PATH}/start`]: () =>
        (current = {
          ...current,
          summary: { ...current.summary, startedAtUtc: startedAt.toISOString() },
          actions: { ...current.actions, start: false, end: true },
          progress: { ...NO_PROGRESS, startedAtUtc: startedAt.toISOString(), startedByName: 'Trưởng khoa Demo (giả lập)' },
        }),
      [`POST ${MEETING_PATH}/end`]: () =>
        (current = {
          ...current,
          summary: { ...current.summary, ended: true, endsAtUtc: startedAt.add(20, 'minute').toISOString() },
          actions: { ...current.actions, end: false, reschedule: false, markAttendance: false, lockAttendance: true },
          progress: { ...current.progress!, endedAtUtc: startedAt.add(20, 'minute').toISOString(), endedByName: 'Trưởng khoa Demo (giả lập)' },
        }),
    })
    renderApp(`/phong-hop/cua-toi/${MEETING_ID}`)

    expect(await screen.findByText('Chờ bắt đầu')).toBeInTheDocument()
    expect(screen.getByText(/Chưa bắt đầu họp: đi trễ tính từ lúc thư ký bấm Bắt đầu thêm 10 phút/)).toBeInTheDocument()
    expect(screen.queryByRole('button', { name: /Kết thúc họp/ })).not.toBeInTheDocument()

    await user.click(screen.getByRole('button', { name: /Bắt đầu họp/ }))
    await user.click(within(await popconfirm('Bắt đầu cuộc họp?')).getByRole('button', { name: 'Bắt đầu' }))
    expect(await screen.findByText('Đã bắt đầu cuộc họp.')).toBeInTheDocument()
    expect(lastCall(calls, 'POST', `${MEETING_PATH}/start`)).toBeDefined()
    expect(await screen.findByText('Đang họp')).toBeInTheDocument()
    expect(screen.getByText(new RegExp(`^Bắt đầu ${startedAt.format('DD/MM/YYYY HH:mm')} \\(Trưởng khoa Demo \\(giả lập\\)\\)$`))).toBeInTheDocument()
    expect(screen.getByText(new RegExp(`Đến sau ${startedAt.add(10, 'minute').format('HH:mm')} là đi trễ`))).toBeInTheDocument()
    expect(screen.queryByRole('button', { name: /Bắt đầu họp/ })).not.toBeInTheDocument()

    await user.click(screen.getByRole('button', { name: /Kết thúc họp/ }))
    await user.click(within(await popconfirm('Kết thúc cuộc họp?')).getByRole('button', { name: 'Kết thúc' }))
    expect(await screen.findByText('Đã kết thúc cuộc họp.')).toBeInTheDocument()
    expect(lastCall(calls, 'POST', `${MEETING_PATH}/end`)).toBeDefined()
    expect(await screen.findByText('Đã kết thúc')).toBeInTheDocument()
    expect(screen.getByText(/, kết thúc .*\(Trưởng khoa Demo \(giả lập\)\)$/)).toBeInTheDocument()
    expect(screen.queryByRole('button', { name: /Kết thúc họp/ })).not.toBeInTheDocument()
    expect(screen.queryByRole('button', { name: /Đổi giờ họp/ })).not.toBeInTheDocument()
  })

  it('đổi giờ khi chưa bắt đầu: phải ghi lý do, gửi giờ mới và lý do', { timeout: 30_000 }, async () => {
    const user = userEvent.setup()
    const later = dayjs().add(1, 'day').hour(8).minute(0).second(0).millisecond(0)
    const current = meeting({ actions: { ...NO_ACTIONS, reschedule: true } }, { me: secretaryRole, startsAtUtc: later.toISOString(), endsAtUtc: later.add(1, 'hour').toISOString() })
    const { calls } = mockApi({
      ...baseRoutes(secretarySession()),
      [`GET ${MEETING_PATH}`]: current,
      [`POST ${MEETING_PATH}/seen`]: {},
      [`POST ${MEETING_PATH}/reschedule`]: (call: ApiCall) => ({
        ...current,
        progress: { ...NO_PROGRESS, rescheduleNote: (call.body as { reason: string }).reason, rescheduledByName: 'Trưởng khoa Demo (giả lập)', rescheduledAtUtc: dayjs().toISOString() },
      }),
    })
    renderApp(`/phong-hop/cua-toi/${MEETING_ID}`)

    await user.click(await screen.findByRole('button', { name: /Đổi giờ họp/ }))
    const dialog = await dialogTitled('Đổi giờ họp')
    expect(within(dialog).getByLabelText('Ngày họp')).toBeInTheDocument()
    await user.click(within(dialog).getByRole('button', { name: 'Đổi giờ' }))
    expect(await within(dialog).findByText('Nhập lý do đổi giờ.')).toBeInTheDocument()
    expect(lastCall(calls, 'POST', `${MEETING_PATH}/reschedule`)).toBeUndefined()

    await user.type(within(dialog).getByLabelText('Lý do đổi giờ'), 'Chủ trì bận đột xuất (giả lập)')
    await user.click(within(dialog).getByRole('button', { name: 'Đổi giờ' }))
    expect(await screen.findByText('Đã đổi giờ họp.')).toBeInTheDocument()
    expect(lastCall(calls, 'POST', `${MEETING_PATH}/reschedule`)?.body).toEqual({
      startsAt: later.toISOString(),
      endsAt: later.add(1, 'hour').toISOString(),
      reason: 'Chủ trì bận đột xuất (giả lập)',
    })
  })

  it('đổi giờ khi đang họp: chỉ chọn giờ kết thúc, giờ bắt đầu giữ nguyên', { timeout: 30_000 }, async () => {
    const user = userEvent.setup()
    const current = meeting(
      { actions: { ...NO_ACTIONS, end: true, reschedule: true }, progress: { ...NO_PROGRESS, startedAtUtc: start.toISOString(), startedByName: 'Trưởng khoa Demo (giả lập)' } },
      { me: secretaryRole, startedAtUtc: start.toISOString() },
    )
    const { calls } = mockApi({
      ...baseRoutes(secretarySession()),
      [`GET ${MEETING_PATH}`]: current,
      [`POST ${MEETING_PATH}/seen`]: {},
      [`POST ${MEETING_PATH}/reschedule`]: current,
    })
    renderApp(`/phong-hop/cua-toi/${MEETING_ID}`)

    await user.click(await screen.findByRole('button', { name: /Đổi giờ họp/ }))
    const dialog = await dialogTitled('Đổi giờ họp')
    expect(within(dialog).getByText(/Cuộc họp đã bắt đầu: chỉ đổi được giờ kết thúc/)).toBeInTheDocument()
    expect(within(dialog).queryByLabelText('Ngày họp')).not.toBeInTheDocument()
    expect(within(dialog).getByLabelText('Giờ kết thúc mới')).toBeInTheDocument()
    await user.type(within(dialog).getByLabelText('Lý do đổi giờ'), 'Kéo dài thảo luận (giả lập)')
    await user.click(within(dialog).getByRole('button', { name: 'Đổi giờ' }))
    expect(await screen.findByText('Đã đổi giờ họp.')).toBeInTheDocument()
    expect(lastCall(calls, 'POST', `${MEETING_PATH}/reschedule`)?.body).toEqual({
      startsAt: start.toISOString(),
      endsAt: start.add(1, 'hour').toISOString(),
      reason: 'Kéo dài thảo luận (giả lập)',
    })
  })

  it('người được mời (nhân viên chưa có quyền dùng phòng họp): thấy giờ đã đổi và lý do, không có nút của thư ký', { timeout: 30_000 }, async () => {
    mockApi({
      ...baseRoutes(staffSession()),
      [`GET ${MEETING_PATH}`]: meeting(
        { progress: { ...NO_PROGRESS, rescheduleNote: 'Chủ trì bận đột xuất (giả lập)', rescheduledByName: 'Trưởng khoa Demo (giả lập)', rescheduledAtUtc: start.subtract(1, 'hour').toISOString() } },
        { changed: true },
      ),
      [`POST ${MEETING_PATH}/seen`]: {},
    })
    renderApp(`/phong-hop/cua-toi/${MEETING_ID}`)

    expect(await screen.findByText(/^Giờ họp đã đổi \(Trưởng khoa Demo \(giả lập\), .*\): /)).toBeInTheDocument()
    expect(screen.getByText('Lý do: Chủ trì bận đột xuất (giả lập)')).toBeInTheDocument()
    expect(screen.getByText('Chờ bắt đầu')).toBeInTheDocument()
    expect(screen.queryByRole('button', { name: /Bắt đầu họp/ })).not.toBeInTheDocument()
    expect(screen.queryByRole('button', { name: /Đổi giờ họp/ })).not.toBeInTheDocument()
  })
})
