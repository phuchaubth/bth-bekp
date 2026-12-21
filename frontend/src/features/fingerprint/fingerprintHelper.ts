import { abortWith } from '../../utils/abort'
import { isPhoneOrTablet } from '../../utils/device'
import { FINGERPRINT_HELPER_CONTRACT, FINGERPRINT_HELPER_ORIGIN } from './fingerprintOrigin'

/*
 * Gọi chương trình điểm chỉ chạy trên chính máy đang mở trang: kiosk Windows (quyết định 130) hoặc máy tính Windows của nhân viên
 * ở chế độ ký (quyết định 132). Chỉ dùng fetch trực tiếp tới 127.0.0.1, không dùng apiRequest: không gửi cookie, token đăng nhập
 * hay địa chỉ trang. Chương trình điểm chỉ chỉ nhận đúng Host 127.0.0.1:18130 và đúng địa chỉ trang (Origin) đã cài cho máy đó;
 * sai thì trả 403 không kèm CORS, trình duyệt thấy như lỗi mạng.
 */

/** Chờ trạng thái máy đọc tối đa 2 giây: chậm hơn thì coi như máy này không điểm chỉ được, màn hình ký giữ như cũ. */
export const STATUS_TIMEOUT_MS = 2_000

/** Chờ lấy dấu tối đa 20 giây: chương trình điểm chỉ tự thôi chờ ngón tay sau 15 giây. */
export const CAPTURE_TIMEOUT_MS = 20_000

/** Ảnh tối đa 512 KB như máy chủ nhận, tính theo độ dài Base64. */
const MAX_IMAGE_BASE64_LENGTH = Math.ceil((512 * 1024) / 3) * 4

/** Base64 của 8 byte đầu mọi file PNG. */
const PNG_BASE64_PREFIX = 'iVBORw0KGgo'

/** Mã lỗi chương trình điểm chỉ trả về (`{ error: code }`). */
const HELPER_ERROR_CODES = [
  'busy',
  'no_finger',
  'poor_quality',
  'fake_finger',
  'reader_missing',
  'sdk_missing',
  'reader_error',
] as const

type HelperReplyCode = (typeof HELPER_ERROR_CODES)[number]

/**
 * Lỗi khi gọi chương trình điểm chỉ: mã chương trình trả về, hoặc `timeout` (quá hạn chờ), `network` (không kết nối được, kể
 * cả khi CSP hay chính sách trình duyệt chặn), `invalid` (trả lời không đúng giao kèo).
 */
export type HelperErrorCode = HelperReplyCode | 'timeout' | 'network' | 'invalid'

export class HelperError extends Error {
  readonly code: HelperErrorCode

  constructor(code: HelperErrorCode) {
    super(`Chương trình điểm chỉ báo lỗi: ${code}`)
    this.name = 'HelperError'
    this.code = code
  }
}

export type HelperProblem = 'reader_missing' | 'sdk_missing' | 'reader_error'

export interface HelperStatus {
  ready: boolean
  /** Đang lấy dấu cho một yêu cầu khác. */
  busy: boolean
  /** Máy đọc đang cắm (tên mẫu máy). */
  readerModel: string | null
  problem: HelperProblem | null
}

function isRecord(value: unknown): value is Record<string, unknown> {
  return typeof value === 'object' && value !== null && !Array.isArray(value)
}

function isPositiveNumber(value: unknown): boolean {
  return typeof value === 'number' && Number.isFinite(value) && value > 0
}

function isReader(value: unknown): value is { model: string } {
  return (
    isRecord(value) &&
    typeof value.model === 'string' &&
    isPositiveNumber(value.width) &&
    isPositiveNumber(value.height) &&
    isPositiveNumber(value.dpi)
  )
}

function isProblem(value: unknown): value is HelperProblem | null {
  return value === null || value === 'reader_missing' || value === 'sdk_missing' || value === 'reader_error'
}

/** Ảnh PNG dạng Base64 (không có tiền tố `data:`), không quá giới hạn của máy chủ. */
function isPngBase64(value: unknown): value is string {
  return (
    typeof value === 'string' &&
    value.length <= MAX_IMAGE_BASE64_LENGTH &&
    value.length % 4 === 0 &&
    value.startsWith(PNG_BASE64_PREFIX) &&
    /^[A-Za-z0-9+/]+={0,2}$/.test(value)
  )
}

async function send(path: string, method: 'GET' | 'POST', signal: AbortSignal): Promise<unknown> {
  const response = await fetch(`${FINGERPRINT_HELPER_ORIGIN}${path}`, {
    method,
    mode: 'cors',
    credentials: 'omit',
    cache: 'no-store',
    referrerPolicy: 'no-referrer',
    redirect: 'error',
    // Lấy dấu không cần dữ liệu gì; chương trình điểm chỉ chỉ nhận Content-Type application/json.
    ...(method === 'POST' ? { headers: { 'Content-Type': 'application/json' }, body: '{}' } : {}),
    signal,
  })
  let body: unknown = null
  try {
    body = await response.json()
  } catch {
    body = null
  }
  if (!response.ok) {
    const code = isRecord(body) ? body.error : undefined
    throw new HelperError(HELPER_ERROR_CODES.find((known) => known === code) ?? 'invalid')
  }
  return body
}

