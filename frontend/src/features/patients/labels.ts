import type { Gender, Relationship } from '../../api/patients'

export const genderLabels: Record<Gender, string> = { Male: 'Nam', Female: 'Nữ' }

export const relationshipLabels: Record<Relationship, string> = {
  Father: 'Cha',
  Mother: 'Mẹ',
  Spouse: 'Vợ/Chồng',
  Child: 'Con',
  Sibling: 'Anh/chị/em ruột',
  Guardian: 'Người giám hộ',
  Relative: 'Người thân khác',
  Other: 'Khác',
}

export function ageFrom(dateOfBirth: string, today = new Date()): number {
  const [year, month, day] = dateOfBirth.split('-').map(Number)
  let age = today.getFullYear() - year
  if (today.getMonth() + 1 < month || (today.getMonth() + 1 === month && today.getDate() < day)) {
    age--
  }
  return age
}

/**
 * Người bệnh chia theo khoa (quyết định 41): người không xem toàn viện chỉ thấy người bệnh có phiếu ở khoa mình, phiếu mình
 * lập hoặc hồ sơ mình tạo; người bệnh khác tìm bằng đúng mã người bệnh hoặc đủ 12 số CCCD.
 */
export const departmentPatientsHint =
  'Danh sách chỉ có người bệnh có phiếu ở khoa của bạn, phiếu bạn lập hoặc hồ sơ bạn tiếp nhận. Người bệnh khác: tìm bằng đúng mã người bệnh hoặc đủ 12 số CCCD.'
