/**
 * Gõ tiếng Việt trên bàn phím màn hình của kiosk: gõ Telex như bàn phím điện thoại (quyết định 161), hoặc gõ chữ (có sẵn phím ă â
 * đ ê ô ơ ư) rồi chạm phím dấu (sắc, huyền, hỏi, ngã, nặng). Dấu được đặt vào đúng nguyên âm của chữ cuối theo cách bỏ dấu truyền thống ("hòa", "thủy", "quả", "người").
 * Chạm lại đúng dấu đang có thì bỏ dấu. Dễ hơn gõ Telex với người lớn tuổi.
 */
export type Tone = 'sac' | 'huyen' | 'hoi' | 'nga' | 'nang'

export const TONES: { tone: Tone; label: string; ariaLabel: string }[] = [
  { tone: 'sac', label: 'sắc', ariaLabel: 'Dấu sắc' },
  { tone: 'huyen', label: 'huyền', ariaLabel: 'Dấu huyền' },
  { tone: 'hoi', label: 'hỏi', ariaLabel: 'Dấu hỏi' },
  { tone: 'nga', label: 'ngã', ariaLabel: 'Dấu ngã' },
  { tone: 'nang', label: 'nặng', ariaLabel: 'Dấu nặng' },
]

const TONE_MARK: Record<Tone, string> = {
  sac: '́',
  huyen: '̀',
  hoi: '̉',
  nga: '̃',
  nang: '̣',
}

const TONE_MARKS = /[̣̀́̃̉]/gu
/** Dấu mũ, dấu trăng, dấu móc (â ê ô, ă, ơ ư): nguyên âm mang các dấu này được ưu tiên đặt dấu thanh. */
const VOWEL_MODIFIERS = /[̛̂̆]/u
const VOWELS = new Set(['a', 'e', 'i', 'o', 'u', 'y'])

/** Tách một chữ (dạng NFD) thành từng ký tự gốc kèm các dấu đi theo nó. */
function letters(word: string): string[] {
  const result: string[] = []
  for (const char of word.normalize('NFD')) {
    if (/\p{M}/u.test(char) && result.length > 0) {
      result[result.length - 1] += char
    } else {
      result.push(char)
    }
  }
  return result
}

const baseOf = (letter: string) => letter[0].toLowerCase()

/** Vị trí nguyên âm nhận dấu thanh trong chữ, hoặc -1 nếu chữ không có nguyên âm. */
function toneTarget(parts: string[]): number {
  const vowelIndexes = parts.map((letter, index) => (VOWELS.has(baseOf(letter)) ? index : -1)).filter((index) => index >= 0)
  if (vowelIndexes.length === 0) {
    return -1
  }

  // Cụm nguyên âm liền nhau chứa nguyên âm cuối cùng.
  const last = vowelIndexes[vowelIndexes.length - 1]
  let first = last
  while (first > 0 && VOWELS.has(baseOf(parts[first - 1]))) {
    first--
  }

  // "qu", "gi" là phụ âm đầu: u/i không thuộc cụm nguyên âm (quả, giá) — trừ khi chỉ còn nguyên âm đó (gì).
  if (first === 1 && last > first) {
    const initial = baseOf(parts[0])
    const vowel = baseOf(parts[1])
    if ((initial === 'q' && vowel === 'u') || (initial === 'g' && vowel === 'i')) {
      first = 2
    }
  }

  const cluster = Array.from({ length: last - first + 1 }, (_, i) => first + i)
  const modified = cluster.filter((index) => VOWEL_MODIFIERS.test(parts[index]))
  if (modified.length > 0) {
    return modified[modified.length - 1]
  }
  if (last < parts.length - 1) {
    return last // Có phụ âm cuối: dấu ở nguyên âm cuối (toán, hoàng).
  }
  return cluster.length === 3 ? cluster[1] : cluster[0]
}

