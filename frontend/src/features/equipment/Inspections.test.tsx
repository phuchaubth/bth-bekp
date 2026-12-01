import { screen, waitFor, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import dayjs from 'dayjs'
import { afterEach, describe, expect, it, vi } from 'vitest'
import type { AssetInspections, InspectionListItem, InspectionSummary } from '../../api/equipmentInspections'
import { choose, detail, dialogTitled, equipmentRoutes, item, itSession, lastCall, nurseSession, page, technicianSession } from '../../test/equipmentFixtures'
import { baseRoutes } from '../../test/fixtures'
import { mockApi, type ApiCall } from '../../test/mockApi'
import { renderApp } from '../../test/renderApp'

// Dữ liệu giả lập cho test (không phải dữ liệu thật).
const day = (offset: number) => dayjs().add(offset, 'day').format('YYYY-MM-DD')
const show = (offset: number) => dayjs().add(offset, 'day').format('DD/MM/YYYY')

const row = (overrides: Partial<InspectionListItem> = {}): InspectionListItem => ({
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
  dueDate: day(-3),
  daysLeft: -3,
  state: 'Overdue',
  lastPerformedOn: day(-368),
  lastResult: 'Pass',
  lastCertificateNumber: 'GCN-01/2025',
  note: null,
  ...overrides,
})

const summary = (overrides: Partial<InspectionSummary> = {}): InspectionSummary => ({
  overdue: 1,
  failed: 1,
  dueSoon: 2,
  active: 9,
  warnDays: 30,
  ...overrides,
})

const listOf = (items: InspectionListItem[]) => ({ items, page: 1, pageSize: 20, totalCount: items.length, totalPages: 1 })

describe('Kiểm định, bảo hiểm (quyết định 74, 77)', () => {
  afterEach(() => {
    vi.restoreAllMocks()
  })

  it('phòng quản lý xem số liệu nhắc, danh sách cần xử lý, lọc; thêm lịch cho nhiều thiết bị', { timeout: 30_000 }, async () => {
    const user = userEvent.setup()
    const monitor = row({
      id: 'i-mon',
      assetId: 'a-mon',
      assetCode: 'DEMO-MON-01',
      assetName: 'Monitor theo dõi 01 (giả lập)',
      typeName: 'Monitor',
      departmentName: null,
      departmentId: null,
      kind: 'Calibration',
      intervalMonths: 6,
      dueDate: day(20),
      daysLeft: 20,
      state: 'DueSoon',
      lastPerformedOn: null,
      lastResult: null,
      lastCertificateNumber: null,
    })
    const { calls } = mockApi({
      ...baseRoutes(itSession()),
      ...equipmentRoutes,
      'GET /api/v1/equipment/inspections': listOf([row(), monitor]),
      'GET /api/v1/equipment/inspections/summary': summary(),
      'GET /api/v1/equipment/assets': page([
        item(),
        item({ id: 'a-mth', code: 'DEMO-MTH-01', name: 'Máy thở 01 (giả lập)', group: 'Medical', typeName: 'Máy thở' }),
      ]),
      'POST /api/v1/equipment/inspections': { created: 2 },
    })
    renderApp('/thiet-bi/kiem-dinh')

    expect(await screen.findByRole('heading', { name: 'Kiểm định, bảo hiểm' })).toBeInTheDocument()
    const tile = (label: string) => screen.getByRole('group', { name: label })
    await waitFor(() => expect(within(tile('Quá hạn')).getByText('1')).toBeInTheDocument())
    expect(within(tile('Không đạt')).getByText('1')).toBeInTheDocument()
    expect(within(tile('Sắp đến hạn')).getByText('Trong 30 ngày tới')).toBeInTheDocument()

    const xrayRow = (await screen.findByRole('link', { name: 'DEMO-XQ-01' })).closest('tr') as HTMLElement
    expect(within(xrayRow).getByText('Quá hạn')).toBeInTheDocument()
    expect(within(xrayRow).getByText('quá hạn 3 ngày')).toBeInTheDocument()
    expect(within(xrayRow).getByText('Số GCN-01/2025')).toBeInTheDocument()
    expect(within(xrayRow).getByText('12 tháng (1 năm)')).toBeInTheDocument()
    const monitorRow = screen.getByRole('link', { name: 'DEMO-MON-01' }).closest('tr') as HTMLElement
    expect(within(monitorRow).getByText('Kho thiết bị')).toBeInTheDocument()
    expect(within(monitorRow).getByText('còn 20 ngày')).toBeInTheDocument()
    expect(within(monitorRow).getByText('Chưa ghi')).toBeInTheDocument()
    expect(lastCall(calls, 'GET', '/api/v1/equipment/inspections')?.search).toContain('view=Attention')

    // Lọc: đang theo dõi, nhóm y tế, loại hiệu chuẩn.
    await user.click(within(document.querySelector('.ant-segmented') as HTMLElement).getByText('Đang theo dõi'))
    await waitFor(() => expect(lastCall(calls, 'GET', '/api/v1/equipment/inspections')?.search).toContain('view=Active'))
    await choose(user, document.body, 'Nhóm thiết bị', 'Y tế')
    await waitFor(() => expect(lastCall(calls, 'GET', '/api/v1/equipment/inspections')?.search).toContain('group=Medical'))
    expect(lastCall(calls, 'GET', '/api/v1/equipment/inspections/summary')?.search).toBe('?group=Medical')
    await choose(user, document.body, 'Loại lịch', 'Hiệu chuẩn')
    await waitFor(() => expect(lastCall(calls, 'GET', '/api/v1/equipment/inspections')?.search).toContain('kind=Calibration'))

    // Thêm lịch cho hai thiết bị cùng loại, chu kỳ, hạn.
    await user.click(screen.getByRole('button', { name: /Thêm lịch$/ }))
    const dialog = await dialogTitled('Thêm lịch kiểm định, bảo hiểm')
    await user.click(within(dialog).getByLabelText('Thiết bị'))
    await user.click(await screen.findByTitle('DEMO-PC-02 · Máy tính điều dưỡng (giả lập) (Khoa Nội tổng hợp)'))
    await user.click(await screen.findByTitle('DEMO-MTH-01 · Máy thở 01 (giả lập) (Khoa Nội tổng hợp)'))
    await user.click(within(dialog).getByText('Kiểm xạ'))
    const interval = within(dialog).getByLabelText('Chu kỳ (tháng)')
    await user.clear(interval)
    await user.type(interval, '24')
    await user.type(within(dialog).getByLabelText('Hạn kiểm định tiếp theo'), `${show(45)}{Enter}`)
    await user.click(within(dialog).getByRole('button', { name: 'Thêm lịch' }))
    await waitFor(() =>
      expect(lastCall(calls, 'POST', '/api/v1/equipment/inspections')?.body).toEqual({
        assetIds: ['a-1', 'a-mth'],
        kind: 'RadiationSafety',
        intervalMonths: 24,
        dueDate: day(45),
        note: null,
      }),
    )
    expect(await screen.findByText('Đã thêm 2 lịch kiểm xạ.')).toBeInTheDocument()
  })

  it('kỹ thuật viên ghi kết quả từ danh sách: đạt gợi ý hiệu lực theo chu kỳ; không đạt mặc định chuyển Hỏng', { timeout: 30_000 }, async () => {
    const user = userEvent.setup()
    const { calls } = mockApi({
      ...baseRoutes(technicianSession()),
      ...equipmentRoutes,
      'GET /api/v1/equipment/inspections': listOf([row()]),
      'GET /api/v1/equipment/inspections/summary': summary(),
      'POST /api/v1/equipment/inspections/i-xq/results': (call: ApiCall) => ({ assetId: 'a-xq', schedules: [], records: [], canManage: false, canRecord: true, warnDays: 30, echo: call.body }),
    })
    renderApp('/thiet-bi/kiem-dinh')

    // Kỹ thuật viên không thêm, không sửa lịch.
    await screen.findByRole('link', { name: 'DEMO-XQ-01' })
    expect(screen.queryByRole('button', { name: /Thêm lịch$/ })).not.toBeInTheDocument()
    expect(screen.queryByRole('button', { name: 'Sửa lịch DEMO-XQ-01' })).not.toBeInTheDocument()

    await user.click(screen.getByRole('button', { name: 'Ghi kết quả DEMO-XQ-01' }))
    let dialog = await dialogTitled('Ghi kết quả kiểm định')
    expect(within(dialog).getByText('DEMO-XQ-01 · Máy X-quang phòng khám (giả lập)')).toBeInTheDocument()
    // Hiệu lực gợi ý: hôm nay cộng chu kỳ 12 tháng.
    expect(within(dialog).getByDisplayValue(dayjs().add(12, 'month').format('DD/MM/YYYY'))).toBeInTheDocument()
    await user.type(within(dialog).getByLabelText('Đơn vị thực hiện'), 'Trung tâm kiểm định (giả lập)')
    await user.type(within(dialog).getByLabelText('Số giấy chứng nhận / tem'), 'GCN-02/2026')
    await user.click(within(dialog).getByRole('button', { name: 'Ghi kết quả' }))
    await waitFor(() =>
      expect(lastCall(calls, 'POST', '/api/v1/equipment/inspections/i-xq/results')?.body).toEqual({
        performedOn: day(0),
        result: 'Pass',
        validUntil: dayjs().add(12, 'month').format('YYYY-MM-DD'),
        organization: 'Trung tâm kiểm định (giả lập)',
        certificateNumber: 'GCN-02/2026',
        note: null,
        markBroken: false,
      }),
    )

    await user.click(screen.getByRole('button', { name: 'Ghi kết quả DEMO-XQ-01' }))
    dialog = await dialogTitled('Ghi kết quả kiểm định')
    await user.click(within(dialog).getByText('Không đạt'))
    expect(within(dialog).queryByLabelText('Hiệu lực đến')).not.toBeInTheDocument()
    expect(within(dialog).getByRole('checkbox', { name: /Chuyển thiết bị sang Hỏng/ })).toBeChecked()
    await user.type(within(dialog).getByLabelText('Đơn vị thực hiện'), 'Trung tâm kiểm định (giả lập)')
    await user.type(within(dialog).getByLabelText('Ghi chú'), 'Liều chiếu vượt ngưỡng')
    await user.click(within(dialog).getByRole('button', { name: 'Ghi kết quả' }))
    await waitFor(() =>
      expect(lastCall(calls, 'POST', '/api/v1/equipment/inspections/i-xq/results')?.body).toMatchObject({
        result: 'Fail',
        validUntil: null,
        note: 'Liều chiếu vượt ngưỡng',
        markBroken: true,
      }),
    )
  })

  it('bảo hiểm xe (quyết định 77): thêm lịch bảo hiểm bắt buộc, chữ theo bảo hiểm; ghi gia hạn không có Đạt/Không đạt, hiệu lực nối tiếp hạn cũ', { timeout: 30_000 }, async () => {
    const user = userEvent.setup()
    const car = row({
      id: 'i-oto',
      assetId: 'a-oto',
      assetCode: 'DEMO-OTO-01',
      assetName: 'Xe ô tô 7 chỗ (giả lập)',
      typeName: 'Xe ô tô',
      group: 'Facility',
      departmentId: null,
      departmentName: null,
      assetStatus: 'InStock',
      kind: 'CompulsoryInsurance',
      intervalMonths: 12,
      dueDate: day(14),
      daysLeft: 14,
      state: 'DueSoon',
      lastPerformedOn: day(-351),
      lastResult: 'Pass',
      lastCertificateNumber: 'BH-01/2025',
    })
    const { calls } = mockApi({
      ...baseRoutes(itSession()),
      ...equipmentRoutes,
      'GET /api/v1/equipment/inspections': listOf([car]),
      'GET /api/v1/equipment/inspections/summary': summary({ overdue: 0, failed: 0, dueSoon: 1, active: 1 }),
      'GET /api/v1/equipment/assets': page([item({ id: 'a-oto', code: 'DEMO-OTO-01', name: 'Xe ô tô 7 chỗ (giả lập)', group: 'Facility', typeName: 'Xe ô tô' })]),
      'POST /api/v1/equipment/inspections': { created: 1 },
      'POST /api/v1/equipment/inspections/i-oto/results': { assetId: 'a-oto', schedules: [], records: [], canManage: true, canRecord: true, warnDays: 30 },
    })
    renderApp('/thiet-bi/kiem-dinh')

    // Dòng bảo hiểm: loại Bảo hiểm bắt buộc, lần gần nhất không có nhãn Đạt, nút Ghi gia hạn.
    const carRow = (await screen.findByRole('link', { name: 'DEMO-OTO-01' })).closest('tr') as HTMLElement
    expect(within(carRow).getByText('Bảo hiểm bắt buộc')).toBeInTheDocument()
    expect(within(carRow).getByText('Số BH-01/2025')).toBeInTheDocument()
    expect(within(carRow).queryByText('Đạt')).not.toBeInTheDocument()
    expect(within(carRow).queryByRole('button', { name: 'Ghi kết quả DEMO-OTO-01' })).not.toBeInTheDocument()

    // Thêm lịch: chọn Bảo hiểm bắt buộc thì nhãn đổi theo bảo hiểm.
    await user.click(screen.getByRole('button', { name: /Thêm lịch$/ }))
    let dialog = await dialogTitled('Thêm lịch kiểm định, bảo hiểm')
    expect(within(dialog).getByLabelText('Hạn kiểm định tiếp theo')).toBeInTheDocument()
    await user.click(within(dialog).getByText('Bảo hiểm bắt buộc'))
    expect(within(dialog).getByText(/trách nhiệm dân sự của chủ xe máy, xe ô tô/)).toBeInTheDocument()
    expect(within(dialog).getByLabelText('Thời hạn bảo hiểm (tháng)')).toBeInTheDocument()
    await user.click(within(dialog).getByLabelText('Thiết bị'))
    await user.click(await screen.findByTitle('DEMO-OTO-01 · Xe ô tô 7 chỗ (giả lập) (Khoa Nội tổng hợp)'))
    await user.type(within(dialog).getByLabelText('Ngày hết hạn bảo hiểm'), `${show(14)}{Enter}`)
    await user.click(within(dialog).getByRole('button', { name: 'Thêm lịch' }))
    await waitFor(() =>
      expect(lastCall(calls, 'POST', '/api/v1/equipment/inspections')?.body).toEqual({
        assetIds: ['a-oto'],
        kind: 'CompulsoryInsurance',
        intervalMonths: 12,
        dueDate: day(14),
        note: null,
      }),
    )
    expect(await screen.findByText('Đã thêm 1 lịch bảo hiểm bắt buộc.')).toBeInTheDocument()

    // Ghi gia hạn: không có Kết quả; mua sớm thì hiệu lực gợi ý nối tiếp hạn cũ (hạn cũ cộng 12 tháng).
    await user.click(within(carRow).getByRole('button', { name: 'Ghi gia hạn DEMO-OTO-01' }))
    dialog = await dialogTitled('Ghi gia hạn bảo hiểm bắt buộc')
    expect(within(dialog).queryByText('Không đạt')).not.toBeInTheDocument()
    expect(within(dialog).queryByRole('checkbox', { name: /Chuyển thiết bị sang Hỏng/ })).not.toBeInTheDocument()
    expect(within(dialog).getByLabelText('Ngày cấp giấy chứng nhận')).toBeInTheDocument()
    expect(within(dialog).getByDisplayValue(dayjs().add(14, 'day').add(12, 'month').format('DD/MM/YYYY'))).toBeInTheDocument()
    await user.type(within(dialog).getByLabelText('Công ty bảo hiểm'), 'Công ty bảo hiểm (giả lập)')
    await user.type(within(dialog).getByLabelText('Số giấy chứng nhận bảo hiểm'), 'BH-02/2026')
    await user.click(within(dialog).getByRole('button', { name: 'Ghi gia hạn' }))
    await waitFor(() =>
      expect(lastCall(calls, 'POST', '/api/v1/equipment/inspections/i-oto/results')?.body).toEqual({
        performedOn: day(0),
        result: 'Pass',
        validUntil: dayjs().add(14, 'day').add(12, 'month').format('YYYY-MM-DD'),
        organization: 'Công ty bảo hiểm (giả lập)',
        certificateNumber: 'BH-02/2026',
        note: null,
        markBroken: false,
      }),
    )
    expect(await screen.findByText('Đã ghi gia hạn bảo hiểm.')).toBeInTheDocument()
  })

  it('khoa xem lịch của khoa, không có nút thao tác; danh sách trống có lời nhắn', { timeout: 30_000 }, async () => {
    mockApi({
      ...baseRoutes(nurseSession()),
      ...equipmentRoutes,
      'GET /api/v1/equipment/inspections': listOf([]),
    })
    renderApp('/thiet-bi/kiem-dinh')
    expect(await screen.findByText('Không có lịch nào quá hạn, không đạt hay sắp đến hạn.')).toBeInTheDocument()
    expect(screen.queryByRole('button', { name: /Thêm lịch$/ })).not.toBeInTheDocument()
    expect(screen.queryByLabelText('Khoa')).not.toBeInTheDocument()
  })

  it('hồ sơ thiết bị: lịch, các lần đã ghi; thêm lịch cho thiết bị này; sửa (tạm ngưng); xóa chỉ khi chưa có kết quả', { timeout: 30_000 }, async () => {
    const user = userEvent.setup()
    const inspections: AssetInspections = {
      assetId: 'a-1',
      canManage: true,
      canRecord: true,
      warnDays: 30,
      schedules: [
        {
          id: 's-kd',
          kind: 'Verification',
          intervalMonths: 12,
          dueDate: day(15),
          daysLeft: 15,
          state: 'DueSoon',
          isActive: true,
          note: null,
          lastPerformedOn: day(-350),
          lastResult: 'Pass',
          lastCertificateNumber: 'GCN-9',
          hasRecords: true,
        },
        {
          id: 's-hc',
          kind: 'Calibration',
          intervalMonths: 6,
          dueDate: day(100),
          daysLeft: 100,
          state: 'Valid',
          isActive: true,
          note: null,
          lastPerformedOn: null,
          lastResult: null,
          lastCertificateNumber: null,
          hasRecords: false,
        },
      ],
      records: [
        {
          id: 'r-1',
          scheduleId: 's-kd',
          kind: 'Verification',
          performedOn: day(-350),
          result: 'Pass',
          validUntil: day(15),
          organization: 'Trung tâm kiểm định (giả lập)',
          certificateNumber: 'GCN-9',
          note: null,
          recordedByName: 'Phòng VT-TBYT Demo',
          recordedAtUtc: '2026-01-01T02:00:00Z',
        },
      ],
    }
    const { calls } = mockApi({
      ...baseRoutes(itSession()),
      ...equipmentRoutes,
      'GET /api/v1/equipment/assets/a-1': detail(),
      'GET /api/v1/equipment/assets/a-1/inspections': inspections,
      'POST /api/v1/equipment/inspections': { created: 1 },
      'PUT /api/v1/equipment/inspections/s-kd': inspections,
      'DELETE /api/v1/equipment/inspections/s-hc': inspections,
    })
    renderApp('/thiet-bi/tai-san/a-1')

    // Menu bên trái cũng có chữ "Kiểm định, bảo hiểm": chờ thẻ trên hồ sơ hiện rồi lấy đúng thẻ đó.
    const card = await waitFor(() => {
      const found = screen.getAllByText('Kiểm định, bảo hiểm').map((el) => el.closest('.ant-card')).find((el) => el !== null)
      if (!found) throw new Error('Chưa có thẻ Kiểm định, bảo hiểm trên hồ sơ.')
      return found as HTMLElement
    })
    expect(await within(card).findByText('còn 15 ngày')).toBeInTheDocument()
    expect(within(card).getByText('Sắp đến hạn')).toBeInTheDocument()
    expect(within(card).getByText('Các lần đã ghi')).toBeInTheDocument()
    expect(within(card).getByText('Trung tâm kiểm định (giả lập)')).toBeInTheDocument()

    await user.click(within(card).getByRole('button', { name: /Thêm lịch/ }))
    let dialog = await dialogTitled('Thêm lịch kiểm định, bảo hiểm')
    expect(within(dialog).getByText('DEMO-PC-02 · Máy tính điều dưỡng (giả lập)')).toBeInTheDocument()
    expect(within(dialog).queryByLabelText('Thiết bị')).not.toBeInTheDocument()
    await user.type(within(dialog).getByLabelText('Hạn kiểm định tiếp theo'), `${show(60)}{Enter}`)
    await user.click(within(dialog).getByRole('button', { name: 'Thêm lịch' }))
    await waitFor(() => expect(lastCall(calls, 'POST', '/api/v1/equipment/inspections')?.body).toMatchObject({ assetIds: ['a-1'], kind: 'Verification', intervalMonths: 12, dueDate: day(60) }))

    // Lịch đã có kết quả: không có nút xóa; tạm ngưng theo dõi.
    await user.click(within(card).getByRole('button', { name: 'Sửa lịch kiểm định' }))
    dialog = await dialogTitled('Sửa lịch kiểm định')
    expect(within(dialog).queryByRole('button', { name: /Xóa lịch/ })).not.toBeInTheDocument()
    await user.click(within(dialog).getByRole('switch'))
    await user.click(within(dialog).getByRole('button', { name: 'Lưu' }))
    await waitFor(() => expect(lastCall(calls, 'PUT', '/api/v1/equipment/inspections/s-kd')?.body).toEqual({ intervalMonths: 12, dueDate: day(15), isActive: false, note: null }))

    // Lịch chưa có kết quả: xóa được (lập nhầm).
    await user.click(within(card).getByRole('button', { name: 'Sửa lịch hiệu chuẩn' }))
    dialog = await dialogTitled('Sửa lịch hiệu chuẩn')
    await user.click(within(dialog).getByRole('button', { name: /Xóa lịch/ }))
    const confirm = (await screen.findByText('Xóa lịch lập nhầm?')).closest('.ant-popover') as HTMLElement
    await user.click(within(confirm).getByRole('button', { name: 'Xóa' }))
    await waitFor(() => expect(lastCall(calls, 'DELETE', '/api/v1/equipment/inspections/s-hc')).toBeDefined())
  })

  it('trang Tổng quan nhắc kiểm định, bảo hiểm khi có lịch cần xử lý; không có thì không hiện', { timeout: 30_000 }, async () => {
    mockApi({
      ...baseRoutes(technicianSession()),
      ...equipmentRoutes,
      'GET /api/v1/equipment/inspections/summary': summary({ overdue: 2, failed: 0, dueSoon: 3 }),
    })
    const { unmount } = renderApp('/')
    expect(await screen.findByText('Kiểm định, bảo hiểm thiết bị: 2 quá hạn, 3 sắp đến hạn (trong 30 ngày tới).')).toBeInTheDocument()
    expect(screen.getByRole('link', { name: 'Xem danh sách' })).toHaveAttribute('href', '/thiet-bi/kiem-dinh')
    unmount()
    vi.restoreAllMocks()

    mockApi({ ...baseRoutes(technicianSession()), ...equipmentRoutes })
    renderApp('/')
    expect(await screen.findByRole('heading', { name: 'Tổng quan' })).toBeInTheDocument()
    expect(screen.queryByText(/Kiểm định, bảo hiểm thiết bị/)).not.toBeInTheDocument()
  })
})
