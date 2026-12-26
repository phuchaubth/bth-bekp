import { describe, expect, it } from 'vitest'
import { inLanguage, type TemplateDefinition } from './consentTemplates'

const nationality = (label: string, vietnam: string, other: string) => ({
  type: 'choice' as const,
  key: 'nationality',
  label,
  options: [
    { value: 'vietnam', label: vietnam },
    { value: 'other', label: other },
  ],
})

/** Mẫu giả lập chọn ngôn ngữ theo quốc tịch (quyết định 107). */
const definition: TemplateDefinition = {
  title: 'Phiếu (giả lập)',
  sections: [{ blocks: [nationality('Quốc tịch', 'Việt Nam', 'Khác, ghi rõ'), { type: 'text', key: 'note', label: 'Ghi chú' }] }],
  english: {
    title: 'Form (sample)',
    language: 'en',
    sections: [{ blocks: [nationality('Nationality', 'Vietnam', 'Other, specify'), { type: 'text', key: 'note', label: 'Note' }] }],
  },
  languageBy: { key: 'nationality', english: ['other'] },
}

const labels = (shown: TemplateDefinition) => shown.sections[0].blocks[0].options!.map((option) => option.label)

describe('inLanguage – lựa chọn ngôn ngữ ghi bằng ngôn ngữ mà nó dẫn tới (quyết định 112)', () => {
  it('cả hai bản: "Việt Nam" tiếng Việt, "Other, specify" tiếng Anh; câu hỏi và câu khác theo bản', () => {
    const vietnamese = inLanguage(definition, 'vi')
    const english = inLanguage(definition, 'en')

    expect(labels(vietnamese)).toEqual(['Việt Nam', 'Other, specify'])
    expect(labels(english)).toEqual(['Việt Nam', 'Other, specify'])
    expect(vietnamese.sections[0].blocks[0].label).toBe('Quốc tịch')
    expect(english.sections[0].blocks[0].label).toBe('Nationality')
    expect(english.sections[0].blocks[1].label).toBe('Note')
    expect(english.language).toBe('en')
  })

  it('không sửa mẫu gốc, trả cùng một đối tượng mỗi lần gọi', () => {
    expect(inLanguage(definition, 'en')).toBe(inLanguage(definition, 'en'))
    expect(inLanguage(definition, 'vi')).toBe(inLanguage(definition, 'vi'))
    expect(labels(definition)).toEqual(['Việt Nam', 'Khác, ghi rõ'])
    expect(labels(definition.english!)).toEqual(['Vietnam', 'Other, specify'])
  })

  it('mẫu không chọn ngôn ngữ theo câu trả lời: giữ nguyên chữ của từng bản', () => {
    const plain: TemplateDefinition = { ...definition, languageBy: undefined }

    expect(inLanguage(plain, 'vi')).toBe(plain)
    expect(inLanguage(plain, 'en')).toBe(plain.english)
  })
})
