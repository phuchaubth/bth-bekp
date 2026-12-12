import { describe, expect, it } from 'vitest'
import type { SampleContext, SampleRegistration } from '../../api/sampleRegistrations'
import {
  OTHER_CHOICE,
  birthDateError,
  formatDateText,
  idNumberError,
  normalizeIdNumber,
  parseDateText,
  phoneError,
  registerBlockedReason,
  toDateText,
  toFormValues,
  toSampleInput,
  valuesFromCard,
  vietnamToday,
  copyOfState,
  editBlockedReason,
  type SampleFormValues,
} from './sampleForm'

// Quyết định 118: phiếu đăng ký thông tin người bệnh của đơn vị gửi mẫu cận lâm sàng. Dữ liệu trong test là giả lập.
const registration: SampleRegistration = {
  id: 'p-1',
  number: 'CLS-2026-000001',
  sampleUnitId: 'dv-1',
  sampleUnitCode: 'DV01',
  sampleUnitName: 'Phòng khám Minh Họa (giả lập)',
  fullName: 'Nguyễn Văn An (giả lập)',
  gender: 'Male',
  dateOfBirth: '1985-03-12',
  ethnicity: 'Kinh',
  religion: 'Không',
  educationLevel: '12/12',
  citizenId: '079085000123',
  healthInsuranceNumber: 'DN4797912345678',
  occupation: 'Công nhân',
  permanentAddress: '12 Đường Số 1, Phường Giả Lập',
  currentAddress: null,
  phoneNumber: '0900000001',
  createdByName: 'Đơn vị gửi mẫu Demo',
  createdAtUtc: '2026-12-12T02:00:00Z',
  updatedAtUtc: '2026-12-12T02:00:00Z',
  isCancelled: false,
  cancelledAtUtc: null,
  cancelledByName: null,
  cancelReason: null,
  canEdit: true,
  canCancel: true,
  sampleUnitIsActive: true,
  status: 'Pending',
  receiveDeadlineUtc: '2026-12-13T02:00:00Z',
  receivedAtUtc: null,
  receivedByName: null,
  canReceive: false,
  canUndoReceive: false,
}

describe('Ngày sinh gõ bằng bàn phím số', () => {
  it.each([
    ['1', '1'],
    ['12', '12'],
    ['120', '12/0'],
    ['1203', '12/03'],
    ['12031', '12/03/1'],
    ['12031985', '12/03/1985'],
    // Gõ thừa số: năm chỉ nhận 4 chữ số.
    ['1203198599', '12/03/1985'],
    // Tự gõ dấu "/" thì giữ nguyên, không ép thành hai chữ số.
    ['1/', '1/'],
    ['1/3', '1/3'],
    ['1/3/', '1/3/'],
    ['1/3/1985', '1/3/1985'],
    // Dán ngày có dấu khác, có chữ: chỉ giữ chữ số và dấu "/".
    ['12-03-1985', '12/03/1985'],
    ['ngày 12/03/1985', '12/03/1985'],
    ['', ''],
  ])('%s → %s', (typed, expected) => {
    expect(formatDateText(typed)).toBe(expected)
  })

  it('đổi giữa ngày gõ và ngày gửi máy chủ; ngày không có thật thì không nhận', () => {
    expect(parseDateText('12/03/1985')).toBe('1985-03-12')
    expect(parseDateText(' 1/3/1985 ')).toBe('1985-03-01')
    expect(parseDateText('29/02/2024')).toBe('2024-02-29')
    expect(parseDateText('29/02/2023')).toBeNull()
    expect(parseDateText('31/04/1990')).toBeNull()
    expect(parseDateText('12/13/1985')).toBeNull()
    expect(parseDateText('12/03/85')).toBeNull()
    expect(parseDateText('12/03')).toBeNull()
    expect(parseDateText(undefined)).toBeNull()
    expect(toDateText('1985-03-12')).toBe('12/03/1985')
  })

  it('hôm nay tính theo giờ Việt Nam; ngày sinh không sau hôm nay, không trước năm 1900', () => {
    // 18:30 giờ quốc tế ngày 11/12 là 01:30 ngày 12/12 ở Việt Nam.
    expect(vietnamToday(new Date('2026-12-11T18:30:00Z'))).toBe('2026-12-12')
    expect(vietnamToday(new Date('2026-12-11T16:59:00Z'))).toBe('2026-12-11')

    const today = '2026-12-12'
    expect(birthDateError('', today)).toBe('Nhập ngày sinh.')
    expect(birthDateError(undefined, today)).toBe('Nhập ngày sinh.')
    expect(birthDateError('12/03', today)).toMatch(/ngày\/tháng\/năm/)
    expect(birthDateError('30/02/1990', today)).toMatch(/ngày\/tháng\/năm/)
    expect(birthDateError('13/12/2026', today)).toBe('Ngày sinh phải từ năm 1900 đến hôm nay.')
    expect(birthDateError('31/12/1899', today)).toBe('Ngày sinh phải từ năm 1900 đến hôm nay.')
    expect(birthDateError('12/12/2026', today)).toBeNull()
    expect(birthDateError('01/01/1900', today)).toBeNull()
  })
})

