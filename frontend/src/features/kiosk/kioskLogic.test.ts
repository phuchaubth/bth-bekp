import { describe, expect, it } from 'vitest'
import type { TemplateBlock, TemplateDefinition } from '../../api/consentTemplates'
import { ApiError, REQUEST_TIMEOUT_CODE } from '../../api/http'
import { KIOSK_REQUEST_TIMEOUT_MS, type KioskTemplate } from '../../api/kiosk'
import {
  birthDateError,
  dateDigitsFromText,
  dateDigitsToIso,
  formatDateDigits,
  formatTypedDate,
  typedDateCaret,
  typedDateEdit,
} from './kioskDates'
import { fieldInputMode, fieldKeyboard } from '../consents/fieldKeyboard'
import { keyboardFor, kioskQuestions, questionKey, usesNumberPad, validateAnswer } from './kioskQuestions'
import {
  abortWith,
  isSubmitResult,
  kioskErrorMessage,
  SAVE_UNKNOWN_MESSAGE,
  saveErrorMessage,
  saveOutcomeUnknown,
} from './kioskSession'
import { appendChar, applyTone, backspace, startsSentence, tidyText, typeTelex } from './vietnameseInput'

describe('typeTelex (gõ Telex trên bàn phím kiosk, quyết định 161)', () => {
  const type = (keys: string) => [...keys].reduce((text, key) => (key === ' ' ? appendChar(text, key) : typeTelex(text, key)), '')

  it.each([
    ['nguyeenx', 'nguyễn'],
    ['nguyeexn', 'nguyễn'],
    ['nguwowif', 'người'],
    ['nguoiwf', 'người'],
    ['nuwocs', 'nước'],
    ['uowngw', 'uongw'],
    ['dduongwf', 'đường'],
    ['nuowcs', 'nước'],
    ['toasn', 'toán'],
    ['hoafng', 'hoàng'],
    ['hoaf', 'hòa'],
    ['muaw', 'mưa'],
    ['quawnj', 'quặn'],
    ['quangw', 'quăng'],
    ['quys', 'quý'],
    ['gif', 'gì'],
    ['giuwowngf', 'giường'],
    ['nhw', 'như'],
    ['thuyr', 'thủy'],
    ['hoawcj', 'hoặc'],
    ['taams', 'tấm'],
    ['tasam', 'tấm'],
    ['ddaafu', 'đầu'],
    ['DDawks', 'Đắk'],
    ['Trans', 'Trán'],
    ['tasz', 'ta'],
    ['ass', 'as'],
    ['aaa', 'aa'],
    ['ddd', 'dd'],
    ['aww', 'aw'],
    ['suwts', 'sứt'],
    ['x', 'x'],
    ['w', 'w'],
    ['trs', 'trs'],
    ['Phamj Thij Dung', 'Phạm Thị Dung'],
  ])('%s → %s', (keys, expected) => {
    expect(type(keys)).toBe(expected)
  })

  it('chữ có số hoặc ký hiệu giữ nguyên (số nhà 5A/3, 12as)', () => {
    expect(type('12as')).toBe('12as')
    expect(typeTelex('5A/a', 's')).toBe('5A/as')
  })

  it('tự viết hoa đầu câu', () => {
    expect(['', 'Đau đầu. ', 'Đau. b', 'Đau '].map(startsSentence)).toEqual([true, true, false, false])
  })
})

