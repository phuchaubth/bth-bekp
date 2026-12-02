import { screen, waitFor, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import dayjs from 'dayjs'
import { afterEach, describe, expect, it, vi } from 'vitest'
import { assetCodeFromScan, assetCodeUrl } from '../../api/equipment'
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
  settings,
  technicianSession,
  types,
} from '../../test/equipmentFixtures'
import { baseRoutes } from '../../test/fixtures'
import { mockApi, problem, type ApiCall } from '../../test/mockApi'
import { renderApp } from '../../test/renderApp'
import { previewAssetCode } from './equipmentAccess'

describe('Mã QR trên tem và mẫu mã tài sản', () => {
  it('đọc mã từ đường dẫn tem, tem ứng dụng cũ, mã gõ tay; nội dung khác thì không nhận', () => {
    expect(assetCodeUrl('BV/PC.001', 'https://pm.example')).toBe('https://pm.example/thiet-bi/ma?ma=BV%2FPC.001')
    expect(assetCodeFromScan(assetCodeUrl('BV/PC.001', 'https://pm.example'))).toBe('BV/PC.001')
    expect(assetCodeFromScan('https://pm.example/thiet-bi/ma?ma=pc-noi-2026-00001')).toBe('PC-NOI-2026-00001')
    expect(assetCodeFromScan('https://cu.example/qr/MIN-KKB-01')).toBe('MIN-KKB-01')
    expect(assetCodeFromScan(' demo-pc-02 ')).toBe('DEMO-PC-02')
    expect(assetCodeFromScan('https://pm.example/trang-khac')).toBeNull()
    expect(assetCodeFromScan('Nguyễn Văn A|01/01/1990')).toBeNull()
    expect(assetCodeFromScan('')).toBeNull()
  })

  it('xem trước mã tự sinh như máy chủ', () => {
    expect(previewAssetCode('{LOAI}-{KHOA}-{NAM}-{STT:5}', 'PC', 'NOI', 2026, 12)).toBe('PC-NOI-2026-00012')
    expect(previewAssetCode('TB{NAM2}-{STT:6}', 'PC', 'NOI', 2026, 1_234_567)).toBe('TB26-1234567')
  })
})

