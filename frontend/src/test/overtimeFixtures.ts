import type { OvertimeList, OvertimeMinutes, OvertimeRequest } from '../api/overtime'

/**
 * Dữ liệu dùng chung cho test làm thêm giờ (quyết định 81d): trang Làm thêm giờ và thẻ Làm thêm giờ của tôi ở trang Công của tôi.
 * Dữ liệu giả lập cho test (không phải dữ liệu thật).
 */

/** Số phút theo loại ngày, ban ngày, ban đêm; tổng tự cộng. */
export const overtimeMinutes = (parts: Partial<Omit<OvertimeMinutes, 'total'>> = {}): OvertimeMinutes => {
  const m = { workdayDay: 0, workdayNight: 0, restDayDay: 0, restDayNight: 0, holidayDay: 0, holidayNight: 0, ...parts }
  return { ...m, total: m.workdayDay + m.workdayNight + m.restDayDay + m.restDayNight + m.holidayDay + m.holidayNight }
}

/** Đề nghị chờ Trưởng khoa duyệt, chưa có giờ được tính, không cảnh báo, không có nút. */
export const overtimeRequest = (overrides: Partial<OvertimeRequest> = {}): OvertimeRequest => ({
  id: 'ot-1',
  batchId: 'b-1',
  departmentId: 'd-noi',
  departmentName: 'Khoa Nội tổng hợp',
  userId: 'u-b',
  fullName: 'Điều dưỡng B (giả lập)',
  title: 'Điều dưỡng',
  date: '2026-12-02',
  startTime: '17:00:00',
  endTime: '20:00:00',
  plannedMinutes: 180,
  content: 'Bàn giao người bệnh nặng (giả lập)',
  compensation: 'Pay',
  isLate: false,
  status: 'Pending',
  level: 'Department',
  createdByName: 'Trưởng khoa Nội (giả lập)',
  createdAtUtc: '2026-12-01T03:00:00Z',
  decidedByName: null,
  decisionNote: null,
  decidedAtUtc: null,
  decidedOverLimit: false,
  cancelledByName: null,
  cancelledAtUtc: null,
  count: null,
  warnings: { excesses: [], duties: [], regularOverlap: null },
  canDecide: false,
  canCancel: false,
  ...overrides,
})

/** Đề nghị của Khoa Nội trong kỳ chấm công tháng 12/2026 (bảng chấm công khoa đang chấm). */
export const overtimeList = (requests: OvertimeRequest[], overrides: Partial<OvertimeList> = {}): OvertimeList => ({
  departmentId: 'd-noi',
  departmentName: 'Khoa Nội tổng hợp',
  year: 2026,
  month: 12,
  from: '2026-12-01',
  to: '2026-12-31',
  sheetStatus: 'Draft',
  canCreate: true,
  requests,
  ...overrides,
})
