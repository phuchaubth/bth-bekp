import { describe, expect, it } from 'vitest'
import type { ConsentFormCopyInfo, FormData, FormValue } from '../../api/consentForms'
import type { TemplateBlock, TemplateDefinition } from '../../api/consentTemplates'
import { buildCopyGroups, copySteps, maskedText, splitAddress, stepIds } from './copyFields'

// Dữ liệu giả lập, không phải người thật. Mẫu rút gọn của phiếu đăng ký khám (QT-KNGT-BM03), thứ tự trường như trên giấy.
const option = (value: string, label: string) => ({ value, label })
const whenOther = (field: string) => ({ field, in: ['other'] })
const text = (key: string, label: string, more: Partial<TemplateBlock> = {}): TemplateBlock => ({ type: 'text', key, label, ...more })

const registration: TemplateDefinition = {
  title: 'PHIẾU ĐĂNG KÝ KHÁM BỆNH',
  patientLines: [[{ field: 'nationality', other: 'nationalityOther' }]],
  sections: [
    {
      blocks: [
        text('ethnicity', 'Dân tộc (Ethnicity)', { prefill: 'patient.ethnicity' }),
        { type: 'choice', key: 'nationality', label: 'Quốc tịch', options: [option('vietnam', 'Việt Nam (Vietnam)'), option('other', 'Khác, ghi rõ')] },
        text('nationalityOther', 'Quốc tịch khác, ghi rõ', { visibleWhen: whenOther('nationality') }),
        { type: 'choice', key: 'religion', label: 'Tôn giáo', options: [option('none', 'Không (None)'), option('other', 'Khác')] },
        text('religionOther', 'Tôn giáo khác, ghi rõ', { visibleWhen: whenOther('religion') }),
        text('educationLevel', 'Trình độ văn hóa'),
        text('healthInsuranceNumber', 'Mã thẻ Bảo hiểm y tế', { prefill: 'patient.healthInsuranceOrCitizenId' }),
        text('occupation', 'Nghề nghiệp', { prefill: 'patient.occupation' }),
        text('permanentAddress', 'Địa chỉ thường trú', { prefill: 'patient.permanentAddress' }),
        text('currentAddress', 'Chỗ ở hiện nay', { printWhenEmpty: 'permanentAddress' }),
        text('contactPhone', 'Số điện thoại liên lạc', { prefill: 'patient.phoneNumber' }),
        text('familyName', 'Họ và tên người nhà'),
        text('familyRelationship', 'Quan hệ với người bệnh'),
        text('familyPhone', 'Số điện thoại người nhà'),
        {
          type: 'choice',
          key: 'familyIsEmergencyContact',
          label: 'Đây có phải là thông tin của người liên hệ khẩn cấp không?',
          options: [option('yes', 'Có'), option('no', 'Không, điền thêm thông tin dưới đây')],
        },
        text('emergencyName', 'Họ và tên người liên hệ khẩn cấp', { visibleWhen: { field: 'familyIsEmergencyContact', in: ['no'] } }),
        text('emergencyRelationship', 'Quan hệ', { visibleWhen: { field: 'familyIsEmergencyContact', in: ['no'] } }),
        text('emergencyPhone', 'Số điện thoại', { visibleWhen: { field: 'familyIsEmergencyContact', in: ['no'] } }),
      ],
    },
    {
      title: 'PHẦN II. TƯ VẤN',
      blocks: [
        { type: 'paragraph', text: 'Nội dung tư vấn.' },
        {
          type: 'choice',
          key: 'examType',
          label: 'Tôi đã được tư vấn, tôi lựa chọn khám chữa bệnh theo chế độ',
          options: [option('insurance', 'Khám Bảo hiểm y tế'), option('onDemand', 'Khám theo yêu cầu')],
        },
        { type: 'confirm', key: 'agreed', label: 'Tôi đồng ý' },
      ],
    },
  ],
}

/** Câu trả lời máy chủ gửi: câu bỏ trống có thể là null. */
type Answers = Record<string, FormValue | null>

const full: Answers = {
  ethnicity: 'Kinh',
  nationality: 'vietnam',
  religion: 'none',
  educationLevel: '12/12',
  healthInsuranceNumber: 'GD4790000000125',
  occupation: 'Nông dân',
  permanentAddress: 'Số 5, Đường Thử Nghiệm, Phường Giả Lập, Tỉnh Mẫu',
  contactPhone: '0900 000 555',
  familyName: 'Trần Thị Mẫu',
  familyRelationship: 'Vợ',
  familyPhone: '0900.000.556',
  familyIsEmergencyContact: 'yes',
  examType: 'insurance',
  agreed: true,
}

