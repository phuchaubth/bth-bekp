import { Flex, Radio, Select } from 'antd'
import { useState } from 'react'
import type { FormLanguage } from '../../api/consentTemplates'
import { choiceTexts, matchesChoice, withCurrentChoice } from './templateLogic'

const OTHER = '__other__'

/**
 * Trường chữ chọn trong danh sách (quyết định 172), ví dụ dân tộc: nút của giá trị mặc định (đầu danh sách) và nút "Khác", chọn
 * "Khác" thì hiện danh sách các giá trị còn lại (gõ để tìm, không cần dấu). Giá trị cũ ngoài danh sách vẫn hiện và giữ nguyên.
 * `searchList` (quyết định 190, ví dụ nghề nghiệp): chỉ một danh sách có ô tìm, không chọn sẵn.
 */
export function ChoiceField({
  id,
  choices,
  value,
  onChange,
  label,
  language = 'vi',
  searchList = false,
}: {
  id?: string
  choices: string[]
  value?: string
  onChange?: (value: string | undefined) => void
  label?: string
  language?: FormLanguage
  searchList?: boolean
}) {
  const [picking, setPicking] = useState(false)
  const [first, ...rest] = choices
  const text = choiceTexts[language]
  const other = value ? value !== first : picking
  const list = searchList ? withCurrentChoice(choices, value) : withCurrentChoice(rest, other ? value : undefined)
  const select = (name: string | undefined, width: number, selectId?: string) => (
    <Select
      id={selectId}
      aria-label={name}
      style={{ width, maxWidth: '100%' }}
      placeholder={text.placeholder}
      notFoundContent={text.notFound}
      showSearch={{ filterOption: (input, option) => matchesChoice(option?.value ?? '', input) }}
      value={value || undefined}
      onChange={(next) => onChange?.(next)}
      options={list.map((item) => ({ value: item, label: item }))}
    />
  )
  if (searchList) {
    return select(label, 360, id)
  }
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
      {other && select(`${label ?? ''} – ${text.other}`, 240)}
    </Flex>
  )
}
