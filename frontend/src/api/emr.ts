import { keepPreviousData, useQuery } from '@tanstack/react-query'
import { apiRequest } from './http'

/** Loại tài liệu EMR của HIS (quyết định 101). */
export interface EmrDocumentType {
  id: string
  code: string
  name: string
}

/** Nút cây thư mục EMR của HIS (hồ sơ ngoại trú). `parentId` trống: nút gốc. */
export interface EmrFolder {
  id: string
  name: string
  groupName: string | null
  parentId: string | null
  level: number | null
  sortOrder: number | null
}

export interface EmrCatalog {
  documentTypes: EmrDocumentType[]
  folders: EmrFolder[]
}

/** Nơi lưu PDF đã chọn cho một mẫu phiếu (lưu kèm mã, tên như HIS trả về lúc chọn). */
export interface EmrTarget {
  documentTypeId: string
  documentTypeCode: string
  documentTypeName: string
  folderId: string
  folderName: string
  folderGroupName: string | null
  updatedAtUtc: string
}

export interface TemplateEmrMapping {
  templateId: string
  templateCode: string
  templateName: string
  templateIsActive: boolean
  target: EmrTarget | null
}

export interface SetTemplateEmrMappingInput {
  documentTypeId: string
  folderId: string
}

/** Phiếu gửi được hay thiếu gì (quyết định 111). */
export type EmrReadiness = 'Ready' | 'NoMapping' | 'NoEncounter' | 'NoPatientCode' | 'NoPdf'
/** Lần gửi gần nhất: đang gửi, đã gửi, gửi lỗi. */
export type EmrSubmissionStatus = 'Sending' | 'Sent' | 'Failed'
export type EmrSendOutcome = 'Sent' | 'AlreadySent' | 'InProgress' | 'NotReady' | 'NotFound' | 'Failed'

/** Một phiếu đã hoàn tất trong khung giờ, kèm nơi lưu EMR của mẫu và lần gửi gần nhất. */
export interface EmrQueueItem {
  formId: string
  formNo: string
  patientName: string
  patientCode: string | null
  templateCode: string
  templateName: string
  departmentName: string
  completedAtUtc: string
  encounterNo: string | null
  documentTypeName: string | null
  folderName: string | null
  readiness: EmrReadiness
  notReadyReason: string | null
  status: EmrSubmissionStatus | null
  /** Có người đang gửi (lần gửi bắt đầu chưa quá 10 phút). */
  inProgress: boolean
  sentAtUtc: string | null
  sentByName: string | null
  error: string | null
}

export interface EmrQueue {
  /** Máy chủ đã cấu hình gửi EMR. */
  enabled: boolean
  /** Máy chủ bật ký số: người gửi nhập số serial và mã PIN chứng thư số. */
  digitalSigning: boolean
  from: string
  to: string
  items: EmrQueueItem[]
  /** Có nhiều hơn `maxItems` phiếu: thu hẹp khung giờ. */
  truncated: boolean
  maxItems: number
  /** Số phiếu tối đa mỗi lần gọi gửi: giao diện chia lô. */
  maxBatch: number
}

/** Khung giờ hoàn tất phiếu (ISO 8601); không có: từ đầu ngày hôm nay đến hiện tại. */
export interface EmrQueueRange {
  from: string
  to: string
}

/** Mật khẩu HIS và mã PIN chỉ gửi kèm lần gửi này, không lưu ở đâu. */
export interface SendToEmrInput {
  formIds: string[]
  hisUsername: string
  hisPassword: string
  serial?: string
  pin?: string
}

export interface EmrSendItem {
  formId: string
  formNo: string | null
  outcome: EmrSendOutcome
  message: string
}

export interface EmrSendResult {
  hisEmployeeName: string | null
  items: EmrSendItem[]
  /** Lô dừng giữa chừng (HIS lỗi, sai mã PIN…): các phiếu sau chưa gửi. */
  stoppedReason: string | null
  /** Ô nhập gây dừng (`pin`, `serial`) để đánh dấu lỗi. */
  stoppedField: string | null
}

export const emrKeys = {
  all: ['emr'] as const,
  mappings: () => [...emrKeys.all, 'template-mappings'] as const,
  catalog: () => [...emrKeys.all, 'catalog'] as const,
  submissions: () => [...emrKeys.all, 'submissions'] as const,
  queue: (range: EmrQueueRange | null) => [...emrKeys.submissions(), range] as const,
}

