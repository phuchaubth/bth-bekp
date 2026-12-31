import { screen, waitFor, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { describe, expect, it } from 'vitest'
import type { ConsentTemplateDetail, ConsentTemplateListItem, ConsentTemplateVersion, TemplateDefinition, TemplateVersionStatus } from '../../api/consentTemplates'
import { Permissions } from '../../auth/permissions'
import { baseRoutes, departments, session } from '../../test/fixtures'
import { json, mockApi, problem } from '../../test/mockApi'
import { renderApp } from '../../test/renderApp'

// Mẫu phiếu giả lập để thử giao diện.
const manager = () => session({ permissions: [Permissions.TemplatesRead, Permissions.TemplatesManage] })
const reader = () => session({ permissions: [Permissions.TemplatesRead] })

const definition: TemplateDefinition = {
  title: 'Phiếu thử nghiệm',
  sections: [
    {
      title: 'Nội dung',
      blocks: [
        {
          type: 'choice',
          key: 'allergy',
          label: 'Có tiền sử dị ứng?',
          options: [
            { value: 'no', label: 'Không' },
            { value: 'yes', label: 'Có' },
          ],
        },
        { type: 'text', key: 'allergyDetail', label: 'Dị ứng với', visibleWhen: { field: 'allergy', in: ['yes'] } },
      ],
    },
  ],
}

const summary = (versionNo: number, status: TemplateVersionStatus) => ({
  versionNo,
  status,
  createdAtUtc: '2026-11-10T02:00:00Z',
  updatedAtUtc: `2026-11-1${versionNo}T02:00:00Z`,
  publishedAtUtc: status === 'Draft' ? null : '2026-11-10T03:00:00Z',
  retiredAtUtc: status === 'Retired' ? '2026-11-11T03:00:00Z' : null,
})

const template = (versions: ConsentTemplateDetail['versions']): ConsentTemplateDetail => ({
  id: 't-1',
  code: 'PT-01',
  name: 'Phiếu thử nghiệm',
  hospitalSignerRoleCode: 'NURSE',
  departmentId: null,
  isActive: true,
  versions,
  createdAtUtc: '2026-11-10T02:00:00Z',
  updatedAtUtc: '2026-11-11T02:00:00Z',
})

const version = (versionNo: number, status: TemplateVersionStatus): ConsentTemplateVersion => ({
  templateId: 't-1',
  templateCode: 'PT-01',
  templateName: 'Phiếu thử nghiệm',
  versionId: `v-${versionNo}`,
  versionNo,
  status,
  definition,
  updatedAtUtc: summary(versionNo, status).updatedAtUtc,
  publishedAtUtc: summary(versionNo, status).publishedAtUtc,
})

/** Máy chủ giả lập có trạng thái: phiên bản 1 đang phát hành, phiên bản 2 là nháp. */
function templateServer() {
  let statuses: Record<number, TemplateVersionStatus> = { 1: 'Published', 2: 'Draft' }
  const detail = () =>
    template(
      Object.entries(statuses)
        .map(([no, status]) => summary(Number(no), status))
        .sort((a, b) => b.versionNo - a.versionNo),
    )
  return {
    'GET /api/v1/consent-templates/t-1': () => detail(),
    'GET /api/v1/consent-templates/t-1/versions/1': () => version(1, statuses[1]),
    'GET /api/v1/consent-templates/t-1/versions/2': () => version(2, statuses[2]),
    'POST /api/v1/consent-templates/t-1/versions/2/publish': () => {
      statuses = { 1: 'Retired', 2: 'Published' }
      return detail()
    },
  }
}

describe('Danh sách mẫu phiếu (màn hình 11)', () => {
  const list: ConsentTemplateListItem[] = [
    {
      id: 't-1',
      code: 'PT-01',
      name: 'Phiếu thử nghiệm',
      hospitalSignerRoleCode: 'NURSE',
      departmentId: null,
      isActive: true,
      publishedVersionNo: 1,
      publishedAtUtc: '2026-11-10T03:00:00Z',
      draftVersionNo: 2,
      updatedAtUtc: '2026-11-11T02:00:00Z',
    },
    {
      id: 't-2',
      code: 'PT-02',
      name: 'Phiếu chưa phát hành',
      hospitalSignerRoleCode: 'DOCTOR',
      departmentId: 'd-noi',
      isActive: false,
      publishedVersionNo: null,
      publishedAtUtc: null,
      draftVersionNo: 1,
      updatedAtUtc: '2026-11-11T02:00:00Z',
    },
  ]

  it('hiển thị phiên bản đang phát hành, bản nháp và trạng thái; xem cả mẫu ngừng dùng', async () => {
    const { calls } = mockApi({ ...baseRoutes(reader()), 'GET /api/v1/consent-templates': list, 'GET /api/v1/departments': departments })
    renderApp('/mau-phieu')

    const published = await screen.findByRole('row', { name: /PT-01/ })
    expect(within(published).getByText('Phiên bản 1')).toBeInTheDocument()
    expect(within(published).getByText('Phiên bản 2')).toBeInTheDocument()
    expect(within(published).getByText('Điều dưỡng')).toBeInTheDocument()
    expect(within(published).getByText('Toàn viện')).toBeInTheDocument()

    const unpublished = screen.getByRole('row', { name: /PT-02/ })
    expect(within(unpublished).getByText('Chưa phát hành')).toBeInTheDocument()
    expect(within(unpublished).getByText('Ngừng sử dụng')).toBeInTheDocument()
    expect(await within(unpublished).findByText('Khoa Nội tổng hợp')).toBeInTheDocument()

    expect(calls.find((c) => c.path === '/api/v1/consent-templates')!.search).toBe('?includeInactive=true')
    expect(screen.queryByRole('button', { name: /Thêm mẫu phiếu/ })).not.toBeInTheDocument()
  })

  it('thêm mẫu mới rồi chuyển tới trang mẫu để soạn phiên bản nháp', async () => {
    const { calls } = mockApi({
      ...baseRoutes(manager()),
      'GET /api/v1/consent-templates': list,
      'POST /api/v1/consent-templates': () => json({ ...template([summary(1, 'Draft')]), id: 't-new', code: 'PT-03' }, 201),
    })
    const { router } = renderApp('/mau-phieu')
    const user = userEvent.setup()

    await user.click(await screen.findByRole('button', { name: /Thêm mẫu phiếu/ }))
    const dialog = await screen.findByRole('dialog', { name: 'Thêm mẫu phiếu' })
    await user.type(within(dialog).getByLabelText('Mã mẫu'), 'pt-03')
    await user.type(within(dialog).getByLabelText('Tên mẫu'), 'Phiếu mới')
    await user.click(within(dialog).getByRole('button', { name: 'Tạo' }))

    await waitFor(() => expect(router.state.location.pathname).toBe('/mau-phieu/t-new'))
    expect(calls.find((c) => c.method === 'POST' && c.path === '/api/v1/consent-templates')!.body).toEqual({
      code: 'pt-03',
      name: 'Phiếu mới',
      hospitalSignerRoleCode: 'NURSE',
      departmentId: null,
    })
  })
})

describe('Phiên bản mẫu phiếu (màn hình 12)', () => {
  it('mặc định mở bản nháp; xem trước có điều kiện hiển thị; phát hành sau khi xác nhận', async () => {
    const { calls } = mockApi({ ...baseRoutes(manager()), ...templateServer() })
    renderApp('/mau-phieu/t-1')
    const user = userEvent.setup()

    expect(await screen.findByText('Phiên bản 2 · Nháp')).toBeInTheDocument()
    expect(screen.getByRole('button', { name: /Tạo phiên bản mới/ })).toBeDisabled()

    // Xem trước: trường chỉ hiện khi chọn "Có" (nhãn trường bắt buộc có thêm "(*)").
    expect(screen.queryByLabelText(/^Dị ứng với/)).not.toBeInTheDocument()
    await user.click(screen.getByRole('radio', { name: 'Có' }))
    expect(await screen.findByLabelText(/^Dị ứng với/)).toBeInTheDocument()

    await user.click(screen.getByRole('button', { name: /check-circle Phát hành/ }))
    expect(await screen.findByText('Phát hành phiên bản 2?')).toBeInTheDocument()
    await user.click(screen.getByRole('button', { name: 'Phát hành' }))

    expect(await screen.findByText('Đã phát hành phiên bản 2. Phiếu mới sẽ dùng phiên bản này.')).toBeInTheDocument()
    expect(calls.some((c) => c.method === 'POST' && c.path === '/api/v1/consent-templates/t-1/versions/2/publish')).toBe(true)
    expect(await screen.findByText('Phiên bản 2 · Đang phát hành')).toBeInTheDocument()
    expect(within(screen.getByRole('row', { name: /^1 / })).getByText('Ngừng dùng')).toBeInTheDocument()
    expect(screen.getByRole('button', { name: /Tạo phiên bản mới/ })).toBeEnabled()
  })

  it('soạn định nghĩa JSON: báo JSON hỏng tại chỗ và hiện từng lỗi máy chủ trả về', async () => {
    mockApi({
      ...baseRoutes(manager()),
      ...templateServer(),
      'PUT /api/v1/consent-templates/t-1/versions/2': () =>
        problem(400, 'Định nghĩa mẫu chưa hợp lệ.', {
          code: 'consent_templates.invalid_definition',
          errors: { definition: ['Mục 1, khối 1: thiếu "key".'] },
        }),
    })
    renderApp('/mau-phieu/t-1')
    const user = userEvent.setup()

    await user.click(await screen.findByRole('tab', { name: 'Soạn định nghĩa (JSON)' }))
    const editor = screen.getByLabelText('Định nghĩa mẫu (JSON)')
    expect(editor).toHaveValue(JSON.stringify(definition, null, 2))

    await user.clear(editor)
    await user.click(editor)
    await user.paste('{ "title": ')
    await user.click(screen.getByRole('button', { name: 'Lưu phiên bản nháp' }))
    expect(await screen.findByText('Nội dung không phải JSON hợp lệ.')).toBeInTheDocument()

    await user.clear(editor)
    await user.click(editor)
    await user.paste('{ "title": "Phiếu", "sections": [{ "blocks": [{ "type": "text" }] }] }')
    await user.click(screen.getByRole('button', { name: 'Lưu phiên bản nháp' }))
    expect(await screen.findByText('Mục 1, khối 1: thiếu "key".')).toBeInTheDocument()
    expect(screen.getByText('Định nghĩa chưa hợp lệ')).toBeInTheDocument()
  })

  it('sửa thông tin mẫu: đổi vai trò xác nhận cuối có cảnh báo áp dụng ngay, giữ phạm vi khoa', async () => {
    const { calls } = mockApi({
      ...baseRoutes(manager()),
      ...templateServer(),
      'PUT /api/v1/consent-templates/t-1': () => ({ ...template([summary(2, 'Draft'), summary(1, 'Published')]), hospitalSignerRoleCode: 'DOCTOR' }),
    })
    renderApp('/mau-phieu/t-1')
    const user = userEvent.setup()

    await user.click(await screen.findByRole('button', { name: /Sửa thông tin mẫu/ }))
    const dialog = await screen.findByRole('dialog')
    await user.click(within(dialog).getByLabelText('Vai trò xác nhận cuối (Xác nhận và hoàn tất)'))
    await user.click(await screen.findByTitle('Bác sĩ'))
    expect(within(dialog).getByText('Áp dụng ngay cho mọi phiếu chưa hoàn tất của mẫu này')).toBeInTheDocument()
    await user.click(within(dialog).getByRole('button', { name: 'Lưu' }))

    await waitFor(() => expect(calls.some((c) => c.method === 'PUT' && c.path === '/api/v1/consent-templates/t-1')).toBe(true))
    expect(calls.find((c) => c.method === 'PUT' && c.path === '/api/v1/consent-templates/t-1')!.body).toEqual({
      name: 'Phiếu thử nghiệm',
      hospitalSignerRoleCode: 'DOCTOR',
      isActive: true,
      departmentId: null,
    })
    await waitFor(() => expect(screen.queryByRole('dialog')).not.toBeInTheDocument())
  })

  it('gán mẫu cho một khoa ngay trên màn hình rồi trả lại toàn viện; menu riêng của mẫu hiện mà không cần tải lại trang (quyết định 202)', async () => {
    let departmentId: string | null = null
    let inpatientForms = false
    const detail = () => ({ ...template([summary(1, 'Published')]), departmentId })
    const { calls } = mockApi({
      ...baseRoutes(session({ permissions: [Permissions.TemplatesRead, Permissions.TemplatesManage, Permissions.ConsentsRead] })),
      'GET /api/v1/features': () => ({ his: false, smartCa: false, patientSource: false, departmentsFromHis: false, inpatientForms }),
      'GET /api/v1/departments': departments,
      'GET /api/v1/consent-templates/t-1': detail,
      'GET /api/v1/consent-templates/t-1/versions/1': version(1, 'Published'),
      'PUT /api/v1/consent-templates/t-1': (request) => {
        departmentId = (request.body as { departmentId: string | null }).departmentId
        inpatientForms = departmentId !== null
        return detail()
      },
    })
    renderApp('/mau-phieu/t-1')
    const user = userEvent.setup()
    const saved = () => calls.filter((c) => c.method === 'PUT').map((c) => (c.body as { departmentId: string | null }).departmentId)

    await user.click(await screen.findByRole('button', { name: /Sửa thông tin mẫu/ }))
    let dialog = await screen.findByRole('dialog')
    await user.click(within(dialog).getByLabelText('Khoa dùng mẫu này'))
    // Khoa đã ngưng không chọn được.
    expect(await screen.findByTitle('Khoa Khám bệnh')).toBeInTheDocument()
    expect(screen.queryByTitle(/Khoa Cũ/)).not.toBeInTheDocument()
    await user.click(screen.getByTitle('Khoa Khám bệnh'))
    await user.click(within(dialog).getByRole('button', { name: 'Lưu' }))
    await waitFor(() => expect(saved()).toEqual(['d-kkb']))
    await waitFor(() => expect(screen.queryByRole('dialog')).not.toBeInTheDocument())
    expect(screen.getByText('Khoa Khám bệnh')).toBeInTheDocument()
    expect((await screen.findAllByText('Nội trú')).length).toBeGreaterThan(0)

    await user.click(screen.getByRole('button', { name: /Sửa thông tin mẫu/ }))
    dialog = await screen.findByRole('dialog')
    await user.click(within(dialog).getByLabelText('Khoa dùng mẫu này'))
    await user.click(await screen.findByTitle('Toàn viện'))
    await user.click(within(dialog).getByRole('button', { name: 'Lưu' }))
    await waitFor(() => expect(saved()).toEqual(['d-kkb', null]))
  })

  it('cấu hình ký bằng biểu mẫu: thêm bước xác nhận, chỉ ký xác nhận, đặt tên ô ký; lưu vào khối signatures', async () => {
    const { calls } = mockApi({
      ...baseRoutes(manager()),
      ...templateServer(),
      'PUT /api/v1/consent-templates/t-1/versions/2': (request) =>
        ({ ...version(2, 'Draft'), definition: (request.body as { definition: TemplateDefinition }).definition }),
    })
    renderApp('/mau-phieu/t-1')
    const user = userEvent.setup()

    await user.click(await screen.findByRole('tab', { name: 'Cấu hình ký' }))
    expect(screen.getByText('Không có bước xác nhận trung gian.')).toBeInTheDocument()

    await user.click(screen.getByRole('button', { name: /Thêm bước xác nhận/ }))
    await user.click(screen.getByLabelText('Vai trò xác nhận'))
    await user.click(await screen.findByTitle('Tiếp đón'))
    await user.type(screen.getByLabelText('Tên ô ký trên phiếu'), 'Người tư vấn (Consultant)')
    await user.click(screen.getByLabelText('Chỉ ký xác nhận (không hỏi)'))
    await user.type(screen.getByLabelText('Ô xác nhận cuối (để trống: “Nhân viên y tế”)'), 'Điều dưỡng khoa (Ward Nurse)')
    // Lời xác nhận: bật ô, giữ câu gợi ý mặc định và thêm một câu.
    await user.click(screen.getByLabelText('Có ô lời xác nhận'))
    await user.click(screen.getByRole('button', { name: /Thêm câu gợi ý/ }))
    await user.type(screen.getByLabelText('Câu gợi ý 2'), 'Tôi đã được tư vấn đầy đủ và đồng ý')
    await user.click(screen.getByRole('button', { name: 'Lưu cấu hình ký' }))

    await waitFor(() => expect(calls.some((c) => c.method === 'PUT' && c.path === '/api/v1/consent-templates/t-1/versions/2')).toBe(true))
    const saved = calls.find((c) => c.method === 'PUT' && c.path === '/api/v1/consent-templates/t-1/versions/2')!.body as {
      definition: TemplateDefinition
    }
    // Giữ nguyên phần nội dung, chỉ thay khối signatures; ô để trống không ghi (dùng nhãn mặc định).
    expect(saved.definition.sections).toEqual(definition.sections)
    expect(saved.definition.signatures).toEqual({
      hospital: 'Điều dưỡng khoa (Ward Nurse)',
      decision: 'none',
      steps: [{ key: 'step1', roleCode: 'RECEPTIONIST', label: 'Người tư vấn (Consultant)' }],
      statement: { required: true, suggestions: ['Tôi đã nghe, hiểu và đồng ý', 'Tôi đã được tư vấn đầy đủ và đồng ý'] },
    })
  })

  it('cấu hình ký: bắt buộc chọn vai trò và tên ô ký cho mỗi bước; giữ mã bước cũ khi đổi thứ tự', async () => {
    const withSteps: TemplateDefinition = {
      ...definition,
      signatures: {
        steps: [
          { key: 'screeningStaff', roleCode: 'RECEPTIONIST', label: 'Nhân viên hướng dẫn' },
          { key: 'nurse', roleCode: 'NURSE', label: 'Điều dưỡng thực hiện' },
        ],
      },
    }
    const { calls } = mockApi({
      ...baseRoutes(manager()),
      ...templateServer(),
      'GET /api/v1/consent-templates/t-1/versions/2': () => ({ ...version(2, 'Draft'), definition: withSteps }),
      'PUT /api/v1/consent-templates/t-1/versions/2': (request) => ({
        ...version(2, 'Draft'),
        definition: (request.body as { definition: TemplateDefinition }).definition,
      }),
    })
    renderApp('/mau-phieu/t-1')
    const user = userEvent.setup()

    await user.click(await screen.findByRole('tab', { name: 'Cấu hình ký' }))
    await user.click(screen.getByRole('button', { name: /Thêm bước xác nhận/ }))
    await user.click(screen.getByRole('button', { name: 'Lưu cấu hình ký' }))
    expect(await screen.findByText('Vui lòng chọn vai trò.')).toBeInTheDocument()
    expect(screen.getByText('Vui lòng nhập tên ô ký.')).toBeInTheDocument()

    await user.click(screen.getByRole('button', { name: /Xóa bước 3/ }))
    await user.click(screen.getByRole('button', { name: /Đưa bước 2 lên/ }))
    await user.click(screen.getByRole('button', { name: 'Lưu cấu hình ký' }))

    await waitFor(() => expect(calls.some((c) => c.method === 'PUT')).toBe(true))
    const saved = calls.find((c) => c.method === 'PUT')!.body as { definition: TemplateDefinition }
    expect(saved.definition.signatures?.steps?.map((step) => step.key)).toEqual(['nurse', 'screeningStaff'])
  })

  it('cấu hình ký: lưu giữ nguyên cách in ô ký trên PDF đặt trong JSON (nhân viên bên trái, tên ô ký như đã ghi, ghi chú như bản giấy TTNB)', async () => {
    const paperStyle: TemplateDefinition = {
      ...definition,
      signatures: {
        hospital: 'Nhân viên hướng dẫn/ Counseling Staff',
        hospitalFirst: true,
        plainTitles: true,
        patientHint: '(Declarant (signature, full name))',
        centerDate: true,
        paperHints: true,
        boldTitles: true,
        place: 'Tỉnh Giả Lập',
      },
    }
    const { calls } = mockApi({
      ...baseRoutes(manager()),
      ...templateServer(),
      'GET /api/v1/consent-templates/t-1/versions/2': () => ({ ...version(2, 'Draft'), definition: paperStyle }),
      'PUT /api/v1/consent-templates/t-1/versions/2': (request) => ({
        ...version(2, 'Draft'),
        definition: (request.body as { definition: TemplateDefinition }).definition,
      }),
    })
    renderApp('/mau-phieu/t-1')
    const user = userEvent.setup()

    await user.click(await screen.findByRole('tab', { name: 'Cấu hình ký' }))
    await user.click(screen.getByRole('button', { name: 'Lưu cấu hình ký' }))

    await waitFor(() => expect(calls.some((c) => c.method === 'PUT')).toBe(true))
    const saved = calls.find((c) => c.method === 'PUT')!.body as { definition: TemplateDefinition }
    expect(saved.definition.signatures).toEqual({
      hospital: 'Nhân viên hướng dẫn/ Counseling Staff',
      hospitalFirst: true,
      plainTitles: true,
      patientHint: '(Declarant (signature, full name))',
      centerDate: true,
      paperHints: true,
      boldTitles: true,
      place: 'Tỉnh Giả Lập',
    })
  })

  it('cấu hình ký: xóa một bước thì bỏ ô ký cuối phần của bước đó, các ô ký cuối phần khác giữ nguyên', async () => {
    const paragraph = (text: string) => ({ type: 'paragraph' as const, text })
    const perPart: TemplateDefinition = {
      title: 'Phiếu nhận định thử nghiệm',
      sections: [
        { title: 'Phần người bệnh', signer: 'patient', blocks: [paragraph('A')] },
        { title: 'Phần nhân viên hướng dẫn', newPage: true, signer: 'screeningStaff', blocks: [paragraph('B')] },
        { title: 'Phần điều dưỡng', newPage: true, signer: 'nurse', blocks: [paragraph('C')] },
        { title: 'Phần bác sĩ', newPage: true, signer: 'hospital', blocks: [paragraph('D')] },
      ],
      signatures: {
        decision: 'none',
        steps: [
          { key: 'screeningStaff', roleCode: 'RECEPTIONIST', label: 'Nhân viên hướng dẫn' },
          { key: 'nurse', roleCode: 'NURSE', label: 'Điều dưỡng thực hiện' },
        ],
      },
    }
    const { calls } = mockApi({
      ...baseRoutes(manager()),
      ...templateServer(),
      'GET /api/v1/consent-templates/t-1/versions/2': () => ({ ...version(2, 'Draft'), definition: perPart }),
      'PUT /api/v1/consent-templates/t-1/versions/2': (request) => ({
        ...version(2, 'Draft'),
        definition: (request.body as { definition: TemplateDefinition }).definition,
      }),
    })
    renderApp('/mau-phieu/t-1')
    const user = userEvent.setup()

    await user.click(await screen.findByRole('tab', { name: 'Cấu hình ký' }))
    await user.click(screen.getByRole('button', { name: /Xóa bước 2/ }))
    await user.click(screen.getByRole('button', { name: 'Lưu cấu hình ký' }))

    await waitFor(() => expect(calls.some((c) => c.method === 'PUT')).toBe(true))
    const saved = calls.find((c) => c.method === 'PUT')!.body as { definition: TemplateDefinition }
    expect(saved.definition.sections.map((section) => section.signer)).toEqual(['patient', 'screeningStaff', undefined, 'hospital'])
    expect(saved.definition.sections.map((section) => section.newPage)).toEqual([undefined, true, true, true])
    expect(saved.definition.signatures?.steps?.map((step) => step.key)).toEqual(['screeningStaff'])
  })

  it('xem trước: câu hỏi in thành hàng bảng (row) hiện lựa chọn trên một dòng; tiêu đề mục in đậm; khung lưu ý có tiêu đề', async () => {
    const paperLayout: TemplateDefinition = {
      title: 'Phiếu thử nghiệm',
      sections: [
        {
          title: 'Phần người bệnh tự khai',
          banner: true,
          blocks: [
            { type: 'paragraph', text: 'A - Nguy cơ té ngã (Fall risk)', heading: true },
            {
              type: 'choice',
              key: 'fallHistory',
              label: '1. Té ngã 2 lần trở lên trong 3 tháng qua',
              layout: 'row',
              options: [
                { value: 'yes', label: 'Có (Yes)' },
                { value: 'no', label: 'Không (No)' },
              ],
            },
            {
              type: 'choice',
              key: 'channel',
              label: 'Kênh liên hệ',
              options: [
                { value: 'phone', label: 'Điện thoại' },
                { value: 'email', label: 'Thư điện tử' },
              ],
            },
            { type: 'paragraph', text: 'Đoạn văn thường' },
            {
              type: 'list',
              layout: 'ordered',
              box: true,
              label: 'Xin Quý người bệnh và thân nhân lưu ý (Notice to Patients and Relatives)',
              items: ['Lưu ý thứ nhất', 'Lưu ý thứ hai'],
            },
            { type: 'list', label: 'Nhãn không in', items: ['Mục thường'] },
          ],
        },
      ],
    }
    mockApi({
      ...baseRoutes(manager()),
      ...templateServer(),
      'GET /api/v1/consent-templates/t-1/versions/2': () => ({ ...version(2, 'Draft'), definition: paperLayout }),
    })
    renderApp('/mau-phieu/t-1')

    const heading = await screen.findByText(/A - Nguy cơ té ngã/)
    expect(heading.closest('strong')).not.toBeNull()
    expect(screen.getByText('Đoạn văn thường').closest('strong')).toBeNull()
    expect(screen.getByRole('radio', { name: 'Có (Yes)' }).closest('.ant-flex')).not.toHaveClass('ant-flex-vertical')
    expect(screen.getByRole('radio', { name: 'Điện thoại' }).closest('.ant-flex')).toHaveClass('ant-flex-vertical')
    // Khung lưu ý: tiêu đề khung như PDF, các mục đánh số trong khung; danh sách thường không in nhãn (như PDF).
    const notice = screen.getByText(/Xin Quý người bệnh và thân nhân lưu ý/).closest('.ant-card')!
    expect(within(notice as HTMLElement).getAllByRole('listitem').map((item) => item.textContent)).toEqual(['Lưu ý thứ nhất', 'Lưu ý thứ hai'])
    expect(within(notice as HTMLElement).getByRole('list').tagName).toBe('OL')
    expect(screen.queryByText('Nhãn không in')).not.toBeInTheDocument()
    expect(notice).not.toContainElement(screen.getByText('Mục thường'))
  })

  it('xem trước: BMI tự tính ngay khi nhập chiều cao và cân nặng; mức BMI tự chọn theo BMI', async () => {
    const withBmi: TemplateDefinition = {
      title: 'Phiếu thử nghiệm',
      sections: [
        {
          blocks: [
            { type: 'text', key: 'height', label: 'Chiều cao (Height), cm' },
            { type: 'text', key: 'weight', label: 'Cân nặng (Weight), kg' },
            { type: 'computed', key: 'bmi', label: 'Chỉ số khối cơ thể (Body Mass Index), kg/m²', formula: 'bmi', inputs: ['weight', 'height'] },
            {
              type: 'choice',
              key: 'bmiScore',
              label: 'Giá trị BMI',
              valueFrom: 'bmi',
              options: [
                { value: 'atLeast20', label: '≥ 20', score: 0, min: 20 },
                { value: 'from18_5to20', label: '18,5 – 20,0', score: 1, min: 18.5, max: 20 },
                { value: 'below18_5', label: '< 18,5', score: 2, max: 18.5 },
              ],
            },
          ],
        },
      ],
    }
    mockApi({
      ...baseRoutes(manager()),
      ...templateServer(),
      'GET /api/v1/consent-templates/t-1/versions/2': () => ({ ...version(2, 'Draft'), definition: withBmi }),
    })
    renderApp('/mau-phieu/t-1')
    const user = userEvent.setup()

    const bmi = await screen.findByLabelText(/Chỉ số khối cơ thể/)
    expect(bmi).toHaveAttribute('readonly')
    expect(bmi).toHaveValue('')
    await user.type(screen.getByLabelText(/Chiều cao/), '165')
    await user.type(screen.getByLabelText(/Cân nặng/), '58,5')
    expect(bmi).toHaveValue('21,5')
    expect(screen.getByText(/Tự tính = cân nặng \(kg\)/)).toBeInTheDocument()

    // Mức BMI tự chọn theo BMI và bị khóa; đổi cân nặng thì đổi mức.
    expect(screen.getByRole('radio', { name: '≥ 20 (0 điểm)' })).toBeChecked()
    expect(screen.getByRole('radio', { name: '≥ 20 (0 điểm)' })).toBeDisabled()
    expect(screen.getByText('Tự chọn theo Chỉ số khối cơ thể 21,5.')).toBeInTheDocument()
    await user.clear(screen.getByLabelText(/Cân nặng/))
    await user.type(screen.getByLabelText(/Cân nặng/), '48')
    expect(bmi).toHaveValue('17,6')
    expect(screen.getByRole('radio', { name: '< 18,5 (2 điểm)' })).toBeChecked()
  })

  it('người chỉ được xem: không có nút phát hành hay tạo phiên bản, định nghĩa chỉ đọc', async () => {
    mockApi({ ...baseRoutes(reader()), ...templateServer() })
    renderApp('/mau-phieu/t-1')
    const user = userEvent.setup()

    expect(await screen.findByText('Phiên bản 2 · Nháp')).toBeInTheDocument()
    expect(screen.queryByRole('button', { name: /Phát hành/ })).not.toBeInTheDocument()
    expect(screen.queryByRole('button', { name: /Tạo phiên bản mới/ })).not.toBeInTheDocument()

    await user.click(screen.getByRole('tab', { name: 'Định nghĩa (JSON)' }))
    expect(screen.getByLabelText('Định nghĩa mẫu (JSON)')).toHaveAttribute('readonly')
    expect(screen.queryByRole('button', { name: 'Lưu phiên bản nháp' })).not.toBeInTheDocument()
  })
})