/** Đặt (hoặc bỏ, nếu chạm lại đúng dấu đang có) dấu thanh cho chữ cuối cùng của <paramref name="text"/>. */
export function applyTone(text: string, tone: Tone): string {
  const start = text.search(/\S+$/u)
  if (start < 0) {
    return text
  }

  const parts = letters(text.slice(start))
  const target = toneTarget(parts)
  if (target < 0) {
    return text
  }

  const hadSameTone = parts.some((letter) => letter.includes(TONE_MARK[tone]))
  const stripped = parts.map((letter) => letter.replace(TONE_MARKS, ''))
  if (!hadSameTone) {
    stripped[target] += TONE_MARK[tone]
  }
  return (text.slice(0, start) + stripped.join('')).normalize('NFC')
}

/** Ký tự kế tiếp mở đầu một từ. */
export const startsWord = (text: string): boolean => text.length === 0 || /\s$/u.test(text)

/** Ký tự kế tiếp mở đầu một câu (đầu ô, sau dấu chấm, hỏi, than và dấu cách): bàn phím tự viết hoa như điện thoại. */
export const startsSentence = (text: string): boolean => text.length === 0 || /[.!?]\s+$/u.test(text)

const TELEX_TONES: Record<string, Tone> = { s: 'sac', f: 'huyen', r: 'hoi', x: 'nga', j: 'nang' }
const HAT = '\u0302'
const BREVE = '\u0306'
const HORN = '\u031b'

const sortMarks = (letter: string) => letter.normalize('NFC').normalize('NFD')
const joined = (parts: string[]) => parts.join('').normalize('NFC')

/** Chữ thêm vào làm đổi chỗ đặt dấu thanh ("tóa" + "n" thành "toán"): đặt lại dấu đang có. */
function replaceTone(parts: string[]): string[] {
  const mark = Object.values(TONE_MARK).find((m) => parts.some((letter) => letter.includes(m)))
  if (!mark) {
    return parts
  }
  const plain = parts.map((letter) => letter.replace(TONE_MARKS, ''))
  const target = toneTarget(plain)
  if (target >= 0) {
    plain[target] = sortMarks(plain[target] + mark)
  }
  return plain
}

/** Vị trí chữ o trong cặp "ưo" (chưa thành "ươ"), hoặc -1. Tiếng Việt không có vần "ưo". */
const halfHorned = (parts: string[]) =>
  parts.findIndex(
    (letter, i) => i > 0 && baseOf(letter) === 'o' && !VOWEL_MODIFIERS.test(letter) && baseOf(parts[i - 1]) === 'u' && parts[i - 1].includes(HORN),
  )

/** Phím w: ă, ơ, ư, và "uo" thành "ươ"; null khi không có nguyên âm để thêm dấu. Gõ lại w thì bỏ dấu, thêm chữ w. */
function telexHorn(parts: string[], key: string): string[] | null {
  const half = halfHorned(parts)
  if (half >= 0) {
    parts[half] = sortMarks(parts[half] + HORN) // "nguwow": w thứ hai hoàn tất "ươ".
    return parts
  }
  const marked = parts.findIndex((letter) => letter.includes(HORN) || letter.includes(BREVE))
  if (marked >= 0) {
    return [...parts.map((letter) => letter.replaceAll(HORN, '').replaceAll(BREVE, '')), key]
  }
  const free = (index: number, base: string) => baseOf(parts[index] ?? ' ') === base && !parts[index].includes(HAT)
  const add = (index: number, mark: string) => {
    parts[index] = sortMarks(parts[index] + mark)
  }
  for (let i = parts.length - 1; i >= 0; i--) {
    const afterQ = i > 1 && baseOf(parts[i - 2]) === 'q'
    if (free(i, 'o')) {
      add(i, HORN)
      if (i > 0 && free(i - 1, 'u') && !afterQ) {
        add(i - 1, HORN)
      }
      return parts
    }
    if (free(i, 'a')) {
      // "mua" + w là "mưa"; "qua" + w là "quă", "xoa" + w là "xoă".
      if (i > 0 && i === parts.length - 1 && free(i - 1, 'u') && !afterQ) {
        add(i - 1, HORN)
      } else {
        add(i, BREVE)
      }
      return parts
    }
    if (free(i, 'u') && !(i > 0 && baseOf(parts[i - 1]) === 'q')) {
      add(i, HORN)
      return parts
    }
  }
  return null
}

