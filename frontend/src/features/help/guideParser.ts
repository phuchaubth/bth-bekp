/**
 * Đọc hướng dẫn sử dụng (docs/huong-dan-su-dung.md, quyết định 79) thành các khối để hiển thị trong phần mềm. Chỉ hiểu phần Markdown
 * mà hướng dẫn dùng (tiêu đề, đoạn, danh sách lồng nhau, bảng, trích dẫn, đường kẻ, ảnh, chữ đậm, nghiêng, mã, liên kết) và vài thẻ
 * HTML cố định (`<a id>` đặt mốc, `<img>` ảnh, `<p>` nhóm ảnh). Không chèn HTML thô: thẻ khác hiện như chữ; ảnh chỉ lấy trong thư
 * mục ảnh của hướng dẫn; liên kết chỉ là mốc trong hướng dẫn hoặc địa chỉ http(s).
 */

/** Thư mục ảnh của hướng dẫn (cùng tên trong docs/ và trong thư mục giao diện đã build). */
export const GUIDE_IMAGE_DIR = 'huong-dan-su-dung'

export interface GuideImage {
  /** Tên file trong thư mục ảnh hướng dẫn. */
  file: string
  alt: string
  /** Độ rộng ghi trong thẻ img (điểm ảnh), nếu có. */
  width?: number
}

export type GuideLinkTarget = { kind: 'section'; anchor: string } | { kind: 'external'; href: string } | { kind: 'none' }

export type GuideInline =
  | { kind: 'text'; text: string }
  | { kind: 'strong'; children: GuideInline[] }
  | { kind: 'em'; children: GuideInline[] }
  | { kind: 'code'; text: string }
  | { kind: 'link'; target: GuideLinkTarget; children: GuideInline[] }
  | { kind: 'image'; image: GuideImage }

export type GuideBlock =
  | { kind: 'heading'; level: 2 | 3 | 4; id: string; number?: string; title: string; inlines: GuideInline[] }
  | { kind: 'paragraph'; inlines: GuideInline[] }
  | { kind: 'list'; ordered: boolean; start: number; items: GuideBlock[][] }
  | { kind: 'table'; header: GuideInline[][]; rows: GuideInline[][][] }
  | { kind: 'quote'; blocks: GuideBlock[] }
  | { kind: 'code'; text: string }
  | { kind: 'rule' }
  | { kind: 'images'; images: GuideImage[] }

export interface GuideHeading {
  id: string
  /** Số mục, ví dụ "8.5"; tiêu đề không đánh số thì không có. */
  number?: string
  title: string
  level: 2 | 3 | 4
  sectionId: string
  /** Chữ của nội dung dưới tiêu đề, tới tiêu đề kế tiếp (để tìm kiếm). */
  text: string
}

export interface GuideSection {
  id: string
  number?: string
  title: string
  blocks: GuideBlock[]
}

export interface Guide {
  title: string
  sections: GuideSection[]
  headings: GuideHeading[]
  /** Mốc `<a id>` trong hướng dẫn → id tiêu đề ngay sau mốc. */
  anchors: Record<string, string>
}

/** Phần trước mục 1 (lời đầu, mục lục, các từ dùng trong hướng dẫn). */
export const INTRO_SECTION_ID = 'gioi-thieu'
const INTRO_TITLE = 'Giới thiệu, mục lục'

