import { keepPreviousData, useQuery } from '@tanstack/react-query'
import { apiBlob, apiRequest } from './http'

/** Một trường dùng được trong quy tắc đặt tên (quyết định 113), kèm giá trị mẫu để xem trước. */
export interface PdfFileNamePlaceholder {
  token: string
  description: string
  example: string
}

/** Quy tắc đặt tên file PDF đang dùng. */
export interface PdfFileNameRule {
  rule: string
  isDefault: boolean
  defaultRule: string
  /** Tên file mẫu của quy tắc đang dùng. */
  example: string
  placeholders: PdfFileNamePlaceholder[]
  maxLength: number
  updatedAtUtc: string | null
}

/** Một phiếu hoàn tất: tên file theo quy tắc, hoặc lý do không xuất được (`problem`). */
export interface PdfExportItem {
  formId: string
  formNo: string
  patientName: string
  patientCode: string | null
  templateCode: string
  templateName: string
  departmentName: string
  completedAtUtc: string
  encounterNo: string | null
  fileName: string | null
  /** Mã băm SHA-256 của PDF đã ký: so với file đã có trong thư mục để không xuất trùng một phiếu. */
  sha256: string | null
  problem: string | null
}

export interface PdfExportList {
  rule: string
  from: string
  to: string
  items: PdfExportItem[]
  /** Có nhiều hơn `maxItems` phiếu: chỉ trả các phiếu hoàn tất sớm nhất. */
  truncated: boolean
  maxItems: number
}

/** Bộ lọc: ngày hoàn tất (YYYY-MM-DD, giờ Việt Nam; chưa chọn là hôm nay), mẫu phiếu, khoa. */
export interface PdfExportFilter {
  from?: string
  to?: string
  templateId?: string
  departmentId?: string
}

export const pdfExportKeys = {
  all: ['pdf-export'] as const,
  lists: () => [...pdfExportKeys.all, 'list'] as const,
  list: (filter: PdfExportFilter) => [...pdfExportKeys.lists(), filter] as const,
  rule: () => [...pdfExportKeys.all, 'rule'] as const,
}

function query(filter: PdfExportFilter): string {
  const params = new URLSearchParams()
  for (const [key, value] of Object.entries(filter)) {
    if (value) {
      params.set(key, value)
    }
  }
  const text = params.toString()
  return text ? `?${text}` : ''
}

export const pdfExportApi = {
  list: (filter: PdfExportFilter, signal?: AbortSignal) => apiRequest<PdfExportList>(`/api/v1/exports/pdf${query(filter)}`, { signal }),
  /** PDF đã ký của một phiếu (mỗi lần tải được ghi nhật ký). */
  file: (formId: string, signal?: AbortSignal) => apiBlob(`/api/v1/exports/pdf/${formId}`, signal),
  rule: (signal?: AbortSignal) => apiRequest<PdfFileNameRule>('/api/v1/exports/pdf/rule', { signal }),
  saveRule: (rule: string) => apiRequest<PdfFileNameRule>('/api/v1/exports/pdf/rule', { method: 'PUT', body: { rule } }),
}

/** Phiếu hoàn tất theo bộ lọc kèm tên file; giữ danh sách cũ trong lúc tải bộ lọc mới. */
export function usePdfExportList(filter: PdfExportFilter) {
  return useQuery({
    queryKey: pdfExportKeys.list(filter),
    queryFn: ({ signal }) => pdfExportApi.list(filter, signal),
    placeholderData: keepPreviousData,
  })
}

export function usePdfFileNameRule() {
  return useQuery({ queryKey: pdfExportKeys.rule(), queryFn: ({ signal }) => pdfExportApi.rule(signal) })
}
