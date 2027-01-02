/**
 * Nhập liệu bằng giọng nói tiếng Việt (quyết định 136): dùng chức năng nhận giọng nói có sẵn của trình duyệt (Web Speech API).
 * Phần mềm không ghi âm, không gửi âm thanh về máy chủ của bệnh viện; trình duyệt tự nhận dạng (thường qua dịch vụ của hãng trình
 * duyệt), vì vậy quản trị phải bật ở Cấu hình hệ thống thì mới có nút micro.
 */

/** Phần của SpeechRecognition mà phần mềm dùng (TypeScript chưa có sẵn kiểu này). */
export interface SpeechRecognizer {
  lang: string
  continuous: boolean
  interimResults: boolean
  onresult: ((event: { resultIndex: number; results: ArrayLike<ArrayLike<{ transcript: string }> & { isFinal: boolean }> }) => void) | null
  onerror: ((event: { error: string }) => void) | null
  onend: (() => void) | null
  start(): void
  stop(): void
  abort(): void
}

type SpeechWindow = Window & { SpeechRecognition?: new () => SpeechRecognizer; webkitSpeechRecognition?: new () => SpeechRecognizer }

export function speechRecognizerClass(): (new () => SpeechRecognizer) | undefined {
  const w = window as SpeechWindow
  return w.SpeechRecognition ?? w.webkitSpeechRecognition
}

/**
 * ready: dùng được. Còn lại là lý do nút micro bị khóa: trình duyệt không nhận giọng nói; trang không chạy https; máy chủ web chặn
 * micro (header Permissions-Policy); máy không có micro; người dùng hoặc trình duyệt chặn quyền micro.
 */
export type DictationStatus = 'ready' | 'unsupported' | 'insecure' | 'policy' | 'no-microphone' | 'denied'

export const DICTATION_REASONS: Record<Exclude<DictationStatus, 'ready'>, string> = {
  unsupported: 'Trình duyệt này không nhận giọng nói. Dùng Chrome, Edge hoặc Safari.',
  insecure: 'Nhập bằng giọng nói chỉ chạy trên địa chỉ https.',
  policy: 'Máy chủ web chưa cho phép dùng micro. Báo phòng CNTT (tài liệu triển khai, mục 5.60).',
  'no-microphone': 'Không tìm thấy micro trên máy này. Cắm micro hoặc tai nghe có micro.',
  denied: 'Trình duyệt đang chặn micro. Mở cài đặt trang (biểu tượng ổ khóa cạnh địa chỉ) và cho phép Micro.',
}

/** Tự kiểm tra máy đang dùng có nhập bằng giọng nói được không. Không bật micro, không hỏi quyền. */
export async function checkDictation(): Promise<DictationStatus> {
  if (!speechRecognizerClass()) return 'unsupported'
  if (window.isSecureContext === false) return 'insecure'
  const policy = (document as Document & { featurePolicy?: { allowsFeature?: (name: string) => boolean } }).featurePolicy
  try {
    if (policy?.allowsFeature && !policy.allowsFeature('microphone')) return 'policy'
  } catch {
    // Trình duyệt không cho hỏi chính sách: kiểm tra tiếp các bước sau.
  }
  try {
    const devices = await navigator.mediaDevices?.enumerateDevices?.()
    if (devices && !devices.some((d) => d.kind === 'audioinput')) return 'no-microphone'
  } catch {
    // Không liệt kê được thiết bị: để trình duyệt báo lỗi khi bấm nút.
  }
  try {
    const permission = await navigator.permissions?.query?.({ name: 'microphone' as PermissionName })
    if (permission?.state === 'denied') return 'denied'
  } catch {
    // Safari, Firefox không hỏi được quyền micro kiểu này.
  }
  return 'ready'
}

export type DictationField = HTMLInputElement | HTMLTextAreaElement

const TEXT_INPUT_TYPES = new Set(['', 'text', 'search'])

/** Ô nhập chữ tự do đọc vào được: không phải mật khẩu, số, ngày, ô chọn, ô chỉ đọc, ô đánh dấu không đọc. */
export function isDictationField(element: Element | null): element is DictationField {
  if (!element) return false
  const isTextArea = element instanceof HTMLTextAreaElement
  const isInput = element instanceof HTMLInputElement && TEXT_INPUT_TYPES.has((element.getAttribute('type') ?? '').toLowerCase())
  if (!isTextArea && !isInput) return false
  const field = element as DictationField
  if (field.readOnly || field.disabled) return false
  if (['numeric', 'decimal', 'tel', 'none'].includes(field.inputMode)) return false
  if (field.getAttribute('role') === 'combobox' || field.getAttribute('role') === 'spinbutton') return false
  if ((field.getAttribute('autocomplete') ?? '').includes('password')) return false
  return !field.closest('.ant-select, .ant-picker, .ant-input-number, .ant-otp, [data-no-dictation]')
}

/** Chèn lời đã nhận dạng vào vị trí con trỏ của ô (thay phần đang bôi đen), theo cách React nhận ra thay đổi. */
export function insertDictatedText(field: DictationField, spoken: string): void {
  const text = spoken.trim()
  if (!text) return
  const value = field.value
  const start = field.selectionStart ?? value.length
  const end = field.selectionEnd ?? value.length
  const before = value.slice(0, start)
  const after = value.slice(end)
  let insert = (before && !/\s$/.test(before) ? ' ' : '') + text
  if (after && !/^[\s.,;:!?)]/.test(after)) insert += ' '
  if (field.maxLength > 0) insert = insert.slice(0, Math.max(0, field.maxLength - before.length - after.length))
  if (!insert) return
  const prototype = field instanceof HTMLTextAreaElement ? HTMLTextAreaElement.prototype : HTMLInputElement.prototype
  Object.getOwnPropertyDescriptor(prototype, 'value')?.set?.call(field, before + insert + after)
  const caret = before.length + insert.length
  try {
    field.setSelectionRange(caret, caret)
  } catch {
    // Một số loại ô không cho đặt con trỏ.
  }
  field.dispatchEvent(new Event('input', { bubbles: true }))
}
