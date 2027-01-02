import { DeleteOutlined, PlusOutlined } from '@ant-design/icons'
import { Button, Card, Checkbox, DatePicker, Flex, Form, Input, Radio, Segmented, Tag, Typography, type FormInstance } from 'antd'
import dayjs, { type Dayjs } from 'dayjs'
import { useEffect, useId, useMemo, useState, type ReactNode } from 'react'
import type { FormData, ScoreResult } from '../../api/consentForms'
import { inLanguage, languageFromAnswer, type FormLanguage, type TemplateBlock, type TemplateDefinition, type TemplateOption } from '../../api/consentTemplates'
import { Bilingual } from './Bilingual'
import { ChoiceField } from './ChoiceField'
import { OptionNote } from './OptionNote'
import { evaluate, levelIndex, textWarning } from './templateLogic'
import { fieldInputMode } from './fieldKeyboard'

interface Props {
  definition: TemplateDefinition
  form: FormInstance<FormData>
  initialValues: FormData
  disabled?: boolean
  /** Lỗi theo từng trường do máy chủ trả về khi trình ký. */
  errors?: Record<string, string[]>
  /** Gọi khi người dùng sửa trường (ví dụ để bỏ lỗi máy chủ của trường vừa sửa). */
  onValuesChange?: (changed: FormData) => void
  /**
   * Ẩn đoạn chữ chưa thỏa `visibleWhen` (phiếu nhận định dành cho bác sĩ, quyết định 165). Phiếu đồng thuận không bật: bản in của
   * phiếu đồng thuận in mọi đoạn, màn hình phải hiện đủ như bản in.
   */
  conditionalText?: boolean
  /** Ngôn ngữ hiển thị (mẫu có bản tiếng Anh); bỏ trống thì biểu mẫu tự giữ lựa chọn của người dùng. */
  language?: FormLanguage
  onLanguageChange?: (language: FormLanguage) => void
  /** Câu hỏi chọn do máy chủ tự xếp (khóa → căn cứ, ví dụ "số tháng tuổi: 150"): khóa lại và ghi căn cứ dưới câu hỏi. */
  autoChosen?: Record<string, string>
}

const languageOptions = [
  { label: 'Tiếng Việt', value: 'vi' as const },
  { label: 'English', value: 'en' as const },
]

/**
 * Chọn ngôn ngữ của mẫu có bản tiếng Anh (quyết định 104). Chỉ đổi chữ hiển thị: dữ liệu phiếu dùng chung, PDF in cả bản
 * tiếng Việt và bản tiếng Anh, trừ mẫu chọn bản in theo câu trả lời (quyết định 107).
 */
export function FormLanguagePicker({ value, onChange }: { value: FormLanguage; onChange: (language: FormLanguage) => void }) {
  return (
    <Flex align="center" gap={8} wrap style={{ marginBottom: 12 }}>
      <Typography.Text type="secondary">Ngôn ngữ của phiếu (Form language):</Typography.Text>
      <Segmented aria-label="Ngôn ngữ của phiếu" options={languageOptions} value={value} onChange={(v) => onChange(v as FormLanguage)} />
    </Flex>
  )
}

/** Nhãn câu hỏi chọn ngôn ngữ (quyết định 107), bỏ dấu (*) và dấu hai chấm cuối. */
function languageByLabel(definition: TemplateDefinition): string {
  const key = definition.languageBy?.key
  const block = definition.sections.flatMap((section) => section.blocks).find((b) => b.key === key)
  return (block?.label ?? key ?? '').replace(/\(\*\)/g, '').replace(/[\s:]+$/, '').trim()
}

/** Trường bắt buộc ghi "(*)" sau nhãn như bản giấy (quyết định 104: các trường có dấu (*) là bắt buộc nhập). */
const requiredMark = (label: ReactNode, { required }: { required: boolean }) => (
  <>
    {label}
    {required && (
      <span aria-hidden="true" style={{ color: '#cf1322', marginInlineStart: 4 }}>
        (*)
      </span>
    )}
  </>
)

const DATE = 'YYYY-MM-DD'
const DATE_TIME = 'YYYY-MM-DDTHH:mm'
const levelColors = ['green', 'gold', 'red']

