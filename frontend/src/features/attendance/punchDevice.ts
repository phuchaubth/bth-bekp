import type { AttendanceQrInput, AttendanceStationCode } from '../../api/attendance'

/** Trang điểm danh trên điện thoại (quyết định 81b); mã QR tại khoa mở thẳng trang này. */
export const PUNCH_PATH = '/cham-cong/diem-danh'

/** Màn hình mã QR đặt tại khoa: toàn màn hình, không có menu. */
export const STATION_PATH = '/man-hinh-diem-danh'

const STORAGE_KEY = 'attendance-device'

interface StoredDevice {
  userId: string
  token: string
}

function read(): StoredDevice | null {
  try {
    const parsed: unknown = JSON.parse(window.localStorage.getItem(STORAGE_KEY) ?? 'null')
    return parsed && typeof parsed === 'object' && 'userId' in parsed && 'token' in parsed
      ? { userId: String(parsed.userId), token: String(parsed.token) }
      : null
  } catch {
    return null
  }
}

/**
 * Khóa phần mềm cấp cho điện thoại lúc đăng ký điểm danh, lưu trên trình duyệt của điện thoại. Mỗi trình duyệt giữ một khóa: đăng
 * ký cho tài khoản khác trên cùng điện thoại thì khóa cũ bị thay (một điện thoại một người).
 */
export const punchDeviceStore = {
  /** Khóa của tài khoản này trên trình duyệt này; null khi chưa đăng ký hoặc trình duyệt đang giữ khóa của tài khoản khác. */
  get(userId: string | undefined): string | null {
    const stored = read()
    return userId && stored?.userId === userId ? stored.token : null
  },
  set(userId: string, token: string): void {
    try {
      window.localStorage.setItem(STORAGE_KEY, JSON.stringify({ userId, token } satisfies StoredDevice))
    } catch {
      // Trình duyệt chặn lưu (chế độ ẩn danh): điểm danh không được, trang báo điện thoại chưa đăng ký.
    }
  },
  clear(): void {
    try {
      window.localStorage.removeItem(STORAGE_KEY)
    } catch {
      // Không lưu được thì cũng không có gì để xóa.
    }
  },
  /** Trình duyệt này đang giữ khóa của tài khoản khác. */
  heldByOther(userId: string | undefined): boolean {
    const stored = read()
    return stored !== null && stored.userId !== userId
  },
}

const GUID = /^[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}$/i
const CODE = /^[0-9a-f]{20}$/i

/** Mã QR trong địa chỉ trang (?k=khoa&s=bước&m=mã); null khi thiếu hoặc sai dạng. */
export function qrFromParams(params: URLSearchParams): AttendanceQrInput | null {
  const departmentId = params.get('k') ?? ''
  const step = Number(params.get('s'))
  const code = params.get('m') ?? ''
  return GUID.test(departmentId) && CODE.test(code) && Number.isSafeInteger(step) && step > 0 ? { departmentId, step, code } : null
}

/** Nội dung mã QR vừa quét bằng camera trong phần mềm: địa chỉ trang điểm danh có mã của khoa. */
export function parsePunchQr(raw: string): AttendanceQrInput | null {
  try {
    return qrFromParams(new URL(raw.trim(), window.location.origin).searchParams)
  } catch {
    return null
  }
}

/** Địa chỉ đưa vào mã QR trên màn hình điểm danh của khoa. */
export function punchQrUrl(code: AttendanceStationCode, origin: string = window.location.origin): string {
  const params = new URLSearchParams({ k: code.departmentId, s: String(code.step), m: code.code })
  return `${origin}${PUNCH_PATH}?${params.toString()}`
}

/** Tên gợi ý khi đăng ký điện thoại: hệ điều hành và trình duyệt (ví dụ "Android · Chrome"). */
export function suggestedDeviceName(userAgent: string = navigator.userAgent): string {
  const system = /iPhone|iPad|iPod/.test(userAgent)
    ? 'iPhone'
    : /Android/.test(userAgent)
      ? 'Android'
      : /Windows/.test(userAgent)
        ? 'Máy tính Windows'
        : /Macintosh/.test(userAgent)
          ? 'Máy Mac'
          : 'Điện thoại'
  const browser = /EdgA?\/|EdgiOS/.test(userAgent)
    ? 'Edge'
    : /SamsungBrowser/.test(userAgent)
      ? 'Samsung Internet'
      : /Firefox|FxiOS/.test(userAgent)
        ? 'Firefox'
        : /CriOS|Chrome\//.test(userAgent)
          ? 'Chrome'
          : /Safari/.test(userAgent)
            ? 'Safari'
            : 'Trình duyệt'
  return `${system} · ${browser}`
}

/** Số giây còn lại đến khi mã QR đổi, theo giờ máy chủ lúc tải mã. */
export function secondsUntilChange(code: AttendanceStationCode, receivedAtMs: number, nowMs: number): number {
  const remainingMs = Date.parse(code.expiresAtUtc) - Date.parse(code.serverTimeUtc) - (nowMs - receivedAtMs)
  return Math.max(0, Math.ceil(remainingMs / 1000))
}

/** Chiều cao dành cho tên khoa, giờ, lời nhắc, thời gian đổi mã và nút thoát trên màn hình điểm danh (px). */
export const STATION_RESERVED_HEIGHT = 370
/** Khung thẻ của mã QR (mẫu 9, quyết định 84) cao khoảng 1,2 lần chiều ngang. */
export const STATION_CARD_RATIO = 1.2

/**
 * Chiều ngang khung thẻ mã QR trên màn hình điểm danh: tối đa 60% chiều ngang và phần chiều cao còn lại sau các dòng chữ (máy tính
 * bảng nằm ngang vẫn thấy đủ thời gian đổi mã, nút thoát), trong khoảng 200–520 px.
 */
export function stationQrSize(width: number, height: number): number {
  return Math.max(200, Math.min(520, Math.floor(Math.min(width * 0.6, (height - STATION_RESERVED_HEIGHT) / STATION_CARD_RATIO))))
}

/** Lúc tải lại mã QR: ngay sau khi mã đổi (ít nhất 1 giây, nhiều nhất 1 bước); chưa có mã thì 5 giây. */
export function nextCodeRefreshMs(code: AttendanceStationCode | undefined): number {
  if (!code) {
    return 5000
  }

  const untilChange = Date.parse(code.expiresAtUtc) - Date.parse(code.serverTimeUtc) + 300
  return Math.min(Math.max(untilChange, 1000), code.stepSeconds * 1000 + 300)
}
