import { keepPreviousData, useQuery } from '@tanstack/react-query'
import type { PagedResult } from './admin'
import type { ConsentFormStatus } from './consentForms'
import { apiDownload, apiRequest } from './http'

// ---------- Xuất dữ liệu (màn hình 13) ----------

export type ExportFormat = 'Xlsx' | 'Csv'

export interface ExportColumn {
  key: string
  header: string
  group: string
  default: boolean
  sensitive: boolean
}

export interface ExportFilter {
  status?: ConsentFormStatus
  templateId?: string
  departmentId?: string
  from?: string
  to?: string
}

export interface ExportRequest {
  format: ExportFormat
  filter: ExportFilter
  columns: string[]
  includeContent: boolean
  includeSensitiveData: boolean
}

export interface ExportFilterSnapshot {
  status: ConsentFormStatus | null
  templateId: string | null
  templateCode: string | null
  templateName: string | null
  departmentId: string | null
  departmentName: string | null
  from: string | null
  to: string | null
}

export interface ExportJob {
  id: string
  requestedAtUtc: string
  requestedByUserId: string
  requestedByName: string
  format: ExportFormat
  filter: ExportFilterSnapshot
  columns: string[]
  includesContent: boolean
  includesSensitiveData: boolean
  rowCount: number
  fileName: string
  fileSizeBytes: number
  fileSha256: string
  durationMs: number
}

export const exportFormatLabels: Record<ExportFormat, string> = { Xlsx: 'Excel (.xlsx)', Csv: 'CSV (.csv)' }

export const exportsApi = {
  columns: (signal?: AbortSignal) => apiRequest<ExportColumn[]>('/api/v1/exports/consent-forms/columns', { signal }),
  exportConsentForms: (request: ExportRequest) => apiDownload('/api/v1/exports/consent-forms', request),
  history: (page: number, pageSize: number, signal?: AbortSignal) =>
    apiRequest<PagedResult<ExportJob>>(`/api/v1/exports?page=${page}&pageSize=${pageSize}`, { signal }),
}

export const exportKeys = {
  columns: ['exports', 'columns'] as const,
  history: (page: number, pageSize: number) => ['exports', 'history', page, pageSize] as const,
  allHistory: ['exports', 'history'] as const,
}

export function useExportColumns() {
  return useQuery({ queryKey: exportKeys.columns, queryFn: ({ signal }) => exportsApi.columns(signal), staleTime: Infinity })
}

export function useExportHistory(page: number, pageSize: number) {
  return useQuery({
    queryKey: exportKeys.history(page, pageSize),
    queryFn: ({ signal }) => exportsApi.history(page, pageSize, signal),
    placeholderData: keepPreviousData,
  })
}

// ---------- Báo cáo thống kê (màn hình 14) ----------

export interface ReportQuery {
  from?: string
  to?: string
  departmentId?: string
  templateId?: string
}

export interface StatusCounts {
  total: number
  draft: number
  pendingSignature: number
  completed: number
  cancelled: number
  revoked: number
}

export interface DecisionCounts {
  agreed: number
  refused: number
  refusalRate: number | null
}

export interface GroupStats {
  id: string
  code: string
  name: string
  counts: StatusCounts
  decisions: DecisionCounts
}

export interface ReportSummary {
  from: string
  to: string
  totals: StatusCounts
  decisions: DecisionCounts
  signers: { patient: number; representative: number }
  completionTime: {
    count: number
    averageMinutes: number | null
    medianMinutes: number | null
    percentile90Minutes: number | null
    upTo15Minutes: number
    upTo1Hour: number
    upTo1Day: number
    over1Day: number
  }
  byDepartment: GroupStats[]
  byTemplate: GroupStats[]
  daily: { date: string; counts: StatusCounts }[]
}

export const reportsApi = {
  summary: (query: ReportQuery, signal?: AbortSignal) => {
    const params = new URLSearchParams()
    for (const key of ['from', 'to', 'departmentId', 'templateId'] as const) {
      if (query[key]) {
        params.set(key, query[key]!)
      }
    }
    const text = params.toString()
    return apiRequest<ReportSummary>(`/api/v1/reports/summary${text ? `?${text}` : ''}`, { signal })
  },
}

export function useReportSummary(query: ReportQuery) {
  return useQuery({
    queryKey: ['reports', 'summary', query],
    queryFn: ({ signal }) => reportsApi.summary(query, signal),
    placeholderData: keepPreviousData,
  })
}

// ---------- Tổng quan (màn hình 2) ----------

export interface DashboardFormItem {
  id: string
  formNo: string
  status: ConsentFormStatus
  patientName: string
  templateCode: string
  templateName: string
  departmentName: string
  atUtc: string
}