const ANCHOR_LINE = /^<a id="([A-Za-z0-9_-]+)"><\/a>\s*$/
const HEADING = /^(#{1,4})\s+(.*?)\s*#*\s*$/
const NUMBERED = /^(\d+(?:\.\d+)*)\.\s+(.*)$/
const FENCE = /^\s*```/
const RULE = /^\s*(?:-{3,}|\*{3,}|_{3,})\s*$/
const LIST_ITEM = /^(\s*)([-*+]|\d+[.)])\s+(.*)$/
const TABLE_SEPARATOR = /^\s*\|?\s*:?-{2,}:?\s*(\|\s*:?-{2,}:?\s*)*\|?\s*$/
const MD_IMAGE = /^!\[([^\]]*)\]\(([^)\s]+)(?:\s+"[^"]*")?\)/
const HTML_IMAGE = /^<img\b[^>]*>/i
const IMAGE_ONLY_LINE = /^\s*(?:(?:!\[[^\]]*\]\([^)\s]+(?:\s+"[^"]*")?\)|<img\b[^>]*>)\s*)+$/i
const IMAGE_FILE = new RegExp(`^(?:\\./)?${GUIDE_IMAGE_DIR}/([A-Za-z0-9._-]+\\.(?:png|jpe?g))$`, 'i')

/** Bỏ dấu tiếng Việt, chữ thường: dùng cho tìm kiếm và tạo id. */
export function foldText(text: string): string {
  return text
    .normalize('NFD')
    .replace(/[̀-ͯ]/g, '')
    .replace(/đ/g, 'd')
    .replace(/Đ/g, 'D')
    .toLowerCase()
}

/** Id của tiêu đề: theo số mục (`muc-8-5`), tiêu đề không đánh số thì theo chữ (`muc-muc-luc`). */
export function headingId(number: string | undefined, title: string): string {
  if (number) {
    return `muc-${number.replace(/\./g, '-')}`
  }
  const slug = foldText(title)
    .replace(/[^a-z0-9]+/g, '-')
    .replace(/^-+|-+$/g, '')
  return `muc-${slug || 'khac'}`
}

const indentOf = (line: string) => line.length - line.trimStart().length

const isBlank = (line: string) => line.trim().length === 0

/** Ảnh chỉ lấy trong thư mục ảnh của hướng dẫn; đường dẫn khác bỏ qua (không hiện). */
function toImage(src: string, alt: string, width?: number): GuideImage | null {
  const match = IMAGE_FILE.exec(src.trim())
  if (!match) {
    return null
  }
  return { file: match[1], alt: alt.trim(), ...(width && width > 0 ? { width: Math.min(width, 2000) } : {}) }
}

function htmlAttributes(tag: string): Record<string, string> {
  const attributes: Record<string, string> = {}
  for (const match of tag.matchAll(/([A-Za-z-]+)="([^"]*)"/g)) {
    attributes[match[1].toLowerCase()] = match[2]
  }
  return attributes
}

function htmlImage(tag: string): GuideImage | null {
  const attributes = htmlAttributes(tag)
  const width = Number.parseInt(attributes.width ?? '', 10)
  return toImage(attributes.src ?? '', attributes.alt ?? '', Number.isFinite(width) ? width : undefined)
}

function linkTarget(href: string): GuideLinkTarget {
  if (/^#[A-Za-z0-9_-]+$/.test(href)) {
    return { kind: 'section', anchor: href.slice(1) }
  }
  if (/^https?:\/\/[^\s"'<>]+$/i.test(href)) {
    return { kind: 'external', href }
  }
  return { kind: 'none' }
}

/** Dấu * đóng chữ nghiêng: bỏ qua cặp ** bên trong, trước dấu đóng không phải khoảng trắng. */
function emphasisEnd(text: string, from: number): number {
  for (let j = from; j < text.length; j++) {
    if (text[j] === '`') {
      const close = text.indexOf('`', j + 1)
      if (close < 0) {
        return -1
      }
      j = close
      continue
    }
    if (text[j] === '*') {
      if (text[j + 1] === '*') {
        j++
        continue
      }
      if (j > from && !/\s/.test(text[j - 1])) {
        return j
      }
    }
  }
  return -1
}

