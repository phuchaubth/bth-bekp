import type { AnnouncementBlock, ImageWidth, TextColor, TextRun, TextSize } from '../../api/announcements'
import { IMAGE_WIDTHS, runStyle, TEXT_COLORS, TEXT_SIZES } from './announcementStyles'

/**
 * Chuyển qua lại giữa khung soạn (contentEditable) và nội dung có cấu trúc (quyết định 144). Chỉ lấy ra chữ và các kiểu trong danh
 * sách; mọi thứ khác trong khung (thẻ lạ, liên kết, mã) bị bỏ, nên thứ gửi lên máy chủ và hiện cho người khác không bao giờ là HTML.
 */

type Style = Omit<TextRun, 'text'>
interface Context {
  type: 'Paragraph' | 'Heading' | 'Bullet'
  align: 'Left' | 'Center'
}

const BLOCK_TAGS = new Set(['P', 'DIV', 'H1', 'H2', 'H3', 'H4', 'H5', 'H6', 'LI', 'UL', 'OL', 'BLOCKQUOTE'])

function toHex(color: string): string {
  const rgb = /^rgba?\((\d+),\s*(\d+),\s*(\d+)/.exec(color)
  return rgb
    ? `#${rgb
        .slice(1, 4)
        .map((n) => Number(n).toString(16).padStart(2, '0'))
        .join('')}`
    : color.toLowerCase()
}

const colorOf = (css: string): TextColor | undefined =>
  (Object.keys(TEXT_COLORS) as TextColor[]).find((key) => TEXT_COLORS[key].hex === toHex(css))

const sizeOf = (value: string): TextSize | undefined =>
  (Object.keys(TEXT_SIZES) as TextSize[]).find((key) => TEXT_SIZES[key].css === value || TEXT_SIZES[key].command === value)

/** Kiểu chữ của một thẻ, chồng lên kiểu của thẻ ngoài. Màu, cỡ lạ (không có trong danh sách) về kiểu thường. */
function styleOf(element: HTMLElement, outer: Style): Style {
  const next = { ...outer }
  const tag = element.tagName
  if (tag === 'B' || tag === 'STRONG') next.bold = true
  if (tag === 'I' || tag === 'EM') next.italic = true
  if (tag === 'U') next.underline = true
  const { fontWeight, fontStyle, color, fontSize } = element.style
  if (fontWeight) next.bold = fontWeight === 'bold' || Number(fontWeight) >= 600
  if (fontStyle) next.italic = fontStyle === 'italic'
  if (/underline/.test(`${element.style.textDecoration} ${element.style.textDecorationLine}`)) next.underline = true
  const colorValue = color || element.getAttribute('color')
  if (colorValue) next.color = colorOf(colorValue)
  const sizeValue = fontSize || (tag === 'FONT' ? element.getAttribute('size') : null)
  if (sizeValue) next.size = sizeOf(sizeValue)
  return next
}

/** Chỉ giữ các kiểu đang bật, để hai đoạn liền nhau cùng kiểu gộp được. */
const compact = (style: Style): Style => ({
  ...(style.bold && { bold: true }),
  ...(style.italic && { italic: true }),
  ...(style.underline && { underline: true }),
  ...(style.color && { color: style.color }),
  ...(style.size && { size: style.size }),
})

export function readBlocks(root: HTMLElement): AnnouncementBlock[] {
  const blocks: AnnouncementBlock[] = []
  let current: { runs: TextRun[] } | null = null
  let afterImage = false

  const open = (context: Context) => {
    const block = { type: context.type, align: context.align, runs: [] as TextRun[] }
    blocks.push(block)
    current = block
    return block
  }
  const walk = (node: Node, style: Style, context: Context): void => {
    if (node.nodeType === Node.TEXT_NODE) {
      const text = (node.textContent ?? '').replace(/\u00a0/g, ' ').replace(/[\r\n\t]+/g, ' ')
      if (text === '' || (!current && text.trim() === '')) return
      const runs = (current ?? open(context)).runs
      const kept = compact(style)
      const last = runs.at(-1)
      if (last && JSON.stringify({ ...last, text: '' }) === JSON.stringify({ text: '', ...kept })) last.text += text
      else runs.push({ text, ...kept })
      afterImage = false
      return
    }
    if (!(node instanceof HTMLElement)) return
    const tag = node.tagName
    if (tag === 'BR') {
      // Dòng trống thì giữ; dấu xuống dòng cuối một dòng có chữ, ngay sau hình thì chỉ kết thúc dòng.
      if (!current && !afterImage) open(context)
      current = null
      afterImage = false
      return
    }
    if (tag === 'IMG') {
      const imageId = node.dataset.imageId
      if (imageId) {
        const width = node.dataset.width as ImageWidth | undefined
        blocks.push({ type: 'Image', align: context.align, imageId, width: width && width in IMAGE_WIDTHS ? width : 'Full' })
        current = null
        afterImage = true
      }
      return
    }
    if (tag === 'SCRIPT' || tag === 'STYLE') return
    const isBlock = BLOCK_TAGS.has(tag)
    const textAlign = node.style.textAlign
    const next: Context = isBlock
      ? {
          type: tag === 'LI' ? 'Bullet' : /^H\d$/.test(tag) ? 'Heading' : context.type,
          align: textAlign ? (textAlign === 'center' ? 'Center' : 'Left') : context.align,
        }
      : context
    if (isBlock) {
      current = null
      afterImage = false
    }
    const inner = styleOf(node, style)
    node.childNodes.forEach((child) => walk(child, inner, next))
    if (isBlock) {
      current = null
      afterImage = false
    }
  }
  root.childNodes.forEach((child) => walk(child, {}, { type: 'Paragraph', align: 'Left' }))

  const isBlank = (block: AnnouncementBlock) => block.type !== 'Image' && !block.runs?.some((run) => run.text.trim())
  while (blocks.length > 0 && isBlank(blocks[blocks.length - 1])) blocks.pop()
  return blocks
}

/** Hình trong khung soạn: chỉ giữ mã hình, địa chỉ ảnh do khung soạn gắn sau khi tải (có xác thực). */
export function imageElement(imageId: string, width: ImageWidth, src?: string): HTMLImageElement {
  const image = document.createElement('img')
  image.dataset.imageId = imageId
  image.dataset.width = width
  image.alt = 'Hình trong thông báo'
  image.style.width = IMAGE_WIDTHS[width].css
  if (src) image.src = src
  return image
}

/** Dựng nội dung đã lưu vào khung soạn bằng các phần tử DOM (không ghép chuỗi HTML). */
export function writeBlocks(root: HTMLElement, blocks: readonly AnnouncementBlock[]): void {
  root.replaceChildren()
  let list: HTMLUListElement | null = null
  for (const block of blocks) {
    if (block.type !== 'Bullet') list = null
    const element = document.createElement(block.type === 'Bullet' ? 'li' : block.type === 'Heading' ? 'h3' : 'p')
    if (block.align === 'Center') element.style.textAlign = 'center'
    if (block.type === 'Image') {
      if (block.imageId) element.append(imageElement(block.imageId, block.width ?? 'Full'))
    } else if (!block.runs?.length) {
      element.append(document.createElement('br'))
    } else {
      for (const run of block.runs) {
        const span = document.createElement('span')
        for (const [name, value] of Object.entries(runStyle(run))) {
          if (value !== undefined) (span.style as unknown as Record<string, string>)[name] = String(value)
        }
        span.textContent = run.text
        element.append(span)
      }
    }
    if (block.type === 'Bullet') {
      if (!list) {
        list = document.createElement('ul')
        root.append(list)
      }
      list.append(element)
    } else {
      root.append(element)
    }
  }
}
