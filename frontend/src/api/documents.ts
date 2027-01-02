import { keepPreviousData, useQuery } from '@tanstack/react-query'
import { apiGetFile, apiRequest } from './http'

/**
 * Trình ký văn bản (quyết định 93): lãnh đạo giao nhân viên soạn (có hạn) hoặc nhân viên tự lập hồ sơ; người soạn đính kèm bản thảo, chọn
 * lần lượt người ký và trình; từng người ký Đồng ý hoặc Trả lại (ghi ý kiến), đính kèm bản đã ký; bị trả lại thì sửa và trình lại (lần
 * trình 2, 3…); ký đủ thì văn thư ghi số, ngày, đính kèm bản đóng dấu và ban hành. Mỗi thao tác là một mốc thời gian trong nhật ký.
 */
export type DocType = 'Proposal' | 'Plan' | 'Decision' | 'OfficialLetter' | 'Report' | 'Notice' | 'Other'
export type DocStatus = 'Requested' | 'Drafting' | 'InReview' | 'Returned' | 'Approved' | 'Issued' | 'Cancelled'
export type DocStepStatus = 'Waiting' | 'Current' | 'Approved' | 'Returned' | 'Skipped'
export type DocFileKind = 'Draft' | 'Signed' | 'Issued'
export type DocBox = 'Todo' | 'Mine' | 'Assigned' | 'Signing' | 'All'
export type DocEventKind =
  | 'Assigned'
  | 'Created'
  | 'Accepted'
  | 'Edited'
  | 'Submitted'
  | 'StepApproved'
  | 'StepReturned'
  | 'Completed'
  | 'Withdrawn'
  | 'Issued'
  | 'Cancelled'
  | 'FileAdded'
  | 'FileRemoved'

export const DOC_TYPE_LABELS: Record<DocType, string> = {
  Proposal: 'Tờ trình',
  Plan: 'Kế hoạch',
  Decision: 'Quyết định',
  OfficialLetter: 'Công văn',
  Report: 'Báo cáo',
  Notice: 'Thông báo',
  Other: 'Khác',
}

export const DOC_STATUS_LABELS: Record<DocStatus, string> = {
  Requested: 'Chờ nhận việc',
  Drafting: 'Đang soạn',
  InReview: 'Đang trình ký',
  Returned: 'Bị trả lại',
  Approved: 'Đã ký duyệt, chờ ban hành',
  Issued: 'Đã ban hành',
  Cancelled: 'Đã hủy',
}

export const DOC_STATUS_COLORS: Record<DocStatus, string> = {
  Requested: 'gold',
  Drafting: 'blue',
  InReview: 'processing',
  Returned: 'volcano',
  Approved: 'cyan',
  Issued: 'success',
  Cancelled: 'default',
}

export const DOC_STEP_STATUS_LABELS: Record<DocStepStatus, string> = {
  Waiting: 'Chờ tới lượt',
  Current: 'Đang chờ ký',
  Approved: 'Đã đồng ý',
  Returned: 'Trả lại',
  Skipped: 'Chưa tới lượt (lần trình đã dừng)',
}

export const DOC_FILE_KIND_LABELS: Record<DocFileKind, string> = {
  Draft: 'Bản thảo',
  Signed: 'Bản đã ký',
  Issued: 'Bản ban hành',
}

export const DOC_EVENT_LABELS: Record<DocEventKind, string> = {
  Assigned: 'Giao soạn văn bản',
  Created: 'Lập hồ sơ trình ký',
  Accepted: 'Nhận việc soạn',
  Edited: 'Sửa thông tin hồ sơ',
  Submitted: 'Trình ký',
  StepApproved: 'Đồng ý',
  StepReturned: 'Trả lại',
  Completed: 'Đã ký duyệt đủ',
  Withdrawn: 'Rút hồ sơ đang trình',
  Issued: 'Ban hành',
  Cancelled: 'Hủy hồ sơ',
  FileAdded: 'Đính kèm file',
  FileRemoved: 'Bỏ file',
}

/** Giới hạn như máy chủ. */
export const DOC_LIMITS = { title: 500, summary: 2000, note: 1000, number: 50, signers: 10, files: 60 } as const

export interface DocListItem {
  id: string
  code: string
  title: string
  docType: DocType
  status: DocStatus
  /** Lần trình gần nhất (0: chưa trình). */
  round: number
  drafterName: string
  requestedByName: string | null
  departmentName: string | null
  dueDate: string | null
  isOverdue: boolean
  currentSignerName: string | null
  stepsDone: number
  stepsTotal: number
  createdAtUtc: string
  submittedAtUtc: string | null
  /** Lúc người đang giữ lượt ký nhận hồ sơ. */
  waitingSinceUtc: string | null
  approvedAtUtc: string | null
  issuedAtUtc: string | null
  issuedNumber: string | null
  issuedDate: string | null
  /** Hồ sơ đang chờ tôi xử lý. */
  needsMe: boolean
}

export interface DocStep {
  id: string
  round: number
  order: number
  signerUserId: string
  signerName: string
  signerTitle: string | null
  status: DocStepStatus
  receivedAtUtc: string | null
  decidedAtUtc: string | null
  comment: string | null
  /** Tôi được đính kèm bản đã ký vào bước này. */
  canAttach: boolean
}

export interface DocFile {
  id: string
  kind: DocFileKind
  round: number
  stepId: string | null
  fileName: string
  sizeBytes: number
  uploadedByName: string
  uploadedAtUtc: string
  canRemove: boolean
}

export interface DocEvent {
  kind: DocEventKind
  round: number
  note: string | null
  byName: string
  atUtc: string
}

