import { useQueryClient } from '@tanstack/react-query'
import dayjs from 'dayjs'
import { attendanceKeys, type AttendanceHalf, type AttendanceSymbol } from '../../api/attendance'

/** Tháng trên địa chỉ trang (?thang=2026-10). */
export const MONTH_FORMAT = 'YYYY-MM'

export interface PeriodMonth {
  year: number
  month: number
}

/** Tháng chấm công từ địa chỉ trang; sai dạng thì không có (dùng tháng mặc định). */
export function parseMonth(value: string | null): PeriodMonth | null {
  if (!value || !/^\d{4}-\d{2}$/.test(value)) {
    return null
  }
  const parsed = dayjs(`${value}-01`)
  return parsed.isValid() ? { year: parsed.year(), month: parsed.month() + 1 } : null
}

export function monthParam(period: PeriodMonth): string {
  return `${period.year}-${String(period.month).padStart(2, '0')}`
}

/**
 * Tháng chấm công đang chạy theo ngày bắt đầu kỳ: kỳ tháng m từ ngày <paramref name="startDay"/> tháng m-1 đến ngày trước đó của tháng m
 * (bắt đầu kỳ ngày 1 là tháng dương lịch).
 */
export function currentPeriodMonth(startDay: number, today = dayjs()): PeriodMonth {
  const next = startDay > 1 && today.date() >= startDay ? today.add(1, 'month') : today
  return { year: next.year(), month: next.month() + 1 }
}

/** Thứ viết tắt như mẫu bảng chấm công: T2…T7, CN. */
export function weekdayLabel(date: string): string {
  const day = dayjs(date).day()
  return day === 0 ? 'CN' : `T${day + 1}`
}

/** Vị trí ô (Sáng, Chiều) của một ngày trong mảng ô của dòng. */
export function cellIndex(fromDate: string, date: string, half: AttendanceHalf): number {
  return dayjs(date).diff(dayjs(fromDate), 'day') * 2 + (half === 'Morning' ? 0 : 1)
}

/** Khóa của một ô đã chọn trên lưới: mã nhân viên và vị trí ô (ngày × 2 + buổi). */
export const cellKey = (userId: string, index: number) => `${userId}:${index}`

/** Ký hiệu đang dùng, theo thứ tự hiển thị. */
export function activeSymbols(symbols: AttendanceSymbol[] | undefined): AttendanceSymbol[] {
  return (symbols ?? []).filter((s) => s.isActive).sort((a, b) => a.sortOrder - b.sortOrder || a.code.localeCompare(b.code))
}

/** Tên ký hiệu theo mã (không phân biệt chữ hoa, chữ thường như phần mềm). */
export function symbolNames(symbols: AttendanceSymbol[] | undefined): Map<string, string> {
  return new Map((symbols ?? []).map((s) => [s.code.toLocaleLowerCase('vi'), s.name]))
}

export function symbolName(names: Map<string, string>, code: string | null): string | undefined {
  return code ? names.get(code.toLocaleLowerCase('vi')) : undefined
}

/** Sau một thao tác chấm công: tải lại công của tôi, bảng, danh sách, đề nghị sửa công. */
export function useAttendanceSaved() {
  const queryClient = useQueryClient()
  return () => void queryClient.invalidateQueries({ queryKey: attendanceKeys.all })
}