/** Bốn số trên thẻ của một danh sách phiếu. */
export interface DashboardFormCounts {
  drafts: number
  pendingSignature: number
  completedToday: number
  revokedLast30Days: number
}

/**
 * Bốn số đếm mọi phiếu trừ giấy cam kết nhập viện nội trú (đếm riêng ở `useInpatientDashboard`, quyết định 202); phiếu chờ tôi xác
 * nhận, phiếu tôi lập và biểu đồ 14 ngày gồm cả hai.
 */
export interface Dashboard extends DashboardFormCounts {
  awaitingMyConfirmation: { total: number; items: DashboardFormItem[] }
  myOpenForms: { total: number; items: DashboardFormItem[] }
  last14Days: { date: string; created: number; completed: number }[]
}

export function useDashboard(enabled: boolean) {
  return useQuery({
    queryKey: ['dashboard'],
    queryFn: ({ signal }) => apiRequest<Dashboard>('/api/v1/dashboard', { signal }),
    enabled,
    refetchInterval: 60_000,
  })
}

/** Số giấy cam kết nhập viện nội trú (quyết định 202). Máy chủ bản cũ không có địa chỉ này: chỉ gọi khi có tính năng `inpatientForms`. */
export function useInpatientDashboard() {
  return useQuery({
    queryKey: ['dashboard', 'inpatient'],
    queryFn: ({ signal }) => apiRequest<DashboardFormCounts>('/api/v1/dashboard/inpatient', { signal }),
    refetchInterval: 60_000,
  })
}

/** Loại phiếu ngoại trú thống kê theo mốc thời gian (quyết định 180). */
export type OutpatientFormKind = 'Registration' | 'Nurse' | 'Doctor'
export type OutpatientMilestone = 'Created' | 'PatientSigned' | 'Completed'
export type TimelineDays = 1 | 7 | 30

export interface OutpatientTimeline {
  kind: OutpatientFormKind
  from: string
  to: string
  total: number
  /** `medianMinutes`: trung vị số phút từ mốc trước, mốc đầu tính từ lúc tiếp nhận. */
  steps: { milestone: OutpatientMilestone; reached: number; waiting: number; medianMinutes: number | null }[]
  medianMinutes: number | null
  maxMinutes: number | null
  /** Hạn ký (phút); 0 là không giới hạn. */
  limitMinutes: number
  overdue: number
  hours: { hour: number; created: number; completed: number }[]
  items: {
    id: string
    number: string
    receivedAt: string | null
    createdAtUtc: string
    patientSignedAtUtc: string | null
    completedAtUtc: string | null
    overdue: boolean
  }[]
}

export function useOutpatientTimeline(kind: OutpatientFormKind, days: TimelineDays) {
  return useQuery({
    queryKey: ['dashboard', 'outpatient-timeline', kind, days],
    queryFn: ({ signal }) => apiRequest<OutpatientTimeline>(`/api/v1/dashboard/outpatient-timeline?kind=${kind}&days=${days}`, { signal }),
    refetchInterval: 60_000,
  })
}

// ---------- Nhật ký hệ thống (màn hình 15) ----------

export interface AuditLogQuery {
  userId?: string
  action?: string
  entityType?: string
  entityId?: string
  fromUtc?: string
  toUtc?: string
  page: number
  pageSize: number
}

export interface AuditLogEntry {
  id: string
  occurredAtUtc: string
  action: string
  entityType: string | null
  entityId: string | null
  userId: string | null
  userName: string | null
  ipAddress: string | null
  correlationId: string | null
  details: string | null
}

export const auditApi = {
  search: (query: AuditLogQuery, signal?: AbortSignal) => {
    const params = new URLSearchParams({ page: String(query.page), pageSize: String(query.pageSize) })
    for (const key of ['userId', 'action', 'entityType', 'entityId', 'fromUtc', 'toUtc'] as const) {
      if (query[key]) {
        params.set(key, query[key]!)
      }
    }
    return apiRequest<PagedResult<AuditLogEntry>>(`/api/v1/audit-logs?${params}`, { signal })
  },
}

export function useAuditLogs(query: AuditLogQuery) {
  return useQuery({
    queryKey: ['audit-logs', query],
    queryFn: ({ signal }) => auditApi.search(query, signal),
    placeholderData: keepPreviousData,
  })
}

