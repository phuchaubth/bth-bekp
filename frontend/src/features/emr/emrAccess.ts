import type { EmrTarget } from '../../api/emr'

/** Trang đẩy PDF phiếu đã ký lên HIS và trang chọn nơi lưu trên HIS cho từng mẫu (quyết định 196). */
export const EMR_FILING_PATH = '/day-len-his'
export const EMR_PLACES_PATH = '/mau-phieu/noi-luu-tren-his'

export const emrTargetLabels: Record<EmrTarget, string> = {
  Simulated: 'HIS giả lập',
  Test: 'HIS thử nghiệm',
  Production: 'HIS đang dùng thật',
}
