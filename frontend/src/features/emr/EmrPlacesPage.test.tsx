import { screen, waitFor, within } from '@testing-library/react'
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
  folderId: '43',
  folderName: 'Hồ sơ ngoại trú (giả lập)',
  updatedAtUtc: '2026-12-30T01:00:00Z',
}
const catalog = {
  documentTypes: [
    { id: '14', code: 'PGL', name: 'Phiếu mẫu (giả lập)' },
    { id: '15', code: 'PND', name: 'Phiếu nhận định (giả lập)' },
  ],
  folders: [
    { id: '43', name: 'Hồ sơ ngoại trú (giả lập)', groupName: 'G1' },
    { id: '44', name: 'Phiếu khám (giả lập)', groupName: null },
  ],
}

const setup = (extra: Parameters<typeof mockApi>[0] = {}) => {
  let places: EmrTemplatePlace[] = [
    { kind: 'ConsentForm', templateCode: 'CK-01', templateName: 'Phiếu đăng ký (giả lập)', isActive: true, place },
    { kind: 'Assessment', templateCode: 'ND-01', templateName: 'Phiếu nhận định (giả lập)', isActive: true, place: null },
    { kind: 'ConsentForm', templateCode: 'CK-CU', templateName: 'Mẫu cũ (giả lập)', isActive: false, place: null },
  ]
  return mockApi({
    ...baseRoutes(session({ permissions: [Permissions.TemplatesRead, Permissions.TemplatesManage] })),
    'GET /api/v1/features': { his: false, smartCa: false, patientSource: false, departmentsFromHis: false, emrFiling: true },
    'GET /api/v1/consent-templates': [],
    'GET /api/v1/emr/places': () => places,
    'GET /api/v1/emr/catalog': catalog,
    'PUT /api/v1/emr/places': (call: ApiCall) => {
      const body = call.body as { templateCode: string }
      places = places.map((p) => (p.templateCode === body.templateCode ? { ...p, place: { ...place, documentTypeCode: 'PND', folderName: 'Phiếu khám (giả lập)' } } : p))
      return places[1]
    },
    ...extra,
  })
}

describe('Nơi lưu trên HIS (quyết định 196)', () => {
  it('mở từ trang Mẫu phiếu, nhắc mẫu đang dùng chưa chọn, chọn loại tài liệu và thư mục đọc từ HIS', async () => {
    const { calls } = setup()
    renderApp('/mau-phieu')
    const user = userEvent.setup()

    await user.click(await screen.findByRole('link', { name: /Nơi lưu trên HIS/ }))
    expect(await screen.findByText('PGL – Phiếu mẫu (giả lập)')).toBeInTheDocument()
    // Mẫu ngừng sử dụng không tính là thiếu.
    expect(screen.getByText('1 mẫu đang dùng chưa chọn nơi lưu: phiếu của các mẫu này chưa đẩy lên HIS được.')).toBeInTheDocument()
    expect(calls.some((c) => c.path === '/api/v1/emr/catalog')).toBe(false)

    await user.click(screen.getByRole('button', { name: 'Chọn nơi lưu của mẫu ND-01' }))
    const dialog = await screen.findByRole('dialog', { name: 'Nơi lưu trên HIS: ND-01' })
    await user.click(await within(dialog).findByRole('combobox', { name: 'Loại tài liệu' }))
    await user.click(await screen.findByTitle('PND – Phiếu nhận định (giả lập)'))
    await user.click(within(dialog).getByRole('combobox', { name: 'Thư mục' }))
    expect(await screen.findByTitle('Hồ sơ ngoại trú (giả lập) (G1)')).toBeInTheDocument()
    await user.click(screen.getByTitle('Phiếu khám (giả lập)'))
    await user.click(within(dialog).getByRole('button', { name: 'Lưu' }))

    await waitFor(() =>
      expect(calls.find((c) => c.method === 'PUT')?.body).toEqual({ kind: 'Assessment', templateCode: 'ND-01', documentTypeId: '15', folderId: '44' }),
    )
    expect(await screen.findByText('Phiếu khám (giả lập)')).toBeInTheDocument()
    expect(screen.queryByText(/chưa chọn nơi lưu: phiếu/)).not.toBeInTheDocument()
  })

  it('HIS không trả lời thì báo lỗi trong hộp, chưa lưu được, bấm Thử lại thì đọc lại', async () => {
    let down = true
    const { calls } = setup({
      'GET /api/v1/emr/catalog': () => (down ? problem(503, 'Chưa đọc được danh mục của HIS.') : catalog),
    })
    renderApp('/mau-phieu/noi-luu-tren-his')
    const user = userEvent.setup()

    await user.click(await screen.findByRole('button', { name: 'Chọn nơi lưu của mẫu CK-01' }))
    const dialog = await screen.findByRole('dialog', { name: 'Nơi lưu trên HIS: CK-01' })
    expect(await within(dialog).findByText('Chưa đọc được danh mục của HIS.')).toBeInTheDocument()
    expect(within(dialog).getByRole('button', { name: 'Lưu' })).toBeDisabled()

    down = false
    await user.click(within(dialog).getByRole('button', { name: 'Thử lại' }))
    // Nơi đang chọn hiện sẵn.
    expect(await within(dialog).findByText('PGL – Phiếu mẫu (giả lập)')).toBeInTheDocument()
    expect(within(dialog).getByText('Hồ sơ ngoại trú (giả lập) (G1)')).toBeInTheDocument()
    expect(calls.some((c) => c.method === 'PUT')).toBe(false)
  })
})
