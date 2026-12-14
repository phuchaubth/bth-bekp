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
})
