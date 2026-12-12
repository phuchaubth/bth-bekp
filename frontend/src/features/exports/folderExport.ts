import { errorMessage } from '../../utils/formErrors'

/**
 * Ghi PDF phiếu đã ký vào một thư mục trên máy người dùng (quyết định 113) bằng File System Access API: chỉ Chrome, Edge trên máy tính
 * có hàm chọn thư mục để ghi, và chỉ trên trang https. Không bao giờ ghi đè file đã có: phiếu đã có trong thư mục (cùng nội dung) thì
 * bỏ qua; tên đã có file khác thì thêm _2, _3… trước đuôi .pdf. Nhờ vậy xuất lại cùng khoảng ngày nhiều lần không sinh file trùng.
 */

interface DirectoryPickerWindow {
  showDirectoryPicker?: (options?: { id?: string; mode?: 'read' | 'readwrite' }) => Promise<FileSystemDirectoryHandle>
}

/** Trình duyệt chọn được thư mục để ghi file (Chrome, Edge trên máy tính, trang https). */
export function canPickFolder(): boolean {
  return window.isSecureContext === true && typeof (window as DirectoryPickerWindow).showDirectoryPicker === 'function'
}

/** Hộp chọn thư mục của trình duyệt (nhớ thư mục chọn lần trước). Người dùng đóng hộp: lỗi `AbortError`. */
export function pickFolder(): Promise<FileSystemDirectoryHandle> {
  const picker = window as DirectoryPickerWindow
  if (!picker.showDirectoryPicker) {
    return Promise.reject(new Error('Trình duyệt không chọn được thư mục.'))
  }
  return picker.showDirectoryPicker({ id: 'xuat-pdf-phieu', mode: 'readwrite' })
}

export const isAbort = (error: unknown) => error instanceof DOMException && error.name === 'AbortError'

/** Một phiếu cần ghi: tên file theo quy tắc và mã băm SHA-256 của PDF đã ký. */
export interface FolderExportJob {
  formId: string
  fileName: string
  sha256: string
}

/** `written`: đã ghi file mới. `exists`: thư mục đã có file của phiếu này (cùng nội dung), không ghi lại. `failed`: lỗi. */
export type FolderExportOutcome = 'written' | 'exists' | 'failed'

export interface FolderExportResult {
  formId: string
  outcome: FolderExportOutcome
  /** Tên file đã ghi hoặc đã có trong thư mục. */
  fileName: string | null
  message: string | null
}

export interface FolderExportRun {
  results: FolderExportResult[]
  /** Dừng giữa chừng vì không ghi được vào thư mục nữa (ví dụ bị thu hồi quyền); null: chạy hết hoặc người dùng bấm dừng. */
  stoppedReason: string | null
}

/** Số tên thử tối đa cho một phiếu (tên theo quy tắc, rồi _2 … _100). */
export const MaxCandidates = 100

/** Mã băm SHA-256 (chữ thường) của nội dung file. */
export async function sha256Hex(data: Blob): Promise<string> {
  const digest = await crypto.subtle.digest('SHA-256', await data.arrayBuffer())
  return [...new Uint8Array(digest)].map((b) => b.toString(16).padStart(2, '0')).join('')
}

/** Tên thứ `n` của một file: 1 là tên theo quy tắc, sau đó thêm _2, _3… trước đuôi .pdf. */
export function candidateName(fileName: string, n: number): string {
  if (n === 1) {
    return fileName
  }
  const end = fileName.toLowerCase().endsWith('.pdf') ? fileName.length - 4 : fileName.length
  return `${fileName.slice(0, end)}_${n}${fileName.slice(end)}`
}

/** Lỗi khiến mọi phiếu sau cũng không ghi được: dừng cả lượt. */
const isFatal = (error: unknown) => error instanceof DOMException && (error.name === 'NotAllowedError' || error.name === 'SecurityError')

