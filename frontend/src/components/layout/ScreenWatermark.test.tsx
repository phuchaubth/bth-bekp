import { act, render } from '@testing-library/react'
import dayjs from 'dayjs'
import { afterEach, describe, expect, it, vi } from 'vitest'
import type { CurrentUser } from '../../api/auth'
import { AuthContext, type AuthContextValue } from '../../auth/authContext'
import { session } from '../../test/fixtures'
import { ScreenWatermark } from './ScreenWatermark'
import { watermarkImage, watermarkLines } from './watermarkImage'

/** Nội dung SVG của ảnh nền `url("data:image/svg+xml;charset=utf-8,…")`. */
function svgOf(backgroundImage: string): string {
  const match = /^url\("data:image\/svg\+xml;charset=utf-8,(.*)"\)$/.exec(backgroundImage)
  expect(match).not.toBeNull()
  return decodeURIComponent(match![1])
}

function renderWatermark(user: CurrentUser | null, tone?: 'light' | 'dark') {
  const auth: AuthContextValue = {
    status: user ? 'authenticated' : 'anonymous',
    user,
    signedOutByUser: false,
    login: vi.fn(),
    logout: vi.fn(),
    applySession: vi.fn(),
    hasPermission: () => false,
  }
  return render(
    <AuthContext.Provider value={auth}>
      <ScreenWatermark tone={tone} />
    </AuthContext.Provider>,
  )
}

describe('Watermark trên màn hình (quyết định 115)', () => {
  afterEach(() => {
    vi.useRealTimers()
  })

  it('chưa đăng nhập: không có watermark', () => {
    const { container } = renderWatermark(null)

    expect(container.querySelector('.screen-watermark')).toBeNull()
  })

  it('đã đăng nhập: họ tên · tên đăng nhập và giờ hiện tại, lặp khắp màn hình, trình đọc màn hình bỏ qua; giờ tự cập nhật', () => {
    vi.useFakeTimers({ toFake: ['setInterval', 'clearInterval', 'Date'] })
    vi.setSystemTime(new Date(2026, 11, 12, 10, 5, 0))

    const { container } = renderWatermark(session().user)

    const overlay = container.querySelector<HTMLElement>('.screen-watermark')!
    expect(overlay).toHaveAttribute('aria-hidden', 'true')
    const svg = svgOf(overlay.style.backgroundImage)
    expect(svg).toContain('>Bác sĩ Demo · bacsi.demo</tspan>')
    expect(svg).toContain('>12/12/2026 10:05</tspan>')
    // Ba ô chữ mỗi ảnh (giữa, hai mép dưới) để các hàng so le; xám trong suốt trên nền sáng.
    expect(svg.match(/<text /g)).toHaveLength(3)
    expect(svg).toContain('fill="rgb(96,96,96)" fill-opacity="0.16"')

    act(() => {
      vi.advanceTimersByTime(60_000)
    })

    expect(svgOf(overlay.style.backgroundImage)).toContain('>12/12/2026 10:06</tspan>')
  })

  it('màn hình nền tối dùng chữ trắng trong suốt', () => {
    const { container } = renderWatermark(session().user, 'dark')

    expect(svgOf(container.querySelector<HTMLElement>('.screen-watermark')!.style.backgroundImage)).toContain(
      'fill="rgb(255,255,255)" fill-opacity="0.1"',
    )
  })

  it('tên có ký tự đặc biệt không làm hỏng ảnh, tên quá dài được cắt bớt', () => {
    const image = watermarkImage(['Tên <b>"thử" & \'nháy\' (giả lập)'])

    // Ảnh nằm trong url("…"): không còn dấu nháy kép nào có thể đóng chuỗi sớm.
    expect(image.slice(5, -2)).not.toContain('"')
    expect(svgOf(image)).toContain('>Tên &lt;b&gt;&quot;thử&quot; &amp; &apos;nháy&apos; (giả lập)</tspan>')

    const [first, second] = watermarkLines(` ${'Nguyễn Văn Giả Lập '.repeat(4)}`, ' nv.gialap ', dayjs(new Date(2026, 0, 2, 7, 8)))
    expect(first).toHaveLength(42)
    expect(first.endsWith('…')).toBe(true)
    expect(watermarkLines('Báo cáo Demo', ' baocao.demo ', dayjs(new Date(2026, 0, 2, 7, 8)))).toEqual([
      'Báo cáo Demo · baocao.demo',
      '02/01/2026 07:08',
    ])
    expect(second).toBe('02/01/2026 07:08')
  })
})
