import { afterEach, describe, expect, it, vi } from 'vitest'
import { ApiError } from '../../api/http'
import { FakeFolder } from '../../test/fakeFolder'
import { candidateName, canPickFolder, exportToFolder, sha256Hex, type FolderExportJob, type FolderExportResult } from './folderExport'

// "Mã băm" trong test là chính nội dung file (hàm băm được truyền vào), để dễ đọc.
const hash = (data: Blob) => data.text()
const job = (formId: string, fileName: string): FolderExportJob => ({ formId, fileName, sha256: `pdf-${formId}` })

function run(folder: FakeFolder, jobs: FolderExportJob[], options: { download?: (formId: string) => Promise<Blob>; shouldStop?: () => boolean } = {}) {
  const download = vi.fn(options.download ?? (async (formId: string) => new Blob([`pdf-${formId}`])))
  const reported: FolderExportResult[] = []
  const promise = exportToFolder(folder.handle, jobs, download, (result) => reported.push(result), options.shouldStop, hash)
  return { download, reported, promise }
}

describe('Xuất PDF ra thư mục (quyết định 113)', () => {
  it('ghi file mới; phiếu đã có file cùng nội dung thì bỏ qua; tên đã có file khác thì thêm _2, không ghi đè', async () => {
    const folder = new FakeFolder({
      // Lần xuất trước đã ghi phiếu f-1 (tên khác hoa thường vẫn là cùng file trên Windows).
      'tn0001-yt0001.pdf': 'pdf-f-1',
      // File khác (không phải của phiếu f-2) trùng tên.
      'TN0002-YT0002.pdf': 'file khác',
    })
    const { download, reported, promise } = run(folder, [
      job('f-1', 'TN0001-YT0001.pdf'),
      job('f-2', 'TN0002-YT0002.pdf'),
      job('f-3', 'TN0003-YT0003.pdf'),
      // Hai phiếu cùng lượt tiếp nhận: cùng tên theo quy tắc.
      job('f-4', 'TN0004-YT0004.pdf'),
      job('f-5', 'TN0004-YT0004.pdf'),
    ])
    const outcome = await promise

    expect(outcome.stoppedReason).toBeNull()
    expect(outcome.results.map((r) => [r.formId, r.outcome, r.fileName])).toEqual([
      ['f-1', 'exists', 'TN0001-YT0001.pdf'],
      ['f-2', 'written', 'TN0002-YT0002_2.pdf'],
      ['f-3', 'written', 'TN0003-YT0003.pdf'],
      ['f-4', 'written', 'TN0004-YT0004.pdf'],
      ['f-5', 'written', 'TN0004-YT0004_2.pdf'],
    ])
    expect(outcome.results[1].message).toBe('Thư mục đã có file khác tên TN0002-YT0002.pdf: ghi thành TN0002-YT0002_2.pdf.')
    expect(reported).toEqual(outcome.results)
    // Phiếu đã có trong thư mục không tải lại; file khác giữ nguyên.
    expect(download.mock.calls.map(([formId]) => formId)).toEqual(['f-2', 'f-3', 'f-4', 'f-5'])
    expect(folder.files.get('TN0002-YT0002.pdf')).toBe('file khác')
    expect(folder.files.get('TN0002-YT0002_2.pdf')).toBe('pdf-f-2')
    expect(folder.files.get('TN0004-YT0004_2.pdf')).toBe('pdf-f-5')

    // Xuất lại cùng danh sách: mọi phiếu đã có, không tải, không ghi thêm file nào.
    const again = run(folder, [
      job('f-1', 'TN0001-YT0001.pdf'),
      job('f-2', 'TN0002-YT0002.pdf'),
      job('f-3', 'TN0003-YT0003.pdf'),
      job('f-4', 'TN0004-YT0004.pdf'),
      job('f-5', 'TN0004-YT0004.pdf'),
    ])
    const second = await again.promise
    expect(second.results.map((r) => [r.outcome, r.fileName])).toEqual([
      ['exists', 'TN0001-YT0001.pdf'],
      ['exists', 'TN0002-YT0002_2.pdf'],
      ['exists', 'TN0003-YT0003.pdf'],
      ['exists', 'TN0004-YT0004.pdf'],
      ['exists', 'TN0004-YT0004_2.pdf'],
    ])
    expect(again.download).not.toHaveBeenCalled()
    expect(folder.written).toHaveLength(4)
    expect(folder.files.size).toBe(6)
  })

  it('file tải về không khớp mã băm của PDF đã ký, hoặc máy chủ báo lỗi: báo lỗi phiếu đó, không ghi, xuất tiếp phiếu sau', async () => {
    const folder = new FakeFolder()
    const { reported, promise } = run(folder, [job('f-1', 'A.pdf'), job('f-2', 'B.pdf'), job('f-3', 'C.pdf')], {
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
      { formId: 'f-1', outcome: 'failed', fileName: null, message: 'File tải về không khớp mã băm của PDF đã ký. Hãy báo quản trị hệ thống.' },
      { formId: 'f-2', outcome: 'failed', fileName: null, message: 'PDF đã ký của phiếu không đọc được.' },
      { formId: 'f-3', outcome: 'written', fileName: 'C.pdf', message: null },
    ])
    expect([...folder.files.keys()]).toEqual(['C.pdf'])
  })

  it('trình duyệt không cho ghi vào thư mục (thu hồi quyền): dừng cả lượt, báo lý do', async () => {
    const folder = new FakeFolder()
    folder.writeError = new DOMException('denied', 'NotAllowedError')
    const { download, promise } = run(folder, [job('f-1', 'A.pdf'), job('f-2', 'B.pdf')])
    const outcome = await promise

    expect(outcome.results).toHaveLength(1)
    expect(outcome.results[0]).toMatchObject({ formId: 'f-1', outcome: 'failed' })
    expect(outcome.stoppedReason).toBe('Trình duyệt không cho ghi vào thư mục này (chưa cấp hoặc đã thu hồi quyền). Chọn lại thư mục rồi xuất tiếp.')
    expect(download).toHaveBeenCalledTimes(1)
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
    expect([...folder.files.keys()]).toEqual(['A.pdf'])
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
