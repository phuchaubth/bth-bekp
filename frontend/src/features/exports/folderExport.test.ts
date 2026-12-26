import { afterEach, describe, expect, it, vi } from 'vitest'
import { ApiError } from '../../api/http'
import { FakeFolder } from '../../test/fakeFolder'
import {
  candidateName,
  canPickFolder,
  exportToFolder,
  pdfIdentity,
  sha256Hex,
  type FolderExportJob,
  type FolderExportResult,
} from './folderExport'

// "Mã nhận dạng" của file trong test là chính nội dung file (hàm nhận dạng được truyền vào), để dễ đọc.
const identify = (data: Blob) => data.text()
const job = (formId: string, fileName: string, folder = 'CK-01'): FolderExportJob => ({ formId, folder, fileName, sha256: `pdf-${formId}` })

interface RunOptions {
  download?: (formId: string) => Promise<Blob>
  mark?: (formId: string, path: string) => Promise<void>
  shouldStop?: () => boolean
}

function run(folder: FakeFolder, jobs: FolderExportJob[], options: RunOptions = {}) {
  const download = vi.fn(options.download ?? (async (formId: string) => new Blob([`pdf-${formId}`])))
  const mark = vi.fn(options.mark ?? (async () => undefined))
  const reported: FolderExportResult[] = []
  const promise = exportToFolder(folder.handle, jobs, download, mark, (result) => reported.push(result), options.shouldStop, identify)
  return { download, mark, reported, promise }
}