/**
 * Gọi chương trình điểm chỉ, chờ tối đa `timeoutMs`. Tín hiệu `signal` bị hủy (rời màn hình, về trang đầu, đăng xuất máy) thì
 * dừng ngay và báo AbortError; lỗi khác báo HelperError.
 */
async function callHelper(path: string, method: 'GET' | 'POST', timeoutMs: number, signal?: AbortSignal): Promise<unknown> {
  const controller = new AbortController()
  const unlink = abortWith(controller, signal)
  let timedOut = false
  const timer = setTimeout(() => {
    timedOut = true
    controller.abort()
  }, timeoutMs)
  const aborted = new Promise<never>((_, reject) => {
    const fail = () => reject(new DOMException('Đã hủy yêu cầu.', 'AbortError'))
    if (controller.signal.aborted) {
      fail()
    } else {
      controller.signal.addEventListener('abort', fail, { once: true })
    }
  })
  try {
    return await Promise.race([send(path, method, controller.signal), aborted])
  } catch (error) {
    if (signal?.aborted) {
      throw new DOMException('Đã hủy yêu cầu.', 'AbortError')
    }
    if (timedOut) {
      throw new HelperError('timeout')
    }
    throw error instanceof HelperError ? error : new HelperError('network')
  } finally {
    clearTimeout(timer)
    unlink()
  }
}

/** Trạng thái chương trình điểm chỉ và máy đọc (chờ tối đa 2 giây). Trả lời sai giao kèo thì báo HelperError `invalid`. */
export async function getHelperStatus(signal?: AbortSignal): Promise<HelperStatus> {
  const body = await callHelper('/v1/status', 'GET', STATUS_TIMEOUT_MS, signal)
  if (
    !isRecord(body) ||
    body.contract !== FINGERPRINT_HELPER_CONTRACT ||
    typeof body.helperVersion !== 'string' ||
    typeof body.ready !== 'boolean' ||
    typeof body.busy !== 'boolean' ||
    !(body.reader === null || isReader(body.reader)) ||
    !isProblem(body.problem) ||
    (body.ready && body.reader === null)
  ) {
    throw new HelperError('invalid')
  }
  return {
    ready: body.ready,
    busy: body.busy,
    readerModel: isReader(body.reader) ? body.reader.model : null,
    problem: body.problem,
  }
}

/**
 * Lấy một dấu vân tay (chờ tối đa 20 giây). Trả về ảnh PNG xám dạng Base64; ảnh chỉ giữ trong bộ nhớ của màn hình, không ghi
 * vào đâu khác.
 */
export async function captureFingerprint(signal?: AbortSignal): Promise<{ image: string }> {
  const body = await callHelper('/v1/capture', 'POST', CAPTURE_TIMEOUT_MS, signal)
  if (!isRecord(body) || body.contract !== FINGERPRINT_HELPER_CONTRACT || !isPngBase64(body.image)) {
    throw new HelperError('invalid')
  }
  return { image: body.image }
}

/**
 * Trình duyệt đã cho trang này kết nối tới chính máy đang mở trang (127.0.0.1) chưa, mà không hỏi người dùng. Chrome, Edge từ bản
 * 146 gọi quyền này là `loopback-network`; bản cũ hơn không biết tên đó (báo lỗi) mà dùng `local-network-access`. Chỉ khi chính
 * sách trình duyệt đã cho phép (`granted`) mới gọi chương trình điểm chỉ, để người bệnh không bao giờ gặp hộp hỏi quyền.
 */
export async function helperPermissionGranted(): Promise<boolean> {
  if (typeof navigator === 'undefined' || typeof navigator.permissions?.query !== 'function') {
    return false
  }
  let status: PermissionStatus
  try {
    status = await navigator.permissions.query({ name: 'loopback-network' as PermissionName })
  } catch {
    try {
      status = await navigator.permissions.query({ name: 'local-network-access' as PermissionName })
    } catch {
      return false
    }
  }
  return status.state === 'granted'
}

/** Máy tính Windows (kiosk, máy tính của nhân viên), không phải điện thoại hay máy tính bảng. */
export function isWindowsDesktop(userAgent: string = navigator.userAgent): boolean {
  return /Windows NT/.test(userAgent) && !isPhoneOrTablet(userAgent)
}

