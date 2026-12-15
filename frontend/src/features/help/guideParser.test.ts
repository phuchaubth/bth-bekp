import { describe, expect, it } from 'vitest'
import { markdown as realGuide } from 'virtual:user-guide'
import { INTRO_SECTION_ID, foldText, locate, parseGuide, parseInlines, searchGuide, type GuideBlock } from './guideParser'

// Quyết định 79: đọc hướng dẫn sử dụng để hiện trong phần mềm.
const SAMPLE = `# Hướng dẫn sử dụng

> Dành cho **nhân viên** bệnh viện.

## Mục lục

1. [Phần chung](#phan-chung): đăng nhập
2. [Quản trị](#quan-tri)

<a id="phan-chung"></a>

## 1. Phần chung (mọi người)

### 1.1. Đăng nhập

1. Mở địa chỉ phần mềm.
2. Nhập **Tên đăng nhập** và *Mật khẩu*.
   - dòng con một;
   - dòng con hai.
3. Bấm \`Đăng nhập\`.

![Trang đăng nhập](huong-dan-su-dung/01-dang-nhap.png)

*Hình 1.1. Trang đăng nhập.*

Lưu ý:

- Khung vàng **Đang ở ngoài mạng**: xem [mục 8](#quan-tri).

  <img src="huong-dan-su-dung/uat.png" alt="Dải UAT" width="320">

  *Hình 1.1a. Dải UAT.*
- Mục thứ hai
nối tiếp dòng.

<a id="quan-tri"></a>

## 8. Quản trị hệ thống

### 8.5. Cấu hình hệ thống

| Cột A | Cột **B** |
|---|---|
| ô 1 | ô *2* |

<p>
<img src="huong-dan-su-dung/a.png" alt="Ảnh A" width="200">
<img src="huong-dan-su-dung/b.png" alt="Ảnh B" width="200">
</p>

---

<script>alert(1)</script>

![ngoài](https://example.org/x.png) [ngoài](https://example.org) [tài liệu](trien-khai.md)
`

const kinds = (blocks: GuideBlock[]) => blocks.map((b) => b.kind)

