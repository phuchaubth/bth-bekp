import type { FormData } from '../../api/consentForms'
import type { TemplateDefinition } from '../../api/consentTemplates'
import type { AssessmentKind, AssessmentStatus } from '../../api/outpatientAssessments'
import { splitBilingual } from '../consents/bilingual'
import { evaluate } from '../consents/templateLogic'

export const assessmentStatusLabels: Record<AssessmentStatus, string> = { Draft: 'Nháp', Completed: 'Đã hoàn tất' }

/** Loại phiếu, theo người lập và ký. */
export const assessmentKindLabels: Record<AssessmentKind, string> = { Nurse: 'Điều dưỡng', Doctor: 'Bác sĩ' }

/** Lý do (lập khi chưa gắn lượt tiếp nhận, mở lại phiếu): số ký tự tối thiểu, tối đa như máy chủ. */
export const REASON_MIN = 5
export const REASON_MAX = 500

/** Nhóm sàng lọc dinh dưỡng (người lớn/bệnh nhi): máy chủ xếp theo số tháng tuổi, điều dưỡng không chọn. */
export const NUTRITION_GROUP_KEY = 'nutritionGroup'

/** Mức độ nguy cơ dinh dưỡng trên phiếu bác sĩ: người lớn và bệnh nhi là hai mục khác nhau. */
export const NUTRITION_LEVEL_KEYS = { adult: 'adultNutritionLevel', pediatric: 'pediatricNutritionLevel' } as const

/** Lời nhắc của mục bắt buộc chưa trả lời (kiểm tra ở trình duyệt trước khi mở hộp ký). */
export const MISSING_ANSWER = 'Chưa trả lời mục này.'

const isEmpty = (value: unknown) =>
  value === undefined || value === null || value === false || (typeof value === 'string' && value.trim() === '') || (Array.isArray(value) && value.length === 0)

/**
 * Các mục bắt buộc đang hiển thị mà chưa trả lời, để nhắc người ký trước khi mở hộp ký (máy chủ vẫn kiểm tra lại đầy đủ khi
 * hoàn tất). Mục tự tính, tự chọn theo số đã tính và tổng điểm không tính là thiếu.
 */
export function missingRequired(definition: TemplateDefinition, values: FormData): Record<string, string[]> {
  const { visible, derived, computed } = evaluate(definition, values)
  const missing: Record<string, string[]> = {}
  for (const block of definition.sections.flatMap((section) => section.blocks)) {
    const key = block.key
    if (!key || !block.required || !visible.has(key) || block.type === 'score' || block.type === 'computed') {
      continue
    }
    if (isEmpty(values[key]) && isEmpty(derived[key]) && isEmpty(computed[key])) {
      missing[key] = [MISSING_ANSWER]
    }
  }
  return missing
}

/** Phần tiếng Việt của một nhãn song ngữ, bỏ số thứ tự đầu và dấu câu cuối (dùng trong câu nhắc). */
export function vietnameseLabel(text: string): string {
  return splitBilingual(text)
    .filter((segment) => !segment.english)
    .map((segment) => segment.text)
    .join('')
    .replace(/\s+,/g, ',')
    .replace(/^\d+\.\s*/, '')
    .replace(/[\s/:,(]+$/, '')
    .trim()
}

/** Nhãn tiếng Việt của một lựa chọn trong phiếu. */
export function optionLabel(definition: TemplateDefinition, key: string, value: string): string {
  const block = definition.sections.flatMap((section) => section.blocks).find((b) => b.key === key)
  return vietnameseLabel(block?.options?.find((option) => option.value === value)?.label ?? value)
}

/** Nhãn tiếng Việt của các mục đã điền sẵn theo phiếu lần trước (bỏ ô "ghi rõ" đi kèm câu hỏi đã nêu). */
export function inheritedLabels(definition: TemplateDefinition, keys: string[]): string[] {
  const blocks = definition.sections.flatMap((section) => section.blocks)
  return keys
    .filter((key) => !key.endsWith('Detail'))
    .map((key) => vietnameseLabel(blocks.find((block) => block.key === key)?.label ?? ''))
    .filter((label) => label !== '')
}