describe('Xuất PDF ra thư mục (quyết định 113, 114)', () => {
  it('mỗi mẫu một thư mục con theo mã mẫu (tự tạo); phiếu đã có file thì bỏ qua; tên đã có file khác thì thêm _2; ghi nhận từng phiếu', async () => {
    const folder = new FakeFolder({
      // Lần xuất trước đã ghi phiếu f-1 (tên khác hoa thường vẫn là cùng thư mục, cùng file trên Windows).
      'ck-01\\tn0001-yt0001.pdf': 'pdf-f-1',
      // File khác (không phải của phiếu f-2) trùng tên.
      'CK-01\\TN0002-YT0002.pdf': 'file khác',
    })
    const jobs = [
      job('f-1', 'TN0001-YT0001.pdf'),
      job('f-2', 'TN0002-YT0002.pdf'),
      job('f-3', 'TN0003-YT0003.pdf', 'TN-01'),
      // Hai phiếu cùng mẫu, cùng lượt tiếp nhận: cùng tên theo quy tắc.
      job('f-4', 'TN0004-YT0004.pdf'),
      job('f-5', 'TN0004-YT0004.pdf'),
      // Cùng tên file nhưng mẫu khác: thư mục khác, không phải thêm _2.
      job('f-6', 'TN0004-YT0004.pdf', 'TN-01'),
    ]
    const { download, mark, reported, promise } = run(folder, jobs)
    const outcome = await promise

    expect(outcome.stoppedReason).toBeNull()
    expect(outcome.results.map((r) => [r.formId, r.outcome, r.folder, r.fileName])).toEqual([
      ['f-1', 'exists', 'CK-01', 'TN0001-YT0001.pdf'],
      ['f-2', 'written', 'CK-01', 'TN0002-YT0002_2.pdf'],
      ['f-3', 'written', 'TN-01', 'TN0003-YT0003.pdf'],
      ['f-4', 'written', 'CK-01', 'TN0004-YT0004.pdf'],
      ['f-5', 'written', 'CK-01', 'TN0004-YT0004_2.pdf'],
      ['f-6', 'written', 'TN-01', 'TN0004-YT0004.pdf'],
    ])
    expect(outcome.results[1].message).toBe('Thư mục CK-01 đã có file khác tên TN0002-YT0002.pdf: ghi thành TN0002-YT0002_2.pdf.')
    expect(reported).toEqual(outcome.results)
    // Phiếu đã có trong thư mục không tải lại; file khác giữ nguyên.
    expect(download.mock.calls.map(([formId]) => formId)).toEqual(['f-2', 'f-3', 'f-4', 'f-5', 'f-6'])
    expect(folder.tree()).toEqual({
      'ck-01\\tn0001-yt0001.pdf': 'pdf-f-1',
      'ck-01\\TN0002-YT0002.pdf': 'file khác',
      'ck-01\\TN0002-YT0002_2.pdf': 'pdf-f-2',
      'ck-01\\TN0004-YT0004.pdf': 'pdf-f-4',
      'ck-01\\TN0004-YT0004_2.pdf': 'pdf-f-5',
      'TN-01\\TN0003-YT0003.pdf': 'pdf-f-3',
      'TN-01\\TN0004-YT0004.pdf': 'pdf-f-6',
    })
    // Máy chủ ghi nhận mọi phiếu đã có file trong thư mục, kèm nơi ghi tính từ thư mục đã chọn.
    expect(mark.mock.calls).toEqual([
      ['f-1', 'PDF phiếu\\CK-01\\TN0001-YT0001.pdf'],
      ['f-2', 'PDF phiếu\\CK-01\\TN0002-YT0002_2.pdf'],
      ['f-3', 'PDF phiếu\\TN-01\\TN0003-YT0003.pdf'],
      ['f-4', 'PDF phiếu\\CK-01\\TN0004-YT0004.pdf'],
      ['f-5', 'PDF phiếu\\CK-01\\TN0004-YT0004_2.pdf'],
      ['f-6', 'PDF phiếu\\TN-01\\TN0004-YT0004.pdf'],
    ])

    // Xuất lại cùng danh sách: mọi phiếu đã có, không tải, không ghi thêm file nào; vẫn ghi nhận lại.
    const again = run(folder, jobs)
    const second = await again.promise
    expect(second.results.map((r) => [r.outcome, r.folder, r.fileName])).toEqual([
      ['exists', 'CK-01', 'TN0001-YT0001.pdf'],
      ['exists', 'CK-01', 'TN0002-YT0002_2.pdf'],
      ['exists', 'TN-01', 'TN0003-YT0003.pdf'],
      ['exists', 'CK-01', 'TN0004-YT0004.pdf'],
      ['exists', 'CK-01', 'TN0004-YT0004_2.pdf'],
      ['exists', 'TN-01', 'TN0004-YT0004.pdf'],
    ])
    expect(again.download).not.toHaveBeenCalled()
    expect(again.mark).toHaveBeenCalledTimes(6)
    expect(folder.written).toHaveLength(5)
    expect(Object.keys(folder.tree())).toHaveLength(7)
  })

  it('thư mục đã chọn có file trùng tên thư mục của mẫu: báo lỗi các phiếu của mẫu đó, xuất tiếp mẫu khác', async () => {
    const folder = new FakeFolder({ 'CK-01': 'file không đuôi' })
    const { mark, promise } = run(folder, [job('f-1', 'A.pdf'), job('f-2', 'B.pdf', 'TN-01')])
    const outcome = await promise

    expect(outcome.stoppedReason).toBeNull()
    expect(outcome.results).toEqual([
      {
        formId: 'f-1',
        outcome: 'failed',
        folder: 'CK-01',
        fileName: null,
        message: 'Thư mục đã chọn có file tên CK-01 nên không tạo được thư mục CK-01: đổi tên hoặc chuyển file đó đi rồi xuất lại.',
      },
      { formId: 'f-2', outcome: 'written', folder: 'TN-01', fileName: 'B.pdf', message: null },
    ])
    expect(mark.mock.calls.map(([formId]) => formId)).toEqual(['f-2'])
    expect(folder.tree()).toEqual({ 'CK-01': 'file không đuôi', 'TN-01\\B.pdf': 'pdf-f-2' })
  })

  it('máy chủ không ghi nhận được: phiếu tính là lỗi, file vẫn trong thư mục; xuất lại thì nhận ra file đã có và ghi nhận lại', async () => {
    const folder = new FakeFolder()
    const failing = run(folder, [job('f-1', 'A.pdf'), job('f-2', 'B.pdf')], {
      mark: async (formId) => {
        if (formId === 'f-1') {
          throw new ApiError('Hệ thống đang bảo trì.', 503)
        }
      },
    })
    const first = await failing.promise

    expect(first.results).toEqual([
      {
        formId: 'f-1',
        outcome: 'failed',
        folder: 'CK-01',
        fileName: 'A.pdf',
        message: 'Đã ghi file A.pdf nhưng chưa ghi nhận được là đã xuất (Hệ thống đang bảo trì). Xuất lại phiếu này để ghi nhận: file đã có không bị ghi thêm.',
      },
      { formId: 'f-2', outcome: 'written', folder: 'CK-01', fileName: 'B.pdf', message: null },
    ])
    expect(folder.tree()).toEqual({ 'CK-01\\A.pdf': 'pdf-f-1', 'CK-01\\B.pdf': 'pdf-f-2' })

    const again = run(folder, [job('f-1', 'A.pdf')])
    const second = await again.promise
    expect(second.results.map((r) => [r.outcome, r.fileName])).toEqual([['exists', 'A.pdf']])
    expect(again.download).not.toHaveBeenCalled()
    expect(again.mark).toHaveBeenCalledWith('f-1', 'PDF phiếu\\CK-01\\A.pdf')
    expect(folder.written).toEqual(['CK-01\\A.pdf', 'CK-01\\B.pdf'])
  })

  it('file tải về không khớp mã băm của PDF đã ký, hoặc máy chủ báo lỗi: báo lỗi phiếu đó, không ghi, không ghi nhận, xuất tiếp phiếu sau', async () => {
    const folder = new FakeFolder()
    const { mark, reported, promise } = run(folder, [job('f-1', 'A.pdf'), job('f-2', 'B.pdf'), job('f-3', 'C.pdf')], {
      download: async (formId) => {
        if (formId === 'f-1') {
          return new Blob(['bị sửa'])
        }
        if (formId === 'f-2') {
          throw new ApiError('PDF đã ký của phiếu không đọc được.', 409)
        }
        return new Blob([`pdf-${formId}`])
      },
    })
    const outcome = await promise

    expect(outcome.stoppedReason).toBeNull()
    expect(reported).toEqual([
      {
        formId: 'f-1',
        outcome: 'failed',
        folder: 'CK-01',
        fileName: null,
        message: 'File tải về không khớp mã băm của PDF đã ký. Hãy báo quản trị hệ thống.',
      },
      { formId: 'f-2', outcome: 'failed', folder: 'CK-01', fileName: null, message: 'PDF đã ký của phiếu không đọc được.' },
      { formId: 'f-3', outcome: 'written', folder: 'CK-01', fileName: 'C.pdf', message: null },
    ])
    expect(folder.tree()).toEqual({ 'CK-01\\C.pdf': 'pdf-f-3' })
    expect(mark.mock.calls.map(([formId]) => formId)).toEqual(['f-3'])
  })

  it('trình duyệt không cho ghi vào thư mục (thu hồi quyền): dừng cả lượt, báo lý do', async () => {
    const folder = new FakeFolder()
    folder.writeError = new DOMException('denied', 'NotAllowedError')
    const { download, mark, promise } = run(folder, [job('f-1', 'A.pdf'), job('f-2', 'B.pdf')])
    const outcome = await promise

    expect(outcome.results).toHaveLength(1)
    expect(outcome.results[0]).toMatchObject({ formId: 'f-1', outcome: 'failed' })
    expect(outcome.stoppedReason).toBe('Trình duyệt không cho ghi vào thư mục này (chưa cấp hoặc đã thu hồi quyền). Chọn lại thư mục rồi xuất tiếp.')
    expect(download).toHaveBeenCalledTimes(1)
    expect(mark).not.toHaveBeenCalled()
  })

  it('ổ đĩa đầy: báo lỗi từng phiếu bằng lời dễ hiểu', async () => {
    const folder = new FakeFolder()
    folder.writeError = new DOMException('quota', 'QuotaExceededError')
    const outcome = await run(folder, [job('f-1', 'A.pdf'), job('f-2', 'B.pdf')]).promise

    expect(outcome.stoppedReason).toBeNull()
    expect(outcome.results.map((r) => r.message)).toEqual(['Ổ đĩa không còn đủ chỗ trống.', 'Ổ đĩa không còn đủ chỗ trống.'])
  })

  it('người dùng bấm dừng: không xuất các phiếu sau', async () => {
    const folder = new FakeFolder()
    let stop = false
    const { reported, promise } = run(folder, [job('f-1', 'A.pdf'), job('f-2', 'B.pdf'), job('f-3', 'C.pdf')], {
      download: async (formId) => {
        stop = true
        return new Blob([`pdf-${formId}`])
      },
      shouldStop: () => stop,
    })
    const outcome = await promise

    expect(outcome.stoppedReason).toBeNull()
    expect(reported.map((r) => r.formId)).toEqual(['f-1'])
    expect(folder.tree()).toEqual({ 'CK-01\\A.pdf': 'pdf-f-1' })
  })

  it('tên thứ n của file: thêm _n trước đuôi .pdf', () => {
    expect(candidateName('TN0001-YT0001.pdf', 1)).toBe('TN0001-YT0001.pdf')
    expect(candidateName('TN0001-YT0001.pdf', 2)).toBe('TN0001-YT0001_2.pdf')
    expect(candidateName('A.PDF', 3)).toBe('A_3.PDF')
    expect(candidateName('khong-duoi', 2)).toBe('khong-duoi_2')
  })

  it('mã băm SHA-256 chữ thường của nội dung file', async () => {
    expect(await sha256Hex(new Blob(['abc']))).toBe('ba7816bf8f01cfea414140de5dae2223b00361a396177a9cb410ff61f20015ad')
  })
})

