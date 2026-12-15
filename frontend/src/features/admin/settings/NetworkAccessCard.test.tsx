import { screen, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { describe, expect, it } from 'vitest'
import type { NetworkAccessInput, NetworkAccessSettings, SystemSettings } from '../../../api/settings'
import { adminSession, baseRoutes } from '../../../test/fixtures'
import { json, mockApi, problem } from '../../../test/mockApi'
import { renderApp } from '../../../test/renderApp'

// Quyết định 80: truy cập theo mạng. Địa chỉ là ví dụ trong dải riêng (RFC 1918).
const systemSettings: SystemSettings = {
  hospital: { parentAgency: 'SỞ Y TẾ [TỈNH/THÀNH PHỐ]', name: 'BỆNH VIỆN [TÊN BỆNH VIỆN]', place: '[Địa danh]', updatedAtUtc: null },
  hisEnabled: false,
  logo: null,
  smartCaEnabled: false,
  exportMaxRows: 100000,
  retentionPolicy: 'Theo thời hạn lưu trữ hồ sơ bệnh án; hệ thống không tự động xóa phiếu.',
  signatureFrame: null,
}

const off: NetworkAccessSettings = {
  enabled: false,
  networks: [],
  updatedAtUtc: null,
  updatedBy: null,
  clientAddress: '192.168.4.20',
  clientInside: false,
}

/** Thẻ đã tải xong cấu hình (có công tắc bật/tắt). */
const card = async () => {
  const toggle = await screen.findByRole('switch', { name: 'Chỉ cho dùng trong mạng bệnh viện' })
  return toggle.closest('.ant-card') as HTMLElement
}

describe('Cấu hình hệ thống: Truy cập từ ngoài bệnh viện (quyết định 80)', () => {
  it('nhập dải mạng, bật giới hạn sau khi xác nhận, gửi mỗi dòng một dải', { timeout: 20_000 }, async () => {
    const { calls } = mockApi({
      ...baseRoutes(adminSession()),
      'GET /api/v1/settings': systemSettings,
      'GET /api/v1/settings/network-access': off,
      'PUT /api/v1/settings/network-access': (call) => {
        const body = call.body as NetworkAccessInput
        return json({
          ...off,
          enabled: body.enabled,
          networks: ['192.168.0.0/16', '10.10.5.7'],
          clientInside: true,
          updatedAtUtc: '2026-12-02T01:00:00Z',
          updatedBy: 'Quản trị Demo (admin)',
        })
      },
    })
    renderApp('/quan-tri/cau-hinh')
    const user = userEvent.setup()
    const box = await card()

    expect(within(box).getByText('192.168.4.20')).toBeInTheDocument()
    expect(within(box).getByText(/Chưa giới hạn: mọi tài khoản dùng được từ bất cứ đâu/)).toBeInTheDocument()
    expect(within(box).getByText(/Truy cập từ ngoài bệnh viện/, { selector: 'strong' })).toBeInTheDocument()

    await user.click(within(box).getByRole('switch', { name: 'Chỉ cho dùng trong mạng bệnh viện' }))
    await user.type(within(box).getByLabelText('Dải địa chỉ mạng của bệnh viện'), '192.168.0.0/16{Enter}10.10.5.7')
    await user.click(within(box).getByRole('button', { name: 'Lưu cấu hình truy cập' }))

    const confirm = await screen.findByRole('dialog')
    expect(confirm).toHaveTextContent('Bật giới hạn truy cập theo mạng?')
    expect(calls.filter((c) => c.method === 'PUT')).toHaveLength(0)
    await user.click(within(confirm).getByRole('button', { name: 'Bật giới hạn' }))

    expect(await screen.findByText(/Đã lưu: tài khoản không có quyền dùng từ ngoài chỉ dùng được trong mạng bệnh viện/)).toBeInTheDocument()
    const put = calls.find((c) => c.method === 'PUT' && c.path === '/api/v1/settings/network-access')!
    expect(put.body).toEqual({ enabled: true, networks: ['192.168.0.0/16', '10.10.5.7'] })
    const updated = await card()
    expect(await within(updated).findByText('Trong mạng bệnh viện')).toBeInTheDocument()
    expect(within(updated).getByText(/Đang giới hạn · lưu lần cuối .* bởi Quản trị Demo \(admin\)/)).toBeInTheDocument()
  })

  it('máy chủ từ chối bật vì máy đang dùng ở ngoài các dải: hiện lý do', { timeout: 20_000 }, async () => {
    mockApi({
      ...baseRoutes(adminSession()),
      'GET /api/v1/settings': systemSettings,
      'GET /api/v1/settings/network-access': { ...off, networks: ['10.20.0.0/16'] },
      'PUT /api/v1/settings/network-access': () =>
        problem(422, 'Máy bạn đang dùng có địa chỉ 192.168.4.20, không thuộc các dải vừa nhập.', { code: 'settings.network_self_outside' }),
    })
    renderApp('/quan-tri/cau-hinh')
    const user = userEvent.setup()
    const box = await card()
    expect(within(box).getByText('Ngoài các dải đã lưu')).toBeInTheDocument()

    await user.click(within(box).getByRole('switch', { name: 'Chỉ cho dùng trong mạng bệnh viện' }))
    await user.click(within(box).getByRole('button', { name: 'Lưu cấu hình truy cập' }))
    await user.click(within(await screen.findByRole('dialog')).getByRole('button', { name: 'Bật giới hạn' }))

    expect(await within(box).findByText(/không thuộc các dải vừa nhập/)).toBeInTheDocument()
  })

  it('đang giới hạn, sửa dải: lưu ngay; dòng sai hiện dưới ô nhập', { timeout: 20_000 }, async () => {
    const { calls } = mockApi({
      ...baseRoutes(adminSession()),
      'GET /api/v1/settings': systemSettings,
      'GET /api/v1/settings/network-access': { ...off, enabled: true, networks: ['192.168.0.0/16'], clientInside: true, updatedAtUtc: '2026-12-02T01:00:00Z' },
      'PUT /api/v1/settings/network-access': () =>
        problem(400, 'Dữ liệu không hợp lệ.', { code: 'validation', errors: { networks: ['Dòng 2 “10.10.5”: không phải địa chỉ IP.'] } }),
    })
    renderApp('/quan-tri/cau-hinh')
    const user = userEvent.setup()
    const box = await card()

    await user.type(within(box).getByLabelText('Dải địa chỉ mạng của bệnh viện'), '{Enter}10.10.5')
    await user.click(within(box).getByRole('button', { name: 'Lưu cấu hình truy cập' }))

    expect(await within(box).findByText('Dòng 2 “10.10.5”: không phải địa chỉ IP.')).toBeInTheDocument()
    expect(screen.queryByRole('dialog')).not.toBeInTheDocument()
    expect(calls.find((c) => c.method === 'PUT')!.body).toEqual({ enabled: true, networks: ['192.168.0.0/16', '10.10.5'] })
  })

  it('máy chủ thấy địa chỉ của chính nó: cảnh báo IIS chưa chuyển địa chỉ máy người dùng', async () => {
    mockApi({
      ...baseRoutes(adminSession()),
      'GET /api/v1/settings': systemSettings,
      'GET /api/v1/settings/network-access': { ...off, clientAddress: '127.0.0.1' },
    })
    renderApp('/quan-tri/cau-hinh')

    const box = await card()
    expect(within(box).getByText('Máy chủ đang thấy địa chỉ của chính nó.')).toBeInTheDocument()
    expect(within(box).getByText(/IIS chưa chuyển địa chỉ máy người dùng/)).toBeInTheDocument()
  })

  it('tắt giới hạn thì lưu ngay, không hỏi lại', { timeout: 20_000 }, async () => {
    const { calls } = mockApi({
      ...baseRoutes(adminSession()),
      'GET /api/v1/settings': systemSettings,
      'GET /api/v1/settings/network-access': { ...off, enabled: true, networks: ['192.168.0.0/16'], clientInside: true, updatedAtUtc: '2026-12-02T01:00:00Z' },
      'PUT /api/v1/settings/network-access': (call) =>
        json({ ...off, networks: ['192.168.0.0/16'], enabled: (call.body as NetworkAccessInput).enabled, updatedAtUtc: '2026-12-02T02:00:00Z' }),
    })
    renderApp('/quan-tri/cau-hinh')
    const user = userEvent.setup()
    const box = await card()
    expect(within(box).getByLabelText('Dải địa chỉ mạng của bệnh viện')).toHaveValue('192.168.0.0/16')

    await user.click(within(box).getByRole('switch', { name: 'Chỉ cho dùng trong mạng bệnh viện' }))
    await user.click(within(box).getByRole('button', { name: 'Lưu cấu hình truy cập' }))

    expect(await screen.findByText('Đã lưu: không giới hạn, mọi tài khoản dùng được từ bất cứ đâu.')).toBeInTheDocument()
    expect(screen.queryByRole('dialog')).not.toBeInTheDocument()
    expect(calls.find((c) => c.method === 'PUT')!.body).toEqual({ enabled: false, networks: ['192.168.0.0/16'] })
  })
})