function describeError(error: unknown): string {
  if (error instanceof DOMException) {
    switch (error.name) {
      case 'NotAllowedError':
      case 'SecurityError':
        return 'Trình duyệt không cho ghi vào thư mục này (chưa cấp hoặc đã thu hồi quyền). Chọn lại thư mục rồi xuất tiếp.'
      case 'QuotaExceededError':
        return 'Ổ đĩa không còn đủ chỗ trống.'
      case 'TypeMismatchError':
        return 'Trong thư mục có thư mục con trùng tên file.'
      case 'NoModificationAllowedError':
        return 'File đang được chương trình khác mở hoặc chỉ cho đọc.'
    }
  }
  return errorMessage(error)
}

/** Mã băm của file đã có trong thư mục; null: chưa có file tên này. */
async function existingHash(folder: FileSystemDirectoryHandle, name: string, hash: (data: Blob) => Promise<string>): Promise<string | null> {
  let handle: FileSystemFileHandle
  try {
    handle = await folder.getFileHandle(name)
  } catch (error) {
    if (error instanceof DOMException && error.name === 'NotFoundError') {
      return null
    }
    throw error
  }
  return hash(await handle.getFile())
}

async function writeFile(folder: FileSystemDirectoryHandle, name: string, content: Blob): Promise<void> {
  const handle = await folder.getFileHandle(name, { create: true })
  const writable = await handle.createWritable()
  try {
    await writable.write(content)
    await writable.close()
  } catch (error) {
    await writable.abort().catch(() => undefined)
    throw error
  }
}

async function exportOne(
  folder: FileSystemDirectoryHandle,
  job: FolderExportJob,
  known: Map<string, string>,
  download: (formId: string) => Promise<Blob>,
  hash: (data: Blob) => Promise<string>,
): Promise<FolderExportResult> {
  const result = (outcome: FolderExportOutcome, fileName: string | null, message: string | null = null): FolderExportResult => ({
    formId: job.formId,
    outcome,
    fileName,
    message,
  })
  for (let n = 1; n <= MaxCandidates; n++) {
    const name = candidateName(job.fileName, n)
    // Tên file trên Windows không phân biệt hoa thường.
    const key = name.toLocaleLowerCase('vi')
    const current = known.has(key) ? (known.get(key) ?? null) : await existingHash(folder, name, hash)
    if (current === job.sha256) {
      known.set(key, current)
      return result('exists', name)
    }
    if (current !== null) {
      known.set(key, current)
      continue
    }
    const content = await download(job.formId)
    if ((await hash(content)) !== job.sha256) {
      return result('failed', null, 'File tải về không khớp mã băm của PDF đã ký. Hãy báo quản trị hệ thống.')
    }
    await writeFile(folder, name, content)
    known.set(key, job.sha256)
    return result('written', name, n > 1 ? `Thư mục đã có file khác tên ${job.fileName}: ghi thành ${name}.` : null)
  }
  return result('failed', null, `Thư mục đã có ${MaxCandidates} file khác cùng tên ${job.fileName}.`)
}

/**
 * Ghi lần lượt từng phiếu vào thư mục: tìm tên trống (hoặc file đã có của chính phiếu đó, so bằng mã băm), tải PDF đã ký, kiểm tra
 * mã băm rồi ghi. `onResult` báo kết quả từng phiếu ngay khi xong; `shouldStop` được hỏi trước mỗi phiếu (người dùng bấm dừng).
 */
export async function exportToFolder(
  folder: FileSystemDirectoryHandle,
  jobs: readonly FolderExportJob[],
  download: (formId: string) => Promise<Blob>,
  onResult: (result: FolderExportResult) => void,
  shouldStop: () => boolean = () => false,
  hash: (data: Blob) => Promise<string> = sha256Hex,
): Promise<FolderExportRun> {
  // Tên file (chữ thường) → mã băm nội dung, của các file đã gặp trong lượt này: không đọc lại file vừa ghi.
  const known = new Map<string, string>()
  const results: FolderExportResult[] = []
  for (const job of jobs) {
    if (shouldStop()) {
      break
    }
    let result: FolderExportResult
    try {
      result = await exportOne(folder, job, known, download, hash)
    } catch (error) {
      result = { formId: job.formId, outcome: 'failed', fileName: null, message: describeError(error) }
      if (isFatal(error)) {
        results.push(result)
        onResult(result)
        return { results, stoppedReason: result.message }
      }
    }
    results.push(result)
    onResult(result)
  }
  return { results, stoppedReason: null }
}
