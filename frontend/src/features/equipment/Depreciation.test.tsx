import { screen, waitFor, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import dayjs from 'dayjs'
import { afterEach, describe, expect, it, vi } from 'vitest'
import type {
  AssetBalance,
  AssetDepreciation,
  DepreciationAlerts,
  DepreciationCategory,
  DepreciationLine,
  DepreciationPeriod,
  DepreciationRegulation,
  DepreciationRegulationDetail,
  DepreciationTotal,
  DepreciationYear,
} from '../../api/equipmentDepreciation'
import { Permissions } from '../../auth/permissions'
import { choose, detail, dialogTitled, equipmentRoutes, itSession, lastCall, nurseSession } from '../../test/equipmentFixtures'
import { baseRoutes, session } from '../../test/fixtures'
import { mockApi, noContent, problem, type ApiCall } from '../../test/mockApi'
import { renderApp } from '../../test/renderApp'

// Dữ liệu giả lập cho test (không phải dữ liệu thật).
const YEAR = dayjs().year()
const XLSX = 'application/vnd.openxmlformats-officedocument.spreadsheetml.sheet'
const BASE = '/api/v1/equipment'

const financeSession = () =>
  session({
    id: 'u-tckt',
    userName: 'tckt.demo',
    fullName: 'Phòng TCKT Demo',
    departmentId: 'd-khth',
    departmentName: 'Phòng Kế hoạch tổng hợp',
    roles: [{ id: 'r-finance', code: 'FINANCE_ASSETS', name: 'Phòng TCKT (tài sản)' }],
    permissions: [Permissions.EquipmentFinance],
  })

const regulation = (overrides: Partial<DepreciationRegulation> = {}): DepreciationRegulation => ({
  id: 'q-1',
  name: 'Quy định A (giả lập)',
  documentNumber: '01/GIA-LAP',
  effectiveFrom: `${YEAR - 1}-01-01`,
  appliesFromYear: YEAR - 1,
  appliesToYear: null,
  minCost: 10_000_000,
  minLifeYears: 1,
  transitionMethod: 'RemainingValueOverRemainingYears',
  note: null,
  categoryCount: 2,
  locked: false,
  closedYears: [],
  ...overrides,
})

const categories: DepreciationCategory[] = [
  { id: 'c-mm1', code: 'MM1', name: 'Máy móc, thiết bị văn phòng (giả lập)', groupName: 'Máy móc, thiết bị', lifeYears: 5, ratePercent: 20, sortOrder: 1 },
  { id: 'c-mm4', code: 'MM4', name: 'Máy móc, thiết bị chuyên dùng (giả lập)', groupName: 'Máy móc, thiết bị', lifeYears: null, ratePercent: null, sortOrder: 2 },
]

const regulationDetail = (overrides: Partial<DepreciationRegulationDetail> = {}): DepreciationRegulationDetail => ({
  regulation: regulation(),
  categories,
  mappings: [
    { typeId: 't-pc', typeCode: 'PC', typeName: 'Máy tính để bàn', group: 'It', isActive: true, categoryId: 'c-mm1' },
    { typeId: 't-mth', typeCode: 'MTH', typeName: 'Máy thở', group: 'Medical', isActive: true, categoryId: null },
  ],
  canManage: true,
  ...overrides,
})

const total = (name: string, overrides: Partial<DepreciationTotal> = {}): DepreciationTotal => ({
  name,
  count: 2,
  cost: 62_500_000,
  openingAccumulated: 12_500_000,
  amount: 7_500_000,
  closingAccumulated: 20_000_000,
  remainingValue: 42_500_000,
  ...overrides,
})

const period = (overrides: Partial<DepreciationPeriod> = {}): DepreciationPeriod => ({
  year: YEAR,
  status: 'Draft',
  regulationId: 'q-1',
  regulationName: 'Quy định A (giả lập)',
  computedAtUtc: `${YEAR}-12-01T02:00:00Z`,
  computedByName: 'Phòng TCKT Demo',
  closedAtUtc: null,
  closedByName: null,
  reopenedAtUtc: null,
  reopenedByName: null,
  reopenReason: null,
  ...overrides,
})

const yearData = (overrides: Partial<DepreciationYear> = {}): DepreciationYear => ({
  year: YEAR,
  period: null,
  regulationId: 'q-1',
  regulationName: 'Quy định A (giả lập)',
  estimated: true,
  total: total('Tổng cộng'),
  byCategoryGroup: [total('Máy móc, thiết bị')],
  byDepartment: [total('Khoa Nội tổng hợp', { count: 1, cost: 12_500_000 }), total('Khoa Hồi sức (giả lập)', { count: 1, cost: 50_000_000 })],
  toolCount: 3,
  missingCount: 1,
  canManage: true,
  canCompute: true,
  computeBlockedReason: null,
  ...overrides,
})

const line = (overrides: Partial<DepreciationLine> = {}): DepreciationLine => ({
  assetId: 'a-1',
  assetCode: 'DEMO-PC-02',
  assetName: 'Máy tính điều dưỡng (giả lập)',
  departmentId: 'd-noi',
  departmentName: 'Khoa Nội tổng hợp',
  typeName: 'Máy tính để bàn',
  group: 'It',
  classification: 'FixedAsset',
  categoryCode: 'MM1',
  categoryName: 'Máy móc, thiết bị văn phòng (giả lập)',
  categoryGroup: 'Máy móc, thiết bị',
  startYear: YEAR - 2,
  lifeYears: 5,
  ratePercent: 20,
  cost: 12_500_000,
  costIncrease: 0,
  costDecrease: 0,
  openingAccumulated: 5_000_000,
  annualAmount: 2_500_000,
  amount: 2_500_000,
  closingAccumulated: 7_500_000,
  remainingValue: 5_000_000,
  basis: 'Rate',
  issue: null,
  ...overrides,
})

const missingLine = line({
  assetId: 'a-9',
  assetCode: 'DEMO-MTH-01',
  assetName: 'Máy thở (giả lập)',
  departmentName: 'Khoa Hồi sức (giả lập)',
  typeName: 'Máy thở',
  group: 'Medical',
  categoryCode: null,
  categoryName: null,
  cost: 50_000_000,
  amount: 0,
  basis: 'Missing',
  issue: 'Loại thiết bị chưa gắn loại tài sản cố định.',
})

const paged = (items: DepreciationLine[]) => ({ items, page: 1, pageSize: 20, totalCount: items.length, totalPages: 1 })

const assetDepreciation = (overrides: Partial<AssetDepreciation> = {}): AssetDepreciation => ({
  assetId: 'a-1',
  assetCode: 'DEMO-PC-02',
  assetName: 'Máy tính điều dưỡng (giả lập)',
  cost: 12_500_000,
  year: YEAR,
  regulationName: 'Quy định A (giả lập)',
  classification: 'FixedAsset',
  current: line(),
  finance: { kind: 'Auto', categoryCode: null, lifeYears: null, startYear: null, openingYear: YEAR - 1, openingAccumulated: 5_000_000, note: null },
  costChanges: [],
  years: [{ year: YEAR, closed: false, estimated: true, line: line() }],
  categories,
  lastClosedYear: null,
  canManage: true,
  ...overrides,
})

const balance = (overrides: Partial<AssetBalance> = {}): AssetBalance => ({
  assetId: 'a-1',
  assetCode: 'DEMO-PC-02',
  assetName: 'Máy tính điều dưỡng (giả lập)',
  departmentName: 'Khoa Nội tổng hợp',
  typeName: 'Máy tính để bàn',
  group: 'It',
  cost: 12_500_000,
  startYear: YEAR - 2,
  openingYear: YEAR - 1,
  openingAccumulated: 5_000_000,
  categoryCode: null,
  lifeYears: null,
  special: false,
  locked: false,
  ...overrides,
})

const alerts: DepreciationAlerts = {
  year: YEAR,
  fullyDepreciatedCount: 1,
  expiringCount: 1,
  items: [
    {
      assetId: 'a-1',
      assetCode: 'DEMO-PC-02',
      assetName: 'Máy tính điều dưỡng (giả lập)',
      departmentName: 'Khoa Nội tổng hợp',
      typeName: 'Máy tính để bàn',
      group: 'It',
      categoryName: 'Máy móc, thiết bị văn phòng (giả lập)',
      startYear: YEAR - 6,
      lifeYears: 5,
      endYear: YEAR - 2,
      cost: 12_500_000,
      remainingValue: 0,
      fullyDepreciated: true,
    },
    {
      assetId: 'a-2',
      assetCode: 'DEMO-MIN-01',
      assetName: 'Máy in hành chính (giả lập)',
      departmentName: 'Kho thiết bị',
      typeName: 'Máy in',
      group: 'It',
      categoryName: 'Máy móc, thiết bị văn phòng (giả lập)',
      startYear: YEAR - 4,
      lifeYears: 5,
      endYear: YEAR,
      cost: 15_000_000,
      remainingValue: 3_000_000,
      fullyDepreciated: false,
    },
  ],
}

function captureDownloads() {
  const saved: string[] = []
  URL.createObjectURL = vi.fn(() => 'blob:test/tai-ve')
  URL.revokeObjectURL = vi.fn()
  vi.spyOn(HTMLAnchorElement.prototype, 'click').mockImplementation(function (this: HTMLAnchorElement) {
    saved.push(this.download)
  })
  return saved
}

const download = (fileName: string, type = XLSX) =>
  new Response('tep-gia-lap', {
    headers: { 'Content-Type': type, 'Content-Disposition': `attachment; filename=${fileName}; filename*=UTF-8''${fileName}` },
  })

const popconfirm = async (title: string) => (await screen.findByText(title)).closest('.ant-popover') as HTMLElement
const rowOf = (text: string, container: HTMLElement = document.body) => within(container).getAllByText(text)[0].closest('tr') as HTMLElement
const noDialog = () => waitFor(() => expect(screen.queryByRole('dialog')).not.toBeInTheDocument())

const depreciationRoutes = {
  [`GET ${BASE}/depreciation/regulations`]: [regulation()],
  [`GET ${BASE}/depreciation/periods`]: [],
  [`GET ${BASE}/depreciation/years/${YEAR}`]: yearData(),
  [`GET ${BASE}/depreciation/years/${YEAR}/lines`]: paged([line(), missingLine]),
}

describe('Hao mòn tài sản cố định', () => {
  afterEach(() => {
    vi.restoreAllMocks()
  })

  it('Phòng TCKT xem số ước tính, tính hao mòn năm, chốt, mở chốt có lý do, tải file', { timeout: 40_000 }, async () => {
    const user = userEvent.setup()
    const downloads = captureDownloads()
    let state = yearData()
    const { calls } = mockApi({
      ...baseRoutes(financeSession()),
      ...equipmentRoutes,
      ...depreciationRoutes,
      [`GET ${BASE}/depreciation/years/${YEAR}`]: () => state,
      [`POST ${BASE}/depreciation/years/${YEAR}/compute`]: () => (state = yearData({ estimated: false, period: period(), missingCount: 0 })),
      [`POST ${BASE}/depreciation/years/${YEAR}/close`]: () =>
        (state = yearData({
          estimated: false,
          missingCount: 0,
          canCompute: false,
          computeBlockedReason: `Hao mòn năm ${YEAR} đã chốt: mở chốt (ghi lý do) rồi mới tính lại.`,
          period: period({ status: 'Closed', closedAtUtc: `${YEAR}-12-02T02:00:00Z`, closedByName: 'Phòng TCKT Demo' }),
        })),
      [`POST ${BASE}/depreciation/years/${YEAR}/reopen`]: (call: ApiCall) =>
        (state = yearData({
          estimated: false,
          missingCount: 0,
          period: period({ reopenedAtUtc: `${YEAR}-12-03T02:00:00Z`, reopenedByName: 'Phòng TCKT Demo', reopenReason: (call.body as { reason: string }).reason }),
        })),
      [`GET ${BASE}/depreciation/years/${YEAR}/export`]: () => download(`hao-mon-${YEAR}.xlsx`),
      [`GET ${BASE}/depreciation/years/${YEAR}/pdf`]: () => download(`hao-mon-${YEAR}.pdf`, 'application/pdf'),
      [`GET ${BASE}/depreciation/years/${YEAR}/ledger`]: () => download(`so-tscd-${YEAR}.xlsx`),
    })
    renderApp('/thiet-bi/hao-mon')

    expect(await screen.findByText('Chưa tính: số ước tính')).toBeInTheDocument()
    expect(screen.getByRole('menuitem', { name: 'Hao mòn tài sản' })).toBeInTheDocument()
    expect(screen.getByText(/Ước tính theo dữ liệu hiện tại, bộ quy định: Quy định A \(giả lập\)\./)).toBeInTheDocument()
    expect(screen.getByText(/3 thiết bị là công cụ, dụng cụ/)).toBeInTheDocument()
    expect(screen.getByText(/1 tài sản thiếu thông tin nên chưa tính được hao mòn/)).toBeInTheDocument()
    // Tổng hợp theo nhóm tài sản, đổi sang theo khoa/phòng.
    expect(within(rowOf('Tổng cộng')).getByText('7.500.000')).toBeInTheDocument()
    await user.click(screen.getByText('Theo khoa/phòng'))
    expect(await screen.findAllByText('Khoa Hồi sức (giả lập)')).not.toHaveLength(0)
    // Từng tài sản: dòng thiếu thông tin ghi rõ thiếu gì; lọc theo cách tính.
    const missingRow = rowOf('DEMO-MTH-01')
    expect(within(missingRow).getByText('Loại thiết bị chưa gắn loại tài sản cố định.')).toBeInTheDocument()
    expect(within(rowOf('DEMO-PC-02')).getByText('MM1 · Máy móc, thiết bị văn phòng (giả lập)')).toBeInTheDocument()
    await user.click(screen.getByRole('button', { name: 'Xem các tài sản này' }))
    await waitFor(() => expect(lastCall(calls, 'GET', `${BASE}/depreciation/years/${YEAR}/lines`)?.search).toContain('basis=Missing'))

    await user.click(screen.getByRole('button', { name: new RegExp(`Tính hao mòn năm ${YEAR}`) }))
    expect(await screen.findByText('Đã tính, chưa chốt')).toBeInTheDocument()
    expect(screen.getByRole('button', { name: /Tính lại/ })).toBeEnabled()
    expect(screen.getByRole('button', { name: /Xóa kỳ tính/ })).toBeInTheDocument()

    await user.click(screen.getByRole('button', { name: /Chốt/ }))
    await user.click(within(await popconfirm(`Chốt hao mòn năm ${YEAR}?`)).getByRole('button', { name: 'Chốt' }))
    expect(await screen.findByText('Đã chốt')).toBeInTheDocument()
    expect(screen.queryByRole('button', { name: /Tính lại/ })).not.toBeInTheDocument()
    expect(screen.queryByRole('button', { name: /Xóa kỳ tính/ })).not.toBeInTheDocument()

    await user.click(screen.getByRole('button', { name: /Mở chốt/ }))
    const dialog = await dialogTitled(`Mở chốt hao mòn năm ${YEAR}`)
    await user.click(within(dialog).getByRole('button', { name: 'Mở chốt' }))
    expect(await within(dialog).findByText('Nhập lý do mở chốt.')).toBeInTheDocument()
    await user.type(within(dialog).getByLabelText('Lý do mở chốt'), 'Sửa nguyên giá máy thở (giả lập)')
    await user.click(within(dialog).getByRole('button', { name: 'Mở chốt' }))
    await noDialog()
    expect(lastCall(calls, 'POST', `${BASE}/depreciation/years/${YEAR}/reopen`)?.body).toEqual({ reason: 'Sửa nguyên giá máy thở (giả lập)' })
    expect(await screen.findByText(/mở chốt lúc .* \(Phòng TCKT Demo\): Sửa nguyên giá máy thở \(giả lập\)/)).toBeInTheDocument()

    await user.click(screen.getByRole('button', { name: /Xuất Excel/ }))
    await waitFor(() => expect(downloads).toEqual([`hao-mon-${YEAR}.xlsx`]))
    await user.click(screen.getByRole('button', { name: /In PDF/ }))
    await waitFor(() => expect(downloads).toHaveLength(2))
    await user.click(screen.getByRole('button', { name: /Sổ tài sản cố định/ }))
    await waitFor(() => expect(downloads).toEqual([`hao-mon-${YEAR}.xlsx`, `hao-mon-${YEAR}.pdf`, `so-tscd-${YEAR}.xlsx`]))
  })

  it('chưa tính được thì nút Tính bị khóa và ghi lý do; lỗi máy chủ hiện thành thông báo; đổi năm trên địa chỉ', { timeout: 30_000 }, async () => {
    const user = userEvent.setup()
    const blocked = `Chốt hao mòn năm ${YEAR - 2} trước khi tính năm ${YEAR - 1}.`
    mockApi({
      ...baseRoutes(financeSession()),
      ...equipmentRoutes,
      ...depreciationRoutes,
      [`GET ${BASE}/depreciation/periods`]: [period({ year: YEAR - 2 })],
      [`GET ${BASE}/depreciation/years/${YEAR - 1}`]: yearData({ year: YEAR - 1, canCompute: false, computeBlockedReason: blocked, missingCount: 0 }),
      [`GET ${BASE}/depreciation/years/${YEAR - 1}/lines`]: paged([]),
      [`POST ${BASE}/depreciation/years/${YEAR}/compute`]: () => problem(422, `Chưa có bộ quy định áp dụng cho năm ${YEAR}.`),
    })
    const { router } = renderApp(`/thiet-bi/hao-mon?nam=${YEAR - 1}`)

    expect(await screen.findByText(blocked)).toBeInTheDocument()
    expect(screen.getByRole('button', { name: new RegExp(`Tính hao mòn năm ${YEAR - 1}`) })).toBeDisabled()
    expect(screen.getByText('Không có tài sản phù hợp.')).toBeInTheDocument()

    await choose(user, document.body, 'Năm tài chính', `Năm ${YEAR}`)
    await waitFor(() => expect(router.state.location.search).toBe(''))
    await user.click(await screen.findByRole('button', { name: new RegExp(`Tính hao mòn năm ${YEAR}`) }))
    expect(await screen.findByText(`Chưa có bộ quy định áp dụng cho năm ${YEAR}.`)).toBeInTheDocument()
    // Kỳ đã tính của năm trước hiện trong ô chọn năm.
    await user.click(screen.getByLabelText('Năm tài chính'))
    expect(await screen.findByTitle(`Năm ${YEAR - 2} (đã tính)`)).toBeInTheDocument()
  })

  it('Phòng TCKT nhập số dư đầu kỳ từ Excel (có lỗi thì không nhập), sửa thông tin kế toán một tài sản', { timeout: 40_000 }, async () => {
    const user = userEvent.setup()
    const downloads = captureDownloads()
    const rows = [
      { row: 2, assetCode: 'DEMO-PC-02', assetName: 'Máy tính điều dưỡng (giả lập)', cost: 12_500_000, startYear: YEAR - 2, openingAccumulated: 5_000_000, categoryCode: null, lifeYears: null, special: false },
    ]
    const { calls } = mockApi({
      ...baseRoutes(financeSession()),
      ...equipmentRoutes,
      ...depreciationRoutes,
      [`GET ${BASE}/depreciation/balances`]: [
        balance(),
        balance({ assetId: 'a-9', assetCode: 'DEMO-MTH-01', assetName: 'Máy thở (giả lập)', openingYear: null, openingAccumulated: null, cost: 50_000_000, locked: true }),
      ],
      [`GET ${BASE}/depreciation/balances/export`]: () => download('so-du-tai-san.xlsx'),
      [`POST ${BASE}/depreciation/balances/import`]: (call: ApiCall) => {
        const body = call.body as { fileName: string; commit: boolean; openingYear: number }
        if (body.fileName.includes('hong')) {
          return problem(400, 'Dữ liệu không hợp lệ.', { errors: { file: ['File không có trang Số dư.'] } })
        }
        return body.fileName.includes('loi')
          ? { committed: false, rowCount: 3, openingYear: body.openingYear, errors: [{ row: 3, column: 'Mã tài sản (*)', message: 'Không có tài sản mã DEMO-XX.' }], rows }
          : { committed: body.commit, rowCount: 1, openingYear: body.openingYear, errors: [], rows }
      },
      [`GET ${BASE}/assets/a-1/depreciation`]: assetDepreciation(),
      [`PUT ${BASE}/assets/a-1/depreciation`]: (call: ApiCall) =>
        (call.body as { startYear: number }).startYear > YEAR
          ? problem(422, 'Năm bắt đầu tính hao mòn không được sau năm nay.')
          : assetDepreciation(),
    })
    renderApp('/thiet-bi/hao-mon?tab=so-du')

    expect(await screen.findByText('DEMO-MTH-01')).toBeInTheDocument()
    expect(within(rowOf('DEMO-MTH-01')).getByText('Chưa nhập')).toBeInTheDocument()
    expect(within(rowOf('DEMO-MTH-01')).getByText('Đã có năm chốt')).toBeInTheDocument()
    expect(within(rowOf('DEMO-PC-02')).getByText(`đến 31/12/${YEAR - 1}`)).toBeInTheDocument()
    await user.click(screen.getByRole('button', { name: 'Chưa nhập số dư: 1' }))
    expect(screen.queryByText('DEMO-PC-02')).not.toBeInTheDocument()
    await user.click(screen.getByRole('button', { name: 'Chưa nhập số dư: 1' }))

    await user.click(screen.getByRole('button', { name: /Nhập từ Excel/ }))
    const dialog = await dialogTitled('Nhập nguyên giá và số dư đầu kỳ từ Excel')
    const importButton = () => within(dialog).getByRole('button', { name: /^Nhập/ })
    expect(importButton()).toBeDisabled()
    expect(within(dialog).getByLabelText('Số dư tính đến 31/12 năm')).toHaveValue(String(YEAR - 1))
    await user.click(within(dialog).getByRole('button', { name: /Tải file số dư/ }))
    await waitFor(() => expect(downloads).toEqual(['so-du-tai-san.xlsx']))

    const fileInput = within(dialog).getByLabelText('Chọn file Excel')
    await user.upload(fileInput, new File(['PK'], 'hong.xlsx', { type: XLSX }))
    expect(await within(dialog).findByText('Dữ liệu không hợp lệ. File không có trang Số dư.')).toBeInTheDocument()
    await user.upload(fileInput, new File(['PK'], 'so-du-loi.xlsx', { type: XLSX }))
    expect(await within(dialog).findByText(/File có lỗi ở 1 dòng \(trên 3 dòng\); chưa nhập dòng nào/)).toBeInTheDocument()
    expect(within(dialog).getByText('Không có tài sản mã DEMO-XX.')).toBeInTheDocument()
    expect(importButton()).toBeDisabled()

    await user.upload(fileInput, new File(['PK'], 'so-du.xlsx', { type: XLSX }))
    expect(await within(dialog).findByText(/File hợp lệ: 1 tài sản/)).toBeInTheDocument()
    expect(lastCall(calls, 'POST', `${BASE}/depreciation/balances/import`)?.body).toMatchObject({ fileName: 'so-du.xlsx', commit: false, openingYear: YEAR - 1 })
    // Đổi năm của số dư sau khi kiểm tra: phải chọn lại file.
    const yearInput = within(dialog).getByLabelText('Số dư tính đến 31/12 năm')
    await user.clear(yearInput)
    await user.type(yearInput, String(YEAR - 2))
    expect(await within(dialog).findByText('Đã đổi thông tin nhập: chọn lại file để kiểm tra lại.')).toBeInTheDocument()
    expect(importButton()).toBeDisabled()
    await user.upload(fileInput, new File(['PK'], 'so-du.xlsx', { type: XLSX }))
    await user.click(await within(dialog).findByRole('button', { name: 'Nhập 1 tài sản' }))
    await noDialog()
    expect(lastCall(calls, 'POST', `${BASE}/depreciation/balances/import`)?.body).toMatchObject({ commit: true, openingYear: YEAR - 2 })
    expect(await screen.findByText(`Đã nhập số dư của 1 tài sản (đến 31/12/${YEAR - 2}).`)).toBeInTheDocument()

    await user.click(screen.getByRole('button', { name: 'Sửa DEMO-PC-02' }))
    const finance = await dialogTitled('Thông tin kế toán: DEMO-PC-02 · Máy tính điều dưỡng (giả lập)')
    const startYear = within(finance).getByLabelText('Năm bắt đầu tính hao mòn')
    await user.type(startYear, String(YEAR + 1))
    await user.click(within(finance).getByRole('button', { name: 'Lưu' }))
    expect(await within(finance).findByText('Năm bắt đầu tính hao mòn không được sau năm nay.')).toBeInTheDocument()
    await user.clear(startYear)
    await user.type(startYear, String(YEAR - 3))
    await choose(user, finance, 'Loại tài sản (ghi riêng)', 'MM4 · Máy móc, thiết bị chuyên dùng (giả lập)')
    await user.type(within(finance).getByLabelText('Thời gian sử dụng riêng (năm)'), '8')
    await user.click(within(finance).getByLabelText(/Tài sản cố định đặc thù/))
    await user.click(within(finance).getByRole('button', { name: 'Lưu' }))
    await noDialog()
    expect(lastCall(calls, 'PUT', `${BASE}/assets/a-1/depreciation`)?.body).toEqual({
      kind: 'Special',
      categoryCode: 'MM4',
      lifeYears: 8,
      startYear: YEAR - 3,
      openingYear: YEAR - 1,
      openingAccumulated: 5_000_000,
      cost: 12_500_000,
      note: null,
    })
  })

  it('Phòng TCKT thêm bộ quy định (chép từ bộ cũ), sửa danh mục, gắn loại thiết bị, nhập danh mục từ Excel', { timeout: 40_000 }, async () => {
    const user = userEvent.setup()
    const downloads = captureDownloads()
    const old = regulation({ id: 'q-0', name: 'Quy định cũ (giả lập)', appliesFromYear: YEAR - 5, appliesToYear: YEAR - 2, locked: true, closedYears: [YEAR - 3, YEAR - 2] })
    const { calls } = mockApi({
      ...baseRoutes(financeSession()),
      ...equipmentRoutes,
      ...depreciationRoutes,
      [`GET ${BASE}/depreciation/regulations`]: [old, regulation()],
      [`GET ${BASE}/depreciation/regulations/q-1`]: regulationDetail(),
      [`GET ${BASE}/depreciation/regulations/q-0`]: regulationDetail({ regulation: old }),
      [`GET ${BASE}/depreciation/regulations/q-2`]: regulationDetail({ regulation: regulation({ id: 'q-2', name: 'Quy định B (giả lập)' }) }),
      [`POST ${BASE}/depreciation/regulations`]: (call: ApiCall) =>
        (call.body as { appliesFromYear: number }).appliesFromYear <= YEAR - 1
          ? problem(422, `Năm ${YEAR - 1} đã có bộ quy định Quy định A (giả lập).`)
          : regulationDetail({ regulation: regulation({ id: 'q-2', name: 'Quy định B (giả lập)' }) }),
      [`DELETE ${BASE}/depreciation/regulations/q-1`]: () => noContent(),
      [`POST ${BASE}/depreciation/regulations/q-1/categories`]: regulationDetail(),
      [`DELETE ${BASE}/depreciation/regulations/q-1/categories/c-mm4`]: () => problem(422, 'Loại MM4 đang gắn với tài sản: không xóa được.'),
      [`PUT ${BASE}/depreciation/regulations/q-1/mappings`]: regulationDetail(),
      [`GET ${BASE}/depreciation/regulations/q-1/categories/export`]: () => download('danh-muc-loai-tai-san.xlsx'),
      [`POST ${BASE}/depreciation/regulations/q-1/categories/import`]: (call: ApiCall) => ({
        committed: (call.body as { commit: boolean }).commit,
        rowCount: 2,
        added: 1,
        updated: 1,
        errors: [],
        rows: categories,
      }),
    })
    const { router } = renderApp('/thiet-bi/hao-mon?tab=quy-dinh')

    // Mở sẵn bộ đang áp dụng; bộ cũ đã dùng để chốt thì không sửa, không xóa được.
    expect(await screen.findByText('Danh mục loại tài sản cố định (2)')).toBeInTheDocument()
    expect(within(rowOf('Quy định A (giả lập)')).getByText('Đang áp dụng')).toBeInTheDocument()
    expect(within(rowOf('Quy định cũ (giả lập)')).getByText('Đã dùng để chốt')).toBeInTheDocument()
    expect(within(rowOf('Quy định cũ (giả lập)')).queryByRole('button', { name: /Xóa bộ quy định/ })).not.toBeInTheDocument()
    expect(within(rowOf('MM4')).getByText('Ghi riêng từng tài sản')).toBeInTheDocument()
    expect(screen.getByText(/1 loại thiết bị đang dùng chưa gắn loại tài sản/)).toBeInTheDocument()

    // Gắn loại thiết bị.
    const save = screen.getByRole('button', { name: 'Lưu phần gắn' })
    expect(save).toBeDisabled()
    await choose(user, document.body, 'Loại tài sản của MTH', 'MM4 · Máy móc, thiết bị chuyên dùng (giả lập)')
    await user.click(save)
    await waitFor(() =>
      expect(lastCall(calls, 'PUT', `${BASE}/depreciation/regulations/q-1/mappings`)?.body).toEqual({
        items: [
          { typeId: 't-pc', categoryId: 'c-mm1' },
          { typeId: 't-mth', categoryId: 'c-mm4' },
        ],
      }),
    )

    // Thêm loại tài sản.
    await user.click(screen.getByRole('button', { name: /Thêm loại/ }))
    const category = await dialogTitled('Thêm loại tài sản')
    await user.click(within(category).getByRole('button', { name: 'Lưu' }))
    expect(await within(category).findByText('Nhập mã loại.')).toBeInTheDocument()
    await user.type(within(category).getByLabelText('Mã loại'), 'MM9')
    await user.type(within(category).getByLabelText('Tên loại tài sản'), 'Thiết bị khác (giả lập)')
    await user.type(within(category).getByLabelText('Nhóm tài sản'), 'Máy móc, thiết bị')
    await user.type(within(category).getByLabelText('Thời gian sử dụng (năm)'), '8')
    await user.type(within(category).getByLabelText('Tỷ lệ hao mòn (% năm)'), '12,5')
    await user.click(within(category).getByRole('button', { name: 'Lưu' }))
    await noDialog()
    expect(lastCall(calls, 'POST', `${BASE}/depreciation/regulations/q-1/categories`)?.body).toEqual({
      code: 'MM9',
      name: 'Thiết bị khác (giả lập)',
      groupName: 'Máy móc, thiết bị',
      lifeYears: 8,
      ratePercent: 12.5,
      sortOrder: 3,
    })
    await user.click(screen.getByRole('button', { name: 'Xóa loại MM4' }))
    await user.click(within(await popconfirm('Xóa loại MM4?')).getByRole('button', { name: 'Xóa' }))
    expect(await screen.findByText('Loại MM4 đang gắn với tài sản: không xóa được.')).toBeInTheDocument()

    // Nhập danh mục từ Excel.
    await user.click(screen.getByRole('button', { name: /Nhập từ Excel/ }))
    const importDialog = await dialogTitled('Nhập danh mục loại tài sản: Quy định A (giả lập)')
    await user.click(within(importDialog).getByRole('button', { name: /Tải danh mục hiện có/ }))
    await waitFor(() => expect(downloads).toEqual(['danh-muc-loai-tai-san.xlsx']))
    await user.upload(within(importDialog).getByLabelText('Chọn file Excel'), new File(['PK'], 'danh-muc.xlsx', { type: XLSX }))
    await user.click(await within(importDialog).findByRole('button', { name: 'Nhập 2 loại tài sản' }))
    await noDialog()
    expect(await screen.findByText('Đã nhập danh mục: thêm 1, cập nhật 1 loại tài sản.')).toBeInTheDocument()

    // Bộ đã dùng để chốt: chỉ xem.
    await user.click(screen.getByRole('button', { name: 'Quy định cũ (giả lập)' }))
    expect(await screen.findByText(new RegExp(`Bộ quy định đã dùng để chốt hao mòn năm ${YEAR - 3}, ${YEAR - 2}`))).toBeInTheDocument()
    expect(router.state.location.search).toContain('bo=q-0')
    expect(screen.queryByRole('button', { name: /Thêm loại/ })).not.toBeInTheDocument()
    expect(screen.queryByRole('button', { name: 'Lưu phần gắn' })).not.toBeInTheDocument()

    // Thêm bộ quy định mới, chép từ bộ gần nhất.
    await user.click(screen.getByRole('button', { name: /Thêm bộ quy định/ }))
    const dialog = await dialogTitled('Thêm bộ quy định')
    await user.type(within(dialog).getByLabelText('Tên bộ quy định'), 'Quy định B (giả lập)')
    await user.type(within(dialog).getByLabelText('Ngày có hiệu lực'), `01/01/${YEAR + 1}{Enter}`)
    await user.type(within(dialog).getByLabelText('Áp dụng từ năm tài chính'), String(YEAR - 1))
    await user.click(within(dialog).getByRole('button', { name: 'Lưu' }))
    expect(await within(dialog).findByText(`Năm ${YEAR - 1} đã có bộ quy định Quy định A (giả lập).`)).toBeInTheDocument()
    await user.clear(within(dialog).getByLabelText('Áp dụng từ năm tài chính'))
    await user.type(within(dialog).getByLabelText('Áp dụng từ năm tài chính'), String(YEAR + 1))
    await user.click(within(dialog).getByRole('button', { name: 'Lưu' }))
    await noDialog()
    expect(lastCall(calls, 'POST', `${BASE}/depreciation/regulations`)?.body).toEqual({
      name: 'Quy định B (giả lập)',
      documentNumber: null,
      effectiveFrom: `${YEAR + 1}-01-01`,
      appliesFromYear: YEAR + 1,
      minCost: 10_000_000,
      minLifeYears: 1,
      transitionMethod: 'RemainingValueOverRemainingYears',
      note: null,
      copyFromId: 'q-1',
    })
    await waitFor(() => expect(router.state.location.search).toContain('bo=q-2'))

    await user.click(screen.getByRole('button', { name: 'Xóa bộ quy định Quy định A (giả lập)' }))
    await user.click(within(await popconfirm('Xóa bộ quy định Quy định A (giả lập)?')).getByRole('button', { name: 'Xóa' }))
    expect(await screen.findByText('Đã xóa bộ quy định.')).toBeInTheDocument()
  })

  it('thẻ Hết hao mòn: lọc tình trạng, nhóm thiết bị, xuất Excel; Dashboard có hai dòng cần chú ý', { timeout: 30_000 }, async () => {
    const user = userEvent.setup()
    const downloads = captureDownloads()
    const { calls } = mockApi({
      ...baseRoutes(financeSession()),
      ...equipmentRoutes,
      ...depreciationRoutes,
      [`GET ${BASE}/depreciation/alerts`]: alerts,
      [`GET ${BASE}/depreciation/alerts/export`]: () => download('tai-san-het-hao-mon.xlsx'),
    })
    renderApp('/thiet-bi/hao-mon?tab=canh-bao')

    expect(await screen.findByText('Đã tính đủ hao mòn, còn dùng')).toBeInTheDocument()
    expect(screen.getByText('Sắp hết thời gian sử dụng')).toBeInTheDocument()
    expect(screen.getByText(`Tính theo số liệu năm ${YEAR}`, { exact: false })).toBeInTheDocument()
    await user.click(screen.getByText('Sắp hết thời gian sử dụng (1)'))
    expect(screen.queryByText('DEMO-PC-02')).not.toBeInTheDocument()
    expect(screen.getByText('DEMO-MIN-01')).toBeInTheDocument()
    await choose(user, document.body, 'Nhóm thiết bị', 'Y tế')
    await waitFor(() => expect(lastCall(calls, 'GET', `${BASE}/depreciation/alerts`)?.search).toBe('?group=Medical'))
    await user.click(screen.getByRole('button', { name: /Xuất Excel/ }))
    await waitFor(() => expect(downloads).toEqual(['tai-san-het-hao-mon.xlsx']))
    expect(lastCall(calls, 'GET', `${BASE}/depreciation/alerts/export`)?.search).toBe('?group=Medical')
  })

  it('phòng quản lý thiết bị chỉ xem: không có nút tính, chốt, nhập, sửa; khoa không có menu và không mở được trang', { timeout: 30_000 }, async () => {
    const user = userEvent.setup()
    mockApi({
      ...baseRoutes(itSession()),
      ...equipmentRoutes,
      ...depreciationRoutes,
      [`GET ${BASE}/depreciation/years/${YEAR}`]: yearData({ canManage: false, estimated: false, period: period(), missingCount: 0 }),
      [`GET ${BASE}/depreciation/balances`]: [balance()],
      [`GET ${BASE}/depreciation/regulations/q-1`]: regulationDetail({ canManage: false }),
    })
    const view = renderApp('/thiet-bi/hao-mon')

    expect(await screen.findByText('Đã tính, chưa chốt')).toBeInTheDocument()
    expect(screen.getByText(/phòng quản lý thiết bị và lãnh đạo xem và xuất file/)).toBeInTheDocument()
    expect(screen.queryByRole('button', { name: /Tính lại/ })).not.toBeInTheDocument()
    expect(screen.queryByRole('button', { name: /Chốt/ })).not.toBeInTheDocument()
    expect(screen.getByRole('button', { name: /Xuất Excel/ })).toBeInTheDocument()

    await user.click(screen.getByRole('tab', { name: 'Nguyên giá, số dư đầu kỳ' }))
    expect(await screen.findByText('DEMO-PC-02')).toBeInTheDocument()
    expect(screen.queryByRole('button', { name: /Nhập từ Excel/ })).not.toBeInTheDocument()
    expect(screen.queryByRole('button', { name: 'Sửa DEMO-PC-02' })).not.toBeInTheDocument()

    await user.click(screen.getByRole('tab', { name: 'Bộ quy định' }))
    expect(await screen.findByText('Danh mục loại tài sản cố định (2)')).toBeInTheDocument()
    expect(screen.queryByRole('button', { name: /Thêm bộ quy định/ })).not.toBeInTheDocument()
    expect(screen.queryByRole('button', { name: /Thêm loại/ })).not.toBeInTheDocument()
    expect(screen.getByText('MM1 · Máy móc, thiết bị văn phòng (giả lập) (5 năm)')).toBeInTheDocument()
    view.unmount()
    vi.restoreAllMocks()

    mockApi({ ...baseRoutes(nurseSession()), ...equipmentRoutes })
    renderApp('/thiet-bi/hao-mon')
    expect(await screen.findByText(/không có quyền/i)).toBeInTheDocument()
    expect(screen.queryByRole('menuitem', { name: 'Hao mòn tài sản' })).not.toBeInTheDocument()
  })

  it('hồ sơ tài sản: Phòng TCKT ghi thay đổi nguyên giá, xóa lần ghi cuối, in thẻ tài sản cố định', { timeout: 40_000 }, async () => {
    const user = userEvent.setup()
    const downloads = captureDownloads()
    const changed = assetDepreciation({
      cost: 14_500_000,
      costChanges: [
        {
          id: 'cc-1',
          changedOn: `${YEAR}-03-10`,
          reason: 'Upgrade',
          amount: 2_000_000,
          costBefore: 12_500_000,
          costAfter: 14_500_000,
          documentNumber: 'BB-01 (giả lập)',
          note: null,
          recordedByName: 'Phòng TCKT Demo',
          recordedAtUtc: `${YEAR}-03-10T02:00:00Z`,
          canDelete: true,
        },
      ],
    })
    let state = assetDepreciation()
    const { calls } = mockApi({
      ...baseRoutes(financeSession()),
      ...equipmentRoutes,
      [`GET ${BASE}/assets/a-1`]: detail({ canEdit: false, canEditConfiguration: false }),
      [`GET ${BASE}/assets/a-1/depreciation`]: () => state,
      [`POST ${BASE}/assets/a-1/cost-changes`]: (call: ApiCall) =>
        (call.body as { amount: number }).amount < 0 ? problem(422, 'Nguyên giá sau thay đổi phải lớn hơn 0.') : (state = changed),
      [`DELETE ${BASE}/assets/a-1/cost-changes/cc-1`]: () => (state = assetDepreciation()),
      [`GET ${BASE}/assets/a-1/depreciation/card`]: () => download('the-tscd-DEMO-PC-02.pdf', 'application/pdf'),
    })
    renderApp('/thiet-bi/tai-san/a-1')

    const card = (await screen.findByText('Hao mòn tài sản', { selector: '.ant-card-head-title' })).closest('.ant-card') as HTMLElement
    expect(await within(card).findByText('Tài sản cố định')).toBeInTheDocument()
    expect(within(card).getByText('5 năm, 20%/năm')).toBeInTheDocument()
    expect(within(card).getByText(`Hao mòn năm ${YEAR}`)).toBeInTheDocument()
    expect(within(card).getByText(`Số dư theo sổ kế toán đến 31/12/${YEAR - 1}`)).toBeInTheDocument()
    expect(within(card).getByText('Ước tính')).toBeInTheDocument()

    await user.click(within(card).getByRole('button', { name: /Ghi thay đổi nguyên giá/ }))
    const dialog = await dialogTitled('Ghi thay đổi nguyên giá: DEMO-PC-02')
    await choose(user, dialog, 'Tăng hay giảm', 'Giảm nguyên giá')
    await user.type(within(dialog).getByLabelText('Số tiền'), '20000000')
    await user.click(within(dialog).getByRole('button', { name: 'Ghi' }))
    expect(await within(dialog).findByText('Nguyên giá sau thay đổi phải lớn hơn 0.')).toBeInTheDocument()
    expect(lastCall(calls, 'POST', `${BASE}/assets/a-1/cost-changes`)?.body).toMatchObject({ amount: -20_000_000, reason: 'Upgrade' })
    await choose(user, dialog, 'Tăng hay giảm', 'Tăng nguyên giá')
    await user.clear(within(dialog).getByLabelText('Số tiền'))
    await user.type(within(dialog).getByLabelText('Số tiền'), '2000000')
    expect(await within(dialog).findByText('Nguyên giá sau thay đổi: 14.500.000 đ')).toBeInTheDocument()
    await user.type(within(dialog).getByLabelText('Số chứng từ, quyết định'), 'BB-01 (giả lập)')
    await user.click(within(dialog).getByRole('button', { name: 'Ghi' }))
    await noDialog()
    expect(lastCall(calls, 'POST', `${BASE}/assets/a-1/cost-changes`)?.body).toEqual({
      changedOn: dayjs().format('YYYY-MM-DD'),
      reason: 'Upgrade',
      amount: 2_000_000,
      documentNumber: 'BB-01 (giả lập)',
      note: null,
    })
    expect(await within(card).findByText('+2.000.000')).toBeInTheDocument()
    expect(within(card).getByText('Nâng cấp, mở rộng')).toBeInTheDocument()

    await user.click(within(card).getByRole('button', { name: /Xóa thay đổi ngày/ }))
    await user.click(within(await popconfirm('Xóa lần thay đổi nguyên giá này?')).getByRole('button', { name: 'Xóa' }))
    await waitFor(() => expect(within(card).queryByText('+2.000.000')).not.toBeInTheDocument())

    await user.click(within(card).getByRole('button', { name: /In thẻ tài sản cố định/ }))
    await waitFor(() => expect(downloads).toEqual(['the-tscd-DEMO-PC-02.pdf']))
  })

  it('hồ sơ tài sản: công cụ, dụng cụ ghi rõ không tính hao mòn; phòng thiết bị chỉ xem; khoa không thấy thẻ', { timeout: 30_000 }, async () => {
    const tool = assetDepreciation({ cost: 6_800_000, classification: 'Tool', current: null, years: [], canManage: false, finance: { ...assetDepreciation().finance, openingAccumulated: null, openingYear: null } })
    const { calls } = mockApi({
      ...baseRoutes(itSession()),
      ...equipmentRoutes,
      [`GET ${BASE}/assets/a-1`]: detail(),
      [`GET ${BASE}/assets/a-1/depreciation`]: tool,
    })
    const view = renderApp('/thiet-bi/tai-san/a-1')

    const card = (await screen.findByText('Hao mòn tài sản', { selector: '.ant-card-head-title' })).closest('.ant-card') as HTMLElement
    expect(await within(card).findByText('Công cụ, dụng cụ')).toBeInTheDocument()
    expect(within(card).getByText(/Thiết bị dưới tiêu chuẩn tài sản cố định/)).toBeInTheDocument()
    expect(within(card).queryByRole('button', { name: /In thẻ tài sản cố định/ })).not.toBeInTheDocument()
    expect(within(card).queryByRole('button', { name: /Sửa thông tin kế toán/ })).not.toBeInTheDocument()
    expect(calls.some((c) => c.path === `${BASE}/assets/a-1/depreciation`)).toBe(true)
    view.unmount()
    vi.restoreAllMocks()

    const nurse = mockApi({ ...baseRoutes(nurseSession()), ...equipmentRoutes, [`GET ${BASE}/assets/a-1`]: detail({ canEdit: false, canEditConfiguration: false }) })
    renderApp('/thiet-bi/tai-san/a-1')
    expect(await screen.findByText('Thông tin tài sản')).toBeInTheDocument()
    expect(screen.queryByText('Hao mòn tài sản')).not.toBeInTheDocument()
    expect(nurse.calls.some((c) => c.path.endsWith('/depreciation'))).toBe(false)
  })
})
