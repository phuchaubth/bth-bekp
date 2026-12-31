import { useQuery } from '@tanstack/react-query'
import { apiRequest } from './http'

/** Khớp với định nghĩa mẫu phía máy chủ (Consent.Application.ConsentTemplates.TemplateDefinition). */
export type BlockType =
  | 'paragraph'
  | 'list'
  | 'text'
  | 'date'
  | 'datetime'
  | 'choice'
  | 'multiChoice'
  | 'confirm'
  | 'repeater'
  | 'score'
  | 'computed'

export interface TemplateOption {
  value: string
  label: string
  score?: number
  /** Khi câu hỏi có `valueFrom`: giá trị nguồn ≥ min và < max (bỏ trống: không giới hạn). */
  min?: number
  max?: number
  /** Dấu ghi chú trên PDF, ví dụ "(**)"; đi cùng `note` (quyết định 203). */
  mark?: string
  /** Lời giải thích của lựa chọn: màn hình hiện ngay dưới lựa chọn, PDF in ở chỗ ghi chú dưới câu hỏi. */
  note?: string
}

export interface TemplateColumn {
  key: string
  label: string
  required?: boolean
  maxLength?: number
  pattern?: string
  patternMessage?: string
}

export interface TemplateCondition {
  field: string
  in?: string[]
  minLevel?: string
}

export interface ScoreLevel {
  code: string
  label: string
  min: number
}

export interface TemplateBlock {
  type: BlockType
  key?: string
  label?: string
  text?: string
  items?: string[]
  required?: boolean
  requireAll?: boolean
  minItems?: number
  maxItems?: number
  maxLength?: number
  pattern?: string
  patternMessage?: string
  prefill?: string
  /** Trường chữ: giá trị không khớp thì chỉ cảnh báo bằng `warnMessage`, vẫn lưu được (quyết định 171). */
  warnPattern?: string
  warnMessage?: string
  /** Trường chữ để trống thì PDF in giá trị của trường này (quyết định 171). */
  printWhenEmpty?: string
  /** Trường chữ chọn trong danh sách (quyết định 172): giá trị đầu là mặc định, các giá trị sau chọn ở "Khác". */
  choices?: string[]
  /** Danh mục dài (quyết định 190, ví dụ nghề nghiệp): một danh sách có ô tìm, không có giá trị chọn sẵn. */
  searchList?: boolean
  /** Trường chữ gõ tự do: giá trị điền sẵn, vẫn sửa được (quyết định 174). */
  defaultValue?: string
  /**
   * `inline`: các lựa chọn trên một dòng; `ordered`: danh sách đánh số; `row` (câu hỏi chọn một, 2–4 lựa chọn): PDF in thành
   * một hàng của bảng kẻ ô (bảng Có/Không của bản giấy BM10), màn hình hiện lựa chọn trên một dòng; `note` (đoạn văn): ghi chú chữ nhỏ
   * dưới câu hỏi, ví dụ "(*): Phần bắt buộc khai thông tin" (quyết định 203).
   */
  layout?: 'inline' | 'ordered' | 'row' | 'note'
  /** Danh sách cố định in trong khung, `label` là tiêu đề khung (khung lưu ý của bản giấy QĐ-VHTT-BM02; PDF nền xám). */
  box?: boolean
  /** Đoạn văn: tiêu đề mục (PDF in đậm, canh giữa, chữ hoa; màn hình in đậm), ví dụ "A - Nguy cơ té ngã (Fall risk)". */
  heading?: boolean
  /** PDF in trường này tiếp trên dòng của trường đứng trước (trường "nhãn: giá trị"); màn hình nhập liệu không đổi. */
  sameLine?: boolean
  /** Câu hỏi chọn: PDF chỉ in các ô lựa chọn (chữ đậm, dòng riêng), không in câu hỏi; màn hình vẫn hiện câu hỏi. */
  printOptionsOnly?: boolean
  options?: TemplateOption[]
  columns?: TemplateColumn[]
  visibleWhen?: TemplateCondition
  sumOf?: string[]
  levels?: ScoreLevel[]
  /** Câu hỏi chọn một tự chọn theo giá trị số của trường đứng trước (ví dụ mức BMI theo BMI tự tính). */
  valueFrom?: string
  /** Khối `computed`: công thức (hiện có `bmi`) và các trường đầu vào theo thứ tự (bmi: cân nặng kg, chiều cao cm). */
  formula?: string
  inputs?: string[]
  /** Câu hỏi chọn một do người ký chọn khi ký (quyết định 105): nhân viên không điền; màn hình ký hiện các lựa chọn. */
  signerChoice?: boolean
}

