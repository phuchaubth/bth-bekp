import { Tag } from 'antd'
import { TRANSFER_STATUS_COLORS, TRANSFER_STATUS_LABELS, type TransferStatus } from '../../api/equipmentTransfers'

export function TransferStatusTag({ status }: { status: TransferStatus }) {
  return <Tag color={TRANSFER_STATUS_COLORS[status]}>{TRANSFER_STATUS_LABELS[status]}</Tag>
}
