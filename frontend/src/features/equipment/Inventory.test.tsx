import { screen, waitFor, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { afterEach, describe, expect, it, vi } from 'vitest'
import type { InventoryAudit, InventoryAuditListItem, InventoryLine } from '../../api/equipmentInventory'
import { choose, dialogTitled, equipmentRoutes, expectTableFitsLaptop, itSession, lastCall, technicianSession } from '../../test/equipmentFixtures'
import { baseRoutes } from '../../test/fixtures'
import { mockApi, problem, type ApiCall } from '../../test/mockApi'
import { renderApp } from '../../test/renderApp'
import { formatDateTime } from '../../utils/format'

// Dữ liệu giả lập cho test (không phải dữ liệu thật).
const line = (overrides: Partial<InventoryLine> = {}): InventoryLine => ({
  id: 'l-1',
  assetId: 'a-1',
  code: 'DEMO-PC-02',
  name: 'Máy tính điều dưỡng (giả lập)',
  listed: true,
  bookDepartmentId: 'd-noi',
  bookDepartmentName: 'Khoa Nội tổng hợp',
  bookLocation: 'Phòng điều dưỡng',
  bookStatus: 'InUse',
  found: false,
  foundDepartmentId: null,
  foundDepartmentName: null,
  condition: null,
  needsRelabel: false,
  note: null,
  foundAtUtc: null,
  foundByName: null,
  result: 'Pending',
  wrongLocation: false,
  wrongCondition: false,
  ...overrides,
})

const pcLine = line()
const printerLine = line({ id: 'l-2', assetId: 'a-2', code: 'MIN-NOI-01', name: 'Máy in hành chính (giả lập)', bookLocation: null })

const audit = (overrides: Partial<InventoryAudit> = {}): InventoryAudit => ({
  id: 'k-1',
  name: 'Kiểm kê cuối năm 2026',
  scopeLabel: 'Khoa Nội tổng hợp',
  note: null,
  status: 'Open',
  createdAtUtc: '2026-12-01T01:00:00Z',
  createdByName: 'Phòng CNTT Demo',
  closedAtUtc: null,
  closedByName: null,
  results: { Pending: 2, Matched: 0, Missing: 0, Extra: 0, WrongLocation: 0, WrongCondition: 0 },
  needsRelabel: 0,
  progress: [{ key: 'd-noi', label: 'Khoa Nội tổng hợp', listed: 2, found: 0 }],
  lines: [printerLine, pcLine],
  actions: { scan: true, close: false },
  ...overrides,
})

const found = (base: InventoryLine, overrides: Partial<InventoryLine>): InventoryLine => ({
  ...base,
  found: true,
  foundAtUtc: '2026-12-01T02:00:00Z',
  foundByName: 'Kỹ thuật viên CNTT Demo',
  condition: 'Good',
  foundDepartmentId: base.bookDepartmentId,
  foundDepartmentName: base.bookDepartmentName,
  result: 'Matched',
  ...overrides,
})

describe('Kiểm kê thiết bị CNTT', () => {
  afterEach(() => {
    vi.restoreAllMocks()
  })

  it('Phòng CNTT lập đợt theo khoa và kho, mở đợt vừa lập', { timeout: 30_000 }, async () => {
    const user = userEvent.setup()
    const list: InventoryAuditListItem[] = []
    const { calls } = mockApi({
      ...baseRoutes(itSession()),
      ...equipmentRoutes,
      'GET /api/v1/equipment/inventories': () => list,
      'POST /api/v1/equipment/inventories': audit({ actions: { scan: true, close: true } }),
      'GET /api/v1/equipment/inventories/k-1': audit({ actions: { scan: true, close: true } }),
    })
    renderApp('/thiet-bi/kiem-ke')

    expect(await screen.findByText('Chưa có đợt kiểm kê.')).toBeInTheDocument()
    await user.click(screen.getByRole('button', { name: /Lập đợt kiểm kê/ }))
    const dialog = await dialogTitled('Lập đợt kiểm kê')
    expect(within(dialog).getByText(/Phạm vi: toàn viện/)).toBeInTheDocument()
    await user.click(within(dialog).getByRole('button', { name: 'Lập đợt' }))
    expect(await within(dialog).findByText('Nhập tên đợt kiểm kê.')).toBeInTheDocument()

    await user.type(within(dialog).getByLabelText('Tên đợt'), 'Kiểm kê cuối năm 2026')
    await choose(user, dialog, 'Khoa', 'Khoa Nội tổng hợp')
    await user.click(within(dialog).getByText('Gồm kho thiết bị'))
    expect(within(dialog).getByText(/Phạm vi: các khoa đã chọn và kho thiết bị/)).toBeInTheDocument()
    await user.click(within(dialog).getByRole('button', { name: 'Lập đợt' }))

    await waitFor(() =>
      expect(lastCall(calls, 'POST', '/api/v1/equipment/inventories')?.body).toEqual({
        name: 'Kiểm kê cuối năm 2026',
        departmentIds: ['d-noi'],
        includeWarehouse: true,
        note: null,
      }),
    )
    expect(await screen.findByRole('heading', { name: 'Kiểm kê cuối năm 2026' })).toBeInTheDocument()
    expect(screen.getByText('Đã lập đợt kiểm kê: 2 tài sản trên sổ.')).toBeInTheDocument()
  })

  it('danh sách đợt: đang kiểm kê, đã khóa sổ (giờ khóa ghi dưới nhãn); bảng vừa màn hình 1366 px', { timeout: 30_000 }, async () => {
    const listItem = (overrides: Partial<InventoryAuditListItem>): InventoryAuditListItem => ({
      id: 'k-1',
      name: 'Kiểm kê cuối năm 2026',
      scopeLabel: 'Toàn viện (mọi khoa và kho thiết bị)',
      status: 'Open',
      createdAtUtc: '2026-12-01T01:00:00Z',
      createdByName: 'Phòng CNTT Demo',
      closedAtUtc: null,
      listed: 2,
      found: 1,
      extra: 0,
      ...overrides,
    })
    mockApi({
      ...baseRoutes(itSession()),
      ...equipmentRoutes,
      'GET /api/v1/equipment/inventories': [
        listItem({}),
        listItem({ id: 'k-0', name: 'Kiểm kê giữa năm 2026', status: 'Closed', closedAtUtc: '2026-06-30T09:00:00Z', found: 2 }),
      ],
    })
    renderApp('/thiet-bi/kiem-ke')

    const openRow = (await screen.findByRole('link', { name: 'Kiểm kê cuối năm 2026' })).closest('tr') as HTMLElement
    expect(within(openRow).getByText('Đang kiểm kê')).toBeInTheDocument()
    // Nhãn không xuống dòng nên giờ khóa sổ ghi dưới nhãn, không nằm trong nhãn (quyết định 77).
    const closedRow = screen.getByRole('link', { name: 'Kiểm kê giữa năm 2026' }).closest('tr') as HTMLElement
    expect(within(closedRow).getByText('Đã khóa sổ')).toBeInTheDocument()
    expect(within(closedRow).getByText(formatDateTime('2026-06-30T09:00:00Z'))).toBeInTheDocument()
    expectTableFitsLaptop(closedRow)
  })

  it('kỹ thuật viên quét tem: khớp, sai vị trí (nơi thấy, tình trạng giữ lại), mã lạ thì ghi tài sản thừa', { timeout: 30_000 }, async () => {
    const user = userEvent.setup()
    const { calls } = mockApi({
      ...baseRoutes(technicianSession()),
      ...equipmentRoutes,
      'GET /api/v1/equipment/inventories/k-1': audit(),
      'POST /api/v1/equipment/inventories/k-1/scan': (call: ApiCall) => {
        const code = (call.body as { code: string }).code
        if (code === 'DEMO-PC-02') {
          return { line: found(pcLine, {}), again: false }
        }
        if (code === 'MIN-NOI-01') {
          return {
            line: found(printerLine, {
              foundDepartmentId: 'd-kkb',
              foundDepartmentName: 'Khoa Khám bệnh',
              condition: 'Broken',
              needsRelabel: true,
              result: 'WrongLocation',
              wrongLocation: true,
            }),
            again: false,
          }
        }
        return problem(404, `Không có tài sản mã ${code} trong phần mềm: ghi là tài sản thừa chưa có hồ sơ.`, { code: 'equipment.inventory_unknown_code' })
      },
      'POST /api/v1/equipment/inventories/k-1/unknown': (call: ApiCall) => ({
        line: line({
          id: 'l-3',
          assetId: null,
          code: (call.body as { code: string }).code,
          name: (call.body as { description: string }).description,
          listed: false,
          bookDepartmentId: null,
          bookDepartmentName: null,
          bookStatus: null,
          found: true,
          foundDepartmentName: 'Kho thiết bị',
          condition: 'Unused',
          result: 'Extra',
        }),
        again: false,
      }),
    })
    renderApp('/thiet-bi/kiem-ke/k-1')

    const input = await screen.findByLabelText('Mã tài sản')
    expectTableFitsLaptop(screen.getByRole('link', { name: 'MIN-NOI-01' }))
    await user.type(input, 'https://pm.example/thiet-bi/ma?ma=demo-pc-02{Enter}')
    await waitFor(() =>
      expect(lastCall(calls, 'POST', '/api/v1/equipment/inventories/k-1/scan')?.body).toEqual({
        code: 'DEMO-PC-02',
        foundDepartmentId: null,
        foundInWarehouse: false,
        condition: 'Good',
        needsRelabel: false,
        note: null,
      }),
    )
    expect(await screen.findByText('DEMO-PC-02 · Máy tính điều dưỡng (giả lập): khớp sổ sách.')).toBeInTheDocument()
    // Ô Đã kiểm và bảng tiến độ theo khoa đều tính lại ngay sau lần quét.
    expect(screen.getAllByText('1/2')).toHaveLength(2)
    expect(input).toHaveValue('')

    await choose(user, document.body, 'Nơi thấy', 'Khoa Khám bệnh')
    await user.click(within(screen.getByLabelText('Tình trạng')).getByText('Hỏng'))
    await user.click(screen.getByRole('checkbox', { name: 'Cần in lại tem' }))
    await user.type(input, 'MIN-NOI-01{Enter}')
    await waitFor(() =>
      expect(lastCall(calls, 'POST', '/api/v1/equipment/inventories/k-1/scan')?.body).toEqual({
        code: 'MIN-NOI-01',
        foundDepartmentId: 'd-kkb',
        foundInWarehouse: false,
        condition: 'Broken',
        needsRelabel: true,
        note: null,
      }),
    )
    expect(await screen.findByText('MIN-NOI-01 · Máy in hành chính (giả lập): thấy tại Khoa Khám bệnh, sổ ghi Khoa Nội tổng hợp.')).toBeInTheDocument()
    // Cần in lại tem bỏ chọn sau mỗi lần quét; nơi thấy, tình trạng giữ nguyên.
    expect(screen.getByRole('checkbox', { name: 'Cần in lại tem' })).not.toBeChecked()
    expect(screen.getAllByText('2/2')).toHaveLength(2)

    expect(screen.getByText('Sai vị trí', { selector: '.ant-segmented-item-label' }).closest('.ant-segmented')).toHaveClass('equipment-views')
    await user.click(screen.getByText('Sai vị trí', { selector: '.ant-segmented-item-label' }))
    const table = screen.getByRole('link', { name: 'MIN-NOI-01' }).closest('table') as HTMLElement
    expect(within(table).queryByRole('link', { name: 'DEMO-PC-02' })).not.toBeInTheDocument()
    expect(within(table).getByText('Cần in lại tem')).toBeInTheDocument()

    await user.type(input, 'khong-co{Enter}')
    expect(await screen.findByText('Không có tài sản mã KHONG-CO trong phần mềm: ghi là tài sản thừa chưa có hồ sơ.')).toBeInTheDocument()
    await user.click(screen.getByRole('button', { name: 'Ghi tài sản thừa' }))
    const dialog = await dialogTitled('Ghi tài sản thừa chưa có hồ sơ')
    expect(within(dialog).getByLabelText('Mã trên tem (nếu còn đọc được)')).toHaveValue('KHONG-CO')
    await user.type(within(dialog).getByLabelText('Mô tả tài sản'), 'Máy in cũ (giả lập)')
    // Ô Nơi thấy của khung quét cũng có mục Kho thiết bị: chọn mục trong danh sách vừa mở của hộp thoại.
    await user.click(within(dialog).getByLabelText('Nơi thấy'))
    await user.click((await screen.findAllByTitle('Kho thiết bị')).at(-1) as HTMLElement)
    await user.click(within(dialog).getByText('Không sử dụng'))
    await user.click(within(dialog).getByRole('button', { name: 'Ghi' }))
    await waitFor(() =>
      expect(lastCall(calls, 'POST', '/api/v1/equipment/inventories/k-1/unknown')?.body).toEqual({
        code: 'KHONG-CO',
        description: 'Máy in cũ (giả lập)',
        foundDepartmentId: null,
        foundInWarehouse: true,
        condition: 'Unused',
        note: null,
      }),
    )
    expect(await screen.findByText('KHONG-CO · Máy in cũ (giả lập): không có trong danh sách của đợt (sổ ghi —).')).toBeInTheDocument()
  })

  it('Phòng CNTT khóa sổ: chưa kiểm thành thiếu, hết quét', { timeout: 30_000 }, async () => {
    const user = userEvent.setup()
    const closed = audit({
      status: 'Closed',
      closedAtUtc: '2026-12-02T09:00:00Z',
      closedByName: 'Phòng CNTT Demo',
      results: { Pending: 0, Matched: 1, Missing: 1, Extra: 0, WrongLocation: 0, WrongCondition: 0 },
      progress: [{ key: 'd-noi', label: 'Khoa Nội tổng hợp', listed: 2, found: 1 }],
      lines: [{ ...printerLine, result: 'Missing' }, found(pcLine, {})],
      actions: { scan: false, close: false },
    })
    const { calls } = mockApi({
      ...baseRoutes(itSession()),
      ...equipmentRoutes,
      'GET /api/v1/equipment/inventories/k-1': audit({ actions: { scan: true, close: true } }),
      'POST /api/v1/equipment/inventories/k-1/close': closed,
    })
    renderApp('/thiet-bi/kiem-ke/k-1')

    await user.click(await screen.findByRole('button', { name: 'Khóa sổ' }))
    expect(await screen.findByText(/Tài sản chưa kiểm \(2\) sẽ tính là thiếu/)).toBeInTheDocument()
    await user.click(screen.getAllByRole('button', { name: 'Khóa sổ' }).at(-1) as HTMLElement)

    await waitFor(() => expect(lastCall(calls, 'POST', '/api/v1/equipment/inventories/k-1/close')).toBeDefined())
    expect(await screen.findByText(/Đợt đã khóa sổ/)).toBeInTheDocument()
    expect(screen.queryByLabelText('Mã tài sản')).not.toBeInTheDocument()
    expect(screen.queryByRole('button', { name: 'Khóa sổ' })).not.toBeInTheDocument()
    expect(screen.getByText('Thiếu', { selector: '.ant-tag' })).toBeInTheDocument()
  })

  it('biên bản kiểm kê: tổng hợp, danh sách theo khoa trên sổ, chỗ ký; in', { timeout: 30_000 }, async () => {
    const user = userEvent.setup()
    vi.spyOn(window, 'print').mockImplementation(() => undefined)
    mockApi({
      ...baseRoutes(technicianSession()),
      ...equipmentRoutes,
      'GET /api/v1/equipment/inventories/k-1': audit({
        lines: [
          found(printerLine, { foundDepartmentName: 'Khoa Khám bệnh', result: 'WrongLocation', needsRelabel: true }),
          pcLine,
          line({ id: 'l-3', assetId: null, code: null, name: 'Máy in cũ (giả lập)', listed: false, bookDepartmentId: null, bookDepartmentName: null, found: true, result: 'Extra' }),
        ],
        results: { Pending: 1, Matched: 0, Missing: 0, Extra: 1, WrongLocation: 1, WrongCondition: 0 },
        needsRelabel: 1,
      }),
    })
    renderApp('/thiet-bi/kiem-ke/k-1/bien-ban')

    expect(await screen.findByRole('heading', { name: 'BIÊN BẢN KIỂM KÊ THIẾT BỊ CÔNG NGHỆ THÔNG TIN' })).toBeInTheDocument()
    expect(screen.getByText(/Đợt chưa khóa sổ: số liệu tạm tính/)).toBeInTheDocument()
    const summary = screen.getByRole('table', { name: 'Tổng hợp' })
    expect(within(summary).getByText('Chưa kiểm')).toBeInTheDocument()
    expect(screen.getByRole('heading', { name: 'Khoa Nội tổng hợp' })).toBeInTheDocument()
    expect(screen.getByRole('heading', { name: 'Tài sản thừa (ngoài danh sách của đợt)' })).toBeInTheDocument()
    // Tiêu đề cột tổng hợp và ghi chú của dòng máy in.
    expect(screen.getAllByText('Cần in lại tem')).toHaveLength(2)
    expect(screen.getByText('Đại diện khoa')).toBeInTheDocument()
    await user.click(screen.getByRole('button', { name: /In biên bản/ }))
    expect(window.print).toHaveBeenCalled()
  })
})
