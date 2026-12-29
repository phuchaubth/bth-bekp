import { readFileSync } from 'node:fs'
import { describe, expect, it } from 'vitest'
import { commonEthnicities } from '../patients/ethnicities'

describe('Danh sách dân tộc (quyết định 172)', () => {
  it('mẫu QT-KNGT-BM03 dùng cùng danh sách 54 dân tộc với hồ sơ người bệnh, thêm người nước ngoài', () => {
    const file = '../backend/src/Consent.Application/ConsentTemplates/Defaults/QT-KNGT-BM03.json'
    const definition = JSON.parse(readFileSync(file, 'utf8')) as {
      sections: { blocks: { key?: string; choices?: string[] }[] }[]
    }
    const block = definition.sections.flatMap((section) => section.blocks).find((b) => b.key === 'ethnicity')

    expect(new Set(commonEthnicities).size).toBe(54)
    expect(block?.choices).toEqual([...commonEthnicities, 'Người nước ngoài (Foreigner)'])
  })
})