const info = (data: Answers = full, overrides: Partial<ConsentFormCopyInfo> = {}): ConsentFormCopyInfo => ({
  id: 'f-1',
  formNo: 'PDT-2026-000001',
  status: 'Completed',
  templateName: 'Phiếu đăng ký khám bệnh',
  definition: registration,
  data: data as FormData,
  scores: {},
  patient: {
    id: 'p-1',
    patientCode: 'BN000125',
    fullName: 'Nguyễn Văn  Thử',
    dateOfBirth: '1985-03-12',
    gender: 'Male',
    citizenId: '001085000123',
    phoneNumber: '0911000000',
    address: 'Chỗ ở hiện nay trong hồ sơ',
  },
  representative: null,
  citizenIdIssueDate: '2022-06-15',
  ...overrides,
})

const fieldsOf = (source: ConsentFormCopyInfo) => buildCopyGroups(source).flatMap((group) => group.fields)
const valueOf = (source: ConsentFormCopyInfo, id: string) => fieldsOf(source).find((field) => field.id === id)?.value
const emptyOf = (source: ConsentFormCopyInfo) => buildCopyGroups(source).flatMap((group) => group.empty)

describe('Thứ tự chép (quyết định 197)', () => {
  it('đi theo màn hình tiếp nhận của HIS, không theo thứ tự trên giấy; địa chỉ đi từng phần', () => {
    expect(copySteps(buildCopyGroups(info())).map((step) => `${step.label}: ${step.value}`)).toEqual([
      'Mã người bệnh: BN000125',
      'Họ và tên: NGUYỄN VĂN THỬ',
      'Giới tính: Nam',
      'Ngày sinh: 12/03/1985',
      'Dân tộc: Kinh',
      'Quốc tịch: Việt Nam',
      'Số nhà, đường: Số 5, Đường Thử Nghiệm',
      'Phường/xã, tỉnh: Phường Giả Lập, Mẫu',
      'Điện thoại: 0900000555',
      'Nghề nghiệp: Nông dân',
      'Số CCCD: 001085000123',
      'Ngày cấp CCCD: 15/06/2022',
      'Họ tên người nhà: Trần Thị Mẫu',
      'Quan hệ người nhà: Vợ',
      'Điện thoại người nhà: 0900000556',
      'Mã thẻ BHYT: GD4790000000125',
      'Tôn giáo: Không',
      'Trình độ văn hóa: 12/12',
      'Chỗ ở hiện nay: Số 5, Đường Thử Nghiệm, Phường Giả Lập, Tỉnh Mẫu',
      'Hình thức khám: Khám Bảo hiểm y tế',
    ])
  })

  it('danh sách ô không đổi theo câu trả lời: hàng Excel của các phiếu cùng mẫu luôn thẳng cột', () => {
    const ids = fieldsOf(info()).map((field) => field.id)
    const answers = ['', 'other', 'vietnam', 'none', 'yes', 'no', 'insurance', 'Một\tdòng\nhai', null]
    for (let round = 0; round < 40; round++) {
      const data: Answers = {}
      Object.keys(full).forEach((key, index) => (data[key] = answers[(round * 7 + index * (round + 3)) % answers.length]))
      const fields = fieldsOf(info(data))
      expect(fields.map((field) => field.id)).toEqual(ids)
      expect(fields.filter((field) => /[\t\n]/.test(field.value))).toEqual([])
    }
  })

  it('dòng thông tin người bệnh chỉ có nhãn, dẫn các dòng sau (quyết định 202): không thành ô chép, không đổi các ô khác', () => {
    const patientLines = [[{ label: 'Các giấy tờ nộp khi nhập viện' }], ...registration.patientLines!, [{ label: 'Giấy tờ khác' }]]
    const labelled = (data: Answers) => buildCopyGroups(info(data, { definition: { ...registration, patientLines } }))
    for (const data of [full, { ...full, nationality: 'other', nationalityOther: 'Nhật Bản' }, {}]) {
      expect(labelled(data)).toEqual(buildCopyGroups(info(data)))
    }
  })

  it('người đại diện ký thay ở cuối cùng, không làm lệch các ô trước', () => {
    const before = fieldsOf(info()).map((field) => field.id)
    const signed = fieldsOf(
      info(full, {
        representative: { id: 'r-1', fullName: 'Trần Thị Mẫu', relationship: 'Spouse', citizenId: '001186000456', phoneNumber: null },
      }),
    )
    expect(signed.slice(0, before.length).map((field) => field.id)).toEqual(before)
    expect(signed.slice(before.length).map((field) => field.value)).toEqual(['TRẦN THỊ MẪU', 'Vợ/Chồng', '001186000456', ''])
  })
})