/** Hiển thị và nhập liệu một phiếu theo định nghĩa mẫu (dùng chung cho soạn phiếu, xem phiếu và xem trước mẫu). */
export function DynamicForm({
  definition,
  form,
  initialValues,
  disabled = false,
  errors,
  onValuesChange,
  language: controlledLanguage,
  onLanguageChange,
  autoChosen,
  conditionalText = false,
}: Props) {
  // Quyết định 107: mẫu chọn ngôn ngữ theo câu trả lời (quốc tịch): mở phiếu đã có câu trả lời thì hiện theo câu trả lời.
  const [ownLanguage, setOwnLanguage] = useState<FormLanguage>(() => languageFromAnswer(definition, initialValues) ?? 'vi')
  const language = controlledLanguage ?? ownLanguage
  const changeLanguage = (next: FormLanguage) => {
    setOwnLanguage(next)
    onLanguageChange?.(next)
  }
  // Bản tiếng Anh cùng cấu trúc: điều kiện hiển thị, điểm và trường tự tính tính theo bản tiếng Việt.
  const shown = inLanguage(definition, language)
  // preserve: tính cả giá trị của trường đang ẩn (giữ lại khi lưu nháp, giống máy chủ).
  const watched = Form.useWatch((values: FormData) => values, { form, preserve: true })
  const values = watched ?? initialValues
  const { visible, scores, computed, derived } = useMemo(() => evaluate(definition, values ?? {}), [definition, values])

  // Câu hỏi tự chọn theo trường khác (ví dụ mức BMI): ghi lựa chọn vào biểu mẫu để lưu nháp và tính điểm như máy chủ.
  useEffect(() => {
    if (disabled) return
    for (const [key, value] of Object.entries(derived)) {
      if (form.getFieldValue(key) !== value) {
        form.setFieldValue(key, value)
      }
    }
  }, [derived, disabled, form])

  return (
    <Form<FormData>
      form={form}
      layout="vertical"
      initialValues={initialValues}
      disabled={disabled}
      requiredMark={requiredMark}
      onValuesChange={(changed: FormData) => {
        // Quyết định 107: trả lời câu chọn ngôn ngữ (quốc tịch) thì màn hình chuyển theo; người dùng vẫn đổi tay được để đọc.
        const answered = languageFromAnswer(definition, changed)
        if (answered && answered !== language) {
          changeLanguage(answered)
        }
        onValuesChange?.(changed)
      }}
    >
      {definition.english && <FormLanguagePicker value={language} onChange={changeLanguage} />}
      {definition.english && definition.languageBy && (
        <Typography.Paragraph type="secondary" style={{ marginTop: -8 }}>
          Ngôn ngữ của phiếu tự chuyển theo câu trả lời "{languageByLabel(definition)}"; bản in (PDF) chỉ in một ngôn ngữ theo câu
          trả lời này. (The form language follows this answer; the PDF is printed in that language only.)
        </Typography.Paragraph>
      )}
      {shown.sections.map((section, s) => (
        <section key={section.title ?? s} style={{ marginBottom: 8 }}>
          {section.title && (
            <Typography.Title level={5} style={{ marginTop: 8 }}>
              <Bilingual text={section.title} />
            </Typography.Title>
          )}
          {section.blocks.map((block, b) => {
            const key = block.key ?? `${s}-${b}`
            if (block.type === 'paragraph') {
              const when = conditionalText ? block.visibleWhen : undefined
              if (when && !(visible.has(when.field) && when.in?.includes(String(values?.[when.field])))) {
                return null
              }
              // Ghi chú dưới câu hỏi (quyết định 203): chữ nhỏ, nghiêng như bản giấy.
              const noteStyle = block.layout === 'note' ? { fontSize: '0.875em', fontStyle: 'italic' } : undefined
              return (
                <Typography.Paragraph key={key} style={{ textAlign: 'justify', ...noteStyle }} strong={block.heading}>
                  <Bilingual text={block.text} />
                </Typography.Paragraph>
              )
            }
            if (block.type === 'list') {
              const ListTag = block.layout === 'ordered' ? 'ol' : 'ul'
              const list = (
                <ListTag key={key} style={{ paddingLeft: 22, marginTop: 0, marginBottom: block.box ? 0 : undefined }}>
                  {block.items?.map((item) => (
                    <li key={item} style={{ marginBottom: 4 }}>
                      <Bilingual text={item} />
                    </li>
                  ))}
                </ListTag>
              )
              // Khung lưu ý (`box`, như bản giấy QĐ-VHTT-BM02): tiêu đề khung là nhãn của danh sách, như trên PDF.
              return block.box ? (
                <Card key={key} size="small" title={block.label && <Bilingual text={block.label} />} style={{ marginBottom: 16 }}>
                  {list}
                </Card>
              ) : (
                list
              )
            }
            if (block.type === 'score') {
              if (block.visibleWhen && !scores[block.key!]) {
                return null
              }
              return <ScoreLine key={key} block={block} score={scores[block.key!]} />
            }
            if (!visible.has(block.key!)) {
              return null
            }
            if (block.type === 'computed') {
              return <ComputedField key={key} block={block} value={computed[block.key!]} error={errors?.[block.key!]} />
            }
            return (
              <Field
                key={key}
                block={block}
                language={language}
                error={errors?.[block.key!]}
                warning={disabled ? null : textWarning(block, values?.[block.key!])}
                derivedFrom={
                  autoChosen?.[block.key!] ??
                  (derived[block.key!] && block.valueFrom ? sourceText(shown, block.valueFrom, computed, values) : undefined)
                }
              />
            )
          })}
        </section>
      ))}
    </Form>
  )
}

