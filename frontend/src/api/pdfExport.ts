import { keepPreviousData, useQuery } from '@tanstack/react-query'
import { ApiError, apiBlob, apiRequest } from './http'

/** Loại phiếu xuất PDF ra thư mục: phiếu đồng thuận, hoặc phiếu nhận định ban đầu ngoại trú (quyết định 142). */
export type PdfExportKind = 'consent' | 'assessment'

const basePaths: Record<PdfExportKind, string> = {
  consent: '/api/v1/exports/pdf',
  assessment: '/api/v1/exports/assessment-pdf',
}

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

/**
 * Một phiếu hoàn tất: tên file theo quy tắc, hoặc lý do không xuất được (`problem`); thư mục con theo mã mẫu và lần xuất ra thư mục
 * gần nhất (quyết định 114).
 */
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
  /** Thư mục con (trong thư mục người dùng chọn) chứa file khi xuất: mã mẫu phiếu, các phiếu cùng mẫu chung một thư mục. */
  folder: string
  /** Lần xuất ra thư mục gần nhất; null: phiếu chưa xuất lần nào. */
  lastExportedAtUtc: string | null
  exportCount: number
  /** Nơi ghi file lần gần nhất, tính từ thư mục đã chọn: tên thư mục\mã mẫu\tên file. */
  lastExportedPath: string | null
  lastExportedByName: string | null
  /**
   * Phiếu đã gắn lượt tiếp nhận nhưng hồ sơ người bệnh chưa có mã y tế (quy tắc đặt tên cần mã, đã kết nối API thông tin người bệnh):
   * trang tự gọi lấy mã người bệnh của lượt đó trên HIS rồi tải lại danh sách (quyết định 127).
   */
  canFillPatientCode: boolean
  /** Phiếu được mở lại và ký lại sau lần xuất gần nhất (phiếu nhận định): file đã xuất là bản cũ, tính là chưa xuất. */
  exportOutdated: boolean
  /** Lúc bản đang ký được đẩy lên HIS (quyết định 206): phiếu này không cần tải tay lên HIS nữa; null: chưa lên HIS. */
  sentToHisAtUtc: string | null
}

/** Lý do chưa lấy được mã y tế từ HIS cho một phiếu (quyết định 127). */
export interface PdfPatientCodeProblem {
  formId: string
  problem: string
}

/** Kết quả lấy mã y tế từ HIS: số hồ sơ vừa điền mã, lý do của phiếu chưa lấy được; HIS không phản hồi thì máy chủ dừng tra. */
export interface PdfPatientCodeFill {
  updated: number
  problems: PdfPatientCodeProblem[]
  hisUnavailable: boolean
}

/** Số phiếu mỗi lần gửi lấy mã y tế từ HIS (máy chủ nhận tối đa 50). */
export const PATIENT_CODE_FILL_BATCH = 20

export interface PdfExportList {
  rule: string
  from: string
  to: string
  items: PdfExportItem[]
  /** Có nhiều hơn `maxItems` phiếu: chỉ trả các phiếu hoàn tất sớm nhất. */
  truncated: boolean
  maxItems: number
}

/**
 * Bộ lọc: ngày hoàn tất (YYYY-MM-DD, giờ Việt Nam; chưa chọn là hôm nay), mẫu phiếu, khoa; đã xuất ra thư mục hay chưa
 * (`'false'`: chỉ phiếu chưa xuất, `'true'`: chỉ phiếu đã xuất, bỏ trống: tất cả).
 */
export interface PdfExportFilter {
  from?: string
  to?: string
  templateId?: string
  departmentId?: string
  exported?: 'true' | 'false'
}

export const pdfExportKeys = {
  all: ['pdf-export'] as const,
  lists: () => [...pdfExportKeys.all, 'list'] as const,
  list: (kind: PdfExportKind, filter: PdfExportFilter) => [...pdfExportKeys.lists(), kind, filter] as const,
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
  list: (kind: PdfExportKind, filter: PdfExportFilter, signal?: AbortSignal) =>
    apiRequest<PdfExportList>(`${basePaths[kind]}${query(filter)}`, { signal }),
  /** PDF đã ký của một phiếu (mỗi lần tải được ghi nhật ký). */
  file: (kind: PdfExportKind, formId: string, signal?: AbortSignal) => apiBlob(`${basePaths[kind]}/${formId}`, signal),
  /**
   * Ghi nhận phiếu đã xuất ra thư mục (sau khi đã ghi file, hoặc thấy đúng file đó đã có), kèm nơi ghi tính từ thư mục đã chọn. Người
   * khác ghi nhận cùng phiếu cùng lúc (409) thì thử lại một lần: lần sau cập nhật bản ghi người kia vừa tạo.
   */
  markExported: async (kind: PdfExportKind, formId: string, path: string): Promise<void> => {
    const mark = () => apiRequest<void>(`${basePaths[kind]}/${formId}/exported`, { method: 'POST', body: { path } })
    try {
      await mark()
    } catch (error) {
      if (!(error instanceof ApiError) || error.status !== 409) {
        throw error
      }
      await mark()
    }
  },
  /** Lấy mã y tế từ HIS cho hồ sơ chưa có mã của các phiếu đã gắn lượt tiếp nhận (quyết định 127), tối đa 50 phiếu mỗi lần. */
  fillPatientCodes: (kind: PdfExportKind, formIds: string[], signal?: AbortSignal) =>
    apiRequest<PdfPatientCodeFill>(`${basePaths[kind]}/patient-codes`, { method: 'POST', body: { formIds }, signal }),
  rule: (signal?: AbortSignal) => apiRequest<PdfFileNameRule>('/api/v1/exports/pdf/rule', { signal }),
  saveRule: (rule: string) => apiRequest<PdfFileNameRule>('/api/v1/exports/pdf/rule', { method: 'PUT', body: { rule } }),
}

/** Phiếu hoàn tất theo bộ lọc kèm tên file; giữ danh sách cũ trong lúc tải bộ lọc mới. */
export function usePdfExportList(kind: PdfExportKind, filter: PdfExportFilter, enabled = true) {
  return useQuery({
    queryKey: pdfExportKeys.list(kind, filter),
    queryFn: ({ signal }) => pdfExportApi.list(kind, filter, signal),
    placeholderData: keepPreviousData,
    enabled,
  })
}

export function usePdfFileNameRule() {
  return useQuery({ queryKey: pdfExportKeys.rule(), queryFn: ({ signal }) => pdfExportApi.rule(signal) })
}
