import { keepPreviousData, useQuery } from '@tanstack/react-query'
import type { PagedResult } from './admin'
import type { ConsentPatientInfo, FormData, ScoreResult } from './consentForms'
import type { TemplateDefinition } from './consentTemplates'
import { apiBlob, apiRequest } from './http'

/** Phiếu sàng lọc và nhận định ban đầu ngoại trú (QT-KNGT/BM10): của điều dưỡng (quyết định 137), của bác sĩ (quyết định 165). */
export type AssessmentStatus = 'Draft' | 'Completed'
export type AssessmentKind = 'Nurse' | 'Doctor'

export interface AssessmentListItem {
  id: string
  number: string
  kind: AssessmentKind
  status: AssessmentStatus
  patientId: string
  patientName: string
  patientCode: string | null
  dateOfBirth: string
  departmentName: string
  encounterNo: string | null
  encounterReceivedAt: string | null
  createdByName: string
  createdAtUtc: string
  completedByName: string | null
  completedAtUtc: string | null
}

export interface AssessmentContext {
  /** Lập được phiếu của điều dưỡng, phiếu của bác sĩ. */
  canRecord: boolean
  canRecordDoctor: boolean
  canRead: boolean
  /** Bệnh viện đang bật gắn lượt tiếp nhận: lập phiếu phải chọn lượt tiếp nhận của người bệnh. */
  encountersRequired: boolean
}

/** Bước trước còn thiếu của lượt khám, chỉ để nhắc (quyết định 179). */
export interface AssessmentPriorStep {
  issue:
    | 'RegistrationMissing'
    | 'RegistrationUnsigned'
    | 'RegistrationUnconfirmed'
    | 'RegistrationNotAttached'
    | 'NurseMissing'
    | 'NurseUnsigned'
  /** Chỉ có khi tài khoản mở được phiếu. */
  id: string | null
  number: string | null
}

export interface AssessmentEncounter {
  encounterNo: string
  receivedAt: string
  place: string | null
  receivedBy: string | null
  /** Lượt đã có phiếu nhận định cùng loại: mã phiếu (chỉ khi tài khoản xem được phiếu đó), số phiếu và trạng thái. */
  assessmentId: string | null
  assessmentNumber: string | null
  assessmentStatus: AssessmentStatus | null
  priorSteps?: AssessmentPriorStep[]
  /** Lập lúc này là trễ: phải ghi lý do; `tooOld`: quá số ngày được lập bù (quyết định 183). */
  late?: boolean
  tooOld?: boolean
}

/**
 * found: đã tra HIS (kể cả khi không có lượt nào); disabled: bệnh viện tắt gắn lượt tiếp nhận; unavailable: không lấy được
 * từ HIS (lập phiếu kèm lý do); noPatientKey: hồ sơ chưa có mã y tế hay số CCCD.
 */
export type AssessmentEncounterStatus = 'found' | 'disabled' | 'unavailable' | 'noPatientKey'

export interface AssessmentEncounterList {
  status: AssessmentEncounterStatus
  date: string
  items: AssessmentEncounter[]
  suggestedByName: boolean
  message: string | null
  /** Khi lập phiếu không gắn lượt; có lượt thì xem `items[].priorSteps`. */
  priorSteps?: AssessmentPriorStep[]
}

export interface AssessmentInherited {
  id: string
  number: string
  completedAtUtc: string
  /** Khóa các mục đã điền sẵn theo phiếu lần trước. */
  keys: string[]
}

/** Phiếu điều dưỡng cùng lượt tiếp nhận để bác sĩ đối chiếu; mức gợi ý trống khi điều dưỡng chưa ký hoặc phiếu xếp nhóm tuổi khác. */
export interface AssessmentNurseForm {
  id: string | null
  number: string
  status: AssessmentStatus
  completedByName: string | null
  completedAtUtc: string | null
  score: number | null
  bmi: string | null
  suggestedLevel: string | null
}

export interface AssessmentDetail {
  id: string
  number: string
  kind: AssessmentKind
  status: AssessmentStatus
  definitionVersion: number
  definition: TemplateDefinition
  data: FormData
  scores: Record<string, ScoreResult>
  patient: ConsentPatientInfo
  departmentId: string
  departmentName: string
  encounterNo: string | null
  encounterReceivedAt: string | null
  encounterPlace: string | null
  encounterReceivedBy: string | null
  noEncounterReason: string | null
  /** Lý do lập trễ, lập bù (quyết định 183). */
  lateReason?: string | null
  inherited: AssessmentInherited | null
  /** Chỉ có trên phiếu bác sĩ còn nháp. */
  nurseForm: AssessmentNurseForm | null
  /** Chỉ có trên phiếu nháp. */
  priorSteps?: AssessmentPriorStep[]
  /** Căn cứ xếp nhóm bệnh nhi/người lớn của phiếu nháp (quyết định 141); phiếu đã hoàn tất thì không có. */
  ageGroup: { ageMonths: number; pediatricMonths: number } | null
  createdByName: string
  createdAtUtc: string
  updatedAtUtc: string
  completedByName: string | null
  completedByTitle: string | null
  completedAtUtc: string | null
  /** Giờ ký được duyệt (quyết định 176), in trên phiếu; `completedAtUtc` luôn là giờ thực tế. */
  approvedSigningAtUtc?: string | null
  reopenedByName: string | null
  reopenedAtUtc: string | null
  reopenReason: string | null
  hasSpecimen: boolean
  actions: { canEdit: boolean; canComplete: boolean; canReopen: boolean; canDelete: boolean }
}

