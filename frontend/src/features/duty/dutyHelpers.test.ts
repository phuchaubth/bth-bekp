import dayjs from 'dayjs'
import { describe, expect, it } from 'vitest'
import type { AttendanceCategory, AttendanceSymbol } from '../../api/attendance'
import type { DutyRoster } from '../../api/duty'
import {
  countDays,
  dutyCellKey,
  dutyChoices,
  dutySymbolName,
  dutySymbols,
  fillCells,
  formatMonth,
  isRestCode,
  parsePattern,
  rosterStatusLabel,
  rotationCells,
  sameCode,
  selectedCells,
  swapItemText,
  thisMonth,
  weekday,
} from './dutyHelpers'

// Dữ liệu giả lập cho test (không phải dữ liệu thật).
const symbol = (code: string, category: AttendanceCategory, extra: Partial<AttendanceSymbol> = {}): AttendanceSymbol => ({
  id: `sym-${code}`,
  code,
  name: `Ký hiệu ${code} (giả lập)`,
  category,
  hazard: false,
  family: null,
  dayKind: 'Any',
  sortOrder: 10,
  isActive: true,
  fullPeriodBonusRate: null,
  ...extra,
})

const symbols: AttendanceSymbol[] = [
  symbol('X', 'TimeWork', { sortOrder: 1 }),
  symbol('T', 'Duty24', { family: 'T', dayKind: 'Weekday', sortOrder: 20 }),
  symbol('T1', 'Duty24', { family: 'T', dayKind: 'Weekend', sortOrder: 21 }),
  symbol('T2', 'Duty24', { family: 'T', dayKind: 'Holiday', sortOrder: 22 }),
  // Nhóm HC không có mã gốc đang dùng: hiện mọi mã của nhóm.
  symbol('HC1', 'DutyShift', { family: 'HC', dayKind: 'Weekend', sortOrder: 31 }),
  symbol('HC2', 'DutyShift', { family: 'HC', dayKind: 'Holiday', sortOrder: 32 }),
  symbol('HC', 'DutyShift', { family: 'HC', dayKind: 'Weekday', sortOrder: 30, isActive: false }),
  symbol('Đ', 'DutyShift', { sortOrder: 40 }),
  symbol('B1', 'CompensatoryRest', { sortOrder: 50 }),
  symbol('B', 'CompensatoryRest', { sortOrder: 50 }),
  symbol('P', 'PaidPersonalLeave', { sortOrder: 60 }),
]

/** Lịch ba người × bốn ngày (06/11 đến 09/11/2026). */
const roster = { rows: ['u-a', 'u-b', 'u-c'].map((userId) => ({ userId })), days: ['06', '07', '08', '09'].map((d) => ({ date: `2026-11-${d}` })) } as unknown as DutyRoster

const keys = (...cells: [string, number][]) => new Set(cells.map(([user, day]) => dutyCellKey(user, day)))

