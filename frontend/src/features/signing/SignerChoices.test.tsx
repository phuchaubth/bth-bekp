import { render, screen } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { describe, expect, it, vi } from 'vitest'
import type { TemplateDefinition } from '../../api/consentTemplates'
import { SignerChoices } from './SignerChoices'

function choices(labels: string[]): TemplateDefinition {
  return {
    title: 'Phiếu (giả lập)',
    sections: [
      {
        blocks: [
          {
            type: 'choice',
            key: 'scheme',
            label: 'Chế độ khám',
            signerChoice: true,
            options: labels.map((label, i) => ({ value: `v${i}`, label })),
          },
        ],
      },
    ],
  }
}

function option(labels: string[], label: string) {
  render(<SignerChoices definition={choices(labels)} values={{}} onChange={() => {}} />)
  return screen.getByText(label).closest('.ant-radio-button-wrapper')
}

describe('SignerChoices', () => {
  it('lựa chọn dài xuống dòng được, không tràn màn hình điện thoại (quyết định 170)', () => {
    const long = 'Khám theo yêu cầu (không có thẻ BHYT)'
    expect(option(['Khám Bảo hiểm y tế', long], long)).toHaveStyle({ whiteSpace: 'normal', height: 'auto' })
  })

  it('lựa chọn ngắn giữ kiểu nút cũ', () => {
    expect(option(['Có', 'Không'], 'Có')).not.toHaveStyle({ height: 'auto' })
  })

  it('lời giải thích nằm trong nút chọn, tên lựa chọn vẫn ngắn (quyết định 203)', async () => {
    const user = userEvent.setup()
    const definition = choices(['Khám BHYT', 'Khám tự trả'])
    const options = definition.sections[0].blocks[0].options!
    options[0] = { ...options[0], mark: '(**)', note: 'Người bệnh trả phần cùng chi trả (Co-payment)' }
    const onChange = vi.fn()
    render(<SignerChoices definition={definition} values={{}} onChange={onChange} />)

    const noted = screen.getByRole('radio', { name: 'Khám BHYT' })
    expect(noted).toHaveAccessibleDescription('Người bệnh trả phần cùng chi trả (Co-payment)')
    expect(screen.getByRole('radio', { name: 'Khám tự trả' })).not.toHaveAttribute('aria-describedby')
    expect(screen.queryByText('(**)')).not.toBeInTheDocument()
    // Các nút xếp dọc, chữ xuống dòng được.
    const button = noted.closest('.ant-radio-button-wrapper')
    expect(button).toHaveStyle({ whiteSpace: 'normal', height: 'auto' })
    expect(button).toContainElement(screen.getByText(/Người bệnh trả phần cùng chi trả/))
    expect(getComputedStyle(screen.getByRole('radiogroup')).flexDirection).toBe('column')

    await user.click(screen.getByText(/Người bệnh trả phần cùng chi trả/))
    expect(onChange).toHaveBeenCalledWith('scheme', 'v0')
  })

  it('đổi sang tiếng Anh thì lời giải thích cũng bằng tiếng Anh', () => {
    const definition = choices(['Khám BHYT'])
    definition.sections[0].blocks[0].options![0].note = 'Ghi chú tiếng Việt'
    const english = { ...choices(['Insurance']), language: 'en' as const }
    english.sections[0].blocks[0].options![0].note = 'English note'
    render(<SignerChoices definition={{ ...definition, english }} values={{}} onChange={() => {}} language="en" />)

    expect(screen.getByRole('radio', { name: 'Insurance' })).toHaveAccessibleDescription('English note')
  })
})
