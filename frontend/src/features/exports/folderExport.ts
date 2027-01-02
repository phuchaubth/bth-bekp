import { errorMessage } from '../../utils/formErrors'

/**
 * Ghi PDF phiếu đã ký vào một thư mục trên máy người dùng (quyết định 113) bằng File System Access API: chỉ Chrome, Edge trên máy tính
 * có hàm chọn thư mục để ghi, và chỉ trên trang https. Mỗi mẫu phiếu một thư mục con đặt tên theo mã mẫu, chưa có thì tự tạo; các phiếu
 * cùng mẫu chung thư mục đó (quyết định 114). Không bao giờ ghi đè file đã có: phiếu đã có file trong thư mục con thì bỏ qua; tên đã có
 * file khác thì thêm _2, _3… trước đuôi .pdf. Nhờ vậy xuất lại cùng khoảng ngày nhiều lần không sinh file trùng. Ghi xong (hoặc thấy
 * file của phiếu đã có) thì báo máy chủ ghi nhận phiếu đã xuất, kèm nơi ghi. PDF tải về có watermark người xuất, thời điểm xuất
 * (quyết định 115) nên mỗi lần xuất khác nội dung: file của phiếu nhận ra bằng mã băm PDF đã ký ghi trong file (`pdfIdentity`).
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

/** Một phiếu cần ghi: thư mục con (mã mẫu), tên file theo quy tắc và mã băm SHA-256 của PDF đã ký. */
export interface FolderExportJob {
  formId: string
  folder: string
  fileName: string
  sha256: string
}

/**
 * `written`: đã ghi file mới. `exists`: thư mục đã có file của phiếu này (cùng nội dung), không ghi lại. Cả hai đã được máy chủ ghi
 * nhận là đã xuất. `failed`: lỗi (kể cả khi đã có file nhưng máy chủ chưa ghi nhận được).
 */
export type FolderExportOutcome = 'written' | 'exists' | 'failed'

export interface FolderExportResult {
  formId: string
  outcome: FolderExportOutcome
  /** Thư mục con chứa file (mã mẫu). */
  folder: string
  /** Tên file đã ghi hoặc đã có trong thư mục con. */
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
  return hexDigest(await data.arrayBuffer())
}

async function hexDigest(bytes: ArrayBuffer): Promise<string> {
  const digest = await crypto.subtle.digest('SHA-256', bytes)
  return [...new Uint8Array(digest)].map((b) => b.toString(16).padStart(2, '0')).join('')
}

/** Mã băm PDF đã ký mà máy chủ ghi vào thông tin file khi đóng watermark (quyết định 115), dạng chữ, không nén. */
const signedHashMarker = /\/ConsentSignedPdfSha256\s*\(([0-9a-fA-F]{64})\)/g

/**
 * Mã nhận dạng PDF của một phiếu, để so với `sha256` của phiếu: PDF có watermark (quyết định 115) khác nội dung PDF đã ký nhưng mang
 * mã băm của PDF đã ký trong thông tin file (lấy giá trị cuối nếu có nhiều); file không có (xuất trước quyết định 115, chưa có
 * watermark) thì là mã băm SHA-256 của cả file, cũng bằng mã băm PDF đã ký.
 */
export async function pdfIdentity(data: Blob): Promise<string> {
  const bytes = await data.arrayBuffer()
  let marked: string | null = null
  for (const match of new TextDecoder('latin1').decode(bytes).matchAll(signedHashMarker)) {
    marked = match[1]
  }
  return marked ? marked.toLowerCase() : hexDigest(bytes)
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
        return 'Trong thư mục có một thư mục và một file trùng tên.'
      case 'NoModificationAllowedError':
        return 'File đang được chương trình khác mở hoặc chỉ cho đọc.'
    }
  }
  return errorMessage(error)
}

