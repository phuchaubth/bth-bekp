import { render, screen, waitFor } from '@testing-library/react'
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

describe('DynamicForm – ngôn ngữ do người dùng chọn (quyết định 171)', () => {
  it('mở ra tiếng Việt; chọn quốc tịch khác không đổi ngôn ngữ', async () => {
    const user = userEvent.setup()
    function ByUser() {
      const [form] = Form.useForm<FormData>()
      return <DynamicForm definition={definition} form={form} initialValues={{}} />
    }
    render(<ByUser />)

    await user.click(screen.getByRole('radio', { name: 'Khác, ghi rõ' }))
    expect(screen.getByText('Quốc tịch')).toBeInTheDocument()
    expect(screen.getByRole('radio', { name: 'Khác, ghi rõ' })).toBeChecked()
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

describe('DynamicForm – cảnh báo khi nhập (quyết định 171)', () => {
  const insurance: TemplateDefinition = {
    title: 'Phiếu (giả lập)',
    sections: [
      {
        blocks: [
          {
            type: 'text',
            key: 'card',
            label: 'Mã thẻ BHYT',
            warnPattern: '^[A-Za-z0-9]{12}$',
            warnMessage: 'Mã thẻ BHYT gõ thiếu ký tự.',
          },
        ],
      },
    ],
  }

  function Card({ value, disabled }: { value: string; disabled?: boolean }) {
    const [form] = Form.useForm<FormData>()
    return <DynamicForm definition={insurance} form={form} initialValues={{ card: value }} disabled={disabled} />
  }

  it('không đủ 12 ký tự thì cảnh báo, đủ hoặc để trống thì thôi', async () => {
    const user = userEvent.setup()
    render(<Card value="00108500000" />)

    expect(await screen.findByText('Mã thẻ BHYT gõ thiếu ký tự.')).toBeInTheDocument()
    const input = screen.getByRole('textbox')
    await user.type(input, '1')
    await waitFor(() => expect(screen.queryByText('Mã thẻ BHYT gõ thiếu ký tự.')).not.toBeInTheDocument())
    await user.clear(input)
    expect(screen.queryByText('Mã thẻ BHYT gõ thiếu ký tự.')).not.toBeInTheDocument()
  })

  it('phiếu chỉ xem thì không cảnh báo', () => {
    render(<Card value="123" disabled />)

    expect(screen.queryByText('Mã thẻ BHYT gõ thiếu ký tự.')).not.toBeInTheDocument()
  })
})

describe('DynamicForm – chọn trong danh sách (quyết định 172)', () => {
  const picking: TemplateDefinition = {
    title: 'Phiếu (giả lập)',
    sections: [{ blocks: [{ type: 'text', key: 'ethnicity', label: 'Dân tộc', choices: ['Kinh', 'Tày', 'Ê Đê'] }] }],
  }

  function Picker({ value, disabled }: { value?: string; disabled?: boolean }) {
    const [form] = Form.useForm<FormData>()
    const current = Form.useWatch('ethnicity', form) as string | undefined
    return (
      <>
        <DynamicForm definition={picking} form={form} initialValues={{ ethnicity: value }} disabled={disabled} />
        <output>{current ?? '(trống)'}</output>
      </>
    )
  }

  it('Kinh chọn sẵn; bấm Khác thì chọn trong danh sách, gõ không dấu để tìm', async () => {
    const user = userEvent.setup()
    render(<Picker value="Kinh" />)

    expect(screen.getByRole('radio', { name: 'Kinh' })).toBeChecked()
    expect(screen.queryByRole('combobox')).not.toBeInTheDocument()

    await user.click(screen.getByRole('radio', { name: 'Khác' }))
    expect(screen.getByText('(trống)')).toBeInTheDocument()
    await user.type(screen.getByRole('combobox'), 'e de')
    await user.click(await screen.findByTitle('Ê Đê'))
    await waitFor(() => expect(screen.getByRole('status')).toHaveTextContent('Ê Đê'))

    await user.click(screen.getByRole('radio', { name: 'Kinh' }))
    expect(screen.getByRole('status')).toHaveTextContent('Kinh')
    expect(screen.queryByRole('combobox')).not.toBeInTheDocument()
  })

  it('danh mục có ô tìm (quyết định 190): không chọn sẵn, gõ không dấu để tìm, giữ giá trị ngoài danh mục', async () => {
    const user = userEvent.setup()
    const occupation: TemplateDefinition = {
      title: 'Phiếu (giả lập)',
      sections: [
        { blocks: [{ type: 'text', key: 'occupation', label: 'Nghề nghiệp', searchList: true, choices: ['Công nhân', 'Bác Sĩ', 'Khác'] }] },
      ],
    }
    function Occupation({ value }: { value?: string }) {
      const [form] = Form.useForm<FormData>()
      const current = Form.useWatch('occupation', form) as string | undefined
      return (
        <>
          <DynamicForm definition={occupation} form={form} initialValues={{ occupation: value }} />
          <output>{current ?? '(trống)'}</output>
        </>
      )
    }
    const { unmount } = render(<Occupation />)
    expect(screen.queryByRole('radio')).not.toBeInTheDocument()
    expect(screen.getByRole('status')).toHaveTextContent('(trống)')
    await user.type(screen.getByRole('combobox', { name: /Nghề nghiệp/ }), 'bac si')
    expect(screen.queryByTitle('Công nhân')).not.toBeInTheDocument()
    await user.click(await screen.findByTitle('Bác Sĩ'))
    await waitFor(() => expect(screen.getByRole('status')).toHaveTextContent('Bác Sĩ'))
    unmount()

    render(<Occupation value="Nghề cũ (giả lập)" />)
    expect(screen.getByTitle('Nghề cũ (giả lập)')).toBeInTheDocument()
  })

  it('giá trị trong hồ sơ ngoài danh sách vẫn hiện, giữ nguyên', () => {
    render(<Picker value="Tên khác (giả lập)" disabled />)

    expect(screen.getByRole('radio', { name: 'Khác' })).toBeChecked()
    expect(screen.getByTitle('Tên khác (giả lập)')).toBeInTheDocument()
    expect(screen.getByRole('status')).toHaveTextContent('Tên khác (giả lập)')
  })
})

describe('DynamicForm – ghi chú của lựa chọn (quyết định 203)', () => {
  const noted: TemplateDefinition = {
    title: 'Phiếu (giả lập)',
    sections: [
      {
        blocks: [
          {
            type: 'choice',
            key: 'scheme',
            label: 'Chế độ khám',
            layout: 'inline',
            options: [
              { value: 'a', label: 'Khám BHYT', mark: '(**)', note: 'Trả phần cùng chi trả' },
              { value: 'b', label: 'Khám tự trả' },
            ],
          },
          { type: 'paragraph', text: '(*): Phần bắt buộc khai thông tin', layout: 'note' },
          {
            type: 'multiChoice',
            key: 'papers',
            label: 'Giấy tờ',
            options: [{ value: 'c', label: 'Căn cước', mark: '(1)', note: 'Bản sao' }],
          },
        ],
      },
    ],
  }

  function Noted({ disabled = false }: { disabled?: boolean }) {
    const [form] = Form.useForm<FormData>()
    return <DynamicForm definition={noted} form={form} disabled={disabled} initialValues={{ scheme: 'a' }} />
  }

  it.each([false, true])('hiện dưới từng lựa chọn, tên lựa chọn vẫn ngắn (chỉ xem: %s)', (disabled) => {
    render(<Noted disabled={disabled} />)

    const first = screen.getByRole('radio', { name: 'Khám BHYT' })
    expect(first).toHaveAccessibleDescription('Trả phần cùng chi trả')
    expect(screen.getByRole('radio', { name: 'Khám tự trả' })).not.toHaveAttribute('aria-describedby')
    expect(screen.getByRole('checkbox', { name: 'Căn cước' })).toHaveAccessibleDescription('Bản sao')
    expect(screen.getByText('Trả phần cùng chi trả')).toBeInTheDocument()
    // Lựa chọn có lời giải thích thì xếp dọc dù mẫu khai "inline".
    expect(first.closest('.ant-flex')).toHaveClass('ant-flex-vertical')
  })

  it('đoạn ghi chú dưới câu hỏi chữ nhỏ, nghiêng', () => {
    render(<Noted />)

    expect(screen.getByText('(*): Phần bắt buộc khai thông tin').closest('.ant-typography')).toHaveStyle({ fontStyle: 'italic' })
  })
})