export interface DocCapabilities {
  accept: boolean
  edit: boolean
  editDueDate: boolean
  addDraft: boolean
  submit: boolean
  withdraw: boolean
  decide: boolean
  addIssued: boolean
  issue: boolean
  cancel: boolean
}

export interface DocDetail {
  info: DocListItem
  summary: string | null
  drafterUserId: string
  requestedByUserId: string | null
  acceptedAtUtc: string | null
  firstSubmittedAtUtc: string | null
  issuedByName: string | null
  cancelledAtUtc: string | null
  cancelledByName: string | null
  cancelReason: string | null
  steps: DocStep[]
  files: DocFile[]
  events: DocEvent[]
  can: DocCapabilities
}

export interface DocSummary {
  todo: number
  canAssign: boolean
  canIssue: boolean
  canSeeAll: boolean
}

export interface DocPerson {
  userId: string
  fullName: string
  userName: string
  title: string | null
  departmentId: string | null
  departmentName: string | null
}

export interface SaveDocInput {
  title: string
  docType: DocType
  summary: string | null
  dueDate: string | null
  /** Trống: tự soạn; có: giao người đó soạn. */
  drafterUserId?: string | null
}

export interface DocUpload {
  uploadId: string
  chunkBytes: number
  chunkCount: number
}

const base = '/api/v1/documents'

function params(values: Record<string, string | undefined | null>): string {
  const search = new URLSearchParams()
  for (const [key, value] of Object.entries(values)) {
    if (value) search.set(key, value)
  }
  const text = search.toString()
  return text ? `?${text}` : ''
}

const post = <T>(path: string, body?: unknown) => apiRequest<T>(`${base}${path}`, { method: 'POST', body })

export const documentsApi = {
  summary: (signal?: AbortSignal) => apiRequest<DocSummary>(`${base}/summary`, { signal }),
  list: (box: DocBox, status: DocStatus | null, text: string, signal?: AbortSignal) =>
    apiRequest<DocListItem[]>(`${base}${params({ box, status, text })}`, { signal }),
  people: (text: string, signal?: AbortSignal) => apiRequest<DocPerson[]>(`${base}/people${params({ text })}`, { signal }),
  get: (id: string, signal?: AbortSignal) => apiRequest<DocDetail>(`${base}/${id}`, { signal }),
  create: (input: SaveDocInput) => post<DocDetail>('', input),
  edit: (id: string, input: SaveDocInput) => apiRequest<DocDetail>(`${base}/${id}`, { method: 'PUT', body: input }),
  accept: (id: string) => post<DocDetail>(`/${id}/accept`),
  submit: (id: string, signerUserIds: string[], note: string | null) => post<DocDetail>(`/${id}/submit`, { signerUserIds, note }),
  approve: (id: string, note: string | null) => post<DocDetail>(`/${id}/approve`, { note }),
  return: (id: string, note: string | null) => post<DocDetail>(`/${id}/return`, { note }),
  withdraw: (id: string, note: string | null) => post<DocDetail>(`/${id}/withdraw`, { note }),
  cancel: (id: string, note: string | null) => post<DocDetail>(`/${id}/cancel`, { note }),
  issue: (id: string, number: string, issuedDate: string) => post<DocDetail>(`/${id}/issue`, { number, issuedDate }),
  startUpload: (id: string, fileName: string, size: number, kind: DocFileKind, stepId: string | null) =>
    post<DocUpload>(`/${id}/uploads`, { fileName, size, kind, stepId }),
  /** Một phần của file, mã hóa Base64 (mỗi phần dưới 1 MB: máy chủ web giới hạn 2 MB mỗi yêu cầu). */
  uploadChunk: (uploadId: string, index: number, content: string) =>
    apiRequest<DocUpload>(`${base}/uploads/${uploadId}/chunks/${index}`, { method: 'PUT', body: { content } }),
  completeUpload: (uploadId: string) => post<DocDetail>(`/uploads/${uploadId}/complete`),
  downloadFile: (fileId: string) => apiGetFile(`${base}/files/${fileId}`),
  deleteFile: (fileId: string) => apiRequest<DocDetail>(`${base}/files/${fileId}`, { method: 'DELETE' }),
}

export const documentKeys = {
  all: ['documents'] as const,
  summary: ['documents', 'summary'] as const,
  list: (box: DocBox, status: DocStatus | null, text: string) => ['documents', 'list', box, status, text] as const,
  people: (text: string) => ['documents', 'people', text] as const,
  detail: (id: string) => ['documents', 'detail', id] as const,
}

/** Số hồ sơ chờ xử lý cập nhật mỗi phút để số trên menu theo kịp hồ sơ mới trình tới. */
export const DOC_SUMMARY_REFRESH_MS = 60_000

export function useDocSummary(enabled: boolean) {
  return useQuery({
    queryKey: documentKeys.summary,
    queryFn: ({ signal }) => documentsApi.summary(signal),
    enabled,
    refetchInterval: DOC_SUMMARY_REFRESH_MS,
  })
}

export function useDocList(box: DocBox, status: DocStatus | null, text: string, enabled = true) {
  return useQuery({
    queryKey: documentKeys.list(box, status, text),
    queryFn: ({ signal }) => documentsApi.list(box, status, text, signal),
    enabled,
    placeholderData: keepPreviousData,
  })
}

export function useDoc(id: string) {
  return useQuery({ queryKey: documentKeys.detail(id), queryFn: ({ signal }) => documentsApi.get(id, signal), enabled: id !== '' })
}

export function useDocPeople(text: string, enabled: boolean) {
  return useQuery({
    queryKey: documentKeys.people(text),
    queryFn: ({ signal }) => documentsApi.people(text, signal),
    enabled,
    placeholderData: keepPreviousData,
  })
}
