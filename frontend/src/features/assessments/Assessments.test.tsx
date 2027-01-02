import { screen, waitFor, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { describe, expect, it, vi } from 'vitest'
import type { TemplateDefinition } from '../../api/consentTemplates'
import type { EmrFormStatus } from '../../api/emr'
import type { AssessmentDetail, AssessmentEncounterList, AssessmentListItem } from '../../api/outpatientAssessments'
import { Permissions } from '../../auth/permissions'
import { baseRoutes, session } from '../../test/fixtures'
import { mockApi, noContent, problem } from '../../test/mockApi'
import { renderApp } from '../../test/renderApp'
import { computeFormula, evaluate } from '../consents/templateLogic'
import { createKindOf } from './assessmentAccess'
import { inheritedLabels, missingRequired } from './assessmentLogic'

// Quyết định 137: phiếu sàng lọc và nhận định ban đầu ngoại trú của điều dưỡng. Mọi dữ liệu trong test là giả lập.
const BASE = '/api/v1/outpatient-assessments'

const nurse = (permissions: string[] = [Permissions.AssessmentsRecord, Permissions.AssessmentsRead, Permissions.PatientsRead]) =>
  session({
    id: 'u-dd',
    userName: 'dieuduong.demo',
    fullName: 'Điều dưỡng Demo',
    title: 'Điều dưỡng',
    roles: [{ id: 'r-nurse', code: 'NURSE', name: 'Điều dưỡng' }],
    permissions,
  })

/** Nội dung rút gọn cùng cấu trúc với phiếu thật: câu bắt buộc, ô "ghi rõ" có điều kiện, hai tổng điểm theo nhóm. */
const definition: TemplateDefinition = {
  title: 'Phiếu sàng lọc và nhận định ban đầu ngoại trú',
  sections: [
    {
      title: 'Đánh giá',
      blocks: [
        {
          type: 'choice',
          key: 'fallUnsteady',
          label: 'Mất thăng bằng khi đứng hoặc đi (Feel unsteady)',
          required: true,
          options: [
            { value: 'yes', label: 'Có mất thăng bằng' },
            { value: 'no', label: 'Không mất thăng bằng' },
          ],
        },
        {
          type: 'choice',
          key: 'allergies',
          label: '2. Dị ứng (Allergies)',
          required: true,
          options: [
            { value: 'none', label: 'Không dị ứng' },
            { value: 'yes', label: 'Có dị ứng' },
          ],
        },
        { type: 'text', key: 'allergiesDetail', label: 'Ghi rõ dị ứng', required: true, visibleWhen: { field: 'allergies', in: ['yes'] } },
        { type: 'text', key: 'height', label: 'Chiều cao (Height), cm', required: true },
        {
          type: 'choice',
          key: 'nutritionGroup',
          label: 'Đối tượng sàng lọc dinh dưỡng',
          required: true,
          options: [
            { value: 'adult', label: 'Người lớn' },
            { value: 'pediatric', label: 'Bệnh nhi' },
          ],
        },
        {
          type: 'choice',
          key: 'adultAcute',
          label: 'Bệnh lý cấp',
          required: true,
          visibleWhen: { field: 'nutritionGroup', in: ['adult'] },
          options: [
            { value: 'no', label: 'Không có bệnh cấp', score: 0 },
            { value: 'yes', label: 'Có bệnh cấp', score: 2 },
          ],
        },
        {
          type: 'score',
          key: 'adultTotal',
          label: 'Tổng điểm người lớn',
          sumOf: ['adultAcute'],
          visibleWhen: { field: 'nutritionGroup', in: ['adult'] },
          levels: [
            { code: 'none', label: 'Không có nguy cơ', min: 0 },
            { code: 'high', label: 'Nguy cơ cao', min: 2 },
          ],
        },
        {
          type: 'choice',
          key: 'pnst',
          label: 'Sụt cân gần đây',
          required: true,
          visibleWhen: { field: 'nutritionGroup', in: ['pediatric'] },
          options: [
            { value: 'no', label: 'Trẻ không sụt cân', score: 0 },
            { value: 'yes', label: 'Trẻ có sụt cân', score: 1 },
          ],
        },
        {
          type: 'score',
          key: 'pnstTotal',
          label: 'Số yếu tố nguy cơ PNST',
          sumOf: ['pnst'],
          visibleWhen: { field: 'nutritionGroup', in: ['pediatric'] },
          levels: [
            { code: 'low', label: 'Nguy cơ thấp', min: 0 },
            { code: 'high', label: 'Có nguy cơ', min: 1 },
          ],
        },
      ],
    },
  ],
}

const detail = (overrides: Partial<AssessmentDetail> = {}): AssessmentDetail => ({
  id: 'a-1',
  number: 'NDNT-2026-000002',
  kind: 'Nurse',
  status: 'Draft',
  definitionVersion: 1,
  definition,
  data: { nutritionGroup: 'adult' },
  scores: {},
  ageGroup: { ageMonths: 464, pediatricMonths: 192 },
  patient: {
    id: 'p-1',
    fullName: 'Phạm Thị Dung (giả lập)',
    dateOfBirth: '1988-04-05',
    gender: 'Female',
    citizenId: '036188000125',
    phoneNumber: '0900000125',
    address: 'Số 9 Đường Thử Nghiệm',
    patientCode: 'BN000125',
  },
  departmentId: 'd-noi',
  departmentName: 'Khoa Nội tổng hợp',
  encounterNo: 'TN-0002',
  encounterReceivedAt: '2026-12-23T03:45:00Z',
  encounterPlace: 'Phòng khám 3 (giả lập)',
  encounterReceivedBy: null,
  noEncounterReason: null,
  inherited: null,
  nurseForm: null,
  createdByName: 'Điều dưỡng Demo',
  createdAtUtc: '2026-12-23T04:00:00Z',
  updatedAtUtc: '2026-12-23T04:00:00Z',
  completedByName: null,
  completedByTitle: null,
  completedAtUtc: null,
  reopenedByName: null,
  reopenedAtUtc: null,
  reopenReason: null,
  hasSpecimen: true,
  actions: { canEdit: true, canComplete: true, canReopen: false, canDelete: true },
  ...overrides,
})

const completedDetail = (overrides: Partial<AssessmentDetail> = {}) =>
  detail({
    status: 'Completed',
    data: { fallUnsteady: 'no', allergies: 'none', height: '160', nutritionGroup: 'adult', adultAcute: 'no' },
    completedByName: 'Điều dưỡng Demo',
    completedByTitle: 'Điều dưỡng',
    completedAtUtc: '2026-12-23T04:20:00Z',
    actions: { canEdit: false, canComplete: false, canReopen: true, canDelete: false },
    ...overrides,
  })

const listItem = (overrides: Partial<AssessmentListItem> = {}): AssessmentListItem => ({
  id: 'a-1',
  number: 'NDNT-2026-000002',
  kind: 'Nurse',
  status: 'Draft',
  patientId: 'p-1',
  patientName: 'Phạm Thị Dung (giả lập)',
  patientCode: 'BN000125',
  dateOfBirth: '1988-04-05',
  departmentName: 'Khoa Nội tổng hợp',
  encounterNo: 'TN-0002',
  encounterReceivedAt: '2026-12-23T03:45:00Z',
  createdByName: 'Điều dưỡng Demo',
  createdAtUtc: '2026-12-23T04:00:00Z',
  completedByName: null,
  completedAtUtc: null,
  ...overrides,
})

const paged = (items: AssessmentListItem[]) => ({ items, page: 1, pageSize: 20, totalCount: items.length, totalPages: 1 })

const patient = {
  id: 'p-1',
  patientCode: 'BN000125',
  fullName: 'Phạm Thị Dung (giả lập)',
  dateOfBirth: '1988-04-05',
  gender: 'Female',
  representatives: [],
}

const encounters = (overrides: Partial<AssessmentEncounterList> = {}): AssessmentEncounterList => ({
  status: 'found',
  date: '2026-12-23',
  suggestedByName: false,
  message: null,
  items: [
    {
      encounterNo: 'TN-0002',
      receivedAt: '2026-12-23T03:45:00Z',
      place: 'Phòng khám 3 (giả lập)',
      receivedBy: null,
      assessmentId: null,
      assessmentNumber: null,
      assessmentStatus: null,
    },
    {
      encounterNo: 'TN-0001',
      receivedAt: '2026-12-23T00:30:00Z',
      place: 'Phòng khám 1 (giả lập)',
      receivedBy: null,
      assessmentId: 'a-0',
      assessmentNumber: 'NDNT-2026-000001',
      assessmentStatus: 'Completed',
    },
  ],
  ...overrides,
})

const routes = (overrides: Record<string, unknown> = {}, account = nurse()) => ({
  ...baseRoutes(account),
  [`GET ${BASE}/context`]: { canRecord: true, canRecordDoctor: false, canRead: true, encountersRequired: true },
  [`GET ${BASE}`]: paged([listItem(), listItem({ id: 'a-0', number: 'NDNT-2026-000001', status: 'Completed', encounterNo: 'TN-0001' })]),
  'GET /api/v1/patients/p-1': patient,
  'GET /api/v1/departments': [],
  ...overrides,
})

describe('Phiếu nhận định: công thức và kiểm tra trước khi ký', () => {
  it('phần trăm sụt cân: (cân nặng 3 tháng trước − hiện tại) × 100 / hiện tại, không sụt thì 0', () => {
    expect(computeFormula('weightLoss', ['55', '60'])).toBe('9,1')
    expect(computeFormula('weightLoss', ['50', '55'])).toBe('10,0')
    expect(computeFormula('weightLoss', ['62,5', '60'])).toBe('0,0')
    expect(computeFormula('weightLoss', ['55', ''])).toBeNull()
    expect(computeFormula('weightLoss', ['0', '60'])).toBeNull()
  })

  it('tổng điểm có điều kiện chỉ tính cho nhóm đang chọn', () => {
    expect(Object.keys(evaluate(definition, { nutritionGroup: 'adult', adultAcute: 'yes' }).scores)).toEqual(['adultTotal'])
    expect(Object.keys(evaluate(definition, { nutritionGroup: 'pediatric', pnst: 'yes' }).scores)).toEqual(['pnstTotal'])
    expect(evaluate(definition, {}).scores).toEqual({})
  })

  it('mục bắt buộc đang hiển thị mà chưa trả lời là thiếu; mục đang ẩn thì không', () => {
    expect(Object.keys(missingRequired(definition, { nutritionGroup: 'adult', allergies: 'yes', height: ' ' }))).toEqual([
      'fallUnsteady',
      'allergiesDetail',
      'height',
      'adultAcute',
    ])
    expect(
      missingRequired(definition, { fallUnsteady: 'no', allergies: 'none', height: '160', nutritionGroup: 'pediatric', pnst: 'no' }),
    ).toEqual({})
  })

  it('nhãn các mục điền sẵn: phần tiếng Việt, bỏ ô ghi rõ', () => {
    expect(inheritedLabels(definition, ['allergies', 'allergiesDetail', 'height', 'khongCo'])).toEqual(['Dị ứng', 'Chiều cao, cm'])
  })
})

describe('Phiếu nhận định: danh sách và phân quyền', () => {
  it('điều dưỡng thấy menu, danh sách phiếu và nút lập phiếu; lọc theo trạng thái gọi lại máy chủ', async () => {
    const { calls } = mockApi(routes())
    renderApp('/nhan-dinh-ngoai-tru')
    const user = userEvent.setup()

    expect(await screen.findByRole('heading', { name: 'Nhận định ban đầu ngoại trú' })).toBeInTheDocument()
    expect(within(screen.getByRole('navigation', { name: 'Điều hướng chính' })).getByText('Nhận định ban đầu')).toBeInTheDocument()
    const row = (await screen.findByRole('link', { name: 'NDNT-2026-000002' })).closest('tr')!
    expect(within(row).getByText('Phạm Thị Dung (giả lập)')).toBeInTheDocument()
    expect(within(row).getByText('05/04/1988 · BN000125')).toBeInTheDocument()
    expect(within(row).getByText('Nháp')).toBeInTheDocument()
    expect(within(row).getByText('TN-0002')).toBeInTheDocument()
    expect(screen.getByRole('button', { name: /Lập phiếu nhận định/ })).toBeInTheDocument()

    await user.type(screen.getByRole('searchbox', { name: 'Tìm phiếu nhận định' }), '  BN000125 {Enter}')
    await waitFor(() => expect(calls.filter((c) => c.path === BASE).at(-1)!.search).toContain('keyword=BN000125'))
  })

  it('người chỉ có quyền xem (trưởng khoa) không có nút lập phiếu; vào thẳng trang lập thì bị từ chối', async () => {
    const doctor = session({ permissions: [Permissions.AssessmentsRead] })
    mockApi(routes({ [`GET ${BASE}/context`]: { canRecord: false, canRead: true, encountersRequired: true } }, doctor))
    const { router } = renderApp('/nhan-dinh-ngoai-tru')

    expect(await screen.findByRole('link', { name: 'NDNT-2026-000002' })).toBeInTheDocument()
    expect(screen.queryByRole('button', { name: /Lập phiếu nhận định/ })).not.toBeInTheDocument()

    await router.navigate('/nhan-dinh-ngoai-tru/lap-phieu')
    expect(await screen.findByText(/không có quyền/i)).toBeInTheDocument()
    expect(screen.queryByRole('heading', { name: 'Lập phiếu nhận định ban đầu ngoại trú' })).not.toBeInTheDocument()
  })

  it('tài khoản không có quyền của phân hệ thì không thấy menu', async () => {
    mockApi(routes({}, session({ permissions: [Permissions.ConsentsRead] })))
    renderApp('/')

    const nav = await screen.findByRole('navigation', { name: 'Điều hướng chính' })
    await waitFor(() => expect(within(nav).getByText('Ngoại trú')).toBeInTheDocument())
    expect(within(nav).queryByText('Nhận định ban đầu')).not.toBeInTheDocument()
  })
})

describe('Phiếu nhận định: lập phiếu theo lượt tiếp nhận', () => {
  it('gõ mã người bệnh mới tiếp nhận ở ô tìm: lấy từ HIS rồi hiện lượt tiếp nhận (quyết định 162)', async () => {
    const { calls } = mockApi(
      routes(
        {
          'GET /api/v1/features': { his: false, smartCa: false, patientSource: true },
          'GET /api/v1/patients': paged([]),
          'POST /api/v1/patients/lookup-source': { status: 'Found', patient, existingPatient: patient },
          [`GET ${BASE}/encounters`]: encounters(),
        },
        session({ permissions: [Permissions.AssessmentsRead, Permissions.AssessmentsRecord, Permissions.PatientsRead, Permissions.PatientsManage] }),
      ),
    )
    renderApp('/nhan-dinh-ngoai-tru/lap-phieu')
    const user = userEvent.setup()

    await user.type(await screen.findByPlaceholderText('Tìm theo họ tên, mã người bệnh hoặc số CCCD'), 'BN000125{Enter}')
    const section = await screen.findByRole('region', { name: 'Lượt tiếp nhận' })
    expect(within(section).getByRole('radio', { name: 'Chọn lượt tiếp nhận TN-0002' })).toBeEnabled()
    expect(calls.find((c) => c.path === '/api/v1/patients/lookup-source')!.body).toEqual({ patientCode: 'BN000125' })
  })

  it('chọn lượt tiếp nhận trong ngày rồi lập; lượt đã có phiếu thì không chọn được mà mở phiếu đã có', async () => {
    const { calls } = mockApi(
      routes({
        [`GET ${BASE}/encounters`]: encounters(),
        [`POST ${BASE}`]: detail(),
        [`GET ${BASE}/a-1`]: detail(),
      }),
    )
    const { router } = renderApp('/nhan-dinh-ngoai-tru/lap-phieu?patientId=p-1')
    const user = userEvent.setup()

    expect(await screen.findByText('Phạm Thị Dung (giả lập)')).toBeInTheDocument()
    const section = await screen.findByRole('region', { name: 'Lượt tiếp nhận' })
    expect(within(section).getByText(/Lượt tiếp nhận hôm nay/)).toBeInTheDocument()
    // Tra lượt của hôm nay: không gửi ngày, máy chủ tự tính theo giờ bệnh viện.
    expect(calls.find((c) => c.path === `${BASE}/encounters`)!.search).toBe('?patientId=p-1&kind=Nurse')
    expect(within(section).getByRole('link', { name: 'Mở phiếu NDNT-2026-000001' })).toHaveAttribute('href', '/nhan-dinh-ngoai-tru/a-0')
    expect(within(section).getByRole('radio', { name: 'Chọn lượt tiếp nhận TN-0001' })).toBeDisabled()
    const create = screen.getByRole('button', { name: /Lập phiếu$/ })
    expect(create).toBeDisabled()

    await user.click(within(section).getByRole('radio', { name: 'Chọn lượt tiếp nhận TN-0002' }))
    expect(create).toBeEnabled()
    await user.click(create)

    await waitFor(() => expect(router.state.location.pathname).toBe('/nhan-dinh-ngoai-tru/a-1'))
    expect(calls.find((c) => c.method === 'POST' && c.path === BASE)!.body).toEqual({
      patientId: 'p-1',
      departmentId: 'd-noi',
      encounterNo: 'TN-0002',
      encounterDate: '2026-12-23',
      noEncounterReason: null,
      kind: 'Nurse',
    })
  })

  it('chọn lượt còn thiếu bước trước: nhắc phiếu đăng ký khám bệnh, vẫn lập được (quyết định 179)', async () => {
    const list = encounters()
    list.items[0].priorSteps = [{ issue: 'RegistrationUnconfirmed', id: 'f-1', number: 'PDT-2026-000101' }]
    mockApi(routes({ [`GET ${BASE}/encounters`]: list }))
    renderApp('/nhan-dinh-ngoai-tru/lap-phieu?patientId=p-1')
    const user = userEvent.setup()

    const choice = await screen.findByRole('radio', { name: 'Chọn lượt tiếp nhận TN-0002' })
    expect(screen.queryByText('Còn bước trước chưa làm xong')).not.toBeInTheDocument()
    await user.click(choice)

    expect(await screen.findByText('Còn bước trước chưa làm xong')).toBeInTheDocument()
    expect(screen.getByText(/chưa gắn lượt tiếp nhận: tiếp đón chọn lượt tiếp nhận và ký hoàn tất/)).toBeInTheDocument()
    expect(screen.getByRole('link', { name: 'PDT-2026-000101' })).toHaveAttribute('href', '/phieu-dong-thuan/f-1')
    expect(screen.getByRole('button', { name: /Lập phiếu$/ })).toBeEnabled()
  })

  it('lượt đã quá giờ quy định thì phải ghi lý do lập trễ; quá số ngày lập bù thì không chọn được (quyết định 183)', async () => {
    const list = encounters()
    list.items[0].late = true
    list.items[1] = { ...list.items[1], assessmentId: null, assessmentNumber: null, assessmentStatus: null, tooOld: true }
    const { calls } = mockApi(
      routes({ [`GET ${BASE}/encounters`]: list, [`POST ${BASE}`]: detail(), [`GET ${BASE}/a-1`]: detail({ lateReason: 'Đi xét nghiệm trước' }) }),
    )
    renderApp('/nhan-dinh-ngoai-tru/lap-phieu?patientId=p-1')
    const user = userEvent.setup()

    expect(await screen.findByText('Quá số ngày được lập bù')).toBeInTheDocument()
    expect(screen.getByRole('radio', { name: 'Chọn lượt tiếp nhận TN-0001' })).toBeDisabled()
    await user.click(screen.getByRole('radio', { name: 'Chọn lượt tiếp nhận TN-0002' }))
    const create = screen.getByRole('button', { name: /Lập phiếu$/ })
    expect(create).toBeDisabled()
    await user.type(await screen.findByLabelText(/Lý do lập trễ/), 'Đi xét nghiệm trước')
    await user.click(create)

    await waitFor(() =>
      expect(calls.find((c) => c.method === 'POST' && c.path === BASE)?.body).toMatchObject({ encounterNo: 'TN-0002', lateReason: 'Đi xét nghiệm trước' }),
    )
    expect(await screen.findByText('Lập trễ')).toBeInTheDocument()
    expect(screen.getByText('Đi xét nghiệm trước')).toBeInTheDocument()
  })

  it('hôm nay chưa có lượt tiếp nhận: nhắc tiếp nhận trước, không lập được', async () => {
    mockApi(routes({ [`GET ${BASE}/encounters`]: encounters({ items: [] }) }))
    renderApp('/nhan-dinh-ngoai-tru/lap-phieu?patientId=p-1')

    expect(await screen.findByText(/Hôm nay người bệnh chưa có lượt tiếp nhận nào trên HIS/)).toBeInTheDocument()
    expect(screen.getByRole('button', { name: /Lập phiếu$/ })).toBeDisabled()
  })

  it('không lấy được lượt tiếp nhận từ HIS: phải ghi lý do đủ dài mới lập được', async () => {
    const { calls } = mockApi(
      routes({
        [`GET ${BASE}/encounters`]: encounters({ status: 'unavailable', items: [], message: 'Chưa lấy được lượt tiếp nhận từ HIS.' }),
        [`POST ${BASE}`]: detail({ encounterNo: null, noEncounterReason: 'HIS đang bảo trì (giả lập)' }),
        [`GET ${BASE}/a-1`]: detail(),
      }),
    )
    renderApp('/nhan-dinh-ngoai-tru/lap-phieu?patientId=p-1')
    const user = userEvent.setup()

    expect(await screen.findByText('Không lấy được lượt tiếp nhận từ HIS')).toBeInTheDocument()
    const create = screen.getByRole('button', { name: /Lập phiếu$/ })
    const reason = screen.getByLabelText(/Lý do lập phiếu khi chưa gắn lượt tiếp nhận/)
    await user.type(reason, 'abc')
    expect(create).toBeDisabled()
    await user.type(reason, 'defgh')
    expect(create).toBeEnabled()
    await user.click(create)

    await waitFor(() =>
      expect(calls.find((c) => c.method === 'POST' && c.path === BASE)?.body).toEqual({
        patientId: 'p-1',
        departmentId: 'd-noi',
        encounterNo: null,
        encounterDate: null,
        noEncounterReason: 'abcdefgh',
        kind: 'Nurse',
      }),
    )
  })

  it('bệnh viện tắt gắn lượt tiếp nhận: lập thẳng, không cần lượt hay lý do', async () => {
    const { calls } = mockApi(
      routes({
        [`GET ${BASE}/encounters`]: encounters({ status: 'disabled', items: [] }),
        [`POST ${BASE}`]: detail({ encounterNo: null }),
        [`GET ${BASE}/a-1`]: detail({ encounterNo: null }),
      }),
    )
    renderApp('/nhan-dinh-ngoai-tru/lap-phieu?patientId=p-1')
    const user = userEvent.setup()

    expect(await screen.findByText('Bệnh viện đang không yêu cầu gắn phiếu với lượt tiếp nhận')).toBeInTheDocument()
    await user.click(screen.getByRole('button', { name: /Lập phiếu$/ }))
    await waitFor(() => expect(calls.some((c) => c.method === 'POST' && c.path === BASE)).toBe(true))
  })

  it('lượt vừa bị người khác lập phiếu: báo lỗi của máy chủ và tải lại danh sách lượt', async () => {
    const { calls } = mockApi(
      routes({
        [`GET ${BASE}/encounters`]: encounters(),
        [`POST ${BASE}`]: () =>
          problem(409, 'Lượt tiếp nhận TN-0002 đã có phiếu nhận định NDNT-2026-000009; mỗi lượt tiếp nhận chỉ một phiếu.', {
            code: 'assessments.encounter_taken',
          }),
      }),
    )
    renderApp('/nhan-dinh-ngoai-tru/lap-phieu?patientId=p-1')
    const user = userEvent.setup()

    await user.click(await screen.findByRole('radio', { name: 'Chọn lượt tiếp nhận TN-0002' }))
    await user.click(screen.getByRole('button', { name: /Lập phiếu$/ }))

    expect(await screen.findByText(/đã có phiếu nhận định NDNT-2026-000009/)).toBeInTheDocument()
    await waitFor(() => expect(calls.filter((c) => c.path === `${BASE}/encounters`).length).toBe(2))
  })
})

describe('Phiếu nhận định: nhập, ký hoàn tất, mở lại', () => {
  it('phiếu nháp nhắc các mục đã điền sẵn theo phiếu lần trước', async () => {
    mockApi(
      routes({
        [`GET ${BASE}/a-1`]: detail({
          data: { nutritionGroup: 'adult', allergies: 'yes', allergiesDetail: 'Dị ứng thuốc X (giả lập)', height: '160' },
          inherited: {
            id: 'a-0',
            number: 'NDNT-2026-000001',
            completedAtUtc: '2026-09-20T03:00:00Z',
            keys: ['allergies', 'allergiesDetail', 'height'],
          },
        }),
      }),
    )
    renderApp('/nhan-dinh-ngoai-tru/a-1')

    expect(await screen.findByText('Đã điền sẵn 2 mục theo phiếu NDNT-2026-000001 (hoàn tất 20/09/2026)')).toBeInTheDocument()
    expect(screen.getByText(/Kiểm tra lại với người bệnh và sửa nếu đã thay đổi: Dị ứng; Chiều cao, cm\./)).toBeInTheDocument()
    expect(screen.getByRole('radio', { name: 'Có dị ứng' })).toBeChecked()
    expect(screen.getByText('Các câu Có/Không được chọn sẵn “Không”, giáo dục sức khỏe chọn sẵn “Không cần thiết”')).toBeInTheDocument()
    expect(screen.getByDisplayValue('Dị ứng thuốc X (giả lập)')).toBeInTheDocument()
    // Người lớn: chỉ có tổng điểm của người lớn.
    expect(screen.getByRole('status', { name: 'Tổng điểm người lớn' })).toBeInTheDocument()
    expect(screen.queryByRole('status', { name: 'Số yếu tố nguy cơ PNST' })).not.toBeInTheDocument()
  })

  it('nhóm người lớn/bệnh nhi do phần mềm xếp theo số tháng tuổi: khóa lựa chọn, ghi căn cứ', async () => {
    mockApi(
      routes({
        [`GET ${BASE}/a-1`]: detail({ data: { nutritionGroup: 'pediatric' }, ageGroup: { ageMonths: 191, pediatricMonths: 192 } }),
      }),
    )
    renderApp('/nhan-dinh-ngoai-tru/a-1')

    expect(await screen.findByText(/tuổi của người bệnh: 191 tháng \(dưới 192 tháng là bệnh nhi\)/)).toBeInTheDocument()
    const pediatric = screen.getByRole('radio', { name: /Bệnh nhi/ })
    expect(pediatric).toBeChecked()
    expect(pediatric).toBeDisabled()
    expect(screen.getByRole('radio', { name: /Người lớn/ })).toBeDisabled()
  })

  it('còn mục bắt buộc chưa trả lời thì chưa mở hộp ký; đủ rồi ký bằng chữ ký mẫu và phiếu được khóa', async () => {
    URL.createObjectURL = vi.fn(() => 'blob:chu-ky-mau')
    URL.revokeObjectURL = vi.fn()
    // Không gửi căn cứ xếp nhóm thì câu chọn nhóm không khóa: dùng để thử ẩn/hiện câu hỏi khi đổi câu trả lời.
    let current = detail({ ageGroup: null })
    const { calls } = mockApi(
      routes({
        [`GET ${BASE}/a-1`]: () => current,
        'GET /api/v1/account/signature-specimen': () => new Response('PNG-gia-lap', { headers: { 'Content-Type': 'image/png' } }),
        [`PUT ${BASE}/a-1`]: () => current,
        [`POST ${BASE}/a-1/complete`]: () => (current = completedDetail()),
      }),
    )
    renderApp('/nhan-dinh-ngoai-tru/a-1')
    const user = userEvent.setup()

    await user.click((await screen.findAllByRole('button', { name: /Ký hoàn tất/ }))[0])
    expect(await screen.findByText('Còn 4 mục chưa đạt yêu cầu; xem các ô được đánh dấu đỏ.')).toBeInTheDocument()
    expect(screen.queryByRole('dialog')).not.toBeInTheDocument()
    expect(calls.some((c) => c.path.endsWith('/complete'))).toBe(false)

    // Đổi nhóm đối tượng: câu của người lớn ẩn đi nên hết bị tính là thiếu (thay bằng câu của bệnh nhi), dù không sửa trực tiếp câu đó.
    await user.click(screen.getByRole('radio', { name: 'Bệnh nhi' }))
    expect(screen.getByText('Còn 3 mục chưa đạt yêu cầu; xem các ô được đánh dấu đỏ.')).toBeInTheDocument()
    await user.click(screen.getByRole('radio', { name: 'Người lớn' }))
    await user.click(screen.getByRole('radio', { name: 'Không mất thăng bằng' }))
    expect(screen.getByText('Còn 2 mục chưa đạt yêu cầu; xem các ô được đánh dấu đỏ.')).toBeInTheDocument()
    await user.click(screen.getByRole('radio', { name: 'Không dị ứng' }))
    await user.type(screen.getByLabelText(/Chiều cao/), '160')
    await user.click(screen.getByRole('radio', { name: /Không có bệnh cấp/ }))

    // Lưu nháp gửi nội dung đang nhập.
    await user.click(screen.getAllByRole('button', { name: /Lưu nháp/ })[0])
    await waitFor(() =>
      expect(calls.find((c) => c.method === 'PUT' && c.path === `${BASE}/a-1`)?.body).toEqual({
        data: { nutritionGroup: 'adult', fallUnsteady: 'no', allergies: 'none', height: '160', adultAcute: 'no' },
      }),
    )

    await user.click(screen.getAllByRole('button', { name: /Ký hoàn tất/ })[0])
    const dialog = await screen.findByRole('dialog', { name: /Ký hoàn tất phiếu NDNT-2026-000002/ })
    expect(await within(dialog).findByRole('img', { name: 'Chữ ký mẫu của bạn' })).toBeInTheDocument()
    await user.click(within(dialog).getByRole('button', { name: 'Ký hoàn tất' }))

    await waitFor(() =>
      expect(calls.find((c) => c.path === `${BASE}/a-1/complete`)?.body).toEqual({
        data: { nutritionGroup: 'adult', fallUnsteady: 'no', allergies: 'none', height: '160', adultAcute: 'no' },
        useSpecimen: true,
      }),
    )
    // Phiếu đã khóa: không còn nút sửa, có nút mở lại.
    expect(await screen.findByRole('button', { name: /Mở lại để sửa/ })).toBeInTheDocument()
    expect(screen.queryByRole('button', { name: /Lưu nháp/ })).not.toBeInTheDocument()
    expect(screen.getByRole('radio', { name: 'Không dị ứng' })).toBeDisabled()
    expect(screen.getByText(/Điều dưỡng Demo \(Điều dưỡng\)/)).toBeInTheDocument()
  })

  it('máy chủ báo còn thiếu khi hoàn tất: đóng hộp ký, đánh dấu mục thiếu', async () => {
    URL.createObjectURL = vi.fn(() => 'blob:chu-ky-mau')
    URL.revokeObjectURL = vi.fn()
    mockApi(
      routes({
        [`GET ${BASE}/a-1`]: detail({ data: { fallUnsteady: 'no', allergies: 'none', height: '160', nutritionGroup: 'adult', adultAcute: 'no' } }),
        'GET /api/v1/account/signature-specimen': () => new Response('PNG-gia-lap', { headers: { 'Content-Type': 'image/png' } }),
        [`POST ${BASE}/a-1/complete`]: () =>
          problem(400, 'Phiếu chưa đủ thông tin để hoàn tất.', {
            code: 'assessments.incomplete',
            errors: { height: ['Chiều cao không hợp lệ.'] },
          }),
      }),
    )
    renderApp('/nhan-dinh-ngoai-tru/a-1')
    const user = userEvent.setup()

    await user.click((await screen.findAllByRole('button', { name: /Ký hoàn tất/ }))[0])
    const dialog = await screen.findByRole('dialog', { name: /Ký hoàn tất phiếu/ })
    await within(dialog).findByRole('img', { name: 'Chữ ký mẫu của bạn' })
    await user.click(within(dialog).getByRole('button', { name: 'Ký hoàn tất' }))

    expect(await screen.findByText('Chiều cao không hợp lệ.')).toBeInTheDocument()
    expect(screen.getByText('Còn 1 mục chưa đạt yêu cầu; xem các ô được đánh dấu đỏ.')).toBeInTheDocument()
    await waitFor(() => expect(screen.queryByRole('dialog', { name: /Ký hoàn tất phiếu/ })).not.toBeInTheDocument())
  })

  it('phiếu đã hoàn tất: mở lại phải ghi lý do; mở lại xong sửa được và nhắc ký lại', async () => {
    let current = completedDetail()
    const { calls } = mockApi(
      routes({
        [`GET ${BASE}/a-1`]: () => current,
        [`POST ${BASE}/a-1/reopen`]: () =>
          (current = detail({
            data: current.data,
            reopenedByName: 'Điều dưỡng Demo',
            reopenedAtUtc: '2026-12-23T05:00:00Z',
            reopenReason: 'Ghi nhầm chiều cao',
            actions: { canEdit: true, canComplete: true, canReopen: false, canDelete: false },
          })),
      }),
    )
    renderApp('/nhan-dinh-ngoai-tru/a-1')
    const user = userEvent.setup()

    await user.click(await screen.findByRole('button', { name: /Mở lại để sửa/ }))
    const dialog = await screen.findByRole('dialog', { name: 'Mở lại phiếu NDNT-2026-000002' })
    const ok = within(dialog).getByRole('button', { name: 'Mở lại' })
    await user.type(within(dialog).getByLabelText('Lý do mở lại'), 'abc')
    expect(ok).toBeDisabled()
    await user.clear(within(dialog).getByLabelText('Lý do mở lại'))
    await user.type(within(dialog).getByLabelText('Lý do mở lại'), ' Ghi nhầm chiều cao ')
    await user.click(ok)

    await waitFor(() => expect(calls.find((c) => c.path === `${BASE}/a-1/reopen`)?.body).toEqual({ reason: 'Ghi nhầm chiều cao' }))
    expect(await screen.findByText('Phiếu đã được mở lại để sửa: sửa xong phải ký hoàn tất lại.')).toBeInTheDocument()
    expect(screen.getByRole('radio', { name: 'Không dị ứng' })).toBeEnabled()
    // Phiếu đã từng hoàn tất: không có nút xóa.
    expect(screen.queryByRole('button', { name: /Xóa phiếu nháp/ })).not.toBeInTheDocument()
  })

  // Quyết định 206: phần mềm tự gửi PDF lên HIS sau khi ký, trang phiếu cho biết đã lên chưa.
  describe('trạng thái trên HIS', () => {
    const STATUS = '/api/v1/emr/forms/Assessment/a-1/status'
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
    const emrFiling = {
      'GET /api/v1/features': { his: false, smartCa: false, patientSource: false, departmentsFromHis: false, emrFiling: true },
    }

    it('phiếu đã lên HIS: mở lại thì báo ngay HIS còn bản cũ, ký lại thì thêm bản mới đang chờ gửi', async () => {
      URL.createObjectURL = vi.fn(() => 'blob:chu-ky-mau')
      URL.revokeObjectURL = vi.fn()
      let current = completedDetail()
      let status = his({ state: 'Sent', sentAtUtc: '2026-12-23T04:36:00Z', sentByName: 'Điều dưỡng Demo', automatic: true })
      mockApi(
        routes({
          ...emrFiling,
          [`GET ${STATUS}`]: () => status,
          [`GET ${BASE}/a-1`]: () => current,
          'GET /api/v1/account/signature-specimen': () => new Response('PNG-gia-lap', { headers: { 'Content-Type': 'image/png' } }),
          [`POST ${BASE}/a-1/reopen`]: () => {
            status = his({ earlierVersionOnHis: true })
            return (current = detail({ data: current.data, reopenedAtUtc: '2026-12-23T05:00:00Z', reopenReason: 'Ghi nhầm chiều cao' }))
          },
          [`POST ${BASE}/a-1/complete`]: () => {
            status = his({ state: 'Waiting', earlierVersionOnHis: true })
            return (current = completedDetail({ completedAtUtc: '2026-12-23T05:10:00Z', reopenedAtUtc: '2026-12-23T05:00:00Z' }))
          },
        }),
      )
      const { queryClient } = renderApp('/nhan-dinh-ngoai-tru/a-1')
      // Như ứng dụng thật: số liệu vừa tải thì chưa tải lại, nên trang phải tự báo trạng thái đã cũ.
      queryClient.setDefaultOptions({ queries: { retry: false, staleTime: 30_000 } })
      const user = userEvent.setup()

      expect(await screen.findByText(/^Đã lên HIS lúc .*, Điều dưỡng Demo \(tự gửi\)$/)).toBeInTheDocument()
      await user.click(screen.getByRole('button', { name: /Mở lại để sửa/ }))
      const reopen = await screen.findByRole('dialog', { name: 'Mở lại phiếu NDNT-2026-000002' })
      await user.type(within(reopen).getByLabelText('Lý do mở lại'), 'Ghi nhầm chiều cao')
      await user.click(within(reopen).getByRole('button', { name: 'Mở lại' }))

      expect(await screen.findByText('HIS còn bản cũ của phiếu này, cần gỡ trên HIS.')).toBeInTheDocument()
      expect(screen.queryByText(/^Đã lên HIS/)).not.toBeInTheDocument()

      await user.click((await screen.findAllByRole('button', { name: /Ký hoàn tất/ }))[0])
      const sign = await screen.findByRole('dialog', { name: /Ký hoàn tất phiếu NDNT-2026-000002/ })
      await within(sign).findByRole('img', { name: 'Chữ ký mẫu của bạn' })
      await user.click(within(sign).getByRole('button', { name: 'Ký hoàn tất' }))

      expect(await screen.findByText('Chờ gửi lên HIS')).toBeInTheDocument()
      expect(screen.getByText('HIS còn bản cũ của phiếu này, cần gỡ trên HIS.')).toBeInTheDocument()
    })

    it('phiếu nháp chưa ký lần nào thì không hỏi trạng thái trên HIS', async () => {
      const { calls } = mockApi(routes({ ...emrFiling, [`GET ${STATUS}`]: his({ state: 'Ready' }), [`GET ${BASE}/a-1`]: detail() }))
      const { queryClient } = renderApp('/nhan-dinh-ngoai-tru/a-1')

      expect(await screen.findByRole('heading', { name: 'Phiếu nhận định NDNT-2026-000002' })).toBeInTheDocument()
      await waitFor(() => expect(queryClient.getQueryData(['features'])).toBeDefined())
      await waitFor(() => expect(queryClient.isFetching()).toBe(0))
      expect(calls.some((c) => c.path === STATUS)).toBe(false)
      expect(screen.queryByText('Chưa gửi lên HIS')).not.toBeInTheDocument()
    })
  })

  it('người chỉ xem: nội dung khóa, không có nút lưu, ký, mở lại, xóa', async () => {
    const readOnly = { canEdit: false, canComplete: false, canReopen: false, canDelete: false }
    mockApi(
      routes(
        { [`GET ${BASE}/a-1`]: completedDetail({ actions: readOnly, hasSpecimen: false }) },
        session({ permissions: [Permissions.AssessmentsRead] }),
      ),
    )
    renderApp('/nhan-dinh-ngoai-tru/a-1')

    expect(await screen.findByRole('heading', { name: 'Phiếu nhận định NDNT-2026-000002' })).toBeInTheDocument()
    expect(screen.getByRole('radio', { name: 'Không dị ứng' })).toBeDisabled()
    for (const name of [/Lưu nháp/, /Ký hoàn tất/, /Mở lại để sửa/, /Xóa phiếu nháp/]) {
      expect(screen.queryByRole('button', { name })).not.toBeInTheDocument()
    }
    expect(screen.getByRole('button', { name: /Xem PDF/ })).toBeInTheDocument()
  })

  it('xóa phiếu nháp lập nhầm rồi về danh sách', async () => {
    const { calls } = mockApi(routes({ [`GET ${BASE}/a-1`]: detail(), [`DELETE ${BASE}/a-1`]: () => noContent() }))
    const { router } = renderApp('/nhan-dinh-ngoai-tru/a-1')
    const user = userEvent.setup()

    await user.click(await screen.findByRole('button', { name: /Xóa phiếu nháp/ }))
    await user.click(await screen.findByRole('button', { name: 'Xóa phiếu' }))

    await waitFor(() => expect(router.state.location.pathname).toBe('/nhan-dinh-ngoai-tru'))
    expect(calls.some((c) => c.method === 'DELETE' && c.path === `${BASE}/a-1`)).toBe(true)
  })
})

// Quyết định 165: phiếu dành cho bác sĩ, lập trước khi khám.
describe('Phiếu nhận định dành cho bác sĩ', () => {
  const doctor = (permissions: string[] = [Permissions.AssessmentsRecordDoctor, Permissions.AssessmentsRead, Permissions.PatientsRead]) =>
    session({ id: 'u-bs', userName: 'bacsi.demo', fullName: 'Bác sĩ Demo', title: 'Bác sĩ', permissions })
  const context = { canRecord: false, canRecordDoctor: true, canRead: true, encountersRequired: true }

  const doctorDefinition: TemplateDefinition = {
    title: 'Phiếu sàng lọc và nhận định ban đầu ngoại trú (Dành cho bác sĩ)',
    sections: [
      {
        title: 'Dinh dưỡng',
        blocks: [
          {
            type: 'choice',
            key: 'nutritionGroup',
            label: 'Đối tượng đánh giá',
            required: true,
            options: [
              { value: 'adult', label: 'Người lớn' },
              { value: 'pediatric', label: 'Bệnh nhi' },
            ],
          },
          {
            type: 'choice',
            key: 'adultNutritionLevel',
            label: 'Mức độ nguy cơ',
            required: true,
            visibleWhen: { field: 'nutritionGroup', in: ['adult'] },
            options: [
              { value: 'none', label: 'Không nguy cơ (No risk)' },
              { value: 'high', label: 'Nguy cơ cao (High risk)' },
            ],
          },
          { type: 'paragraph', text: 'Duy trì chế độ dinh dưỡng', visibleWhen: { field: 'adultNutritionLevel', in: ['none'] } },
          { type: 'paragraph', text: 'Bổ sung dinh dưỡng', visibleWhen: { field: 'adultNutritionLevel', in: ['high'] } },
        ],
      },
    ],
  }
  const nurseForm = {
    id: 'a-0',
    number: 'NDNT-2026-000001',
    status: 'Completed' as const,
    completedByName: 'Điều dưỡng Demo',
    completedAtUtc: '2026-12-23T04:20:00Z',
    score: 2,
    bmi: '21,5',
    suggestedLevel: 'high',
  }
  const doctorDetail = (overrides: Partial<AssessmentDetail> = {}) =>
    detail({
      kind: 'Doctor',
      number: 'NDBS-2026-000003',
      definition: doctorDefinition,
      data: { nutritionGroup: 'adult', adultNutritionLevel: 'none' },
      nurseForm,
      ...overrides,
    })

  it('loại phiếu lập theo địa chỉ trang và quyền của tài khoản', () => {
    const doctorPage = new URLSearchParams('loai=bac-si')
    expect(createKindOf(doctorPage, true, true)).toBe('Doctor')
    expect(createKindOf(new URLSearchParams(), true, true)).toBe('Nurse')
    expect(createKindOf(new URLSearchParams(), false, true)).toBe('Doctor')
    expect(createKindOf(doctorPage, true, false)).toBe('Nurse')
  })

  it('bác sĩ chỉ có nút lập phiếu bác sĩ; danh sách ghi loại phiếu và lọc được', async () => {
    const { calls } = mockApi(
      routes(
        {
          [`GET ${BASE}/context`]: context,
          [`GET ${BASE}`]: paged([listItem(), listItem({ id: 'a-3', number: 'NDBS-2026-000003', kind: 'Doctor' })]),
        },
        doctor(),
      ),
    )
    renderApp('/nhan-dinh-ngoai-tru')
    const user = userEvent.setup()

    expect(await screen.findByRole('link', { name: /Lập phiếu bác sĩ/ })).toHaveAttribute('href', '/nhan-dinh-ngoai-tru/lap-phieu?loai=bac-si')
    expect(screen.queryByRole('link', { name: /Lập phiếu (nhận định|điều dưỡng)/ })).not.toBeInTheDocument()
    const row = (await screen.findByRole('link', { name: 'NDBS-2026-000003' })).closest('tr')!
    expect(within(row).getByText('Bác sĩ')).toBeInTheDocument()

    await user.click(screen.getByRole('combobox', { name: 'Lọc theo loại phiếu' }))
    await user.click(await screen.findByTitle('Bác sĩ'))
    await waitFor(() => expect(calls.some((c) => c.path === BASE && c.search.includes('kind=Doctor'))).toBe(true))
  })

  it('lập phiếu bác sĩ: tra lượt và gửi đúng loại phiếu', async () => {
    const { calls } = mockApi(
      routes(
        {
          [`GET ${BASE}/context`]: context,
          [`GET ${BASE}/encounters`]: encounters(),
          [`POST ${BASE}`]: doctorDetail(),
          [`GET ${BASE}/a-1`]: doctorDetail(),
        },
        doctor(),
      ),
    )
    const { router } = renderApp('/nhan-dinh-ngoai-tru/lap-phieu?patientId=p-1')
    const user = userEvent.setup()

    expect(await screen.findByRole('heading', { name: 'Lập phiếu nhận định ban đầu ngoại trú (dành cho bác sĩ)' })).toBeInTheDocument()
    await user.click(await screen.findByRole('radio', { name: 'Chọn lượt tiếp nhận TN-0002' }))
    expect(calls.find((c) => c.path === `${BASE}/encounters`)!.search).toBe('?patientId=p-1&kind=Doctor')
    await user.click(screen.getByRole('button', { name: /Lập phiếu$/ }))

    await waitFor(() => expect(router.state.location.pathname).toBe('/nhan-dinh-ngoai-tru/a-1'))
    expect(calls.find((c) => c.method === 'POST' && c.path === BASE)!.body).toMatchObject({ kind: 'Doctor', encounterNo: 'TN-0002' })
  })

  it('mức đang chọn khác phiếu điều dưỡng: cảnh báo, bấm "Dùng mức này" thì đổi', async () => {
    mockApi(routes({ [`GET ${BASE}/a-1`]: doctorDetail() }, doctor()))
    renderApp('/nhan-dinh-ngoai-tru/a-1')
    const user = userEvent.setup()

    expect(await screen.findByText('Theo phiếu điều dưỡng: Nguy cơ cao')).toBeInTheDocument()
    expect(screen.getByText(/2 điểm dinh dưỡng, BMI 21,5/)).toBeInTheDocument()
    expect(screen.getByRole('link', { name: 'NDNT-2026-000001' })).toHaveAttribute('href', '/nhan-dinh-ngoai-tru/a-0')

    // Chỉ hiện giải pháp dinh dưỡng của mức đang chọn.
    expect(screen.getByText('Duy trì chế độ dinh dưỡng')).toBeInTheDocument()
    expect(screen.queryByText('Bổ sung dinh dưỡng')).not.toBeInTheDocument()

    await user.click(screen.getByRole('button', { name: 'Dùng mức này' }))
    expect(screen.getByText('Bổ sung dinh dưỡng')).toBeInTheDocument()
    expect(screen.queryByText('Duy trì chế độ dinh dưỡng')).not.toBeInTheDocument()
    expect(screen.getByRole('radio', { name: /Nguy cơ cao/ })).toBeChecked()
    expect(await screen.findByText(/Bác sĩ xem lại và đổi mức nếu cần/)).toBeInTheDocument()
    expect(screen.queryByRole('button', { name: 'Dùng mức này' })).not.toBeInTheDocument()
  })

  it('điều dưỡng chưa lập hoặc chưa ký: nhắc bác sĩ tự chọn, chưa chọn thì chưa ký được', async () => {
    mockApi(routes({ [`GET ${BASE}/a-1`]: doctorDetail({ data: { nutritionGroup: 'adult' }, nurseForm: null }) }, doctor()))
    renderApp('/nhan-dinh-ngoai-tru/a-1')
    const user = userEvent.setup()

    expect(await screen.findByText(/chưa có phiếu nhận định của điều dưỡng/)).toBeInTheDocument()
    await user.click(screen.getAllByRole('button', { name: /Ký hoàn tất/ })[0])
    expect(screen.queryByRole('dialog')).not.toBeInTheDocument()
    await user.click(screen.getByRole('radio', { name: /Không nguy cơ/ }))
    await user.click(screen.getAllByRole('button', { name: /Ký hoàn tất/ })[0])
    expect(await screen.findByText(/Bạn ký với tư cách bác sĩ thực hiện/)).toBeInTheDocument()
  })

  it('phiếu bác sĩ còn nháp nhắc cả hai phiếu trước; phiếu đã hoàn tất thì không (quyết định 179)', async () => {
    const priorSteps: AssessmentDetail['priorSteps'] = [
      { issue: 'RegistrationMissing', id: null, number: null },
      { issue: 'NurseUnsigned', id: null, number: 'NDNT-2026-000001' },
    ]
    mockApi(routes({ [`GET ${BASE}/a-1`]: doctorDetail({ priorSteps }) }, doctor()))
    const { unmount } = renderApp('/nhan-dinh-ngoai-tru/a-1')

    expect(await screen.findByText('Còn bước trước chưa làm xong')).toBeInTheDocument()
    expect(screen.getByText(/chưa có phiếu đăng ký khám bệnh ngoại trú/)).toBeInTheDocument()
    expect(screen.getByText(/Điều dưỡng chưa ký hoàn tất phiếu nhận định ban đầu NDNT-2026-000001/)).toBeInTheDocument()
    // Bác sĩ không có quyền lập phiếu đăng ký: chỉ nhắc, không có đường dẫn lập.
    expect(screen.queryByRole('link', { name: 'Lập phiếu' })).not.toBeInTheDocument()
    expect(screen.getAllByRole('button', { name: /Ký hoàn tất/ })[0]).toBeEnabled()
    unmount()

    mockApi(routes({ [`GET ${BASE}/a-1`]: completedDetail({ priorSteps: [] }) }, doctor()))
    renderApp('/nhan-dinh-ngoai-tru/a-1')
    expect((await screen.findAllByText(/NDNT-2026/)).length).toBeGreaterThan(0)
    expect(screen.queryByText('Còn bước trước chưa làm xong')).not.toBeInTheDocument()
  })

  it('từ phiếu điều dưỡng, bác sĩ mở trang lập phiếu của mình cho đúng người bệnh', async () => {
    mockApi(routes({ [`GET ${BASE}/a-1`]: completedDetail() }, doctor()))
    renderApp('/nhan-dinh-ngoai-tru/a-1')
    expect(await screen.findByRole('link', { name: /Lập phiếu bác sĩ/ })).toHaveAttribute(
      'href',
      '/nhan-dinh-ngoai-tru/lap-phieu?loai=bac-si&patientId=p-1',
    )
  })
})
