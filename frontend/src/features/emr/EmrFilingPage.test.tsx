import { screen, waitFor, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import dayjs from 'dayjs'
import { describe, expect, it } from 'vitest'
import type {
  EmrAutoStatus,
  EmrDay,
  EmrFormItem,
  EmrFormList,
  EmrFormState,
  EmrRemoval,
  EmrSendItem,
  EmrSummary,
  HisAccountLink,
} from '../../api/emr'
import { Permissions } from '../../auth/permissions'
import { baseRoutes, session } from '../../test/fixtures'
import { mockApi, noContent, problem, type ApiCall } from '../../test/mockApi'
import { renderApp } from '../../test/renderApp'
import { formatDateTime } from '../../utils/format'

// Dữ liệu giả lập cho test (không phải dữ liệu thật).
const linked: HisAccountLink = {
  target: 'Test',
  enabled: true,
  linked: true,
  employeeId: 'GL-01',
  employeeName: 'Nhân viên HIS (giả lập)',
  linkedAtUtc: '2026-12-30T01:00:00Z',
  waitingForms: 0,
}
const notLinked: HisAccountLink = {
  target: 'Test',
  enabled: true,
  linked: false,
  employeeId: null,
  employeeName: null,
  linkedAtUtc: null,
  waitingForms: 0,
}

const item = (n: number, overrides: Partial<EmrFormItem> = {}): EmrFormItem => ({
  kind: 'ConsentForm',
  formId: `f-${n}`,
  formNo: `PDT-2026-00000${n}`,
  patientName: `Người bệnh ${n} (giả lập)`,
  patientCode: `YT000${n}`,
  templateCode: 'CK-01',
  templateName: 'Phiếu đăng ký (giả lập)',
  departmentName: 'Khoa Khám bệnh',
  completedAtUtc: '2026-12-30T02:00:00Z',
  encounterNo: `TN000${n}`,
  documentTypeName: 'Loại tài liệu (giả lập)',
  folderName: 'Thư mục (giả lập)',
  folderInpatient: false,
  state: 'Ready',
  note: null,
  submissionId: null,
  attachmentId: null,
  sentAtUtc: null,
  sentByName: null,
  earlierVersionSent: false,
  automatic: false,
  plannedAtUtc: null,
  ...overrides,
})

const list = (items: EmrFormItem[], overrides: Partial<EmrFormList> = {}): EmrFormList => ({
  target: 'Test',
  enabled: true,
  account: linked,
  from: '2026-12-30',
  to: '2026-12-30',
  items,
  truncated: false,
  maxBatch: 10,
  auto: null,
  ...overrides,
})

/** Một ngày của bảng đối chiếu, đếm trên chính các phiếu đó. */
const dayOf = (date: string, items: EmrFormItem[]): EmrDay => {
  const count = (...states: EmrFormState[]) => items.filter((i) => states.includes(i.state)).length
  return {
    date,
    signed: items.length,
    sent: count('Sent'),
    waiting: count('Waiting', 'Sending'),
    awaitingLink: count('AwaitingLink'),
    ready: count('Ready'),
    failed: count('Failed'),
    notReady: count('NotReady'),
    skipped: count('Skipped'),
  }
}

const summary = (days: EmrDay[], overrides: Partial<EmrSummary> = {}): EmrSummary => ({
  target: 'Test',
  enabled: true,
  auto: null,
  from: '2026-12-30',
  to: '2026-12-30',
  days,
  removals: 0,
  ...overrides,
})

const staff = (permissions: string[] = [Permissions.ConsentsRead, Permissions.EmrSend]) => session({ permissions })

/** Như máy chủ: `unsent` bỏ phiếu đã lên HIS khỏi danh sách; bảng đối chiếu đếm trên cùng các phiếu. */
const routes = (forms: EmrFormList | (() => EmrFormList), extra: Parameters<typeof mockApi>[0] = {}) => {
  const current = () => (typeof forms === 'function' ? forms() : forms)
  return {
    ...baseRoutes(staff()),
    'GET /api/v1/features': { his: false, smartCa: false, patientSource: false, departmentsFromHis: false, emrFiling: true },
    'GET /api/v1/emr/forms': ({ search }: ApiCall) => {
      const all = current()
      return new URLSearchParams(search).has('unsent') ? { ...all, items: all.items.filter((i) => i.state !== 'Sent') } : all
    },
    'GET /api/v1/emr/summary': () => summary([dayOf('2026-12-30', current().items)]),
    'GET /api/v1/emr/removals': [],
    ...extra,
  }
}

type SendBody = { forms: { kind: string; formId: string }[]; allowExisting: boolean }

const sendRoute = (outcomeOf: (formId: string, body: SendBody) => Partial<EmrSendItem>, stoppedReason: string | null = null) => (call: ApiCall) => {
  const body = call.body as SendBody
  return {
    items: body.forms.map((f) => ({ ...f, formNo: null, outcome: 'Sent', message: 'Đã ghi vào HIS.', ...outcomeOf(f.formId, body) })),
    stoppedReason,
  }
}

const sends = (calls: ApiCall[]) => calls.filter((c) => c.path === '/api/v1/emr/forms/send').map((c) => c.body as SendBody)

/** Ô chọn tất cả ở đầu bảng (đứng trước ô chọn của các dòng). */
async function selectAll(user: ReturnType<typeof userEvent.setup>) {
  await screen.findByRole('checkbox', { name: 'Chọn phiếu PDT-2026-000001' })
  await user.click(screen.getAllByRole('checkbox')[0])
}

describe('Đẩy PDF lên HIS (quyết định 196, 205)', () => {
  it('chia phiếu theo trạng thái, nói rõ đang nối HIS nào, phiếu nào thiếu gì, và chỉ cho chọn phiếu còn xử lý được', async () => {
    mockApi(
      routes(
        list([
          item(1),
          item(2, { state: 'NotReady', note: 'Phiếu chưa gắn lượt tiếp nhận.', encounterNo: null }),
          item(3, { state: 'Failed', note: 'HIS không nhận file.' }),
          item(4, { state: 'Sent', submissionId: 's-4', sentAtUtc: '2026-12-30T03:00:00Z', sentByName: 'Tiếp đón Demo' }),
          item(5, { kind: 'Assessment', formNo: 'PND-2026-000005', state: 'Sent', earlierVersionSent: true }),
        ]),
      ),
    )
    renderApp('/day-len-his')
    const user = userEvent.setup()

    // Lần đầu mở trang còn phải nạp mã của trang, máy đang bận thì lâu hơn các lần sau.
    expect(await screen.findByText('PDT-2026-000001', undefined, { timeout: 10_000 })).toBeInTheDocument()
    expect(screen.getByText('Đang nối HIS thử nghiệm: PDF không lên HIS đang dùng thật.')).toBeInTheDocument()
    expect(screen.getByText('Nhân viên HIS (giả lập)')).toBeInTheDocument()
    for (const label of ['Chờ gửi (1)', 'Lỗi (1)', 'Chưa đủ điều kiện (1)', 'Đã lên HIS (2)', 'Không gửi (0)', 'Tất cả (5)']) {
      expect(await screen.findByText(label)).toBeInTheDocument()
    }

    await user.click(screen.getByText('Tất cả (5)'))
    expect(await screen.findByText('HIS còn bản của lần ký trước, cần gỡ bản đó trên HIS.')).toBeInTheDocument()
    expect(screen.getByText('Phiếu chưa gắn lượt tiếp nhận.')).toBeInTheDocument()
    expect(screen.getByText('HIS không nhận file.')).toBeInTheDocument()
    expect(screen.getByRole('checkbox', { name: 'Chọn phiếu PDT-2026-000001' })).toBeEnabled()
    // Thiếu điều kiện: không gửi được nhưng đánh dấu không gửi được (quyết định 206).
    expect(screen.getByRole('checkbox', { name: 'Chọn phiếu PDT-2026-000002' })).toBeEnabled()
    expect(screen.getByRole('checkbox', { name: 'Chọn phiếu PDT-2026-000003' })).toBeEnabled()
    expect(screen.getByRole('checkbox', { name: 'Chọn phiếu PDT-2026-000004' })).toBeDisabled()
    expect(screen.getByRole('link', { name: 'PDT-2026-000001' })).toHaveAttribute('href', '/phieu-dong-thuan/f-1')
    expect(screen.getByRole('link', { name: 'PND-2026-000005' })).toHaveAttribute('href', '/nhan-dinh-ngoai-tru/f-5')
  })

  it('gửi theo lô, lô sau gửi khi lô trước xong, báo kết quả từng phiếu rồi tải lại danh sách', async () => {
    const { calls } = mockApi(
      routes(list([item(1), item(2), item(3)], { maxBatch: 2 }), {
        'POST /api/v1/emr/forms/send': sendRoute((id) => (id === 'f-2' ? { outcome: 'Failed', message: 'HIS không nhận file.' } : {})),
      }),
    )
    renderApp('/day-len-his')
    const user = userEvent.setup()

    await selectAll(user)
    await user.click(screen.getByRole('button', { name: /Gửi 3 phiếu lên HIS/ }))
    const dialog = await screen.findByRole('dialog')
    // Mở hộp chưa gửi gì.
    expect(sends(calls)).toEqual([])
    await user.click(within(dialog).getByRole('button', { name: /^.*Gửi$/ }))

    expect(await within(dialog).findByText('Đã lên HIS 2/3 phiếu.')).toBeInTheDocument()
    expect(within(dialog).getByText('HIS không nhận file.')).toBeInTheDocument()
    expect(sends(calls)).toEqual([
      { forms: [{ kind: 'ConsentForm', formId: 'f-1' }, { kind: 'ConsentForm', formId: 'f-2' }], allowExisting: false },
      { forms: [{ kind: 'ConsentForm', formId: 'f-3' }], allowExisting: false },
    ])
    await waitFor(() => expect(calls.filter((c) => c.path === '/api/v1/emr/forms').length).toBeGreaterThan(1))

    // Gửi tiếp chỉ gửi phiếu lỗi.
    await user.click(within(dialog).getByRole('button', { name: /Gửi tiếp 1 phiếu/ }))
    await waitFor(() => expect(sends(calls)).toHaveLength(3))
    expect(sends(calls)[2].forms).toEqual([{ kind: 'ConsentForm', formId: 'f-2' }])
  })

  it('HIS đã có file cùng loại thì hỏi lại, bấm Vẫn gửi mới gửi thêm đúng phiếu đó', async () => {
    const { calls } = mockApi(
      routes(list([item(1), item(2)]), {
        'POST /api/v1/emr/forms/send': sendRoute((id, body) =>
          id === 'f-2' && !body.allowExisting ? { outcome: 'NeedsConfirmation', message: 'HIS đã có 1 file cùng loại.' } : {},
        ),
      }),
    )
    renderApp('/day-len-his')
    const user = userEvent.setup()

    await selectAll(user)
    await user.click(screen.getByRole('button', { name: /Gửi 2 phiếu lên HIS/ }))
    const dialog = await screen.findByRole('dialog')
    await user.click(within(dialog).getByRole('button', { name: /^.*Gửi$/ }))

    expect(await within(dialog).findByText('HIS đã có 1 file cùng loại.')).toBeInTheDocument()
    expect(within(dialog).getByText('1 phiếu chưa gửi: lượt tiếp nhận đã có file cùng loại ở đúng vị trí đó trên HIS.')).toBeInTheDocument()
    expect(sends(calls)).toHaveLength(1)

    await user.click(within(dialog).getByRole('button', { name: 'Vẫn gửi 1 phiếu chờ xác nhận' }))
    expect(await within(dialog).findByText('Đã lên HIS 2/2 phiếu.')).toBeInTheDocument()
    expect(sends(calls)[1]).toEqual({ forms: [{ kind: 'ConsentForm', formId: 'f-2' }], allowExisting: true })
  })

  it('giấy nhập viện mà HIS chưa có bệnh án nội trú: gửi sau phiếu ngoại trú, nói lý do, không mời gửi tiếp; phiếu khác vẫn lên', async () => {
    const reason = 'HIS chưa có bệnh án nội trú của lượt tiếp nhận TN0001. Khoa làm bệnh án xong thì gửi lại.'
    const { calls } = mockApi(
      routes(list([item(1, { templateCode: '40-BV2', folderInpatient: true }), item(2), item(3)]), {
        'POST /api/v1/emr/forms/send': sendRoute((id) => (id === 'f-1' ? { outcome: 'NotReady', message: reason } : {})),
      }),
    )
    renderApp('/day-len-his')
    const user = userEvent.setup()

    await selectAll(user)
    expect(screen.getByText('Nội trú › Thư mục (giả lập)')).toBeInTheDocument()
    expect(screen.getAllByText('Ngoại trú › Thư mục (giả lập)')).toHaveLength(2)
    await user.click(screen.getByRole('button', { name: /Gửi 3 phiếu lên HIS/ }))
    const dialog = await screen.findByRole('dialog')
    await user.click(within(dialog).getByRole('button', { name: /^.*Gửi$/ }))

    expect(await within(dialog).findByText('Đã lên HIS 2/3 phiếu.')).toBeInTheDocument()
    expect(within(dialog).getByText('Chưa đủ điều kiện')).toBeInTheDocument()
    expect(within(dialog).getByText(reason)).toBeInTheDocument()
    expect(within(dialog).queryByRole('button', { name: /Gửi tiếp/ })).not.toBeInTheDocument()
    expect(sends(calls).map((s) => s.forms.map((f) => f.formId))).toEqual([['f-2', 'f-3', 'f-1']])
  })

  it('chọn nhanh khoảng ngày để xem lại phiếu của những ngày trước', async () => {
    const { calls } = mockApi(routes(list([item(1)])))
    renderApp('/day-len-his')
    const user = userEvent.setup()

    await screen.findByText('PDT-2026-000001')
    await user.click(screen.getByRole('button', { name: '7 ngày qua' }))

    const day = (ago: number) => dayjs().subtract(ago, 'day').format('YYYY-MM-DD')
    await waitFor(() => {
      const query = new URLSearchParams(calls.filter((c) => c.path === '/api/v1/emr/forms').at(-1)?.search)
      expect([query.get('from'), query.get('to')]).toEqual([day(6), day(0)])
    })
  })

  it('HIS lỗi giữa chừng thì dừng, không gửi lô sau', async () => {
    const { calls } = mockApi(
      routes(list([item(1), item(2)], { maxBatch: 1 }), {
        'POST /api/v1/emr/forms/send': sendRoute(() => ({ outcome: 'Failed', message: 'HIS không trả lời.' }), 'HIS không trả lời.'),
      }),
    )
    renderApp('/day-len-his')
    const user = userEvent.setup()

    await selectAll(user)
    await user.click(screen.getByRole('button', { name: /Gửi 2 phiếu lên HIS/ }))
    const dialog = await screen.findByRole('dialog')
    await user.click(within(dialog).getByRole('button', { name: /^.*Gửi$/ }))

    expect(await within(dialog).findByText('Đã dừng: HIS không trả lời. Các phiếu còn lại chưa gửi.')).toBeInTheDocument()
    expect(sends(calls)).toHaveLength(1)
    expect(within(dialog).getByRole('button', { name: /Gửi tiếp 2 phiếu/ })).toBeEnabled()
  })

  it('chưa liên kết tài khoản HIS thì chưa gửi được; HIS báo sai mật khẩu thì hiện ngay ở ô mật khẩu', async () => {
    let account: HisAccountLink = { ...notLinked, target: 'Simulated' }
    const { calls } = mockApi(
      routes(() => list([item(1)], { target: 'Simulated', account }), {
        'POST /api/v1/emr/account-link': (call: ApiCall) => {
          if ((call.body as { password: string }).password === 'sai') {
            return problem(400, 'Dữ liệu không hợp lệ.', { errors: { password: ['HIS báo sai tài khoản hoặc mật khẩu.'] } })
          }
          account = { ...linked, target: 'Simulated' }
          return account
        },
      }),
    )
    renderApp('/day-len-his')
    const user = userEvent.setup()

    await user.click(await screen.findByRole('checkbox', { name: 'Chọn phiếu PDT-2026-000001' }))
    expect(screen.getByText('Đang dùng HIS giả lập để thử thao tác: không gửi gì lên HIS thật.')).toBeInTheDocument()
    expect(screen.getByRole('button', { name: /Gửi 1 phiếu lên HIS/ })).toBeDisabled()

    await user.click(screen.getByRole('button', { name: 'Liên kết tài khoản HIS' }))
    const dialog = await screen.findByRole('dialog')
    expect(within(dialog).getByText(/đừng nhập mật khẩu HIS thật/)).toBeInTheDocument()
    await user.type(within(dialog).getByLabelText('Tài khoản HIS'), ' nv.gialap ')
    await user.type(within(dialog).getByLabelText('Mật khẩu HIS'), 'sai')
    await user.click(within(dialog).getByRole('button', { name: 'Liên kết' }))
    expect(await within(dialog).findByText('HIS báo sai tài khoản hoặc mật khẩu.')).toBeInTheDocument()

    await user.clear(within(dialog).getByLabelText('Mật khẩu HIS'))
    await user.type(within(dialog).getByLabelText('Mật khẩu HIS'), 'dung')
    await user.click(within(dialog).getByRole('button', { name: 'Liên kết' }))
    expect(await screen.findByText('Nhân viên HIS (giả lập)')).toBeInTheDocument()
    expect(calls.filter((c) => c.path === '/api/v1/emr/account-link').at(-1)?.body).toEqual({ username: 'nv.gialap', password: 'dung' })
    await waitFor(() => expect(screen.getByRole('button', { name: /Gửi 1 phiếu lên HIS/ })).toBeEnabled())
  })

  it('không xác thực được với HIS thì câu báo có lý do đứng yên trong hộp cho tới lần bấm sau', async () => {
    const reason = 'Không xác thực được với HIS (mã HTTP 502). Thử lại sau ít phút; vẫn lỗi thì báo Phòng CNTT.'
    let tries = 0
    mockApi(
      routes(() => list([item(1)], { account: tries < 3 ? notLinked : linked }), {
        'POST /api/v1/emr/account-link': () => {
          tries += 1
          return tries === 1 ? problem(422, reason) : tries === 2 ? problem(429, 'Quá nhiều yêu cầu.') : linked
        },
      }),
    )
    renderApp('/day-len-his')
    const user = userEvent.setup()

    await user.click(await screen.findByRole('button', { name: 'Liên kết tài khoản HIS' }))
    const dialog = await screen.findByRole('dialog')
    await user.type(within(dialog).getByLabelText('Tài khoản HIS'), 'nv.gialap')
    await user.type(within(dialog).getByLabelText('Mật khẩu HIS'), 'dung')
    await user.click(within(dialog).getByRole('button', { name: 'Liên kết' }))
    expect(await within(dialog).findByRole('alert')).toHaveTextContent(reason)

    await user.click(within(dialog).getByRole('button', { name: 'Liên kết' }))
    expect(await within(dialog).findByText('Đã thử nhiều lần. Chờ khoảng một phút rồi thử lại.')).toBeInTheDocument()
    expect(within(dialog).getAllByRole('alert')).toHaveLength(1)

    await user.click(within(dialog).getByRole('button', { name: 'Liên kết' }))
    expect(await screen.findByText('Nhân viên HIS (giả lập)')).toBeInTheDocument()
  })

  it('công tắc đang tắt thì nói rõ và không cho chọn phiếu', async () => {
    mockApi(routes(list([item(1)], { enabled: false })))
    renderApp('/day-len-his')

    expect(await screen.findByText(/Việc đẩy PDF lên HIS đang tắt/)).toBeInTheDocument()
    expect(screen.queryByRole('checkbox')).not.toBeInTheDocument()
    expect(screen.getByRole('button', { name: /Gửi lên HIS/ })).toBeDisabled()
  })

  it('chỉ hiện mục Đẩy lên HIS khi máy chủ đã cấu hình; không có quyền thì không mở được trang', async () => {
    mockApi({ ...routes(list([])), 'GET /api/v1/features': baseRoutes({})['GET /api/v1/features'] })
    const first = renderApp('/tai-khoan')
    expect(await screen.findByRole('heading', { name: 'Tài khoản của tôi' })).toBeInTheDocument()
    expect(screen.queryByText('Đẩy lên HIS')).not.toBeInTheDocument()
    expect(screen.queryByText('Tài khoản HIS')).not.toBeInTheDocument()
    first.unmount()

    const { calls } = mockApi({ ...routes(list([])), ...baseRoutes(staff([Permissions.ConsentsRead])) })
    renderApp('/day-len-his')
    expect(await screen.findByText(/không có quyền/i)).toBeInTheDocument()
    expect(calls.some((c) => c.path.startsWith('/api/v1/emr'))).toBe(false)
  })

  it('trang Tài khoản của tôi cho xem và bỏ liên kết tài khoản HIS', async () => {
    const { calls } = mockApi(
      routes(list([]), { 'GET /api/v1/emr/account-link': linked, 'DELETE /api/v1/emr/account-link': notLinked }),
    )
    renderApp('/tai-khoan')
    const user = userEvent.setup()

    expect(await screen.findByText('Nhân viên HIS (giả lập)')).toBeInTheDocument()
    await user.click(screen.getByRole('button', { name: 'Bỏ liên kết' }))
    await user.click(within(await screen.findByRole('tooltip')).getByRole('button', { name: 'Bỏ liên kết' }))
    expect(await screen.findByText('Chưa liên kết tài khoản HIS.')).toBeInTheDocument()
    expect(calls.some((c) => c.method === 'DELETE' && c.path === '/api/v1/emr/account-link')).toBe(true)
  })
})

// Giờ tính theo lúc chạy test: phần mềm so với giờ hiện tại để biết việc tự gửi đã bắt đầu chưa, còn chạy không.
const ago = (minutes: number) => dayjs().subtract(minutes, 'minute').toISOString()

const running: EmrAutoStatus = { startsAtUtc: ago(24 * 60), waitMinutes: 15, lastRunAtUtc: ago(1), stopped: null }

const listCalls = (calls: ApiCall[]) => calls.filter((c) => c.path === '/api/v1/emr/forms').map((c) => Object.fromEntries(new URLSearchParams(c.search)))

const rowOf = (formNo: string) => screen.getByRole('link', { name: formNo }).closest('tr')!

describe('Tự gửi phiếu ký xong (quyết định 206)', () => {
  it('mục Chờ gửi gồm phiếu chờ tự gửi, chờ liên kết, phải gửi tay; phiếu lên HIS ghi do ai, có mã đối chiếu để chép', async () => {
    const { calls } = mockApi(
      routes(
        list(
          [
            item(1, { state: 'Waiting', plannedAtUtc: '2026-12-30T02:15:00Z', note: 'HIS không trả lời, sẽ thử lại.' }),
            item(2, { state: 'AwaitingLink', note: 'Chờ Bác sĩ Thử (giả lập) liên kết tài khoản HIS.' }),
            item(3),
            item(4, { state: 'Sending' }),
            item(5, { state: 'Skipped', note: 'HIS đã có file này (Tiếp đón Demo).' }),
            item(6, {
              state: 'Sent',
              automatic: true,
              submissionId: 's-6',
              attachmentId: 'ma-doi-chieu-gia-lap',
              sentAtUtc: '2026-12-30T03:00:00Z',
              sentByName: 'Bác sĩ Thử (giả lập)',
            }),
          ],
          { auto: running },
        ),
      ),
    )
    renderApp('/day-len-his')
    const user = userEvent.setup()

    expect(await screen.findByText(`Đang tự gửi phiếu ký từ ${formatDateTime(running.startsAtUtc)}: ký xong 15 phút thì gửi.`)).toBeInTheDocument()
    expect(screen.queryByRole('alert')).toHaveTextContent('Đang nối HIS thử nghiệm')
    for (const label of ['Chờ gửi (4)', 'Không gửi (1)', 'Đã lên HIS (1)', 'Tất cả (6)']) {
      expect(await screen.findByText(label)).toBeInTheDocument()
    }
    // Danh sách có giới hạn số phiếu nên chỉ hỏi phiếu chưa lên HIS.
    expect(listCalls(calls)).toEqual([{ unsent: 'true' }])

    const waiting = within(rowOf('PDT-2026-000001'))
    expect(waiting.getByText('Chờ tự gửi')).toBeInTheDocument()
    expect(waiting.getByText(`Dự kiến từ ${formatDateTime('2026-12-30T02:15:00Z')}`)).toBeInTheDocument()
    expect(waiting.getByText('HIS không trả lời, sẽ thử lại.')).toBeInTheDocument()
    const awaitingLink = within(rowOf('PDT-2026-000002'))
    expect(awaitingLink.getByText('Chờ liên kết')).toBeInTheDocument()
    expect(awaitingLink.getByText('Chờ Bác sĩ Thử (giả lập) liên kết tài khoản HIS.')).toBeInTheDocument()
    expect(within(rowOf('PDT-2026-000003')).getByText('Chưa gửi')).toBeInTheDocument()
    for (const n of [1, 2, 3]) {
      expect(screen.getByRole('checkbox', { name: `Chọn phiếu PDT-2026-00000${n}` })).toBeEnabled()
    }
    expect(screen.getByRole('checkbox', { name: 'Chọn phiếu PDT-2026-000004' })).toBeDisabled()
    expect(screen.queryByText('PDT-2026-000005')).not.toBeInTheDocument()

    await user.click(screen.getByText('Đã lên HIS (1)'))
    const sent = within((await screen.findByRole('link', { name: 'PDT-2026-000006' })).closest('tr')!)
    expect(listCalls(calls).at(-1)).toEqual({})
    expect(sent.getByText(`${formatDateTime('2026-12-30T03:00:00Z')} · Bác sĩ Thử (giả lập) (tự gửi)`)).toBeInTheDocument()
    expect(sent.getByText('Mã đối chiếu')).toBeInTheDocument()
    await user.click(sent.getByRole('button', { name: 'Sao chép' }))
    expect(await navigator.clipboard.readText()).toBe('ma-doi-chieu-gia-lap')
  })

  it('phiếu đã đánh dấu không gửi vẫn gửi tay được, hộp gửi nhắc trước khi gửi', async () => {
    const { calls } = mockApi(
      routes(list([item(1, { state: 'Waiting' }), item(2, { state: 'Skipped', note: 'HIS đã có file này.' })], { auto: running }), {
        'POST /api/v1/emr/forms/send': sendRoute(() => ({})),
      }),
    )
    renderApp('/day-len-his?xem=all')
    const user = userEvent.setup()

    await user.click(await screen.findByRole('checkbox', { name: 'Chọn phiếu PDT-2026-000002' }))
    expect(within(rowOf('PDT-2026-000002')).getByText('HIS đã có file này.')).toBeInTheDocument()
    // Đánh dấu rồi thì không đánh dấu lần nữa.
    expect(screen.getByRole('button', { name: 'Không gửi' })).toBeDisabled()
    await user.click(screen.getByRole('checkbox', { name: 'Chọn phiếu PDT-2026-000001' }))
    expect(screen.getByRole('button', { name: 'Không gửi' })).toBeEnabled()
    await user.click(screen.getByRole('button', { name: /Gửi 2 phiếu lên HIS/ }))
    const dialog = await screen.findByRole('dialog')
    expect(within(dialog).getByText('1 phiếu đã được đánh dấu không gửi. Bấm Gửi thì các phiếu này cũng lên HIS.')).toBeInTheDocument()
    expect(within(dialog).getByText(/ghi bạn là người tạo, kể cả phiếu đang chờ tự gửi/)).toBeInTheDocument()
    await user.click(within(dialog).getByRole('button', { name: /^.*Gửi$/ }))
    expect(await within(dialog).findByText('Đã lên HIS 2/2 phiếu.')).toBeInTheDocument()
    expect(sends(calls)[0].forms.map((f) => f.formId)).toEqual(['f-1', 'f-2'])
  })

  it('phần mềm vừa gửi thêm lúc trang đang mở: sang mục khác thì số ở nhãn khớp với các dòng, không giữ số cũ', async () => {
    let items = [1, 2, 3].map((n) => item(n, { state: 'Waiting' }))
    mockApi(routes(() => list(items, { auto: running })))
    renderApp('/day-len-his')
    const user = userEvent.setup()
    expect(await screen.findByText('Lỗi (0)')).toBeInTheDocument()

    items = [item(1, { state: 'Sent' }), item(2, { state: 'Sent' }), item(3, { state: 'Failed' })]
    await user.click(screen.getByText('Đã lên HIS (0)'))

    for (const label of ['Đã lên HIS (2)', 'Lỗi (1)', 'Chờ gửi (0)', 'Tất cả (3)']) {
      expect(await screen.findByText(label)).toBeInTheDocument()
    }
    await user.click(screen.getByText('Chờ gửi (0)'))
    expect(await screen.findByText('Không có phiếu nào ở mục "Chờ gửi".')).toBeInTheDocument()

    // Mục dùng chung một danh sách đã tải, thẻ khác quay lại: cũng hỏi lại cả phiếu lẫn số.
    items = [item(1, { state: 'Sent' }), item(2, { state: 'Failed' }), item(3, { state: 'Failed' })]
    await user.click(screen.getByText('Lỗi (1)'))
    for (const label of ['Lỗi (2)', 'Đã lên HIS (1)']) {
      expect(await screen.findByText(label)).toBeInTheDocument()
    }
    expect(screen.getByText('2 phiếu')).toBeInTheDocument()
    items = [item(3, { state: 'Failed' })]
    await user.click(screen.getByRole('tab', { name: 'Đối chiếu theo ngày' }))
    await user.click(screen.getByRole('tab', { name: 'Phiếu' }))
    expect(await screen.findByText('1 phiếu')).toBeInTheDocument()
    expect(screen.getByText('Lỗi (1)')).toBeInTheDocument()
  })

  it('danh sách không tải hết thì số ở các mục lấy theo bảng đối chiếu; lọc loại phiếu thì mục chưa tải không ghi số', async () => {
    const nursing = { kind: 'Assessment', formNo: 'PND-2026-000002' } as const
    mockApi(
      // Danh sách chỉ trả được một phần: đếm trên danh sách thì ra số sai.
      routes(list([item(1), item(2, nursing), item(3, { state: 'Sent' })], { truncated: true }), {
        'GET /api/v1/emr/summary': summary([{ ...dayOf('2026-12-30', []), signed: 700, ready: 640, sent: 60 }]),
      }),
    )
    renderApp('/day-len-his')
    const user = userEvent.setup()

    expect(await screen.findByText('Chờ gửi (640)')).toBeInTheDocument()
    expect(screen.getByText('Đã lên HIS (60)')).toBeInTheDocument()
    expect(screen.getByText('Tất cả (700)')).toBeInTheDocument()

    await user.click(screen.getByRole('combobox', { name: 'Loại phiếu' }))
    await user.click(await screen.findByTitle('Phiếu nhận định ban đầu'))
    // Chưa tải hết phiếu nên không mục nào có số chắc chắn.
    expect(await screen.findByText('Chờ gửi')).toBeInTheDocument()
    expect(screen.queryByText(/^(Chờ gửi|Đã lên HIS|Tất cả) \(/)).not.toBeInTheDocument()
    expect(screen.getByText('PND-2026-000002')).toBeInTheDocument()
    expect(screen.queryByText('PDT-2026-000001')).not.toBeInTheDocument()
  })

  it('lọc loại phiếu khi đã tải đủ: đếm trong danh sách, mục Đã lên HIS và Tất cả chưa tải nên không ghi số', async () => {
    mockApi(routes(list([item(1), item(2, { kind: 'Assessment' }), item(3, { kind: 'Assessment', state: 'Sent' })])))
    renderApp('/day-len-his')
    const user = userEvent.setup()

    expect(await screen.findByText('Chờ gửi (2)')).toBeInTheDocument()
    await user.click(screen.getByRole('combobox', { name: 'Loại phiếu' }))
    await user.click(await screen.findByTitle('Phiếu nhận định ban đầu'))
    expect(await screen.findByText('Chờ gửi (1)')).toBeInTheDocument()
    expect(screen.getByText('Đã lên HIS')).toBeInTheDocument()

    await user.click(screen.getByText('Tất cả'))
    expect(await screen.findByText('Tất cả (2)')).toBeInTheDocument()
    expect(screen.getByText('Đã lên HIS (1)')).toBeInTheDocument()
  })

  it.each<[string, EmrAutoStatus, string]>([
    [
      'sai cấu hình',
      { ...running, stopped: { sinceUtc: ago(60), nextTryAtUtc: ago(-5), reason: 'HIS không ghi được bản đính kèm (SQL 229).', needsFix: true } },
      `Việc tự gửi đang dừng từ ${formatDateTime(ago(60))}: HIS không ghi được bản đính kèm (SQL 229). Báo Phòng CNTT. Phần mềm thử lại lúc ${formatDateTime(ago(-5))}.`,
    ],
    [
      'HIS không trả lời',
      { ...running, stopped: { sinceUtc: ago(60), nextTryAtUtc: ago(-5), reason: 'HIS không trả lời', needsFix: false } },
      `HIS chưa nhận phiếu từ ${formatDateTime(ago(60))}: HIS không trả lời. Phiếu vẫn chờ, phần mềm thử lại lúc ${formatDateTime(ago(-5))}.`,
    ],
    [
      'lâu rồi không chạy',
      { ...running, lastRunAtUtc: ago(20) },
      `Việc tự gửi không chạy từ ${formatDateTime(ago(20))}. Báo Phòng CNTT; trong lúc chờ vẫn chọn phiếu rồi gửi tay được.`,
    ],
    [
      'máy chủ vừa khởi động',
      { ...running, lastRunAtUtc: null },
      'Từ khi máy chủ khởi động, việc tự gửi chưa chạy lượt nào. Chờ khoảng một phút rồi tải lại trang; vẫn thấy câu này thì báo Phòng CNTT.',
    ],
  ])('việc tự gửi có vấn đề thì báo ngay trên trang: %s', async (_, auto, text) => {
    mockApi(routes(list([item(1, { state: 'Waiting' })], { auto })))
    renderApp('/day-len-his')

    expect(await screen.findByText(text)).toBeInTheDocument()
    // Câu "Đang nối HIS thử nghiệm" và đúng một câu báo.
    expect(screen.getAllByRole('alert')).toHaveLength(2)
  })

  it('đã tới giờ thử lại mà chưa có phiếu tới lượt thì không ghi giờ', async () => {
    const stopped = { sinceUtc: ago(60), nextTryAtUtc: null, reason: 'HIS không trả lời', needsFix: false }
    mockApi(routes(list([]), { 'GET /api/v1/emr/forms': { ...list([]), auto: { ...running, stopped } } }))
    renderApp('/day-len-his')

    expect(await screen.findByText(/: HIS không trả lời\. Phiếu vẫn chờ, phần mềm thử lại khi có phiếu tới lượt\.$/)).toBeInTheDocument()
  })

  it('vừa bật tự gửi thì chưa báo là không chạy, dù lượt gần nhất (của lần bật trước) đã lâu', async () => {
    mockApi(routes(list([], { auto: { ...running, startsAtUtc: ago(1), lastRunAtUtc: ago(180) } })))
    renderApp('/day-len-his')

    expect(await screen.findByText(/^Đang tự gửi phiếu ký từ/)).toBeInTheDocument()
    expect(screen.getByRole('alert')).toHaveTextContent('Đang nối HIS thử nghiệm')
  })

  it('mở đúng mục, đúng ngày theo địa chỉ; đổi thẻ thì ghi vào địa chỉ mà không thêm bước vào lịch sử trang', async () => {
    const { calls } = mockApi(routes(list([item(1), item(2, { state: 'Failed', note: 'HIS không nhận file.' })])))
    const { router } = renderApp('/day-len-his?xem=failed&tu=2026-12-28&den=2026-12-29')
    const user = userEvent.setup()

    expect(await screen.findByText('HIS không nhận file.')).toBeInTheDocument()
    expect(screen.queryByText('PDT-2026-000001')).not.toBeInTheDocument()
    expect(listCalls(calls)).toEqual([{ from: '2026-12-28', to: '2026-12-29', unsent: 'true' }])

    await user.click(screen.getByRole('tab', { name: 'Đối chiếu theo ngày' }))
    expect(await screen.findByRole('columnheader', { name: 'Ngày ký' })).toBeInTheDocument()
    expect(router.state.location.search).toBe('?xem=failed&tu=2026-12-28&den=2026-12-29&tab=doi-chieu')
    expect(router.state.historyAction).toBe('REPLACE')
    // Nút gửi, nút không gửi chỉ có ở thẻ Phiếu.
    expect(screen.queryByRole('button', { name: /lên HIS/ })).not.toBeInTheDocument()

    await user.click(screen.getByRole('tab', { name: 'Phiếu' }))
    expect(await screen.findByText('HIS không nhận file.')).toBeInTheDocument()
    await user.click(screen.getByText(/^Chờ gửi/))
    expect(await screen.findByText('PDT-2026-000001')).toBeInTheDocument()
    expect(router.state.location.search).toBe('?tu=2026-12-28&den=2026-12-29')
  })

  it('địa chỉ có giá trị lạ thì mở như bình thường', async () => {
    const { calls } = mockApi(routes(list([item(1)])))
    renderApp('/day-len-his?tab=abc&xem=xyz&tu=2026-13-45&den=2026-12-30')

    expect(await screen.findByText('PDT-2026-000001')).toBeInTheDocument()
    expect(screen.getByRole('tab', { name: 'Phiếu', selected: true })).toBeInTheDocument()
    expect(listCalls(calls)).toEqual([{ unsent: 'true' }])
  })
})

describe('Không gửi phiếu lên HIS (quyết định 206)', () => {
  type SkipBody = { forms: { kind: string; formId: string }[]; reason: string }
  const skipRoute = (outcomeOf: (formId: string) => Partial<EmrSendItem>) => (call: ApiCall) => ({
    items: (call.body as SkipBody).forms.map((f) => ({ ...f, formNo: null, outcome: 'Skipped', message: 'Đã đánh dấu.', ...outcomeOf(f.formId) })),
    stoppedReason: null,
  })
  const skips = (calls: ApiCall[]) => calls.filter((c) => c.path === '/api/v1/emr/forms/skip').map((c) => c.body as SkipBody)

  it('phải chọn phiếu, chọn lý do; gửi theo lô rồi tải lại danh sách', async () => {
    const { calls } = mockApi(
      routes(list([item(1), item(2), item(3)], { maxBatch: 2 }), { 'POST /api/v1/emr/forms/skip': skipRoute(() => ({})) }),
    )
    renderApp('/day-len-his')
    const user = userEvent.setup()

    await screen.findByText('PDT-2026-000001')
    expect(screen.getByRole('button', { name: 'Không gửi' })).toBeDisabled()
    await selectAll(user)
    await user.click(screen.getByRole('button', { name: 'Không gửi' }))
    const dialog = await screen.findByRole('dialog')
    expect(within(dialog).getByText('Không gửi 3 phiếu lên HIS')).toBeInTheDocument()
    expect(within(dialog).getByText(/sẽ không tự gửi các phiếu này, khi cần vẫn chọn rồi gửi tay được; việc đánh dấu có ghi nhật ký/)).toBeInTheDocument()

    await user.click(within(dialog).getByRole('button', { name: 'Không gửi' }))
    expect(await within(dialog).findByText('Chọn lý do.')).toBeInTheDocument()
    expect(skips(calls)).toEqual([])

    const loads = listCalls(calls).length
    await user.click(within(dialog).getByRole('radio', { name: 'Người bệnh không nhập viện' }))
    await user.click(within(dialog).getByRole('button', { name: 'Không gửi' }))
    expect(await screen.findByText('Đã đánh dấu không gửi 3 phiếu.')).toBeInTheDocument()
    expect(skips(calls)).toEqual([
      { forms: [{ kind: 'ConsentForm', formId: 'f-1' }, { kind: 'ConsentForm', formId: 'f-2' }], reason: 'Người bệnh không nhập viện' },
      { forms: [{ kind: 'ConsentForm', formId: 'f-3' }], reason: 'Người bệnh không nhập viện' },
    ])
    await waitFor(() => expect(listCalls(calls).length).toBeGreaterThan(loads))
    await waitFor(() => expect(screen.queryByRole('dialog')).not.toBeInTheDocument())
    expect(screen.getByRole('checkbox', { name: 'Chọn phiếu PDT-2026-000001' })).not.toBeChecked()
  })

  it('phiếu chưa đủ điều kiện: đánh dấu không gửi được, nút gửi bỏ qua phiếu đó', async () => {
    const { calls } = mockApi(
      routes(list([item(1), item(2, { state: 'NotReady', note: 'Phiếu chưa gắn lượt tiếp nhận.' })]), {
        'POST /api/v1/emr/forms/skip': skipRoute(() => ({})),
        'POST /api/v1/emr/forms/send': sendRoute(() => ({})),
      }),
    )
    renderApp('/day-len-his?xem=all')
    const user = userEvent.setup()

    await user.click(await screen.findByRole('checkbox', { name: 'Chọn phiếu PDT-2026-000002' }))
    expect(screen.getByRole('button', { name: /Gửi lên HIS/ })).toBeDisabled()
    expect(screen.getByRole('button', { name: 'Không gửi' })).toBeEnabled()

    await user.click(screen.getByRole('checkbox', { name: 'Chọn phiếu PDT-2026-000001' }))
    await user.click(screen.getByRole('button', { name: 'Không gửi' }))
    const dialog = await screen.findByRole('dialog')
    expect(within(dialog).getByText('Không gửi 2 phiếu lên HIS')).toBeInTheDocument()
    await user.click(within(dialog).getByRole('button', { name: 'Hủy' }))
    await waitFor(() => expect(screen.queryByRole('dialog')).not.toBeInTheDocument())

    await selectAll(user)
    await user.click(screen.getByRole('button', { name: /Gửi 1 phiếu lên HIS/ }))
    await user.click(within(await screen.findByRole('dialog')).getByRole('button', { name: /^.*Gửi$/ }))
    await waitFor(() => expect(sends(calls).map(({ forms }) => forms.map((f) => f.formId))).toEqual([['f-1']]))
    expect(skips(calls)).toEqual([])
  })

  it('lý do khác thì phải ghi rõ; phiếu không đánh dấu được thì nói số phiếu và lý do', async () => {
    const { calls } = mockApi(
      routes(list([item(1), item(2)]), {
        'POST /api/v1/emr/forms/skip': skipRoute((id) => (id === 'f-2' ? { outcome: 'AlreadySent', message: 'Đã có trên HIS từ trước.' } : {})),
      }),
    )
    renderApp('/day-len-his')
    const user = userEvent.setup()

    await selectAll(user)
    await user.click(screen.getByRole('button', { name: 'Không gửi' }))
    const dialog = await screen.findByRole('dialog')
    await user.click(within(dialog).getByRole('radio', { name: 'Lý do khác' }))
    await user.type(await within(dialog).findByRole('textbox', { name: 'Ghi rõ lý do' }), '   ')
    await user.click(within(dialog).getByRole('button', { name: 'Không gửi' }))
    expect(await within(dialog).findByText('Ghi rõ lý do.')).toBeInTheDocument()
    expect(skips(calls)).toEqual([])

    await user.type(within(dialog).getByRole('textbox', { name: 'Ghi rõ lý do' }), 'Phiếu lập nhầm lượt ')
    await user.click(within(dialog).getByRole('button', { name: 'Không gửi' }))
    expect(await within(dialog).findByText('Đã đánh dấu 1/2 phiếu. Chưa đánh dấu được:')).toBeInTheDocument()
    expect(within(dialog).getByText('PDT-2026-000002: Đã có trên HIS từ trước.')).toBeInTheDocument()
    expect(skips(calls).map((s) => s.reason)).toEqual(['Phiếu lập nhầm lượt'])
    expect(within(dialog).queryByRole('button', { name: 'Không gửi' })).not.toBeInTheDocument()

    await user.click(within(dialog).getAllByRole('button', { name: 'Đóng' }).at(-1)!)
    await waitFor(() => expect(screen.queryByRole('dialog')).not.toBeInTheDocument())
  })

  it('mất kết nối giữa chừng thì báo lỗi, bấm lại chỉ gửi các phiếu còn lại', async () => {
    let tries = 0
    const { calls } = mockApi(
      routes(list([item(1), item(2)], { maxBatch: 1 }), {
        'POST /api/v1/emr/forms/skip': (call: ApiCall) => {
          tries += 1
          return tries === 2 ? problem(500, 'Máy chủ gặp lỗi, thử lại sau.') : skipRoute(() => ({}))(call)
        },
      }),
    )
    renderApp('/day-len-his')
    const user = userEvent.setup()

    await selectAll(user)
    await user.click(screen.getByRole('button', { name: 'Không gửi' }))
    const dialog = await screen.findByRole('dialog')
    await user.click(within(dialog).getByRole('radio', { name: 'HIS đã có file này' }))
    await user.click(within(dialog).getByRole('button', { name: 'Không gửi' }))
    expect(await within(dialog).findByText('Máy chủ gặp lỗi, thử lại sau.')).toBeInTheDocument()

    await user.click(await within(dialog).findByRole('button', { name: /Không gửi$/ }))
    expect(await screen.findByText('Đã đánh dấu không gửi 2 phiếu.')).toBeInTheDocument()
    expect(skips(calls).map((s) => s.forms.map((f) => f.formId))).toEqual([['f-1'], ['f-2'], ['f-2']])
  })
})

describe('Cần gỡ trên HIS (quyết định 206)', () => {
  const removal = (n: number, overrides: Partial<EmrRemoval> = {}): EmrRemoval => ({
    submissionId: `s-${n}`,
    kind: 'ConsentForm',
    formId: `f-${n}`,
    formNo: `PDT-2026-00000${n}`,
    patientName: `Người bệnh ${n} (giả lập)`,
    patientCode: `YT000${n}`,
    templateCode: 'CK-01',
    templateName: 'Phiếu đăng ký (giả lập)',
    departmentName: 'Khoa Khám bệnh',
    encounterNo: `TN000${n}`,
    documentTypeName: 'Loại tài liệu (giả lập)',
    folderName: 'Thư mục (giả lập)',
    folderInpatient: false,
    attachmentId: `ma-doi-chieu-${n}`,
    sentAtUtc: '2026-12-29T03:00:00Z',
    sentByName: 'Bác sĩ Thử (giả lập)',
    cause: 'Revoked',
    causedAtUtc: '2026-12-30T04:00:00Z',
    causedByName: 'Tiếp đón Demo',
    causeNote: 'Ghi sai họ tên (giả lập)',
    ...overrides,
  })

  it('nói file nào, vì sao phải gỡ; chỉ ghi nhận đã gỡ sau khi xác nhận, gỡ hết thì hết số ở tên thẻ', async () => {
    let waiting = [
      removal(1),
      removal(2, { kind: 'Assessment', formNo: 'PND-2026-000002', cause: 'SignedAgain', causedAtUtc: null, causedByName: null, causeNote: null }),
    ]
    const done = (id: string) => () => {
      waiting = waiting.filter((r) => r.submissionId !== id)
      return noContent()
    }
    const { calls } = mockApi(
      routes(list([]), {
        'GET /api/v1/emr/removals': () => waiting,
        'POST /api/v1/emr/submissions/s-1/removed': done('s-1'),
        'POST /api/v1/emr/submissions/s-2/removed': done('s-2'),
      }),
    )
    renderApp('/day-len-his?tab=can-go')
    const user = userEvent.setup()
    const marks = () => calls.filter((c) => c.path.endsWith('/removed')).map((c) => c.path)

    expect(await screen.findByRole('tab', { name: 'Cần gỡ trên HIS (2)', selected: true })).toBeInTheDocument()
    expect(await screen.findByRole('link', { name: 'PDT-2026-000001' })).toHaveAttribute('href', '/phieu-dong-thuan/f-1')
    const revoked = within(rowOf('PDT-2026-000001'))
    for (const text of [
      'Người bệnh 1 (giả lập)',
      'TN0001',
      'Ngoại trú › Thư mục (giả lập)',
      'Phiếu đã thu hồi',
      `${formatDateTime('2026-12-30T04:00:00Z')} · Tiếp đón Demo`,
      'Ghi sai họ tên (giả lập)',
      'ma-doi-chieu-1',
    ]) {
      expect(revoked.getByText(text)).toBeInTheDocument()
    }
    expect(within(rowOf('PND-2026-000002')).getByText('Đã ký lại bản mới')).toBeInTheDocument()

    await user.click(revoked.getByRole('button', { name: 'Đã gỡ trên HIS' }))
    const first = await screen.findByRole('tooltip')
    expect(within(first).getByText('Đã gỡ file của phiếu PDT-2026-000001 trên HIS?')).toBeInTheDocument()
    expect(within(first).getByText('Chỉ bấm khi đã gỡ file này trên HIS. Phần mềm không tự gỡ được.')).toBeInTheDocument()
    await user.click(within(first).getByRole('button', { name: 'Chưa gỡ' }))
    expect(marks()).toEqual([])

    await user.click(revoked.getByRole('button', { name: 'Đã gỡ trên HIS' }))
    await user.click(within(await screen.findByRole('tooltip')).getByRole('button', { name: 'Đã gỡ' }))
    expect(await screen.findByText('Đã ghi nhận: file của phiếu PDT-2026-000001 đã gỡ trên HIS.')).toBeInTheDocument()
    expect(marks()).toEqual(['/api/v1/emr/submissions/s-1/removed'])
    expect(await screen.findByRole('tab', { name: 'Cần gỡ trên HIS (1)' })).toBeInTheDocument()
    expect(screen.queryByRole('link', { name: 'PDT-2026-000001' })).not.toBeInTheDocument()

    await user.click(within(rowOf('PND-2026-000002')).getByRole('button', { name: 'Đã gỡ trên HIS' }))
    await user.click(within(await screen.findByRole('tooltip')).getByRole('button', { name: 'Đã gỡ' }))
    expect(await screen.findByText('Không có file nào cần gỡ trên HIS.')).toBeInTheDocument()
    expect(screen.getByRole('tab', { name: 'Cần gỡ trên HIS' })).toBeInTheDocument()
  })

  it('người khác vừa đánh dấu rồi thì báo lý do và tải lại danh sách', async () => {
    let waiting = [removal(1)]
    mockApi(
      routes(list([]), {
        'GET /api/v1/emr/removals': () => waiting,
        'POST /api/v1/emr/submissions/s-1/removed': () => {
          waiting = []
          return problem(422, 'File này không còn phải gỡ.')
        },
      }),
    )
    renderApp('/day-len-his?tab=can-go')
    const user = userEvent.setup()

    await user.click(await screen.findByRole('button', { name: 'Đã gỡ trên HIS' }))
    await user.click(within(await screen.findByRole('tooltip')).getByRole('button', { name: 'Đã gỡ' }))
    expect(await screen.findByText('File này không còn phải gỡ.')).toBeInTheDocument()
    expect(await screen.findByText('Không có file nào cần gỡ trên HIS.')).toBeInTheDocument()
  })
})

describe('Đối chiếu theo ngày (quyết định 206)', () => {
  const none = dayOf('2026-12-30', [])
  const headers = () => screen.getAllByRole('columnheader').map((h) => h.textContent)
  const numbers = (row: HTMLElement) => [...row.querySelectorAll('td')].map((cell) => cell.textContent)

  it('đếm phiếu theo ngày ký, có dòng tổng; bấm vào số thì mở đúng các phiếu đó, bấm Quay lại thì về bảng', async () => {
    const { calls } = mockApi(
      routes(list([item(1, { state: 'Failed', note: 'HIS không nhận file.' })], { from: '2026-12-29', to: '2026-12-30' }), {
        'GET /api/v1/emr/summary': summary([
          { ...none, signed: 5, sent: 4, skipped: 1 },
          { ...none, date: '2026-12-29', signed: 9, sent: 2, ready: 3, failed: 3, notReady: 1 },
        ]),
      }),
    )
    const { router } = renderApp('/day-len-his?tab=doi-chieu&tu=2026-12-29&den=2026-12-30')
    const user = userEvent.setup()

    const day = (await screen.findByText('29/12/2026')).closest('tr')!
    // Không tự gửi thì không có hai cột chờ.
    expect(headers()).toEqual(['Ngày ký', 'Ký xong', 'Đã lên HIS', 'Chưa gửi', 'Lỗi', 'Chưa đủ điều kiện', 'Không gửi'])
    expect(numbers(day)).toEqual(['29/12/2026', '9', '2', '3', '3', '1', '0'])
    expect(numbers(screen.getByText('Tổng').closest('tr')!)).toEqual(['Tổng', '14', '6', '3', '3', '1', '1'])
    expect(within(day).queryByRole('button', { name: /^Không gửi/ })).not.toBeInTheDocument()

    await user.click(within(day).getByRole('button', { name: 'Lỗi ngày 29/12/2026: 3 phiếu' }))
    expect(await screen.findByText('HIS không nhận file.')).toBeInTheDocument()
    expect(router.state.location.search).toBe('?xem=failed&tu=2026-12-29&den=2026-12-29')
    expect(listCalls(calls).at(-1)).toEqual({ from: '2026-12-29', to: '2026-12-29', unsent: 'true' })

    await router.navigate(-1)
    expect(await screen.findByRole('button', { name: 'Lỗi ngày 29/12/2026: 3 phiếu' })).toBeInTheDocument()
  })

  it('đang tự gửi thì có hai cột chờ; số ở hai cột đó mở mục Chờ gửi', async () => {
    mockApi(
      routes(list([item(1, { state: 'AwaitingLink' })], { auto: running }), {
        'GET /api/v1/emr/summary': summary([{ ...none, signed: 1, awaitingLink: 1 }], { auto: running }),
      }),
    )
    const { router } = renderApp('/day-len-his?tab=doi-chieu')
    const user = userEvent.setup()

    await user.click(await screen.findByRole('button', { name: 'Chờ liên kết ngày 30/12/2026: 1 phiếu' }))
    expect(await screen.findByText('PDT-2026-000001')).toBeInTheDocument()
    expect(router.state.location.search).toBe('?xem=waiting&tu=2026-12-30&den=2026-12-30')
  })
})
