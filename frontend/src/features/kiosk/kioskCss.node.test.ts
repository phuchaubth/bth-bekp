import { readFileSync } from 'node:fs'
import { dirname, join } from 'node:path'
import { fileURLToPath } from 'node:url'
import { describe, expect, it } from 'vitest'

// Vitest không nạp CSS (css: false) nên đọc thẳng tệp.
const CSS = readFileSync(join(dirname(fileURLToPath(import.meta.url)), 'kiosk.css'), 'utf8')

describe('kiosk.css', () => {
  it('logo kiosk không cho trình duyệt kéo, thu phóng trang: đầu ngón nhích vài milimét không huỷ lượt giữ 3 giây (pointercancel)', () => {
    expect(CSS).toMatch(/\.kiosk-logo\s*\{[^}]*touch-action:\s*none;/)
  })

  it('gõ bằng bàn phím của máy (quyết định 128): chữ trong ô từ 16px (iPhone không tự phóng to), chọn được chữ, khung cao bằng phần nhìn thấy', () => {
    expect(CSS).toMatch(/\.kiosk\.device-keyboard \.kiosk-input\s*\{[^}]*font-size:\s*max\(16px,[^}]*-webkit-user-select:\s*text;/)
    expect(CSS).toMatch(/\.kiosk\.device-keyboard \.kiosk-input\.large\s*\{[^}]*font-size:\s*max\(16px,/)
    expect(CSS).toMatch(/@supports \(height: 100dvh\)\s*\{\s*\.kiosk\.device-keyboard\s*\{\s*height:\s*100dvh;/)
  })
})
