import { describe, expect, it } from 'vitest'
import type { NursingReport, NursingReportFormDefinition } from '../../api/nursingReports'
import {
  delegationContents,
  delegationPeriod,
  formKindOf,
  sumItems,
  sumOfValues,
  toFormValues,
  toSaveInput,
  wardTablesOf,
} from './nursingReportUtils'

describe('thời gian và nội dung ủy quyền (quyết định 48)', () => {
  it.each([
    ['2026-11-20', '2026-11-20', '20/11/2026'],
    ['2026-11-20', '2026-11-22', '20/11 – 22/11/2026'],
    // Khác năm: ghi đủ năm ở cả hai ngày, không đọc nhầm 28/12/2027.
    ['2026-12-28', '2027-01-03', '28/12/2026 – 03/01/2027'],
  ])('%s đến %s → %s', (startDate, endDate, expected) => {
    expect(delegationPeriod({ startDate, endDate })).toBe(expected)
  })

  it('ghi nội dung theo thứ tự máy chủ trả', () => {
    expect(delegationContents(['report'])).toBe('Báo cáo của khoa')
    expect(delegationContents(['report', 'hisEntry'])).toBe('Báo cáo của khoa, Số liệu HIS khi HIS lỗi')
    expect(delegationContents(['hisEntry'])).toBe('Số liệu HIS khi HIS lỗi')
  })
})