/** Tên tiếng Việt của các hành động audit thường gặp (hành động lạ hiển thị nguyên mã). */
export const auditActionLabels: Record<string, string> = {
  Create: 'Tạo mới',
  Update: 'Cập nhật',
  Delete: 'Xóa',
  'Auth.LoginSucceeded': 'Đăng nhập thành công',
  'Auth.LoginFailed': 'Đăng nhập thất bại',
  'Auth.LockedOut': 'Khóa tài khoản tạm thời',
  'Auth.Logout': 'Đăng xuất',
  'Auth.RefreshTokenReuseDetected': 'Phát hiện dùng lại refresh token',
  'Auth.PasswordChanged': 'Đổi mật khẩu',
  'Patients.Viewed': 'Xem hồ sơ người bệnh',
  'Patients.LookedUp': 'Tra cứu người bệnh theo CCCD',
  'Patients.Deactivated': 'Ngưng sử dụng hồ sơ người bệnh',
  'Patients.Reactivated': 'Mở lại hồ sơ người bệnh',
  'Patients.Deleted': 'Xóa hồ sơ người bệnh',
  'Patients.CodeFilledFromHis': 'Tự điền mã y tế theo lượt tiếp nhận trên HIS',
  'ConsentForms.Viewed': 'Xem phiếu',
  'ConsentForms.CopyOpened': 'Mở khung chép thông tin',
  'ConsentForms.Inherited': 'Điền sẵn theo phiếu lần trước',
  'ConsentForms.PdfViewed': 'Tải PDF phiếu',
  'ConsentForms.PdfExported': 'Xuất PDF phiếu ra thư mục',
  'OutpatientAssessments.PdfExported': 'Xuất PDF phiếu nhận định ra thư mục',
  'ConsentForms.SigningStarted': 'Mở phiên ký',
  'ConsentForms.PatientSigned': 'Người bệnh ký',
  'ConsentForms.Completed': 'Hoàn tất phiếu',
  'ConsentForms.Revoked': 'Thu hồi phiếu',
  'Exports.ConsentForms': 'Xuất dữ liệu phiếu',
  // Ghi bởi script xoa-du-lieu-chay-thu.ps1 (quyết định 52), không phải bởi người dùng trên giao diện.
  'Maintenance.TrialDataPurged': 'Xóa dữ liệu chạy thử',
  'Maintenance.Enabled': 'Bật chế độ bảo trì',
  'Maintenance.Updated': 'Sửa thông báo bảo trì',
  'Maintenance.Disabled': 'Tắt chế độ bảo trì',
  'CriticalResults.SettingsUpdated': 'Sửa thông số kết quả nguy cấp',
  'CriticalResults.LogbookPrinted': 'In sổ kết quả nguy cấp',
  // Quyết định 118: phiếu đăng ký của đơn vị gửi mẫu cận lâm sàng.
  'SampleRegistrations.Viewed': 'Xem phiếu đăng ký gửi mẫu',
  'SampleRegistrations.Printed': 'In phiếu đăng ký gửi mẫu',
  'SampleRegistrations.Exported': 'Xuất danh sách phiếu đăng ký gửi mẫu',
  // Quyết định 119: nhận mẫu theo phiếu, hủy nhận mẫu ghi nhầm, hạn nhận mẫu.
  'SampleRegistrations.Received': 'Nhận mẫu theo phiếu đăng ký',
  'SampleRegistrations.ReceiptUndone': 'Hủy nhận mẫu',
  'SampleRegistrations.SettingsUpdated': 'Sửa hạn nhận mẫu',
  // Quyết định 176: thời gian ký do nhân viên đề xuất.
  'SigningTimes.Requested': 'Đề xuất thời gian ký',
  'SigningTimes.OrderAccepted': 'Ký sai thứ tự thời gian, đã xác nhận chịu trách nhiệm',
  'SigningTimes.Approved': 'Duyệt thời gian ký',
  'SigningTimes.Rejected': 'Không duyệt thời gian ký',
  'SigningTimes.Closed': 'Đóng đề xuất thời gian ký',
}

export const auditEntityLabels: Record<string, string> = {
  User: 'Người dùng',
  HisAccount: 'Tài khoản HIS',
  UserDepartment: 'Khoa khác của người dùng',
  Role: 'Vai trò',
  Department: 'Khoa/phòng',
  Patient: 'Người bệnh',
  LegalRepresentative: 'Người đại diện',
  ConsentTemplate: 'Mẫu phiếu',
  ConsentTemplateVersion: 'Phiên bản mẫu',
  ConsentForm: 'Phiếu đồng thuận',
  SigningTimeRequest: 'Đề xuất thời gian ký',
  ConsentSignature: 'Chữ ký',
  ExportJob: 'Lần xuất dữ liệu',
  RefreshToken: 'Phiên đăng nhập',
  CriticalResult: 'Hồ sơ kết quả nguy cấp',
  CriticalNotification: 'Lần báo kết quả nguy cấp',
  CriticalTest: 'Danh mục kết quả nguy cấp',
  SampleUnit: 'Đơn vị gửi mẫu',
  SampleRegistration: 'Phiếu đăng ký gửi mẫu',
}