describe('Đọc hướng dẫn sử dụng', () => {
  const guide = parseGuide(SAMPLE)

  it('chia phần theo mục có số; phần trước mục 1 là phần giới thiệu', () => {
    expect(guide.title).toBe('Hướng dẫn sử dụng')
    expect(guide.sections.map((s) => [s.id, s.number, s.title])).toEqual([
      [INTRO_SECTION_ID, undefined, 'Giới thiệu, mục lục'],
      ['muc-1', '1', 'Phần chung (mọi người)'],
      ['muc-8', '8', 'Quản trị hệ thống'],
    ])
    expect(guide.headings.map((h) => [h.id, h.level, h.sectionId])).toEqual([
      ['muc-muc-luc', 2, INTRO_SECTION_ID],
      ['muc-1', 2, 'muc-1'],
      ['muc-1-1', 3, 'muc-1'],
      ['muc-8', 2, 'muc-8'],
      ['muc-8-5', 3, 'muc-8'],
    ])
    expect(guide.anchors).toEqual({ 'phan-chung': 'muc-1', 'quan-tri': 'muc-8' })
  })

  it('danh sách có số, danh sách con, ảnh và chú thích thụt vào trong mục, dòng nối tiếp', () => {
    const section = guide.sections[1]
    expect(kinds(section.blocks)).toEqual(['heading', 'heading', 'list', 'images', 'paragraph', 'paragraph', 'list'])
    const steps = section.blocks[2] as Extract<GuideBlock, { kind: 'list' }>
    expect(steps.ordered).toBe(true)
    expect(steps.items).toHaveLength(3)
    expect(kinds(steps.items[1])).toEqual(['paragraph', 'list'])
    const notes = section.blocks[6] as Extract<GuideBlock, { kind: 'list' }>
    expect(notes.ordered).toBe(false)
    expect(kinds(notes.items[0])).toEqual(['paragraph', 'images', 'paragraph'])
    expect(notes.items[0][1]).toEqual({ kind: 'images', images: [{ file: 'uat.png', alt: 'Dải UAT', width: 320 }] })
    expect(notes.items[1]).toEqual([{ kind: 'paragraph', inlines: [{ kind: 'text', text: 'Mục thứ hai nối tiếp dòng.' }] }])
  })

  it('bảng, nhóm ảnh trong thẻ p, đường kẻ; thẻ HTML khác là chữ thường', () => {
    const section = guide.sections[2]
    expect(kinds(section.blocks)).toEqual(['heading', 'heading', 'table', 'images', 'rule', 'paragraph', 'paragraph'])
    const table = section.blocks[2] as Extract<GuideBlock, { kind: 'table' }>
    expect(table.header).toHaveLength(2)
    expect(table.header[1]).toEqual([{ kind: 'text', text: 'Cột ' }, { kind: 'strong', children: [{ kind: 'text', text: 'B' }] }])
    expect(table.rows).toEqual([[[{ kind: 'text', text: 'ô 1' }], [{ kind: 'text', text: 'ô ' }, { kind: 'em', children: [{ kind: 'text', text: '2' }] }]]])
    expect(section.blocks[3]).toEqual({
      kind: 'images',
      images: [
        { file: 'a.png', alt: 'Ảnh A', width: 200 },
        { file: 'b.png', alt: 'Ảnh B', width: 200 },
      ],
    })
    expect(section.blocks[5]).toEqual({ kind: 'paragraph', inlines: [{ kind: 'text', text: '<script>alert(1)</script>' }] })
  })

  it('chỉ nhận ảnh trong thư mục hướng dẫn; liên kết chỉ là mốc trong hướng dẫn hoặc http(s)', () => {
    const last = guide.sections[2].blocks[6] as Extract<GuideBlock, { kind: 'paragraph' }>
    expect(last.inlines).toEqual([
      { kind: 'text', text: ' ' },
      { kind: 'link', target: { kind: 'external', href: 'https://example.org' }, children: [{ kind: 'text', text: 'ngoài' }] },
      { kind: 'text', text: ' ' },
      { kind: 'link', target: { kind: 'none' }, children: [{ kind: 'text', text: 'tài liệu' }] },
    ])
    expect(parseInlines('[x](javascript:alert(1))')).toEqual([
      { kind: 'link', target: { kind: 'none' }, children: [{ kind: 'text', text: 'x' }] },
      { kind: 'text', text: ')' },
    ])
    expect(parseInlines('![a](../../etc/passwd.png) ![b](huong-dan-su-dung/../x.png)')).toEqual([{ kind: 'text', text: ' ' }])
    expect(parseInlines('<img src="huong-dan-su-dung/x.png" onerror="alert(1)" alt="x">')).toEqual([{ kind: 'image', image: { file: 'x.png', alt: 'x' } }])
  })

  it('chữ đậm, nghiêng lồng nhau; dấu * lẻ là chữ', () => {
    expect(parseInlines('*nghiêng **đậm** tiếp*')).toEqual([
      { kind: 'em', children: [{ kind: 'text', text: 'nghiêng ' }, { kind: 'strong', children: [{ kind: 'text', text: 'đậm' }] }, { kind: 'text', text: ' tiếp' }] },
    ])
    expect(parseInlines('5 * 3 và a*')).toEqual([{ kind: 'text', text: '5 * 3 và a*' }])
    expect(parseInlines('(nút **Lưu**)')).toEqual([{ kind: 'text', text: '(nút ' }, { kind: 'strong', children: [{ kind: 'text', text: 'Lưu' }] }, { kind: 'text', text: ')' }])
  })

  it('tìm vị trí theo số mục, mốc, id; tiêu đề phần thì không cuộn', () => {
    expect(locate(guide, '8.5')).toEqual({ sectionId: 'muc-8', headingId: 'muc-8-5' })
    expect(locate(guide, '8')).toEqual({ sectionId: 'muc-8' })
    expect(locate(guide, 'quan-tri')).toEqual({ sectionId: 'muc-8' })
    expect(locate(guide, 'muc-1-1')).toEqual({ sectionId: 'muc-1', headingId: 'muc-1-1' })
    expect(locate(guide, INTRO_SECTION_ID)).toEqual({ sectionId: INTRO_SECTION_ID })
    expect(locate(guide, '9.9')).toBeNull()
    expect(locate(guide, '')).toBeNull()
  })

  it('tìm kiếm không phân biệt dấu; khớp tiêu đề đứng trước, có đoạn trích', () => {
    expect(foldText('Đăng NHẬP')).toBe('dang nhap')
    // Mục lục đầu hướng dẫn không là kết quả; khớp ở tiêu đề thì đoạn trích là đầu nội dung, không lặp lại tiêu đề.
    const hits = searchGuide(guide, 'dang nhap')
    expect(hits.map((h) => h.heading.id)).toEqual(['muc-1-1'])
    expect(hits[0].snippet).toMatch(/^Mở địa chỉ phần mềm\./)
    const config = searchGuide(guide, 'cột b')
    expect(config.map((h) => h.heading.id)).toEqual(['muc-8-5'])
    expect(config[0].snippet).toContain('Cột B')
    expect(searchGuide(guide, '   ')).toEqual([])
    expect(searchGuide(guide, 'không có từ này')).toEqual([])
  })
})

