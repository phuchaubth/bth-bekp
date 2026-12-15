import { act, screen, waitFor, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import dayjs from 'dayjs'
import { afterEach, describe, expect, it, vi } from 'vitest'
import type {
  Meeting,
  MeetingActions,
  MeetingCounts,
  MeetingInvitee,
  MeetingInviteeAttendance,
  MeetingListItem,
  MeetingMinutes,
  MeetingMyRole,
  MeetingTask,
  MeetingTaskActions,
} from '../../api/meetings'
import { Permissions } from '../../auth/permissions'
import { lastCall } from '../../test/equipmentFixtures'
import { baseRoutes, session } from '../../test/fixtures'
import { LIST_AFTER, meetingFile, meetingTask, NO_AFTER_ACTIONS, NO_AFTER_COUNTS, NO_AFTER_MEETING, NOT_LOCKED } from '../../test/meetingFixtures'
import { mockApi, problem, type ApiCall } from '../../test/mockApi'
import { renderApp } from '../../test/renderApp'
import { afterMeetingNotes, dueDateText, isDueDateDisabled, meetingDocumentName, parseTaskFilter, taskMatches, type TaskFilter } from './meetingAfter'
import { formatFileSize, meetingFileProblem, uploadMeetingFile } from './meetingUpload'

// Dữ liệu giả lập cho test (không phải dữ liệu thật).
const MEETING_ID = 'm-1'
const MEETING_PATH = `/api/v1/meetings/${MEETING_ID}`
const secretarySession = () => session({ id: 'u-tk', fullName: 'Trưởng khoa Demo (giả lập)', permissions: [Permissions.MeetingsUse] })
const chairSession = () => session({ id: 'u-bs', fullName: 'Bác sĩ Demo (giả lập)', permissions: [Permissions.MeetingsUse] })
const staffSession = () => session({ id: 'u-dd', fullName: 'Điều dưỡng Demo (giả lập)', permissions: [Permissions.MeetingsUse] })

/** Cuộc họp đã kết thúc: bắt đầu 2 giờ trước, họp 1 giờ. */
const start = dayjs().subtract(2, 'hour').second(0).millisecond(0)
const stamp = start.format('YYYYMMDD-HHmm')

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
  ended: true,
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
    open: false,
    expected: null,
    present: null,
    late: null,
    absent: null,
    ...NOT_LOCKED,
  },
  ...NO_AFTER_MEETING,
  ...overrides,
})

const minutes = (overrides: Partial<MeetingMinutes> = {}): MeetingMinutes => ({
  status: 'Draft',
  body: null,
  conclusion: null,
  writtenByName: 'Trưởng khoa Demo (giả lập)',
  updatedAtUtc: start.add(70, 'minute').toISOString(),
  submittedByName: null,
  submittedAtUtc: null,
  returnNote: null,
  returnedByName: null,
  returnedAtUtc: null,
  approvedByName: null,
  approvedAtUtc: null,
  signingEnabled: false,
  secretarySignedByName: null,
  secretarySignedAtUtc: null,
  chairSignedByName: null,
  chairSignedAtUtc: null,
  ...overrides,
})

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

const NO_TASK_ACTIONS: MeetingTaskActions = { edit: false, cancel: false, confirm: false, return: false, progress: false, report: false, attach: false }

const noteOf = (call: ApiCall) => (call.body as { note: string | null }).note

/** Tên các file được tải về (saveBlob bấm vào thẻ a có thuộc tính download); bản xem PDF dùng địa chỉ blob giả. */
function captureDownloads() {
  const saved: string[] = []
  URL.createObjectURL = vi.fn(() => 'blob:test/tai-ve')
  URL.revokeObjectURL = vi.fn()
  vi.spyOn(HTMLAnchorElement.prototype, 'click').mockImplementation(function (this: HTMLAnchorElement) {
    saved.push(this.download)
  })
  return saved
}

const fileResponse = (contentType: string, fileName: string) => () =>
  new Response('noi-dung-gia-lap', {
    headers: { 'Content-Type': contentType, 'Content-Disposition': `attachment; filename=${fileName}; filename*=UTF-8''${encodeURIComponent(fileName)}` },
  })

const pdfResponse = () => new Response('%PDF-1.7', { headers: { 'Content-Type': 'application/pdf' } })

const popconfirm = async (title: string) => (await screen.findByText(title)).closest('.ant-popover') as HTMLElement

/**
 * Hộp thoại theo tiêu đề: môi trường test đặt mọi id là "test-id", nên khi đã có ngăn kéo hoặc hộp thoại khác thì tên truy cập của hộp
 * thoại mới trùng tên cái trước; tìm theo chữ tiêu đề cho chắc.
 */
const dialogTitled = async (title: string) => (await screen.findByText(title, { selector: '.ant-modal-title' })).closest<HTMLElement>('[role="dialog"]')!

/** Ngăn chi tiết việc: Drawer không có tên truy cập nên tìm theo tiêu đề ngăn (trang cũng có tiêu đề "Việc sau họp"). */
const taskDrawer = async () => (await screen.findByText('Việc sau họp', { selector: '.ant-drawer-title' })).closest<HTMLElement>('[role="dialog"]')!

/** Điểm danh từng người (máy chủ gửi cho người tổ chức, chủ trì, thư ký). */
const attended = (status: MeetingInviteeAttendance['status'], note: string | null = null): MeetingInviteeAttendance => ({
  status,
  checkedInAtUtc: status === 'Present' ? start.subtract(5, 'minute').toISOString() : null,
  method: status === 'Present' ? 'RoomCode' : 'None',
  lateMinutes: 0,
  byName: note ? 'Trưởng khoa Demo (giả lập)' : null,
  note,
})

describe('Sau họp – hàm dùng chung', () => {
  afterEach(() => {
    vi.restoreAllMocks()
  })

  it('bộ lọc việc: Chưa xong gồm cả việc đã báo xong; giá trị lạ trên địa chỉ trang về Chưa xong', () => {
    const statuses = ['Assigned', 'InProgress', 'Reported', 'Done', 'Cancelled'] as const
    const matching = (filter: TaskFilter) => statuses.filter((status) => taskMatches({ status }, filter))
    expect(matching('open')).toEqual(['Assigned', 'InProgress', 'Reported'])
    expect(matching('reported')).toEqual(['Reported'])
    expect(matching('done')).toEqual(['Done'])
    expect(matching('cancelled')).toEqual(['Cancelled'])
    expect(matching('all')).toEqual([...statuses])
    expect(parseTaskFilter(null)).toBe('open')
    expect(parseTaskFilter('xoa-het')).toBe('open')
    expect(parseTaskFilter('done')).toBe('done')
  })

  it('hạn hoàn thành chọn được từ hôm nay đến 2 năm sau; hiện ngày theo kiểu Việt Nam', () => {
    const today = dayjs('2026-12-02T15:30:00')
    expect(isDueDateDisabled(dayjs('2026-12-01T23:59:00'), today)).toBe(true)
    expect(isDueDateDisabled(dayjs('2026-12-02T00:00:00'), today)).toBe(false)
    expect(isDueDateDisabled(today.add(730, 'day'), today)).toBe(false)
    expect(isDueDateDisabled(today.add(731, 'day'), today)).toBe(true)
    expect(dueDateText('2026-12-09')).toBe('09/12/2026')
  })

  it('tên file tải về theo giờ họp như máy chủ đặt', () => {
    const at = dayjs('2026-12-02T08:05:00').toISOString()
    expect(meetingDocumentName('danh-sach-du-hop', at, 'pdf')).toBe('danh-sach-du-hop-20261202-0805.pdf')
    expect(meetingDocumentName('danh-sach-du-hop', at, 'xlsx')).toBe('danh-sach-du-hop-20261202-0805.xlsx')
    expect(meetingDocumentName('bien-ban-hop', at, 'pdf')).toBe('bien-ban-hop-20261202-0805.pdf')
  })

  it('việc chờ ở danh sách: người tổ chức, thư ký chưa chốt điểm danh cuộc họp đã kết thúc; chủ trì có biên bản chờ duyệt', () => {
    expect(afterMeetingNotes(item({ me: role({ secretary: true }) }))).toEqual(['Chưa chốt điểm danh'])
    expect(afterMeetingNotes(item({ me: role({ organizer: true }) }))).toEqual(['Chưa chốt điểm danh'])
    // Người dự, chủ trì không chốt điểm danh; đã chốt, chưa kết thúc, đã hủy thì không nhắc.
    expect(afterMeetingNotes(item())).toEqual([])
    expect(afterMeetingNotes(item({ me: role({ chair: true }) }))).toEqual([])
    expect(afterMeetingNotes(item({ me: role({ secretary: true }), attendanceLocked: true }))).toEqual([])
    expect(afterMeetingNotes(item({ me: role({ secretary: true }), ended: false }))).toEqual([])
    expect(afterMeetingNotes(item({ me: role({ secretary: true }), status: 'Cancelled' }))).toEqual([])
    expect(afterMeetingNotes(item({ me: role({ chair: true }), minutesStatus: 'Submitted' }))).toEqual(['Biên bản chờ bạn duyệt'])
    expect(afterMeetingNotes(item({ me: role({ secretary: true }), minutesStatus: 'Submitted', attendanceLocked: true }))).toEqual([])
    expect(afterMeetingNotes(item({ me: role({ chair: true }), minutesStatus: 'Approved' }))).toEqual([])
  })

  it('kiểm tra file trước khi tải: loại file, file rỗng, tối đa 10 MB; cỡ file dễ đọc', () => {
    expect(meetingFileProblem({ name: 'bien-ban.PDF', size: 1000 })).toBeNull()
    expect(meetingFileProblem({ name: 'anh-hop.jpeg', size: 10 * 1024 * 1024 })).toBeNull()
    expect(meetingFileProblem({ name: 'cai-dat.exe', size: 1000 })).toBe('Chỉ nhận file PDF, Word, Excel, PowerPoint, ảnh JPG, PNG.')
    expect(meetingFileProblem({ name: 'khong-duoi', size: 1000 })).toBe('Chỉ nhận file PDF, Word, Excel, PowerPoint, ảnh JPG, PNG.')
    expect(meetingFileProblem({ name: 'rong.docx', size: 0 })).toBe('File rỗng.')
    expect(meetingFileProblem({ name: 'lon.xlsx', size: 10 * 1024 * 1024 + 1 })).toBe('File tối đa 10 MB.')
    expect(meetingFileProblem({ name: `${'a'.repeat(260)}.pdf`, size: 10 })).toMatch(/^Tên file tối đa \d+ ký tự/)
    expect(formatFileSize(900)).toBe('900 B')
    expect(formatFileSize(870_400)).toBe('850 KB')
    expect(formatFileSize(2.4 * 1024 * 1024)).toBe('2,4 MB')
  })

  it('tải file theo từng phần: gửi đúng nội dung từng phần (Base64), báo phần trăm, rồi báo hoàn tất', async () => {
    const done = meetingFile({ id: 'f-9', fileName: 'ghi-chu.pdf', sizeBytes: 10 })
    const { calls } = mockApi({
      [`POST ${MEETING_PATH}/uploads`]: { uploadId: 'up-1', chunkBytes: 4, chunkCount: 3 },
      'PUT /api/v1/meetings/uploads/up-1/chunks/0': { uploadId: 'up-1', chunkBytes: 4, chunkCount: 3 },
      'PUT /api/v1/meetings/uploads/up-1/chunks/1': { uploadId: 'up-1', chunkBytes: 4, chunkCount: 3 },
      'PUT /api/v1/meetings/uploads/up-1/chunks/2': { uploadId: 'up-1', chunkBytes: 4, chunkCount: 3 },
      'POST /api/v1/meetings/uploads/up-1/complete': done,
    })
    const progress: number[] = []
    const result = await uploadMeetingFile(MEETING_ID, new File(['0123456789'], ' ghi-chu.pdf ', { type: 'application/pdf' }), 't-1', (p) => progress.push(p))

    expect(result).toEqual(done)
    expect(progress).toEqual([33, 67, 100])
    expect(lastCall(calls, 'POST', `${MEETING_PATH}/uploads`)?.body).toEqual({ fileName: 'ghi-chu.pdf', size: 10, taskId: 't-1' })
    const chunks = calls.filter((c) => c.method === 'PUT').map((c) => [c.path, (c.body as { content: string }).content])
    expect(chunks).toEqual([
      ['/api/v1/meetings/uploads/up-1/chunks/0', btoa('0123')],
      ['/api/v1/meetings/uploads/up-1/chunks/1', btoa('4567')],
      ['/api/v1/meetings/uploads/up-1/chunks/2', btoa('89')],
    ])
    expect(calls.at(-1)?.path).toBe('/api/v1/meetings/uploads/up-1/complete')
  })
})

