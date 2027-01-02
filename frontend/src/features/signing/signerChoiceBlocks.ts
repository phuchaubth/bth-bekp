import type { TemplateBlock, TemplateDefinition } from '../../api/consentTemplates'

/** Câu hỏi người ký chọn khi ký (`signerChoice`, quyết định 105), theo thứ tự trong mẫu. */
export const signerChoiceBlocks = (definition: TemplateDefinition): TemplateBlock[] =>
  definition.sections.flatMap((section) => section.blocks).filter((block) => block.signerChoice && block.key)

/** Số câu bắt buộc người ký chưa chọn. */
export const missingSignerChoices = (definition: TemplateDefinition, values: Record<string, string>) =>
  signerChoiceBlocks(definition).filter((block) => block.required && !values[block.key!]).length
