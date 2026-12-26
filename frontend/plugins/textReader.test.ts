import { readFileSync } from 'node:fs'
import { dirname, join } from 'node:path'
import { fileURLToPath } from 'node:url'
import { describe, expect, it } from 'vitest'
import { textReader } from './textReader.ts'

const root = join(dirname(fileURLToPath(import.meta.url)), '..')
const read = (path: string) => readFileSync(join(root, path), 'utf8')
const modules = join(root, 'node_modules')

describe('Bộ đọc chữ trong hình phục vụ từ máy chủ của bệnh viện (quyết định 153)', () => {
  it('bản build có đủ ba file, giao diện chỉ dùng đúng ba file đó', () => {
    const files: { fileName: string; source: Uint8Array }[] = []
    const { generateBundle } = textReader(modules)
    ;(generateBundle as (this: unknown) => void).call({ emitFile: (f: (typeof files)[number]) => files.push(f) })
    expect(files.map((f) => f.fileName)).toEqual(['nhan-chu/worker.min.js', 'nhan-chu/core.wasm.js', 'nhan-chu/vie.traineddata.gz'])
    expect(files.every((f) => f.source.length > 100_000)).toBe(true)
    const source = read('src/features/chat/findPrivate.ts')
    for (const part of ['${folder}/worker.min.js', '${folder}/core.wasm.js', 'langPath: folder', 'workerBlobURL: false']) expect(source).toContain(part)
  })

  it('chỉ thư mục nhan-chu được chạy WebAssembly, và chỉ gọi được chính máy chủ', () => {
    const csp = "default-src 'none'; script-src 'self' 'wasm-unsafe-eval'; connect-src 'self'; frame-ancestors 'none'"
    const own = /location \/nhan-chu\/ \{[^}]*\}/
    expect(read('nginx.conf').match(own)![0]).toContain(`Content-Security-Policy "${csp}" always;`)
    expect(read('nginx.conf').replace(own, '')).not.toContain('wasm-unsafe-eval')
    expect(read('../deploy/iis/web.nhan-chu.config')).toContain(`value="${csp}"`)
    expect(read('../deploy/iis/web.frontend.config')).not.toContain('wasm-unsafe-eval')
  })

  it('gói cài và script cài có chép web.config của thư mục', () => {
    expect(read('../.github/workflows/package-iis.yml')).toContain('cp ../deploy/iis/web.nhan-chu.config "$OUT/ConsentWeb/nhan-chu/web.config"')
    expect(read('../deploy/iis/cap-nhat-moi-truong.ps1')).toContain("'nhan-chu\\web.config') -Force")
  })
})
