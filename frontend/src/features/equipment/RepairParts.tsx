import { Space, Tag, Typography } from 'antd'
import { Link } from 'react-router'
import {
  REPAIR_PRIORITY_COLORS,
  REPAIR_PRIORITY_LABELS,
  REPAIR_STATUS_COLORS,
  REPAIR_STATUS_LABELS,
  type RepairPriority,
  type RepairStatus,
} from '../../api/equipment'
import { formatDateTime } from '../../utils/format'

export function RepairStatusTag({ status }: { status: RepairStatus }) {
  return <Tag color={REPAIR_STATUS_COLORS[status]}>{REPAIR_STATUS_LABELS[status]}</Tag>
}

export function RepairPriorityTag({ priority }: { priority: RepairPriority }) {
  return <Tag color={REPAIR_PRIORITY_COLORS[priority]}>{REPAIR_PRIORITY_LABELS[priority]}</Tag>
}

/** Hạn xử lý: quá hạn thì nhãn đỏ; đang dừng đồng hồ (chờ linh kiện, gửi hãng) thì nhãn xám, hạn dời khi làm tiếp. */
export function DueText({ due, overdue, paused, closed }: { due: string; overdue: boolean; paused: boolean; closed: boolean }) {
  return (
    <Space size={4} wrap>
      <Typography.Text type={closed ? 'secondary' : undefined}>{formatDateTime(due)}</Typography.Text>
      {!closed && paused ? <Tag>Đang dừng đồng hồ</Tag> : null}
      {!closed && overdue ? <Tag color="error">Quá hạn</Tag> : null}
    </Space>
  )
}

/**
 * Xếp hạng số phiếu, số thiết bị theo nhóm (khoa, nguyên nhân, kỹ thuật viên, loại): thanh ngang dài theo số, số ghi bên phải. Dòng có
 * `to` thì tên là liên kết mở danh sách tương ứng (dashboard trang thiết bị, quyết định 75).
 */
export function RankList({
  title,
  items,
  empty,
}: {
  title: string
  items: { key: string; label: string; count: number; to?: string }[]
  empty: string
}) {
  const max = Math.max(1, ...items.map((i) => i.count))
  return (
    <div>
      <Typography.Text strong>{title}</Typography.Text>
      {items.length === 0 ? (
        <Typography.Paragraph type="secondary" style={{ marginTop: 8 }}>
          {empty}
        </Typography.Paragraph>
      ) : (
        <ul aria-label={title} style={{ listStyle: 'none', padding: 0, margin: '8px 0 0' }}>
          {items.map((item) => (
            <li key={item.key} style={{ marginBottom: 8 }}>
              <div style={{ display: 'flex', justifyContent: 'space-between', gap: 8, fontSize: 13 }}>
                <span>{item.to ? <Link to={item.to}>{item.label}</Link> : item.label}</span>
                <span style={{ fontVariantNumeric: 'tabular-nums' }}>{item.count}</span>
              </div>
              <div aria-hidden="true" style={{ height: 6, borderRadius: 3, background: 'var(--ant-color-fill-secondary, #f0f0f0)' }}>
                <div
                  style={{
                    width: `${(item.count / max) * 100}%`,
                    height: 6,
                    borderRadius: 3,
                    background: 'var(--ant-color-primary, #1677ff)',
                  }}
                />
              </div>
            </li>
          ))}
        </ul>
      )}
    </div>
  )
}