describe('Số căn cước, số hộ chiếu, số điện thoại', () => {
  it('để trống được; số căn cước 12 chữ số phải khớp năm sinh và giới tính', () => {
    expect(idNumberError(undefined, '12/03/1985', 'Male')).toBeNull()
    expect(idNumberError('   ', '12/03/1985', 'Male')).toBeNull()
    // 079: mã tỉnh; 0: nam sinh thế kỷ 20; 85: năm sinh 1985.
    expect(idNumberError('079085000123', '12/03/1985', 'Male')).toBeNull()
    expect(idNumberError('079 085 000 123', '12/03/1985', 'Male')).toBeNull()
    expect(idNumberError('079085000123', '12/03/1986', 'Male')).not.toBeNull()
    expect(idNumberError('079085000123', '12/03/1985', 'Female')).not.toBeNull()
    // Chưa nhập ngày sinh hoặc giới tính thì chưa đối chiếu được.
    expect(idNumberError('079085000123', '', undefined)).toBeNull()
    expect(idNumberError('07908500012', '12/03/1985', 'Male')).toMatch(/12 chữ số/)
    expect(idNumberError('000085000123', '12/03/1985', 'Male')).toMatch(/mã tỉnh/)
  })

  it('có chữ là số hộ chiếu: 6 đến 20 chữ không dấu và chữ số, có ít nhất một chữ số', () => {
    expect(idNumberError('c1234567', '12/03/1985', 'Male')).toBeNull()
    expect(idNumberError('AB12', '12/03/1985', 'Male')).toMatch(/hộ chiếu/)
    expect(idNumberError('ABCDEFGH', '12/03/1985', 'Male')).toMatch(/hộ chiếu/)
    expect(idNumberError('C12-34567', '12/03/1985', 'Male')).toMatch(/hộ chiếu/)
    expect(normalizeIdNumber(' c12 34567 ')).toBe('C1234567')
    expect(normalizeIdNumber(undefined)).toBe('')
  })

  it('số điện thoại bắt buộc, 8 đến 15 chữ số, cho phép dấu + và dấu ngăn cách', () => {
    expect(phoneError('')).toBe('Nhập số điện thoại liên lạc.')
    expect(phoneError(undefined)).toBe('Nhập số điện thoại liên lạc.')
    expect(phoneError('0900000001')).toBeNull()
    expect(phoneError('0900 000 001')).toBeNull()
    expect(phoneError('+84 (90) 000-0001')).toBeNull()
    expect(phoneError('0900')).toBe('Số điện thoại gồm 8 đến 15 chữ số.')
    expect(phoneError('09000000019999999')).toBe('Số điện thoại gồm 8 đến 15 chữ số.')
    expect(phoneError('09000abc01')).toBe('Số điện thoại gồm 8 đến 15 chữ số.')
  })
})