/** Lý do máy này chưa điểm chỉ được, theo thứ tự kiểm tra. */
export type FingerprintGateReason =
  | 'disabled'
  | 'not_windows'
  | 'no_permission'
  | 'csp'
  | 'unreachable'
  | 'contract'
  | 'busy'
  | HelperProblem

export type FingerprintGate = { ok: true; readerModel: string } | { ok: false; reason: FingerprintGateReason }

/** Chờ thêm chừng này sau khi gọi chương trình điểm chỉ không được, để kịp nhận sự kiện CSP chặn yêu cầu (nếu có). */
const CSP_EVENT_WAIT_MS = 150

/**
 * Máy này điểm chỉ được không (quyết định 130, 132), kiểm tra lần lượt và dừng ở điều đầu tiên chưa đạt: máy chủ đã bật, máy là
 * máy tính Windows, trình duyệt đã được phép kết nối chính máy này, chương trình điểm chỉ trả lời trong 2 giây đúng giao kèo và
 * máy đọc sẵn sàng. Chưa đạt điều nào thì không gọi tới chương trình điểm chỉ. `detectCsp` (nút "Kiểm tra" của nhân viên): phân
 * biệt CSP của trang chặn yêu cầu với không kết nối được.
 */
export async function checkFingerprintGate(
  enabled: boolean,
  signal?: AbortSignal,
  { detectCsp = false }: { detectCsp?: boolean } = {},
): Promise<FingerprintGate> {
  if (!enabled) {
    return { ok: false, reason: 'disabled' }
  }
  if (!isWindowsDesktop()) {
    return { ok: false, reason: 'not_windows' }
  }
  if (!(await helperPermissionGranted())) {
    return { ok: false, reason: 'no_permission' }
  }
  if (signal?.aborted) {
    throw new DOMException('Đã hủy yêu cầu.', 'AbortError')
  }
  let blockedByCsp = false
  const onViolation = (event: SecurityPolicyViolationEvent) => {
    if (event.blockedURI.startsWith(FINGERPRINT_HELPER_ORIGIN)) {
      blockedByCsp = true
    }
  }
  if (detectCsp) {
    document.addEventListener('securitypolicyviolation', onViolation)
  }
  try {
    const status = await getHelperStatus(signal)
    if (status.ready && status.readerModel !== null) {
      return { ok: true, readerModel: status.readerModel }
    }
    return { ok: false, reason: status.problem ?? (status.busy ? 'busy' : 'reader_error') }
  } catch (error) {
    if (!(error instanceof HelperError)) {
      throw error
    }
    if (error.code === 'invalid') {
      return { ok: false, reason: 'contract' }
    }
    if (detectCsp && !blockedByCsp && (error.code === 'network' || error.code === 'timeout')) {
      await new Promise((resolve) => setTimeout(resolve, CSP_EVENT_WAIT_MS))
    }
    if (blockedByCsp) {
      return { ok: false, reason: 'csp' }
    }
    switch (error.code) {
      case 'reader_missing':
      case 'sdk_missing':
      case 'reader_error':
      case 'busy':
        return { ok: false, reason: error.code }
      default:
        return { ok: false, reason: 'unreachable' }
    }
  } finally {
    if (detectCsp) {
      document.removeEventListener('securitypolicyviolation', onViolation)
    }
  }
}

/** Câu báo người bệnh khi máy đọc, chương trình điểm chỉ không dùng được nữa: thôi điểm chỉ trong lượt này, quay về ký tay. */
export const READER_NOT_READY_MESSAGE = 'Máy đọc vân tay chưa sẵn sàng. Vui lòng ký tay.'

/**
 * Câu báo người bệnh khi lấy dấu không được. `fatal`: máy đọc hay chương trình điểm chỉ không dùng được (rút máy đọc, chưa cài
 * thư viện, mất kết nối, trả lời sai giao kèo), màn hình ký quay về ký tay và không mời điểm chỉ nữa trong lượt (phiên ký) này.
 */
export function captureFailure(code: HelperErrorCode): { message: string; fatal: boolean } {
  switch (code) {
    case 'no_finger':
    case 'timeout':
      return {
        message: 'Chưa thấy ngón tay trên máy đọc. Đặt ngón tay lên mặt kính rồi bấm “Lấy dấu” lại, hoặc bấm “Ký tay thay”.',
        fatal: false,
      }
    case 'poor_quality':
      return { message: 'Dấu vân tay chưa rõ. Lau khô ngón tay, đặt phẳng rồi bấm “Lấy dấu” lại.', fatal: false }
    case 'fake_finger':
      return { message: 'Máy đọc chưa nhận được dấu vân tay. Vui lòng thử lại hoặc ký tay.', fatal: false }
    case 'busy':
      return { message: 'Máy đọc đang bận. Vui lòng chờ vài giây rồi thử lại.', fatal: false }
    default:
      return { message: READER_NOT_READY_MESSAGE, fatal: true }
  }
}
