import { useEffect, useRef, useState } from 'react'

/** Vừa gõ phím, bấm chuột trong khoảng này thì coi là đang làm việc. */
const BUSY_MS = 15_000
/**
 * Đang chép thông tin phiếu (quyết định 197) thì lâu hơn, và chỉ tính lúc người dùng ở trang này: hộp hiện ra khi họ đang dán ở phần
 * mềm khác thì phím Enter lúc quay lại chỉ đóng hộp, không chép, lần dán sau là ô cũ.
 */
const COPYING_MS = 60_000
const CHECK_MS = 3_000

/** Có kết quả nguy cấp chờ khoa xác nhận (dải đỏ): không để hộp thông báo che. */
const urgent = () => document.querySelector('[data-critical-pending]') !== null

const isVisible = (element: Element) => (element as HTMLElement).style.display !== 'none'

/** Đang mở hộp thoại khác, đang có khung ký hoặc camera quét mã. */
const occupied = () =>
  [...document.querySelectorAll('.ant-modal-wrap')].some(isVisible) || document.querySelector('.ant-drawer-open, main canvas, main video') !== null

const copying = () => document.querySelector('.copy-next') !== null

const rested = (idle: number) => (copying() ? document.hasFocus() && idle > COPYING_MS : idle > BUSY_MS)

/**
 * Có được hiện hộp thông báo lúc này không (quyết định 144). Chờ tới lúc người dùng rảnh tay: không cắt ngang khi đang gõ, đang bấm
 * chuột, đang mở hộp thoại, đang cho người bệnh ký. Đã hiện rồi mà có kết quả nguy cấp mới thì tạm ẩn để thấy cảnh báo.
 */
export function useQuietMoment(wanted: boolean): boolean {
  const [quiet, setQuiet] = useState(false)
  /** Lần gõ phím, bấm chuột gần nhất, tính cả trước khi thông báo tới. */
  const usedAt = useRef(-Infinity)
  useEffect(() => {
    const onUse = () => {
      usedAt.current = performance.now()
    }
    // Vừa từ phần mềm khác quay lại để chép ô kế tiếp.
    const onReturn = () => copying() && onUse()
    const events = ['keydown', 'input', 'pointerdown']
    events.forEach((name) => window.addEventListener(name, onUse, { capture: true }))
    window.addEventListener('focus', onReturn)
    return () => {
      events.forEach((name) => window.removeEventListener(name, onUse, { capture: true }))
      window.removeEventListener('focus', onReturn)
    }
  }, [])
  useEffect(() => {
    if (!wanted) return
    const check = () => setQuiet((open) => !urgent() && (open || (!occupied() && rested(performance.now() - usedAt.current))))
    const first = window.setTimeout(check)
    const timer = window.setInterval(check, CHECK_MS)
    return () => {
      window.clearTimeout(first)
      window.clearInterval(timer)
      setQuiet(false)
    }
  }, [wanted])
  return wanted && quiet
}
