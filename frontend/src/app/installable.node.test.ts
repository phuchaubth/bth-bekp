import { existsSync, readFileSync } from 'node:fs'
import { dirname, join } from 'node:path'
import { fileURLToPath } from 'node:url'
import { describe, expect, it } from 'vitest'
import { APP_NAME, APP_TAGLINE } from './product'
import { BRAND } from './theme'

/**
 * Cài lên màn hình chính điện thoại (quyết định 97): trang có manifest, biểu tượng PNG đúng kích thước, thẻ meta cho iPhone;
 * không đăng ký service worker khi mở trang (không lưu dữ liệu để dùng ngoại tuyến, không giữ giao diện cũ sau khi cài gói mới). Service
 * worker duy nhất là /sw.js, chỉ đăng ký khi người dùng bật thông báo đẩy (quyết định 98), không có fetch, không có bộ nhớ đệm.
 */
const ROOT = join(dirname(fileURLToPath(import.meta.url)), '..', '..')
const PUBLIC = join(ROOT, 'public')

interface ManifestIcon {
  src: string
  sizes: string
  type: string
  purpose: string
}

function manifest() {
  return JSON.parse(readFileSync(join(PUBLIC, 'manifest.json'), 'utf8')) as {
    name: string
    short_name: string
    start_url: string
    scope: string
    display: string
    theme_color: string
    icons: ManifestIcon[]
  }
}

/** Rộng, cao của ảnh PNG đọc từ khối IHDR (byte 16–23). */
function pngSize(file: string): [number, number] {
  const bytes = readFileSync(join(PUBLIC, file))
  expect([...bytes.subarray(0, 8)]).toEqual([0x89, 0x50, 0x4e, 0x47, 0x0d, 0x0a, 0x1a, 0x0a])
  return [bytes.readUInt32BE(16), bytes.readUInt32BE(20)]
}

describe('cài lên màn hình chính (quyết định 97)', () => {
  it('index.html trỏ tới manifest, biểu tượng iPhone và màu thanh trạng thái của phần mềm', () => {
    const html = readFileSync(join(ROOT, 'index.html'), 'utf8')
    expect(html).toContain('<link rel="manifest" href="/manifest.json" />')
    expect(html).toContain('<link rel="apple-touch-icon" href="/apple-touch-icon.png" />')
    expect(html).toContain('<meta name="apple-mobile-web-app-capable" content="yes" />')
    expect(html).toContain(`<meta name="theme-color" content="${BRAND}" />`)
    expect(pngSize('apple-touch-icon.png')).toEqual([180, 180])
  })

  it('tiêu đề tab, tên biểu tượng iPhone và manifest ghi cùng tên phần mềm với giao diện (quyết định 121)', () => {
    const html = readFileSync(join(ROOT, 'index.html'), 'utf8')
    expect(APP_NAME).toBe('BTH-DOP')
    expect(html).toContain(`<title>${APP_NAME}</title>`)
    expect(html).toContain(`<meta name="apple-mobile-web-app-title" content="${APP_NAME}" />`)
    const app = manifest()
    expect(app.short_name).toBe(APP_NAME)
    expect(app.name).toBe(`${APP_NAME} – ${APP_TAGLINE}`)
    expect(JSON.stringify(app)).not.toMatch(/Phiếu đồng thuận/)
  })

  it('manifest mở toàn màn hình từ trang chủ, có biểu tượng 192, 512 và biểu tượng bo theo hệ điều hành', () => {
    const app = manifest()
    expect(app.short_name.length).toBeLessThanOrEqual(16)
    expect(app).toMatchObject({ start_url: '/', scope: '/', display: 'standalone', theme_color: BRAND })
    for (const icon of app.icons) {
      // Đường dẫn tuyệt đối từ gốc trang: mở ở trang con (ví dụ /meetings/…) vẫn tải được.
      expect(icon.src.startsWith('/')).toBe(true)
      expect(icon.type).toBe('image/png')
      const [width, height] = pngSize(icon.src.slice(1))
      expect(`${width}x${height}`).toBe(icon.sizes)
    }
    expect(app.icons.filter((icon) => icon.purpose === 'any').map((icon) => icon.sizes)).toEqual(['192x192', '512x512'])
    expect(app.icons.some((icon) => icon.purpose === 'maskable')).toBe(true)
  })

  it('không có service worker lưu trang: điện thoại không giữ dữ liệu, không giữ giao diện cũ', () => {
    expect(readFileSync(join(ROOT, 'index.html'), 'utf8')).not.toMatch(/serviceWorker/)
    expect(existsSync(join(PUBLIC, 'service-worker.js'))).toBe(false)
    // sw.js chỉ nhận thông báo đẩy (quyết định 98).
    const worker = readFileSync(join(PUBLIC, 'sw.js'), 'utf8')
    expect(worker).not.toMatch(/addEventListener\(['"]fetch['"]/)
    expect(worker).not.toMatch(/caches/)
  })
})