describe('Nội dung từng ô', () => {
  it('chọn "Khác" thì chép chữ ghi rõ, không chép chữ "Khác"; chưa ghi thì để trống', () => {
    expect(valueOf(info({ ...full, nationality: 'other', nationalityOther: 'Nhật Bản' }), 'nationality')).toBe('Nhật Bản')
    expect(valueOf(info({ ...full, religion: 'other', religionOther: 'Cao Đài' }), 'form.religion')).toBe('Cao Đài')
    const blank = info({ ...full, nationality: 'other', nationalityOther: null })
    expect(valueOf(blank, 'nationality')).toBe('')
    expect(emptyOf(blank)).toEqual(['Quốc tịch'])
    expect(fieldsOf(blank).map((field) => field.id)).not.toContain('nationalityOther')
  })

  it('câu Có/Không không có ô chép; người liên hệ khẩn cấp chỉ có khi khai riêng', () => {
    expect(fieldsOf(info()).map((field) => field.id)).not.toContain('familyIsEmergencyContact')
    expect(valueOf(info(), 'emergencyName')).toBe('')
    // Người nhà cũng là người liên hệ khẩn cấp: phiếu không hỏi, không ghi là chưa có.
    expect(emptyOf(info())).toEqual([])
    const other = info({ ...full, familyIsEmergencyContact: 'no', emergencyName: 'Lê Văn Giả', emergencyPhone: null })
    expect(valueOf(other, 'emergencyName')).toBe('Lê Văn Giả')
    expect(emptyOf(other)).toEqual(['Quan hệ của người liên hệ khẩn cấp', 'Điện thoại liên hệ khẩn cấp'])
  })

  it('lựa chọn mẫu đã bỏ thì để trống, không chép mã của phần mềm', () => {
    const old = info({ ...full, examType: 'oldValue' })
    expect(valueOf(old, 'form.examType')).toBe('')
    expect(emptyOf(old)).toEqual(['Hình thức khám'])
  })

  it('mẫu bệnh viện tự soạn: chép đủ các lựa chọn, không lẫn hai lựa chọn chỉ khác nhau ở phần trong ngoặc', () => {
    const custom = {
      ...registration,
      patientLines: undefined,
      sections: [
        {
          blocks: [
            { type: 'choice', key: 'blood', label: 'Nhóm máu', options: [option('op', 'O (Rh+)'), option('on', 'O (Rh-)'), option('x', 'Chưa rõ (Unknown)')] },
            { type: 'choice', key: 'allergies', label: 'Dị ứng', options: [option('drug', 'Thuốc'), option('food', 'Thức ăn'), option('other', 'Khác')] },
            text('allergiesOther', 'Dị ứng khác', { visibleWhen: whenOther('allergies') }),
            { type: 'choice', key: 'room', label: 'Buồng', options: [option('single', 'Buồng một giường'), option('shared', 'Buồng chung')] },
            text('roomOther', 'Yêu cầu khác về buồng'),
            { type: 'choice', key: 'lung', label: 'Tiền sử lao', options: [option('now', 'Có, đang điều trị'), option('past', 'Có, đã khỏi'), option('no', 'Không')] },
            { type: 'choice', key: 'surgery', label: 'Đã phẫu thuật', options: [option('yes', 'Có'), option('no', 'Không')] },
            text('surgeryOther', 'Phẫu thuật gì', { visibleWhen: { field: 'surgery', in: ['yes'] } }),
            { type: 'choice', key: 'delivery', label: 'Nhận kết quả', options: [option('counter', 'Tại quầy'), option('post', 'Qua bưu điện')] },
            text('postAddress', 'Địa chỉ nhận', { visibleWhen: { field: 'delivery', in: ['post'] }, printWhenEmpty: 'roomOther' }),
            text('occupation', 'Nghề nghiệp của cha'),
            text('nationality', 'Quốc tịch của cha'),
          ],
        },
      ],
    } as TemplateDefinition
    const answers: Answers = {
      blood: 'on',
      allergies: ['drug', 'other'],
      allergiesOther: 'Phấn hoa',
      room: 'single',
      roomOther: 'Gần cửa sổ',
      lung: 'now',
      surgery: 'yes',
      surgeryOther: 'Ruột thừa',
      delivery: 'counter',
      occupation: 'Lái xe',
      nationality: 'Nhật Bản',
    }
    const other = (data: Answers) => buildCopyGroups(info(data, { definition: custom })).find((group) => group.id === 'other')!
    expect(other(answers).fields.map((field) => `${field.label}: ${field.value}`)).toEqual([
      'Nhóm máu: O (Rh-)',
      'Dị ứng: Thuốc; Phấn hoa',
      'Buồng: Buồng một giường',
      'Yêu cầu khác về buồng: Gần cửa sổ',
      'Tiền sử lao: Có, đang điều trị',
      'Phẫu thuật gì: Ruột thừa',
      'Nhận kết quả: Tại quầy',
      'Địa chỉ nhận: ',
      'Nghề nghiệp của cha: Lái xe',
      'Quốc tịch của cha: Nhật Bản',
    ])
    expect(other(answers).empty).toEqual([])
    expect(other({ ...answers, blood: 'x' }).fields[0].value).toBe('Chưa rõ')
  })

  it('nhân thân người bệnh chỉ lấy từ hồ sơ: trường trùng tên trong mẫu là của người khác', () => {
    const receiver = {
      ...registration,
      patientLines: undefined,
      sections: [{ blocks: [text('fullName', 'Người nhận kết quả'), text('citizenId', 'Số CCCD người nhận'), text('phoneNumber', 'Điện thoại người nhận')] }],
    } as TemplateDefinition
    const source = info({ fullName: 'Trần Thị Giả', citizenId: '001186000999', phoneNumber: '0900000999' }, { definition: receiver })
    const patient = buildCopyGroups(source).find((group) => group.id === 'patient')!
    expect(patient.fields.map((field) => field.value)).toEqual(
      expect.arrayContaining(['NGUYỄN VĂN THỬ', '001085000123', '0911000000']),
    )
    expect(patient.fields.map((field) => field.value)).not.toContain('001186000999')
    expect(buildCopyGroups(source).find((group) => group.id === 'other')!.fields.map((field) => field.value)).toEqual([
      'Trần Thị Giả',
      '001186000999',
      '0900000999',
    ])
    // Hai ô "số CCCD" không chung tên: chép ô này không đánh dấu ô kia; số của người nhận cũng che trên khung.
    const ids = copySteps(buildCopyGroups(source)).map((step) => step.id)
    expect(new Set(ids).size).toBe(ids.length)
    expect(copySteps(buildCopyGroups(source)).map(maskedText)).not.toContain('001186000999')
  })

  it('mẫu không hỏi địa chỉ thường trú thì ghi "Địa chỉ": hồ sơ gửi chỗ ở hiện nay nếu có khai', () => {
    const short = { ...registration, sections: [{ blocks: [text('note', 'Ghi chú')] }] } as TemplateDefinition
    const labels = fieldsOf(info({}, { definition: short })).map((field) => field.label)
    expect(labels).toContain('Địa chỉ')
    expect(labels).not.toContain('Địa chỉ thường trú')
    expect(fieldsOf(info()).map((field) => field.label)).not.toContain('Địa chỉ')
  })

  it('số điện thoại bỏ dấu cách, dấu chấm; ghi hai số hoặc ghi thêm chữ thì để nguyên', () => {
    const phoneOf = (contactPhone: string) => valueOf(info({ ...full, contactPhone }), 'phoneNumber')
    for (const whole of ['0900.000-555', '+84 900 000 555', '0290 0000 555', '3000 0555', '+81 90-0000-0555']) {
      expect(phoneOf(whole)).toBe(whole.replace(/[\s.-]/gu, ''))
    }
    // Gộp số thì thành số của người khác.
    for (const more of ['0900000556 - 0900000557', '0900000556 - 57', '0900000556-7', '+84 900 000 556-7', '30000556 - 101', '0900 000 556 (con trai)']) {
      expect(phoneOf(more)).toBe(more)
    }
  })

  it('hồ sơ không gửi ngày cấp CCCD (đã đổi thẻ, không có quyền xem hồ sơ) thì ô đó trống và không báo thiếu', () => {
    const source = info(full, { citizenIdIssueDate: null })
    expect(valueOf(source, 'citizenIdIssueDate')).toBe('')
    expect(emptyOf(source)).toEqual([])
  })

  it('điểm của máy chủ thành hai ô: tổng điểm và mức', () => {
    const scored = {
      ...registration,
      sections: [{ blocks: [{ type: 'score', key: 'total', label: 'Tổng điểm', sumOf: [], levels: [] }] }],
    } as unknown as TemplateDefinition
    const fields = fieldsOf(info({}, { definition: scored, scores: { total: { total: 25, levelCode: 'medium', levelLabel: 'Nguy cơ trung bình' } } }))
    expect(fields.slice(-2).map((field) => [field.label, field.value])).toEqual([
      ['Tổng điểm', '25'],
      ['Tổng điểm – Mức', 'Nguy cơ trung bình'],
    ])
  })
})

