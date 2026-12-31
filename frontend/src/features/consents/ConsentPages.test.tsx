import { fireEvent, screen, waitFor, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'
import type { ConsentFormActions, ConsentFormDetail, ConsentFormListItem } from '../../api/consentForms'
import type { TemplateDefinition } from '../../api/consentTemplates'
import type { EmrFormStatus } from '../../api/emr'
import type { PatientDetail } from '../../api/patients'
import { BRAND, CONFIRM_ORANGE } from '../../app/theme'
import { Permissions } from '../../auth/permissions'
import { baseRoutes, departments, session } from '../../test/fixtures'
import { json, mockApi, problem } from '../../test/mockApi'
import { renderApp } from '../../test/renderApp'

// Dữ liệu giả lập, không phải người thật.
const nurse = () =>
  session({
    userName: 'dieuduong.demo',
    fullName: 'Điều dưỡng Demo',
    permissions: [Permissions.PatientsRead, Permissions.ConsentsRead, Permissions.ConsentsCreate, Permissions.TemplatesRead],
  })

const commitment: TemplateDefinition = {
  title: 'Giấy cam kết\nsử dụng dịch vụ',
  sections: [
    {
      title: 'II. Hình thức khám',
      blocks: [
        {
          type: 'choice',
          key: 'examType',
          label: 'Hình thức khám',
          required: true,
          options: [
            { value: 'bhyt', label: 'Khám BHYT' },
            { value: 'service', label: 'Khám dịch vụ' },
          ],
        },
        { type: 'text', key: 'insuranceNumber', label: 'Số thẻ BHYT', required: true, visibleWhen: { field: 'examType', in: ['bhyt'] } },
        { type: 'paragraph', text: 'Tôi cam kết thanh toán chi phí ngoài phạm vi BHYT.' },
        { type: 'confirm', key: 'acknowledged', label: 'Tôi đã đọc và hiểu nội dung cam kết.', required: true },
      ],
    },
  ],
}

const fallRisk: TemplateDefinition = {
  title: 'Phiếu đánh giá nguy cơ té ngã',
  sections: [
    {
      title: 'Thang điểm',
      blocks: [
        {
          type: 'choice',
          key: 'q1',
          label: '1. Tiền sử té ngã',
          options: [
            { value: 'no', label: 'Không', score: 0 },
            { value: 'yes', label: 'Có', score: 25 },
          ],
        },
        {
          type: 'choice',
          key: 'q2',
          label: '2. Đang truyền dịch',
          options: [
            { value: 'no', label: 'Không', score: 0 },
            { value: 'yes', label: 'Có', score: 20 },
          ],
        },
        {
          type: 'score',
          key: 'total',
          label: 'Tổng điểm Morse',
          sumOf: ['q1', 'q2'],
          levels: [
            { code: 'low', label: 'Nguy cơ thấp', min: 0 },
            { code: 'medium', label: 'Nguy cơ trung bình', min: 25 },
            { code: 'high', label: 'Nguy cơ cao', min: 45 },
          ],
        },
      ],
    },
  ],
}

const patient: PatientDetail = {
  id: 'p-1',
  patientCode: 'BN000125',
  fullName: 'Phạm Thị Dung',
  dateOfBirth: '1988-04-05',
  gender: 'Female',
  citizenId: '036188000125',
  oldIdNumber: null,
  citizenIdIssueDate: null,
  permanentAddress: 'Số 9 Đường Thử Nghiệm',
  currentAddress: null,
  phoneNumber: '0900000125',
  ethnicity: null,
  occupation: null,
  nationality: 'Việt Nam',
  healthInsuranceNumber: null,
  hisVerified: false,
  hisVerifiedAtUtc: null,
  representatives: [
    {
      id: 'r-1',
      fullName: 'Phạm Văn Chồng',
      relationship: 'Spouse',
      citizenId: '036085000777',
      dateOfBirth: null,
      gender: 'Male',
      phoneNumber: null,
      address: null,
    },
  ],
  createdAtUtc: '2026-11-11T02:00:00Z',
  updatedAtUtc: '2026-11-11T02:00:00Z',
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

const detail = (overrides: Partial<ConsentFormDetail> = {}): ConsentFormDetail => ({
  id: 'f-1',
  formNo: 'PDT-2026-000001',
  status: 'Draft',
  templateId: 't-ck',
  templateCode: 'CK-01',
  templateName: 'Giấy cam kết sử dụng dịch vụ khám bệnh, chữa bệnh',
  templateVersionId: 'v-1',
  templateVersionNo: 1,
  hospitalSignerRoleCode: 'RECEPTIONIST',
  definition: commitment,
  data: {},
  scores: {},
  issues: {},
  patient: {
    id: 'p-1',
    fullName: 'Phạm Thị Dung',
    dateOfBirth: '1988-04-05',
    gender: 'Female',
    citizenId: '036188000125',
    phoneNumber: '0900000125',
    address: 'Số 9 Đường Thử Nghiệm',
    patientCode: 'BN000125',
  },
  signerKind: 'Patient',
  representative: null,
  departmentId: 'd-noi',
  departmentName: 'Khoa Nội tổng hợp',
  createdByUserId: 'u-1',
  createdByName: 'Điều dưỡng Demo',
  createdAtUtc: '2026-11-11T02:00:00Z',
  updatedAtUtc: '2026-11-11T02:00:00Z',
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

const listItem: ConsentFormListItem = {
  id: 'f-1',
  formNo: 'PDT-2026-000001',
  status: 'PendingSignature',
  templateId: 't-ck',
  templateCode: 'CK-01',
  templateName: 'Giấy cam kết sử dụng dịch vụ khám bệnh, chữa bệnh',
  templateVersionNo: 1,
  patientId: 'p-1',
  patientName: 'Phạm Thị Dung',
  patientCode: 'BN000125',
  departmentId: 'd-noi',
  departmentName: 'Khoa Nội tổng hợp',
  createdByName: 'Điều dưỡng Demo',
  createdAtUtc: '2026-11-11T02:00:00Z',
  updatedAtUtc: '2026-11-11T02:00:00Z',
  awaitingHospital: true,
}

const page = <T,>(items: T[]) => ({ items, page: 1, pageSize: 20, totalCount: items.length, totalPages: 1 })

describe('Danh sách phiếu (màn hình 3)', () => {
  it('hiển thị phiếu với trạng thái, lọc theo trạng thái gửi lên máy chủ', async () => {
    const { calls } = mockApi({
      ...baseRoutes(nurse()),
      'GET /api/v1/consent-forms': page([listItem]),
      'GET /api/v1/consent-templates': [],
    })
    renderApp('/phieu-dong-thuan')
    const user = userEvent.setup()

    expect(await screen.findByRole('link', { name: 'PDT-2026-000001' })).toHaveAttribute('href', '/phieu-dong-thuan/f-1')
    expect(screen.getByText('Chờ ký')).toBeInTheDocument()
    expect(screen.getByText('Tổng 1 phiếu')).toBeInTheDocument()

    await user.click(screen.getByRole('combobox', { name: 'Lọc theo trạng thái' }))
    await user.click(await screen.findByTitle('Hoàn tất'))

    await waitFor(() => expect(calls.some((c) => c.path === '/api/v1/consent-forms' && c.search.includes('status=Completed'))).toBe(true))
  })
})

describe('Lập phiếu (màn hình 4–5)', () => {
  it('từ hồ sơ người bệnh: chọn mẫu đang phát hành rồi tạo phiếu nháp', async () => {
    const { calls } = mockApi({
      ...baseRoutes(nurse()),
      'GET /api/v1/patients/p-1': patient,
      'GET /api/v1/consent-templates/available': [
        { templateId: 't-ck', templateCode: 'CK-01', templateName: 'Giấy cam kết', versionId: 'v-1', versionNo: 1, status: 'Published', definition: commitment, updatedAtUtc: '', publishedAtUtc: '' },
      ],
      'GET /api/v1/departments': departments.filter((d) => d.isActive),
      'POST /api/v1/consent-forms': () => json(detail(), 201),
      'GET /api/v1/consent-forms/f-1': detail(),
    })
    const { router } = renderApp('/phieu-dong-thuan/tao-moi?patientId=p-1')
    const user = userEvent.setup()

    expect(await screen.findByText('Phạm Thị Dung')).toBeInTheDocument()
    await user.click(await screen.findByRole('button', { name: 'Lập phiếu CK-01' }))

    await waitFor(() => expect(router.state.location.pathname).toBe('/phieu-dong-thuan/f-1'))
    // Mặc định khoa của người lập.
    expect(calls.find((c) => c.method === 'POST' && c.path === '/api/v1/consent-forms')!.body).toEqual({
      patientId: 'p-1',
      templateId: 't-ck',
      departmentId: 'd-noi',
    })
  })

  // Quyết định 41: người bệnh chia theo khoa.
  it('lập phiếu chưa chọn người bệnh: tìm không ra thì hướng dẫn tìm bằng đúng mã người bệnh hoặc đủ 12 số CCCD', async () => {
    mockApi({
      ...baseRoutes(nurse()),
      'GET /api/v1/patients': { items: [], page: 1, pageSize: 8, totalCount: 0, totalPages: 0 },
      'GET /api/v1/departments': departments.filter((d) => d.isActive),
    })
    renderApp('/phieu-dong-thuan/tao-moi')

    expect(
      await screen.findByText(/Không có người bệnh phù hợp\. Danh sách chỉ có người bệnh có phiếu ở khoa của bạn/),
    ).toHaveTextContent('Người bệnh khác: tìm bằng đúng mã người bệnh hoặc đủ 12 số CCCD.')
  })

  it('chọn khoa của phiếu khác khoa mình: tải mẫu của khoa đó và lập phiếu cho khoa đó', async () => {
    const { calls } = mockApi({
      ...baseRoutes(nurse()),
      'GET /api/v1/patients/p-1': patient,
      'GET /api/v1/consent-templates/available': [
        { templateId: 't-ck', templateCode: 'CK-01', templateName: 'Giấy cam kết', versionId: 'v-1', versionNo: 1, status: 'Published', definition: commitment, updatedAtUtc: '', publishedAtUtc: '' },
      ],
      'GET /api/v1/departments': departments.filter((d) => d.isActive),
      'POST /api/v1/consent-forms': () => json(detail({ departmentId: 'd-kkb' }), 201),
      'GET /api/v1/consent-forms/f-1': detail({ departmentId: 'd-kkb' }),
    })
    const { router } = renderApp('/phieu-dong-thuan/tao-moi?patientId=p-1')
    const user = userEvent.setup()

    await user.click(await screen.findByLabelText('Khoa của phiếu'))
    await user.click(await screen.findByTitle('Khoa Khám bệnh'))
    await waitFor(() =>
      expect(calls.some((c) => c.path === '/api/v1/consent-templates/available' && c.search === '?departmentId=d-kkb')).toBe(true),
    )
    await user.click(await screen.findByRole('button', { name: 'Lập phiếu CK-01' }))

    await waitFor(() => expect(router.state.location.pathname).toBe('/phieu-dong-thuan/f-1'))
    expect(calls.find((c) => c.method === 'POST' && c.path === '/api/v1/consent-forms')!.body).toMatchObject({ departmentId: 'd-kkb' })
  })

  it('lưu ý của phiếu (ví dụ số thẻ BHYT mã cũ 15 ký tự) hiện cố định trên phiếu nháp vừa lập, không lặp thông báo nổi', async () => {
    const notice = 'Số thẻ BHYT trong hồ sơ người bệnh là mã cũ 15 ký tự. Mã cũ vẫn được chấp nhận, nhưng nên cập nhật hồ sơ sang mã thẻ mới 17 ký tự.'
    mockApi({
      ...baseRoutes(nurse()),
      'GET /api/v1/patients/p-1': patient,
      'GET /api/v1/consent-templates/available': [
        { templateId: 't-ck', templateCode: 'CK-01', templateName: 'Giấy cam kết', versionId: 'v-1', versionNo: 1, status: 'Published', definition: commitment, updatedAtUtc: '', publishedAtUtc: '' },
      ],
      'GET /api/v1/departments': departments.filter((d) => d.isActive),
      'POST /api/v1/consent-forms': () => json(detail({ notices: [notice] }), 201),
      'GET /api/v1/consent-forms/f-1': detail({ notices: [notice] }),
    })
    const { router } = renderApp('/phieu-dong-thuan/tao-moi?patientId=p-1')
    const user = userEvent.setup()

    await user.click(await screen.findByRole('button', { name: 'Lập phiếu CK-01' }))

    await waitFor(() => expect(router.state.location.pathname).toBe('/phieu-dong-thuan/f-1'))
    expect(await screen.findByText(notice)).toBeInTheDocument()
    expect(screen.getAllByText(notice)).toHaveLength(1)
  })
})

describe('Lập phiếu: lấy người bệnh từ hệ thống bệnh viện', () => {
  const staff = () =>
    session({
      userName: 'dieuduong.demo',
      fullName: 'Điều dưỡng Demo',
      permissions: [Permissions.PatientsRead, Permissions.PatientsManage, Permissions.ConsentsRead, Permissions.ConsentsCreate, Permissions.TemplatesRead],
    })
  const available = [
    { templateId: 't-ck', templateCode: 'CK-01', templateName: 'Giấy cam kết', versionId: 'v-1', versionNo: 1, status: 'Published', definition: commitment, updatedAtUtc: '', publishedAtUtc: '' },
  ]
  const source = {
    patientCode: 'BN000125',
    fullName: 'Phạm Thị Dung',
    dateOfBirth: '1988-04-05',
    gender: 'Female',
    citizenId: '036188000125',
    phoneNumber: null,
    permanentAddress: 'Số 9 Đường Thử Nghiệm',
    currentAddress: null,
    ethnicity: null,
    occupation: null,
    nationality: null,
    healthInsuranceNumber: null,
    citizenIdIssueDate: '2021-06-01',
    oldIdNumber: null,
  }
  const routes = (lookup: object) => ({
    ...baseRoutes(staff()),
    'GET /api/v1/features': { his: false, smartCa: false, patientSource: true },
    'GET /api/v1/patients': page([]),
    'GET /api/v1/patients/p-1': patient,
    'GET /api/v1/consent-templates/available': available,
    'GET /api/v1/departments': departments.filter((d) => d.isActive),
    'POST /api/v1/patients/lookup-source': lookup,
  })

  it('đã có hồ sơ: chọn luôn người bệnh, không phải tạo lại', async () => {
    mockApi(routes({ status: 'Found', patient: source, existingPatient: patient }))
    renderApp('/phieu-dong-thuan/tao-moi')
    const user = userEvent.setup()

    await user.type(await screen.findByLabelText('Mã người bệnh cần tra'), 'BN000125{Enter}')

    expect(await screen.findByRole('button', { name: 'Đổi người bệnh' })).toBeInTheDocument()
    expect(await screen.findByRole('button', { name: 'Lập phiếu CK-01' })).toBeInTheDocument()
  })

  const searchBox = () => screen.findByPlaceholderText('Tìm theo họ tên, mã người bệnh hoặc số CCCD')

  it('ô tìm hồ sơ: gõ mã chưa có hồ sơ thì tự lấy từ hệ thống bệnh viện (quyết định 162)', async () => {
    const { calls } = mockApi(routes({ status: 'Found', patient: source, existingPatient: null }))
    renderApp('/phieu-dong-thuan/tao-moi')
    const user = userEvent.setup()

    await user.type(await searchBox(), ' BN000125 {Enter}')
    const dialog = await screen.findByRole('dialog', { name: 'Lưu hồ sơ người bệnh' })
    expect(within(dialog).getByLabelText('Họ và tên')).toHaveValue('Phạm Thị Dung')
    expect(calls.filter((c) => c.path === '/api/v1/patients/lookup-source').map((c) => c.body)).toEqual([{ patientCode: 'BN000125' }])
  })

  it('ô tìm hồ sơ: đủ 12 số thì tra theo CCCD; hệ thống bệnh viện không có thì báo rõ; họ tên không tra', async () => {
    const { calls } = mockApi(routes({ status: 'NotFound', patient: null, existingPatient: null }))
    renderApp('/phieu-dong-thuan/tao-moi')
    const user = userEvent.setup()
    const lookups = () => calls.filter((c) => c.path === '/api/v1/patients/lookup-source').map((c) => c.body)

    await user.type(await searchBox(), 'Dung{Enter}')
    await waitFor(() => expect(calls.some((c) => c.path === '/api/v1/patients' && c.search.includes('Dung'))).toBe(true))
    expect(lookups()).toEqual([])

    await user.clear(await searchBox())
    await user.type(await searchBox(), '036188000125{Enter}')
    expect(await screen.findByText(/Không tìm thấy người bệnh trong hệ thống bệnh viện/)).toBeInTheDocument()
    expect(lookups()).toEqual([{ citizenId: '036188000125' }])
  })

  it('ô tìm hồ sơ: hồ sơ đang ngưng sử dụng thì báo, không chọn để lập phiếu (quyết định 164)', async () => {
    mockApi(routes({ status: 'Found', patient: source, existingPatient: { ...patient, deactivatedAtUtc: '2026-12-28T02:00:00Z' } }))
    renderApp('/phieu-dong-thuan/tao-moi')
    const user = userEvent.setup()

    await user.type(await searchBox(), 'BN000125{Enter}')
    expect(await screen.findByText(/đang ngưng sử dụng, không lập phiếu mới được/)).toBeInTheDocument()
    expect(screen.queryByRole('button', { name: 'Đổi người bệnh' })).not.toBeInTheDocument()
  })

  it('ô tìm hồ sơ: đã có hồ sơ thì hiện trong danh sách, không tra hệ thống bệnh viện', async () => {
    const listed = { id: 'p-1', patientCode: 'BN000125', fullName: 'Phạm Thị Dung', dateOfBirth: '1988-04-05', gender: 'Female', citizenIdMasked: '0361******25' }
    const { calls } = mockApi({
      ...routes({ status: 'Found', patient: source, existingPatient: null }),
      'GET /api/v1/patients': page([listed]),
    })
    renderApp('/phieu-dong-thuan/tao-moi')
    const user = userEvent.setup()

    await user.type(await searchBox(), 'BN000125{Enter}')
    await waitFor(() => expect(calls.some((c) => c.path === '/api/v1/patients' && c.search.includes('BN000125'))).toBe(true))
    expect(await screen.findByRole('button', { name: 'Chọn Phạm Thị Dung' })).toBeInTheDocument()
    expect(calls.some((c) => c.path === '/api/v1/patients/lookup-source')).toBe(false)
  })

  it('chưa có hồ sơ: điền sẵn, chỉ nhập phần thiếu, lưu rồi chọn ngay để lập phiếu', async () => {
    const { calls } = mockApi({
      ...routes({ status: 'Found', patient: source, existingPatient: null }),
      'POST /api/v1/patients': () => json(patient, 201),
    })
    renderApp('/phieu-dong-thuan/tao-moi')
    const user = userEvent.setup()

    await user.type(await screen.findByLabelText('Mã người bệnh cần tra'), 'BN000125{Enter}')
    const dialog = await screen.findByRole('dialog', { name: 'Lưu hồ sơ người bệnh' })
    expect(within(dialog).getByLabelText('Họ và tên')).toHaveValue('Phạm Thị Dung')
    expect(within(dialog).getByText(/Chỉ cần bổ sung nếu có: .*Số điện thoại/)).toBeInTheDocument()
    await user.type(within(dialog).getByLabelText('Số điện thoại'), '0900000125')
    await user.click(within(dialog).getByRole('button', { name: /Lưu và chọn người bệnh/ }))

    expect(await screen.findByRole('button', { name: 'Lập phiếu CK-01' })).toBeInTheDocument()
    expect(calls.find((c) => c.method === 'POST' && c.path === '/api/v1/patients')!.body).toMatchObject({
      fullName: 'Phạm Thị Dung',
      citizenId: '036188000125',
      citizenIdIssueDate: '2021-06-01',
      permanentAddress: 'Số 9 Đường Thử Nghiệm',
      phoneNumber: '0900000125',
      patientCode: 'BN000125',
    })
  })
})

describe('Soạn và trình ký phiếu (màn hình 5, 8)', () => {
  it('trường chỉ hiện khi đủ điều kiện; lưu nháp gửi nội dung và người ký', async () => {
    const { calls } = mockApi({
      ...baseRoutes(nurse()),
      'GET /api/v1/consent-forms/f-1': detail(),
      'GET /api/v1/patients/p-1': patient,
      'PUT /api/v1/consent-forms/f-1': (call) => detail({ data: (call.body as { data: Record<string, string> }).data }),
    })
    renderApp('/phieu-dong-thuan/f-1')
    const user = userEvent.setup()

    await screen.findByText('Nội dung phiếu')
    expect(screen.queryByLabelText('Số thẻ BHYT')).not.toBeInTheDocument()
    await user.click(screen.getByRole('radio', { name: 'Khám BHYT' }))
    await user.type(await screen.findByLabelText(/^Số thẻ BHYT/), 'GD4790000000125')
    await user.click(screen.getByRole('checkbox', { name: 'Tôi đã đọc và hiểu nội dung cam kết.' }))
    await user.click(screen.getByRole('radio', { name: 'Người đại diện ký thay' }))
    await user.click(screen.getByRole('combobox', { name: 'Người đại diện ký thay' }))
    await user.click(await screen.findByTitle('Phạm Văn Chồng – Vợ/Chồng'))
    await user.click(screen.getByRole('button', { name: /Lưu nháp/ }))

    await waitFor(() => expect(calls.some((c) => c.method === 'PUT')).toBe(true))
    expect(calls.find((c) => c.method === 'PUT')!.body).toEqual({
      data: { examType: 'bhyt', insuranceNumber: 'GD4790000000125', acknowledged: true },
      signerKind: 'Representative',
      representativeId: 'r-1',
    })
  })

  it('trình ký thiếu thông tin: hiện lỗi của máy chủ ngay tại trường', async () => {
    mockApi({
      ...baseRoutes(nurse()),
      'GET /api/v1/consent-forms/f-1': detail(),
      'GET /api/v1/patients/p-1': patient,
      'PUT /api/v1/consent-forms/f-1': detail(),
      'POST /api/v1/consent-forms/f-1/submit': () =>
        problem(400, 'Phiếu chưa đủ thông tin để trình ký.', {
          code: 'consent_forms.incomplete',
          errors: { examType: ['Vui lòng chọn một phương án.'], acknowledged: ['Cần xác nhận nội dung này.'] },
        }),
    })
    renderApp('/phieu-dong-thuan/f-1')
    const user = userEvent.setup()

    await user.click(await screen.findByRole('button', { name: /Trình ký/ }))

    expect(await screen.findByText('Cần xác nhận nội dung này.')).toBeInTheDocument()
    expect(screen.getByText('Vui lòng chọn một phương án.')).toBeInTheDocument()
    expect(screen.getByText('Còn 2 mục chưa đạt yêu cầu; xem các ô được đánh dấu đỏ.')).toBeInTheDocument()

    // Sửa ô nào thì lỗi cũ của ô đó mất ngay, không chờ trình ký lại.
    await user.click(screen.getByRole('radio', { name: 'Khám dịch vụ' }))
    expect(screen.getByText('Còn 1 mục chưa đạt yêu cầu; xem các ô được đánh dấu đỏ.')).toBeInTheDocument()
    // Dòng lỗi biến mất sau hiệu ứng của antd.
    await waitFor(() => expect(screen.queryByText('Vui lòng chọn một phương án.')).not.toBeInTheDocument())
    await user.click(screen.getByRole('checkbox', { name: 'Tôi đã đọc và hiểu nội dung cam kết.' }))
    expect(screen.queryByText(/mục chưa đạt yêu cầu/)).not.toBeInTheDocument()
  })

  it('thuộc tính trống dạng null trong định nghĩa được hiểu là "không có"', async () => {
    // Như JSON máy chủ có thể trả: lựa chọn không tính điểm, bảng không giới hạn số dòng.
    const withNulls = JSON.parse(`{
      "title": "Phiếu thử", "subtitle": null, "signatures": null,
      "sections": [{ "title": null, "blocks": [
        { "type": "choice", "key": "q", "label": "Câu hỏi", "required": false, "visibleWhen": null,
          "options": [{ "value": "a", "label": "Phương án A", "score": null }, { "value": "b", "label": "Phương án B", "score": null }] },
        { "type": "repeater", "key": "people", "label": "Người được giải thích", "maxItems": null, "minItems": null, "visibleWhen": null,
          "columns": [{ "key": "name", "label": "Họ tên", "required": false, "maxLength": null, "pattern": null }] }
      ] }]
    }`) as TemplateDefinition
    mockApi({
      ...baseRoutes(nurse()),
      'GET /api/v1/consent-forms/f-1': detail({ definition: withNulls }),
      'GET /api/v1/patients/p-1': patient,
    })
    renderApp('/phieu-dong-thuan/f-1')
    const user = userEvent.setup()

    expect(await screen.findByRole('radio', { name: 'Phương án A' })).toBeInTheDocument()
    expect(screen.queryByText(/điểm/)).not.toBeInTheDocument()
    await user.click(screen.getByRole('button', { name: /Thêm dòng/ }))
    await user.click(screen.getByRole('button', { name: /Thêm dòng/ }))
    expect(screen.getByLabelText('Họ tên (dòng 2)')).toBeInTheDocument()
    expect(screen.getByRole('button', { name: /Thêm dòng/ })).toBeEnabled()
  })

  it('thang điểm: tổng điểm và mức nguy cơ cập nhật ngay khi chọn', async () => {
    mockApi({
      ...baseRoutes(nurse()),
      'GET /api/v1/consent-forms/f-1': detail({ definition: fallRisk, templateCode: 'TN-01' }),
      'GET /api/v1/patients/p-1': patient,
    })
    renderApp('/phieu-dong-thuan/f-1')
    const user = userEvent.setup()

    const score = await screen.findByRole('status', { name: 'Tổng điểm Morse' })
    expect(within(score).getByText('trả lời đủ các câu để tính điểm')).toBeInTheDocument()
    const [q1Yes, q2Yes] = screen.getAllByRole('radio', { name: /Có/ })
    await user.click(q1Yes)
    await user.click(screen.getAllByRole('radio', { name: /Không/ })[1])
    expect(within(score).getByText('25 điểm')).toBeInTheDocument()
    expect(within(score).getByText('Nguy cơ trung bình')).toBeInTheDocument()

    await user.click(q2Yes)
    expect(within(score).getByText('45 điểm')).toBeInTheDocument()
    expect(within(score).getByText('Nguy cơ cao')).toBeInTheDocument()
  })
})

/**
 * Khi chạy test, antd gán cùng id "test-id" cho tiêu đề mọi hộp thoại (ở trình duyệt thật id là duy nhất),
 * nên khi trang có hơn một hộp thoại thì không tra được theo tên; tìm hộp thoại theo nội dung bên trong.
 */
async function findDialogWith(text: string): Promise<HTMLElement> {
  const dialog = (await screen.findByText(text)).closest<HTMLElement>('[role="dialog"]')
  expect(dialog).not.toBeNull()
  return dialog as HTMLElement
}

describe('Phiếu chờ ký', () => {
  beforeEach(() => {
    vi.stubGlobal('URL', Object.assign(URL, { createObjectURL: vi.fn(() => 'blob:pdf'), revokeObjectURL: vi.fn() }))
  })

  afterEach(() => {
    vi.unstubAllGlobals()
  })

  const pending = () =>
    detail({
      status: 'PendingSignature',
      data: { examType: 'service', acknowledged: true },
      submittedAtUtc: '2026-11-11T03:00:00Z',
      actions: actions({ canReturnToDraft: true, canCancel: true, canStartSigning: true }),
    })

  it('chỉ xem; xem PDF; hủy phải có lý do', async () => {
    let current = pending()
    const { calls } = mockApi({
      ...baseRoutes(nurse()),
      'GET /api/v1/consent-forms/f-1': () => current,
      'POST /api/v1/consent-forms/f-1/cancel': (call) =>
        (current = detail({
          status: 'Cancelled',
          cancelReason: (call.body as { reason: string }).reason,
          cancelledAtUtc: '2026-11-11T04:00:00Z',
          actions: actions(),
        })),
      'GET /api/v1/consent-forms/f-1/pdf': () => new Response('%PDF-1.7', { headers: { 'Content-Type': 'application/pdf' } }),
    })
    renderApp('/phieu-dong-thuan/f-1')
    const user = userEvent.setup()

    expect(await screen.findByText('Phiếu đang chờ ký')).toBeInTheDocument()
    expect(screen.getByRole('radio', { name: 'Khám dịch vụ' })).toBeDisabled()
    expect(screen.queryByRole('button', { name: /Lưu nháp/ })).not.toBeInTheDocument()

    await user.click(screen.getByRole('button', { name: /Xem PDF/ }))
    expect(await screen.findByTitle('PDF phiếu PDT-2026-000001')).toHaveAttribute('src', 'blob:pdf')
    await user.click(within(screen.getByRole('dialog', { name: 'PDF phiếu PDT-2026-000001' })).getByRole('button', { name: 'Đóng' }))

    await user.click(screen.getByRole('button', { name: /Hủy phiếu/ }))
    const dialog = await findDialogWith('Phiếu đã hủy không dùng được nữa; muốn làm lại thì lập phiếu mới.')
    expect(within(dialog).getByText('Hủy phiếu PDT-2026-000001')).toBeInTheDocument()
    const confirm = within(dialog).getByRole('button', { name: 'Hủy phiếu' })
    const reason = within(dialog).getByLabelText('Lý do hủy')
    expect(confirm).toBeDisabled()
    await user.type(reason, 'Lập')
    expect(confirm).toBeDisabled()
    await user.type(reason, ' nhầm người bệnh')
    await user.click(confirm)

    await waitFor(() => expect(calls.find((c) => c.path === '/api/v1/consent-forms/f-1/cancel')?.body).toEqual({ reason: 'Lập nhầm người bệnh' }))
    expect(await screen.findByText('Đã hủy')).toBeInTheDocument()
    // Lý do hủy ở phần thông tin phiếu và trong lịch sử phiếu.
    expect(screen.getAllByText(/Lập nhầm người bệnh/)).toHaveLength(2)
    expect(screen.getByText('Hủy phiếu: Lập nhầm người bệnh')).toBeInTheDocument()
    expect(screen.queryByRole('button', { name: /Hủy phiếu/ })).not.toBeInTheDocument()
  })


  it('điện thoại không hiện được PDF trong trang (Chrome, Samsung Internet trên Android): Xem PDF nhắc tải file thay cho khung trống, có nút Tải PDF (quyết định 124)', async () => {
    const { calls } = mockApi({
      ...baseRoutes(nurse()),
      'GET /api/v1/consent-forms/f-1': pending(),
      'GET /api/v1/consent-forms/f-1/pdf': () => new Response('%PDF-1.7', { headers: { 'Content-Type': 'application/pdf' } }),
    })
    Object.defineProperty(navigator, 'pdfViewerEnabled', { value: false, configurable: true })
    try {
      renderApp('/phieu-dong-thuan/f-1')
      const user = userEvent.setup()

      await user.click(await screen.findByRole('button', { name: /Xem PDF/ }))
      const pdf = await screen.findByRole('dialog', { name: 'PDF phiếu PDT-2026-000001' })
      expect(await within(pdf).findByText('Trình duyệt trên thiết bị này không hiện được PDF ngay trong trang.')).toBeInTheDocument()
      expect(within(pdf).getByText(/Bấm Tải PDF để tải file về máy, rồi mở bằng ứng dụng xem PDF/)).toBeInTheDocument()
      // Không còn khung xem để trống.
      expect(screen.queryByTitle('PDF phiếu PDT-2026-000001')).not.toBeInTheDocument()
      const download = within(pdf).getByRole('button', { name: /Tải PDF/ }).closest('a')
      expect(download).toHaveAttribute('download', 'PDT-2026-000001.pdf')
      expect(download).toHaveAttribute('href', 'blob:pdf')
      expect(calls.filter((c) => c.path === '/api/v1/consent-forms/f-1/pdf')).toHaveLength(1)
    } finally {
      Reflect.deleteProperty(navigator, 'pdfViewerEnabled')
    }
  })
  it('trả về nháp thì soạn lại được, giữ nội dung đã nhập', async () => {
    let current = pending()
    const { calls } = mockApi({
      ...baseRoutes(nurse()),
      'GET /api/v1/consent-forms/f-1': () => current,
      'GET /api/v1/patients/p-1': patient,
      'POST /api/v1/consent-forms/f-1/return-to-draft': () => (current = detail({ data: { examType: 'service', acknowledged: true } })),
    })
    renderApp('/phieu-dong-thuan/f-1')
    const user = userEvent.setup()

    await user.click(await screen.findByRole('button', { name: /Trả về nháp/ }))
    await user.click(await screen.findByRole('button', { name: 'Trả về nháp' }))

    expect(await screen.findByRole('button', { name: /Lưu nháp/ })).toBeInTheDocument()
    expect(calls.some((c) => c.method === 'POST' && c.path === '/api/v1/consent-forms/f-1/return-to-draft')).toBe(true)
    expect(screen.getByRole('radio', { name: 'Khám dịch vụ' })).toBeEnabled()
    expect(screen.getByRole('radio', { name: 'Khám dịch vụ' })).toBeChecked()
    expect(screen.queryByText('Phiếu đang chờ ký')).not.toBeInTheDocument()
  })
})

/** jsdom không vẽ được canvas: giả lập phần vẽ và ảnh xuất ra của khung ký. */
function mockCanvas() {
  const context = { setTransform: vi.fn(), fillRect: vi.fn(), clearRect: vi.fn(), beginPath: vi.fn(), moveTo: vi.fn(), lineTo: vi.fn(), stroke: vi.fn() }
  vi.spyOn(HTMLCanvasElement.prototype, 'getContext').mockReturnValue(context as never)
  vi.spyOn(HTMLCanvasElement.prototype, 'toDataURL').mockReturnValue('data:image/png;base64,TkhBTl9WSUVOX0tZ')
  vi.spyOn(HTMLCanvasElement.prototype, 'getBoundingClientRect').mockReturnValue(
    { left: 0, top: 0, right: 600, bottom: 200, width: 600, height: 200, x: 0, y: 0, toJSON: () => ({}) } as DOMRect,
  )
}

/** Nhân viên ký một nét vào khung ký trong hộp thoại xác nhận. */
async function staffSigns(dialogName: RegExp | HTMLElement) {
  const dialog = dialogName instanceof HTMLElement ? dialogName : await screen.findByRole('dialog', { name: dialogName })
  const canvas = within(dialog).getByRole('img', { name: /Khung ký tên/ })
  fireEvent.pointerDown(canvas, { clientX: 40, clientY: 120, pointerId: 1, pointerType: 'mouse' })
  fireEvent.pointerMove(canvas, { clientX: 160, clientY: 80, pointerId: 1, pointerType: 'mouse' })
  fireEvent.pointerMove(canvas, { clientX: 260, clientY: 140, pointerId: 1, pointerType: 'mouse' })
  fireEvent.pointerUp(canvas, { clientX: 260, clientY: 140, pointerId: 1, pointerType: 'mouse' })
  return dialog
}

describe('Ký, hoàn tất, thu hồi (Sprint 4)', () => {
  beforeEach(() => mockCanvas())
  afterEach(() => vi.restoreAllMocks())

  const patientSignature = {
    role: 'Patient' as const,
    method: 'Handwritten' as const,
    signerName: 'Phạm Thị Dung',
    signerTitle: null,
    signedAtUtc: '2026-11-11T03:05:00Z',
  }
  const hospitalSignature = {
    role: 'Hospital' as const,
    method: 'AccountConfirmation' as const,
    signerName: 'Tiếp đón Demo',
    signerTitle: 'Nhân viên tiếp đón',
    signedAtUtc: '2026-11-11T03:06:00Z',
  }
  const signedByPatient = (canConfirm: boolean) =>
    detail({
      status: 'PendingSignature',
      data: { examType: 'service', acknowledged: true },
      submittedAtUtc: '2026-11-11T03:00:00Z',
      decision: 'Agreed',
      signatures: [patientSignature],
      actions: actions({ canReturnToDraft: true, canCancel: true, canConfirm }),
    })
  const completed = (overrides: Partial<ConsentFormDetail> = {}) =>
    detail({
      status: 'Completed',
      data: { examType: 'service', acknowledged: true },
      submittedAtUtc: '2026-11-11T03:00:00Z',
      completedAtUtc: '2026-11-11T03:06:00Z',
      decision: 'Agreed',
      signatures: [patientSignature, hospitalSignature],
      signedPdfSha256: 'ab'.repeat(32),
      actions: actions({ canRevoke: true }),
      ...overrides,
    })

  it('có chữ ký mẫu: xác nhận bằng chữ ký mẫu, không cần vẽ; vẫn chọn ký tay lần này được', async () => {
    URL.createObjectURL = vi.fn(() => 'blob:chu-ky-mau')
    URL.revokeObjectURL = vi.fn()
    let current = signedByPatient(true)
    const { calls } = mockApi({
      ...baseRoutes(nurse()),
      'GET /api/v1/consent-forms/f-1': () => current,
      'GET /api/v1/account/signature-specimen': () => new Response('PNG-gia-lap', { headers: { 'Content-Type': 'image/png' } }),
      'POST /api/v1/consent-forms/f-1/complete': () => (current = completed({ actions: actions() })),
    })
    renderApp('/phieu-dong-thuan/f-1')
    const user = userEvent.setup()

    await user.click(await screen.findByRole('button', { name: /Xác nhận và hoàn tất/ }))
    const dialog = await screen.findByRole('dialog', { name: /Ký xác nhận và hoàn tất phiếu/ })
    expect(await within(dialog).findByRole('img', { name: 'Chữ ký mẫu của bạn' })).toHaveAttribute('src', 'blob:chu-ky-mau')
    expect(within(dialog).queryByRole('img', { name: /Khung ký tên/ })).not.toBeInTheDocument()

    // Chọn ký tay rồi quay lại dùng chữ ký mẫu.
    await user.click(within(dialog).getByRole('button', { name: 'Ký tay lần này' }))
    expect(within(dialog).getByRole('img', { name: /Khung ký tên/ })).toBeInTheDocument()
    expect(within(dialog).getByRole('button', { name: 'Ký và hoàn tất' })).toBeDisabled()
    await user.click(within(dialog).getByRole('button', { name: 'Dùng chữ ký mẫu' }))

    expect(within(dialog).getByRole('button', { name: 'Ký và hoàn tất' })).toBeEnabled()
    await user.click(within(dialog).getByRole('button', { name: 'Ký và hoàn tất' }))
    expect(await screen.findByText('Phiếu đã hoàn tất')).toBeInTheDocument()
    expect(calls.find((c) => c.method === 'POST' && c.path === '/api/v1/consent-forms/f-1/complete')!.body).toEqual({ useSpecimen: true })
  })

  it('danh sách phiếu: quét CCCD ra phiếu của người bệnh, bấm Xác nhận ký ngay trên danh sách (quyết định 110)', async () => {
    const signer = () => session({ ...nurse().user, permissions: [...nurse().user.permissions, Permissions.ConsentsSign] })
    const { calls } = mockApi({
      ...baseRoutes(signer()),
      'GET /api/v1/consent-forms': page([listItem]),
      'GET /api/v1/consent-templates': [],
      'GET /api/v1/consent-forms/f-1': () => signedByPatient(true),
      'POST /api/v1/consent-forms/f-1/complete': () => completed({ actions: actions() }),
    })
    renderApp('/phieu-dong-thuan')
    const user = userEvent.setup()

    await user.click(await screen.findByRole('button', { name: /Quét CCCD/ }))
    const scan = await findDialogWith('Quét CCCD của người bệnh')
    // Máy quét 2D gõ nội dung mã QR rồi Enter (dữ liệu giả lập).
    await user.click(within(scan).getByRole('textbox', { name: 'Mã QR trên CCCD' }))
    await user.paste('036188000125||Phạm Thị Dung|05041988|Nữ|Số 9 Đường Thử Nghiệm|01062021')
    await user.keyboard('{Enter}')

    await waitFor(() =>
      expect(calls.some((c) => c.path === '/api/v1/consent-forms' && c.search.includes('keyword=036188000125'))).toBe(true),
    )
    expect(await screen.findByText(/Phiếu của người bệnh Phạm Thị Dung \(theo CCCD vừa quét\)/)).toBeInTheDocument()
    expect(screen.getByRole('searchbox', { name: 'Tìm phiếu' })).toHaveValue('036188000125')

    await user.click(screen.getByRole('button', { name: /Xác nhận/ }))
    const dialog = await findDialogWith('Ký xác nhận và hoàn tất phiếu PDT-2026-000001')
    await staffSigns(dialog)
    await user.click(within(dialog).getByRole('button', { name: 'Ký và hoàn tất' }))

    expect(await screen.findByText('Đã xác nhận và hoàn tất phiếu PDT-2026-000001.')).toBeInTheDocument()
    expect(calls.find((c) => c.method === 'POST' && c.path === '/api/v1/consent-forms/f-1/complete')!.body).toEqual({ image: 'TkhBTl9WSUVOX0tZ' })
  })

  describe('danh sách phiếu: bấm Xác nhận mà chưa làm được thì nói rõ phiếu đang chờ ai (quyết định 205)', () => {
    const receptionist = { id: 'r-rec', code: 'RECEPTIONIST', name: 'Tiếp đón' }
    const nurseRole = { id: 'r-nurse', code: 'NURSE', name: 'Điều dưỡng' }
    const step = (confirmed: boolean) => ({
      key: 'nurse',
      label: 'Người tư vấn',
      roleCode: 'NURSE',
      roleName: 'Điều dưỡng',
      isNext: !confirmed,
      confirmation: confirmed ? { ...hospitalSignature, role: 'Staff' as const, stepKey: 'nurse' } : null,
    })

    it.each([
      {
        name: 'thiếu vai trò xác nhận cuối',
        roles: [nurseRole],
        form: () => signedByPatient(false),
        text: 'Người bệnh đã ký, phiếu đang chờ nhân viên có vai trò Tiếp đón xác nhận. Tài khoản của bạn chưa có vai trò này: nhờ người có vai trò đó xác nhận, hoặc nhờ quản trị gán thêm vai trò cho bạn rồi đăng nhập lại.',
      },
      {
        name: 'thiếu vai trò của bước giữa',
        roles: [receptionist],
        form: () => ({ ...signedByPatient(false), steps: [step(false)] }),
        text: 'phiếu đang chờ nhân viên có vai trò Điều dưỡng xác nhận bước “Người tư vấn”. Tài khoản của bạn chưa có vai trò này',
      },
      {
        name: 'đủ vai trò nhưng đã xác nhận bước khác',
        roles: [nurseRole, receptionist],
        form: () => ({ ...signedByPatient(false), steps: [step(true)] }),
        text: 'Bạn đã xác nhận một bước khác của phiếu này. Phiếu đang chờ một nhân viên khác có vai trò Tiếp đón xác nhận.',
      },
      {
        name: 'đã xác nhận bước giữa, thiếu vai trò xác nhận cuối: gán thêm vai trò cũng không xác nhận được',
        roles: [nurseRole],
        form: () => ({ ...signedByPatient(false), steps: [step(true)] }),
        text: 'Tài khoản của bạn chưa có vai trò này: nhờ người có vai trò đó xác nhận (mỗi bước phải một người khác nhau).',
      },
      {
        name: 'vừa được gán vai trò lúc hộp đang mở, chưa xác nhận bước nào',
        roles: [receptionist],
        form: () => signedByPatient(false),
        text: 'Phiếu đang chờ nhân viên có vai trò Tiếp đón xác nhận. Tài khoản của bạn vừa có vai trò này: đóng hộp rồi bấm Xác nhận lại.',
      },
      {
        name: 'người bệnh phải ký lại',
        roles: [receptionist],
        form: () => detail({ status: 'PendingSignature', actions: actions() }),
        text: 'Người bệnh chưa ký phiếu này. Người bệnh ký xong thì nhân viên mới xác nhận được.',
      },
      {
        name: 'người khác vừa hoàn tất',
        roles: [receptionist],
        form: () => completed({ actions: actions() }),
        text: 'Phiếu đang ở trạng thái Hoàn tất, không còn chờ xác nhận.',
      },
    ])('$name', async ({ roles, form, text }) => {
      mockApi({
        ...baseRoutes(session({ ...nurse().user, roles, permissions: [...nurse().user.permissions, Permissions.ConsentsSign] })),
        'GET /api/v1/consent-forms': page([listItem]),
        'GET /api/v1/consent-templates': [],
        'GET /api/v1/consent-forms/f-1': form,
      })
      renderApp('/phieu-dong-thuan')
      const user = userEvent.setup()

      await user.click(await screen.findByRole('button', { name: /Xác nhận/ }))
      const link = await screen.findByRole('link', { name: 'Mở phiếu' })
      expect(link).toHaveAttribute('href', '/phieu-dong-thuan/f-1')
      expect(link.closest('[role="dialog"]')).toHaveTextContent(text)
    })
  })

  it('danh sách phiếu: nút Xác nhận nền cam, nút Chép thông tin viền xanh dương, các nút khác giữ màu cũ (quyết định 199)', async () => {
    const signer = session({ ...nurse().user, permissions: [...nurse().user.permissions, Permissions.ConsentsSign] })
    const second = { ...listItem, id: 'f-2', formNo: 'PDT-2026-000002' }
    mockApi({ ...baseRoutes(signer), 'GET /api/v1/consent-forms': page([listItem, second]), 'GET /api/v1/consent-templates': [] })
    renderApp('/phieu-dong-thuan')

    const confirms = await screen.findAllByRole('button', { name: /Xác nhận/ })
    expect(confirms).toHaveLength(2)
    for (const button of confirms) expect(button).toHaveStyle({ backgroundColor: CONFIRM_ORANGE[0], color: '#ffffff' })
    for (const button of screen.getAllByRole('button', { name: /^Chép thông tin phiếu/ })) {
      expect(button).toHaveStyle({ backgroundColor: '#ffffff', color: '#2f54eb' })
    }
    expect(screen.getByRole('button', { name: /Lập phiếu/ })).toHaveStyle({ backgroundColor: BRAND })
  })

  it('danh sách phiếu: mã quét không phải CCCD thì báo, không lọc; không có quyền ký thì không có nút Xác nhận', async () => {
    mockApi({ ...baseRoutes(nurse()), 'GET /api/v1/consent-forms': page([listItem]), 'GET /api/v1/consent-templates': [] })
    renderApp('/phieu-dong-thuan')
    const user = userEvent.setup()

    expect(await screen.findByRole('link', { name: 'PDT-2026-000001' })).toBeInTheDocument()
    expect(screen.queryByRole('button', { name: /Xác nhận/ })).not.toBeInTheDocument()
    await user.click(screen.getByRole('button', { name: /Quét CCCD/ }))
    const scan = await findDialogWith('Quét CCCD của người bệnh')
    await user.click(within(scan).getByRole('textbox', { name: 'Mã QR trên CCCD' }))
    await user.paste('khong-phai-cccd')
    await user.keyboard('{Enter}')

    expect(await within(scan).findByRole('alert')).toBeInTheDocument()
    expect(screen.getByRole('searchbox', { name: 'Tìm phiếu' })).toHaveValue('')
  })

  it('danh sách phiếu: tìm theo họ tên người bệnh, gõ không dấu, thứ tự nào cũng được (quyết định 116)', async () => {
    const { calls } = mockApi({ ...baseRoutes(nurse()), 'GET /api/v1/consent-forms': page([listItem]), 'GET /api/v1/consent-templates': [] })
    renderApp('/phieu-dong-thuan')
    const user = userEvent.setup()

    const search = await screen.findByRole('searchbox', { name: 'Tìm phiếu' })
    expect(search).toHaveAttribute('placeholder', 'Tìm theo họ tên, số CCCD, số phiếu, mã người bệnh')
    await user.type(search, '  dung pham {Enter}')

    await waitFor(() =>
      expect(
        calls.some((c) => c.path === '/api/v1/consent-forms' && new URLSearchParams(c.search).get('keyword') === 'dung pham'),
      ).toBe(true),
    )
  })

  it('danh sách phiếu: lọc phiếu chờ bệnh viện ký xác nhận; phiếu người bệnh chưa ký không có nút Xác nhận (quyết định 117)', async () => {
    const signer = () => session({ ...nurse().user, permissions: [...nurse().user.permissions, Permissions.ConsentsSign] })
    const waiting: ConsentFormListItem = { ...listItem, id: 'f-2', formNo: 'PDT-2026-000002', awaitingHospital: false }
    const { calls } = mockApi({
      ...baseRoutes(signer()),
      'GET /api/v1/consent-forms': page([listItem, waiting]),
      'GET /api/v1/consent-templates': [],
    })
    renderApp('/phieu-dong-thuan')
    const user = userEvent.setup()

    const signed = (await screen.findByRole('link', { name: 'PDT-2026-000001' })).closest('tr')!
    const unsigned = screen.getByRole('link', { name: 'PDT-2026-000002' }).closest('tr')!
    expect(within(signed).getByText('Chờ bệnh viện xác nhận')).toBeInTheDocument()
    expect(within(signed).getByRole('button', { name: /Xác nhận/ })).toBeInTheDocument()
    expect(within(unsigned).getByText('Chờ người bệnh ký')).toBeInTheDocument()
    expect(within(unsigned).queryByRole('button', { name: /Xác nhận/ })).not.toBeInTheDocument()

    const lastSearch = () => new URLSearchParams(calls.filter((c) => c.path === '/api/v1/consent-forms').at(-1)!.search)
    await user.click(screen.getByRole('combobox', { name: 'Lọc theo trạng thái' }))
    await user.click(await screen.findByTitle('Chờ bệnh viện ký xác nhận'))
    await waitFor(() => expect(lastSearch().get('stage')).toBe('AwaitingHospital'))
    expect(lastSearch().get('status')).toBeNull()

    await user.click(screen.getByRole('combobox', { name: 'Lọc theo trạng thái' }))
    await user.click(await screen.findByTitle('Chờ ký (tất cả)'))
    await waitFor(() => expect(lastSearch().get('status')).toBe('PendingSignature'))
    expect(lastSearch().get('stage')).toBeNull()
  })

  it('chưa có chữ ký mẫu: phải ký vào khung, có chỗ đăng ký chữ ký mẫu', async () => {
    mockApi({ ...baseRoutes(nurse()), 'GET /api/v1/consent-forms/f-1': () => signedByPatient(true) })
    renderApp('/phieu-dong-thuan/f-1')
    const user = userEvent.setup()

    await user.click(await screen.findByRole('button', { name: /Xác nhận và hoàn tất/ }))
    const dialog = await screen.findByRole('dialog', { name: /Ký xác nhận và hoàn tất phiếu/ })

    expect(await within(dialog).findByRole('link', { name: 'Tài khoản của tôi' })).toHaveAttribute('href', '/tai-khoan')
    expect(within(dialog).getByRole('img', { name: /Khung ký tên/ })).toBeInTheDocument()
    expect(within(dialog).getByRole('button', { name: 'Ký và hoàn tất' })).toBeDisabled()
  })

  it('người bệnh đã ký: người đúng vai trò xác nhận bằng tài khoản thì phiếu hoàn tất', async () => {
    let current = signedByPatient(true)
    const { calls } = mockApi({
      ...baseRoutes(nurse()),
      'GET /api/v1/consent-forms/f-1': () => current,
      'POST /api/v1/consent-forms/f-1/complete': () => (current = completed({ actions: actions() })),
    })
    renderApp('/phieu-dong-thuan/f-1')
    const user = userEvent.setup()

    expect(await screen.findByText(/Phạm Thị Dung đã ký lúc .* \(Đồng ý\)/)).toBeInTheDocument()
    expect(screen.queryByRole('button', { name: /Ký trên điện thoại/ })).not.toBeInTheDocument()
    await user.click(screen.getByRole('button', { name: /Xác nhận và hoàn tất/ }))
    // Nhân viên phải ký vào khung (quyết định 17): chưa ký thì chưa bấm được.
    const dialog = await screen.findByRole('dialog', { name: /Ký xác nhận và hoàn tất phiếu/ })
    expect(within(dialog).getByRole('button', { name: 'Ký và hoàn tất' })).toBeDisabled()
    await staffSigns(/Ký xác nhận và hoàn tất phiếu/)
    await user.click(within(dialog).getByRole('button', { name: 'Ký và hoàn tất' }))

    expect(await screen.findByText('Phiếu đã hoàn tất')).toBeInTheDocument()
    const completeCall = calls.find((c) => c.method === 'POST' && c.path === '/api/v1/consent-forms/f-1/complete')!
    expect(completeCall.body).toEqual({ image: 'TkhBTl9WSUVOX0tZ' })
    expect(screen.getByText('Tiếp đón Demo (Nhân viên tiếp đón) ký xác nhận')).toBeInTheDocument()
    expect(screen.getByText(/Phạm Thị Dung \(người bệnh\) ký tay trên điện thoại – Đồng ý/)).toBeInTheDocument()
    expect(screen.getByText('ab'.repeat(32))).toBeInTheDocument()
    expect(screen.queryByRole('button', { name: /Trả về nháp/ })).not.toBeInTheDocument()
  })

  it('người bệnh điểm chỉ: phiếu là đã ký, ghi ngón tay đã dùng; lịch sử ghi điểm chỉ, không ghi nơi điểm chỉ (quyết định 130, 132)', async () => {
    const fingerprint = {
      ...patientSignature,
      method: 'Fingerprint' as const,
      finger: 'RightIndex' as const,
      fingerprintConsentVersion: '1',
      statement: 'Tôi đồng ý',
    }
    mockApi({
      ...baseRoutes(nurse()),
      'GET /api/v1/consent-forms/f-1': () => ({ ...signedByPatient(true), signatures: [fingerprint] }),
    })
    renderApp('/phieu-dong-thuan/f-1')

    expect(await screen.findByText(/^Phạm Thị Dung đã điểm chỉ \(ngón trỏ phải\) lúc .* \(Đồng ý\)$/)).toBeInTheDocument()
    expect(screen.queryByText('Phiếu đang chờ ký')).not.toBeInTheDocument()
    expect(screen.getByRole('button', { name: /Xác nhận và hoàn tất/ })).toBeInTheDocument()
    expect(screen.getByText('Phạm Thị Dung (người bệnh) điểm chỉ (ngón trỏ phải) – Đồng ý')).toBeInTheDocument()
    expect(screen.getByText('“Tôi đồng ý”')).toBeInTheDocument()
  })

  it('người đại diện ký tay thay người bệnh: phiếu là đã ký, ghi tên người đại diện (quyết định 130)', async () => {
    const representativeSignature = { ...patientSignature, role: 'Representative' as const, signerName: 'Phạm Văn Chồng' }
    mockApi({
      ...baseRoutes(nurse()),
      'GET /api/v1/consent-forms/f-1': () => ({
        ...signedByPatient(true),
        signerKind: 'Representative' as const,
        representative: {
          id: 'r-1',
          fullName: 'Phạm Văn Chồng',
          relationship: 'Spouse' as const,
          citizenId: '036085000777',
          phoneNumber: null,
        },
        signatures: [representativeSignature],
      }),
    })
    renderApp('/phieu-dong-thuan/f-1')

    // Chờ trang phiếu hiện ra (nút này có cả khi phiếu chưa ký), rồi mới xem dòng trạng thái.
    expect(await screen.findByRole('button', { name: /Xác nhận và hoàn tất/ })).toBeInTheDocument()
    expect(screen.queryByText('Phiếu đang chờ ký')).not.toBeInTheDocument()
    expect(screen.getByText(/^Phạm Văn Chồng đã ký lúc .* \(Đồng ý\)$/)).toBeInTheDocument()
    expect(screen.getByText('Phạm Văn Chồng (người đại diện) ký tay trên điện thoại – Đồng ý')).toBeInTheDocument()
  })

  it('mẫu có bước xác nhận theo vai trò: người đúng vai trò xác nhận bước đang chờ, sau đó mới tới xác nhận cuối', async () => {
    const steps = (confirmed: boolean) => [
      {
        key: 'nurse',
        label: 'Điều dưỡng thực hiện (Nurse in charge)',
        roleCode: 'NURSE',
        roleName: 'Điều dưỡng',
        isNext: !confirmed,
        confirmation: confirmed
          ? {
              role: 'Staff' as const,
              method: 'AccountConfirmation' as const,
              signerName: 'Điều dưỡng Demo',
              signerTitle: 'Điều dưỡng',
              signedAtUtc: '2026-11-11T03:06:00Z',
              stepKey: 'nurse',
            }
          : null,
      },
    ]
    let current = { ...signedByPatient(false), steps: steps(false), actions: actions({ canConfirmStep: true }) }
    const { calls } = mockApi({
      ...baseRoutes(nurse()),
      'GET /api/v1/consent-forms/f-1': () => current,
      'POST /api/v1/consent-forms/f-1/confirm-step': () =>
        (current = {
          ...current,
          steps: steps(true),
          signatures: [...current.signatures, steps(true)[0].confirmation!],
          actions: actions(),
        }),
    })
    renderApp('/phieu-dong-thuan/f-1')
    const user = userEvent.setup()

    expect(await screen.findByRole('list', { name: 'Các bước xác nhận' })).toHaveTextContent('đang chờ (Điều dưỡng)')
    expect(screen.queryByRole('button', { name: /Xác nhận và hoàn tất/ })).not.toBeInTheDocument()
    await user.click(screen.getByRole('button', { name: /Xác nhận: Điều dưỡng thực hiện/ }))
    const dialog = await staffSigns(/Ký xác nhận: Điều dưỡng thực hiện/)
    await user.click(within(dialog).getByRole('button', { name: 'Ký và xác nhận' }))

    expect(await screen.findByText(/Điều dưỡng Demo đã xác nhận lúc/)).toBeInTheDocument()
    expect(screen.getByText('Chờ nhân viên có vai trò Tiếp đón xác nhận bằng tài khoản.')).toBeInTheDocument()
    expect(screen.getByText(/Điều dưỡng Demo \(Điều dưỡng\) ký xác nhận: Điều dưỡng thực hiện/)).toBeInTheDocument()
    const call = calls.find((c) => c.path === '/api/v1/consent-forms/f-1/confirm-step')!
    expect(call.body).toEqual({ stepKey: 'nurse', image: 'TkhBTl9WSUVOX0tZ' })
  })

  it('người bệnh đã ký nhưng người xem không đúng vai trò xác nhận: chỉ báo chờ', async () => {
    mockApi({ ...baseRoutes(nurse()), 'GET /api/v1/consent-forms/f-1': signedByPatient(false) })
    renderApp('/phieu-dong-thuan/f-1')

    expect(await screen.findByText('Chờ nhân viên có vai trò Tiếp đón xác nhận bằng tài khoản.')).toBeInTheDocument()
    expect(screen.queryByRole('button', { name: /Xác nhận và hoàn tất/ })).not.toBeInTheDocument()
  })

  it('thu hồi phiếu đã hoàn tất phải có lý do', async () => {
    let current = completed()
    const { calls } = mockApi({
      ...baseRoutes(nurse()),
      'GET /api/v1/consent-forms/f-1': () => current,
      'POST /api/v1/consent-forms/f-1/revoke': (call) =>
        (current = completed({
          status: 'Revoked',
          revokedAtUtc: '2026-11-11T05:00:00Z',
          revokeReason: (call.body as { reason: string }).reason,
          actions: actions({ canReplace: true }),
        })),
    })
    renderApp('/phieu-dong-thuan/f-1')
    const user = userEvent.setup()

    await user.click(await screen.findByRole('button', { name: /Thu hồi/ }))
    const dialog = await findDialogWith('Phiếu đã ký sẽ hết hiệu lực nhưng vẫn được lưu nguyên. Muốn thay đổi nội dung, sau khi thu hồi hãy lập phiếu thay thế.')
    const confirm = within(dialog).getByRole('button', { name: 'Thu hồi' })
    expect(confirm).toBeDisabled()
    await user.type(within(dialog).getByLabelText('Lý do thu hồi'), 'Ghi sai hình thức khám')
    await user.click(confirm)

    await waitFor(() =>
      expect(calls.find((c) => c.path === '/api/v1/consent-forms/f-1/revoke')?.body).toEqual({ reason: 'Ghi sai hình thức khám' }),
    )
    expect(await screen.findByText('Thu hồi: Ghi sai hình thức khám')).toBeInTheDocument()
    expect(screen.getByRole('button', { name: /Lập phiếu thay thế/ })).toBeInTheDocument()
  })

  // Quyết định 206: phần mềm tự gửi PDF lên HIS sau khi ký, trang phiếu cho biết đã lên chưa.
  describe('trạng thái trên HIS', () => {
    const STATUS = '/api/v1/emr/forms/ConsentForm/f-1/status'
    const his = (overrides: Partial<EmrFormStatus>): EmrFormStatus => ({
      state: null,
      note: null,
      plannedAtUtc: null,
      sentAtUtc: null,
      sentByName: null,
      automatic: false,
      earlierVersionOnHis: false,
      canLink: false,
      ...overrides,
    })
    const hisRoutes = (status: object) => ({
      ...baseRoutes(nurse()),
      'GET /api/v1/features': { his: false, smartCa: false, patientSource: false, departmentsFromHis: false, emrFiling: true },
      [`GET ${STATUS}`]: status,
    })

    it('chỉ hỏi HIS khi phiếu đã hoàn tất: ký xong thì thấy phiếu đang chờ gửi', async () => {
      URL.createObjectURL = vi.fn(() => 'blob:chu-ky-mau')
      URL.revokeObjectURL = vi.fn()
      let current = signedByPatient(true)
      const { calls } = mockApi({
        ...hisRoutes(his({ state: 'Waiting' })),
        'GET /api/v1/consent-forms/f-1': () => current,
        'GET /api/v1/account/signature-specimen': () => new Response('PNG-gia-lap', { headers: { 'Content-Type': 'image/png' } }),
        'POST /api/v1/consent-forms/f-1/complete': () => (current = completed({ actions: actions() })),
      })
      renderApp('/phieu-dong-thuan/f-1')
      const user = userEvent.setup()

      await user.click(await screen.findByRole('button', { name: /Xác nhận và hoàn tất/ }))
      const dialog = await screen.findByRole('dialog', { name: /Ký xác nhận và hoàn tất phiếu/ })
      await within(dialog).findByRole('img', { name: 'Chữ ký mẫu của bạn' })
      expect(calls.some((c) => c.path === STATUS)).toBe(false)
      await user.click(within(dialog).getByRole('button', { name: 'Ký và hoàn tất' }))

      expect(await screen.findByText('Chờ gửi lên HIS')).toBeInTheDocument()
    })

    it('thu hồi phiếu đã lên HIS thì báo ngay HIS còn bản cũ phải gỡ', async () => {
      let current = completed()
      let status = his({ state: 'Sent', sentAtUtc: '2026-11-11T03:25:00Z', sentByName: 'Tiếp đón Demo', automatic: true })
      mockApi({
        ...hisRoutes(() => status),
        'GET /api/v1/consent-forms/f-1': () => current,
        'POST /api/v1/consent-forms/f-1/revoke': () => {
          status = his({ earlierVersionOnHis: true })
          return (current = completed({ status: 'Revoked', revokedAtUtc: '2026-11-11T05:00:00Z', revokeReason: 'Ghi sai nội dung', actions: actions() }))
        },
      })
      renderApp('/phieu-dong-thuan/f-1')
      const user = userEvent.setup()

      expect(await screen.findByText(/^Đã lên HIS lúc .*, Tiếp đón Demo \(tự gửi\)$/)).toBeInTheDocument()
      await user.click(screen.getByRole('button', { name: /Thu hồi/ }))
      const dialog = await screen.findByRole('dialog')
      await user.type(within(dialog).getByLabelText('Lý do thu hồi'), 'Ghi sai nội dung')
      await user.click(within(dialog).getByRole('button', { name: 'Thu hồi' }))

      expect(await screen.findByText('HIS còn bản cũ của phiếu này, cần gỡ trên HIS.')).toBeInTheDocument()
      expect(screen.queryByText(/^Đã lên HIS/)).not.toBeInTheDocument()
    })

    it('không lấy được trạng thái thì trang phiếu vẫn đủ như thường, không báo lỗi', async () => {
      const { calls } = mockApi({ ...hisRoutes(() => problem(500, 'Máy chủ gặp lỗi (giả lập).')), 'GET /api/v1/consent-forms/f-1': completed() })
      const { queryClient } = renderApp('/phieu-dong-thuan/f-1')

      expect(await screen.findByText('Phiếu đã hoàn tất')).toBeInTheDocument()
      await waitFor(() => expect(calls.some((c) => c.path === STATUS)).toBe(true))
      await waitFor(() => expect(queryClient.isFetching()).toBe(0))
      expect(screen.queryByText(/HIS/)).not.toBeInTheDocument()
      expect(screen.queryByText(/Máy chủ gặp lỗi/)).not.toBeInTheDocument()
    })
  })

  it('lập phiếu thay thế cho phiếu đã thu hồi: cùng người bệnh, cùng mẫu, cùng khoa, tham chiếu phiếu cũ', async () => {
    const { calls } = mockApi({
      ...baseRoutes(nurse()),
      'GET /api/v1/consent-forms/f-1': completed({
        status: 'Revoked',
        revokedAtUtc: '2026-11-11T05:00:00Z',
        revokeReason: 'Ghi sai hình thức khám',
        actions: actions({ canReplace: true }),
      }),
      'POST /api/v1/consent-forms': () =>
        json(detail({ id: 'f-2', formNo: 'PDT-2026-000002', replacesForm: { id: 'f-1', formNo: 'PDT-2026-000001' } }), 201),
      'GET /api/v1/consent-forms/f-2': detail({ id: 'f-2', formNo: 'PDT-2026-000002', replacesForm: { id: 'f-1', formNo: 'PDT-2026-000001' } }),
      'GET /api/v1/patients/p-1': patient,
    })
    const { router } = renderApp('/phieu-dong-thuan/f-1')
    const user = userEvent.setup()

    await user.click(await screen.findByRole('button', { name: /Lập phiếu thay thế/ }))

    await waitFor(() => expect(router.state.location.pathname).toBe('/phieu-dong-thuan/f-2'))
    expect(calls.find((c) => c.method === 'POST' && c.path === '/api/v1/consent-forms')!.body).toEqual({
      patientId: 'p-1',
      templateId: 't-ck',
      // Phiếu thay thế giữ khoa của phiếu cũ.
      departmentId: 'd-noi',
      replacesFormId: 'f-1',
    })
    expect(await screen.findByRole('link', { name: 'PDT-2026-000001' })).toHaveAttribute('href', '/phieu-dong-thuan/f-1')
  })
})
