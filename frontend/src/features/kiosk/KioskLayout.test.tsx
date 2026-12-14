import { act, fireEvent, render, screen } from '@testing-library/react'
import { afterEach, describe, expect, it, vi } from 'vitest'
import { KioskHeader } from './KioskLayout'

/**
 * Nhân viên giữ logo kiosk 3 giây để mở hộp dành cho nhân viên (chọn camera quét thẻ, đăng xuất máy). Kiosk là máy tính bảng:
 * con trỏ là ngón tay. jsdom không có bộ nhận cử chỉ của trình duyệt nên các test tạo sự kiện con trỏ như trình duyệt gửi.
 */
describe('giữ logo kiosk 3 giây', () => {
  afterEach(() => {
    vi.useRealTimers()
    vi.restoreAllMocks()
  })

  const setup = () => {
    vi.useFakeTimers()
    const onStaffHold = vi.fn()
    const { unmount } = render(<KioskHeader onStaffHold={onStaffHold} />)
    return { onStaffHold, unmount, logo: screen.getByRole('button', { name: /Biểu tượng bệnh viện/ }) }
  }
  /**
   * Ngón thứ n chạm màn hình. Con trỏ chính (isPrimary) là ngón chạm khi không còn ngón nào khác trên màn hình: mặc định ngón 1;
   * ngón chạm sau khi mọi ngón trước đã nhấc cũng là con trỏ chính.
   */
  const finger = (pointerId: number, isPrimary = pointerId === 1) => ({ pointerId, pointerType: 'touch', isPrimary, button: 0 })
  /** Chuột, bút (máy Windows cảm ứng có chuột, máy tính bảng có bút): trình duyệt tính con trỏ chính riêng cho chuột, bút, ngón. */
  const mouse = { pointerId: 1, pointerType: 'mouse', isPrimary: true, button: 0 }
  const pen = { pointerId: 9, pointerType: 'pen', isPrimary: true, button: 0 }
  /** Con trỏ lướt qua, không nhấn. */
  const hover = (p: typeof mouse, clientX: number, clientY: number) => ({ ...p, button: -1, clientX, clientY })
  const wait = (ms: number) =>
    act(() => {
      vi.advanceTimersByTime(ms)
    })

  it('một ngón giữ yên 3 giây (chạm vào hình trong logo): mở đúng một lần, nhấc ngón sau đó không làm gì', () => {
    const { onStaffHold, logo } = setup()
    fireEvent.pointerDown(logo.querySelector('svg')!, finger(1))
    wait(2999)
    expect(onStaffHold).not.toHaveBeenCalled()
    wait(1)
    expect(onStaffHold).toHaveBeenCalledTimes(1)
    fireEvent.pointerUp(logo, finger(1))
    wait(5000)
    expect(onStaffHold).toHaveBeenCalledTimes(1)
  })

  it('nhấc ngón trước 3 giây: không mở', () => {
    const { onStaffHold, logo } = setup()
    fireEvent.pointerDown(logo, finger(1))
    wait(2500)
    fireEvent.pointerUp(logo, finger(1))
    wait(5000)
    expect(onStaffHold).not.toHaveBeenCalled()
  })

  it('trình duyệt huỷ lượt chạm (ngón nhích thành kéo trang, máy tắt màn hình…): không mở, kể cả khi trình duyệt không gửi kèm pointerleave', () => {
    const { onStaffHold, logo } = setup()
    fireEvent.pointerDown(logo, finger(1))
    wait(1000)
    fireEvent.pointerCancel(logo, finger(1))
    wait(5000)
    expect(onStaffHold).not.toHaveBeenCalled()
  })

  it('chạm hai ngón vào logo rồi nhấc (người bệnh chạm nhầm): không tự mở sau đó', () => {
    const { onStaffHold, logo } = setup()
    fireEvent.pointerDown(logo, finger(1))
    fireEvent.pointerDown(logo, finger(2))
    wait(150)
    fireEvent.pointerUp(logo, finger(2))
    fireEvent.pointerUp(logo, finger(1))
    wait(5000)
    expect(onStaffHold).not.toHaveBeenCalled()
  })

  it('chụm hai ngón trên logo, trình duyệt huỷ cả hai con trỏ: không tự mở sau đó', () => {
    const { onStaffHold, logo } = setup()
    fireEvent.pointerDown(logo, finger(1))
    fireEvent.pointerDown(logo, finger(2))
    for (const id of [1, 2]) {
      fireEvent.pointerCancel(logo, finger(id))
      fireEvent.pointerOut(logo, finger(id))
    }
    wait(5000)
    expect(onStaffHold).not.toHaveBeenCalled()
  })

  it('bàn tay tì lên logo (ngón thứ hai chạm khi ngón đầu đang giữ): bỏ lượt giữ, không mở', () => {
    const { onStaffHold, logo } = setup()
    fireEvent.pointerDown(logo, finger(1))
    wait(1000)
    fireEvent.pointerDown(logo, finger(2))
    wait(5000)
    expect(onStaffHold).not.toHaveBeenCalled()
  })

  it('sau lần chạm hai ngón, một ngón giữ 3 giây vẫn mở đúng một lần', () => {
    const { onStaffHold, logo } = setup()
    fireEvent.pointerDown(logo, finger(1))
    fireEvent.pointerDown(logo, finger(2))
    fireEvent.pointerUp(logo, finger(2))
    fireEvent.pointerUp(logo, finger(1))
    fireEvent.pointerDown(logo, finger(3, true))
    wait(3000)
    expect(onStaffHold).toHaveBeenCalledTimes(1)
  })

  it('ba ngón hoặc bàn tay (từ ba điểm chạm) tì lên logo và để yên: không mở; nhấc hết rồi một ngón giữ 3 giây thì mở', () => {
    const { onStaffHold, logo } = setup()
    for (const id of [1, 2, 3]) fireEvent.pointerDown(logo, finger(id))
    wait(5000)
    expect(onStaffHold).not.toHaveBeenCalled()
    for (const id of [1, 2, 3]) fireEvent.pointerUp(logo, finger(id))
    fireEvent.pointerDown(logo, finger(4, true))
    wait(3000)
    expect(onStaffHold).toHaveBeenCalledTimes(1)
  })

  it('hai ngón trên logo, ngón thứ hai nhấc rồi chạm lại trong khi ngón đầu vẫn giữ: không mở', () => {
    const { onStaffHold, logo } = setup()
    fireEvent.pointerDown(logo, finger(1))
    fireEvent.pointerDown(logo, finger(2))
    wait(300)
    fireEvent.pointerUp(logo, finger(2))
    wait(300)
    fireEvent.pointerDown(logo, finger(3))
    wait(5000)
    expect(onStaffHold).not.toHaveBeenCalled()
  })

  it('một ngón giữ logo, ngón khác chạm chỗ khác trên màn hình (bàn tay tì lên góc màn hình): bỏ lượt giữ, không mở', () => {
    const { onStaffHold, logo } = setup()
    fireEvent.pointerDown(logo, finger(1))
    wait(500)
    fireEvent.pointerDown(document.body, finger(2))
    fireEvent.pointerDown(document.body, finger(3))
    wait(5000)
    expect(onStaffHold).not.toHaveBeenCalled()
  })

  it('đang có ngón khác chạm màn hình (tay cầm máy chạm vào màn hình): chạm logo không tính giờ; nhấc ngón đó ra rồi giữ logo thì mở', () => {
    const { onStaffHold, logo } = setup()
    fireEvent.pointerDown(document.body, finger(1))
    fireEvent.pointerDown(logo, finger(2))
    wait(5000)
    expect(onStaffHold).not.toHaveBeenCalled()
    fireEvent.pointerUp(logo, finger(2))
    fireEvent.pointerUp(document.body, finger(1))
    fireEvent.pointerDown(logo, finger(3, true))
    wait(2999)
    expect(onStaffHold).not.toHaveBeenCalled()
    wait(1)
    expect(onStaffHold).toHaveBeenCalledTimes(1)
  })

  it('ngón đặt lên logo rồi vuốt đi (vuốt màn hình bắt đầu từ logo), không nhấc: không mở', () => {
    const { onStaffHold, logo } = setup()
    fireEvent.pointerDown(logo, { ...finger(1), clientX: 30, clientY: 30 })
    wait(300)
    fireEvent.pointerMove(logo, { ...finger(1), clientX: 40, clientY: 330 })
    wait(5000)
    expect(onStaffHold).not.toHaveBeenCalled()
  })

  it('ngón nhích nhẹ lúc giữ (dưới khoảng 1 cm): vẫn mở', () => {
    const { onStaffHold, logo } = setup()
    fireEvent.pointerDown(logo, { ...finger(1), clientX: 30, clientY: 30 })
    wait(300)
    fireEvent.pointerMove(logo, { ...finger(1), clientX: 55, clientY: 55 })
    wait(2700)
    expect(onStaffHold).toHaveBeenCalledTimes(1)
  })

  it('ngón đặt lên logo rồi vuốt ngang dọc thanh đầu trang, không nhấc: không mở', () => {
    const { onStaffHold, logo } = setup()
    fireEvent.pointerDown(logo, { ...finger(1), clientX: 30, clientY: 30 })
    wait(300)
    fireEvent.pointerMove(logo, { ...finger(1), clientX: 330, clientY: 30 })
    wait(5000)
    expect(onStaffHold).not.toHaveBeenCalled()
  })

  it('ngón trượt chậm từng chút (trình duyệt gửi nhiều lần di chuyển nhỏ): quá 48 px tính từ chỗ chạm thì không mở; trượt dần 40 px vẫn mở', () => {
    const { onStaffHold, logo } = setup()
    fireEvent.pointerDown(logo, { ...finger(1), clientX: 30, clientY: 30 })
    for (let i = 1; i <= 10; i++) fireEvent.pointerMove(logo, { ...finger(1), clientX: 30, clientY: 30 + 6 * i })
    wait(5000)
    expect(onStaffHold).not.toHaveBeenCalled()
    fireEvent.pointerUp(logo, finger(1))
    fireEvent.pointerDown(logo, { ...finger(2, true), clientX: 30, clientY: 30 })
    for (let i = 1; i <= 5; i++) fireEvent.pointerMove(logo, { ...finger(2, true), clientX: 30, clientY: 30 + 8 * i })
    wait(3000)
    expect(onStaffHold).toHaveBeenCalledTimes(1)
  })

  it('ngưỡng trượt 48 px: nhích (33, 33) px, khoảng 46,7 px, vẫn mở; nhích (35, 35) px, khoảng 49,5 px, không mở', () => {
    const { onStaffHold, logo } = setup()
    fireEvent.pointerDown(logo, { ...finger(1), clientX: 30, clientY: 30 })
    fireEvent.pointerMove(logo, { ...finger(1), clientX: 63, clientY: 63 })
    wait(3000)
    expect(onStaffHold).toHaveBeenCalledTimes(1)
    fireEvent.pointerUp(logo, finger(1))
    fireEvent.pointerDown(logo, { ...finger(2, true), clientX: 30, clientY: 30 })
    fireEvent.pointerMove(logo, { ...finger(2, true), clientX: 65, clientY: 65 })
    wait(5000)
    expect(onStaffHold).toHaveBeenCalledTimes(1)
  })

  it.each([
    ['chuột (máy Windows có chuột)', mouse],
    ['bút (máy tính bảng có bút)', pen],
  ])('giữ %s 3 giây: mở', (_, p) => {
    const { onStaffHold, logo } = setup()
    fireEvent.pointerDown(logo, p)
    wait(2999)
    expect(onStaffHold).not.toHaveBeenCalled()
    wait(1)
    expect(onStaffHold).toHaveBeenCalledTimes(1)
  })

  it.each([
    ['chuột bấm', mouse],
    ['bút chạm', pen],
  ])('một ngón đang giữ logo, %s chỗ khác trên màn hình: bỏ lượt giữ, không mở', (_, p) => {
    const { onStaffHold, logo } = setup()
    fireEvent.pointerDown(logo, finger(2, true))
    wait(500)
    fireEvent.pointerDown(document.body, p)
    wait(5000)
    expect(onStaffHold).not.toHaveBeenCalled()
  })

  it.each([
    ['chuột (không bấm) đẩy qua logo rồi ra ngoài', mouse],
    ['bút lướt trên logo (không chạm) rồi ra xa', pen],
  ])('một ngón đang giữ logo, %s: vẫn mở (chỉ ngón đang giữ mới bỏ lượt giữ)', (_, p) => {
    const { onStaffHold, logo } = setup()
    fireEvent.pointerDown(logo, { ...finger(2, true), clientX: 20, clientY: 20 })
    wait(1000)
    fireEvent.pointerMove(logo, hover(p, 60, 60))
    fireEvent.pointerMove(logo, hover(p, 20, 400))
    fireEvent.pointerLeave(logo, hover(p, 20, 400))
    wait(1999)
    expect(onStaffHold).not.toHaveBeenCalled()
    wait(1)
    expect(onStaffHold).toHaveBeenCalledTimes(1)
  })

  it('một ngón đang giữ logo, con trỏ khác (chuột đã bấm từ trước ở chỗ khác) nhả hoặc bị trình duyệt huỷ trên logo: vẫn mở', () => {
    const { onStaffHold, logo } = setup()
    fireEvent.pointerDown(document.body, mouse)
    fireEvent.pointerDown(logo, finger(2, true))
    wait(1000)
    fireEvent.pointerUp(logo, mouse)
    fireEvent.pointerCancel(logo, mouse)
    wait(2000)
    expect(onStaffHold).toHaveBeenCalledTimes(1)
  })

  it('chuột nhấn giữ logo rồi kéo ra ngoài logo trước 3 giây: không mở', () => {
    const { onStaffHold, logo } = setup()
    fireEvent.pointerDown(logo, mouse)
    wait(1000)
    fireEvent.pointerLeave(logo, mouse)
    wait(5000)
    expect(onStaffHold).not.toHaveBeenCalled()
  })

  it('rời trang kiosk khi đang giữ (đăng xuất máy, chuyển trang: thanh đầu trang bị gỡ): không mở, thôi nghe lần chạm ở window', () => {
    const add = vi.spyOn(window, 'addEventListener')
    const remove = vi.spyOn(window, 'removeEventListener')
    const { onStaffHold, unmount, logo } = setup()
    const listeners = add.mock.calls.filter(([type, , capture]) => type === 'pointerdown' && capture === true)
    expect(listeners).toHaveLength(1)
    fireEvent.pointerDown(logo, finger(1))
    wait(1000)
    unmount()
    expect(remove).toHaveBeenCalledWith('pointerdown', listeners[0][1], true)
    wait(5000)
    expect(onStaffHold).not.toHaveBeenCalled()
  })

  it('đã mở mà trình duyệt không gửi lúc nhấc ngón về logo (hộp phủ lên logo): lần giữ sau vẫn mở', () => {
    const { onStaffHold, logo } = setup()
    fireEvent.pointerDown(logo, finger(1))
    wait(3000)
    expect(onStaffHold).toHaveBeenCalledTimes(1)
    // Ngón đầu đã nhấc thật nên lần chạm sau là con trỏ chính.
    fireEvent.pointerDown(logo, finger(2, true))
    wait(3000)
    expect(onStaffHold).toHaveBeenCalledTimes(2)
  })
})