/** Đọc chữ trong một dòng: **đậm**, *nghiêng*, `mã`, [liên kết](#mốc), ảnh. */
export function parseInlines(text: string): GuideInline[] {
  const out: GuideInline[] = []
  let buffer = ''
  const flush = () => {
    if (buffer) {
      out.push({ kind: 'text', text: buffer })
      buffer = ''
    }
  }

  let i = 0
  while (i < text.length) {
    const rest = text.slice(i)
    const c = text[i]
    if (c === '`') {
      const end = text.indexOf('`', i + 1)
      if (end > i + 1) {
        flush()
        out.push({ kind: 'code', text: text.slice(i + 1, end) })
        i = end + 1
        continue
      }
    }
    if (c === '!' && text[i + 1] === '[') {
      const match = MD_IMAGE.exec(rest)
      if (match) {
        flush()
        const image = toImage(match[2], match[1])
        if (image) {
          out.push({ kind: 'image', image })
        }
        i += match[0].length
        continue
      }
    }
    if (c === '[') {
      const match = /^\[([^\]]+)\]\(([^)\s]+)\)/.exec(rest)
      if (match) {
        flush()
        out.push({ kind: 'link', target: linkTarget(match[2]), children: parseInlines(match[1]) })
        i += match[0].length
        continue
      }
    }
    if (c === '<') {
      const image = HTML_IMAGE.exec(rest)
      if (image) {
        flush()
        const parsed = htmlImage(image[0])
        if (parsed) {
          out.push({ kind: 'image', image: parsed })
        }
        i += image[0].length
        continue
      }
      const anchor = /^<a id="[A-Za-z0-9_-]+"><\/a>/.exec(rest)
      if (anchor) {
        i += anchor[0].length
        continue
      }
    }
    if (c === '*' && text[i + 1] === '*') {
      const end = text.indexOf('**', i + 2)
      if (end > i + 2) {
        flush()
        out.push({ kind: 'strong', children: parseInlines(text.slice(i + 2, end)) })
        i = end + 2
        continue
      }
    }
    if (c === '*' && text[i + 1] !== undefined && !/[\s*]/.test(text[i + 1])) {
      const end = emphasisEnd(text, i + 1)
      if (end > i + 1) {
        flush()
        out.push({ kind: 'em', children: parseInlines(text.slice(i + 1, end)) })
        i = end + 1
        continue
      }
    }
    buffer += c
    i++
  }
  flush()
  return out
}

/** Chữ thuần của các đoạn chữ (để tìm kiếm). */
export function inlineText(inlines: GuideInline[]): string {
  return inlines
    .map((inline) => {
      switch (inline.kind) {
        case 'text':
        case 'code':
          return inline.text
        case 'image':
          return inline.image.alt
        default:
          return inlineText(inline.children)
      }
    })
    .join('')
}

/** Chữ thuần của các khối (để tìm kiếm). */
export function blockText(blocks: GuideBlock[]): string {
  return blocks
    .map((block) => {
      switch (block.kind) {
        case 'heading':
        case 'paragraph':
          return inlineText(block.inlines)
        case 'list':
          return block.items.map(blockText).join(' ')
        case 'table':
          return [...block.header, ...block.rows.flat()].map(inlineText).join(' ')
        case 'quote':
          return blockText(block.blocks)
        case 'code':
          return block.text
        case 'images':
          return block.images.map((image) => image.alt).join(' ')
        default:
          return ''
      }
    })
    .filter((text) => text.length > 0)
    .join(' ')
}

function tableCells(line: string): string[] {
  let trimmed = line.trim()
  if (trimmed.startsWith('|')) {
    trimmed = trimmed.slice(1)
  }
  if (trimmed.endsWith('|')) {
    trimmed = trimmed.slice(0, -1)
  }
  return trimmed.split('|').map((cell) => cell.trim())
}

interface ParseContext {
  pendingAnchors: string[]
  anchors: Record<string, string>
  title: string
}

/** Dòng này mở một khối mới (dừng đoạn văn đang đọc). */
function startsBlock(lines: string[], i: number): boolean {
  const line = lines[i]
  return (
    ANCHOR_LINE.test(line.trim()) ||
    HEADING.test(line) ||
    FENCE.test(line) ||
    RULE.test(line) ||
    line.trimStart().startsWith('>') ||
    LIST_ITEM.test(line) ||
    /^\s*<p>\s*$/i.test(line) ||
    IMAGE_ONLY_LINE.test(line) ||
    (line.trimStart().startsWith('|') && i + 1 < lines.length && TABLE_SEPARATOR.test(lines[i + 1]))
  )
}