describe('applyTone (gõ dấu trên bàn phím kiosk)', () => {
  it.each([
    ['Nguyên', 'nga', 'Nguyễn'],
    ['Nguyen', 'nga', 'Nguyẽn'],
    ['Hoang', 'huyen', 'Hoàng'],
    ['hoa', 'huyen', 'hòa'],
    ['thuy', 'hoi', 'thủy'],
    ['qua', 'hoi', 'quả'],
    ['gia', 'sac', 'giá'],
    ['gi', 'huyen', 'gì'],
    ['nguơi', 'huyen', 'nguời'],
    ['ngươi', 'huyen', 'người'],
    ['truong', 'sac', 'truóng'],
    ['trương', 'huyen', 'trường'],
    ['Mâu', 'nga', 'Mẫu'],
    ['mua', 'sac', 'múa'],
    ['toan', 'sac', 'toán'],
    ['khuyu', 'hoi', 'khuỷu'],
  ] as const)('%s + %s → %s', (text, tone, expected) => {
    expect(applyTone(text, tone)).toBe(expected)
  })

  it('chỉ đặt dấu cho chữ cuối, thay dấu cũ, chạm lại thì bỏ dấu', () => {
    expect(applyTone('Trần Thi', 'nang')).toBe('Trần Thị')
    expect(applyTone('Thị', 'sac')).toBe('Thí')
    expect(applyTone('Thị', 'nang')).toBe('Thi')
    expect(applyTone('Số 1', 'sac')).toBe('Số 1')
    expect(applyTone('', 'sac')).toBe('')
  })

  it('viết hoa chữ đầu mỗi từ, không thêm hai dấu cách liền nhau, xóa được chữ có dấu', () => {
    let text = ''
    for (const char of ['t', 'r', 'a', 'n', ' ', ' ', 'a', 'n']) {
      text = appendChar(text, char, true)
    }
    expect(text).toBe('Tran An')
    expect(backspace(applyTone('Trân', 'huyen'))).toBe('Trầ')
    expect(backspace('Mẫu')).toBe('Mẫ')
  })
})

describe('ngày sinh trên bàn phím số', () => {
  it('hiện dần theo ngày/tháng/năm và chỉ nhận ngày có thật', () => {
    expect(formatDateDigits('1203')).toBe('12/03/____')
    expect(dateDigitsToIso('12031985')).toBe('1985-03-12')
    expect(dateDigitsToIso('31021985')).toBeNull()
    expect(birthDateError('1203', new Date('2026-11-15T00:00:00Z'))).toMatch(/đủ ngày/)
    expect(birthDateError('01012030', new Date('2026-11-15T00:00:00Z'))).toBe('Ngày sinh chưa đúng.')
    expect(birthDateError('12031985', new Date('2026-11-15T00:00:00Z'))).toBeNull()
  })
})

