import { screen } from '@testing-library/react'
import { describe, expect, it, vi } from 'vitest'
import { Permissions } from '../../auth/permissions'
import { baseRoutes, session } from '../../test/fixtures'
import { mockApi } from '../../test/mockApi'
import { renderApp } from '../../test/renderApp'

// Hướng dẫn chỉ có một phần của bệnh viện, không có phần giới thiệu và phần Gửi mẫu cận lâm sàng (giả lập).
vi.mock('virtual:user-guide', () => ({ markdown: '<a id="kiem-tra"></a>\n\n## 7. Kiểm tra\n\nNội dung (giả lập).\n', imageSizes: {} }))

describe('Trang Hỗ trợ khi tài khoản không đọc được phần nào của hướng dẫn', () => {
  it('báo rõ chưa được cấp quyền, không hiện mục lục rỗng (quyết định 122)', async () => {
    // Tài khoản đơn vị gửi mẫu chỉ đọc phần Gửi mẫu cận lâm sàng; bản hướng dẫn này không có phần đó.
    mockApi(baseRoutes(session({ departmentId: null, departmentName: null, permissions: [Permissions.SamplesRegister, Permissions.AccessRemote] })))
    renderApp('/ho-tro?muc=7')

    expect(await screen.findByText('Tài khoản của bạn chưa được cấp quyền dùng tính năng nào có hướng dẫn')).toBeInTheDocument()
    expect(screen.queryByRole('navigation', { name: 'Mục lục hướng dẫn' })).not.toBeInTheDocument()
    expect(screen.queryByRole('textbox', { name: 'Tìm trong hướng dẫn' })).not.toBeInTheDocument()
    expect(screen.queryByRole('heading', { name: '7. Kiểm tra' })).not.toBeInTheDocument()
  })
})
