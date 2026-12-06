import { screen, waitFor, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { describe, expect, it } from 'vitest'
import type { RemoteAccessRequestItem, RemoteAccessRequestList, SystemSettings } from '../../../api/settings'
import { adminSession, baseRoutes } from '../../../test/fixtures'
import { json, mockApi, problem } from '../../../test/mockApi'
import { renderApp } from '../../../test/renderApp'

// Quyết định 92: yêu cầu dùng từ ngoài mạng bệnh viện. Địa chỉ là ví dụ trong dải dành cho tài liệu (RFC 5737).
const systemSettings: SystemSettings = {
  hospital: { parentAgency: 'SỞ Y TẾ [TỈNH/THÀNH PHỐ]', name: 'BỆNH VIỆN [TÊN BỆNH VIỆN]', place: '[Địa danh]', updatedAtUtc: null },
  hisEnabled: false,
  logo: null,
  smartCaEnabled: false,
  exportMaxRows: 100000,
  retentionPolicy: 'Theo thời hạn lưu trữ hồ sơ bệnh án; hệ thống không tự động xóa phiếu.',
  signatureFrame: null,
}

const item = (over: Partial<RemoteAccessRequestItem>): RemoteAccessRequestItem => ({
  id: 'r1',
  requesterName: 'Điều dưỡng Demo (dieuduong.demo)',
  ipAddress: '203.0.113.7',
  reason: 'Trực từ xa tối nay',
  requestedAtUtc: '2026-12-07T01:00:00Z',
  status: 'Pending',
  decidedByName: null,
  decidedAtUtc: null,
  decisionNote: null,
  validUntilUtc: null,
  ...over,
})

const section = (name: string) => screen.findByRole('region', { name })

describe('Cấu hình hệ thống: Yêu cầu dùng từ ngoài bệnh viện (quyết định 92)', () => {
  it('quản trị thấy yêu cầu chờ duyệt kèm địa chỉ máy, duyệt với thời hạn đã chọn', { timeout: 20_000 }, async () => {
    let list: RemoteAccessRequestList = { pending: [item({})], active: [], history: [] }
    const { calls } = mockApi({
      ...baseRoutes(adminSession()),
      'GET /api/v1/settings': systemSettings,
      'GET /api/v1/settings/remote-access-requests/pending-count': () => json({ count: list.pending.length }),
      'GET /api/v1/settings/remote-access-requests': () => json(list),
      'POST /api/v1/settings/remote-access-requests/r1/approve': () => {
        const approved = item({ status: 'Approved', decidedByName: 'Quản trị Demo (admin)', validUntilUtc: '2026-12-07T09:00:00Z' })
        list = { pending: [], active: [approved], history: [] }
        return json(approved)
      },
    })
    renderApp('/quan-tri/cau-hinh')
    const user = userEvent.setup()

    const pending = await section('Yêu cầu chờ duyệt')
    expect(await within(pending).findByText('Điều dưỡng Demo (dieuduong.demo)')).toBeInTheDocument()
    expect(within(pending).getByText('Địa chỉ máy: 203.0.113.7')).toBeInTheDocument()
    expect(within(pending).getByText('Trực từ xa tối nay')).toBeInTheDocument()
    expect(screen.getByText('1 chờ duyệt')).toBeInTheDocument()

    await user.click(within(pending).getByRole('button', { name: 'Duyệt' }))
    const dialog = await screen.findByRole('dialog')
    await user.click(within(dialog).getByRole('combobox', { name: 'Cho dùng trong' }))
    await user.click(await screen.findByText('8 giờ'))
    await user.click(within(dialog).getByRole('button', { name: 'Duyệt' }))

    await waitFor(() => expect(calls.find((c) => c.method === 'POST' && c.path.endsWith('/r1/approve'))?.body).toEqual({ hours: 8 }))
    const active = await section('Đang được dùng từ ngoài')
    expect(within(active).getByText('Quản trị Demo (admin)')).toBeInTheDocument()
    expect(within(active).getByRole('button', { name: 'Thu hồi' })).toBeInTheDocument()
    expect(await within(await section('Yêu cầu chờ duyệt')).findByText('Không có yêu cầu chờ duyệt.')).toBeInTheDocument()
  })

  it('không duyệt kèm ghi chú; thu hồi quyền đang dùng; lỗi máy chủ hiện trong hộp thoại', { timeout: 20_000 }, async () => {
    const active = item({ id: 'r2', status: 'Approved', decidedByName: 'Quản trị Demo (admin)', validUntilUtc: '2026-12-08T01:00:00Z' })
    const { calls } = mockApi({
      ...baseRoutes(adminSession()),
      'GET /api/v1/settings': systemSettings,
      'GET /api/v1/settings/remote-access-requests': { pending: [item({})], active: [active], history: [] } satisfies RemoteAccessRequestList,
      'POST /api/v1/settings/remote-access-requests/r1/reject': () => json(item({ status: 'Rejected' })),
      'POST /api/v1/settings/remote-access-requests/r2/revoke': () =>
        problem(409, 'Yêu cầu này đã được xử lý hoặc đã hết hạn. Tải lại danh sách.', { code: 'remote_access.already_decided' }),
    })
    renderApp('/quan-tri/cau-hinh')
    const user = userEvent.setup()

    await user.click(await within(await section('Yêu cầu chờ duyệt')).findByRole('button', { name: 'Không duyệt' }))
    const reject = await screen.findByRole('dialog')
    await user.type(within(reject).getByRole('textbox', { name: 'Ghi chú' }), 'Chưa rõ lý do')
    await user.click(within(reject).getByRole('button', { name: 'Không duyệt' }))
    await waitFor(() => expect(calls.find((c) => c.path.endsWith('/r1/reject'))?.body).toEqual({ note: 'Chưa rõ lý do' }))
    await waitFor(() => expect(screen.queryByRole('dialog')).not.toBeInTheDocument())

    await user.click(within(await section('Đang được dùng từ ngoài')).getByRole('button', { name: 'Thu hồi' }))
    const revoke = await screen.findByRole('dialog')
    await user.click(within(revoke).getByRole('button', { name: 'Thu hồi' }))
    expect(await within(revoke).findByText('Yêu cầu này đã được xử lý hoặc đã hết hạn. Tải lại danh sách.')).toBeInTheDocument()
    expect(calls.find((c) => c.path.endsWith('/r2/revoke'))?.body).toEqual({ note: null })
  })
})
