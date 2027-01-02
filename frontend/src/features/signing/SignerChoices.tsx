import { Flex, Radio, Typography } from 'antd'
import { useId } from 'react'
import { inLanguage, type FormLanguage, type TemplateDefinition } from '../../api/consentTemplates'
import { Bilingual } from '../consents/Bilingual'
import { OptionNote } from '../consents/OptionNote'
import { signerChoiceBlocks } from './signerChoiceBlocks'

/**
 * Các câu người ký chọn ngay trên màn hình ký (ví dụ "Tôi đã hiểu rõ và lựa chọn khám chữa bệnh theo chế độ" của
 * QT-KNGT/BM03): nút lớn, chữ theo ngôn ngữ đang xem, lời giải thích của lựa chọn (quyết định 203) nằm ngay trong nút; lựa chọn gửi
 * kèm chữ ký và in lên PDF.
 */
export function SignerChoices({
  definition,
  language = 'vi',
  values,
  onChange,
  disabled,
  context,
}: {
  definition: TemplateDefinition
  language?: FormLanguage
  values: Record<string, string>
  onChange: (key: string, value: string) => void
  disabled?: boolean
  /** Tên phiếu (ký cả bộ), thêm vào nhãn cho trình đọc màn hình. */
  context?: string
}) {
  const id = useId()
  const shown = inLanguage(definition, language)
  const blocks = signerChoiceBlocks(definition)
  if (blocks.length === 0) {
    return null
  }
  return (
    <Flex vertical gap={16}>
      {blocks.map((block) => {
        const text = signerChoiceBlocks(shown).find((b) => b.key === block.key) ?? block
        const label = text.label ?? block.key!
        const options = text.options ?? []
        // Lựa chọn dài (quyết định 170) xếp dọc và xuống dòng được, không tràn màn hình điện thoại.
        const long = options.some((option) => option.label.length > 24 || option.note)
        return (
          <div key={block.key}>
            <Typography.Paragraph strong style={{ marginBottom: 8 }}>
              <Bilingual text={label} />
              {block.required && (
                <span aria-hidden="true" style={{ color: '#cf1322', marginInlineStart: 4 }}>
                  (*)
                </span>
              )}
            </Typography.Paragraph>
            <Radio.Group
              aria-label={context ? `${label} – ${context}` : label}
              buttonStyle="solid"
              size="large"
              vertical={long}
              disabled={disabled}
              value={values[block.key!]}
              onChange={(e) => onChange(block.key!, e.target.value as string)}
            >
              {options.map((option, i) => {
                const noteId = option.note ? `${id}-${block.key}-${i}` : undefined
                return (
                  <Radio.Button
                    key={option.value}
                    value={option.value}
                    aria-describedby={noteId}
                    style={long ? { height: 'auto', whiteSpace: 'normal', lineHeight: 1.4, paddingBlock: 9 } : undefined}
                  >
                    <Bilingual text={option.label} />
                    {noteId && <OptionNote id={noteId} text={option.note!} />}
                  </Radio.Button>
                )
              })}
            </Radio.Group>
          </div>
        )
      })}
    </Flex>
  )
}
