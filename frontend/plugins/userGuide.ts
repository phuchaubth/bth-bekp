import fs from 'node:fs'
import path from 'node:path'
import type { Plugin } from 'vite'

/** Mô-đun ảo chứa nội dung hướng dẫn sử dụng (quyết định 79): `import { markdown } from 'virtual:user-guide'`. */
export const USER_GUIDE_MODULE = 'virtual:user-guide'

/** Thư mục ảnh của hướng dẫn, cùng tên trong `docs/` và trong thư mục giao diện đã build (ảnh phục vụ tĩnh). */
export const USER_GUIDE_IMAGE_DIR = 'huong-dan-su-dung'

const RESOLVED = '\0' + USER_GUIDE_MODULE
const IMAGE_NAME = /^[A-Za-z0-9._-]+\.(png|jpe?g)$/i
const IMAGE_TYPES: Record<string, string> = { '.png': 'image/png', '.jpg': 'image/jpeg', '.jpeg': 'image/jpeg' }

/** Tên các ảnh hướng dẫn được dùng trong nội dung (ảnh dạng Markdown và thẻ img), không lặp. */
export function referencedImages(markdown: string): string[] {
  const names = new Set<string>()
  const pattern = new RegExp(`${USER_GUIDE_IMAGE_DIR}/([A-Za-z0-9._-]+\\.(?:png|jpe?g))`, 'gi')
  for (const match of markdown.matchAll(pattern)) {
    names.add(match[1])
  }
  return [...names].sort()
}

/** Kích thước ảnh PNG (rộng, cao) đọc ở phần đầu file; không phải PNG thì null. */
export function pngSize(header: Uint8Array): [number, number] | null {
  const view = new DataView(header.buffer, header.byteOffset, header.byteLength)
  const isPng = header.byteLength >= 24 && view.getUint32(0) === 0x89504e47 && view.getUint32(12) === 0x49484452 // "IHDR"
  return isPng ? [view.getUint32(16), view.getUint32(20)] : null
}

function readPngSize(file: string): [number, number] | null {
  const fd = fs.openSync(file, 'r')
  try {
    const header = new Uint8Array(24)
    fs.readSync(fd, header, 0, 24, 0)
    return pngSize(header)
  } finally {
    fs.closeSync(fd)
  }
}

/**
 * Hướng dẫn sử dụng trong phần mềm (quyết định 79): đưa `docs/huong-dan-su-dung.md` vào bản build dưới dạng mô-đun ảo (chỉ trang
 * Hỗ trợ tải) và chép các ảnh hướng dẫn được dùng vào `dist/huong-dan-su-dung/` (máy chủ web phục vụ như file tĩnh). Mô-đun có cả
 * kích thước từng ảnh để trang chừa sẵn chỗ (mở thẳng một mục ở giữa phần thì ảnh phía trên tải sau không đẩy lệch chỗ đang đọc).
 * Khi chạy thử (vite dev) ảnh được đọc thẳng từ `docs/`. Không có thư mục `docs` (ví dụ build trong Docker chỉ chép thư mục
 * frontend) thì trang Hỗ trợ báo bản này không kèm hướng dẫn, build vẫn chạy.
 */
export function userGuide(docsDir: string): Plugin {
  const markdownFile = path.join(docsDir, 'huong-dan-su-dung.md')
  const imageDir = path.join(docsDir, USER_GUIDE_IMAGE_DIR)
  const readMarkdown = () => (fs.existsSync(markdownFile) ? fs.readFileSync(markdownFile, 'utf8') : '')
  const imageSizes = (markdown: string) => {
    const sizes: Record<string, [number, number]> = {}
    for (const name of referencedImages(markdown)) {
      const file = path.join(imageDir, name)
      const size = fs.existsSync(file) ? readPngSize(file) : null
      if (size) {
        sizes[name] = size
      }
    }
    return sizes
  }

  return {
    name: 'user-guide',
    resolveId(id) {
      return id === USER_GUIDE_MODULE ? RESOLVED : undefined
    },
    load(id) {
      if (id !== RESOLVED) {
        return undefined
      }
      if (fs.existsSync(markdownFile)) {
        this.addWatchFile(markdownFile)
      } else {
        this.warn(`Không thấy ${markdownFile}: bản build này không kèm hướng dẫn sử dụng.`)
      }
      const markdown = readMarkdown()
      return `export const markdown = ${JSON.stringify(markdown)}\nexport const imageSizes = ${JSON.stringify(imageSizes(markdown))}\n`
    },
    configureServer(server) {
      server.middlewares.use(`/${USER_GUIDE_IMAGE_DIR}/`, (req, res, next) => {
        let name = ''
        try {
          name = decodeURIComponent((req.url ?? '').split('?')[0].replace(/^\/+/, ''))
        } catch {
          // Địa chỉ mã hóa sai: không phải ảnh hướng dẫn.
        }
        // Chỉ tên file trong thư mục ảnh (không có "/"), không ra ngoài thư mục.
        const file = path.join(imageDir, name)
        if (!IMAGE_NAME.test(name) || !fs.existsSync(file)) {
          next()
          return
        }
        res.setHeader('Content-Type', IMAGE_TYPES[path.extname(name).toLowerCase()] ?? 'application/octet-stream')
        fs.createReadStream(file).pipe(res)
      })
    },
    generateBundle() {
      for (const name of referencedImages(readMarkdown())) {
        const file = path.join(imageDir, name)
        if (!fs.existsSync(file)) {
          this.warn(`Hướng dẫn sử dụng dùng ảnh ${USER_GUIDE_IMAGE_DIR}/${name} nhưng không có file.`)
          continue
        }
        this.emitFile({ type: 'asset', fileName: `${USER_GUIDE_IMAGE_DIR}/${name}`, source: fs.readFileSync(file) })
      }
    },
  }
}
