import { act, screen, waitFor, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { afterEach, describe, expect, it, vi } from 'vitest'
import type { PdfExportItem, PdfExportList, PdfFileNameRule } from '../../api/pdfExport'
import { Permissions } from '../../auth/permissions'
import { FakeFolder } from '../../test/fakeFolder'
import { adminSession, baseRoutes, departments, session } from '../../test/fixtures'
import { type ApiCall, json, mockApi, noContent, problem } from '../../test/mockApi'
import { renderApp } from '../../test/renderApp'
import { sha256Hex } from './folderExport'

// Dữ liệu giả lập cho test (không phải dữ liệu thật).
const pdf = (formId: string) => `%PDF-1.7 phiếu giả lập ${formId}`
const pdfResponse = (formId: string) => () => new Response(pdf(formId), { status: 200, headers: { 'Content-Type': 'application/pdf' } })

const item = async (n: number, overrides: Partial<PdfExportItem> = {}): Promise<PdfExportItem> => ({
  formId: `f-${n}`,
  formNo: `PDT-2026-00000${n}`,
  patientName: `Người bệnh ${n} (giả lập)`,
  patientCode: `YT000${n}`,
  templateCode: 'CK-01',
  templateName: 'Giấy cam kết',
  departmentName: 'Khoa Khám bệnh',
  completedAtUtc: '2026-12-12T02:00:00Z',
  encounterNo: `TN000${n}`,
  fileName: `TN000${n}-YT000${n}.pdf`,
  sha256: await sha256Hex(new Blob([pdf(`f-${n}`)])),
  problem: null,
  folder: 'CK-01',
  lastExportedAtUtc: null,
  exportCount: 0,
  lastExportedPath: null,
  lastExportedByName: null,
  canFillPatientCode: false,
  exportOutdated: false,
  sentToHisAtUtc: null,
  ...overrides,
})

const list = (items: PdfExportItem[], overrides: Partial<PdfExportList> = {}): PdfExportList => ({
  rule: '{SoTiepNhan}-{MaNguoiBenh}',
  from: '2026-12-12',
  to: '2026-12-12',
  items,
  truncated: false,
  maxItems: 500,
  ...overrides,
})

const placeholders = [
  { token: '{SoTiepNhan}', description: 'Số tiếp nhận (lượt tiếp nhận HIS gắn với phiếu)', example: 'TN0001' },
  { token: '{MaNguoiBenh}', description: 'Mã y tế của người bệnh', example: 'YT000123' },
  { token: '{SoPhieu}', description: 'Số phiếu', example: 'PDT-2026-000123' },
]

const defaultRule: PdfFileNameRule = {
  rule: '{SoTiepNhan}-{MaNguoiBenh}',
  isDefault: true,
  defaultRule: '{SoTiepNhan}-{MaNguoiBenh}',
  example: 'TN0001-YT000123.pdf',
  placeholders,
  maxLength: 150,
  updatedAtUtc: null,
}

const templates = [
  {
    id: 't-ck01',
    code: 'CK-01',
    name: 'Giấy cam kết',
    hospitalSignerRoleCode: 'RECEPTIONIST',
    departmentId: null,
    departmentName: null,
    isActive: true,
    publishedVersionNo: 1,
    draftVersionNo: null,
    updatedAtUtc: '2026-11-01T00:00:00Z',
  },
]

const reporterSession = () =>
  session({
    id: 'u-baocao',
    userName: 'baocao.demo',
    fullName: 'Báo cáo Demo',
    departmentId: null,
    departmentName: null,
    roles: [{ id: 'r-reporter', code: 'REPORTER', name: 'Báo cáo' }],
    permissions: [Permissions.ConsentsRead, Permissions.TemplatesRead, Permissions.ReportsRead, Permissions.ExportsRun, Permissions.ScopeAllDepartments],
  })

const pageRoutes = (refresh: object, exportList: PdfExportList, overrides: Record<string, unknown> = {}) => ({
  ...baseRoutes(refresh),
  'GET /api/v1/exports/pdf': exportList,
  'GET /api/v1/exports/pdf/rule': defaultRule,
  'GET /api/v1/consent-templates': templates,
  'GET /api/v1/departments': departments,
  ...overrides,
})

const picker = window as { showDirectoryPicker?: unknown }

/** Hộp thoại theo tiêu đề (trong test, Ant Design gán cùng một id cho nhiều phần tử nên không tìm theo tên hộp thoại được). */
const dialogTitled = async (title: string) =>
  (await screen.findAllByText(title)).map((element) => element.closest('[role="dialog"]')).find((dialog) => dialog !== null) as HTMLElement

afterEach(() => {
  delete picker.showDirectoryPicker
  Reflect.deleteProperty(window, 'isSecureContext')
})

/**
 * Máy chủ lấy mã y tế từ HIS chậm (quyết định 127): mỗi lần gửi chờ tới khi gọi release(); trang hủy yêu cầu thì yêu cầu báo hủy như
 * fetch thật.
 */
const slowPatientCodes = (updated: number) => {
  const waiting: (() => void)[] = []
  return {
    handler: (call: ApiCall) =>
      new Promise<Response>((resolve, reject) => {
        waiting.push(() => resolve(json({ updated, problems: [], hisUnavailable: false })))
        call.signal?.addEventListener('abort', () => reject(new DOMException('Đã hủy (giả lập).', 'AbortError')))
      }),
    release: () => {
      for (const respond of waiting.splice(0)) {
        respond()
      }
    },
  }
}

/** Máy chủ ghi nhận phiếu đã xuất ra thư mục (quyết định 114). */
const marked = (...formIds: string[]) => Object.fromEntries(formIds.map((formId) => [`POST /api/v1/exports/pdf/${formId}/exported`, noContent]))

describe('Xuất PDF phiếu ra thư mục (quyết định 113, 114)', () => {
  it('liệt kê phiếu chưa xuất, tên file theo quy tắc; xuất các phiếu đã chọn vào thư mục con theo mã mẫu; phiếu đã có thì bỏ qua', { timeout: 20_000 }, async () => {
    // Lần xuất trước đã ghi phiếu 1 vào thư mục của mẫu CK-01 (máy chủ chưa ghi nhận, ví dụ do mất mạng lúc đó).
    const folder = new FakeFolder({ 'CK-01\\TN0001-YT0001.pdf': pdf('f-1') })
    Object.defineProperty(window, 'isSecureContext', { value: true, configurable: true })
    const showDirectoryPicker = vi.fn(async () => folder.handle)
    picker.showDirectoryPicker = showDirectoryPicker
    const items = [
      await item(1),
      await item(2),
      await item(3),
      await item(4, { encounterNo: null, fileName: null, sha256: null, problem: 'Phiếu chưa gắn lượt tiếp nhận.' }),
      // Cùng lượt tiếp nhận với phiếu 2: cùng tên file theo quy tắc mặc định.
      await item(5, { encounterNo: 'TN0002', patientCode: 'YT0002', fileName: 'TN0002-YT0002.pdf' }),
    ]
    const { calls } = mockApi(
      pageRoutes(reporterSession(), list(items), {
        'GET /api/v1/exports/pdf/f-1': pdfResponse('f-1'),
        'GET /api/v1/exports/pdf/f-2': pdfResponse('f-2'),
        'GET /api/v1/exports/pdf/f-3': pdfResponse('f-3'),
        'GET /api/v1/exports/pdf/f-5': pdfResponse('f-5'),
        ...marked('f-1', 'f-2', 'f-5'),
      }),
    )
    renderApp('/xuat-pdf')
    const user = userEvent.setup()

    expect(await screen.findByText('TN0001-YT0001.pdf')).toBeInTheDocument()
    // Mặc định chỉ hiện phiếu chưa xuất.
    expect(screen.getByRole('radio', { name: 'Chưa xuất' })).toBeChecked()
    expect(calls.find((c) => c.path === '/api/v1/exports/pdf')?.search).toBe('?exported=false')
    expect(screen.getByText('{SoTiepNhan}-{MaNguoiBenh}.pdf')).toBeInTheDocument()
    expect(screen.getByText(/ví dụ TN0001-YT000123\.pdf \(mặc định\)/)).toBeInTheDocument()
    // Không có quyền cấu hình hệ thống: không sửa được quy tắc.
    expect(screen.queryByRole('button', { name: /Sửa quy tắc/ })).not.toBeInTheDocument()
    expect(screen.getByText('Không xuất được')).toBeInTheDocument()
    expect(screen.getByText('Phiếu chưa gắn lượt tiếp nhận.')).toBeInTheDocument()
    expect(screen.getAllByText('Trùng tên')).toHaveLength(2)
    expect(screen.getByText(/4 phiếu xuất được/)).toBeInTheDocument()
    expect(screen.getByText(/1 phiếu thiếu thông tin để đặt tên file/)).toBeInTheDocument()
    // Phiếu không xuất được thì không chọn được.
    expect(screen.getByRole('checkbox', { name: 'Chọn phiếu PDT-2026-000004' })).toBeDisabled()
    expect(screen.getByRole('checkbox', { name: 'Chọn phiếu PDT-2026-000004' })).not.toBeChecked()
    expect(screen.getByRole('checkbox', { name: 'Chọn phiếu PDT-2026-000001' })).toBeChecked()

    await user.click(screen.getByRole('checkbox', { name: 'Chọn phiếu PDT-2026-000003' }))
    await user.click(screen.getByRole('button', { name: /Chọn thư mục và xuất 3 phiếu/ }))

    expect(showDirectoryPicker).toHaveBeenCalledWith({ id: 'xuat-pdf-phieu', mode: 'readwrite' })
    const dialog = await dialogTitled('Xuất 3 phiếu vào thư mục “PDF phiếu”')
    expect(await within(dialog).findByText('Đã xuất xong.')).toBeInTheDocument()
    expect(within(dialog).getByText('Đã ghi 2 file mới · 1 phiếu đã có trong thư mục · 0 lỗi')).toBeInTheDocument()
    expect(within(dialog).getByText('Đã có trong thư mục')).toBeInTheDocument()
    expect(within(dialog).getByText('TN0002-YT0002_2.pdf')).toBeInTheDocument()
    expect(within(dialog).getByText('Thư mục CK-01 đã có file khác tên TN0002-YT0002.pdf: ghi thành TN0002-YT0002_2.pdf.')).toBeInTheDocument()

    // Chỉ tải phiếu chưa có trong thư mục; phiếu bỏ chọn không tải; không ghi đè file nào.
    expect(calls.filter((c) => c.method === 'GET' && c.path.startsWith('/api/v1/exports/pdf/f-')).map((c) => c.path)).toEqual([
      '/api/v1/exports/pdf/f-2',
      '/api/v1/exports/pdf/f-5',
    ])
    expect(folder.tree()).toEqual({
      'CK-01\\TN0001-YT0001.pdf': pdf('f-1'),
      'CK-01\\TN0002-YT0002.pdf': pdf('f-2'),
      'CK-01\\TN0002-YT0002_2.pdf': pdf('f-5'),
    })
    // Máy chủ ghi nhận cả 3 phiếu (kể cả phiếu đã có sẵn file), kèm nơi ghi; danh sách tải lại với trạng thái mới.
    expect(calls.filter((c) => c.method === 'POST' && c.path.startsWith('/api/v1/exports/')).map((c) => [c.path, c.body])).toEqual([
      ['/api/v1/exports/pdf/f-1/exported', { path: 'PDF phiếu\\CK-01\\TN0001-YT0001.pdf' }],
      ['/api/v1/exports/pdf/f-2/exported', { path: 'PDF phiếu\\CK-01\\TN0002-YT0002.pdf' }],
      ['/api/v1/exports/pdf/f-5/exported', { path: 'PDF phiếu\\CK-01\\TN0002-YT0002_2.pdf' }],
    ])
    await waitFor(() => expect(calls.filter((c) => c.method === 'GET' && c.path === '/api/v1/exports/pdf')).toHaveLength(2))

    // Nút Đóng ở cuối hộp (nút X ở góc cũng tên Đóng).
    await user.click(within(dialog).getAllByRole('button', { name: 'Đóng' }).at(-1)!)
    await waitFor(() => expect(screen.queryByRole('dialog')).not.toBeInTheDocument())
  })

  it('chọn cả phiếu đã xuất: hỏi trước, hủy được, chỉ xuất phiếu chưa xuất hoặc xuất lại cả hai; lọc theo trạng thái xuất', { timeout: 30_000 }, async () => {
    const folder = new FakeFolder()
    Object.defineProperty(window, 'isSecureContext', { value: true, configurable: true })
    const showDirectoryPicker = vi.fn(async () => folder.handle)
    picker.showDirectoryPicker = showDirectoryPicker
    const items = [
      await item(1, {
        lastExportedAtUtc: '2026-12-12T03:00:00Z',
        exportCount: 2,
        lastExportedPath: 'PDF phiếu\\CK-01\\TN0001-YT0001.pdf',
        lastExportedByName: 'Báo cáo Demo',
      }),
      await item(2, { folder: 'TN-01', templateCode: 'TN-01', templateName: 'Phiếu đánh giá' }),
    ]
    const { calls } = mockApi(
      pageRoutes(reporterSession(), list(items), {
        'GET /api/v1/exports/pdf/f-1': pdfResponse('f-1'),
        'GET /api/v1/exports/pdf/f-2': pdfResponse('f-2'),
        ...marked('f-1', 'f-2'),
      }),
    )
    renderApp('/xuat-pdf')
    const user = userEvent.setup()
    const listSearches = () => calls.filter((c) => c.method === 'GET' && c.path === '/api/v1/exports/pdf').map((c) => c.search)

    // Lọc theo trạng thái xuất: mặc định chưa xuất, rồi đã xuất, rồi tất cả.
    expect(await screen.findByText('Đã xuất 2 lần')).toBeInTheDocument()
    // Ô chọn của Segmented bị ẩn (không bấm thẳng được): bấm vào nhãn như người dùng.
    await user.click(screen.getByRole('radio', { name: 'Đã xuất' }).closest('label')!)
    await user.click(screen.getByRole('radio', { name: 'Tất cả' }).closest('label')!)
    await waitFor(() => expect(listSearches()).toEqual(['?exported=false', '?exported=true', '']))
    expect(screen.getByText('TN0002-YT0002.pdf')).toBeInTheDocument()
    expect(screen.getByText('TN-01\\')).toBeInTheDocument()

    // Hủy: không chọn thư mục, không xuất gì.
    await user.click(screen.getByRole('button', { name: /Chọn thư mục và xuất 2 phiếu/ }))
    let confirm = await dialogTitled('Xuất lại phiếu đã xuất?')
    expect(within(confirm).getByText('1 trong 2 phiếu đã chọn đã xuất ra thư mục trước đây.')).toBeInTheDocument()
    expect(within(confirm).getByText(/PDT-2026-000001 · Người bệnh 1 \(giả lập\)/)).toBeInTheDocument()
    expect(within(confirm).getByText(/đã xuất 2 lần, lần gần nhất/)).toBeInTheDocument()
    await user.click(within(confirm).getByRole('button', { name: 'Hủy' }))
    await waitFor(() => expect(screen.queryByRole('dialog')).not.toBeInTheDocument())
    expect(showDirectoryPicker).not.toHaveBeenCalled()

    // Chỉ chọn phiếu đã xuất: không có nút chỉ xuất phiếu chưa xuất.
    await user.click(screen.getByRole('checkbox', { name: 'Chọn phiếu PDT-2026-000002' }))
    await user.click(screen.getByRole('button', { name: /Chọn thư mục và xuất 1 phiếu/ }))
    confirm = await dialogTitled('Xuất lại phiếu đã xuất?')
    expect(within(confirm).queryByRole('button', { name: /Chỉ xuất/ })).not.toBeInTheDocument()
    expect(within(confirm).getByRole('button', { name: 'Xuất lại cả 1 phiếu' })).toBeInTheDocument()
    await user.click(within(confirm).getByRole('button', { name: 'Hủy' }))
    await waitFor(() => expect(screen.queryByRole('dialog')).not.toBeInTheDocument())
    await user.click(screen.getByRole('checkbox', { name: 'Chọn phiếu PDT-2026-000002' }))

    // Chỉ xuất phiếu chưa xuất: phiếu 2 vào thư mục TN-01.
    await user.click(screen.getByRole('button', { name: /Chọn thư mục và xuất 2 phiếu/ }))
    confirm = await dialogTitled('Xuất lại phiếu đã xuất?')
    await user.click(within(confirm).getByRole('button', { name: 'Chỉ xuất 1 phiếu chưa xuất' }))
    let dialog = await dialogTitled('Xuất 1 phiếu vào thư mục “PDF phiếu”')
    expect(await within(dialog).findByText('Đã xuất xong.')).toBeInTheDocument()
    expect(folder.tree()).toEqual({ 'TN-01\\TN0002-YT0002.pdf': pdf('f-2') })
    expect(calls.filter((c) => c.method === 'POST' && c.path.startsWith('/api/v1/exports/')).map((c) => c.path)).toEqual(['/api/v1/exports/pdf/f-2/exported'])
    await user.click(within(dialog).getAllByRole('button', { name: 'Đóng' }).at(-1)!)
    await waitFor(() => expect(screen.queryByRole('dialog')).not.toBeInTheDocument())

    // Xuất lại cả hai: phiếu 2 đã có trong thư mục (bỏ qua), phiếu 1 ghi vào thư mục CK-01.
    await user.click(screen.getByRole('button', { name: /Chọn thư mục và xuất 2 phiếu/ }))
    confirm = await dialogTitled('Xuất lại phiếu đã xuất?')
    await user.click(within(confirm).getByRole('button', { name: 'Xuất lại cả 2 phiếu' }))
    dialog = await dialogTitled('Xuất 2 phiếu vào thư mục “PDF phiếu”')
    expect(await within(dialog).findByText('Đã xuất xong.')).toBeInTheDocument()
    expect(within(dialog).getByText('Đã ghi 1 file mới · 1 phiếu đã có trong thư mục · 0 lỗi')).toBeInTheDocument()
    expect(folder.tree()).toEqual({ 'CK-01\\TN0001-YT0001.pdf': pdf('f-1'), 'TN-01\\TN0002-YT0002.pdf': pdf('f-2') })
    expect(showDirectoryPicker).toHaveBeenCalledTimes(2)
    expect(calls.filter((c) => c.method === 'POST' && c.path.startsWith('/api/v1/exports/')).map((c) => c.path)).toEqual([
      '/api/v1/exports/pdf/f-2/exported',
      '/api/v1/exports/pdf/f-1/exported',
      '/api/v1/exports/pdf/f-2/exported',
    ])
  })

  it('nhắc PDF xuất ra có thể có ảnh điểm chỉ của người bệnh, chỉ lưu vào thư mục đã phân quyền (quyết định 130)', async () => {
    mockApi(pageRoutes(reporterSession(), list([await item(1)])))
    renderApp('/xuat-pdf')

    expect(
      await screen.findByText(
        'PDF xuất ra có thể có ảnh điểm chỉ của người bệnh (dữ liệu sinh trắc học). Chỉ lưu vào thư mục đã phân quyền, không chép ra USB.',
      ),
    ).toBeInTheDocument()
  })

  it('phiếu đã lên HIS thì cột Đã xuất ghi rõ lúc nào, để không tải tay lên HIS lần nữa (quyết định 206)', async () => {
    const items = [
      await item(1, { sentToHisAtUtc: new Date('2026-12-12T09:20:00').toISOString() }),
      await item(2, {
        sentToHisAtUtc: new Date('2026-12-12T09:21:00').toISOString(),
        lastExportedAtUtc: new Date('2026-12-12T08:00:00').toISOString(),
        exportCount: 1,
      }),
      await item(3),
    ]
    mockApi(pageRoutes(reporterSession(), list(items)))
    renderApp('/xuat-pdf')

    const row = (formNo: string) => within(screen.getByText(formNo).closest('tr')!)
    expect(await screen.findByText('PDT-2026-000001')).toBeInTheDocument()
    expect(row('PDT-2026-000001').getByText('Chưa xuất')).toBeInTheDocument()
    expect(row('PDT-2026-000001').getByText('Đã lên HIS 12/12/2026 09:20')).toBeInTheDocument()
    expect(row('PDT-2026-000002').getByText('Đã xuất')).toBeInTheDocument()
    expect(row('PDT-2026-000002').getByText('Đã lên HIS 12/12/2026 09:21')).toBeInTheDocument()
    expect(row('PDT-2026-000003').queryByText(/Đã lên HIS/)).not.toBeInTheDocument()
  })

  it('đóng hộp chọn thư mục: không xuất gì', async () => {
    Object.defineProperty(window, 'isSecureContext', { value: true, configurable: true })
    picker.showDirectoryPicker = vi.fn(async () => {
      throw new DOMException('Người dùng đóng hộp chọn.', 'AbortError')
    })
    const { calls } = mockApi(pageRoutes(reporterSession(), list([await item(1)]), { 'GET /api/v1/exports/pdf/f-1': pdfResponse('f-1') }))
    renderApp('/xuat-pdf')
    const user = userEvent.setup()

    await user.click(await screen.findByRole('button', { name: /Chọn thư mục và xuất 1 phiếu/ }))

    await waitFor(() => expect(picker.showDirectoryPicker).toHaveBeenCalled())
    expect(screen.queryByRole('dialog')).not.toBeInTheDocument()
    expect(calls.some((c) => c.path === '/api/v1/exports/pdf/f-1')).toBe(false)
  })

  it('trình duyệt không chọn được thư mục: cảnh báo, nút xuất bị mờ; vẫn tải được từng file', async () => {
    URL.createObjectURL = vi.fn(() => 'blob:test/1')
    URL.revokeObjectURL = vi.fn()
    const downloads: string[] = []
    vi.spyOn(HTMLAnchorElement.prototype, 'click').mockImplementation(function (this: HTMLAnchorElement) {
      downloads.push(this.download)
    })
    const { calls } = mockApi(
      pageRoutes(reporterSession(), list([await item(1)], { truncated: true }), { 'GET /api/v1/exports/pdf/f-1': pdfResponse('f-1') }),
    )
    renderApp('/xuat-pdf')
    const user = userEvent.setup()

    expect(await screen.findByText('TN0001-YT0001.pdf')).toBeInTheDocument()
    expect(screen.getByText('Trình duyệt này không chọn được thư mục để ghi file.')).toBeInTheDocument()
    expect(screen.getByRole('button', { name: /Chọn thư mục và xuất 1 phiếu/ })).toBeDisabled()
    expect(screen.getByText(/Chỉ hiện 500 phiếu hoàn tất sớm nhất/)).toBeInTheDocument()

    await user.click(screen.getByRole('button', { name: 'Tải PDF phiếu PDT-2026-000001' }))

    // Tải về thư mục tải xuống của trình duyệt, tên file theo quy tắc.
    await waitFor(() => expect(downloads).toEqual(['TN0001-YT0001.pdf']))
    expect(calls.some((c) => c.method === 'GET' && c.path === '/api/v1/exports/pdf/f-1')).toBe(true)
    expect(URL.createObjectURL).toHaveBeenCalledTimes(1)
  })

  it('quản trị sửa quy tắc đặt tên: xem trước tên file, lỗi máy chủ hiện dưới ô nhập, lưu xong danh sách tải lại', { timeout: 20_000 }, async () => {
    const saved: PdfFileNameRule = { ...defaultRule, rule: 'PDT_{SoPhieu}', isDefault: false, example: 'PDT_PDT-2026-000123.pdf' }
    const { calls } = mockApi(
      pageRoutes(adminSession(), list([await item(1)]), {
        'PUT /api/v1/exports/pdf/rule': (call: { body: unknown }) =>
          (call.body as { rule: string }).rule.includes('Sai')
            ? problem(400, 'Dữ liệu không hợp lệ.', {
                code: 'validation_failed',
                errors: { rule: ['Không có trường {Sai}. Các trường dùng được: {SoTiepNhan}, {MaNguoiBenh}, {SoPhieu}.'] },
              })
            : json(saved),
      }),
    )
    renderApp('/xuat-pdf')
    const user = userEvent.setup()

    const edit = await screen.findByRole('button', { name: /Sửa quy tắc/ })
    await waitFor(() => expect(edit).toBeEnabled())
    await user.click(edit)
    const dialog = await dialogTitled('Quy tắc đặt tên file PDF')
    const input = within(dialog).getByRole('textbox', { name: 'Quy tắc' })
    expect(input).toHaveValue('{SoTiepNhan}-{MaNguoiBenh}')
    expect(within(dialog).getByText('Ví dụ: TN0001-YT000123.pdf')).toBeInTheDocument()

    await user.clear(input)
    await user.paste('{Sai}')
    await user.click(within(dialog).getByRole('button', { name: 'Lưu' }))
    expect(await within(dialog).findByText(/Không có trường \{Sai\}/)).toBeInTheDocument()

    await user.clear(input)
    await user.type(input, 'PDT_')
    await user.click(within(dialog).getByRole('button', { name: '{SoPhieu}' }))
    expect(input).toHaveValue('PDT_{SoPhieu}')
    expect(within(dialog).getByText('Ví dụ: PDT_PDT-2026-000123.pdf')).toBeInTheDocument()

    await user.click(within(dialog).getByRole('button', { name: 'Dùng mặc định' }))
    expect(input).toHaveValue('{SoTiepNhan}-{MaNguoiBenh}')
    await user.clear(input)
    await user.paste('PDT_{SoPhieu}')
    await user.click(within(dialog).getByRole('button', { name: 'Lưu' }))

    expect(await screen.findByText('Đã lưu quy tắc đặt tên file.')).toBeInTheDocument()
    await waitFor(() => expect(screen.queryByRole('dialog')).not.toBeInTheDocument())
    expect(screen.getByText('PDT_{SoPhieu}.pdf')).toBeInTheDocument()
    expect(calls.filter((c) => c.method === 'PUT').map((c) => c.body)).toEqual([{ rule: '{Sai}' }, { rule: 'PDT_{SoPhieu}' }])
    // Tên file trong danh sách tính lại theo quy tắc mới.
    await waitFor(() => expect(calls.filter((c) => c.method === 'GET' && c.path === '/api/v1/exports/pdf')).toHaveLength(2))
  })

  it('phiếu đã gắn lượt tiếp nhận mà hồ sơ chưa có mã y tế: tự lấy mã trên HIS, tải lại danh sách, phiếu chưa lấy được hiện lý do (quyết định 127)', { timeout: 20_000 }, async () => {
    const noCode = { patientCode: null, fileName: null, sha256: null, problem: 'Hồ sơ người bệnh chưa có mã y tế.', canFillPatientCode: true }
    const before = [await item(1), await item(2, noCode), await item(3, noCode)]
    // Sau khi lấy mã: phiếu 2 có mã y tế (đặt được tên file), phiếu 3 vẫn chưa.
    const after = [before[0], await item(2), before[2]]
    let filled = false
    const { calls } = mockApi(
      pageRoutes(reporterSession(), list(before), {
        'GET /api/v1/exports/pdf': () => json(list(filled ? after : before)),
        'POST /api/v1/exports/pdf/patient-codes': () => {
          filled = true
          return json({
            updated: 1,
            problems: [{ formId: 'f-3', problem: 'Hồ sơ người bệnh chưa có mã y tế; các lượt tiếp nhận đã gắn mang mã người bệnh khác nhau trên HIS.' }],
            hisUnavailable: false,
          })
        },
      }),
    )
    renderApp('/xuat-pdf')
    const user = userEvent.setup()
    const fills = () => calls.filter((c) => c.method === 'POST' && c.path === '/api/v1/exports/pdf/patient-codes').map((c) => c.body)

    // Chỉ gửi các phiếu cần mã, một lần; xong thì báo, tải lại danh sách: phiếu 2 xuất được, phiếu 3 hiện lý do.
    expect(await screen.findByText('Đã cập nhật mã y tế từ HIS cho 1 hồ sơ người bệnh.')).toBeInTheDocument()
    expect(await screen.findByText('TN0002-YT0002.pdf')).toBeInTheDocument()
    expect(screen.getByText('Hồ sơ người bệnh chưa có mã y tế; các lượt tiếp nhận đã gắn mang mã người bệnh khác nhau trên HIS.')).toBeInTheDocument()
    expect(screen.getByText(/2 phiếu xuất được/)).toBeInTheDocument()
    expect(fills()).toEqual([{ formIds: ['f-2', 'f-3'] }])
    expect(screen.queryByText(/Đang lấy mã y tế từ HIS/)).not.toBeInTheDocument()

    // Danh sách tải lại không gửi lại phiếu đã thử; bấm Tải lại thì thử lại phiếu còn thiếu mã.
    await waitFor(() => expect(calls.filter((c) => c.method === 'GET' && c.path === '/api/v1/exports/pdf')).toHaveLength(2))
    expect(fills()).toHaveLength(1)
    await user.click(screen.getByRole('button', { name: /Tải lại/ }))
    await waitFor(() => expect(fills()).toEqual([{ formIds: ['f-2', 'f-3'] }, { formIds: ['f-3'] }]))
  })

  it('HIS không phản hồi: dừng gửi, các phiếu còn lại báo lý do; lỗi máy chủ thì báo, không gửi lại', { timeout: 20_000 }, async () => {
    const noCode = { patientCode: null, fileName: null, sha256: null, problem: 'Hồ sơ người bệnh chưa có mã y tế.', canFillPatientCode: true }
    const items = await Promise.all(Array.from({ length: 25 }, (_, i) => item(i + 1, noCode)))
    const unavailable = 'Hồ sơ người bệnh chưa có mã y tế; chưa lấy được mã từ HIS (HIS không phản hồi). Bấm Tải lại sau ít phút.'
    let failing = false
    const { calls } = mockApi(
      pageRoutes(reporterSession(), list(items), {
        'POST /api/v1/exports/pdf/patient-codes': (call: { body: unknown }) =>
          failing
            ? problem(500, 'Lỗi máy chủ (giả lập).')
            : json({
                updated: 0,
                problems: (call.body as { formIds: string[] }).formIds.map((formId) => ({ formId, problem: unavailable })),
                hisUnavailable: true,
              }),
      }),
    )
    renderApp('/xuat-pdf')
    const user = userEvent.setup()
    const fills = () => calls.filter((c) => c.method === 'POST' && c.path === '/api/v1/exports/pdf/patient-codes').map((c) => c.body as { formIds: string[] })

    // Lô đầu 20 phiếu; HIS không phản hồi nên không gửi 5 phiếu còn lại, mọi phiếu đều hiện lý do.
    await waitFor(() => expect(screen.getAllByText(unavailable)).toHaveLength(25))
    expect(fills().map((body) => body.formIds.length)).toEqual([20])
    expect(screen.queryByText(/Đã cập nhật mã y tế/)).not.toBeInTheDocument()

    // Tải lại: thử lại từ đầu; lỗi máy chủ thì báo lỗi, các phiếu giữ lý do của danh sách.
    failing = true
    await user.click(screen.getByRole('button', { name: /Tải lại/ }))
    expect(await screen.findByText(/Chưa lấy được mã y tế từ HIS: Lỗi máy chủ \(giả lập\)\./)).toBeInTheDocument()
    expect(fills().map((body) => body.formIds.length)).toEqual([20, 20])
    await waitFor(() => expect(screen.getAllByText('Hồ sơ người bệnh chưa có mã y tế.')).toHaveLength(25))
  })

  it('rời trang khi đang lấy mã y tế: hủy lần gửi đang chạy, không gửi lô sau, không báo; vào lại trang thì gửi lại từ đầu (quyết định 127)', { timeout: 20_000 }, async () => {
    const noCode = { patientCode: null, fileName: null, sha256: null, problem: 'Hồ sơ người bệnh chưa có mã y tế.', canFillPatientCode: true }
    const items = await Promise.all(Array.from({ length: 25 }, (_, i) => item(i + 1, noCode)))
    const his = slowPatientCodes(1)
    const { calls } = mockApi(pageRoutes(reporterSession(), list(items), { 'POST /api/v1/exports/pdf/patient-codes': his.handler }))
    const { router } = renderApp('/xuat-pdf')
    const fills = () => calls.filter((c) => c.method === 'POST' && c.path === '/api/v1/exports/pdf/patient-codes')
    const sizes = () => fills().map((c) => (c.body as { formIds: string[] }).formIds.length)

    await waitFor(() => expect(sizes()).toEqual([20]))
    await act(() => router.navigate('/trang-khong-co'))
    expect(screen.queryByText('PDT-2026-000001')).not.toBeInTheDocument()

    // Lần gửi đang chạy bị hủy; lô 5 phiếu còn lại không gửi, không có thông báo ở trang khác.
    expect(fills()[0].signal?.aborted).toBe(true)
    his.release()
    await new Promise((resolve) => setTimeout(resolve, 300))
    expect(sizes()).toEqual([20])
    expect(screen.queryByText(/mã y tế từ HIS/)).not.toBeInTheDocument()

    // Vào lại trang: gửi lại từ đầu, đủ hai lô, xong thì báo.
    await act(() => router.navigate('/xuat-pdf'))
    await waitFor(() => expect(sizes()).toEqual([20, 20]))
    his.release()
    await waitFor(() => expect(sizes()).toEqual([20, 20, 5]))
    his.release()
    expect(await screen.findByText('Đã cập nhật mã y tế từ HIS cho 2 hồ sơ người bệnh.')).toBeInTheDocument()
    expect(fills().slice(1).every((c) => c.signal?.aborted === false)).toBe(true)
  })

  it('StrictMode (lúc phát triển): vào lại trang có danh sách sẵn trong bộ nhớ vẫn gửi lấy mã y tế, một lần (quyết định 127)', { timeout: 20_000 }, async () => {
    const noCode = { patientCode: null, fileName: null, sha256: null, problem: 'Hồ sơ người bệnh chưa có mã y tế.', canFillPatientCode: true }
    const his = slowPatientCodes(0)
    const { calls } = mockApi(pageRoutes(reporterSession(), list([await item(1, noCode)]), { 'POST /api/v1/exports/pdf/patient-codes': his.handler }))
    const { router } = renderApp('/xuat-pdf', { strictMode: true })
    const fills = () => calls.filter((c) => c.method === 'POST' && c.path === '/api/v1/exports/pdf/patient-codes')

    await waitFor(() => expect(fills()).toHaveLength(1))
    his.release()
    await waitFor(() => expect(screen.queryByText(/Đang lấy mã y tế từ HIS/)).not.toBeInTheDocument())
    await act(() => router.navigate('/trang-khong-co'))
    await act(() => router.navigate('/xuat-pdf'))

    // Lần gắn hiệu ứng đầu bị gỡ trước khi kịp gửi; lần gắn lại gửi một lần, phiếu hiện là đang lấy tới khi có kết quả.
    await waitFor(() => expect(fills()).toHaveLength(2))
    expect(fills()[1].signal?.aborted).toBe(false)
    expect(screen.getByText(/Đang lấy mã y tế từ HIS cho 1 phiếu/)).toBeInTheDocument()
    his.release()
    await waitFor(() => expect(screen.queryByText(/Đang lấy mã y tế từ HIS/)).not.toBeInTheDocument())
    await new Promise((resolve) => setTimeout(resolve, 300))
    expect(fills()).toHaveLength(2)
  })

  it('bấm Tải lại khi phiếu còn chờ lượt lấy mã y tế: không gửi lại phiếu đó (quyết định 127)', { timeout: 20_000 }, async () => {
    const noCode = { patientCode: null, fileName: null, sha256: null, problem: 'Hồ sơ người bệnh chưa có mã y tế.', canFillPatientCode: true }
    const notExported = [await item(1, noCode), await item(2, noCode), await item(3, noCode)]
    const all = [...notExported, await item(4, { ...noCode, lastExportedAtUtc: '2026-12-12T03:00:00Z', exportCount: 1 })]
    const his = slowPatientCodes(0)
    const { calls } = mockApi(
      pageRoutes(reporterSession(), list(notExported), {
        'GET /api/v1/exports/pdf': (call: ApiCall) => json(list(call.search.includes('exported=false') ? notExported : all)),
        'POST /api/v1/exports/pdf/patient-codes': his.handler,
      }),
    )
    renderApp('/xuat-pdf')
    const user = userEvent.setup()
    const fills = () => calls.filter((c) => c.method === 'POST' && c.path === '/api/v1/exports/pdf/patient-codes').map((c) => (c.body as { formIds: string[] }).formIds)

    await waitFor(() => expect(fills()).toEqual([['f-1', 'f-2', 'f-3']]))
    // Hiện cả phiếu đã xuất: phiếu 4 xếp hàng sau lần gửi đang chạy và được tính là đang lấy.
    await user.click(screen.getByRole('radio', { name: 'Tất cả' }).closest('label')!)
    expect(await screen.findByText('PDT-2026-000004')).toBeInTheDocument()
    expect(await screen.findByText(/Đang lấy mã y tế từ HIS cho 4 phiếu/)).toBeInTheDocument()
    await waitFor(() => expect(screen.getByRole('button', { name: /Tải lại/ })).not.toHaveClass('ant-btn-loading'))
    await user.click(screen.getByRole('button', { name: /Tải lại/ }))
    await waitFor(() => expect(calls.filter((c) => c.method === 'GET' && c.path === '/api/v1/exports/pdf')).toHaveLength(3))

    his.release()
    await waitFor(() => expect(fills()).toEqual([['f-1', 'f-2', 'f-3'], ['f-4']]))
    his.release()
    await waitFor(() => expect(screen.queryByText(/Đang lấy mã y tế từ HIS/)).not.toBeInTheDocument())
    expect(fills()).toEqual([['f-1', 'f-2', 'f-3'], ['f-4']])
  })

  it('tài khoản không có quyền xuất dữ liệu thấy trang 403', async () => {
    mockApi(baseRoutes(session()))
    renderApp('/xuat-pdf')

    expect(await screen.findByText('Bạn không có quyền truy cập')).toBeInTheDocument()
  })

  it('phiếu nhận định ngoại trú (quyết định 142): chọn loại phiếu, xuất bằng API riêng; phiếu ký lại sau khi xuất thì xuất tiếp, không hỏi lại', { timeout: 20_000 }, async () => {
    const folder = new FakeFolder({})
    Object.defineProperty(window, 'isSecureContext', { value: true, configurable: true })
    picker.showDirectoryPicker = vi.fn(async () => folder.handle)
    const assessment = { formNo: 'NDNT-2026-000001', templateCode: 'QT-KNGT-BM10', templateName: 'Phiếu nhận định', folder: 'QT-KNGT-BM10' }
    const items = [
      await item(1, assessment),
      await item(2, { ...assessment, formNo: 'NDNT-2026-000002', lastExportedAtUtc: '2026-12-11T02:00:00Z', exportCount: 1, exportOutdated: true }),
    ]
    const viewer = session({
      ...reporterSession().user!,
      permissions: [Permissions.ExportsRun, Permissions.AssessmentsRead],
    })
    const { calls } = mockApi(
      pageRoutes(viewer, list([await item(9)]), {
        'GET /api/v1/exports/assessment-pdf': list(items),
        'GET /api/v1/exports/assessment-pdf/f-1': pdfResponse('f-1'),
        'GET /api/v1/exports/assessment-pdf/f-2': pdfResponse('f-2'),
        'POST /api/v1/exports/assessment-pdf/f-1/exported': noContent,
        'POST /api/v1/exports/assessment-pdf/f-2/exported': noContent,
      }),
    )
    renderApp('/xuat-pdf')
    const user = userEvent.setup()

    expect(await screen.findByText('TN0009-YT0009.pdf')).toBeInTheDocument()
    await user.click(screen.getByRole('radio', { name: 'Phiếu nhận định ngoại trú' }).closest('label')!)

    expect(await screen.findByRole('link', { name: 'NDNT-2026-000001' })).toHaveAttribute('href', '/nhan-dinh-ngoai-tru/f-1')
    expect(screen.queryByText('TN0009-YT0009.pdf')).not.toBeInTheDocument()
    expect(calls.find((c) => c.path === '/api/v1/exports/assessment-pdf')?.search).toBe('?exported=false')
    expect(screen.getByText('Ký lại, cần xuất lại')).toBeInTheDocument()
    expect(screen.getByText(/thông tin sức khỏe của người bệnh/)).toBeInTheDocument()
    expect(screen.queryByLabelText('Mẫu phiếu')).not.toBeInTheDocument()

    await user.click(screen.getByRole('button', { name: /Chọn thư mục và xuất 2 phiếu/ }))

    expect(await screen.findByText('Đã xuất xong.')).toBeInTheDocument()
    expect(screen.queryByText('Xuất lại phiếu đã xuất?')).not.toBeInTheDocument()
    expect(calls.filter((c) => c.method === 'POST' && c.path.endsWith('/exported')).map((c) => c.path)).toEqual([
      '/api/v1/exports/assessment-pdf/f-1/exported',
      '/api/v1/exports/assessment-pdf/f-2/exported',
    ])
    expect(calls.some((c) => c.path.startsWith('/api/v1/exports/pdf/f-'))).toBe(false)
  })

  const viewerSession = () =>
    session({ ...reporterSession().user!, permissions: [Permissions.ExportsRun, Permissions.AssessmentsRead] })

  it('mặc định thấy mọi loại phiếu trong một danh sách theo giờ hoàn tất, xuất chung một lần, mỗi phiếu qua API của loại đó (quyết định 187)', { timeout: 20_000 }, async () => {
    const folder = new FakeFolder({})
    Object.defineProperty(window, 'isSecureContext', { value: true, configurable: true })
    picker.showDirectoryPicker = vi.fn(async () => folder.handle)
    const nurse = await item(2, { formNo: 'NDNT-2026-000002', templateCode: 'QT-KNGT-BM10', folder: 'QT-KNGT-BM10', completedAtUtc: '2026-12-12T01:00:00Z' })
    const doctor = await item(3, { formNo: 'NDBS-2026-000003', templateCode: 'QT-KNGT-BM10-BS', folder: 'QT-KNGT-BM10-BS', completedAtUtc: '2026-12-12T03:00:00Z' })
    const { calls } = mockApi(
      pageRoutes(viewerSession(), list([await item(1)]), {
        'GET /api/v1/exports/assessment-pdf': list([nurse, doctor]),
        'GET /api/v1/exports/pdf/f-1': pdfResponse('f-1'),
        'GET /api/v1/exports/assessment-pdf/f-2': pdfResponse('f-2'),
        'GET /api/v1/exports/assessment-pdf/f-3': pdfResponse('f-3'),
        'POST /api/v1/exports/pdf/f-1/exported': noContent,
        'POST /api/v1/exports/assessment-pdf/f-2/exported': noContent,
        'POST /api/v1/exports/assessment-pdf/f-3/exported': noContent,
      }),
    )
    renderApp('/xuat-pdf')
    const user = userEvent.setup()

    expect(await screen.findByRole('link', { name: 'NDNT-2026-000002' })).toHaveAttribute('href', '/nhan-dinh-ngoai-tru/f-2')
    expect(screen.getAllByRole('link', { name: /^(PDT|NDNT|NDBS)-/ }).map((link) => link.textContent)).toEqual([
      'NDNT-2026-000002',
      'PDT-2026-000001',
      'NDBS-2026-000003',
    ])
    expect(screen.getByRole('link', { name: 'PDT-2026-000001' })).toHaveAttribute('href', '/phieu-dong-thuan/f-1')
    // Trong test, Ant Design gán cùng tên cho hai nhóm nút chọn nên không xét checked được.
    expect(screen.getByRole('radio', { name: 'Tất cả phiếu' }).closest('label')).toHaveClass('ant-segmented-item-selected')
    expect(screen.getByText(/thông tin sức khỏe, có thể có ảnh điểm chỉ/)).toBeInTheDocument()

    await user.click(screen.getByRole('button', { name: /Chọn thư mục và xuất 3 phiếu/ }))

    expect(await screen.findByText('Đã xuất xong.')).toBeInTheDocument()
    expect(calls.filter((c) => c.method === 'POST' && c.path.endsWith('/exported')).map((c) => c.path)).toEqual([
      '/api/v1/exports/assessment-pdf/f-2/exported',
      '/api/v1/exports/pdf/f-1/exported',
      '/api/v1/exports/assessment-pdf/f-3/exported',
    ])
  })

  it('giấy cam kết nhập viện chung loại với phiếu đăng ký khám, số phiếu mở ở danh sách nội trú (quyết định 202)', async () => {
    const inpatient = await item(2, { templateCode: '40-BV2', templateName: 'Giấy cam kết nhập viện (giả lập)', folder: '40-BV2' })
    mockApi(pageRoutes(viewerSession(), list([await item(1), inpatient]), { 'GET /api/v1/exports/assessment-pdf': list([]) }))
    renderApp('/xuat-pdf?loai=dang-ky')

    expect(await screen.findByRole('link', { name: 'PDT-2026-000002' })).toHaveAttribute('href', '/phieu-nhap-vien/f-2')
    expect(screen.getByRole('link', { name: 'PDT-2026-000001' })).toHaveAttribute('href', '/phieu-dong-thuan/f-1')
    expect(screen.getByText('Phiếu đăng ký khám, cam kết nhập viện').closest('label')).toHaveClass('ant-segmented-item-selected')
  })

  it('tất cả phiếu: một loại tải lỗi thì báo đúng loại đó, loại kia vẫn hiện; HIS không phản hồi thì không gửi tiếp loại sau (quyết định 187)', { timeout: 20_000 }, async () => {
    const noCode = { patientCode: null, fileName: null, sha256: null, problem: 'Hồ sơ người bệnh chưa có mã y tế.', canFillPatientCode: true }
    let broken = true
    const assessments = list([await item(2, { ...noCode, formNo: 'NDNT-2026-000002' })])
    const { calls } = mockApi(
      pageRoutes(viewerSession(), list([await item(1, noCode)]), {
        'GET /api/v1/exports/assessment-pdf': () => (broken ? problem(403, 'Không có quyền (giả lập).', { code: 'assessments.forbidden' }) : json(assessments)),
        'POST /api/v1/exports/pdf/patient-codes': { updated: 0, problems: [], hisUnavailable: true },
        'POST /api/v1/exports/assessment-pdf/patient-codes': { updated: 0, problems: [], hisUnavailable: true },
      }),
    )
    renderApp('/xuat-pdf')
    const user = userEvent.setup()

    expect(await screen.findByText(/Chưa tải được Phiếu nhận định ngoại trú: Không có quyền/)).toBeInTheDocument()
    expect(screen.getByText('PDT-2026-000001')).toBeInTheDocument()
    const fills = () => calls.filter((c) => c.path.endsWith('/patient-codes')).map((c) => c.path)
    await waitFor(() => expect(fills()).toEqual(['/api/v1/exports/pdf/patient-codes']))

    broken = false
    await user.click(screen.getByRole('radio', { name: 'Phiếu đăng ký khám, cam kết nhập viện' }).closest('label')!)
    await waitFor(() => expect(fills()).toHaveLength(2))
    await user.click(screen.getByRole('radio', { name: 'Tất cả phiếu' }).closest('label')!)

    expect(await screen.findByText('NDNT-2026-000002')).toBeInTheDocument()
    await waitFor(() => expect(fills().length).toBeGreaterThanOrEqual(3))
    await waitFor(() => expect(screen.queryByText(/Đang lấy mã y tế từ HIS/)).not.toBeInTheDocument())
    expect(screen.getByText('PDT-2026-000001')).toBeInTheDocument()
  })

  it('không có quyền xem phiếu nhận định: không có loại phiếu này, kể cả khi mở bằng địa chỉ', async () => {
    const { calls } = mockApi(pageRoutes(reporterSession(), list([await item(1)])))
    renderApp('/xuat-pdf?loai=nhan-dinh')

    expect(await screen.findByText('TN0001-YT0001.pdf')).toBeInTheDocument()
    expect(screen.queryByText('Phiếu nhận định ngoại trú')).not.toBeInTheDocument()
    expect(calls.some((c) => c.path.includes('assessment-pdf'))).toBe(false)
  })
})
