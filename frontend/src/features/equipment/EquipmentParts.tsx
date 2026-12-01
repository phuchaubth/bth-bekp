import { Space, Tag, Typography } from 'antd'
import dayjs from 'dayjs'
import { ASSET_STATUS_COLORS, ASSET_STATUS_LABELS, type AssetStatus } from '../../api/equipment'
import { formatDate } from '../../utils/format'

/** Tài sản không thuộc khoa nào nằm trong kho Phòng CNTT. */
export const WAREHOUSE_LABEL = 'Kho Phòng CNTT'

export function AssetStatusTag({ status }: { status: AssetStatus }) {
  return <Tag color={ASSET_STATUS_COLORS[status]}>{ASSET_STATUS_LABELS[status]}</Tag>
}

/** Hạn bảo hành: sắp hết (theo tham số số ngày báo trước) hoặc đã hết thì có nhãn. */
export function WarrantyText({ until, expiringSoon }: { until: string | null; expiringSoon: boolean }) {
  if (!until) {
    return <Typography.Text type="secondary">—</Typography.Text>
  }
  const expired = dayjs(until).isBefore(dayjs(), 'day')
  return (
    <Space size={4} wrap>
      <span>{formatDate(until)}</span>
      {expired ? <Tag>Hết bảo hành</Tag> : expiringSoon ? <Tag color="warning">Sắp hết bảo hành</Tag> : null}
    </Space>
  )
}
