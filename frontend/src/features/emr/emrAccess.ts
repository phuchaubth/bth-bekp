import type { EmrTarget } from '../../api/emr'
import { Permissions } from '../../auth/permissions'
import { ASSESSMENT_RECORD_PERMISSIONS } from '../assessments/assessmentAccess'

/** Trang đẩy PDF phiếu đã ký lên HIS và trang chọn nơi lưu trên HIS cho từng mẫu (quyết định 196). */
export const EMR_FILING_PATH = '/day-len-his'
export const EMR_PLACES_PATH = '/mau-phieu/noi-luu-tren-his'

/** Người ký hoàn tất phiếu: phiếu tự gửi đứng tên họ trên HIS nên họ phải liên kết tài khoản HIS (quyết định 206). */
export const HIS_SIGNER_PERMISSIONS = [Permissions.ConsentsSign, ...ASSESSMENT_RECORD_PERMISSIONS]

export const emrTargetLabels: Record<EmrTarget, string> = {
  Simulated: 'HIS giả lập',
  Test: 'HIS thử nghiệm',
  Production: 'HIS đang dùng thật',
}
