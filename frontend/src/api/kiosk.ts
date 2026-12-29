import { useQuery } from '@tanstack/react-query'
import type { ConsentDecision, FingerPosition, KioskIdentityMethod } from './consentForms'
import type { TemplateDefinition, TemplateStatement } from './consentTemplates'
import { apiRequest } from './http'
import type { Gender } from './patients'

/** Một mẫu người bệnh tự làm trên kiosk, kèm định nghĩa để hiện câu hỏi và nội dung phiếu. */
export interface KioskTemplate {
  id: string
  code: string
  name: string
  definition: TemplateDefinition
}

/** Cấu hình màn hình kiosk: khoa của máy, các mẫu theo thứ tự làm, một ô lời xác nhận chung cho cả bộ. */
export interface KioskConfig {
  departmentName: string
  /** Có ít nhất một mẫu dùng được; chưa sẵn sàng thì mời người bệnh đến quầy. */
  ready: boolean
  templates: KioskTemplate[]
  statement: TemplateStatement | null
  /** Quét chưa được sau số giây này thì hiện nút chụp ảnh mã QR (quyết định 108); 0 là hiện ngay. */
  photoAfterSeconds?: number
  /** Điểm chỉ thay chữ ký (quyết định 130); `null` hoặc không có khi máy chủ chưa bật. */
  fingerprint?: KioskFingerprintConfig | null
}

/** Câu đồng ý lấy dấu vân tay người bệnh đọc trước khi điểm chỉ, có phiên bản để máy chủ biết người bệnh đã đồng ý câu nào. */
export interface KioskFingerprintConfig {
  consentVersion: string
  consentTitle: string
  consentParagraphs: string[]
}

/** Thông tin đọc từ mã QR trên CCCD (máy kiosk tách trường trước khi gửi). */
export interface KioskCardData {
  fullName: string
  gender: Gender
  permanentAddress: string | null
  issueDate: string | null
  oldIdNumber: string | null
}

/** Thông tin người bệnh tự khai. */
export interface KioskSelfReport {
  fullName: string
  gender: Gender
  phoneNumber: string
  permanentAddress: string
}

export interface KioskIdentityRequest {
  method: KioskIdentityMethod
  /** yyyy-MM-dd */
  dateOfBirth: string
  citizenId?: string | null
  patientCode?: string | null
  card?: KioskCardData | null
  selfReport?: KioskSelfReport | null
}

/**
 * Kết quả nhận diện cho màn hình "Đây có phải thông tin của ông/bà?". Số CCCD đã che; không có số điện thoại; nhập mã thì
 * không có địa chỉ (chỉ báo đã có).
 */
export interface KioskIdentity {
  method: KioskIdentityMethod
  foundRecord: boolean
  fullName: string
  dateOfBirth: string
  gender: Gender
  citizenIdMasked: string | null
  patientCode: string | null
  permanentAddress: string | null
  hasAddressOnFile: boolean
  hasPhoneNumber: boolean
  /** Thông tin hồ sơ còn thiếu, kiosk hỏi thêm (hiện là `phoneNumber`). */
  missingFields: string[]
  /** Nguồn tự điền đã có giá trị: câu hỏi lấy từ các nguồn này không hỏi lại. */
  prefilledSources: string[]
  /**
   * Mẫu có phiếu lần trước kế thừa được (quyết định 27): chỉ tên các câu đã trả lời, không có câu trả lời. Người bệnh chọn
   * "giữ như lần trước" thì kiosk không hỏi lại các câu này.
   */
  inherited?: KioskInheritedTemplate[]
}

export interface KioskInheritedTemplate {
  templateId: string
  keys: string[]
}

export interface KioskFormAnswers {
  templateId: string
  data: Record<string, unknown>
  decision: ConsentDecision | null
}

interface KioskSubmitBase {
  identity: KioskIdentityRequest
  phoneNumber: string | null
  forms: KioskFormAnswers[]
  statement: string
  /** Người bệnh chọn "không thay đổi so với lần trước": máy chủ lấy câu chưa trả lời lại theo phiếu lần trước. */
  keepPrevious?: boolean
}

