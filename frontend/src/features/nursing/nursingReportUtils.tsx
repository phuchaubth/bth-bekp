import { Tag } from 'antd'
import {
  DELEGATION_CONTENT_LABELS,
  type NursingCheckValue,
  type NursingDelegationContent,
  type NursingReport,
  type NursingReportFormDefinition,
  type NursingReportFormKind,
  type NursingReportFormula,
  type NursingReportItem,
  type NursingReportSection,
  type NursingReportState,
  type NursingReportWardTable,
  type NursingWardTableKey,
  type SaveNursingReportInput,
} from '../../api/nursingReports'
import { formatDateRange } from '../../utils/format'

/**
 * Giá trị của form nhập báo cáo khoa: số theo khóa dòng, phần tick theo khóa dòng, phần nhập thêm. `wards` (mẫu Khám bệnh, quyết
 * định 131): số của từng khoa trong bảng theo khoa, theo mã khoa rồi theo khóa bảng. Dòng tự cộng đang tự cộng thì để trống trong
 * `values` (ô hiện tổng các dòng con); có số là số người báo cáo tự gõ.
 */
export interface NursingReportFormValues {
  values: Record<string, number | null | undefined>
  checks: Record<string, NursingCheckValue | null | undefined>
  notes?: string | null
  wards?: Record<string, Partial<Record<NursingWardTableKey, number | null>> | undefined>
}

type Values = Record<string, number | null | undefined> | undefined

/** Mẫu của báo cáo (quyết định 131); báo cáo chưa tải xong hoặc máy chủ cũ không trả thì là mẫu Lâm sàng. */
export function formKindOf(report: Pick<NursingReport, 'formKind'> | undefined): NursingReportFormKind {
  return report?.formKind ?? 'Clinical'
}

/** Các dòng tự cộng, sửa được của mẫu (quyết định 131). */
export function sumItems(definition: NursingReportFormDefinition): (NursingReportItem & { sumOf: string[] })[] {
  return definition.sections
    .flatMap((s) => s.items)
    .filter((i): i is NursingReportItem & { sumOf: string[] } => !i.formula && !!i.sumOf && i.sumOf.length > 0)
}

/** Tổng các dòng con đã có số, như máy chủ tự cộng khi lưu; chưa dòng nào có số thì để trống (null). */
export function sumOfValues(keys: readonly string[], values: Values) {
  const filled = keys.map((key) => values?.[key]).filter((value): value is number => typeof value === 'number')
  return filled.length > 0 ? filled.reduce((total, value) => total + value, 0) : null
}

/** Các bảng theo khoa của một mục mà giao diện biết cách hiện (chờ nhập viện, chưa có giường). */
export function wardTablesOf(section: NursingReportSection): (NursingReportWardTable & { key: NursingWardTableKey })[] {
  return (section.wardTables ?? []).filter(
    (t): t is NursingReportWardTable & { key: NursingWardTableKey } => t.key === 'waiting' || t.key === 'noBed',
  )
}

/**
 * Giá trị form của một báo cáo. Dòng tự cộng (quyết định 131): số đã lưu bằng tổng các dòng con đã lưu (hoặc cùng để trống) thì
 * coi là đang tự cộng, để trống trong form; khác thì là số người báo cáo đã sửa, giữ nguyên.
 */
export function toFormValues(report: NursingReport, definition?: NursingReportFormDefinition): NursingReportFormValues {
  const values: NursingReportFormValues['values'] = { ...report.values }
  for (const item of definition ? sumItems(definition) : []) {
    if ((values[item.key] ?? null) === sumOfValues(item.sumOf, report.values)) {
      delete values[item.key]
    }
  }
  const wards = report.wards ?? []
  return {
    values,
    checks: { ...report.checks },
    notes: report.notes ?? '',
    ...(wards.length > 0
      ? { wards: Object.fromEntries(wards.map((w) => [w.departmentId, { waiting: w.waiting, noBed: w.noBed }])) }
      : {}),
  }
}

