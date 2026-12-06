import { screen, waitFor, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { afterEach, describe, expect, it, vi } from 'vitest'
import type { EquipmentDashboard } from '../../api/equipmentDashboard'
import type { InspectionListItem } from '../../api/equipmentInspections'
import { equipmentRoutes, itSession, lastCall, nurseSession } from '../../test/equipmentFixtures'
import { baseRoutes } from '../../test/fixtures'
import { mockApi, problem } from '../../test/mockApi'
import { renderApp } from '../../test/renderApp'

// Dữ liệu giả lập cho test (không phải dữ liệu thật).
const overdueXray: InspectionListItem = {
  id: 'i-xq',
  assetId: 'a-xq',
  assetCode: 'DEMO-XQ-01',
  assetName: 'Máy X-quang phòng khám (giả lập)',
  typeName: 'Máy X-quang',
  group: 'Medical',
  departmentId: 'd-kkb',
  departmentName: 'Khoa Khám bệnh',
  assetStatus: 'InUse',
  kind: 'Verification',
  intervalMonths: 12,
  dueDate: '2026-11-28',
  daysLeft: -3,
  state: 'Overdue',
  lastPerformedOn: '2025-11-20',
  lastResult: 'Pass',
  lastCertificateNumber: 'GCN-01/2025',
  note: null,
}

const months = Array.from({ length: 12 }, (_, i) => ({
  month: `2026-${String(i + 1).padStart(2, '0')}`,
  reported: i === 11 ? 4 : 1,
  completed: i === 11 ? 2 : 1,
}))

const dashboard = (overrides: Partial<EquipmentDashboard> = {}): EquipmentDashboard => ({
  group: null,
  assets: 128,
  totalCost: 2_167_000_000,
  byStatus: [
    { key: 'InUse', label: 'Đang sử dụng', count: 110 },
    { key: 'InStock', label: 'Trong kho', count: 9 },
    { key: 'Broken', label: 'Hỏng', count: 4 },
    { key: 'UnderRepair', label: 'Đang sửa chữa', count: 3 },
    { key: 'PendingDisposal', label: 'Chờ thanh lý', count: 2 },
  ],
  byGroup: [
    { key: 'It', label: 'CNTT', count: 96 },
    { key: 'Medical', label: 'Y tế', count: 32 },
  ],
  byType: [
    { key: 't-pc', label: 'Máy tính để bàn', count: 70 },
    { key: 't-xq', label: 'Máy X-quang', count: 2 },
  ],
  byDepartment: [
    { key: 'd-noi', label: 'Khoa Nội tổng hợp', count: 40 },
    { key: 'kho', label: 'Kho thiết bị', count: 9 },
  ],
  warrantyExpiringSoon: 5,
  warrantyWarnDays: 60,
  overLifespan: 12,
  inspections: { overdue: 1, due: 1, dueSoon: 2, failed: 1, missing: 3, active: 9, warnDays: 30, dueDays: 7 },
  inspectionAttention: [overdueXray],
  repairsOpen: 6,
  repairsOverdue: 3,
  repairsAwaitingAcceptance: 2,
  repairsByMonth: months,
  maintenanceOpen: 7,
  maintenanceOverdue: 1,
  ...overrides,
})

const tile = (label: string) => screen.getByRole('group', { name: label })
const list = (name: string) => screen.getByRole('list', { name })

describe('Dashboard trang thiết bị (quyết định 75)', () => {
  afterEach(() => {
    vi.restoreAllMocks()
  })

  it('phòng quản lý: ô chỉ số, việc cần chú ý, lịch kiểm định, sửa chữa 12 tháng, xếp hạng mở danh sách đã lọc; lọc nhóm y tế', { timeout: 30_000 }, async () => {
    const user = userEvent.setup()
    const { calls } = mockApi({
      ...baseRoutes(itSession()),
      ...equipmentRoutes,
      'GET /api/v1/equipment/assets': { items: [], page: 1, pageSize: 20, totalCount: 0, totalPages: 0 },
      'GET /api/v1/equipment/depreciation/alerts': { year: 2026, fullyDepreciatedCount: 4, expiringCount: 2, items: [] },
      'GET /api/v1/equipment/dashboard': (call) =>
        call.search === '?group=Medical'
          ? dashboard({ group: 'Medical', assets: 32, totalCost: 1_500_000_000, byGroup: [], byType: [{ key: 't-xq', label: 'Máy X-quang', count: 2 }] })
          : dashboard(),
    })
    const { router } = renderApp('/thiet-bi/dashboard')

    expect(await screen.findByRole('heading', { name: 'Dashboard trang thiết bị' })).toBeInTheDocument()
    await waitFor(() => expect(within(tile('Thiết bị')).getByText('128')).toBeInTheDocument())
    expect(lastCall(calls, 'GET', '/api/v1/equipment/dashboard')?.search).toBe('')
    expect(within(tile('Thiết bị')).getByText('Nguyên giá 2.167.000.000 đ')).toBeInTheDocument()
    expect(within(tile('Sửa chữa đang mở')).getByText('6')).toBeInTheDocument()
    expect(within(tile('Sửa chữa đang mở')).getByText('3 quá hạn, 2 chờ nghiệm thu')).toBeInTheDocument()
    expect(within(tile('Kiểm định, bảo hiểm cần xử lý')).getByText('5')).toBeInTheDocument()
    expect(within(tile('Kiểm định, bảo hiểm cần xử lý')).getByText('1 hết hạn, 1 đến hạn, 2 gần hạn, 1 không đạt; 3 chưa lập lịch')).toBeInTheDocument()
    expect(within(tile('Bảo trì chưa làm')).getByText('1 quá hạn')).toBeInTheDocument()
    expect(screen.getByText(/Số liệu toàn bệnh viện; không tính thiết bị đã thanh lý/)).toBeInTheDocument()

    // Việc cần chú ý: bấm mở danh sách đúng bộ lọc.
    const attention = list('Cần chú ý')
    expect(within(attention).getByRole('link', { name: 'Phiếu sửa chữa quá hạn' })).toHaveAttribute('href', '/thiet-bi/sua-chua?xem=Overdue')
    expect(within(attention).getByRole('link', { name: 'Sửa xong, chờ khoa nghiệm thu' })).toHaveAttribute(
      'href',
      '/thiet-bi/sua-chua?xem=AwaitingAcceptance',
    )
    expect(within(attention).getByRole('link', { name: 'Kiểm định không đạt' })).toHaveAttribute('href', '/thiet-bi/kiem-dinh')
    expect(within(attention).getByRole('link', { name: 'Kiểm định, bảo hiểm đến hạn' })).toHaveAttribute('href', '/thiet-bi/kiem-dinh')
    expect(within(attention).getByRole('link', { name: 'Bảo trì quá hạn' })).toHaveAttribute('href', '/thiet-bi/bao-tri?xem=Overdue')
    expect(within(attention).getByRole('link', { name: 'Thiết bị hỏng, chưa sửa' })).toHaveAttribute('href', '/thiet-bi/tai-san?tt=Broken')
    expect(within(attention).getByRole('link', { name: 'Chờ thanh lý' })).toHaveAttribute('href', '/thiet-bi/tai-san?tt=PendingDisposal')
    // Quyết định 91: phòng quản lý thiết bị thấy số tài sản đã tính đủ hao mòn, sắp hết thời gian sử dụng.
    const full = await within(attention).findByRole('link', { name: 'Đã tính đủ hao mòn, còn dùng' })
    expect(full).toHaveAttribute('href', '/thiet-bi/hao-mon?tab=canh-bao')
    expect(within(full.closest('li') as HTMLElement).getByText('4')).toBeInTheDocument()
    expect(within(attention).getByRole('link', { name: 'Sắp hết thời gian sử dụng (hao mòn)' })).toHaveAttribute('href', '/thiet-bi/hao-mon?tab=canh-bao')
    const warranty = within(attention).getByText('Hết bảo hành trong 60 ngày tới').closest('li') as HTMLElement
    expect(within(warranty).getByText('5')).toBeInTheDocument()
    expect(within(within(attention).getByText('Đã quá tuổi thọ dự kiến').closest('li') as HTMLElement).getByText('12')).toBeInTheDocument()

    // Lịch kiểm định cần xử lý.
    const xray = screen.getByRole('link', { name: 'DEMO-XQ-01' }).closest('tr') as HTMLElement
    expect(within(xray).getByText('Khoa Khám bệnh')).toBeInTheDocument()
    expect(within(xray).getByText('quá hạn 3 ngày')).toBeInTheDocument()
    expect(within(xray).getByText('Hết hạn')).toBeInTheDocument()
    expect(screen.getByRole('link', { name: 'Xem tất cả' })).toHaveAttribute('href', '/thiet-bi/kiem-dinh')

    // Sửa chữa 12 tháng: bảng số liệu của biểu đồ cho trình đọc màn hình.
    expect(screen.getByRole('img', { name: 'Phiếu sửa chữa báo hỏng và hoàn thành theo tháng' })).toBeInTheDocument()
    const chartTable = screen.getByRole('table', { name: 'Phiếu sửa chữa báo hỏng và hoàn thành theo tháng' })
    const december = within(chartTable).getByRole('rowheader', { name: '12/2026' }).closest('tr') as HTMLElement
    expect(within(december).getAllByRole('cell').map((c) => c.textContent)).toEqual(['4', '2'])
    expect(within(chartTable).getAllByRole('rowheader')).toHaveLength(12)

    // Xếp hạng: tên dòng mở danh sách tài sản đã lọc.
    expect(within(list('Theo nhóm')).getByRole('link', { name: 'Y tế' })).toHaveAttribute('href', '/thiet-bi/tai-san?nhom=Medical')
    expect(within(list('Theo trạng thái')).getByRole('link', { name: 'Đang sử dụng' })).toHaveAttribute('href', '/thiet-bi/tai-san?tt=InUse')
    expect(within(list('Theo loại (nhiều nhất)')).getByRole('link', { name: 'Máy tính để bàn' })).toHaveAttribute('href', '/thiet-bi/tai-san?loai=t-pc')
    expect(within(list('Theo khoa (nhiều nhất)')).getByRole('link', { name: 'Kho thiết bị' })).toHaveAttribute('href', '/thiet-bi/tai-san?khoa=kho')

    // Lọc nhóm y tế: gửi nhóm lên máy chủ, ghi trên địa chỉ, liên kết giữ nhóm, bỏ xếp hạng theo nhóm.
    await user.click(within(document.querySelector('.ant-segmented') as HTMLElement).getByText('Y tế'))
    await waitFor(() => expect(lastCall(calls, 'GET', '/api/v1/equipment/dashboard')?.search).toBe('?group=Medical'))
    await waitFor(() => expect(within(tile('Thiết bị')).getByText('32')).toBeInTheDocument())
    expect(router.state.location.search).toBe('?nhom=Medical')
    expect(screen.getByText(/Số liệu toàn bệnh viện, nhóm Y tế; không tính thiết bị đã thanh lý/)).toBeInTheDocument()
    expect(screen.queryByText('Theo nhóm')).not.toBeInTheDocument()
    expect(within(list('Cần chú ý')).getByRole('link', { name: 'Kiểm định, bảo hiểm hết hạn' })).toHaveAttribute('href', '/thiet-bi/kiem-dinh?nhom=Medical')
    expect(within(list('Cần chú ý')).getByRole('link', { name: 'Thiết bị cần kiểm định, bảo hiểm chưa lập lịch' })).toHaveAttribute(
      'href',
      '/thiet-bi/kiem-dinh?xem=Missing&nhom=Medical',
    )
    expect(screen.getByRole('link', { name: 'Xem tất cả' })).toHaveAttribute('href', '/thiet-bi/kiem-dinh?nhom=Medical')
    await user.click(within(list('Theo trạng thái')).getByRole('link', { name: 'Đang sử dụng' }))
    await waitFor(() => expect(router.state.location.pathname).toBe('/thiet-bi/tai-san'))
    expect(router.state.location.search).toBe('?tt=InUse&nhom=Medical')
  })

  it('khoa: số liệu thiết bị của khoa mình; không nhắc bảo hành khi tham số là 0; số 0 không có liên kết', async () => {
    mockApi({
      ...baseRoutes(nurseSession()),
      ...equipmentRoutes,
      'GET /api/v1/equipment/dashboard': dashboard({
        assets: 40,
        byDepartment: [{ key: 'd-noi', label: 'Khoa Nội tổng hợp', count: 40 }],
        warrantyExpiringSoon: 0,
        warrantyWarnDays: 0,
        inspections: { overdue: 0, due: 0, dueSoon: 0, failed: 0, missing: 0, active: 3, warnDays: 30, dueDays: 7 },
        inspectionAttention: [],
        repairsOverdue: 0,
      }),
    })
    renderApp('/thiet-bi/dashboard')

    expect(await screen.findByText(/Số liệu thiết bị của khoa bạn; không tính thiết bị đã thanh lý/)).toBeInTheDocument()
    expect(within(list('Theo khoa')).getByRole('link', { name: 'Khoa Nội tổng hợp' })).toHaveAttribute('href', '/thiet-bi/tai-san?khoa=d-noi')
    expect(screen.getByText('Không có lịch nào hết hạn, đến hạn, gần hạn hay không đạt.')).toBeInTheDocument()
    const attention = list('Cần chú ý')
    expect(within(attention).queryByText(/Hết bảo hành trong/)).not.toBeInTheDocument()
    expect(within(attention).getByText('Phiếu sửa chữa quá hạn')).toBeInTheDocument()
    expect(within(attention).queryByRole('link', { name: 'Phiếu sửa chữa quá hạn' })).not.toBeInTheDocument()
    expect(within(attention).queryByRole('link', { name: 'Kiểm định, bảo hiểm quá hạn' })).not.toBeInTheDocument()
  })

  it('mở từ địa chỉ ?nhom=Facility: lọc nhóm HCQT (quyết định 76), nút nhóm có đủ Tất cả, CNTT, Y tế, HCQT', async () => {
    const { calls } = mockApi({
      ...baseRoutes(itSession()),
      ...equipmentRoutes,
      'GET /api/v1/equipment/dashboard': (call) =>
        call.search === '?group=Facility'
          ? dashboard({ group: 'Facility', assets: 12, totalCost: 950_000_000, byGroup: [], byType: [{ key: 't-dh', label: 'Điều hòa', count: 10 }] })
          : dashboard(),
    })
    renderApp('/thiet-bi/dashboard?nhom=Facility')

    await waitFor(() => expect(within(tile('Thiết bị')).getByText('12')).toBeInTheDocument())
    expect(lastCall(calls, 'GET', '/api/v1/equipment/dashboard')?.search).toBe('?group=Facility')
    expect(screen.getByText(/Số liệu toàn bệnh viện, nhóm HCQT; không tính thiết bị đã thanh lý/)).toBeInTheDocument()
    const groups = document.querySelector('.ant-segmented') as HTMLElement
    expect(within(groups).getAllByRole('radio').map((r) => r.closest('label')?.textContent)).toEqual(['Tất cả', 'CNTT', 'Y tế', 'HCQT'])
    expect(within(groups).getByRole('radio', { name: 'HCQT' })).toBeChecked()
    expect(within(list('Theo loại (nhiều nhất)')).getByRole('link', { name: 'Điều hòa' })).toHaveAttribute('href', '/thiet-bi/tai-san?loai=t-dh&nhom=Facility')
  })

  it('máy chủ lỗi: báo lỗi thay cho số liệu', async () => {
    mockApi({
      ...baseRoutes(itSession()),
      ...equipmentRoutes,
      'GET /api/v1/equipment/dashboard': () => problem(500, 'Máy chủ đang bận (giả lập).'),
    })
    renderApp('/thiet-bi/dashboard')

    expect(await screen.findByText('Máy chủ đang bận (giả lập).')).toBeInTheDocument()
    expect(screen.queryByRole('group', { name: 'Thiết bị' })).not.toBeInTheDocument()
  })
})