/** Lựa chọn trên một dòng: `inline`, và `row` (PDF in thành hàng của bảng kẻ ô); lựa chọn có lời giải thích thì xếp dọc. */
const onOneLine = (block: TemplateBlock) =>
  (block.layout === 'inline' || block.layout === 'row') && !block.options?.some((option) => option.note)

function Field({
  block,
  language,
  error,
  warning,
  derivedFrom,
}: {
  block: TemplateBlock
  language: FormLanguage
  error?: string[]
  /** Cảnh báo khi nhập (quyết định 171): chỉ nhắc, vẫn lưu được. */
  warning?: string | null
  derivedFrom?: string
}) {
  const id = useId()
  const noteId = (option: TemplateOption, index: number) => (option.note ? `${id}-${index}` : undefined)
  const common = {
    name: block.key!,
    label: block.type === 'confirm' ? undefined : <Bilingual text={block.label} />,
    required: block.required,
    validateStatus: error ? ('error' as const) : warning ? ('warning' as const) : undefined,
    help: error?.join(' ') ?? warning ?? undefined,
    // Tự chọn theo trường khác: ghi rõ căn cứ (ví dụ "Tự chọn theo BMI 21,5").
    extra: derivedFrom ? `Tự chọn theo ${derivedFrom}.` : undefined,
  }

  switch (block.type) {
    case 'text':
      return (
        <Form.Item {...common}>
          {block.choices?.length ? (
            <ChoiceField choices={block.choices} searchList={block.searchList} label={block.label} language={language} />
          ) : (
            <Input maxLength={block.maxLength} autoComplete="off" inputMode={fieldInputMode(block)} />
          )}
        </Form.Item>
      )
    case 'date':
      return (
        <Form.Item
          {...common}
          getValueProps={(value?: string) => ({ value: value ? dayjs(value, DATE) : undefined })}
          normalize={(value?: Dayjs | null) => (value ? value.format(DATE) : undefined)}
        >
          <DatePicker format="DD/MM/YYYY" placeholder="dd/mm/yyyy" style={{ width: 200 }} />
        </Form.Item>
      )
    case 'datetime':
      return (
        <Form.Item
          {...common}
          getValueProps={(value?: string) => ({ value: value ? dayjs(value, DATE_TIME) : undefined })}
          normalize={(value?: Dayjs | null) => (value ? value.format(DATE_TIME) : undefined)}
        >
          <DatePicker showTime={{ format: 'HH:mm' }} format="HH:mm DD/MM/YYYY" placeholder="giờ:phút ngày" style={{ width: 220 }} />
        </Form.Item>
      )
    case 'choice':
      return (
        <Form.Item
          {...common}
          // Quyết định 105: câu người ký chọn ngay trên màn hình ký, nhân viên không điền ở đây.
          extra={block.signerChoice ? 'Người ký chọn khi ký (chosen by the signer when signing).' : common.extra}
        >
          <Radio.Group disabled={derivedFrom || block.signerChoice ? true : undefined}>
            <Flex vertical={!onOneLine(block)} wrap gap={onOneLine(block) ? 16 : 4}>
              {block.options?.map((option, i) => (
                <Radio key={option.value} value={option.value} aria-describedby={noteId(option, i)}>
                  {optionLabel(option)}
                  {option.note && <OptionNote id={noteId(option, i)!} text={option.note} />}
                </Radio>
              ))}
            </Flex>
          </Radio.Group>
        </Form.Item>
      )
    case 'multiChoice':
      return (
        <Form.Item {...common}>
          <Checkbox.Group>
            <Flex vertical={!onOneLine(block)} wrap gap={onOneLine(block) ? 16 : 4}>
              {block.options?.map((option, i) => (
                <Checkbox key={option.value} value={option.value} aria-describedby={noteId(option, i)}>
                  <Bilingual text={option.label} />
                  {option.note && <OptionNote id={noteId(option, i)!} text={option.note} />}
                </Checkbox>
              ))}
            </Flex>
          </Checkbox.Group>
        </Form.Item>
      )
    case 'confirm':
      return (
        <Form.Item {...common} valuePropName="checked" normalize={(checked: boolean) => (checked ? true : undefined)}>
          <Checkbox>
            <Bilingual text={block.label} />
          </Checkbox>
        </Form.Item>
      )
    case 'repeater':
      return <Rows block={block} error={error} />
    default:
      return null
  }
}

