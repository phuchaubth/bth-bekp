import type { EmrFolder } from '../../api/emr'

/** Một vị trí trên cây bệnh án để chọn. */
export interface FolderNode {
  id: string
  /** Tên thư mục, kèm nhóm của HIS trong ngoặc: hai thư mục trùng tên vẫn phân biệt được. */
  title: string
  /** Đường từ gốc cây tới vị trí này, ví dụ "Ngoại trú › Hồ sơ khám › Phiếu khám"; TreeSelect đọc thành tiếng khi đi bằng phím mũi tên. */
  value: string
  children: FolderNode[]
  /** `false` ở hai nhánh Ngoại trú, Nội trú: chỉ để chia cây, không lưu phiếu vào đó được. */
  selectable?: boolean
}

export const branchName = (inpatient: boolean) => (inpatient ? 'Nội trú' : 'Ngoại trú')

/**
 * Xếp thư mục HIS trả về thành cây theo thư mục cha, giữ thứ tự của HIS. HIS chỉ trả các thư mục đính kèm được nên thư mục cha có thể không
 * có trong danh mục: khi đó (và khi HIS không cho biết thư mục cha, cha con vòng nhau, hoặc cha ở nhánh kia) thư mục đứng ở gốc nhánh của
 * nó, không thư mục nào bị mất. Chỉ có một nhánh thì không hiện nhánh đó: ô chọn không gõ tìm rồi Enter được khi gốc cây không chọn được.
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

function branchRoots(folders: EmrFolder[], nodes: Map<string, FolderNode>): FolderNode[] {
  const byId = new Map(folders.map((folder) => [folder.id, folder]))
  for (const { id, name, groupName } of byId.values()) {
    const title = groupName ? `${name} (${groupName})` : name
    nodes.set(id, { id, title, value: title, children: [] })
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