export interface TemplateSection {
  title?: string
  blocks: TemplateBlock[]
  /** PDF in tên phần trong dải nền màu (các phần của bản giấy BM10). */
  banner?: boolean
  /** PDF bắt đầu phần này ở trang mới. */
  newPage?: boolean
  /** PDF in ô ký của người này ngay cuối phần: `patient`, `hospital` (xác nhận cuối) hoặc mã một bước xác nhận. */
  signer?: string
}

export interface TemplateDefinition {
  title: string
  subtitle?: string
  /** PDF không in dòng "Khoa/phòng: …" dưới tên bệnh viện. */
  hideDepartment?: boolean
  /** Mẫu song ngữ: phần hệ thống in trên PDF (mục I, dòng ngày tháng, ghi chú ô ký) kèm tiếng Anh. */
  bilingual?: boolean
  /**
   * Mã tài liệu: đầu PDF in như bản giấy (logo, quốc hiệu ở giữa, ô mã số – lần ban hành – ngày hiệu lực). `titleInHead`:
   * tên phiếu ở giữa thay cho quốc hiệu (bản giấy TTNB); các nhãn bỏ trống thì dùng nhãn của bản giấy BM02.
   */
  documentControl?: {
    code?: string
    issueNo?: string
    effectiveDate?: string
    titleInHead?: boolean
    codeLabel?: string
    issueNoLabel?: string
    effectiveDateLabel?: string
    /** Cùng `titleInHead`: in tên cơ quan chủ quản và tên bệnh viện phía trên logo (bản giấy BM10). */
    unitInHead?: boolean
  }
  /** Dòng thông tin người bệnh in như bản giấy, thay cho mục "I. Thông tin người bệnh"; mỗi dòng 1–2 mục. */
  patientLines?: PatientLineItem[][]
  /** Đánh số 1, 2, 3… các dòng thông tin người bệnh (bản giấy TTNB); dòng `indent` không đánh số. */
  numberedPatientLines?: boolean
  sections: TemplateSection[]
  /** Ghi chú in cuối PDF, sau khối chữ ký, chữ nhỏ nghiêng ("Hướng dẫn thực hiện phiếu" của bản giấy QĐ-VHTT-BM02). */
  footnote?: string
  signatures?: TemplateSignatures
  /** Tên phần in phía trên các dòng thông tin người bệnh (ví dụ "PHẦN I. ĐĂNG KÝ THÔNG TIN"). */
  patientTitle?: string
  /** PDF trình bày như tờ song ngữ trong hồ sơ bệnh án (quyết định 202, bản giấy 40/BV2); màn hình nhập liệu không đổi. */
  medicalRecordStyle?: boolean
  /** PDF trình bày như tờ phiếu giấy của quy trình TTNB (quyết định 203, bản giấy QT-KNGT/BM03); màn hình nhập liệu không đổi. */
  paperFormStyle?: boolean
  /** Ngôn ngữ của định nghĩa: bỏ trống/`vi` tiếng Việt, `en` tiếng Anh (quyết định 104). */
  language?: FormLanguage
  /**
   * Bản tiếng Anh cùng cấu trúc (quyết định 104): người lập phiếu chọn xem tiếng Việt hay tiếng Anh, dữ liệu dùng chung;
   * PDF in cả hai bản, trừ khi `languageBy` chọn một bản theo câu trả lời.
   */
  english?: TemplateDefinition
  /**
   * Chọn ngôn ngữ theo một câu trả lời (quyết định 107), ví dụ quốc tịch: giá trị trong `english` thì màn hình chuyển sang
   * tiếng Anh và PDF chỉ in bản tiếng Anh; giá trị khác thì tiếng Việt, PDF chỉ in bản tiếng Việt.
   */
  languageBy?: TemplateLanguageBy
}

