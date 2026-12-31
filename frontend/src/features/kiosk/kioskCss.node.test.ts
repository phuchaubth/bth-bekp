// @vitest-environment jsdom
import { readFileSync } from 'node:fs'
import { dirname, join } from 'node:path'
import { fileURLToPath } from 'node:url'
import { beforeEach, describe, expect, it } from 'vitest'

/**
 * Thứ tự ưu tiên của kiosk.css cho các nút. Vitest chạy với `css: false` (không tính kiểu như trình duyệt), nên test tự áp quy
 * tắc ưu tiên của CSS lên các quy tắc thật của kiosk.css: quy tắc khớp có `!important`, rồi độ ưu tiên cao hơn, rồi viết sau thì
 * thắng. Quy tắc chung cho mọi nút (`font: inherit`, `color: inherit`) từng viết `.kiosk button`, độ ưu tiên cao hơn quy tắc một
 * lớp như `.kiosk-btn`: nút "Quay lại" mất cỡ chữ 28, độ đậm 600 đã thiết kế, nút chụp ảnh mã QR mất màu.
 */
const SOURCE = readFileSync(join(dirname(fileURLToPath(import.meta.url)), 'kiosk.css'), 'utf8')

/** Tệp *.node.test.ts được kiểm tra kiểu không có DOM; khi chạy là jsdom: chỉ khai báo phần DOM test dùng. */
interface TestElement {
  className: string
  innerHTML: string
  matches(selector: string): boolean
  querySelector(selector: string): TestElement | null
  querySelectorAll(selector: string): Iterable<TestElement>
  toggleAttribute(name: string, force?: boolean): boolean
}
const { document } = globalThis as unknown as { document: { createElement(tagName: string): TestElement } }

interface Declared {
  value: string
  important: boolean
}

interface Rule {
  selector: string
  order: number
  declarations: Map<string, Declared>
}

/** `font` là viết tắt: `font: inherit` đặt lại cả kiểu chữ, độ đậm, cỡ chữ, giãn dòng, phông. */
const SHORTHANDS: Record<string, string[]> = {
  font: ['font-style', 'font-weight', 'font-size', 'line-height', 'font-family'],
}

