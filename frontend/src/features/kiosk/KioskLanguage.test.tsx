import { render, screen, waitFor } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { useState } from 'react'
import { describe, expect, it, vi } from 'vitest'
import type { FormLanguage, TemplateDefinition } from '../../api/consentTemplates'
import type { KioskTemplate } from '../../api/kiosk'
import { AUTO_NEXT_MS, QuestionScreen } from './AnswerScreens'
import { kioskQuestions } from './kioskQuestions'

/** Mẫu giả lập có bản tiếng Anh cùng cấu trúc (quyết định 104). */
const definition: TemplateDefinition = {
  title: 'Phiếu đăng ký (giả lập)',
  signatures: { decision: 'none' },
  sections: [
    {
      blocks: [
        {
          type: 'choice',
          key: 'religion',
          label: 'Tôn giáo',
          required: true,
          options: [
            { value: 'buddhism', label: 'Phật giáo' },
            { value: 'none', label: 'Không' },
          ],
        },
      ],
    },
  ],
  english: {
    title: 'Registration form (sample)',
    language: 'en',
    signatures: { decision: 'none' },
    sections: [
      {
        blocks: [
          {
            type: 'choice',
            key: 'religion',
            label: 'Religion',
            required: true,
            options: [
              { value: 'buddhism', label: 'Buddhism' },
              { value: 'none', label: 'None' },
            ],
          },
        ],
      },
    ],
  },
}

const template: KioskTemplate = { id: 't-1', code: 'QT-KNGT-BM03', name: 'Phiếu đăng ký khám bệnh ngoại trú', definition }

function Harness({
  onAnswer,
  kioskTemplate = template,
  onNext = vi.fn(),
}: {
  onAnswer: (templateId: string, key: string, value: unknown) => void
  kioskTemplate?: KioskTemplate
  onNext?: () => void
}) {
  const [language, setLanguage] = useState<FormLanguage>('vi')
  const questions = kioskQuestions([kioskTemplate], new Set(), {})
  return (
    <QuestionScreen
      templates={[kioskTemplate]}
      questions={questions}
      index={0}
      answers={{}}
      decisions={{}}
      prefilled={new Set()}
      language={language}
      onLanguageChange={setLanguage}
      onAnswer={onAnswer}
      onDecision={vi.fn()}
      onNext={onNext}
      onBack={vi.fn()}
    />
  )
}

describe('Kiosk – mẫu có bản tiếng Anh (quyết định 104)', () => {
  it('người bệnh chọn English: câu hỏi và lựa chọn bằng tiếng Anh, giá trị trả lời như bản tiếng Việt', async () => {
    const user = userEvent.setup()
    const onAnswer = vi.fn()
    render(<Harness onAnswer={onAnswer} />)

    expect(screen.getByRole('heading', { name: 'Tôn giáo' })).toBeInTheDocument()
    await user.click(screen.getByText('English'))

    expect(screen.getByRole('heading', { name: 'Religion' })).toBeInTheDocument()
    await user.click(screen.getByRole('radio', { name: 'Buddhism' }))
    expect(onAnswer).toHaveBeenCalledWith('t-1', 'religion', 'buddhism')
  })
})

