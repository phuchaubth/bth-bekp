import type { ConsentFormCopyInfo, FormValue } from '../../api/consentForms'
import type { TemplateBlock, TemplateDefinition } from '../../api/consentTemplates'
import { formatDate, formatDateTime } from '../../utils/format'
import { maskCitizenId, maskInsurance, maskPhone } from '../patients/cccd'
import { genderLabels, relationshipLabels } from '../patients/labels'
import { splitBilingual } from './bilingual'
import { evaluate } from './templateLogic'

/** Một ô chép được: bấm vào là chép đúng `value` (không kèm nhãn). */
export interface CopyStep {
  id: string
  label: string
  value: string
}

export interface CopyField extends CopyStep {
  /** Ô mà màn hình tiếp nhận tách làm nhiều phần (địa chỉ): "Chép tiếp" đi từng phần, chép cả khối thì lấy cả ô. */
  parts?: CopyStep[]
}

export interface CopyGroup {
  id: string
  title: string
  /** Mọi ô của khối, kể cả ô để trống, theo thứ tự cố định của mẫu: hàng Excel của các phiếu cùng mẫu luôn thẳng cột. */
  fields: CopyField[]
  /** Nhãn các ô đang hỏi trên phiếu mà chưa có nội dung. */
  empty: string[]
}

/**
 * Thứ tự và tên ô theo màn hình tiếp nhận người bệnh của HIS (quyết định 197): đi từ trái sang phải, từ trên xuống dưới, để chép
 * tiếp ô nào thì bên kia bấm Tab sang đúng ô đó. Ô của phiếu không có trên màn hình tiếp nhận thì ở khối cuối.
 */
const LAYOUT: { id: string; title: string; fields: [role: string, label: string][] }[] = [
  {
    id: 'patient',
    title: 'Hành chính',
    fields: [
      ['patientCode', 'Mã người bệnh'],
      ['fullName', 'Họ và tên'],
      ['gender', 'Giới tính'],
      ['dateOfBirth', 'Ngày sinh'],
      ['ethnicity', 'Dân tộc'],
      ['nationality', 'Quốc tịch'],
      ['permanentAddress', 'Địa chỉ thường trú'],
      ['address', 'Địa chỉ'],
      ['phoneNumber', 'Điện thoại'],
      ['occupation', 'Nghề nghiệp'],
      ['citizenId', 'Số CCCD'],
      ['citizenIdIssueDate', 'Ngày cấp CCCD'],
    ],
  },
  {
    id: 'family',
    title: 'Người liên hệ',
    fields: [
      ['familyName', 'Họ tên người nhà'],
      ['familyRelationship', 'Quan hệ người nhà'],
      ['familyPhone', 'Điện thoại người nhà'],
    ],
  },
  {
    id: 'emergency',
    title: 'Người liên hệ khẩn cấp',
    fields: [
      ['emergencyName', 'Họ tên người liên hệ khẩn cấp'],
      ['emergencyRelationship', 'Quan hệ của người liên hệ khẩn cấp'],
      ['emergencyPhone', 'Điện thoại liên hệ khẩn cấp'],
    ],
  },
  { id: 'insurance', title: 'Thẻ BHYT', fields: [['healthInsuranceNumber', 'Mã thẻ BHYT']] },
]

/** Trường tự điền theo hồ sơ thì nhận ra bằng nguồn điền. */
const ROLE_OF_PREFILL: Record<string, string> = {
  'patient.patientCode': 'patientCode',
  'patient.ethnicity': 'ethnicity',
  'patient.permanentAddress': 'permanentAddress',
  'patient.phoneNumber': 'phoneNumber',
  'patient.occupation': 'occupation',
  'patient.healthInsuranceNumber': 'healthInsuranceNumber',
  'patient.healthInsuranceOrCitizenId': 'healthInsuranceNumber',
}

/**
 * Các trường còn lại nhận ra bằng tên trường của mẫu. Không có họ tên, số CCCD, điện thoại, địa chỉ, dân tộc, nghề nghiệp, thẻ BHYT: mẫu
 * bệnh viện tự soạn có thể đặt các tên đó cho người khác (nghề nghiệp của cha), các ô ấy của người bệnh chỉ lấy từ hồ sơ hoặc từ trường
 * tự điền theo hồ sơ.
 */
