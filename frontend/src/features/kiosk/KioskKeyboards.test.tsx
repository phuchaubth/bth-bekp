import { render, screen, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { useState } from 'react'
import { describe, expect, it, vi } from 'vitest'
import { NumberPad } from './KioskKeyboards'

/** Ô số trên kiosk: giữ chữ đã gõ như màn hình câu hỏi. */
function NumberField({ symbols, onNext }: { symbols?: string[]; onNext: () => void }) {
  const [value, setValue] = useState('')
  return (
    <>
      <output aria-label="Đã nhập">{value}</output>
      <NumberPad
        symbols={symbols}
        onDigit={(digit) => setValue((v) => v + digit)}
        onBackspace={() => setValue((v) => v.slice(0, -1))}
        extraKey={{ label: 'Tiếp tục', onPress: onNext }}
      />
    </>
  )
}

describe('Bàn phím số của kiosk', () => {
  it('ô huyết áp có phím "/": gõ 120/80', async () => {
    const user = userEvent.setup()
    const next = vi.fn()
    render(<NumberField symbols={['/']} onNext={next} />)
    const pad = screen.getByRole('group', { name: 'Bàn phím số' })
    for (const key of ['1', '2', '0', '/', '8', '0']) {
      await user.click(within(pad).getByRole('button', { name: key }))
    }
    expect(screen.getByLabelText('Đã nhập')).toHaveTextContent('120/80')
    await user.click(within(pad).getByRole('button', { name: 'Xóa một số' }))
    expect(screen.getByLabelText('Đã nhập')).toHaveTextContent('120/8')
    // Không có chữ cái, không có dấu phẩy.
    expect(within(pad).queryByRole('button', { name: ',' })).not.toBeInTheDocument()
    expect(within(pad).queryByRole('button', { name: 'A' })).not.toBeInTheDocument()
    await user.click(within(pad).getByRole('button', { name: 'Tiếp tục' }))
    expect(next).toHaveBeenCalledOnce()
  })

  it('ô số thập phân có phím ","; ô chỉ nhận số nguyên giữ bàn phím số như cũ (không có phím ký hiệu)', async () => {
    const user = userEvent.setup()
    const { unmount } = render(<NumberField symbols={[',']} onNext={vi.fn()} />)
    for (const key of ['3', '7', ',', '5']) {
      await user.click(screen.getByRole('button', { name: key }))
    }
    expect(screen.getByLabelText('Đã nhập')).toHaveTextContent('37,5')
    unmount()

    render(<NumberField onNext={vi.fn()} />)
    const pad = screen.getByRole('group', { name: 'Bàn phím số' })
    expect(within(pad).getAllByRole('button').map((b) => b.textContent)).toEqual([
      '1', '2', '3', '4', '5', '6', '7', '8', '9', 'Xóa', '0', 'Tiếp tục',
    ])
  })
})
