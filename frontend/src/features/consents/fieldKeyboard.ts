import type { TemplateBlock } from '../../api/consentTemplates'

/**
 * Bàn phím hợp với một ô chữ của mẫu phiếu, đoán từ định dạng (pattern) của ô:
 * - `number`: ô chỉ nhận số (mạch, nhiệt độ, huyết áp, cân nặng, số điện thoại…), kèm các phím ký hiệu ô cần: "/" cho huyết áp
 *   120/80, "," cho số thập phân 37,5;
 * - `code`: ô nhận chữ in hoa không dấu và số (số thẻ BHYT "GD4790000000125");
 * - `text`: còn lại (chữ tiếng Việt).
 */
export interface FieldKeyboard {
  kind: 'number' | 'code' | 'text'
  /** Phím ký hiệu thêm trên bàn phím số. */
  symbols: string[]
}

const TEXT: FieldKeyboard = { kind: 'text', symbols: [] }
const CODE: FieldKeyboard = { kind: 'code', symbols: [] }

/** Số mẫu từ 1 đến 20 chữ số, bắt đầu bằng 1 hoặc 0 (số điện thoại 09…). */
const DIGIT_SAMPLES = Array.from({ length: 20 }, (_, i) => ['1'.repeat(i + 1), `0${'1'.repeat(i)}`]).flat()

/** Ký hiệu có thể thêm: gạch chéo (huyết áp), dấu thập phân (phẩy theo cách viết Việt Nam, hoặc chấm). */
const SYMBOLS = ['/', ',', '.'] as const

/** Số mẫu ngắn có ký hiệu ở giữa (11/11, 37,5…): ngắn để không nhầm dấu chấm, gạch trong số điện thoại là dấu thập phân. */
const symbolSamples = (symbol: string) =>
  [1, 2, 3].flatMap((before) => [1, 2, 3].map((after) => `${'1'.repeat(before)}${symbol}${'1'.repeat(after)}`))

export function fieldKeyboard(block: TemplateBlock): FieldKeyboard {
  if (block.type !== 'text' || !block.pattern) {
    return TEXT
  }
  let pattern: RegExp
  try {
    pattern = new RegExp(block.pattern, 'u')
  } catch {
    return TEXT
  }
  if (pattern.test('Nguyễn')) {
    return TEXT
  }
  const accepted = SYMBOLS.filter((symbol) => symbolSamples(symbol).some((sample) => pattern.test(sample)))
  // Một phím thập phân là đủ: dấu phẩy nếu ô nhận, không thì dấu chấm.
  const symbols = accepted.includes(',') ? accepted.filter((symbol) => symbol !== '.') : accepted
  const samples = [
    ...DIGIT_SAMPLES.filter((sample) => pattern.test(sample)),
    ...symbols.flatMap((symbol) => symbolSamples(symbol).filter((sample) => pattern.test(sample))),
  ]
  if (samples.length === 0) {
    return CODE
  }
  // Ô nhận cả chữ cái ở chỗ chữ số (mã gồm chữ và số) thì cần bàn phím mã.
  const takesLetters = samples.some((sample) =>
    ['A', 'a'].some((letter) => pattern.test(letter + sample.slice(1)) || pattern.test(sample.slice(0, -1) + letter)),
  )
  return takesLetters ? CODE : { kind: 'number', symbols }
}

/**
 * Bàn phím của máy tính bảng, điện thoại (bàn phím hệ điều hành) cho ô chữ: ô chỉ nhận số thì bàn phím số, có số thập phân thì
 * bàn phím số có dấu thập phân. Ô cần "/" (huyết áp) để bàn phím thường vì bàn phím số của nhiều máy không có "/".
 */
export function fieldInputMode(block: TemplateBlock): 'numeric' | 'decimal' | undefined {
  const keyboard = fieldKeyboard(block)
  if (keyboard.kind !== 'number' || keyboard.symbols.includes('/')) {
    return undefined
  }
  return keyboard.symbols.length > 0 ? 'decimal' : 'numeric'
}
