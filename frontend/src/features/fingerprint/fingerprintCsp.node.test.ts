import { readFileSync } from 'node:fs'
import { dirname, join } from 'node:path'
import { fileURLToPath } from 'node:url'
import { describe, expect, it } from 'vitest'
import { FINGERPRINT_HELPER_ORIGIN } from './fingerprintOrigin'

// CSP của trang web nằm ở hai nơi phải giống hệt nhau (nginx trong Docker, web.config khi IIS phục vụ). Kiosk Windows gọi chương
// trình điểm chỉ trên chính máy kiosk (quyết định 130), nên connect-src thêm đúng địa chỉ đó; thiếu thì kiosk chỉ ký tay.
const here = dirname(fileURLToPath(import.meta.url))
// Bỏ thư mục nhan-chu (quyết định 153): CSP riêng, kiểm ở plugins/textReader.test.ts.
const NGINX = readFileSync(join(here, '../../../nginx.conf'), 'utf8').replace(/location \/nhan-chu\/ \{[^}]*\}/, '')
const IIS = readFileSync(join(here, '../../../../deploy/iis/web.frontend.config'), 'utf8')

/** Giá trị CSP duy nhất trong tệp. */
function onlyCsp(text: string, pattern: RegExp): string {
  const found = [...text.matchAll(pattern)].map((match) => match[1])
  if (found.length !== 1) {
    throw new Error(`Cần đúng một Content-Security-Policy, tìm thấy ${found.length}.`)
  }
  return found[0]
}

function directives(csp: string): Record<string, string> {
  return Object.fromEntries(
    csp
      .split(';')
      .map((part) => part.trim())
      .filter((part) => part.length > 0)
      .map((part) => {
        const [name, ...values] = part.split(/\s+/)
        return [name, values.join(' ')]
      }),
  )
}

const nginxCsp = () => onlyCsp(NGINX, /add_header Content-Security-Policy "([^"]*)" always;/g)
const iisCsp = () => onlyCsp(IIS, /<add name="Content-Security-Policy" value="([^"]*)" \/>/g)

describe('CSP của trang web và chương trình điểm chỉ (quyết định 130)', () => {
  it('nginx.conf và web.frontend.config của IIS có cùng một CSP', () => {
    expect(iisCsp()).toBe(nginxCsp())
  })

  it('connect-src đúng là trang web và chương trình điểm chỉ trên máy kiosk, không thêm địa chỉ nào khác', () => {
    expect(directives(nginxCsp())['connect-src']).toBe(`'self' ${FINGERPRINT_HELPER_ORIGIN}`)
    expect(directives(iisCsp())['connect-src']).toBe(`'self' ${FINGERPRINT_HELPER_ORIGIN}`)
  })

  it('các chỉ thị khác giữ nguyên như trước', () => {
    expect(directives(nginxCsp())).toEqual({
      'default-src': "'self'",
      'img-src': "'self' data: blob:",
      'style-src': "'self' 'unsafe-inline'",
      'script-src': "'self'",
      'connect-src': `'self' ${FINGERPRINT_HELPER_ORIGIN}`,
      'frame-src': 'blob:',
      'frame-ancestors': "'none'",
      'base-uri': "'self'",
      'form-action': "'self'",
    })
  })

  it('chương trình điểm chỉ chỉ ở địa chỉ loopback, cổng cố định', () => {
    expect(FINGERPRINT_HELPER_ORIGIN).toBe('http://127.0.0.1:18130')
  })
})
