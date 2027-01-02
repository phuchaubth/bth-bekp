import dayjs, { type Dayjs } from 'dayjs'
import { MEETING_LIMITS, type MeetingListItem, type MeetingPerson, type MeetingRepeat } from '../../api/meetings'

/** Ngày gửi máy chủ (yyyy-MM-dd). */
export const API_DATE = 'YYYY-MM-DD'
export const SHOW_DATE = 'DD/MM/YYYY'

const DAY_NAMES = ['Chủ nhật', 'Thứ Hai', 'Thứ Ba', 'Thứ Tư', 'Thứ Năm', 'Thứ Sáu', 'Thứ Bảy']

/** "Thứ Hai" … "Chủ nhật". */
export function dayName(date: Dayjs): string {
  return DAY_NAMES[date.day()]
}

const lowerFirst = (text: string) => text.charAt(0).toLowerCase() + text.slice(1)

/** "14:00–16:00, thứ Năm 03/12/2026"; họp qua ngày: "22:00 03/12/2026 – 02:00 04/12/2026". */
export function meetingWhen(startsAtUtc: string, endsAtUtc: string): string {
  const start = dayjs(startsAtUtc)
  const end = dayjs(endsAtUtc)
  if (!start.isSame(end, 'day')) {
    return `${start.format(`HH:mm ${SHOW_DATE}`)} – ${end.format(`HH:mm ${SHOW_DATE}`)}`
  }
  return `${start.format('HH:mm')}–${end.format('HH:mm')}, ${lowerFirst(dayName(start))} ${start.format(SHOW_DATE)}`
}

/** Phòng họp và/hoặc địa điểm: "Phòng họp A – Tầng 3", "Hội trường khoa". */
export function meetingPlace(item: Pick<MeetingListItem, 'roomName' | 'location'>): string {
  return [item.roomName, item.location].filter(Boolean).join(' – ') || '—'
}

/** Thứ Hai của tuần chứa ngày. */
export function weekStart(date: Dayjs): Dayjs {
  return date.startOf('day').subtract((date.day() + 6) % 7, 'day')
}

/** Ngày và giờ trên biểu mẫu thành một thời điểm (giây = 0). */
export function atTime(date: Dayjs, time: Dayjs): Dayjs {
  return date.hour(time.hour()).minute(time.minute()).second(0).millisecond(0)
}

/**
 * Số người: họp mời "20 người có tên" (kèm "tối đa 30 chỗ" nếu giới hạn); họp mở "Đã có 12/50 người (còn 38 chỗ)". Số người đã có của
 * họp mở là người có tên chưa báo vắng, chưa cử người thay (máy chủ tính chỗ theo số này).
 */
export function attendanceText(item: Pick<MeetingListItem, 'attendingCount' | 'inviteeCount' | 'capacity' | 'kind'>): string {
  if (item.kind === 'Open') {
    return item.capacity !== null
      ? `Đã có ${item.attendingCount}/${item.capacity} người (còn ${Math.max(item.capacity - item.attendingCount, 0)} chỗ)`
      : `Đã có ${item.attendingCount} người`
  }
  return `${item.inviteeCount} người có tên${item.capacity !== null ? ` · tối đa ${item.capacity} chỗ` : ''}`
}

/** Trang chi tiết cuộc họp nằm dưới mục "Cuộc họp của tôi" để menu và đường dẫn vị trí đúng chỗ. */
export const MEETINGS_PATH = '/phong-hop/cua-toi'
export const NEW_MEETING_PATH = '/phong-hop/cua-toi/tao-moi'
export const meetingPath = (id: string) => `${MEETINGS_PATH}/${id}`
export const editMeetingPath = (id: string) => `${MEETINGS_PATH}/${id}/sua`

/** Vai trò của tôi: "Chủ trì", "Thư ký", "Người tổ chức", "Được mời", "Tự đăng ký" (nhiều vai trò thì nối bằng dấu phẩy). */
export function myRoleText(item: MeetingListItem): string {
  const roles = [
    item.me.chair ? 'Chủ trì' : null,
    item.me.secretary ? 'Thư ký' : null,
    item.me.organizer ? 'Người tổ chức' : null,
    !item.me.chair && !item.me.secretary && item.me.invited ? (item.me.selfRegistered ? 'Tự đăng ký' : 'Được mời') : null,
  ].filter(Boolean)
  return roles.join(', ')
}

