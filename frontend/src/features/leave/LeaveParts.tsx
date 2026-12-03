import { Col, Row, Tag, Typography } from 'antd'
import { LEAVE_STATUS_COLORS, LEAVE_STATUS_LABELS, formatDays, type LeaveBalance, type LeaveStatus } from '../../api/leave'
import { StatTile } from '../../components/DashboardCards'

export function LeaveStatusTag({ status }: { status: LeaveStatus }) {
  return <Tag color={LEAVE_STATUS_COLORS[status]}>{LEAVE_STATUS_LABELS[status]}</Tag>
}

/** Bốn ô số phép của một người trong năm: số phép, đã nghỉ, đang chờ duyệt, còn lại. */
export function LeaveBalanceTiles({ balance }: { balance: LeaveBalance }) {
  return (
    <Row gutter={[12, 12]} style={{ marginBottom: 16 }}>
      <Col xs={12} md={6}>
        <StatTile label={`Số phép năm ${balance.year}`} value={formatDays(balance.entitlement)}>
          {balance.overridden
            ? `Phòng TCCB đã chốt${balance.entitlementNote ? `: ${balance.entitlementNote}` : ''}`
            : 'Tạm tính theo hồ sơ (thâm niên, tháng làm việc)'}
        </StatTile>
      </Col>
      <Col xs={12} md={6}>
        <StatTile label="Đã nghỉ" value={formatDays(balance.usedDays)}>
          Các đơn đã duyệt
        </StatTile>
      </Col>
      <Col xs={12} md={6}>
        <StatTile label="Đang chờ duyệt" value={formatDays(balance.pendingDays)}>
          Chưa trừ vào số còn lại
        </StatTile>
      </Col>
      <Col xs={12} md={6}>
        <StatTile
          label="Còn lại"
          value={<Typography.Text type={balance.remainingDays < 0 ? 'danger' : undefined}>{formatDays(balance.remainingDays)}</Typography.Text>}
        >
          Số phép năm trừ số đã nghỉ
        </StatTile>
      </Col>
    </Row>
  )
}