export interface AssessmentQuery {
  keyword?: string
  status?: AssessmentStatus
  kind?: AssessmentKind
  departmentId?: string
  from?: string
  to?: string
  page: number
  pageSize: number
}

export interface CreateAssessmentInput {
  patientId: string
  departmentId?: string | null
  encounterNo?: string | null
  encounterDate?: string | null
  noEncounterReason?: string | null
  lateReason?: string | null
  /** Bỏ trống là phiếu điều dưỡng. */
  kind?: AssessmentKind
}

/** Chữ ký của điều dưỡng, bác sĩ khi hoàn tất: chữ ký mẫu đã lưu, hoặc ảnh ký tay (PNG, Base64). */
export type AssessmentSignature = { useSpecimen: true } | { image: string }

const base = '/api/v1/outpatient-assessments'

function toSearchParams(query: object): string {
  const params = new URLSearchParams()
  for (const [key, value] of Object.entries(query)) {
    if (value !== undefined && value !== null && value !== '') {
      params.set(key, String(value))
    }
  }
  return params.toString()
}

export const assessmentsApi = {
  context: (signal?: AbortSignal) => apiRequest<AssessmentContext>(`${base}/context`, { signal }),
  search: (query: AssessmentQuery, signal?: AbortSignal) =>
    apiRequest<PagedResult<AssessmentListItem>>(`${base}?${toSearchParams(query)}`, { signal }),
  encounters: (patientId: string, date: string | null, kind: AssessmentKind, signal?: AbortSignal) =>
    apiRequest<AssessmentEncounterList>(`${base}/encounters?${toSearchParams({ patientId, date, kind })}`, { signal }),
  get: (id: string, signal?: AbortSignal) => apiRequest<AssessmentDetail>(`${base}/${id}`, { signal }),
  create: (input: CreateAssessmentInput) => apiRequest<AssessmentDetail>(base, { method: 'POST', body: input }),
  save: (id: string, data: FormData) => apiRequest<AssessmentDetail>(`${base}/${id}`, { method: 'PUT', body: { data } }),
  complete: (id: string, data: FormData, signature: AssessmentSignature, acceptOutOfOrder?: boolean) =>
    apiRequest<AssessmentDetail>(`${base}/${id}/complete`, { method: 'POST', body: { data, ...signature, acceptOutOfOrder } }),
  reopen: (id: string, reason: string) => apiRequest<AssessmentDetail>(`${base}/${id}/reopen`, { method: 'POST', body: { reason } }),
  remove: (id: string) => apiRequest<void>(`${base}/${id}`, { method: 'DELETE' }),
  pdf: (id: string) => apiBlob(`${base}/${id}/pdf`),
}

export const assessmentKeys = {
  all: ['outpatient-assessments'] as const,
  context: ['outpatient-assessments', 'context'] as const,
  list: (query: AssessmentQuery) => ['outpatient-assessments', 'list', query] as const,
  detail: (id: string) => ['outpatient-assessments', 'detail', id] as const,
  encounters: (patientId: string, date: string | null, kind: AssessmentKind) =>
    ['outpatient-assessments', 'encounters', patientId, date, kind] as const,
}

export function useAssessmentContext() {
  return useQuery({ queryKey: assessmentKeys.context, queryFn: ({ signal }) => assessmentsApi.context(signal) })
}

export function useAssessments(query: AssessmentQuery) {
  return useQuery({
    queryKey: assessmentKeys.list(query),
    queryFn: ({ signal }) => assessmentsApi.search(query, signal),
    placeholderData: keepPreviousData,
  })
}

export function useAssessment(id: string) {
  return useQuery({ queryKey: assessmentKeys.detail(id), queryFn: ({ signal }) => assessmentsApi.get(id, signal), enabled: !!id })
}

/** Lượt tiếp nhận của người bệnh trong ngày: luôn hỏi lại máy chủ (không dùng kết quả cũ) vì lượt mới có thể vừa được tiếp nhận. */
export function useAssessmentEncounters(patientId: string, date: string | null, kind: AssessmentKind) {
  return useQuery({
    queryKey: assessmentKeys.encounters(patientId, date, kind),
    queryFn: ({ signal }) => assessmentsApi.encounters(patientId, date, kind, signal),
    enabled: !!patientId,
    staleTime: 0,
    gcTime: 0,
    retry: false,
  })
}