export const emrApi = {
  catalog: (signal?: AbortSignal) => apiRequest<EmrCatalog>('/api/v1/emr/catalog', { signal }),
  mappings: (signal?: AbortSignal) => apiRequest<TemplateEmrMapping[]>('/api/v1/emr/template-mappings', { signal }),
  set: (templateId: string, input: SetTemplateEmrMappingInput) =>
    apiRequest<TemplateEmrMapping>(`/api/v1/emr/template-mappings/${templateId}`, { method: 'PUT', body: input }),
  clear: (templateId: string) => apiRequest<void>(`/api/v1/emr/template-mappings/${templateId}`, { method: 'DELETE' }),
  queue: (range: EmrQueueRange | null, signal?: AbortSignal) =>
    apiRequest<EmrQueue>(`/api/v1/emr/submissions${range ? `?${new URLSearchParams({ from: range.from, to: range.to })}` : ''}`, {
      signal,
    }),
  send: (input: SendToEmrInput) => apiRequest<EmrSendResult>('/api/v1/emr/submissions', { method: 'POST', body: input }),
}

export function useTemplateEmrMappings() {
  return useQuery({ queryKey: emrKeys.mappings(), queryFn: ({ signal }) => emrApi.mappings(signal) })
}

/** Phiếu hoàn tất trong khung giờ kèm trạng thái gửi EMR (quyết định 111); giữ danh sách cũ trong lúc tải khung giờ mới. */
export function useEmrQueue(range: EmrQueueRange | null) {
  return useQuery({ queryKey: emrKeys.queue(range), queryFn: ({ signal }) => emrApi.queue(range, signal), placeholderData: keepPreviousData })
}

/** Danh mục lấy trực tiếp từ HIS: chỉ tải khi mở hộp chọn, không thử lại để báo lỗi HIS ngay. */
export function useEmrCatalog(enabled: boolean) {
  return useQuery({ queryKey: emrKeys.catalog(), queryFn: ({ signal }) => emrApi.catalog(signal), enabled, retry: false, staleTime: 60_000 })
}

export interface EmrFolderTreeNode {
  value: string
  title: string
  children: EmrFolderTreeNode[]
}

/** Tên nút cây kèm nhóm (GROUPNAME) để phân biệt các nút cùng tên. */
export const emrFolderLabel = (folder: { name: string; groupName: string | null }) =>
  folder.groupName ? `${folder.name} (${folder.groupName})` : folder.name

/**
 * Dựng cây thư mục EMR từ danh sách phẳng theo `parentId`. Nút có cha không còn trong danh mục đứng ở gốc; nút nằm trong vòng
 * lặp cha–con (dữ liệu HIS lỗi) cũng được đưa lên gốc, mỗi nút chỉ xuất hiện một lần.
 */
export function buildEmrFolderTree(folders: EmrFolder[]): EmrFolderTreeNode[] {
  const byId = new Map(folders.map((f) => [f.id, f]))
  const ordered = [...folders].sort(
    (a, b) => (a.sortOrder ?? Number.MAX_SAFE_INTEGER) - (b.sortOrder ?? Number.MAX_SAFE_INTEGER) || a.name.localeCompare(b.name, 'vi'),
  )
  const children = new Map<string, EmrFolder[]>()
  for (const folder of ordered) {
    if (folder.parentId && folder.parentId !== folder.id && byId.has(folder.parentId)) {
      children.set(folder.parentId, [...(children.get(folder.parentId) ?? []), folder])
    }
  }
  const visited = new Set<string>()
  const build = (folder: EmrFolder): EmrFolderTreeNode => {
    visited.add(folder.id)
    return {
      value: folder.id,
      title: emrFolderLabel(folder),
      children: (children.get(folder.id) ?? []).filter((c) => !visited.has(c.id)).map(build),
    }
  }
  const isRoot = (f: EmrFolder) => !f.parentId || f.parentId === f.id || !byId.has(f.parentId)
  const roots = ordered.filter(isRoot).map(build)
  for (const folder of ordered) {
    if (!visited.has(folder.id)) {
      roots.push(build(folder))
    }
  }
  return roots
}
