// Không dùng DOM: test Node kiểm tra CSP (fingerprintCsp.node.test.ts) cũng đọc các hằng này.

/**
 * Địa chỉ chương trình điểm chỉ chạy trên chính máy đang mở trang: kiosk (quyết định 130) hoặc máy tính của nhân viên ở chế độ ký
 * (quyết định 132). Chỉ nghe trên 127.0.0.1, cổng cố định; CSP của trang web (`connect-src`) phải có đúng địa chỉ này.
 */
export const FINGERPRINT_HELPER_ORIGIN = 'http://127.0.0.1:18130'

/** Phiên bản giao kèo giữa trang web và chương trình điểm chỉ; khác số này thì trang không dùng điểm chỉ. */
export const FINGERPRINT_HELPER_CONTRACT = 1