/**
 * Gõ một chữ theo kiểu Telex của bàn phím điện thoại: aa ee oo dd, w, và s f r x j (dấu), z (bỏ dấu) cho chữ cuối. Gõ lặp lại phím
 * vừa tạo dấu thì bỏ dấu và giữ chữ đó ("ass" thành "as"). Chữ có số hay ký hiệu ("5A/3") thì không đổi. `char` đã viết hoa hoặc thường.
 */
export function typeTelex(text: string, char: string): string {
  const start = text.search(/[\p{L}\p{M}]+$/u)
  if (start < 0 || (start > 0 && !/\s/u.test(text[start - 1])) || !/^\p{L}$/u.test(char)) {
    return text + char
  }

  const head = text.slice(0, start)
  const word = text.slice(start)
  const key = char.toLowerCase()
  const parts = letters(word)
  const last = parts[parts.length - 1]

  const tone = TELEX_TONES[key]
  if (tone && toneTarget(parts) >= 0) {
    const repeated = parts.some((letter) => letter.includes(TONE_MARK[tone]))
    return head + applyTone(word, tone) + (repeated ? char : '')
  }
  if (key === 'z' && parts.some((letter) => letter.search(TONE_MARKS) >= 0)) {
    return head + joined(parts.map((letter) => letter.replace(TONE_MARKS, '')))
  }
  if (key === 'd' && (last === 'd' || last === 'D')) {
    return head + word.slice(0, -1) + (last === 'D' ? 'Đ' : 'đ')
  }
  if (key === 'd' && (last === 'đ' || last === 'Đ')) {
    return head + word.slice(0, -1) + (last === 'Đ' ? 'D' : 'd') + char
  }
  if ((key === 'a' || key === 'e' || key === 'o') && baseOf(last) === key) {
    if (last.includes(HAT)) {
      return head + joined([...parts.slice(0, -1), last.replace(HAT, ''), char])
    }
    if (!last.includes(BREVE) && !last.includes(HORN)) {
      return head + joined(replaceTone([...parts.slice(0, -1), sortMarks(last + HAT)]))
    }
  }
  if (key === 'w') {
    const horned = telexHorn([...parts], char)
    return head + (horned ? joined(replaceTone(horned)) : word + (char === 'W' ? 'Ư' : 'ư'))
  }
  const half = halfHorned(parts)
  if (half >= 0) {
    parts[half] = sortMarks(parts[half] + HORN) // "nuwoc" cũng thành "nươc".
  }
  return head + joined(replaceTone([...parts, ...letters(char)]))
}

/** Thêm một ký tự; <paramref name="capitalizeWords"/>: viết hoa chữ cái đầu mỗi từ (họ tên, địa chỉ). */
export function appendChar(text: string, char: string, capitalizeWords = false): string {
  if (char === ' ') {
    return text.length === 0 || text.endsWith(' ') ? text : text + ' '
  }
  return text + (capitalizeWords && startsWord(text) ? char.toLocaleUpperCase('vi') : char)
}

/**
 * Chữ gõ bằng bàn phím của máy (quyết định 128), chuẩn hóa khi xong ô chứ không sửa theo từng phím (bộ gõ tiếng Việt của máy
 * đang ghép chữ thì sửa giữa chừng làm lặp, mất chữ): dựng sẵn dấu (NFC), bỏ dấu cách thừa; <paramref name="capitalizeWords"/>:
 * viết hoa chữ cái đầu mỗi từ như bàn phím của kiosk.
 */
export function tidyText(text: string, capitalizeWords = false): string {
  const tidy = text.normalize('NFC').replace(/\s+/gu, ' ').trim()
  return capitalizeWords
    ? tidy.replace(/(^|\s)(\p{Ll})/gu, (_, space: string, letter: string) => space + letter.toLocaleUpperCase('vi'))
    : tidy
}

/** Xóa ký tự cuối (cả chữ có dấu). */
export function backspace(text: string): string {
  return Array.from(text.normalize('NFC')).slice(0, -1).join('')
}
