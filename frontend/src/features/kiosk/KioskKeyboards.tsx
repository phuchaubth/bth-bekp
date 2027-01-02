import { useState, type ReactNode } from 'react'
import { appendChar, applyTone, backspace, startsSentence, startsWord, TONES, typeTelex } from './vietnameseInput'

/** Hình phím xóa lùi và phím viết hoa như bàn phím điện thoại (vẽ sẵn, không phụ thuộc phông chữ của máy). */
const EraseIcon = () => (
  <svg viewBox="0 0 24 24" className="kiosk-key-icon" aria-hidden="true">
    <path d="M9 5h11a2 2 0 0 1 2 2v10a2 2 0 0 1-2 2H9l-7-7z M12 9l6 6 M18 9l-6 6" />
  </svg>
)
const ShiftIcon = () => (
  <svg viewBox="0 0 24 24" className="kiosk-key-icon" aria-hidden="true">
    <path d="M12 3l9 9h-5v8H8v-8H3z" />
  </svg>
)

interface NumberPadProps {
  /** Chạm một chữ số (hoặc một phím ký hiệu). */
  onDigit: (digit: string) => void
  onBackspace: () => void
  /** Phím góc trái dưới, ví dụ "Ô tiếp" hoặc "Xóa hết". */
  extraKey?: { label: string; onPress: () => void }
  /** Phím ký hiệu thêm (tối đa hai), ví dụ "/" cho huyết áp 120/80, "," cho số thập phân 37,5. */
  symbols?: readonly string[]
}

/**
 * Bàn phím số lớn (mã y tế, số CCCD, ngày sinh, số điện thoại, chỉ số sinh tồn), xếp như bàn phím số của điện thoại: phím
 * xóa ở góc phải dưới. Có phím ký hiệu thì phím tiếp tục nằm riêng một hàng.
 */
export function NumberPad({ onDigit, onBackspace, extraKey, symbols = [] }: NumberPadProps) {
  const digits = ['1', '2', '3', '4', '5', '6', '7', '8', '9'].map((digit) => (
    <button key={digit} type="button" onClick={() => onDigit(digit)}>
      {digit}
    </button>
  ))
  const erase = (
    <button key="erase" type="button" className="fn" aria-label="Xóa một số" onClick={onBackspace}>
      <EraseIcon />
    </button>
  )
  const zero = (
    <button key="0" type="button" onClick={() => onDigit('0')}>
      0
    </button>
  )
  const symbol = (value: string) => (
    <button key={value} type="button" className="symbol" onClick={() => onDigit(value)}>
      {value}
    </button>
  )
  if (symbols.length === 0) {
    return (
      <div className="kiosk-keypad" role="group" aria-label="Bàn phím số">
        {digits}
        {extraKey ? (
          <button type="button" className="fn" onClick={extraKey.onPress}>
            {extraKey.label}
          </button>
        ) : (
          <span />
        )}
        {zero}
        {erase}
      </div>
    )
  }
  const [first, second] = symbols
  return (
    <div className="kiosk-keypad" role="group" aria-label="Bàn phím số">
      {digits}
      {symbol(first)}
      {zero}
      {second ? symbol(second) : erase}
      {extraKey ? (
        <button type="button" className="fn" style={{ gridColumn: `span ${second ? 2 : 3}` }} onClick={extraKey.onPress}>
          {extraKey.label}
        </button>
      ) : second ? (
        <span style={{ gridColumn: 'span 2' }} />
      ) : null}
      {second ? erase : null}
    </div>
  )
}

interface KeySpec {
  label: string
  icon?: ReactNode
  /** Phím bật/tắt (viết hoa): đang bật hay không. */
  pressed?: boolean
  ariaLabel?: string
  className?: string
  /** Bề rộng tính theo nửa phím chữ (một hàng rộng 20). */
  span?: number
  onPress: () => void
}

/** Khoảng trống trên hàng phím, tính theo nửa phím chữ. */
type RowItem = KeySpec | number

interface TextKeyboardProps {
  value: string
  onChange: (value: string) => void
  /** <c>text</c>: chữ tiếng Việt có phím dấu; <c>code</c>: mã y tế (chữ in hoa không dấu và số). */
  variant?: 'text' | 'code'
  /** Viết hoa chữ cái đầu mỗi từ (họ tên, địa chỉ). */
  capitalizeWords?: boolean
  maxLength?: number
  /** Phím xanh cuối bàn phím, ví dụ "Ô tiếp ›" hoặc "Xong". */
  doneLabel?: string
  onDone?: () => void
  /** Tạm khóa mọi phím (ví dụ đang lấy dấu vân tay, quyết định 130). */
  disabled?: boolean
}

/**
 * Bàn phím màn hình cho kiosk, xếp như bàn phím điện thoại (quyết định 161): ba hàng chữ so le, phím viết hoa, phím xóa, phím 123,
 * dấu cách. Gõ dấu tiếng Việt bằng Telex như trên điện thoại, hoặc chạm hàng phím dấu ở trên cùng (người không quen Telex).
 * Ô nhập đi kèm vẫn gõ được bằng bàn phím rời.
 */