export interface TemplateLanguageBy {
  key: string
  english: string[]
}

export type FormLanguage = 'vi' | 'en'

/** Ngôn ngữ theo câu trả lời chọn ngôn ngữ (quyết định 107); null khi mẫu không chọn theo câu trả lời hoặc chưa trả lời. */
export function languageFromAnswer(definition: TemplateDefinition, values: Record<string, unknown> | undefined): FormLanguage | null {
  const by = definition.languageBy
  const answer = by && definition.english ? values?.[by.key] : undefined
  if (!by || typeof answer !== 'string' || answer === '') {
    return null
  }
  return by.english.includes(answer) ? 'en' : 'vi'
}

const shownVersions = new WeakMap<TemplateDefinition, Partial<Record<FormLanguage, TemplateDefinition>>>()

/**
 * Định nghĩa hiển thị theo ngôn ngữ đã chọn: bản tiếng Anh nếu mẫu có, không thì bản tiếng Việt. Quyết định 112: ở câu chọn
 * ngôn ngữ (`languageBy`, ví dụ quốc tịch) mỗi lựa chọn ghi bằng ngôn ngữ mà nó dẫn tới, ở cả hai bản ("Việt Nam",
 * "Other, specify"). Chỉ màn hình (form); PDF in nguyên chữ của từng bản như mẫu. Kết quả được giữ lại theo định nghĩa để
 * mỗi lần vẽ lại trả cùng một đối tượng.
 */
export function inLanguage(definition: TemplateDefinition, language: FormLanguage): TemplateDefinition {
  const english = definition.english
  const version = language === 'en' && english ? english : definition
  const by = definition.languageBy
  if (!by || !english) {
    return version
  }
  const cached = shownVersions.get(definition)?.[language]
  if (cached) {
    return cached
  }
  const labels = (source: TemplateDefinition) =>
    new Map(
      source.sections
        .flatMap((section) => section.blocks)
        .find((block) => block.key === by.key)
        ?.options?.map((option) => [option.value, option.label]),
    )
  const vietnameseLabels = labels(definition)
  const englishLabels = labels(english)
  const isLanguageChoice = (block: TemplateBlock) => block.type === 'choice' && block.key === by.key && !!block.options
  const shown: TemplateDefinition = {
    ...version,
    sections: version.sections.map((section) =>
      section.blocks.some(isLanguageChoice)
        ? {
            ...section,
            blocks: section.blocks.map((block) =>
              isLanguageChoice(block)
                ? {
                    ...block,
                    options: block.options!.map((option) => ({
                      ...option,
                      label: (by.english.includes(option.value) ? englishLabels : vietnameseLabels).get(option.value) ?? option.label,
                    })),
                  }
                : block,
            ),
          }
        : section,
    ),
  }
  shownVersions.set(definition, { ...shownVersions.get(definition), [language]: shown })
  return shown
}

/**
 * Một mục trên dòng thông tin người bệnh: thông tin hồ sơ (`patient`) hoặc trường của phiếu (`field`); chỉ có `label` là dòng chữ dẫn
 * các dòng phụ bên dưới (quyết định 202). Chỉ ảnh hưởng PDF.
 */