describe('Tài sản (CNTT và y tế)', () => {
  afterEach(() => {
    vi.restoreAllMocks()
  })

  it('khoa thấy thiết bị của khoa, không lập hồ sơ; máy quét 2D gõ đường dẫn tem thì mở thẳng hồ sơ', { timeout: 30_000 }, async () => {
    const user = userEvent.setup()
    const { calls } = mockApi({
      ...baseRoutes(nurseSession()),
      ...equipmentRoutes,
      'GET /api/v1/equipment/assets': page([item()]),
      'GET /api/v1/equipment/assets/lookup': detail({ canEdit: false, canEditConfiguration: false }),
      'GET /api/v1/equipment/assets/a-1': detail({ canEdit: false, canEditConfiguration: false }),
    })
    renderApp('/thiet-bi/tai-san')

    expect(await screen.findByRole('link', { name: 'DEMO-PC-02' })).toBeInTheDocument()
    expect(screen.getByText('NOI-DD-01 · 10.20.2.21')).toBeInTheDocument()
    expect(screen.getByText('Sắp hết bảo hành')).toBeInTheDocument()
    expect(screen.queryByRole('button', { name: /Lập hồ sơ/ })).not.toBeInTheDocument()
    expect(screen.queryByRole('button', { name: /In tem QR/ })).not.toBeInTheDocument()
    expect(screen.queryByRole('checkbox')).not.toBeInTheDocument()
    // Một khoa thì không có ô chọn khoa.
    expect(screen.queryByLabelText('Khoa')).not.toBeInTheDocument()

    await user.type(screen.getByLabelText('Tìm tài sản'), 'https://pm.example/thiet-bi/ma?ma=demo-pc-02{Enter}')
    expect(await screen.findByRole('heading', { name: 'DEMO-PC-02 · Máy tính điều dưỡng (giả lập)' })).toBeInTheDocument()
    expect(lastCall(calls, 'GET', '/api/v1/equipment/assets/lookup')?.search).toBe('?code=DEMO-PC-02')
    expect(screen.queryByRole('button', { name: /Sửa hồ sơ/ })).not.toBeInTheDocument()
    expect(screen.queryByRole('button', { name: /Cấu hình máy/ })).not.toBeInTheDocument()
  })

  it('Phòng CNTT lọc theo kho, chọn tài sản để in tem QR', { timeout: 30_000 }, async () => {
    const user = userEvent.setup()
    vi.spyOn(window, 'print').mockImplementation(() => undefined)
    const printer = item({ id: 'a-2', code: 'MIN-NOI-2026-00001', name: 'Máy in buồng 3 (giả lập)', typeName: 'Máy in', hostname: null })
    const { calls } = mockApi({
      ...baseRoutes(itSession()),
      ...equipmentRoutes,
      'GET /api/v1/equipment/assets': page([item(), printer]),
      'POST /api/v1/equipment/assets/labels': [
        { id: 'a-1', code: 'DEMO-PC-02', name: 'Máy tính điều dưỡng (giả lập)', typeName: 'Máy tính để bàn', departmentName: 'Khoa Nội tổng hợp', location: 'Phòng điều dưỡng' },
        { id: 'a-2', code: 'MIN-NOI-2026-00001', name: 'Máy in buồng 3 (giả lập)', typeName: 'Máy in', departmentName: null, location: null },
      ],
    })
    renderApp('/thiet-bi/tai-san')

    await screen.findByRole('link', { name: 'DEMO-PC-02' })
    expect(screen.getByRole('button', { name: /Lập hồ sơ/ })).toBeInTheDocument()
    expect(screen.getByRole('button', { name: /In tem QR/ })).toBeDisabled()

    // Lọc kho thiết bị: gửi warehouse=true, không gửi khoa.
    await choose(user, document.body, 'Khoa', 'Kho thiết bị')
    await waitFor(() => expect(lastCall(calls, 'GET', '/api/v1/equipment/assets')?.search).toContain('warehouse=true'))
    expect(lastCall(calls, 'GET', '/api/v1/equipment/assets')?.search).not.toContain('departmentId')

    const rowOf = (code: string) => screen.getByRole('link', { name: code }).closest('tr') as HTMLElement
    await user.click(within(rowOf('DEMO-PC-02')).getByRole('checkbox'))
    await user.click(within(rowOf('MIN-NOI-2026-00001')).getByRole('checkbox'))
    await user.click(screen.getByRole('button', { name: /In tem QR \(2\)/ }))

    expect(await screen.findAllByTestId('asset-label')).toHaveLength(2)
    expect(lastCall(calls, 'POST', '/api/v1/equipment/assets/labels')?.body).toEqual({ ids: ['a-1', 'a-2'] })
    expect(screen.getByText('Kho thiết bị')).toBeInTheDocument()
    expect(document.querySelectorAll('.asset-label svg')).toHaveLength(2)
    await user.click(screen.getByRole('button', { name: /In tem/ }))
    expect(window.print).toHaveBeenCalled()
  })

  it('lập hồ sơ: mã để trống để tự sinh, đang sử dụng thì phải chọn khoa, cấu hình máy gửi kèm', { timeout: 30_000 }, async () => {
    const user = userEvent.setup()
    const created = detail({ id: 'a-new', code: 'MIN-NOI-2026-00002', name: 'Máy in khoa (giả lập)', typeId: 't-min', typeName: 'Máy in' })
    const { calls } = mockApi({
      ...baseRoutes(itSession()),
      ...equipmentRoutes,
      'GET /api/v1/equipment/assets': page([]),
      'POST /api/v1/equipment/assets': created,
      'GET /api/v1/equipment/assets/a-new': created,
    })
    renderApp('/thiet-bi/tai-san')

    await user.click(await screen.findByRole('button', { name: /Lập hồ sơ/ }))
    const dialog = await dialogTitled('Lập hồ sơ tài sản')
    expect(within(dialog).getByText(/Để trống: tự sinh theo mẫu \{LOAI\}-\{KHOA\}-\{NAM\}-\{STT:5\}/)).toBeInTheDocument()
    await user.type(within(dialog).getByLabelText('Tên tài sản'), 'Máy in khoa (giả lập)')
    await user.click(within(dialog).getByLabelText('Loại thiết bị'))
    // Loại đã ngưng dùng không chọn được khi lập hồ sơ mới.
    expect(screen.queryByTitle('Máy fax (FAX)')).not.toBeInTheDocument()
    await user.click(await screen.findByTitle('Máy in (MIN)'))
    await user.click(within(dialog).getByRole('button', { name: 'Lưu' }))
    expect(await within(dialog).findByText('Thiết bị đang sử dụng: chọn khoa sử dụng.')).toBeInTheDocument()
    expect(lastCall(calls, 'POST', '/api/v1/equipment/assets')).toBeUndefined()

    await choose(user, dialog, 'Khoa sử dụng', 'Khoa Nội tổng hợp')
    await user.click(within(dialog).getByText('Cấu hình máy (không bắt buộc)'))
    await user.type(within(dialog).getByLabelText('Địa chỉ IP'), '10.20.2.60')
    await user.click(within(dialog).getByRole('button', { name: 'Lưu' }))

    await waitFor(() => expect(lastCall(calls, 'POST', '/api/v1/equipment/assets')).toBeDefined())
    expect(lastCall(calls, 'POST', '/api/v1/equipment/assets')?.body).toEqual({
      code: null,
      name: 'Máy in khoa (giả lập)',
      typeId: 't-min',
      manufacturer: null,
      model: null,
      serialNumber: null,
      departmentId: 'd-noi',
      location: null,
      assignedTo: null,
      status: 'InUse',
      purchaseDate: null,
      inServiceDate: null,
      cost: null,
      supplier: null,
      warrantyUntil: null,
      contractNumber: null,
      notes: null,
      configuration: {
        hostname: null,
        ipAddress: '10.20.2.60',
        macAddress: null,
        cpu: null,
        ram: null,
        storage: null,
        operatingSystem: null,
        license: null,
        software: null,
        detail: null,
      },
    })
    expect(await screen.findByRole('heading', { name: 'MIN-NOI-2026-00002 · Máy in khoa (giả lập)' })).toBeInTheDocument()
    expect(screen.getByText('Đã lập hồ sơ tài sản MIN-NOI-2026-00002.')).toBeInTheDocument()
  })

  it('kỹ thuật viên sửa cấu hình máy (không sửa hồ sơ); lỗi IP hiện đúng ô', { timeout: 30_000 }, async () => {
    const user = userEvent.setup()
    const technicianView = detail({ canEdit: false })
    const changed = detail({
      canEdit: false,
      configuration: { ...technicianView.configuration, ram: '32 GB' },
      events: [
        {
          id: 'e-2',
          kind: 'ConfigurationChanged',
          atUtc: '2026-12-01T03:00:00Z',
          description: 'Đổi cấu hình: RAM: 16 GB → 32 GB.',
          actorName: 'Kỹ thuật viên CNTT Demo',
          referenceId: null,
          referenceNumber: null,
        },
        ...technicianView.events,
      ],
    })
    let attempts = 0
    let current = technicianView
    const { calls } = mockApi({
      ...baseRoutes(technicianSession()),
      ...equipmentRoutes,
      'GET /api/v1/equipment/assets/a-1': () => current,
      'PUT /api/v1/equipment/assets/a-1/configuration': () => {
        if (++attempts === 1) {
          return problem(400, 'Dữ liệu không hợp lệ.', { errors: { ipAddress: ['Địa chỉ IP không đúng dạng (ví dụ 192.168.1.20).'] } })
        }
        current = changed
        return changed
      },
    })
    renderApp('/thiet-bi/tai-san/a-1')

    expect(await screen.findByText('Lập hồ sơ tài sản: Máy tính điều dưỡng (giả lập) (Máy tính để bàn), Khoa Nội tổng hợp, đang sử dụng.')).toBeInTheDocument()
    expect(screen.getByText('12.500.000 đ')).toBeInTheDocument()
    expect(screen.getByText('2 / 5 năm')).toBeInTheDocument()
    expect(screen.queryByRole('button', { name: /Sửa hồ sơ/ })).not.toBeInTheDocument()
    expect(screen.queryByRole('button', { name: /In tem QR/ })).not.toBeInTheDocument()

    await user.click(screen.getByRole('button', { name: /Cấu hình máy/ }))
    const dialog = await dialogTitled('Cấu hình máy DEMO-PC-02')
    const ram = within(dialog).getByLabelText('RAM')
    await user.clear(ram)
    await user.type(ram, '32 GB')
    const ip = within(dialog).getByLabelText('Địa chỉ IP')
    await user.clear(ip)
    await user.type(ip, '10.20.2')
    await user.click(within(dialog).getByRole('button', { name: 'Lưu' }))
    expect(await within(dialog).findByText('Địa chỉ IP không đúng dạng (ví dụ 192.168.1.20).')).toBeInTheDocument()

    await user.type(ip, '.21')
    await user.click(within(dialog).getByRole('button', { name: 'Lưu' }))
    await waitFor(() => expect(attempts).toBe(2))
    expect(lastCall(calls, 'PUT', '/api/v1/equipment/assets/a-1/configuration')?.body).toEqual({
      hostname: 'NOI-DD-01',
      ipAddress: '10.20.2.21',
      macAddress: null,
      cpu: 'Core i5',
      ram: '32 GB',
      storage: null,
      operatingSystem: 'Windows 11 Pro',
      license: null,
      software: null,
      detail: null,
    })
    expect(await screen.findByText('Đổi cấu hình: RAM: 16 GB → 32 GB.')).toBeInTheDocument()
    expect(screen.getByText('32 GB')).toBeInTheDocument()
  })

  it('tra mã từ tem: không có thì báo không tìm thấy, khoa khác thì báo không thuộc khoa', { timeout: 30_000 }, async () => {
    mockApi({
      ...baseRoutes(nurseSession()),
      'GET /api/v1/equipment/assets/lookup': (call: ApiCall) =>
        call.search === '?code=KHONG-CO'
          ? problem(404, 'Không tìm thấy tài sản.')
          : problem(403, 'Thiết bị không thuộc khoa của bạn.', { code: 'equipment.other_department' }),
    })
    const missing = renderApp('/thiet-bi/ma?ma=khong-co')
    expect(await screen.findByText('Không tìm thấy thiết bị mã KHONG-CO')).toBeInTheDocument()
    missing.unmount()

    renderApp('/thiet-bi/ma?ma=DEMO-PC-01')
    expect(await screen.findByText('Thiết bị DEMO-PC-01 không thuộc khoa của bạn')).toBeInTheDocument()
  })

  it('Phòng CNTT thêm loại thiết bị, sửa mẫu mã (sai thì báo ngay ô mẫu mã)', { timeout: 30_000 }, async () => {
    const user = userEvent.setup()
    let saves = 0
    const { calls } = mockApi({
      ...baseRoutes(itSession()),
      ...equipmentRoutes,
      'POST /api/v1/equipment/types': { id: 't-cam', code: 'CAM', name: 'Camera', hasStorage: true, lifespanYears: 5, isActive: true, assetCount: 0 },
      'PUT /api/v1/equipment/settings': (call: ApiCall) =>
        ++saves === 1
          ? problem(400, 'Tham số chưa hợp lệ.', {
              errors: { assetCodePattern: ['Mẫu mã phải có đúng một {STT:n} (n từ 3 đến 8), ví dụ {STT:5}.'] },
            })
          : { values: call.body, updatedAtUtc: '2026-12-01T03:00:00Z', updatedBy: 'Phòng CNTT Demo (cntt.demo)' },
    })
    renderApp('/thiet-bi/danh-muc')

    expect(await screen.findByText('Máy tính để bàn')).toBeInTheDocument()
    expect(screen.getByText('Ngưng dùng')).toBeInTheDocument()
    await user.click(screen.getByRole('button', { name: /Thêm loại thiết bị/ }))
    const dialog = await dialogTitled('Thêm loại thiết bị')
    await user.type(within(dialog).getByLabelText('Mã loại'), 'cam')
    await user.type(within(dialog).getByLabelText('Tên loại thiết bị'), 'Camera')
    await user.click(within(dialog).getByLabelText('Có ổ lưu trữ dữ liệu'))
    await user.click(within(dialog).getByRole('button', { name: 'Lưu' }))
    await waitFor(() =>
      expect(lastCall(calls, 'POST', '/api/v1/equipment/types')?.body).toEqual({
        code: 'CAM',
        name: 'Camera',
        group: 'It',
        hasStorage: true,
        lifespanYears: 5,
        isActive: true,
        inspectionKinds: [],
      }),
    )

    await user.click(screen.getByRole('tab', { name: 'Tham số tài sản' }))
    expect(await screen.findByText(`PC-NOI-${dayjs().year()}-00012`)).toBeInTheDocument()
    const pattern = screen.getByLabelText('Mẫu mã tài sản tự sinh')
    await user.clear(pattern)
    await user.type(pattern, 'TB-{{LOAI}')
    expect(screen.getByText('TB-PC')).toBeInTheDocument()
    await user.click(screen.getByRole('button', { name: 'Lưu tham số' }))
    expect(await screen.findByText('Mẫu mã phải có đúng một {STT:n} (n từ 3 đến 8), ví dụ {STT:5}.')).toBeInTheDocument()

    await user.type(pattern, '-{{STT:4}')
    const threshold = screen.getByLabelText('Điều chuyển cần lãnh đạo duyệt từ tổng nguyên giá (đồng)')
    expect(threshold).toHaveValue('30.000.000')
    await user.clear(threshold)
    await user.type(threshold, '50000000')
    expect(threshold).toHaveValue('50.000.000')
    await user.click(screen.getByRole('button', { name: 'Lưu tham số' }))
    await waitFor(() =>
      expect(lastCall(calls, 'PUT', '/api/v1/equipment/settings')?.body).toEqual({
        assetCodePattern: 'TB-{LOAI}-{STT:4}',
        autoAssetCode: true,
        warrantyWarnDays: 60,
        transferDirectorThreshold: 50_000_000,
        inspectionWarnDays: 30,
        inspectionDueDays: 7,
      }),
    )
    expect(await screen.findByText(/Phòng CNTT Demo \(cntt\.demo\)/)).toBeInTheDocument()
  })
})

