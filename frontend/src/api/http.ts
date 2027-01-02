import { tokenStore } from '../auth/tokenStore'
import { MAINTENANCE_ERROR_CODE, maintenanceStore } from './maintenanceStore'
import { OUTSIDE_NETWORK_ERROR_CODE, networkAccessStore } from './networkAccessStore'

/** Lỗi trả về từ API, đọc từ ProblemDetails (RFC 9457) nếu có. */
export class ApiError extends Error {
  readonly status: number
  readonly code?: string
  readonly traceId?: string
  readonly fieldErrors?: Record<string, string[]>
  /** Toàn bộ ProblemDetails (gồm thông tin bổ sung, ví dụ existingPatientId). */
  readonly problem?: Record<string, unknown>

  constructor(
    message: string,
    status: number,
    options: {
      code?: string
      traceId?: string
      fieldErrors?: Record<string, string[]>
      problem?: Record<string, unknown>
    } = {},
  ) {
    super(message)
    this.name = 'ApiError'
    this.status = status
    this.code = options.code
    this.traceId = options.traceId
    this.fieldErrors = options.fieldErrors
    this.problem = options.problem
  }
}

interface ProblemDetails {
  title?: string
  detail?: string
  code?: string
  traceId?: string
  errors?: Record<string, string[]>
}

export interface RequestOptions {
  method?: 'GET' | 'POST' | 'PUT' | 'DELETE'
  body?: unknown
  signal?: AbortSignal
  /** Gửi kèm access token (mặc định: có). */
  auth?: boolean
  /** Dùng token này thay cho access token đang đăng nhập (ví dụ token phiên ký); không tự làm mới phiên. */
  token?: string
  /** Header thêm (ví dụ khóa điện thoại điểm danh); không ghi đè header của phiên đăng nhập. */
  headers?: Record<string, string>
  /**
   * Chờ tối đa bấy nhiêu ms cho cả lượt gọi (gửi, làm mới phiên khi token hết hạn, gửi lại, đọc trả lời). Quá hạn thì hủy yêu
   * cầu và báo ApiError mã `request.timeout` (status 0): máy chủ có thể đã nhận và xử lý xong. Không đặt: chờ như trước.
   */
  timeoutMs?: number
}

/** Mã lỗi khi yêu cầu quá `timeoutMs` mà chưa có trả lời. */
export const REQUEST_TIMEOUT_CODE = 'request.timeout'

/** Được AuthProvider đăng ký: làm mới phiên và trả về access token mới (hoặc null nếu phải đăng nhập lại). */
type RefreshHandler = () => Promise<string | null>

let refreshHandler: RefreshHandler | null = null

export function setRefreshHandler(handler: RefreshHandler | null): void {
  refreshHandler = handler
}

const baseUrl: string = import.meta.env.VITE_API_BASE_URL ?? ''

export async function apiRequest<T>(path: string, options: RequestOptions = {}): Promise<T> {
  if (options.timeoutMs === undefined) {
    return request<T>(path, options)
  }
  // Quyết định 129: hạn chờ tính cả lúc chờ làm mới phiên dùng chung (không nhận tín hiệu hủy), nên chạy đua với tín hiệu hủy
  // thay vì chỉ truyền tín hiệu cho fetch.
  const controller = new AbortController()
  const outer = options.signal
  const forward = () => controller.abort()
  if (outer?.aborted) {
    controller.abort()
  } else {
    outer?.addEventListener('abort', forward, { once: true })
  }
  let timedOut = false
  const timer = setTimeout(() => {
    timedOut = true
    controller.abort()
  }, options.timeoutMs)
  const aborted = new Promise<never>((_, reject) => {
    const fail = () => reject(new DOMException('Đã hủy yêu cầu.', 'AbortError'))
    if (controller.signal.aborted) {
      fail()
    } else {
      controller.signal.addEventListener('abort', fail, { once: true })
    }
  })
  try {
    return await Promise.race([request<T>(path, { ...options, signal: controller.signal }), aborted])
  } catch (error) {
    if (timedOut) {
      throw new ApiError('Máy chủ chưa trả lời trong thời gian chờ.', 0, { code: REQUEST_TIMEOUT_CODE })
    }
    throw error
  } finally {
    clearTimeout(timer)
    outer?.removeEventListener('abort', forward)
  }
}

async function request<T>(path: string, options: RequestOptions): Promise<T> {
  const useAuth = options.auth !== false
  let response = await send(path, options, useAuth)

  // Access token hết hạn: làm mới phiên một lần rồi gửi lại yêu cầu.
  if (response.status === 401 && useAuth && !options.token && refreshHandler) {
    const newToken = await refreshHandler()
    if (newToken) {
      response = await send(path, options, useAuth)
    }
  }

  if (!response.ok) {
    throw await toApiError(response)
  }

  if (response.status === 204) {
    return undefined as T
  }

  const text = await response.text()
  return (text ? JSON.parse(text) : undefined) as T
}

