import { useQuery } from '@tanstack/react-query'
import type { EmrTarget } from './emr'
import { apiBlob, apiRequest } from './http'

export interface HospitalSettings {
  parentAgency: string
  name: string
  place: string
  updatedAtUtc: string | null
}

export interface HospitalSettingsInput {
  parentAgency: string
  name: string
  place: string
}

/** Logo bệnh viện đang dùng (in ở góc trên bên trái phiếu). */
export interface LogoInfo {
  contentType: 'image/png' | 'image/jpeg'
  width: number
  height: number
  updatedAtUtc: string
}

/** Giới hạn của máy chủ (LogoImage). */
export const LOGO_MAX_BYTES = 1024 * 1024

/** Cấu hình hệ thống đang có hiệu lực (màn hình 19). Không chứa bí mật. */
export interface SystemSettings {
  hospital: HospitalSettings
  logo: LogoInfo | null
  /** Tra cứu HIS trực tiếp ngay khi quét CCCD (đang tạm hoãn). */
  hisEnabled: boolean
  smartCaEnabled: boolean
  exportMaxRows: number
  retentionPolicy: string
  /** Ảnh khung chữ ký (nền thiết kế của bệnh viện quanh khung ký trên màn hình); chưa có thì null. */
  signatureFrame: LogoInfo | null
  /** Đã cấu hình API thông tin người bệnh (nút Lấy thông tin, lượt tiếp nhận, số liệu HIS của báo cáo điều dưỡng). */
  patientInfoEnabled?: boolean
}

export const settingsApi = {
  get: (signal?: AbortSignal) => apiRequest<SystemSettings>('/api/v1/settings', { signal }),
  updateHospital: (input: HospitalSettingsInput) =>
    apiRequest<SystemSettings>('/api/v1/settings/hospital', { method: 'PUT', body: input }),
  /** Ảnh PNG/JPG dạng data URL hoặc Base64. */
  uploadLogo: (image: string) => apiRequest<SystemSettings>('/api/v1/settings/logo', { method: 'PUT', body: { image } }),
  deleteLogo: () => apiRequest<SystemSettings>('/api/v1/settings/logo', { method: 'DELETE' }),
  logo: (signal?: AbortSignal) => apiBlob('/api/v1/settings/logo', signal),
  /** Ảnh khung chữ ký PNG/JPG dạng data URL hoặc Base64. */
  uploadSignatureFrame: (image: string) =>
    apiRequest<SystemSettings>('/api/v1/settings/signature-frame', { method: 'PUT', body: { image } }),
  deleteSignatureFrame: () => apiRequest<SystemSettings>('/api/v1/settings/signature-frame', { method: 'DELETE' }),
}

export const settingsKeys = {
  all: ['settings'] as const,
  encounters: ['settings', 'encounters'] as const,
  dictation: ['settings', 'dictation'] as const,
  emr: ['settings', 'emr'] as const,
  festive: ['settings', 'festive'] as const,
  assessments: ['settings', 'outpatient-assessments'] as const,
  formInheritance: ['settings', 'form-inheritance'] as const,
  signingTimes: ['settings', 'signing-times'] as const,
  examinationAlerts: ['settings', 'examination-alerts'] as const,
  nurseAlerts: ['settings', 'nurse-assessment-alerts'] as const,
  networkAccess: ['settings', 'network-access'] as const,
  remoteAccessRequests: ['settings', 'remote-access-requests'] as const,
  remoteAccessPending: ['settings', 'remote-access-requests', 'pending-count'] as const,
}

/** Kế thừa phiếu lần trước (quyết định 27): số ngày được kế thừa, 0 là tắt. */
export interface FormInheritanceSettings {
  days: number
  updatedAtUtc: string | null
}

/** Giới hạn của máy chủ (FormInheritanceService.MaxDays). */
export const FORM_INHERITANCE_MAX_DAYS = 365

export const formInheritanceApi = {
  get: (signal?: AbortSignal) => apiRequest<FormInheritanceSettings>('/api/v1/settings/form-inheritance', { signal }),
  update: (days: number) =>
    apiRequest<FormInheritanceSettings>('/api/v1/settings/form-inheritance', { method: 'PUT', body: { days } }),
}