const RULES: Rule[] = [...SOURCE.replace(/\/\*[\s\S]*?\*\//g, '').matchAll(/([^{}]+)\{([^{}]*)\}/g)].flatMap(
  ([, selectors, body], order) => {
    const declarations = new Map<string, Declared>()
    for (const declaration of body!.split(';')) {
      const colon = declaration.indexOf(':')
      if (colon < 0) {
        continue
      }
      const property = declaration.slice(0, colon).trim()
      const raw = declaration.slice(colon + 1).trim()
      const declared = { value: raw.replace(/\s*!important$/, ''), important: raw.endsWith('!important') }
      for (const longhand of SHORTHANDS[property] ?? [property]) {
        declarations.set(longhand, declared)
      }
    }
    return selectors!.split(',').map((selector) => ({ selector: selector.trim(), order, declarations }))
  },
)

/**
 * Độ ưu tiên [id, lớp, thẻ] của một bộ chọn trong kiosk.css: lớp, thuộc tính, lớp giả (`:disabled`) tính là lớp; thẻ và phần tử
 * giả tính là thẻ; `:where(…)` không tính. Bộ chọn có hàm khác (`:is()`, `:not()`…) thì báo lỗi để bổ sung test.
 */
function specificity(selector: string): number[] {
  const rest = selector.replace(/:where\([^()]*\)/g, ' ')
  if (/:[\w-]+\(/.test(rest)) {
    throw new Error(`Test chưa tính độ ưu tiên của bộ chọn: ${selector}`)
  }
  const ids = rest.match(/#[\w-]+/g)?.length ?? 0
  const classes = rest.match(/\.[\w-]+|\[[^\]]*\]|(?<!:):[\w-]+/g)?.length ?? 0
  const types = rest.replace(/\[[^\]]*\]/g, '').match(/(?:^|[\s>+~])[a-z][\w-]*|::[\w-]+/gi)?.length ?? 0
  return [ids, classes, types]
}

function compare(a: number[], b: number[]): number {
  const index = a.findIndex((value, i) => value !== b[i])
  return index < 0 ? 0 : a[index]! - b[index]!
}

/** Giá trị kiosk.css thắng cho một thuộc tính của phần tử, kèm bộ chọn và độ ưu tiên của quy tắc thắng. */
function cascaded(element: TestElement, property: string) {
  let best: { declared: Declared; selector: string; key: number[] } | undefined
  for (const rule of RULES) {
    const declared = rule.declarations.get(property)
    // Quy tắc cho phần tử giả (`::before`) không áp cho chính phần tử.
    if (!declared || rule.selector.includes('::') || !element.matches(rule.selector)) {
      continue
    }
    const key = [declared.important ? 1 : 0, ...specificity(rule.selector), rule.order]
    if (!best || compare(key, best.key) > 0) {
      best = { declared, selector: rule.selector, key }
    }
  }
  return best && { value: best.declared.value, selector: best.selector, specificity: best.key.slice(1, 4) }
}

/** Các nút như trên các màn hình kiosk (đầu trang, quét, nhập mã, câu hỏi, ký, chân trang). */
const KIOSK = `
  <header class="kiosk-header">
    <button type="button" class="kiosk-logo"></button>
    <button type="button" class="kiosk-btn small">Làm lại từ đầu</button>
  </header>
  <main class="kiosk-main">
    <button type="button" class="kiosk-photo-link">Quét mãi chưa được? Chạm để chụp ảnh mã QR</button>
    <div class="kiosk-segmented"><button type="button" role="radio" aria-checked="false">Mã y tế</button></div>
    <div class="kiosk-choices"><button type="button" role="radio" aria-checked="false" class="kiosk-choice">Khám dịch vụ</button></div>
    <div class="kiosk-keyboard">
      <div class="kiosk-keyboard-row">
        <button type="button" class="kiosk-key">a</button>
        <button type="button" class="kiosk-key vn">ă</button>
      </div>
    </div>
    <div class="kiosk-keypad"><button type="button">1</button></div>
    <div class="kiosk-statement-chips"><button type="button" aria-pressed="false">Tôi đã nghe, hiểu và đồng ý</button></div>
    <div class="kiosk-signature"><button type="button" class="ant-btn">Ký lại</button></div>
  </main>
  <footer class="kiosk-footer">
    <button type="button" class="kiosk-btn">Quay lại</button>
    <button type="button" class="kiosk-btn primary">Tiếp tục</button>
  </footer>`

const k = (points: number) => `calc(var(--k) * ${points})`

describe('kiosk.css: mỗi nút theo lớp riêng của nút, quy tắc chung cho mọi nút không đè lên', () => {
  let kiosk: TestElement
  beforeEach(() => {
    kiosk = document.createElement('div')
    kiosk.className = 'kiosk'
    kiosk.innerHTML = KIOSK
  })

  const values = (selector: string, properties: string[]) => {
    const button = kiosk.querySelector(selector)
    if (!button) {
      throw new Error(`Không có nút ${selector}`)
    }
    return Object.fromEntries(properties.map((property) => [property, cascaded(button, property)?.value]))
  }

  it.each([
    { name: 'nút thường "Quay lại" (.kiosk-btn)', selector: '.kiosk-footer .kiosk-btn:not(.primary)', expected: { 'font-size': k(28), 'font-weight': '600', color: 'inherit', cursor: 'pointer' } },
    { name: 'nút chính "Tiếp tục" (.kiosk-btn.primary)', selector: '.kiosk-btn.primary', expected: { 'font-size': k(32), 'font-weight': '700', color: '#fff', cursor: 'pointer' } },
    { name: 'nút nhỏ "Làm lại từ đầu" (.kiosk-btn.small)', selector: '.kiosk-btn.small', expected: { 'font-size': k(24), 'font-weight': '600' } },
    { name: 'nút chụp ảnh mã QR (.kiosk-photo-link)', selector: '.kiosk-photo-link', expected: { 'font-size': k(26), color: 'var(--brand-dark)', cursor: 'pointer' } },
    { name: 'lựa chọn lớn (.kiosk-choice)', selector: '.kiosk-choice', expected: { 'font-size': k(32), 'font-weight': '600', 'line-height': '1.3' } },
    { name: 'phím chữ (.kiosk-key)', selector: '.kiosk-key:not(.vn)', expected: { 'font-size': k(30) } },
    { name: 'phím chữ tiếng Việt (.kiosk-key.vn)', selector: '.kiosk-key.vn', expected: { 'font-size': k(30), 'font-weight': '700', color: 'var(--brand-dark)' } },
    { name: 'chọn loại mã (.kiosk-segmented button)', selector: '.kiosk-segmented button', expected: { 'font-size': k(30), 'font-weight': '600', color: 'var(--brand-dark)' } },
    { name: 'bàn phím số (.kiosk-keypad button)', selector: '.kiosk-keypad button', expected: { 'font-size': k(42), 'font-weight': '600' } },
    { name: 'lời xác nhận (.kiosk-statement-chips button)', selector: '.kiosk-statement-chips button', expected: { 'font-size': k(24), 'font-weight': '600' } },
    { name: 'logo (không có chữ riêng: theo khung kiosk)', selector: '.kiosk-logo', expected: { 'font-size': 'inherit', color: 'inherit', cursor: 'pointer' } },
  ])('$name', ({ selector, expected }) => {
    expect(values(selector, Object.keys(expected))).toEqual(expected)
  })

  it('nút đang khóa mờ đi, con trỏ "cấm"; trạng thái khóa riêng của nút chụp ảnh mã QR vẫn thắng', () => {
    for (const button of kiosk.querySelectorAll('button')) {
      button.toggleAttribute('disabled', true)
    }

    expect(values('.kiosk-footer .kiosk-btn:not(.primary)', ['opacity', 'cursor', 'font-size'])).toEqual({
      opacity: '0.5',
      cursor: 'not-allowed',
      'font-size': k(28),
    })
    expect(values('.kiosk-photo-link', ['opacity', 'cursor', 'color'])).toEqual({
      opacity: '0.5',
      cursor: 'default',
      color: '#5b7472',
    })
  })

  it('nút "Ký lại" (Ant Design) của khung ký: cỡ chữ kiosk; chữ, màu theo kiosk thắng quy tắc một lớp của Ant Design', () => {
    const retry = kiosk.querySelector('.ant-btn')!
    expect(cascaded(retry, 'font-size')?.value).toBe(k(24))
    expect(cascaded(retry, 'font-weight')?.value).toBe('600')
    // Ant Design tạo kiểu nút bằng `:where(.css-…).ant-btn` (một lớp), các trạng thái (di chuột, khóa) bằng hai lớp trở lên.
    for (const property of ['color', 'font-family', 'line-height']) {
      const winner = cascaded(retry, property)!
      expect(winner.value).toBe('inherit')
      expect(compare(winner.specificity, [0, 1, 0])).toBeGreaterThan(0)
      expect(compare(winner.specificity, [0, 2, 0])).toBeLessThan(0)
    }
  })
})

describe('kiosk.css', () => {
  it('logo kiosk không cho trình duyệt kéo, thu phóng trang: đầu ngón nhích vài milimét không huỷ lượt giữ 3 giây (pointercancel)', () => {
    expect(SOURCE).toMatch(/\.kiosk-logo\s*\{[^}]*touch-action:\s*none;/)
  })

  it('gõ bằng bàn phím của máy (quyết định 128): chữ trong ô từ 16px (iPhone không tự phóng to), chọn được chữ, khung cao bằng phần nhìn thấy', () => {
    expect(CSS).toMatch(/\.kiosk\.device-keyboard \.kiosk-input\s*\{[^}]*font-size:\s*max\(16px,[^}]*-webkit-user-select:\s*text;/)
    expect(CSS).toMatch(/\.kiosk\.device-keyboard \.kiosk-input\.large\s*\{[^}]*font-size:\s*max\(16px,/)
    expect(CSS).toMatch(/@supports \(height: 100dvh\)\s*\{\s*\.kiosk\.device-keyboard\s*\{\s*height:\s*100dvh;/)
  })
})
