import { Tag } from 'antd'
import { DISPOSAL_STATUS_COLORS, DISPOSAL_STATUS_LABELS, type DisposalStatus } from '../../api/equipmentDisposals'

export function DisposalStatusTag({ status }: { status: DisposalStatus }) {
  return <Tag color={DISPOSAL_STATUS_COLORS[status]}>{DISPOSAL_STATUS_LABELS[status]}</Tag>
}