describe('Che số trên khung', () => {
  it('số CCCD, thẻ BHYT, điện thoại che bớt khi hiện, chép vẫn đủ; số thẻ BHYT là số CCCD cũng che', () => {
    const steps = copySteps(buildCopyGroups(info({ ...full, healthInsuranceNumber: '001085000123' })))
    const shown = (id: string) => maskedText(steps.find((step) => step.id === id)!)
    expect(shown('citizenId')).toBe('0010******23')
    expect(shown('healthInsuranceNumber')).toBe('00*******123')
    expect(shown('phoneNumber')).toBe('090*****55')
    expect(shown('familyPhone')).toBe('090*****56')
    expect(shown('fullName')).toBe('NGUYỄN VĂN THỬ')
    expect(steps.find((step) => step.id === 'healthInsuranceNumber')!.value).toBe('001085000123')
  })

  it('số của người liên hệ khẩn cấp, người đại diện cũng che', () => {
    const answers = { ...full, familyIsEmergencyContact: 'no', emergencyPhone: '0900 000 557' }
    const representative = { id: 'r-1', fullName: 'Trần Thị Mẫu', relationship: 'Spouse', citizenId: '001186000456', phoneNumber: '0900000558' } as const
    const shown = copySteps(buildCopyGroups(info(answers, { representative }))).map(maskedText)
    expect(shown).toEqual(expect.arrayContaining(['090*****57', '0011******56', '090*****58']))
    expect(shown.filter((text) => /^\d{9,}$/u.test(text))).toEqual([])
  })
})

