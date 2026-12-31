import { act, screen, waitFor, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { afterEach, beforeEach, describe, expect, it } from 'vitest'
import type { ConsentFormActions, ConsentFormBundle, ConsentFormDetail, ConsentFormListItem } from '../../api/consentForms'
import type { ConsentTemplateVersion, TemplateDefinition } from '../../api/consentTemplates'
import type { EmrFormItem, EmrFormList } from '../../api/emr'
import type { PatientDetail } from '../../api/patients'
import { Permissions } from '../../auth/permissions'
import { baseRoutes, departments, session } from '../../test/fixtures'
import { json, mockApi, type ApiCall } from '../../test/mockApi'
import { renderApp } from '../../test/renderApp'

// Quyết định 202: giấy cam kết nhập viện nội trú (mẫu 40-BV2) có mục menu, danh sách và đường dẫn riêng. Dữ liệu giả lập, không phải
// người thật.
const OUTPATIENT_TITLE = 'Phiếu đăng ký khám bệnh ngoại trú'
const INPATIENT_TITLE = 'Giấy cam kết nhập viện nội trú'

const staff = (...extra: string[]) =>
  session({
    userName: 'dieuduong.demo',
    fullName: 'Điều dưỡng Demo',
    permissions: [Permissions.PatientsRead, Permissions.ConsentsRead, Permissions.ConsentsCreate, Permissions.TemplatesRead, ...extra],
  })

const features = { his: false, smartCa: false, patientSource: false, departmentsFromHis: false, inpatientForms: true }

const definition: TemplateDefinition = {
  title: 'Mẫu thử (giả lập)',
  sections: [{ blocks: [{ type: 'text', key: 'note', label: 'Ghi chú' }] }],
  signatures: { decision: 'none' },
}

const actions = (overrides: Partial<ConsentFormActions> = {}): ConsentFormActions => ({
  canEdit: false,
  canSubmit: false,
  canReturnToDraft: false,
  canCancel: false,
  canStartSigning: false,
  canConfirmStep: false,
  canConfirm: false,
  canRevoke: false,
  canReplace: false,
  ...overrides,
})

const outpatient = { templateId: 't-ngoai-tru', templateCode: 'QT-KNGT-BM03', templateName: 'Phiếu đăng ký khám (giả lập)' }
const inpatient = { templateId: 't-nhap-vien', templateCode: '40-BV2', templateName: 'Giấy cam kết nhập viện (giả lập)' }
type TemplateIdentity = typeof outpatient

const version = (template: TemplateIdentity): ConsentTemplateVersion => ({
  ...template,
  versionId: `v-${template.templateId}`,
  versionNo: 1,
  status: 'Published',
  definition,
  updatedAtUtc: '2026-12-01T02:00:00Z',
  publishedAtUtc: '2026-12-01T02:00:00Z',
})

const listItem = (id: string, template: TemplateIdentity, overrides: Partial<ConsentFormListItem> = {}): ConsentFormListItem => ({
  id,
  formNo: `PDT-2026-${id}`,
  status: 'PendingSignature',
  ...template,
  templateVersionNo: 1,
  patientId: 'p-1',
  patientName: 'Nguyễn Văn Thử (giả lập)',
  patientCode: 'BN000001',
  departmentId: 'd-noi',
  departmentName: 'Khoa Nội tổng hợp',
  createdByName: 'Điều dưỡng Demo',
  createdAtUtc: '2026-12-30T02:00:00Z',
  updatedAtUtc: '2026-12-30T02:00:00Z',
  awaitingHospital: true,
  ...overrides,
})

const detail = (id: string, template: TemplateIdentity, overrides: Partial<ConsentFormDetail> = {}): ConsentFormDetail => ({
  id,
  formNo: `PDT-2026-${id}`,
  status: 'Draft',
  ...template,
  templateVersionId: `v-${template.templateId}`,
  templateVersionNo: 1,
  hospitalSignerRoleCode: 'NURSE',
  definition,
  data: {},
  scores: {},
  issues: {},
  patient: {
    id: 'p-1',
    fullName: 'Nguyễn Văn Thử (giả lập)',
    dateOfBirth: '1985-03-12',
    gender: 'Male',
    citizenId: '001085000123',
    phoneNumber: null,
    address: null,
    patientCode: 'BN000001',
  },
  signerKind: 'Patient',
  representative: null,
  departmentId: 'd-noi',
  departmentName: 'Khoa Nội tổng hợp',
  createdByUserId: 'u-1',
  createdByName: 'Điều dưỡng Demo',
  createdAtUtc: '2026-12-30T02:00:00Z',
  updatedAtUtc: '2026-12-30T02:00:00Z',
  submittedAtUtc: null,
  completedAtUtc: null,
  cancelledAtUtc: null,
  cancelReason: null,
  revokedAtUtc: null,
  revokeReason: null,
  decision: null,
  signatures: [],
  steps: [],
  signedPdfSha256: null,
  replacesForm: null,
  replacedBy: null,
  notices: [],
  actions: actions({ canEdit: true, canSubmit: true, canCancel: true }),
  ...overrides,
})

const bundleOf = (...forms: ConsentFormDetail[]): ConsentFormBundle => ({
  bundleId: 'b-1',
  patientId: 'p-1',
  patientName: 'Nguyễn Văn Thử (giả lập)',
  forms: forms.map(({ id, formNo, status, templateId, templateCode, templateName, actions: formActions }) => ({
    id,
    formNo,
    status,
    templateId,
    templateCode,
    templateName,
    patientSigned: false,
    patientSignatureMethod: null,
    requiresDecision: false,
    nextStepLabel: null,
    actions: formActions,
  })),
  canStartSigning: false,
  canConfirm: false,
  notices: [],
})

const patient: PatientDetail = {
  id: 'p-1',
  patientCode: 'BN000001',
  fullName: 'Nguyễn Văn Thử (giả lập)',
  dateOfBirth: '1985-03-12',
  gender: 'Male',
  citizenId: '001085000123',
  oldIdNumber: null,
  citizenIdIssueDate: null,
  permanentAddress: null,
  currentAddress: null,
  phoneNumber: null,
  ethnicity: null,
  occupation: null,
  nationality: 'Việt Nam',
  healthInsuranceNumber: null,
  hisVerified: false,
  hisVerifiedAtUtc: null,
  representatives: [],
  createdAtUtc: '2026-12-01T02:00:00Z',
  updatedAtUtc: '2026-12-01T02:00:00Z',
}

const page = <T,>(items: T[]) => ({ items, page: 1, pageSize: 20, totalCount: items.length, totalPages: 1 })

const LIST = '/api/v1/consent-forms'
const AVAILABLE = '/api/v1/consent-templates/available'

const routes = (user = staff()) => ({
  ...baseRoutes(user),
  'GET /api/v1/features': features,
  // Như máy chủ: `inpatient` chọn giấy cam kết nhập viện hay các mẫu khác.
  [`GET ${LIST}`]: ({ search }: ApiCall) =>
    json(page([new URLSearchParams(search).get('inpatient') === 'true' ? listItem('f-nv', inpatient) : listItem('f-nt', outpatient)])),
  'GET /api/v1/consent-templates': [outpatient, inpatient].map(({ templateId, templateCode, templateName }) => ({
    id: templateId,
    code: templateCode,
    name: templateName,
    hospitalSignerRoleCode: 'NURSE',
    departmentId: null,
    isActive: true,
    publishedVersionNo: 1,
    publishedAtUtc: null,
    draftVersionNo: null,
    updatedAtUtc: '2026-12-01T02:00:00Z',
  })),
  'GET /api/v1/patients/p-1': patient,
  [`GET ${AVAILABLE}`]: [version(outpatient), version(inpatient)],
  'GET /api/v1/departments': departments.filter((d) => d.isActive),
})

/** Các lần gọi một địa chỉ: phần sau dấu "?". */
const searches = (calls: ApiCall[], path: string) => calls.filter((c) => c.method === 'GET' && c.path === path).map((c) => new URLSearchParams(c.search))
const gets = (calls: ApiCall[], path: string) => searches(calls, path).length

const menu = () => within(screen.getByRole('navigation', { name: 'Điều hướng chính' }))
const trail = () => within(screen.getByRole('navigation', { name: 'Vị trí' }))
const pageTitle = (name: string) => screen.findByRole('heading', { name, level: 3 })

/** Mở trang và ghi lại mọi đường dẫn đi qua sau đó: trang phiếu tự sửa địa chỉ, nên chỉ xem địa chỉ cuối thì không biết liên kết trước đó sai. */
function renderRecording(path: string) {
  const app = renderApp(path)
  const visited: string[] = []
  app.router.subscribe(({ location }) => {
    if (visited.at(-1) !== location.pathname) {
      visited.push(location.pathname)
    }
  })
  return { ...app, visited }
}

beforeEach(() => localStorage.clear())
afterEach(() => localStorage.clear())

describe('Danh sách giấy cam kết nhập viện (quyết định 202)', () => {
  it('danh sách nội trú: tiêu đề riêng, chỉ xin giấy cam kết nhập viện, không có ô lọc theo mẫu; mở phiếu, lập phiếu ở đường dẫn nội trú', async () => {
    const { calls } = mockApi(routes())
    const { router } = renderApp('/phieu-nhap-vien')
    const user = userEvent.setup()

    expect(await pageTitle(INPATIENT_TITLE)).toBeInTheDocument()
    expect(await screen.findByRole('link', { name: 'PDT-2026-f-nv' })).toHaveAttribute('href', '/phieu-nhap-vien/f-nv')
    expect(menu().getByText(INPATIENT_TITLE).closest('li')).toHaveClass('ant-menu-item-selected')
    expect(screen.getByRole('combobox', { name: 'Lọc theo trạng thái' })).toBeInTheDocument()
    expect(screen.queryByRole('combobox', { name: 'Lọc theo mẫu phiếu' })).not.toBeInTheDocument()
    expect(gets(calls, '/api/v1/consent-templates')).toBe(0)

    await user.type(screen.getByRole('searchbox', { name: 'Tìm phiếu' }), 'nguyen thu{Enter}')
    await waitFor(() => expect(searches(calls, LIST).at(-1)!.get('keyword')).toBe('nguyen thu'))
    expect(searches(calls, LIST).map((search) => search.get('inpatient'))).toEqual(['true', 'true'])

    await user.dblClick(await screen.findByText('Nguyễn Văn Thử (giả lập)'))
    expect(router.state.location.pathname).toBe('/phieu-nhap-vien/f-nv')
    await act(() => router.navigate('/phieu-nhap-vien'))
    await user.click(await screen.findByRole('button', { name: /Lập phiếu$/ }))
    expect(router.state.location.pathname).toBe('/phieu-nhap-vien/tao-moi')
  })

  it('danh sách ngoại trú: không có giấy cam kết nhập viện, ô lọc theo mẫu cũng không có mẫu này', async () => {
    const { calls } = mockApi(routes())
    const { router } = renderApp('/phieu-dong-thuan')
    const user = userEvent.setup()

    expect(await pageTitle(OUTPATIENT_TITLE)).toBeInTheDocument()
    expect(await screen.findByRole('link', { name: 'PDT-2026-f-nt' })).toHaveAttribute('href', '/phieu-dong-thuan/f-nt')
    await user.click(await screen.findByRole('combobox', { name: 'Lọc theo mẫu phiếu' }))
    const option = await screen.findByTitle('QT-KNGT-BM03 – Phiếu đăng ký khám (giả lập)')
    expect(screen.queryByTitle(/^40-BV2/)).not.toBeInTheDocument()
    await user.click(option)
    await waitFor(() => expect(searches(calls, LIST).at(-1)!.get('templateId')).toBe('t-ngoai-tru'))
    expect(searches(calls, LIST).map((search) => search.get('inpatient'))).toEqual(['false', 'false'])

    await user.click(screen.getByRole('button', { name: /Lập phiếu$/ }))
    expect(router.state.location.pathname).toBe('/phieu-dong-thuan/tao-moi')
  })

  it('đổi giữa hai mục menu: ô tìm, bộ lọc, khung chép của danh sách này không sang danh sách kia', async () => {
    const { calls } = mockApi({
      ...routes(),
      [`GET ${LIST}/f-nt/copy-info`]: {
        id: 'f-nt',
        formNo: 'PDT-2026-f-nt',
        status: 'PendingSignature',
        templateName: outpatient.templateName,
        definition,
        data: {},
        scores: {},
        patient: detail('f-nt', outpatient).patient,
        representative: null,
        citizenIdIssueDate: null,
      },
    })
    renderApp('/phieu-dong-thuan')
    const user = userEvent.setup()

    await user.type(await screen.findByRole('searchbox', { name: 'Tìm phiếu' }), 'nguyen thu{Enter}')
    await user.click(screen.getByRole('combobox', { name: 'Lọc theo trạng thái' }))
    await user.click(await screen.findByTitle('Hoàn tất'))
    await waitFor(() => expect(searches(calls, LIST).at(-1)!.get('status')).toBe('Completed'))
    await user.click(await screen.findByRole('button', { name: 'Chép thông tin phiếu PDT-2026-f-nt' }))
    expect(await screen.findByRole('region', { name: 'Chép thông tin phiếu PDT-2026-f-nt' })).toBeInTheDocument()

    await user.click(await menu().findByText('Nội trú'))
    await user.click(await menu().findByText(INPATIENT_TITLE))
    expect(await screen.findByRole('link', { name: 'PDT-2026-f-nv' })).toBeInTheDocument()
    expect(screen.getByRole('searchbox', { name: 'Tìm phiếu' })).toHaveValue('')
    expect(screen.queryByRole('region', { name: /^Chép thông tin/ })).not.toBeInTheDocument()
    expect(searches(calls, LIST).at(-1)!.toString()).toBe('page=1&pageSize=20&inpatient=true')

    await user.click(menu().getByText(OUTPATIENT_TITLE))
    expect(await screen.findByRole('link', { name: 'PDT-2026-f-nt' })).toBeInTheDocument()
    expect(searches(calls, LIST).at(-1)!.toString()).toBe('page=1&pageSize=20&inpatient=false')
  })

  it('xác nhận ngay trên danh sách nội trú: chưa đến lượt thì mở giấy ở đường dẫn nội trú', async () => {
    mockApi({ ...routes(staff(Permissions.ConsentsSign)), [`GET ${LIST}/f-nv`]: detail('f-nv', inpatient, { status: 'PendingSignature', actions: actions() }) })
    renderApp('/phieu-nhap-vien')
    const user = userEvent.setup()

    await user.click(await screen.findByRole('button', { name: /Xác nhận$/ }))
    expect(await screen.findByRole('link', { name: 'Mở phiếu' })).toHaveAttribute('href', '/phieu-nhap-vien/f-nv')
  })
})

describe('Lập giấy cam kết nhập viện (quyết định 202)', () => {
  const createButton = (code: string) => screen.findByRole('button', { name: `Lập phiếu ${code}` })
  const created = { [`POST ${LIST}`]: () => json(detail('f-moi', inpatient), 201), [`GET ${LIST}/f-moi`]: detail('f-moi', inpatient) }

  it('mở từ danh sách nội trú: chỉ có mẫu giấy cam kết nhập viện, không lập bộ; lập xong về đường dẫn nội trú', async () => {
    const { calls } = mockApi({ ...routes(), ...created })
    const { visited } = renderRecording('/phieu-nhap-vien/tao-moi?patientId=p-1')
    const user = userEvent.setup()

    expect(await pageTitle('Lập giấy cam kết nhập viện')).toBeInTheDocument()
    const create = await createButton('40-BV2')
    expect(screen.getAllByRole('button', { name: /^Lập phiếu/ })).toEqual([create])
    expect(screen.queryByRole('checkbox')).not.toBeInTheDocument()
    expect(screen.queryByRole('button', { name: /Lập bộ phiếu/ })).not.toBeInTheDocument()

    await user.click(create)
    expect(await pageTitle(inpatient.templateName)).toBeInTheDocument()
    expect(visited).toEqual(['/phieu-nhap-vien/f-moi'])
    expect(calls.find((c) => c.method === 'POST' && c.path === LIST)!.body).toEqual({
      patientId: 'p-1',
      templateId: 't-nhap-vien',
      departmentId: 'd-noi',
    })
  })

  it('mở từ hồ sơ người bệnh: vẫn có mẫu giấy cam kết nhập viện, lập xong về đường dẫn nội trú', async () => {
    mockApi({ ...routes(), ...created })
    const { visited } = renderRecording('/phieu-dong-thuan/tao-moi?patientId=p-1')
    const user = userEvent.setup()

    expect(await pageTitle('Lập phiếu')).toBeInTheDocument()
    expect(await createButton('QT-KNGT-BM03')).toBeInTheDocument()
    await user.click(await createButton('40-BV2'))
    expect(await pageTitle(inpatient.templateName)).toBeInTheDocument()
    expect(visited).toEqual(['/phieu-nhap-vien/f-moi'])
  })

  it('lập bộ phiếu: giấy cam kết nhập viện không tích sẵn, lần trước đã tích cũng vậy; lập xong mở phiếu đầu ở đường dẫn của nó', async () => {
    const forms = [detail('f-nv', inpatient, { bundleId: 'b-1' }), detail('f-nt', outpatient, { bundleId: 'b-1' })]
    const other = { ...outpatient, templateId: 't-khac', templateCode: 'TN-01', templateName: 'Phiếu té ngã (giả lập)' }
    const { calls } = mockApi({
      ...routes(),
      [`GET ${AVAILABLE}`]: [version(outpatient), version(inpatient), version(other)],
      [`POST ${LIST}/bundle`]: () => json(bundleOf(...forms), 201),
      [`GET ${LIST}/bundles/b-1`]: bundleOf(...forms),
      [`GET ${LIST}/f-nv`]: forms[0],
    })
    const first = renderApp('/phieu-dong-thuan/tao-moi?patientId=p-1')
    const user = userEvent.setup()

    const box = (code: string) => screen.findByRole('checkbox', { name: `Chọn mẫu ${code}` })
    expect(await box('QT-KNGT-BM03')).toBeChecked()
    expect(await box('TN-01')).toBeChecked()
    expect(await box('40-BV2')).not.toBeChecked()
    await user.click(await box('TN-01'))
    expect(screen.getByRole('button', { name: /Lập bộ phiếu \(1 mẫu\)/ })).toBeDisabled()
    await user.click(await box('40-BV2'))
    expect(screen.getByRole('button', { name: /Lập bộ phiếu \(2 mẫu\)/ })).toBeEnabled()
    first.unmount()

    // Máy nhớ đã bỏ mẫu TN-01, nhưng người bệnh kế tiếp có thể không nhập viện.
    const { visited } = renderRecording('/phieu-dong-thuan/tao-moi?patientId=p-1')
    expect(await box('QT-KNGT-BM03')).toBeChecked()
    expect(await box('TN-01')).not.toBeChecked()
    expect(await box('40-BV2')).not.toBeChecked()
    await user.click(await box('40-BV2'))
    await user.click(screen.getByRole('button', { name: /Lập bộ phiếu \(2 mẫu\)/ }))
    expect(await pageTitle(inpatient.templateName)).toBeInTheDocument()
    expect(visited).toEqual(['/phieu-nhap-vien/f-nv'])
    expect(calls.find((c) => c.path === `${LIST}/bundle`)!.body).toMatchObject({ templateIds: ['t-ngoai-tru', 't-nhap-vien'] })
  })

  it('đổi người bệnh ngay trên trang: giấy cam kết nhập viện đã tích cho người trước không còn tích; mẫu khác giữ như đã nhớ', async () => {
    const other = { ...outpatient, templateId: 't-khac', templateCode: 'TN-01', templateName: 'Phiếu té ngã (giả lập)' }
    mockApi({ ...routes(), [`GET ${AVAILABLE}`]: [version(outpatient), version(inpatient), version(other)], 'GET /api/v1/patients': page([patient]) })
    renderApp('/phieu-dong-thuan/tao-moi?patientId=p-1')
    const user = userEvent.setup()
    const box = (code: string) => screen.findByRole('checkbox', { name: `Chọn mẫu ${code}` })

    await user.click(await box('40-BV2'))
    await user.click(await box('TN-01'))
    expect(await box('40-BV2')).toBeChecked()
    await user.click(screen.getByRole('button', { name: 'Đổi người bệnh' }))
    await user.click(await screen.findByRole('button', { name: /^Chọn/ }))

    expect(await box('QT-KNGT-BM03')).toBeChecked()
    expect(await box('TN-01')).not.toBeChecked()
    expect(await box('40-BV2')).not.toBeChecked()
  })

  it('khoa đang chọn không có mẫu: nhắc chọn đúng "Khoa của phiếu"; chọn khoa có mẫu thì lập được', async () => {
    mockApi({
      ...routes(),
      // Mẫu nhập viện chỉ phát hành cho một khoa.
      [`GET ${AVAILABLE}`]: ({ search }: ApiCall) => json(search.includes('d-kkb') ? [version(outpatient), version(inpatient)] : [version(outpatient)]),
    })
    renderApp('/phieu-nhap-vien/tao-moi?patientId=p-1')
    const user = userEvent.setup()

    const notice = await screen.findByText('Không có mẫu giấy cam kết nhập viện nội trú cho khoa đang chọn.')
    expect(notice.closest('[role="alert"]')).toHaveTextContent('Chọn đúng “Khoa của phiếu”')
    expect(screen.queryByRole('button', { name: /^Lập phiếu/ })).not.toBeInTheDocument()

    await user.click(screen.getByLabelText('Khoa của phiếu'))
    await user.click(await screen.findByTitle('Khoa Khám bệnh'))
    expect(await createButton('40-BV2')).toBeInTheDocument()
    expect(notice).not.toBeInTheDocument()
  })

  it.each([
    ['một phiếu', () => createButton('40-BV2')],
    ['cả bộ', () => screen.findByRole('button', { name: /Lập bộ phiếu \(2 mẫu\)/ })],
  ])('người khoa khác lập %s: menu Nội trú hiện ngay, không phải tải lại trang', async (_, button) => {
    const forms = [detail('f-moi', inpatient, { bundleId: 'b-1' }), detail('f-nt', outpatient, { bundleId: 'b-1' })]
    let made = false
    const make = (body: unknown) => () => {
      made = true
      return json(body, 201)
    }
    const { calls } = mockApi({
      ...routes(),
      // Mẫu của khoa khác: chỉ khi đã lập giấy thì tài khoản này mới có menu.
      'GET /api/v1/features': () => json({ ...features, inpatientForms: made }),
      [`POST ${LIST}`]: make(forms[0]),
      [`POST ${LIST}/bundle`]: make(bundleOf(...forms)),
      [`GET ${LIST}/bundles/b-1`]: bundleOf(...forms),
      [`GET ${LIST}/f-moi`]: forms[0],
    })
    renderApp('/phieu-dong-thuan/tao-moi?patientId=p-1')
    const user = userEvent.setup()

    await user.click(await screen.findByRole('checkbox', { name: 'Chọn mẫu 40-BV2' }))
    expect(menu().queryByText('Nội trú')).not.toBeInTheDocument()
    await user.click(await button())
    expect(await pageTitle(inpatient.templateName)).toBeInTheDocument()
    await waitFor(() => expect(menu().getByText(INPATIENT_TITLE).closest('li')).toHaveClass('ant-menu-item-selected'))
    expect(gets(calls, '/api/v1/features')).toBe(2)
  })

  it.each([
    ['/phieu-nhap-vien/tao-moi', 'lap-phieu-nhap-vien'],
    ['/phieu-dong-thuan/tao-moi', 'lap-phieu'],
  ])('người bệnh chưa có hồ sơ: %s mở trang tiếp nhận kèm chỗ quay lại (%s)', async (path, next) => {
    mockApi({ ...routes(staff(Permissions.PatientsManage)), 'GET /api/v1/patients': page([]) })
    renderApp(path)

    expect(await screen.findByRole('link', { name: /Tiếp nhận người bệnh mới/ })).toHaveAttribute('href', `/nguoi-benh/tiep-nhan?tiepTheo=${next}`)
  })
})

describe('Trang một phiếu ở hai đường dẫn (quyết định 202)', () => {
  it.each([
    ['giấy cam kết nhập viện mở bằng đường dẫn ngoại trú (liên kết cũ, nhật ký)', inpatient, '/phieu-dong-thuan', '/phieu-nhap-vien', INPATIENT_TITLE],
    ['phiếu ngoại trú mở bằng đường dẫn nội trú', outpatient, '/phieu-nhap-vien', '/phieu-dong-thuan', OUTPATIENT_TITLE],
  ])('%s: sửa địa chỉ, menu sáng đúng mục, chỉ tải phiếu một lần', async (_, template, opened, own, title) => {
    const { calls } = mockApi({ ...routes(), [`GET ${LIST}/f-1`]: detail('f-1', template) })
    const { router } = renderApp(opened)
    await screen.findByRole('button', { name: /Lập phiếu$/ })

    await act(() => router.navigate(`${opened}/f-1?tu=nhat-ky#lich-su`))
    expect(await pageTitle(template.templateName)).toBeInTheDocument()
    // Phần sau đường dẫn giữ nguyên.
    await waitFor(() => expect(router.state.location).toMatchObject({ pathname: `${own}/f-1`, search: '?tu=nhat-ky', hash: '#lich-su' }))
    expect(menu().getByText(title).closest('li')).toHaveClass('ant-menu-item-selected')
    expect(trail().getByRole('link', { name: title })).toHaveAttribute('href', own)
    // Trang không dựng lại: mỗi lần tải phiếu là một dòng nhật ký.
    expect(screen.getByRole('heading', { name: template.templateName, level: 3 })).toBeInTheDocument()
    expect(gets(calls, `${LIST}/f-1`)).toBe(1)

    // Địa chỉ được thay chứ không thêm: nút Quay lại của trình duyệt về trang trước, không về địa chỉ cũ.
    await act(() => router.navigate(-1))
    expect(router.state.location.pathname).toBe(opened)
  })

  it('mở đúng đường dẫn thì địa chỉ giữ nguyên; phiếu cũ, phiếu thay thế cùng đường dẫn; lập phiếu thay thế mở ở đường dẫn nội trú', async () => {
    const { calls } = mockApi({
      ...routes(),
      [`GET ${LIST}/f-nv`]: detail('f-nv', inpatient, {
        status: 'Revoked',
        replacesForm: { id: 'f-cu', formNo: 'PDT-2026-cu' },
        replacedBy: { id: 'f-khac', formNo: 'PDT-2026-khac' },
        actions: actions({ canReplace: true }),
      }),
      [`POST ${LIST}`]: () => json(detail('f-thay', inpatient), 201),
      [`GET ${LIST}/f-thay`]: detail('f-thay', inpatient),
    })
    const { router, visited } = renderRecording('/phieu-nhap-vien/f-nv?tu=lien-ket')
    const user = userEvent.setup()

    expect(await screen.findByRole('link', { name: 'PDT-2026-cu' })).toHaveAttribute('href', '/phieu-nhap-vien/f-cu')
    expect(screen.getByRole('link', { name: 'PDT-2026-khac' })).toHaveAttribute('href', '/phieu-nhap-vien/f-khac')
    expect(router.state.location).toMatchObject({ pathname: '/phieu-nhap-vien/f-nv', search: '?tu=lien-ket' })
    expect(gets(calls, `${LIST}/f-nv`)).toBe(1)

    await user.click(screen.getByRole('button', { name: /Lập phiếu thay thế/ }))
    expect(await screen.findByText('PDT-2026-f-thay')).toBeInTheDocument()
    expect(visited).toEqual(['/phieu-nhap-vien/f-thay'])
  })

  it('bộ có cả hai loại: mỗi phiếu mở ở đường dẫn của nó; trình ký xong thì sang giấy cam kết nhập viện còn nháp', async () => {
    const forms = [detail('f-nt', outpatient, { bundleId: 'b-1' }), detail('f-nv', inpatient, { bundleId: 'b-1' })]
    mockApi({
      ...routes(),
      [`GET ${LIST}/bundles/b-1`]: bundleOf(...forms),
      [`GET ${LIST}/f-nt`]: forms[0],
      [`GET ${LIST}/f-nv`]: forms[1],
      [`PUT ${LIST}/f-nt`]: forms[0],
      [`POST ${LIST}/f-nt/submit`]: { ...forms[0], status: 'PendingSignature', actions: actions() },
    })
    const { visited } = renderRecording('/phieu-dong-thuan/f-nt')
    const user = userEvent.setup()

    expect(await screen.findByRole('link', { name: inpatient.templateName })).toHaveAttribute('href', '/phieu-nhap-vien/f-nv')
    await user.click(screen.getByRole('button', { name: /Trình ký/ }))
    expect(await pageTitle(inpatient.templateName)).toBeInTheDocument()
    expect(visited).toEqual(['/phieu-nhap-vien/f-nv'])
    expect(await screen.findByRole('link', { name: outpatient.templateName })).toHaveAttribute('href', '/phieu-dong-thuan/f-nt')
  })

  // Hai mẫu có nhiều trường trùng tên (dân tộc, địa chỉ, người nhà…): lẫn nội dung thì lưu nháp ghi đè câu trả lời của phiếu kia.
  it.each<[string, Partial<ConsentFormDetail>]>([
    ['đang soạn', {}],
    ['chờ ký, chỉ xem', { status: 'PendingSignature', actions: actions() }],
  ])('đi qua lại giữa hai phiếu của bộ (%s): mỗi phiếu hiện nội dung của nó', async (_, state) => {
    const forms = [
      detail('f-nt', outpatient, { bundleId: 'b-1', data: { note: 'Của phiếu ngoại trú' }, ...state }),
      detail('f-nv', inpatient, { bundleId: 'b-1', data: { note: 'Của giấy nhập viện' }, ...state }),
    ]
    mockApi({ ...routes(), [`GET ${LIST}/bundles/b-1`]: bundleOf(...forms), [`GET ${LIST}/f-nt`]: forms[0], [`GET ${LIST}/f-nv`]: forms[1] })
    renderApp('/phieu-dong-thuan/f-nt')
    const user = userEvent.setup()

    expect(await screen.findByLabelText('Ghi chú')).toHaveValue('Của phiếu ngoại trú')
    await user.click(await screen.findByRole('link', { name: inpatient.templateName }))
    await waitFor(() => expect(screen.getByLabelText('Ghi chú')).toHaveValue('Của giấy nhập viện'))
    await user.click(await screen.findByRole('link', { name: outpatient.templateName }))
    await waitFor(() => expect(screen.getByLabelText('Ghi chú')).toHaveValue('Của phiếu ngoại trú'))
  })
})

describe('Trang Đẩy lên HIS (quyết định 202)', () => {
  it('giấy cam kết nhập viện chung loại với phiếu đăng ký khám; số phiếu mở ở đường dẫn của từng phiếu', async () => {
    const item = (formId: string, { templateCode, templateName }: TemplateIdentity): EmrFormItem => ({
      kind: 'ConsentForm',
      formId,
      formNo: `PDT-2026-${formId}`,
      patientName: 'Nguyễn Văn Thử (giả lập)',
      patientCode: 'BN000001',
      templateCode,
      templateName,
      departmentName: 'Khoa Nội tổng hợp',
      completedAtUtc: '2026-12-30T02:00:00Z',
      encounterNo: 'TN000001',
      documentTypeName: 'Loại tài liệu (giả lập)',
      folderName: 'Thư mục (giả lập)',
      folderInpatient: templateCode === inpatient.templateCode,
      state: 'Ready',
      note: null,
      submissionId: null,
      attachmentId: null,
      sentAtUtc: null,
      sentByName: null,
      earlierVersionSent: false,
      automatic: false,
      plannedAtUtc: null,
    })
    const forms: EmrFormList = {
      target: 'Test',
      enabled: true,
      account: { target: 'Test', enabled: true, linked: false, employeeId: null, employeeName: null, linkedAtUtc: null, waitingForms: 0 },
      from: '2026-12-30',
      to: '2026-12-30',
      items: [item('f-nt', outpatient), item('f-nv', inpatient)],
      truncated: false,
      maxBatch: 10,
      auto: null,
    }
    mockApi({
      ...baseRoutes(session({ permissions: [Permissions.ConsentsRead, Permissions.EmrSend] })),
      'GET /api/v1/features': { ...features, emrFiling: true },
      'GET /api/v1/emr/forms': forms,
    })
    renderApp('/day-len-his')
    const user = userEvent.setup()

    expect(await screen.findByRole('link', { name: 'PDT-2026-f-nv' })).toHaveAttribute('href', '/phieu-nhap-vien/f-nv')
    expect(screen.getByRole('link', { name: 'PDT-2026-f-nt' })).toHaveAttribute('href', '/phieu-dong-thuan/f-nt')
    await user.click(screen.getByRole('combobox', { name: 'Loại phiếu' }))
    await user.click(await screen.findByTitle('Phiếu đăng ký khám, cam kết nhập viện'))
    expect(screen.getByRole('link', { name: 'PDT-2026-f-nv' })).toBeInTheDocument()
  })
})
