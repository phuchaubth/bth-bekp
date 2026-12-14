import { act, fireEvent, render, screen } from '@testing-library/react'
import { afterEach, describe, expect, it, vi } from 'vitest'
import { KioskHeader } from './KioskLayout'

/**
 * Nhân viên giữ logo kiosk 3 giây để mở hộp dành cho nhân viên (chọn camera quét thẻ, đăng xuất máy). Kiosk là máy tính bảng:
 * con trỏ là ngón tay. jsdom không có bộ nhận cử chỉ của trình duyệt nên các test tạo sự kiện con trỏ như trình duyệt gửi.
 */
describe('giữ logo kiosk 3 giây', () => {
  afterEach(() => vi.useRealTimers())

  const setup = () => {
    vi.useFakeTimers()
    const onStaffHold = vi.fn()
    render(<KioskHeader onStaffHold={onStaffHold} />)
    return { onStaffHold, logo: screen.getByRole('button', { name: /Biểu tượng bệnh viện/ }) }
  }
  /** Ngón thứ n chạm màn hình (ngón đầu là con trỏ chính). */
  const finger = (pointerId: number) => ({ pointerId, pointerType: 'touch', isPrimary: pointerId === 1, button: 0 })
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
    fireEvent.pointerDown(logo, finger(3))
    wait(3000)
    expect(onStaffHold).toHaveBeenCalledTimes(1)
  })

  it('đã mở mà trình duyệt không gửi lúc nhấc ngón về logo (hộp phủ lên logo): lần giữ sau vẫn mở', () => {
    const { onStaffHold, logo } = setup()
    fireEvent.pointerDown(logo, finger(1))
    wait(3000)
    expect(onStaffHold).toHaveBeenCalledTimes(1)
    fireEvent.pointerDown(logo, finger(2))
    wait(3000)
    expect(onStaffHold).toHaveBeenCalledTimes(2)
  })
})
