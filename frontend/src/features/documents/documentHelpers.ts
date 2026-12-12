import { useQueryClient } from '@tanstack/react-query'
import dayjs from 'dayjs'
import {
  documentKeys,
  documentsApi,
  type DocBox,
  type DocDetail,
  type DocEvent,
  type DocFileKind,
  type DocListItem,
  type DocPerson,
  type DocStatus,
  type DocStep,
} from '../../api/documents'
import { toBase64 } from '../meetings/meetingUpload'

/** Các ngăn của trang Trình ký văn bản; `so` là sổ văn bản đã ban hành (mọi hồ sơ tôi xem được, đã ban hành). */
export type DocTab = 'cho-toi' | 'toi-soan' | 'toi-giao' | 'trinh-toi' | 'tat-ca' | 'so'

export const DOC_TABS: Record<DocTab, { box: DocBox; status: DocStatus | null }> = {
  'cho-toi': { box: 'Todo', status: null },
  'toi-soan': { box: 'Mine', status: null },
  'toi-giao': { box: 'Assigned', status: null },
  'trinh-toi': { box: 'Signing', status: null },
  'tat-ca': { box: 'All', status: null },
  so: { box: 'All', status: 'Issued' },
}

export function parseDocTab(value: string | null): DocTab {
  return value !== null && value in DOC_TABS ? (value as DocTab) : 'cho-toi'
}

/**
 * Khoảng thời gian giữa hai mốc, để thấy hồ sơ nằm ở mỗi người bao lâu: "dưới 1 phút", "45 phút", "3 giờ 20 phút", "2 ngày 5 giờ".
 * `to` trống: tính tới lúc này.
 */
export function formatDuration(fromUtc: string, toUtc?: string | null, now: Date = new Date()): string {
  const minutes = Math.max(0, dayjs(toUtc ?? now).diff(dayjs(fromUtc), 'minute'))
  if (minutes < 1) return 'dưới 1 phút'
  if (minutes < 60) return `${minutes} phút`
  const hours = Math.floor(minutes / 60)
  if (hours < 24) return minutes % 60 === 0 ? `${hours} giờ` : `${hours} giờ ${minutes % 60} phút`
  const days = Math.floor(hours / 24)
  return hours % 24 === 0 ? `${days} ngày` : `${days} ngày ${hours % 24} giờ`
}

/**
 * Nhật ký trình ký, mốc mới nhất ở trên. Khoảng "sau mốc trước" vẫn tính với mốc liền trước
 * theo thời gian; hai mốc cùng thời điểm giữ thứ tự máy chủ đã ghi.
 */
export function newestFirst(events: DocEvent[]): { event: DocEvent; previousAtUtc: string | null }[] {
  const ordered = events
    .map((event, index) => ({ event, index, at: dayjs(event.atUtc).valueOf() }))
    .sort((a, b) => a.at - b.at || a.index - b.index)
  return ordered.map((item, i) => ({ event: item.event, previousAtUtc: i > 0 ? ordered[i - 1].event.atUtc : null })).reverse()
}

/** Các bước ký gom theo lần trình, lần mới nhất trước; trong một lần thì theo thứ tự ký. */
export function stepsByRound(steps: DocStep[]): { round: number; steps: DocStep[] }[] {
  const rounds = new Map<number, DocStep[]>()
  for (const step of steps) {
    rounds.set(step.round, [...(rounds.get(step.round) ?? []), step])
  }
  return [...rounds]
    .sort(([a], [b]) => b - a)
    .map(([round, list]) => ({ round, steps: list.sort((a, b) => a.order - b.order) }))
}

/** Sau một thao tác: lưu chi tiết hồ sơ nhận về, tải lại danh sách và số hồ sơ chờ xử lý trên menu. */
export function useDocSaved() {
  const queryClient = useQueryClient()
  return (saved?: DocDetail) => {
    if (saved) {
      queryClient.setQueryData(documentKeys.detail(saved.info.id), saved)
    }
    void queryClient.invalidateQueries({ queryKey: documentKeys.all })
  }
}

/**
 * Tải một file của hồ sơ (bản thảo, bản đã ký của một bước, bản ban hành) theo từng phần như máy chủ chia, rồi báo hoàn tất để máy chủ
 * ghép, kiểm tra nội dung đầu file và lưu mã hóa. Trả về chi tiết hồ sơ mới.
 */
export async function uploadDocFile(
  docId: string,
  file: File,
  kind: DocFileKind,
  stepId: string | null,
  onProgress?: (percent: number) => void,
): Promise<DocDetail> {
  const upload = await documentsApi.startUpload(docId, file.name.trim(), file.size, kind, stepId)
  for (let index = 0; index < upload.chunkCount; index++) {
    const start = index * upload.chunkBytes
    const content = await toBase64(file.slice(start, Math.min(start + upload.chunkBytes, file.size)))
    await documentsApi.uploadChunk(upload.uploadId, index, content)
    onProgress?.(Math.round(((index + 1) * 100) / upload.chunkCount))
  }
  return documentsApi.completeUpload(upload.uploadId)
}

/** Hồ sơ đang ở đâu: chờ người soạn nhận, đang soạn, ở người ký nào (đã chờ bao lâu, ký được mấy bước), chờ văn thư. */
export function docWhere(doc: DocListItem, now: Date = new Date()): string {
  switch (doc.status) {
    case 'Requested':
      return `${doc.drafterName} (chưa nhận việc)`
    case 'Drafting':
    case 'Returned':
      return `${doc.drafterName} (người soạn)`
    case 'InReview':
      return `${doc.currentSignerName ?? '—'}, bước ${doc.stepsDone + 1}/${doc.stepsTotal}${
        doc.waitingSinceUtc ? `, đã chờ ${formatDuration(doc.waitingSinceUtc, null, now)}` : ''
      }`
    case 'Approved':
      return 'Văn thư (chờ ghi số, ban hành)'
    default:
      return '—'
  }
}

export function personLabel(person: DocPerson): string {
  const details = [person.title, person.departmentName].filter(Boolean).join(', ')
  return details ? `${person.fullName} (${details})` : person.fullName
}