export function useFormInheritanceSettings() {
  return useQuery({ queryKey: settingsKeys.formInheritance, queryFn: ({ signal }) => formInheritanceApi.get(signal) })
}

/** Ký sai thứ tự thời gian (quyết định 186): tắt, cảnh báo rồi người ký chịu trách nhiệm, hoặc chặn cho tới khi được duyệt. */
export type SigningOrderMode = 'Off' | 'Warn' | 'Block'

/** Hạn ký của nhân viên và thời gian lùi khi đề xuất giờ ký (quyết định 178), tính bằng phút; 0 là không giới hạn. */
export interface SigningTimeSettings {
  limitMinutes: number
  backdateMinutes: number
  /** Thứ tự thời gian các phiếu ngoại trú (quyết định 185). */
  registrationBeforeReception: SigningOrderMode
  nurseBeforeExamination: SigningOrderMode
  doctorBeforeExamination: SigningOrderMode
  updatedAtUtc: string | null
}

/** Giới hạn của máy chủ (SigningTimeSettingsService.MaxMinutes). */
export const SIGNING_TIME_MAX_MINUTES = 43200

export const signingTimeSettingsApi = {
  get: (signal?: AbortSignal) => apiRequest<SigningTimeSettings>('/api/v1/settings/signing-times', { signal }),
  update: (input: Omit<SigningTimeSettings, 'updatedAtUtc'>) =>
    apiRequest<SigningTimeSettings>('/api/v1/settings/signing-times', { method: 'PUT', body: input }),
}

export function useSigningTimeSettings() {
  return useQuery({ queryKey: settingsKeys.signingTimes, queryFn: ({ signal }) => signingTimeSettingsApi.get(signal) })
}

/** Nhắc điều dưỡng về phiếu nhận định chưa ký, chưa lập (quyết định 184). */
export interface NurseAlertValues {
  unsignedEnabled: boolean
  unsignedMinutes: number
  missingEnabled: boolean
  missingMinutes: number
  /** Lượt chưa có phiếu thì báo điều dưỡng của khoa, hoặc Trưởng khoa. */
  missingTo: 'Nurses' | 'Heads'
  start: string
  end: string
}

export interface NurseAlertSettings {
  settings: NurseAlertValues
  chatEnabled: boolean
}

export const nurseAlertSettingsApi = {
  update: (input: NurseAlertValues) =>
    apiRequest<NurseAlertSettings>('/api/v1/settings/nurse-assessment-alerts', { method: 'PUT', body: input }),
}

export function useNurseAlertSettings() {
  return useQuery({
    queryKey: settingsKeys.nurseAlerts,
    queryFn: ({ signal }) => apiRequest<NurseAlertSettings>('/api/v1/settings/nurse-assessment-alerts', { signal }),
  })
}

/** Báo bác sĩ đã khám mà chưa lập phiếu nhận định (quyết định 181). */
export interface ExaminationAlertValues {
  enabled: boolean
  /** Sau giờ khám mấy phút mà chưa có phiếu thì báo. */
  waitMinutes: number
  /** Số phút giữa hai lần hỏi HIS. */
  pollMinutes: number
  start: string
  end: string
}

export interface ExaminationAlertSettings {
  settings: ExaminationAlertValues
  /** Đã cấu hình API thông tin người bệnh nên bật được. */
  available: boolean
  chatEnabled: boolean
  lastRun: { atUtc: string; waiting: number; elapsedMs: number; succeeded: boolean } | null
  unmatchedDoctors: { code: string; name: string | null; count: number; lastAtUtc: string }[]
}

export const examinationAlertSettingsApi = {
  update: (input: Omit<ExaminationAlertValues, 'waitMinutes' | 'pollMinutes'> & { waitMinutes: number | null; pollMinutes: number | null }) =>
    apiRequest<ExaminationAlertSettings>('/api/v1/settings/examination-alerts', { method: 'PUT', body: input }),
}

