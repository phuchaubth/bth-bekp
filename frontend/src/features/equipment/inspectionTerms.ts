import { isInsurance, type InspectionKind } from '../../api/equipmentInspections'

/** Chữ trên hộp thoại, danh sách theo loại lịch: kiểm định, hiệu chuẩn, kiểm xạ (quyết định 74) hay bảo hiểm xe (quyết định 77). */
export interface InspectionTerms {
  insurance: boolean
  interval: string
  intervalHint: string
  due: string
  dueHint: string
  performedOn: string
  organization: string
  organizationPlaceholder: string
  certificate: string
  /** Nút, tiêu đề hộp ghi: "Ghi kết quả" hoặc "Ghi gia hạn". */
  record: string
  recorded: string
}

const INSPECTION: InspectionTerms = {
  insurance: false,
  interval: 'Chu kỳ (tháng)',
  intervalHint: 'Theo quy định của loại thiết bị; dùng để gợi ý ngày hiệu lực khi ghi kết quả.',
  due: 'Hạn kiểm định tiếp theo',
  dueHint: 'Ngày hết hiệu lực ghi trên giấy chứng nhận hoặc tem đang có (thiết bị mới: ngày phải kiểm định lần đầu).',
  performedOn: 'Ngày kiểm định',
  organization: 'Đơn vị thực hiện',
  organizationPlaceholder: 'Tên tổ chức kiểm định, hiệu chuẩn',
  certificate: 'Số giấy chứng nhận / tem',
  record: 'Ghi kết quả',
  recorded: 'Đã ghi kết quả kiểm định.',
}

const INSURANCE: InspectionTerms = {
  insurance: true,
  interval: 'Thời hạn bảo hiểm (tháng)',
  intervalHint: 'Thời hạn mỗi lần mua (thường 12 tháng; bảo hiểm bắt buộc xe máy có thể 24, 36 tháng); dùng để gợi ý hiệu lực khi gia hạn.',
  due: 'Ngày hết hạn bảo hiểm',
  dueHint: 'Ngày hết hiệu lực ghi trên giấy chứng nhận bảo hiểm đang có.',
  performedOn: 'Ngày cấp giấy chứng nhận',
  organization: 'Công ty bảo hiểm',
  organizationPlaceholder: 'Tên công ty bảo hiểm',
  certificate: 'Số giấy chứng nhận bảo hiểm',
  record: 'Ghi gia hạn',
  recorded: 'Đã ghi gia hạn bảo hiểm.',
}

export function inspectionTerms(kind: InspectionKind): InspectionTerms {
  return isInsurance(kind) ? INSURANCE : INSPECTION
}
