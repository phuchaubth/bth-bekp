import { EQUIPMENT_GROUP_LABELS, EQUIPMENT_GROUPS, type EquipmentGroup } from '../../api/equipment'

/** Lựa chọn nhóm thiết bị (CNTT, y tế; quyết định 74) cho ô lọc. */
export const GROUP_OPTIONS = EQUIPMENT_GROUPS.map((g) => ({ value: g, label: EQUIPMENT_GROUP_LABELS[g] }))

/** Đọc nhóm từ tham số trên địa chỉ (?nhom=It|Medical); sai thì bỏ qua. */
export function parseGroup(value: string | null): EquipmentGroup | undefined {
  return value === 'It' || value === 'Medical' ? value : undefined
}