const ROLE_BY_KEY = new Set([
  'nationality',
  'familyName',
  'familyRelationship',
  'familyPhone',
  'emergencyName',
  'emergencyRelationship',
  'emergencyPhone',
])
function roleOf(block: TemplateBlock): string | null {
  const key = block.key!
  // Quốc tịch là của người bệnh khi nhãn chỉ ghi vậy ("Quốc tịch của cha" thì không).
  const byKey = ROLE_BY_KEY.has(key) && (key !== 'nationality' || vietnamese(block.label) === 'Quốc tịch')
  return ROLE_OF_PREFILL[block.prefill ?? ''] ?? (byKey ? key : null)
}

/**
 * Ô che bớt trên màn hình như hồ sơ người bệnh (FR-PAT-07), chép ra vẫn đủ. Mã thẻ BHYT có thể chính là số CCCD: mẫu phiếu điền số CCCD
 * khi hồ sơ chưa có số thẻ.
 */
const MASKS: Partial<Record<string, (value: string) => string>> = {
  citizenId: maskCitizenId,
  representativeCitizenId: maskCitizenId,
  healthInsuranceNumber: maskInsurance,
  phoneNumber: maskPhone,
  familyPhone: maskPhone,
  emergencyPhone: maskPhone,
  representativePhone: maskPhone,
}

/** Ô của khối cuối mang tên riêng: mẫu có trường trùng tên với một ô ở trên (số CCCD người nhận) thì hai ô không chung dấu ✓, phím tắt. */
const OWN = 'form.'

/** Chữ hiện trên khung khi chưa bấm hiện đủ số. */
export const maskedText = ({ id, value }: CopyStep) => MASKS[id.replace(OWN, '')]?.(value) ?? value

/** Câu hỏi của mẫu quá dài để làm nhãn trên khung. */
const SHORT_LABELS: Record<string, string> = { examType: 'Hình thức khám' }

/** Một dòng, bỏ khoảng trắng thừa: dán vào ô của phần mềm khác hay vào Excel không bị xuống dòng, nhảy cột. */
const clean = (text: string | null | undefined) => (text ?? '').normalize('NFC').replace(/\s+/gu, ' ').trim()

/** Phần tiếng Việt của chữ song ngữ trên mẫu ("Phật giáo (Buddhism)" → "Phật giáo"). */
function vietnamese(text: string | undefined): string {
  const part = splitBilingual(text ?? '')
    .filter((segment) => !segment.english)
    .map((segment) => segment.text)
    .join('')
  return clean(part).replace(/\s*[/:]+$/u, '') || clean(text)
}

/** Trọn một số: di động, máy bàn (đầu 0 hoặc 84), máy bàn không ghi mã vùng, số nước ngoài có dấu +. */
const WHOLE_PHONE = /^(?:(?:0|\+?84)(?:[35789]\d{8}|2\d{9})|\+(?!84)\d{8,14}|\d{8})$/u

/**
 * Số điện thoại chỉ giữ số (và dấu + ở đầu): ô điện thoại của phần mềm khác thường không nhận dấu cách, dấu chấm. Ghi hai số, ghi thêm
 * chữ hay số máy lẻ thì để nguyên.
 */
const phone = (text: string | null | undefined) => {
  const own = clean(text)
  const digits = own.replace(/[\s.-]/gu, '')
  return WHOLE_PHONE.test(digits) ? digits : own
}

/** "P. 502" là phòng, "TT. Huế" là tỉnh Thừa Thiên Huế: không phải phường, thị trấn. */
const COMMUNE = /^(?:(?:xã|phường|thị trấn|đặc khu)\s+\S|(?:p|x|tt)\s*\.\s*(?!\d{3}|huế$)\S|p\s*\d{1,2}$)/iu

/**
 * Tách địa chỉ thành hai phần như màn hình tiếp nhận: "Số nhà, đường" và "Phường/xã, tỉnh" (tỉnh không kèm chữ "Tỉnh"). Không thấy
 * phần phường, xã giữa các dấu phẩy thì trả null, dùng cả địa chỉ.
 */
export function splitAddress(address: string): { street: string; area: string } | null {
  const parts = clean(address)
    .split(',')
    .map((part) => part.trim())
    .filter(Boolean)
  const commune = parts.findLastIndex((part) => COMMUNE.test(part))
  if (commune < 0) {
    return null
  }
  const area = parts.slice(commune)
  if (area.length > 1) {
    area.push(area.pop()!.replace(/^tỉnh\s+/iu, ''))
  }
  return { street: parts.slice(0, commune).join(', '), area: area.join(', ') }
}