describe('gõ bằng bàn phím của máy (quyết định 128)', () => {
  it('ngày hiện đúng phần đã gõ, không có gạch dưới, không có dấu "/" ở cuối', () => {
    expect(['', '1', '12', '120', '1203', '12031', '12031985'].map(formatTypedDate)).toEqual([
      '',
      '1',
      '12',
      '12/0',
      '12/03',
      '12/03/1',
      '12/03/1985',
    ])
  })

  it('phím xóa của máy xóa được từng chữ số (lỗi cũ: xóa trúng gạch dưới thì ô hiện lại như cũ)', () => {
    // Xóa ký tự cuối của ô đang hiện, như phím xóa của máy.
    const erase = (digits: string) => dateDigitsFromText(formatTypedDate(digits).slice(0, -1))
    expect(erase('12031985')).toBe('1203198')
    expect(erase('120')).toBe('12')
    expect(erase('1203')).toBe('120')
    expect(erase('1')).toBe('')
    // Cách cũ: khung "12/03/____" mất một gạch dưới thì vẫn ra đúng các chữ số cũ.
    expect(formatDateDigits('1203').slice(0, -1).replace(/\D/g, '')).toBe('1203')
  })

  it('ngày lấy chữ số đã gõ; ngày, tháng một chữ số có dấu ngăn thì thêm số 0', () => {
    expect(dateDigitsFromText('12/03/1985')).toBe('12031985')
    expect(dateDigitsFromText('12031985')).toBe('12031985')
    expect(dateDigitsFromText('1/3/1985')).toBe('01031985')
    expect(dateDigitsFromText('1.3.1985')).toBe('01031985')
    expect(dateDigitsFromText('1-3-1985')).toBe('01031985')
    expect(dateDigitsFromText('1/')).toBe('01')
    expect(dateDigitsFromText('12/3/')).toBe('1203')
    // Năm không thêm số 0; gõ dấu ngăn thừa ở cuối thì bỏ.
    expect(dateDigitsFromText('12/03/1/')).toBe('12031')
    expect(dateDigitsFromText('12/')).toBe('12')
    expect(dateDigitsFromText('ngày 12')).toBe('12')
    expect(dateDigitsFromText('120319851')).toBe('12031985')
  })

  it('sửa giữa ô ngày: chỉ giữ chữ số, không thêm số 0 (không thành một ngày khác hẳn); con trỏ ở đúng chỗ đang sửa', () => {
    // Xóa số 2 của "12/03/1985" (con trỏ sau số 2): còn 7 chữ số, chưa đủ ngày; không thành 01/03/1985.
    expect(typedDateEdit('1/03/1985', 1, '12031985')).toEqual({ digits: '1031985', caret: 1 })
    // Ô hiện "10/31/985", gõ 5 ngay chỗ đó: 15/03/1985.
    expect(typedDateEdit('150/31/985', 2, '1031985')).toEqual({ digits: '15031985', caret: 2 })
    // Chọn cả tháng "03" rồi gõ 1, 1.
    expect(typedDateEdit('12/1/1985', 4, '12031985')).toEqual({ digits: '1211985', caret: 3 })
    expect(typedDateEdit('12/111/985', 5, '1211985')).toEqual({ digits: '12111985', caret: 4 })
    // Chọn cả ngày "12" rồi gõ 2, 5.
    expect(typedDateEdit('2/03/1985', 1, '12031985')).toEqual({ digits: '2031985', caret: 1 })
    expect(typedDateEdit('250/31/985', 2, '2031985')).toEqual({ digits: '25031985', caret: 2 })
  })

  it('phím xóa ngay sau dấu "/" tự thêm: xóa chữ số trước dấu đó; phím Delete của bàn phím rời: chữ số sau', () => {
    expect(typedDateEdit('1203/1985', 2, '12031985')).toEqual({ digits: '1031985', caret: 1 })
    expect(typedDateEdit('12/031985', 5, '12031985')).toEqual({ digits: '1201985', caret: 3 })
    expect(typedDateEdit('1203/1985', 2, '12031985', true)).toEqual({ digits: '1231985', caret: 2 })
  })

  it('gõ thêm vào ngày đã đủ: chữ số mới thay chữ số ngay sau; gõ dấu ngăn giữa ô thì bỏ; gõ, xóa ở cuối ô như cũ', () => {
    expect(typedDateEdit('12/703/1985', 4, '12031985')).toEqual({ digits: '12731985', caret: 3 })
    expect(typedDateEdit('1/2/03/1985', 2, '12031985')).toEqual({ digits: '12031985', caret: 1 })
    expect(typedDateEdit('1/3/1985', 8, '')).toEqual({ digits: '01031985', caret: 8 })
    expect(typedDateEdit('12/03/19855', 11, '12031985')).toEqual({ digits: '12031985', caret: 8 })
    expect(typedDateEdit('12/03/198', 9, '12031985')).toEqual({ digits: '1203198', caret: 7 })
    expect(typedDateEdit('', 0, '1')).toEqual({ digits: '', caret: 0 })
  })

  it('vị trí con trỏ sau số chữ số đầu, tính cả dấu "/" đứng trước chữ số thứ 3 và thứ 5', () => {
    expect([0, 1, 2, 3, 4, 5, 6, 8].map(typedDateCaret)).toEqual([0, 1, 2, 4, 5, 7, 8, 10])
  })

  it('chữ chuẩn hóa khi xong ô: dựng sẵn dấu, bỏ dấu cách thừa, viết hoa chữ đầu mỗi từ (không đổi chữ đã viết hoa)', () => {
    expect(tidyText('  nguyễn   văn  a ', true)).toBe('Nguyễn Văn A')
    expect(tidyText('đinh thị ư', true)).toBe('Đinh Thị Ư')
    expect(tidyText('123 lê lợi, p. bến nghé', true)).toBe('123 Lê Lợi, P. Bến Nghé')
    expect(tidyText('NGUYỄN văn', true)).toBe('NGUYỄN Văn')
    // Bàn phím ghép dấu rời (e + dấu mũ + dấu ngã) thành chữ dựng sẵn như bàn phím kiosk.
    const decomposed = 'nguye\u0302\u0303n'
    expect(decomposed).not.toBe('nguyễn')
    expect(tidyText(decomposed, true)).toBe('Nguyễn')
    expect(tidyText('  kinh  ')).toBe('kinh')
    expect(tidyText('tôi   đồng ý')).toBe('tôi đồng ý')
  })
})

