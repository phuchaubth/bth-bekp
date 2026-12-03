import type { InventoryAudit, InventoryLine, InventoryResult } from '../../api/equipmentInventory'

const RESULTS: InventoryResult[] = ['Pending', 'Matched', 'Missing', 'Extra', 'WrongLocation', 'WrongCondition']

/**
 * Đợt kiểm kê sau một lần quét: thay (hoặc thêm) dòng vừa ghi và tính lại số theo kết quả, tiến độ theo khoa, số cần in lại tem
 * ngay trên trình duyệt, không tải lại cả đợt (đợt toàn viện có thể vài nghìn tài sản).
 */
export function withLine(audit: InventoryAudit, line: InventoryLine): InventoryAudit {
  const exists = audit.lines.some((l) => l.id === line.id)
  const lines = exists ? audit.lines.map((l) => (l.id === line.id ? line : l)) : [...audit.lines, line]
  const results = Object.fromEntries(RESULTS.map((r) => [r, lines.filter((l) => l.result === r).length])) as Record<InventoryResult, number>
  const progress = audit.progress.map((p) => {
    const inGroup = lines.filter((l) => l.listed && (l.bookDepartmentId ?? 'kho') === p.key)
    return { ...p, listed: inGroup.length, found: inGroup.filter((l) => l.found).length }
  })
  return { ...audit, lines, results, progress, needsRelabel: lines.filter((l) => l.needsRelabel).length }
}
