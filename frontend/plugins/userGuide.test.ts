import fs from 'node:fs'
import os from 'node:os'
import path from 'node:path'
import { fileURLToPath } from 'node:url'
import { afterEach, describe, expect, it } from 'vitest'
import { USER_GUIDE_IMAGE_DIR, USER_GUIDE_MODULE, pngSize, referencedImages, userGuide } from './userGuide.ts'

// Quyết định 79: hướng dẫn sử dụng và ảnh đi kèm bản build giao diện (gói cài IIS).
type Hook = (this: unknown, ...args: unknown[]) => unknown
const call = (hook: unknown, context: object, ...args: unknown[]) => (hook as Hook).call(context, ...args)

function fakePng(width: number, height: number): Buffer {
  const header = Buffer.alloc(33)
  Buffer.from([0x89, 0x50, 0x4e, 0x47, 0x0d, 0x0a, 0x1a, 0x0a]).copy(header, 0)
  header.writeUInt32BE(13, 8)
  header.write('IHDR', 12, 'ascii')
  header.writeUInt32BE(width, 16)
  header.writeUInt32BE(height, 20)
  return header
}

const tempDirs: string[] = []
function docsWith(markdown: string | null, images: Record<string, Buffer>): string {
  const dir = fs.mkdtempSync(path.join(os.tmpdir(), 'huong-dan-'))
  tempDirs.push(dir)
  fs.mkdirSync(path.join(dir, USER_GUIDE_IMAGE_DIR))
  if (markdown !== null) {
    fs.writeFileSync(path.join(dir, 'huong-dan-su-dung.md'), markdown)
  }
  for (const [name, content] of Object.entries(images)) {
    fs.writeFileSync(path.join(dir, USER_GUIDE_IMAGE_DIR, name), content)
  }
  return dir
}

afterEach(() => {
  tempDirs.splice(0).forEach((dir) => fs.rmSync(dir, { recursive: true, force: true }))
})

function buildContext() {
  const warnings: string[] = []
  const emitted: { fileName: string; source: Buffer }[] = []
  return {
    warnings,
    emitted,
    context: {
      warn: (message: string) => warnings.push(message),
      addWatchFile: () => {},
      emitFile: (file: { fileName: string; source: Buffer }) => emitted.push(file),
    },
  }
}

describe('plugin hướng dẫn sử dụng', () => {
  it('lấy tên ảnh trong thư mục ảnh hướng dẫn từ ảnh Markdown và thẻ img, không lặp, không ra ngoài thư mục', () => {
    const markdown = [
      '![Đăng nhập](huong-dan-su-dung/01-dang-nhap.png)',
      '<img src="huong-dan-su-dung/ta-01.png" alt="x" width="300"> ![lại](huong-dan-su-dung/01-dang-nhap.png)',
      '![ngoài](huong-dan-su-dung/../bi-mat.png) ![khác](anh/khac.png) [tài liệu](huong-dan-su-dung/ghi-chu.txt)',
    ].join('\n')

    expect(referencedImages(markdown)).toEqual(['01-dang-nhap.png', 'ta-01.png'])
  })

  it('đọc kích thước ảnh PNG ở phần đầu file; file khác thì không', () => {
    expect(pngSize(fakePng(791, 954))).toEqual([791, 954])
    expect(pngSize(Buffer.from('GIF89a................................'))).toBeNull()
    expect(pngSize(fakePng(10, 10).subarray(0, 20))).toBeNull()
  })

  it('mô-đun ảo có nội dung hướng dẫn và kích thước ảnh; bản build chép đúng các ảnh được dùng', () => {
    const docs = docsWith('# HD\n\n![a](huong-dan-su-dung/a.png)\n\n<img src="huong-dan-su-dung/thieu.png" alt="t">', {
      'a.png': fakePng(800, 600),
      'khong-dung.png': fakePng(10, 10),
    })
    const plugin = userGuide(docs)
    const { context, warnings, emitted } = buildContext()

    const id = call(plugin.resolveId, context, USER_GUIDE_MODULE) as string
    expect(id).toBe('\0virtual:user-guide')
    expect(call(plugin.resolveId, context, 'react')).toBeUndefined()
    const code = call(plugin.load, context, id) as string
    expect(code).toContain('export const markdown = "# HD')
    expect(code).toContain('export const imageSizes = {"a.png":[800,600]}')

    call(plugin.generateBundle, context)
    expect(emitted.map((file) => file.fileName)).toEqual(['huong-dan-su-dung/a.png'])
    expect(warnings).toEqual([expect.stringContaining('huong-dan-su-dung/thieu.png')])
  })

  it('không có hướng dẫn (build chỉ có thư mục frontend): mô-đun rỗng, có cảnh báo, build vẫn chạy', () => {
    const plugin = userGuide(docsWith(null, {}))
    const { context, warnings, emitted } = buildContext()

    const code = call(plugin.load, context, '\0virtual:user-guide') as string
    expect(code).toContain('export const markdown = ""')
    expect(code).toContain('export const imageSizes = {}')
    call(plugin.generateBundle, context)
    expect(emitted).toEqual([])
    expect(warnings).toHaveLength(1)
  })

  it('hướng dẫn thật: mọi ảnh được dùng đều có file PNG trong docs/huong-dan-su-dung', () => {
    const docs = path.resolve(path.dirname(fileURLToPath(import.meta.url)), '../../docs')
    const names = referencedImages(fs.readFileSync(path.join(docs, 'huong-dan-su-dung.md'), 'utf8'))

    expect(names.length).toBeGreaterThan(100)
    const broken = names.filter((name) => {
      const file = path.join(docs, USER_GUIDE_IMAGE_DIR, name)
      return !fs.existsSync(file) || pngSize(fs.readFileSync(file).subarray(0, 24)) === null
    })
    expect(broken).toEqual([])
  })
})
