import { screen, waitFor, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { describe, expect, it, vi } from 'vitest'
import type { AssetConfiguration, AssetImportResult } from '../../api/equipment'
import {
  choose,
  detail,
  dialogTitled,
  equipmentRoutes,
  item,
  itSession,
  lastCall,
  nurseSession,
  page,
  technicianSession,
} from '../../test/equipmentFixtures'
import { baseRoutes } from '../../test/fixtures'
import { mockApi, type ApiCall } from '../../test/mockApi'
import { renderApp } from '../../test/renderApp'

/** Xuất, nhập danh sách thiết bị bằng Excel và lấy cấu hình máy bằng công cụ (quyết định 72). Dữ liệu giả lập. */
const XLSX = 'application/vnd.openxmlformats-officedocument.spreadsheetml.sheet'

const excel = (fileName: string) => () =>
  new Response('PK-gia-lap', {
    headers: { 'Content-Type': XLSX, 'Content-Disposition': `attachment; filename=${fileName}; filename*=UTF-8''${fileName}` },
  })

/** Hộp Lấy cấu hình từ máy (mở chồng lên hộp cấu hình nên tìm theo ô dán kết quả, không theo tiêu đề). */
const toolDialog = async () => (await screen.findByLabelText('Kết quả của công cụ')).closest('[role="dialog"]') as HTMLElement

/** Tên các file được tải về (saveBlob bấm vào thẻ a có thuộc tính download). */
function captureDownloads() {
  const saved: string[] = []
  URL.createObjectURL = vi.fn(() => 'blob:test/tai-ve')
  URL.revokeObjectURL = vi.fn()
  vi.spyOn(HTMLAnchorElement.prototype, 'click').mockImplementation(function (this: HTMLAnchorElement) {
    saved.push(this.download)
  })
  return saved
}

const REPORT = [
  'CẤU HÌNH MÁY TÍNH',
  'Lấy lúc: 01/12/2026 11:36 bằng công cụ lay-cau-hinh-may.ps1',
  'Tên máy: PC-NOI-01',
  'Địa chỉ IP: 10.20.1.11',
  'Địa chỉ MAC: AA:BB:CC:DD:EE:01',
  'CPU: Intel(R) Core(TM) i5-10500 CPU @ 3.10GHz (6 nhân, 12 luồng)',
  'RAM: 16 GB DDR4 (2 x 8 GB, 2666 MHz)',
  'Ổ cứng: SSD NVMe 512 GB + HDD 1 TB',
  'Hệ điều hành: Windows 10 Pro 22H2 (64-bit), bản dựng 19045',
  'Hãng sản xuất: Dell Inc.',
  'Model: OptiPlex 3080',
  'Số serial: GL3080A1',
  '',
  'CHI TIẾT',
  'Bo mạch chủ: Dell Inc. 0J37VM',
  'Card mạng: Intel(R) Ethernet Connection I219-LM, IP 10.20.1.11, MAC AA:BB:CC:DD:EE:01',
].join('\r\n')

const IMPORT_ROWS: AssetImportResult['rows'] = [
  { row: 2, code: null, name: 'Máy tính quầy 1 (giả lập)', typeName: 'Máy tính để bàn', departmentName: 'Khoa Nội tổng hợp', status: 'InUse' },
  { row: 3, code: 'MIN-CU-01', name: 'Máy in dự phòng (giả lập)', typeName: 'Máy in', departmentName: null, status: 'InStock' },
]

describe('Xuất, nhập Excel danh sách thiết bị', () => {
  it('khoa xuất Excel theo bộ lọc đang chọn; không có nút Nhập Excel', { timeout: 30_000 }, async () => {
    const user = userEvent.setup()
    const downloads = captureDownloads()
    const { calls } = mockApi({
      ...baseRoutes(nurseSession()),
      ...equipmentRoutes,
      'GET /api/v1/equipment/assets': page([item()]),
      'GET /api/v1/equipment/assets/export': excel('danh-sach-thiet-bi-20261201-1000.xlsx'),
    })
    renderApp('/thiet-bi/tai-san')

    await screen.findByRole('link', { name: 'DEMO-PC-02' })
    expect(screen.queryByRole('button', { name: /Nhập Excel/ })).not.toBeInTheDocument()
    await choose(user, document.body, 'Trạng thái', 'Đang sử dụng')
    await choose(user, document.body, 'Loại thiết bị', 'Máy tính để bàn')
    await user.click(screen.getByRole('button', { name: /Xuất Excel/ }))

    await waitFor(() => expect(downloads).toEqual(['danh-sach-thiet-bi-20261201-1000.xlsx']))
    // Bộ lọc như danh sách, không chia trang (máy chủ xuất mọi tài sản theo điều kiện).
    expect(lastCall(calls, 'GET', '/api/v1/equipment/assets/export')?.search).toBe('?typeId=t-pc&status=InUse')
  })

  it(
    'Phòng CNTT nhập Excel: tải file mẫu; file sai thì báo ngay; file lỗi liệt kê lỗi theo dòng; file đúng xem trước rồi nhập',
    { timeout: 30_000 },
    async () => {
      const user = userEvent.setup({ applyAccept: false })
      const downloads = captureDownloads()
      const checked = (fileName: string): AssetImportResult =>
        fileName === 'thiet-bi-loi.xlsx'
          ? {
              committed: false,
              rowCount: 4,
              errors: [
                { row: 3, column: 'Loại thiết bị (*)', message: 'Không có loại thiết bị "Bàn ủi" (xem trang Hướng dẫn của file mẫu).' },
                { row: 3, column: null, message: 'Ngày đưa vào sử dụng không được trước ngày mua.' },
                { row: 5, column: 'Số serial', message: 'Số serial SN-0002 đã có ở tài sản DEMO-PC-02.' },
              ],
              rows: IMPORT_ROWS,
            }
          : { committed: false, rowCount: 2, errors: [], rows: IMPORT_ROWS }
      const { calls } = mockApi({
        ...baseRoutes(itSession()),
        ...equipmentRoutes,
        'GET /api/v1/equipment/assets': page([item()]),
        'GET /api/v1/equipment/assets/import-template': excel('mau-nhap-thiet-bi.xlsx'),
        'POST /api/v1/equipment/assets/import': (call: ApiCall) => {
          const body = call.body as { fileName: string; commit: boolean }
          return body.commit
            ? { committed: true, rowCount: 2, errors: [], rows: [{ ...IMPORT_ROWS[0], code: 'PC-NOI-2026-00003' }, IMPORT_ROWS[1]] }
            : checked(body.fileName)
        },
      })
      renderApp('/thiet-bi/tai-san')

      await user.click(await screen.findByRole('button', { name: /Nhập Excel/ }))
      const dialog = await dialogTitled('Nhập danh sách thiết bị từ Excel')
      const importButton = () => within(dialog).getByRole('button', { name: /^Nhập/ })
      expect(importButton()).toBeDisabled()
      await user.click(within(dialog).getByRole('button', { name: /Tải file mẫu/ }))
      await waitFor(() => expect(downloads).toEqual(['mau-nhap-thiet-bi.xlsx']))

      const fileInput = within(dialog).getByLabelText('Chọn file Excel')
      await user.upload(fileInput, new File(['cu'], 'danh-sach-cu.xls', { type: 'application/vnd.ms-excel' }))
      expect(await within(dialog).findByText(/Chọn file Excel dạng \.xlsx/)).toBeInTheDocument()
      await user.upload(fileInput, new File([new Uint8Array(1024 * 1024 + 1)], 'qua-lon.xlsx', { type: XLSX }))
      expect(await within(dialog).findByText('File quá 1 MB; hãy chia thành nhiều file nhỏ hơn.')).toBeInTheDocument()
      expect(lastCall(calls, 'POST', '/api/v1/equipment/assets/import')).toBeUndefined()

      await user.upload(fileInput, new File(['PK-gia-lap'], 'thiet-bi-loi.xlsx', { type: XLSX }))
      expect(await within(dialog).findByText('File có lỗi ở 2 dòng (trên 4 dòng); chưa nhập dòng nào. Sửa file rồi chọn lại.')).toBeInTheDocument()
      expect(lastCall(calls, 'POST', '/api/v1/equipment/assets/import')?.body).toEqual({
        fileName: 'thiet-bi-loi.xlsx',
        contentBase64: `data:${XLSX};base64,${btoa('PK-gia-lap')}`,
        commit: false,
      })
      expect(within(dialog).getByText('Không có loại thiết bị "Bàn ủi" (xem trang Hướng dẫn của file mẫu).')).toBeInTheDocument()
      expect(within(dialog).getByText('Số serial SN-0002 đã có ở tài sản DEMO-PC-02.')).toBeInTheDocument()
      expect(importButton()).toBeDisabled()

      await user.upload(fileInput, new File(['PK-gia-lap'], 'thiet-bi.xlsx', { type: XLSX }))
      expect(await within(dialog).findByText('File hợp lệ: 2 thiết bị. Xem lại rồi bấm Nhập 2 thiết bị.')).toBeInTheDocument()
      expect(within(dialog).queryByText(/File có lỗi/)).not.toBeInTheDocument()
      expect(within(dialog).getByText('Tự sinh')).toBeInTheDocument()
      expect(within(dialog).getByText('Kho Phòng CNTT')).toBeInTheDocument()
      const listCalls = calls.filter((c) => c.path === '/api/v1/equipment/assets').length

      await user.click(within(dialog).getByRole('button', { name: 'Nhập 2 thiết bị' }))
      expect(await screen.findByText('Đã nhập 2 thiết bị.')).toBeInTheDocument()
      expect(lastCall(calls, 'POST', '/api/v1/equipment/assets/import')?.body).toMatchObject({ fileName: 'thiet-bi.xlsx', commit: true })
      await waitFor(() => expect(screen.queryByText('Nhập danh sách thiết bị từ Excel')).not.toBeInTheDocument())
      await waitFor(() => expect(calls.filter((c) => c.path === '/api/v1/equipment/assets').length).toBeGreaterThan(listCalls))
    },
  )
})

describe('Lấy cấu hình từ máy', () => {
  it(
    'kỹ thuật viên tải công cụ, dán kết quả, xem trước; điền các ô cấu hình và Chi tiết cấu hình rồi lưu',
    { timeout: 30_000 },
    async () => {
      const user = userEvent.setup()
      const downloads = captureDownloads()
      let current = detail({ canEdit: false })
      const { calls } = mockApi({
        ...baseRoutes(technicianSession()),
        ...equipmentRoutes,
        'GET /api/v1/equipment/assets/a-1': () => current,
        'PUT /api/v1/equipment/assets/a-1/configuration': (call: ApiCall) => {
          current = detail({ canEdit: false, configuration: call.body as AssetConfiguration })
          return current
        },
      })
      renderApp('/thiet-bi/tai-san/a-1')

      await user.click(await screen.findByRole('button', { name: /Cấu hình máy/ }))
      const form = await dialogTitled('Cấu hình máy DEMO-PC-02')
      await user.click(within(form).getByRole('button', { name: /Lấy cấu hình từ máy/ }))
      const tool = await toolDialog()
      expect(within(tool).getByText('Lấy cấu hình từ máy', { selector: '.ant-modal-title' })).toBeInTheDocument()
      await user.click(within(tool).getByRole('button', { name: /Tải công cụ/ }))
      expect(downloads).toEqual(['lay-cau-hinh-may.ps1'])

      const pasted = within(tool).getByLabelText('Kết quả của công cụ')
      await user.click(pasted)
      await user.paste('Đây không phải kết quả: thử dán nhầm')
      expect(within(tool).getByText(/Không nhận ra kết quả của công cụ lấy cấu hình/)).toBeInTheDocument()
      expect(within(tool).getByRole('button', { name: 'Điền vào hồ sơ' })).toBeDisabled()

      await user.clear(pasted)
      await user.paste(REPORT)
      expect(await within(tool).findByText('16 GB DDR4 (2 x 8 GB, 2666 MHz)')).toBeInTheDocument()
      expect(within(tool).getByText('16 dòng')).toBeInTheDocument()
      // Sửa cấu hình máy đã có hồ sơ: không đổi hãng, model, serial.
      expect(within(tool).queryByText(/Dell Inc\. \(điền khi ô đang trống\)/)).not.toBeInTheDocument()
      await user.click(within(tool).getByRole('button', { name: 'Điền vào hồ sơ' }))

      await waitFor(() => expect(within(form).getByLabelText('Tên máy')).toHaveValue('PC-NOI-01'))
      expect(within(form).getByLabelText('Chi tiết cấu hình')).toHaveValue(REPORT.replace(/\r\n/g, '\n'))
      await user.click(within(form).getByRole('button', { name: 'Lưu' }))

      await waitFor(() => expect(lastCall(calls, 'PUT', '/api/v1/equipment/assets/a-1/configuration')).toBeDefined())
      expect(lastCall(calls, 'PUT', '/api/v1/equipment/assets/a-1/configuration')?.body).toEqual({
        hostname: 'PC-NOI-01',
        ipAddress: '10.20.1.11',
        macAddress: 'AA:BB:CC:DD:EE:01',
        cpu: 'Intel(R) Core(TM) i5-10500 CPU @ 3.10GHz (6 nhân, 12 luồng)',
        ram: '16 GB DDR4 (2 x 8 GB, 2666 MHz)',
        storage: 'SSD NVMe 512 GB + HDD 1 TB',
        operatingSystem: 'Windows 10 Pro 22H2 (64-bit), bản dựng 19045',
        license: null,
        software: null,
        detail: REPORT.replace(/\r\n/g, '\n'),
      })
      await waitFor(() => expect(screen.queryByText('Cấu hình máy DEMO-PC-02')).not.toBeInTheDocument())
      expect(await screen.findByText(/Bo mạch chủ: Dell Inc\. 0J37VM/)).toBeInTheDocument()
    },
  )

  it('lập hồ sơ: điền hãng, số serial vào ô trống, giữ model đã gõ tay', { timeout: 30_000 }, async () => {
    const user = userEvent.setup()
    mockApi({ ...baseRoutes(itSession()), ...equipmentRoutes, 'GET /api/v1/equipment/assets': page([]) })
    renderApp('/thiet-bi/tai-san')

    await user.click(await screen.findByRole('button', { name: /Lập hồ sơ/ }))
    const form = await dialogTitled('Lập hồ sơ tài sản')
    await user.type(within(form).getByLabelText('Model'), 'Model gõ tay')
    await user.click(within(form).getByText('Cấu hình máy (không bắt buộc)'))
    await user.click(within(form).getByRole('button', { name: /Lấy cấu hình từ máy/ }))
    const tool = await toolDialog()
    await user.click(within(tool).getByLabelText('Kết quả của công cụ'))
    await user.paste(REPORT)
    expect(await within(tool).findByText('Dell Inc. (điền khi ô đang trống)')).toBeInTheDocument()
    await user.click(within(tool).getByRole('button', { name: 'Điền vào hồ sơ' }))

    await waitFor(() => expect(within(form).getByLabelText('Hãng sản xuất')).toHaveValue('Dell Inc.'))
    expect(within(form).getByLabelText('Model')).toHaveValue('Model gõ tay')
    expect(within(form).getByLabelText('Số serial')).toHaveValue('GL3080A1')
    expect(within(form).getByLabelText('Địa chỉ IP')).toHaveValue('10.20.1.11')
  })
})