export interface PersonOption {
  value: string
  label: string
}

export const personOption = (p: Pick<MeetingPerson, 'userId' | 'fullName' | 'title' | 'departmentName'>): PersonOption => ({
  value: p.userId,
  label: [p.fullName, p.title, p.departmentName].filter(Boolean).join(' – '),
})

/** Họp định kỳ có tối đa 53 buổi (MeetingSchedule.MaxOccurrences). */
export const MAX_OCCURRENCES = 53

/**
 * Ngày các buổi họp định kỳ như máy chủ tính (MeetingSchedule.Starts): hằng tuần cùng thứ, mỗi `interval` tuần; hằng tháng cùng ngày, mỗi
 * `interval` tháng, tháng không có ngày đó thì ngày cuối tháng; dừng ở ngày `until` (tính cả ngày đó). Sai điều kiện thì trả về câu báo.
 */
export function repeatDates(first: Dayjs, repeat: MeetingRepeat, interval: number, until: Dayjs): Dayjs[] | string {
  const firstDay = first.startOf('day')
  const lastDay = until.startOf('day')
  if (repeat === 'None') return [first]
  if (interval < 1 || interval > MEETING_LIMITS.repeatInterval) {
    return `Lặp lại mỗi 1 đến ${MEETING_LIMITS.repeatInterval} ${repeat === 'Weekly' ? 'tuần' : 'tháng'}.`
  }
  if (lastDay.isBefore(firstDay)) return 'Ngày kết thúc lặp lại phải từ ngày họp đầu tiên trở đi.'
  if (lastDay.diff(firstDay, 'day') > MEETING_LIMITS.repeatDays) return 'Họp định kỳ lặp lại tối đa một năm.'
  const dates: Dayjs[] = []
  for (let i = 0; ; i++) {
    const date = repeat === 'Weekly' ? first.add(7 * interval * i, 'day') : sameDayOfMonth(first, interval * i)
    if (date.startOf('day').isAfter(lastDay)) break
    if (dates.length === MAX_OCCURRENCES) return `Họp định kỳ có tối đa ${MAX_OCCURRENCES} buổi: chọn ngày kết thúc lặp lại sớm hơn.`
    dates.push(date)
  }
  return dates
}

function sameDayOfMonth(first: Dayjs, months: number): Dayjs {
  const month = first.startOf('month').add(months, 'month')
  return month.date(Math.min(first.date(), month.daysInMonth())).hour(first.hour()).minute(first.minute())
}

/** Mô tả cách lặp như máy chủ ghi (MeetingSchedule.Describe): "Hằng tuần, thứ Hai, đến 28/12/2026". */
export function describeRepeat(first: Dayjs, repeat: MeetingRepeat, interval: number, until: Dayjs): string {
  const end = until.format(SHOW_DATE)
  if (repeat === 'Weekly') return `${interval === 1 ? 'Hằng tuần' : `${interval} tuần một lần`}, ${lowerFirst(dayName(first))}, đến ${end}`
  if (repeat === 'Monthly') return `${interval === 1 ? 'Hằng tháng' : `${interval} tháng một lần`}, ngày ${first.date()}, đến ${end}`
  return ''
}

/**
 * Câu báo giờ đi trễ (quyết định 95): đi trễ tính từ lúc thư ký bấm Bắt đầu cộng số phút cho phép; chưa bấm Bắt đầu thì chưa ai bị
 * tính đi trễ.
 */
export function lateRuleText(startedAtUtc: string | null, lateAfterMinutes: number): string {
  return startedAtUtc
    ? `Đến sau ${dayjs(startedAtUtc).add(lateAfterMinutes, 'minute').format('HH:mm')} là đi trễ`
    : `Chưa bắt đầu họp: đi trễ tính từ lúc thư ký bấm Bắt đầu thêm ${lateAfterMinutes} phút`
}