export function useExaminationAlertSettings() {
  return useQuery({
    queryKey: settingsKeys.examinationAlerts,
    queryFn: ({ signal }) => apiRequest<ExaminationAlertSettings>('/api/v1/settings/examination-alerts', { signal }),
  })
}

export function useSystemSettings() {
  return useQuery({ queryKey: settingsKeys.all, queryFn: ({ signal }) => settingsApi.get(signal) })
}

/** Gắn phiếu với lượt tiếp nhận HIS khi ký hoàn tất (quyết định 25), bật/tắt ở Cấu hình hệ thống. */
export interface EncounterSettings {
  /** Đang bắt buộc chọn lượt tiếp nhận khi ký hoàn tất. */
  enabled: boolean
  /** Đã cấu hình API thông tin người bệnh nên bật được. */
  available: boolean
  updatedAtUtc: string | null
}

export const encounterSettingsApi = {
  get: (signal?: AbortSignal) => apiRequest<EncounterSettings>('/api/v1/settings/encounters', { signal }),
  update: (enabled: boolean) =>
    apiRequest<EncounterSettings>('/api/v1/settings/encounters', { method: 'PUT', body: { enabled } }),
}

export interface AssessmentSettings {
  /** Số tháng tuổi phân nhóm: nhỏ hơn số này là bệnh nhi (quyết định 141; mặc định 192). */
  pediatricMonths: number
  /** Phiếu lần trước cũ hơn số ngày này thì không điền sẵn, trừ dị ứng "Có" (quyết định 147; mặc định 365, 0 là không kế thừa). */
  inheritanceDays: number
  /** Lập sau giờ tiếp nhận quá số phút này thì phải ghi lý do (quyết định 183); 0 là không áp dụng. */
  lateMinutes?: number
  /** Lập bù được cho lượt cách nay tối đa số ngày này; 0 là không giới hạn. */
  backfillDays?: number
  updatedAtUtc: string | null
}

/** Giới hạn của máy chủ (AssessmentSettingsService). */
export const PEDIATRIC_MONTHS_MIN = 12
export const PEDIATRIC_MONTHS_MAX = 252
export const ASSESSMENT_INHERITANCE_DAYS_MAX = 3650
export const ASSESSMENT_LATE_MINUTES_MAX = 43200
export const ASSESSMENT_BACKFILL_DAYS_MAX = 365

export const assessmentSettingsApi = {
  get: (signal?: AbortSignal) => apiRequest<AssessmentSettings>('/api/v1/settings/outpatient-assessments', { signal }),
  /** Mục nào bỏ trống thì máy chủ giữ số đang đặt. */
  update: (input: { pediatricMonths: number; inheritanceDays?: number; lateMinutes?: number; backfillDays?: number }) =>
    apiRequest<AssessmentSettings>('/api/v1/settings/outpatient-assessments', { method: 'PUT', body: input }),
}

export function useAssessmentSettings() {
  return useQuery({ queryKey: settingsKeys.assessments, queryFn: ({ signal }) => assessmentSettingsApi.get(signal) })
}

export interface DictationSettings {
  /** Đang cho nhập liệu bằng giọng nói (quyết định 136; mặc định tắt). */
  enabled: boolean
  updatedAtUtc: string | null
}

export const dictationSettingsApi = {
  get: (signal?: AbortSignal) => apiRequest<DictationSettings>('/api/v1/settings/dictation', { signal }),
  update: (enabled: boolean) =>
    apiRequest<DictationSettings>('/api/v1/settings/dictation', { method: 'PUT', body: { enabled } }),
}

export interface EmrSettings {
  /** HIS đang nối tới; `null`: máy chủ chưa cấu hình. */
  target: EmrTarget | null
  /** Đang cho đẩy PDF phiếu đã ký lên HIS (quyết định 196; mặc định tắt). */
  enabled: boolean
  updatedAtUtc: string | null
  /** Tự gửi phiếu ký xong (quyết định 206; mặc định tắt, chỉ chạy khi `enabled`). */
  auto: EmrAutoSettings
  /** Những người chọn được để nhận báo lỗi. */
  people: EmrPerson[]
  /** Tình huống HIS giả lập đang diễn; `null` khi máy chủ nối HIS thật. */
  simulation: EmrSimulation | null
}

