/** Một chỗ trên hình. `angle` (radian) là góc nghiêng quanh tâm, khi chữ trong hình nằm nghiêng. */
export interface Box {
  x: number
  y: number
  width: number
  height: number
  angle?: number
}

interface Bounds {
  x0: number
  y0: number
  x1: number
  y1: number
}

export interface ReadWord {
  text: string
  bbox: Bounds
}

const plain = (text: string) =>
  text
    .normalize('NFD')
    .replace(/\p{M}/gu, '')
    .replace(/đ/gi, 'd')
    .toLowerCase()
    .replace(/[^a-z0-9]/g, '')

/** Chữ đứng trước thông tin nhận ra người bệnh. Gặp thì che từ đó tới hết dòng. */
const LABELS = [
  'ho va ten', 'ho ten', 'ten nguoi benh', 'ten benh nhan', 'ten bn', 'nguoi benh', 'benh nhan', 'nguoi nha', 'nguoi lien he',
  'ngay sinh', 'nam sinh', 'sinh ngay', 'sinh nam', 'dia chi', 'dien thoai', 'so dt', 'sdt', 'cccd', 'cmnd', 'can cuoc', 'ho chieu', 'bhyt',
  'so the', 'bao hiem y te', 'ma y te', 'ma bn', 'ma nb', 'ma nguoi benh', 'ma benh nhan', 'ma ho so', 'ma benh an', 'ma luu tru',
  'ma dieu tri', 'ma tiep nhan', 'so ho so', 'so benh an', 'so vao vien', 'so nhap vien', 'so luu tru', 'pid',
].map((label) => label.split(' '))

/** Họ thường gặp. So đúng dấu để "trưởng khoa", "phần", "đo" không bị coi là họ. */
const FAMILY = new Set(
  ('nguyễn trần lê phạm hoàng huỳnh phan vũ võ đặng bùi đỗ hồ ngô dương lý đinh đoàn lâm trịnh mai đào phùng tạ hà trương lương châu tô cao thạch ' +
    'danh kim sơn tăng lưu triệu quách thái').split(' '),
)
/** Họ vẫn nhận ra khi máy đọc sai dấu, vì ít trùng với chữ thường dùng. */
const FAMILY_PLAIN = new Set('nguyen tran le pham hoang huynh vu vo dang bui ngo'.split(' '))
const NOT_NAME = new Set(['so', 'y', 'noi', 'vi', 'tru', 'muc', 'do', 'phi'])

/** Chỗ của lần đọc sau trùng chỗ của lần đọc trước thì gộp làm một, để người xem bỏ che một chạm và đếm đúng số chỗ. */
export function mergeBoxes(boxes: Box[]): Box[] {
  const merged: Box[] = []
  for (const box of boxes) {
    const same = merged.find((m) => {
      const w = Math.min(m.x + m.width, box.x + box.width) - Math.max(m.x, box.x)
      const h = Math.min(m.y + m.height, box.y + box.height) - Math.max(m.y, box.y)
      return (m.angle ?? 0) === (box.angle ?? 0) && w > 0 && h > Math.min(m.height, box.height) / 2
    })
    if (!same) {
      merged.push({ ...box })
      continue
    }
    const right = Math.max(same.x + same.width, box.x + box.width)
    const bottom = Math.max(same.y + same.height, box.y + box.height)
    same.x = Math.min(same.x, box.x)
    same.y = Math.min(same.y, box.y)
    same.width = right - same.x
    same.height = bottom - same.y
  }
  return merged
}

/** Số ký tự khác nhau giữa hai chữ, để vẫn nhận ra nhãn khi máy đọc sai một, hai chữ cái. */
function distance(a: string, b: string): number {
  let row = Array.from({ length: b.length + 1 }, (_, i) => i)
  for (let i = 1; i <= a.length; i++) {
    const next = [i]
    for (let j = 1; j <= b.length; j++) next[j] = Math.min(row[j] + 1, next[j - 1] + 1, row[j - 1] + (a[i - 1] === b[j - 1] ? 0 : 1))
    row = next
  }
  return row[b.length]
}

