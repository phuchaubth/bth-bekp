import { screen, waitFor, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { afterEach, describe, expect, it } from 'vitest'
import { networkAccessStore } from '../api/networkAccessStore'
import { anonymous, baseRoutes, session } from '../test/fixtures'
import { json, mockApi, problem } from '../test/mockApi'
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

  // Quyết định 92: người bị chặn gửi yêu cầu kèm địa chỉ máy để quản trị duyệt.
  it('bị chặn ở trang đăng nhập: gửi yêu cầu dùng từ ngoài với tên, mật khẩu đã nhập và lý do', { timeout: 20_000 }, async () => {
    const { calls } = mockApi({
      ...baseRoutes(anonymous),
      'POST /api/v1/auth/login': () => problem(403, LOGIN_BLOCKED, { code: OUTSIDE }),
      'POST /api/v1/auth/remote-access-requests': () => json({ clientAddress: '203.0.113.7' }),
    })
    renderApp('/dang-nhap')
    const user = userEvent.setup()

    expect(screen.queryByRole('button', { name: 'Gửi yêu cầu dùng từ ngoài' })).not.toBeInTheDocument()
    await user.type(await screen.findByLabelText('Tên đăng nhập'), 'dieuduong.demo')
    await user.type(screen.getByLabelText('Mật khẩu'), 'Mat-khau-gia-lap-1')
    await user.click(screen.getByRole('button', { name: 'Đăng nhập' }))
    await user.click(await screen.findByRole('button', { name: 'Gửi yêu cầu dùng từ ngoài' }))

    const dialog = await screen.findByRole('dialog')
    expect(within(dialog).getByLabelText('Tên đăng nhập')).toHaveValue('dieuduong.demo')
    // Chưa ghi lý do thì chưa gửi.
    await user.click(within(dialog).getByRole('button', { name: 'Gửi yêu cầu' }))
    expect(await within(dialog).findByText('Vui lòng ghi lý do.')).toBeInTheDocument()
    expect(calls.some((c) => c.path.endsWith('/remote-access-requests'))).toBe(false)

    await user.type(within(dialog).getByLabelText('Lý do cần dùng từ ngoài'), 'Trực từ xa')
    await user.click(within(dialog).getByRole('button', { name: /Gửi yêu cầu/ }))

    expect(await within(dialog).findByText('Đã gửi yêu cầu')).toBeInTheDocument()
    expect(within(dialog).getByText('203.0.113.7')).toBeInTheDocument()
    expect(calls.find((c) => c.path.endsWith('/remote-access-requests'))?.body).toEqual({
      userName: 'dieuduong.demo',
      password: 'Mat-khau-gia-lap-1',
      reason: 'Trực từ xa',
    })
    await user.click(within(dialog).getByRole('button', { name: 'Xong' }))
    await waitFor(() => expect(screen.queryByRole('dialog')).not.toBeInTheDocument())
  })
})