describe('Thiết bị y tế cùng phân hệ (quyết định 74)', () => {
  const emptyConfiguration = {
    hostname: null,
    ipAddress: null,
    macAddress: null,
    cpu: null,
    ram: null,
    storage: null,
    operatingSystem: null,
    license: null,
    software: null,
    detail: null,
  }
  const ventilatorItem = item({
    id: 'a-mth',
    code: 'DEMO-MTH-01',
    name: 'Máy thở hồi sức 01 (giả lập)',
    typeId: 't-mth',
    typeName: 'Máy thở',
    group: 'Medical',
    hostname: null,
    ipAddress: null,
  })

  it('danh mục có cột Nhóm; thêm loại thiết bị y tế gửi nhóm Y tế', { timeout: 30_000 }, async () => {
    const user = userEvent.setup()
    const { calls } = mockApi({
      ...baseRoutes(itSession()),
      ...equipmentRoutes,
      'POST /api/v1/equipment/types': {
        id: 't-btrd',
        code: 'BTRD',
        name: 'Bơm truyền dịch',
        group: 'Medical',
        hasStorage: false,
        lifespanYears: 7,
        isActive: true,
        assetCount: 0,
      },
    })
    renderApp('/thiet-bi/danh-muc')

    const ventilatorRow = (await screen.findByText('Máy thở')).closest('tr') as HTMLElement
    expect(within(ventilatorRow).getByText('Y tế')).toBeInTheDocument()
    expect(within(screen.getByText('Máy in').closest('tr') as HTMLElement).getByText('CNTT')).toBeInTheDocument()

    await user.click(screen.getByRole('button', { name: /Thêm loại thiết bị/ }))
    const dialog = await dialogTitled('Thêm loại thiết bị')
    // Mặc định CNTT (loại có từ trước cũng là CNTT).
    expect(within(dialog).getByRole('radio', { name: 'CNTT' })).toBeChecked()
    await user.type(within(dialog).getByLabelText('Mã loại'), 'btrd')
    await user.type(within(dialog).getByLabelText('Tên loại thiết bị'), 'Bơm truyền dịch')
    // Nút chọn kiểu nút bấm: bấm vào chữ (ô chọn thật nằm ẩn dưới nút).
    await user.click(within(dialog).getByText('Y tế'))
    expect(within(dialog).getByRole('radio', { name: 'Y tế' })).toBeChecked()
    const lifespan = within(dialog).getByLabelText('Tuổi thọ (năm)')
    await user.clear(lifespan)
    await user.type(lifespan, '7')
    // Quyết định 82: ghi loại cần hiệu chuẩn, kiểm định (bấm theo thứ tự nào thì gửi cũng theo thứ tự loại lịch).
    await user.click(within(dialog).getByRole('checkbox', { name: 'Hiệu chuẩn' }))
    await user.click(within(dialog).getByRole('checkbox', { name: 'Kiểm định' }))
    await user.click(within(dialog).getByRole('button', { name: 'Lưu' }))
    await waitFor(() =>
      expect(lastCall(calls, 'POST', '/api/v1/equipment/types')?.body).toEqual({
        code: 'BTRD',
        name: 'Bơm truyền dịch',
        group: 'Medical',
        hasStorage: false,
        lifespanYears: 7,
        isActive: true,
        inspectionKinds: ['Verification', 'Calibration'],
      }),
    )
  })

  it('danh mục ghi lịch cần theo dõi của loại (quyết định 82); sửa bỏ một lịch; báo đến hạn không nhiều hơn nhắc trước', { timeout: 30_000 }, async () => {
    const user = userEvent.setup()
    const { calls } = mockApi({
      ...baseRoutes(itSession()),
      ...equipmentRoutes,
      'PUT /api/v1/equipment/types/t-mth': (call: ApiCall) => ({ ...types[3], ...(call.body as object) }),
      'PUT /api/v1/equipment/settings': (call: ApiCall) => ({ values: { ...settings.values, ...(call.body as object) }, updatedAtUtc: null, updatedBy: null }),
    })
    renderApp('/thiet-bi/danh-muc')

    const ventilatorRow = (await screen.findByText('Máy thở')).closest('tr') as HTMLElement
    expect(within(ventilatorRow).getByText('Kiểm định, Hiệu chuẩn')).toBeInTheDocument()
    expect(within(screen.getByText('Máy in').closest('tr') as HTMLElement).getByText('Không cần')).toBeInTheDocument()

    await user.click(within(ventilatorRow).getByRole('button', { name: 'Sửa' }))
    const dialog = await dialogTitled('Sửa loại MTH')
    expect(within(dialog).getByRole('checkbox', { name: 'Kiểm định' })).toBeChecked()
    expect(within(dialog).getByRole('checkbox', { name: 'Hiệu chuẩn' })).toBeChecked()
    expect(within(dialog).getByRole('checkbox', { name: 'Kiểm xạ' })).not.toBeChecked()
    expect(within(dialog).getByText(/lịch đã lập vẫn theo dõi/)).toBeInTheDocument()
    await user.click(within(dialog).getByRole('checkbox', { name: 'Hiệu chuẩn' }))
    await user.click(within(dialog).getByRole('button', { name: 'Lưu' }))
    await waitFor(() => expect(lastCall(calls, 'PUT', '/api/v1/equipment/types/t-mth')?.body).toMatchObject({ code: 'MTH', inspectionKinds: ['Verification'] }))

    // Tham số: báo đến hạn trước 40 ngày khi nhắc trước 30 ngày thì báo ngay ở ô, không gửi.
    await user.click(screen.getByRole('tab', { name: 'Tham số tài sản' }))
    const dueDays = await screen.findByLabelText('Báo đến hạn trước (ngày)')
    expect(dueDays).toHaveValue('7')
    await user.clear(dueDays)
    await user.type(dueDays, '40')
    await user.click(screen.getByRole('button', { name: 'Lưu tham số' }))
    expect(await screen.findByText('Không được nhiều ngày hơn số ngày nhắc trước.')).toBeInTheDocument()
    expect(lastCall(calls, 'PUT', '/api/v1/equipment/settings')).toBeUndefined()
    // Bằng số ngày nhắc trước thì được.
    await user.clear(dueDays)
    await user.type(dueDays, '30')
    await user.click(screen.getByRole('button', { name: 'Lưu tham số' }))
    await waitFor(() => expect(lastCall(calls, 'PUT', '/api/v1/equipment/settings')?.body).toMatchObject({ inspectionWarnDays: 30, inspectionDueDays: 30 }))
  })

  it('danh sách tài sản lọc nhóm Y tế (loại chỉ còn loại y tế), nhãn nhóm trên từng dòng', { timeout: 30_000 }, async () => {
    const user = userEvent.setup()
    const { calls } = mockApi({
      ...baseRoutes(itSession()),
      ...equipmentRoutes,
      'GET /api/v1/equipment/assets': page([item(), ventilatorItem]),
    })
    renderApp('/thiet-bi/tai-san')

    const ventilatorRow = (await screen.findByRole('link', { name: 'DEMO-MTH-01' })).closest('tr') as HTMLElement
    expect(within(ventilatorRow).getByText('Y tế')).toBeInTheDocument()
    expect(within(screen.getByRole('link', { name: 'DEMO-PC-02' }).closest('tr') as HTMLElement).getByText('CNTT')).toBeInTheDocument()
    expect(screen.getByRole('heading', { name: 'Tài sản' })).toBeInTheDocument()

    await choose(user, document.body, 'Nhóm thiết bị', 'Y tế')
    await waitFor(() => expect(lastCall(calls, 'GET', '/api/v1/equipment/assets')?.search).toContain('group=Medical'))
    await user.click(screen.getByLabelText('Loại thiết bị'))
    expect(await screen.findByTitle('Máy thở')).toBeInTheDocument()
    expect(screen.queryByTitle('Máy in')).not.toBeInTheDocument()
  })

  it('tài sản HCQT (quyết định 76): thêm loại nhóm HCQT gửi Facility; danh sách lọc HCQT, nhãn HCQT màu riêng', { timeout: 30_000 }, async () => {
    const user = userEvent.setup()
    const airConditionerType = {
      id: 't-dh',
      code: 'DH',
      name: 'Điều hòa',
      group: 'Facility' as const,
      hasStorage: false,
      lifespanYears: 8,
      isActive: true,
      assetCount: 1,
      inspectionKinds: [],
    }
    const airConditioner = item({
      id: 'a-dh',
      code: 'DEMO-DH-01',
      name: 'Điều hòa phòng hành chính (giả lập)',
      typeId: 't-dh',
      typeName: 'Điều hòa',
      group: 'Facility',
      hostname: null,
      ipAddress: null,
    })
    const { calls } = mockApi({
      ...baseRoutes(itSession()),
      ...equipmentRoutes,
      'GET /api/v1/equipment/types': [...types, airConditionerType],
      'GET /api/v1/equipment/assets': page([item(), ventilatorItem, airConditioner]),
      'POST /api/v1/equipment/types': { ...airConditionerType, id: 't-tm', code: 'TM', name: 'Thang máy', lifespanYears: 20, assetCount: 0 },
    })
    const { router } = renderApp('/thiet-bi/tai-san')

    const acRow = (await screen.findByRole('link', { name: 'DEMO-DH-01' })).closest('tr') as HTMLElement
    const tag = within(acRow).getByText('HCQT')
    expect(tag).toHaveClass('ant-tag-purple')
    expect(within(screen.getByRole('link', { name: 'DEMO-MTH-01' }).closest('tr') as HTMLElement).getByText('Y tế')).toHaveClass('ant-tag-green')

    await choose(user, document.body, 'Nhóm thiết bị', 'HCQT')
    await waitFor(() => expect(lastCall(calls, 'GET', '/api/v1/equipment/assets')?.search).toContain('group=Facility'))
    await user.click(screen.getByLabelText('Loại thiết bị'))
    expect(await screen.findByTitle('Điều hòa')).toBeInTheDocument()
    expect(screen.queryByTitle('Máy thở')).not.toBeInTheDocument()
    expect(screen.queryByTitle('Máy in')).not.toBeInTheDocument()

    // Danh mục: cột Nhóm ghi HCQT; thêm loại Thang máy chọn nhóm HCQT gửi Facility.
    await router.navigate('/thiet-bi/danh-muc')
    expect(within((await screen.findByText('Điều hòa')).closest('tr') as HTMLElement).getByText('HCQT')).toBeInTheDocument()
    await user.click(screen.getByRole('button', { name: /Thêm loại thiết bị/ }))
    const dialog = await dialogTitled('Thêm loại thiết bị')
    expect(within(dialog).getByText(/tài sản, thiết bị do Phòng HCQT quản lý/)).toBeInTheDocument()
    await user.type(within(dialog).getByLabelText('Mã loại'), 'tm')
    await user.type(within(dialog).getByLabelText('Tên loại thiết bị'), 'Thang máy')
    await user.click(within(dialog).getByText('HCQT'))
    expect(within(dialog).getByRole('radio', { name: 'HCQT' })).toBeChecked()
    const lifespan = within(dialog).getByLabelText('Tuổi thọ (năm)')
    await user.clear(lifespan)
    await user.type(lifespan, '20')
    await user.click(within(dialog).getByRole('button', { name: 'Lưu' }))
    await waitFor(() =>
      expect(lastCall(calls, 'POST', '/api/v1/equipment/types')?.body).toEqual({
        code: 'TM',
        name: 'Thang máy',
        group: 'Facility',
        hasStorage: false,
        lifespanYears: 20,
        isActive: true,
        inspectionKinds: [],
      }),
    )
  })

  it('hồ sơ thiết bị y tế: nhãn Y tế, không có thẻ Cấu hình máy khi chưa ghi; thiết bị CNTT vẫn có', { timeout: 30_000 }, async () => {
    mockApi({
      ...baseRoutes(itSession()),
      ...equipmentRoutes,
      'GET /api/v1/equipment/assets/a-mth': detail({
        id: 'a-mth',
        code: 'DEMO-MTH-01',
        name: 'Máy thở hồi sức 01 (giả lập)',
        typeId: 't-mth',
        typeName: 'Máy thở',
        group: 'Medical',
        typeHasStorage: false,
        configuration: emptyConfiguration,
      }),
      'GET /api/v1/equipment/assets/a-1': detail({ configuration: emptyConfiguration }),
    })
    const { unmount } = renderApp('/thiet-bi/tai-san/a-mth')
    expect(await screen.findByRole('heading', { name: 'DEMO-MTH-01 · Máy thở hồi sức 01 (giả lập)' })).toBeInTheDocument()
    expect(screen.getByText('Y tế')).toBeInTheDocument()
    expect(screen.queryByText('Chưa ghi cấu hình máy.')).not.toBeInTheDocument()
    unmount()

    renderApp('/thiet-bi/tai-san/a-1')
    expect(await screen.findByText('Chưa ghi cấu hình máy.')).toBeInTheDocument()
  })

  it('phiếu sửa chữa lọc theo nhóm thiết bị', { timeout: 30_000 }, async () => {
    const user = userEvent.setup()
    const { calls } = mockApi({
      ...baseRoutes(itSession()),
      ...equipmentRoutes,
      // Không cần số liệu 30 ngày trong test này.
      'GET /api/v1/equipment/repairs/summary': () => null,
      'GET /api/v1/equipment/technicians': [],
    })
    renderApp('/thiet-bi/sua-chua')
    await screen.findByLabelText('Nhóm thiết bị')
    await choose(user, document.body, 'Nhóm thiết bị', 'Y tế')
    await waitFor(() => expect(lastCall(calls, 'GET', '/api/v1/equipment/repairs')?.search).toContain('group=Medical'))
  })
})
