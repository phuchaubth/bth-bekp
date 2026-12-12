import {
  KINH_ETHNICITY,
  LISTED_RELIGIONS,
  type SampleContext,
  type SampleGender,
  type SampleRegistration,
  type SampleRegistrationInput,
} from '../../api/sampleRegistrations'
import { citizenIdMismatch, isValidCitizenId } from '../patients/cccd'
import type { CccdCard } from '../patients/cccdQrParser'

/** Lựa chọn "Khác" của mục Dân tộc, Tôn giáo: người lập ghi rõ ở ô bên cạnh. */
export const OTHER_CHOICE = '@other'

/** Giới hạn độ dài, khớp với máy chủ (SampleRegistration). */
export const SAMPLE_LIMITS = {
  fullName: 200,
  ethnicity: 50,
  religion: 50,
  educationLevel: 50,
  occupation: 100,
  address: 300,
  cancelReason: 500,
} as const

/** Năm sinh sớm nhất nhận được (nhập nhầm năm), như máy chủ. */
export const MIN_BIRTH_YEAR = 1900

/** Giá trị của form lập, sửa phiếu: 12 mục của mẫu; ngày sinh gõ dạng dd/mm/yyyy. */
export interface SampleFormValues {
  fullName: string
  gender?: SampleGender
  dateOfBirth: string
  /** "Kinh" hoặc OTHER_CHOICE. */
  ethnicityChoice?: string
  ethnicityOther?: string
  /** Một trong LISTED_RELIGIONS hoặc OTHER_CHOICE. */
  religionChoice?: string
  religionOther?: string
  educationLevel?: string
  citizenId?: string
  healthInsuranceNumber?: string
  occupation?: string
  permanentAddress: string
  currentAddress?: string
  phoneNumber: string
}

/**
 * Ngày đang gõ, chỉ giữ chữ số và dấu "/": gõ số liền nhau thì tự chen dấu ("12031985" → "12/03/1985", bàn phím số trên điện thoại
 * không có dấu "/"); tự gõ dấu thì giữ nguyên ("1/3/1985").
 */
export function formatDateText(text: string): string {
  const parts = text.replace(/[^\d/]/g, '').split('/')
  let day = parts[0]
  let month = parts[1] ?? ''
  let year = parts.slice(2).join('')
  if (day.length > 2) {
    month = day.slice(2) + month
    day = day.slice(0, 2)
  }
  if (month.length > 2) {
    year = month.slice(2) + year
    month = month.slice(0, 2)
  }
  year = year.slice(0, 4)
  const afterDay = month || year || parts.length > 1 ? '/' : ''
  const afterMonth = year || parts.length > 2 ? '/' : ''
  return `${day}${afterDay}${month}${afterMonth}${year}`
}

/** "12/03/1985" → "1985-03-12"; null nếu không phải ngày có thật. */
export function parseDateText(text: string | undefined): string | null {
  const match = /^(\d{1,2})\/(\d{1,2})\/(\d{4})$/.exec((text ?? '').trim())
  if (!match) {
    return null
  }
  const [day, month, year] = [Number(match[1]), Number(match[2]), Number(match[3])]
  const date = new Date(Date.UTC(year, month - 1, day))
  if (date.getUTCFullYear() !== year || date.getUTCMonth() !== month - 1 || date.getUTCDate() !== day) {
    return null
  }
  return `${match[3]}-${String(month).padStart(2, '0')}-${String(day).padStart(2, '0')}`
}

/** "1985-03-12" → "12/03/1985". */
export function toDateText(iso: string): string {
  const [year, month, day] = iso.split('-')
  return `${day}/${month}/${year}`
}

/** Hôm nay theo giờ Việt Nam (UTC+7), yyyy-MM-dd: ngày sinh không được sau ngày này. */
export function vietnamToday(now: Date = new Date()): string {
  return new Date(now.getTime() + 7 * 60 * 60 * 1000).toISOString().slice(0, 10)
}

/** Lỗi của ngày sinh đã gõ, hoặc null nếu hợp lệ. */
export function birthDateError(text: string | undefined, today: string = vietnamToday()): string | null {
  if (!text?.trim()) {
    return 'Nhập ngày sinh.'
  }
  const iso = parseDateText(text)
  if (!iso) {
    return 'Ngày sinh gõ dạng ngày/tháng/năm, ví dụ 12/03/1985.'
  }
  return iso > today || Number(iso.slice(0, 4)) < MIN_BIRTH_YEAR ? `Ngày sinh phải từ năm ${MIN_BIRTH_YEAR} đến hôm nay.` : null
}

/** Số căn cước, số hộ chiếu đã bỏ khoảng trắng, chữ in hoa (như máy chủ lưu). */
export function normalizeIdNumber(value: string | undefined): string {
  return (value ?? '').replace(/\s/g, '').toUpperCase()
}

/**
 * Lỗi của số căn cước/mã số định danh cá nhân/số hộ chiếu, hoặc null nếu hợp lệ (để trống được). Toàn chữ số là số căn cước: 12 chữ số,
 * khớp năm sinh và giới tính. Có chữ là số hộ chiếu: 6 đến 20 chữ không dấu và chữ số, có ít nhất một chữ số.
 */
export function idNumberError(value: string | undefined, birthDateText: string | undefined, gender: SampleGender | undefined): string | null {
  const text = normalizeIdNumber(value)
  if (!text) {
    return null
  }
  if (/^\d+$/.test(text)) {
    if (text.length !== 12) {
      return 'Số căn cước, mã số định danh cá nhân gồm 12 chữ số; số hộ chiếu thì nhập cả chữ và số.'
    }
    if (!isValidCitizenId(text)) {
      return 'Số căn cước không hợp lệ (3 số đầu phải là mã tỉnh).'
    }
    const birth = parseDateText(birthDateText)
    return birth && gender ? citizenIdMismatch(text, Number(birth.slice(0, 4)), gender) : null
  }
  return /^[A-Z0-9]{6,20}$/.test(text) && /\d/.test(text)
    ? null
    : 'Số hộ chiếu từ 6 đến 20 ký tự, chỉ gồm chữ không dấu và chữ số (có ít nhất một chữ số).'
}