/** Tải file nhị phân có xác thực (ví dụ PDF phiếu); tự làm mới phiên một lần khi access token hết hạn. */
export async function apiBlob(path: string, signal?: AbortSignal): Promise<Blob> {
  let response = await send(path, { signal }, true)
  if (response.status === 401 && refreshHandler) {
    const newToken = await refreshHandler()
    if (newToken) {
      response = await send(path, { signal }, true)
    }
  }

  if (!response.ok) {
    throw await toApiError(response)
  }

  return response.blob()
}

export interface DownloadedFile {
  blob: Blob
  fileName: string
  headers: Headers
}

/** Tải file do máy chủ tạo (POST, ví dụ xuất Excel/CSV); lấy tên file từ Content-Disposition. */
export async function apiDownload(path: string, body: unknown, signal?: AbortSignal): Promise<DownloadedFile> {
  return downloadFile(path, { method: 'POST', body, signal })
}

/** Tải file do máy chủ tạo bằng GET (ví dụ danh sách thiết bị theo bộ lọc, file mẫu nhập); lấy tên file từ Content-Disposition. */
export async function apiGetFile(path: string, signal?: AbortSignal): Promise<DownloadedFile> {
  return downloadFile(path, { signal })
}

async function downloadFile(path: string, options: RequestOptions): Promise<DownloadedFile> {
  let response = await send(path, options, true)
  if (response.status === 401 && refreshHandler) {
    const newToken = await refreshHandler()
    if (newToken) {
      response = await send(path, options, true)
    }
  }

  if (!response.ok) {
    throw await toApiError(response)
  }

  return { blob: await response.blob(), fileName: fileNameFrom(response.headers.get('Content-Disposition')), headers: response.headers }
}

/** Tên file trong Content-Disposition (ưu tiên dạng filename*=UTF-8''…). */
export function fileNameFrom(contentDisposition: string | null, fallback = 'tai-xuong'): string {
  if (!contentDisposition) {
    return fallback
  }
  const utf8 = /filename\*=UTF-8''([^;]+)/i.exec(contentDisposition)
  if (utf8) {
    try {
      return decodeURIComponent(utf8[1])
    } catch {
      return fallback
    }
  }
  const plain = /filename="?([^";]+)"?/i.exec(contentDisposition)
  return plain ? plain[1] : fallback
}

/** GET không cần đăng nhập (ví dụ health check). */
export function getJson<T>(path: string, signal?: AbortSignal): Promise<T> {
  return apiRequest<T>(path, { signal, auth: false })
}

async function send(path: string, options: RequestOptions, useAuth: boolean): Promise<Response> {
  const headers: Record<string, string> = {
    ...options.headers,
    Accept: 'application/json',
    // Header bắt buộc cho endpoint dùng cookie (chống CSRF); trình duyệt không cho trang khác tự gửi header này.
    'X-Requested-With': 'consent-web',
  }
  if (options.body !== undefined) {
    headers['Content-Type'] = 'application/json'
  }
  const token = options.token ?? (useAuth ? tokenStore.get() : null)
  if (token) {
    headers.Authorization = `Bearer ${token}`
  }

  try {
    return await fetch(`${baseUrl}${path}`, {
      method: options.method ?? 'GET',
      headers,
      body: options.body === undefined ? undefined : JSON.stringify(options.body),
      credentials: 'include',
      signal: options.signal,
    })
  } catch (error) {
    if (error instanceof DOMException && error.name === 'AbortError') {
      throw error
    }
    throw new ApiError('Không kết nối được tới máy chủ. Vui lòng kiểm tra mạng.', 0)
  }
}

async function toApiError(response: Response): Promise<ApiError> {
  let problem: ProblemDetails | undefined
  try {
    problem = (await response.json()) as ProblemDetails
  } catch {
    problem = undefined
  }

  const error = new ApiError(problem?.title ?? `Máy chủ trả về lỗi (${response.status}).`, response.status, {
    code: problem?.code,
    traceId: problem?.traceId,
    fieldErrors: problem?.errors,
    problem: problem as Record<string, unknown> | undefined,
  })
  if (response.status === 503) {
    reportUnavailable(error)
  }
  // Ngoài mạng bệnh viện (quyết định 80): phiên đóng lại, trang đăng nhập báo lý do.
  if (response.status === 403 && error.code === OUTSIDE_NETWORK_ERROR_CODE) {
    networkAccessStore.report(error.message)
  }
  return error
}

/**
 * 503 (quyết định 53): hiện màn hình "Hệ thống đang bảo trì". Có mã `system.maintenance` là quản trị đang bật bảo trì (kèm lý do,
 * giờ dự kiến xong); không có là IIS trả khi ứng dụng đang dừng (đang cài gói, chạy script).
 */
function reportUnavailable(error: ApiError): void {
  const maintenance = error.code === MAINTENANCE_ERROR_CODE
  const text = (value: unknown) => (maintenance && typeof value === 'string' && value ? value : null)
  maintenanceStore.report({
    kind: maintenance ? 'maintenance' : 'unavailable',
    reason: text(error.problem?.reason),
    expectedEndAtUtc: text(error.problem?.expectedEndAtUtc),
  })
}
