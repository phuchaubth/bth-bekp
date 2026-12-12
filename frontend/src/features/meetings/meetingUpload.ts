import { MEETING_FILE_ACCEPTED_TEXT, MEETING_FILE_EXTENSIONS, MEETING_LIMITS, meetingsApi, type MeetingFile } from '../../api/meetings'

/** Thuộc tính `accept` của ô chọn file: chỉ hiện các loại file máy chủ nhận. */
export const MEETING_FILE_ACCEPT = MEETING_FILE_EXTENSIONS.join(',')

/**
 * Kiểm tra trước khi tải (máy chủ kiểm tra lại cả đuôi lẫn nội dung đầu file): loại file, file rỗng, tối đa 10 MB, độ dài tên.
 * Trả về câu báo như máy chủ, hoặc `null` khi hợp lệ.
 */
export function meetingFileProblem(file: Pick<File, 'name' | 'size'>): string | null {
  const name = file.name.trim()
  const dot = name.lastIndexOf('.')
  const extension = dot >= 0 ? name.slice(dot).toLowerCase() : ''
  if (!(MEETING_FILE_EXTENSIONS as readonly string[]).includes(extension)) {
    return `Chỉ nhận file ${MEETING_FILE_ACCEPTED_TEXT}.`
  }
  if (name.length > MEETING_LIMITS.fileName) {
    return `Tên file tối đa ${MEETING_LIMITS.fileName} ký tự: đổi tên file rồi chọn lại.`
  }
  if (file.size === 0) {
    return 'File rỗng.'
  }
  if (file.size > MEETING_LIMITS.fileBytes) {
    return `File tối đa ${MEETING_LIMITS.fileBytes / (1024 * 1024)} MB.`
  }
  return null
}

/** "850 KB", "2,4 MB". */
export function formatFileSize(bytes: number): string {
  if (bytes < 1024) return `${bytes} B`
  if (bytes < 1024 * 1024) return `${Math.round(bytes / 1024)} KB`
  return `${(bytes / (1024 * 1024)).toFixed(1).replace('.', ',')} MB`
}

/** Một phần của file thành Base64 (không có phần đầu "data:…;base64,"). */
export function toBase64(part: Blob): Promise<string> {
  return new Promise((resolve, reject) => {
    const reader = new FileReader()
    reader.onload = () => {
      const url = String(reader.result)
      resolve(url.slice(url.indexOf(',') + 1))
    }
    reader.onerror = () => reject(reader.error ?? new Error('Không đọc được file.'))
    reader.readAsDataURL(part)
  })
}

/**
 * Tải một file đính kèm (biên bản khi `taskId` trống, hoặc của một việc) theo từng phần như máy chủ chia (768 KB mỗi phần: IIS và
 * Kestrel giới hạn 2 MB mỗi yêu cầu), rồi báo hoàn tất để máy chủ ghép, kiểm tra nội dung đầu file và lưu mã hóa. `onProgress` nhận
 * phần trăm đã gửi.
 */
export async function uploadMeetingFile(
  meetingId: string,
  file: File,
  taskId: string | null,
  onProgress?: (percent: number) => void,
): Promise<MeetingFile> {
  const upload = await meetingsApi.startUpload(meetingId, file.name.trim(), file.size, taskId)
  for (let index = 0; index < upload.chunkCount; index++) {
    const start = index * upload.chunkBytes
    const content = await toBase64(file.slice(start, Math.min(start + upload.chunkBytes, file.size)))
    await meetingsApi.uploadChunk(upload.uploadId, index, content)
    onProgress?.(Math.round(((index + 1) * 100) / upload.chunkCount))
  }
  return meetingsApi.completeUpload(upload.uploadId)
}
