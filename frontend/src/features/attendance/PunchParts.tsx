import { Space, Tag, Tooltip, Typography } from 'antd'
import {
  ATTENDANCE_DEVICE_STATUS_COLORS,
  ATTENDANCE_DEVICE_STATUS_LABELS,
  ATTENDANCE_EXPLANATION_STATUS_COLORS,
  ATTENDANCE_EXPLANATION_STATUS_LABELS,
  ATTENDANCE_PUNCH_DAY_COLORS,
  ATTENDANCE_PUNCH_DAY_LABELS,
  ATTENDANCE_PUNCH_METHOD_LABELS,
  formatPunchTime,
  type AttendanceDeviceStatus,
  type AttendanceExplanation,
  type AttendancePunchDay,
  type AttendancePunchItem,
} from '../../api/attendance'

/** Tình trạng điểm danh của ngày; hôm nay chưa điểm danh thì ghi "Chưa điểm danh". */
export function PunchDayTag({ day }: { day: AttendancePunchDay }) {
  const label = day.status === 'InProgress' && !day.in ? 'Chưa điểm danh' : ATTENDANCE_PUNCH_DAY_LABELS[day.status]
  return <Tag color={ATTENDANCE_PUNCH_DAY_COLORS[day.status]}>{label}</Tag>
}

export function DeviceStatusTag({ status }: { status: AttendanceDeviceStatus }) {
  return <Tag color={ATTENDANCE_DEVICE_STATUS_COLORS[status]}>{ATTENDANCE_DEVICE_STATUS_LABELS[status]}</Tag>
}

export function ExplanationStatusTag({ explanation }: { explanation: AttendanceExplanation }) {
  const tag = <Tag color={ATTENDANCE_EXPLANATION_STATUS_COLORS[explanation.status]}>{ATTENDANCE_EXPLANATION_STATUS_LABELS[explanation.status]}</Tag>
  return explanation.decisionNote ? <Tooltip title={`${explanation.decidedByName ?? ''}: ${explanation.decisionNote}`}>{tag}</Tooltip> : tag
}

/** Giờ vào, ra của ngày ("07:28 – 17:02"). */
export function PunchTimes({ day }: { day: AttendancePunchDay }) {
  if (!day.in && !day.out) {
    return <Typography.Text type="secondary">—</Typography.Text>
  }
  return (
    <span>
      {formatPunchTime(day.in)} – {formatPunchTime(day.out)}
    </span>
  )
}

/** Đi trễ, về sớm: chữ đỏ khi quá số phút cho phép (phải giải trình), kèm trạng thái giải trình. */
export function LateEarly({ day }: { day: AttendancePunchDay }) {
  const items: { key: string; text: string; beyond: boolean; explanation: AttendanceExplanation | null }[] = []
  if (day.lateMinutes > 0) {
    items.push({ key: 'late', text: `Trễ ${day.lateMinutes} phút`, beyond: day.lateBeyondGrace, explanation: day.lateExplanation })
  }
  if (day.earlyMinutes > 0) {
    items.push({ key: 'early', text: `Sớm ${day.earlyMinutes} phút`, beyond: day.earlyBeyondGrace, explanation: day.earlyExplanation })
  }
  if (items.length === 0) {
    return null
  }
  return (
    <Space size={4} wrap>
      {items.map((item) => (
        <Space key={item.key} size={2}>
          <Typography.Text type={item.beyond ? 'danger' : 'secondary'}>{item.text}</Typography.Text>
          {item.explanation ? <ExplanationStatusTag explanation={item.explanation} /> : null}
        </Space>
      ))}
    </Space>
  )
}

/** Một lượt điểm danh: giờ, cách điểm danh, nơi quét mã. */
export function PunchItemText({ punch }: { punch: AttendancePunchItem }) {
  return (
    <span>
      <strong>{formatPunchTime(punch.time)}</strong>{' '}
      <Typography.Text type="secondary">
        {ATTENDANCE_PUNCH_METHOD_LABELS[punch.method]}
        {punch.departmentName ? ` tại ${punch.departmentName}` : ''}
      </Typography.Text>
    </span>
  )
}