/** Mã nhận dạng của file đã có trong thư mục; null: chưa có file tên này. */
async function existingIdentity(
  folder: FileSystemDirectoryHandle,
  name: string,
  identify: (data: Blob) => Promise<string>,
): Promise<string | null> {
  let handle: FileSystemFileHandle
  try {
    handle = await folder.getFileHandle(name)
  } catch (error) {
    if (error instanceof DOMException && error.name === 'NotFoundError') {
      return null
    }
    throw error
  }
  return identify(await handle.getFile())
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

/** Những gì một lượt xuất nhớ để không mở lại: thư mục con đã mở, mã nhận dạng các file đã gặp. */
interface ExportSession {
  root: FileSystemDirectoryHandle
  /** Mã mẫu (chữ thường) → thư mục con. */
  folders: Map<string, FileSystemDirectoryHandle>
  /** `thư mục\tên file` (chữ thường) → mã nhận dạng file (mã băm PDF đã ký của phiếu): không đọc lại file vừa ghi. */
  known: Map<string, string>
  download: (formId: string) => Promise<Blob>
  mark: (formId: string, path: string) => Promise<void>
  identify: (data: Blob) => Promise<string>
}

/** Thư mục con của một mẫu trong thư mục đã chọn; chưa có thì tạo. Tên thư mục trên Windows không phân biệt hoa thường. */
async function templateFolder(session: ExportSession, name: string): Promise<FileSystemDirectoryHandle> {
  const key = name.toLocaleLowerCase('vi')
  const opened = session.folders.get(key)
  if (opened) {
    return opened
  }
  const folder = await session.root.getDirectoryHandle(name, { create: true })
  session.folders.set(key, folder)
  return folder
}

/**
 * Báo máy chủ ghi nhận phiếu đã xuất, kèm nơi ghi tính từ thư mục đã chọn. Không ghi nhận được thì phiếu tính là lỗi (file vẫn ở
 * trong thư mục): xuất lại phiếu đó thì file được nhận ra là đã có, chỉ ghi nhận lại.
 */
async function recordExport(session: ExportSession, found: FolderExportResult): Promise<FolderExportResult> {
  try {
    await session.mark(found.formId, `${session.root.name}\\${found.folder}\\${found.fileName}`)
    return found
  } catch (error) {
    const reason = errorMessage(error).replace(/\.$/, '')
    const where = found.outcome === 'written' ? 'Đã ghi file' : 'Thư mục đã có file'
    return {
      ...found,
      outcome: 'failed',
      message: `${where} ${found.fileName} nhưng chưa ghi nhận được là đã xuất (${reason}). Xuất lại phiếu này để ghi nhận: file đã có không bị ghi thêm.`,
    }
  }
}

async function exportOne(session: ExportSession, job: FolderExportJob): Promise<FolderExportResult> {
  const result = (outcome: FolderExportOutcome, fileName: string | null, message: string | null = null): FolderExportResult => ({
    formId: job.formId,
    outcome,
    folder: job.folder,
    fileName,
    message,
  })
  let folder: FileSystemDirectoryHandle
  try {
    folder = await templateFolder(session, job.folder)
  } catch (error) {
    if (error instanceof DOMException && error.name === 'TypeMismatchError') {
      return result(
        'failed',
        null,
        `Thư mục đã chọn có file tên ${job.folder} nên không tạo được thư mục ${job.folder}: đổi tên hoặc chuyển file đó đi rồi xuất lại.`,
      )
    }
    throw error
  }
  const folderKey = job.folder.toLocaleLowerCase('vi')
  for (let n = 1; n <= MaxCandidates; n++) {
    const name = candidateName(job.fileName, n)
    // Tên file trên Windows không phân biệt hoa thường.
    const key = `${folderKey}\\${name.toLocaleLowerCase('vi')}`
    const current = session.known.has(key) ? (session.known.get(key) ?? null) : await existingIdentity(folder, name, session.identify)
    if (current === job.sha256) {
      session.known.set(key, current)
      return recordExport(session, result('exists', name))
    }
    if (current !== null) {
      session.known.set(key, current)
      continue
    }
    const content = await session.download(job.formId)
    if ((await session.identify(content)) !== job.sha256) {
      return result('failed', null, 'File tải về không khớp mã băm của PDF đã ký. Hãy báo quản trị hệ thống.')
    }
    await writeFile(folder, name, content)
    session.known.set(key, job.sha256)
    return recordExport(
      session,
      result('written', name, n > 1 ? `Thư mục ${job.folder} đã có file khác tên ${job.fileName}: ghi thành ${name}.` : null),
    )
  }
  return result('failed', null, `Thư mục ${job.folder} đã có ${MaxCandidates} file khác cùng tên ${job.fileName}.`)
}

/**
 * Ghi lần lượt từng phiếu vào thư mục con theo mẫu của thư mục đã chọn: tìm tên trống (hoặc file đã có của chính phiếu đó, so bằng mã
 * nhận dạng `identify`), tải PDF (có watermark), kiểm tra đúng phiếu rồi ghi, rồi báo máy chủ ghi nhận (`mark`). `onResult` báo kết
 * quả từng phiếu ngay khi xong; `shouldStop` được hỏi trước mỗi phiếu (người dùng bấm dừng).
 */
export async function exportToFolder(
  root: FileSystemDirectoryHandle,
  jobs: readonly FolderExportJob[],
  download: (formId: string) => Promise<Blob>,
  mark: (formId: string, path: string) => Promise<void>,
  onResult: (result: FolderExportResult) => void,
  shouldStop: () => boolean = () => false,
  identify: (data: Blob) => Promise<string> = pdfIdentity,
): Promise<FolderExportRun> {
  const session: ExportSession = { root, folders: new Map(), known: new Map(), download, mark, identify }
  const results: FolderExportResult[] = []
  for (const job of jobs) {
    if (shouldStop()) {
      break
    }
    let result: FolderExportResult
    try {
      result = await exportOne(session, job)
    } catch (error) {
      result = { formId: job.formId, outcome: 'failed', folder: job.folder, fileName: null, message: describeError(error) }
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
