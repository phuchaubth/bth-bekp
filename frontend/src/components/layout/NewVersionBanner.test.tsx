import { focusManager } from '@tanstack/react-query'
import { screen, waitFor } from '@testing-library/react'
import { afterEach, describe, expect, it, vi } from 'vitest'
import { baseRoutes, session } from '../../test/fixtures'
import { mockApi } from '../../test/mockApi'
import { renderApp } from '../../test/renderApp'

// Quyết định 154: máy đang chạy giao diện của gói cũ thì báo có bản mới.
const TITLE = /Phần mềm đã có bản mới/
const open = (running: string, deployed: () => unknown) => {
  vi.stubEnv('VITE_APP_PACKAGE', running)
  const { calls } = mockApi({ ...baseRoutes(session()), 'GET /version.json': deployed })
  renderApp('/')
  return () => calls.filter((c) => c.path === '/version.json').length
}

afterEach(() => {
  vi.unstubAllEnvs()
  focusManager.setFocused(undefined)
})

describe('Báo có bản mới', () => {
  it('gói trên máy chủ khác gói đang chạy thì hiện nút Tải lại', async () => {
    open('278', () => ({ package: 279 }))
    expect(await screen.findByText(TITLE)).toBeInTheDocument()
    expect(screen.getByRole('button', { name: /Tải lại/ })).toBeEnabled()
  })

  it.each([
    ['cùng gói', () => ({ package: 279 })],
    ['không có file, máy chủ trả trang chủ', () => new Response('<!doctype html>', { status: 200 })],
    ['file sai', () => ({ package: 'x' })],
    ['máy chủ lỗi', () => new Response(null, { status: 503 })],
  ])('%s thì không báo', async (_, deployed) => {
    const asked = open('279', deployed)
    await waitFor(() => expect(asked()).toBe(1))
    await screen.findAllByText('Bác sĩ Demo')
    expect(screen.queryByText(TITLE)).not.toBeInTheDocument()
  })

  it('bản phát triển không hỏi máy chủ', async () => {
    const asked = open('', () => ({ package: 279 }))
    await screen.findAllByText('Bác sĩ Demo')
    expect(asked()).toBe(0)
  })
})
