import { screen, waitFor } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { afterEach, describe, expect, it } from 'vitest'
import { networkAccessStore } from '../api/networkAccessStore'
import { anonymous, baseRoutes, session } from '../test/fixtures'
import { mockApi, problem } from '../test/mockApi'
import { renderApp } from '../test/renderApp'

// Quyết định 80: tài khoản chỉ dùng được trong mạng bệnh viện, máy chủ trả 403 mã auth.outside_network khi ở ngoài.
const OUTSIDE = 'auth.outside_network'
const BLOCKED = 'Bạn đang truy cập từ ngoài mạng của bệnh viện. Tài khoản của bạn chỉ dùng được trên máy tính, điện thoại kết nối mạng của bệnh viện.'
const LOGIN_BLOCKED =
  'Không đăng nhập được từ ngoài mạng của bệnh viện: tên đăng nhập hoặc mật khẩu không đúng, hoặc tài khoản chỉ dùng được trong mạng của bệnh viện.'

afterEach(() => {
  networkAccessStore.clear()
})

describe('Ngoài mạng bệnh viện (quyết định 80)', () => {
  it('đang dùng mà máy chủ báo ở ngoài mạng bệnh viện: đóng phiên, trang đăng nhập báo lý do', async () => {
    mockApi({
      ...baseRoutes(session()),
      'GET /api/v1/patients': () => problem(403, BLOCKED, { code: OUTSIDE }),
    })
    const { router } = renderApp('/nguoi-benh')

    expect(await screen.findByText('Đang ở ngoài mạng của bệnh viện')).toBeInTheDocument()
    expect(screen.getByText(BLOCKED)).toBeInTheDocument()
    expect(screen.getByRole('button', { name: 'Đăng nhập' })).toBeInTheDocument()
    // Đăng nhập lại thì quay về đúng trang đang mở.
    expect(router.state.location.pathname).toBe('/dang-nhap')
    expect(router.state.location.search).toContain('redirect=%2Fnguoi-benh')
  })

  it('mở ứng dụng từ ngoài: làm mới phiên bị chặn thì trang đăng nhập báo lý do', async () => {
    mockApi({ ...baseRoutes(() => problem(403, BLOCKED, { code: OUTSIDE })) })
    renderApp('/')

    expect(await screen.findByText(BLOCKED)).toBeInTheDocument()
    expect(screen.getByRole('button', { name: 'Đăng nhập' })).toBeInTheDocument()
  })

  it('đăng nhập từ ngoài bị từ chối: lý do hiện một lần; đăng nhập được thì lý do biến mất', { timeout: 20_000 }, async () => {
    let outside = true
    mockApi({
      ...baseRoutes(anonymous),
      'POST /api/v1/auth/login': () => (outside ? problem(403, LOGIN_BLOCKED, { code: OUTSIDE }) : session()),
      'GET /api/v1/consent-forms/counts': { awaitingMe: 0 },
    })
    const { router } = renderApp('/dang-nhap')
    const user = userEvent.setup()

    await user.type(await screen.findByLabelText('Tên đăng nhập'), 'bacsi.demo')
    await user.type(screen.getByLabelText('Mật khẩu'), 'Mat-khau-gia-lap-1')
    await user.click(screen.getByRole('button', { name: 'Đăng nhập' }))

    expect(await screen.findByText('Đang ở ngoài mạng của bệnh viện')).toBeInTheDocument()
    expect(screen.getAllByText(LOGIN_BLOCKED)).toHaveLength(1)

    outside = false
    // Biểu tượng đang tải của nút chưa tắt hẳn trong jsdom (hiệu ứng): tên nút còn chữ "loading".
    await user.click(screen.getByRole('button', { name: /Đăng nhập/ }))

    await waitFor(() => expect(router.state.location.pathname).not.toBe('/dang-nhap'))
    expect(networkAccessStore.get()).toBeNull()
    expect(screen.queryByText('Đang ở ngoài mạng của bệnh viện')).not.toBeInTheDocument()
  })
})
