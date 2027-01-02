import { fireEvent, screen, waitFor, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { describe, expect, it } from 'vitest'
import type { EmrTemplatePlace } from '../../api/emr'
import { Permissions } from '../../auth/permissions'
import { baseRoutes, session } from '../../test/fixtures'
import { mockApi, problem, type ApiCall } from '../../test/mockApi'
import { renderApp } from '../../test/renderApp'

// Dữ liệu giả lập cho test (không phải dữ liệu thật).
const place = {
  documentTypeId: '14',
  documentTypeCode: 'PGL',
  documentTypeName: 'Phiếu mẫu (giả lập)',
  folderId: '44',
  folderName: 'Phiếu khám (giả lập)',
  folderInpatient: false,
  updatedAtUtc: '2026-12-30T01:00:00Z',
}
const catalog = {
  documentTypes: [
    { id: '14', code: 'PGL', name: 'Phiếu mẫu (giả lập)' },
    { id: '15', code: 'PND', name: 'Phiếu nhận định (giả lập)' },
  ],
  folders: [
    { id: '43', name: 'Hồ sơ ngoại trú (giả lập)', groupName: 'G1', parentId: '1', inpatient: false },
    { id: '44', name: 'Phiếu khám (giả lập)', groupName: null, parentId: '43', inpatient: false },
    { id: '45', name: 'Phiếu điều dưỡng (giả lập)', groupName: null, parentId: '43', inpatient: false },
    { id: '60', name: 'Bệnh án nội trú (giả lập)', groupName: 'G2', parentId: null, inpatient: true },
    { id: '61', name: 'Giấy cam kết (giả lập)', groupName: null, parentId: '60', inpatient: true },
  ],
  inpatientProblem: null as string | null,
}
/** Mẫu chỉ được nằm ở nhánh nội trú mà nơi lưu chọn từ trước ở nhánh ngoại trú. */
const admission: EmrTemplatePlace = {
  kind: 'ConsentForm',
  templateCode: 'NV-01',
  templateName: 'Giấy nhập viện (giả lập)',
  isActive: true,
  inpatient: true,
  place,
}
const notLinked = { target: 'Test', linked: false, employeeId: null, employeeName: null, linkedAtUtc: null }
const linked = { target: 'Test', linked: true, employeeId: '701', employeeName: 'Nhân viên mẫu (giả lập)', linkedAtUtc: '2026-12-30T01:00:00Z' }

const setup = (extra: Parameters<typeof mockApi>[0] = {}) => {
  let places: EmrTemplatePlace[] = [
    { kind: 'ConsentForm', templateCode: 'CK-01', templateName: 'Phiếu đăng ký (giả lập)', isActive: true, inpatient: null, place },
    { kind: 'Assessment', templateCode: 'ND-01', templateName: 'Phiếu nhận định (giả lập)', isActive: true, inpatient: false, place: null },
    { kind: 'ConsentForm', templateCode: 'CK-CU', templateName: 'Mẫu cũ (giả lập)', isActive: false, inpatient: null, place: null },
  ]
  let account: object = linked
  return mockApi({
    ...baseRoutes(session({ permissions: [Permissions.TemplatesRead, Permissions.TemplatesManage] })),
    'GET /api/v1/features': { his: false, smartCa: false, patientSource: false, departmentsFromHis: false, emrFiling: true },
    'GET /api/v1/consent-templates': [],
    'GET /api/v1/emr/account-link': () => account,
    'POST /api/v1/emr/account-link': () => (account = linked),
    'DELETE /api/v1/emr/account-link': () => (account = notLinked),
    'GET /api/v1/emr/places': () => places,
    'GET /api/v1/emr/catalog': catalog,
    'PUT /api/v1/emr/places': (call: ApiCall) => {
      const body = call.body as { templateCode: string }
      const saved = { ...place, documentTypeCode: 'PND', folderId: '45', folderName: 'Phiếu điều dưỡng (giả lập)' }
      places = places.map((p) => (p.templateCode === body.templateCode ? { ...p, place: saved } : p))
      return places[1]
    },
    ...extra,
  })
}

/** Mở hộp chọn nơi lưu của một mẫu, kèm cách đọc và chọn ở từng ô. */
const openPlace = async (templateCode: string) => {
  const user = userEvent.setup()
  await screen.findByText(/Đã lấy/)
  await user.click(await screen.findByRole('button', { name: `Chọn nơi lưu của mẫu ${templateCode}` }))
  const dialog = await screen.findByRole('dialog', { name: `Nơi lưu trên HIS: ${templateCode}` })
  const open = async (label: string) => {
    await user.click(within(dialog).getByRole('combobox', { name: label }))
    // jsdom không chạy hiệu ứng đóng nên danh sách của ô trước còn nằm lại, không nhận chuột.
    return waitFor(() => {
      const lists = [...document.querySelectorAll<HTMLElement>('.ant-select-dropdown')].filter((list) => list.style.pointerEvents !== 'none')
      expect(lists).toHaveLength(1)
      return lists[0]
    })
  }
  return {
    user,
    dialog,
    names: async (label: string) => within(await open(label)).getAllByTitle(/giả lập/).map((node) => node.title.replaceAll(' (giả lập)', '')),
    pick: async (label: string, title: string) => user.click(within(await open(label)).getByTitle(title)),
  }
}

const card = async (title: string) => (await screen.findByText(title)).closest<HTMLElement>('.ant-card')!

describe('Nơi lưu trên HIS (quyết định 196, 201, 205, 207, 208)', () => {
  it('mở từ trang Mẫu phiếu: xác thực với HIS trước, rồi mới lấy danh mục và chọn vị trí trên cây bệnh án', async () => {
    let account: object = notLinked
    const { calls } = setup({
      'GET /api/v1/emr/account-link': () => account,
      'POST /api/v1/emr/account-link': () => (account = linked),
    })
    renderApp('/mau-phieu')
    const user = userEvent.setup()

    await user.click(await screen.findByRole('link', { name: /Nơi lưu trên HIS/ }))
    // Chưa xác thực: xem được nơi đã chọn, chưa gọi HIS lấy danh mục, chưa chọn được.
    expect(await screen.findByText('PGL – Phiếu mẫu (giả lập)')).toBeInTheDocument()
    expect(screen.getByText('Ngoại trú › Phiếu khám (giả lập)')).toBeInTheDocument()
    // Mẫu ngừng sử dụng không tính là thiếu.
    expect(screen.getByText('1 mẫu đang dùng chưa có nơi lưu dùng được: phiếu của các mẫu này chưa đẩy lên HIS được.')).toBeInTheDocument()
    expect(within(await card('2. Lấy danh mục từ HIS')).getByText(/Xác thực với HIS xong/)).toBeInTheDocument()
    expect(screen.getByRole('button', { name: 'Chọn nơi lưu của mẫu ND-01' })).toBeDisabled()
    expect(calls.some((c) => c.path === '/api/v1/emr/catalog')).toBe(false)

    await user.click(within(await card('1. Xác thực với HIS')).getByRole('button', { name: 'Liên kết tài khoản HIS' }))
    const login = await screen.findByRole('dialog', { name: 'Liên kết tài khoản HIS' })
    await user.type(within(login).getByLabelText('Tài khoản HIS'), 'nv_demo')
    await user.type(within(login).getByLabelText('Mật khẩu HIS'), 'mat-khau-gia-lap')
    await user.click(within(login).getByRole('button', { name: 'Liên kết' }))

    // Xác thực xong thì danh mục tự tải, không phải bấm gì thêm.
    expect(await screen.findByText('Nhân viên mẫu (giả lập)')).toBeInTheDocument()
    await waitFor(async () =>
      expect(await card('2. Lấy danh mục từ HIS')).toHaveTextContent(
        /Đã lấy 2 loại tài liệu, 2 vị trí ngoại trú và 1 vị trí nội trú trên cây bệnh án \(lúc \d\d:\d\d\)/,
      ),
    )
    // Nơi đã chọn hiện cả đường trên cây, kèm nhóm của HIS.
    expect(screen.getByText('Ngoại trú › Hồ sơ ngoại trú (giả lập) (G1) › Phiếu khám (giả lập)')).toBeInTheDocument()

    await user.click(screen.getByRole('button', { name: 'Chọn nơi lưu của mẫu ND-01' }))
    const dialog = await screen.findByRole('dialog', { name: 'Nơi lưu trên HIS: ND-01' })
    await user.click(within(dialog).getByRole('combobox', { name: 'Loại tài liệu' }))
    await user.click(await screen.findByTitle('PND – Phiếu nhận định (giả lập)'))
    // Mẫu chỉ nằm ở ngoại trú, mà nhánh này có một nhóm hồ sơ: điền sẵn nhóm đó, chỉ hiện vị trí bên trong.
    expect(within(dialog).getByText('Hồ sơ ngoại trú (giả lập) (G1)')).toBeInTheDocument()
    const field = within(dialog).getByRole('combobox', { name: 'Vị trí trên cây bệnh án ngoại trú' })
    await user.click(field)
    const tree = await screen.findByRole('tree')
    expect(within(tree).queryByTitle(/ội trú|Hồ sơ ngoại trú/)).not.toBeInTheDocument()
    expect(within(tree).getByTitle('Phiếu khám (giả lập)')).toBeInTheDocument()
    await user.type(field, 'điều dưỡng')
    await waitFor(() => expect(within(tree).queryByTitle('Phiếu khám (giả lập)')).not.toBeInTheDocument())
    // Xóa chữ tìm thì cây vẫn mở hết các nhánh.
    await user.clear(field)
    expect(await within(tree).findByTitle('Phiếu khám (giả lập)')).toBeInTheDocument()
    await user.click(within(tree).getByTitle('Phiếu điều dưỡng (giả lập)'))
    // Dưới ô có cả đường trên cây để kiểm tra trước khi lưu.
    expect(await within(dialog).findByText('Ngoại trú › Hồ sơ ngoại trú (giả lập) (G1) › Phiếu điều dưỡng (giả lập)')).toBeInTheDocument()
    await user.click(within(dialog).getByRole('button', { name: 'Lưu' }))

    await waitFor(() =>
      expect(calls.find((c) => c.method === 'PUT')?.body).toEqual({ kind: 'Assessment', templateCode: 'ND-01', documentTypeId: '15', folderId: '45' }),
    )
    await waitFor(() => expect(screen.queryByText(/chưa có nơi lưu dùng được/)).not.toBeInTheDocument())
  })

  it('mẫu chọn được cả hai nhánh: chọn nhóm hồ sơ của nhánh nào thì vị trí ở nhánh đó; bấm tên nhánh không chọn gì', async () => {
    const { calls } = setup()
    renderApp('/mau-phieu/noi-luu-tren-his')
    const user = userEvent.setup()

    await screen.findByText(/Đã lấy/)
    await user.click(await screen.findByRole('button', { name: 'Chọn nơi lưu của mẫu CK-01' }))
    const dialog = await screen.findByRole('dialog', { name: 'Nơi lưu trên HIS: CK-01' })
    const field = within(dialog).getByRole('combobox', { name: 'Nhóm hồ sơ' })
    await user.click(field)
    const tree = await screen.findByRole('tree')
    await user.click(within(tree).getByTitle('Nội trú'))
    expect(within(dialog).getByText('Ngoại trú › Hồ sơ ngoại trú (giả lập) (G1) › Phiếu khám (giả lập)')).toBeInTheDocument()

    await user.type(field, 'bệnh án')
    await waitFor(() => expect(within(tree).queryByTitle('Hồ sơ ngoại trú (giả lập) (G1)')).not.toBeInTheDocument())
    await user.clear(field)
    expect(await within(tree).findByTitle('Hồ sơ ngoại trú (giả lập) (G1)')).toBeInTheDocument()
    // Nhóm này chỉ có một vị trí nên điền luôn.
    await user.click(within(tree).getByTitle('Bệnh án nội trú (giả lập) (G2)'))
    expect(await within(dialog).findByText('Nội trú › Bệnh án nội trú (giả lập) (G2) › Giấy cam kết (giả lập)')).toBeInTheDocument()
    // Loại tài liệu là danh mục riêng thì đổi loại không bỏ nhóm, vị trí đang chọn.
    await user.click(within(dialog).getByRole('combobox', { name: 'Loại tài liệu' }))
    await user.click(await screen.findByTitle('PND – Phiếu nhận định (giả lập)'))
    await user.click(within(dialog).getByRole('button', { name: 'Lưu' }))

    await waitFor(() =>
      expect(calls.find((c) => c.method === 'PUT')?.body).toEqual({ kind: 'ConsentForm', templateCode: 'CK-01', documentTypeId: '15', folderId: '61' }),
    )
  })

  it('nhóm hồ sơ lồng nhau: chọn nhóm nào thì chỉ hiện vị trí bên dưới nhóm đó, vị trí đang chọn nằm ngoài nhóm thì bỏ', async () => {
    const more = [
      { id: '50', name: 'Cận lâm sàng (giả lập)', groupName: 'G3', parentId: '43', inpatient: false },
      { id: '51', name: 'Xét nghiệm (giả lập)', groupName: null, parentId: '50', inpatient: false },
      { id: '52', name: 'Hình ảnh (giả lập)', groupName: null, parentId: '50', inpatient: false },
      { id: '53', name: 'Giấy tờ (giả lập)', groupName: 'G4', parentId: '43', inpatient: false },
      { id: '54', name: 'Giấy tờ khác (giả lập)', groupName: null, parentId: '53', inpatient: false },
    ]
    const { calls } = setup({
      'GET /api/v1/emr/catalog': { ...catalog, documentTypes: catalog.documentTypes.slice(1), folders: [...catalog.folders, ...more] },
    })
    renderApp('/mau-phieu/noi-luu-tren-his')
    const { user, dialog, names, pick } = await openPlace('ND-01')
    const [group, folder] = ['Nhóm hồ sơ', 'Vị trí trên cây bệnh án ngoại trú']

    // HIS chỉ có một loại tài liệu thì điền sẵn. Nhóm ở gốc cây thì hiện mọi vị trí.
    expect(within(dialog).getByText('PND – Phiếu nhận định (giả lập)')).toBeInTheDocument()
    expect(await names(folder)).toEqual([
      'Phiếu khám', 'Phiếu điều dưỡng', 'Cận lâm sàng (G3)', 'Xét nghiệm', 'Hình ảnh', 'Giấy tờ (G4)', 'Giấy tờ khác',
    ])
    expect(await names(group)).toEqual(['Hồ sơ ngoại trú (G1)', 'Cận lâm sàng (G3)', 'Giấy tờ (G4)'])

    await pick(group, 'Cận lâm sàng (giả lập) (G3)')
    expect(await names(folder)).toEqual(['Xét nghiệm', 'Hình ảnh'])
    await pick(folder, 'Hình ảnh (giả lập)')
    const path = 'Ngoại trú › Hồ sơ ngoại trú (giả lập) (G1) › Cận lâm sàng (giả lập) (G3) › Hình ảnh (giả lập)'
    expect(await within(dialog).findByText(path)).toBeInTheDocument()

    // Nhóm rộng hơn vẫn chứa vị trí đó thì giữ; nhóm chỉ có một vị trí thì điền luôn.
    await pick(group, 'Hồ sơ ngoại trú (giả lập) (G1)')
    expect(within(dialog).getByText(path)).toBeInTheDocument()
    await pick(group, 'Giấy tờ (giả lập) (G4)')
    expect(await within(dialog).findByText(/› Giấy tờ khác \(giả lập\)$/)).toBeInTheDocument()
    await pick(group, 'Cận lâm sàng (giả lập) (G3)')
    await user.click(within(dialog).getByRole('button', { name: 'Lưu' }))
    expect(await within(dialog).findByText('Vui lòng chọn vị trí trên cây bệnh án ngoại trú.')).toBeInTheDocument()

    await pick(folder, 'Xét nghiệm (giả lập)')
    await user.click(within(dialog).getByRole('button', { name: 'Lưu' }))
    await waitFor(() =>
      expect(calls.find((c) => c.method === 'PUT')?.body).toEqual({ kind: 'Assessment', templateCode: 'ND-01', documentTypeId: '15', folderId: '51' }),
    )
  })

  describe('loại tài liệu là mục trên cùng của cây bệnh án (quyết định 208)', () => {
    // Loại 1 ▸ nhóm 43 ▸ (44, 45 và thư mục 50 ▸ 51), nhóm 46; loại 2 ▸ nhóm 60 ▸ 61.
    const more = [
      { id: '46', name: 'Giấy tờ khác (giả lập)', groupName: null, parentId: '1', inpatient: false },
      { id: '50', name: 'Cận lâm sàng (giả lập)', groupName: 'G3', parentId: '43', inpatient: false },
      { id: '51', name: 'Xét nghiệm (giả lập)', groupName: null, parentId: '50', inpatient: false },
    ]
    const topOfTree = {
      ...catalog,
      documentTypes: [
        { id: '1', code: 'L1', name: 'Khám bệnh (giả lập)' },
        { id: '2', code: 'L2', name: 'Điều trị (giả lập)' },
      ],
      folders: [...catalog.folders.map((folder) => (folder.id === '60' ? { ...folder, parentId: '2' } : folder)), ...more],
    }
    const [type, group] = ['Loại tài liệu', 'Nhóm hồ sơ']

    it('chọn loại nào thì nhóm hồ sơ là các thư mục ngay dưới loại đó, vị trí là các thư mục bên dưới nhóm; đổi loại thì chọn lại', async () => {
      const { calls } = setup({ 'GET /api/v1/emr/catalog': topOfTree })
      renderApp('/mau-phieu/noi-luu-tren-his')
      const { user, dialog, names, pick } = await openPlace('CK-01')
      const folder = 'Vị trí trên cây bệnh án'

      // Loại đã chọn từ trước không còn trên HIS mà còn hai loại để chọn: phải chọn loại trước.
      expect(within(dialog).getByText('Chọn loại tài liệu trước')).toBeInTheDocument()
      expect(within(dialog).getByRole('combobox', { name: group })).toBeDisabled()
      expect(within(dialog).getByRole('combobox', { name: folder })).toBeDisabled()

      await pick(type, 'L1 – Khám bệnh (giả lập)')
      expect(await names(group)).toEqual(['Hồ sơ ngoại trú (G1)', 'Giấy tờ khác'])
      await pick(group, 'Hồ sơ ngoại trú (giả lập) (G1)')
      expect(await names(folder)).toEqual(['Phiếu khám', 'Phiếu điều dưỡng', 'Cận lâm sàng (G3)', 'Xét nghiệm'])
      await pick(folder, 'Xét nghiệm (giả lập)')
      expect(await within(dialog).findByText(/^Ngoại trú › .* › Xét nghiệm \(giả lập\)$/)).toBeInTheDocument()

      // Loại kia chỉ có một nhóm, một vị trí thì điền luôn.
      await pick(type, 'L2 – Điều trị (giả lập)')
      expect(await within(dialog).findByText('Nội trú › Bệnh án nội trú (giả lập) (G2) › Giấy cam kết (giả lập)')).toBeInTheDocument()
      expect(await names(group)).toEqual(['Bệnh án nội trú (G2)'])

      // Loại có nhiều nhóm thì nhóm và vị trí của loại trước bỏ trống, không lưu nhầm được.
      await pick(type, 'L1 – Khám bệnh (giả lập)')
      await waitFor(() => expect(within(dialog).getByText('Chọn nhóm hồ sơ trước')).toBeInTheDocument())
      await user.click(within(dialog).getByRole('button', { name: 'Lưu' }))
      expect(await within(dialog).findByText('Vui lòng chọn nhóm hồ sơ.')).toBeInTheDocument()
      // Nhóm không có thư mục con thì vị trí là chính nhóm đó.
      await pick(group, 'Giấy tờ khác (giả lập)')
      expect(await within(dialog).findByText('Ngoại trú › Giấy tờ khác (giả lập)')).toBeInTheDocument()
      await user.click(within(dialog).getByRole('button', { name: 'Lưu' }))

      await waitFor(() =>
        expect(calls.find((c) => c.method === 'PUT')?.body).toEqual({ kind: 'ConsentForm', templateCode: 'CK-01', documentTypeId: '1', folderId: '46' }),
      )
    })

    it('mẫu chỉ ở một nhánh: điền sẵn loại có vị trí, loại kia không chọn được; nơi đã chọn thì mở ra đúng nhóm', async () => {
      const saved = { ...place, documentTypeId: '1', documentTypeCode: 'L1', documentTypeName: 'Khám bệnh (giả lập)', folderId: '51' }
      setup({
        'GET /api/v1/emr/catalog': topOfTree,
        'GET /api/v1/emr/places': [{ ...admission, templateCode: 'ND-01', inpatient: false, place: saved }, { ...admission, place: saved }],
      })
      renderApp('/mau-phieu/noi-luu-tren-his')
      const { user, dialog, names } = await openPlace('ND-01')

      expect(within(dialog).getByText('L1 – Khám bệnh (giả lập)')).toBeInTheDocument()
      // Thư mục cấp giữa nằm ở ô vị trí, không phải là nhóm của loại.
      expect(within(dialog).getByText('Hồ sơ ngoại trú (giả lập) (G1)')).toBeInTheDocument()
      expect(within(dialog).getByText(/› Cận lâm sàng \(giả lập\) \(G3\) › Xét nghiệm \(giả lập\)$/)).toBeInTheDocument()
      expect(await names(type)).toEqual(['L1 – Khám bệnh', 'L2 – Điều trị (không có vị trí cho mẫu này)'])
      await user.click(screen.getByTitle('L2 – Điều trị (giả lập) (không có vị trí cho mẫu này)'))
      expect(within(dialog).getByText('Hồ sơ ngoại trú (giả lập) (G1)')).toBeInTheDocument()
      await user.click(within(dialog).getByRole('button', { name: 'Hủy' }))

      // Giấy nhập viện đang lưu ở loại không có vị trí nội trú: điền sẵn loại thứ hai, kèm nhóm và vị trí duy nhất của loại đó.
      await user.click(screen.getByRole('button', { name: 'Chọn nơi lưu của mẫu NV-01' }))
      const inpatient = await screen.findByRole('dialog', { name: 'Nơi lưu trên HIS: NV-01' })
      expect(within(inpatient).getByText('L2 – Điều trị (giả lập)')).toBeInTheDocument()
      expect(within(inpatient).getByText('Nội trú › Bệnh án nội trú (giả lập) (G2) › Giấy cam kết (giả lập)')).toBeInTheDocument()
    })

    it('vị trí đã lưu nay nằm trong loại khác: không điền sẵn, bấm Lưu ngay cũng không lưu được; vị trí đã mất thì điền nhóm duy nhất', async () => {
      const at = (documentTypeId: string, folderId: string) => ({ ...admission, inpatient: null, place: { ...place, documentTypeId, folderId } })
      const { calls } = setup({
        'GET /api/v1/emr/catalog': topOfTree,
        'GET /api/v1/emr/places': [at('1', '61'), { ...at('2', '999'), templateCode: 'NV-02' }],
      })
      renderApp('/mau-phieu/noi-luu-tren-his')
      const { user, dialog } = await openPlace('NV-01')

      expect(within(dialog).getByText('L1 – Khám bệnh (giả lập)')).toBeInTheDocument()
      expect(within(dialog).getByText('Chọn nhóm hồ sơ trước')).toBeInTheDocument()
      await user.click(within(dialog).getByRole('button', { name: 'Lưu' }))
      expect(await within(dialog).findByText('Vui lòng chọn nhóm hồ sơ.')).toBeInTheDocument()
      expect(calls.some((c) => c.method === 'PUT')).toBe(false)
      await user.click(within(dialog).getByRole('button', { name: 'Hủy' }))

      await user.click(screen.getByRole('button', { name: 'Chọn nơi lưu của mẫu NV-02' }))
      const other = await screen.findByRole('dialog', { name: 'Nơi lưu trên HIS: NV-02' })
      expect(within(other).getByText('Nội trú › Bệnh án nội trú (giả lập) (G2) › Giấy cam kết (giả lập)')).toBeInTheDocument()
    })

    it('đổi sang loại khác rồi đổi lại thì chọn lại nhóm, không quay về nơi đã lưu; nhóm mới mở sẵn mọi cấp', async () => {
      const saved = { ...place, documentTypeId: '1', folderId: '46' }
      setup({ 'GET /api/v1/emr/catalog': topOfTree, 'GET /api/v1/emr/places': [{ ...admission, inpatient: null, place: saved }] })
      renderApp('/mau-phieu/noi-luu-tren-his')
      const { dialog, names, pick } = await openPlace('NV-01')
      const folder = 'Vị trí trên cây bệnh án'

      expect(await names(folder)).toEqual(['Giấy tờ khác'])
      await pick(group, 'Hồ sơ ngoại trú (giả lập) (G1)')
      expect(await names(folder)).toEqual(['Phiếu khám', 'Phiếu điều dưỡng', 'Cận lâm sàng (G3)', 'Xét nghiệm'])
      await pick(type, 'L2 – Điều trị (giả lập)')
      await pick(type, 'L1 – Khám bệnh (giả lập)')
      expect(await within(dialog).findByText('Chọn nhóm hồ sơ trước')).toBeInTheDocument()
      expect(within(dialog).getByRole('combobox', { name: folder })).toBeDisabled()
    })

    it('nhóm nào cũng không có thư mục con: vẫn phải chọn nhóm của loại đã chọn, vị trí là chính nhóm đó', async () => {
      const folders = topOfTree.folders.filter(({ parentId }) => parentId === '1' || parentId === '2')
      setup({ 'GET /api/v1/emr/catalog': { ...topOfTree, folders } })
      renderApp('/mau-phieu/noi-luu-tren-his')
      const { names, pick } = await openPlace('CK-01')

      await pick(type, 'L1 – Khám bệnh (giả lập)')
      expect(await names(group)).toEqual(['Hồ sơ ngoại trú (G1)', 'Giấy tờ khác'])
      await pick(group, 'Giấy tờ khác (giả lập)')
      expect(await names('Vị trí trên cây bệnh án')).toEqual(['Giấy tờ khác'])
    })
  })

  it('cây không trả thư mục cha nào: không có ô nhóm hồ sơ, chọn thẳng vị trí', async () => {
    const folders = catalog.folders.map((folder) => ({ ...folder, parentId: null }))
    const { calls } = setup({ 'GET /api/v1/emr/catalog': { ...catalog, folders } })
    renderApp('/mau-phieu/noi-luu-tren-his')
    const { user, dialog, names, pick } = await openPlace('ND-01')
    const folder = 'Vị trí trên cây bệnh án ngoại trú'

    expect(within(dialog).queryByRole('combobox', { name: 'Nhóm hồ sơ' })).not.toBeInTheDocument()
    await pick('Loại tài liệu', 'PND – Phiếu nhận định (giả lập)')
    expect(await names(folder)).toEqual(['Hồ sơ ngoại trú (G1)', 'Phiếu khám', 'Phiếu điều dưỡng'])
    await pick(folder, 'Phiếu khám (giả lập)')
    await user.click(within(dialog).getByRole('button', { name: 'Lưu' }))

    await waitFor(() =>
      expect(calls.find((c) => c.method === 'PUT')?.body).toEqual({ kind: 'Assessment', templateCode: 'ND-01', documentTypeId: '15', folderId: '44' }),
    )
  })

  it('chưa chọn nhóm hồ sơ thì chưa chọn được vị trí', async () => {
    setup({ 'GET /api/v1/emr/places': [{ ...admission, inpatient: null, place: null }] })
    renderApp('/mau-phieu/noi-luu-tren-his')
    const user = userEvent.setup()

    await screen.findByText(/Đã lấy/)
    await user.click(await screen.findByRole('button', { name: 'Chọn nơi lưu của mẫu NV-01' }))
    const dialog = await screen.findByRole('dialog', { name: 'Nơi lưu trên HIS: NV-01' })
    expect(within(dialog).getByText('Chọn nhóm hồ sơ trước')).toBeInTheDocument()
    expect(within(dialog).getByRole('combobox', { name: 'Vị trí trên cây bệnh án' })).toBeDisabled()
    await user.click(within(dialog).getByRole('button', { name: 'Lưu' }))

    expect(await within(dialog).findByText('Vui lòng chọn nhóm hồ sơ.')).toBeInTheDocument()
    await user.click(within(dialog).getByRole('combobox', { name: 'Nhóm hồ sơ' }))
    await user.click(within(await screen.findByRole('tree')).getByTitle('Hồ sơ ngoại trú (giả lập) (G1)'))
    expect(await within(dialog).findByText('Chọn vị trí')).toBeInTheDocument()
    expect(within(dialog).getByRole('combobox', { name: 'Vị trí trên cây bệnh án' })).toBeEnabled()
  })

  it('giấy nhập viện đang ở ngoại trú: báo phải chọn lại, hộp để trống và chỉ có vị trí nội trú, gõ tìm rồi Enter là chọn', async () => {
    const other = { id: '62', name: 'Giấy ra viện (giả lập)', groupName: null, parentId: '60', inpatient: true }
    setup({ 'GET /api/v1/emr/places': [admission], 'GET /api/v1/emr/catalog': { ...catalog, folders: [...catalog.folders, other] } })
    renderApp('/mau-phieu/noi-luu-tren-his')
    const user = userEvent.setup()

    expect(await screen.findByText('Phải nằm ở nội trú, chọn lại')).toBeInTheDocument()
    expect(screen.getByText(/^1 mẫu đang dùng chưa có nơi lưu dùng được/)).toBeInTheDocument()
    await screen.findByText(/Đã lấy/)
    await user.click(screen.getByRole('button', { name: 'Chọn nơi lưu của mẫu NV-01' }))
    const dialog = await screen.findByRole('dialog', { name: 'Nơi lưu trên HIS: NV-01' })
    expect(within(dialog).getByText('PGL – Phiếu mẫu (giả lập)')).toBeInTheDocument()
    expect(within(dialog).getByText('Chọn vị trí')).toBeInTheDocument()
    expect(within(dialog).getByText('Bệnh án nội trú (giả lập) (G2)')).toBeInTheDocument()
    const field = within(dialog).getByRole('combobox', { name: 'Vị trí trên cây bệnh án nội trú' })
    await user.click(field)
    const tree = await screen.findByRole('tree')
    expect(within(tree).getByTitle('Giấy ra viện (giả lập)')).toBeInTheDocument()
    expect(within(tree).queryByTitle('Phiếu khám (giả lập)')).not.toBeInTheDocument()

    await user.type(field, 'cam kết')
    // userEvent không kèm keyCode mà ô chọn dạng cây đọc keyCode.
    fireEvent.keyDown(field, { key: 'Enter', keyCode: 13 })
    expect(await within(dialog).findByText('Nội trú › Bệnh án nội trú (giả lập) (G2) › Giấy cam kết (giả lập)')).toBeInTheDocument()
  })

  it('máy chủ chưa đọc được cây nội trú: nói lý do ở bước 2, vị trí nội trú đã chọn không bị báo là đã mất', async () => {
    setup({
      'GET /api/v1/emr/places': [{ ...admission, place: { ...place, folderId: '61', folderName: 'Giấy cam kết (giả lập)', folderInpatient: true } }],
      'GET /api/v1/emr/catalog': {
        ...catalog,
        folders: catalog.folders.filter((f) => !f.inpatient),
        inpatientProblem: 'chưa đặt hoặc đặt chưa đúng EmrSend__InpatientFolderQuery',
      },
    })
    renderApp('/mau-phieu/noi-luu-tren-his')
    const user = userEvent.setup()

    expect(
      await screen.findByText('Chưa lấy được vị trí nội trú (chưa đặt hoặc đặt chưa đúng EmrSend__InpatientFolderQuery). Báo Phòng CNTT.'),
    ).toBeInTheDocument()
    expect(await card('2. Lấy danh mục từ HIS')).toHaveTextContent('2 vị trí ngoại trú và 0 vị trí nội trú')
    expect(screen.queryByText(/vị trí nội trú nào từ HIS/)).not.toBeInTheDocument()
    expect(await screen.findByText('Nội trú › Giấy cam kết (giả lập)')).toBeInTheDocument()
    expect(screen.queryByText('Không còn trên HIS, chọn lại')).not.toBeInTheDocument()
    await user.click(await screen.findByRole('button', { name: 'Chọn nơi lưu của mẫu NV-01' }))
    const dialog = await screen.findByRole('dialog', { name: 'Nơi lưu trên HIS: NV-01' })
    expect(within(dialog).getByText('Chưa lấy được vị trí nào trên cây bệnh án nội trú từ HIS. Xem lý do ở bước 2.')).toBeInTheDocument()
  })

  it('mẫu chọn được cả hai nhánh đang ở nội trú mà chưa đọc được cây nội trú: hộp nói vì sao không thấy vị trí đang dùng', async () => {
    const inpatientPlace = { ...place, folderId: '61', folderName: 'Giấy cam kết (giả lập)', folderInpatient: true }
    setup({
      'GET /api/v1/emr/places': [{ ...admission, inpatient: null, place: inpatientPlace }],
      'GET /api/v1/emr/catalog': { ...catalog, folders: catalog.folders.filter((f) => !f.inpatient), inpatientProblem: 'quá thời gian chờ' },
    })
    renderApp('/mau-phieu/noi-luu-tren-his')
    const user = userEvent.setup()

    await screen.findByText(/Đã lấy/)
    await user.click(await screen.findByRole('button', { name: 'Chọn nơi lưu của mẫu NV-01' }))
    const dialog = await screen.findByRole('dialog', { name: 'Nơi lưu trên HIS: NV-01' })
    expect(within(dialog).getByText(/^Chưa lấy được vị trí nội trú nên vị trí đang dùng không có trong danh sách/)).toBeInTheDocument()
    expect(within(dialog).getByText('Chọn vị trí')).toBeInTheDocument()
  })

  it('câu lấy cây vừa sửa nên vị trí đã chọn nay thuộc nhánh kia: báo chọn lại, vì máy chủ vẫn ghi theo nhánh cũ', async () => {
    const mixed = { ...place, folderId: '61', folderName: 'Giấy cam kết (giả lập)' }
    setup({
      'GET /api/v1/emr/places': [
        { ...admission, templateCode: 'CK-01', inpatient: false, place: mixed },
        { ...admission, templateCode: 'CK-02', inpatient: null, place: mixed },
        { ...admission, place: mixed },
        { ...admission, templateCode: 'NV-02', place: { ...mixed, folderInpatient: true } },
      ],
    })
    renderApp('/mau-phieu/noi-luu-tren-his')

    await screen.findByText(/Đã lấy/)
    expect(await screen.findAllByText('HIS đã đổi nhánh của vị trí này, chọn lại')).toHaveLength(3)
    expect(screen.queryByText(/^Phải nằm ở/)).not.toBeInTheDocument()
  })

  it('HIS không cho đọc danh mục thì nói lý do ở bước 2, chưa chọn được, bấm Thử lại thì đọc lại', async () => {
    const reason = 'Không lấy được danh mục từ HIS (cây bệnh án: tài khoản SQL chưa có quyền trên bảng, mã lỗi 229).'
    let down = true
    const { calls } = setup({ 'GET /api/v1/emr/catalog': () => (down ? problem(422, reason) : catalog) })
    renderApp('/mau-phieu/noi-luu-tren-his')
    const user = userEvent.setup()

    expect(await screen.findByText(reason)).toBeInTheDocument()
    expect(await screen.findByRole('button', { name: 'Chọn nơi lưu của mẫu CK-01' })).toBeDisabled()

    down = false
    await user.click(within(await card('2. Lấy danh mục từ HIS')).getByRole('button', { name: 'Thử lại' }))
    expect(await screen.findByText(/Đã lấy/)).toBeInTheDocument()
    expect(screen.queryByText(reason)).not.toBeInTheDocument()

    // Nơi đang chọn hiện sẵn trong hộp.
    await user.click(screen.getByRole('button', { name: 'Chọn nơi lưu của mẫu CK-01' }))
    const dialog = await screen.findByRole('dialog', { name: 'Nơi lưu trên HIS: CK-01' })
    expect(within(dialog).getByText('PGL – Phiếu mẫu (giả lập)')).toBeInTheDocument()
    expect(within(dialog).getByText('Phiếu khám (giả lập)')).toBeInTheDocument()
    expect(within(dialog).getByText('Ngoại trú › Hồ sơ ngoại trú (giả lập) (G1) › Phiếu khám (giả lập)')).toBeInTheDocument()
    expect(calls.some((c) => c.method === 'PUT')).toBe(false)
  })

  it('máy chủ chuyển sang HIS khác nên liên kết cũ hết dùng: lấy lại danh mục thì bước 1 cũng đọc lại', async () => {
    let account: object = { ...linked, target: 'Simulated' }
    let refused = false
    setup({
      'GET /api/v1/emr/account-link': () => account,
      'GET /api/v1/emr/catalog': () => (refused ? problem(422, 'Bạn chưa xác thực với HIS.') : catalog),
    })
    renderApp('/mau-phieu/noi-luu-tren-his')
    const user = userEvent.setup()
    expect(await screen.findByText(/HIS giả lập/)).toBeInTheDocument()

    account = notLinked
    refused = true
    await user.click(await screen.findByRole('button', { name: 'Lấy lại' }))

    expect(await within(await card('1. Xác thực với HIS')).findByRole('button', { name: 'Liên kết tài khoản HIS' })).toBeInTheDocument()
    expect(screen.queryByText(/HIS giả lập/)).not.toBeInTheDocument()
  })

  it('không lưu được thì lý do đứng yên trong hộp; vị trí HIS vừa bỏ thì báo ngay dưới ô và lấy lại danh mục', async () => {
    const reason = 'Không lấy được danh mục từ HIS (loại tài liệu: quá thời gian chờ, mã lỗi -2).'
    const gone = 'Vị trí này không còn trên cây bệnh án của HIS. Tải lại danh mục rồi chọn lại.'
    let answer = () => problem(422, reason)
    const { calls } = setup({ 'PUT /api/v1/emr/places': () => answer() })
    renderApp('/mau-phieu/noi-luu-tren-his')
    const user = userEvent.setup()
    const reads = () => calls.filter((c) => c.path === '/api/v1/emr/catalog').length

    await user.click(await screen.findByRole('button', { name: 'Chọn nơi lưu của mẫu CK-01' }))
    const dialog = await screen.findByRole('dialog', { name: 'Nơi lưu trên HIS: CK-01' })
    await user.click(within(dialog).getByRole('button', { name: 'Lưu' }))
    expect(await within(dialog).findByText(reason)).toBeInTheDocument()
    expect(reads()).toBe(1)

    answer = () => problem(400, 'Dữ liệu không hợp lệ.', { errors: { folderId: [gone] } })
    await user.click(within(dialog).getByRole('button', { name: 'Lưu' }))
    expect(await within(dialog).findByText(gone)).toBeInTheDocument()
    expect(within(dialog).queryByText(reason)).not.toBeInTheDocument()
    await waitFor(() => expect(reads()).toBe(2))
  })

  it('nơi đã chọn không còn trên HIS thì báo ở đúng mẫu đó; mở hộp ra, loại duy nhất còn lại điền sẵn, vị trí để trống', async () => {
    const other = { id: '46', name: 'Phiếu khác (giả lập)', groupName: null, parentId: '43', inpatient: false }
    setup({
      'GET /api/v1/emr/catalog': {
        ...catalog,
        documentTypes: catalog.documentTypes.slice(1),
        folders: [...catalog.folders.filter((f) => f.id === '43' || f.id === '45'), other],
      },
    })
    renderApp('/mau-phieu/noi-luu-tren-his')
    const user = userEvent.setup()

    expect(await screen.findAllByText('Không còn trên HIS, chọn lại')).toHaveLength(2)
    await user.click(screen.getByRole('button', { name: 'Chọn nơi lưu của mẫu CK-01' }))
    const dialog = await screen.findByRole('dialog', { name: 'Nơi lưu trên HIS: CK-01' })
    expect(within(dialog).getByText('PND – Phiếu nhận định (giả lập)')).toBeInTheDocument()
    expect(within(dialog).getByText('Chọn vị trí')).toBeInTheDocument()
  })

  it('nơi chọn từ trước nay chỉ là nhóm hồ sơ thì báo chọn lại, mở hộp ra vị trí để trống', async () => {
    const group = { ...place, folderId: '43', folderName: 'Hồ sơ ngoại trú (giả lập)' }
    setup({ 'GET /api/v1/emr/places': [{ ...admission, templateCode: 'CK-01', inpatient: false, place: group }] })
    renderApp('/mau-phieu/noi-luu-tren-his')
    const user = userEvent.setup()

    expect(await screen.findByText('Chỉ là nhóm hồ sơ, chọn vị trí bên trong')).toBeInTheDocument()
    expect(screen.queryByText('Không còn trên HIS, chọn lại')).not.toBeInTheDocument()
    await user.click(screen.getByRole('button', { name: 'Chọn nơi lưu của mẫu CK-01' }))
    const dialog = await screen.findByRole('dialog', { name: 'Nơi lưu trên HIS: CK-01' })
    expect(within(dialog).getByText('PGL – Phiếu mẫu (giả lập)')).toBeInTheDocument()
    expect(within(dialog).getByText('Chọn vị trí')).toBeInTheDocument()
  })

  it('HIS không trả loại tài liệu hoặc vị trí nào thì nói rõ thiếu gì', async () => {
    let empty = { ...catalog, documentTypes: [] as object[] }
    setup({ 'GET /api/v1/emr/catalog': () => empty })
    renderApp('/mau-phieu/noi-luu-tren-his')
    const user = userEvent.setup()

    expect(await screen.findByText(/^Chưa lấy được loại tài liệu nào từ HIS\. Báo Phòng CNTT/)).toBeInTheDocument()
    empty = { ...empty, folders: [] }
    await user.click(screen.getByRole('button', { name: 'Lấy lại' }))
    expect(await screen.findByText(/^Chưa lấy được loại tài liệu, vị trí ngoại trú, vị trí nội trú nào từ HIS\./)).toBeInTheDocument()
  })

  it('bỏ liên kết tài khoản HIS thì danh mục cũ không dùng tiếp', async () => {
    setup()
    renderApp('/mau-phieu/noi-luu-tren-his')
    const user = userEvent.setup()

    expect(await screen.findByText(/Đã lấy/)).toBeInTheDocument()
    await user.click(screen.getByRole('button', { name: 'Bỏ liên kết' }))
    await user.click(within(await screen.findByRole('tooltip')).getByRole('button', { name: 'Bỏ liên kết' }))

    expect(await screen.findByText(/Xác thực với HIS xong/)).toBeInTheDocument()
    expect(screen.getByRole('button', { name: 'Chọn nơi lưu của mẫu CK-01' })).toBeDisabled()
  })

  it('máy chủ chưa nối HIS thì chỉ báo chưa cấu hình', async () => {
    const { calls } = setup({ 'GET /api/v1/emr/account-link': { ...notLinked, target: null } })
    renderApp('/mau-phieu/noi-luu-tren-his')

    expect(await screen.findByText('Máy chủ chưa cấu hình nối HIS để đẩy PDF. Liên hệ phòng CNTT.')).toBeInTheDocument()
    expect(screen.queryByRole('button', { name: 'Liên kết tài khoản HIS' })).not.toBeInTheDocument()
    expect(calls.some((c) => c.path === '/api/v1/emr/catalog')).toBe(false)
  })
})