/** Lỗi của số điện thoại, hoặc null nếu hợp lệ: 8 đến 15 chữ số, cho phép dấu + đầu số, khoảng trắng, chấm, gạch ngang, ngoặc. */
export function phoneError(value: string | undefined): string | null {
  if (!value?.trim()) {
    return 'Nhập số điện thoại liên lạc.'
  }
  const text = value.trim().replace(/[ .\-()]/g, '')
  return /^\+?\d{8,15}$/.test(text) ? null : 'Số điện thoại gồm 8 đến 15 chữ số.'
}

const blankToNull = (value: string | undefined) => value?.trim() || null

/** Giá trị form (đã qua kiểm tra) thành dữ liệu gửi máy chủ. */
export function toSampleInput(values: SampleFormValues): SampleRegistrationInput {
  return {
    fullName: values.fullName.trim(),
    gender: values.gender!,
    dateOfBirth: parseDateText(values.dateOfBirth)!,
    ethnicity: values.ethnicityChoice === OTHER_CHOICE ? (values.ethnicityOther ?? '').trim() : KINH_ETHNICITY,
    religion: values.religionChoice === OTHER_CHOICE ? (values.religionOther ?? '').trim() : (values.religionChoice ?? ''),
    educationLevel: blankToNull(values.educationLevel),
    citizenId: normalizeIdNumber(values.citizenId) || null,
    healthInsuranceNumber: (values.healthInsuranceNumber ?? '').replace(/\s/g, '').toUpperCase() || null,
    occupation: blankToNull(values.occupation),
    permanentAddress: values.permanentAddress.trim(),
    currentAddress: blankToNull(values.currentAddress),
    phoneNumber: values.phoneNumber.trim(),
  }
}

/** Phiếu đã lập thành giá trị form để sửa. */
export function toFormValues(registration: SampleRegistration): SampleFormValues {
  const listedReligion = (LISTED_RELIGIONS as readonly string[]).includes(registration.religion)
  const kinh = registration.ethnicity === KINH_ETHNICITY
  return {
    fullName: registration.fullName,
    gender: registration.gender,
    dateOfBirth: toDateText(registration.dateOfBirth),
    ethnicityChoice: kinh ? KINH_ETHNICITY : OTHER_CHOICE,
    ethnicityOther: kinh ? undefined : registration.ethnicity,
    religionChoice: listedReligion ? registration.religion : OTHER_CHOICE,
    religionOther: listedReligion ? undefined : registration.religion,
    educationLevel: registration.educationLevel ?? undefined,
    citizenId: registration.citizenId ?? undefined,
    healthInsuranceNumber: registration.healthInsuranceNumber ?? undefined,
    occupation: registration.occupation ?? undefined,
    permanentAddress: registration.permanentAddress,
    currentAddress: registration.currentAddress ?? undefined,
    phoneNumber: registration.phoneNumber,
  }
}

/** Các mục điền được từ mã QR trên căn cước: họ tên, giới tính, ngày sinh, số căn cước, địa chỉ thường trú. */
export function valuesFromCard(card: CccdCard): Partial<SampleFormValues> {
  return {
    fullName: card.fullName,
    gender: card.gender,
    dateOfBirth: toDateText(card.dateOfBirth),
    citizenId: card.citizenId,
    permanentAddress: card.permanentAddress,
  }
}

/** Trạng thái điều hướng sang trang lập phiếu để lập phiếu mới từ một phiếu đã quá hạn, đã thu hồi (quyết định 119). */
export interface SampleCopyState {
  copyOf: string
}

/** Mã phiếu cần chép sang phiếu mới, nếu trang lập phiếu được mở bằng nút Lập phiếu mới từ phiếu này. */
export function copyOfState(state: unknown): string | null {
  const copyOf = typeof state === 'object' && state !== null ? (state as Partial<SampleCopyState>).copyOf : undefined
  return typeof copyOf === 'string' && copyOf ? copyOf : null
}

/** Lý do phiếu không sửa được (trang sửa phiếu), theo trạng thái. */
export function editBlockedReason(registration: SampleRegistration): string {
  switch (registration.status) {
    case 'Cancelled':
      return 'Phiếu đã thu hồi, không sửa được.'
    case 'Received':
      return 'Bệnh viện đã nhận mẫu, phiếu không sửa được.'
    case 'Expired':
      return 'Phiếu đã quá hạn nhận mẫu, không sửa được. Lập phiếu mới nếu vẫn gửi mẫu.'
    default:
      return 'Phiếu này không sửa được bằng tài khoản đang đăng nhập.'
  }
}

/** Lý do tài khoản chưa lập được phiếu (chưa gắn đơn vị, đơn vị ngưng dùng), hoặc null nếu lập được hoặc không phải tài khoản đơn vị. */
export function registerBlockedReason(context: SampleContext | undefined): string | null {
  if (!context || context.canRegister || context.canReadAll) {
    return null
  }
  return context.unit
    ? `Đơn vị ${context.unit.name} đã ngưng gửi mẫu nên không lập, sửa được phiếu. Liên hệ bệnh viện nếu cần dùng lại.`
    : 'Tài khoản chưa được gắn với đơn vị gửi mẫu nên chưa lập được phiếu. Liên hệ bệnh viện để được gắn đơn vị.'
}
