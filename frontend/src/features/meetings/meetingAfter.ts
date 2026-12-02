import dayjs, { type Dayjs } from 'dayjs'
import { MEETING_LIMITS, type MeetingListItem, type MeetingTask, type MeetingTaskStatus } from '../../api/meetings'
import { SHOW_DATE } from './meetingHelpers'

/** Trang Việc sau họp (quyết định 85c): việc của tôi, việc tôi giao và theo dõi. */
export const MEETING_TASKS_PATH = '/phong-hop/viec-sau-hop'

export type TaskFilter = 'open' | 'reported' | 'done' | 'cancelled' | 'all'

/** Bộ lọc trạng thái ở trang Việc sau họp; mặc định là việc chưa xong (gồm việc đã báo xong, chờ xác nhận). */
export const TASK_FILTERS: { value: TaskFilter; label: string }[] = [
  { value: 'open', label: 'Chưa xong' },
  { value: 'reported', label: 'Đã báo xong, chờ xác nhận' },
  { value: 'done', label: 'Đã hoàn thành' },
  { value: 'cancelled', label: 'Đã hủy' },
  { value: 'all', label: 'Tất cả' },
]

const FILTER_STATUSES: Record<Exclude<TaskFilter, 'all'>, MeetingTaskStatus[]> = {
  open: ['Assigned', 'InProgress', 'Reported'],
  reported: ['Reported'],
  done: ['Done'],
  cancelled: ['Cancelled'],
}

/** Bộ lọc trên địa chỉ trang (`?loc=`); giá trị lạ thì về mặc định. */
export function parseTaskFilter(value: string | null): TaskFilter {
  return TASK_FILTERS.some((f) => f.value === value) ? (value as TaskFilter) : 'open'
}

export function taskMatches(task: Pick<MeetingTask, 'status'>, filter: TaskFilter): boolean {
  return filter === 'all' || FILTER_STATUSES[filter].includes(task.status)
}

/** Hạn hoàn thành từ máy chủ (yyyy-MM-dd) thành "09/12/2026". */
export function dueDateText(dueDate: string): string {
  return dayjs(dueDate).format(SHOW_DATE)
}

/** Hạn chọn được khi giao, sửa việc: từ hôm nay đến 2 năm sau (máy chủ kiểm tra lại theo giờ Việt Nam). */
export function isDueDateDisabled(date: Dayjs, today: Dayjs = dayjs()): boolean {
  const day = date.startOf('day')
  const first = today.startOf('day')
  return day.isBefore(first) || day.isAfter(first.add(MEETING_LIMITS.taskMaxDueDays, 'day'))
}

/** Tên file tải về như máy chủ đặt: "danh-sach-du-hop-20261202-0800.pdf", "bien-ban-hop-20261202-0800.pdf". */
export function meetingDocumentName(kind: 'danh-sach-du-hop' | 'bien-ban-hop', startsAtUtc: string, extension: 'pdf' | 'xlsx'): string {
  return `${kind}-${dayjs(startsAtUtc).format('YYYYMMDD-HHmm')}.${extension}`
}

/**
 * Việc sau họp còn chờ người xem ở danh sách Cuộc họp của tôi: người tổ chức, thư ký chưa chốt điểm danh cuộc họp đã kết thúc; biên bản chờ
 * chủ trì duyệt (chủ trì).
 */
export function afterMeetingNotes(item: MeetingListItem): string[] {
  const notes: string[] = []
  if (item.status === 'Scheduled' && item.ended && !item.attendanceLocked && (item.me.organizer || item.me.secretary)) {
    notes.push('Chưa chốt điểm danh')
  }
  if (item.minutesStatus === 'Submitted' && item.me.chair) {
    notes.push('Biên bản chờ bạn duyệt')
  }
  return notes
}