export interface PatientLineItem {
  patient?: 'fullName' | 'dateOfBirth' | 'gender' | 'patientCode' | 'citizenId' | 'phoneNumber' | 'address'
  field?: string
  label?: string
  /** Giới tính: nhãn ô Nam, ô Nữ; trường chữ (ví dụ dân tộc): các ô như bản giấy, ô cuối là "Khác". */
  options?: string[]
  /** Dòng phụ của dòng trên: không đánh số, thụt vào. */
  indent?: boolean
  /** Câu hỏi chọn: trường chữ in tiếp sau các ô (ví dụ "Khác (Other): …"). */
  other?: string
}

/**
 * Khối chữ ký. `decision: 'none'`: người bệnh chỉ ký xác nhận (phiếu khai thông tin, phiếu nhận định), không hỏi
 * Đồng ý/Từ chối. Mặc định bắt buộc chọn; `decisionLabel`, `agreeLabel`, `refuseLabel` thay câu hỏi và nhãn mặc định.
 */
export interface TemplateSignatures {
  patient?: string
  representative?: string
  hospital?: string
  hospitalHint?: string
  decision?: 'required' | 'none'
  decisionLabel?: string
  agreeLabel?: string
  refuseLabel?: string
  /** Các bước xác nhận trung gian theo vai trò, làm lần lượt trước bước xác nhận cuối. */
  steps?: { key: string; roleCode: string; label: string; hint?: string }[]
  /** Ô lời xác nhận của người ký (ví dụ "Tôi đã nghe, hiểu và đồng ý") kèm câu gợi ý bấm chọn nhanh. */
  statement?: TemplateStatement
  /** PDF in các ô ký phía bệnh viện trước (bên trái), ô của người bệnh sau cùng. */
  hospitalFirst?: boolean
  /** PDF in tên ô ký đúng như đã ghi (không viết hoa toàn bộ, không in đậm). */
  plainTitles?: boolean
  /** Ghi chú dưới ô ký của người bệnh/người đại diện trên PDF; dòng bắt đầu bằng "!" in màu đỏ. */
  patientHint?: string
  /** Dòng ngày tháng trên PDF canh giữa, chữ đứng (bản giấy TTNB). */
  centerDate?: boolean
  /** Ghi chú dưới tên ô ký in gần bằng cỡ tên ô ký và giữ nguyên sau khi nhân viên xác nhận. */
  paperHints?: boolean
  /** PDF in tên ô ký đậm, giữ chữ thường như đã ghi (bản giấy QĐ-VHTT-BM02, BM10). */
  boldTitles?: boolean
  /** Địa danh của dòng ngày tháng trên PDF, thay địa danh trong cài đặt bệnh viện (QT-KNGT/BM03). */
  place?: string
}

export interface TemplateStatement {
  label?: string
  required?: boolean
  suggestions?: string[]
}

/** Giới hạn của máy chủ (TemplateStatement). */
export const STATEMENT_MAX_LENGTH = 300
export const STATEMENT_MAX_SUGGESTIONS = 8

export type TemplateVersionStatus = 'Draft' | 'Published' | 'Retired'

export interface ConsentTemplateListItem {
  id: string
  code: string
  name: string
  hospitalSignerRoleCode: string
  departmentId: string | null
  isActive: boolean
  publishedVersionNo: number | null
  publishedAtUtc: string | null
  draftVersionNo: number | null
  updatedAtUtc: string
}

export interface ConsentTemplateVersionSummary {
  versionNo: number
  status: TemplateVersionStatus
  createdAtUtc: string
  updatedAtUtc: string
  publishedAtUtc: string | null
  retiredAtUtc: string | null
}

export interface ConsentTemplateDetail {
  id: string
  code: string
  name: string
  hospitalSignerRoleCode: string
  departmentId: string | null
  isActive: boolean
  versions: ConsentTemplateVersionSummary[]
  createdAtUtc: string
  updatedAtUtc: string
}

