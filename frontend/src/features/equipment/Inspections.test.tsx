import { screen, waitFor, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import dayjs from 'dayjs'
import { afterEach, describe, expect, it, vi } from 'vitest'
import type { AssetInspections, InspectionListItem, InspectionSummary, MissingInspectionItem } from '../../api/equipmentInspections'
import { choose, detail, dialogTitled, equipmentRoutes, itSession, lastCall, nurseSession, technicianSession } from '../../test/equipmentFixtures'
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
  due: 1,
  dueSoon: 2,
  failed: 1,
  missing: 3,
  active: 9,
  warnDays: 30,
  dueDays: 7,
  ...overrides,
})

/** Một lịch còn thiếu (quyết định 82): thiết bị thuộc loại cần lịch mà chưa lập. */
const missingItem = (overrides: Partial<MissingInspectionItem> = {}): MissingInspectionItem => ({
  assetId: 'a-xq2',
  assetCode: 'DEMO-XQ-02',
  assetName: 'Máy X-quang di động (giả lập)',
  typeName: 'Máy X-quang',
  group: 'Medical',
  departmentId: 'd-cdha',
  departmentName: 'Khoa Chẩn đoán hình ảnh',
  assetStatus: 'InUse',
  kind: 'RadiationSafety',
  ...overrides,
})

const carmItem = missingItem({
  assetId: 'a-xq3',
  assetCode: 'DEMO-XQ-03',
  assetName: 'Máy X-quang C-arm (giả lập)',
  departmentId: null,
  departmentName: null,
  assetStatus: 'InStock',
})

const listOf = <T,>(items: T[]) => ({ items, page: 1, pageSize: 20, totalCount: items.length, totalPages: 1 })

