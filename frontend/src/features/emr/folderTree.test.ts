import { describe, expect, it } from 'vitest'
import type { EmrFolder } from '../../api/emr'
import { folderGroups, foldersOf, folderTree, groupOf, groupsByType, positionsIn, type FolderNode } from './folderTree'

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

describe('Nhóm hồ sơ (quyết định 207)', () => {
  // 1 ▸ (2 ▸ 3, 4) và 5; 6 đứng một mình ở gốc.
  const outpatient = [folder('1'), folder('2', '1'), folder('3', '2'), folder('4', '2'), folder('5', '1'), folder('6')]
  const groupIn = (folders: EmrFolder[], id: string) => groupOf(folderTree(folders).roots, id)?.id

  it('là thư mục có thư mục con, giữ thứ bậc trên cây; thư mục đứng một mình ở gốc tự nó là một nhóm', () => {
    const { roots, nodes } = folderTree(outpatient)

    expect(shape(folderGroups(roots))).toEqual([['1', ['2']], '6'])
    expect(['1', '2', '6'].map((id) => shape(foldersOf(nodes.get(id)!)))).toEqual([[['2', ['3', '4']], '5'], ['3', '4'], ['6']])
    expect(['2', '3', '5', '6'].map((id) => groupIn(outpatient, id))).toEqual(['1', '2', '1', '6'])
    // Gốc có thư mục con chỉ dùng làm nhóm; thư mục HIS không còn thì không thuộc nhóm nào.
    expect(['1', '9'].map((id) => groupIn(outpatient, id))).toEqual([undefined, undefined])
    expect(positionsIn(roots).map((node) => node.id)).toEqual(['2', '3', '4', '5', '6'])
  })

  it('có cả hai nhánh thì nhóm nằm dưới tên nhánh, tên nhánh không phải là nhóm', () => {
    const folders = [...outpatient, folder('7', null, null, true), folder('8', '7', null, true), folder('9', null, null, true)]
    const groups = folderGroups(folderTree(folders).roots)

    expect(shape(groups)).toEqual([
      ['Ngoại trú', [['1', ['2']], '6']],
      ['Nội trú', ['7', '9']],
    ])
    expect(groups.map((group) => group.selectable)).toEqual([false, false])
    expect(['3', '8', '9'].map((id) => groupIn(folders, id))).toEqual(['2', '7', '9'])
  })

  it('cây không có thư mục con nào thì không có nhóm', () => {
    expect(folderGroups(folderTree([folder('1'), folder('2', '99')]).roots)).toEqual([])
    expect(folderGroups(folderTree([folder('1'), folder('2', null, null, true)]).roots)).toEqual([])
  })
})

describe('Nhóm hồ sơ theo loại tài liệu (quyết định 208)', () => {
  // Loại L1 ▸ (1 ▸ (2 ▸ 3)) và 4; loại L2 ▸ 7 ▸ 8, ở nhánh nội trú.
  const outpatient = [folder('1', 'L1'), folder('2', '1'), folder('3', '2'), folder('4', 'L1')]
  const inpatient = [folder('7', 'L2', null, true), folder('8', '7', null, true)]
  const groups = (folders: EmrFolder[], types = ['L1', 'L2']) => {
    const byType = groupsByType(folderTree(folders).roots, types)
    return byType && [...byType].map(([type, list]) => [type, list.map((group) => group.id)])
  }

  it('loại tài liệu là mục trên cùng của cây: nhóm của mỗi loại là các thư mục ngay dưới loại đó', () => {
    expect(groups([...outpatient, ...inpatient])).toEqual([
      ['L1', ['1', '4']],
      ['L2', ['7']],
    ])
    expect(groups(outpatient)).toEqual([['L1', ['1', '4']]])
  })

  it('còn thư mục ở gốc cây không thuộc loại nào thì loại tài liệu là danh mục riêng, không lọc nhóm', () => {
    expect(groups([...outpatient, folder('5')])).toBeUndefined()
    expect(groups([...outpatient, ...inpatient], ['L1'])).toBeUndefined()
    // ID của loại trùng ID một thư mục trong cây không phải là thư mục cha của cả cây.
    expect(groups([folder('9'), folder('1', '9'), folder('2', '1')], ['1', '9'])).toBeUndefined()
    expect(groups([])).toBeUndefined()
  })
})