describe('dutyHelpers', () => {
  it('ký hiệu dùng trên lịch trực: chỉ trực, nghỉ bù đang dùng; nhóm theo ngày chỉ hiện mã gốc', () => {
    expect(dutySymbols(symbols).map((s) => s.code)).toEqual(['T', 'T1', 'T2', 'HC1', 'HC2', 'Đ', 'B', 'B1'])
    expect(dutyChoices(symbols).map((s) => s.code)).toEqual(['T', 'HC1', 'HC2', 'Đ', 'B', 'B1'])
    expect(dutyChoices(undefined)).toEqual([])
  })

  it('nghỉ bù, tên ký hiệu, so mã không phân biệt chữ hoa, chữ thường', () => {
    expect(isRestCode(symbols, 'b1')).toBe(true)
    expect(isRestCode(symbols, 'T')).toBe(false)
    expect(isRestCode(symbols, null)).toBe(false)
    expect(dutySymbolName(symbols, 'đ')).toBe('Ký hiệu Đ (giả lập)')
    expect(dutySymbolName(symbols, null)).toBeUndefined()
    expect(sameCode('đ', 'Đ')).toBe(true)
    expect(sameCode(null, null)).toBe(false)
    expect(countDays(symbols, ['T', null, 'b1', 'Đ', 'B'])).toEqual({ duty: 2, rest: 2 })
  })

  it('đọc mẫu ca xoay vòng: dấu phẩy, dấu cách, mũi tên; "-" là ngày trống', () => {
    expect(parsePattern('N, Đ, B1')).toEqual(['N', 'Đ', 'B1'])
    expect(parsePattern(' N → Đ > B1 ')).toEqual(['N', 'Đ', 'B1'])
    expect(parsePattern('N;-;B1')).toEqual(['N', null, 'B1'])
    expect(parsePattern('')).toBeNull()
    expect(parsePattern(' - , - ')).toBeNull()
  })

  it('ô đã chọn theo thứ tự dòng rồi ngày; ghi cùng một ký hiệu hoặc xóa ô', () => {
    const selected = keys(['u-c', 0], ['u-a', 3], ['u-a', 1])
    expect(selectedCells(roster, selected)).toEqual([
      { userId: 'u-a', dayIndex: 1 },
      { userId: 'u-a', dayIndex: 3 },
      { userId: 'u-c', dayIndex: 0 },
    ])
    expect(fillCells(roster, selected, null)).toEqual([
      { userId: 'u-a', date: '2026-11-07', code: null },
      { userId: 'u-a', date: '2026-11-09', code: null },
      { userId: 'u-c', date: '2026-11-06', code: null },
    ])
  })

  it('điền xoay vòng: mỗi người bắt đầu từ ô chọn đầu tiên của mình, ngày không chọn vẫn tính vòng, người sau lệch một ngày', () => {
    // A chọn 07/11 và 09/11 (bỏ 08/11), C chọn 08/11, 09/11; B không chọn ô nào.
    const selected = keys(['u-a', 1], ['u-a', 3], ['u-c', 2], ['u-c', 3])
    const pattern = ['N', 'Đ', null]
    expect(rotationCells(roster, selected, pattern, false)).toEqual([
      { userId: 'u-a', date: '2026-11-07', code: 'N' },
      { userId: 'u-a', date: '2026-11-09', code: null },
      { userId: 'u-c', date: '2026-11-08', code: 'N' },
      { userId: 'u-c', date: '2026-11-09', code: 'Đ' },
    ])
    // Lệch theo thứ tự người có ô được chọn (A thứ nhất, C thứ hai).
    expect(rotationCells(roster, selected, pattern, true)).toEqual([
      { userId: 'u-a', date: '2026-11-07', code: 'N' },
      { userId: 'u-a', date: '2026-11-09', code: null },
      { userId: 'u-c', date: '2026-11-08', code: 'Đ' },
      { userId: 'u-c', date: '2026-11-09', code: null },
    ])
  })

  it('tháng, thứ, trạng thái lịch, một ngày của đề nghị đổi trực', () => {
    expect(formatMonth({ year: 2027, month: 3 })).toBe('03/2027')
    expect(thisMonth(dayjs('2026-12-31T23:00:00'))).toEqual({ year: 2026, month: 12 })
    expect(weekday('2026-11-08')).toBe('CN')
    expect(weekday('2026-11-09')).toBe('T2')
    expect(weekday('2026-11-07')).toBe('T7')
    expect(rosterStatusLabel('Hospital', 'Draft')).toBe('Phòng KHTH đang lập')
    expect(rosterStatusLabel('Department', 'Draft')).toBe('Khoa đang lập')
    expect(rosterStatusLabel('Hospital', 'Approved')).toBe('Phòng KHTH đã duyệt')
    expect(swapItemText({ date: '2026-11-07', requesterCode: 'Đ', counterpartCode: null })).toBe('07/11: Đ ⇄ –')
  })
})
