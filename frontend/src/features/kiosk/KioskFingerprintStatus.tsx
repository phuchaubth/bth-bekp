import { FingerprintStatus } from '../fingerprint/FingerprintStatus'

/**
 * Dòng "Máy đọc vân tay" trong hộp dành cho nhân viên (quyết định 130): bấm "Kiểm tra" để biết vì sao kiosk này chưa có nút điểm
 * chỉ. Phần kiểm tra dùng chung với máy tính của nhân viên (quyết định 132), ở đây chỉ chọn câu chữ của kiosk. Trang kiosk chỉ hiện
 * dòng này khi máy chủ đã bật điểm chỉ (`enabled` luôn đúng ở đó; `false` chỉ còn để test lý do "chưa bật").
 */
export function KioskFingerprintStatus({ enabled }: { enabled: boolean }) {
  return <FingerprintStatus enabled={enabled} place="kiosk" />
}