export interface EmrAutoSettings {
  enabled: boolean
  /** Ngày bắt đầu đã chọn (yyyy-MM-dd). */
  since: string | null
  /** Chỉ tự gửi phiếu ký từ lúc này: đầu ngày bắt đầu hoặc lúc bật công tắc, lấy mốc muộn hơn. `null` khi đang tắt. */
  startsAtUtc: string | null
  /** Ký xong bao nhiêu phút thì gửi (1–1440). */
  waitMinutes: number
  /** Người nhận báo lỗi (ID tài khoản). */
  alertTo: string[]
}

export interface EmrPerson {
  id: string
  fullName: string
  title: string | null
  /** Đã bật nhận thông báo trên ít nhất một thiết bị. */
  receivesNotices: boolean
}

export type EmrSimulation = 'Normal' | 'NotResponding' | 'NoPermission' | 'LostReply'

export type EmrAutoSettingsInput = Pick<EmrAutoSettings, 'enabled' | 'since' | 'waitMinutes' | 'alertTo'>

export const emrSettingsApi = {
  get: (signal?: AbortSignal) => apiRequest<EmrSettings>('/api/v1/settings/emr', { signal }),
  /**
   * Phần nào không gửi thì giữ nguyên; tắt `enabled` thì phần tự gửi luôn tắt theo. `updatedAtUtc`: lần đổi cuối mà trang đang hiện, người khác vừa
   * đổi thì máy chủ không lưu.
   */
  update: (input: { enabled: boolean } | { auto: EmrAutoSettingsInput; updatedAtUtc: string | null }) =>
    apiRequest<EmrSettings>('/api/v1/settings/emr', { method: 'PUT', body: input }),
  simulate: (simulation: EmrSimulation) =>
    apiRequest<EmrSettings>('/api/v1/settings/emr/simulation', { method: 'PUT', body: { simulation } }),
}

export function useEmrSettings() {
  return useQuery({ queryKey: settingsKeys.emr, queryFn: ({ signal }) => emrSettingsApi.get(signal) })
}

export interface FestiveOccasion {
  code: string
  name: string
  enabled: boolean
  daysBefore: number
  daysAfter: number
  /** Ngày chính và khoảng ngày của lần đang hoặc sắp tới; null khi chưa đặt ngày thành lập. */
  date: string | null
  from: string | null
  to: string | null
}

/** Giao diện theo dịp lễ, kỷ niệm (quyết định 159; mặc định tắt). */
export interface FestiveSettings {
  enabled: boolean
  foundingDate: string | null
  occasions: FestiveOccasion[]
  updatedAtUtc: string | null
}

export interface FestiveSettingsInput {
  enabled: boolean
  foundingDate: string | null
  occasions: Pick<FestiveOccasion, 'code' | 'enabled' | 'daysBefore' | 'daysAfter'>[]
}

export const festiveSettingsApi = {
  get: (signal?: AbortSignal) => apiRequest<FestiveSettings>('/api/v1/settings/festive', { signal }),
  update: (body: FestiveSettingsInput) => apiRequest<FestiveSettings>('/api/v1/settings/festive', { method: 'PUT', body }),
}

export function useFestiveSettings() {
  return useQuery({ queryKey: settingsKeys.festive, queryFn: ({ signal }) => festiveSettingsApi.get(signal) })
}

export function useDictationSettings() {
  return useQuery({ queryKey: settingsKeys.dictation, queryFn: ({ signal }) => dictationSettingsApi.get(signal) })
}

export function useEncounterSettings() {
  return useQuery({ queryKey: settingsKeys.encounters, queryFn: ({ signal }) => encounterSettingsApi.get(signal) })
}

/**
 * Truy cập theo mạng (quyết định 80): các dải địa chỉ mạng của bệnh viện; khi bật, tài khoản không có quyền dùng từ ngoài chỉ dùng
 * được trên máy có địa chỉ trong các dải này.
 */
