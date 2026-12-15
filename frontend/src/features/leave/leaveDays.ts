import type { Dayjs } from 'dayjs'

/**
 * Số ngày thứ Hai đến thứ Sáu trong khoảng (tính cả hai ngày): gợi ý số ngày nghỉ "không tính ngày nghỉ hằng tuần" như mẫu đơn. Người
 * làm theo ca sửa lại theo lịch của mình.
 */
export function weekdaysBetween(from: Dayjs, to: Dayjs): number {
  if (to.isBefore(from, 'day')) return 0
  let count = 0
  for (let day = from.startOf('day'); !day.isAfter(to, 'day'); day = day.add(1, 'day')) {
    const weekday = day.day()
    if (weekday !== 0 && weekday !== 6) count++
  }
  return count
}

/** Các năm cho ô chọn năm: năm trước, năm nay, năm sau (đơn chỉ làm trong khoảng này). */
export function leaveYears(today: Dayjs): number[] {
  const year = today.year()
  return [year - 1, year, year + 1]
}

/** Hiển thị số ngày trong ô nhập: 1, 4,5 (không thêm ",0" cho số nguyên). */
export function formatDaysInput(value: number | string | undefined): string {
  return value === undefined || value === '' ? '' : String(value).replace('.', ',')
}

/** Đọc số ngày gõ trong ô nhập (dấu phẩy hoặc dấu chấm thập phân). */
export function parseDaysInput(text: string | undefined): number {
  return Number((text ?? '').replace(',', '.'))
}
