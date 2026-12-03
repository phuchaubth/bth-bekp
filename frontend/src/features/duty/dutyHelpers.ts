import { useQueryClient } from '@tanstack/react-query'
import dayjs from 'dayjs'
import { attendanceKeys, type AttendanceCategory, type AttendanceSymbol } from '../../api/attendance'
import {
  DUTY_HOSPITAL_DRAFT_LABEL,
  DUTY_ROSTER_STATUS_LABELS,
  dutyKeys,
  type DutyEntryInput,
  type DutyRoster,
  type DutyRosterKind,
  type DutyRosterStatus,
  type DutySwapItem,
} from '../../api/duty'

/** Lịch trực chỉ ghi ký hiệu trực (24/24, ca, hành chính) và nghỉ bù (như máy chủ). */
export const DUTY_CATEGORIES: readonly AttendanceCategory[] = ['Duty24', 'DutyShift', 'CompensatoryRest']

export interface DutyMonth {
  year: number
  month: number
}

/** Lịch trực theo tháng dương lịch: tháng này. */
export function thisMonth(today = dayjs()): DutyMonth {
  return { year: today.year(), month: today.month() + 1 }
}

/** Tháng dạng "03/2027". */
export function formatMonth(month: DutyMonth): string {
  return `${String(month.month).padStart(2, '0')}/${month.year}`
}

/** Cùng ký hiệu (không phân biệt chữ hoa, chữ thường; ô trống không trùng với ô nào). */
export const sameCode = (a: string | null, b: string | null) =>
  a !== null && b !== null && a.toLocaleLowerCase('vi') === b.toLocaleLowerCase('vi')

/** Ký hiệu dùng được trên lịch trực (đang dùng), theo thứ tự danh mục. */
export function dutySymbols(symbols: AttendanceSymbol[] | undefined): AttendanceSymbol[] {
  return (symbols ?? [])
    .filter((s) => s.isActive && DUTY_CATEGORIES.includes(s.category))
    .sort((a, b) => a.sortOrder - b.sortOrder || a.code.localeCompare(b.code))
}

/**
 * Ký hiệu để chọn khi ghi lịch: nhóm biến thể theo ngày (T, N, Đ, HC) chỉ hiện mã gốc vì phần mềm tự đổi theo ngày (T ghi vào thứ Bảy
 * thành T1, ngày lễ thành T2); nhóm không có mã gốc đang dùng thì hiện mọi mã của nhóm.
 */
export function dutyChoices(symbols: AttendanceSymbol[] | undefined): AttendanceSymbol[] {
  const usable = dutySymbols(symbols)
  return usable.filter(
    (s) => s.family === null || sameCode(s.code, s.family) || !usable.some((o) => sameCode(o.code, s.family) && sameCode(o.family, s.family)),
  )
}

/** Nghỉ bù (B, B1, BL): đếm riêng với ngày trực. */
export function isRestCode(symbols: AttendanceSymbol[] | undefined, code: string | null): boolean {
  return (symbols ?? []).some((s) => sameCode(s.code, code) && s.category === 'CompensatoryRest')
}

/** Tên ký hiệu theo mã (không phân biệt chữ hoa, chữ thường). */
export function dutySymbolName(symbols: AttendanceSymbol[] | undefined, code: string | null): string | undefined {
  return (symbols ?? []).find((s) => sameCode(s.code, code))?.name
}

/** Khóa của một ô đã chọn trên lưới lịch trực: người và vị trí ngày trong tháng. */
export const dutyCellKey = (userId: string, dayIndex: number) => `${userId}:${dayIndex}`

/** Ô đã chọn, sắp theo thứ tự dòng trên lịch rồi theo ngày. */
export function selectedCells(roster: DutyRoster, selected: Set<string>): { userId: string; dayIndex: number }[] {
  return roster.rows.flatMap((row) =>
    roster.days.map((_, dayIndex) => ({ userId: row.userId, dayIndex })).filter((c) => selected.has(dutyCellKey(c.userId, c.dayIndex))),
  )
}

/**
 * Mẫu ca xoay vòng gõ tay: các ký hiệu cách nhau bởi dấu phẩy, dấu cách hoặc mũi tên ("N, Đ, B1" hoặc "N → Đ → B1"); "-" là ngày không
 * có lịch. Trả về null khi không có ký hiệu nào.
 */
export function parsePattern(text: string): (string | null)[] | null {
  const tokens = text
    .split(/[\s,;→>]+/u)
    .map((t) => t.trim())
    .filter((t) => t.length > 0)
  return tokens.length === 0 || tokens.every((t) => t === '-') ? null : tokens.map((t) => (t === '-' ? null : t))
}

