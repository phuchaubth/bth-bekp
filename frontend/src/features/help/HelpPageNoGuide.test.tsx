import { screen } from '@testing-library/react'
import { describe, expect, it, vi } from 'vitest'
import { baseRoutes, session } from '../../test/fixtures'
import { mockApi } from '../../test/mockApi'
import { renderApp } from '../../test/renderApp'

// Bản build không có thư mục docs (plugins/userGuide.ts trả chuỗi rỗng).
vi.mock('virtual:user-guide', () => ({ markdown: '', imageSizes: {} }))

describe('Trang Hỗ trợ khi bản cài không kèm hướng dẫn', () => {
  it('báo rõ cần cài lại gói đầy đủ, không hiện mục lục rỗng', async () => {
    mockApi(baseRoutes(session()))
    renderApp('/ho-tro?muc=8.8')

    expect(await screen.findByText('Bản cài này chưa kèm hướng dẫn sử dụng')).toBeInTheDocument()
    expect(screen.queryByRole('navigation', { name: 'Mục lục hướng dẫn' })).not.toBeInTheDocument()
    expect(screen.queryByRole('textbox', { name: 'Tìm trong hướng dẫn' })).not.toBeInTheDocument()
  })
})