/** Dấu vân tay điểm chỉ thay chữ ký (quyết định 130). */
export interface KioskFingerprintSubmit {
  /** Ảnh PNG xám 8 bit của máy đọc, Base64. */
  image: string
  finger: FingerPosition
  /** Phiên bản câu đồng ý người bệnh vừa bấm "Tôi đồng ý". */
  consentVersion: string
}

/** Một lần lưu gửi đúng một trong hai: ảnh chữ ký tay (`image`) hoặc dấu điểm chỉ (`fingerprint`). */
export type KioskSubmitRequest = KioskSubmitBase &
  ({ image: string; fingerprint?: never } | { fingerprint: KioskFingerprintSubmit; image?: never })

export interface KioskSubmittedForm {
  id: string
  formNo: string
  templateName: string
  decision: ConsentDecision | null
}

export interface KioskSubmitResult {
  patientName: string
  patientCode: string | null
  bundleId: string | null
  forms: KioskSubmittedForm[]
  signedAtUtc: string
}

/**
 * Kiosk chờ máy chủ tối đa 40 giây khi lấy thông tin, lưu phiếu (quyết định 129). Bình thường máy chủ trả lời trong vài giây; CSDL bị
 * khóa hay không trả lời thì máy chủ báo lỗi sau khoảng 30–35 giây, cộng thời gian tra HIS (tối đa `His__TimeoutSeconds`, mặc định 5
 * giây, giữ dưới 10 giây); qua ARR thì ARR trả 502 sau thời gian chờ của ARR (mặc định 30 giây). Quá 40 giây chưa có trả lời là
 * đường mạng giữa kiosk và máy chủ có vấn đề: thôi chờ, báo người bệnh. Yêu cầu bắt đầu bằng một lần chạm nút thì hết hạn trước lúc
 * kiosk hiện đếm ngược về trang đầu (50 giây sau lần chạm cuối); quét thẻ bằng camera không tính là chạm, nên kiosk có thể về trang
 * đầu trước.
 */
export const KIOSK_REQUEST_TIMEOUT_MS = 40_000

export const kioskApi = {
  config: (signal?: AbortSignal) => apiRequest<KioskConfig>('/api/v1/kiosk/config', { signal }),
  identify: (request: KioskIdentityRequest, signal?: AbortSignal) =>
    apiRequest<KioskIdentity>('/api/v1/kiosk/identify', {
      method: 'POST',
      body: request,
      signal,
      timeoutMs: KIOSK_REQUEST_TIMEOUT_MS,
    }),
  submit: (request: KioskSubmitRequest, signal?: AbortSignal) =>
    apiRequest<KioskSubmitResult>('/api/v1/kiosk/submit', {
      method: 'POST',
      body: request,
      signal,
      timeoutMs: KIOSK_REQUEST_TIMEOUT_MS,
    }),
}

export const kioskKeys = { config: ['kiosk', 'config'] as const, settings: ['settings', 'kiosk'] as const }

export function useKioskConfig() {
  return useQuery({ queryKey: kioskKeys.config, queryFn: ({ signal }) => kioskApi.config(signal), staleTime: 5 * 60_000 })
}

/** Một mẫu trong cấu hình kiosk, kèm lý do chưa dùng được (nếu có). */
export interface KioskTemplateSetting {
  id: string
  code: string
  name: string
  problems: string[]
}

export interface KioskSettings {
  templates: KioskTemplateSetting[]
  updatedAtUtc: string | null
  /** Số giây quét chưa được thì hiện nút chụp ảnh mã QR trên kiosk (0–60, mặc định 8). */
  photoAfterSeconds: number
}

export const kioskSettingsApi = {
  get: (signal?: AbortSignal) => apiRequest<KioskSettings>('/api/v1/settings/kiosk', { signal }),
  update: (templateIds: string[], photoAfterSeconds?: number) =>
    apiRequest<KioskSettings>('/api/v1/settings/kiosk', { method: 'PUT', body: { templateIds, photoAfterSeconds } }),
}

export function useKioskSettings() {
  return useQuery({ queryKey: kioskKeys.settings, queryFn: ({ signal }) => kioskSettingsApi.get(signal) })
}