describe('Kiosk – lời giải thích của lựa chọn (quyết định 203)', () => {
  const withNote = (source: TemplateDefinition, note: string): TemplateDefinition => ({
    ...source,
    sections: source.sections.map((section) => ({
      blocks: section.blocks.map((block) => ({
        ...block,
        options: block.options?.map((option) => (option.value === 'buddhism' ? { ...option, mark: '(**)', note } : option)),
      })),
    })),
  })
  const noted: KioskTemplate = {
    ...template,
    definition: { ...withNote(definition, 'Lời giải thích (giả lập)'), english: withNote(definition.english!, 'Explanation') },
  }

  it('hiện trong nút chọn, mỗi lựa chọn một hàng; chạm vào lời giải thích cũng là chọn', async () => {
    const user = userEvent.setup()
    const onAnswer = vi.fn()
    const { container } = render(<Harness onAnswer={onAnswer} kioskTemplate={noted} />)

    expect(screen.getByRole('radio', { name: 'Phật giáo' })).toHaveAccessibleDescription('Lời giải thích (giả lập)')
    expect(screen.getByRole('radio', { name: 'Không' })).not.toHaveAttribute('aria-describedby')
    expect(container.querySelector('.kiosk-choices')).toHaveClass('single', 'noted')
    // Điện thoại làm kiosk không thấy hết các lựa chọn cùng lúc: nói trước có mấy lựa chọn.
    expect(screen.getByText('Có 2 lựa chọn, ông/bà xem hết rồi hãy chọn.')).toBeInTheDocument()
    await user.click(screen.getByText(/Lời giải thích/))
    expect(onAnswer).toHaveBeenCalledWith('t-1', 'religion', 'buddhism')

    await user.click(screen.getByText('English'))
    expect(screen.getByRole('radio', { name: 'Buddhism' })).toHaveAccessibleDescription('Explanation')
    expect(screen.getByText('There are 2 options. Please read them all before choosing.')).toBeInTheDocument()
  })

  it('chưa chọn mà bấm Tiếp tục: báo lỗi và cuộn tới dòng báo, vì lời giải thích dài đẩy dòng này xuống dưới', async () => {
    // jsdom không có scrollIntoView: gắn tạm để biết màn hình có cuộn.
    const scroll = vi.fn()
    HTMLElement.prototype.scrollIntoView = scroll
    try {
      const user = userEvent.setup()
      const onNext = vi.fn()
      render(<Harness onAnswer={vi.fn()} kioskTemplate={noted} onNext={onNext} />)
      expect(scroll).not.toHaveBeenCalled()

      await user.click(screen.getByRole('button', { name: 'Tiếp tục' }))

      expect(onNext).not.toHaveBeenCalled()
      expect(scroll).toHaveBeenCalledExactlyOnceWith({ block: 'nearest' })
      expect(scroll.mock.contexts).toEqual([screen.getByRole('alert')])

      // Cuộn đi rồi bấm lần nữa: cuộn về dòng báo lần nữa.
      await user.click(screen.getByRole('button', { name: 'Tiếp tục' }))
      expect(scroll).toHaveBeenCalledTimes(2)
    } finally {
      delete (HTMLElement.prototype as Partial<HTMLElement>).scrollIntoView
    }
  })

  it('câu không có lời giải thích giữ cách xếp cũ', () => {
    const { container } = render(<Harness onAnswer={vi.fn()} />)

    expect(container.querySelector('.kiosk-choices')?.className).toBe('kiosk-choices')
    expect(screen.queryByText(/^Có \d+ lựa chọn/)).not.toBeInTheDocument()
  })
})

describe('Kiosk – ngôn ngữ theo câu trả lời (quyết định 107)', () => {
  it('mẫu chọn ngôn ngữ theo câu trả lời: chọn giá trị tiếng Anh thì chuyển sang tiếng Anh', async () => {
    const user = userEvent.setup()
    const onAnswer = vi.fn()
    // Giả lập: dùng câu tôn giáo làm câu chọn ngôn ngữ (mẫu thật dùng quốc tịch).
    const byAnswer = { ...template, definition: { ...definition, languageBy: { key: 'religion', english: ['none'] } } }
    render(<Harness onAnswer={onAnswer} kioskTemplate={byAnswer} />)

    // Quyết định 112: lựa chọn dẫn sang tiếng Anh ghi bằng tiếng Anh ngay trên màn hình tiếng Việt.
    expect(screen.getByRole('heading', { name: 'Tôn giáo' })).toBeInTheDocument()
    expect(screen.queryByRole('radio', { name: 'Không' })).not.toBeInTheDocument()
    await user.click(screen.getByRole('radio', { name: 'None' }))

    expect(onAnswer).toHaveBeenCalledWith('t-1', 'religion', 'none')
    expect(screen.getByRole('heading', { name: 'Religion' })).toBeInTheDocument()
    // Màn hình tiếng Anh: lựa chọn dẫn về tiếng Việt ghi bằng tiếng Việt.
    expect(screen.getByRole('radio', { name: 'Phật giáo' })).toBeInTheDocument()
    expect(screen.queryByRole('radio', { name: 'Buddhism' })).not.toBeInTheDocument()
  })
})

describe('Kiosk – chọn đáp án xong tự sang câu sau', () => {
  it('chọn một đáp án: tự sang câu sau một lần, không cần bấm Tiếp', async () => {
    const user = userEvent.setup()
    const onNext = vi.fn()
    render(<Harness onAnswer={vi.fn()} onNext={onNext} />)

    await user.click(screen.getByRole('radio', { name: 'Phật giáo' }))

    await waitFor(() => expect(onNext).toHaveBeenCalledTimes(1))
  })

  it('câu chọn nhiều đáp án: không tự sang câu sau', async () => {
    const user = userEvent.setup()
    const onNext = vi.fn()
    const multi: KioskTemplate = {
      ...template,
      definition: {
        title: 'Phiếu (giả lập)',
        signatures: { decision: 'none' },
        sections: [
          {
            blocks: [
              {
                type: 'multiChoice',
                key: 'symptoms',
                label: 'Triệu chứng',
                options: [
                  { value: 'fever', label: 'Sốt' },
                  { value: 'cough', label: 'Ho' },
                ],
              },
            ],
          },
        ],
      },
    }
    render(<Harness onAnswer={vi.fn()} onNext={onNext} kioskTemplate={multi} />)

    await user.click(screen.getByRole('button', { name: 'Sốt' }))
    await new Promise((resolve) => setTimeout(resolve, AUTO_NEXT_MS + 200))

    expect(onNext).not.toHaveBeenCalled()
  })
})

