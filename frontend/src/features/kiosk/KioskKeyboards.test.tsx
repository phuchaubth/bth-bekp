import { render, screen, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { useState } from 'react'
import { describe, expect, it, vi } from 'vitest'
import { NumberPad, TextKeyboard } from './KioskKeyboards'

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
      '1', '2', '3', '4', '5', '6', '7', '8', '9', 'Tiếp tục', '0', '',
    ])
    // Phím xóa ở góc phải dưới như bàn phím số của điện thoại.
    expect(within(pad).getAllByRole('button').at(-1)).toHaveAccessibleName('Xóa một số')
  })
})

/** Ô chữ trên kiosk. */
function TextField(props: { capitalizeWords?: boolean; variant?: 'text' | 'code'; onDone?: () => void }) {
  const [value, setValue] = useState('')
  return (
    <>
      <output aria-label="Đã nhập">{value}</output>
      <TextKeyboard value={value} onChange={setValue} {...props} />
    </>
  )
}

describe('Bàn phím chữ của kiosk giống bàn phím điện thoại', () => {
  const tap = async (user: ReturnType<typeof userEvent.setup>, ...keys: string[]) => {
    for (const key of keys) {
      await user.click(screen.getByRole('button', { name: key }))
    }
  }
  const typed = () => screen.getByLabelText('Đã nhập').textContent

  it('gõ Telex, tự viết hoa đầu mỗi từ; phím chữ hiện đúng chữ hoa, chữ thường', async () => {
    const user = userEvent.setup()
    render(<TextField capitalizeWords />)
    expect(screen.getByRole('button', { name: 'q' })).toHaveTextContent('Q')
    expect(screen.getByRole('button', { name: 'Viết hoa' })).toHaveAttribute('aria-pressed', 'true')
    await tap(user, 'n')
    expect(screen.getByRole('button', { name: 'q' })).toHaveTextContent('q')
    await tap(user, ...'guyeenx', 'Dấu cách', ...'vawn')
    expect(typed()).toBe('Nguyễn Văn')
  })

  it('không quen Telex: chạm hàng phím dấu', async () => {
    const user = userEvent.setup()
    render(<TextField capitalizeWords />)
    await tap(user, 't', 'r', 'â', 'n', 'Dấu huyền')
    expect(typed()).toBe('Trần')
  })

  it('phím viết hoa đổi đúng một chữ; phím xóa; phím 123 và ABC', async () => {
    const user = userEvent.setup()
    render(<TextField />)
    await tap(user, 'a', 'b', 'Viết hoa', 'c', 'n')
    expect(typed()).toBe('AbCn')
    await tap(user, 'Xóa một chữ', 'Chuyển sang số và ký hiệu', '1', '/', '2', 'Trở lại bàn phím chữ', '.', 'Dấu cách', 'k')
    expect(typed()).toBe('AbC1/2. K')
  })

  it('bàn phím mã: chữ in hoa và số, không bỏ dấu; phím xanh gọi tiếp tục', async () => {
    const user = userEvent.setup()
    const done = vi.fn()
    render(<TextField variant="code" onDone={done} />)
    await tap(user, 'g', 'd', 'd', 'a', 's', '4', '-', '7')
    expect(typed()).toBe('GDDAS4-7')
    expect(screen.queryByRole('button', { name: 'Dấu sắc' })).not.toBeInTheDocument()
    await tap(user, 'Xong')
    expect(done).toHaveBeenCalledOnce()
  })
})