describe('Kiểm định, bảo hiểm (quyết định 74, 77, 82)', () => {
  afterEach(() => {
    vi.restoreAllMocks()
  })

  it('phòng quản lý xem số liệu nhắc ba mức, danh sách cần xử lý, lọc; thêm lịch: chọn loại rồi chọn thiết bị cần mà chưa có lịch', { timeout: 30_000 }, async () => {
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
    const dueRow = row({
      id: 'i-xq5',
      assetId: 'a-xq5',
      assetCode: 'DEMO-XQ-05',
      assetName: 'Máy X-quang răng (giả lập)',
      kind: 'RadiationSafety',
      dueDate: day(3),
      daysLeft: 3,
      state: 'Due',
    })
    const { calls } = mockApi({
      ...baseRoutes(itSession()),
      ...equipmentRoutes,
      'GET /api/v1/equipment/inspections': listOf([row(), dueRow, monitor]),
      'GET /api/v1/equipment/inspections/summary': summary(),
      // Ô chọn thiết bị chỉ có thiết bị thuộc loại cần lịch đang chọn mà chưa có lịch đó.
      'GET /api/v1/equipment/inspections/missing': (call: ApiCall) =>
        listOf(
          call.search.includes('kind=RadiationSafety')
            ? [missingItem(), carmItem]
            : [
                missingItem({
                  assetId: 'a-mth',
                  assetCode: 'DEMO-MTH-01',
                  assetName: 'Máy thở 01 (giả lập)',
                  typeName: 'Máy thở',
                  departmentId: 'd-noi',
                  departmentName: 'Khoa Nội tổng hợp',
                  kind: 'Verification',
                }),
              ],
        ),
      'POST /api/v1/equipment/inspections': { created: 2 },
    })
    renderApp('/thiet-bi/kiem-dinh')

    expect(await screen.findByRole('heading', { name: 'Kiểm định, bảo hiểm' })).toBeInTheDocument()
    const tile = (label: string) => screen.getByRole('group', { name: label })
    // Quyết định 82: ba mức nhắc theo hạn (hết hạn, đến hạn, gần hạn), không đạt, lịch chưa lập.
    await waitFor(() => expect(within(tile('Hết hạn')).getByText('1')).toBeInTheDocument())
    expect(within(tile('Đến hạn')).getByText('Trong 7 ngày tới')).toBeInTheDocument()
    expect(within(tile('Gần hạn')).getByText('Trong 30 ngày tới')).toBeInTheDocument()
    expect(within(tile('Không đạt')).getByText('1')).toBeInTheDocument()
    expect(within(tile('Chưa lập lịch')).getByText('3')).toBeInTheDocument()

    const xrayRow = (await screen.findByRole('link', { name: 'DEMO-XQ-01' })).closest('tr') as HTMLElement
    expect(within(xrayRow).getByText('Hết hạn')).toBeInTheDocument()
    expect(within(xrayRow).getByText('quá hạn 3 ngày')).toBeInTheDocument()
    expect(within(xrayRow).getByText('Số GCN-01/2025')).toBeInTheDocument()
    expect(within(xrayRow).getByText('12 tháng (1 năm)')).toBeInTheDocument()
    const dueXrayRow = screen.getByRole('link', { name: 'DEMO-XQ-05' }).closest('tr') as HTMLElement
    expect(within(dueXrayRow).getByText('Đến hạn')).toBeInTheDocument()
    expect(within(dueXrayRow).getByText('còn 3 ngày')).toBeInTheDocument()
    const monitorRow = screen.getByRole('link', { name: 'DEMO-MON-01' }).closest('tr') as HTMLElement
    expect(within(monitorRow).getByText('Kho thiết bị')).toBeInTheDocument()
    expect(within(monitorRow).getByText('còn 20 ngày')).toBeInTheDocument()
    expect(within(monitorRow).getByText('Chưa ghi')).toBeInTheDocument()
    expect(within(monitorRow).getByText('Gần hạn')).toBeInTheDocument()
    expect(lastCall(calls, 'GET', '/api/v1/equipment/inspections')?.search).toContain('view=Attention')

    // Lọc: đang theo dõi, nhóm y tế, loại hiệu chuẩn.
    await user.click(within(document.querySelector('.ant-segmented') as HTMLElement).getByText('Đang theo dõi'))
    await waitFor(() => expect(lastCall(calls, 'GET', '/api/v1/equipment/inspections')?.search).toContain('view=Active'))
    await choose(user, document.body, 'Nhóm thiết bị', 'Y tế')
    await waitFor(() => expect(lastCall(calls, 'GET', '/api/v1/equipment/inspections')?.search).toContain('group=Medical'))
    expect(lastCall(calls, 'GET', '/api/v1/equipment/inspections/summary')?.search).toBe('?group=Medical')
    await choose(user, document.body, 'Loại lịch', 'Hiệu chuẩn')
    await waitFor(() => expect(lastCall(calls, 'GET', '/api/v1/equipment/inspections')?.search).toContain('kind=Calibration'))

    // Thêm lịch: mặc định Kiểm định, ô thiết bị lấy danh sách thiết bị cần kiểm định mà chưa có lịch.
    await user.click(screen.getByRole('button', { name: /Thêm lịch$/ }))
    const dialog = await dialogTitled('Thêm lịch kiểm định, bảo hiểm')
    expect(within(dialog).getByText(/Chỉ có thiết bị thuộc loại đã ghi cần kiểm định/)).toBeInTheDocument()
    await user.click(within(dialog).getByLabelText('Thiết bị'))
    await user.click(await screen.findByTitle('DEMO-MTH-01 · Máy thở 01 (giả lập) (Khoa Nội tổng hợp)'))
    expect(lastCall(calls, 'GET', '/api/v1/equipment/inspections/missing')?.search).toContain('kind=Verification')
    expect(within(dialog).getByTitle('DEMO-MTH-01 · Máy thở 01 (giả lập) (Khoa Nội tổng hợp)')).toBeInTheDocument()

    // Đổi sang kiểm xạ: bỏ thiết bị đã chọn; chọn hai máy X-quang cần kiểm xạ cùng chu kỳ, hạn.
    await user.click(within(dialog).getByText('Kiểm xạ'))
    await waitFor(() => expect(within(dialog).queryByTitle('DEMO-MTH-01 · Máy thở 01 (giả lập) (Khoa Nội tổng hợp)')).not.toBeInTheDocument())
    await waitFor(() => expect(lastCall(calls, 'GET', '/api/v1/equipment/inspections/missing')?.search).toContain('kind=RadiationSafety'))
    await user.click(within(dialog).getByLabelText('Thiết bị'))
    await user.click(await screen.findByTitle('DEMO-XQ-02 · Máy X-quang di động (giả lập) (Khoa Chẩn đoán hình ảnh)'))
    await user.click(await screen.findByTitle('DEMO-XQ-03 · Máy X-quang C-arm (giả lập) (Kho thiết bị)'))
    const interval = within(dialog).getByLabelText('Chu kỳ (tháng)')
    await user.clear(interval)
    await user.type(interval, '24')
    await user.type(within(dialog).getByLabelText('Hạn kiểm định tiếp theo'), `${show(45)}{Enter}`)
    await user.click(within(dialog).getByRole('button', { name: 'Thêm lịch' }))
    await waitFor(() =>
      expect(lastCall(calls, 'POST', '/api/v1/equipment/inspections')?.body).toEqual({
        assetIds: ['a-xq2', 'a-xq3'],
        kind: 'RadiationSafety',
        intervalMonths: 24,
        dueDate: day(45),
        note: null,
      }),
    )
    expect(await screen.findByText('Đã thêm 2 lịch kiểm xạ.')).toBeInTheDocument()
  })

  it('mục Chưa lập lịch (quyết định 82): thiết bị thuộc loại cần mà chưa có lịch, lọc; lập lịch ngay từ dòng', { timeout: 30_000 }, async () => {
    const user = userEvent.setup()
    const { calls } = mockApi({
      ...baseRoutes(itSession()),
      ...equipmentRoutes,
      'GET /api/v1/equipment/inspections': listOf([row()]),
      'GET /api/v1/equipment/inspections/summary': summary(),
      'GET /api/v1/equipment/inspections/missing': listOf([missingItem(), missingItem({ ...carmItem, kind: 'Verification' })]),
      'POST /api/v1/equipment/inspections': { created: 1 },
    })
    renderApp('/thiet-bi/kiem-dinh?xem=Missing')

    const mobile = (await screen.findByRole('link', { name: 'DEMO-XQ-02' })).closest('tr') as HTMLElement
    expect(within(mobile).getByText('Kiểm xạ')).toBeInTheDocument()
    expect(within(mobile).getByText('Khoa Chẩn đoán hình ảnh')).toBeInTheDocument()
    const carm = screen.getByRole('link', { name: 'DEMO-XQ-03' }).closest('tr') as HTMLElement
    expect(within(carm).getByText('Kho thiết bị')).toBeInTheDocument()
    expect(within(carm).getByText('Kiểm định')).toBeInTheDocument()
    expect(screen.getByText('2 lịch chưa lập')).toBeInTheDocument()
    // Đang xem mục Chưa lập lịch thì không tải danh sách lịch.
    expect(calls.some((c) => c.method === 'GET' && c.path === '/api/v1/equipment/inspections')).toBe(false)

    await choose(user, document.body, 'Loại lịch', 'Kiểm xạ')
    await waitFor(() => expect(lastCall(calls, 'GET', '/api/v1/equipment/inspections/missing')?.search).toContain('kind=RadiationSafety'))

    // Lập lịch từ dòng: thiết bị và loại lịch có sẵn, chỉ nhập hạn.
    await user.click(within(mobile).getByRole('button', { name: 'Lập lịch kiểm xạ DEMO-XQ-02' }))
    const dialog = await dialogTitled('Thêm lịch kiểm định, bảo hiểm')
    expect(within(dialog).getByText('DEMO-XQ-02 · Máy X-quang di động (giả lập)')).toBeInTheDocument()
    expect(within(dialog).queryByLabelText('Thiết bị')).not.toBeInTheDocument()
    expect(within(dialog).getByRole('radio', { name: 'Kiểm xạ' })).toBeChecked()
    expect(within(dialog).queryByRole('radio', { name: 'Kiểm định' })).not.toBeInTheDocument()
    await user.type(within(dialog).getByLabelText('Hạn kiểm định tiếp theo'), `${show(30)}{Enter}`)
    await user.click(within(dialog).getByRole('button', { name: 'Thêm lịch' }))
    await waitFor(() =>
      expect(lastCall(calls, 'POST', '/api/v1/equipment/inspections')?.body).toEqual({
        assetIds: ['a-xq2'],
        kind: 'RadiationSafety',
        intervalMonths: 12,
        dueDate: day(30),
        note: null,
      }),
    )
    expect(await screen.findByText('Đã thêm 1 lịch kiểm xạ.')).toBeInTheDocument()
  })

  it('mục Chưa lập lịch trống: lời nhắn chỉ chỗ đánh dấu loại thiết bị; khoa không có nút lập lịch', { timeout: 30_000 }, async () => {
    mockApi({
      ...baseRoutes(nurseSession()),
      ...equipmentRoutes,
      'GET /api/v1/equipment/inspections/missing': listOf([]),
    })
    renderApp('/thiet-bi/kiem-dinh?xem=Missing')
    expect(await screen.findByText(/Thiết bị thuộc loại cần kiểm định, bảo hiểm đều đã có lịch/)).toBeInTheDocument()
    expect(screen.queryByRole('button', { name: /Lập lịch/ })).not.toBeInTheDocument()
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
      'GET /api/v1/equipment/inspections/summary': summary({ overdue: 0, due: 0, failed: 0, dueSoon: 1, missing: 0, active: 1 }),
      'GET /api/v1/equipment/inspections/missing': listOf([
        missingItem({
          assetId: 'a-oto',
          assetCode: 'DEMO-OTO-01',
          assetName: 'Xe ô tô 7 chỗ (giả lập)',
          typeName: 'Xe ô tô',
          group: 'Facility',
          departmentId: null,
          departmentName: null,
          assetStatus: 'InStock',
          kind: 'CompulsoryInsurance',
        }),
      ]),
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
    await user.click(await screen.findByTitle('DEMO-OTO-01 · Xe ô tô 7 chỗ (giả lập) (Kho thiết bị)'))
    expect(lastCall(calls, 'GET', '/api/v1/equipment/inspections/missing')?.search).toContain('kind=CompulsoryInsurance')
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
    expect(await screen.findByText('Không có lịch nào hết hạn, đến hạn, gần hạn hay không đạt.')).toBeInTheDocument()
    expect(screen.queryByRole('button', { name: /Thêm lịch$/ })).not.toBeInTheDocument()
    expect(screen.queryByLabelText('Khoa')).not.toBeInTheDocument()
  })

  it('hồ sơ thiết bị: lịch, các lần đã ghi; lịch loại thiết bị cần mà chưa lập; thêm lịch còn thiếu; sửa (tạm ngưng); xóa chỉ khi chưa có kết quả', { timeout: 30_000 }, async () => {
    const user = userEvent.setup()
    const inspections: AssetInspections = {
      assetId: 'a-1',
      canManage: true,
      canRecord: true,
      warnDays: 30,
      dueDays: 7,
      requiredKinds: ['Verification', 'Calibration', 'RadiationSafety'],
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
    expect(within(card).getByText('Gần hạn')).toBeInTheDocument()
    expect(within(card).getByText('Các lần đã ghi')).toBeInTheDocument()
    expect(within(card).getByText('Trung tâm kiểm định (giả lập)')).toBeInTheDocument()
    // Quyết định 82: loại thiết bị cần ba lịch, còn thiếu kiểm xạ.
    expect(within(card).getByText('Loại thiết bị cần theo dõi: kiểm định, hiệu chuẩn, kiểm xạ.')).toBeInTheDocument()
    expect(within(card).getByText('Chưa lập lịch kiểm xạ.')).toBeInTheDocument()
    expect(within(card).getByText('Bấm Thêm lịch, nhập hạn theo giấy chứng nhận đang có.')).toBeInTheDocument()

    await user.click(within(card).getByRole('button', { name: /Thêm lịch/ }))
    let dialog = await dialogTitled('Thêm lịch kiểm định, bảo hiểm')
    expect(within(dialog).getByText('DEMO-PC-02 · Máy tính điều dưỡng (giả lập)')).toBeInTheDocument()
    expect(within(dialog).queryByLabelText('Thiết bị')).not.toBeInTheDocument()
    // Chỉ còn loại lịch chưa có: kiểm xạ.
    expect(within(dialog).getByRole('radio', { name: 'Kiểm xạ' })).toBeChecked()
    expect(within(dialog).getAllByRole('radio')).toHaveLength(1)
    await user.type(within(dialog).getByLabelText('Hạn kiểm định tiếp theo'), `${show(60)}{Enter}`)
    await user.click(within(dialog).getByRole('button', { name: 'Thêm lịch' }))
    await waitFor(() =>
      expect(lastCall(calls, 'POST', '/api/v1/equipment/inspections')?.body).toMatchObject({ assetIds: ['a-1'], kind: 'RadiationSafety', intervalMonths: 12, dueDate: day(60) }),
    )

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

  it('hồ sơ thiết bị: loại chưa ghi cần lịch nào thì có lời nhắc, không có nút Thêm lịch; kỹ thuật viên thấy lịch thiếu, không lập', { timeout: 30_000 }, async () => {
    const card = async () =>
      waitFor(() => {
        const found = screen.getAllByText('Kiểm định, bảo hiểm').map((el) => el.closest('.ant-card')).find((el) => el !== null)
        if (!found) throw new Error('Chưa có thẻ Kiểm định, bảo hiểm trên hồ sơ.')
        return found as HTMLElement
      })
    const empty: AssetInspections = { assetId: 'a-1', schedules: [], records: [], canManage: true, canRecord: true, warnDays: 30, dueDays: 7, requiredKinds: [] }
    mockApi({
      ...baseRoutes(itSession()),
      ...equipmentRoutes,
      'GET /api/v1/equipment/assets/a-1': detail(),
      'GET /api/v1/equipment/assets/a-1/inspections': empty,
    })
    const { unmount } = renderApp('/thiet-bi/tai-san/a-1')
    let found = await card()
    expect(await within(found).findByText(/Loại thiết bị này chưa ghi cần kiểm định, bảo hiểm/)).toBeInTheDocument()
    expect(within(found).queryByRole('button', { name: /Thêm lịch/ })).not.toBeInTheDocument()
    unmount()
    vi.restoreAllMocks()

    mockApi({
      ...baseRoutes(technicianSession()),
      ...equipmentRoutes,
      'GET /api/v1/equipment/assets/a-1': detail(),
      'GET /api/v1/equipment/assets/a-1/inspections': { ...empty, canManage: false, requiredKinds: ['Calibration'] },
    })
    let rendered = renderApp('/thiet-bi/tai-san/a-1')
    found = await card()
    expect(await within(found).findByText('Chưa lập lịch hiệu chuẩn.')).toBeInTheDocument()
    expect(within(found).getByText('Báo phòng quản lý thiết bị lập lịch.')).toBeInTheDocument()
    expect(within(found).queryByRole('button', { name: /Thêm lịch/ })).not.toBeInTheDocument()
    rendered.unmount()
    vi.restoreAllMocks()

    // Thiết bị đã thanh lý: không còn nhắc lập lịch.
    mockApi({
      ...baseRoutes(itSession()),
      ...equipmentRoutes,
      'GET /api/v1/equipment/assets/a-1': detail({ status: 'Disposed' }),
      'GET /api/v1/equipment/assets/a-1/inspections': { ...empty, canManage: false, canRecord: false, requiredKinds: ['Calibration'] },
    })
    rendered = renderApp('/thiet-bi/tai-san/a-1')
    found = await card()
    expect(await within(found).findByText('Loại thiết bị cần theo dõi: hiệu chuẩn.')).toBeInTheDocument()
    expect(within(found).queryByText('Chưa lập lịch hiệu chuẩn.')).not.toBeInTheDocument()
    rendered.unmount()
  })

  it('trang Tổng quan nhắc kiểm định, bảo hiểm theo ba mức; phòng quản lý thấy thêm lịch chưa lập; không có gì thì không hiện', { timeout: 30_000 }, async () => {
    mockApi({
      ...baseRoutes(technicianSession()),
      ...equipmentRoutes,
      'GET /api/v1/equipment/inspections/summary': summary({ overdue: 2, due: 1, failed: 0, dueSoon: 3, missing: 4 }),
    })
    let rendered = renderApp('/')
    // Kỹ thuật viên không lập lịch: không nhắc lịch chưa lập.
    expect(await screen.findByText('Kiểm định, bảo hiểm thiết bị: 2 hết hạn, 1 đến hạn (trong 7 ngày tới), 3 gần hạn (trong 30 ngày tới).')).toBeInTheDocument()
    expect(screen.getByRole('link', { name: 'Xem danh sách' })).toHaveAttribute('href', '/thiet-bi/kiem-dinh')
    rendered.unmount()
    vi.restoreAllMocks()

    mockApi({
      ...baseRoutes(itSession()),
      ...equipmentRoutes,
      'GET /api/v1/equipment/inspections/summary': summary({ overdue: 0, due: 2, failed: 0, dueSoon: 0, missing: 4, dueDays: 0 }),
    })
    rendered = renderApp('/')
    expect(await screen.findByText('Kiểm định, bảo hiểm thiết bị: 2 đến hạn (hôm nay), 4 chưa lập lịch.')).toBeInTheDocument()
    rendered.unmount()
    vi.restoreAllMocks()

    // Chỉ còn lịch chưa lập: liên kết mở mục Chưa lập lịch.
    mockApi({
      ...baseRoutes(itSession()),
      ...equipmentRoutes,
      'GET /api/v1/equipment/inspections/summary': summary({ overdue: 0, due: 0, failed: 0, dueSoon: 0, missing: 4 }),
    })
    rendered = renderApp('/')
    expect(await screen.findByText('Kiểm định, bảo hiểm thiết bị: 4 chưa lập lịch.')).toBeInTheDocument()
    expect(screen.getByRole('link', { name: 'Xem danh sách' })).toHaveAttribute('href', '/thiet-bi/kiem-dinh?xem=Missing')
    rendered.unmount()
    vi.restoreAllMocks()

    mockApi({ ...baseRoutes(technicianSession()), ...equipmentRoutes })
    renderApp('/')
    expect(await screen.findByRole('heading', { name: 'Tổng quan' })).toBeInTheDocument()
    expect(screen.queryByText(/Kiểm định, bảo hiểm thiết bị/)).not.toBeInTheDocument()
  })
})