describe('Kiosk – cảnh báo khi nhập (quyết định 171)', () => {
  it('mã thẻ BHYT không đủ 12 ký tự: cảnh báo nhưng vẫn sang câu sau được', async () => {
    const user = userEvent.setup()
    const onNext = vi.fn()
    const card: KioskTemplate = {
      ...template,
      definition: {
        title: 'Phiếu (giả lập)',
        signatures: { decision: 'none' },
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
      },
    }
    render(
      <QuestionScreen
        templates={[card]}
        questions={kioskQuestions([card], new Set(), {})}
        index={0}
        answers={{ 't-1': { card: '123' } }}
        decisions={{}}
        prefilled={new Set()}
        onAnswer={vi.fn()}
        onDecision={vi.fn()}
        onNext={onNext}
        onBack={vi.fn()}
      />,
    )

    expect(screen.getByRole('status')).toHaveTextContent('Mã thẻ BHYT gõ thiếu ký tự.')
    await user.click(screen.getByRole('button', { name: 'Tiếp tục' }))
    expect(onNext).toHaveBeenCalled()
  })
})

describe('Kiosk – chọn trong danh sách (quyết định 172)', () => {
  const picking: KioskTemplate = {
    ...template,
    definition: {
      title: 'Phiếu (giả lập)',
      signatures: { decision: 'none' },
      sections: [{ blocks: [{ type: 'text', key: 'ethnicity', label: 'Dân tộc', required: true, choices: ['Kinh', 'Tày', 'Ê Đê'] }] }],
    },
  }

  function Picking({ onNext }: { onNext: (value: unknown) => void }) {
    const [answers, setAnswers] = useState<Record<string, Record<string, unknown>>>({})
    return (
      <QuestionScreen
        templates={[picking]}
        questions={kioskQuestions([picking], new Set(), answers)}
        index={0}
        answers={answers}
        decisions={{}}
        prefilled={new Set()}
        onAnswer={(_, key, value) => setAnswers({ 't-1': { [key]: value } })}
        onDecision={vi.fn()}
        onNext={() => onNext(answers['t-1']?.ethnicity)}
        onBack={vi.fn()}
      />
    )
  }

  it('Kinh chọn sẵn: bấm Tiếp tục là nhận Kinh', async () => {
    const user = userEvent.setup()
    const onNext = vi.fn()
    render(<Picking onNext={onNext} />)

    expect(screen.getByRole('radio', { name: '✓ Kinh' })).toBeChecked()
    expect(screen.queryByRole('radio', { name: 'Tày' })).not.toBeInTheDocument()
    await user.click(screen.getByRole('button', { name: 'Tiếp tục' }))

    await waitFor(() => expect(onNext).toHaveBeenCalledWith('Kinh'))
    expect(onNext).toHaveBeenCalledTimes(1)
  })

  it('bấm Khác: chưa chọn thì chưa sang câu sau, chọn trong danh sách thì tự sang', async () => {
    const user = userEvent.setup()
    const onNext = vi.fn()
    render(<Picking onNext={onNext} />)

    await user.click(screen.getByRole('radio', { name: 'Khác' }))
    await user.click(screen.getByRole('button', { name: 'Tiếp tục' }))
    expect(screen.getByRole('alert')).toBeInTheDocument()
    expect(onNext).not.toHaveBeenCalled()

    await user.click(screen.getByRole('radio', { name: 'Ê Đê' }))
    await waitFor(() => expect(onNext).toHaveBeenCalledWith('Ê Đê'), { timeout: AUTO_NEXT_MS + 2000 })
  })
})