export function TextKeyboard({
  value,
  onChange,
  variant = 'text',
  capitalizeWords = false,
  maxLength,
  doneLabel,
  onDone,
  disabled,
}: TextKeyboardProps) {
  const [symbols, setSymbols] = useState(false)
  /** Phím viết hoa vừa chạm: đổi ngược cho đúng một chữ kế tiếp; null là tự động (đầu câu, đầu mỗi từ của họ tên, địa chỉ). */
  const [shift, setShift] = useState<boolean | null>(null)
  const upper = variant === 'code' || (shift ?? (capitalizeWords ? startsWord(value) : startsSentence(value)))
  const set = (next: string) => {
    setShift(null)
    onChange(maxLength ? Array.from(next).slice(0, maxLength).join('') : next)
  }

  const cased = (c: string) => (upper ? c.toLocaleUpperCase('vi') : c)
  const letter = (c: string, className?: string): KeySpec => ({
    label: cased(c),
    ariaLabel: c,
    className,
    onPress: () => set(variant === 'code' ? value + cased(c) : typeTelex(value, cased(c))),
  })
  const sign = (c: string, span = 2, className?: string): KeySpec => ({
    label: c,
    className,
    span,
    onPress: () => set(variant === 'code' ? value + c : appendChar(value, c)),
  })
  const letters = (row: string) => [...row].map((c) => letter(c))
  const signs = (row: string) => [...row].map((c) => sign(c))
  const erase: KeySpec = {
    label: 'Xóa',
    icon: <EraseIcon />,
    ariaLabel: 'Xóa một chữ',
    className: 'fn',
    span: 3,
    onPress: () => set(backspace(value)),
  }
  const done = (span: number): KeySpec[] =>
    onDone ? [{ label: doneLabel ?? 'Xong', className: 'go', span, onPress: onDone }] : []
  const bottom = (mode: KeySpec): RowItem[] => [
    mode,
    sign(','),
    { label: 'Dấu cách', className: 'space', span: onDone ? 8 : 13, onPress: () => set(appendChar(value, ' ')) },
    sign('.'),
    ...done(5),
  ]

  let rows: RowItem[][]
  if (variant === 'code') {
    rows = [
      signs('1234567890'),
      letters('qwertyuiop'),
      [1, ...letters('asdfghjkl'), 1],
      [sign('-', 3, 'fn'), ...letters('zxcvbnm'), erase],
      ...(onDone ? [done(20)] : []),
    ]
  } else if (symbols) {
    rows = [
      signs('1234567890'),
      signs('-/:;()#+@&'),
      [3, ...signs('?!\'"%*_'), erase],
      bottom({ label: 'ABC', ariaLabel: 'Trở lại bàn phím chữ', className: 'fn', span: 3, onPress: () => setSymbols(false) }),
    ]
  } else {
    rows = [
      letters('qwertyuiop'),
      [1, ...letters('asdfghjkl'), 1],
      [
        {
          label: 'Viết hoa',
          icon: <ShiftIcon />,
          ariaLabel: 'Viết hoa',
          pressed: upper,
          className: 'fn shift',
          span: 3,
          onPress: () => setShift(!upper),
        },
        ...letters('zxcvbnm'),
        erase,
      ],
      bottom({ label: '123', ariaLabel: 'Chuyển sang số và ký hiệu', className: 'fn', span: 3, onPress: () => setSymbols(true) }),
    ]
  }

  const accents: KeySpec[] = [
    ...[...'ăâđêôơư'].map((c) => letter(c, 'vn')),
    ...TONES.map(({ tone, label, ariaLabel }) => ({
      label,
      ariaLabel,
      className: 'tone',
      onPress: () => set(applyTone(value, tone)),
    })),
  ]

  const button = (key: KeySpec, span?: number) => (
    <button
      key={key.ariaLabel ?? key.label}
      type="button"
      className={`kiosk-key ${key.className ?? ''}`}
      aria-label={key.ariaLabel}
      aria-pressed={key.pressed}
      style={span ? { gridColumn: `span ${span}` } : undefined}
      disabled={disabled}
      onClick={key.onPress}
    >
      {key.icon ?? key.label}
    </button>
  )

  return (
    <div className="kiosk-keyboard" role="group" aria-label={variant === 'code' ? 'Bàn phím nhập mã' : 'Bàn phím tiếng Việt'}>
      {variant === 'text' && <div className="kiosk-keyboard-accents">{accents.map((key) => button(key))}</div>}
      {rows.map((row, index) => (
        <div key={index} className="kiosk-keyboard-row">
          {row.map((item, position) =>
            typeof item === 'number' ? (
              <span key={`gap-${position}`} style={{ gridColumn: `span ${item}` }} />
            ) : (
              button(item, item.span ?? 2)
            ),
          )}
        </div>
      ))}
    </div>
  )
}
