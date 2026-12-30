import { useEffect, useState } from 'react'

/**
 * Cài đặt của khung chép thông tin phiếu (quyết định 197): phím tắt cho từng việc và kiểu chép cả khối. Nhớ theo tài khoản trên trình
 * duyệt của máy đó, không gửi lên máy chủ.
 */
export interface CopySettings {
  /** Việc → phím, ví dụ `{ 'field:fullName': 'F2' }`; mỗi phím chỉ dùng cho một việc. */
  keys: Record<string, string>
  /** Chép cả khối, cả phiếu: mỗi ô một dòng, hoặc một hàng Excel. */
  layout: 'lines' | 'row'
}

const DEFAULTS: CopySettings = { keys: {}, layout: 'lines' }
const storageKey = (userId: string) => `consent.copyPanel.${userId}`

const MODIFIERS = new Set(['Control', 'Shift', 'Alt', 'AltGraph', 'Meta', 'CapsLock', 'NumLock', 'ScrollLock', 'Dead', 'Process', 'Unidentified'])
const PUNCTUATION: Record<string, string> = {
  Backquote: '`',
  Minus: '-',
  Equal: '=',
  BracketLeft: '[',
  BracketRight: ']',
  Backslash: '\\',
  Semicolon: ';',
  Quote: "'",
  Comma: ',',
  Period: '.',
  Slash: '/',
  NumpadAdd: 'Num +',
  NumpadSubtract: 'Num -',
  NumpadMultiply: 'Num *',
  NumpadDivide: 'Num /',
  NumpadDecimal: 'Num .',
}

type KeyPress = Pick<KeyboardEvent, 'code' | 'key' | 'ctrlKey' | 'altKey' | 'shiftKey' | 'metaKey'>

/** Tên phím vừa nhấn theo vị trí trên bàn phím, ví dụ "F2", "Alt+1", "Num 5"; mới giữ Ctrl, Alt, Shift thì `null`. */
export function keyName({ code, key, ctrlKey, altKey, shiftKey, metaKey }: KeyPress): string | null {
  if (MODIFIERS.has(key)) {
    return null
  }
  const base = /^(?:Key[A-Z]|Digit\d)$/.test(code)
    ? code.slice(-1)
    : /^Numpad\d$/.test(code)
      ? `Num ${code.slice(-1)}`
      : (PUNCTUATION[code] ?? (key === ' ' ? 'Space' : key.length === 1 ? key.toUpperCase() : key))
  return [ctrlKey && 'Ctrl', altKey && 'Alt', shiftKey && 'Shift', metaKey && 'Windows', base].filter(Boolean).join('+')
}

/** F1–F10 trừ F5 (tải lại trang), chữ, số, dấu, phím số bên phải, vài phím di chuyển; giữ thêm được Alt, Shift. */
const USABLE = /^(?:Alt\+)?(?:Shift\+)?(?:F(?:[1-46-9]|10)|[A-Z0-9`\-=[\]\\;',./]|Num [0-9+\-*/.]|Insert|Delete|Home|End|PageUp|PageDown)$/
/** Tổ hợp với Alt mà Windows hoặc trình duyệt giữ: đóng cửa sổ, trang chủ, menu, thanh địa chỉ, gõ ký tự bằng phím số. */
const TAKEN = /^Alt\+(?:Shift\+)?(?:F4|Home|[DEF]|Num .)$/

/** Đặt được phím này làm phím tắt (Enter, mũi tên, Esc, Tab khung đang dùng sẵn; Ctrl, F5, F11, F12 là của trình duyệt). */
export const isUsableKey = (name: string) => USABLE.test(name) && !TAKEN.test(name)

/** Phím gõ ra chữ hoặc sửa chữ: đang gõ trong một ô thì không coi là phím tắt. */
export const isTypingKey = (name: string) => !name.startsWith('Alt+') && !/(?:^|\+)F\d+$/.test(name)

/** Gán phím cho một việc (`null`: bỏ phím). Phím đang dùng cho việc khác thì chuyển sang việc này. */
export function assignKey(keys: CopySettings['keys'], action: string, name: string | null): CopySettings['keys'] {
  const others = Object.entries(keys).filter(([other, used]) => other !== action && used !== name)
  return Object.fromEntries(name ? [...others, [action, name]] : others)
}

/** Cài đặt đã nhớ trên máy này; chưa có hoặc đọc không được thì theo mặc định, phím không còn hợp lệ thì bỏ. */
export function readCopySettings(userId: string): CopySettings {
  try {
    const saved = JSON.parse(window.localStorage.getItem(storageKey(userId)) ?? '{}') as Partial<CopySettings>
    let keys: CopySettings['keys'] = {}
    for (const [action, name] of Object.entries(saved.keys ?? {})) {
      if (typeof name === 'string' && isUsableKey(name)) {
        keys = assignKey(keys, action, name)
      }
    }
    return { keys, layout: saved.layout === 'row' ? 'row' : 'lines' }
  } catch {
    return DEFAULTS
  }
}

/** Cài đặt của tài khoản đang đăng nhập; đổi là nhớ ngay. */
export function useCopySettings(userId: string): [CopySettings, (settings: CopySettings) => void] {
  const [settings, setSettings] = useState(() => readCopySettings(userId))
  // Đặt phím ở thẻ trình duyệt khác thì thẻ này theo luôn, không ghi đè mất phím đó.
  useEffect(() => {
    const onStorage = (event: StorageEvent) => {
      if (event.key === storageKey(userId)) {
        setSettings(readCopySettings(userId))
      }
    }
    window.addEventListener('storage', onStorage)
    return () => window.removeEventListener('storage', onStorage)
  }, [userId])
  const save = (next: CopySettings) => {
    setSettings(next)
    try {
      window.localStorage.setItem(storageKey(userId), JSON.stringify(next))
    } catch {
      // Trình duyệt không cho lưu (chế độ riêng tư): chỉ dùng trong lần mở này.
    }
  }
  return [settings, save]
}
