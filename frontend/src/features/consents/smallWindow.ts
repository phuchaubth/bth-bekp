import { useCallback, useEffect, useRef, useState } from 'react'

/** Document Picture-in-Picture: Chrome, Edge, Firefox (từ bản 151) trên máy tính, trang https; kiểu DOM của TypeScript chưa có. */
interface SmallWindowHost {
  documentPictureInPicture?: { requestWindow: (options: { width: number; height: number }) => Promise<Window> }
}

/** Chữ của một bảng định dạng. Thẻ `<style>` lấy nguyên văn: đọc qua `cssText` có thể mất khai báo dùng `var()`. */
function sheetText(sheet: CSSStyleSheet): string {
  const own = sheet.ownerNode?.nodeName === 'STYLE' ? sheet.ownerNode.textContent : null
  return own || Array.from(sheet.cssRules, (rule) => rule.cssText).join('\n')
}

/** Chép định dạng của trang (kể cả font chữ) sang cửa sổ nhỏ. */
function copyStyles(to: Document): void {
  for (const sheet of Array.from(document.styleSheets)) {
    try {
      const style = to.createElement('style')
      style.media = sheet.media.mediaText
      style.textContent = sheetText(sheet)
      to.head.append(style)
    } catch {
      // Bảng định dạng khác nguồn do tiện ích của trình duyệt chèn vào trang: không đọc được, khung không cần.
    }
  }
}

/**
 * Chrome chỉ cho cửa sổ nhỏ cao tối đa 80% màn hình (tính cả thanh tiêu đề); xin cao hơn thì bị thu nhỏ cả chiều rộng. Máy 1366 × 768
 * phóng 125% còn khoảng 450 px.
 */
const fitHeight = (wanted: number) => Math.min(wanted, Math.floor(window.screen.availHeight * 0.8) - 40)

export interface SmallWindow {
  /** Trình duyệt này mở được cửa sổ nhỏ; không thì không hiện nút. */
  supported: boolean
  /** Cửa sổ nhỏ đang mở; đang đóng thì `null`. */
  window: Window | null
  /** Trình duyệt vừa từ chối mở. */
  refused: boolean
  /** Phải gọi thẳng trong lúc bấm chuột hoặc phím, trước mọi `await`. Đang mở rồi thì đưa cửa sổ đó lên. */
  open: () => Promise<void>
  close: () => void
}

/**
 * Cửa sổ nhỏ luôn nổi trên phần mềm khác (quyết định 197), nội dung do trang vẽ vào `window.document.body`. Người dùng đóng, trình
 * duyệt đóng hay trang bị gỡ (rời trang, đăng xuất) đều đưa về trạng thái đóng.
 */
export function useSmallWindow(title: string, width: number, height: number): SmallWindow {
  const [current, setCurrent] = useState<Window | null>(null)
  const [refused, setRefused] = useState(false)
  const opened = useRef<Window | null>(null)
  const opening = useRef(false)
  const mounted = useRef(false)

  const close = useCallback(() => {
    const target = opened.current
    opened.current = null
    setCurrent(null)
    target?.close()
  }, [])

  useEffect(() => {
    mounted.current = true
    return () => {
      mounted.current = false
      close()
    }
  }, [close])

  const open = useCallback(async () => {
    const host = (window as SmallWindowHost).documentPictureInPicture
    if (!host || opening.current) {
      return
    }
    if (opened.current && !opened.current.closed) {
      opened.current.focus()
      return
    }
    opening.current = true
    setRefused(false)
    let next: Window
    try {
      next = await host.requestWindow({ width, height: fitHeight(height) })
    } catch {
      setRefused(true)
      return
    } finally {
      opening.current = false
    }
    // Trong lúc chờ mở, người dùng đã rời trang hoặc đóng khung.
    if (!mounted.current) {
      next.close()
      return
    }
    next.document.documentElement.lang = document.documentElement.lang
    next.document.title = title
    copyStyles(next.document)
    // So đúng cửa sổ: Chrome báo cửa sổ cũ đóng SAU khi cửa sổ mới đã mở.
    next.addEventListener(
      'pagehide',
      () => {
        if (opened.current === next) {
          opened.current = null
          setCurrent(null)
        }
      },
      { once: true },
    )
    opened.current = next
    setCurrent(next)
  }, [height, title, width])

  return { supported: 'documentPictureInPicture' in window, window: current, refused, open, close }
}
