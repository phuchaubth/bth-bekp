import { render, screen } from '@testing-library/react'
import { describe, expect, it } from 'vitest'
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
    const long = 'Khám theo yêu cầu (không sử dụng thẻ BHYT)'
    expect(option(['Khám Bảo hiểm y tế', long], long)).toHaveStyle({ whiteSpace: 'normal', height: 'auto' })
  })

  it('lựa chọn ngắn giữ kiểu nút cũ', () => {
    expect(option(['Có', 'Không'], 'Có')).not.toHaveStyle({ height: 'auto' })
  })
})