function addressField(id: string, label: string, value: string): CopyField {
  const split = splitAddress(value)
  if (!split) {
    return { id, label, value }
  }
  const parts = [
    { id: `${id}.street`, label: 'Số nhà, đường', value: split.street },
    { id: `${id}.area`, label: 'Phường/xã, tỉnh', value: split.area },
  ]
  return { id, label, value, parts: parts.filter((part) => part.value) }
}

/** Phiếu nháp có thể còn lựa chọn mà mẫu đã bỏ: để trống như bản in, không chép mã. */
function optionLabel(block: TemplateBlock, value: string): string {
  const options = block.options ?? []
  const label = options.find((option) => option.value === value)?.label
  const short = vietnamese(label)
  // "O (Rh+)", "O (Rh-)": bỏ phần trong ngoặc mà hai lựa chọn thành giống nhau thì đó không phải phần tiếng Anh, giữ đủ chữ như bản in.
  return options.filter((option) => vietnamese(option.label) === short).length > 1 ? clean(label) : short
}

/** Chữ của một câu trả lời, như bản in; chưa trả lời thì rỗng. */
function answerText(block: TemplateBlock, value: FormValue | null | undefined): string {
  if (value == null) {
    return ''
  }
  if (Array.isArray(value)) {
    return value
      .map((item) =>
        typeof item === 'string'
          ? optionLabel(block, item)
          : (block.columns ?? [])
              .map((column) => clean(item[column.key]))
              .filter(Boolean)
              .join(', '),
      )
      .filter(Boolean)
      .join('; ')
  }
  if (typeof value !== 'string') {
    return ''
  }
  switch (block.type) {
    case 'choice':
      return optionLabel(block, value)
    case 'date':
      return formatDate(value)
    case 'datetime':
      return formatDateTime(value)
    default:
      return clean(value)
  }
}

const YES_NO = new Set(['có', 'không', 'đồng ý', 'không đồng ý'])

/**
 * Câu hỏi mà mọi lựa chọn chỉ là Có/Không ("Không, điền thêm…" cũng vậy): chép riêng chữ "Có" sang phần mềm khác không có nghĩa. Hai lựa
 * chọn cùng là "Có" ("Có, đang điều trị", "Có, đã khỏi") thì phần sau mới là nội dung, vẫn cần chép.
 */
const isYesNo = (block: TemplateBlock) => {
  const answers = (block.options ?? []).map((option) => vietnamese(option.label).split(',')[0].toLowerCase())
  return block.type === 'choice' && answers.every((answer) => YES_NO.has(answer)) && new Set(answers).size === answers.length
}

/**
 * Câu chọn → trường "Khác, ghi rõ" của câu đó (theo dòng in của mẫu, hoặc theo tên trường). Trường luôn hiện, hay của câu Có/Không, là
 * một ô riêng.
 */
function otherFields(definition: TemplateDefinition, blocks: TemplateBlock[]): Map<string, TemplateBlock> {
  const printed = (definition.patientLines ?? []).flat()
  const others = new Map<string, TemplateBlock>()
  for (const block of blocks) {
    const names = [`${block.key}Other`, ...printed.filter((item) => item.field === block.key).map((item) => item.other)]
    const other = blocks.find((item) => names.includes(item.key) && item.visibleWhen?.field === block.key)
    if (other && block.type === 'choice' && !isYesNo(block)) {
      others.set(block.key!, other)
    }
  }
  return others
}