/**
 * Điền ca xoay vòng vào các ô đã chọn: mỗi người bắt đầu mẫu từ ngày đầu tiên được chọn của người đó, ngày sau lấy ký hiệu kế tiếp
 * (ngày không chọn vẫn tính để giữ đúng vòng). <paramref name="stagger"/>: người sau lệch một bước so với người trước trên lịch (ba
 * người với mẫu N, Đ, B1 thì ngày nào cũng có đủ N, Đ, B1).
 */
export function rotationCells(roster: DutyRoster, selected: Set<string>, pattern: (string | null)[], stagger: boolean): DutyEntryInput[] {
  const cells = selectedCells(roster, selected)
  // Ô đã sắp theo dòng rồi theo ngày: ô đầu tiên của mỗi người là ngày bắt đầu mẫu; thứ tự người dùng để lệch ca.
  const starts = new Map<string, { day: number; order: number }>()
  for (const cell of cells) {
    if (!starts.has(cell.userId)) {
      starts.set(cell.userId, { day: cell.dayIndex, order: starts.size })
    }
  }
  return cells.map((cell) => {
    const start = starts.get(cell.userId)!
    const offset = stagger ? start.order : 0
    return {
      userId: cell.userId,
      date: roster.days[cell.dayIndex].date,
      code: pattern[(cell.dayIndex - start.day + offset) % pattern.length],
    }
  })
}

/** Ghi cùng một ký hiệu (null là xóa ô) vào các ô đã chọn. */
export function fillCells(roster: DutyRoster, selected: Set<string>, code: string | null): DutyEntryInput[] {
  return selectedCells(roster, selected).map((c) => ({ userId: c.userId, date: roster.days[c.dayIndex].date, code }))
}

/** Số ngày trực và nghỉ bù của một người trên lịch. */
export function countDays(symbols: AttendanceSymbol[] | undefined, codes: (string | null)[]): { duty: number; rest: number } {
  const filled = codes.filter((c): c is string => c !== null)
  const rest = filled.filter((c) => isRestCode(symbols, c)).length
  return { duty: filled.length - rest, rest }
}

/** Trạng thái lịch: lịch toàn viện do Phòng KHTH lập nên lúc nháp là "Phòng KHTH đang lập". */
export function rosterStatusLabel(kind: DutyRosterKind, status: DutyRosterStatus): string {
  return kind === 'Hospital' && status === 'Draft' ? DUTY_HOSPITAL_DRAFT_LABEL : DUTY_ROSTER_STATUS_LABELS[status]
}

/** Một ngày của đề nghị đổi trực: "05/03: N ⇄ –" (ký hiệu của người đề nghị ⇄ của người được đề nghị lúc đề nghị). */
export function swapItemText(item: DutySwapItem): string {
  return `${dayjs(item.date).format('DD/MM')}: ${item.requesterCode ?? '–'} ⇄ ${item.counterpartCode ?? '–'}`
}

/** Thứ viết tắt như bảng chấm công: T2…T7, CN. */
export function weekday(date: string): string {
  const day = dayjs(date).day()
  return day === 0 ? 'CN' : `T${day + 1}`
}

/**
 * Sau một thao tác lịch trực: giữ lịch máy chủ trả về (không tải lại lịch đó), tải lại danh sách, các lịch khác (ô trùng đổi theo), lịch
 * toàn viện, lịch của tôi, đổi trực, số việc trên menu; <c>timesheet</c>: thao tác đổi bảng chấm công (duyệt, trả lại lịch đã duyệt, duyệt
 * đổi trực) thì tải lại cả chấm công; <c>deletedId</c>: lịch vừa xóa (không tải lại).
 */
export function useDutySaved() {
  const queryClient = useQueryClient()
  return ({ roster, timesheet = false, deletedId }: { roster?: DutyRoster; timesheet?: boolean; deletedId?: string } = {}) => {
    if (roster) {
      queryClient.setQueryData(dutyKeys.roster(roster.id), roster)
    }
    for (const part of ['rosters', 'hospital', 'me', 'swaps', 'counts']) {
      void queryClient.invalidateQueries({ queryKey: [...dutyKeys.all, part] })
    }
    const skip = roster?.id ?? deletedId
    void queryClient.invalidateQueries({ queryKey: [...dutyKeys.all, 'roster'], predicate: (query) => query.queryKey[2] !== skip })
    if (timesheet) {
      void queryClient.invalidateQueries({ queryKey: attendanceKeys.all })
    }
  }
}
