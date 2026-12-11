import { screen, waitFor, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { describe, expect, it } from 'vitest'
import { buildEmrFolderTree, type EmrCatalog, type EmrFolder, type TemplateEmrMapping } from '../../api/emr'
import { Permissions } from '../../auth/permissions'
import { baseRoutes, session } from '../../test/fixtures'
import { json, mockApi, noContent, problem } from '../../test/mockApi'
import { renderApp } from '../../test/renderApp'

// Danh mục EMR giả lập (quyết định 101).
const manager = () => session({ permissions: [Permissions.TemplatesRead, Permissions.TemplatesManage] })
const reader = () => session({ permissions: [Permissions.TemplatesRead] })

const folder = (id: string, name: string, parentId: string | null, groupName: string | null = null, sortOrder: number | null = null): EmrFolder => ({
  id,
  name,
  groupName,
  parentId,
  level: null,
  sortOrder,
})

const catalog: EmrCatalog = {
  documentTypes: [
    { id: '14', code: 'DEMO', name: 'Phiếu mẫu (giả lập)' },
    { id: '7', code: 'PCD', name: 'Phiếu cam đoan (giả lập)' },
  ],
  folders: [folder('40', 'Hồ sơ ngoại trú (giả lập)', null), folder('43', 'Phiếu đồng thuận (giả lập)', '40', 'PK')],
}

const mappings = (): TemplateEmrMapping[] => [
  {
    templateId: 't-1',
    templateCode: 'PT-01',
    templateName: 'Phiếu thử nghiệm',
    templateIsActive: true,
    target: {
      documentTypeId: '14',
      documentTypeCode: 'DEMO',
      documentTypeName: 'Phiếu mẫu (giả lập)',
      folderId: '43',
      folderName: 'Phiếu đồng thuận (giả lập)',
      folderGroupName: 'PK',
      updatedAtUtc: '2026-12-10T02:00:00Z',
    },
  },
  { templateId: 't-2', templateCode: 'PT-02', templateName: 'Phiếu chưa chọn', templateIsActive: true, target: null },
  { templateId: 't-3', templateCode: 'PT-03', templateName: 'Phiếu cũ', templateIsActive: false, target: null },
]

describe('Lưu trữ EMR theo mẫu phiếu (quyết định 101)', () => {
  it('liệt kê nơi lưu đã chọn, báo số mẫu đang dùng chưa chọn; người chỉ xem không có nút sửa', async () => {
    mockApi({ ...baseRoutes(reader()), 'GET /api/v1/emr/template-mappings': mappings() })
    renderApp('/mau-phieu/luu-tru-emr')

    const row = (await screen.findByText('PT-01')).closest('tr') as HTMLElement
    expect(within(row).getByText('DEMO')).toBeInTheDocument()
    expect(within(row).getByText('Phiếu đồng thuận (giả lập) (PK)')).toBeInTheDocument()
    expect(screen.getByText('1 mẫu đang dùng chưa chọn nơi lưu EMR.')).toBeInTheDocument()
    expect(within(screen.getByText('PT-03').closest('tr') as HTMLElement).getByText('Ngừng sử dụng')).toBeInTheDocument()
    expect(screen.queryByRole('button', { name: /Chọn nơi lưu|Đổi/ })).not.toBeInTheDocument()
  })

  it('chọn loại tài liệu và nút cây lấy từ HIS rồi lưu', async () => {
    const user = userEvent.setup()
    const { calls } = mockApi({
      ...baseRoutes(manager()),
      'GET /api/v1/emr/template-mappings': mappings(),
      'GET /api/v1/emr/catalog': catalog,
      'PUT /api/v1/emr/template-mappings/t-2': () => json(mappings()[1]),
    })
    renderApp('/mau-phieu/luu-tru-emr')

    const row = (await screen.findByText('PT-02')).closest('tr') as HTMLElement
    await user.click(within(row).getByRole('button', { name: 'Chọn nơi lưu' }))
    const dialog = await screen.findByRole('dialog')
    await user.click(within(dialog).getByRole('button', { name: 'Lưu' }))
    expect(await within(dialog).findByText('Vui lòng chọn loại tài liệu.')).toBeInTheDocument()
    expect(within(dialog).getByText('Vui lòng chọn nút cây.')).toBeInTheDocument()

    await user.click(within(dialog).getByLabelText('Loại tài liệu EMR'))
    await user.click(await screen.findByText('PCD – Phiếu cam đoan (giả lập)'))
    await user.click(within(dialog).getByLabelText('Nút cây thư mục EMR'))
    await user.click(await screen.findByTitle('Phiếu đồng thuận (giả lập) (PK)'))
    await user.click(within(dialog).getByRole('button', { name: 'Lưu' }))

    await waitFor(() => expect(calls.some((c) => c.method === 'PUT')).toBe(true))
    expect(calls.find((c) => c.method === 'PUT')?.body).toEqual({ documentTypeId: '7', folderId: '43' })
    expect(await screen.findByText('Đã lưu nơi lưu EMR của mẫu PT-02.')).toBeInTheDocument()
  })

  it('HIS không trả lời: báo lỗi trong hộp chọn, không cho lưu', async () => {
    const user = userEvent.setup()
    mockApi({
      ...baseRoutes(manager()),
      'GET /api/v1/emr/template-mappings': mappings(),
      'GET /api/v1/emr/catalog': () => problem(422, 'Không lấy được danh mục EMR từ HIS. Thử lại sau.', { code: 'emr.unavailable' }),
    })
    renderApp('/mau-phieu/luu-tru-emr')

    await user.click(within((await screen.findByText('PT-01')).closest('tr') as HTMLElement).getByRole('button', { name: 'Đổi' }))
    const dialog = await screen.findByRole('dialog')
    expect(await within(dialog).findByText('Không lấy được danh mục EMR từ HIS. Thử lại sau.')).toBeInTheDocument()
    expect(within(dialog).getByRole('button', { name: 'Lưu' })).toBeDisabled()
  })

  it('bỏ nơi lưu sau khi xác nhận', async () => {
    const user = userEvent.setup()
    const { calls } = mockApi({
      ...baseRoutes(manager()),
      'GET /api/v1/emr/template-mappings': mappings(),
      'DELETE /api/v1/emr/template-mappings/t-1': () => noContent(),
    })
    renderApp('/mau-phieu/luu-tru-emr')

    await user.click(within((await screen.findByText('PT-01')).closest('tr') as HTMLElement).getByRole('button', { name: 'Bỏ' }))
    const confirm = (await screen.findByText('Bỏ nơi lưu EMR của mẫu PT-01?')).closest('.ant-popover') as HTMLElement
    await user.click(within(confirm).getByRole('button', { name: 'Bỏ' }))
    await waitFor(() => expect(calls.some((c) => c.method === 'DELETE' && c.path.endsWith('/t-1'))).toBe(true))
    expect(await screen.findByText('Đã bỏ nơi lưu EMR của mẫu phiếu.')).toBeInTheDocument()
  })

  it('trang Mẫu phiếu chỉ có nút Lưu trữ EMR khi đã kết nối API thông tin người bệnh', async () => {
    mockApi({
      ...baseRoutes(reader()),
      'GET /api/v1/features': { his: false, smartCa: false, patientSource: true, departmentsFromHis: false },
      'GET /api/v1/consent-templates': [],
    })
    const { router } = renderApp('/mau-phieu')
    await userEvent.setup().click(await screen.findByRole('button', { name: /Lưu trữ EMR/ }))
    await waitFor(() => expect(router.state.location.pathname).toBe('/mau-phieu/luu-tru-emr'))
  })

  it('không có nút Lưu trữ EMR khi chưa kết nối', async () => {
    mockApi({ ...baseRoutes(reader()), 'GET /api/v1/consent-templates': [] })
    renderApp('/mau-phieu')
    expect(await screen.findByText('Chưa có mẫu phiếu.')).toBeInTheDocument()
    expect(screen.queryByRole('button', { name: /Lưu trữ EMR/ })).not.toBeInTheDocument()
  })
})

describe('buildEmrFolderTree', () => {
  it('dựng cây theo nút cha, xếp theo thứ tự; nút mất cha và vòng lặp lên gốc, mỗi nút một lần', () => {
    const tree = buildEmrFolderTree([
      folder('2', 'B', '1', null, 2),
      folder('1', 'Gốc', null),
      folder('3', 'A', '1', 'G', 1),
      folder('4', 'Mồ côi', '99'),
      folder('5', 'Vòng 1', '6'),
      folder('6', 'Vòng 2', '5'),
      folder('7', 'Tự trỏ', '7'),
    ])
    const flat = (nodes: ReturnType<typeof buildEmrFolderTree>): string[] => nodes.flatMap((n) => [n.value, ...flat(n.children)])

    expect(tree.find((n) => n.value === '1')?.children.map((c) => c.title)).toEqual(['A (G)', 'B'])
    expect(tree.map((n) => n.value)).toEqual(expect.arrayContaining(['1', '4', '7']))
    expect(flat(tree).sort()).toEqual(['1', '2', '3', '4', '5', '6', '7'])
  })
})
