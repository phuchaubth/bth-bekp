import { useCallback, useEffect, useRef, type PointerEvent as ReactPointerEvent, type ReactNode } from 'react'
import { KIOSK_STEPS } from './kioskSession'

/** Giữ logo lâu (mili giây) để mở hộp dành cho nhân viên: chọn camera quét thẻ, chọn bàn phím, đăng xuất máy. */
const STAFF_HOLD_MS = 3000
/** Ngón giữ logo trượt xa hơn chừng này (px, khoảng 1 cm trên máy tính bảng) kể từ chỗ chạm thì bỏ lượt giữ; nhích nhẹ vẫn được. */
const STAFF_HOLD_MOVE_PX = 48

export function KioskHeader({
  departmentName,
  right,
  onStaffHold,
}: {
  departmentName?: string
  right?: ReactNode
  onStaffHold?: () => void
}) {
  const timer = useRef<number | null>(null)
  /** Con trỏ (ngón, chuột, bút) đang giữ logo và chỗ nó chạm lúc bắt đầu giữ. */
  const holder = useRef({ pointerId: -1, x: 0, y: 0 })
  const cancel = useCallback(() => {
    if (timer.current !== null) {
      window.clearTimeout(timer.current)
      timer.current = null
    }
  }, [])
  useEffect(() => {
    // Lần chạm mới nào (ở logo hay chỗ khác trên màn hình) cũng huỷ lượt giữ đang chạy: ngón thứ hai, bàn tay tì lên góc màn hình,
    // chụm thu phóng không phải nhân viên giữ. Nghe ở window, pha bắt xuống: chạy trước xử lý của logo.
    window.addEventListener('pointerdown', cancel, true)
    return () => {
      window.removeEventListener('pointerdown', cancel, true)
      cancel()
    }
  }, [cancel])
  const start = (e: ReactPointerEvent) => {
    // Chỉ tính giờ khi ngón chạm logo là ngón duy nhất trên màn hình (con trỏ chính). Trước đây ngón thứ ba, hoặc ngón thứ hai
    // nhấc rồi chạm lại, bắt đầu lượt giữ mới và hộp mở 3 giây sau.
    // Chuột, bút có con trỏ chính riêng (dụng cụ của nhân viên): giữ bằng chuột, bút không xét ngón đang đặt trên màn hình.
    if (e.isPrimary && onStaffHold) {
      holder.current = { pointerId: e.pointerId, x: e.clientX, y: e.clientY }
      timer.current = window.setTimeout(() => {
        timer.current = null
        onStaffHold()
      }, STAFF_HOLD_MS)
    }
  }
  // Chỉ con trỏ đang giữ mới bỏ lượt giữ khi nhấc, bị trình duyệt huỷ hay rời logo: chuột đẩy qua logo, bút lướt trên màn hình
  // (không chạm) lúc ngón đang giữ thì không tính. Con trỏ khác nhấn, chạm xuống thì đã huỷ ở window (ở trên).
  const end = (e: ReactPointerEvent) => {
    if (e.pointerId === holder.current.pointerId) cancel()
  }
  const move = (e: ReactPointerEvent) => {
    // Ngón đặt lên logo rồi vuốt đi (người bệnh vuốt màn hình bắt đầu từ logo) không phải nhân viên giữ. Logo không cho kéo trang
    // (touch-action: none) và trình duyệt gắn ngón với logo đến khi nhấc, nên ngón ra khỏi logo không có pointerleave: tự đo quãng trượt.
    const { pointerId, x, y } = holder.current
    if (timer.current !== null && e.pointerId === pointerId && Math.hypot(e.clientX - x, e.clientY - y) > STAFF_HOLD_MOVE_PX) {
      cancel()
    }
  }
  return (
    <header className="kiosk-header">
      <button
        type="button"
        className="kiosk-logo"
        aria-label="Biểu tượng bệnh viện (nhân viên: giữ 3 giây để chọn camera, bàn phím hoặc đăng xuất máy)"
        onPointerDown={start}
        onPointerMove={move}
        onPointerUp={end}
        onPointerCancel={end}
        onPointerLeave={end}
        onContextMenu={(e) => e.preventDefault()}
      >
        <svg viewBox="0 0 24 24" fill="none" stroke="#ffffff" strokeWidth="2" strokeLinecap="round" strokeLinejoin="round" aria-hidden="true">
          <path d="M9 3h6v6h6v6h-6v6H9v-6H3V9h6z" />
        </svg>
      </button>
      <div className="kiosk-hospital">
        <strong>Làm phiếu tự phục vụ</strong>
        <span>{departmentName ? `${departmentName} · ` : ''}Kiosk cho người bệnh</span>
      </div>
      {right}
    </header>
  )
}

/** Thanh bốn bước: bước trước đã xong, bước hiện tại tô đậm. */
export function KioskSteps({ current }: { current: number }) {
  return (
    <ol className="kiosk-steps" aria-label="Các bước">
      {KIOSK_STEPS.map((label, index) => (
        <li
          key={label}
          className={index < current ? 'done' : index === current ? 'active' : undefined}
          aria-current={index === current ? 'step' : undefined}
        >
          {index < current ? '✓ ' : ''}
          {index + 1}. {label}
        </li>
      ))}
    </ol>
  )
}

export function KioskFooter({ children }: { children: ReactNode }) {
  return <footer className="kiosk-footer">{children}</footer>
}