describe('Hướng dẫn sử dụng thật (docs/huong-dan-su-dung.md)', () => {
  const guide = parseGuide(realGuide)

  it('có đủ các phần đánh số liên tục, mốc mục lục đều trỏ được', () => {
    const numbers = guide.sections.filter((s) => s.number).map((s) => Number(s.number))
    expect(numbers.length).toBeGreaterThanOrEqual(15)
    expect(numbers).toEqual(numbers.map((_, index) => index + 1))
    for (const match of realGuide.matchAll(/\]\(#([A-Za-z0-9_-]+)\)/g)) {
      expect(locate(guide, match[1]), `liên kết #${match[1]}`).not.toBeNull()
    }
  })

  it('mỗi dòng mục lục mở đúng phần cùng số (mốc nằm ngay trên tiêu đề phần, không lạc sang mục chèn thêm phía trước)', () => {
    const toc = realGuide.slice(realGuide.indexOf('## Mục lục'), realGuide.indexOf('\n### ', realGuide.indexOf('## Mục lục')))
    const lines = [...toc.matchAll(/^(\d+)\. \[[^\]]+\]\(#([A-Za-z0-9_-]+)\)/gm)]
    expect(lines.map((line) => line[1])).toEqual(guide.sections.flatMap((s) => (s.number ? [s.number] : [])))
    for (const [, number, anchor] of lines) {
      expect(locate(guide, anchor), `${number}. #${anchor}`).toEqual({ sectionId: guide.sections.find((s) => s.number === number)!.id })
    }
  })

  it('mọi ảnh dùng trong hướng dẫn đều được nhận (đúng thư mục, đúng dạng tên file)', () => {
    const referenced = [...realGuide.matchAll(/huong-dan-su-dung\/([A-Za-z0-9._-]+\.(?:png|jpe?g))/gi)].map((m) => m[1])
    const parsed = new Set<string>()
    const collect = (blocks: GuideBlock[]) => {
      for (const block of blocks) {
        if (block.kind === 'images') block.images.forEach((image) => parsed.add(image.file))
        if (block.kind === 'list') block.items.forEach(collect)
        if (block.kind === 'quote') collect(block.blocks)
        if (block.kind === 'paragraph') {
          block.inlines.forEach((inline) => inline.kind === 'image' && parsed.add(inline.image.file))
        }
      }
    }
    guide.sections.forEach((section) => collect(section.blocks))
    expect([...parsed].sort()).toEqual([...new Set(referenced)].sort())
  })
})
