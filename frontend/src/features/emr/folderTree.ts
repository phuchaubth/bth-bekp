import type { EmrFolder } from '../../api/emr'

/** Một vị trí trên cây bệnh án để chọn. */
export interface FolderNode {
  id: string
  /** Tên thư mục, kèm nhóm của HIS trong ngoặc: hai thư mục trùng tên vẫn phân biệt được. */
  title: string
  /** Đường từ gốc cây tới vị trí này, ví dụ "Hồ sơ ngoại trú › Phiếu khám"; TreeSelect đọc thành tiếng khi đi bằng phím mũi tên. */
  value: string
  children: FolderNode[]
}

/**
 * Xếp thư mục HIS trả về thành cây theo thư mục cha, giữ thứ tự của HIS. HIS chỉ trả các thư mục đính kèm được nên thư mục cha có thể không
 * có trong danh mục: khi đó (và khi HIS không cho biết thư mục cha, hoặc cha con vòng nhau) thư mục đứng ở gốc, không thư mục nào bị mất.
 */
export function folderTree(folders: EmrFolder[]): { roots: FolderNode[]; nodes: Map<string, FolderNode> } {
  const byId = new Map(folders.map((folder) => [folder.id, folder]))
  const nodes = new Map<string, FolderNode>()
  for (const { id, name, groupName } of byId.values()) {
    const title = groupName ? `${name} (${groupName})` : name
    nodes.set(id, { id, title, value: title, children: [] })
  }
  const roots: FolderNode[] = []
  for (const folder of byId.values()) {
    const parent = folder.parentId && !leadsBackToItself(byId, folder) ? nodes.get(folder.parentId) : undefined
    const siblings = parent?.children ?? roots
    siblings.push(nodes.get(folder.id)!)
  }
  roots.forEach(extendPaths)
  return { roots, nodes }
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
