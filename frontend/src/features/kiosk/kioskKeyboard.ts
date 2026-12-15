import {
  createContext,
  useContext,
  useLayoutEffect,
  useState,
  type ChangeEvent,
  type KeyboardEvent,
  type RefObject,
} from 'react'
import { typedDateCaret, typedDateEdit } from './kioskDates'

/**
 * Bàn phím người bệnh dùng trên kiosk (quyết định 128). Kiosk màn hình lớn (máy tính cảm ứng) dùng bàn phím trên màn hình của
 * phần mềm (bàn phím số, bàn phím tiếng Việt). Kiosk là điện thoại, máy tính bảng thì dùng bàn phím của chính máy đó: người bệnh
 * quen tay, gõ tiếng Việt bằng bộ gõ của máy. Máy nhận sai (máy tính bảng Windows; máy tính bảng gắn máy quét: Android ẩn bàn
 * phím của máy khi có bàn phím rời) thì nhân viên chọn lại trong hộp dành cho nhân viên (giữ logo 3 giây). Lựa chọn được nhớ
 * trên trình duyệt của máy đó, không gửi lên máy chủ.
 */

/** `auto`: theo loại máy; `device`: bàn phím của máy; `app`: bàn phím trên màn hình của phần mềm. */
export type KioskKeyboardChoice = 'auto' | 'device' | 'app'

const STORAGE_KEY = 'consent.kioskKeyboard'

/** Lựa chọn đã nhớ trên máy này; chưa chọn (hoặc không đọc được) thì tự động. */
export function savedKeyboard(): KioskKeyboardChoice {
  try {
    const value = window.localStorage.getItem(STORAGE_KEY)
    return value === 'device' || value === 'app' ? value : 'auto'
  } catch {
    return 'auto'
  }
}

/** Nhớ lựa chọn trên máy này; tự động thì xóa lựa chọn đã nhớ. */
export function saveKeyboard(choice: KioskKeyboardChoice): void {
  try {
    if (choice === 'auto') {
      window.localStorage.removeItem(STORAGE_KEY)
    } else {
      window.localStorage.setItem(STORAGE_KEY, choice)
    }
  } catch {
    // Trình duyệt không cho lưu (chế độ riêng tư): lựa chọn chỉ dùng trong lần mở này.
  }
}

const mediaMatches = (query: string) => typeof window.matchMedia === 'function' && window.matchMedia(query).matches

/**
 * Điện thoại hoặc máy tính bảng: Android, iPhone, iPad (iPadOS báo là máy Mac nhưng có cảm ứng), và máy tính bảng Android mở
 * trang ở chế độ "trang web cho máy tính" (trình duyệt báo là Linux) mà không gắn chuột. Máy tính Windows cảm ứng (kiosk màn
 * hình lớn) và máy tính bảng Windows không phân biệt được: tính là máy tính.
 */
export function isPhoneOrTablet(
  userAgent: string = navigator.userAgent,
  touchPoints: number = navigator.maxTouchPoints,
  matches: (query: string) => boolean = mediaMatches,
): boolean {
  if (/Android|iPhone|iPad|iPod/.test(userAgent)) {
    return true
  }
  if (/Macintosh/.test(userAgent) && touchPoints > 1) {
    return true
  }
  return /X11; Linux/.test(userAgent) && touchPoints > 0 && matches('(pointer: coarse)') && !matches('(any-pointer: fine)')
}

/** Kiosk dùng bàn phím của máy: nhân viên chọn như vậy, hoặc để tự động và máy là điện thoại, máy tính bảng. */
export function usesDeviceKeyboard(choice: KioskKeyboardChoice, phoneOrTablet: boolean): boolean {
  return choice === 'device' || (choice === 'auto' && phoneOrTablet)
}

const DeviceKeyboardContext = createContext(false)

/** KioskPage cho các màn hình biết đang dùng bàn phím của máy; ngoài kiosk (và mặc định) là bàn phím của phần mềm. */
export const DeviceKeyboardProvider = DeviceKeyboardContext.Provider

export function useDeviceKeyboard(): boolean {
  return useContext(DeviceKeyboardContext)
}

/**
 * Phím Enter của bàn phím máy (Tiếp, Xong, Đi), trừ lúc bộ gõ đang ghép chữ: Enter đó chỉ chốt chữ đang gõ dấu tiếng Việt.
 */
export function isEnterKey(event: KeyboardEvent<HTMLInputElement>): boolean {
  return event.key === 'Enter' && !event.nativeEvent.isComposing && event.keyCode !== 229
}

/** Đóng bàn phím của máy (bỏ chọn ô đang nhập) để người bệnh thấy cả màn hình: báo lỗi, nút đang xử lý. */
export function closeDeviceKeyboard(): void {
  const active = document.activeElement
  if (active instanceof HTMLElement) {
    active.blur()
  }
}

/**
 * Ô ngày gõ bằng bàn phím của máy: sửa theo typedDateEdit rồi đặt lại con trỏ đúng chỗ đang sửa. Ô hiện lại dạng "12/03/1985"
 * sau mỗi lần gõ; không đặt lại thì trình duyệt đưa con trỏ về cuối ô và chữ số gõ tiếp rơi xuống cuối.
 */
export function useTypedDate(
  input: RefObject<HTMLInputElement | null>,
  digits: string,
  onDigits: (digits: string) => void,
): (event: ChangeEvent<HTMLInputElement>) => void {
  const [caret, setCaret] = useState<{ position: number } | null>(null)
  useLayoutEffect(() => {
    const element = input.current
    if (caret && element && element === document.activeElement) {
      element.setSelectionRange(caret.position, caret.position)
    }
  }, [caret, input])
  return (event) => {
    const element = event.target
    const forward = (event.nativeEvent as InputEvent).inputType === 'deleteContentForward'
    const edit = typedDateEdit(element.value, element.selectionStart ?? element.value.length, digits, forward)
    onDigits(edit.digits)
    // Đối tượng mới mỗi lần sửa: ô vẽ lại và con trỏ được đặt lại cả khi chữ số không đổi (gõ dấu "/" giữa ô).
    setCaret({ position: typedDateCaret(edit.caret) })
  }
}

/**
 * Ô nhập khi dùng bàn phím của máy: không tự điền, không gợi ý, không tự sửa. Máy dùng chung cho nhiều người bệnh, bàn phím không
 * được đưa họ tên, số điện thoại của người trước ra gợi ý.
 */
export const PRIVATE_INPUT = { autoComplete: 'off', autoCorrect: 'off', spellCheck: false } as const