const digits = (text: string) => text.replace(/\D/g, '').length
/** Bỏ dấu câu, dấu nháy máy đọc thừa ở hai đầu. */
const letters = (text: string) => text.normalize('NFC').replace(/^[^\p{L}\d]+|[^\p{L}\d]+$/gu, '')
const isName = (text: string) => /^\p{Lu}[\p{L}`'´’]*$/u.test(letters(text))
/** Họ tên bị đọc dính thành một từ: LÊVĂNTHỬ, LêVănThử. */
const isJoinedName = (text: string) => letters(text).length >= 6 && /^[\p{Lu}`'´’]+$|^\p{Lu}\p{Ll}+\p{Lu}/u.test(letters(text))

/** Những từ cần che trong một dòng chữ: nhãn và phần sau nhãn, ngày, dãy số dài, họ tên. */
function privateWords(words: ReadWord[]): boolean[] {
  const hide = words.map(() => false)
  const flat = words.map((w) => plain(w.text))
  const mark = (from: number, to: number) => hide.fill(true, from, to)

  const label = words.findIndex((_, i) =>
    LABELS.some((parts) => {
      const wanted = parts.join('')
      // Máy có khi đọc dính hai từ thành một: so theo chữ liền nhau, không theo số từ.
      let read = ''
      for (let j = i; j < words.length && read.length < wanted.length; j++) read += flat[j]
      return distance(read.slice(0, wanted.length + 1), wanted) <= Math.floor(wanted.length / 6) || read.startsWith(wanted)
    }),
  )
  if (label >= 0) mark(label, words.length)

  words.forEach((w, i) => {
    if (digits(w.text) >= 6 || /\d{1,2}[/.-]\d{1,2}[/.-]\d{2,4}/.test(w.text)) mark(i, i + 1)
    // Số viết tách nhóm: 0901 234 567.
    let end = i
    let total = 0
    while (end < words.length && /^\D?\d{2,}\D?$/.test(words[end].text)) total += digits(words[end++].text)
    if (total >= 8) mark(i, end)
    if (isName(w.text) && (FAMILY.has(letters(w.text).toLowerCase()) || FAMILY_PLAIN.has(flat[i]))) {
      end = i + 1
      while (end < words.length && end - i < 6 && isName(words[end].text)) end++
      if (end - i >= 3 && !NOT_NAME.has(flat[i + 1])) mark(i, end)
    }
  })
  // Danh sách người bệnh trên màn hình: dòng đã có mã, ngày sinh thì cụm chữ viết hoa trong dòng gần như chắc là họ tên, dù họ lạ hay
  // máy đọc sai dấu.
  if (hide.includes(true)) {
    for (let i = 0; i < words.length; i++) {
      let end = i
      while (end < words.length && isName(words[end].text)) end++
      if (end - i >= 2 || (end > i && isJoinedName(words[i].text))) mark(i, end)
      i = Math.max(i, end - 1)
    }
  }
  return hide
}

/** Chỗ cần che trong một dòng, theo tọa độ của hình đã đọc. Các từ liền nhau gộp thành một chỗ, nới ra một chút cho kín. */
export function privateBoxes(words: ReadWord[]): Box[] {
  const hide = privateWords(words)
  const boxes: Box[] = []
  for (let i = 0; i < words.length; i++) {
    if (!hide[i]) continue
    let end = i
    while (end + 1 < words.length && hide[end + 1]) end++
    const part = words.slice(i, end + 1).map((w) => w.bbox)
    const y0 = Math.min(...part.map((b) => b.y0))
    const y1 = Math.max(...part.map((b) => b.y1))
    const pad = Math.max(4, (y1 - y0) * 0.2)
    const x0 = Math.min(...part.map((b) => b.x0)) - pad
    boxes.push({ x: x0, y: y0 - pad, width: Math.max(...part.map((b) => b.x1)) + pad - x0, height: y1 - y0 + 2 * pad })
    i = end
  }
  return boxes
}
