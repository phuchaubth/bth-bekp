import type { MeetingActions, MeetingCheckInInfo, MeetingCounts, MeetingFile, MeetingListItem, MeetingTask } from '../api/meetings'

/**
 * Dữ liệu dùng chung cho test phòng họp, phần sau họp (quyết định 85c): mặc định chưa có thao tác sau họp, chưa chốt điểm danh, chưa có
 * biên bản, file, việc. Dữ liệu giả lập cho test (không phải dữ liệu thật).
 */
export const NO_AFTER_ACTIONS: Pick<
  MeetingActions,
  | 'lockAttendance'
  | 'reopenAttendance'
  | 'exportAttendance'
  | 'writeMinutes'
  | 'decideMinutes'
  | 'reopenMinutes'
  | 'printMinutes'
  | 'assignTasks'
  | 'start'
  | 'end'
  | 'reschedule'
  | 'minutesSigning'
> = {
  lockAttendance: false,
  reopenAttendance: false,
  exportAttendance: false,
  writeMinutes: false,
  decideMinutes: false,
  reopenMinutes: false,
  printMinutes: false,
  assignTasks: false,
  start: false,
  end: false,
  reschedule: false,
  minutesSigning: false,
}

export const NOT_LOCKED: Pick<MeetingCheckInInfo, 'locked' | 'lockedAtUtc' | 'lockedByName' | 'reopenNote' | 'reopenedByName' | 'reopenedAtUtc'> = {
  locked: false,
  lockedAtUtc: null,
  lockedByName: null,
  reopenNote: null,
  reopenedByName: null,
  reopenedAtUtc: null,
}

export const NO_AFTER_MEETING = { minutes: null, files: null, tasks: null, progress: null } as const

export const LIST_AFTER: Pick<MeetingListItem, 'attendanceLocked' | 'minutesStatus' | 'startedAtUtc'> = {
  attendanceLocked: false,
  minutesStatus: null,
  startedAtUtc: null,
}

export const NO_AFTER_COUNTS: Pick<MeetingCounts, 'tasksToDo' | 'tasksToConfirm' | 'minutesToApprove' | 'attendanceToLock'> = {
  tasksToDo: 0,
  tasksToConfirm: 0,
  minutesToApprove: 0,
  attendanceToLock: 0,
}

/** File đính kèm giả lập. */
export const meetingFile = (overrides: Partial<MeetingFile> = {}): MeetingFile => ({
  id: 'f-1',
  taskId: null,
  fileName: 'bao-cao-thang (giả lập).pdf',
  contentType: 'application/pdf',
  sizeBytes: 870_400,
  uploadedByName: 'Trưởng khoa Demo (giả lập)',
  uploadedAtUtc: '2026-12-02T03:00:00Z',
  canDelete: false,
  ...overrides,
})

/** Một việc giao sau họp giả lập (mới giao, chưa xem, hạn 5 ngày sau ngày `today`). */
export const meetingTask = (overrides: Partial<MeetingTask> = {}): MeetingTask => ({
  id: 't-1',
  meetingId: 'm-1',
  meetingTitle: 'Giao ban chuyên môn (giả lập)',
  meetingHidden: false,
  meetingStartsAtUtc: '2026-12-02T01:00:00Z',
  title: 'Rà soát hồ sơ bệnh án (giả lập)',
  detail: null,
  assigneeUserId: 'u-dd',
  assigneeName: 'Điều dưỡng Demo (giả lập)',
  assigneeDepartmentName: 'Khoa Nội tổng hợp',
  dueDate: '2026-12-09',
  status: 'Assigned',
  overdue: false,
  dueSoon: false,
  unseen: true,
  assignedByName: 'Bác sĩ Demo (giả lập)',
  assignedAtUtc: '2026-12-02T03:00:00Z',
  lastNote: null,
  reportedAtUtc: null,
  confirmedByName: null,
  completedAtUtc: null,
  actions: { edit: false, cancel: false, confirm: false, return: false, progress: false, report: false, attach: false },
  events: [],
  files: [],
  ...overrides,
})
