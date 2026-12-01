import { Space, Tag, Typography } from 'antd'
import dayjs from 'dayjs'
import { Fragment } from 'react'
import { ASSET_STATUS_COLORS, ASSET_STATUS_LABELS, EQUIPMENT_GROUP_LABELS, type AssetStatus, type EquipmentGroup } from '../../api/equipment'
import { formatDate } from '../../utils/format'

/**
 * Tài sản không thuộc khoa nào nằm trong kho của phòng quản lý thiết bị (Phòng CNTT với thiết bị CNTT, Phòng Vật tư – Thiết bị y tế
 * với thiết bị y tế, Phòng Hành chính quản trị với tài sản HCQT; quyết định 74, 76, trước đây gọi là "Kho Phòng CNTT").
 */
export const WAREHOUSE_LABEL = 'Kho thiết bị'

/** Màu nhãn nhóm: CNTT xanh dương, y tế xanh lá, HCQT tím (màu nhãn có sẵn của Ant Design, chữ đủ tương phản). */
const GROUP_TAG_COLORS: Record<EquipmentGroup, string> = { It: 'blue', Medical: 'green', Facility: 'purple' }

/** Nhãn nhóm thiết bị trên danh sách, hồ sơ. */
export function EquipmentGroupTag({ group }: { group: EquipmentGroup }) {
  return <Tag color={GROUP_TAG_COLORS[group]}>{EQUIPMENT_GROUP_LABELS[group]}</Tag>
}

export function AssetStatusTag({ status }: { status: AssetStatus }) {
  return <Tag color={ASSET_STATUS_COLORS[status]}>{ASSET_STATUS_LABELS[status]}</Tag>
}

/**
 * Chữ chỉ xuống dòng ở dấu cách (quyết định 77): trình duyệt còn ngắt dòng sau dấu "-", "/", nên khi cột hẹp, mã tài sản, số serial
 * nằm trong chữ ("PC-NOI-2026-00001, PC-NOI-2026-00002 và 3 tài sản khác") bị tách đôi.
 */
export function BreakAtSpaces({ text }: { text: string }) {
  return (
    <>
      {text.split(' ').map((word, index) => (
        // Các từ lấy từ cùng một chữ, thứ tự không đổi: dùng vị trí làm khóa.
        <Fragment key={index}>
          {index > 0 ? ' ' : null}
          {/[-/]/.test(word) ? <span style={{ whiteSpace: 'nowrap' }}>{word}</span> : word}
        </Fragment>
      ))}
    </>
  )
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
