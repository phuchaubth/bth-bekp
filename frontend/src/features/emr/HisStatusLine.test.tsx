import { QueryClient, QueryClientProvider } from '@tanstack/react-query'
import { render, screen, waitFor, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { App } from 'antd'
import dayjs from 'dayjs'
import { MemoryRouter } from 'react-router'
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'
import type { EmrFormStatus, HisAccountLink } from '../../api/emr'
import { AuthContext, type AuthContextValue } from '../../auth/authContext'
import { Permissions } from '../../auth/permissions'
import { session } from '../../test/fixtures'
import { mockApi, problem } from '../../test/mockApi'
import { HisStatusLine } from './HisStatusLine'

// Dữ liệu giả lập cho test (không phải dữ liệu thật).
const status = (overrides: Partial<EmrFormStatus> = {}): EmrFormStatus => ({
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

const notLinked: HisAccountLink = {
  target: 'Simulated',
  enabled: true,
  linked: false,
  employeeId: null,
  employeeName: null,
  linkedAtUtc: null,
  waitingForms: 1,
}

const STATUS = 'GET /api/v1/emr/forms/ConsentForm/f-1/status'
const ACCOUNT = '/api/v1/emr/account-link'
const at = (local: string) => dayjs(local).toISOString()

interface Options {
  permissions?: string[]
  emrFiling?: boolean
  enabled?: boolean
  routes?: Parameters<typeof mockApi>[0]
}

function renderLine(statusRoute: object, { permissions = [Permissions.ConsentsRead], emrFiling = true, enabled = true, routes = {} }: Options = {}) {
  const { calls } = mockApi({
    'GET /api/v1/features': { his: false, smartCa: false, patientSource: false, departmentsFromHis: false, emrFiling },
    [STATUS]: statusRoute,
    ...routes,
  })
  const auth: AuthContextValue = {
    status: 'authenticated',
    user: session({ permissions }).user,
    signedOutByUser: false,
    login: vi.fn(),
    logout: vi.fn(),
    applySession: vi.fn(),
    hasPermission: (permission) => permissions.includes(permission),
  }
  const queryClient = new QueryClient({ defaultOptions: { queries: { retry: false } } })
  const { container } = render(
    <App>
      <QueryClientProvider client={queryClient}>
        <AuthContext.Provider value={auth}>
          <MemoryRouter>
            <HisStatusLine kind="ConsentForm" formId="f-1" enabled={enabled} completedAtUtc={at('2026-12-28T23:30:00')} />
          </MemoryRouter>
        </AuthContext.Provider>
      </QueryClientProvider>
    </App>,
  )
  const called = (path: string) => calls.some((c) => c.path === path)
  /** Mọi yêu cầu đã có trả lời: từ đây dòng trạng thái không hiện thêm gì nữa. */
  const settled = async (path: string) => {
    await waitFor(() => expect(called(path)).toBe(true))
    await waitFor(() => expect(queryClient.isFetching()).toBe(0))
  }
  return { calls, called, settled, line: container.firstElementChild! }
}

const STATUS_PATH = '/api/v1/emr/forms/ConsentForm/f-1/status'

describe('Dòng trạng thái trên HIS ở trang phiếu (quyết định 206)', () => {
  beforeEach(() => {
    vi.useFakeTimers({ toFake: ['Date'], now: dayjs('2026-12-30T09:00:00').toDate(), shouldAdvanceTime: true })
  })
  afterEach(() => {
    vi.useRealTimers()
  })

  it.each<[string, Partial<EmrFormStatus>, string]>([
    [
      'có người bấm gửi',
      { state: 'Sent', sentAtUtc: at('2026-12-30T08:45:00'), sentByName: 'Tiếp đón Demo' },
      'Đã lên HIS lúc 30/12/2026 08:45, Tiếp đón Demo',
    ],
    [
      'phần mềm tự gửi',
      { state: 'Sent', sentAtUtc: at('2026-12-30T08:45:00'), sentByName: 'Bác sĩ Demo', automatic: true },
      'Đã lên HIS lúc 30/12/2026 08:45, Bác sĩ Demo (tự gửi)',
    ],
    ['đang chờ, gửi trong hôm nay', { state: 'Waiting', plannedAtUtc: at('2026-12-30T09:15:00') }, 'Chờ gửi lên HIS, dự kiến từ 09:15'],
    [
      'đang chờ, sang hôm sau mới gửi',
      { state: 'Waiting', plannedAtUtc: at('2026-12-31T00:05:00') },
      'Chờ gửi lên HIS, dự kiến từ 31/12/2026 00:05',
    ],
    [
      'đang chờ vì lần trước chưa được',
      { state: 'Waiting', plannedAtUtc: at('2026-12-30T09:15:00'), note: 'HIS không trả lời (giả lập).' },
      'Chờ gửi lên HIS, dự kiến từ 09:15. HIS không trả lời (giả lập).',
    ],
    [
      'chờ người khác liên kết',
      { state: 'AwaitingLink', note: 'Chờ Tiếp đón Demo liên kết tài khoản HIS.' },
      'Chờ Tiếp đón Demo liên kết tài khoản HIS.',
    ],
    ['chưa gửi', { state: 'Ready' }, 'Chưa gửi lên HIS'],
    [
      'chưa gửi, phần mềm không tự gửi phiếu này',
      { state: 'Ready', note: 'Phiếu vào bệnh án nội trú nên phải có người bấm gửi.' },
      'Chưa gửi lên HIS: Phiếu vào bệnh án nội trú nên phải có người bấm gửi.',
    ],
    ['đang gửi', { state: 'Sending' }, 'Đang gửi lên HIS'],
    ['gửi lỗi', { state: 'Failed', note: 'HIS không nhận file (giả lập).' }, 'Gửi lên HIS lỗi: HIS không nhận file (giả lập).'],
    [
      'còn thiếu điều kiện',
      { state: 'NotReady', note: 'Phiếu chưa gắn lượt tiếp nhận.' },
      'Chưa gửi được lên HIS: Phiếu chưa gắn lượt tiếp nhận.',
    ],
    ['đánh dấu không gửi', { state: 'Skipped', note: 'Đã có trên HIS' }, 'Không gửi lên HIS: Đã có trên HIS'],
    ['không kèm lý do', { state: 'Failed' }, 'Gửi lên HIS lỗi'],
    ['phiếu đang mở lại, HIS còn bản cũ', { earlierVersionOnHis: true }, 'HIS còn bản cũ của phiếu này, cần gỡ trên HIS.'],
  ])('%s', async (_, overrides, text) => {
    const { line, called } = renderLine(status(overrides))

    expect(await screen.findByText(text)).toBeInTheDocument()
    // Người chỉ xem phiếu: đúng một câu, không có nút hay liên kết nào, không hỏi tài khoản HIS.
    expect(line.textContent).toBe(text)
    expect(within(line as HTMLElement).queryByRole('button')).not.toBeInTheDocument()
    expect(within(line as HTMLElement).queryByRole('link')).not.toBeInTheDocument()
    expect(called(ACCOUNT)).toBe(false)
  })

  it('phiếu ký lại đã lên HIS mà HIS còn bản cũ: hiện cả hai câu; người đẩy PDF lên HIS mở được danh sách cần gỡ', async () => {
    renderLine(status({ state: 'Sent', sentAtUtc: at('2026-12-30T08:45:00'), sentByName: 'Bác sĩ Demo', earlierVersionOnHis: true }), {
      permissions: [Permissions.ConsentsRead, Permissions.EmrSend],
    })

    expect(await screen.findByText('Đã lên HIS lúc 30/12/2026 08:45, Bác sĩ Demo')).toBeInTheDocument()
    expect(screen.getByText('HIS còn bản cũ của phiếu này, cần gỡ trên HIS.')).toBeInTheDocument()
    expect(screen.getByRole('link', { name: 'Mở trang Đẩy lên HIS' })).toHaveAttribute('href', '/day-len-his?tab=can-go')
  })

  it.each<[string, Partial<EmrFormStatus>, string]>([
    ['chưa gửi', { state: 'Ready' }, '?xem=waiting&tu=2026-12-28&den=2026-12-28'],
    ['gửi lỗi', { state: 'Failed' }, '?xem=failed&tu=2026-12-28&den=2026-12-28'],
    ['trạng thái máy chủ mới hơn trang', { state: 'Moi' as EmrFormStatus['state'] }, ''],
  ])('%s: người đẩy PDF lên HIS mở đúng mục, đúng ngày ký của phiếu', async (_, overrides, query) => {
    renderLine(status(overrides), { permissions: [Permissions.EmrSend] })

    expect(await screen.findByRole('link', { name: 'Mở trang Đẩy lên HIS' })).toHaveAttribute('href', `/day-len-his${query}`)
  })

  it('người ký chưa liên kết: liên kết ngay trên trang phiếu, xong thì phiếu chuyển sang chờ gửi', async () => {
    let current = status({ state: 'AwaitingLink', note: 'Chờ Bác sĩ Demo liên kết tài khoản HIS.', canLink: true })
    const { calls } = renderLine(() => current, {
      permissions: [Permissions.ConsentsRead, Permissions.ConsentsSign],
      routes: {
        [`GET ${ACCOUNT}`]: notLinked,
        [`POST ${ACCOUNT}`]: () => {
          current = status({ state: 'Waiting', plannedAtUtc: at('2026-12-30T09:15:00') })
          return { ...notLinked, linked: true, employeeId: 'GL-01', employeeName: 'Nhân viên HIS (giả lập)', waitingForms: 0 }
        },
      },
    })
    const user = userEvent.setup()

    expect(await screen.findByText('Chờ Bác sĩ Demo liên kết tài khoản HIS.')).toBeInTheDocument()
    await user.click(await screen.findByRole('button', { name: 'Liên kết tài khoản HIS' }))
    const dialog = await screen.findByRole('dialog')
    // Đang nối HIS giả lập thì phải nhắc; hộp nói rõ file đứng tên ai, mật khẩu không lưu.
    expect(within(dialog).getByText(/đừng nhập mật khẩu HIS thật/)).toBeInTheDocument()
    expect(within(dialog).getByText(/Phiếu bạn ký mà phần mềm tự gửi, hoặc phiếu bạn bấm gửi, sẽ đứng tên bạn trên HIS/)).toBeInTheDocument()
    expect(within(dialog).getByText(/Mật khẩu chỉ dùng lần này.*không lưu mật khẩu/)).toBeInTheDocument()
    await user.type(within(dialog).getByLabelText('Tài khoản HIS'), 'nv.gialap')
    await user.type(within(dialog).getByLabelText('Mật khẩu HIS'), 'mat-khau-gia-lap')
    await user.click(within(dialog).getByRole('button', { name: 'Liên kết' }))

    expect(await screen.findByText('Chờ gửi lên HIS, dự kiến từ 09:15')).toBeInTheDocument()
    expect(screen.queryByRole('button', { name: 'Liên kết tài khoản HIS' })).not.toBeInTheDocument()
    expect(calls.find((c) => c.method === 'POST' && c.path === ACCOUNT)?.body).toEqual({ username: 'nv.gialap', password: 'mat-khau-gia-lap' })
  })

  it.each<[string, object]>([
    ['máy chủ không có gì để báo', status()],
    ['hỏi trạng thái bị lỗi', () => problem(500, 'Máy chủ gặp lỗi (giả lập).')],
    ['máy chủ bản cũ chưa có trạng thái này', () => problem(404, 'Không tìm thấy tài nguyên.')],
  ])('%s: không hiện gì, kể cả với người đẩy PDF lên HIS', async (_, route) => {
    const { line, settled } = renderLine(route, { permissions: [Permissions.EmrSend] })

    await settled(STATUS_PATH)
    expect(line).toBeEmptyDOMElement()
  })

  it.each<[string, Options]>([
    ['máy chủ chưa nối HIS', { emrFiling: false }],
    ['phiếu chưa ký hoàn tất lần nào', { enabled: false }],
  ])('%s: không hiện gì và không hỏi máy chủ', async (_, options) => {
    const { line, called, settled } = renderLine(status({ state: 'Ready' }), options)

    await settled('/api/v1/features')
    expect(line).toBeEmptyDOMElement()
    expect(called(STATUS_PATH)).toBe(false)
  })
})