/** Căn cứ tự chọn, ví dụ "Chỉ số khối cơ thể 21,5" (nhãn tiếng Việt của trường nguồn và giá trị). */
function sourceText(definition: TemplateDefinition, key: string, computed: Record<string, string>, values?: FormData) {
  const label = definition.sections.flatMap((s) => s.blocks).find((b) => b.key === key)?.label ?? key
  const value = computed[key] ?? String(values?.[key] ?? '')
  return `${label.split('(')[0].trim()} ${value}`
}

const formulaHints: Record<string, string> = {
  bmi: 'Tự tính = cân nặng (kg) / [chiều cao (m)]². Nhập chiều cao và cân nặng ở trên.',
}

/** Trường tự tính (ví dụ BMI): chỉ hiển thị, không nhập; máy chủ tự tính lại khi lưu. */
function ComputedField({ block, value, error }: { block: TemplateBlock; value?: string; error?: string[] }) {
  return (
    <Form.Item
      label={<Bilingual text={block.label} />}
      htmlFor={`computed-${block.key}`}
      extra={block.formula ? formulaHints[block.formula] : undefined}
      validateStatus={error ? 'error' : undefined}
      help={error?.join(' ')}
    >
      <Input
        id={`computed-${block.key}`}
        readOnly
        value={value ?? ''}
        placeholder="Chưa đủ dữ liệu để tính"
        style={{ width: 200, fontVariantNumeric: 'tabular-nums' }}
      />
    </Form.Item>
  )
}

function optionLabel(option: TemplateOption) {
  // == null: thuộc tính trống có thể vắng mặt hoặc là null.
  return option.score == null ? (
    <Bilingual text={option.label} />
  ) : (
    <>
      <Bilingual text={option.label} />{' '}
      <Typography.Text type="secondary" style={{ fontVariantNumeric: 'tabular-nums' }}>
        ({option.score} điểm)
      </Typography.Text>
    </>
  )
}

function Rows({ block, error }: { block: TemplateBlock; error?: string[] }) {
  const columns = block.columns ?? []
  return (
    <Form.Item label={<Bilingual text={block.label} />} required={block.required} validateStatus={error ? 'error' : undefined} help={error?.join(' ')}>
      <Form.List name={block.key!}>
        {(rows, { add, remove }) => (
          <Flex vertical gap={8}>
            {rows.map((row, index) => (
              <Flex key={row.key} gap={8} wrap align="start">
                <Typography.Text type="secondary" style={{ width: 20, paddingTop: 5 }}>
                  {index + 1}.
                </Typography.Text>
                {columns.map((column) => (
                  <Form.Item key={column.key} name={[row.name, column.key]} noStyle>
                    <Input placeholder={column.label} aria-label={`${column.label} (dòng ${index + 1})`} maxLength={column.maxLength} style={{ flex: '1 1 160px', minWidth: 0 }} />
                  </Form.Item>
                ))}
                <Button type="text" icon={<DeleteOutlined />} aria-label={`Xóa dòng ${index + 1}`} onClick={() => remove(row.name)} />
              </Flex>
            ))}
            <Button
              icon={<PlusOutlined />}
              onClick={() => add({})}
              disabled={block.maxItems != null && rows.length >= block.maxItems}
              style={{ alignSelf: 'flex-start' }}
            >
              Thêm dòng
            </Button>
          </Flex>
        )}
      </Form.List>
    </Form.Item>
  )
}

function ScoreLine({ block, score }: { block: TemplateBlock; score?: ScoreResult }) {
  const index = levelIndex(block, score?.levelCode ?? null)
  return (
    <Flex align="center" gap={8} wrap style={{ margin: '4px 0 16px' }} role="status" aria-label={block.label}>
      <Typography.Text strong>
        <Bilingual text={`${block.label}:`} />
      </Typography.Text>
      {score?.total == null ? (
        <Typography.Text type="secondary">trả lời đủ các câu để tính điểm</Typography.Text>
      ) : (
        <>
          <Typography.Text strong style={{ fontVariantNumeric: 'tabular-nums' }}>
            {score.total} điểm
          </Typography.Text>
          <Tag color={levelColors[Math.min(index, levelColors.length - 1)] ?? 'default'}>
            <Bilingual text={score.levelLabel} />
          </Tag>
        </>
      )}
    </Flex>
  )
}
