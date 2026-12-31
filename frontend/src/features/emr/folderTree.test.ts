import { describe, expect, it } from 'vitest'
import type { EmrFolder } from '../../api/emr'
import { folderTree, type FolderNode } from './folderTree'

// Dữ liệu giả lập cho test (không phải dữ liệu thật).
const folder = (id: string, parentId: string | null = null, groupName: string | null = null): EmrFolder => ({
  id,
  name: `Thư mục ${id}`,
  groupName,
  parentId,
})

/** Rút gọn cây để so sánh: { mã: các nhánh con }. */
const shape = (nodes: FolderNode[]): unknown => nodes.map((node) => (node.children.length > 0 ? [node.id, shape(node.children)] : node.id))

describe('Cây bệnh án (quyết định 201)', () => {
  it('xếp theo thư mục cha, giữ thứ tự HIS trả về dù thư mục con đứng trước thư mục cha; đường tới thư mục có cả nhóm', () => {
    const { roots, nodes } = folderTree([folder('3', '1'), folder('1', null, 'NT'), folder('5', '4', 'PK'), folder('4', '1'), folder('2')])

    expect(shape(roots)).toEqual([['1', ['3', ['4', ['5']]]], '2'])
    expect(nodes.get('5')).toMatchObject({ title: 'Thư mục 5 (PK)', value: 'Thư mục 1 (NT) › Thư mục 4 › Thư mục 5 (PK)' })
    expect(nodes.get('2')).toMatchObject({ title: 'Thư mục 2', value: 'Thư mục 2' })
  })

  it('không mất thư mục nào khi HIS không cho biết cha, cha không có trong danh mục, cha là chính nó hoặc cha con vòng nhau', () => {
    const { roots, nodes } = folderTree([
      folder('1'),
      folder('2', '99'),
      folder('3', '3'),
      folder('4', '5'),
      folder('5', '4'),
      folder('6', '4'),
    ])

    expect(shape(roots)).toEqual(['1', '2', '3', ['4', ['6']], '5'])
    expect(nodes.size).toBe(6)
    expect(nodes.get('6')?.value).toBe('Thư mục 4 › Thư mục 6')
  })

  it('HIS trả trùng một thư mục thì chỉ hiện một lần', () => {
    expect(shape(folderTree([folder('1'), folder('2', '1'), folder('2', '1')]).roots)).toEqual([['1', ['2']]])
  })
})
