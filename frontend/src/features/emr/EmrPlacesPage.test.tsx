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

const card = async (title: string) => (await screen.findByText(title)).closest<HTMLElement>('.ant-card')!

describe('Nơi lưu trên HIS (quyết định 196, 201, 205)', () => {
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
        /Đã lấy 2 loại tài liệu, 3 vị trí ngoại trú và 2 vị trí nội trú trên cây bệnh án \(lúc \d\d:\d\d\)/,
      ),
    )
    // Nơi đã chọn hiện cả đường trên cây, kèm nhóm của HIS.
    expect(screen.getByText('Ngoại trú › Hồ sơ ngoại trú (giả lập) (G1) › Phiếu khám (giả lập)')).toBeInTheDocument()

    await user.click(screen.getByRole('button', { name: 'Chọn nơi lưu của mẫu ND-01' }))
    const dialog = await screen.findByRole('dialog', { name: 'Nơi lưu trên HIS: ND-01' })
    await user.click(within(dialog).getByRole('combobox', { name: 'Loại tài liệu' }))
    await user.click(await screen.findByTitle('PND – Phiếu nhận định (giả lập)'))
    const field = within(dialog).getByRole('combobox', { name: 'Vị trí trên cây bệnh án ngoại trú' })
    await user.click(field)
    const tree = await screen.findByRole('tree')
    // Mẫu chỉ nằm ở ngoại trú: không có vị trí nội trú để chọn nhầm.
    expect(within(tree).queryByTitle(/ội trú/)).not.toBeInTheDocument()
    expect(within(tree).getByTitle('Hồ sơ ngoại trú (giả lập) (G1)')).toBeInTheDocument()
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

  it('mẫu chọn được cả hai nhánh: bấm tên nhánh không chọn gì, xóa chữ tìm thì hai nhánh vẫn mở', async () => {
    const { calls } = setup()
    renderApp('/mau-phieu/noi-luu-tren-his')
    const user = userEvent.setup()

    await screen.findByText(/Đã lấy/)
    await user.click(await screen.findByRole('button', { name: 'Chọn nơi lưu của mẫu CK-01' }))
    const dialog = await screen.findByRole('dialog', { name: 'Nơi lưu trên HIS: CK-01' })
    const field = within(dialog).getByRole('combobox', { name: 'Vị trí trên cây bệnh án' })
    await user.click(field)
    const tree = await screen.findByRole('tree')
    await user.click(within(tree).getByTitle('Nội trú'))
    expect(within(dialog).getByText('Ngoại trú › Hồ sơ ngoại trú (giả lập) (G1) › Phiếu khám (giả lập)')).toBeInTheDocument()

    await user.type(field, 'cam kết')
    await waitFor(() => expect(within(tree).queryByTitle('Phiếu khám (giả lập)')).not.toBeInTheDocument())
    await user.clear(field)
    expect(await within(tree).findByTitle('Phiếu khám (giả lập)')).toBeInTheDocument()
    await user.click(within(tree).getByTitle('Giấy cam kết (giả lập)'))
    expect(await within(dialog).findByText('Nội trú › Bệnh án nội trú (giả lập) (G2) › Giấy cam kết (giả lập)')).toBeInTheDocument()
    await user.click(within(dialog).getByRole('button', { name: 'Lưu' }))

    await waitFor(() =>
      expect(calls.find((c) => c.method === 'PUT')?.body).toEqual({ kind: 'ConsentForm', templateCode: 'CK-01', documentTypeId: '14', folderId: '61' }),
    )
  })

  it('giấy nhập viện đang ở ngoại trú: báo phải chọn lại, hộp để trống và chỉ có vị trí nội trú, gõ tìm rồi Enter là chọn', async () => {
    setup({ 'GET /api/v1/emr/places': [admission] })
    renderApp('/mau-phieu/noi-luu-tren-his')
    const user = userEvent.setup()

    expect(await screen.findByText('Phải nằm ở nội trú, chọn lại')).toBeInTheDocument()
    expect(screen.getByText(/^1 mẫu đang dùng chưa có nơi lưu dùng được/)).toBeInTheDocument()
    await screen.findByText(/Đã lấy/)
    await user.click(screen.getByRole('button', { name: 'Chọn nơi lưu của mẫu NV-01' }))
    const dialog = await screen.findByRole('dialog', { name: 'Nơi lưu trên HIS: NV-01' })
    expect(within(dialog).getByText('PGL – Phiếu mẫu (giả lập)')).toBeInTheDocument()
    expect(within(dialog).getByText('Chọn vị trí')).toBeInTheDocument()
    const field = within(dialog).getByRole('combobox', { name: 'Vị trí trên cây bệnh án nội trú' })
    await user.click(field)
    const tree = await screen.findByRole('tree')
    expect(within(tree).queryByTitle(/ngoại trú/i)).not.toBeInTheDocument()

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
    expect(await card('2. Lấy danh mục từ HIS')).toHaveTextContent('3 vị trí ngoại trú và 0 vị trí nội trú')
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

  it('nơi đã chọn không còn trên HIS thì báo ở đúng mẫu đó, mở hộp ra để trống cho chọn lại', async () => {
    setup({ 'GET /api/v1/emr/catalog': { ...catalog, folders: catalog.folders.slice(0, 1) } })
    renderApp('/mau-phieu/noi-luu-tren-his')
    const user = userEvent.setup()

    expect(await screen.findAllByText('Không còn trên HIS, chọn lại')).toHaveLength(1)
    await user.click(screen.getByRole('button', { name: 'Chọn nơi lưu của mẫu CK-01' }))
    const dialog = await screen.findByRole('dialog', { name: 'Nơi lưu trên HIS: CK-01' })
    expect(within(dialog).getByText('Chọn vị trí')).toBeInTheDocument()
    expect(within(dialog).queryByText('Chọn loại tài liệu')).not.toBeInTheDocument()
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