function parseList(lines: string[], start: number, context: ParseContext): { block: GuideBlock; next: number } {
  const first = LIST_ITEM.exec(lines[start])!
  const indent = first[1].length
  const ordered = /\d/.test(first[2])
  const items: string[][] = []
  let current: string[] = []
  let contentIndent = indent + first[2].length + 1
  let i = start
  while (i < lines.length) {
    const line = lines[i]
    if (isBlank(line)) {
      // Dòng trống: danh sách còn tiếp nếu dòng có chữ kế tiếp thụt vào trong mục, hoặc là mục mới cùng cấp.
      let j = i + 1
      while (j < lines.length && isBlank(lines[j])) {
        j++
      }
      if (j >= lines.length) {
        break
      }
      const next = LIST_ITEM.exec(lines[j])
      const sameLevelItem = next !== null && next[1].length === indent && /\d/.test(next[2]) === ordered
      if (!sameLevelItem && indentOf(lines[j]) < contentIndent) {
        break
      }
      current.push('')
      i++
      continue
    }
    const item = LIST_ITEM.exec(line)
    if (item && item[1].length === indent && /\d/.test(item[2]) === ordered) {
      if (i !== start) {
        items.push(current)
      }
      current = [item[3]]
      contentIndent = indent + item[2].length + 1
      i++
      continue
    }
    if (item && item[1].length < indent) {
      break
    }
    if (indentOf(line) >= Math.min(contentIndent, indent + 2)) {
      current.push(line.slice(Math.min(contentIndent, indentOf(line))))
      i++
      continue
    }
    // Dòng không thụt vào ngay sau mục (không có dòng trống): nối vào đoạn của mục, trừ khi mở khối khác.
    if (!isBlank(lines[i - 1]) && !startsBlock(lines, i)) {
      current.push(line.trim())
      i++
      continue
    }
    break
  }
  items.push(current)
  const startNumber = ordered ? Number.parseInt(first[2], 10) : 1
  return {
    block: { kind: 'list', ordered, start: startNumber, items: items.map((itemLines) => parseBlocks(itemLines, context)) },
    next: i,
  }
}

function parseBlocks(lines: string[], context: ParseContext): GuideBlock[] {
  const blocks: GuideBlock[] = []
  let i = 0
  while (i < lines.length) {
    const line = lines[i]
    if (isBlank(line)) {
      i++
      continue
    }

    const anchor = ANCHOR_LINE.exec(line.trim())
    if (anchor) {
      context.pendingAnchors.push(anchor[1])
      i++
      continue
    }

    const heading = HEADING.exec(line)
    if (heading) {
      const level = heading[1].length
      if (level === 1) {
        context.title ||= inlineText(parseInlines(heading[2]))
      } else {
        const numbered = NUMBERED.exec(heading[2])
        const number = numbered?.[1]
        const titleSource = numbered ? numbered[2] : heading[2]
        const inlines = parseInlines(titleSource)
        const title = inlineText(inlines)
        const id = headingId(number, title)
        for (const name of context.pendingAnchors) {
          context.anchors[name] = id
        }
        context.pendingAnchors = []
        blocks.push({ kind: 'heading', level: level as 2 | 3 | 4, id, ...(number ? { number } : {}), title, inlines })
      }
      i++
      continue
    }

    if (FENCE.test(line)) {
      const body: string[] = []
      i++
      while (i < lines.length && !FENCE.test(lines[i])) {
        body.push(lines[i])
        i++
      }
      blocks.push({ kind: 'code', text: body.join('\n') })
      i++
      continue
    }

    if (RULE.test(line)) {
      blocks.push({ kind: 'rule' })
      i++
      continue
    }

    if (line.trimStart().startsWith('>')) {
      const quoted: string[] = []
      while (i < lines.length && lines[i].trimStart().startsWith('>')) {
        quoted.push(lines[i].trimStart().replace(/^>\s?/, ''))
        i++
      }
      blocks.push({ kind: 'quote', blocks: parseBlocks(quoted, context) })
      continue
    }

    if (line.trimStart().startsWith('|') && i + 1 < lines.length && TABLE_SEPARATOR.test(lines[i + 1])) {
      const header = tableCells(line).map(parseInlines)
      const rows: GuideInline[][][] = []
      i += 2
      while (i < lines.length && lines[i].trimStart().startsWith('|')) {
        rows.push(tableCells(lines[i]).map(parseInlines))
        i++
      }
      blocks.push({ kind: 'table', header, rows })
      continue
    }

    if (/^\s*<p>\s*$/i.test(line)) {
      const images: GuideImage[] = []
      i++
      while (i < lines.length && !/^\s*<\/p>\s*$/i.test(lines[i])) {
        for (const match of lines[i].matchAll(/<img\b[^>]*>/gi)) {
          const image = htmlImage(match[0])
          if (image) {
            images.push(image)
          }
        }
        i++
      }
      i++
      if (images.length > 0) {
        blocks.push({ kind: 'images', images })
      }
      continue
    }

    if (IMAGE_ONLY_LINE.test(line)) {
      const images: GuideImage[] = []
      while (i < lines.length && IMAGE_ONLY_LINE.test(lines[i])) {
        for (const inline of parseInlines(lines[i].trim())) {
          if (inline.kind === 'image') {
            images.push(inline.image)
          }
        }
        i++
      }
      if (images.length > 0) {
        blocks.push({ kind: 'images', images })
      }
      continue
    }

    if (LIST_ITEM.test(line)) {
      const { block, next } = parseList(lines, i, context)
      blocks.push(block)
      i = next
      continue
    }

    const paragraph: string[] = [line.trim()]
    i++
    while (i < lines.length && !isBlank(lines[i]) && !startsBlock(lines, i)) {
      paragraph.push(lines[i].trim())
      i++
    }
    blocks.push({ kind: 'paragraph', inlines: parseInlines(paragraph.join(' ')) })
  }
  return blocks
}

