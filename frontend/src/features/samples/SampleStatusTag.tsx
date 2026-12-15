import { Tag } from 'antd'
import type { SampleRegistrationStatus } from '../../api/sampleRegistrations'
import { sampleStatusLabels } from './sampleStatus'

const statusColors: Record<SampleRegistrationStatus, string> = {
  Pending: 'processing',
  Expired: 'warning',
  Received: 'success',
  Cancelled: 'error',
}

/** Trạng thái của phiếu: chữ kèm màu (không dùng màu riêng). */
export function SampleStatusTag({ status }: { status: SampleRegistrationStatus }) {
  return (
    <Tag color={statusColors[status]} style={{ marginInlineEnd: 0 }}>
      {sampleStatusLabels[status]}
    </Tag>
  )
}
