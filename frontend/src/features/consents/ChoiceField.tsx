import { Flex, Radio, Select } from 'antd'
import { useState } from 'react'
import type { FormLanguage } from '../../api/consentTemplates'
import { choiceTexts } from './templateLogic'

const OTHER = '__other__'

const plain = (text: string) =>
  text.normalize('NFD').replace(/[\u0300-\u036f]/g, '').replace(/đ/gi, 'd').toLowerCase()

/**
 * Trường chữ chọn trong danh sách (quyết định 172), ví dụ dân tộc: nút của giá trị mặc định (đầu danh sách) và nút "Khác", chọn
 * "Khác" thì hiện danh sách các giá trị còn lại (gõ để tìm, không cần dấu). Giá trị cũ ngoài danh sách vẫn hiện và giữ nguyên.
 */
export function ChoiceField({
  id,
  choices,
  value,
  onChange,
  label,
  language = 'vi',
}: {
  id?: string
  choices: string[]
  value?: string
  onChange?: (value: string | undefined) => void
  label?: string
  language?: FormLanguage
}) {
  const [picking, setPicking] = useState(false)
  const [first, ...rest] = choices
  const text = choiceTexts[language]
  const other = value ? value !== first : picking
  const list = value && !choices.includes(value) ? [value, ...rest] : rest
  return (
    <Flex align="center" gap={8} wrap>
      <Radio.Group
        id={id}
        aria-label={label}
        value={other ? OTHER : value || undefined}
        onChange={(event) => {
          setPicking(event.target.value === OTHER)
          onChange?.(event.target.value === OTHER ? undefined : first)
        }}
      >
        <Radio value={first}>{first}</Radio>
        <Radio value={OTHER}>{text.other}</Radio>
      </Radio.Group>
      {other && (
        <Select
          aria-label={`${label ?? ''} – ${text.other}`}
          style={{ width: 240, maxWidth: '100%' }}
          placeholder={text.placeholder}
          notFoundContent={text.notFound}
          showSearch={{ filterOption: (input, option) => plain(option?.value ?? '').includes(plain(input)) }}
          value={value || undefined}
          onChange={(next) => onChange?.(next)}
          options={list.map((item) => ({ value: item, label: item }))}
        />
      )}
    </Flex>
  )
}
