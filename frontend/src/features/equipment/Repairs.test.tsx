import { screen, waitFor, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { afterEach, describe, expect, it, vi } from 'vitest'
import type { PagedResult } from '../../api/admin'
import type { Holiday, RepairActions, RepairDetail, RepairListItem, RepairSummary } from '../../api/equipment'
import { Permissions } from '../../auth/permissions'
import {
  choose,
  detail,
  dialogTitled,
  equipmentRoutes,
  expectTableFitsLaptop,
  itSession,
  lastCall,
  nurseSession,
  settings,
  technicianSession,
} from '../../test/equipmentFixtures'
import { baseRoutes, session } from '../../test/fixtures'
import { mockApi, problem, type ApiCall } from '../../test/mockApi'
import { renderApp } from '../../test/renderApp'

// Dữ liệu giả lập cho test (không phải dữ liệu thật).
const noActions: RepairActions = {
  receive: false,
  assign: false,
  start: false,
  pause: false,
  complete: false,
  accept: false,
  return: false,
  cancel: false,
}

const repair = (overrides: Partial<RepairDetail> = {}): RepairDetail => ({
  id: 'r-1',
  number: 'SC-2026-000001',
  assetId: 'a-1',
  assetCode: 'DEMO-PC-02',
  assetName: 'Máy tính điều dưỡng (giả lập)',
  departmentId: 'd-noi',
  departmentName: 'Khoa Nội tổng hợp',
  critical: false,
  reporterName: 'Điều dưỡng Demo',
  contactPhone: '0900000001',
  description: 'Máy không lên màn hình (giả lập)',
  priority: 'High',
  status: 'New',
  reportedAtUtc: '2026-12-01T01:00:00Z',
  dueAtUtc: '2026-12-01T09:00:00Z',
  overdue: false,
  paused: false,
  receivedAtUtc: null,
  startedAtUtc: null,
  completedAtUtc: null,
  acceptedAtUtc: null,
  cancelledAtUtc: null,
  technicianUserId: null,
  technicianName: null,
  method: null,
  vendorTicketNumber: null,
  vendorPromisedDate: null,
  vendorLate: false,
  fixed: null,
  cause: null,
  causeNote: null,
  resolution: null,
  action: null,
  laborHours: 0,
  externalCost: 0,
  acceptedByName: null,
  autoAccepted: false,
  rating: null,
  feedback: null,
  returnCount: 0,
  cancelReason: null,
  resolutionHours: null,
  entries: [
    {
      id: 'en-1',
      kind: 'Reported',
      atUtc: '2026-12-01T01:00:00Z',
      text: 'Báo hỏng, mức cao: Máy không lên màn hình (giả lập)',
      actorName: 'Điều dưỡng Demo',
    },
  ],
  actions: noActions,
  ...overrides,
})

const listItem = (r: RepairDetail): RepairListItem => ({
  id: r.id,
  number: r.number,
  assetId: r.assetId,
  assetCode: r.assetCode,
  assetName: r.assetName,
  departmentId: r.departmentId,
  departmentName: r.departmentName,
  critical: r.critical,
  reporterName: r.reporterName,
  description: r.description,
  priority: r.priority,
  status: r.status,
  reportedAtUtc: r.reportedAtUtc,
  dueAtUtc: r.dueAtUtc,
  overdue: r.overdue,
  paused: r.paused,
  technicianName: r.technicianName,
  completedAtUtc: r.completedAtUtc,
})

const repairPage = (items: RepairListItem[]): PagedResult<RepairListItem> => ({
  items,
  page: 1,
  pageSize: 20,
  totalCount: items.length,
  totalPages: 1,
})

const summary: RepairSummary = {
  from: '2026-11-01',
  to: '2026-12-01',
  open: 2,
  overdue: 1,
  paused: 0,
  awaitingAcceptance: 1,
  openByStatus: [],
  reported: 6,
  completed: 4,
  completedOnTime: 3,
  onTimeRate: 75,
  averageResolutionHours: 5.5,
  averageRating: 4.5,
  byDepartment: [
    { key: 'd-noi', label: 'Khoa Nội tổng hợp', count: 4 },
    { key: 'd-kkb', label: 'Khoa Khám bệnh', count: 2 },
  ],
  byCause: [{ key: 'Hardware', label: 'Phần cứng hỏng, hao mòn', count: 3 }],
  byTechnician: [{ key: 'u-ktv', label: 'Kỹ thuật viên CNTT Demo', count: 4 }],
}

const headSession = () =>
  session({
    id: 'u-truongkhoa',
    userName: 'truongkhoa.demo',
    fullName: 'Trưởng khoa Demo',
    roles: [{ id: 'r-head', code: 'HEAD', name: 'Trưởng khoa' }],
    permissions: [Permissions.EquipmentReport, Permissions.EquipmentApprove],
  })

const completed = repair({
  status: 'Completed',
  technicianName: 'Kỹ thuật viên CNTT Demo',
  method: 'InHouse',
  fixed: true,
  cause: 'Hardware',
  resolution: 'Thay card màn hình (giả lập)',
  completedAtUtc: '2026-12-01T04:30:00Z',
  resolutionHours: 3.5,
  actions: { ...noActions, accept: true, return: true },
})

describe('Phiếu sửa chữa thiết bị CNTT', () => {
  afterEach(() => {
    vi.restoreAllMocks()
  })

  it('khoa quét tem báo hỏng: hồ sơ mở ngay hộp báo hỏng, gửi xong mở phiếu vừa lập', { timeout: 30_000 }, async () => {
    const user = userEvent.setup()
    const asset = detail({ canEdit: false, canEditConfiguration: false })
    const { calls } = mockApi({
      ...baseRoutes(nurseSession()),
      ...equipmentRoutes,
      'GET /api/v1/equipment/assets/lookup': asset,
      'GET /api/v1/equipment/assets/a-1': asset,
      'POST /api/v1/equipment/repairs': repair(),
      'GET /api/v1/equipment/repairs/r-1': repair(),
    })
    renderApp('/thiet-bi/ma?ma=DEMO-PC-02&baohong=1')

    const dialog = await dialogTitled('Báo hỏng DEMO-PC-02 · Máy tính điều dưỡng (giả lập)')
    expect(lastCall(calls, 'GET', '/api/v1/equipment/repairs')?.search).toBe('?view=All&page=1&pageSize=10&assetId=a-1')
    await user.click(within(dialog).getByRole('button', { name: 'Gửi báo hỏng' }))
    expect(await within(dialog).findByText('Nhập mô tả sự cố.')).toBeInTheDocument()

    await user.type(within(dialog).getByLabelText('Mô tả sự cố'), 'Máy không lên màn hình (giả lập)')
    await user.click(within(dialog).getByText('Cao'))
    await user.type(within(dialog).getByLabelText('Số điện thoại liên hệ'), '0900000001')
    await user.click(within(dialog).getByRole('button', { name: 'Gửi báo hỏng' }))

    await waitFor(() =>
      expect(lastCall(calls, 'POST', '/api/v1/equipment/repairs')?.body).toEqual({
        assetId: 'a-1',
        description: 'Máy không lên màn hình (giả lập)',
        priority: 'High',
        contactPhone: '0900000001',
      }),
    )
    expect(await screen.findByRole('heading', { name: 'Phiếu SC-2026-000001' })).toBeInTheDocument()
    expect(screen.getByText('Đã báo hỏng. Phòng quản lý thiết bị sẽ tiếp nhận.')).toBeInTheDocument()
    expect(screen.getByText('Báo hỏng, mức cao: Máy không lên màn hình (giả lập)')).toBeInTheDocument()
    // Khoa không tiếp nhận, không xử lý phiếu.
    expect(screen.queryByRole('button', { name: 'Tiếp nhận' })).not.toBeInTheDocument()
    expect(screen.queryByRole('button', { name: 'Hoàn thành' })).not.toBeInTheDocument()
  })

  it('thiết bị đang có phiếu chưa nghiệm thu: không có nút Báo hỏng, quét tem thì chỉ ra phiếu đó', { timeout: 30_000 }, async () => {
    mockApi({
      ...baseRoutes(nurseSession()),
      ...equipmentRoutes,
      'GET /api/v1/equipment/assets/a-1': detail({ canEdit: false, canEditConfiguration: false }),
      'GET /api/v1/equipment/repairs': repairPage([listItem(completed)]),
    })
    renderApp('/thiet-bi/tai-san/a-1?baohong=1')

    expect(await screen.findByText(/đã sửa, chờ nghiệm thu: vẫn hỏng thì mở phiếu, bấm Không đồng ý nghiệm thu/)).toBeInTheDocument()
    // Phiếu nằm ở thông báo và ở thẻ Phiếu sửa chữa của hồ sơ.
    expect(screen.getAllByRole('link', { name: 'SC-2026-000001' })).toHaveLength(2)
    expect(screen.queryByRole('button', { name: /Báo hỏng/ })).not.toBeInTheDocument()
    expect(screen.queryByRole('dialog')).not.toBeInTheDocument()
  })

  it('kỹ thuật viên tiếp nhận, gửi hãng (dừng đồng hồ), nhận về làm tiếp, báo hoàn thành', { timeout: 30_000 }, async () => {
    const user = userEvent.setup()
    const working = { ...noActions, start: true, pause: true, complete: true }
    const received = { status: 'Received', technicianName: 'Kỹ thuật viên CNTT Demo', method: 'Warranty' } as const
    let current = repair({ actions: { ...noActions, receive: true } })
    const { calls } = mockApi({
      ...baseRoutes(technicianSession()),
      ...equipmentRoutes,
      'GET /api/v1/equipment/repairs/r-1': () => current,
      'POST /api/v1/equipment/repairs/r-1/receive': () => (current = repair({ ...received, actions: working })),
      'POST /api/v1/equipment/repairs/r-1/pause': () =>
        (current = repair({ ...received, status: 'SentToVendor', paused: true, vendorTicketNumber: 'RMA-01', actions: working })),
      'POST /api/v1/equipment/repairs/r-1/start': () =>
        (current = repair({ ...received, status: 'InProgress', vendorTicketNumber: 'RMA-01', actions: { ...working, start: false } })),
      'POST /api/v1/equipment/repairs/r-1/complete': (call: ApiCall) =>
        (current = repair({
          ...received,
          status: 'Completed',
          vendorTicketNumber: 'RMA-01',
          fixed: true,
          cause: 'Hardware',
          resolution: (call.body as { resolution: string }).resolution,
          action: 'SendToVendor',
          laborHours: 1.5,
          resolutionHours: 6,
        })),
    })
    renderApp('/thiet-bi/sua-chua/r-1')

    await user.click(await screen.findByRole('button', { name: 'Tiếp nhận' }))
    let dialog = await dialogTitled('Tiếp nhận phiếu SC-2026-000001')
    // Kỹ thuật viên tự nhận phiếu: không chọn người.
    expect(within(dialog).queryByLabelText('Kỹ thuật viên')).not.toBeInTheDocument()
    await user.click(within(dialog).getByLabelText('Bảo hành hãng'))
    await user.click(within(dialog).getByRole('button', { name: 'Tiếp nhận' }))
    await waitFor(() =>
      expect(lastCall(calls, 'POST', '/api/v1/equipment/repairs/r-1/receive')?.body).toEqual({
        technicianUserId: null,
        method: 'Warranty',
        priority: 'High',
      }),
    )

    await user.click(await screen.findByRole('button', { name: 'Chờ linh kiện / gửi hãng' }))
    dialog = await dialogTitled('Tạm dừng phiếu SC-2026-000001')
    await user.click(within(dialog).getByText('Gửi hãng, bảo hành'))
    await user.type(within(dialog).getByLabelText('Số phiếu của hãng (RMA)'), 'RMA-01')
    await user.click(within(dialog).getByRole('button', { name: 'Lưu' }))
    await waitFor(() =>
      expect(lastCall(calls, 'POST', '/api/v1/equipment/repairs/r-1/pause')?.body).toEqual({
        reason: 'SentToVendor',
        vendorTicketNumber: 'RMA-01',
        vendorPromisedDate: null,
        note: null,
      }),
    )
    expect(await screen.findByText('Đang dừng đồng hồ')).toBeInTheDocument()

    await user.click(screen.getByRole('button', { name: 'Làm tiếp' }))
    expect(await screen.findByText('Phiếu chuyển sang Đang xử lý.')).toBeInTheDocument()
    expect(screen.queryByText('Đang dừng đồng hồ')).not.toBeInTheDocument()

    await user.click(screen.getByRole('button', { name: 'Hoàn thành' }))
    dialog = await dialogTitled('Hoàn thành phiếu SC-2026-000001')
    await user.click(within(dialog).getByRole('button', { name: 'Hoàn thành' }))
    expect(await within(dialog).findByText('Chọn sửa được hay không sửa được.')).toBeInTheDocument()
    expect(lastCall(calls, 'POST', '/api/v1/equipment/repairs/r-1/complete')).toBeUndefined()

    await user.click(within(dialog).getByLabelText('Sửa được'))
    await choose(user, dialog, 'Nhóm nguyên nhân', 'Phần cứng hỏng, hao mòn')
    await user.type(within(dialog).getByLabelText('Biện pháp khắc phục'), 'Hãng thay card màn hình (giả lập)')
    await choose(user, dialog, 'Hành động khắc phục chính', 'Gửi hãng, bảo hành')
    await user.type(within(dialog).getByLabelText('Giờ công'), '1.5')
    await user.click(within(dialog).getByRole('button', { name: 'Hoàn thành' }))
    await waitFor(() =>
      expect(lastCall(calls, 'POST', '/api/v1/equipment/repairs/r-1/complete')?.body).toEqual({
        fixed: true,
        cause: 'Hardware',
        causeNote: null,
        resolution: 'Hãng thay card màn hình (giả lập)',
        action: 'SendToVendor',
        laborHours: 1.5,
        externalCost: null,
      }),
    )
    expect(await screen.findByText('Đã báo hoàn thành. Khoa sẽ nghiệm thu.')).toBeInTheDocument()
    expect(screen.getByText('6 giờ (trừ thời gian chờ)')).toBeInTheDocument()
    expect(screen.queryByRole('button', { name: 'Hoàn thành' })).not.toBeInTheDocument()
  })

  it('trưởng khoa nghiệm thu, chấm 4 sao', { timeout: 30_000 }, async () => {
    const user = userEvent.setup()
    let current = completed
    const { calls } = mockApi({
      ...baseRoutes(headSession()),
      ...equipmentRoutes,
      'GET /api/v1/equipment/repairs/r-1': () => current,
      'POST /api/v1/equipment/repairs/r-1/accept': (call: ApiCall) => {
        const body = call.body as { rating: number; feedback: string }
        current = repair({
          ...completed,
          status: 'Accepted',
          acceptedByName: 'Trưởng khoa Demo',
          rating: body.rating,
          feedback: body.feedback,
          actions: noActions,
        })
        return current
      },
    })
    renderApp('/thiet-bi/sua-chua/r-1')

    expect(await screen.findByText('3,5 giờ (trừ thời gian chờ)')).toBeInTheDocument()
    await user.click(screen.getByRole('button', { name: 'Nghiệm thu' }))
    const dialog = await dialogTitled('Nghiệm thu phiếu SC-2026-000001')
    await user.click(within(dialog).getAllByRole('radio')[3])
    await user.type(within(dialog).getByLabelText('Ý kiến'), 'Máy chạy tốt')
    await user.click(within(dialog).getByRole('button', { name: 'Nghiệm thu' }))

    await waitFor(() =>
      expect(lastCall(calls, 'POST', '/api/v1/equipment/repairs/r-1/accept')?.body).toEqual({ rating: 4, feedback: 'Máy chạy tốt' }),
    )
    expect(await screen.findByText('Trưởng khoa Demo, 4/5 sao')).toBeInTheDocument()
    expect(screen.getByText('Máy chạy tốt')).toBeInTheDocument()
    expect(screen.queryByRole('button', { name: 'Nghiệm thu' })).not.toBeInTheDocument()
  })

  it('không đồng ý nghiệm thu: phải ghi lý do, phiếu trả lại kỹ thuật viên', { timeout: 30_000 }, async () => {
    const user = userEvent.setup()
    let current = completed
    const { calls } = mockApi({
      ...baseRoutes(headSession()),
      ...equipmentRoutes,
      'GET /api/v1/equipment/repairs/r-1': () => current,
      'POST /api/v1/equipment/repairs/r-1/return': () =>
        (current = repair({ ...completed, status: 'InProgress', fixed: null, returnCount: 1, actions: noActions })),
    })
    renderApp('/thiet-bi/sua-chua/r-1')

    await user.click(await screen.findByRole('button', { name: 'Không đồng ý nghiệm thu' }))
    const dialog = await dialogTitled('Không đồng ý nghiệm thu SC-2026-000001')
    await user.click(within(dialog).getByRole('button', { name: 'Trả lại kỹ thuật viên' }))
    expect(await within(dialog).findByText('Nhập lý do không đồng ý.')).toBeInTheDocument()

    await user.type(within(dialog).getByLabelText('Lý do không đồng ý'), 'Máy vẫn tắt đột ngột')
    await user.click(within(dialog).getByRole('button', { name: 'Trả lại kỹ thuật viên' }))
    await waitFor(() =>
      expect(lastCall(calls, 'POST', '/api/v1/equipment/repairs/r-1/return')?.body).toEqual({ reason: 'Máy vẫn tắt đột ngột' }),
    )
    expect(await screen.findByText('Khoa đã không đồng ý nghiệm thu 1 lần (xem nhật ký).')).toBeInTheDocument()
  })

  it('danh sách: số liệu 30 ngày, xếp hạng; lọc quá hạn, phiếu của tôi, theo khoa', { timeout: 30_000 }, async () => {
    const user = userEvent.setup()
    const late = repair({ id: 'r-2', number: 'SC-2026-000002', status: 'InProgress', overdue: true, technicianName: 'Kỹ thuật viên CNTT Demo' })
    const { calls } = mockApi({
      ...baseRoutes(itSession()),
      ...equipmentRoutes,
      'GET /api/v1/equipment/repairs': repairPage([listItem(repair()), listItem(late)]),
      'GET /api/v1/equipment/repairs/summary': summary,
      'GET /api/v1/equipment/assets/lookup': detail(),
      'GET /api/v1/equipment/assets/a-1': detail(),
    })
    renderApp('/thiet-bi/sua-chua')

    const lateRow = (await screen.findByRole('link', { name: 'SC-2026-000002' })).closest('tr') as HTMLElement
    expect(within(lateRow).getByText('Quá hạn')).toBeInTheDocument()
    // Bảng vừa màn hình 1366 px (quyết định 77): khoa ghi dưới thiết bị, kỹ thuật viên dưới trạng thái.
    expect(within(lateRow).getByText('Khoa Nội tổng hợp')).toBeInTheDocument()
    expect(within(lateRow).getByText('Kỹ thuật viên CNTT Demo')).toBeInTheDocument()
    expectTableFitsLaptop(lateRow)
    expect(lastCall(calls, 'GET', '/api/v1/equipment/repairs')?.search).toBe('?view=Open&page=1&pageSize=20')
    expect(await screen.findByText('Đúng hạn 75%, xử lý trung bình 5,5 giờ')).toBeInTheDocument()
    expect(within(screen.getByRole('list', { name: 'Phiếu báo theo khoa' })).getByText('Khoa Khám bệnh')).toBeInTheDocument()
    expect(within(screen.getByRole('list', { name: 'Kỹ thuật viên (phiếu hoàn thành)' })).getByText('Kỹ thuật viên CNTT Demo')).toBeInTheDocument()

    expect(screen.getByRole('radio', { name: 'Quá hạn' }).closest('.ant-segmented')).toHaveClass('equipment-views')
    // Ô chọn của Segmented không bấm trực tiếp được: bấm vào nhãn.
    await user.click(screen.getByRole('radio', { name: 'Quá hạn' }).closest('label') as HTMLElement)
    await waitFor(() => expect(lastCall(calls, 'GET', '/api/v1/equipment/repairs')?.search).toContain('view=Overdue'))
    await user.click(screen.getByLabelText('Phiếu của tôi'))
    await waitFor(() => expect(lastCall(calls, 'GET', '/api/v1/equipment/repairs')?.search).toContain('mine=true'))
    await choose(user, document.body, 'Khoa', 'Khoa Khám bệnh')
    await waitFor(() => expect(lastCall(calls, 'GET', '/api/v1/equipment/repairs')?.search).toContain('departmentId=d-kkb'))
    expect(lastCall(calls, 'GET', '/api/v1/equipment/repairs')?.search).toContain('view=Overdue')

    // Máy quét 2D gõ đường dẫn trên tem vào ô tìm: mở hồ sơ để báo hỏng (thiết bị này đang có phiếu chưa xong).
    await user.type(screen.getByLabelText('Tìm phiếu'), 'https://pm.example/thiet-bi/ma?ma=demo-pc-02{Enter}')
    expect(await screen.findByText(/Thiết bị đang có phiếu/)).toBeInTheDocument()
    expect(lastCall(calls, 'GET', '/api/v1/equipment/assets/lookup')?.search).toBe('?code=DEMO-PC-02')
    expect(screen.queryByRole('dialog')).not.toBeInTheDocument()
  })

  it('Phòng CNTT sửa hạn xử lý (chỉ gửi tham số sửa chữa), khoa trọng yếu, ngày nghỉ', { timeout: 30_000 }, async () => {
    const user = userEvent.setup()
    let holidays: Holiday[] = [{ date: '2027-01-01', name: 'Tết Dương lịch (giả lập)' }]
    const { calls } = mockApi({
      ...baseRoutes(itSession()),
      ...equipmentRoutes,
      'PUT /api/v1/equipment/settings': (call: ApiCall) => ({
        values: { ...settings.values, ...(call.body as object) },
        updatedAtUtc: '2026-12-01T03:00:00Z',
        updatedBy: 'Phòng CNTT Demo (cntt.demo)',
      }),
      'GET /api/v1/equipment/critical-departments': ['d-kkb'],
      'PUT /api/v1/equipment/critical-departments': (call: ApiCall) => (call.body as { departmentIds: string[] }).departmentIds,
      'GET /api/v1/equipment/holidays': () => holidays,
      'DELETE /api/v1/equipment/holidays/2027-01-01': () => (holidays = []),
    })
    renderApp('/thiet-bi/danh-muc')

    await user.click(await screen.findByRole('tab', { name: 'Sửa chữa' }))
    const high = await screen.findByLabelText('Cao (giờ)')
    await user.clear(high)
    await user.type(high, '6')
    await user.click(screen.getByLabelText('Thứ Bảy'))
    await user.click(screen.getByRole('button', { name: 'Lưu tham số sửa chữa' }))
    await waitFor(() =>
      expect(lastCall(calls, 'PUT', '/api/v1/equipment/settings')?.body).toEqual({
        slaEmergencyHours: 2,
        slaHighHours: 6,
        slaMediumHours: 24,
        slaLowHours: 72,
        slaCriticalFactor: 0.5,
        slaCritical24h: true,
        workdayStart: '07:00',
        workdayEnd: '17:00',
        workDays: '1,2,3,4,5',
        pauseSlaOnWait: true,
        autoAcceptDays: 3,
      }),
    )

    // Khoa trọng yếu: đang có Khoa Khám bệnh, thêm Khoa Nội.
    expect(await screen.findByTitle('Khoa Khám bệnh')).toBeInTheDocument()
    expect(screen.getByRole('button', { name: 'Lưu khoa trọng yếu' })).toBeDisabled()
    await choose(user, document.body, 'Khoa trọng yếu', 'Khoa Nội tổng hợp')
    await user.click(screen.getByRole('button', { name: 'Lưu khoa trọng yếu' }))
    await waitFor(() =>
      expect(lastCall(calls, 'PUT', '/api/v1/equipment/critical-departments')?.body).toEqual({ departmentIds: ['d-kkb', 'd-noi'] }),
    )

    // Ngày nghỉ: xóa sau khi xác nhận.
    expect(screen.getByText('Tết Dương lịch (giả lập)')).toBeInTheDocument()
    await user.click(screen.getByRole('button', { name: 'Xóa ngày nghỉ 01/01/2027' }))
    await user.click(await screen.findByRole('button', { name: 'Xóa' }))
    expect(await screen.findByText('Chưa khai báo ngày nghỉ.')).toBeInTheDocument()
    expect(lastCall(calls, 'DELETE', '/api/v1/equipment/holidays/2027-01-01')).toBeDefined()
  })

  it('Phòng CNTT giao phiếu cho kỹ thuật viên, đổi mức ưu tiên', { timeout: 30_000 }, async () => {
    const user = userEvent.setup()
    const { calls } = mockApi({
      ...baseRoutes(itSession()),
      ...equipmentRoutes,
      'GET /api/v1/equipment/repairs/r-1': repair({ actions: { ...noActions, receive: true, assign: true, cancel: true } }),
      'GET /api/v1/equipment/technicians': [{ id: 'u-ktv', fullName: 'Kỹ thuật viên CNTT Demo', userName: 'kythuat.demo' }],
      'POST /api/v1/equipment/repairs/r-1/receive': repair({
        status: 'Received',
        priority: 'Emergency',
        technicianUserId: 'u-ktv',
        technicianName: 'Kỹ thuật viên CNTT Demo',
        method: 'InHouse',
      }),
    })
    renderApp('/thiet-bi/sua-chua/r-1')

    await user.click(await screen.findByRole('button', { name: 'Giao kỹ thuật viên' }))
    const dialog = await dialogTitled('Giao phiếu SC-2026-000001')
    await user.click(within(dialog).getByRole('button', { name: 'Giao' }))
    expect(await within(dialog).findByText('Chọn kỹ thuật viên.')).toBeInTheDocument()
    await choose(user, dialog, 'Kỹ thuật viên', 'Kỹ thuật viên CNTT Demo')
    await choose(user, dialog, 'Mức ưu tiên', 'Khẩn cấp')
    await user.click(within(dialog).getByRole('button', { name: 'Giao' }))
    await waitFor(() =>
      expect(lastCall(calls, 'POST', '/api/v1/equipment/repairs/r-1/receive')?.body).toEqual({
        technicianUserId: 'u-ktv',
        method: 'InHouse',
        priority: 'Emergency',
      }),
    )
    expect(await screen.findByText('Đã giao kỹ thuật viên.')).toBeInTheDocument()
    expect(screen.getByText('Khẩn cấp')).toBeInTheDocument()
  })

  it('máy chủ từ chối thao tác (phiếu đã đổi): báo lỗi trong hộp, không đóng hộp', { timeout: 30_000 }, async () => {
    const user = userEvent.setup()
    mockApi({
      ...baseRoutes(itSession()),
      ...equipmentRoutes,
      'GET /api/v1/equipment/repairs/r-1': repair({ actions: { ...noActions, receive: true, assign: true, cancel: true } }),
      'GET /api/v1/equipment/technicians': [{ id: 'u-ktv', fullName: 'Kỹ thuật viên CNTT Demo', userName: 'kythuat.demo' }],
      'POST /api/v1/equipment/repairs/r-1/cancel': problem(409, 'Phiếu vừa được người khác cập nhật. Tải lại rồi thử lại.'),
    })
    renderApp('/thiet-bi/sua-chua/r-1')

    await user.click(await screen.findByRole('button', { name: 'Hủy phiếu' }))
    const dialog = await dialogTitled('Hủy phiếu SC-2026-000001')
    await user.type(within(dialog).getByLabelText('Lý do hủy'), 'Báo nhầm thiết bị')
    await user.click(within(dialog).getByRole('button', { name: 'Hủy phiếu' }))
    expect(await within(dialog).findByText('Phiếu vừa được người khác cập nhật. Tải lại rồi thử lại.')).toBeInTheDocument()
    expect(screen.getByRole('dialog')).toBeInTheDocument()
  })
})
