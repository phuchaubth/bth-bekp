import { ApiError } from '../../api/http'

/** Các trường máy chủ báo khi từ chối dấu điểm chỉ bằng lỗi 400 (ảnh, ngón tay, gửi kèm chữ ký tay), theo thứ tự ưu tiên. */
const FINGERPRINT_FIELDS = ['fingerprint.image', 'fingerprint.finger', 'image'] as const

/**
 * Câu máy chủ báo cho trường của dấu điểm chỉ khi trả 400 (ví dụ “Ảnh điểm chỉ không hợp lệ.”): lỗi 400 chỉ có tiêu đề chung
 * “Dữ liệu không hợp lệ.”, câu báo người bệnh nằm ở trường. Không có thì null. Kiosk và màn hình ký trên máy tính của nhân viên
 * dùng chung: máy chủ đặt tên trường như nhau ở cả hai nơi.
 */
export function fingerprintFieldError(failure: unknown): string | null {
  if (!(failure instanceof ApiError) || failure.status !== 400) {
    return null
  }
  for (const field of FINGERPRINT_FIELDS) {
    const messages: unknown = failure.fieldErrors?.[field]
    const message: unknown = Array.isArray(messages) ? messages[0] : undefined
    if (typeof message === 'string' && message) {
      return message
    }
  }
  return null
}
