import { QueryClient, QueryClientProvider } from '@tanstack/react-query'
import { fireEvent, render, screen, waitFor } from '@testing-library/react'
import type { ComponentProps } from 'react'
import { beforeEach, describe, expect, it, vi } from 'vitest'
import { json, mockApi, problem } from '../../test/mockApi'
import { SignaturePad } from './SignaturePad'
import { strokeWidth } from './signatureStyle'

// Độ dày nét ký: theo khung 5:2 nằm trong khung ký, để khung bị giới hạn chiều cao (kiosk màn hình ngang có điểm chỉ, quyết định
// 130) không làm nét đậm hơn chữ ký. Cỡ khung lấy từ các lần đo trên Chromium (điểm ảnh CSS).

/** Khung 5:2 rộng hết chỗ ở 1366×768 (không giới hạn chiều cao). */
const FULL = { width: 1296.8, height: 518.72 }
/** Khung ở 1920×1080, 2 phiếu, có nút điểm chỉ: rộng hết chỗ, cao bị giới hạn. */
const LIMITED = { width: 1823.5, height: 262.8 }
/** Khung 5:2 không giới hạn, cùng chiều cao với LIMITED. */
const SAME_HEIGHT = { width: 657, height: 262.8 }

let rect = FULL
const context = {
  setTransform: vi.fn(),
  clearRect: vi.fn(),
  beginPath: vi.fn(),
  moveTo: vi.fn(),
  lineTo: vi.fn(),
  stroke: vi.fn(),
  lineWidth: 0,
}

beforeEach(() => {
  rect = FULL
  context.lineWidth = 0
  vi.spyOn(HTMLCanvasElement.prototype, 'getContext').mockReturnValue(context as never)
  vi.spyOn(HTMLCanvasElement.prototype, 'getBoundingClientRect').mockImplementation(
    () => ({ left: 0, top: 0, right: rect.width, bottom: rect.height, ...rect, x: 0, y: 0, toJSON: () => ({}) }) as DOMRect,
  )
})

/** Khung ký trên trang; `frame`: ảnh khung chữ ký của bệnh viện (không có thì máy chủ trả 404). */
function renderPad(props: Partial<ComponentProps<typeof SignaturePad>> = {}, frame?: { width: number; height: number }) {
  mockApi({
    'GET /api/v1/branding/signature-frame': () =>
      frame
        ? json({ contentType: 'image/png', ...frame, updatedAtUtc: '2026-12-01T00:00:00Z' })
        : problem(404, 'Chưa có khung chữ ký.'),
  })
  return render(
    <QueryClientProvider client={new QueryClient({ defaultOptions: { queries: { retry: false } } })}>
      <SignaturePad onInkChange={vi.fn()} aspectRatio="5 / 2" {...props} />
    </QueryClientProvider>,
  )
}

/** Ký một nét rồi trả độ dày nét đã vẽ (điểm ảnh CSS, devicePixelRatio = 1 trong jsdom). */
function drawnStroke() {
  const canvas = screen.getByRole('img', { name: /Khung ký tên/ })
  fireEvent.pointerDown(canvas, { clientX: 40, clientY: 60, pointerId: 1, pointerType: 'touch' })
  fireEvent.pointerMove(canvas, { clientX: 240, clientY: 120, pointerId: 1, pointerType: 'touch' })
  fireEvent.pointerUp(canvas, { clientX: 240, clientY: 120, pointerId: 1, pointerType: 'touch' })
  return context.lineWidth
}

describe('độ dày nét ký theo khung 5:2 nằm trong khung ký', () => {
  it('khung 5:2 đủ cao: nét như trước (1/120 bề rộng, tối thiểu 5)', () => {
    expect(strokeWidth(FULL.width, FULL.height)).toBe(strokeWidth(FULL.width))
    expect(strokeWidth(FULL.width, FULL.height)).toBeCloseTo(1296.8 / 120, 10)
    expect(strokeWidth(600, 240)).toBe(5)
    // Khung hẹp hơn 5:2 (điện thoại cầm dọc 2:1): vẫn theo bề rộng.
    expect(strokeWidth(343, 171.5)).toBe(5)
    expect(strokeWidth(1080, 540)).toBe(9)
  })

  it('khung bị giới hạn chiều cao: nét như khung 5:2 không giới hạn cùng chiều cao, không đậm theo bề rộng', () => {
    expect(strokeWidth(LIMITED.width, LIMITED.height)).toBe(strokeWidth(SAME_HEIGHT.width, SAME_HEIGHT.height))
    expect(strokeWidth(LIMITED.width, LIMITED.height)).toBeCloseTo(657 / 120, 10)
    expect(strokeWidth(LIMITED.width)).toBeCloseTo(1823.5 / 120, 10)
    // Thấp tới mức nét tối thiểu: 5.
    expect(strokeWidth(1296.8, 182.8)).toBe(5)
    // Hộp ký của nhân viên (khung 3:1, rộng 752px, cao tối đa 30vh = 230,4px ở màn hình cao 768px): theo khung 5:2 bên trong.
    expect(strokeWidth(752, 230.4)).toBe(5)
    // Khung 3:1 rộng hơn 600px (trang ký trên máy tính): theo khung 5:2 bên trong, 900×300 có nét 6,25 thay 7,5.
    expect(strokeWidth(900, 300)).toBeCloseTo(750 / 120, 10)
  })

  it('khung ký: nét của khung bị giới hạn chiều cao bằng nét của khung 5:2 không giới hạn cùng chiều cao; khung 5:2 đủ cao giữ nét như trước', () => {
    const full = renderPad()
    expect(drawnStroke()).toBeCloseTo(1296.8 / 120, 10)
    full.unmount()

    rect = SAME_HEIGHT
    const unlimited = renderPad()
    const sameHeight = drawnStroke()
    unlimited.unmount()

    rect = LIMITED
    renderPad({ maxFrameHeight: '262.8px' })
    expect(drawnStroke()).toBe(sameHeight)
    expect(sameHeight).toBeCloseTo(657 / 120, 10)
    expect(sameHeight).toBeLessThan(strokeWidth(LIMITED.width))
  })

  it('khung có ảnh khung của bệnh viện (giữ tỉ lệ ảnh): nét vẫn theo bề rộng khung như trước', async () => {
    rect = { width: 1200, height: 240 }
    renderPad({ maxFrameHeight: '240px' }, { width: 3000, height: 600 })
    const canvas = screen.getByRole('img', { name: /Khung ký tên/ })
    await waitFor(() => expect(canvas.style.backgroundImage).toContain('signature-frame'))
    expect(drawnStroke()).toBe(10)
  })
})
