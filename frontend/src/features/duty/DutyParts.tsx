import { DatePicker, Select, Tag } from 'antd'
import dayjs from 'dayjs'
import type { CSSProperties } from 'react'
import type { AttendanceSymbol } from '../../api/attendance'
import {
  DUTY_ROSTER_STATUS_COLORS,
  DUTY_SWAP_STATUS_COLORS,
  DUTY_SWAP_STATUS_LABELS,
  type DutyRosterKind,
  type DutyRosterStatus,
  type DutySwapStatus,
} from '../../api/duty'
import { dutyChoices, rosterStatusLabel, type DutyMonth } from './dutyHelpers'

export function RosterStatusTag({ kind, status }: { kind: DutyRosterKind; status: DutyRosterStatus | null }) {
  return status ? <Tag color={DUTY_ROSTER_STATUS_COLORS[status]}>{rosterStatusLabel(kind, status)}</Tag> : <Tag>Chưa lập lịch</Tag>
}

export function SwapStatusTag({ status }: { status: DutySwapStatus }) {
  return <Tag color={DUTY_SWAP_STATUS_COLORS[status]}>{DUTY_SWAP_STATUS_LABELS[status]}</Tag>
}

/** Chọn tháng của lịch trực (tháng dương lịch). */
export function DutyMonthPicker({ value, onChange }: { value: DutyMonth; onChange: (value: DutyMonth) => void }) {
  return (
    <DatePicker
      picker="month"
      format="MM/YYYY"
      allowClear={false}
      aria-label="Tháng lịch trực"
      value={dayjs(new Date(value.year, value.month - 1, 1))}
      onChange={(picked) => picked && onChange({ year: picked.year(), month: picked.month() + 1 })}
    />
  )
}

/** Chọn ký hiệu ghi vào lịch trực: ký hiệu trực, nghỉ bù (mã gốc của nhóm biến thể theo ngày). */
export function DutyCodeSelect({
  symbols,
  value,
  onChange,
  style,
}: {
  symbols: AttendanceSymbol[] | undefined
  value: string | null
  onChange: (value: string) => void
  style?: CSSProperties
}) {
  return (
    <Select
      aria-label="Ký hiệu ghi vào ô đã chọn"
      showSearch
      optionFilterProp="label"
      placeholder="Chọn ký hiệu trực, nghỉ bù"
      value={value ?? undefined}
      onChange={onChange}
      style={style}
      options={dutyChoices(symbols).map((s) => ({ value: s.code, label: `${s.code} – ${s.name}` }))}
    />
  )
}