describe('Giá trị form và dữ liệu gửi máy chủ', () => {
  const values: SampleFormValues = {
    fullName: '  Trần Thị Bình (giả lập) ',
    gender: 'Female',
    dateOfBirth: '5/7/1990',
    ethnicityChoice: OTHER_CHOICE,
    ethnicityOther: ' Tày ',
    religionChoice: OTHER_CHOICE,
    religionOther: ' Cao Đài ',
    educationLevel: ' ',
    citizenId: ' c12 34567 ',
    healthInsuranceNumber: 'dn 4797912345678',
    occupation: ' Giáo viên ',
    permanentAddress: ' 34 Đường Số 2, Phường Giả Lập ',
    currentAddress: '',
    phoneNumber: ' 0900 000 002 ',
  }

  it('bỏ khoảng trắng thừa, mục để trống gửi null, dân tộc và tôn giáo Khác lấy phần ghi rõ', () => {
    expect(toSampleInput(values)).toEqual({
      fullName: 'Trần Thị Bình (giả lập)',
      gender: 'Female',
      dateOfBirth: '1990-07-05',
      ethnicity: 'Tày',
      religion: 'Cao Đài',
      educationLevel: null,
      citizenId: 'C1234567',
      healthInsuranceNumber: 'DN4797912345678',
      occupation: 'Giáo viên',
      permanentAddress: '34 Đường Số 2, Phường Giả Lập',
      currentAddress: null,
      phoneNumber: '0900 000 002',
    })
  })

  it('chọn Kinh hoặc tôn giáo có sẵn trên mẫu thì gửi đúng tên đó, bỏ qua ô ghi rõ còn sót', () => {
    const input = toSampleInput({ ...values, ethnicityChoice: 'Kinh', ethnicityOther: 'Tày', religionChoice: 'Phật giáo', religionOther: 'Cao Đài' })

    expect(input.ethnicity).toBe('Kinh')
    expect(input.religion).toBe('Phật giáo')
  })

  it('phiếu đã lập thành giá trị form: dân tộc, tôn giáo ngoài mẫu về ô Khác', () => {
    expect(toFormValues(registration)).toMatchObject({
      fullName: 'Nguyễn Văn An (giả lập)',
      gender: 'Male',
      dateOfBirth: '12/03/1985',
      ethnicityChoice: 'Kinh',
      ethnicityOther: undefined,
      religionChoice: 'Không',
      religionOther: undefined,
      currentAddress: undefined,
      phoneNumber: '0900000001',
    })
    expect(toFormValues({ ...registration, ethnicity: 'Tày', religion: 'Cao Đài' })).toMatchObject({
      ethnicityChoice: OTHER_CHOICE,
      ethnicityOther: 'Tày',
      religionChoice: OTHER_CHOICE,
      religionOther: 'Cao Đài',
    })
    // Sửa rồi lưu lại không làm đổi dữ liệu.
    expect(toSampleInput(toFormValues(registration))).toMatchObject({
      dateOfBirth: '1985-03-12',
      ethnicity: 'Kinh',
      religion: 'Không',
      educationLevel: '12/12',
      citizenId: '079085000123',
      currentAddress: null,
    })
  })

  it('quét căn cước: điền họ tên, giới tính, ngày sinh, số căn cước, địa chỉ thường trú', () => {
    expect(
      valuesFromCard({
        citizenId: '079085000123',
        oldIdNumber: null,
        fullName: 'Nguyễn Văn An (giả lập)',
        dateOfBirth: '1985-03-12',
        gender: 'Male',
        permanentAddress: '12 Đường Số 1, Phường Giả Lập',
        issueDate: '2021-05-10',
      }),
    ).toEqual({
      fullName: 'Nguyễn Văn An (giả lập)',
      gender: 'Male',
      dateOfBirth: '12/03/1985',
      citizenId: '079085000123',
      permanentAddress: '12 Đường Số 1, Phường Giả Lập',
    })
  })
})

describe('Lý do tài khoản chưa lập được phiếu', () => {
  const unit = { id: 'dv-1', code: 'DV01', name: 'Phòng khám Minh Họa (giả lập)', isActive: true }
  const context = (overrides: Partial<SampleContext>): SampleContext => ({
    canRegister: false,
    canReadAll: false,
    canManage: false,
    unit: null,
    canReceive: false,
    validHours: 24,
    ...overrides,
  })

  it('tài khoản đơn vị đang dùng, tài khoản bệnh viện, hoặc chưa tải xong: không báo gì', () => {
    expect(registerBlockedReason(undefined)).toBeNull()
    expect(registerBlockedReason(context({ canRegister: true, unit }))).toBeNull()
    expect(registerBlockedReason(context({ canReadAll: true }))).toBeNull()
  })

  it('đơn vị đã ngưng gửi mẫu hoặc tài khoản chưa gắn đơn vị: báo rõ, hướng dẫn liên hệ bệnh viện', () => {
    expect(registerBlockedReason(context({ unit: { ...unit, isActive: false } }))).toMatch(/Phòng khám Minh Họa \(giả lập\) đã ngưng gửi mẫu/)
    expect(registerBlockedReason(context({}))).toMatch(/chưa được gắn với đơn vị gửi mẫu/)
  })
})

// Quyết định 119: trang sửa của phiếu không sửa được báo lý do theo trạng thái; lập phiếu mới từ phiếu quá hạn, đã thu hồi.
describe('Phiếu không sửa được, lập phiếu mới từ phiếu cũ', () => {
  it('lý do không sửa được theo trạng thái của phiếu', () => {
    expect(editBlockedReason({ ...registration, status: 'Cancelled' })).toBe('Phiếu đã thu hồi, không sửa được.')
    expect(editBlockedReason({ ...registration, status: 'Received' })).toBe('Bệnh viện đã nhận mẫu, phiếu không sửa được.')
    expect(editBlockedReason({ ...registration, status: 'Expired' })).toMatch(/^Phiếu đã quá hạn nhận mẫu, không sửa được\. Lập phiếu mới/)
    expect(editBlockedReason({ ...registration, status: 'Pending' })).toBe('Phiếu này không sửa được bằng tài khoản đang đăng nhập.')
  })

  it('trạng thái điều hướng: chỉ nhận mã phiếu dạng chuỗi', () => {
    expect(copyOfState({ copyOf: 'p-1' })).toBe('p-1')
    for (const state of [null, undefined, 'p-1', {}, { copyOf: '' }, { copyOf: 1 }]) {
      expect(copyOfState(state)).toBeNull()
    }
  })
})