const block = (overrides: Partial<TemplateBlock>): TemplateBlock => ({ type: 'text', key: 'k', ...overrides }) as TemplateBlock

const template = (id: string, definition: Partial<TemplateDefinition>): KioskTemplate => ({
  id,
  code: id,
  name: `Mẫu ${id}`,
  definition: { title: id, sections: [], ...definition } as TemplateDefinition,
})

describe('danh sách câu hỏi trên kiosk', () => {
  const ttnb = template('ttnb', {
    signatures: { decision: 'none' },
    sections: [
      {
        blocks: [
          block({ key: 'ethnicity', label: 'Dân tộc', required: true, prefill: 'patient.ethnicity' }),
          block({ type: 'choice', key: 'religion', label: 'Tôn giáo', required: true, options: [{ value: 'other', label: 'Khác' }, { value: 'none', label: 'Không' }] }),
          block({ key: 'religionOther', label: 'Tôn giáo khác', required: true, visibleWhen: { field: 'religion', in: ['other'] } }),
          block({ type: 'paragraph', text: 'Đoạn văn' }),
        ],
      },
    ],
  })
  const tuvan = template('tuvan', { sections: [{ blocks: [block({ type: 'paragraph', text: 'Nội dung' })] }] })

  it('bỏ câu đã tự điền từ hồ sơ, hiện câu phụ theo câu trả lời, câu Đồng ý/Không đồng ý ở cuối mẫu', () => {
    const prefilled = new Set(['patient.ethnicity'])
    const first = kioskQuestions([ttnb, tuvan], prefilled, {})
    expect(first.map(questionKey)).toEqual(['ttnb:religion', 'tuvan:decision'])

    const withOther = kioskQuestions([ttnb, tuvan], prefilled, { ttnb: { religion: 'other' } })
    expect(withOther.map(questionKey)).toEqual(['ttnb:religion', 'ttnb:religionOther', 'tuvan:decision'])

    expect(kioskQuestions([ttnb], new Set(), {}).map(questionKey)).toEqual(['ttnb:ethnicity', 'ttnb:religion'])
  })

  it('kiểm tra câu trả lời như máy chủ và chọn bàn phím số cho trường chỉ nhận số', () => {
    const phone = block({ key: 'familyPhone', required: true, pattern: '^\\+?[0-9][0-9 .-]{7,18}$', patternMessage: 'Số điện thoại chưa đúng.' })
    expect(validateAnswer(phone, '')).toBe('Vui lòng trả lời câu này.')
    expect(validateAnswer(phone, 'abc')).toBe('Số điện thoại chưa đúng.')
    expect(validateAnswer(phone, '0912345678')).toBeNull()
    expect(usesNumberPad(phone)).toBe(true)
    expect(usesNumberPad(block({ key: 'bhyt', pattern: '^[A-Z]{2}([0-9]{15}|[0-9]{13})$' }))).toBe(false)
    expect(keyboardFor(block({ key: 'bhyt', pattern: '^[A-Z]{2}([0-9]{15}|[0-9]{13})$' }))).toBe('code')
    expect(keyboardFor(block({ key: 'familyPhone', pattern: '^\\+?[0-9][0-9 .-]{7,18}$' }))).toBe('number')
    expect(keyboardFor(block({ key: 'name' }))).toBe('text')
    expect(usesNumberPad(block({ key: 'name' }))).toBe(false)
    expect(validateAnswer(block({ type: 'choice', key: 'c', required: true }), undefined)).toBe('Vui lòng chọn một câu trả lời.')
    expect(validateAnswer(block({ type: 'confirm', key: 'ok', required: true }), false)).toBe('Vui lòng chạm để xác nhận.')
  })

  // Bệnh viện báo: mạch, nhiệt độ, huyết áp… (phiếu QT-KNGT/BM10) hiện bàn phím chữ in hoa, ô huyết áp không có phím "/".
  // Định dạng dưới đây là của các ô trong mẫu BM10.
  it.each([
    ['mạch', '^[0-9]{2,3}$', []],
    ['nhiệt độ', '^[0-9]{2}([.,][0-9])?$', [',']],
    ['huyết áp', '^[0-9]{2,3}/[0-9]{2,3}$', ['/']],
    ['nhịp thở', '^[0-9]{1,3}$', []],
    ['SpO2', '^[0-9]{2,3}$', []],
    ['chiều cao', '^[0-9]{2,3}([.,][0-9])?$', [',']],
    ['cân nặng', '^[0-9]{1,3}([.,][0-9])?$', [',']],
    ['% sụt cân', '^[0-9]{1,2}([.,][0-9]{1,2})?$', [',']],
    ['điểm đau', '^([0-9]|10)$', []],
    ['điện thoại người nhà', '^\\+?[0-9][0-9 .-]{7,18}$', []],
    ['điện thoại bắt đầu bằng 0', '^0[0-9]{9}$', []],
    ['chỉ dấu chấm thập phân', '^[0-9]{1,3}(\\.[0-9])?$', ['.']],
  ] as const)('ô %s chỉ nhận số: bàn phím số, phím ký hiệu %j', (_, pattern, symbols) => {
    expect(fieldKeyboard(block({ key: 'x', pattern }))).toEqual({ kind: 'number', symbols })
    expect(keyboardFor(block({ key: 'x', pattern }))).toBe('number')
  })

  it('ô mã có chữ cái dùng bàn phím mã; ô chữ, định dạng lỗi dùng bàn phím tiếng Việt; bàn phím máy tính bảng ở ô số', () => {
    expect(fieldKeyboard(block({ key: 'bhyt', pattern: '^[A-Z]{2}([0-9]{15}|[0-9]{13})$' })).kind).toBe('code')
    expect(fieldKeyboard(block({ key: 'ma', pattern: '^[A-Z0-9]{5,10}$' })).kind).toBe('code')
    expect(fieldKeyboard(block({ key: 'ten', pattern: '^[\\p{L} ]{2,50}$' })).kind).toBe('text')
    expect(fieldKeyboard(block({ key: 'loi', pattern: '([' })).kind).toBe('text')
    expect(fieldKeyboard(block({ type: 'date', key: 'ngay', pattern: '^[0-9]{2}$' })).kind).toBe('text')

    expect(fieldInputMode(block({ key: 'mach', pattern: '^[0-9]{2,3}$' }))).toBe('numeric')
    expect(fieldInputMode(block({ key: 'can', pattern: '^[0-9]{1,3}([.,][0-9])?$' }))).toBe('decimal')
    // Bàn phím số của nhiều máy tính bảng không có "/": ô huyết áp để bàn phím thường.
    expect(fieldInputMode(block({ key: 'ha', pattern: '^[0-9]{2,3}/[0-9]{2,3}$' }))).toBeUndefined()
    expect(fieldInputMode(block({ key: 'ten' }))).toBeUndefined()
  })
})

