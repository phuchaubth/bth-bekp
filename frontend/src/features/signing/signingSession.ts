import type { ConsentFormDetail } from '../../api/consentForms'
import type { KioskFingerprintConfig } from '../../api/kiosk'

/**
 * Phiên ký đang mở trên máy này. Chỉ giữ trong bộ nhớ: tải lại trang là mất phiên (người bệnh không dùng tiếp được),
 * nhân viên đăng nhập lại để mở phiên mới.
 */
export interface SigningSession {
  /** Token phiên ký: chỉ dùng để gửi chữ ký của người bệnh cho đúng phiếu này. */
  token: string
  expiresAtUtc: string
  /** Nội dung phiếu để hiển thị (đã tải trước khi đóng phiên đăng nhập của nhân viên); với bộ phiếu là phiếu đầu tiên. */
  form: ConsentFormDetail
  /** Ký cả bộ (quyết định 23, phương án b): mọi phiếu của phiên ký, người bệnh ký một lần cho tất cả. */
  bundle?: { bundleId: string; forms: ConsentFormDetail[] }
  /** Nhân viên mở phiên (điền sẵn khi đăng nhập lại để thoát chế độ ký). */
  staffUserName: string
  /**
   * Ký trên điện thoại riêng của người bệnh qua mã QR (quyết định 32): không có nút "Nhân viên: thoát chế độ ký", ký xong thì
   * người bệnh đóng trang.
   */
  remote?: boolean
  /** Gọi khi ký xong (trang ký trên điện thoại riêng xóa dữ liệu tạm của mã). */
  onSigned?: () => void
  /**
   * Câu đồng ý lấy dấu vân tay máy chủ gửi khi mở phiên ký (quyết định 132): có thì màn hình ký trên máy tính Windows của bệnh viện
   * mời thêm "Điểm chỉ thay chữ ký". Chỉ giữ trong bộ nhớ như token; `null` hoặc không có: phiên ký này chỉ ký tay (máy chủ chưa
   * bật, người ký là người đại diện, phiên ký qua mã QR).
   */
  fingerprint?: KioskFingerprintConfig | null
}

let current: SigningSession | null = null

export const signingSession = {
  get: (): SigningSession | null => current,
  set: (session: SigningSession): void => {
    current = session
  },
  clear: (): void => {
    current = null
  },
  /**
   * Thôi điểm chỉ cho tới hết phiên ký có token này (quyết định 132): máy chủ từ chối điểm chỉ, hoặc máy đọc không dùng được nữa.
   * Màn hình ký mở lại trong cùng phiên cũng không mời điểm chỉ nữa. Phiên ký khác (mở sau) thì không đụng tới.
   */
  dropFingerprint: (token: string): void => {
    if (current?.token === token && current.fingerprint) {
      current = { ...current, fingerprint: null }
    }
  },
}

export const SIGNING_PATH = '/ky-phieu'