describe('Sau họp', () => {
  afterEach(() => {
    vi.restoreAllMocks()
    window.localStorage.clear()
  })

  it('thư ký chốt điểm danh sau giờ họp, mở lại có lý do; in danh sách dự họp, xuất Excel', { timeout: 40_000 }, async () => {
    const user = userEvent.setup()
    const downloads = captureDownloads()
    let current = meeting(
      {
        invitees: meeting().invitees.map((i) => ({ ...i, attendance: attended(i.id === 'i-dd' ? 'NotChecked' : 'Present') })),
        actions: { ...NO_ACTIONS, markAttendance: true, lockAttendance: true, exportAttendance: true },
        checkIn: { ...meeting().checkIn, expected: 3, present: 2, late: 0, absent: 0 },
      },
      { me: role({ organizer: true, secretary: true }) },
    )
    const { calls } = mockApi({
      ...baseRoutes(secretarySession()),
      [`GET ${MEETING_PATH}`]: () => current,
      [`POST ${MEETING_PATH}/attendance/lock`]: () =>
        (current = {
          ...current,
          // Người chưa điểm danh thành Vắng khi chốt.
          invitees: current.invitees.map((i) => (i.id === 'i-dd' ? { ...i, attendance: attended('Absent', 'Không điểm danh') } : i)),
          actions: { ...current.actions, markAttendance: false, lockAttendance: false, reopenAttendance: true },
          checkIn: { ...current.checkIn, absent: 1, locked: true, lockedAtUtc: start.add(80, 'minute').toISOString(), lockedByName: 'Trưởng khoa Demo (giả lập)' },
        }),
      [`POST ${MEETING_PATH}/attendance/reopen`]: (call) =>
        (current = {
          ...current,
          actions: { ...current.actions, markAttendance: true, lockAttendance: true, reopenAttendance: false },
          checkIn: {
            ...current.checkIn,
            ...NOT_LOCKED,
            reopenNote: noteOf(call),
            reopenedByName: 'Trưởng khoa Demo (giả lập)',
            reopenedAtUtc: start.add(90, 'minute').toISOString(),
          },
        }),
      [`GET ${MEETING_PATH}/attendance/excel`]: fileResponse('application/vnd.openxmlformats-officedocument.spreadsheetml.sheet', `danh-sach-du-hop-${stamp}.xlsx`),
      [`GET ${MEETING_PATH}/attendance/pdf`]: pdfResponse,
    })
    renderApp(`/phong-hop/cua-toi/${MEETING_ID}`)

    expect(await screen.findByText('Có mặt 2/3 người · Vắng 0 · Chưa điểm danh 1')).toBeInTheDocument()
    expect(screen.getAllByRole('button', { name: 'Điểm danh' }).length).toBeGreaterThan(0)

    // Chốt: lời nhắc ghi số người sẽ thành Vắng; chốt xong không điểm danh trên danh sách được nữa.
    await user.click(screen.getByRole('button', { name: /Chốt điểm danh/ }))
    const confirm = await popconfirm('Chốt điểm danh?')
    expect(within(confirm).getByText(/Người chưa điểm danh \(1 người\) được ghi Vắng/)).toBeInTheDocument()
    await user.click(within(confirm).getByRole('button', { name: 'Chốt điểm danh' }))
    expect(await screen.findByText('Đã chốt điểm danh.')).toBeInTheDocument()
    expect(lastCall(calls, 'POST', `${MEETING_PATH}/attendance/lock`)).toBeDefined()
    expect(await screen.findByText('Đã chốt điểm danh')).toBeInTheDocument()
    expect(screen.getByText(/^Trưởng khoa Demo \(giả lập\), \d{2}\/\d{2}\/\d{4}/)).toBeInTheDocument()
    expect(screen.getByText('Không điểm danh')).toBeInTheDocument()
    expect(screen.queryByRole('button', { name: 'Điểm danh' })).not.toBeInTheDocument()
    expect(screen.queryByRole('button', { name: /Chốt điểm danh/ })).not.toBeInTheDocument()

    // Mở lại: phải ghi lý do.
    await user.click(screen.getByRole('button', { name: /Mở lại điểm danh/ }))
    const dialog = await dialogTitled('Mở lại điểm danh')
    await user.click(within(dialog).getByRole('button', { name: 'Mở lại' }))
    expect(await within(dialog).findByText('Nhập lý do mở lại.')).toBeInTheDocument()
    expect(lastCall(calls, 'POST', `${MEETING_PATH}/attendance/reopen`)).toBeUndefined()
    await user.type(within(dialog).getByLabelText('Lý do mở lại'), 'Quên điểm danh người đến muộn (giả lập)')
    await user.click(within(dialog).getByRole('button', { name: 'Mở lại' }))
    expect(await screen.findByText('Đã mở lại điểm danh.')).toBeInTheDocument()
    expect(lastCall(calls, 'POST', `${MEETING_PATH}/attendance/reopen`)?.body).toEqual({ note: 'Quên điểm danh người đến muộn (giả lập)' })
    expect(await screen.findByText(/^Đã mở lại điểm danh \(Trưởng khoa Demo \(giả lập\), .+\): Quên điểm danh người đến muộn \(giả lập\)$/)).toBeInTheDocument()
    expect(screen.getByRole('button', { name: /Chốt điểm danh/ })).toBeInTheDocument()

    // Xuất Excel: lưu file đúng tên máy chủ đặt; In danh sách dự họp: xem PDF, tải về đúng tên.
    await user.click(screen.getByRole('button', { name: /Xuất Excel/ }))
    await waitFor(() => expect(downloads).toEqual([`danh-sach-du-hop-${stamp}.xlsx`]))
    await user.click(screen.getByRole('button', { name: /In danh sách dự họp/ }))
    expect(await screen.findByTitle('Danh sách dự họp: Giao ban chuyên môn (giả lập)')).toHaveAttribute('src', 'blob:test/tai-ve')
    expect(lastCall(calls, 'GET', `${MEETING_PATH}/attendance/pdf`)).toBeDefined()
    expect(screen.getByRole('link', { name: /Tải PDF/ })).toHaveAttribute('download', `danh-sach-du-hop-${stamp}.pdf`)
  })

  it('người dự không thấy nút chốt, in, xuất; chủ trì mở lại được điểm danh đã chốt', { timeout: 30_000 }, async () => {
    // Giờ điểm danh còn mở nhưng đã chốt: người dự không còn đường dẫn Điểm danh.
    mockApi({
      ...baseRoutes(staffSession()),
      [`GET ${MEETING_PATH}`]: meeting({ checkIn: { ...meeting().checkIn, open: true, locked: true, lockedByName: 'Trưởng khoa Demo (giả lập)' } }),
    })
    const { unmount } = renderApp(`/phong-hop/cua-toi/${MEETING_ID}`)
    expect(await screen.findByText('Đã chốt điểm danh')).toBeInTheDocument()
    expect(screen.queryByRole('button', { name: /Mở lại điểm danh/ })).not.toBeInTheDocument()
    expect(screen.queryByRole('button', { name: /In danh sách dự họp/ })).not.toBeInTheDocument()
    expect(screen.queryByRole('button', { name: /Xuất Excel/ })).not.toBeInTheDocument()
    // Đã chốt thì không còn đường dẫn Điểm danh.
    expect(screen.queryByRole('link', { name: 'Điểm danh' })).not.toBeInTheDocument()
    unmount()
    vi.restoreAllMocks()

    mockApi({
      ...baseRoutes(chairSession()),
      [`GET ${MEETING_PATH}`]: meeting(
        {
          actions: { ...NO_ACTIONS, reopenAttendance: true, exportAttendance: true },
          checkIn: { ...meeting().checkIn, expected: 3, present: 2, late: 0, absent: 1, locked: true, lockedByName: 'Trưởng khoa Demo (giả lập)' },
        },
        { me: role({ chair: true }) },
      ),
    })
    renderApp(`/phong-hop/cua-toi/${MEETING_ID}`)
    expect(await screen.findByRole('button', { name: /Mở lại điểm danh/ })).toBeInTheDocument()
    expect(screen.queryByRole('button', { name: /Chốt điểm danh/ })).not.toBeInTheDocument()
    expect(screen.getByRole('button', { name: /In danh sách dự họp/ })).toBeInTheDocument()
  })

  it('thư ký ghi biên bản: lưu nháp được khi chưa đủ; gửi chủ trì duyệt phải có nội dung và kết luận', { timeout: 40_000 }, async () => {
    const user = userEvent.setup()
    let current = meeting({ actions: { ...NO_ACTIONS, writeMinutes: true }, files: [] }, { me: role({ organizer: true, secretary: true }) })
    const { calls } = mockApi({
      ...baseRoutes(secretarySession()),
      [`GET ${MEETING_PATH}`]: () => current,
      [`PUT ${MEETING_PATH}/minutes`]: (call) => {
        const sent = call.body as { body: string | null; conclusion: string | null }
        current = { ...current, minutes: minutes({ body: sent.body, conclusion: sent.conclusion }) }
        return current
      },
      [`POST ${MEETING_PATH}/minutes/submit`]: () => {
        current = {
          ...current,
          actions: { ...current.actions, writeMinutes: false, printMinutes: true },
          minutes: { ...current.minutes!, status: 'Submitted', submittedByName: 'Trưởng khoa Demo (giả lập)', submittedAtUtc: start.add(75, 'minute').toISOString() },
        }
        return current
      },
    })
    renderApp(`/phong-hop/cua-toi/${MEETING_ID}`)

    const body = await screen.findByLabelText('Nội dung cuộc họp')
    expect(screen.getByText('File đính kèm (0)')).toBeInTheDocument()
    expect(screen.getByText('Chưa có file đính kèm.')).toBeInTheDocument()
    expect(screen.getByRole('button', { name: /Đính kèm file/ })).toBeInTheDocument()
    // Thư ký ghi biên bản, không duyệt: không có dải "Biên bản chờ bạn duyệt", nút Duyệt biên bản, Trả lại.
    expect(screen.queryByText('Biên bản chờ bạn duyệt.')).not.toBeInTheDocument()
    expect(screen.queryByRole('button', { name: /Duyệt biên bản/ })).not.toBeInTheDocument()
    expect(screen.queryByRole('button', { name: /Trả lại/ })).not.toBeInTheDocument()

    // Gửi duyệt khi còn trống: báo ô bắt buộc, không gửi gì lên máy chủ.
    await user.click(screen.getByRole('button', { name: /Gửi chủ trì duyệt/ }))
    await user.click(within(await popconfirm('Gửi biên bản cho chủ trì duyệt?')).getByRole('button', { name: 'Gửi duyệt' }))
    expect(await screen.findByText('Nhập nội dung cuộc họp trước khi gửi chủ trì duyệt.')).toBeInTheDocument()
    expect(screen.getByText('Nhập kết luận trước khi gửi chủ trì duyệt.')).toBeInTheDocument()
    expect(lastCall(calls, 'PUT', `${MEETING_PATH}/minutes`)).toBeUndefined()

    // Lưu nháp khi mới có nội dung: được, kết luận để trống.
    await user.type(body, 'Khoa báo cáo tình hình tháng (giả lập)')
    await user.click(screen.getByRole('button', { name: /Lưu nháp/ }))
    expect(await screen.findByText('Đã lưu bản nháp biên bản.')).toBeInTheDocument()
    expect(lastCall(calls, 'PUT', `${MEETING_PATH}/minutes`)?.body).toEqual({ body: 'Khoa báo cáo tình hình tháng (giả lập)', conclusion: null })
    expect(lastCall(calls, 'POST', `${MEETING_PATH}/minutes/submit`)).toBeUndefined()
    // Lưu nháp kiểm tra lại biểu mẫu: lỗi "trước khi gửi chủ trì duyệt" không còn.
    await waitFor(() => expect(screen.queryByText('Nhập kết luận trước khi gửi chủ trì duyệt.')).not.toBeInTheDocument())

    // Đủ nội dung và kết luận: lưu rồi gửi chủ trì duyệt; chờ duyệt thì thư ký chỉ xem.
    await user.type(screen.getByLabelText('Kết luận'), 'Giao Khoa Nội rà soát hồ sơ (giả lập)')
    await user.click(screen.getByRole('button', { name: /Gửi chủ trì duyệt/ }))
    await user.click(within(await popconfirm('Gửi biên bản cho chủ trì duyệt?')).getByRole('button', { name: 'Gửi duyệt' }))
    expect(await screen.findByText('Đã gửi biên bản cho chủ trì duyệt.')).toBeInTheDocument()
    expect(lastCall(calls, 'PUT', `${MEETING_PATH}/minutes`)?.body).toEqual({
      body: 'Khoa báo cáo tình hình tháng (giả lập)',
      conclusion: 'Giao Khoa Nội rà soát hồ sơ (giả lập)',
    })
    expect(lastCall(calls, 'POST', `${MEETING_PATH}/minutes/submit`)).toBeDefined()
    expect(await screen.findByText('Chờ chủ trì duyệt')).toBeInTheDocument()
    expect(screen.queryByLabelText('Nội dung cuộc họp')).not.toBeInTheDocument()
    expect(screen.getByText('Khoa báo cáo tình hình tháng (giả lập)')).toBeInTheDocument()
    expect(screen.getByText(/Gửi duyệt: Trưởng khoa Demo \(giả lập\)/)).toBeInTheDocument()
    expect(screen.getByRole('button', { name: /In biên bản/ })).toBeInTheDocument()
    expect(screen.queryByRole('button', { name: /Duyệt biên bản/ })).not.toBeInTheDocument()
  })

  it('thư ký: biên bản bị trả lại có dải lý do; gửi duyệt lỗi ở máy chủ thì báo đúng ô, giữ chữ đang gõ', { timeout: 30_000 }, async () => {
    const user = userEvent.setup()
    const returned = minutes({
      body: 'Nội dung cũ (giả lập)',
      conclusion: 'Kết luận cũ (giả lập)',
      returnNote: 'Bổ sung ý kiến của Khoa Dược (giả lập)',
      returnedByName: 'Bác sĩ Demo (giả lập)',
      returnedAtUtc: start.add(100, 'minute').toISOString(),
    })
    const { calls } = mockApi({
      ...baseRoutes(secretarySession()),
      [`GET ${MEETING_PATH}`]: meeting({ actions: { ...NO_ACTIONS, writeMinutes: true }, minutes: returned, files: [] }, { me: role({ secretary: true }) }),
      [`PUT ${MEETING_PATH}/minutes`]: meeting({ actions: { ...NO_ACTIONS, writeMinutes: true }, minutes: returned, files: [] }, { me: role({ secretary: true }) }),
      [`POST ${MEETING_PATH}/minutes/submit`]: () =>
        new Response(
          JSON.stringify({ title: 'Dữ liệu không hợp lệ.', status: 400, errors: { conclusion: ['Kết luận quá ngắn (giả lập).'] } }),
          { status: 400, headers: { 'Content-Type': 'application/problem+json' } },
        ),
    })
    renderApp(`/phong-hop/cua-toi/${MEETING_ID}`)

    expect(await screen.findByText('Chủ trì yêu cầu sửa biên bản: Bổ sung ý kiến của Khoa Dược (giả lập)')).toBeInTheDocument()
    expect(screen.getByLabelText('Nội dung cuộc họp')).toHaveValue('Nội dung cũ (giả lập)')
    expect(screen.getByLabelText('Kết luận')).toHaveValue('Kết luận cũ (giả lập)')
    await user.type(screen.getByLabelText('Nội dung cuộc họp'), ' Ý kiến Khoa Dược (giả lập).')
    await user.click(screen.getByRole('button', { name: /Gửi chủ trì duyệt/ }))
    await user.click(within(await popconfirm('Gửi biên bản cho chủ trì duyệt?')).getByRole('button', { name: 'Gửi duyệt' }))

    expect(await screen.findByText('Kết luận quá ngắn (giả lập).')).toBeInTheDocument()
    expect(lastCall(calls, 'PUT', `${MEETING_PATH}/minutes`)?.body).toMatchObject({ body: 'Nội dung cũ (giả lập) Ý kiến Khoa Dược (giả lập).' })
    expect(screen.getByLabelText('Nội dung cuộc họp')).toHaveValue('Nội dung cũ (giả lập) Ý kiến Khoa Dược (giả lập).')
  })

  it('chủ trì trả lại biên bản chờ duyệt (bắt buộc ghi lý do)', { timeout: 30_000 }, async () => {
    const user = userEvent.setup()
    const submitted = minutes({
      status: 'Submitted',
      body: 'Nội dung cuộc họp (giả lập)',
      conclusion: 'Kết luận (giả lập)',
      submittedByName: 'Trưởng khoa Demo (giả lập)',
      submittedAtUtc: start.add(75, 'minute').toISOString(),
    })
    let current = meeting({ minutes: submitted, files: [], actions: { ...NO_ACTIONS, decideMinutes: true, printMinutes: true } }, { me: role({ chair: true }) })
    const { calls } = mockApi({
      ...baseRoutes(chairSession()),
      [`GET ${MEETING_PATH}`]: () => current,
      [`POST ${MEETING_PATH}/minutes/return`]: (call) =>
        (current = {
          ...current,
          actions: { ...current.actions, decideMinutes: false },
          minutes: { ...submitted, status: 'Draft', returnNote: noteOf(call), returnedByName: 'Bác sĩ Demo (giả lập)', returnedAtUtc: start.add(90, 'minute').toISOString() },
        }),
    })
    renderApp(`/phong-hop/cua-toi/${MEETING_ID}`)

    expect(await screen.findByText('Biên bản chờ bạn duyệt.')).toBeInTheDocument()
    expect(screen.getByText('Nội dung cuộc họp (giả lập)')).toBeInTheDocument()
    expect(screen.getByText('Kết luận (giả lập)')).toBeInTheDocument()
    // Chủ trì không ghi biên bản, không đính kèm file.
    expect(screen.queryByLabelText('Nội dung cuộc họp')).not.toBeInTheDocument()
    expect(screen.queryByRole('button', { name: /Đính kèm file/ })).not.toBeInTheDocument()

    await user.click(screen.getByRole('button', { name: /Trả lại/ }))
    const dialog = await dialogTitled('Trả lại biên bản')
    await user.click(within(dialog).getByRole('button', { name: 'Trả lại' }))
    expect(await within(dialog).findByText('Nhập lý do trả lại.')).toBeInTheDocument()
    await user.type(within(dialog).getByLabelText('Lý do trả lại'), 'Bổ sung ý kiến của Khoa Dược (giả lập)')
    await user.click(within(dialog).getByRole('button', { name: 'Trả lại' }))

    expect(await screen.findByText('Đã trả lại biên bản cho thư ký.')).toBeInTheDocument()
    expect(lastCall(calls, 'POST', `${MEETING_PATH}/minutes/return`)?.body).toEqual({ note: 'Bổ sung ý kiến của Khoa Dược (giả lập)' })
    expect(await screen.findByText('Bản nháp: thư ký đang ghi, chưa gửi chủ trì duyệt.')).toBeInTheDocument()
    expect(screen.queryByText('Biên bản chờ bạn duyệt.')).not.toBeInTheDocument()
    expect(screen.getByText('Chủ trì yêu cầu sửa biên bản: Bổ sung ý kiến của Khoa Dược (giả lập)')).toBeInTheDocument()
  })

  it('chủ trì duyệt biên bản, in biên bản PDF, mở lại có lý do', { timeout: 40_000 }, async () => {
    const user = userEvent.setup()
    captureDownloads()
    const submitted = minutes({
      status: 'Submitted',
      body: 'Nội dung cuộc họp (giả lập)',
      conclusion: 'Kết luận (giả lập)',
      submittedByName: 'Trưởng khoa Demo (giả lập)',
      submittedAtUtc: start.add(75, 'minute').toISOString(),
    })
    let current = meeting({ minutes: submitted, files: [meetingFile()], actions: { ...NO_ACTIONS, decideMinutes: true, printMinutes: true } }, { me: role({ chair: true }) })
    const { calls } = mockApi({
      ...baseRoutes(chairSession()),
      [`GET ${MEETING_PATH}`]: () => current,
      [`POST ${MEETING_PATH}/minutes/approve`]: () =>
        (current = {
          ...current,
          actions: { ...current.actions, decideMinutes: false, reopenMinutes: true },
          minutes: { ...submitted, status: 'Approved', approvedByName: 'Bác sĩ Demo (giả lập)', approvedAtUtc: start.add(95, 'minute').toISOString() },
        }),
      [`POST ${MEETING_PATH}/minutes/reopen`]: (call) =>
        (current = {
          ...current,
          actions: { ...current.actions, reopenMinutes: false },
          minutes: { ...submitted, status: 'Draft', returnNote: noteOf(call), returnedByName: 'Bác sĩ Demo (giả lập)', returnedAtUtc: start.add(99, 'minute').toISOString() },
        }),
      [`GET ${MEETING_PATH}/minutes/pdf`]: pdfResponse,
    })
    renderApp(`/phong-hop/cua-toi/${MEETING_ID}`)

    await user.click(await screen.findByRole('button', { name: /Duyệt biên bản/ }))
    await user.click(within(await popconfirm('Duyệt biên bản?')).getByRole('button', { name: 'Duyệt' }))
    expect(await screen.findByText('Đã duyệt biên bản: người có tên trong cuộc họp xem được biên bản.')).toBeInTheDocument()
    expect(lastCall(calls, 'POST', `${MEETING_PATH}/minutes/approve`)).toBeDefined()
    expect(await screen.findByText('Đã duyệt')).toBeInTheDocument()
    expect(screen.getByText(/Duyệt: Bác sĩ Demo \(giả lập\)/)).toBeInTheDocument()
    expect(screen.queryByRole('button', { name: /Duyệt biên bản/ })).not.toBeInTheDocument()

    await user.click(screen.getByRole('button', { name: /In biên bản/ }))
    expect(await screen.findByTitle('Biên bản: Giao ban chuyên môn (giả lập)')).toHaveAttribute('src', 'blob:test/tai-ve')
    expect(lastCall(calls, 'GET', `${MEETING_PATH}/minutes/pdf`)).toBeDefined()
    expect(screen.getByRole('link', { name: /Tải PDF/ })).toHaveAttribute('download', `bien-ban-hop-${stamp}.pdf`)
    const pdf = screen.getByTitle('Biên bản: Giao ban chuyên môn (giả lập)').closest<HTMLElement>('[role="dialog"]')!
    await user.click(within(pdf).getByRole('button', { name: 'Đóng' }))

    await user.click(screen.getByRole('button', { name: /Mở lại biên bản/ }))
    const dialog = await dialogTitled('Mở lại biên bản')
    await user.type(within(dialog).getByLabelText('Lý do mở lại'), 'Sửa số liệu ở kết luận (giả lập)')
    await user.click(within(dialog).getByRole('button', { name: 'Mở lại' }))
    expect(await screen.findByText('Đã mở lại biên bản.')).toBeInTheDocument()
    expect(lastCall(calls, 'POST', `${MEETING_PATH}/minutes/reopen`)?.body).toEqual({ note: 'Sửa số liệu ở kết luận (giả lập)' })
    expect(await screen.findByText('Bản nháp: thư ký đang ghi, chưa gửi chủ trì duyệt.')).toBeInTheDocument()
  })

  it('ký số (quyết định 96): thư ký nhập serial, mã PIN khi gửi duyệt; PIN sai báo dưới ô; máy nhớ serial, không nhớ PIN', { timeout: 40_000 }, async () => {
    const user = userEvent.setup()
    const signedAt = start.add(75, 'minute').toISOString()
    let current = meeting(
      { actions: { ...NO_ACTIONS, writeMinutes: true, minutesSigning: true }, minutes: minutes({ signingEnabled: true }), files: [] },
      { me: role({ organizer: true, secretary: true }) },
    )
    let attempts = 0
    const { calls } = mockApi({
      ...baseRoutes(secretarySession()),
      [`GET ${MEETING_PATH}`]: () => current,
      [`PUT ${MEETING_PATH}/minutes`]: (call) => {
        const sent = call.body as { body: string | null; conclusion: string | null }
        current = { ...current, minutes: minutes({ signingEnabled: true, body: sent.body, conclusion: sent.conclusion }) }
        return current
      },
      [`POST ${MEETING_PATH}/minutes/submit`]: () => {
        attempts += 1
        if (attempts === 1) {
          return problem(400, 'Dữ liệu không hợp lệ.', { errors: { pin: ['Mã PIN chứng thư số không đúng.'] } })
        }
        current = {
          ...current,
          actions: { ...current.actions, writeMinutes: false, printMinutes: true },
          minutes: {
            ...current.minutes!,
            status: 'Submitted',
            submittedByName: 'Trưởng khoa Demo (giả lập)',
            submittedAtUtc: signedAt,
            secretarySignedByName: 'Trưởng khoa Demo (giả lập)',
            secretarySignedAtUtc: signedAt,
          },
        }
        return current
      },
    })
    renderApp(`/phong-hop/cua-toi/${MEETING_ID}`)

    expect(
      await screen.findByText('Biên bản được ký số: khi gửi chủ trì duyệt, bạn ký bằng chứng thư số của mình (nhập serial và mã PIN).'),
    ).toBeInTheDocument()
    // Chưa đủ nội dung: báo ô bắt buộc, chưa mở hộp ký số.
    await user.click(screen.getByRole('button', { name: /Gửi chủ trì duyệt/ }))
    expect(await screen.findByText('Nhập nội dung cuộc họp trước khi gửi chủ trì duyệt.')).toBeInTheDocument()
    expect(screen.queryByText('Ký số và gửi chủ trì duyệt')).not.toBeInTheDocument()

    await user.type(screen.getByLabelText('Nội dung cuộc họp'), 'Nội dung (giả lập)')
    await user.type(screen.getByLabelText('Kết luận'), 'Kết luận (giả lập)')
    await user.click(screen.getByRole('button', { name: /Gửi chủ trì duyệt/ }))
    const dialog = await dialogTitled('Ký số và gửi chủ trì duyệt')
    // Ký số không hỏi lại "Gửi biên bản cho chủ trì duyệt?".
    expect(screen.queryByText('Gửi biên bản cho chủ trì duyệt?')).not.toBeInTheDocument()
    await user.click(within(dialog).getByRole('button', { name: 'Ký số và gửi duyệt' }))
    expect(await within(dialog).findByText('Nhập số serial chứng thư số.')).toBeInTheDocument()
    expect(within(dialog).getByText('Nhập mã PIN chứng thư số.')).toBeInTheDocument()
    await user.type(within(dialog).getByLabelText('Số serial chứng thư số'), 'AB 12')
    expect(await within(dialog).findByText('Serial chỉ gồm chữ và số, không dấu cách.')).toBeInTheDocument()
    expect(lastCall(calls, 'PUT', `${MEETING_PATH}/minutes`)).toBeUndefined()

    await user.clear(within(dialog).getByLabelText('Số serial chứng thư số'))
    await user.type(within(dialog).getByLabelText('Số serial chứng thư số'), 'GIALAP0001')
    await user.type(within(dialog).getByLabelText('Mã PIN chứng thư số'), '000000')
    await user.click(within(dialog).getByRole('button', { name: 'Ký số và gửi duyệt' }))
    // Dịch vụ ký số báo PIN sai: lỗi dưới ô PIN, hộp vẫn mở; biên bản đã lưu nháp, chưa gửi duyệt.
    expect(await within(dialog).findByText('Mã PIN chứng thư số không đúng.')).toBeInTheDocument()
    expect(lastCall(calls, 'POST', `${MEETING_PATH}/minutes/submit`)?.body).toEqual({ serial: 'GIALAP0001', pin: '000000' })
    expect(lastCall(calls, 'PUT', `${MEETING_PATH}/minutes`)?.body).toEqual({ body: 'Nội dung (giả lập)', conclusion: 'Kết luận (giả lập)' })
    expect(window.localStorage.getItem('bekp.meetingSignSerial')).toBeNull()

    await user.clear(within(dialog).getByLabelText('Mã PIN chứng thư số'))
    await user.type(within(dialog).getByLabelText('Mã PIN chứng thư số'), '246810')
    await user.click(within(dialog).getByRole('button', { name: 'Ký số và gửi duyệt' }))
    expect(await screen.findByText('Đã ký số và gửi biên bản cho chủ trì duyệt.')).toBeInTheDocument()
    expect(lastCall(calls, 'POST', `${MEETING_PATH}/minutes/submit`)?.body).toEqual({ serial: 'GIALAP0001', pin: '246810' })
    expect(await screen.findByText('Chờ chủ trì duyệt')).toBeInTheDocument()
    expect(screen.getByText(/Thư ký ký số: Trưởng khoa Demo \(giả lập\)/)).toBeInTheDocument()
    // Máy nhớ serial cho lần ký sau; mã PIN không lưu ở đâu trên máy.
    expect(window.localStorage.getItem('bekp.meetingSignSerial')).toBe('GIALAP0001')
    const stored = Object.keys(window.localStorage).map((key) => window.localStorage.getItem(key) ?? '')
    expect(stored.join(' ')).not.toContain('246810')
    expect(window.sessionStorage.length).toBe(0)
  })

  it('ký số: người tổ chức không phải thư ký chỉ lưu nháp; chủ trì bấm Ký số và duyệt, serial điền sẵn, biên bản Đã ký số', { timeout: 40_000 }, async () => {
    const user = userEvent.setup()
    window.localStorage.setItem('bekp.meetingSignSerial', 'GIALAP0002')
    const draft = meeting(
      { actions: { ...NO_ACTIONS, writeMinutes: true, minutesSigning: true }, minutes: minutes({ signingEnabled: true }), files: [] },
      { me: role({ organizer: true }) },
    )
    const organizer = mockApi({ ...baseRoutes(secretarySession()), [`GET ${MEETING_PATH}`]: draft })
    const { unmount } = renderApp(`/phong-hop/cua-toi/${MEETING_ID}`)
    expect(await screen.findByText(/chỉ thư ký cuộc họp \(.+\) gửi chủ trì duyệt được/)).toBeInTheDocument()
    expect(screen.getByRole('button', { name: /Gửi chủ trì duyệt/ })).toBeDisabled()
    expect(screen.getByRole('button', { name: /Lưu nháp/ })).toBeEnabled()
    expect(lastCall(organizer.calls, 'POST', `${MEETING_PATH}/minutes/submit`)).toBeUndefined()
    unmount()

    const submitted = minutes({
      status: 'Submitted',
      body: 'Nội dung cuộc họp (giả lập)',
      conclusion: 'Kết luận (giả lập)',
      submittedByName: 'Trưởng khoa Demo (giả lập)',
      submittedAtUtc: start.add(75, 'minute').toISOString(),
      signingEnabled: true,
      secretarySignedByName: 'Trưởng khoa Demo (giả lập)',
      secretarySignedAtUtc: start.add(75, 'minute').toISOString(),
    })
    let current = meeting(
      { minutes: submitted, files: [], actions: { ...NO_ACTIONS, decideMinutes: true, printMinutes: true, minutesSigning: true } },
      { me: role({ chair: true }) },
    )
    const { calls } = mockApi({
      ...baseRoutes(chairSession()),
      [`GET ${MEETING_PATH}`]: () => current,
      [`POST ${MEETING_PATH}/minutes/approve`]: () =>
        (current = {
          ...current,
          actions: { ...current.actions, decideMinutes: false, reopenMinutes: true },
          minutes: {
            ...submitted,
            status: 'Approved',
            approvedByName: 'Bác sĩ Demo (giả lập)',
            approvedAtUtc: start.add(95, 'minute').toISOString(),
            chairSignedByName: 'Bác sĩ Demo (giả lập)',
            chairSignedAtUtc: start.add(95, 'minute').toISOString(),
          },
        }),
    })
    renderApp(`/phong-hop/cua-toi/${MEETING_ID}`)
    await user.click(await screen.findByRole('button', { name: /Ký số và duyệt/ }))
    const dialog = await dialogTitled('Ký số và duyệt biên bản')
    expect(within(dialog).getByLabelText('Số serial chứng thư số')).toHaveValue('GIALAP0002')
    expect(within(dialog).getByLabelText('Mã PIN chứng thư số')).toHaveValue('')
    await user.type(within(dialog).getByLabelText('Mã PIN chứng thư số'), '246810')
    await user.click(within(dialog).getByRole('button', { name: 'Ký số và duyệt' }))
    expect(await screen.findByText('Đã ký số và duyệt biên bản: người có tên trong cuộc họp xem được biên bản.')).toBeInTheDocument()
    expect(lastCall(calls, 'POST', `${MEETING_PATH}/minutes/approve`)?.body).toEqual({ serial: 'GIALAP0002', pin: '246810' })
    expect(await screen.findByText('Đã ký số')).toBeInTheDocument()
    expect(screen.getByText(/Chủ trì ký số: Bác sĩ Demo \(giả lập\)/)).toBeInTheDocument()
  })

  it('người dự chỉ thấy biên bản đã duyệt và file đính kèm, tải file về; không ghi, không bỏ file', { timeout: 30_000 }, async () => {
    const user = userEvent.setup()
    const downloads = captureDownloads()
    mockApi({
      ...baseRoutes(staffSession()),
      [`GET ${MEETING_PATH}`]: meeting({
        actions: { ...NO_ACTIONS, printMinutes: true },
        minutes: minutes({
          status: 'Approved',
          body: 'Nội dung đã duyệt (giả lập)',
          conclusion: 'Kết luận đã duyệt (giả lập)',
          submittedByName: 'Trưởng khoa Demo (giả lập)',
          submittedAtUtc: start.add(75, 'minute').toISOString(),
          approvedByName: 'Bác sĩ Demo (giả lập)',
          approvedAtUtc: start.add(95, 'minute').toISOString(),
        }),
        files: [meetingFile()],
      }),
      'GET /api/v1/meetings/files/f-1': fileResponse('application/pdf', 'bao-cao-thang.pdf'),
    })
    renderApp(`/phong-hop/cua-toi/${MEETING_ID}`)

    expect(await screen.findByText('Nội dung đã duyệt (giả lập)')).toBeInTheDocument()
    expect(screen.getByText('Kết luận đã duyệt (giả lập)')).toBeInTheDocument()
    expect(screen.getByText('Đã duyệt')).toBeInTheDocument()
    expect(screen.getByRole('button', { name: /In biên bản/ })).toBeInTheDocument()
    expect(screen.queryByLabelText('Nội dung cuộc họp')).not.toBeInTheDocument()
    expect(screen.queryByRole('button', { name: /Đính kèm file/ })).not.toBeInTheDocument()
    expect(screen.queryByRole('button', { name: /Bỏ file/ })).not.toBeInTheDocument()
    expect(screen.getByText('File đính kèm (1)')).toBeInTheDocument()
    expect(screen.getByText(/^850 KB · Trưởng khoa Demo \(giả lập\), /)).toBeInTheDocument()
    // Người dự không giao việc được; chưa có việc thì không có thẻ Việc sau họp.
    expect(screen.queryByText(/^Việc sau họp \(/)).not.toBeInTheDocument()

    await user.click(screen.getByRole('button', { name: 'bao-cao-thang (giả lập).pdf' }))
    await waitFor(() => expect(downloads).toEqual(['bao-cao-thang (giả lập).pdf']))
  })

  it('đính kèm file vào biên bản: bỏ qua loại file không nhận, tải lần lượt theo từng phần, báo lỗi máy chủ; bỏ file', { timeout: 40_000 }, async () => {
    const user = userEvent.setup({ applyAccept: false })
    let current = meeting(
      { actions: { ...NO_ACTIONS, writeMinutes: true }, minutes: minutes({ body: 'Nháp (giả lập)' }), files: [meetingFile({ canDelete: true })] },
      { me: role({ organizer: true, secretary: true }) },
    )
    let uploads = 0
    const { calls } = mockApi({
      ...baseRoutes(secretarySession()),
      [`GET ${MEETING_PATH}`]: () => current,
      [`POST ${MEETING_PATH}/uploads`]: (call) => {
        uploads++
        const { fileName } = call.body as { fileName: string }
        return fileName === 'qua-gioi-han.pdf'
          ? problem(409, 'Biên bản có tối đa 20 file đính kèm.')
          : { uploadId: `up-${uploads}`, chunkBytes: 786_432, chunkCount: 1 }
      },
      'PUT /api/v1/meetings/uploads/up-1/chunks/0': { uploadId: 'up-1', chunkBytes: 786_432, chunkCount: 1 },
      'POST /api/v1/meetings/uploads/up-1/complete': () => {
        const added = meetingFile({ id: 'f-2', fileName: 'to-trinh.docx', sizeBytes: 16, canDelete: true })
        current = { ...current, files: [...(current.files ?? []), added] }
        return added
      },
      'DELETE /api/v1/meetings/files/f-1': () => {
        current = { ...current, files: (current.files ?? []).filter((f) => f.id !== 'f-1') }
        return new Response(null, { status: 204 })
      },
    })
    renderApp(`/phong-hop/cua-toi/${MEETING_ID}`)

    expect(await screen.findByText('File đính kèm (1)')).toBeInTheDocument()
    expect(screen.getByText('PDF, Word, Excel, PowerPoint, ảnh JPG, PNG; tối đa 10 MB mỗi file, 20 file.')).toBeInTheDocument()
    const input = document.querySelector<HTMLInputElement>('input[type="file"]')!
    expect(input).toHaveAttribute('accept', expect.stringContaining('.pdf'))
    await user.upload(input, [
      new File(['MZ'], 'cai-dat.exe'),
      new File(['to trinh gia lap'], 'to-trinh.docx', { type: 'application/vnd.openxmlformats-officedocument.wordprocessingml.document' }),
      new File(['%PDF'], 'qua-gioi-han.pdf', { type: 'application/pdf' }),
    ])

    expect(await screen.findByText('cai-dat.exe: Chỉ nhận file PDF, Word, Excel, PowerPoint, ảnh JPG, PNG.')).toBeInTheDocument()
    expect(await screen.findByText('Đã đính kèm to-trinh.docx.')).toBeInTheDocument()
    expect(await screen.findByText('qua-gioi-han.pdf: Biên bản có tối đa 20 file đính kèm.')).toBeInTheDocument()
    const starts = calls.filter((c) => c.method === 'POST' && c.path === `${MEETING_PATH}/uploads`).map((c) => c.body)
    expect(starts).toEqual([
      { fileName: 'to-trinh.docx', size: 16, taskId: null },
      { fileName: 'qua-gioi-han.pdf', size: 4, taskId: null },
    ])
    expect(lastCall(calls, 'PUT', '/api/v1/meetings/uploads/up-1/chunks/0')?.body).toEqual({ content: btoa('to trinh gia lap') })
    expect(await screen.findByText('File đính kèm (2)')).toBeInTheDocument()
    expect(screen.getByRole('button', { name: 'to-trinh.docx' })).toBeInTheDocument()

    await user.click(screen.getByRole('button', { name: 'Bỏ file bao-cao-thang (giả lập).pdf' }))
    await user.click(within(await popconfirm('Bỏ file bao-cao-thang (giả lập).pdf?')).getByRole('button', { name: 'Bỏ file' }))
    expect(await screen.findByText('Đã bỏ file bao-cao-thang (giả lập).pdf.')).toBeInTheDocument()
    expect(lastCall(calls, 'DELETE', '/api/v1/meetings/files/f-1')).toBeDefined()
    expect(await screen.findByText('File đính kèm (1)')).toBeInTheDocument()
  })

  it('đủ 20 file thì nút Đính kèm file tắt, ghi cách đính kèm thêm', { timeout: 30_000 }, async () => {
    const files = Array.from({ length: 20 }, (_, index) => meetingFile({ id: `f-${index}`, fileName: `tai-lieu-${index} (giả lập).pdf`, canDelete: true }))
    mockApi({
      ...baseRoutes(secretarySession()),
      [`GET ${MEETING_PATH}`]: meeting({ actions: { ...NO_ACTIONS, writeMinutes: true }, minutes: minutes(), files }, { me: role({ secretary: true }) }),
    })
    renderApp(`/phong-hop/cua-toi/${MEETING_ID}`)
    expect(await screen.findByText('Đã đủ 20 file: bỏ bớt file rồi đính kèm thêm.')).toBeInTheDocument()
    expect(screen.getByRole('button', { name: /Đính kèm file/ })).toBeDisabled()
  })

  it('giao việc sau họp: bắt buộc nội dung, người thực hiện, hạn; giao cho người có tên trong cuộc họp', { timeout: 40_000 }, async () => {
    const user = userEvent.setup()
    const due = dayjs().add(7, 'day')
    let current = meeting({ actions: { ...NO_ACTIONS, assignTasks: true }, tasks: [] }, { me: role({ chair: true }) })
    const { calls } = mockApi({
      ...baseRoutes(chairSession()),
      [`GET ${MEETING_PATH}`]: () => current,
      [`POST ${MEETING_PATH}/tasks`]: (call) => {
        const sent = call.body as { title: string; dueDate: string }
        const task = meetingTask({ meetingId: MEETING_ID, title: sent.title, dueDate: sent.dueDate })
        current = { ...current, tasks: [task] }
        return [task]
      },
    })
    renderApp(`/phong-hop/cua-toi/${MEETING_ID}`)

    expect(await screen.findByText('Việc sau họp (0)')).toBeInTheDocument()
    expect(screen.getByText('Chưa giao việc nào.')).toBeInTheDocument()
    await user.click(screen.getByRole('button', { name: /Giao việc/ }))
    const dialog = await dialogTitled('Giao việc sau họp')
    await user.click(within(dialog).getByRole('button', { name: 'Giao việc' }))
    expect(await within(dialog).findByText('Nhập nội dung công việc.')).toBeInTheDocument()
    expect(within(dialog).getByText('Chọn người thực hiện.')).toBeInTheDocument()
    expect(within(dialog).getByText('Chọn hạn hoàn thành.')).toBeInTheDocument()
    expect(lastCall(calls, 'POST', `${MEETING_PATH}/tasks`)).toBeUndefined()

    await user.type(within(dialog).getByLabelText('Nội dung công việc'), 'Rà soát hồ sơ bệnh án (giả lập)')
    // Người có tên trong cuộc họp hiện sẵn để chọn, không cần gõ tìm.
    await user.click(within(dialog).getByLabelText('Người thực hiện'))
    await user.click(await screen.findByTitle('Điều dưỡng Demo (giả lập) – Khoa Nội tổng hợp'))
    const picker = within(dialog).getByLabelText('Hạn hoàn thành')
    await user.click(picker)
    await user.type(picker, `${due.format('DD/MM/YYYY')}{Enter}`)
    await user.click(within(dialog).getByRole('button', { name: 'Giao việc' }))

    expect(await screen.findByText('Đã giao việc cho Điều dưỡng Demo (giả lập).')).toBeInTheDocument()
    expect(lastCall(calls, 'POST', `${MEETING_PATH}/tasks`)?.body).toEqual({
      title: 'Rà soát hồ sơ bệnh án (giả lập)',
      detail: null,
      assigneeUserIds: ['u-dd'],
      dueDate: due.format('YYYY-MM-DD'),
    })
    expect(await screen.findByText('Việc sau họp (1)')).toBeInTheDocument()
    expect(screen.getByRole('button', { name: 'Rà soát hồ sơ bệnh án (giả lập)' })).toBeInTheDocument()
    expect(screen.getByText('0 đã hoàn thành · 1 chưa xong')).toBeInTheDocument()
    // Chủ trì giao việc: người nhận chưa mở việc.
    expect(screen.getByText('Người nhận chưa xem')).toBeInTheDocument()
  })

  it('việc của tôi: thẻ Mới, sắp đến hạn; mở việc thì báo đã xem một lần; ghi tiến độ, báo xong (bắt buộc ghi kết quả)', { timeout: 40_000 }, async () => {
    const user = userEvent.setup()
    let task = meetingTask({
      dueSoon: true,
      detail: 'Rà soát 35 hồ sơ ra viện tháng 11 (giả lập)',
      actions: { ...NO_TASK_ACTIONS, progress: true, report: true, attach: true },
      events: [{ kind: 'Assigned', note: null, byName: 'Bác sĩ Demo (giả lập)', atUtc: '2026-12-02T03:00:00Z' }],
    })
    const event = (kind: MeetingTask['events'][number]['kind'], note: string | null) => ({ kind, note, byName: 'Điều dưỡng Demo (giả lập)', atUtc: dayjs().toISOString() })
    const { calls } = mockApi({
      ...baseRoutes(staffSession()),
      'GET /api/v1/meetings/counts': counts({ tasksToDo: 1 }),
      'GET /api/v1/meetings/tasks': () => [task],
      'GET /api/v1/meetings/tasks/t-1': () => task,
      'POST /api/v1/meetings/tasks/t-1/seen': () => (task = { ...task, unseen: false }),
      'POST /api/v1/meetings/tasks/t-1/progress': (call) =>
        (task = { ...task, status: 'InProgress', lastNote: noteOf(call), events: [...task.events, event('Progress', noteOf(call))] }),
      'POST /api/v1/meetings/tasks/t-1/report': (call) =>
        (task = {
          ...task,
          status: 'Reported',
          dueSoon: false,
          lastNote: noteOf(call),
          actions: { ...task.actions, progress: false, report: false },
          events: [...task.events, event('Reported', noteOf(call))],
        }),
    })
    renderApp('/phong-hop/viec-sau-hop')

    expect(await screen.findByRole('heading', { name: 'Việc sau họp' })).toBeInTheDocument()
    const title = await screen.findByRole('button', { name: 'Rà soát hồ sơ bệnh án (giả lập)' })
    expect(screen.getByText('Mới')).toBeInTheDocument()
    expect(screen.getByText('Sắp đến hạn')).toBeInTheDocument()
    expect(screen.getByText('Cuộc họp: Giao ban chuyên môn (giả lập) (02/12/2026)')).toBeInTheDocument()
    expect(await screen.findByText('Cần chú ý: 1 việc của bạn mới giao, sắp đến hạn hoặc quá hạn.')).toBeInTheDocument()
    expect(screen.getByRole('tab', { name: 'Việc của tôi (1)' })).toBeInTheDocument()
    expect(lastCall(calls, 'GET', '/api/v1/meetings/tasks')?.search).toBe('?assigned=false')
    // Việc của tôi: không cần cột Người thực hiện.
    expect(screen.queryByRole('columnheader', { name: 'Người thực hiện' })).not.toBeInTheDocument()
    // Số trên menu: việc của tôi cần chú ý.
    expect(screen.getAllByTitle('1 việc cần chú ý').length).toBeGreaterThan(0)

    await user.click(title)
    const drawer = await taskDrawer()
    expect(await within(drawer).findByText('Rà soát 35 hồ sơ ra viện tháng 11 (giả lập)')).toBeInTheDocument()
    await waitFor(() => expect(calls.filter((c) => c.method === 'POST' && c.path === '/api/v1/meetings/tasks/t-1/seen')).toHaveLength(1))
    await waitFor(() => expect(within(drawer).queryByText('Mới')).not.toBeInTheDocument())
    expect(within(drawer).getByText('Giao việc')).toBeInTheDocument()
    expect(within(drawer).getByRole('link', { name: 'Giao ban chuyên môn (giả lập) (02/12/2026)' })).toHaveAttribute('href', '/phong-hop/cua-toi/m-1')
    expect(within(drawer).getByRole('button', { name: /Đính kèm file/ })).toBeInTheDocument()
    expect(within(drawer).queryByRole('button', { name: /Xác nhận hoàn thành/ })).not.toBeInTheDocument()

    await user.click(within(drawer).getByRole('button', { name: /Ghi tiến độ/ }))
    const progress = await dialogTitled('Ghi tiến độ')
    await user.type(within(progress).getByLabelText('Tiến độ'), 'Đã rà soát 20/35 hồ sơ (giả lập)')
    await user.click(within(progress).getByRole('button', { name: 'Lưu' }))
    expect(await screen.findByText('Đã ghi tiến độ.')).toBeInTheDocument()
    expect(lastCall(calls, 'POST', '/api/v1/meetings/tasks/t-1/progress')?.body).toEqual({ note: 'Đã rà soát 20/35 hồ sơ (giả lập)' })
    expect(await within(drawer).findByText('Đang làm')).toBeInTheDocument()
    expect(within(drawer).getByText('Đã rà soát 20/35 hồ sơ (giả lập)')).toBeInTheDocument()

    await user.click(within(drawer).getByRole('button', { name: /Báo xong/ }))
    const report = await dialogTitled('Báo xong')
    await user.click(within(report).getByRole('button', { name: 'Báo xong' }))
    expect(await within(report).findByText('Nhập kết quả thực hiện.')).toBeInTheDocument()
    expect(lastCall(calls, 'POST', '/api/v1/meetings/tasks/t-1/report')).toBeUndefined()
    await user.type(within(report).getByLabelText('Kết quả thực hiện'), 'Đã rà soát đủ 35 hồ sơ (giả lập)')
    await user.click(within(report).getByRole('button', { name: 'Báo xong' }))
    expect(await screen.findByText('Đã báo xong, chờ xác nhận.')).toBeInTheDocument()
    expect(lastCall(calls, 'POST', '/api/v1/meetings/tasks/t-1/report')?.body).toEqual({ note: 'Đã rà soát đủ 35 hồ sơ (giả lập)' })
    expect(await within(drawer).findByText('Đã báo xong, chờ xác nhận')).toBeInTheDocument()
    expect(within(drawer).queryByRole('button', { name: /Ghi tiến độ/ })).not.toBeInTheDocument()
    // Mở việc lần nữa không báo đã xem lại.
    expect(calls.filter((c) => c.path === '/api/v1/meetings/tasks/t-1/seen')).toHaveLength(1)
  })

  it('việc bị trả lại: người nhận thấy lý do trả lại, thẻ Quá hạn khi quá hạn; việc đã hủy ghi lý do hủy', { timeout: 30_000 }, async () => {
    const user = userEvent.setup()
    const returned = meetingTask({
      status: 'InProgress',
      unseen: false,
      dueDate: '2026-11-30',
      overdue: true,
      actions: { ...NO_TASK_ACTIONS, progress: true, report: true, attach: true },
      events: [
        { kind: 'Assigned', note: null, byName: 'Bác sĩ Demo (giả lập)', atUtc: '2026-12-02T03:00:00Z' },
        { kind: 'Reported', note: 'Xong (giả lập)', byName: 'Điều dưỡng Demo (giả lập)', atUtc: '2026-12-03T03:00:00Z' },
        { kind: 'Returned', note: 'Còn thiếu 5 hồ sơ (giả lập)', byName: 'Bác sĩ Demo (giả lập)', atUtc: '2026-12-03T05:00:00Z' },
      ],
    })
    const cancelled = meetingTask({
      id: 't-2',
      title: 'Gửi báo cáo tháng (giả lập)',
      status: 'Cancelled',
      unseen: false,
      events: [{ kind: 'Cancelled', note: 'Đã gộp vào việc khác (giả lập)', byName: 'Bác sĩ Demo (giả lập)', atUtc: '2026-12-03T06:00:00Z' }],
    })
    mockApi({
      ...baseRoutes(staffSession()),
      'GET /api/v1/meetings/tasks': [returned, cancelled],
      'GET /api/v1/meetings/tasks/t-1': returned,
      'GET /api/v1/meetings/tasks/t-2': cancelled,
    })
    const { router } = renderApp('/phong-hop/viec-sau-hop')

    const title = await screen.findByRole('button', { name: 'Rà soát hồ sơ bệnh án (giả lập)' })
    // Việc quá hạn: thẻ Quá hạn ở danh sách (không kèm Sắp đến hạn).
    expect(screen.getByText('Quá hạn')).toBeInTheDocument()
    expect(screen.queryByText('Sắp đến hạn')).not.toBeInTheDocument()
    await user.click(title)
    const drawer = await taskDrawer()
    expect(await within(drawer).findByText('Người giao trả lại việc: Còn thiếu 5 hồ sơ (giả lập)')).toBeInTheDocument()
    expect(within(drawer).getByText('Quá hạn')).toBeInTheDocument()
    await user.click(within(drawer).getByRole('button', { name: 'Đóng' }))

    // Việc đã hủy nằm ở bộ lọc Đã hủy, không ở Chưa xong.
    expect(screen.queryByRole('button', { name: 'Gửi báo cáo tháng (giả lập)' })).not.toBeInTheDocument()
    await act(() => router.navigate('/phong-hop/viec-sau-hop?loc=cancelled'))
    await user.click(await screen.findByRole('button', { name: 'Gửi báo cáo tháng (giả lập)' }))
    expect(await screen.findByText('Việc đã hủy: Đã gộp vào việc khác (giả lập)')).toBeInTheDocument()
  })

  it('việc tôi giao, theo dõi: lọc trạng thái; trả lại việc đã báo xong, sửa hạn, xác nhận hoàn thành; hủy việc phải ghi lý do', { timeout: 60_000 }, async () => {
    const user = userEvent.setup()
    const newDue = dayjs().add(10, 'day')
    const leadActions: MeetingTaskActions = { edit: true, cancel: true, confirm: true, return: true, progress: false, report: false, attach: true }
    let reported = meetingTask({
      status: 'Reported',
      unseen: false,
      lastNote: 'Đã rà soát đủ 35 hồ sơ (giả lập)',
      actions: leadActions,
      events: [
        { kind: 'Assigned', note: null, byName: 'Bác sĩ Demo (giả lập)', atUtc: '2026-12-02T03:00:00Z' },
        { kind: 'Reported', note: 'Đã rà soát đủ 35 hồ sơ (giả lập)', byName: 'Điều dưỡng Demo (giả lập)', atUtc: '2026-12-03T03:00:00Z' },
      ],
    })
    const done = meetingTask({
      id: 't-2',
      title: 'Gửi báo cáo tháng (giả lập)',
      status: 'Done',
      unseen: false,
      assigneeUserId: 'u-tp',
      assigneeName: 'Tiếp đón Demo (giả lập)',
      confirmedByName: 'Bác sĩ Demo (giả lập)',
      completedAtUtc: '2026-12-03T04:00:00Z',
    })
    const { calls } = mockApi({
      ...baseRoutes(chairSession()),
      'GET /api/v1/meetings/counts': counts({ tasksToConfirm: 1 }),
      'GET /api/v1/meetings/tasks': (call) => (new URLSearchParams(call.search).get('assigned') === 'true' ? [reported, done] : []),
      'GET /api/v1/meetings/tasks/t-1': () => reported,
      'POST /api/v1/meetings/tasks/t-1/return': (call) =>
        (reported = {
          ...reported,
          status: 'InProgress',
          lastNote: noteOf(call),
          actions: { ...leadActions, return: false },
          events: [...reported.events, { kind: 'Returned', note: noteOf(call), byName: 'Bác sĩ Demo (giả lập)', atUtc: dayjs().toISOString() }],
        }),
      'PUT /api/v1/meetings/tasks/t-1': (call) => (reported = { ...reported, ...(call.body as Partial<MeetingTask>) }),
      'POST /api/v1/meetings/tasks/t-1/confirm': () =>
        (reported = {
          ...reported,
          status: 'Done',
          confirmedByName: 'Bác sĩ Demo (giả lập)',
          completedAtUtc: dayjs().toISOString(),
          actions: NO_TASK_ACTIONS,
          events: [...reported.events, { kind: 'Confirmed', note: null, byName: 'Bác sĩ Demo (giả lập)', atUtc: dayjs().toISOString() }],
        }),
    })
    const { router } = renderApp('/phong-hop/viec-sau-hop')

    expect(await screen.findByText('Không có việc nào của bạn ở trạng thái này.')).toBeInTheDocument()
    await user.click(await screen.findByRole('tab', { name: 'Việc tôi giao, theo dõi (1)' }))
    expect(await screen.findByRole('button', { name: 'Rà soát hồ sơ bệnh án (giả lập)' })).toBeInTheDocument()
    expect(router.state.location.search).toBe('?xem=toi-giao')
    expect(lastCall(calls, 'GET', '/api/v1/meetings/tasks')?.search).toBe('?assigned=true')
    expect(screen.getByRole('columnheader', { name: 'Người thực hiện' })).toBeInTheDocument()
    expect(screen.getByText('Ghi chú gần nhất: Đã rà soát đủ 35 hồ sơ (giả lập)')).toBeInTheDocument()
    // Mặc định Chưa xong: việc đã hoàn thành không hiện.
    expect(screen.queryByRole('button', { name: 'Gửi báo cáo tháng (giả lập)' })).not.toBeInTheDocument()

    await user.click(screen.getByRole('combobox', { name: 'Trạng thái' }))
    await user.click(await screen.findByTitle('Đã hoàn thành'))
    expect(await screen.findByRole('button', { name: 'Gửi báo cáo tháng (giả lập)' })).toBeInTheDocument()
    expect(screen.queryByRole('button', { name: 'Rà soát hồ sơ bệnh án (giả lập)' })).not.toBeInTheDocument()
    expect(new URLSearchParams(router.state.location.search).get('loc')).toBe('done')
    await user.click(screen.getByRole('combobox', { name: 'Trạng thái' }))
    await user.click(await screen.findByTitle('Chưa xong'))
    expect(await screen.findByRole('button', { name: 'Rà soát hồ sơ bệnh án (giả lập)' })).toBeInTheDocument()
    expect(router.state.location.search).toBe('?xem=toi-giao')

    await user.click(screen.getByRole('button', { name: 'Rà soát hồ sơ bệnh án (giả lập)' }))
    const drawer = await taskDrawer()
    expect(await within(drawer).findByText('Người thực hiện đã báo xong, chờ bạn xác nhận.')).toBeInTheDocument()
    expect(within(drawer).getByText('Kết quả: Đã rà soát đủ 35 hồ sơ (giả lập)')).toBeInTheDocument()
    // Người giao không phải người nhận: không báo đã xem, không ghi tiến độ.
    expect(within(drawer).queryByRole('button', { name: /Ghi tiến độ/ })).not.toBeInTheDocument()

    // Trả lại: bắt buộc ghi lý do.
    await user.click(within(drawer).getByRole('button', { name: /Trả lại/ }))
    const back = await dialogTitled('Trả lại việc')
    await user.click(within(back).getByRole('button', { name: 'Trả lại' }))
    expect(await within(back).findByText('Nhập lý do trả lại.')).toBeInTheDocument()
    await user.type(within(back).getByLabelText('Lý do trả lại'), 'Còn thiếu 5 hồ sơ (giả lập)')
    await user.click(within(back).getByRole('button', { name: 'Trả lại' }))
    expect(await screen.findByText('Đã trả lại việc.')).toBeInTheDocument()
    expect(lastCall(calls, 'POST', '/api/v1/meetings/tasks/t-1/return')?.body).toEqual({ note: 'Còn thiếu 5 hồ sơ (giả lập)' })
    expect(await within(drawer).findByText('Đang làm')).toBeInTheDocument()
    expect(within(drawer).queryByText('Người thực hiện đã báo xong, chờ bạn xác nhận.')).not.toBeInTheDocument()

    // Sửa hạn.
    await user.click(within(drawer).getByRole('button', { name: /Sửa việc/ }))
    const edit = await dialogTitled('Sửa việc')
    expect(within(edit).getByLabelText('Nội dung công việc')).toHaveValue('Rà soát hồ sơ bệnh án (giả lập)')
    const picker = within(edit).getByLabelText('Hạn hoàn thành')
    await user.click(picker)
    await user.clear(picker)
    await user.type(picker, `${newDue.format('DD/MM/YYYY')}{Enter}`)
    await user.click(within(edit).getByRole('button', { name: 'Lưu' }))
    expect(await screen.findByText('Đã sửa việc.')).toBeInTheDocument()
    expect(lastCall(calls, 'PUT', '/api/v1/meetings/tasks/t-1')?.body).toEqual({
      title: 'Rà soát hồ sơ bệnh án (giả lập)',
      detail: null,
      dueDate: newDue.format('YYYY-MM-DD'),
    })
    expect(await within(drawer).findByText(newDue.format('DD/MM/YYYY'))).toBeInTheDocument()

    // Hủy việc phải ghi lý do (đóng hộp, không hủy).
    await user.click(within(drawer).getByRole('button', { name: /Hủy việc/ }))
    const cancel = await dialogTitled('Hủy việc')
    await user.click(within(cancel).getByRole('button', { name: 'Hủy việc' }))
    expect(await within(cancel).findByText('Nhập lý do hủy việc.')).toBeInTheDocument()
    await user.click(within(cancel).getAllByRole('button', { name: 'Đóng' }).at(-1)!)
    expect(lastCall(calls, 'POST', '/api/v1/meetings/tasks/t-1/cancel')).toBeUndefined()

    // Xác nhận hoàn thành khi người nhận chưa báo xong lại: ghi chú không bắt buộc.
    await user.click(within(drawer).getByRole('button', { name: /Xác nhận hoàn thành/ }))
    const confirm = await dialogTitled('Xác nhận hoàn thành')
    expect(within(confirm).getByText('Người thực hiện chưa báo xong: xác nhận thì việc được ghi đã hoàn thành.')).toBeInTheDocument()
    await user.click(within(confirm).getByRole('button', { name: 'Xác nhận' }))
    expect(await screen.findByText('Đã xác nhận hoàn thành.')).toBeInTheDocument()
    expect(lastCall(calls, 'POST', '/api/v1/meetings/tasks/t-1/confirm')?.body).toEqual({ note: null })
    expect(await within(drawer).findByText('Đã hoàn thành')).toBeInTheDocument()
    const confirmedLabel = within(drawer).getByText('Xác nhận hoàn thành', { selector: '.ant-descriptions-item-label > span' })
    expect(confirmedLabel.parentElement?.nextElementSibling).toHaveTextContent(/^Bác sĩ Demo \(giả lập\), \d{2}\/\d{2}\/\d{4}/)
    expect(within(drawer).queryByRole('button', { name: /Sửa việc/ })).not.toBeInTheDocument()
    expect(within(drawer).queryByRole('button', { name: /Đính kèm file/ })).not.toBeInTheDocument()
    expect(calls.filter((c) => c.path.endsWith('/seen'))).toHaveLength(0)
  })

  it('số trên menu, nhắc ở Tổng quan: chưa chốt điểm danh, biên bản chờ duyệt, việc sau họp', { timeout: 30_000 }, async () => {
    mockApi({
      ...baseRoutes(session({ permissions: [Permissions.MeetingsUse] })),
      'GET /api/v1/meetings/counts': counts({ tasksToDo: 2, tasksToConfirm: 1, minutesToApprove: 1, attendanceToLock: 1 }),
    })
    renderApp('/')
    expect(
      await screen.findByText(
        'Phòng họp: 1 cuộc họp chưa chốt điểm danh, 1 biên bản chờ bạn duyệt, 2 việc sau họp mới giao, sắp đến hạn hoặc quá hạn, 1 việc đã báo xong chờ bạn xác nhận.',
      ),
    ).toBeInTheDocument()
    const reminder = screen.getByText(/^Phòng họp: 1 cuộc họp chưa chốt điểm danh/).closest('.ant-alert') as HTMLElement
    expect(reminder).toHaveClass('ant-alert-warning')
    expect(within(reminder).getByRole('link', { name: 'Cuộc họp của tôi' })).toHaveAttribute('href', '/phong-hop/cua-toi')
    expect(within(reminder).getByRole('link', { name: 'Việc sau họp' })).toHaveAttribute('href', '/phong-hop/viec-sau-hop')
    // Nhóm Phòng họp cộng số của các mục con: 2 (Cuộc họp của tôi) + 3 (Việc sau họp).
    expect(screen.getAllByTitle('5 việc cần chú ý').length).toBeGreaterThan(0)
  })

  it('Cuộc họp của tôi: nhắc chưa chốt điểm danh, biên bản chờ duyệt; danh sách có trạng thái biên bản', { timeout: 30_000 }, async () => {
    const user = userEvent.setup()
    mockApi({
      ...baseRoutes(chairSession()),
      'GET /api/v1/meetings/counts': counts({ minutesToApprove: 1, attendanceToLock: 1 }),
      'GET /api/v1/meetings/mine': [
        item({ me: role({ chair: true }), minutesStatus: 'Submitted' }),
        item({ id: 'm-2', title: 'Họp hội đồng thuốc (giả lập)', me: role({ secretary: true }), minutesStatus: 'Draft' }),
        item({ id: 'm-3', title: 'Sinh hoạt khoa học (giả lập)', attendanceLocked: true, minutesStatus: 'Approved' }),
      ],
    })
    renderApp('/phong-hop/cua-toi?xem=da-qua')

    expect(
      await screen.findByText('Cần chú ý: 1 cuộc họp đã kết thúc chưa chốt điểm danh (tab Đã qua); 1 biên bản chờ bạn duyệt.'),
    ).toBeInTheDocument()
    expect(await screen.findByText('Giao ban chuyên môn (giả lập)')).toBeInTheDocument()
    expect(screen.getByText('Biên bản: chờ chủ trì duyệt')).toBeInTheDocument()
    expect(screen.getByText('Biên bản: bản nháp')).toBeInTheDocument()
    expect(screen.getByText('Biên bản: đã duyệt')).toBeInTheDocument()
    expect(screen.getByText('Biên bản chờ bạn duyệt')).toBeInTheDocument()
    expect(screen.getAllByText('Chưa chốt điểm danh')).toHaveLength(1)
    // Menu: biên bản chờ duyệt + chưa chốt điểm danh = 2.
    expect(screen.getAllByTitle('2 việc cần chú ý').length).toBeGreaterThan(0)
    await user.click(screen.getByRole('link', { name: 'Họp hội đồng thuốc (giả lập)' }))
  })
})
