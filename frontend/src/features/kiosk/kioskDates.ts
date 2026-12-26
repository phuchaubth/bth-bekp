/**
 * Ngày sinh nhập trên bàn phím số của kiosk: tối đa 8 chữ số theo thứ tự ngày, tháng, năm (ddMMyyyy), hiện dạng
 * "12/03/1985" (chỗ chưa nhập là gạch dưới).
 */
export const DATE_DIGITS = 8

export function formatDateDigits(digits: string): string {
  const padded = digits.padEnd(DATE_DIGITS, '_')
  return `${padded.slice(0, 2)}/${padded.slice(2, 4)}/${padded.slice(4)}`
}

/** Chữ mờ trong ô ngày còn trống khi gõ bằng bàn phím của máy (quyết định 128). */
export const TYPED_DATE_PLACEHOLDER = 'ngày/tháng/năm'

/**
 * Ngày gõ bằng bàn phím của máy (quyết định 128): hiện đúng phần đã gõ ("12/03/19"), không có gạch dưới, để phím xóa của máy
 * xóa được từng chữ số. Không thêm dấu "/" ở cuối: phím xóa xóa dấu đó thì ô lại hiện như cũ.
 */
export function formatTypedDate(digits: string): string {
  return [digits.slice(0, 2), digits.slice(2, 4), digits.slice(4, DATE_DIGITS)].filter(Boolean).join('/')
}

/**
 * Chữ số ngày, tháng, năm (ddMMyyyy) từ ô gõ bằng bàn phím của máy: bỏ ký tự không phải chữ số; ngày hoặc tháng một chữ số mà
 * gõ dấu ngăn ngay sau ("1/3/1985", "1.3.1985") thì thêm số 0 ở trước.
 */
export function dateDigitsFromText(text: string): string {
  const parts = text.split(/\D+/)
  let digits = ''
  parts.forEach((part, index) => {
    const closed = index < parts.length - 1
    digits += closed && part.length === 1 && (digits.length === 0 || digits.length === 2) ? `0${part}` : part
  })
  return digits.slice(0, DATE_DIGITS)
}

/**
 * Một lần sửa ô ngày gõ bằng bàn phím của máy: `text`, `caret` là chữ trong ô và vị trí con trỏ ngay sau khi máy sửa,
 * `previous` là các chữ số trước khi sửa. Trả về chữ số mới và số chữ số đứng trước con trỏ (để đặt lại con trỏ đúng chỗ).
 * - Gõ, xóa ở cuối ô: như dateDigitsFromText (gõ "1/3/" thành 01/03).
 * - Sửa giữa ô: chỉ giữ chữ số, không thêm số 0. Xóa số 2 của "12/03/1985" không được biến thành ngày 01/03/1985 khác hẳn.
 * - Phím xóa chỉ xóa dấu "/" tự thêm: xóa luôn chữ số trước dấu đó (phím Delete của bàn phím rời: chữ số sau).
 * - Gõ thêm vào ngày đã đủ 8 chữ số: chữ số mới thay chữ số ngay sau nó.
 */
export function typedDateEdit(text: string, caret: number, previous: string, forward = false): { digits: string; caret: number } {
  if (caret >= text.length) {
    const digits = dateDigitsFromText(text)
    return { digits, caret: digits.length }
  }
  const before = text.slice(0, caret).replace(/\D/g, '')
  const after = text.slice(caret).replace(/\D/g, '')
  if (before + after === previous && text.length < formatTypedDate(previous).length) {
    return forward
      ? { digits: before + after.slice(1), caret: before.length }
      : { digits: before.slice(0, -1) + after, caret: Math.max(before.length - 1, 0) }
  }
  const kept = after.slice(Math.max(before.length + after.length - DATE_DIGITS, 0))
  return { digits: (before + kept).slice(0, DATE_DIGITS), caret: Math.min(before.length, DATE_DIGITS) }
}

/** Vị trí con trỏ trong ô ngày (formatTypedDate) sau `count` chữ số đầu: dấu "/" đứng trước chữ số thứ 3 và thứ 5. */
export function typedDateCaret(count: number): number {
  return count + (count > 2 ? 1 : 0) + (count > 4 ? 1 : 0)
}

/** ddMMyyyy → yyyy-MM-dd nếu là ngày có thật, ngược lại null. */
export function dateDigitsToIso(digits: string): string | null {
  if (!/^\d{8}$/.test(digits)) {
    return null
  }
  const day = Number(digits.slice(0, 2))
  const month = Number(digits.slice(2, 4))
  const year = Number(digits.slice(4))
  const date = new Date(Date.UTC(year, month - 1, day))
  if (date.getUTCFullYear() !== year || date.getUTCMonth() !== month - 1 || date.getUTCDate() !== day) {
    return null
  }
  return `${digits.slice(4)}-${digits.slice(2, 4)}-${digits.slice(0, 2)}`
}

/** yyyy-MM-dd hôm nay theo giờ Việt Nam (UTC+7). */
export function todayIso(now: Date = new Date()): string {
  return new Date(now.getTime() + 7 * 60 * 60 * 1000).toISOString().slice(0, 10)
}

/** Ngày sinh hợp lệ: ngày có thật, từ năm 1900 đến hôm nay. Trả về lỗi hoặc null. */
export function birthDateError(digits: string, now: Date = new Date()): string | null {
  if (digits.length < DATE_DIGITS) {
    return 'Vui lòng nhập đủ ngày, tháng, năm sinh.'
  }
  const iso = dateDigitsToIso(digits)
  if (!iso || iso < '1900-01-01' || iso > todayIso(now)) {
    return 'Ngày sinh chưa đúng.'
  }
  return null
}

/** yyyy-MM-dd → dd/MM/yyyy. */
export function displayDate(iso: string): string {
  const [y, m, d] = iso.slice(0, 10).split('-')
  return `${d}/${m}/${y}`
}