describe('mẫu báo cáo riêng của khoa (quyết định 131)', () => {
  const SUB_ROWS = ['after16hTt', 'after16hTm', 'after16hHtl', 'after16hPhlebotomy']
  const item = (key: string, extra: Partial<NursingReportFormDefinition['sections'][number]['items'][number]> = {}) => ({
    key,
    label: key,
    carryOver: false,
    formula: null,
    sumOf: null,
    ...extra,
  })
  const base = {
    title: 'BÁO CÁO CÔNG TÁC ĐIỀU DƯỠNG',
    category: 'Khoa Lâm sàng',
    checks: [{ key: 'professional', label: 'Vấn đề chuyên môn', inSummary: true }],
    issueLabel: 'Có sự cố/ Không ổn',
    okLabel: 'Không có sự cố/ Ổn',
    notesLabel: 'Báo cáo các vấn đề bất thường (nếu có):',
    maxValue: 99999,
    notesMaxLength: 20000,
  }
  // Mẫu thu gọn (giả lập) như máy chủ trả. Điều trị ban ngày: một dòng tự cộng 4 dòng con, một dòng tự tính.
  const dayTreatment: NursingReportFormDefinition = {
    ...base,
    kind: 'DayTreatment',
    sections: [
      { title: 'III', valueKey: null, wardTables: null, items: [item('after16h', { sumOf: SUB_ROWS }), ...SUB_ROWS.map((key) => item(key))] },
      { title: 'IV', valueKey: 'adr', wardTables: null, items: [] },
      {
        title: 'VI',
        valueKey: null,
        wardTables: null,
        items: [item('previousDayPatients'), item('currentPatients', { formula: { base: 'previousDayPatients', add: [], subtract: [] } })],
      },
    ],
  }
  // Khám bệnh: mục III có 2 bảng theo khoa, không có dòng tự tính.
  const outpatient: NursingReportFormDefinition = {
    ...base,
    kind: 'Outpatient',
    category: 'Khoa Khám bệnh',
    sections: [
      {
        title: 'III',
        valueKey: null,
        items: [item('visits')],
        wardTables: [
          { key: 'waiting', title: 'Số lượng BN chờ nhập viện:' },
          { key: 'noBed', title: 'Số lượng người bệnh chưa có giường' },
        ],
      },
    ],
  }
  const report = (overrides: Partial<NursingReport> = {}): NursingReport => ({
    id: null,
    departmentId: 'd-a',
    departmentName: 'Khoa A (giả lập)',
    reportDate: '2026-12-21',
    status: 'New',
    values: {},
    checks: {},
    notes: null,
    canEdit: true,
    canReopen: false,
    updatedBy: null,
    updatedAtUtc: null,
    submittedBy: null,
    submittedAtUtc: null,
    reopenedBy: null,
    reopenedAtUtc: null,
    reopenReason: null,
    carriedOverKeys: [],
    carriedOverFrom: null,
    isReportingDepartment: true,
    hisEntry: null,
    reportVisible: true,
    ...overrides,
  })

  it('báo cáo chưa tải hoặc máy chủ cũ không trả mẫu thì là mẫu Lâm sàng', () => {
    expect(formKindOf(undefined)).toBe('Clinical')
    expect(formKindOf(report())).toBe('Clinical')
    expect(formKindOf(report({ formKind: 'Outpatient' }))).toBe('Outpatient')
    expect(formKindOf(report({ formKind: 'DayTreatment' }))).toBe('DayTreatment')
  })

  it('tổng các dòng con: dòng trống không tính, chưa dòng nào có số thì để trống (không phải 0)', () => {
    expect(sumOfValues(SUB_ROWS, undefined)).toBeNull()
    expect(sumOfValues(SUB_ROWS, {})).toBeNull()
    expect(sumOfValues(SUB_ROWS, { after16hTt: null, after16hTm: undefined, after16h: 9 })).toBeNull()
    expect(sumOfValues(SUB_ROWS, { after16hTt: 0 })).toBe(0)
    expect(sumOfValues(SUB_ROWS, { after16hTt: 5, after16hTm: null, after16hHtl: 1, after16hPhlebotomy: 2, after16h: 99 })).toBe(8)
  })

  it('dòng tự cộng là dòng có `sumOf`; bảng theo khoa chỉ nhận 2 bảng giao diện biết hiện', () => {
    expect(sumItems(dayTreatment).map((i) => i.key)).toEqual(['after16h'])
    expect(sumItems(outpatient)).toEqual([])
    // Máy chủ cũ không trả `sumOf`, `wardTables`; mảng rỗng cũng không phải dòng tự cộng.
    expect(sumItems({ ...base, sections: [{ title: 'I', valueKey: null, items: [{ key: 'a', label: 'a', carryOver: false }, item('b', { sumOf: [] })] }] })).toEqual([])
    expect(wardTablesOf(dayTreatment.sections[0])).toEqual([])
    expect(wardTablesOf({ title: 'I', valueKey: null, items: [] })).toEqual([])
    expect(wardTablesOf(outpatient.sections[0]).map((t) => t.key)).toEqual(['waiting', 'noBed'])
    expect(wardTablesOf({ title: 'III', valueKey: null, items: [], wardTables: [{ key: 'other', title: 'Bảng khác' }, { key: 'noBed', title: 'Chưa có giường' }] })).toEqual([
      { key: 'noBed', title: 'Chưa có giường' },
    ])
  })

  it('mở báo cáo: số tổng bằng tổng các dòng con (hoặc cùng để trống) thì đang tự cộng, khác thì là số người báo cáo đã sửa', () => {
    // Bằng tổng: để trống trong form, ô hiện tổng và đổi theo các dòng con.
    expect(toFormValues(report({ values: { after16h: 7, after16hTt: 4, after16hTm: 3 } }), dayTreatment).values).toEqual({ after16hTt: 4, after16hTm: 3 })
    expect(toFormValues(report({ values: { after16h: 0, after16hTt: 0 } }), dayTreatment).values).toEqual({ after16hTt: 0 })
    // Cùng để trống.
    expect(toFormValues(report({ values: { adr: 1 } }), dayTreatment).values).toEqual({ adr: 1 })
    // Khác tổng, kể cả khi các dòng con để trống: giữ số đã sửa.
    expect(toFormValues(report({ values: { after16h: 9, after16hTt: 4, after16hTm: 3 } }), dayTreatment).values).toEqual({ after16h: 9, after16hTt: 4, after16hTm: 3 })
    expect(toFormValues(report({ values: { after16h: 0 } }), dayTreatment).values).toEqual({ after16h: 0 })
    // Mẫu không có dòng tự cộng (hoặc chưa biết mẫu): giữ nguyên các số.
    expect(toFormValues(report({ values: { after16h: 7, after16hTt: 7 } })).values).toEqual({ after16h: 7, after16hTt: 7 })
    expect(toFormValues(report({ values: { visits: 3 }, checks: { professional: 'ok' }, notes: null }), outpatient)).toEqual({
      values: { visits: 3 },
      checks: { professional: 'ok' },
      notes: '',
    })
  })

  it('mở báo cáo Khám bệnh: số của từng khoa theo mã khoa; không có khoa nào thì không có phần này', () => {
    const wards = [
      { departmentId: 'd-a', name: 'KA (giả lập)', waiting: 2, noBed: null },
      { departmentId: 'd-c', name: 'KC (giả lập)', waiting: null, noBed: 0 },
    ]
    expect(toFormValues(report({ formKind: 'Outpatient', wards }), outpatient).wards).toEqual({
      'd-a': { waiting: 2, noBed: null },
      'd-c': { waiting: null, noBed: 0 },
    })
    expect(toFormValues(report({ formKind: 'Outpatient', wards: [] }), outpatient)).not.toHaveProperty('wards')
    expect(toFormValues(report(), outpatient)).not.toHaveProperty('wards')
  })

  it('lưu mẫu Điều trị ban ngày: dòng tự cộng gửi số đang hiện (số đã gõ, hoặc tổng các dòng con), không gửi dòng tự tính và bảng theo khoa', () => {
    const save = (values: Record<string, number | null | undefined>) =>
      toSaveInput(dayTreatment, { values, checks: {} }, report({ formKind: 'DayTreatment', wards: [] }), false)

    // Đang tự cộng (ô tổng để trống trong form): gửi tổng các dòng con.
    expect(save({ after16hTt: 5, after16hHtl: 1, previousDayPatients: 12 })).toEqual({
      reportDate: '2026-12-21',
      values: { after16h: 6, after16hTt: 5, after16hTm: null, after16hHtl: 1, after16hPhlebotomy: null, adr: null, previousDayPatients: 12 },
      checks: { professional: null },
      notes: null,
      submit: false,
      formKind: 'DayTreatment',
    })
    // Người báo cáo gõ số khác (kể cả 0): gửi số đã gõ.
    expect(save({ after16h: 9, after16hTt: 5 }).values).toMatchObject({ after16h: 9, after16hTt: 5 })
    expect(save({ after16h: 0, after16hTt: 5 }).values).toMatchObject({ after16h: 0 })
    // Xóa trống ô tổng (null) là tự cộng lại; chưa dòng nào có số thì gửi trống.
    expect(save({ after16h: null, after16hTm: 2, after16hPhlebotomy: 2 }).values).toMatchObject({ after16h: 4 })
    expect(save({}).values).toMatchObject({ after16h: null })
  })

  it('lưu mẫu Khám bệnh: gửi mỗi khoa đang hiện trong bảng một phần tử theo thứ tự hiện, ô trống là null', () => {
    const wards = [
      { departmentId: 'd-c', name: 'KC (giả lập)', waiting: null, noBed: null },
      { departmentId: 'd-a', name: 'KA (giả lập)', waiting: 1, noBed: null },
    ]
    const form = {
      values: { visits: 120 },
      checks: { professional: 'ok' as const },
      notes: '  ',
      // Khoa không có trong báo cáo (d-x) không gửi; khoa chưa nhập ô nào vẫn gửi với ô trống.
      wards: { 'd-a': { waiting: 3, noBed: undefined }, 'd-x': { waiting: 8, noBed: 8 } },
    }
    expect(toSaveInput(outpatient, form, report({ formKind: 'Outpatient', wards }), true)).toEqual({
      reportDate: '2026-12-21',
      values: { visits: 120 },
      checks: { professional: 'ok' },
      notes: null,
      submit: true,
      formKind: 'Outpatient',
      wards: [
        { departmentId: 'd-c', waiting: null, noBed: null },
        { departmentId: 'd-a', waiting: 3, noBed: null },
      ],
    })
    // Chưa có khoa nào trong bảng: vẫn gửi danh sách rỗng.
    expect(toSaveInput(outpatient, form, report({ formKind: 'Outpatient', wards: [] }), false).wards).toEqual([])
  })

  it('máy chủ cũ không trả mẫu và danh sách khoa: yêu cầu lưu như trước, không có `formKind`, `wards`', () => {
    const clinical: NursingReportFormDefinition = { ...base, sections: [{ title: 'I', valueKey: null, items: [{ key: 'nurses', label: 'Điều dưỡng', carryOver: true }] }] }
    expect(toSaveInput(clinical, { values: { nurses: 18 }, checks: {}, notes: ' Ghi chú ' }, report(), false)).toEqual({
      reportDate: '2026-12-21',
      values: { nurses: 18 },
      checks: { professional: null },
      notes: 'Ghi chú',
      submit: false,
    })
  })
})