describe('Kiosk – danh mục có ô tìm (quyết định 190)', () => {
  const listed: KioskTemplate = {
    ...template,
    definition: {
      title: 'Phiếu (giả lập)',
      signatures: { decision: 'none' },
      sections: [
        {
          blocks: [
            { type: 'text', key: 'occupation', label: 'Nghề nghiệp', required: true, searchList: true, choices: ['Công nhân', 'Bác Sĩ', 'Khác'] },
          ],
        },
      ],
    },
  }

  function Asking({ onNext }: { onNext: (value: unknown) => void }) {
    const [answers, setAnswers] = useState<Record<string, Record<string, unknown>>>({})
    return (
      <QuestionScreen
        templates={[listed]}
        questions={kioskQuestions([listed], new Set(), answers)}
        index={0}
        answers={answers}
        decisions={{}}
        prefilled={new Set()}
        onAnswer={(_, key, value) => setAnswers({ 't-1': { [key]: value } })}
        onDecision={vi.fn()}
        onNext={() => onNext(answers['t-1']?.occupation)}
        onBack={vi.fn()}
      />
    )
  }

  it('không chọn sẵn; chưa chọn thì chưa sang câu sau; tìm không dấu rồi chọn thì tự sang', async () => {
    const user = userEvent.setup()
    const onNext = vi.fn()
    render(<Asking onNext={onNext} />)

    expect(screen.getAllByRole('radio')).toHaveLength(3)
    screen.getAllByRole('radio').forEach((radio) => expect(radio).not.toBeChecked())
    await user.click(screen.getAllByRole('button', { name: 'Tiếp tục' })[0])
    expect(screen.getByRole('alert')).toHaveTextContent('Chọn trong danh sách')
    expect(onNext).not.toHaveBeenCalled()

    const search = screen.getByRole('textbox', { name: 'Gõ để tìm' })
    await user.type(search, 'zzz')
    expect(screen.getByRole('status')).toHaveTextContent('Không có trong danh sách')
    await user.clear(search)
    await user.type(search, 'bac si')
    expect(screen.queryByRole('radio', { name: 'Công nhân' })).not.toBeInTheDocument()
    await user.click(screen.getByRole('radio', { name: 'Bác Sĩ' }))
    await waitFor(() => expect(onNext).toHaveBeenCalledWith('Bác Sĩ'), { timeout: AUTO_NEXT_MS + 2000 })
  })
})

describe('Kiosk – nút trả lời ngay dưới câu hỏi (quyết định 173)', () => {
  it('câu chọn, câu xác nhận, câu Đồng ý không bị đẩy xuống đáy màn hình', () => {
    const all: KioskTemplate = {
      ...template,
      definition: {
        ...definition,
        signatures: {},
        sections: [{ blocks: [...definition.sections[0].blocks, { type: 'confirm', key: 'read', label: 'Tôi đã đọc' }] }],
      },
    }
    const questions = kioskQuestions([all], new Set(), {})
    expect(questions).toHaveLength(3)

    questions.forEach((_, index) => {
      const { container, unmount } = render(
        <QuestionScreen
          templates={[all]}
          questions={questions}
          index={index}
          answers={{}}
          decisions={{}}
          prefilled={new Set()}
          onAnswer={vi.fn()}
          onDecision={vi.fn()}
          onNext={vi.fn()}
          onBack={vi.fn()}
        />,
      )
      expect(container.querySelector('.kiosk-choices')).toBeInTheDocument()
      expect(container.querySelector('.kiosk-bottom')).not.toBeInTheDocument()
      unmount()
    })
  })
})

describe('Kiosk – giá trị điền sẵn (quyết định 174)', () => {
  const education: KioskTemplate = {
    ...template,
    definition: {
      title: 'Phiếu (giả lập)',
      signatures: { decision: 'none' },
      sections: [{ blocks: [{ type: 'text', key: 'education', label: 'Trình độ văn hóa', required: true, defaultValue: '12/12' }] }],
    },
  }

  function Education({ onNext }: { onNext: (value: unknown) => void }) {
    const [answers, setAnswers] = useState<Record<string, Record<string, unknown>>>({})
    return (
      <QuestionScreen
        templates={[education]}
        questions={kioskQuestions([education], new Set(), answers)}
        index={0}
        answers={answers}
        decisions={{}}
        prefilled={new Set()}
        onAnswer={(_, key, value) => setAnswers({ 't-1': { [key]: value } })}
        onDecision={vi.fn()}
        onNext={() => onNext(answers['t-1']?.education)}
        onBack={vi.fn()}
      />
    )
  }

  it('hiện sẵn 12/12, bấm Tiếp tục là nhận', async () => {
    const user = userEvent.setup()
    const onNext = vi.fn()
    render(<Education onNext={onNext} />)

    expect(screen.getByRole('textbox')).toHaveValue('12/12')
    await user.click(screen.getByRole('button', { name: 'Tiếp tục' }))
    await waitFor(() => expect(onNext).toHaveBeenCalledWith('12/12'))
    expect(onNext).toHaveBeenCalledTimes(1)
  })

  it('sửa được; xóa hết thì để trống và báo thiếu, không tự điền lại', async () => {
    const user = userEvent.setup()
    const onNext = vi.fn()
    render(<Education onNext={onNext} />)

    const input = screen.getByRole('textbox')
    await user.clear(input)
    expect(input).toHaveValue('')
    await user.click(screen.getByRole('button', { name: 'Tiếp tục' }))
    expect(screen.getByRole('alert')).toBeInTheDocument()
    expect(onNext).not.toHaveBeenCalled()

    await user.type(input, '9/12')
    await user.click(screen.getByRole('button', { name: 'Tiếp tục' }))
    await waitFor(() => expect(onNext).toHaveBeenCalledWith('9/12'))
  })
})
