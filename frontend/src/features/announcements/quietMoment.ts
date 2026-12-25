import { useEffect, useState } from 'react'

/** Vừa gõ phím trong khoảng này thì coi là đang nhập liệu. */
const TYPING_MS = 15_000
const CHECK_MS = 3_000

/** Có kết quả nguy cấp chờ khoa xác nhận (dải đỏ): không để hộp thông báo che. */
const urgent = () => document.querySelector('[data-critical-pending]') !== null

const isVisible = (element: Element) => (element as HTMLElement).style.display !== 'none'

/** Đang mở hộp thoại khác, đang có khung ký hoặc camera quét mã. */
const occupied = () =>
  [...document.querySelectorAll('.ant-modal-wrap')].some(isVisible) || document.querySelector('.ant-drawer-open, main canvas, main video') !== null

/**
 * Có được hiện hộp thông báo lúc này không (quyết định 144). Chờ tới lúc người dùng rảnh tay: không cắt ngang khi đang gõ, đang mở hộp
 * thoại, đang cho người bệnh ký. Đã hiện rồi mà có kết quả nguy cấp mới thì tạm ẩn để thấy cảnh báo.
 */
export function useQuietMoment(wanted: boolean): boolean {
  const [quiet, setQuiet] = useState(false)
  useEffect(() => {
    if (!wanted) return
    let typedAt = -Infinity
    const onKey = () => {
      typedAt = performance.now()
    }
    const check = () => setQuiet((open) => !urgent() && (open || (!occupied() && performance.now() - typedAt > TYPING_MS)))
    const first = window.setTimeout(check)
    const timer = window.setInterval(check, CHECK_MS)
    window.addEventListener('keydown', onKey, { capture: true })
    window.addEventListener('input', onKey, { capture: true })
    return () => {
      window.clearTimeout(first)
      window.clearInterval(timer)
      window.removeEventListener('keydown', onKey, { capture: true })
      window.removeEventListener('input', onKey, { capture: true })
      setQuiet(false)
    }
  }, [wanted])
  return wanted && quiet
}
