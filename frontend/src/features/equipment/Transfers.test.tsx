import { screen, waitFor, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { afterEach, describe, expect, it, vi } from 'vitest'
import type { Transfer, TransferListItem } from '../../api/equipmentTransfers'
import { Permissions } from '../../auth/permissions'
import {
  choose,
  dialogTitled,
  equipmentRoutes,
  expectTableFitsLaptop,
  item,
  itSession,
  lastCall,
  nurseSession,
  page,
  technicianSession,
} from '../../test/equipmentFixtures'
import { baseRoutes, session } from '../../test/fixtures'
import { mockApi, problem, type ApiCall } from '../../test/mockApi'
import { renderApp } from '../../test/renderApp'

// Dữ liệu giả lập cho test (không phải dữ liệu thật).
const headSession = () =>
  session({
    id: 'u-truongkhoa',
    userName: 'truongkhoa.demo',
    fullName: 'Trưởng khoa Demo',
    roles: [{ id: 'r-head', code: 'DEPARTMENT_HEAD', name: 'Trưởng khoa' }],
    permissions: [Permissions.ConsentsRead, Permissions.EquipmentApprove, Permissions.EquipmentReport],
  })

const transfer = (overrides: Partial<Transfer> = {}): Transfer => ({
  id: 'dc-1',
  number: 'DC-2026-000001',
  fromDepartmentId: 'd-noi',
  fromName: 'Khoa Nội tổng hợp',
  toDepartmentId: 'd-kkb',
  toName: 'Khoa Khám bệnh',
  toLocation: 'Quầy tiếp đón 2',
  receiverName: 'Nhân viên tiếp đón (giả lập)',
  reason: 'Bổ sung máy cho quầy tiếp đón (giả lập)',
  expectedDate: '2026-12-05',
  totalCost: 22_000_000,
  directorThreshold: 30_000_000,
  needsDirector: false,
  status: 'PendingIt',
  currentStep: 'It',
  createdAtUtc: '2026-12-01T01:00:00Z',
  createdByName: 'Trưởng khoa Demo',
  approvedAtUtc: null,
  completedAtUtc: null,
  completedByName: null,
  handoverNote: null,
  closedAtUtc: null,
  closeReason: null,
  items: [
    { assetId: 'a-1', assetCode: 'DEMO-PC-02', assetName: 'Máy tính điều dưỡng (giả lập)', serialNumber: 'SN-0002', cost: 15_200_000, fromLocation: 'Phòng điều dưỡng', condition: null },
    { assetId: 'a-2', assetCode: 'DEMO-MIN-01', assetName: 'Máy in hành chính (giả lập)', serialNumber: null, cost: 6_800_000, fromLocation: null, condition: null },
  ],
  steps: [{ step: 'It', state: 'Current', actorName: null, atUtc: null }],
  entries: [
    {
      id: 'e-1',
      kind: 'Created',
      step: null,
      text: 'Lập phiếu điều chuyển 2 tài sản: Bổ sung máy cho quầy tiếp đón (giả lập) (trưởng khoa đi lập phiếu, không cần duyệt cấp khoa)',
      actorName: 'Trưởng khoa Demo',
      atUtc: '2026-12-01T01:00:00Z',
    },
  ],
  actions: { decide: true, cancel: true, complete: false },
  ...overrides,
})

const listItem = (overrides: Partial<TransferListItem> = {}): TransferListItem => ({
  id: 'dc-1',
  number: 'DC-2026-000001',
  fromDepartmentId: 'd-noi',
  fromName: 'Khoa Nội tổng hợp',
  toDepartmentId: 'd-kkb',
  toName: 'Khoa Khám bệnh',
  assetCount: 2,
  assetSummary: 'DEMO-MIN-01, DEMO-PC-02',
  totalCost: 22_000_000,
  status: 'PendingIt',
  currentStep: 'It',
  needsDirector: false,
  expectedDate: '2026-12-05',
  createdAtUtc: '2026-12-01T01:00:00Z',
  createdByName: 'Trưởng khoa Demo',
  completedAtUtc: null,
  canDecide: true,
  ...overrides,
})

const transferPage = (items: TransferListItem[]) => ({ items, page: 1, pageSize: 20, totalCount: items.length, totalPages: 1 })

const routes = (sessionResponse: ReturnType<typeof session>) => ({
  ...baseRoutes(sessionResponse),
  ...equipmentRoutes,
  'GET /api/v1/equipment/transfers/counts': { mine: 1, awaitingHandover: 0, active: 1 },
})

describe('Điều chuyển thiết bị CNTT', () => {
  afterEach(() => {
    vi.restoreAllMocks()
  })

  it('Phòng CNTT xem phiếu chờ duyệt, lập phiếu: nơi đi, tài sản ở nơi đó, nơi đến, lý do', { timeout: 30_000 }, async () => {
    const user = userEvent.setup()
    const { calls } = mockApi({
      ...routes(itSession()),
      'GET /api/v1/equipment/transfers': (call: ApiCall) => transferPage(call.search.includes('view=Closed') ? [] : [listItem()]),
      'GET /api/v1/equipment/assets': (call: ApiCall) =>
        page(
          call.search.includes('departmentId=d-noi')
            ? [item(), item({ id: 'a-3', code: 'DEMO-SW-01', name: 'Switch tầng 2 (giả lập)', status: 'UnderRepair' }), item({ id: 'a-9', code: 'DEMO-OLD-01', status: 'Disposed' })]
            : [],
        ),
      'POST /api/v1/equipment/transfers': (call: ApiCall) => {
        const body = call.body as { reason: string }
        return body.reason.includes('lỗi')
          ? problem(400, 'Dữ liệu không hợp lệ.', { errors: { toDepartmentId: ['Nơi đến phải khác nơi đi.'] } })
          : transfer({ actions: { decide: false, cancel: true, complete: false } })
      },
      'GET /api/v1/equipment/transfers/dc-1': transfer({ actions: { decide: false, cancel: true, complete: false } }),
    })
    renderApp('/thiet-bi/dieu-chuyen')

    const transferRow = (await screen.findByText('DC-2026-000001')).closest('tr') as HTMLElement
    expect(screen.getByText('Cần bạn duyệt')).toBeInTheDocument()
    // Bảng vừa màn hình 1366 px (quyết định 77): người lập ghi dưới số phiếu, nơi đi và nơi đến chung một cột, ngày dự kiến dưới
    // trạng thái.
    expect(within(transferRow).getByText('Trưởng khoa Demo')).toBeInTheDocument()
    expect(within(transferRow).getByText('Khoa Nội tổng hợp')).toBeInTheDocument()
    expect(within(transferRow).getByText('Khoa Khám bệnh')).toBeInTheDocument()
    expect(within(transferRow).getByText('Dự kiến 05/12/2026')).toBeInTheDocument()
    expectTableFitsLaptop(transferRow)
    expect(within(screen.getByRole('group', { name: 'Chờ tôi duyệt' })).getByText('1')).toBeInTheDocument()
    expect(screen.getByText('2 tài sản, 22.000.000 đ')).toBeInTheDocument()
    // Thanh chọn nhóm cuộn ngang trong khung trên điện thoại (đo thật trên Chromium 390px; jsdom không dàn trang).
    expect(screen.getByRole('radio', { name: 'Đã xong' }).closest('.ant-segmented')).toHaveClass('equipment-views')
    await user.click(screen.getByRole('radio', { name: 'Đã xong' }).closest('label')!)
    expect(await screen.findByText('Không có phiếu nào.')).toBeInTheDocument()
    expect(lastCall(calls, 'GET', '/api/v1/equipment/transfers')?.search).toContain('view=Closed')

    await user.click(screen.getByRole('button', { name: /Lập phiếu điều chuyển/ }))
    const dialog = await dialogTitled('Lập phiếu điều chuyển')
    expect(within(dialog).getByLabelText('Tài sản')).toBeDisabled()
    await choose(user, dialog, 'Nơi đi', 'Khoa Nội tổng hợp')
    await user.click(within(dialog).getByLabelText('Tài sản'))
    expect(await screen.findByTitle('DEMO-SW-01 · Switch tầng 2 (giả lập) (đang sửa chữa)')).toBeInTheDocument()
    expect(screen.queryByTitle(/DEMO-OLD-01/)).not.toBeInTheDocument()
    await user.click(await screen.findByTitle('DEMO-PC-02 · Máy tính điều dưỡng (giả lập)'))
    expect(lastCall(calls, 'GET', '/api/v1/equipment/assets')?.search).toContain('departmentId=d-noi')
    await user.click(within(dialog).getByLabelText('Nơi đến'))
    await user.click((await screen.findAllByTitle('Khoa Khám bệnh')).at(-1)!)
    await user.type(within(dialog).getByLabelText('Vị trí mới'), 'Quầy tiếp đón 2')
    await user.type(within(dialog).getByLabelText('Lý do điều chuyển'), 'Thử lỗi')
    await user.click(within(dialog).getByRole('button', { name: 'Lập phiếu' }))
    expect(await within(dialog).findByText('Nơi đến phải khác nơi đi.')).toBeInTheDocument()

    await user.clear(within(dialog).getByLabelText('Lý do điều chuyển'))
    await user.type(within(dialog).getByLabelText('Lý do điều chuyển'), 'Bổ sung máy cho quầy tiếp đón')
    await user.click(within(dialog).getByRole('button', { name: 'Lập phiếu' }))
    await waitFor(() =>
      expect(lastCall(calls, 'POST', '/api/v1/equipment/transfers')?.body).toEqual({
        assetIds: ['a-1'],
        toDepartmentId: 'd-kkb',
        toWarehouse: false,
        toLocation: 'Quầy tiếp đón 2',
        receiverName: null,
        reason: 'Bổ sung máy cho quầy tiếp đón',
        expectedDate: null,
      }),
    )
    expect(await screen.findByRole('heading', { name: 'Phiếu DC-2026-000001' })).toBeInTheDocument()
    expect(screen.getByText(/Phiếu đang chờ cấp Phòng quản lý thiết bị duyệt/)).toBeInTheDocument()
  })

  it('trưởng khoa chỉ chọn khoa mình làm nơi đi, đưa tài sản về kho thiết bị', { timeout: 30_000 }, async () => {
    const user = userEvent.setup()
    const { calls } = mockApi({
      ...routes(headSession()),
      'GET /api/v1/equipment/transfers': transferPage([]),
      'GET /api/v1/equipment/assets': page([item()]),
      'POST /api/v1/equipment/transfers': transfer({ toDepartmentId: null, toName: 'Kho thiết bị' }),
      'GET /api/v1/equipment/transfers/dc-1': transfer({ toDepartmentId: null, toName: 'Kho thiết bị', actions: { decide: false, cancel: true, complete: false } }),
    })
    renderApp('/thiet-bi/dieu-chuyen')

    await user.click(await screen.findByRole('button', { name: /Lập phiếu điều chuyển/ }))
    const dialog = await dialogTitled('Lập phiếu điều chuyển')
    await user.click(within(dialog).getByLabelText('Nơi đi'))
    const own = (await screen.findAllByTitle('Khoa Nội tổng hợp')).at(-1)!
    expect(screen.queryByTitle('Khoa Khám bệnh')).not.toBeInTheDocument()
    expect(screen.queryByTitle('Kho thiết bị')).not.toBeInTheDocument()
    await user.click(own)
    await choose(user, dialog, 'Tài sản', 'DEMO-PC-02 · Máy tính điều dưỡng (giả lập)')
    await choose(user, dialog, 'Nơi đến', 'Kho thiết bị')
    await user.type(within(dialog).getByLabelText('Lý do điều chuyển'), 'Máy hỏng, chuyển về kho')
    await user.click(within(dialog).getByRole('button', { name: 'Lập phiếu' }))
    await waitFor(() =>
      expect(lastCall(calls, 'POST', '/api/v1/equipment/transfers')?.body).toMatchObject({ assetIds: ['a-1'], toDepartmentId: null, toWarehouse: true }),
    )
  })

  it('nhân viên khoa xem phiếu, không lập được; không có nút duyệt', { timeout: 30_000 }, async () => {
    mockApi({
      ...routes(nurseSession()),
      'GET /api/v1/equipment/transfers': transferPage([listItem({ canDecide: false })]),
      'GET /api/v1/equipment/transfers/dc-1': transfer({ actions: { decide: false, cancel: false, complete: false } }),
    })
    renderApp('/thiet-bi/dieu-chuyen')

    expect(await screen.findByText('DC-2026-000001')).toBeInTheDocument()
    expect(screen.queryByRole('button', { name: /Lập phiếu điều chuyển/ })).not.toBeInTheDocument()
    expect(screen.queryByText('Cần bạn duyệt')).not.toBeInTheDocument()
  })

  it('Phòng CNTT duyệt cấp đang chờ có ý kiến; từ chối phải có lý do', { timeout: 30_000 }, async () => {
    const user = userEvent.setup()
    const { calls } = mockApi({
      ...routes(itSession()),
      'GET /api/v1/equipment/transfers/dc-1': transfer(),
      'POST /api/v1/equipment/transfers/dc-1/approve': transfer({
        status: 'Approved',
        currentStep: null,
        approvedAtUtc: '2026-12-01T02:00:00Z',
        steps: [{ step: 'It', state: 'Approved', actorName: 'Phòng CNTT Demo', atUtc: '2026-12-01T02:00:00Z' }],
        actions: { decide: false, cancel: true, complete: true },
      }),
      'POST /api/v1/equipment/transfers/dc-1/reject': transfer({ status: 'Rejected', currentStep: null, closeReason: 'Khoa đã có máy' }),
    })
    renderApp('/thiet-bi/dieu-chuyen/dc-1')

    expect(await screen.findByRole('heading', { name: 'Phiếu DC-2026-000001' })).toBeInTheDocument()
    expect(screen.getByText('22.000.000 đ (dưới ngưỡng 30.000.000 đ: không cần lãnh đạo duyệt)')).toBeInTheDocument()
    expectTableFitsLaptop(within(screen.getByText('Tài sản (2)').closest('.ant-card') as HTMLElement).getByRole('link', { name: 'DEMO-PC-02' }))
    expect(screen.getByText('Đang chờ duyệt')).toBeInTheDocument()
    expect(screen.queryByText(/Phiếu đang chờ cấp/)).not.toBeInTheDocument()

    await user.click(screen.getByRole('button', { name: 'Từ chối' }))
    const reject = await dialogTitled('Từ chối phiếu DC-2026-000001')
    await user.click(within(reject).getByRole('button', { name: 'Từ chối' }))
    expect(await within(reject).findByText('Nhập lý do từ chối.')).toBeInTheDocument()
    await user.keyboard('{Escape}')

    await user.click(screen.getByRole('button', { name: 'Duyệt' }))
    const approve = await dialogTitled('Duyệt phiếu DC-2026-000001')
    expect(within(approve).getByText('2 tài sản, tổng nguyên giá 22.000.000 đ, từ Khoa Nội tổng hợp sang Khoa Khám bệnh.')).toBeInTheDocument()
    await user.type(within(approve).getByLabelText('Ý kiến'), 'Đồng ý')
    await user.click(within(approve).getByRole('button', { name: 'Duyệt (cấp Phòng quản lý thiết bị)' }))
    await waitFor(() => expect(lastCall(calls, 'POST', '/api/v1/equipment/transfers/dc-1/approve')?.body).toEqual({ comment: 'Đồng ý' }))
    expect(await screen.findByRole('button', { name: 'Bàn giao' })).toBeInTheDocument()
    expect(screen.getAllByText('Đã duyệt, chờ bàn giao').length).toBeGreaterThan(0)
    expect(screen.queryByRole('button', { name: 'Duyệt' })).not.toBeInTheDocument()
    expect(calls.some((c) => c.path.endsWith('/reject'))).toBe(false)
  })

  it('kỹ thuật viên bàn giao: tình trạng từng tài sản, ghi chú', { timeout: 30_000 }, async () => {
    const user = userEvent.setup()
    const approved = transfer({
      status: 'Approved',
      currentStep: null,
      steps: [{ step: 'It', state: 'Approved', actorName: 'Phòng CNTT Demo', atUtc: '2026-12-01T02:00:00Z' }],
      actions: { decide: false, cancel: false, complete: true },
    })
    const { calls } = mockApi({
      ...routes(technicianSession()),
      'GET /api/v1/equipment/transfers/dc-1': approved,
      'POST /api/v1/equipment/transfers/dc-1/complete': {
        ...approved,
        status: 'Completed',
        completedAtUtc: '2026-12-02T03:00:00Z',
        completedByName: 'Kỹ thuật viên CNTT Demo',
        handoverNote: 'Giao tại quầy',
        items: approved.items.map((i) => (i.assetId === 'a-1' ? { ...i, condition: 'Tốt, đủ chuột phím' } : i)),
        actions: { decide: false, cancel: false, complete: false },
      },
    })
    renderApp('/thiet-bi/dieu-chuyen/dc-1')

    await user.click(await screen.findByRole('button', { name: 'Bàn giao' }))
    const dialog = await dialogTitled('Bàn giao phiếu DC-2026-000001')
    await user.type(within(dialog).getByLabelText('Tình trạng DEMO-PC-02'), 'Tốt, đủ chuột phím')
    await user.type(within(dialog).getByLabelText('Ghi chú bàn giao'), 'Giao tại quầy')
    await user.click(within(dialog).getByRole('button', { name: 'Xác nhận bàn giao' }))
    await waitFor(() =>
      expect(lastCall(calls, 'POST', '/api/v1/equipment/transfers/dc-1/complete')?.body).toEqual({
        items: [
          { assetId: 'a-1', condition: 'Tốt, đủ chuột phím' },
          { assetId: 'a-2', condition: null },
        ],
        note: 'Giao tại quầy',
      }),
    )
    expect(await screen.findByText('Tốt, đủ chuột phím')).toBeInTheDocument()
    expect(screen.getByRole('button', { name: /In biên bản bàn giao/ })).toBeInTheDocument()
  })

  it('người lập hủy phiếu (lý do bắt buộc); phiếu đang chờ cấp khác thì báo ai đang duyệt', { timeout: 30_000 }, async () => {
    const user = userEvent.setup()
    const { calls } = mockApi({
      ...routes(headSession()),
      'GET /api/v1/equipment/transfers/dc-1': transfer({ needsDirector: true, directorThreshold: 20_000_000, actions: { decide: false, cancel: true, complete: false } }),
      'POST /api/v1/equipment/transfers/dc-1/cancel': transfer({ status: 'Cancelled', currentStep: null, closeReason: 'Lập nhầm', actions: { decide: false, cancel: false, complete: false } }),
    })
    renderApp('/thiet-bi/dieu-chuyen/dc-1')

    expect(await screen.findByText(/Phiếu đang chờ cấp Phòng quản lý thiết bị duyệt/)).toBeInTheDocument()
    expect(screen.getByText('22.000.000 đ (từ ngưỡng 20.000.000 đ: cần lãnh đạo duyệt)')).toBeInTheDocument()
    expect(screen.queryByRole('button', { name: 'Duyệt' })).not.toBeInTheDocument()
    await user.click(screen.getByRole('button', { name: 'Hủy phiếu' }))
    const dialog = await dialogTitled('Hủy phiếu DC-2026-000001')
    await user.type(within(dialog).getByLabelText('Lý do hủy'), 'Lập nhầm')
    await user.click(within(dialog).getByRole('button', { name: 'Hủy phiếu' }))
    await waitFor(() => expect(lastCall(calls, 'POST', '/api/v1/equipment/transfers/dc-1/cancel')?.body).toEqual({ reason: 'Lập nhầm' }))
    expect(await screen.findByText('Lập nhầm')).toBeInTheDocument()
    expect(screen.queryByRole('button', { name: 'Hủy phiếu' })).not.toBeInTheDocument()
  })

  it('in phiếu điều chuyển chưa bàn giao và biên bản bàn giao', { timeout: 30_000 }, async () => {
    mockApi({
      ...routes(itSession()),
      'GET /api/v1/equipment/transfers/dc-1': transfer(),
      'GET /api/v1/equipment/transfers/dc-2': transfer({
        id: 'dc-2',
        status: 'Completed',
        currentStep: null,
        completedAtUtc: '2026-12-02T03:00:00Z',
        completedByName: 'Kỹ thuật viên CNTT Demo',
        steps: [{ step: 'It', state: 'Approved', actorName: 'Phòng CNTT Demo', atUtc: '2026-12-01T02:00:00Z' }],
        items: transfer().items.map((i) => ({ ...i, condition: 'Tốt' })),
      }),
    })
    const { unmount } = renderApp('/thiet-bi/dieu-chuyen/dc-1/bien-ban')
    expect(await screen.findByRole('heading', { name: 'PHIẾU ĐIỀU CHUYỂN THIẾT BỊ CÔNG NGHỆ THÔNG TIN' })).toBeInTheDocument()
    expect(screen.getByText('Trạng thái: chờ phòng quản lý thiết bị duyệt; chưa bàn giao.')).toBeInTheDocument()
    expect(within(screen.getByRole('table', { name: 'Các cấp duyệt' })).getByText('Chưa duyệt')).toBeInTheDocument()
    unmount()

    renderApp('/thiet-bi/dieu-chuyen/dc-2/bien-ban')
    expect(await screen.findByRole('heading', { name: 'BIÊN BẢN BÀN GIAO THIẾT BỊ CÔNG NGHỆ THÔNG TIN' })).toBeInTheDocument()
    expect(screen.getAllByText('Tốt')).toHaveLength(2)
    expect(screen.getByText('22.000.000 đ')).toBeInTheDocument()
    expect(screen.getByText('Bên nhận')).toBeInTheDocument()
    expect(screen.getByText(/Đã duyệt: Phòng CNTT Demo/)).toBeInTheDocument()
  })
})
