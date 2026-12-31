import dayjs from 'dayjs'
import type { EmrDay, EmrFormItem, EmrFormState } from '../../api/emr'
import { formatDateTime } from '../../utils/format'

/** Các mục của danh sách phiếu ở trang Đẩy PDF lên HIS; tên mục cũng là giá trị `xem` trên địa chỉ trang. */
export const viewLabels = {
  waiting: 'Chờ gửi',
  failed: 'Lỗi',
  notReady: 'Chưa đủ điều kiện',
  sent: 'Đã lên HIS',
  skipped: 'Không gửi',
  all: 'Tất cả',
}

export type EmrView = keyof typeof viewLabels

export const views = Object.keys(viewLabels) as EmrView[]

/** Nhãn của từng trạng thái, mục chứa phiếu ở trạng thái đó, gửi tay được không và đánh dấu không gửi được không. */
export const formStates: Record<EmrFormState, { label: string; color: string; view: EmrView; canSend: boolean; canSkip: boolean }> = {
  Ready: { label: 'Chưa gửi', color: 'default', view: 'waiting', canSend: true, canSkip: true },
  Waiting: { label: 'Chờ tự gửi', color: 'processing', view: 'waiting', canSend: true, canSkip: true },
  AwaitingLink: { label: 'Chờ liên kết', color: 'warning', view: 'waiting', canSend: true, canSkip: true },
  Sending: { label: 'Đang gửi', color: 'processing', view: 'waiting', canSend: false, canSkip: false },
  Failed: { label: 'Gửi lỗi', color: 'error', view: 'failed', canSend: true, canSkip: true },
  // Phiếu không bao giờ đủ điều kiện (người bệnh bỏ khám nên không có lượt tiếp nhận) phải đánh dấu được, nếu không thì ngày đó không bao giờ xong.
  NotReady: { label: 'Chưa đủ điều kiện', color: 'warning', view: 'notReady', canSend: false, canSkip: true },
  Sent: { label: 'Đã lên HIS', color: 'success', view: 'sent', canSend: false, canSkip: false },
  Skipped: { label: 'Không gửi', color: 'default', view: 'skipped', canSend: true, canSkip: false },
}

export const isInView = (item: EmrFormItem, view: EmrView) => view === 'all' || formStates[item.state].view === view

/** Mục chỉ có phiếu chưa lên HIS: chỉ hỏi máy chủ các phiếu đó, vì mỗi lần tải có giới hạn số phiếu. */
export const isUnsentView = (view: EmrView) => view !== 'sent' && view !== 'all'

type DayFigure = Exclude<keyof EmrDay, 'date'>

/** Các cột số của bảng đối chiếu theo ngày; bấm vào số thì mở mục `view` của danh sách phiếu. */
export const dayFigures: { key: DayFigure; title: string; view: EmrView }[] = [
  { key: 'signed', title: 'Ký xong', view: 'all' },
  { key: 'sent', title: 'Đã lên HIS', view: 'sent' },
  { key: 'waiting', title: 'Chờ tự gửi', view: 'waiting' },
  { key: 'awaitingLink', title: 'Chờ liên kết', view: 'waiting' },
  { key: 'ready', title: 'Chưa gửi', view: 'waiting' },
  { key: 'failed', title: 'Lỗi', view: 'failed' },
  { key: 'notReady', title: 'Chưa đủ điều kiện', view: 'notReady' },
  { key: 'skipped', title: 'Không gửi', view: 'skipped' },
]

export const sumDays = (days: EmrDay[], key: DayFigure) => days.reduce((sum, day) => sum + day[key], 0)

/** Số phiếu của từng mục; mục không biết chắc số thì không có. */
export type ViewCounts = Partial<Record<EmrView, number>>

export function countDays(days: EmrDay[]): ViewCounts {
  const counts: ViewCounts = {}
  for (const { key, view } of dayFigures) {
    counts[view] = (counts[view] ?? 0) + sumDays(days, key)
  }
  return counts
}

/** Đếm trong danh sách đã tải. `unsentOnly`: danh sách không có phiếu đã lên HIS nên không biết số của mục Đã lên HIS, Tất cả. */
export function countItems(items: EmrFormItem[], unsentOnly: boolean): ViewCounts {
  const known = unsentOnly ? views.filter(isUnsentView) : views
  return Object.fromEntries(known.map((view) => [view, items.filter((item) => isInView(item, view)).length]))
}

/** Phần mềm tự gửi phiếu ký từ lúc nào (quyết định 206); ngày bắt đầu còn ở phía trước thì là "Sẽ tự gửi". */
export const autoStartText = (startsAtUtc: string) =>
  `${dayjs().isBefore(startsAtUtc) ? 'Sẽ' : 'Đang'} tự gửi phiếu ký từ ${formatDateTime(startsAtUtc)}`
