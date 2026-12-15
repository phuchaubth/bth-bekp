import { createContext, useEffect, useRef, useState } from 'react'
import { ApiError } from '../../api/http'
import type { KioskSubmitResult } from '../../api/kiosk'

/** Bốn bước người bệnh thấy trên đầu màn hình. */
export const KIOSK_STEPS = ['Nhận diện', 'Trả lời', 'Ký tên', 'Xong'] as const

/**
 * Tự về trang đầu khi không ai chạm màn hình trong <paramref name="timeoutMs"/> (quyết định 24: 60 giây), để thông tin
 * của người trước không nằm lại trên máy. Trả về số giây còn lại khi sắp hết giờ (10 giây cuối), để nhắc người bệnh.
 */
export function useIdleReset(active: boolean, timeoutMs: number, onTimeout: () => void): number | null {
  const [secondsLeft, setSecondsLeft] = useState<number | null>(null)
  const last = useRef(0)
  const callback = useRef(onTimeout)
  useEffect(() => {
    callback.current = onTimeout
  }, [onTimeout])

  useEffect(() => {
    if (!active) {
      return
    }
    last.current = Date.now()
    const touch = () => {
      last.current = Date.now()
      setSecondsLeft(null)
    }
    const events = ['pointerdown', 'keydown', 'input'] as const
    events.forEach((name) => window.addEventListener(name, touch, true))
    const interval = window.setInterval(() => {
      const left = timeoutMs - (Date.now() - last.current)
      if (left <= 0) {
        setSecondsLeft(null)
        callback.current()
      } else {
        setSecondsLeft(left <= 10_000 ? Math.ceil(left / 1000) : null)
      }
    }, 500)
    return () => {
      events.forEach((name) => window.removeEventListener(name, touch, true))
      window.clearInterval(interval)
      setSecondsLeft(null)
    }
  }, [active, timeoutMs])

  return active ? secondsLeft : null
}

/**
 * Tín hiệu hủy của lượt người bệnh đang dùng kiosk (quyết định 129). Kiosk về trang đầu hay nhân viên đăng xuất máy thì tín hiệu bị
 * hủy ngay lúc đó, không đợi màn hình cũ đóng: yêu cầu đang chạy của lượt trước dừng lại, kết quả tới muộn (kể cả tới đúng lúc kiosk
 * đang về trang đầu) không lọt vào lượt của người sau. Ngoài trang kiosk: không có lượt.
 */
export const KioskVisitContext = createContext<() => AbortSignal | undefined>(() => undefined)

/** Hủy `controller` khi `signal` bị hủy (hoặc đã hủy từ trước); trả về hàm thôi theo dõi. */
export function abortWith(controller: AbortController, signal: AbortSignal | undefined): () => void {
  if (!signal) {
    return () => {}
  }
  if (signal.aborted) {
    controller.abort()
    return () => {}
  }
  const stop = () => controller.abort()
  signal.addEventListener('abort', stop, { once: true })
  return () => signal.removeEventListener('abort', stop)
}

/**
 * Lưu phiếu không có trả lời rõ ràng (quyết định 129): hết thời gian chờ, mất kết nối giữa chừng, lỗi máy chủ hay cổng trung gian
 * (ARR, proxy), trả lời không đọc được. Máy chủ có thể ĐÃ lưu, nên không mời ký lại ngay (dễ thành phiếu trùng) mà mời nhờ nhân viên
 * kiểm tra trước.
 */
export const SAVE_UNKNOWN_MESSAGE =
  'Máy chưa nhận được kết quả lưu phiếu. Mời ông/bà đến quầy tiếp đón để nhân viên kiểm tra trước khi ký lại.'

/** Lưu phiếu không thành công mà chưa rõ máy chủ đã lưu hay chưa: mọi lỗi trừ máy chủ từ chối (4xx) hoặc chưa nhận xử lý (503). */
export function saveOutcomeUnknown(error: unknown): boolean {
  return !(error instanceof ApiError && (error.status === 503 || (error.status >= 400 && error.status < 500)))
}

/**
 * Trả lời lưu phiếu đúng dạng (có danh sách phiếu đã lưu). Trả lời 2xx khác (trang HTML của thiết bị mạng, JSON rỗng) thì kiosk coi
 * như chưa rõ kết quả, không mở màn hình "đã ký xong" (quyết định 129).
 */
export function isSubmitResult(value: unknown): value is KioskSubmitResult {
  return typeof value === 'object' && value !== null && Array.isArray((value as { forms?: unknown }).forms)
}

/** Thông báo khi lưu phiếu không thành công: máy chủ từ chối (4xx) hoặc chưa nhận xử lý (503) thì báo như các bước khác. */
export function saveErrorMessage(error: unknown): string {
  return saveOutcomeUnknown(error) ? SAVE_UNKNOWN_MESSAGE : kioskErrorMessage(error)
}

/** Thông báo lỗi cho người bệnh: thêm số lần thử còn lại khi tra cứu sai. */
export function kioskErrorMessage(error: unknown): string {
  if (error instanceof ApiError) {
    const remaining = error.problem?.remainingAttempts
    if (error.code === 'kiosk.lookup_failed' && typeof remaining === 'number') {
      return `${error.message} Còn ${remaining} lần thử.`
    }
    if (error.status === 0 || error.status >= 500) {
      return 'Máy đang gặp sự cố kết nối. Mời ông/bà thử lại hoặc đến quầy tiếp đón.'
    }
    return error.message
  }
  return 'Máy đang gặp sự cố. Mời ông/bà thử lại hoặc đến quầy tiếp đón.'
}
