import { screen, waitFor, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import dayjs from 'dayjs'
import type { ReactNode } from 'react'
import { afterEach, describe, expect, it, vi } from 'vitest'
import type { Meeting, MeetingListItem } from '../../api/meetings'
import { Permissions } from '../../auth/permissions'
import { lastCall } from '../../test/equipmentFixtures'
import { baseRoutes, session } from '../../test/fixtures'
import { LIST_AFTER, NO_AFTER_ACTIONS, NO_AFTER_MEETING, NOT_LOCKED } from '../../test/meetingFixtures'
import { mockApi, problem, type ApiCall } from '../../test/mockApi'
import { renderApp } from '../../test/renderApp'
import { punchDeviceStore } from '../attendance/punchDevice'
import { meetingQrUrl, personalQrText } from './meetingCheckIn'

// Camera giả lập: ô nhập nội dung mã và nút "quét" thay cho camera thật (jsdom không có camera).
vi.mock('../patients/CameraScannerModal', () => ({
  default: ({ title, onDetected, onClose, footer, continuous }: { title: string; onDetected: (raw: string) => void; onClose: () => void; footer?: ReactNode; continuous?: boolean }) => (
    <div role="dialog" aria-label={title}>
      <input aria-label="Nội dung mã giả lập" />
      <button type="button" onClick={(e) => onDetected(((e.currentTarget.parentElement as HTMLElement).querySelector('input') as HTMLInputElement).value)}>
        Quét mã giả lập
      </button>
      <span>{continuous ? 'Quét liên tục' : 'Quét một lần'}</span>
      {footer}
      <button type="button" onClick={onClose}>
        Đóng camera
      </button>
    </div>
  ),
}))

// Dữ liệu giả lập cho test (không phải dữ liệu thật).
const MEETING_ID = '0193a1b2-c3d4-7e5f-8a9b-0c1d2e3f4a5b'
const WALK_IN = '0193a1b2-c3d4-7e5f-8a9b-0c1d2e3f4a7d'
const CODE = 'abcdef0123456789abcd'
const start = dayjs().add(5, 'minute').second(0).millisecond(0)

const summary = (overrides: Partial<MeetingListItem> = {}): MeetingListItem => ({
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
  me: {
    organizer: true,
    chair: false,
    secretary: true,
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

const meeting = (): Meeting => ({
  summary: summary(),
  content: null,
  organizerUserId: 'u-tk',
  chairUserId: 'u-bs',
  secretaryUserId: 'u-tk',
  cancelReason: null,
  cancelledByName: null,
  cancelledAtUtc: null,
  roomDecidedByName: null,
  roomDecisionNote: null,
  roomDecidedAtUtc: null,
  seriesIndex: null,
  seriesTotal: null,
  invitees: [],
  actions: {
    edit: true,
    cancel: true,
    invite: true,
    respond: false,
    register: false,
    unregister: false,
    decideSubstitutes: false,
    decideRoom: false,
    revokeRoom: false,
    checkInCode: true,
    markAttendance: true,
    ...NO_AFTER_ACTIONS,
  },
  checkIn: { lateAfterMinutes: 10, opensAtUtc: start.subtract(15, 'minute').toISOString(), open: true, expected: 3, present: 0, late: 0, absent: 0, ...NOT_LOCKED },
  ...NO_AFTER_MEETING,
})

describe('Điểm danh họp – quét bằng camera', () => {
  afterEach(() => {
    vi.restoreAllMocks()
    window.localStorage.clear()
  })

  it('thư ký quét mã cá nhân liên tục: người chưa có tên được thêm; mã khác loại, lỗi máy chủ hiện ngay dưới khung camera', { timeout: 30_000 }, async () => {
    const user = userEvent.setup()
    const arrived = dayjs().second(0).millisecond(0)
    let scans = 0
    const { calls } = mockApi({
      ...baseRoutes(session({ id: 'u-tk', permissions: [Permissions.MeetingsUse] })),
      [`GET /api/v1/meetings/${MEETING_ID}`]: meeting(),
      [`POST /api/v1/meetings/${MEETING_ID}/attendance/scan`]: (call: ApiCall) => {
        scans += 1
        if ((call.body as { userId: string }).userId !== WALK_IN) {
          return problem(422, 'Mã QR đã hết hạn: quét lại mã đang hiện.')
        }
        return { meeting: meeting(), fullName: 'Kỹ thuật viên Demo (giả lập)', checkedInAtUtc: arrived.toISOString(), lateMinutes: 0, duplicate: false, added: true }
      },
    })
    renderApp(`/phong-hop/cua-toi/${MEETING_ID}`)

    await user.click(await screen.findByRole('button', { name: /Quét mã cá nhân/ }))
    const camera = await screen.findByRole('dialog', { name: 'Quét mã cá nhân của người dự' })
    expect(within(camera).getByText('Quét liên tục')).toBeInTheDocument()

    const input = within(camera).getByLabelText('Nội dung mã giả lập')
    await user.type(input, personalQrText({ userId: WALK_IN, step: 59_000_003, code: CODE, seq: 0 }))
    await user.click(within(camera).getByRole('button', { name: 'Quét mã giả lập' }))
    expect(await within(camera).findByText(`Kỹ thuật viên Demo (giả lập): có mặt ${arrived.format('HH:mm')} – đã thêm vào danh sách.`)).toBeInTheDocument()
    expect(lastCall(calls, 'POST', `/api/v1/meetings/${MEETING_ID}/attendance/scan`)?.body).toEqual({ userId: WALK_IN, step: 59_000_003, code: CODE, seq: 0 })

    // Mã của cuộc họp (không phải mã cá nhân): báo ngay, không gửi máy chủ.
    await user.clear(input)
    await user.type(input, meetingQrUrl({ meetingId: MEETING_ID, step: 1, code: CODE, seq: 0 }))
    await user.click(within(camera).getByRole('button', { name: 'Quét mã giả lập' }))
    expect(await within(camera).findByText('Mã vừa quét không phải mã cá nhân điểm danh họp.')).toBeInTheDocument()
    expect(scans).toBe(1)

    // Máy chủ từ chối (mã hết hạn): câu báo của máy chủ.
    await user.clear(input)
    await user.type(input, personalQrText({ userId: '0193a1b2-c3d4-7e5f-8a9b-0c1d2e3f4a8e', step: 59_000_003, code: CODE, seq: 0 }))
    await user.click(within(camera).getByRole('button', { name: 'Quét mã giả lập' }))
    expect(await within(camera).findByText('Mã QR đã hết hạn: quét lại mã đang hiện.')).toBeInTheDocument()
    expect(scans).toBe(2)

    await user.click(within(camera).getByRole('button', { name: 'Đóng camera' }))
    await waitFor(() => expect(screen.queryByRole('dialog', { name: 'Quét mã cá nhân của người dự' })).not.toBeInTheDocument())
  })

  it('người dự quét mã tại phòng trong phần mềm: gửi mã đọc được; mã khác loại thì báo, không gửi', { timeout: 30_000 }, async () => {
    const user = userEvent.setup()
    punchDeviceStore.set('u-dd', 'khoa-dien-thoai')
    const arrived = dayjs().second(0).millisecond(0)
    const { calls } = mockApi({
      ...baseRoutes(session({ id: 'u-dd', permissions: [Permissions.MeetingsUse, Permissions.AttendanceSelf] })),
      'GET /api/v1/meetings/mine': [],
      'POST /api/v1/meetings/checkin': {
        meeting: summary({ me: { ...summary().me, organizer: false, secretary: false } }),
        checkedInAtUtc: arrived.toISOString(),
        lateMinutes: 3,
        duplicate: false,
        registered: false,
      },
    })
    renderApp('/phong-hop/diem-danh')

    await user.click(await screen.findByRole('button', { name: /Quét mã QR tại phòng họp/ }))
    let camera = await screen.findByRole('dialog', { name: 'Quét mã QR điểm danh họp' })
    expect(within(camera).getByText('Quét một lần')).toBeInTheDocument()
    await user.type(within(camera).getByLabelText('Nội dung mã giả lập'), personalQrText({ userId: WALK_IN, step: 1, code: CODE, seq: 0 }))
    await user.click(within(camera).getByRole('button', { name: 'Quét mã giả lập' }))
    expect(await screen.findByText(/Mã vừa quét không phải mã điểm danh họp/)).toBeInTheDocument()
    expect(lastCall(calls, 'POST', '/api/v1/meetings/checkin')).toBeUndefined()

    await user.click(screen.getByRole('button', { name: /Quét mã QR tại phòng họp/ }))
    camera = await screen.findByRole('dialog', { name: 'Quét mã QR điểm danh họp' })
    await user.type(within(camera).getByLabelText('Nội dung mã giả lập'), meetingQrUrl({ meetingId: MEETING_ID, step: 59_000_004, code: CODE, seq: 0 }))
    await user.click(within(camera).getByRole('button', { name: 'Quét mã giả lập' }))

    expect(await screen.findByText(`Đã điểm danh lúc ${arrived.format('HH:mm')} (đi trễ 3 phút).`)).toBeInTheDocument()
    expect(lastCall(calls, 'POST', '/api/v1/meetings/checkin')?.body).toEqual({ meetingId: MEETING_ID, step: 59_000_004, code: CODE, seq: 0 })
    expect(screen.getByText(`Đi trễ 3 phút (${arrived.format('HH:mm')})`)).toBeInTheDocument()
  })
})
