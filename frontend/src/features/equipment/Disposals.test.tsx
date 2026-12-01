import { screen, waitFor, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import dayjs from 'dayjs'
import { afterEach, describe, expect, it, vi } from 'vitest'
import type { Disposal, DisposalItem, DisposalListItem, RecoveredDisk } from '../../api/equipmentDisposals'
import { Permissions } from '../../auth/permissions'
import {
  choose,
  dialogTitled,
  equipmentRoutes,
  expectTableFitsLaptop,
  item,
  itSession,
  lastCall,
  page,
  technicianSession,
} from '../../test/equipmentFixtures'
import { baseRoutes, session } from '../../test/fixtures'
import { mockApi, problem, type ApiCall } from '../../test/mockApi'
import { renderApp } from '../../test/renderApp'

// Dữ liệu giả lập cho test (không phải dữ liệu thật).
const directorSession = () =>
  session({
    id: 'u-lanhdao',
    userName: 'lanhdao.demo',
    fullName: 'Lãnh đạo Demo',
    departmentId: 'd-khth',
    departmentName: 'Phòng Kế hoạch tổng hợp',
    roles: [{ id: 'r-director', code: 'EQUIPMENT_DIRECTOR', name: 'Lãnh đạo (thiết bị CNTT)' }],
    permissions: [Permissions.EquipmentDirector],
  })

const today = dayjs().format('YYYY-MM-DD')

const pcItem = (overrides: Partial<DisposalItem> = {}): DisposalItem => ({
  assetId: 'a-1',
  assetCode: 'DEMO-PC-02',
  assetName: 'Máy tính điều dưỡng (giả lập)',
  serialNumber: 'SN-0002',
  cost: 15_200_000,
  departmentName: 'Khoa Nội tổng hợp',
  previousStatus: 'Broken',
  hasStorage: true,
  diskSerial: null,
  diskRemovedBy: null,
  diskRemovedOn: null,
  diskStoragePlace: null,
  diskHandling: null,
  destroyedOn: null,
  destructionMinutes: null,
  ...overrides,
})

const printerItem: DisposalItem = {
  ...pcItem(),
  assetId: 'a-2',
  assetCode: 'DEMO-MIN-01',
  assetName: 'Máy in hành chính (giả lập)',
  serialNumber: null,
  cost: 6_800_000,
  previousStatus: 'InUse',
  hasStorage: false,
}

const disposal = (overrides: Partial<Disposal> = {}): Disposal => ({
  id: 'tl-1',
  number: 'TL-2026-000001',
  reason: 'Hỏng nặng, hết khấu hao (giả lập)',
  status: 'PendingApproval',
  totalCost: 22_000_000,
  createdAtUtc: '2026-12-01T01:00:00Z',
  createdByName: 'Phòng CNTT Demo',
  decisionNumber: null,
  decisionDate: null,
  approvedByName: null,
  approvedAtUtc: null,
  method: null,
  disposedOn: null,
  recipient: null,
  proceeds: 0,
  completionNote: null,
  completedByName: null,
  completedAtUtc: null,
  closeReason: null,
  closedAtUtc: null,
  missingDisks: 1,
  items: [printerItem, pcItem()],
  entries: [
    { id: 'e-1', kind: 'Created', text: 'Lập hồ sơ thanh lý 2 tài sản: Hỏng nặng, hết khấu hao (giả lập)', actorName: 'Phòng CNTT Demo', atUtc: '2026-12-01T01:00:00Z' },
  ],
  actions: { recordDisk: true, decide: false, cancel: true, complete: false },
  ...overrides,
})

const listItem = (overrides: Partial<DisposalListItem> = {}): DisposalListItem => ({
  id: 'tl-1',
  number: 'TL-2026-000001',
  reason: 'Hỏng nặng, hết khấu hao (giả lập)',
  assetCount: 2,
  assetSummary: 'DEMO-MIN-01, DEMO-PC-02',
  totalCost: 22_000_000,
  status: 'PendingApproval',
  missingDisks: 1,
  createdAtUtc: '2026-12-01T01:00:00Z',
  createdByName: 'Phòng CNTT Demo',
  decisionNumber: null,
  completedAtUtc: null,
  ...overrides,
})

const disk: RecoveredDisk = {
  disposalId: 'tl-1',
  disposalNumber: 'TL-2026-000001',
  disposalStatus: 'Completed',
  assetId: 'a-1',
  assetCode: 'DEMO-PC-02',
  assetName: 'Máy tính điều dưỡng (giả lập)',
  serial: 'WD-0002',
  removedBy: 'Kỹ thuật viên CNTT Demo',
  removedOn: '2026-12-08',
  storagePlace: 'Kho thiết bị',
  handling: 'Stored',
  destroyedOn: null,
  destructionMinutes: null,
}

const transferPage = (items: DisposalListItem[]) => ({ items, page: 1, pageSize: 20, totalCount: items.length, totalPages: 1 })

describe('Thanh lý thiết bị CNTT', () => {
  afterEach(() => {
    vi.restoreAllMocks()
  })

  it('Phòng CNTT xem hồ sơ đang xử lý, lập hồ sơ (tìm tài sản mọi khoa), xem ổ thu hồi', { timeout: 30_000 }, async () => {
    const user = userEvent.setup()
    const { calls } = mockApi({
      ...baseRoutes(itSession()),
      ...equipmentRoutes,
      'GET /api/v1/equipment/disposals': transferPage([listItem()]),
      'GET /api/v1/equipment/disposals/disks': (call: ApiCall) => (call.search.includes('stored=true') ? [disk] : [disk, { ...disk, assetId: 'a-5', serial: 'WD-0009', handling: 'Destroyed', destroyedOn: '2026-12-20', destructionMinutes: 'BB-02' }]),
      'GET /api/v1/equipment/assets': page([
        item(),
        item({ id: 'a-3', code: 'DEMO-SW-01', name: 'Switch tầng 2 (giả lập)', status: 'UnderRepair' }),
        item({ id: 'a-4', code: 'DEMO-LAP-01', name: 'Máy tính xách tay (giả lập)', departmentId: null, departmentName: null, status: 'InStock' }),
      ]),
      'POST /api/v1/equipment/disposals': (call: ApiCall) =>
        (call.body as { reason: string }).reason.includes('lỗi')
          ? problem(422, 'Tài sản DEMO-PC-02 thuộc đợt kiểm kê đang mở (Kiểm kê cuối năm): khóa sổ đợt kiểm kê trước.')
          : disposal(),
      'GET /api/v1/equipment/disposals/tl-1': disposal(),
    })
    renderApp('/thiet-bi/thanh-ly')

    const disposalRow = (await screen.findByText('TL-2026-000001')).closest('tr') as HTMLElement
    expect(screen.getByRole('radio', { name: 'Đang xử lý' }).closest('.ant-segmented')).toHaveClass('equipment-views')
    expect(screen.getByText('1 thiết bị chưa tháo ổ')).toBeInTheDocument()
    expect(screen.getByText('2 tài sản, 22.000.000 đ')).toBeInTheDocument()
    // Bảng vừa màn hình 1366 px (quyết định 77): người lập ghi dưới số hồ sơ.
    expect(within(disposalRow).getByText('Phòng CNTT Demo')).toBeInTheDocument()
    expectTableFitsLaptop(disposalRow)

    await user.click(screen.getByRole('button', { name: /Lập hồ sơ thanh lý/ }))
    const dialog = await dialogTitled('Lập hồ sơ thanh lý')
    await user.click(within(dialog).getByLabelText('Tài sản'))
    expect(await screen.findByTitle('DEMO-LAP-01 · Máy tính xách tay (giả lập) (Kho thiết bị, trong kho)')).toBeInTheDocument()
    expect(screen.getByTitle('DEMO-SW-01 · Switch tầng 2 (giả lập) (Khoa Nội tổng hợp, đang sửa chữa)').closest('.ant-select-item')).toHaveClass('ant-select-item-option-disabled')
    await user.click(screen.getByTitle('DEMO-PC-02 · Máy tính điều dưỡng (giả lập) (Khoa Nội tổng hợp, đang sử dụng)'))
    await user.type(within(dialog).getByLabelText('Lý do thanh lý'), 'Thử lỗi')
    await user.click(within(dialog).getByRole('button', { name: 'Lập hồ sơ' }))
    expect(await within(dialog).findByText(/thuộc đợt kiểm kê đang mở/)).toBeInTheDocument()
    await user.clear(within(dialog).getByLabelText('Lý do thanh lý'))
    await user.type(within(dialog).getByLabelText('Lý do thanh lý'), 'Hỏng nặng')
    await user.click(within(dialog).getByRole('button', { name: 'Lập hồ sơ' }))
    await waitFor(() => expect(lastCall(calls, 'POST', '/api/v1/equipment/disposals')?.body).toEqual({ assetIds: ['a-1'], reason: 'Hỏng nặng' }))
    expect(await screen.findByRole('heading', { name: 'Hồ sơ TL-2026-000001' })).toBeInTheDocument()
    expect(screen.getByText(/Còn 1 thiết bị có ổ lưu trữ chưa ghi nhận tháo ổ/)).toBeInTheDocument()

    // Liên kết quay lại của trang hồ sơ (đường dẫn vị trí trên thanh trên cũng có liên kết Thanh lý, quyết định 73).
    await user.click(within(screen.getByRole('main')).getByRole('link', { name: /Thanh lý/ }))
    await user.click(await screen.findByRole('tab', { name: 'Ổ lưu trữ thu hồi' }))
    expect(await screen.findByText('WD-0002')).toBeInTheDocument()
    expectTableFitsLaptop(screen.getByText('WD-0002'))
    expect(screen.queryByText('WD-0009')).not.toBeInTheDocument()
    await user.click(screen.getByRole('checkbox', { name: 'Chỉ ổ còn lưu kho' }))
    expect(await screen.findByText('WD-0009')).toBeInTheDocument()
    expect(screen.getByText('Hủy vật lý 20/12/2026, biên bản BB-02')).toBeInTheDocument()
  })

  it('kỹ thuật viên ghi nhận tháo ổ; hủy vật lý cần ngày và số biên bản', { timeout: 30_000 }, async () => {
    const user = userEvent.setup()
    const { calls } = mockApi({
      ...baseRoutes(technicianSession()),
      ...equipmentRoutes,
      'GET /api/v1/equipment/disposals/tl-1': disposal({ actions: { recordDisk: true, decide: false, cancel: false, complete: false } }),
      'POST /api/v1/equipment/disposals/tl-1/disks/a-1': disposal({
        missingDisks: 0,
        items: [printerItem, pcItem({ diskSerial: 'WD-0002', diskRemovedBy: 'Kỹ thuật viên CNTT Demo', diskRemovedOn: today, diskStoragePlace: 'Kho thiết bị', diskHandling: 'Stored' })],
        actions: { recordDisk: true, decide: false, cancel: false, complete: false },
      }),
    })
    renderApp('/thiet-bi/thanh-ly/tl-1')

    expect(await screen.findByText('Chưa ghi nhận tháo ổ')).toBeInTheDocument()
    expect(screen.getByText('Không có ổ lưu trữ')).toBeInTheDocument()
    expect(screen.queryByRole('button', { name: 'Tháo ổ DEMO-MIN-01' })).not.toBeInTheDocument()
    // Cột nút ghim mép phải: bảng cuộn ngang vẫn thấy nút.
    expect(screen.getByRole('button', { name: 'Tháo ổ DEMO-PC-02' }).closest('td')?.className).toMatch(/ant-table-cell-fix/)
    // Có cột ghim mà bảng vẫn dàn theo nội dung (không chia đều các cột), vừa màn hình 1366 px (quyết định 77).
    const itemTable = screen.getByText('Không có ổ lưu trữ').closest('table') as HTMLTableElement
    expect(itemTable.style.tableLayout).toBe('auto')
    expectTableFitsLaptop(itemTable)
    await user.click(screen.getByRole('button', { name: 'Tháo ổ DEMO-PC-02' }))
    const dialog = await dialogTitled('Tháo ổ lưu trữ: DEMO-PC-02')
    expect(within(dialog).getByLabelText('Người tháo ổ')).toHaveValue('Kỹ thuật viên CNTT Demo')
    await user.click(within(dialog).getByRole('button', { name: 'Ghi nhận' }))
    expect(await within(dialog).findByText('Nhập serial ổ lưu trữ.')).toBeInTheDocument()
    await user.type(within(dialog).getByLabelText('Serial ổ lưu trữ'), 'WD-0002')
    await user.click(within(within(dialog).getByLabelText('Xử lý ổ')).getByText('Hủy vật lý'))
    await user.click(within(dialog).getByRole('button', { name: 'Ghi nhận' }))
    expect(await within(dialog).findByText('Nhập số biên bản hủy ổ.')).toBeInTheDocument()
    await user.click(within(within(dialog).getByLabelText('Xử lý ổ')).getByText('Lưu kho'))
    await user.click(within(dialog).getByRole('button', { name: 'Ghi nhận' }))
    await waitFor(() =>
      expect(lastCall(calls, 'POST', '/api/v1/equipment/disposals/tl-1/disks/a-1')?.body).toEqual({
        serial: 'WD-0002',
        removedBy: 'Kỹ thuật viên CNTT Demo',
        removedOn: today,
        storagePlace: null,
        handling: 'Stored',
        destroyedOn: null,
        destructionMinutes: null,
      }),
    )
    expect(await screen.findByText('Serial WD-0002')).toBeInTheDocument()
    expect(screen.getByText(/^Tháo \d{2}\/\d{2}\/\d{4}, Kỹ thuật viên CNTT Demo$/)).toBeInTheDocument()
    expect(screen.getByText('Lưu kho: Kho thiết bị')).toBeInTheDocument()
    expect(screen.queryByText(/chưa ghi nhận tháo ổ: chưa ghi giảm được/)).not.toBeInTheDocument()
  })

  it('lãnh đạo duyệt theo quyết định; không duyệt phải có lý do', { timeout: 30_000 }, async () => {
    const user = userEvent.setup()
    const { calls } = mockApi({
      ...baseRoutes(directorSession()),
      ...equipmentRoutes,
      'GET /api/v1/equipment/disposals/tl-1': disposal({ actions: { recordDisk: false, decide: true, cancel: false, complete: false } }),
      'POST /api/v1/equipment/disposals/tl-1/approve': disposal({
        status: 'Approved',
        decisionNumber: '12/QĐ-BV',
        decisionDate: '2026-12-05',
        approvedByName: 'Lãnh đạo Demo',
        approvedAtUtc: '2026-12-05T02:00:00Z',
        actions: { recordDisk: false, decide: false, cancel: false, complete: false },
      }),
    })
    renderApp('/thiet-bi/thanh-ly/tl-1')

    await user.click(await screen.findByRole('button', { name: 'Không duyệt' }))
    const reject = await dialogTitled('Không duyệt hồ sơ TL-2026-000001')
    await user.click(within(reject).getByRole('button', { name: 'Không duyệt' }))
    expect(await within(reject).findByText('Nhập lý do không duyệt.')).toBeInTheDocument()
    await user.keyboard('{Escape}')

    await user.click(screen.getByRole('button', { name: 'Duyệt' }))
    const approve = await dialogTitled('Duyệt hồ sơ TL-2026-000001')
    expect(within(approve).getByText('2 tài sản, tổng nguyên giá 22.000.000 đ.')).toBeInTheDocument()
    await user.click(within(approve).getByRole('button', { name: 'Duyệt thanh lý' }))
    expect(await within(approve).findByText('Nhập số quyết định.')).toBeInTheDocument()
    await user.type(within(approve).getByLabelText('Số quyết định'), '12/QĐ-BV')
    await user.click(within(approve).getByRole('button', { name: 'Duyệt thanh lý' }))
    await waitFor(() =>
      expect(lastCall(calls, 'POST', '/api/v1/equipment/disposals/tl-1/approve')?.body).toEqual({ decisionNumber: '12/QĐ-BV', decisionDate: today }),
    )
    expect(await screen.findByText('Số 12/QĐ-BV ngày 05/12/2026')).toBeInTheDocument()
    expect(calls.some((c) => c.path.endsWith('/reject'))).toBe(false)
  })

  it('Phòng CNTT ghi giảm khi đủ ghi nhận tháo ổ; chưa đủ thì nút Ghi giảm khóa', { timeout: 30_000 }, async () => {
    const user = userEvent.setup()
    const approved = disposal({ status: 'Approved', decisionNumber: '12/QĐ-BV', decisionDate: '2026-12-05', actions: { recordDisk: true, decide: false, cancel: true, complete: true } })
    let detail = approved
    const { calls } = mockApi({
      ...baseRoutes(itSession()),
      ...equipmentRoutes,
      'GET /api/v1/equipment/disposals/tl-1': () => detail,
      'POST /api/v1/equipment/disposals/tl-1/complete': () =>
        disposal({
          ...detail,
          status: 'Completed',
          method: 'Sale',
          disposedOn: today,
          recipient: 'Công ty thu mua (giả lập)',
          proceeds: 1_500_000,
          actions: { recordDisk: true, decide: false, cancel: false, complete: false },
        }),
    })
    const { unmount } = renderApp('/thiet-bi/thanh-ly/tl-1')
    expect(await screen.findByRole('button', { name: 'Ghi giảm' })).toBeDisabled()
    unmount()

    detail = { ...approved, missingDisks: 0, items: [printerItem, pcItem({ diskSerial: 'WD-0002', diskRemovedBy: 'KTV', diskRemovedOn: '2026-12-02', diskStoragePlace: 'Kho thiết bị', diskHandling: 'Stored' })] }
    renderApp('/thiet-bi/thanh-ly/tl-1')
    await user.click(await screen.findByRole('button', { name: 'Ghi giảm' }))
    const dialog = await dialogTitled('Ghi giảm hồ sơ TL-2026-000001')
    await user.click(within(dialog).getByRole('button', { name: 'Ghi giảm' }))
    expect(await within(dialog).findByText('Chọn hình thức thanh lý.')).toBeInTheDocument()
    await choose(user, dialog, 'Hình thức thanh lý', 'Bán')
    await user.type(within(dialog).getByLabelText('Đơn vị mua, tiếp nhận'), 'Công ty thu mua (giả lập)')
    await user.type(within(dialog).getByLabelText('Giá trị thu về (đồng)'), '1500000')
    await user.click(within(dialog).getByRole('button', { name: 'Ghi giảm' }))
    await waitFor(() =>
      expect(lastCall(calls, 'POST', '/api/v1/equipment/disposals/tl-1/complete')?.body).toEqual({
        method: 'Sale',
        disposedOn: today,
        recipient: 'Công ty thu mua (giả lập)',
        proceeds: 1_500_000,
        note: null,
      }),
    )
    expect(await screen.findByText(/thu về 1\.500\.000 đ/)).toBeInTheDocument()
    expect(screen.getByRole('button', { name: 'Ghi hủy ổ DEMO-PC-02' })).toBeInTheDocument()
  })

  it('in hồ sơ thanh lý: tài sản, tháo ổ lưu trữ, chỗ ký', { timeout: 30_000 }, async () => {
    mockApi({
      ...baseRoutes(itSession()),
      ...equipmentRoutes,
      'GET /api/v1/equipment/disposals/tl-1': disposal({ decisionNumber: '12/QĐ-BV', decisionDate: '2026-12-05', status: 'Approved' }),
    })
    renderApp('/thiet-bi/thanh-ly/tl-1/ho-so')
    expect(await screen.findByRole('heading', { name: 'HỒ SƠ THANH LÝ THIẾT BỊ CÔNG NGHỆ THÔNG TIN' })).toBeInTheDocument()
    expect(screen.getByText('22.000.000 đ')).toBeInTheDocument()
    expect(within(screen.getByRole('table', { name: 'Tháo ổ lưu trữ' })).getByText('Chưa ghi nhận')).toBeInTheDocument()
    expect(screen.getByText('Lãnh đạo bệnh viện')).toBeInTheDocument()
  })
})