describe('PDF có watermark (quyết định 115)', () => {
  /** PDF đã đóng watermark: nội dung khác nhau mỗi lần xuất, mang mã băm PDF đã ký trong thông tin file (máy chủ ghi). */
  const watermarked = (signedSha256: string, who: string) => `%PDF-1.7 watermark ${who}\n/ConsentSignedPdfSha256 (${signedSha256})\n%%EOF`

  it('mã nhận dạng: mã băm PDF đã ký ghi trong file (giá trị cuối, chữ thường); không có thì mã băm của cả file', async () => {
    expect(await pdfIdentity(new Blob([watermarked('AB'.repeat(32), 'Báo cáo Demo')]))).toBe('ab'.repeat(32))
    const twice = `/ConsentSignedPdfSha256 (${'1'.repeat(64)})\n/ConsentSignedPdfSha256(${'2'.repeat(64)})`
    expect(await pdfIdentity(new Blob([twice]))).toBe('2'.repeat(64))
    // PDF xuất trước quyết định 115 (chưa có watermark), hoặc mã sai độ dài: mã băm của cả file.
    expect(await pdfIdentity(new Blob(['abc']))).toBe('ba7816bf8f01cfea414140de5dae2223b00361a396177a9cb410ff61f20015ad')
    const short = `/ConsentSignedPdfSha256 (${'1'.repeat(63)})`
    expect(await pdfIdentity(new Blob([short]))).toBe(await sha256Hex(new Blob([short])))
  })

  it('nhận ra file của phiếu đã có (có watermark của người khác, hoặc PDF gốc xuất trước đó), không tải, không ghi thêm; file tải về phải mang mã của phiếu', async () => {
    const original = 'PDF đã ký của phiếu f-1 (xuất trước quyết định 115)'
    const sha = { f1: await sha256Hex(new Blob([original])), f2: '2'.repeat(64), f3: '3'.repeat(64), f4: '4'.repeat(64) }
    const folder = new FakeFolder({
      'CK-01\\A.pdf': original,
      'CK-01\\B.pdf': watermarked(sha.f2, 'người khác, hôm qua'),
      // File của phiếu khác trùng tên.
      'CK-01\\C.pdf': watermarked('9'.repeat(64), 'phiếu khác'),
    })
    const jobs: FolderExportJob[] = [
      { formId: 'f-1', folder: 'CK-01', fileName: 'A.pdf', sha256: sha.f1 },
      { formId: 'f-2', folder: 'CK-01', fileName: 'B.pdf', sha256: sha.f2 },
      { formId: 'f-3', folder: 'CK-01', fileName: 'C.pdf', sha256: sha.f3 },
      { formId: 'f-4', folder: 'CK-01', fileName: 'D.pdf', sha256: sha.f4 },
    ]
    // Máy chủ trả nhầm PDF của phiếu khác cho f-4.
    const download = vi.fn(async (formId: string) => new Blob([watermarked(formId === 'f-3' ? sha.f3 : '5'.repeat(64), 'tôi, hôm nay')]))
    const mark = vi.fn<(formId: string, path: string) => Promise<void>>(async () => undefined)

    const outcome = await exportToFolder(folder.handle, jobs, download, mark, () => undefined)

    expect(outcome.results.map((r) => [r.formId, r.outcome, r.fileName])).toEqual([
      ['f-1', 'exists', 'A.pdf'],
      ['f-2', 'exists', 'B.pdf'],
      ['f-3', 'written', 'C_2.pdf'],
      ['f-4', 'failed', null],
    ])
    expect(outcome.results[3].message).toBe('File tải về không khớp mã băm của PDF đã ký. Hãy báo quản trị hệ thống.')
    expect(download.mock.calls.map(([formId]) => formId)).toEqual(['f-3', 'f-4'])
    expect(mark.mock.calls.map(([formId]) => formId)).toEqual(['f-1', 'f-2', 'f-3'])
    expect(folder.tree()).toEqual({
      'CK-01\\A.pdf': original,
      'CK-01\\B.pdf': watermarked(sha.f2, 'người khác, hôm qua'),
      'CK-01\\C.pdf': watermarked('9'.repeat(64), 'phiếu khác'),
      'CK-01\\C_2.pdf': watermarked(sha.f3, 'tôi, hôm nay'),
    })
  })
})

describe('Trình duyệt chọn được thư mục', () => {
  const picker = window as { showDirectoryPicker?: unknown }
  afterEach(() => {
    delete picker.showDirectoryPicker
    Reflect.deleteProperty(window, 'isSecureContext')
  })

  it('cần trang https (secure context) và hàm chọn thư mục (Chrome, Edge trên máy tính)', () => {
    expect(canPickFolder()).toBe(false)
    picker.showDirectoryPicker = vi.fn()
    expect(canPickFolder()).toBe(false)
    Object.defineProperty(window, 'isSecureContext', { value: true, configurable: true })
    expect(canPickFolder()).toBe(true)
    delete picker.showDirectoryPicker
    expect(canPickFolder()).toBe(false)
  })
})
