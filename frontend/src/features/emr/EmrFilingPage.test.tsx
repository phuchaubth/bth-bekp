import { screen, waitFor, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import dayjs from 'dayjs'
import { describe, expect, it } from 'vitest'
import type { EmrFormItem, EmrFormList, EmrSendItem, HisAccountLink } from '../../api/emr'
import { Permissions } from '../../auth/permissions'
import { baseRoutes, session } from '../../test/fixtures'
import { mockApi, problem, type ApiCall } from '../../test/mockApi'
import { renderApp } from '../../test/renderApp'

// Dữ liệu giả lập cho test (không phải dữ liệu thật).
const linked: HisAccountLink = {
  target: 'Test',
  linked: true,
  employeeId: 'GL-01',
  employeeName: 'Nhân viên HIS (giả lập)',
  linkedAtUtc: '2026-12-30T01:00:00Z',
}
const notLinked: HisAccountLink = { target: 'Test', linked: false, employeeId: null, employeeName: null, linkedAtUtc: null }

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
  ...overrides,
})

const staff = (permissions: string[] = [Permissions.ConsentsRead, Permissions.EmrSend]) => session({ permissions })

const routes = (forms: EmrFormList | (() => EmrFormList), extra: Parameters<typeof mockApi>[0] = {}) => ({
  ...baseRoutes(staff()),
  'GET /api/v1/features': { his: false, smartCa: false, patientSource: false, departmentsFromHis: false, emrFiling: true },
  'GET /api/v1/emr/forms': forms,
  ...extra,
})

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
  it('chia phiếu theo trạng thái, nói rõ đang nối HIS nào, phiếu nào thiếu gì, và chỉ cho chọn phiếu gửi được', async () => {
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

    expect(await screen.findByText('PDT-2026-000001')).toBeInTheDocument()
    expect(screen.getByText('Đang nối HIS thử nghiệm: PDF không lên HIS đang dùng thật.')).toBeInTheDocument()
    expect(screen.getByText('Nhân viên HIS (giả lập)')).toBeInTheDocument()
    for (const label of ['Chưa gửi (1)', 'Lỗi (1)', 'Chưa đủ điều kiện (1)', 'Đã lên HIS (2)', 'Tất cả (5)']) {
      expect(screen.getByText(label)).toBeInTheDocument()
    }

    await user.click(screen.getByText('Tất cả (5)'))
    expect(screen.getByText('Phiếu chưa gắn lượt tiếp nhận.')).toBeInTheDocument()
    expect(screen.getByText('HIS không nhận file.')).toBeInTheDocument()
    expect(screen.getByText('HIS còn bản của lần ký trước, cần gỡ bản đó trên HIS.')).toBeInTheDocument()
    expect(screen.getByRole('checkbox', { name: 'Chọn phiếu PDT-2026-000001' })).toBeEnabled()
    expect(screen.getByRole('checkbox', { name: 'Chọn phiếu PDT-2026-000002' })).toBeDisabled()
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
    expect(within(dialog).getByText('1 phiếu chưa gửi: lượt tiếp nhận đã có file cùng loại trên HIS.')).toBeInTheDocument()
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
