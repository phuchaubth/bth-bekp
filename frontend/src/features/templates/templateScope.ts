import type { Department } from '../../api/admin'

/** Phạm vi của mẫu: tên khoa, hoặc "Toàn viện". Chưa tải được danh mục khoa thì ghi "Một khoa". */
export function templateScopeLabel(departmentId: string | null, departments: readonly Department[] | undefined): string {
  return departmentId ? (departments?.find((d) => d.id === departmentId)?.name ?? 'Một khoa') : 'Toàn viện'
}

/** Giá trị "Toàn viện" của ô chọn; gửi lên máy chủ là `null`. */
export const WHOLE_HOSPITAL = ''

/** Các lựa chọn phạm vi: toàn viện, khoa đang dùng, và khoa đã ngưng nếu mẫu đang gán cho khoa đó. */
export function templateScopeOptions(current: string | null, departments: readonly Department[] | undefined) {
  const shown = (departments ?? []).filter((d) => d.isActive || d.id === current)
  return [
    { value: WHOLE_HOSPITAL, label: 'Toàn viện' },
    ...shown.map((d) => ({ value: d.id, label: d.isActive ? d.name : `${d.name} (ngưng)` })),
    ...(current && !shown.some((d) => d.id === current) ? [{ value: current, label: templateScopeLabel(current, departments) }] : []),
  ]
}