// Quyết định 129: lưu phiếu không có trả lời rõ ràng thì máy chủ có thể đã lưu; không mời ký lại ngay (dễ thành phiếu trùng).
describe('saveErrorMessage (thông báo khi lưu phiếu không thành công)', () => {
  it('kiosk chờ máy chủ tối đa 40 giây (ít hơn 50 giây: lúc kiosk bắt đầu đếm ngược về trang đầu)', () => {
    expect(KIOSK_REQUEST_TIMEOUT_MS).toBe(40_000)
  })

  it.each([
    ['hết thời gian chờ', new ApiError('Máy chủ chưa trả lời trong thời gian chờ.', 0, { code: REQUEST_TIMEOUT_CODE })],
    ['mất kết nối giữa chừng', new ApiError('Không kết nối được tới máy chủ. Vui lòng kiểm tra mạng.', 0)],
    ['lỗi hệ thống của máy chủ', new ApiError('Đã xảy ra lỗi hệ thống', 500)],
    ['ARR báo 502', new ApiError('Máy chủ trả về lỗi (502).', 502)],
    ['proxy báo 504', new ApiError('Máy chủ trả về lỗi (504).', 504)],
    ['trả lời không đọc được', new SyntaxError('Unexpected token <')],
  ])('%s: chưa rõ đã lưu hay chưa, mời hỏi nhân viên trước khi ký lại', (_, error) => {
    expect(saveOutcomeUnknown(error)).toBe(true)
    expect(saveErrorMessage(error)).toBe(SAVE_UNKNOWN_MESSAGE)
  })

  it('máy chủ từ chối (4xx) hoặc chưa nhận xử lý (503): báo như các bước khác', () => {
    const rejected = new ApiError('Ảnh chữ ký không hợp lệ.', 400)
    const unavailable = new ApiError('Hệ thống đang bảo trì.', 503)
    expect(saveOutcomeUnknown(rejected)).toBe(false)
    expect(saveOutcomeUnknown(unavailable)).toBe(false)
    expect(saveErrorMessage(rejected)).toBe('Ảnh chữ ký không hợp lệ.')
    expect(saveErrorMessage(unavailable)).toBe(kioskErrorMessage(unavailable))
  })
})