export interface NetworkAccessSettings {
  enabled: boolean
  /** Mỗi phần tử một dải (192.168.0.0/16) hoặc một máy (10.10.5.7). */
  networks: string[]
  updatedAtUtc: string | null
  updatedBy: string | null
  /** Địa chỉ máy đang mở trang, theo máy chủ (sau reverse proxy). */
  clientAddress: string | null
  /** Địa chỉ đó thuộc các dải đã lưu. */
  clientInside: boolean
}

export interface NetworkAccessInput {
  enabled: boolean
  networks: string[]
}

export const networkAccessApi = {
  get: (signal?: AbortSignal) => apiRequest<NetworkAccessSettings>('/api/v1/settings/network-access', { signal }),
  update: (input: NetworkAccessInput) =>
    apiRequest<NetworkAccessSettings>('/api/v1/settings/network-access', { method: 'PUT', body: input }),
}

export function useNetworkAccessSettings() {
  return useQuery({ queryKey: settingsKeys.networkAccess, queryFn: ({ signal }) => networkAccessApi.get(signal) })
}

/** Yêu cầu dùng phần mềm từ ngoài mạng bệnh viện (quyết định 92). */
export type RemoteAccessStatus = 'Pending' | 'Approved' | 'Rejected' | 'Revoked' | 'Expired'

export interface RemoteAccessRequestItem {
  id: string
  /** "Họ tên (tên đăng nhập)" của người gửi. */
  requesterName: string
  /** Địa chỉ máy người gửi, máy chủ ghi lúc gửi. */
  ipAddress: string
  reason: string
  requestedAtUtc: string
  status: RemoteAccessStatus
  decidedByName: string | null
  decidedAtUtc: string | null
  decisionNote: string | null
  validUntilUtc: string | null
}

export interface RemoteAccessRequestList {
  pending: RemoteAccessRequestItem[]
  active: RemoteAccessRequestItem[]
  history: RemoteAccessRequestItem[]
}

export const remoteAccessApi = {
  /** Gửi ở trang đăng nhập (chưa đăng nhập). Máy chủ trả lời như nhau dù tên đăng nhập, mật khẩu đúng hay sai. */
  submit: (input: { userName: string; password: string; reason: string }) =>
    apiRequest<{ clientAddress: string }>('/api/v1/auth/remote-access-requests', { method: 'POST', body: input, auth: false }),
  list: (signal?: AbortSignal) => apiRequest<RemoteAccessRequestList>('/api/v1/settings/remote-access-requests', { signal }),
  pendingCount: (signal?: AbortSignal) =>
    apiRequest<{ count: number }>('/api/v1/settings/remote-access-requests/pending-count', { signal }),
  approve: (id: string, hours: number) =>
    apiRequest<RemoteAccessRequestItem>(`/api/v1/settings/remote-access-requests/${id}/approve`, { method: 'POST', body: { hours } }),
  reject: (id: string, note: string | null) =>
    apiRequest<RemoteAccessRequestItem>(`/api/v1/settings/remote-access-requests/${id}/reject`, { method: 'POST', body: { note } }),
  revoke: (id: string, note: string | null) =>
    apiRequest<RemoteAccessRequestItem>(`/api/v1/settings/remote-access-requests/${id}/revoke`, { method: 'POST', body: { note } }),
}

export function useRemoteAccessRequests() {
  return useQuery({
    queryKey: settingsKeys.remoteAccessRequests,
    queryFn: ({ signal }) => remoteAccessApi.list(signal),
    refetchInterval: 30_000,
  })
}

/** Số yêu cầu chờ duyệt, hiện trên menu Cấu hình hệ thống của quản trị. */
export function useRemoteAccessPendingCount(enabled: boolean) {
  return useQuery({
    queryKey: settingsKeys.remoteAccessPending,
    queryFn: ({ signal }) => remoteAccessApi.pendingCount(signal),
    enabled,
    refetchInterval: 60_000,
  })
}
