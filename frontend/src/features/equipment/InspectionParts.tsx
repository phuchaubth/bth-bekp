import { Space, Tag, Typography } from 'antd'
import {
  INSPECTION_RESULT_LABELS,
  INSPECTION_STATE_COLORS,
  INSPECTION_STATE_LABELS,
  type InspectionResult,
  type InspectionState,
} from '../../api/equipmentInspections'
import { formatDate } from '../../utils/format'

/** Tình trạng lịch kiểm định: còn hạn, gần hạn, đến hạn, hết hạn, không đạt, tạm ngưng (luôn có chữ, không dùng màu một mình). */
export function InspectionStateTag({ state }: { state: InspectionState }) {
  return <Tag color={INSPECTION_STATE_COLORS[state]}>{INSPECTION_STATE_LABELS[state]}</Tag>
}

export function InspectionResultTag({ result }: { result: InspectionResult }) {
  return <Tag color={result === 'Pass' ? 'success' : 'error'}>{INSPECTION_RESULT_LABELS[result]}</Tag>
}

/** Hạn kiểm định và số ngày còn lại ("còn 20 ngày", "quá hạn 3 ngày"); lịch tạm ngưng chỉ hiện ngày. */
export function InspectionDue({ dueDate, daysLeft, state }: { dueDate: string; daysLeft: number; state: InspectionState }) {
  const hint =
    state === 'Paused' ? null
    : state === 'Failed' ? 'kiểm định lại sau khi sửa'
    : daysLeft < 0 ? `quá hạn ${-daysLeft} ngày`
    : daysLeft === 0 ? 'đến hạn hôm nay'
    : `còn ${daysLeft} ngày`
  return (
    <Space size={4} wrap>
      <span style={{ whiteSpace: 'nowrap' }}>{formatDate(dueDate)}</span>
      {hint ? (
        <Typography.Text type={daysLeft < 0 || state === 'Failed' ? 'danger' : 'secondary'} style={{ fontSize: 12 }}>
          {hint}
        </Typography.Text>
      ) : null}
    </Space>
  )
}

/** Chu kỳ dạng chữ: 12 tháng là "12 tháng (1 năm)", 24 là "24 tháng (2 năm)". */
export function IntervalText({ months }: { months: number }) {
  return <>{months % 12 === 0 ? `${months} tháng (${months / 12} năm)` : `${months} tháng`}</>
}
