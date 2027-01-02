import { useQueryClient } from '@tanstack/react-query'
import type { FormInstance } from 'antd'
import dayjs, { type Dayjs } from 'dayjs'
import { useEffect, useState } from 'react'
import { formatOvertimeHours, overtimeKeys, type OvertimeDepartment, type OvertimeMinutes, type OvertimeRequest } from '../../api/overtime'
import { applyServerFieldErrors, errorMessageWithDetails } from '../../utils/formErrors'
import { weekdayLabel } from '../attendance/attendanceHelpers'

/** Thẻ trên địa chỉ trang (?tab=…): đề nghị của khoa, chờ tôi duyệt, bảng tổng hợp, mức cảnh báo. */
export type OvertimeTab = 'de-nghi' | 'cho-duyet' | 'tong-hop' | 'muc-canh-bao'

/** Giá trị ô khoa/phòng của bảng tổng hợp khi xem toàn viện (Phòng TCCB, Ban Giám đốc). */
export const HOSPITAL_WIDE = 'toan-vien'

/** Chờ người dùng ngừng gõ, chọn rồi mới kiểm tra trên máy chủ (ms). */
export const OVERTIME_CHECK_DELAY_MS = 400

/** Sau một thao tác: tải lại đề nghị của khoa, đề nghị chờ duyệt (số trên menu), bảng tổng hợp, làm thêm giờ của tôi. */
export function useOvertimeSaved() {
  const queryClient = useQueryClient()
  return () => void queryClient.invalidateQueries({ queryKey: overtimeKeys.all })
}

/** Giá trị sau khi ngừng đổi <paramref name="delay"/> ms (dùng với chuỗi, số để so sánh ổn định giữa các lần vẽ). */
export function useDebouncedValue<T>(value: T, delay: number): T {
  const [debounced, setDebounced] = useState(value)
  useEffect(() => {
    const timer = window.setTimeout(() => setDebounced(value), delay)
    return () => window.clearTimeout(timer)
  }, [value, delay])
  return debounced
}

/** Ngày làm thêm có thứ: "T5 03/12/2026". */
export function formatOvertimeDate(date: string): string {
  return `${weekdayLabel(date)} ${dayjs(date).format('DD/MM/YYYY')}`
}

/** Đề nghị đang vượt mức cảnh báo: duyệt phải ghi lý do. */
export function isOverLimit(request: OvertimeRequest): boolean {
  return (request.warnings?.excesses.length ?? 0) > 0
}

/** Khoa/phòng đang xem: khoa trên địa chỉ trang, rồi khoa/phòng chính của tài khoản (đứng đầu danh sách khoa của tài khoản), rồi khoa đầu danh sách. */
export function pickDepartment(departments: OvertimeDepartment[], requested: string | null, mine: string[]): OvertimeDepartment | null {
  const find = (id: string | null) => departments.find((d) => d.id === id)
  return find(requested) ?? mine.map(find).find((d) => d !== undefined) ?? departments[0] ?? null
}

/** Các loại giờ (ngày thường, ngày nghỉ hằng tuần, ngày lễ, Tết; ban ngày, ban đêm) theo thứ tự cột của bảng tổng hợp. */
export const OVERTIME_MINUTE_PARTS: { key: Exclude<keyof OvertimeMinutes, 'total'>; day: string; time: string }[] = [
  { key: 'workdayDay', day: 'Ngày thường', time: 'ban ngày' },
  { key: 'workdayNight', day: 'Ngày thường', time: 'ban đêm' },
  { key: 'restDayDay', day: 'Ngày nghỉ hằng tuần', time: 'ban ngày' },
  { key: 'restDayNight', day: 'Ngày nghỉ hằng tuần', time: 'ban đêm' },
  { key: 'holidayDay', day: 'Ngày lễ, Tết', time: 'ban ngày' },
  { key: 'holidayNight', day: 'Ngày lễ, Tết', time: 'ban đêm' },
]

/** Giờ được tính theo loại, bỏ loại bằng 0: ["Ngày thường ban ngày 2,75 giờ", "Ngày thường ban đêm 1 giờ"]. */
export function describeOvertimeMinutes(minutes: OvertimeMinutes): string[] {
  return OVERTIME_MINUTE_PARTS.filter((part) => minutes[part.key] > 0).map(
    (part) => `${part.day} ${part.time} ${formatOvertimeHours(minutes[part.key])} giờ`,
  )
}

/** Tổng phút được tính của các đề nghị đã duyệt theo hình thức (thanh toán, nghỉ bù). */
export function approvedMinutes(requests: OvertimeRequest[]): { pay: number; rest: number } {
  return requests
    .filter((r) => r.status === 'Approved')
    .reduce(
      (sum, r) => {
        const minutes = r.count?.minutes.total ?? 0
        return r.compensation === 'Pay' ? { ...sum, pay: sum.pay + minutes } : { ...sum, rest: sum.rest + minutes }
      },
      { pay: 0, rest: 0 },
    )
}

/** Ngày sớm nhất lập (lập bù) được: đầu kỳ chấm công trước kỳ hiện tại, như máy chủ. */
export function earliestOvertimeDate(currentYear: number, currentMonth: number, startDay: number): Dayjs {
  return dayjs(startDay === 1 ? new Date(currentYear, currentMonth - 2, 1) : new Date(currentYear, currentMonth - 3, startDay))
}

/** Lỗi theo ô từ máy chủ gắn vào ô của form; còn lại trả về câu báo hiện ở đầu hộp thoại (null khi đã gắn vào ô). */
export function formError(form: FormInstance, error: unknown): string | null {
  return applyServerFieldErrors(form, error) ? null : errorMessageWithDetails(error)
}