/** Các dòng tính tự động của mẫu (quyết định 46). */
export function formulaItems(definition: NursingReportFormDefinition): (NursingReportItem & { formula: NursingReportFormula })[] {
  return definition.sections.flatMap((s) => s.items).filter((i): i is NursingReportItem & { formula: NursingReportFormula } => !!i.formula)
}

/** Kết quả công thức như máy chủ tính: ô trống tính 0, `base` trống thì chưa tính được (null). */
export function evaluateFormula(formula: NursingReportFormula, values: Record<string, number | null | undefined> | undefined) {
  const of = (key: string) => {
    const value = values?.[key]
    return typeof value === 'number' ? value : null
  }
  const base = of(formula.base)
  if (base === null) {
    return null
  }
  const sum = (keys: string[]) => keys.reduce((total, key) => total + (of(key) ?? 0), 0)
  return base + sum(formula.add) - sum(formula.subtract)
}

/**
 * Đổi giá trị form thành yêu cầu lưu: ô trống gửi null, phần nhập thêm trống gửi null; không gửi dòng tính tự động. Quyết định
 * 131: dòng tự cộng gửi số đang hiện (số người báo cáo gõ, hoặc tổng các dòng con); gửi kèm mẫu của báo cáo (để máy chủ nhận ra
 * mẫu vừa đổi) và, với mẫu có bảng theo khoa, số của từng khoa đang hiện.
 */
export function toSaveInput(
  definition: NursingReportFormDefinition,
  form: NursingReportFormValues,
  report: Pick<NursingReport, 'reportDate' | 'formKind' | 'wards'>,
  submit: boolean,
): SaveNursingReportInput {
  const number = (value: number | null | undefined) => (typeof value === 'number' ? value : null)
  const values: Record<string, number | null> = {}
  for (const section of definition.sections) {
    for (const key of [...(section.valueKey ? [section.valueKey] : []), ...section.items.filter((i) => !i.formula).map((i) => i.key)]) {
      values[key] = number(form.values?.[key])
    }
  }
  for (const item of sumItems(definition)) {
    values[item.key] ??= sumOfValues(item.sumOf, form.values)
  }
  const checks: Record<string, NursingCheckValue | null> = {}
  for (const check of definition.checks) {
    checks[check.key] = form.checks?.[check.key] ?? null
  }
  const notes = form.notes?.trim()
  return {
    reportDate: report.reportDate,
    values,
    checks,
    notes: notes ? notes : null,
    submit,
    ...(report.formKind ? { formKind: report.formKind } : {}),
    ...(definition.sections.some((s) => wardTablesOf(s).length > 0)
      ? {
          wards: (report.wards ?? []).map((w) => ({
            departmentId: w.departmentId,
            waiting: number(form.wards?.[w.departmentId]?.waiting),
            noBed: number(form.wards?.[w.departmentId]?.noBed),
          })),
        }
      : {}),
  }
}

export function statusTag(status: NursingReportState) {
  switch (status) {
    case 'Submitted':
      return <Tag color="green">Đã gửi</Tag>
    case 'Draft':
      return <Tag color="gold">Nháp</Tag>
    default:
      return <Tag>Chưa lập</Tag>
  }
}

/** Lưu file về máy (ví dụ Excel bảng tổng hợp); dùng chung với các trang khác. */
export { saveBlob } from '../../utils/download'

/** Thời gian ủy quyền (quyết định 48): "20/11 – 22/11/2026"; một ngày thì "20/11/2026"; khác năm thì ghi đủ năm cả hai ngày. */
export function delegationPeriod({ startDate, endDate }: { startDate: string; endDate: string }) {
  return formatDateRange(startDate, endDate)
}

/** Nội dung được ủy quyền, cách nhau dấu phẩy: "Báo cáo của khoa, Số liệu HIS khi HIS lỗi". */
export function delegationContents(contents: readonly NursingDelegationContent[]) {
  return contents.map((c) => DELEGATION_CONTENT_LABELS[c]).join(', ')
}