/** Đọc cả hướng dẫn: chia phần theo tiêu đề cấp 2 có số (mục 1, 2…); phần trước mục 1 là phần giới thiệu. */
export function parseGuide(markdown: string): Guide {
  const context: ParseContext = { pendingAnchors: [], anchors: {}, title: '' }
  const blocks = parseBlocks(markdown.replace(/\r\n?/g, '\n').split('\n'), context)

  const sections: GuideSection[] = []
  let current: GuideSection = { id: INTRO_SECTION_ID, title: INTRO_TITLE, blocks: [] }
  for (const block of blocks) {
    if (block.kind === 'heading' && block.level === 2 && block.number) {
      if (current.blocks.length > 0 || current.id !== INTRO_SECTION_ID) {
        sections.push(current)
      }
      current = { id: block.id, number: block.number, title: block.title, blocks: [] }
    }
    current.blocks.push(block)
  }
  if (current.blocks.length > 0) {
    sections.push(current)
  }

  const headings: GuideHeading[] = []
  for (const section of sections) {
    let open: { heading: Omit<GuideHeading, 'text'>; body: GuideBlock[] } | null = null
    const close = () => {
      if (open) {
        headings.push({ ...open.heading, text: blockText(open.body) })
      }
    }
    for (const block of section.blocks) {
      if (block.kind === 'heading') {
        close()
        open = {
          heading: { id: block.id, ...(block.number ? { number: block.number } : {}), title: block.title, level: block.level, sectionId: section.id },
          body: [],
        }
      } else {
        open?.body.push(block)
      }
    }
    close()
  }

  return { title: context.title, sections, headings, anchors: context.anchors }
}

/** Vị trí trong hướng dẫn: phần cần hiện và tiêu đề cần cuộn tới (nếu có). */
export interface GuideLocation {
  sectionId: string
  headingId?: string
}

/**
 * Tìm vị trí theo khóa trong địa chỉ (`?muc=`): số mục ("8.5"), mốc `<a id>` ("nghi-phep"), id tiêu đề ("muc-8-5") hoặc id phần.
 * Không thấy thì null.
 */
