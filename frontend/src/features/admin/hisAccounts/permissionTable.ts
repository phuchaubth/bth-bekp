import type { HisPermissionTable } from '../../../api/hisAccounts'
import { normalizeForSearch } from '../../../utils/text'

export interface PermissionView {
  title: string
  /** Vị trí các cột cần hiện: cột đầu làm tên bảng thì không lặp lại ở từng dòng. */
  columns: number[]
}

/** HIS đặt tên bảng ở cột đầu, giống nhau ở mọi dòng: lấy làm tên thẻ. Không phải vậy thì gọi là "Bảng n". */
export function viewOf(table: HisPermissionTable, index: number): PermissionView {
  const all = table.columns.map((_, i) => i)
  const first = table.rows[0]?.[0]?.trim()
  const titled = all.length > 1 && !!first && table.rows.every((row) => row[0]?.trim() === first)
  return titled ? { title: first, columns: all.slice(1) } : { title: `Bảng ${index + 1}`, columns: all }
}

/** Dòng có ô chứa chữ cần tìm, không phân biệt dấu, hoa thường. */
export function matchingRows(table: HisPermissionTable, search: string): (string | null)[][] {
  const wanted = normalizeForSearch(search)
  return wanted ? table.rows.filter((row) => row.some((cell) => cell && normalizeForSearch(cell).includes(wanted))) : table.rows
}