describe('isSubmitResult (trả lời lưu phiếu đúng dạng)', () => {
  it('có danh sách phiếu: đúng dạng, kể cả danh sách rỗng', () => {
    expect(isSubmitResult({ patientName: 'Giả Lập', forms: [{ id: 'f-1', formNo: 'PDT-2026-000001' }] })).toBe(true)
    expect(isSubmitResult({ forms: [] })).toBe(true)
  })

  it.each([
    ['không có nội dung', undefined],
    ['null', null],
    ['JSON rỗng', {}],
    ['danh sách phiếu không phải mảng', { forms: 'PDT-2026-000001' }],
    ['chuỗi (trang HTML)', '<html>Wi-Fi</html>'],
  ])('%s: không đúng dạng', (_, value) => {
    expect(isSubmitResult(value)).toBe(false)
  })
})

// Quyết định 129: yêu cầu của màn hình kiosk dừng theo tín hiệu của lượt người bệnh (kiosk về trang đầu thì hủy ngay).
describe('abortWith (hủy yêu cầu theo tín hiệu của lượt)', () => {
  it('lượt bị hủy: hủy luôn yêu cầu; đã hủy từ trước thì hủy ngay', () => {
    const visit = new AbortController()
    const request = new AbortController()
    abortWith(request, visit.signal)
    expect(request.signal.aborted).toBe(false)
    visit.abort()
    expect(request.signal.aborted).toBe(true)

    const late = new AbortController()
    abortWith(late, visit.signal)
    expect(late.signal.aborted).toBe(true)
  })

  it('thôi theo dõi (yêu cầu đã xong) hoặc không có lượt: hủy lượt sau đó không ảnh hưởng', () => {
    const visit = new AbortController()
    const request = new AbortController()
    const unlink = abortWith(request, visit.signal)
    unlink()
    visit.abort()
    expect(request.signal.aborted).toBe(false)

    const alone = new AbortController()
    abortWith(alone, undefined)()
    expect(alone.signal.aborted).toBe(false)
  })
})
