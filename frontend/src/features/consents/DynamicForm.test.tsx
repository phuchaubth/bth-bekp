import { render, screen } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { Form } from 'antd'
import { describe, expect, it } from 'vitest'
import type { FormData } from '../../api/consentForms'
import type { TemplateDefinition } from '../../api/consentTemplates'
import { DynamicForm } from './DynamicForm'

/** Mẫu giả lập có bản tiếng Anh cùng cấu trúc (quyết định 104). */
const definition: TemplateDefinition = {
  title: 'Phiếu đăng ký (giả lập)',
  sections: [
    {
      blocks: [
        {
          type: 'choice',
          key: 'nationality',
          label: 'Quốc tịch',
          required: true,
          layout: 'inline',
          options: [
            { value: 'vietnam', label: 'Việt Nam' },
            { value: 'other', label: 'Khác, ghi rõ' },
          ],
        },
        { type: 'text', key: 'educationLevel', label: 'Trình độ văn hóa', maxLength: 100 },
      ],
    },
  ],
  english: {
    title: 'Registration form (sample)',
    language: 'en',
    sections: [
      {
        blocks: [
          {
            type: 'choice',
            key: 'nationality',
            label: 'Nationality',
            required: true,
            layout: 'inline',
            options: [
              { value: 'vietnam', label: 'Vietnam' },
              { value: 'other', label: 'Other, specify' },
            ],
          },
          { type: 'text', key: 'educationLevel', label: 'Education level', maxLength: 100 },
        ],
      },
    ],
  },
}

function Harness({ initialValues = {} }: { initialValues?: FormData }) {
  const [form] = Form.useForm<FormData>()
  return <DynamicForm definition={definition} form={form} initialValues={initialValues} />
}

describe('DynamicForm – mẫu có bản tiếng Anh (quyết định 104)', () => {
  it('chọn English thì hiện chữ tiếng Anh, giữ nguyên câu trả lời đã nhập', async () => {
    const user = userEvent.setup()
    render(<Harness />)

    expect(screen.getByText('Quốc tịch')).toBeInTheDocument()
    await user.click(screen.getByRole('radio', { name: 'Việt Nam' }))
    await user.type(screen.getByLabelText(/Trình độ văn hóa/), '12/12')

    await user.click(screen.getByText('English'))

    expect(screen.getByText('Nationality')).toBeInTheDocument()
    expect(screen.queryByText('Quốc tịch')).not.toBeInTheDocument()
    expect(screen.getByRole('radio', { name: 'Vietnam' })).toBeChecked()
    expect(screen.getByLabelText(/Education level/)).toHaveValue('12/12')

    await user.click(screen.getByText('Tiếng Việt'))
    expect(screen.getByRole('radio', { name: 'Việt Nam' })).toBeChecked()
  })

  it('trường bắt buộc ghi "(*)" sau nhãn như bản giấy, trường không bắt buộc thì không', () => {
    render(<Harness />)

    expect(screen.getByText('Quốc tịch').closest('label')).toHaveTextContent('Quốc tịch(*)')
    expect(screen.getByText('Trình độ văn hóa').closest('label')).not.toHaveTextContent('(*)')
  })

  it('mẫu không có bản tiếng Anh thì không hiện chọn ngôn ngữ', () => {
    function Plain() {
      const [form] = Form.useForm<FormData>()
      return <DynamicForm definition={{ ...definition, english: undefined }} form={form} initialValues={{}} />
    }
    render(<Plain />)

    expect(screen.queryByText('English')).not.toBeInTheDocument()
  })
})

describe('DynamicForm – ngôn ngữ theo quốc tịch (quyết định 107)', () => {
  const byNationality: TemplateDefinition = { ...definition, languageBy: { key: 'nationality', english: ['other'] } }

  function ByNationality({ initialValues = {} }: { initialValues?: FormData }) {
    const [form] = Form.useForm<FormData>()
    return <DynamicForm definition={byNationality} form={form} initialValues={initialValues} />
  }

  it('chọn quốc tịch khác thì chuyển sang tiếng Anh, chọn Việt Nam thì về tiếng Việt', async () => {
    const user = userEvent.setup()
    render(<ByNationality />)

    expect(screen.getByText(/tự chuyển theo câu trả lời "Quốc tịch"/)).toBeInTheDocument()
    await user.click(screen.getByRole('radio', { name: 'Other, specify' }))
    expect(screen.getByText('Nationality')).toBeInTheDocument()
    expect(screen.getByRole('radio', { name: 'Other, specify' })).toBeChecked()

    await user.click(screen.getByRole('radio', { name: 'Việt Nam' }))
    expect(screen.getByText('Quốc tịch')).toBeInTheDocument()
    expect(screen.getByRole('radio', { name: 'Việt Nam' })).toBeChecked()
  })

  it('quyết định 112: mỗi lựa chọn quốc tịch ghi bằng ngôn ngữ mà nó dẫn tới, ở cả hai ngôn ngữ', async () => {
    const user = userEvent.setup()
    render(<ByNationality />)

    // Màn hình tiếng Việt: lựa chọn dẫn sang tiếng Anh ghi bằng tiếng Anh.
    expect(screen.getByText('Quốc tịch')).toBeInTheDocument()
    expect(screen.getByRole('radio', { name: 'Việt Nam' })).toBeInTheDocument()
    expect(screen.getByRole('radio', { name: 'Other, specify' })).toBeInTheDocument()
    expect(screen.queryByRole('radio', { name: 'Khác, ghi rõ' })).not.toBeInTheDocument()

    // Màn hình tiếng Anh: lựa chọn dẫn về tiếng Việt ghi bằng tiếng Việt.
    await user.click(screen.getByText('English'))
    expect(screen.getByText('Nationality')).toBeInTheDocument()
    expect(screen.getByRole('radio', { name: 'Việt Nam' })).toBeInTheDocument()
    expect(screen.getByRole('radio', { name: 'Other, specify' })).toBeInTheDocument()
    expect(screen.queryByRole('radio', { name: 'Vietnam' })).not.toBeInTheDocument()
    // Các câu khác vẫn theo ngôn ngữ đang xem.
    expect(screen.getByLabelText(/Education level/)).toBeInTheDocument()
  })

  it('mở phiếu đã chọn quốc tịch khác: hiện tiếng Anh ngay', () => {
    render(<ByNationality initialValues={{ nationality: 'other' }} />)

    expect(screen.getByText('Nationality')).toBeInTheDocument()
  })

  it('mẫu không chọn theo quốc tịch: chọn quốc tịch không đổi ngôn ngữ', async () => {
    const user = userEvent.setup()
    render(<Harness />)

    await user.click(screen.getByRole('radio', { name: 'Khác, ghi rõ' }))

    expect(screen.getByText('Quốc tịch')).toBeInTheDocument()
    expect(screen.queryByText(/tự chuyển theo câu trả lời/)).not.toBeInTheDocument()
  })
})
