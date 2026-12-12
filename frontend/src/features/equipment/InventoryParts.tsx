import { Tag } from 'antd'
import { INVENTORY_RESULT_COLORS, INVENTORY_RESULT_LABELS, type InventoryResult } from '../../api/equipmentInventory'

export function InventoryResultTag({ result }: { result: InventoryResult }) {
  return <Tag color={INVENTORY_RESULT_COLORS[result]}>{INVENTORY_RESULT_LABELS[result]}</Tag>
}
