import { screen, waitFor, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import dayjs from 'dayjs'
import { describe, expect, it } from 'vitest'
import type { AssessmentDetail } from '../../api/outpatientAssessments'
import type { SigningTime, SubjectSigningTimes } from '../../api/signingTimes'
import { Permissions } from '../../auth/permissions'
import { baseRoutes, session } from '../../test/fixtures'
import { mockApi, problem } from '../../test/mockApi'
import { renderApp } from '../../test/renderApp'

// Dữ liệu giả lập.
const BASE = '/api/v1/signing-times'
const item = (overrides: Partial<SigningTime> = {}): SigningTime => ({
  id: 's-1',
  subject: 'Assessment',
  subjectId: 'a-1',
  subjectNumber: 'NDNT-2026-000002',
  subjectTitle: 'Phiếu nhận định (giả lập)',
  stepLabel: 'Điều dưỡng ký hoàn tất',
  departmentName: 'Khoa Nội tổng hợp',
  requestedByName: 'Điều dưỡng Demo',
  requestedAtUtc: '2026-12-23T07:00:00Z',
  proposedAtUtc: '2026-12-23T04:30:00Z',
  earliestAtUtc: '2026-12-23T04:00:00Z',
  reason: 'Quên ký do đông người bệnh',
  status: 'PendingDepartment',
  departmentDecidedByName: null,
  departmentDecidedAtUtc: null,
  departmentNote: null,
  planningDecidedByName: null,
  planningDecidedAtUtc: null,
  planningNote: null,
  rejectReason: null,
  usedAtUtc: null,
  canDecide: false,
  canWithdraw: true,
  ...overrides,
})

const createdAt = dayjs().subtract(3, 'hour').startOf('minute')
const assessment: AssessmentDetail = {
  id: 'a-1',
  number: 'NDNT-2026-000002',
  kind: 'Nurse',
  status: 'Draft',
  definitionVersion: 1,
  definition: { title: 'Phiếu (giả lập)', signatures: { decision: 'none' }, sections: [{ blocks: [{ type: 'text', key: 'note', label: 'Ghi chú' }] }] },
  data: {},
  scores: {},
  ageGroup: null,
  patient: {
    id: 'p-1', fullName: 'Phạm Thị Dung (giả lập)', dateOfBirth: '1988-04-05', gender: 'Female', citizenId: '036188000125',
    phoneNumber: null, address: null, patientCode: 'BN000125',
  } as unknown as AssessmentDetail['patient'],
  departmentId: 'd-noi',
  departmentName: 'Khoa Nội tổng hợp',
  encounterNo: null,
  encounterReceivedAt: null,
  encounterPlace: null,
  encounterReceivedBy: null,
  noEncounterReason: null,
  inherited: null,
  nurseForm: null,
  createdByName: 'Điều dưỡng Demo',
  createdAtUtc: createdAt.toISOString(),
  updatedAtUtc: createdAt.toISOString(),
  completedByName: null,
  completedByTitle: null,
  completedAtUtc: null,
  reopenedByName: null,
  reopenedAtUtc: null,
  reopenReason: null,
  hasSpecimen: true,
  actions: { canEdit: true, canComplete: true, canReopen: false, canDelete: true },
}

const nurse = session({ permissions: [Permissions.AssessmentsRecord, Permissions.AssessmentsRead] })
const head = session({ permissions: [Permissions.SigningTimeApproveDepartment] })
const none: SubjectSigningTimes = { canPropose: true, earliestAtUtc: createdAt.toISOString(), current: null, items: [], backdateMinutes: 0, limit: null }

function openAssessment(initial: SubjectSigningTimes, extra: Record<string, object> = {}) {
  let data = initial
  const api = mockApi({
    ...baseRoutes(nurse),
    'GET /api/v1/outpatient-assessments/a-1': assessment,
    [`GET ${BASE}/subject/Assessment/a-1`]: () => data,
    ...extra,
  })
  renderApp('/nhan-dinh-ngoai-tru/a-1')
  return { ...api, set: (next: SubjectSigningTimes) => (data = next) }
}

const signButtons = () => screen.getAllByRole('button', { name: /Ký hoàn tất/ })

describe('Đề xuất thời gian ký trên phiếu (quyết định 176)', () => {
  it('chọn giờ, ghi lý do rồi gửi; đang chờ duyệt thì khóa nút ký', async () => {
    const user = userEvent.setup()
    const pending = item({ proposedAtUtc: createdAt.add(30, 'minute').toISOString() })
    const { calls, set } = openAssessment(none, {
      [`POST ${BASE}`]: () => {
        set({ ...none, canPropose: false, earliestAtUtc: createdAt.toISOString(), current: pending, items: [pending] })
        return pending
      },
    } as unknown as Record<string, object>)

    // Không bày sẵn: nằm trong menu "Thao tác khác".
    const more = await screen.findByRole('button', { name: 'Thao tác khác' })
    expect(screen.queryByText('Đề xuất thời gian ký')).not.toBeInTheDocument()
    await user.click(more)
    await user.click(await screen.findByRole('menuitem', { name: /Đề xuất thời gian ký/ }))
    const dialog = await screen.findByRole('dialog', { name: 'Đề xuất thời gian ký' })
    const time = within(dialog).getByLabelText('Thời gian ký')

    // Trước lúc lập phiếu: không gửi.
    await user.type(time, `${createdAt.subtract(1, 'hour').format('DD/MM/YYYY HH:mm')}{Enter}`)
    await user.click(within(dialog).getByRole('button', { name: 'Gửi đề xuất' }))
    expect(await within(dialog).findByText(/Ghi lý do, ít nhất 5 ký tự/)).toBeInTheDocument()
    expect(calls.some((c) => c.method === 'POST' && c.path === BASE)).toBe(false)

    await user.clear(time)
    await user.type(time, `${createdAt.add(30, 'minute').format('DD/MM/YYYY HH:mm')}{Enter}`)
    await user.click(within(dialog).getByLabelText('Lý do'))
    await user.paste('Quên ký do đông người bệnh')
    await user.click(within(dialog).getByRole('button', { name: 'Gửi đề xuất' }))

    expect(await screen.findByText(/đang chờ Trưởng khoa duyệt: chưa ký được/)).toBeInTheDocument()
    expect(calls.find((c) => c.method === 'POST' && c.path === BASE)!.body).toEqual({
      subject: 'Assessment',
      subjectId: 'a-1',
      proposedAt: createdAt.add(30, 'minute').toISOString(),
      reason: 'Quên ký do đông người bệnh',
    })
    signButtons().forEach((button) => expect(button).toBeDisabled())
  })

  it('rút đề xuất thì ký lại được, đề xuất đã rút vẫn còn trong lịch sử', async () => {
    const user = userEvent.setup()
    const pending = item()
    const { set } = openAssessment({ ...none, canPropose: false, current: pending, items: [pending] }, {
      [`POST ${BASE}/s-1/withdraw`]: () => {
        set({ ...none, items: [{ ...pending, status: 'Closed', canWithdraw: false }] })
        return { ...pending, status: 'Closed' }
      },
    } as unknown as Record<string, object>)

    await screen.findByText(/đang chờ Trưởng khoa duyệt: chưa ký được/)
    await user.click(screen.getByRole('button', { name: 'Rút đề xuất' }))
    await user.click((await screen.findAllByRole('button', { name: 'Rút đề xuất' })).at(-1)!)
    await waitFor(() => signButtons().forEach((button) => expect(button).toBeEnabled()))
    expect(screen.getByText('Đã đóng')).toBeInTheDocument()
  })

  it('đã duyệt đủ hai bước: ký được, thấy giờ sẽ ghi và người duyệt', async () => {
    const approved = item({
      status: 'Approved',
      departmentDecidedByName: 'Trưởng khoa Demo',
      departmentDecidedAtUtc: '2026-12-23T07:10:00Z',
      planningDecidedByName: 'Phòng KHTH Demo',
      planningDecidedAtUtc: '2026-12-23T07:20:00Z',
    })
    openAssessment({ ...none, canPropose: false, earliestAtUtc: approved.earliestAtUtc, current: approved, items: [approved] })

    expect(await screen.findByText(/Đã duyệt: bạn ký thì phiếu ghi giờ/)).toBeInTheDocument()
    expect(screen.getByText(/Trưởng khoa Demo,/)).toBeInTheDocument()
    expect(screen.getByText(/Phòng KHTH Demo,/)).toBeInTheDocument()
    signButtons().forEach((button) => expect(button).toBeEnabled())
    expect(screen.queryByRole('button', { name: 'Thao tác khác' })).not.toBeInTheDocument()
  })

  it('không đến lượt ký và chưa có đề xuất nào thì không hiện gì thêm', async () => {
    const { calls } = openAssessment({ ...none, canPropose: false, earliestAtUtc: null, current: null, items: [] })

    await waitFor(() => expect(calls.some((c) => c.path.startsWith(`${BASE}/subject/`))).toBe(true))
    expect(await screen.findByText('Nội dung nhận định')).toBeInTheDocument()
    expect(screen.queryByRole('button', { name: 'Thao tác khác' })).not.toBeInTheDocument()
    expect(screen.queryByText('Thời gian ký được đề xuất')).not.toBeInTheDocument()
  })
})

describe('Hạn ký theo giờ tiếp nhận (quyết định 178)', () => {
  const limit = {
    minutes: 60,
    startAtUtc: createdAt.toISOString(),
    fromEncounter: true,
    deadlineAtUtc: createdAt.add(60, 'minute').toISOString(),
    overdue: true,
    blocked: true,
  }

  it('quá hạn chưa duyệt: khóa nút ký, chỉ cách đề xuất', async () => {
    openAssessment({ ...none, limit })

    expect(await screen.findByText(/Quá hạn ký: đã quá 60 phút từ lúc tiếp nhận/)).toBeInTheDocument()
    expect(screen.getByText(/Bấm nút ⋯ cạnh nút ký/)).toBeInTheDocument()
    signButtons().forEach((button) => expect(button).toBeDisabled())
  })

  it('không có quyền đề xuất thì nhắc báo quản trị', async () => {
    openAssessment({ ...none, canPropose: false, limit })

    expect(await screen.findByText(/báo quản trị cấp quyền/)).toBeInTheDocument()
    expect(screen.queryByRole('button', { name: 'Thao tác khác' })).not.toBeInTheDocument()
  })

  it('quá hạn nhưng đã duyệt thì ký được', async () => {
    const approved = item({ status: 'Approved', departmentNote: 'Đồng ý, ca đông' })
    openAssessment({ ...none, canPropose: false, current: approved, items: [approved], limit: { ...limit, blocked: false } })

    expect(await screen.findByText('Đồng ý, ca đông')).toBeInTheDocument()
    expect(screen.queryByText(/Quá hạn ký/)).not.toBeInTheDocument()
    signButtons().forEach((button) => expect(button).toBeEnabled())
  })

  it('mới tính tạm theo lúc lập phiếu thì chỉ cảnh báo', async () => {
    openAssessment({ ...none, limit: { ...limit, fromEncounter: false, blocked: false } })

    expect(await screen.findByText('Phiếu lập đã quá 60 phút')).toBeInTheDocument()
    signButtons().forEach((button) => expect(button).toBeEnabled())
  })
})

describe('Sai thứ tự thời gian (quyết định 185, 186)', () => {
  const orderIssue = 'Lượt này đã bắt đầu khám lúc 08:10 30/12/2026'

  it('cảnh báo: ký được sau khi xác nhận chịu trách nhiệm; không đồng ý thì không gửi lại', async () => {
    const user = userEvent.setup()
    const { calls } = openAssessment({ ...none, orderIssue, orderBlocks: false }, {
      'GET /api/v1/account/signature-specimen': () => new Response('PNG-gia-lap', { headers: { 'Content-Type': 'image/png' } }),
      'POST /api/v1/outpatient-assessments/a-1/complete': (call: { body: { acceptOutOfOrder?: boolean } }) =>
        call.body.acceptOutOfOrder
          ? { ...assessment, status: 'Completed', actions: { canEdit: false, canComplete: false, canReopen: false, canDelete: false } }
          : problem(409, `${orderIssue}.`, { code: 'signing_times.out_of_order_warning' }),
    } as unknown as Record<string, object>)
    const sent = () => calls.filter((c) => c.path.endsWith('/complete')).map((c) => (c.body as { acceptOutOfOrder?: boolean }).acceptOutOfOrder)

    expect(await screen.findByText(`Sai thứ tự thời gian: ${orderIssue}`)).toBeInTheDocument()
    await user.click(signButtons()[0])
    const sign = await screen.findByRole('dialog', { name: /Ký hoàn tất phiếu/ })
    expect(await within(sign).findByRole('img', { name: 'Chữ ký mẫu của bạn' })).toBeInTheDocument()
    await user.click(within(sign).getByRole('button', { name: 'Ký hoàn tất' }))
    await user.click(await screen.findByRole('button', { name: 'Không ký' }))
    expect(sent()).toEqual([undefined])

    await user.click(within(sign).getByRole('button', { name: 'Ký hoàn tất' }))
    // Hộp hỏi lần trước còn trong trang thử (jsdom không chạy hiệu ứng đóng): bấm ở hộp mới nhất.
    await waitFor(() => expect(sent()).toHaveLength(2))
    await waitFor(() => expect(screen.getAllByRole('button', { name: 'Đồng ý, tôi chịu trách nhiệm' })).toHaveLength(2))
    await user.click(screen.getAllByRole('button', { name: 'Đồng ý, tôi chịu trách nhiệm' })[1])
    expect(await screen.findByText('Đã ký hoàn tất. Phiếu đã được khóa.')).toBeInTheDocument()
    expect(sent()).toEqual([undefined, undefined, true])
  })

  it('chặn: khóa nút ký, chỉ cách đề xuất', async () => {
    openAssessment({ ...none, orderIssue, orderBlocks: true })

    expect(await screen.findByText(`${orderIssue}: chưa ký được`)).toBeInTheDocument()
    expect(screen.getByText(/Bấm nút ⋯ cạnh nút ký/)).toBeInTheDocument()
    signButtons().forEach((button) => expect(button).toBeDisabled())
  })

  it('đã được duyệt thì ký được', async () => {
    const approved = item({ status: 'Approved' })
    openAssessment({ ...none, canPropose: false, current: approved, items: [approved], orderIssue, orderBlocks: true })

    expect(await screen.findByText(/Đã duyệt: bạn ký thì phiếu ghi giờ/)).toBeInTheDocument()
    expect(screen.queryByText(/chưa ký được/)).not.toBeInTheDocument()
    signButtons().forEach((button) => expect(button).toBeEnabled())
  })
})

describe('Còn hạn ký', () => {
  it('báo giờ cuối được ký', async () => {
    const deadline = createdAt.add(1, 'day')
    openAssessment({
      ...none,
      limit: { minutes: 1440, startAtUtc: createdAt.toISOString(), fromEncounter: true, deadlineAtUtc: deadline.toISOString(), overdue: false, blocked: false },
    })

    expect(await screen.findByText(/Ký trước .*trong 1440 phút từ lúc tiếp nhận/)).toBeInTheDocument()
    signButtons().forEach((button) => expect(button).toBeEnabled())
  })
})

describe('Trang Duyệt thời gian ký (quyết định 176)', () => {
  it('duyệt; đề xuất chưa đến bước của mình thì không có nút', async () => {
    const user = userEvent.setup()
    const { calls } = mockApi({
      ...baseRoutes(head),
      [`GET ${BASE}`]: [
        item({ canDecide: true, canWithdraw: false }),
        item({ id: 's-2', subjectNumber: 'NDNT-2026-000003', status: 'PendingPlanning', canWithdraw: false }),
      ],
      [`POST ${BASE}/s-1/decide`]: item({ status: 'PendingPlanning' }),
    })
    renderApp('/duyet-thoi-gian-ky')

    const first = await screen.findByRole('article', { name: 'Đề xuất của phiếu NDNT-2026-000002' })
    expect(within(first).getByText('Quên ký do đông người bệnh')).toBeInTheDocument()
    const second = screen.getByRole('article', { name: 'Đề xuất của phiếu NDNT-2026-000003' })
    expect(within(second).queryByRole('button')).not.toBeInTheDocument()

    await user.click(within(first).getByRole('button', { name: /^\S*\s*Duyệt$/ }))
    const dialog = await screen.findByRole('dialog', { name: /Duyệt giờ ký .* của phiếu NDNT-2026-000002/ })
    await user.click(within(dialog).getByLabelText('Ý kiến khi duyệt'))
    await user.paste('Đồng ý, ca đông')
    await user.click(within(dialog).getByRole('button', { name: 'Duyệt' }))
    expect(await screen.findByText('Đã duyệt; phiếu NDNT-2026-000002 chuyển Phòng KHTH duyệt.')).toBeInTheDocument()
    expect(calls.find((c) => c.path === `${BASE}/s-1/decide`)!.body).toEqual({ approve: true, reason: 'Đồng ý, ca đông' })
  })

  it('duyệt không ghi ý kiến cũng được', async () => {
    const user = userEvent.setup()
    const { calls } = mockApi({
      ...baseRoutes(head),
      [`GET ${BASE}`]: [item({ canDecide: true, canWithdraw: false })],
      [`POST ${BASE}/s-1/decide`]: item({ status: 'PendingPlanning' }),
    })
    renderApp('/duyet-thoi-gian-ky')

    await user.click(await screen.findByRole('button', { name: /^\S*\s*Duyệt$/ }))
    await user.click(within(await screen.findByRole('dialog')).getByRole('button', { name: 'Duyệt' }))
    await waitFor(() => expect(calls.find((c) => c.path === `${BASE}/s-1/decide`)?.body).toEqual({ approve: true, reason: null }))
  })

  it('không duyệt phải ghi lý do; máy chủ từ chối thì báo và tải lại danh sách', async () => {
    const user = userEvent.setup()
    const { calls } = mockApi({
      ...baseRoutes(head),
      [`GET ${BASE}`]: [item({ canDecide: true, canWithdraw: false })],
      [`POST ${BASE}/s-1/decide`]: () => problem(409, 'Đề xuất đã được xử lý.', { code: 'signing_times.not_pending' }),
    })
    renderApp('/duyet-thoi-gian-ky')

    await user.click(await screen.findByRole('button', { name: /Không duyệt/ }))
    const dialog = await screen.findByRole('dialog')
    const reject = within(dialog).getByRole('button', { name: 'Không duyệt' })
    expect(reject).toBeDisabled()
    await user.type(within(dialog).getByLabelText('Lý do không duyệt'), 'Giờ chưa đúng')
    const before = calls.filter((c) => c.method === 'GET' && c.path === BASE).length
    await user.click(reject)

    expect(await screen.findByText('Đề xuất đã được xử lý.')).toBeInTheDocument()
    expect(calls.find((c) => c.path === `${BASE}/s-1/decide`)!.body).toEqual({ approve: false, reason: 'Giờ chưa đúng' })
    await waitFor(() => expect(calls.filter((c) => c.method === 'GET' && c.path === BASE).length).toBeGreaterThan(before))
  })

  it('không có quyền duyệt thì không mở được trang', async () => {
    mockApi(baseRoutes(nurse))
    renderApp('/duyet-thoi-gian-ky')

    expect(await screen.findByText(/không có quyền/i)).toBeInTheDocument()
  })
})
