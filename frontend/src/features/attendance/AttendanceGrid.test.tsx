import { render, screen } from '@testing-library/react'
import { describe, expect, it } from 'vitest'
import type { AttendanceCell, AttendanceSheet, AttendanceTotals } from '../../api/attendance'
import { AttendanceGrid } from './AttendanceGrid'

// Dữ liệu giả lập cho test (không phải dữ liệu thật).
const totals: AttendanceTotals = {
  timeWork: 0,
  duty24: 1,
  dutyShift: 0,
  compensatoryRest: 0,
  paidPersonalLeave: 0,
  paidOther: 0,
  studyNoWork: 0,
  unpaidLeave: 0,
  socialInsurance: 0,
  hazard: 0,
  paid: 1,
  unpaid: 0,
  notCountedForBonus: 0,
  mealAllowance: 1,
}

const cell = (code: string | null, source: AttendanceCell['source']): AttendanceCell => ({ code, source, locked: false })

/** Bảng một ngày (thứ Bảy 07/11/2026): ô sáng điền theo lịch trực đã duyệt, ô chiều người chấm công ghi tay. */
const sheet: AttendanceSheet = {
  id: 's-1',
  departmentId: 'd-noi',
  departmentName: 'Khoa Nội tổng hợp',
  year: 2026,
  month: 11,
  fromDate: '2026-11-01',
  toDate: '2026-11-30',
  status: 'Draft',
  submittedByName: null,
  submittedAtUtc: null,
  approvedByName: null,
  approvedAtUtc: null,
  returnedByName: null,
  returnedAtUtc: null,
  returnReason: null,
  days: [{ date: '2026-11-07', kind: 'Weekend' }],
  rows: [{ userId: 'u-a', fullName: 'Bác sĩ A (giả lập)', title: null, cells: [cell('T1', 'Duty'), cell('X', 'Manual')], totals }],
  confirmations: [],
  canEdit: true,
  canSubmit: true,
  canApprove: false,
  canReturn: false,
  punchFromDate: null,
  punchSummaries: [],
}

describe('Bảng chấm công: ô theo lịch trực', () => {
  it('ô điền từ lịch trực đã duyệt có kiểu riêng và ghi rõ nguồn (quyết định 81c)', () => {
    render(
      <AttendanceGrid
        sheet={sheet}
        names={new Map([['t1', 'Trực 24g/24g thứ Bảy, Chủ nhật (giả lập)']])}
        editable
        selected={new Set()}
        onCellClick={() => {}}
        onMove={() => {}}
        onRemove={() => {}}
      />,
    )
    const duty = screen.getByRole('button', { name: 'Bác sĩ A (giả lập), 07/11 sáng' })
    expect(duty).toHaveTextContent('T1')
    expect(duty).toHaveAttribute('title', 'Trực 24g/24g thứ Bảy, Chủ nhật (giả lập) (theo lịch trực)')
    expect(duty.closest('td')).toHaveClass('attendance-duty')
    // Ô ghi tay giữ kiểu ô ghi tay, không phải ô theo lịch trực.
    const manual = screen.getByRole('button', { name: 'Bác sĩ A (giả lập), 07/11 chiều' }).closest('td')
    expect(manual).toHaveClass('attendance-manual')
    expect(manual).not.toHaveClass('attendance-duty')
  })
})
