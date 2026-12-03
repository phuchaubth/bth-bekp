import { DatePicker, Select, Tag, Tooltip, Typography } from 'antd'
import dayjs from 'dayjs'
import type { CSSProperties } from 'react'
import {
  ATTENDANCE_CORRECTION_STATUS_COLORS,
  ATTENDANCE_CORRECTION_STATUS_LABELS,
  ATTENDANCE_SHEET_STATUS_COLORS,
  ATTENDANCE_SHEET_STATUS_LABELS,
  type AttendanceCorrectionStatus,
  type AttendanceSheetStatus,
  type AttendanceSymbol,
} from '../../api/attendance'
import { activeSymbols, type PeriodMonth } from './attendanceHelpers'

export function SheetStatusTag({ status }: { status: AttendanceSheetStatus | null }) {
  return status ? <Tag color={ATTENDANCE_SHEET_STATUS_COLORS[status]}>{ATTENDANCE_SHEET_STATUS_LABELS[status]}</Tag> : <Tag>Chưa tạo bảng</Tag>
}

export function CorrectionStatusTag({ status }: { status: AttendanceCorrectionStatus }) {
  return <Tag color={ATTENDANCE_CORRECTION_STATUS_COLORS[status]}>{ATTENDANCE_CORRECTION_STATUS_LABELS[status]}</Tag>
}

/** Chọn tháng chấm công (kỳ của tháng do Phòng TCCB đặt, mặc định từ ngày 21 tháng trước đến ngày 20). */
export function MonthPicker({ value, onChange }: { value: PeriodMonth; onChange: (value: PeriodMonth) => void }) {
  return (
    <DatePicker
      picker="month"
      format="MM/YYYY"
      allowClear={false}
      aria-label="Tháng chấm công"
      value={dayjs(new Date(value.year, value.month - 1, 1))}
      onChange={(picked) => picked && onChange({ year: picked.year(), month: picked.month() + 1 })}
    />
  )
}

/** Ô chọn ký hiệu đang dùng: gõ mã hoặc tên để tìm. */
export function SymbolSelect({
  symbols,
  value,
  onChange,
  id,
  ariaLabel,
  style,
}: {
  symbols: AttendanceSymbol[] | undefined
  value?: string | null
  onChange?: (value: string) => void
  id?: string
  ariaLabel?: string
  style?: CSSProperties
}) {
  return (
    <Select
      id={id}
      aria-label={ariaLabel}
      showSearch
      optionFilterProp="label"
      placeholder="Chọn ký hiệu"
      value={value ?? undefined}
      onChange={onChange}
      style={style}
      options={activeSymbols(symbols).map((s) => ({ value: s.code, label: `${s.code} – ${s.name}` }))}
    />
  )
}

/** Ký hiệu trong ô, rê chuột xem nội dung. */
export function CodeText({ code, name }: { code: string | null; name: string | undefined }) {
  if (!code) {
    return <Typography.Text type="secondary">—</Typography.Text>
  }
  return name ? (
    <Tooltip title={name}>
      <span>{code}</span>
    </Tooltip>
  ) : (
    <span>{code}</span>
  )
}