describe('splitAddress', () => {
  it.each([
    ['Số 5, Đường Thử Nghiệm, Phường Giả Lập, Tỉnh Mẫu', 'Số 5, Đường Thử Nghiệm', 'Phường Giả Lập, Mẫu'],
    ['12/3 Đường A , P. Giả Lập, TP. Mẫu', '12/3 Đường A', 'P. Giả Lập, TP. Mẫu'],
    ['Ấp 3, Xã Giả Lập, Huyện Mẫu, Tỉnh Thử', 'Ấp 3', 'Xã Giả Lập, Huyện Mẫu, Thử'],
    ['Xã Giả Lập, Tỉnh Thử', '', 'Xã Giả Lập, Thử'],
    ['Ấp Xã Tắc, Phường 5', 'Ấp Xã Tắc', 'Phường 5'],
    ['P. 502, Chung cư Thử, Phường Giả Lập, Tỉnh Mẫu', 'P. 502, Chung cư Thử', 'Phường Giả Lập, Mẫu'],
  ])('%s', (address, street, area) => {
    expect(splitAddress(address)).toEqual({ street, area })
  })

  it.each(['12 đường không ghi phường', 'P. 502, Chung cư Thử, Tỉnh Mẫu', 'Phường', ''])('không tách được: %s', (address) => {
    expect(splitAddress(address)).toBeNull()
  })

  it('không tách được thì "Chép tiếp" đi cả ô; không có số nhà thì chỉ còn phần phường, tỉnh', () => {
    const whole = fieldsOf(info({ ...full, permanentAddress: '12 đường không ghi phường' })).find((field) => field.id === 'permanentAddress')!
    expect(stepIds(whole)).toEqual(['permanentAddress'])
    const area = fieldsOf(info({ ...full, permanentAddress: 'Xã Giả Lập, Tỉnh Thử' })).find((field) => field.id === 'permanentAddress')!
    expect(stepIds(area)).toEqual(['permanentAddress.area'])
  })
})