/** Các khối của khung chép, theo thứ tự cố định của mẫu. Ô để trống vẫn có trong `fields` với giá trị rỗng. */
export function buildCopyGroups(info: ConsentFormCopyInfo): CopyGroup[] {
  const { definition, data, patient, representative } = info
  const blocks = definition.sections
    .flatMap((section) => section.blocks)
    .filter((block) => block.key && block.type !== 'paragraph' && block.type !== 'list')
  const byKey = new Map(blocks.map((block) => [block.key!, block]))
  const others = otherFields(definition, blocks)
  const otherKeys = new Set([...others.values()].map((block) => block.key!))
  const { visible } = evaluate(definition, data)

  const text = (block: TemplateBlock): string => {
    const value = data[block.key!]
    const other = others.get(block.key!)
    if (!visible.has(block.key!)) {
      return ''
    }
    if (other && visible.has(other.key!)) {
      // Chữ ghi rõ thay cho chữ "Khác"; câu chọn nhiều thì giữ các lựa chọn kia.
      const rest = Array.isArray(value) ? (value as string[]).filter((item) => !other.visibleWhen!.in?.includes(item)) : []
      return [answerText(block, rest), answerText(other, data[other.key!])].filter(Boolean).join('; ')
    }
    const own = answerText(block, value)
    const fallback = byKey.get(block.printWhenEmpty ?? '')
    return own || !fallback ? own : answerText(fallback, data[fallback.key!])
  }

  const known = new Map<string, string>([
    ['patientCode', clean(patient.patientCode)],
    // Họ tên in hoa như bản in của phiếu và màn hình tiếp nhận.
    ['fullName', clean(patient.fullName).toLocaleUpperCase('vi')],
    ['gender', genderLabels[patient.gender]],
    ['dateOfBirth', formatDate(patient.dateOfBirth)],
    ['phoneNumber', phone(patient.phoneNumber)],
    ['citizenId', clean(patient.citizenId)],
    ['citizenIdIssueDate', info.citizenIdIssueDate ? formatDate(info.citizenIdIssueDate) : ''],
  ])
  // Máy chủ gửi chỗ ở hiện nay nếu hồ sơ có khai: mẫu không hỏi địa chỉ thường trú thì chỉ ghi là "Địa chỉ".
  if (!blocks.some((block) => roleOf(block) === 'permanentAddress')) {
    known.set('address', clean(patient.address))
  }
  const asked = new Set(['patientCode', 'fullName', 'gender', 'dateOfBirth', 'address', 'phoneNumber', 'citizenId'])
  const rest: CopyField[] = []
  const restAsked: string[] = []
  const used = new Set<string>()

  for (const block of blocks) {
    const key = block.key!
    if (otherKeys.has(key) || block.type === 'confirm' || isYesNo(block)) {
      continue
    }
    const role = roleOf(block)
    if (role && !used.has(role)) {
      used.add(role)
      const value = text(block)
      known.set(role, /phone/iu.test(role) ? phone(value) : value)
      if (visible.has(key)) {
        asked.add(role)
      }
      continue
    }
    const label = SHORT_LABELS[key] ?? vietnamese(block.label)
    const score = block.type === 'score' ? info.scores[key] : undefined
    const field = { id: OWN + key, label, value: score?.total == null ? text(block) : String(score.total) }
    rest.push(field)
    if (block.type === 'score') {
      rest.push({ id: `${OWN}${key}.level`, label: `${label} – Mức`, value: score?.total == null ? '' : clean(score.levelLabel) })
    }
    if (visible.has(key) && !field.value) {
      restAsked.push(label)
    }
  }

  const groups: CopyGroup[] = LAYOUT.map((group) => {
    const fields = group.fields
      .filter(([role]) => known.has(role))
      .map(([role, label]): CopyField => {
        const value = known.get(role)!
        return role === 'permanentAddress' || role === 'address' ? addressField(role, label, value) : { id: role, label, value }
      })
    return { id: group.id, title: group.title, fields, empty: fields.filter((f) => !f.value && asked.has(f.id)).map((f) => f.label) }
  })
  groups.push({ id: 'other', title: 'Thông tin khác trên phiếu', fields: rest, empty: restAsked })
  // Người đại diện ký thay chỉ có ở một số phiếu: để cuối cùng, không làm lệch cột của các khối trước.
  if (representative) {
    groups.push({
      id: 'representative',
      title: 'Người đại diện ký thay',
      fields: [
        { id: 'representativeName', label: 'Họ tên người đại diện', value: clean(representative.fullName).toLocaleUpperCase('vi') },
        { id: 'representativeRelationship', label: 'Quan hệ của người đại diện', value: relationshipLabels[representative.relationship] },
        { id: 'representativeCitizenId', label: 'Số CCCD người đại diện', value: clean(representative.citizenId) },
        { id: 'representativePhone', label: 'Điện thoại người đại diện', value: phone(representative.phoneNumber) },
      ],
      empty: [],
    })
  }
  return groups.filter((group) => group.fields.length > 0)
}

/** Các bước của "Chép tiếp": ô có nội dung, ô tách phần thì từng phần. */
export const copySteps = (groups: CopyGroup[]): CopyStep[] =>
  groups.flatMap((group) => group.fields.filter((field) => field.value).flatMap((field) => field.parts ?? [field]))

/** Các bước nằm trong một ô (để đánh dấu đã chép khi chép cả ô, cả khối). */
export const stepIds = (field: CopyField): string[] => (field.parts ?? [field]).map((step) => step.id)
