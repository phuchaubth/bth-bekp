import { screen, within } from '@testing-library/react'
import type userEvent from '@testing-library/user-event'
import dayjs from 'dayjs'
import { expect } from 'vitest'
import type { PagedResult } from '../api/admin'
import type { AssetDetail, AssetListItem, EquipmentSettings, EquipmentType } from '../api/equipment'
import { Permissions } from '../auth/permissions'
import { departments, session } from './fixtures'
import type { ApiCall } from './mockApi'

/** Dữ liệu dùng chung cho test phân hệ trang thiết bị (quyết định 70, 74). */
// Dữ liệu giả lập cho test (không phải dữ liệu thật).
export const types: EquipmentType[] = [
  { id: 't-pc', code: 'PC', name: 'Máy tính để bàn', group: 'It', hasStorage: true, lifespanYears: 5, isActive: true, assetCount: 2 },
  { id: 't-min', code: 'MIN', name: 'Máy in', group: 'It', hasStorage: false, lifespanYears: 5, isActive: true, assetCount: 1 },
  { id: 't-fax', code: 'FAX', name: 'Máy fax', group: 'It', hasStorage: false, lifespanYears: 5, isActive: false, assetCount: 0 },
  // Thiết bị y tế (quyết định 74).
  { id: 't-mth', code: 'MTH', name: 'Máy thở', group: 'Medical', hasStorage: false, lifespanYears: 10, isActive: true, assetCount: 1 },
]

export const settings: EquipmentSettings = {
  values: {
    assetCodePattern: '{LOAI}-{KHOA}-{NAM}-{STT:5}',
    autoAssetCode: true,
    warrantyWarnDays: 60,
    slaEmergencyHours: 2,
    slaHighHours: 8,
    slaMediumHours: 24,
    slaLowHours: 72,
    slaCriticalFactor: 0.5,
    slaCritical24h: true,
    workdayStart: '07:00',
    workdayEnd: '17:00',
    workDays: '1,2,3,4,5,6',
    pauseSlaOnWait: true,
    autoAcceptDays: 3,
    transferDirectorThreshold: 30_000_000,
    inspectionWarnDays: 30,
  },
  updatedAtUtc: null,
  updatedBy: null,
}

export const item = (overrides: Partial<AssetListItem> = {}): AssetListItem => ({
  id: 'a-1',
  code: 'DEMO-PC-02',
  name: 'Máy tính điều dưỡng (giả lập)',
  typeId: 't-pc',
  typeName: 'Máy tính để bàn',
  group: 'It',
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

export const page = (items: AssetListItem[]): PagedResult<AssetListItem> => ({
  items,
  page: 1,
  pageSize: 20,
  totalCount: items.length,
  totalPages: 1,
})

export const detail = (overrides: Partial<AssetDetail> = {}): AssetDetail => ({
  id: 'a-1',
  code: 'DEMO-PC-02',
  name: 'Máy tính điều dưỡng (giả lập)',
  typeId: 't-pc',
  typeName: 'Máy tính để bàn',
  group: 'It',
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
    detail: null,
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

export const itSession = () =>
  session({
    id: 'u-cntt',
    userName: 'cntt.demo',
    fullName: 'Phòng CNTT Demo',
    departmentId: 'd-cntt',
    departmentName: 'Phòng Công nghệ thông tin',
    roles: [{ id: 'r-it', code: 'IT_EQUIPMENT', name: 'Phòng CNTT (thiết bị)' }],
    permissions: [Permissions.EquipmentManage, Permissions.EquipmentRepair, Permissions.EquipmentReport],
  })

export const technicianSession = () =>
  session({
    id: 'u-ktv',
    userName: 'kythuat.demo',
    fullName: 'Kỹ thuật viên CNTT Demo',
    departmentId: 'd-cntt',
    departmentName: 'Phòng Công nghệ thông tin',
    roles: [{ id: 'r-tech', code: 'IT_TECHNICIAN', name: 'Kỹ thuật viên CNTT' }],
    permissions: [Permissions.EquipmentRepair, Permissions.EquipmentReport],
  })

export const nurseSession = () =>
  session({
    id: 'u-dieuduong',
    userName: 'dieuduong.demo',
    fullName: 'Điều dưỡng Demo',
    roles: [{ id: 'r-nurse', code: 'NURSE', name: 'Điều dưỡng' }],
    permissions: [Permissions.ConsentsRead, Permissions.EquipmentReport],
  })

export const equipmentRoutes = {
  'GET /api/v1/equipment/types': types,
  'GET /api/v1/equipment/settings': settings,
  'GET /api/v1/departments': departments,
  'GET /api/v1/equipment/repairs': { items: [], page: 1, pageSize: 10, totalCount: 0, totalPages: 0 },
  'GET /api/v1/equipment/maintenance': { items: [], page: 1, pageSize: 10, totalCount: 0, totalPages: 0 },
  'GET /api/v1/equipment/transfers': { items: [], page: 1, pageSize: 10, totalCount: 0, totalPages: 0 },
  // Kiểm định (quyết định 74): chưa có lịch nào.
  'GET /api/v1/equipment/inspections/summary': { overdue: 0, failed: 0, dueSoon: 0, active: 0, warnDays: 30 },
  'GET /api/v1/equipment/assets/a-1/inspections': { assetId: 'a-1', schedules: [], records: [], canManage: false, canRecord: false, warnDays: 30 },
}

export const lastCall = (calls: ApiCall[], method: string, path: string) => calls.filter((c) => c.method === method && c.path === path).at(-1)

/**
 * Bề ngang tối đa của bảng để vừa vùng nội dung ở màn hình 1366 px có menu bên trái mở rộng (quyết định 73, 77): 1366 − 17 (thanh
 * cuộn dọc trên Windows) − 248 (menu) − 2 × 24 (lề trang) − 2 × 24 (lề thẻ) − 2 (viền thẻ) = 1003 px.
 */
export const LAPTOP_TABLE_WIDTH = 1003

/**
 * Bảng chứa phần tử `inside` khai báo bề ngang tối thiểu (scroll.x) là số, không phải max-content, và vừa màn hình 1366 px (quyết định
 * 75, 77): chữ dài xuống dòng thay vì kéo rộng bảng, màn hình hẹp hơn thì cuộn ngang. jsdom không dàn trang nên chỉ kiểm tra được bề
 * ngang khai báo; bảng có tràn thật hay không đã đo trên Chromium.
 */
export function expectTableFitsLaptop(inside: HTMLElement) {
  const table = inside.closest('table') as HTMLTableElement
  expect(table.style.width).toMatch(/^\d+px$/)
  expect(Number.parseFloat(table.style.width)).toBeLessThanOrEqual(LAPTOP_TABLE_WIDTH)
}

/** Hộp thoại theo tiêu đề (bỏ qua nút cùng chữ nằm ngoài hộp thoại). */
export const dialogTitled = async (title: string) =>
  (await screen.findAllByText(title)).map((element) => element.closest('[role="dialog"]')).find((dialog) => dialog !== null) as HTMLElement

/** Chọn một mục của ô chọn Ant Design theo nhãn ô và tên mục. */
export const choose = async (user: ReturnType<typeof userEvent.setup>, container: HTMLElement, label: string, option: string) => {
  await user.click(within(container).getByLabelText(label))
  await user.click(await screen.findByTitle(option))
}
