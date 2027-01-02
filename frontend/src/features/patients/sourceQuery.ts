import type { PatientSourceLookupResult, PatientSourceQuery } from '../../api/patients'

/** Câu báo khi không lấy được người bệnh từ hệ thống bệnh viện. */
export const sourceNotices: Partial<Record<PatientSourceLookupResult['status'], string>> = {
  NotFound: 'Không tìm thấy người bệnh trong hệ thống bệnh viện. Vui lòng kiểm tra lại hoặc nhập trực tiếp.',
  Unavailable: 'Chưa kết nối được hệ thống thông tin người bệnh của bệnh viện. Vui lòng thử lại sau hoặc nhập trực tiếp.',
  Disabled: 'Chưa cấu hình kết nối hệ thống thông tin người bệnh.',
}

/** Tra ra hồ sơ đã ngưng sử dụng (quyết định 164): không chọn được để lập phiếu. */
export const inactivePatientNotice =
  'Người bệnh đã có hồ sơ nhưng đang ngưng sử dụng, không lập phiếu mới được. Nhờ quản trị kiểm tra và mở lại nếu cần.'

/**
 * Từ khóa tìm hồ sơ là một mã tra được trên hệ thống bệnh viện (quyết định 162): đủ 12 chữ số là số CCCD; một từ có chữ số là mã
 * người bệnh. Họ tên hay số CCCD gõ dở không tra được: null.
 */
export function sourceQueryOf(keyword: string): PatientSourceQuery | null {
  const value = keyword.trim()
  if (/^\d{12}$/.test(value)) {
    return { citizenId: value }
  }
  return /^(?=.*\d)[A-Za-z0-9._/-]{1,50}$/.test(value) ? { patientCode: value } : null
}
