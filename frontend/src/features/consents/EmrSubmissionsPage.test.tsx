import { screen, waitFor, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { describe, expect, it } from 'vitest'
import type { EmrQueue, EmrQueueItem, EmrSendItem, EmrSendResult } from '../../api/emr'
import { Permissions } from '../../auth/permissions'
import { baseRoutes, session } from '../../test/fixtures'
import { json, mockApi, problem, type ApiCall } from '../../test/mockApi'
import { renderApp } from '../../test/renderApp'

// Dữ liệu giả lập (quyết định 111): không có người bệnh, tài khoản HIS thật.
const signer = () => session({ permissions: [Permissions.ConsentsRead, Permissions.ConsentsSign] })

const item = (n: number, patch: Partial<EmrQueueItem> = {}): EmrQueueItem => ({
  formId: `f-${n}`,
  formNo: `PDT-2026-00000${n}`,
  patientName: `Người bệnh ${n} (giả lập)`,
  patientCode: `BN-00${n}`,
  templateCode: 'PT-01',
  templateName: 'Phiếu thử nghiệm',
  departmentName: 'Khoa Khám bệnh',
  completedAtUtc: '2026-12-11T02:00:00Z',
  encounterNo: `TN-00${n}`,
  documentTypeName: 'Phiếu mẫu (giả lập)',
  folderName: 'Phiếu đồng thuận (giả lập)',
  readiness: 'Ready',
  notReadyReason: null,
  status: null,
  inProgress: false,
  sentAtUtc: null,
  sentByName: null,
  error: null,
  ...patch,
})

const queue = (items: EmrQueueItem[], patch: Partial<EmrQueue> = {}): EmrQueue => ({
  enabled: true,
  digitalSigning: false,
  from: '2026-12-10T17:00:00Z',
  to: '2026-12-11T03:00:00Z',
  items,
  truncated: false,
  maxItems: 500,
  maxBatch: 10,
  ...patch,
})

const result = (items: EmrSendItem[], patch: Partial<EmrSendResult> = {}): EmrSendResult => ({
  hisEmployeeName: 'Nhân viên HIS (giả lập)',
  items,
  stoppedReason: null,
  stoppedField: null,
  ...patch,
})

const sent = (call: ApiCall) =>
  json(
    result(
      (call.body as { formIds: string[] }).formIds.map((formId) => ({
        formId,
        formNo: `PDT-2026-00000${formId.slice(2)}`,
        outcome: 'Sent',
        message: 'Đã gửi lên EMR.',
      })),
    ),
  )

const posts = (calls: ApiCall[]) => calls.filter((c) => c.method === 'POST' && c.path === '/api/v1/emr/submissions')

async function rowOf(formNo: string): Promise<HTMLElement> {
  return (await screen.findByRole('link', { name: formNo })).closest('tr') as HTMLElement
}

async function selectAndOpen(user: ReturnType<typeof userEvent.setup>, formNos: string[]): Promise<HTMLElement> {
  for (const formNo of formNos) {
    await user.click(within(await rowOf(formNo)).getByRole('checkbox', { name: `Chọn phiếu ${formNo}` }))
  }
  await user.click(screen.getByRole('button', { name: new RegExp(`Gửi lên EMR \\(${formNos.length} phiếu\\)`) }))
  return (await screen.findByText(`Gửi ${formNos.length} phiếu lên EMR`)).closest<HTMLElement>('[role="dialog"]') as HTMLElement
}

async function fillHis(user: ReturnType<typeof userEvent.setup>, dialog: HTMLElement) {
  await user.type(within(dialog).getByLabelText('Tài khoản HIS'), 'nv.his')
  await user.type(within(dialog).getByLabelText('Mật khẩu HIS'), 'mat-khau-gia')
}

describe('Gửi PDF phiếu lên EMR (quyết định 111)', () => {
  it('liệt kê phiếu hoàn tất hôm nay kèm trạng thái EMR; chỉ chọn được phiếu chưa gửi, đủ điều kiện', async () => {
    const { calls } = mockApi({
      ...baseRoutes(signer()),
      'GET /api/v1/emr/submissions': queue([
        item(1),
        item(2, { readiness: 'NoEncounter', encounterNo: null, notReadyReason: 'Phiếu chưa gắn lượt tiếp nhận.' }),
        item(3, { status: 'Failed', error: 'Không tìm thấy trên HIS lượt tiếp nhận TN-003 của mã y tế BN-003.' }),
        item(4, { status: 'Sending', inProgress: true }),
        item(5, { status: 'Sent', sentAtUtc: '2026-12-11T02:30:00Z', sentByName: 'Điều dưỡng A (giả lập)' }),
        item(6, { status: 'Sending' }),
      ]),
    })
    renderApp('/phieu-dong-thuan/gui-emr')
    const user = userEvent.setup()

    const checkbox = async (n: number) => within(await rowOf(`PDT-2026-00000${n}`)).getByRole('checkbox')
    expect(within(await rowOf('PDT-2026-000001')).getByText('Chưa gửi')).toBeInTheDocument()
    expect(await checkbox(1)).toBeEnabled()
    expect(within(await rowOf('PDT-2026-000002')).getByText('Phiếu chưa gắn lượt tiếp nhận.')).toBeInTheDocument()
    expect(await checkbox(2)).toBeDisabled()
    expect(within(await rowOf('PDT-2026-000003')).getByText('Gửi lỗi')).toBeInTheDocument()
    expect(await checkbox(3)).toBeEnabled()
    expect(within(await rowOf('PDT-2026-000004')).getByText('Đang gửi')).toBeInTheDocument()
    expect(await checkbox(4)).toBeDisabled()
    expect(within(await rowOf('PDT-2026-000006')).getByText('Gửi dở')).toBeInTheDocument()
    expect(await checkbox(6)).toBeEnabled()
    // Mặc định ẩn phiếu đã gửi; chọn "Tất cả" thì thấy cả phiếu đã gửi, không chọn được.
    expect(screen.queryByRole('link', { name: 'PDT-2026-000005' })).not.toBeInTheDocument()
    await user.click(screen.getByText('Tất cả (6)'))
    expect(within(await rowOf('PDT-2026-000005')).getByText('Đã gửi')).toBeInTheDocument()
    expect(await checkbox(5)).toBeDisabled()
    expect(screen.getByText(/Điều dưỡng A \(giả lập\)/)).toBeInTheDocument()
    // Khung giờ mặc định do máy chủ chọn (từ đầu ngày hôm nay đến hiện tại).
    expect(calls.find((c) => c.path === '/api/v1/emr/submissions')?.search).toBe('')
    expect(screen.getByRole('button', { name: /Gửi lên EMR/ })).toBeDisabled()
  })

  it('gửi phiếu đã chọn theo từng lô, báo kết quả từng phiếu rồi tải lại danh sách', async () => {
    const user = userEvent.setup()
    const { calls } = mockApi({
      ...baseRoutes(signer()),
      'GET /api/v1/emr/submissions': queue([item(1), item(2), item(3)], { maxBatch: 2 }),
      'POST /api/v1/emr/submissions': sent,
    })
    renderApp('/phieu-dong-thuan/gui-emr')

    const dialog = await selectAndOpen(user, ['PDT-2026-000001', 'PDT-2026-000002', 'PDT-2026-000003'])
    await user.click(within(dialog).getByRole('button', { name: /Gửi$/ }))
    expect(await within(dialog).findByText('Nhập tài khoản HIS.')).toBeInTheDocument()
    expect(within(dialog).getByText('Nhập mật khẩu HIS.')).toBeInTheDocument()
    expect(within(dialog).queryByLabelText('Mã PIN chứng thư số')).not.toBeInTheDocument()
    await fillHis(user, dialog)
    await user.click(within(dialog).getByRole('button', { name: /Gửi$/ }))

    expect(await within(dialog).findByText('Đã gửi 3/3 phiếu lên EMR (tài khoản HIS: Nhân viên HIS (giả lập)).')).toBeInTheDocument()
    expect(posts(calls).map((c) => c.body)).toEqual([
      { formIds: ['f-1', 'f-2'], hisUsername: 'nv.his', hisPassword: 'mat-khau-gia' },
      { formIds: ['f-3'], hisUsername: 'nv.his', hisPassword: 'mat-khau-gia' },
    ])
    expect(within(dialog).getAllByText('Đã gửi lên EMR.')).toHaveLength(3)
    // Gửi xong hết: chỉ còn nút Đóng; danh sách tải lại.
    expect(within(dialog).queryByRole('button', { name: /Gửi tiếp/ })).not.toBeInTheDocument()
    await waitFor(() => expect(calls.filter((c) => c.method === 'GET' && c.path === '/api/v1/emr/submissions').length).toBeGreaterThan(1))
    // Nút Đóng ở cuối hộp (nút × trên góc cũng có tên Đóng).
    await user.click(within(dialog).getByText('Đóng'))
    await waitFor(() => expect(screen.queryByText('Gửi 3 phiếu lên EMR')).not.toBeInTheDocument())
  })

  it('sai tài khoản HIS: báo dưới ô mật khẩu, chưa gửi phiếu nào', async () => {
    const user = userEvent.setup()
    mockApi({
      ...baseRoutes(signer()),
      'GET /api/v1/emr/submissions': queue([item(1)]),
      'POST /api/v1/emr/submissions': () =>
        problem(400, 'Dữ liệu không hợp lệ.', { errors: { hisPassword: ['Sai tài khoản hoặc mật khẩu HIS.'] } }),
    })
    renderApp('/phieu-dong-thuan/gui-emr')

    const dialog = await selectAndOpen(user, ['PDT-2026-000001'])
    await fillHis(user, dialog)
    await user.click(within(dialog).getByRole('button', { name: /Gửi$/ }))

    expect(await within(dialog).findByText('Sai tài khoản hoặc mật khẩu HIS.')).toBeInTheDocument()
    expect(within(dialog).queryByText(/Đã gửi .* phiếu lên EMR/)).not.toBeInTheDocument()
    expect(within(dialog).getByRole('button', { name: /Gửi$/ })).toBeEnabled()
  })

  it('ký số: sai mã PIN thì lô dừng, báo dưới ô PIN; sửa PIN rồi gửi tiếp các phiếu chưa gửi được', async () => {
    const user = userEvent.setup()
    let attempt = 0
    const { calls } = mockApi({
      ...baseRoutes(signer()),
      'GET /api/v1/emr/submissions': queue([item(1), item(2), item(3)], { digitalSigning: true }),
      'POST /api/v1/emr/submissions': (call) => {
        attempt += 1
        return attempt === 1
          ? json(
              result([{ formId: 'f-1', formNo: 'PDT-2026-000001', outcome: 'Failed', message: 'Sai mã PIN chứng thư số.' }], {
                stoppedReason: 'Sai mã PIN chứng thư số.',
                stoppedField: 'pin',
              }),
            )
          : sent(call)
      },
    })
    renderApp('/phieu-dong-thuan/gui-emr')

    const dialog = await selectAndOpen(user, ['PDT-2026-000001', 'PDT-2026-000002', 'PDT-2026-000003'])
    await fillHis(user, dialog)
    await user.type(within(dialog).getByLabelText('Số serial chứng thư số'), 'ABC123')
    await user.type(within(dialog).getByLabelText('Mã PIN chứng thư số'), '1111')
    await user.click(within(dialog).getByRole('button', { name: /Gửi$/ }))

    expect(await within(dialog).findByText('Dừng gửi: Sai mã PIN chứng thư số. Các phiếu còn lại chưa gửi.')).toBeInTheDocument()
    // Lỗi dưới ô PIN và kết quả của phiếu dừng.
    expect(within(dialog).getAllByText('Sai mã PIN chứng thư số.')).toHaveLength(2)
    expect(within(dialog).getByText('Đã gửi 0/3 phiếu lên EMR (tài khoản HIS: Nhân viên HIS (giả lập)).')).toBeInTheDocument()
    expect(posts(calls)[0].body).toEqual({
      formIds: ['f-1', 'f-2', 'f-3'],
      hisUsername: 'nv.his',
      hisPassword: 'mat-khau-gia',
      serial: 'ABC123',
      pin: '1111',
    })

    const pin = within(dialog).getByLabelText('Mã PIN chứng thư số')
    await user.clear(pin)
    await user.type(pin, '2222')
    await user.click(within(dialog).getByRole('button', { name: /Gửi tiếp 3 phiếu chưa gửi được/ }))

    expect(await within(dialog).findByText('Đã gửi 3/3 phiếu lên EMR (tài khoản HIS: Nhân viên HIS (giả lập)).')).toBeInTheDocument()
    expect(posts(calls)[1].body).toEqual({
      formIds: ['f-1', 'f-2', 'f-3'],
      hisUsername: 'nv.his',
      hisPassword: 'mat-khau-gia',
      serial: 'ABC123',
      pin: '2222',
    })
    expect(within(dialog).queryByText(/Dừng gửi/)).not.toBeInTheDocument()
  })

  it('phiếu đã gửi xong không gửi lại; gửi quá nhiều lô trong một phút thì nhắc chờ rồi gửi tiếp', async () => {
    const user = userEvent.setup()
    let attempt = 0
    const { calls } = mockApi({
      ...baseRoutes(signer()),
      'GET /api/v1/emr/submissions': queue([item(1), item(2)], { maxBatch: 1 }),
      'POST /api/v1/emr/submissions': (call) => {
        attempt += 1
        return attempt === 2 ? problem(429, 'Gửi quá nhiều yêu cầu.', { code: 'rate_limited' }) : sent(call)
      },
    })
    renderApp('/phieu-dong-thuan/gui-emr')

    const dialog = await selectAndOpen(user, ['PDT-2026-000001', 'PDT-2026-000002'])
    await fillHis(user, dialog)
    await user.click(within(dialog).getByRole('button', { name: /Gửi$/ }))

    expect(await within(dialog).findByText('Đã gửi nhiều lô trong thời gian ngắn. Chờ khoảng một phút rồi bấm gửi tiếp.')).toBeInTheDocument()
    expect(within(dialog).getByText('Đã gửi 1/2 phiếu lên EMR (tài khoản HIS: Nhân viên HIS (giả lập)).')).toBeInTheDocument()
    await user.click(within(dialog).getByRole('button', { name: /Gửi tiếp 1 phiếu chưa gửi được/ }))

    expect(await within(dialog).findByText('Đã gửi 2/2 phiếu lên EMR (tài khoản HIS: Nhân viên HIS (giả lập)).')).toBeInTheDocument()
    expect(posts(calls).map((c) => (c.body as { formIds: string[] }).formIds)).toEqual([['f-1'], ['f-2'], ['f-2']])
  })

  it('máy chủ chưa cấu hình gửi EMR: báo, không chọn, không gửi được', async () => {
    mockApi({ ...baseRoutes(signer()), 'GET /api/v1/emr/submissions': queue([item(1)], { enabled: false }) })
    renderApp('/phieu-dong-thuan/gui-emr')

    expect(await screen.findByText('Máy chủ chưa cấu hình gửi PDF lên EMR của HIS. Liên hệ phòng CNTT.')).toBeInTheDocument()
    expect(within(await rowOf('PDT-2026-000001')).queryByRole('checkbox')).not.toBeInTheDocument()
    expect(screen.getByRole('button', { name: /Gửi lên EMR/ })).toBeDisabled()
  })

  it('chọn khung giờ khác: gửi khung giờ lên máy chủ; khung giờ quá dài thì báo lỗi', async () => {
    const user = userEvent.setup()
    const { calls } = mockApi({
      ...baseRoutes(signer()),
      'GET /api/v1/emr/submissions': (call) =>
        call.search
          ? problem(400, 'Dữ liệu không hợp lệ.', { errors: { from: ['Khung giờ dài nhất 31 ngày.'] } })
          : json(queue([item(1)], { truncated: true, maxItems: 1 })),
    })
    renderApp('/phieu-dong-thuan/gui-emr')

    expect(await screen.findByText('Chỉ hiện 1 phiếu đầu tiên của khung giờ này. Thu hẹp khung giờ để xem hết.')).toBeInTheDocument()
    await user.click(screen.getByPlaceholderText('Hoàn tất từ'))
    await user.click(await screen.findByText('Hôm qua'))

    await waitFor(() => expect(calls.some((c) => c.path === '/api/v1/emr/submissions' && c.search.includes('from='))).toBe(true))
    const search = new URLSearchParams(calls.filter((c) => c.path === '/api/v1/emr/submissions').at(-1)!.search)
    expect(new Date(search.get('to')!).getTime() - new Date(search.get('from')!).getTime()).toBe(24 * 3600 * 1000)
    expect(await screen.findByText('Dữ liệu không hợp lệ. Khung giờ dài nhất 31 ngày.')).toBeInTheDocument()
  })
})

describe('Danh sách phiếu: nút Gửi EMR', () => {
  const listRoutes = { 'GET /api/v1/consent-forms': { items: [], page: 1, pageSize: 20, totalCount: 0, totalPages: 0 } }

  it('chỉ có khi máy chủ đã cấu hình gửi EMR và người dùng có quyền ký phiếu', async () => {
    const user = userEvent.setup()
    mockApi({
      ...baseRoutes(signer()),
      ...listRoutes,
      'GET /api/v1/features': { his: false, smartCa: false, patientSource: true, departmentsFromHis: false, emrSend: true },
      'GET /api/v1/emr/submissions': queue([]),
    })
    const { router } = renderApp('/phieu-dong-thuan')

    await user.click(await screen.findByRole('button', { name: /Gửi EMR/ }))
    await waitFor(() => expect(router.state.location.pathname).toBe('/phieu-dong-thuan/gui-emr'))
    expect(await screen.findByText('Không có phiếu chưa gửi trong khung giờ này.')).toBeInTheDocument()
  })

  it.each([
    ['máy chủ chưa cấu hình gửi EMR', signer, false],
    ['không có quyền ký phiếu', () => session({ permissions: [Permissions.ConsentsRead] }), true],
  ])('không có khi %s', async (_, account, emrSend) => {
    mockApi({
      ...baseRoutes(account()),
      ...listRoutes,
      'GET /api/v1/features': { his: false, smartCa: false, patientSource: true, departmentsFromHis: false, emrSend },
    })
    renderApp('/phieu-dong-thuan')
    expect(await screen.findByText('Chưa có phiếu nào.')).toBeInTheDocument()
    expect(screen.queryByRole('button', { name: /Gửi EMR/ })).not.toBeInTheDocument()
  })
})
