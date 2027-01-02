import type { EmrFolder } from '../../api/emr'

/** Một vị trí trên cây bệnh án để chọn. */
export interface FolderNode {
  id: string
  /** Tên thư mục, kèm nhóm của HIS trong ngoặc: hai thư mục trùng tên vẫn phân biệt được. */
  title: string
  /** Đường từ gốc cây tới vị trí này, ví dụ "Ngoại trú › Hồ sơ khám › Phiếu khám"; TreeSelect đọc thành tiếng khi đi bằng phím mũi tên. */
  value: string
  children: FolderNode[]
  /** Thư mục cha do HIS ghi; ở gốc cây thì thư mục đó không có trong danh sách. */
  parentId?: string | null
  /** `false` ở hai nhánh Ngoại trú, Nội trú: chỉ để chia cây, không lưu phiếu vào đó được. */
  selectable?: boolean
}

export const branchName = (inpatient: boolean) => (inpatient ? 'Nội trú' : 'Ngoại trú')

/**
 * Xếp thư mục HIS trả về thành cây theo thư mục cha, giữ thứ tự của HIS. Câu lấy cây trên máy chủ có thể không trả thư mục cha: khi đó (và
 * khi HIS không cho biết thư mục cha, cha con vòng nhau, hoặc cha ở nhánh kia) thư mục đứng ở gốc nhánh của nó, không thư mục nào bị mất.
 * Chỉ có một nhánh thì không hiện nhánh đó: ô chọn không gõ tìm rồi Enter được khi gốc cây không chọn được.
 */
export function folderTree(folders: EmrFolder[]): { roots: FolderNode[]; nodes: Map<string, FolderNode> } {
  const nodes = new Map<string, FolderNode>()
  const branches = [false, true]
    .map((inpatient): FolderNode => {
      const name = branchName(inpatient)
      const children = branchRoots(folders.filter((folder) => folder.inpatient === inpatient), nodes)
      return { id: name, title: name, value: name, children, selectable: false }
    })
    .filter((branch) => branch.children.length > 0)
  branches.forEach(extendPaths)
  if (branches.length < 2) {
    return { roots: branches.flatMap((branch) => branch.children), nodes }
  }
  branches.forEach((branch) => nodes.set(branch.id, branch))
  return { roots: branches, nodes }
}

/** Các thư mục đã cho và mọi thư mục bên dưới, theo thứ tự trên cây. */
export const nodesIn = (nodes: FolderNode[]): FolderNode[] => nodes.flatMap((node) => [node, ...nodesIn(node.children)])

const isGroup = (node: FolderNode) => node.children.length > 0

/**
 * Nhóm hồ sơ để chọn trước khi chọn vị trí (quyết định 207): các thư mục có thư mục con, giữ thứ bậc trên cây. Thư mục đứng một mình ở gốc
 * nhánh tự nó là một nhóm, nên vị trí nào cũng chọn được. Cây không có thư mục con nào thì không có nhóm: chọn thẳng vị trí.
 */
export function folderGroups(roots: FolderNode[]): FolderNode[] {
  const below = (nodes: FolderNode[]): FolderNode[] => nodes.filter(isGroup).map((node) => ({ ...node, children: below(node.children) }))
  const atRoot = (nodes: FolderNode[]): FolderNode[] =>
    nodes.map((node) => ({ ...node, children: node.selectable === false ? atRoot(node.children) : below(node.children) }))
  return nodesIn(roots).some((node) => isGroup(node) && node.selectable !== false) ? atRoot(roots) : []
}

/**
 * Nhóm hồ sơ của từng loại tài liệu khi loại tài liệu là mục trên cùng của cây bệnh án (quyết định 208): thư mục nào ở gốc cây cũng có thư
 * mục cha là một loại. Loại tài liệu là danh mục riêng của HIS, không nằm trên cây, thì trả `undefined`: loại nào cũng chọn được mọi nhóm.
 */
export function groupsByType(roots: FolderNode[], typeIds: string[]): Map<string, FolderNode[]> | undefined {
  const byType = new Map<string, FolderNode[]>()
  for (const group of roots.flatMap((root) => (root.selectable === false ? root.children : [root]))) {
    if (!group.parentId || !typeIds.includes(group.parentId)) {
      return undefined
    }
    byType.set(group.parentId, [...(byType.get(group.parentId) ?? []), group])
  }
  return byType.size > 0 ? byType : undefined
}

/** Các vị trí để chọn trong một nhóm hồ sơ. */
export const foldersOf = (group: FolderNode): FolderNode[] => (isGroup(group) ? group.children : [group])

/** Mọi vị trí chọn được trên cây của một nhánh: thư mục gốc có thư mục con chỉ là nhóm nên không tính. */
export const positionsIn = (roots: FolderNode[]): FolderNode[] => nodesIn(roots.flatMap(foldersOf))

/** Nhóm hồ sơ gần nhất chứa vị trí này. */
export const groupOf = (roots: FolderNode[], id: string): FolderNode | undefined =>
  nodesIn(roots).find((node) => node.selectable !== false && foldersOf(node).some((folder) => folder.id === id))

function branchRoots(folders: EmrFolder[], nodes: Map<string, FolderNode>): FolderNode[] {
  const byId = new Map(folders.map((folder) => [folder.id, folder]))
  for (const { id, name, groupName, parentId } of byId.values()) {
    const title = groupName ? `${name} (${groupName})` : name
    nodes.set(id, { id, title, value: title, parentId, children: [] })
  }
  const roots: FolderNode[] = []
  for (const folder of byId.values()) {
    const inBranch = folder.parentId && byId.has(folder.parentId) && !leadsBackToItself(byId, folder)
    const siblings = inBranch ? nodes.get(folder.parentId!)!.children : roots
    siblings.push(nodes.get(folder.id)!)
  }
  return roots
}

function extendPaths(parent: FolderNode) {
  for (const child of parent.children) {
    child.value = `${parent.value} › ${child.value}`
    extendPaths(child)
  }
}

function leadsBackToItself(byId: Map<string, EmrFolder>, folder: EmrFolder): boolean {
  const seen = new Set<string>()
  let parentId = folder.parentId
  while (parentId && !seen.has(parentId)) {
    if (parentId === folder.id) {
      return true
    }
    seen.add(parentId)
    parentId = byId.get(parentId)?.parentId ?? null
  }
  return false
}
