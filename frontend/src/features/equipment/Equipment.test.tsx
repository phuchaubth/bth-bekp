import { screen, waitFor, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import dayjs from 'dayjs'
import { afterEach, describe, expect, it, vi } from 'vitest'
import type { PagedResult } from '../../api/admin'
import {
  assetCodeFromScan,
  assetCodeUrl,
  type AssetDetail,
  type AssetListItem,
  type EquipmentSettings,
  type EquipmentType,
} from '../../api/equipment'
import { Permissions } from '../../auth/permissions'
import { baseRoutes, departments, session } from '../../test/fixtures'
import { mockApi, problem, type ApiCall } from '../../test/mockApi'
import { renderApp } from '../../test/renderApp'
import { previewAssetCode } from './equipmentAccess'

// Dữ liệu giả lập cho test (không phải dữ liệu thật).
const types: EquipmentType[] = [
  { id: 't-pc', code: 'PC', name: 'Máy tính để bàn', hasStorage: true, lifespanYears: 5, isActive: true, assetCount: 2 },
  { id: 't-min', code: 'MIN', name: 'Máy in', hasStorage: false, lifespanYears: 5, isActive: true, assetCount: 1 },
  { id: 't-fax', code: 'FAX', name: 'Máy fax', hasStorage: false, lifespanYears: 5, isActive: false, assetCount: 0 },
]

const settings: EquipmentSettings = {
  values: { assetCodePattern: '{LOAI}-{KHOA}-{NAM}-{STT:5}', autoAssetCode: true, warrantyWarnDays: 60 },
  updatedAtUtc: null,
  updatedBy: null,
}

const item = (overrides: Partial<AssetListItem> = {}): AssetListItem => ({
  id: 'a-1',
  code: 'DEMO-PC-02',
  name: 'Máy tính điều dưỡng (giả lập)',
  typeId: 't-pc',
  typeName: 'Máy tính để bàn',
  model: 'Model A (giả lập)',
  serialNumber: 'SN-0002',
  departmentId: 'd-noi',
  departmentName: 'Khoa Nội tổng hợp',
  location: 'Phòng điều dưỡng',
  assignedTo: null,
  status: 'InUse',
  warrantyUntil: dayjs().add(30, 'day').format('YYYY-MM-DD'),
  warrantyExpiringSoon: true,
  hostname: 'NOI-DD-01',
  ipAddress: '10.20.2.21',
  ...overrides,
})

const page = (items: AssetListItem[]): PagedResult<AssetListItem> => ({
  items,
  page: 1,
  pageSize: 20,
  totalCount: items.length,
  totalPages: 1,
})

const detail = (overrides: Partial<AssetDetail> = {}): AssetDetail => ({
  id: 'a-1',
  code: 'DEMO-PC-02',
  name: 'Máy tính điều dưỡng (giả lập)',
  typeId: 't-pc',
  typeName: 'Máy tính để bàn',
  typeHasStorage: true,
  manufacturer: 'Hãng A (giả lập)',
  model: 'Model A (giả lập)',
  serialNumber: 'SN-0002',
  departmentId: 'd-noi',
  departmentName: 'Khoa Nội tổng hợp',
  location: 'Phòng điều dưỡng',
  assignedTo: null,
  status: 'InUse',
  purchaseDate: '2024-03-01',
  inServiceDate: '2024-03-05',
  cost: 12_500_000,
  supplier: null,
  warrantyUntil: '2027-03-01',
  underWarranty: true,
  warrantyExpiringSoon: false,
  ageYears: 2,
  lifespanYears: 5,
  contractNumber: null,
  notes: null,
  configuration: {
    hostname: 'NOI-DD-01',
    ipAddress: '10.20.2.21',
    macAddress: null,
    cpu: 'Core i5',
    ram: '16 GB',
    storage: null,
    operatingSystem: 'Windows 11 Pro',
    license: null,
    software: null,
  },
  createdAtUtc: '2026-11-01T01:00:00Z',
  updatedAtUtc: '2026-11-01T01:00:00Z',
  events: [
    {
      id: 'e-1',
      kind: 'Created',
      atUtc: '2026-11-01T01:00:00Z',
      description: 'Lập hồ sơ tài sản: Máy tính điều dưỡng (giả lập) (Máy tính để bàn), Khoa Nội tổng hợp, đang sử dụng.',
      actorName: 'Phòng CNTT Demo',
      referenceId: null,
      referenceNumber: null,
    },
  ],
  canEdit: true,
  canEditConfiguration: true,
  ...overrides,
})

const itSession = () =>
  session({
    id: 'u-cntt',
    userName: 'cntt.demo',
    fullName: 'Phòng CNTT Demo',
    departmentId: 'd-cntt',
    departmentName: 'Phòng Công nghệ thông tin',
    roles: [{ id: 'r-it', code: 'IT_EQUIPMENT', name: 'Phòng CNTT (thiết bị)' }],
    permissions: [Permissions.EquipmentManage, Permissions.EquipmentRepair, Permissions.EquipmentReport],
  })

const technicianSession = () =>
  session({
    id: 'u-ktv',
    userName: 'kythuat.demo',
    fullName: 'Kỹ thuật viên CNTT Demo',
    departmentId: 'd-cntt',
    departmentName: 'Phòng Công nghệ thông tin',
    roles: [{ id: 'r-tech', code: 'IT_TECHNICIAN', name: 'Kỹ thuật viên CNTT' }],
    permissions: [Permissions.EquipmentRepair, Permissions.EquipmentReport],
  })

const nurseSession = () =>
  session({
    id: 'u-dieuduong',
    userName: 'dieuduong.demo',
    fullName: 'Điều dưỡng Demo',
    roles: [{ id: 'r-nurse', code: 'NURSE', name: 'Điều dưỡng' }],
    permissions: [Permissions.ConsentsRead, Permissions.EquipmentReport],
  })

const equipmentRoutes = {
  'GET /api/v1/equipment/types': types,
  'GET /api/v1/equipment/settings': settings,
  'GET /api/v1/departments': departments,
}

const lastCall = (calls: ApiCall[], method: string, path: string) => calls.filter((c) => c.method === method && c.path === path).at(-1)

/** Hộp thoại theo tiêu đề (bỏ qua nút cùng chữ nằm ngoài hộp thoại). */
const dialogTitled = async (title: string) =>
  (await screen.findAllByText(title)).map((element) => element.closest('[role="dialog"]')).find((dialog) => dialog !== null) as HTMLElement

/** Chọn một mục của ô chọn Ant Design theo nhãn ô và tên mục. */
const choose = async (user: ReturnType<typeof userEvent.setup>, container: HTMLElement, label: string, option: string) => {
  await user.click(within(container).getByLabelText(label))
  await user.click(await screen.findByTitle(option))
}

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

describe('Tài sản CNTT', () => {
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

    // Lọc kho Phòng CNTT: gửi warehouse=true, không gửi khoa.
    await choose(user, document.body, 'Khoa', 'Kho Phòng CNTT')
    await waitFor(() => expect(lastCall(calls, 'GET', '/api/v1/equipment/assets')?.search).toContain('warehouse=true'))
    expect(lastCall(calls, 'GET', '/api/v1/equipment/assets')?.search).not.toContain('departmentId')

    const rowOf = (code: string) => screen.getByRole('link', { name: code }).closest('tr') as HTMLElement
    await user.click(within(rowOf('DEMO-PC-02')).getByRole('checkbox'))
    await user.click(within(rowOf('MIN-NOI-2026-00001')).getByRole('checkbox'))
    await user.click(screen.getByRole('button', { name: /In tem QR \(2\)/ }))

    expect(await screen.findAllByTestId('asset-label')).toHaveLength(2)
    expect(lastCall(calls, 'POST', '/api/v1/equipment/assets/labels')?.body).toEqual({ ids: ['a-1', 'a-2'] })
    expect(screen.getByText('Kho Phòng CNTT')).toBeInTheDocument()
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
        hasStorage: true,
        lifespanYears: 5,
        isActive: true,
      }),
    )

    await user.click(screen.getByRole('tab', { name: 'Tham số' }))
    expect(await screen.findByText(`PC-NOI-${dayjs().year()}-00012`)).toBeInTheDocument()
    const pattern = screen.getByLabelText('Mẫu mã tài sản tự sinh')
    await user.clear(pattern)
    await user.type(pattern, 'TB-{{LOAI}')
    expect(screen.getByText('TB-PC')).toBeInTheDocument()
    await user.click(screen.getByRole('button', { name: 'Lưu tham số' }))
    expect(await screen.findByText('Mẫu mã phải có đúng một {STT:n} (n từ 3 đến 8), ví dụ {STT:5}.')).toBeInTheDocument()

    await user.type(pattern, '-{{STT:4}')
    await user.click(screen.getByRole('button', { name: 'Lưu tham số' }))
    await waitFor(() =>
      expect(lastCall(calls, 'PUT', '/api/v1/equipment/settings')?.body).toEqual({
        assetCodePattern: 'TB-{LOAI}-{STT:4}',
        autoAssetCode: true,
        warrantyWarnDays: 60,
      }),
    )
    expect(await screen.findByText(/Phòng CNTT Demo \(cntt\.demo\)/)).toBeInTheDocument()
  })
})
