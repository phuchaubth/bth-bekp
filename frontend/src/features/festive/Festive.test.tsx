import { screen, waitFor } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { afterEach, describe, expect, it } from 'vitest'
import type { FestiveSettings, FestiveSettingsInput } from '../../api/settings'
import { adminSession, anonymous, baseRoutes, session } from '../../test/fixtures'
import { mockApi } from '../../test/mockApi'
import { renderApp } from '../../test/renderApp'
import { setFestivePreview } from './festivePreview'
import { FESTIVE_THEMES } from './festiveThemes'

afterEach(() => setFestivePreview(null))

/** Tương phản theo WCAG. */
function contrast(a: string, b: string): number {
  const lum = (hex: string) =>
    [1, 3, 5]
      .map((i) => parseInt(hex.slice(i, i + 2), 16) / 255)
      .map((c) => (c <= 0.03928 ? c / 12.92 : ((c + 0.055) / 1.055) ** 2.4))
      .reduce((sum, c, i) => sum + c * [0.2126, 0.7152, 0.0722][i], 0)
  const [x, y] = [lum(a), lum(b)].sort((m, n) => n - m)
  return (x + 0.05) / (y + 0.05)
}

const settings: FestiveSettings = {
  enabled: false,
  foundingDate: null,
  updatedAtUtc: null,
  occasions: [
    { code: 'thanh-lap', name: 'Kỷ niệm thành lập bệnh viện', enabled: true, daysBefore: 3, daysAfter: 1, date: null, from: null, to: null },
    { code: 'tet', name: 'Tết Nguyên đán', enabled: true, daysBefore: 7, daysAfter: 5, date: '2027-02-06', from: '2027-01-30', to: '2027-02-11' },
  ],
}

describe('Giao diện theo dịp lễ (quyết định 159)', () => {
  it('chữ menu và chữ chào mừng đọc rõ trên màu của mọi dịp', () => {
    expect(Object.keys(FESTIVE_THEMES)).toHaveLength(12)
    for (const [code, t] of Object.entries(FESTIVE_THEMES)) {
      expect(contrast('#9fb3c8', t.sidebar), code).toBeGreaterThan(4.5)
      expect(contrast('#c9d6e4', t.sidebarDeep), code).toBeGreaterThan(7)
      expect(contrast('#ffffff', t.selected), code).toBeGreaterThan(4.5)
      // Lời chào cỡ 18 px in đậm: chữ lớn cần 3:1.
      expect(contrast('#ffffff', t.to), code).toBeGreaterThan(3)
    }
  })

  it('đang dịp lễ: Tổng quan có lời chào, menu có hình; kỷ niệm thành lập ghi số năm', async () => {
    mockApi({ ...baseRoutes(session()), 'GET /api/v1/branding/festive': { code: 'thanh-lap', years: 47 } })
    renderApp('/')
    expect(await screen.findByText('Mừng kỷ niệm 47 năm ngày thành lập bệnh viện')).toBeInTheDocument()
    expect(screen.getByTestId('festive-line')).toBeInTheDocument()
  })

  it.each([null, 'dip-moi', 'constructor'])('không có dịp hoặc mã lạ (%s): giao diện thường', async (code) => {
    const { calls } = mockApi({ ...baseRoutes(session()), 'GET /api/v1/branding/festive': { code, years: null } })
    renderApp('/')
    await screen.findByText(/^Xin chào/)
    await waitFor(() => expect(calls.some((c) => c.path === '/api/v1/branding/festive')).toBe(true))
    expect(screen.queryByTestId('festive-line')).not.toBeInTheDocument()
  })

  it('trang đăng nhập có lời chào, vẫn đăng nhập như thường', async () => {
    mockApi({ ...baseRoutes(anonymous), 'GET /api/v1/branding/festive': { code: 'giang-sinh', years: null } })
    renderApp('/dang-nhap')
    expect(await screen.findByText('Chúc mừng Giáng sinh an lành')).toBeInTheDocument()
    expect(screen.getByRole('button', { name: 'Đăng nhập' })).toBeEnabled()
  })

  it('quản trị: xem thử trên máy này, sửa số ngày, bật rồi lưu', async () => {
    const { calls } = mockApi({
      ...baseRoutes(adminSession()),
      'GET /api/v1/settings/festive': settings,
      'PUT /api/v1/settings/festive': (call) => ({ ...settings, enabled: (call.body as FestiveSettingsInput).enabled, updatedAtUtc: '2026-12-27T03:00:00Z' }),
    })
    renderApp('/quan-tri/cau-hinh')
    const user = userEvent.setup()

    expect(await screen.findByText('Ngày 06/02/2027, đổi từ 30/01/2027 đến 11/02/2027')).toBeInTheDocument()
    expect(screen.getByText('Chưa có ngày: nhập ngày thành lập ở trên')).toBeInTheDocument()
    await user.click(screen.getByRole('button', { name: 'Xem thử Tết Nguyên đán' }))
    expect(screen.getByText('Chúc mừng năm mới, an khang thịnh vượng')).toBeInTheDocument()
    expect(screen.getByTestId('festive-line')).toBeInTheDocument()
    await user.click(screen.getByRole('button', { name: 'Thôi xem thử' }))
    expect(screen.queryByTestId('festive-line')).not.toBeInTheDocument()

    const before = screen.getByRole('spinbutton', { name: 'Tết Nguyên đán: số ngày trước' })
    await user.clear(before)
    await user.type(before, '10')
    await user.click(screen.getByRole('switch', { name: 'Tự đổi giao diện theo dịp lễ' }))
    await user.click(screen.getByRole('button', { name: 'Lưu giao diện dịp lễ' }))
    expect(await screen.findByText('Đã lưu. Đến dịp, giao diện tự đổi.')).toBeInTheDocument()
    expect(calls.find((c) => c.method === 'PUT')?.body).toEqual({
      enabled: true,
      foundingDate: null,
      occasions: [
        { code: 'thanh-lap', enabled: true, daysBefore: 3, daysAfter: 1 },
        { code: 'tet', enabled: true, daysBefore: 10, daysAfter: 5 },
      ],
    })
  })
})
