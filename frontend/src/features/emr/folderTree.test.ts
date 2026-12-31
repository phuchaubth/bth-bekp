import { describe, expect, it } from 'vitest'
import type { EmrFolder } from '../../api/emr'
import { folderTree, type FolderNode } from './folderTree'

// Dữ liệu giả lập cho test (không phải dữ liệu thật).
const folder = (id: string, parentId: string | null = null, groupName: string | null = null, inpatient = false): EmrFolder => ({
  id,
  name: `Thư mục ${id}`,
  groupName,
  parentId,
  inpatient,
})

/** Rút gọn cây để so sánh: { mã: các nhánh con }. */
const shape = (nodes: FolderNode[]): unknown => nodes.map((node) => (node.children.length > 0 ? [node.id, shape(node.children)] : node.id))

describe('Cây bệnh án (quyết định 201, 205)', () => {
  it('xếp theo thư mục cha, giữ thứ tự HIS trả về dù thư mục con đứng trước thư mục cha; đường tới thư mục có cả nhóm', () => {
    const { roots, nodes } = folderTree([folder('3', '1'), folder('1', null, 'NT'), folder('5', '4', 'PK'), folder('4', '1'), folder('2')])

    expect(shape(roots)).toEqual([['1', ['3', ['4', ['5']]]], '2'])
    expect(nodes.get('5')).toMatchObject({ title: 'Thư mục 5 (PK)', value: 'Ngoại trú › Thư mục 1 (NT) › Thư mục 4 › Thư mục 5 (PK)' })
    expect(nodes.get('2')).toMatchObject({ title: 'Thư mục 2', value: 'Ngoại trú › Thư mục 2' })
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
    expect(nodes.get('6')?.value).toBe('Ngoại trú › Thư mục 4 › Thư mục 6')
  })

  it('HIS trả trùng một thư mục thì chỉ hiện một lần', () => {
    expect(shape(folderTree([folder('1'), folder('2', '1'), folder('2', '1')]).roots)).toEqual([['1', ['2']]])
  })

  it('có cả hai nhánh thì chia thành hai nhánh không chọn được; chỉ một nhánh thì hiện thẳng vị trí, đường vẫn ghi tên nhánh', () => {
    const inpatient = [folder('7', null, null, true), folder('8', '7', null, true)]
    const both = folderTree([...inpatient, folder('1'), folder('2', '1')])
    const only = folderTree(inpatient)

    expect(shape(both.roots)).toEqual([
      ['Ngoại trú', [['1', ['2']]]],
      ['Nội trú', [['7', ['8']]]],
    ])
    expect(both.roots.map((node) => node.selectable)).toEqual([false, false])
    // Nhánh nằm trong danh sách đang mở: xóa chữ tìm thì cây không thu lại.
    expect([...both.nodes.keys()].sort()).toEqual(['1', '2', '7', '8', 'Ngoại trú', 'Nội trú'].sort())
    expect(shape(only.roots)).toEqual([['7', ['8']]])
    expect([both, only].map(({ nodes }) => nodes.get('8')?.value)).toEqual(Array(2).fill('Nội trú › Thư mục 7 › Thư mục 8'))
  })

  it('thư mục cha ở nhánh kia thì thư mục con đứng ở gốc nhánh của nó, không bị kéo sang', () => {
    const { roots } = folderTree([folder('1'), folder('2', '1', null, true), folder('3', '1')])

    expect(shape(roots)).toEqual([
      ['Ngoại trú', [['1', ['3']]]],
      ['Nội trú', ['2']],
    ])
  })
})
