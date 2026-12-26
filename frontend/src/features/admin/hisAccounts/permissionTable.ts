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

/** Một dòng của cây: thư mục (có `folder`) hoặc dòng dữ liệu. `children` chỉ có khi có dòng con. */
export interface TreeRow<T> {
  key: string
  folder?: string
  /** Số dòng dữ liệu trong thư mục. */
  count?: number
  item?: T
  children?: TreeRow<T>[]
}

/** Gom theo `nameOf`, giữ thứ tự gặp; dòng không có tên nhóm nằm ở thư mục cuối. */
export function foldersOf<T>(items: readonly T[], nameOf: (item: T) => string | null, emptyName: string): { name: string; items: T[] }[] {
  const named = new Map<string, T[]>()
  const unnamed: T[] = []
  for (const item of items) {
    const name = nameOf(item)?.trim()
    if (!name) unnamed.push(item)
    else if (named.has(name)) named.get(name)!.push(item)
    else named.set(name, [item])
  }
  const folders = [...named].map(([name, rows]) => ({ name, items: rows }))
  return unnamed.length > 0 ? [...folders, { name: emptyName, items: unnamed }] : folders
}

type Cells = (string | null)[]

/** Khoảng trắng, nét kẻ đầu ô là cấp cha, con của danh mục trên HIS. */
const INDENT = /^[\s└├│─]+/
const indentOf = (cell: string | null) => cell?.match(INDENT)?.[0].length ?? 0
export const withoutIndent = (cell: string | null) => cell?.replace(INDENT, '') ?? null

export interface PermissionTree {
  /** Cột có thụt đầu dòng đứng đầu; không có cột gom nhóm. */
  columns: number[]
  rows: TreeRow<Cells>[]
}

/**
 * Cây quyền: thư mục theo cột đầu tiên đang hiện (phân hệ), trong đó dòng thụt vào nằm dưới dòng đứng trên nó. Khi tìm thì giữ cả
 * dòng cha của dòng khớp. Cột đầu hầu như không lặp lại (không phải cột phân nhóm) thì trả về `null`: hiện dạng danh sách.
 */
export function permissionTree(table: HisPermissionTable, columns: number[], matches: readonly Cells[]): PermissionTree | null {
  const [group, ...rest] = columns
  const names = new Set(table.rows.map((row) => row[group]?.trim() ?? ''))
  if (rest.length === 0 || names.size * 2 > table.rows.length || (names.size === 1 && names.has(''))) return null

  const nameColumn = rest.find((i) => table.rows.some((row) => indentOf(row[i]) > 0))
  const wanted = new Set(matches)
  const rows = foldersOf(table.rows, (row) => row[group], '(Không ghi phân hệ)').flatMap((folder, f): TreeRow<Cells>[] => {
    const count = folder.items.filter((row) => wanted.has(row)).length
    if (count === 0) return []
    const top: TreeRow<Cells>[] = []
    const parents: { indent: number; node: TreeRow<Cells> }[] = []
    folder.items.forEach((item, i) => {
      const indent = nameColumn === undefined ? 0 : indentOf(item[nameColumn])
      while (parents.length > 0 && parents[parents.length - 1].indent >= indent) parents.pop()
      const node: TreeRow<Cells> = { key: `${f}-${i}`, item }
      const parent = parents[parents.length - 1]?.node
      if (parent) (parent.children ??= []).push(node)
      else top.push(node)
      parents.push({ indent, node })
    })
    return [{ key: String(f), folder: folder.name, count, children: top.filter((node) => keepMatches(node, wanted)) }]
  })
  return { columns: nameColumn === undefined ? rest : [nameColumn, ...rest.filter((i) => i !== nameColumn)], rows }
}

/** Bỏ các nhánh không có dòng nào khớp. */
function keepMatches(node: TreeRow<Cells>, wanted: ReadonlySet<Cells>): boolean {
  const children = node.children?.filter((child) => keepMatches(child, wanted))
  node.children = children?.length ? children : undefined
  return node.children !== undefined || wanted.has(node.item!)
}
