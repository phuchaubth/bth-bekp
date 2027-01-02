import { screen, waitFor, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { afterEach, describe, expect, it, vi } from 'vitest'
import type { DocCapabilities, DocDetail, DocEventKind, DocListItem, DocStep, DocSummary } from '../../api/documents'
import { Permissions } from '../../auth/permissions'
import { dialogTitled, lastCall } from '../../test/equipmentFixtures'
import { baseRoutes, session } from '../../test/fixtures'
import { mockApi, problem } from '../../test/mockApi'
import { renderApp } from '../../test/renderApp'
import { docWhere, formatDuration, newestFirst, parseDocTab, stepsByRound } from './documentHelpers'

// Dữ liệu giả lập cho test (không phải dữ liệu thật).
const BASE = '/api/v1/documents'
const DOC_ID = 'doc-1'
const staff = () => session({ id: 'u-nv', fullName: 'Chuyên viên Demo (giả lập)', permissions: [Permissions.DocumentsUse] })
const leader = () =>
  session({ id: 'u-ld', fullName: 'Lãnh đạo Demo (giả lập)', permissions: [Permissions.DocumentsUse, Permissions.DocumentsAssign] })
const clerk = () =>
  session({ id: 'u-vt', fullName: 'Văn thư Demo (giả lập)', permissions: [Permissions.DocumentsUse, Permissions.DocumentsIssue] })

const SUMMARY: DocSummary = { todo: 0, canAssign: false, canIssue: false, canSeeAll: false }
const NO_CAN: DocCapabilities = {
  accept: false,
  edit: false,
  editDueDate: false,
  addDraft: false,
  submit: false,
  withdraw: false,
  decide: false,
  addIssued: false,
  issue: false,
  cancel: false,
}

const item = (overrides: Partial<DocListItem> = {}): DocListItem => ({
  id: DOC_ID,
  code: 'TK-2026-0001',
  title: 'Tờ trình mua vật tư (giả lập)',
  docType: 'Proposal',
  status: 'InReview',
  round: 1,
  drafterName: 'Chuyên viên Demo (giả lập)',
  requestedByName: null,
  departmentName: 'Phòng Kế hoạch (giả lập)',
  dueDate: '2026-12-20',
  isOverdue: false,
  currentSignerName: 'Trưởng phòng Demo (giả lập)',
  stepsDone: 0,
  stepsTotal: 2,
  createdAtUtc: '2026-12-01T01:00:00Z',
  submittedAtUtc: '2026-12-01T02:00:00Z',
  waitingSinceUtc: '2026-12-01T02:00:00Z',
  approvedAtUtc: null,
  issuedAtUtc: null,
  issuedNumber: null,
  issuedDate: null,
  needsMe: false,
  ...overrides,
})

const step = (overrides: Partial<DocStep> = {}): DocStep => ({
  id: 's-1',
  round: 1,
  order: 1,
  signerUserId: 'u-tp',
  signerName: 'Trưởng phòng Demo (giả lập)',
  signerTitle: 'Trưởng phòng',
  status: 'Current',
  receivedAtUtc: '2026-12-01T02:00:00Z',
  decidedAtUtc: null,
  comment: null,
  canAttach: false,
  ...overrides,
})

const detail = (info: Partial<DocListItem> = {}, overrides: Partial<DocDetail> = {}): DocDetail => ({
  info: item(info),
  summary: 'Mua vật tư quý I (giả lập).',
  drafterUserId: 'u-nv',
  requestedByUserId: null,
  acceptedAtUtc: null,
  firstSubmittedAtUtc: '2026-12-01T02:00:00Z',
  issuedByName: null,
  cancelledAtUtc: null,
  cancelledByName: null,
  cancelReason: null,
  steps: [step(), step({ id: 's-2', order: 2, signerUserId: 'u-gd', signerName: 'Giám đốc Demo (giả lập)', signerTitle: 'Giám đốc', status: 'Waiting', receivedAtUtc: null })],
  files: [
    { id: 'f-1', kind: 'Draft', round: 1, stepId: null, fileName: 'to-trinh.docx', sizeBytes: 2048, uploadedByName: 'Chuyên viên Demo (giả lập)', uploadedAtUtc: '2026-12-01T01:30:00Z', canRemove: false },
  ],
  events: [
    { kind: 'Created', round: 0, note: null, byName: 'Chuyên viên Demo (giả lập)', atUtc: '2026-12-01T01:00:00Z' },
    { kind: 'Submitted', round: 1, note: 'Kính trình (giả lập).', byName: 'Chuyên viên Demo (giả lập)', atUtc: '2026-12-01T02:00:00Z' },
  ],
  can: NO_CAN,
  ...overrides,
})

afterEach(() => vi.restoreAllMocks())

describe('Trình ký văn bản: hàm phụ', () => {
  it('khoảng thời gian giữa hai mốc dễ đọc', () => {
    const from = '2026-12-01T02:00:00Z'
    expect(formatDuration(from, '2026-12-01T02:00:30Z')).toBe('dưới 1 phút')
    expect(formatDuration(from, '2026-12-01T02:45:00Z')).toBe('45 phút')
    expect(formatDuration(from, '2026-12-01T04:00:00Z')).toBe('2 giờ')
    expect(formatDuration(from, '2026-12-01T05:20:00Z')).toBe('3 giờ 20 phút')
    expect(formatDuration(from, '2026-12-03T02:00:00Z')).toBe('2 ngày')
    expect(formatDuration(from, '2026-12-03T07:10:00Z')).toBe('2 ngày 5 giờ')
    expect(formatDuration(from, null, new Date('2026-12-01T03:00:00Z'))).toBe('1 giờ')
    // Mốc sau đứng trước mốc đầu (đồng hồ lệch): không ra số âm.
    expect(formatDuration(from, '2026-12-01T01:00:00Z')).toBe('dưới 1 phút')
  })

  it('nhật ký: mốc mới nhất ở trên, khoảng cách tính với mốc liền trước theo thời gian', () => {
    const ev = (kind: DocEventKind, atUtc: string) => ({ kind, round: 0, note: null, byName: 'Demo (giả lập)', atUtc })
    const rows = newestFirst([
      ev('Created', '2026-12-01T01:00:00Z'),
      ev('Submitted', '2026-12-01T03:00:00Z'),
      // Máy chủ trả lệch thứ tự: vẫn xếp theo thời gian.
      ev('Accepted', '2026-12-01T02:00:00Z'),
      ev('StepApproved', '2026-12-01T03:00:00Z'),
    ])
    expect(rows.map((r) => r.event.kind)).toEqual(['StepApproved', 'Submitted', 'Accepted', 'Created'])
    expect(rows.map((r) => r.previousAtUtc)).toEqual(['2026-12-01T03:00:00Z', '2026-12-01T02:00:00Z', '2026-12-01T01:00:00Z', null])
  })

  it('ngăn trên địa chỉ trang: giá trị lạ về Chờ tôi xử lý', () => {
    expect(parseDocTab(null)).toBe('cho-toi')
    expect(parseDocTab('khong-co')).toBe('cho-toi')
    expect(parseDocTab('so')).toBe('so')
  })

  it('bước ký gom theo lần trình, lần mới nhất trước, trong lần theo thứ tự ký', () => {
    const rounds = stepsByRound([
      step({ id: 'a', round: 1, order: 2 }),
      step({ id: 'b', round: 2, order: 1 }),
      step({ id: 'c', round: 1, order: 1 }),
    ])
    expect(rounds.map((r) => [r.round, r.steps.map((s) => s.id)])).toEqual([
      [2, ['b']],
      [1, ['c', 'a']],
    ])
  })

  it('hồ sơ đang ở đâu theo trạng thái', () => {
    const now = new Date('2026-12-01T05:00:00Z')
    expect(docWhere(item(), now)).toBe('Trưởng phòng Demo (giả lập), bước 1/2, đã chờ 3 giờ')
    expect(docWhere(item({ status: 'Requested' }), now)).toBe('Chuyên viên Demo (giả lập) (chưa nhận việc)')
    expect(docWhere(item({ status: 'Returned' }), now)).toBe('Chuyên viên Demo (giả lập) (người soạn)')
    expect(docWhere(item({ status: 'Approved' }), now)).toBe('Văn thư (chờ ghi số, ban hành)')
    expect(docWhere(item({ status: 'Issued' }), now)).toBe('—')
  })
})

describe('Trình ký văn bản: danh sách', () => {
  it('nhân viên: ngăn Chờ tôi xử lý mở sẵn có số hồ sơ, menu có số; không có nút Giao soạn; đổi ngăn và lọc gửi đúng tham số', { timeout: 30_000 }, async () => {
    const user = userEvent.setup()
    const { calls } = mockApi({
      ...baseRoutes(staff()),
      [`GET ${BASE}/summary`]: { ...SUMMARY, todo: 2 },
      [`GET ${BASE}`]: [item({ needsMe: true, isOverdue: true, status: 'Returned', round: 2 })],
    })
    renderApp('/trinh-ky')

    expect(await screen.findByRole('link', { name: 'Tờ trình mua vật tư (giả lập)' })).toHaveAttribute('href', '/trinh-ky/doc-1')
    expect(screen.getByRole('tab', { name: 'Chờ tôi xử lý (2)' })).toHaveAttribute('aria-selected', 'true')
    expect(screen.getByText('Bị trả lại (lần 2)')).toBeInTheDocument()
    expect(screen.getByText('Quá hạn')).toBeInTheDocument()
    expect(screen.getByText('Tờ trình · TK-2026-0001')).toBeInTheDocument()
    expect(screen.queryByRole('button', { name: /Giao soạn văn bản/ })).not.toBeInTheDocument()
    expect(screen.queryByRole('tab', { name: 'Tôi giao' })).not.toBeInTheDocument()
    expect(screen.getByRole('tab', { name: 'Tất cả hồ sơ của tôi' })).toBeInTheDocument()
    expect(lastCall(calls, 'GET', BASE)?.search).toBe('?box=Todo')
    // Số hồ sơ chờ xử lý hiện trên menu.
    const menuItem = screen.getAllByRole('menuitem').find((m) => m.textContent?.includes('Trình ký văn bản'))!
    expect(within(menuItem).getByText('2')).toBeInTheDocument()

    await user.click(screen.getByRole('tab', { name: 'Trình tôi ký' }))
    await waitFor(() => expect(lastCall(calls, 'GET', BASE)?.search).toBe('?box=Signing'))
    await user.type(screen.getByRole('searchbox', { name: 'Tìm hồ sơ' }), 'vật tư{Enter}')
    await waitFor(() => expect(lastCall(calls, 'GET', BASE)?.search).toBe(`?box=Signing&text=${encodeURIComponent('vật tư').replace(/%20/g, '+')}`))

    // Sổ văn bản đã ban hành: mọi hồ sơ xem được ở trạng thái Đã ban hành (giữ chữ đang tìm), không còn ô lọc trạng thái.
    await user.click(screen.getByRole('tab', { name: 'Sổ văn bản đã ban hành' }))
    await waitFor(() => expect(lastCall(calls, 'GET', BASE)?.search).toMatch(/^\?box=All&status=Issued&text=/))
    expect(screen.queryByRole('combobox', { name: 'Trạng thái' })).not.toBeInTheDocument()
    expect(screen.getByRole('columnheader', { name: 'Số, ký hiệu' })).toBeInTheDocument()
  })

  it('lãnh đạo giao soạn: phải chọn người soạn và hạn; gửi đúng nội dung rồi mở hồ sơ vừa giao', { timeout: 40_000 }, async () => {
    const user = userEvent.setup()
    const created = detail(
      { status: 'Requested', round: 0, requestedByName: 'Lãnh đạo Demo (giả lập)', currentSignerName: null, stepsTotal: 0, submittedAtUtc: null, waitingSinceUtc: null },
      { requestedByUserId: 'u-ld', steps: [], files: [], firstSubmittedAtUtc: null },
    )
    const { calls } = mockApi({
      ...baseRoutes(leader()),
      [`GET ${BASE}/summary`]: { ...SUMMARY, canAssign: true },
      [`GET ${BASE}`]: [],
      [`GET ${BASE}/people`]: [
        { userId: 'u-nv', fullName: 'Chuyên viên Demo (giả lập)', userName: 'cv.demo', title: 'Chuyên viên', departmentId: 'd-1', departmentName: 'Phòng Kế hoạch (giả lập)' },
      ],
      [`POST ${BASE}`]: created,
      [`GET ${BASE}/${DOC_ID}`]: created,
    })
    renderApp('/trinh-ky')

    expect(await screen.findByText('Không có hồ sơ nào chờ bạn xử lý.')).toBeInTheDocument()
    expect(await screen.findByRole('tab', { name: 'Tôi giao' })).toBeInTheDocument()
    await user.click(screen.getByRole('button', { name: /Giao soạn văn bản/ }))
    const dialog = await dialogTitled('Giao soạn văn bản')
    await user.click(within(dialog).getByRole('button', { name: 'Giao việc' }))
    expect(await within(dialog).findByText('Nhập trích yếu văn bản.')).toBeInTheDocument()
    expect(within(dialog).getByText('Chọn người soạn.')).toBeInTheDocument()
    expect(within(dialog).getByText('Nhập hạn hoàn thành.')).toBeInTheDocument()
    expect(lastCall(calls, 'POST', BASE)).toBeUndefined()

    await user.type(within(dialog).getByLabelText('Trích yếu (tên văn bản)'), 'Tờ trình mua vật tư (giả lập)')
    await user.type(within(dialog).getByLabelText('Người soạn'), 'chuyên')
    await user.click(await screen.findByText('Chuyên viên Demo (giả lập) (Chuyên viên, Phòng Kế hoạch (giả lập))'))
    await user.type(within(dialog).getByLabelText('Hạn hoàn thành'), '20/12/2026{Enter}')
    await user.click(within(dialog).getByRole('button', { name: 'Giao việc' }))

    expect(await screen.findByText('Đã giao soạn văn bản, mã hồ sơ TK-2026-0001.')).toBeInTheDocument()
    expect(lastCall(calls, 'POST', BASE)?.body).toEqual({
      title: 'Tờ trình mua vật tư (giả lập)',
      docType: 'Proposal',
      summary: null,
      dueDate: '2026-12-20',
      drafterUserId: 'u-nv',
    })
    expect(await screen.findByRole('heading', { name: 'Hồ sơ TK-2026-0001' })).toBeInTheDocument()
    expect(screen.getByText('Chuyên viên Demo (giả lập) (chưa nhận việc)')).toBeInTheDocument()
  })
})

describe('Trình ký văn bản: chi tiết hồ sơ', () => {
  it('người ký: thấy tiến trình, nhật ký; Trả lại phải ghi ý kiến; Đồng ý không bắt buộc ý kiến', { timeout: 40_000 }, async () => {
    const user = userEvent.setup()
    const signer = () => session({ id: 'u-tp', fullName: 'Trưởng phòng Demo (giả lập)', permissions: [Permissions.DocumentsUse] })
    let current = detail({ needsMe: true }, { can: { ...NO_CAN, decide: true }, steps: [step({ canAttach: true }), step({ id: 's-2', order: 2, status: 'Waiting', signerName: 'Giám đốc Demo (giả lập)', receivedAtUtc: null })] })
    const { calls } = mockApi({
      ...baseRoutes(signer()),
      [`GET ${BASE}/summary`]: { ...SUMMARY, todo: 1 },
      [`GET ${BASE}/${DOC_ID}`]: () => current,
      [`POST ${BASE}/${DOC_ID}/return`]: (call) => {
        const note = (call.body as { note: string | null }).note
        if (!note) return problem(400, 'Dữ liệu không hợp lệ.', { errors: { note: ['Nhập ý kiến trả lại.'] } })
        current = detail({ status: 'Returned' }, { steps: [step({ status: 'Returned', comment: note, decidedAtUtc: '2026-12-01T04:00:00Z' })] })
        return current
      },
      [`POST ${BASE}/${DOC_ID}/approve`]: () => {
        current = detail({ stepsDone: 1, currentSignerName: 'Giám đốc Demo (giả lập)' })
        return current
      },
    })
    const { unmount } = renderApp(`/trinh-ky/${DOC_ID}`)

    expect(await screen.findByText('Hồ sơ đang chờ bạn ký: xem bản thảo, rồi Đồng ý hoặc Trả lại.')).toBeInTheDocument()
    const round = screen.getByRole('region', { name: 'Lần trình 1' })
    const first = within(round).getByRole('group', { name: 'Bước 1: Trưởng phòng Demo (giả lập)' })
    expect(within(first).getByText('Đang chờ ký')).toBeInTheDocument()
    expect(within(first).getByRole('button', { name: /Đính kèm bản đã ký/ })).toBeInTheDocument()
    expect(within(round).getByRole('group', { name: 'Bước 2: Giám đốc Demo (giả lập)' })).toHaveTextContent('Chờ tới lượt')
    expect(screen.getByRole('button', { name: 'to-trinh.docx' })).toBeInTheDocument()
    expect(screen.getByText('Kính trình (giả lập).')).toBeInTheDocument()
    expect(screen.getByText(/sau mốc trước 1 giờ/)).toBeInTheDocument()
    const log = screen.getByText('Mới nhất ở trên').closest('.ant-card') as HTMLElement
    const labels = within(log).getAllByText(/^(Trình ký|Lập hồ sơ trình ký)$/).map((el) => el.textContent)
    expect(labels).toEqual(['Trình ký', 'Lập hồ sơ trình ký'])
    // Người ký không sửa, không trình, không ban hành.
    for (const name of ['Sửa hồ sơ', 'Trình ký', 'Ghi số, ban hành', 'Hủy hồ sơ', 'Nhận việc']) {
      expect(screen.queryByRole('button', { name })).not.toBeInTheDocument()
    }

    await user.click(screen.getByRole('button', { name: 'Trả lại' }))
    const dialog = await dialogTitled('Trả lại hồ sơ')
    await user.click(within(dialog).getByRole('button', { name: 'Trả lại' }))
    expect(await within(dialog).findByText('Nhập ý kiến trả lại.')).toBeInTheDocument()
    expect(lastCall(calls, 'POST', `${BASE}/${DOC_ID}/return`)).toBeUndefined()
    await user.type(within(dialog).getByLabelText('Ý kiến trả lại'), 'Bổ sung báo giá (giả lập).')
    await user.click(within(dialog).getByRole('button', { name: 'Trả lại' }))
    expect(await screen.findByText('Đã trả lại hồ sơ cho người soạn.')).toBeInTheDocument()
    expect(lastCall(calls, 'POST', `${BASE}/${DOC_ID}/return`)?.body).toEqual({ note: 'Bổ sung báo giá (giả lập).' })
    expect(await screen.findByText('Ý kiến: Bổ sung báo giá (giả lập).')).toBeInTheDocument()
    expect(screen.getByText(/giữ 2 giờ/)).toBeInTheDocument()
    unmount()

    current = detail({ needsMe: true }, { can: { ...NO_CAN, decide: true } })
    renderApp(`/trinh-ky/${DOC_ID}`)
    await user.click(await screen.findByRole('button', { name: 'Đồng ý' }))
    const approve = await dialogTitled('Đồng ý')
    await user.click(within(approve).getByRole('button', { name: 'Đồng ý' }))
    expect(await screen.findByText('Đã đồng ý.')).toBeInTheDocument()
    expect(lastCall(calls, 'POST', `${BASE}/${DOC_ID}/approve`)?.body).toEqual({ note: null })
  })

  it('người soạn trình lại hồ sơ bị trả lại: gợi ý sẵn người ký lần trước, đổi thứ tự, gửi đúng thứ tự', { timeout: 40_000 }, async () => {
    const user = userEvent.setup()
    const returned = detail(
      { status: 'Returned', needsMe: true, currentSignerName: null },
      {
        can: { ...NO_CAN, edit: true, addDraft: true, submit: true, cancel: true },
        steps: [
          step({ status: 'Returned', comment: 'Bổ sung báo giá (giả lập).', decidedAtUtc: '2026-12-01T04:00:00Z' }),
          step({ id: 's-2', order: 2, signerUserId: 'u-gd', signerName: 'Giám đốc Demo (giả lập)', signerTitle: 'Giám đốc', status: 'Skipped', receivedAtUtc: null }),
        ],
      },
    )
    const { calls } = mockApi({
      ...baseRoutes(staff()),
      [`GET ${BASE}/summary`]: { ...SUMMARY, todo: 1 },
      [`GET ${BASE}/${DOC_ID}`]: returned,
      [`POST ${BASE}/${DOC_ID}/submit`]: detail({ round: 2, currentSignerName: 'Giám đốc Demo (giả lập)' }),
    })
    renderApp(`/trinh-ky/${DOC_ID}`)

    expect(await screen.findByText('Hồ sơ bị trả lại: xem ý kiến, sửa bản thảo rồi trình ký lại.')).toBeInTheDocument()
    expect(screen.getByRole('button', { name: /Đính kèm bản thảo/ })).toBeInTheDocument()
    await user.click(screen.getByRole('button', { name: 'Trình ký lại' }))
    const dialog = await dialogTitled('Trình ký lại (lần 2)')
    const signers = within(dialog).getByRole('list', { name: 'Người ký theo thứ tự' })
    expect(within(signers).getAllByRole('listitem').map((li) => li.textContent)).toEqual([
      '1.Trưởng phòng Demo (giả lập) (Trưởng phòng)',
      '2.Giám đốc Demo (giả lập) (Giám đốc)',
    ])
    await user.click(within(signers).getByRole('button', { name: 'Đưa Giám đốc Demo (giả lập) (Giám đốc) lên' }))
    await user.type(within(dialog).getByLabelText('Lời trình'), 'Đã bổ sung (giả lập).')
    await user.click(within(dialog).getByRole('button', { name: 'Trình ký' }))
    expect(await screen.findByText('Đã trình ký, hồ sơ đang ở Giám đốc Demo (giả lập).')).toBeInTheDocument()
    expect(lastCall(calls, 'POST', `${BASE}/${DOC_ID}/submit`)?.body).toEqual({ signerUserIds: ['u-gd', 'u-tp'], note: 'Đã bổ sung (giả lập).' })
  })

  it('văn thư ban hành: ghi số và ngày văn bản; hồ sơ không xem được báo không tìm thấy', { timeout: 40_000 }, async () => {
    const user = userEvent.setup()
    const approved = detail(
      { status: 'Approved', needsMe: true, currentSignerName: null, stepsDone: 2, approvedAtUtc: '2026-12-02T02:00:00Z' },
      { can: { ...NO_CAN, addIssued: true, issue: true } },
    )
    const { calls } = mockApi({
      ...baseRoutes(clerk()),
      [`GET ${BASE}/summary`]: { ...SUMMARY, todo: 1, canIssue: true, canSeeAll: true },
      [`GET ${BASE}/${DOC_ID}`]: approved,
      [`POST ${BASE}/${DOC_ID}/issue`]: detail({ status: 'Issued', issuedNumber: '125/TTr-KH', issuedDate: '2026-12-03', issuedAtUtc: '2026-12-03T01:00:00Z' }),
      [`GET ${BASE}/khong-co`]: () => problem(404, 'Không tìm thấy hồ sơ trình ký.'),
    })
    const { unmount } = renderApp(`/trinh-ky/${DOC_ID}`)

    expect(await screen.findByText('Hồ sơ đã ký duyệt đủ: đính kèm bản ban hành, rồi ghi số và ban hành.')).toBeInTheDocument()
    expect(screen.getByText('1 ngày')).toBeInTheDocument()
    expect(screen.getByRole('button', { name: /Đính kèm bản ban hành/ })).toBeInTheDocument()
    await user.click(screen.getByRole('button', { name: 'Ghi số, ban hành' }))
    const dialog = await dialogTitled('Ban hành TK-2026-0001')
    await user.click(within(dialog).getByRole('button', { name: 'Ban hành' }))
    expect(await within(dialog).findByText('Nhập số văn bản.')).toBeInTheDocument()
    await user.type(within(dialog).getByLabelText('Số, ký hiệu văn bản'), '125/TTr-KH')
    const date = within(dialog).getByLabelText('Ngày văn bản')
    await user.clear(date)
    await user.type(date, '03/12/2026{Enter}')
    await user.click(within(dialog).getByRole('button', { name: 'Ban hành' }))
    expect(await screen.findByText('Đã ban hành văn bản số 125/TTr-KH.')).toBeInTheDocument()
    expect(lastCall(calls, 'POST', `${BASE}/${DOC_ID}/issue`)?.body).toEqual({ number: '125/TTr-KH', issuedDate: '2026-12-03' })
    unmount()

    renderApp('/trinh-ky/khong-co')
    expect(await screen.findByText('Không tìm thấy hồ sơ')).toBeInTheDocument()
    expect(screen.getByText('Hồ sơ không có hoặc bạn không có tên trong hồ sơ này.')).toBeInTheDocument()
  })
})
