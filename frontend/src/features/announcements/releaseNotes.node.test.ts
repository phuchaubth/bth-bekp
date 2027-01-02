import { readFileSync } from 'node:fs'
import { resolve } from 'node:path'
import { describe, expect, it } from 'vitest'
import { composeUpdate, newNotes, RELEASE_NOTES } from './releaseNotes'

describe('Nội dung cập nhật cho người dùng (quyết định 144)', () => {
  it('mới nhất trước, và quyết định mới nhất trong tài liệu đã có mục ở đây', () => {
    const ids = RELEASE_NOTES.map((note) => note.id)
    expect(ids).toEqual([...new Set(ids)].sort((a, b) => b - a))
    const plan = readFileSync(resolve(process.cwd(), '../docs/KE_HOACH_TRIEN_KHAI.md'), 'utf8')
    const decisions = [...plan.matchAll(/^\| (\d{1,3}) \| /gm)].map((m) => Number(m[1]))
    expect(ids[0], 'Thêm mục cho quyết định mới vào releaseNotes.ts').toBe(Math.max(...decisions))
  })

  it('chỉ lấy mục chưa thông báo; lần đầu lấy 3 mục mới nhất', () => {
    expect(newNotes(null)).toHaveLength(3)
    expect(newNotes(142).every((note) => note.id > 142)).toBe(true)
    expect(newNotes(RELEASE_NOTES[0].id)).toEqual([])
  })

  it('soạn sẵn tiêu đề có số gói và từng mục', () => {
    const content = composeUpdate(RELEASE_NOTES.slice(0, 1), 271)
    expect(content.title).toBe('Cập nhật phần mềm – gói 271')
    expect(content.blocks.filter((b) => b.type === 'Bullet')).toHaveLength(RELEASE_NOTES[0].items.length)
    expect(composeUpdate([], null).title).toBe('Cập nhật phần mềm')
  })
})
