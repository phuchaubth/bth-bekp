import { screen, waitFor, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { afterEach, describe, expect, it, vi } from 'vitest'
import type { PagedResult } from '../../api/admin'
import type { MaintenanceListItem, MaintenanceOrder, MaintenancePlan, MaintenanceSummary } from '../../api/equipmentMaintenance'
import {
  choose,
  dialogTitled,
  equipmentRoutes,
  expectTableFitsLaptop,
  itSession,
  lastCall,
  nurseSession,
  technicianSession,
} from '../../test/equipmentFixtures'
import { baseRoutes } from '../../test/fixtures'
import { mockApi, type ApiCall } from '../../test/mockApi'
import { renderApp } from '../../test/renderApp'

// Dữ liệu giả lập cho test (không phải dữ liệu thật).
const order = (overrides: Partial<MaintenanceOrder> = {}): MaintenanceOrder => ({
  id: 'm-1',
  number: 'BT-2026-000001',
  planId: 'p-1',
  planName: 'Vệ sinh máy tính hằng quý',
  assetId: 'a-1',
  assetCode: 'DEMO-PC-02',
  assetName: 'Máy tính điều dưỡng (giả lập)',
  departmentId: 'd-noi',
  departmentName: 'Khoa Nội tổng hợp',
  dueDate: '2026-12-05',
  status: 'Open',
  overdue: false,
  onTime: false,
  closedAtUtc: null,
  closedByName: null,
  items: [
    { position: 1, text: 'Vệ sinh bụi, quạt', result: null, note: null },
    { position: 2, text: 'Kiểm tra quạt nguồn', result: null, note: null },
  ],
  note: null,
  laborHours: 0,
  skipReason: null,
  repairTicketId: null,
  repairTicketNumber: null,
  createdAtUtc: '2026-11-28T01:00:00Z',
  actions: { complete: true, skip: true },
  ...overrides,
})

const listItem = (o: MaintenanceOrder): MaintenanceListItem => ({
  id: o.id,
  number: o.number,
  planId: o.planId,
  planName: o.planName,
  assetId: o.assetId,
  assetCode: o.assetCode,
  assetName: o.assetName,
  departmentId: o.departmentId,
  departmentName: o.departmentName,
  dueDate: o.dueDate,
  status: o.status,
  overdue: o.overdue,
  closedAtUtc: o.closedAtUtc,
  closedByName: o.closedByName,
  failedItems: o.items.filter((i) => i.result === 'Fail').length,
})

const page = (items: MaintenanceListItem[]): PagedResult<MaintenanceListItem> => ({ items, page: 1, pageSize: 20, totalCount: items.length, totalPages: 1 })

const summary: MaintenanceSummary = {
  from: '2026-09-03',
  to: '2026-12-01',
  open: 3,
  overdue: 1,
  due: 8,
  doneOnTime: 6,
  complianceRate: 75,
  done: 7,
  skipped: 1,
  failedItems: 2,
  overdueByDepartment: [{ key: 'd-noi', label: 'Khoa Nội tổng hợp', count: 1 }],
}

const plan: MaintenancePlan = {
  id: 'p-1',
  name: 'Vệ sinh máy tính hằng quý',
  typeId: 't-pc',
  typeName: 'Máy tính để bàn',
  departmentId: null,
  departmentName: null,
  intervalMonths: 3,
  startDate: '2027-01-05',
  endDate: null,
  leadDays: 7,
  isActive: true,
  items: ['Vệ sinh bụi, quạt', 'Kiểm tra quạt nguồn'],
  assetCount: 12,
  openOrders: 3,
  updatedAtUtc: '2026-11-20T01:00:00Z',
}

describe('Bảo trì định kỳ thiết bị CNTT', () => {
  afterEach(() => {
    vi.restoreAllMocks()
  })

  it('kỹ thuật viên ghi đủ kết quả từng mục; mục không đạt lập phiếu sửa chữa', { timeout: 30_000 }, async () => {
    const user = userEvent.setup()
    const { calls } = mockApi({
      ...baseRoutes(technicianSession()),
      ...equipmentRoutes,
      'GET /api/v1/equipment/maintenance/m-1': order(),
      'POST /api/v1/equipment/maintenance/m-1/complete': order({
        status: 'Done',
        onTime: true,
        closedAtUtc: '2026-12-01T03:00:00Z',
        closedByName: 'Kỹ thuật viên CNTT Demo',
        items: [
          { position: 1, text: 'Vệ sinh bụi, quạt', result: 'Pass', note: null },
          { position: 2, text: 'Kiểm tra quạt nguồn', result: 'Fail', note: 'Quạt kêu to' },
        ],
        laborHours: 1,
        repairTicketId: 'r-9',
        repairTicketNumber: 'SC-2026-000009',
        actions: { complete: false, skip: false },
      }),
    })
    renderApp('/thiet-bi/bao-tri/m-1')

    await user.click(await screen.findByRole('button', { name: 'Hoàn thành' }))
    expect(await screen.findAllByText('Chọn Đạt hoặc Không đạt.')).toHaveLength(2)
    expect(lastCall(calls, 'POST', '/api/v1/equipment/maintenance/m-1/complete')).toBeUndefined()

    await user.click(within(screen.getByLabelText('Kết quả mục 1')).getByText('Đạt'))
    // Chưa có mục không đạt: không hỏi lập phiếu sửa chữa.
    expect(screen.queryByText(/Lập phiếu sửa chữa/)).not.toBeInTheDocument()
    await user.click(within(screen.getByLabelText('Kết quả mục 2')).getByText('Không đạt'))
    expect(screen.getByRole('checkbox', { name: /Lập phiếu sửa chữa/ })).toBeChecked()
    await user.type(screen.getByLabelText('Ghi chú mục 2'), 'Quạt kêu to')
    await user.type(screen.getByLabelText('Giờ công'), '1')
    await user.click(screen.getByRole('button', { name: 'Hoàn thành' }))

    await waitFor(() =>
      expect(lastCall(calls, 'POST', '/api/v1/equipment/maintenance/m-1/complete')?.body).toEqual({
        items: [
          { result: 'Pass', note: null },
          { result: 'Fail', note: 'Quạt kêu to' },
        ],
        note: null,
        laborHours: 1,
        createRepair: true,
      }),
    )
    expect(await screen.findByText('Đã hoàn thành. Phiếu sửa chữa SC-2026-000009.')).toBeInTheDocument()
    expect(screen.getByRole('link', { name: 'SC-2026-000009' })).toHaveAttribute('href', '/thiet-bi/sua-chua/r-9')
    const results = screen.getByRole('list', { name: 'Kết quả mục kiểm tra' })
    expect(within(results).getByText('Không đạt')).toBeInTheDocument()
    expect(within(results).getByText('Quạt kêu to')).toBeInTheDocument()
    expect(screen.getByText('Đúng hạn')).toBeInTheDocument()
    expect(screen.queryByRole('button', { name: 'Hoàn thành' })).not.toBeInTheDocument()
  })

  it('bỏ chọn lập phiếu sửa chữa thì chỉ ghi kết quả', { timeout: 30_000 }, async () => {
    const user = userEvent.setup()
    const { calls } = mockApi({
      ...baseRoutes(technicianSession()),
      ...equipmentRoutes,
      'GET /api/v1/equipment/maintenance/m-1': order(),
      'POST /api/v1/equipment/maintenance/m-1/complete': order({ status: 'Done', actions: { complete: false, skip: false } }),
    })
    renderApp('/thiet-bi/bao-tri/m-1')

    await user.click(within(await screen.findByLabelText('Kết quả mục 1')).getByText('Không đạt'))
    await user.click(within(screen.getByLabelText('Kết quả mục 2')).getByText('Đạt'))
    await user.click(screen.getByRole('checkbox', { name: /Lập phiếu sửa chữa/ }))
    await user.type(screen.getByLabelText('Ghi chú chung'), 'Đã vệ sinh lại')
    await user.click(screen.getByRole('button', { name: 'Hoàn thành' }))

    await waitFor(() =>
      expect(lastCall(calls, 'POST', '/api/v1/equipment/maintenance/m-1/complete')?.body).toEqual({
        items: [
          { result: 'Fail', note: null },
          { result: 'Pass', note: null },
        ],
        note: 'Đã vệ sinh lại',
        laborHours: null,
        createRepair: false,
      }),
    )
  })

  it('đạt cả các mục: không hỏi, không lập phiếu sửa chữa', { timeout: 30_000 }, async () => {
    const user = userEvent.setup()
    const { calls } = mockApi({
      ...baseRoutes(technicianSession()),
      ...equipmentRoutes,
      'GET /api/v1/equipment/maintenance/m-1': order(),
      'POST /api/v1/equipment/maintenance/m-1/complete': order({ status: 'Done', actions: { complete: false, skip: false } }),
    })
    renderApp('/thiet-bi/bao-tri/m-1')

    await user.click(within(await screen.findByLabelText('Kết quả mục 1')).getByText('Đạt'))
    await user.click(within(screen.getByLabelText('Kết quả mục 2')).getByText('Đạt'))
    expect(screen.queryByRole('checkbox', { name: /Lập phiếu sửa chữa/ })).not.toBeInTheDocument()
    await user.click(screen.getByRole('button', { name: 'Hoàn thành' }))

    await waitFor(() =>
      expect(lastCall(calls, 'POST', '/api/v1/equipment/maintenance/m-1/complete')?.body).toEqual({
        items: [
          { result: 'Pass', note: null },
          { result: 'Pass', note: null },
        ],
        note: null,
        laborHours: null,
        createRepair: false,
      }),
    )
  })

  it('bỏ qua kỳ phải ghi lý do', { timeout: 30_000 }, async () => {
    const user = userEvent.setup()
    const { calls } = mockApi({
      ...baseRoutes(technicianSession()),
      ...equipmentRoutes,
      'GET /api/v1/equipment/maintenance/m-1': order(),
      'POST /api/v1/equipment/maintenance/m-1/skip': (call: ApiCall) =>
        order({
          status: 'Skipped',
          skipReason: (call.body as { reason: string }).reason,
          closedByName: 'Kỹ thuật viên CNTT Demo',
          closedAtUtc: '2026-12-01T03:00:00Z',
          actions: { complete: false, skip: false },
        }),
    })
    renderApp('/thiet-bi/bao-tri/m-1')

    await user.click(await screen.findByRole('button', { name: 'Bỏ qua kỳ này' }))
    const dialog = await dialogTitled('Bỏ qua kỳ bảo trì BT-2026-000001')
    await user.click(within(dialog).getByRole('button', { name: 'Bỏ qua kỳ này' }))
    expect(await within(dialog).findByText('Nhập lý do bỏ qua.')).toBeInTheDocument()
    await user.type(within(dialog).getByLabelText('Lý do bỏ qua'), 'Máy mang đi sửa ở hãng')
    await user.click(within(dialog).getByRole('button', { name: 'Bỏ qua kỳ này' }))

    await waitFor(() => expect(lastCall(calls, 'POST', '/api/v1/equipment/maintenance/m-1/skip')?.body).toEqual({ reason: 'Máy mang đi sửa ở hãng' }))
    expect(await screen.findByText('Máy mang đi sửa ở hãng')).toBeInTheDocument()
    expect(screen.getByText('Bỏ qua', { selector: '.ant-tag' })).toBeInTheDocument()
  })

  it('khoa xem phiếu của khoa, không ghi kết quả, không thấy kế hoạch', { timeout: 30_000 }, async () => {
    mockApi({
      ...baseRoutes(nurseSession()),
      ...equipmentRoutes,
      'GET /api/v1/equipment/maintenance': page([listItem(order({ actions: { complete: false, skip: false } }))]),
      'GET /api/v1/equipment/maintenance/summary': summary,
      'GET /api/v1/equipment/maintenance/m-1': order({ actions: { complete: false, skip: false } }),
    })
    const view = renderApp('/thiet-bi/bao-tri')

    expect(await screen.findByRole('link', { name: 'BT-2026-000001' })).toBeInTheDocument()
    expect(screen.getByText('Làm đúng hạn 6/8 phiếu đến hạn')).toBeInTheDocument()
    expect(screen.queryByRole('tab', { name: 'Kế hoạch' })).not.toBeInTheDocument()
    expect(screen.queryByLabelText('Khoa')).not.toBeInTheDocument()
    view.unmount()

    renderApp('/thiet-bi/bao-tri/m-1')
    expect(await screen.findByText('Kỹ thuật viên ghi kết quả khi bảo trì.')).toBeInTheDocument()
    expect(screen.queryByRole('button', { name: 'Hoàn thành' })).not.toBeInTheDocument()
    expect(screen.queryByRole('button', { name: 'Bỏ qua kỳ này' })).not.toBeInTheDocument()
  })

  it('Phòng CNTT lập kế hoạch (thiếu thông tin thì báo từng ô), sửa kế hoạch', { timeout: 30_000 }, async () => {
    const user = userEvent.setup()
    const { calls } = mockApi({
      ...baseRoutes(itSession()),
      ...equipmentRoutes,
      'GET /api/v1/equipment/maintenance/summary': summary,
      'GET /api/v1/equipment/maintenance-plans': [plan],
      'POST /api/v1/equipment/maintenance-plans': { ...plan, id: 'p-2', name: 'Kiểm tra UPS 6 tháng' },
      'PUT /api/v1/equipment/maintenance-plans/p-1': (call: ApiCall) => ({ ...plan, ...(call.body as object) }),
    })
    renderApp('/thiet-bi/bao-tri?tab=ke-hoach')

    expect(await screen.findByText('Vệ sinh máy tính hằng quý')).toBeInTheDocument()
    expect(screen.getByText('Hằng quý')).toBeInTheDocument()
    // Bảng vừa màn hình 1366 px (quyết định 77): khoa ghi dưới loại thiết bị, số ngày sinh phiếu trước ghi dưới chu kỳ.
    expect(screen.getByText('Mọi khoa')).toBeInTheDocument()
    expect(screen.getByText('Từ 05/01/2027, sinh phiếu trước 7 ngày')).toBeInTheDocument()
    expectTableFitsLaptop(screen.getByText('Mọi khoa'))

    await user.click(screen.getByRole('button', { name: /Thêm kế hoạch/ }))
    let dialog = await dialogTitled('Thêm kế hoạch bảo trì')
    await user.click(within(dialog).getByRole('button', { name: 'Lưu' }))
    expect(await within(dialog).findByText('Nhập tên kế hoạch.')).toBeInTheDocument()
    expect(within(dialog).getByText('Chọn loại thiết bị.')).toBeInTheDocument()
    expect(within(dialog).getByText('Nhập ít nhất một mục kiểm tra.')).toBeInTheDocument()
    expect(lastCall(calls, 'POST', '/api/v1/equipment/maintenance-plans')).toBeUndefined()

    await user.type(within(dialog).getByLabelText('Tên kế hoạch'), 'Kiểm tra UPS 6 tháng')
    await choose(user, dialog, 'Loại thiết bị', 'Máy in (MIN)')
    await choose(user, dialog, 'Khoa', 'Khoa Nội tổng hợp')
    const interval = within(dialog).getByLabelText('Chu kỳ (tháng)')
    await user.clear(interval)
    await user.type(interval, '6')
    await user.type(within(dialog).getByPlaceholderText('Chọn ngày'), '15/01/2027{Enter}')
    await user.type(within(dialog).getByLabelText('Mục kiểm tra 1'), ' Kiểm tra ắc quy ')
    await user.click(within(dialog).getByRole('button', { name: /Thêm mục/ }))
    await user.type(within(dialog).getByLabelText('Mục kiểm tra 2'), 'Test xả')
    // Dòng thêm mà để trống thì không gửi.
    await user.click(within(dialog).getByRole('button', { name: /Thêm mục/ }))
    expect(within(dialog).getByLabelText('Mục kiểm tra 3')).toHaveValue('')
    await user.click(within(dialog).getByRole('button', { name: 'Lưu' }))

    await waitFor(() =>
      expect(lastCall(calls, 'POST', '/api/v1/equipment/maintenance-plans')?.body).toEqual({
        name: 'Kiểm tra UPS 6 tháng',
        typeId: 't-min',
        departmentId: 'd-noi',
        intervalMonths: 6,
        startDate: '2027-01-15',
        endDate: null,
        leadDays: 7,
        items: ['Kiểm tra ắc quy', 'Test xả'],
        isActive: true,
      }),
    )

    await user.click(await screen.findByRole('button', { name: 'Sửa' }))
    dialog = await dialogTitled('Sửa kế hoạch Vệ sinh máy tính hằng quý')
    await user.click(within(dialog).getByRole('button', { name: 'Xóa mục 2' }))
    await user.click(within(dialog).getByLabelText('Đang dùng'))
    await user.click(within(dialog).getByRole('button', { name: 'Lưu' }))
    await waitFor(() =>
      expect(lastCall(calls, 'PUT', '/api/v1/equipment/maintenance-plans/p-1')?.body).toEqual({
        name: 'Vệ sinh máy tính hằng quý',
        typeId: 't-pc',
        departmentId: null,
        intervalMonths: 3,
        startDate: '2027-01-05',
        endDate: null,
        leadDays: 7,
        items: ['Vệ sinh bụi, quạt'],
        isActive: false,
      }),
    )
  })

  it('danh sách: lọc quá hạn, theo kế hoạch', { timeout: 30_000 }, async () => {
    const user = userEvent.setup()
    const late = order({ id: 'm-2', number: 'BT-2026-000002', overdue: true, dueDate: '2026-11-20' })
    const { calls } = mockApi({
      ...baseRoutes(technicianSession()),
      ...equipmentRoutes,
      'GET /api/v1/equipment/maintenance': page([listItem(late), listItem(order())]),
      'GET /api/v1/equipment/maintenance/summary': summary,
      'GET /api/v1/equipment/maintenance-plans': [plan],
    })
    renderApp('/thiet-bi/bao-tri')

    const lateRow = (await screen.findByRole('link', { name: 'BT-2026-000002' })).closest('tr') as HTMLElement
    expect(within(lateRow).getByText('Quá hạn')).toBeInTheDocument()
    expectTableFitsLaptop(lateRow)
    expect(screen.getByText('75%')).toBeInTheDocument()
    expect(lastCall(calls, 'GET', '/api/v1/equipment/maintenance')?.search).toBe('?view=Open&page=1&pageSize=20')

    expect(screen.getByRole('radio', { name: 'Quá hạn' }).closest('.ant-segmented')).toHaveClass('equipment-views')
    await user.click(screen.getByRole('radio', { name: 'Quá hạn' }).closest('label') as HTMLElement)
    await waitFor(() => expect(lastCall(calls, 'GET', '/api/v1/equipment/maintenance')?.search).toContain('view=Overdue'))
    await choose(user, document.body, 'Kế hoạch', 'Vệ sinh máy tính hằng quý')
    await waitFor(() => expect(lastCall(calls, 'GET', '/api/v1/equipment/maintenance')?.search).toContain('planId=p-1'))
  })
})
