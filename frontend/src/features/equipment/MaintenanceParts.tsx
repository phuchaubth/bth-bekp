import { Space, Tag } from 'antd'
import { MAINTENANCE_STATUS_COLORS, MAINTENANCE_STATUS_LABELS, type MaintenanceStatus } from '../../api/equipmentMaintenance'
import { formatDate } from '../../utils/format'

export function MaintenanceStatusTag({ status }: { status: MaintenanceStatus }) {
  return <Tag color={MAINTENANCE_STATUS_COLORS[status]}>{MAINTENANCE_STATUS_LABELS[status]}</Tag>
}

/** Hạn của phiếu; chưa làm mà qua hạn thì kèm nhãn Quá hạn. */
export function MaintenanceDue({ due, overdue }: { due: string; overdue: boolean }) {
  return (
    <Space size={4} wrap>
      <span>{formatDate(due)}</span>
      {overdue ? <Tag color="error">Quá hạn</Tag> : null}
    </Space>
  )
}
