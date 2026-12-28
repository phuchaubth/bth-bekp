import { keepPreviousData, useQuery } from '@tanstack/react-query'
import type { PagedResult } from './admin'
import { apiRequest } from './http'

export type Gender = 'Male' | 'Female'
export type Relationship = 'Father' | 'Mother' | 'Spouse' | 'Child' | 'Sibling' | 'Guardian' | 'Relative' | 'Other'
// Disabled: chưa kết nối HIS (tắt trong cấu hình máy chủ).
export type HisStatus = 'Found' | 'NotFound' | 'Unavailable' | 'Disabled'

export interface PatientListItem {
  id: string
  patientCode: string | null
  fullName: string
  dateOfBirth: string
  gender: Gender
  citizenIdMasked: string | null
  hisVerified: boolean
  updatedAtUtc: string
  /** Hồ sơ ngưng sử dụng (quyết định 164); null = đang dùng. */
  deactivatedAtUtc?: string | null
}

export interface Representative {
  id: string
  fullName: string
  relationship: Relationship
  citizenId: string | null
  dateOfBirth: string | null
  gender: Gender | null
  phoneNumber: string | null
  address: string | null
}

export interface PatientDetail {
  id: string
  patientCode: string | null
  fullName: string
  dateOfBirth: string
  gender: Gender
  citizenId: string | null
  oldIdNumber: string | null
  citizenIdIssueDate: string | null
  permanentAddress: string | null
  currentAddress: string | null
  phoneNumber: string | null
  ethnicity: string | null
  occupation: string | null
  nationality: string | null
  healthInsuranceNumber: string | null
  hisVerified: boolean
  hisVerifiedAtUtc: string | null
  representatives: Representative[]
  createdAtUtc: string
  updatedAtUtc: string
  /** Hồ sơ ngưng sử dụng (quyết định 164); null = đang dùng. */
  deactivatedAtUtc?: string | null
  deactivationReason?: string | null
}

export interface PatientInput {
  fullName: string
  dateOfBirth: string
  gender: Gender
  citizenId?: string | null
  oldIdNumber?: string | null
  citizenIdIssueDate?: string | null
  permanentAddress?: string | null
  currentAddress?: string | null
  phoneNumber?: string | null
  ethnicity?: string | null
  occupation?: string | null
  nationality?: string | null
  healthInsuranceNumber?: string | null
  patientCode?: string | null
}

export interface RepresentativeInput {
  fullName: string
  relationship: Relationship
  citizenId?: string | null
  dateOfBirth?: string | null
  gender?: Gender | null
  phoneNumber?: string | null
  address?: string | null
}

export interface HisPatient {
  patientCode: string
  fullName: string | null
  dateOfBirth: string | null
  coverageType: string
  healthInsuranceNumber: string | null
  healthInsuranceValidTo: string | null
  currentEncounter: {
    encounterCode: string
    admittedAtUtc: string | null
    departmentName: string | null
    clinicName: string | null
  } | null
}

export interface PatientLookupResult {
  existingPatient: PatientDetail | null
  hisStatus: HisStatus
  hisPatient: HisPatient | null
}

/** Thông tin hành chính lấy từ API thông tin người bệnh của bệnh viện (trường nào thiếu thì null). */
export interface SourcePatient {
  patientCode: string | null
  fullName: string | null
  dateOfBirth: string | null
  gender: Gender | null
  citizenId: string | null
  phoneNumber: string | null
  permanentAddress: string | null
  currentAddress: string | null
  ethnicity: string | null
  occupation: string | null
  nationality: string | null
  healthInsuranceNumber: string | null
  /** Ngày cấp CCCD (yyyy-MM-dd). */
  citizenIdIssueDate?: string | null
  /** Số CMND cũ. */
  oldIdNumber?: string | null
}

export interface PatientSourceLookupResult {
  status: HisStatus
  patient: SourcePatient | null
  existingPatient: PatientDetail | null
}

export type PatientSourceQuery = { patientCode: string } | { citizenId: string }

export interface PatientQuery {
  keyword?: string
  /** Kèm hồ sơ ngưng sử dụng; máy chủ chỉ nhận với người có quyền ngưng, xóa hồ sơ. */
  includeInactive?: boolean
  page: number
  pageSize: number
}

export const patientsApi = {
  search: (query: PatientQuery, signal?: AbortSignal) => {
    const params = new URLSearchParams({ page: String(query.page), pageSize: String(query.pageSize) })
    if (query.keyword) {
      params.set('keyword', query.keyword)
    }
    if (query.includeInactive) {
      params.set('includeInactive', 'true')
    }
    return apiRequest<PagedResult<PatientListItem>>(`/api/v1/patients?${params}`, { signal })
  },
  get: (id: string, signal?: AbortSignal) => apiRequest<PatientDetail>(`/api/v1/patients/${id}`, { signal }),
  // Số CCCD gửi trong body (không đưa vào URL để tránh lộ qua log/lịch sử trình duyệt).
  lookup: (citizenId: string) =>
    apiRequest<PatientLookupResult>('/api/v1/patients/lookup', { method: 'POST', body: { citizenId } }),
  // Mã người bệnh/CCCD gửi trong body (không đưa vào URL).
  lookupSource: (query: PatientSourceQuery) =>
    apiRequest<PatientSourceLookupResult>('/api/v1/patients/lookup-source', { method: 'POST', body: query }),
  create: (input: PatientInput) => apiRequest<PatientDetail>('/api/v1/patients', { method: 'POST', body: input }),
  update: (id: string, input: PatientInput) =>
    apiRequest<PatientDetail>(`/api/v1/patients/${id}`, { method: 'PUT', body: input }),
  deactivate: (id: string, reason: string) =>
    apiRequest<PatientDetail>(`/api/v1/patients/${id}/deactivate`, { method: 'POST', body: { reason } }),
  reactivate: (id: string) => apiRequest<PatientDetail>(`/api/v1/patients/${id}/reactivate`, { method: 'POST' }),
  remove: (id: string, reason: string) =>
    apiRequest<void>(`/api/v1/patients/${id}/delete`, { method: 'POST', body: { reason } }),
  addRepresentative: (id: string, input: RepresentativeInput) =>
    apiRequest<PatientDetail>(`/api/v1/patients/${id}/representatives`, { method: 'POST', body: input }),
  updateRepresentative: (id: string, representativeId: string, input: RepresentativeInput) =>
    apiRequest<PatientDetail>(`/api/v1/patients/${id}/representatives/${representativeId}`, { method: 'PUT', body: input }),
  removeRepresentative: (id: string, representativeId: string) =>
    apiRequest<PatientDetail>(`/api/v1/patients/${id}/representatives/${representativeId}`, { method: 'DELETE' }),
}

export const patientKeys = {
  all: ['patients'] as const,
  list: (query: PatientQuery) => ['patients', 'list', query] as const,
  detail: (id: string) => ['patients', 'detail', id] as const,
}

export function usePatients(query: PatientQuery) {
  return useQuery({
    queryKey: patientKeys.list(query),
    queryFn: ({ signal }) => patientsApi.search(query, signal),
    placeholderData: keepPreviousData,
  })
}

export function usePatient(id: string, enabled = true) {
  return useQuery({
    queryKey: patientKeys.detail(id),
    queryFn: ({ signal }) => patientsApi.get(id, signal),
    enabled: enabled && id !== '',
  })
}