export interface ConsentTemplateVersion {
  templateId: string
  templateCode: string
  templateName: string
  versionId: string
  versionNo: number
  status: TemplateVersionStatus
  definition: TemplateDefinition
  updatedAtUtc: string
  publishedAtUtc: string | null
}

export interface TemplateInput {
  code?: string
  name: string
  hospitalSignerRoleCode: string
  departmentId: string | null
  isActive?: boolean
}

const base = '/api/v1/consent-templates'

export const consentTemplatesApi = {
  list: (includeInactive: boolean, signal?: AbortSignal) =>
    apiRequest<ConsentTemplateListItem[]>(`${base}?includeInactive=${includeInactive}`, { signal }),
  get: (id: string, signal?: AbortSignal) => apiRequest<ConsentTemplateDetail>(`${base}/${id}`, { signal }),
  getVersion: (id: string, versionNo: number, signal?: AbortSignal) =>
    apiRequest<ConsentTemplateVersion>(`${base}/${id}/versions/${versionNo}`, { signal }),
  available: (departmentId: string | null, signal?: AbortSignal) =>
    apiRequest<ConsentTemplateVersion[]>(`${base}/available${departmentId ? `?departmentId=${departmentId}` : ''}`, { signal }),
  create: (input: TemplateInput) => apiRequest<ConsentTemplateDetail>(base, { method: 'POST', body: input }),
  update: (id: string, input: TemplateInput) => apiRequest<ConsentTemplateDetail>(`${base}/${id}`, { method: 'PUT', body: input }),
  createDraft: (id: string) => apiRequest<ConsentTemplateVersion>(`${base}/${id}/versions`, { method: 'POST' }),
  updateDraft: (id: string, versionNo: number, definition: unknown) =>
    apiRequest<ConsentTemplateVersion>(`${base}/${id}/versions/${versionNo}`, { method: 'PUT', body: { definition } }),
  publish: (id: string, versionNo: number) =>
    apiRequest<ConsentTemplateDetail>(`${base}/${id}/versions/${versionNo}/publish`, { method: 'POST' }),
  retire: (id: string, versionNo: number) =>
    apiRequest<ConsentTemplateDetail>(`${base}/${id}/versions/${versionNo}/retire`, { method: 'POST' }),
}

export const templateKeys = {
  all: ['consent-templates'] as const,
  list: (includeInactive: boolean) => ['consent-templates', 'list', includeInactive] as const,
  detail: (id: string) => ['consent-templates', 'detail', id] as const,
  version: (id: string, versionNo: number) => ['consent-templates', 'version', id, versionNo] as const,
  available: (departmentId: string | null) => ['consent-templates', 'available', departmentId] as const,
}

export function useConsentTemplates(includeInactive: boolean, enabled = true) {
  return useQuery({
    queryKey: templateKeys.list(includeInactive),
    queryFn: ({ signal }) => consentTemplatesApi.list(includeInactive, signal),
    enabled,
  })
}

export function useConsentTemplate(id: string) {
  return useQuery({ queryKey: templateKeys.detail(id), queryFn: ({ signal }) => consentTemplatesApi.get(id, signal) })
}

export function useTemplateVersion(id: string, versionNo: number) {
  return useQuery({
    queryKey: templateKeys.version(id, versionNo),
    queryFn: ({ signal }) => consentTemplatesApi.getVersion(id, versionNo, signal),
    enabled: versionNo > 0,
  })
}

export function useAvailableTemplates(departmentId: string | null) {
  return useQuery({
    queryKey: templateKeys.available(departmentId),
    queryFn: ({ signal }) => consentTemplatesApi.available(departmentId, signal),
  })
}

export const versionStatusLabels: Record<TemplateVersionStatus, string> = {
  Draft: 'Nháp',
  Published: 'Đang phát hành',
  Retired: 'Ngừng dùng',
}