export function locate(guide: Guide, key: string | null | undefined): GuideLocation | null {
  const value = key?.trim()
  if (!value) {
    return null
  }
  const byHeading = (id: string) => {
    const heading = guide.headings.find((h) => h.id === id)
    if (!heading) {
      return null
    }
    const section = guide.sections.find((s) => s.id === heading.sectionId)
    // Tiêu đề của chính phần: hiện phần, không cần cuộn.
    return section?.id === heading.id ? { sectionId: section.id } : { sectionId: heading.sectionId, headingId: heading.id }
  }
  const numbered = guide.headings.find((h) => h.number === value)
  if (numbered) {
    return byHeading(numbered.id)
  }
  if (guide.anchors[value]) {
    return byHeading(guide.anchors[value])
  }
  if (guide.sections.some((s) => s.id === value)) {
    return { sectionId: value }
  }
  return byHeading(value)
}

/**
 * Hướng dẫn chỉ gồm một phần (theo số phần) cùng các mục, mốc của phần đó: tài khoản đơn vị gửi mẫu (quyết định 118) chỉ đọc phần Gửi
 * mẫu cận lâm sàng. Không có phần đó thì hướng dẫn rỗng.
 */
export function guideSection(guide: Guide, number: string): Guide {
  const sections = guide.sections.filter((section) => section.number === number)
  const sectionIds = new Set(sections.map((section) => section.id))
  const headings = guide.headings.filter((heading) => sectionIds.has(heading.sectionId))
  const headingIds = new Set(headings.map((heading) => heading.id))
  const anchors = Object.fromEntries(Object.entries(guide.anchors).filter(([, id]) => headingIds.has(id)))
  return { ...guide, sections, headings, anchors }
}

/** Khóa dùng trong địa chỉ cho một tiêu đề: số mục nếu có, không thì id. */
export function topicKey(heading: Pick<GuideHeading, 'id' | 'number'>): string {
  return heading.number ?? heading.id
}

export interface GuideSearchHit {
  heading: GuideHeading
  /** Đoạn chữ quanh chỗ khớp đầu tiên trong nội dung; khớp ở tiêu đề thì là đầu nội dung của mục. */
  snippet: string
}

/** Tiêu đề "Mục lục" ở đầu hướng dẫn. */
const TOC_HEADING_ID = headingId(undefined, 'Mục lục')

/**
 * Tìm trong hướng dẫn, không phân biệt dấu và chữ hoa: mục có mọi từ của câu tìm (trong tiêu đề hoặc nội dung); mục khớp tiêu đề
 * đứng trước. Tối đa `limit` kết quả.
 */
export function searchGuide(guide: Guide, query: string, limit = 30): GuideSearchHit[] {
  const words = foldText(query)
    .split(/\s+/)
    .filter((word) => word.length > 0)
  if (words.length === 0) {
    return []
  }
  const hits: { hit: GuideSearchHit; titleMatch: boolean; order: number }[] = []
  guide.headings.forEach((heading, order) => {
    // Mục lục ở đầu hướng dẫn chỉ nhắc lại tên các phần (đã có ở cột mục lục của trang): không đưa vào kết quả.
    if (heading.id === TOC_HEADING_ID) {
      return
    }
    const title = foldText(`${heading.number ?? ''} ${heading.title}`)
    const body = foldText(heading.text)
    if (!words.every((word) => title.includes(word) || body.includes(word))) {
      return
    }
    const titleMatch = words.every((word) => title.includes(word))
    // Trích quanh từ đầu tiên chỉ có trong nội dung; mọi từ đều ở tiêu đề thì trích đầu nội dung.
    const bodyWord = words.find((word) => !title.includes(word))
    const at = bodyWord ? Math.max(body.indexOf(bodyWord), 0) : 0
    const from = Math.max(0, at - 50)
    const to = Math.min(heading.text.length, at + 90)
    const snippet = heading.text ? `${from > 0 ? '…' : ''}${heading.text.slice(from, to).trim()}${to < heading.text.length ? '…' : ''}` : ''
    hits.push({ hit: { heading, snippet }, titleMatch, order })
  })
  return hits
    .sort((a, b) => Number(b.titleMatch) - Number(a.titleMatch) || a.order - b.order)
    .slice(0, limit)
    .map((entry) => entry.hit)
}
