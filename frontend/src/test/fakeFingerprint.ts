import { vi } from 'vitest'
import { FINGERPRINT_HELPER_ORIGIN } from '../features/fingerprint/fingerprintOrigin'
import type { ApiCall } from './mockApi'

/*
 * Giả lập máy Windows có chương trình điểm chỉ (kiosk, quyết định 130; máy tính của nhân viên ở chế độ ký, quyết định 132): chuỗi
 * nhận dạng trình duyệt, quyền kết nối chính máy đó, trả lời của chương trình điểm chỉ. Ảnh là ảnh giả lập, không phải vân tay thật.
 */

export const WINDOWS_KIOSK_UA =
  'Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/146.0.0.0 Safari/537.36'
export const ANDROID_TABLET_UA =
  'Mozilla/5.0 (Linux; Android 10; K) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/146.0.0.0 Safari/537.36'
export const IPAD_UA =
  'Mozilla/5.0 (iPad; CPU OS 18_5 like Mac OS X) AppleWebKit/605.1.15 (KHTML, like Gecko) Version/18.5 Mobile/15E148 Safari/604.1'

/** Ảnh PNG giả lập (đúng 8 byte đầu của file PNG, Base64 hợp lệ). */
export const FAKE_FINGERPRINT_PNG = 'iVBORw0KGgoAAAANSUhEUgAAAAE='
export const OTHER_FINGERPRINT_PNG = 'iVBORw0KGgoAAAANSUhEUgAAAAI='

export const helperReady = {
  contract: 1,
  helperVersion: '1.0.0',
  ready: true,
  busy: false,
  reader: { model: 'Máy đọc giả lập', width: 300, height: 400, dpi: 500 },
  problem: null,
}

export const helperCapture = (image = FAKE_FINGERPRINT_PNG) => ({ contract: 1, image, width: 300, height: 400, dpi: 500, quality: 80 })

export function asUserAgent(userAgent: string) {
  vi.spyOn(navigator, 'userAgent', 'get').mockReturnValue(userAgent)
}

/** Tên quyền kết nối máy kiosk (tên mới, tên cũ). */
const LOOPBACK_NAMES = ['loopback-network', 'local-network-access']

/**
 * Quyền kết nối máy kiosk của trình duyệt (`throws`: trình duyệt không biết tên quyền). Quyền camera (hộp dành cho nhân viên) luôn là
 * chưa hỏi. Trả về hàm hỏi quyền giả lập.
 */
export function installLoopbackPermission(state: PermissionState | 'throws' = 'granted') {
  const query = vi.fn(async ({ name }: { name: string }) => {
    if (!LOOPBACK_NAMES.includes(name)) {
      return { state: 'prompt' as PermissionState }
    }
    if (state === 'throws') {
      throw new TypeError(`The provided value '${name}' is not a valid enum value of type PermissionName.`)
    }
    return { state }
  })
  Object.defineProperty(navigator, 'permissions', { configurable: true, value: { query } })
  return query
}

export function removePermissions() {
  Reflect.deleteProperty(navigator, 'permissions')
}

/** Các lần trang hỏi quyền kết nối máy kiosk. */
export const loopbackQueries = (query: ReturnType<typeof installLoopbackPermission>) =>
  query.mock.calls.filter(([descriptor]) => LOOPBACK_NAMES.includes(descriptor.name))

/** Các yêu cầu gửi tới chương trình điểm chỉ (127.0.0.1:18130). */
export const helperCalls = (calls: ApiCall[]) => calls.filter((call) => call.origin === FINGERPRINT_HELPER_ORIGIN)

/** Như chương trình điểm chỉ đang chờ ngón tay: không trả lời; trang hủy thì báo AbortError như trình duyệt. */
export const waitingForFinger = (call: ApiCall) =>
  new Promise<Response>((_, reject) => {
    call.signal?.addEventListener('abort', () => reject(new DOMException('The operation was aborted.', 'AbortError')))
  })
