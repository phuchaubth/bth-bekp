import { act, fireEvent, screen, waitFor, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'
import type { ActiveAnnouncement, Announcement, AnnouncementBlock } from '../../api/announcements'
import { Permissions } from '../../auth/permissions'
import { adminSession, baseRoutes, session } from '../../test/fixtures'
import { mockApi, noContent, problem } from '../../test/mockApi'
import { renderApp } from '../../test/renderApp'
import { readBlocks, writeBlocks } from './editorContent'
import { prepareImage } from './imageFile'
import { RELEASE_NOTES } from './releaseNotes'

// Dữ liệu giả lập cho test.
const active = (overrides: Partial<ActiveAnnouncement> = {}): ActiveAnnouncement => ({
  id: 'a-1',
  kind: 'General',
  title: 'Lịch trực Tết (giả lập)',
  icon: '🎉',
  theme: 'red',
  blocks: [{ type: 'Paragraph', runs: [{ text: 'Chúc ' }, { text: 'mừng năm mới', bold: true, color: 'Red' }] }],
  publishedAtUtc: '2026-12-25T01:00:00Z',
  ...overrides,
})

const saved = (overrides: Partial<Announcement> = {}): Announcement => ({
  ...active(),
  status: 'Draft',
  startsAtUtc: '2026-12-25T01:00:00Z',
  endsAtUtc: '2027-01-01T01:00:00Z',
  releaseThrough: null,
  createdBy: 'Quản trị Demo',
  createdAtUtc: '2026-12-25T01:00:00Z',
  publishedBy: null,
  publishedAtUtc: null,
  readCount: 0,
  ...overrides,
})

const root = (html: string) => {
  const div = document.createElement('div')
  div.innerHTML = html
  return div
}

beforeEach(() => {
  // jsdom không có lệnh soạn thảo.
  document.execCommand = vi.fn(() => true)
  document.queryCommandValue = vi.fn(() => '')
  document.queryCommandState = vi.fn(() => false)
})
afterEach(() => {
  document.querySelectorAll('[data-critical-pending], .copy-next').forEach((e) => e.remove())
})

describe('Hộp thông báo', () => {
  const routes = (items: ActiveAnnouncement[]) => ({
    ...baseRoutes(session()),
    'GET /api/v1/announcements/active': items,
    'POST /api/v1/announcements/a-1/read': () => noContent(),
    'POST /api/v1/announcements/a-2/read': () => noContent(),
  })

  it('hiện từng thông báo; Đã hiểu thì ghi nhận, Để sau thì chỉ đóng', async () => {
    const { calls } = mockApi(routes([active(), active({ id: 'a-2', title: 'Tin thứ hai' })]))
    renderApp('/')
    const dialog = await screen.findByRole('dialog', { name: 'Lịch trực Tết (giả lập)' })
    expect(within(dialog).getByText('mừng năm mới')).toHaveStyle({ fontWeight: 700, color: '#c41d1d' })
    expect(within(dialog).getByText('Còn 1 thông báo nữa')).toBeInTheDocument()
    fireEvent.click(within(dialog).getByRole('button', { name: 'Đã hiểu' }))
    expect(await screen.findByText('Tin thứ hai')).toBeInTheDocument()
    fireEvent.click(screen.getByRole('button', { name: 'Để sau' }))
    await waitFor(() => expect(screen.queryByText('Tin thứ hai')).not.toBeInTheDocument())
    expect(calls.filter((c) => c.method === 'POST' && c.path.endsWith('/read')).map((c) => c.path)).toEqual(['/api/v1/announcements/a-1/read'])
  })

  it('chờ khi có kết quả nguy cấp, đang hiện thì nhường chỗ', async () => {
    const band = document.createElement('div')
    band.setAttribute('data-critical-pending', '')
    document.body.append(band)
    const { calls } = mockApi(routes([active()]))
    renderApp('/')
    await waitFor(() => expect(calls.some((c) => c.path === '/api/v1/announcements/active')).toBe(true))
    await act(() => new Promise((r) => setTimeout(r, 200)))
    expect(screen.queryByRole('dialog')).not.toBeInTheDocument()
    band.remove()
    expect(await screen.findByRole('dialog')).toBeInTheDocument()
  })

  it.each([
    { at: 'đang gõ', use: () => fireEvent.keyDown(document.body, { key: 'Enter' }), copying: false, early: 0, late: 15_001 },
    { at: 'đang bấm chuột chép thông tin phiếu', use: () => fireEvent.pointerDown(document.body), copying: true, early: 15_001, late: 60_001 },
    { at: 'vừa từ phần mềm khác quay lại khung chép', use: () => fireEvent.focus(window), copying: true, early: 15_001, late: 60_001 },
    { at: 'đang dán ở phần mềm khác', use: () => vi.spyOn(document, 'hasFocus').mockReturnValueOnce(false), copying: true, early: 0, late: 0 },
  ])('thông báo tới lúc $at thì chờ rảnh tay mới hiện', async ({ use, copying, early, late }) => {
    let arrive!: () => void
    const arrived = new Promise<void>((resolve) => {
      arrive = resolve
    })
    const { calls } = mockApi({
      ...routes([]),
      'GET /api/v1/announcements/active': async () => {
        await arrived
        return [active()]
      },
    })
    if (copying) {
      document.body.append(Object.assign(document.createElement('button'), { className: 'copy-next' }))
    }
    renderApp('/')
    await waitFor(() => expect(calls.some((c) => c.path === '/api/v1/announcements/active')).toBe(true))
    use()
    const now = performance.now.bind(performance)
    let later = early
    vi.spyOn(performance, 'now').mockImplementation(() => now() + later)
    await act(async () => arrive())
    await act(() => new Promise((r) => setTimeout(r, 200)))
    expect(screen.queryByRole('dialog')).not.toBeInTheDocument()

    later = late
    expect(await screen.findByRole('dialog', { name: 'Lịch trực Tết (giả lập)' })).toBeInTheDocument()
  })

  it('tài khoản đơn vị gửi mẫu không hỏi thông báo', async () => {
    const { calls } = mockApi({ ...routes([active()]), ...baseRoutes(session({ permissions: [Permissions.SamplesRegister] })) })
    renderApp('/tai-khoan')
    await screen.findAllByText('Bác sĩ Demo')
    expect(calls.some((c) => c.path.startsWith('/api/v1/announcements'))).toBe(false)
  })
})

describe('Khung soạn: chữ và kiểu có cấu trúc', () => {
  it('đọc đậm, màu, cỡ, canh giữa, gạch đầu dòng, hình, dòng trống', () => {
    const blocks = readBlocks(
      root(
        '<p>Xin <b>chào</b></p><p><br></p><h3 style="text-align:center"><span style="color: rgb(9, 88, 217)">Mới</span></h3>' +
          '<ul><li>một</li><li><span style="font-size: x-large; font-style: italic">hai</span></li></ul>' +
          '<p style="text-align:center"><img data-image-id="i-1" data-width="Medium"></p><div>cuối<br></div><p><br></p>',
      ),
    )
    expect(blocks).toEqual([
      { type: 'Paragraph', align: 'Left', runs: [{ text: 'Xin ' }, { text: 'chào', bold: true }] },
      { type: 'Paragraph', align: 'Left', runs: [] },
      { type: 'Heading', align: 'Center', runs: [{ text: 'Mới', color: 'Blue' }] },
      { type: 'Bullet', align: 'Left', runs: [{ text: 'một' }] },
      { type: 'Bullet', align: 'Left', runs: [{ text: 'hai', italic: true, size: 'Large' }] },
      { type: 'Image', align: 'Center', imageId: 'i-1', width: 'Medium' },
      { type: 'Paragraph', align: 'Left', runs: [{ text: 'cuối' }] },
    ])
  })

  it('bỏ mã, liên kết, hình ngoài và kiểu lạ', () => {
    expect(
      readBlocks(
        root('<script>x()</script><style>p{}</style><a href="javascript:x()">chữ</a><img src="http://example.test/x.png"><span style="color:#123456">khác</span>'),
      ),
    ).toEqual([{ type: 'Paragraph', align: 'Left', runs: [{ text: 'chữkhác' }] }])
  })

  it('ghi vào khung rồi đọc lại thì không đổi; chữ giống mã HTML vẫn là chữ', () => {
    const blocks: AnnouncementBlock[] = [
      { type: 'Heading', align: 'Center', runs: [{ text: '<b onclick=x>', bold: true, underline: true, color: 'Pink', size: 'Huge' }] },
      { type: 'Paragraph', align: 'Left', runs: [] },
      { type: 'Bullet', align: 'Left', runs: [{ text: 'a' }] },
      { type: 'Bullet', align: 'Left', runs: [{ text: 'b' }] },
      { type: 'Image', align: 'Left', imageId: 'i-9', width: 'Small' },
    ]
    const div = document.createElement('div')
    writeBlocks(div, blocks)
    expect(div.querySelector('b')).toBeNull()
    expect(readBlocks(div)).toEqual(blocks)
  })

  it('chỉ nhận file hình', async () => {
    await expect(prepareImage(new File(['x'], 'a.svg', { type: 'image/svg+xml' }))).rejects.toThrow('PNG, JPG')
    await expect(prepareImage(new File(['x'], 'a.png', { type: 'image/png' }))).resolves.toMatch(/^data:image\/png;base64,/)
  })
})

describe('Trang Thông báo hệ thống', () => {
  it('soạn sẵn thông báo cập nhật, lưu và đăng', async () => {
    const { calls } = mockApi({
      ...baseRoutes(adminSession()),
      'GET /api/v1/announcements': [saved({ id: 'old', kind: 'Update', status: 'Expired', publishedAtUtc: '2026-12-01T00:00:00Z', releaseThrough: RELEASE_NOTES[1].id })],
      'POST /api/v1/announcements': saved({ id: 'new' }),
      'POST /api/v1/announcements/new/publish': saved({ id: 'new', status: 'Showing' }),
    })
    renderApp('/quan-tri/thong-bao')
    expect(await screen.findByText(/Có 1 nội dung cập nhật chưa thông báo/)).toBeInTheDocument()
    await userEvent.click(screen.getByRole('button', { name: /Tạo thông báo cập nhật/ }))
    const preview = await screen.findByRole('region', { name: 'Xem trước' })
    expect(within(preview).getByText(new RegExp(RELEASE_NOTES[0].title))).toBeInTheDocument()
    await userEvent.click(screen.getByRole('button', { name: 'Lưu và đăng' }))
    await userEvent.click(await screen.findByRole('button', { name: 'Đăng' }))
    await waitFor(() => expect(calls.some((c) => c.path === '/api/v1/announcements/new/publish')).toBe(true))
    expect(calls.find((c) => c.method === 'POST' && c.path === '/api/v1/announcements')?.body).toMatchObject({
      kind: 'Update',
      releaseThrough: RELEASE_NOTES[0].id,
      theme: 'blue',
    })
  })

  it('soạn thông báo khác: gõ nội dung thấy ngay ở phần xem trước; thiếu nội dung thì báo', async () => {
    const { calls } = mockApi({ ...baseRoutes(adminSession()), 'GET /api/v1/announcements': [], 'POST /api/v1/announcements': saved() })
    renderApp('/quan-tri/thong-bao')
    await userEvent.click(await screen.findByRole('button', { name: /Soạn thông báo/ }))
    await userEvent.click(await screen.findByRole('button', { name: 'Lưu nháp' }))
    expect(await screen.findByText('Nhập nội dung thông báo.')).toBeInTheDocument()
    expect(await screen.findByText('Nhập tiêu đề thông báo.')).toBeInTheDocument()

    fireEvent.change(screen.getByLabelText('Tiêu đề'), { target: { value: 'Họp giao ban' } })
    const editor = screen.getByRole('textbox', { name: 'Nội dung thông báo' })
    editor.innerHTML = '<p>Lúc <b>7 giờ</b></p>'
    fireEvent.input(editor)
    expect(within(screen.getByRole('region', { name: 'Xem trước' })).getByText('7 giờ')).toHaveStyle({ fontWeight: 700 })
    await userEvent.click(screen.getByRole('button', { name: 'Lưu nháp' }))
    await waitFor(() =>
      expect(calls.find((c) => c.method === 'POST' && c.path === '/api/v1/announcements')?.body).toMatchObject({
        kind: 'General',
        title: 'Họp giao ban',
        blocks: [{ type: 'Paragraph', runs: [{ text: 'Lúc ' }, { text: '7 giờ', bold: true }] }],
      }),
    )
  })

  it('sửa thông báo đang hiện, chọn hiện lại; đăng lỗi rồi bấm lại không tạo bản thứ hai', async () => {
    let attempts = 0
    const { calls } = mockApi({
      ...baseRoutes(adminSession()),
      'GET /api/v1/announcements': [saved({ status: 'Showing', publishedAtUtc: '2026-12-25T01:00:00Z', publishedBy: 'Quản trị Demo', readCount: 12 })],
      'PUT /api/v1/announcements/a-1': saved(),
      'POST /api/v1/announcements': saved({ id: 'n-1' }),
      'PUT /api/v1/announcements/n-1': saved({ id: 'n-1' }),
      'POST /api/v1/announcements/n-1/publish': () => (attempts++ === 0 ? problem(500, 'Lỗi máy chủ.') : saved({ id: 'n-1' })),
    })
    renderApp('/quan-tri/thong-bao')
    expect(await screen.findByText('12 người')).toBeInTheDocument()
    await userEvent.click(screen.getByRole('button', { name: 'Xem, sửa' }))
    await userEvent.click(await screen.findByRole('checkbox', { name: /Hiện lại cho cả/ }))
    await userEvent.click(screen.getByRole('button', { name: 'Lưu thay đổi' }))
    await waitFor(() => expect(calls.find((c) => c.method === 'PUT')?.body).toMatchObject({ showAgain: true }))
    await waitFor(() => expect(screen.queryByRole('button', { name: 'Lưu thay đổi' })).not.toBeInTheDocument())

    await userEvent.click(screen.getByRole('button', { name: /Tạo thông báo cập nhật/ }))
    for (let i = 0; i < 2; i++) {
      await userEvent.click(await screen.findByRole('button', { name: /Lưu và đăng/ }))
      const confirm = await screen.findAllByRole('button', { name: 'Đăng' })
      await userEvent.click(confirm[confirm.length - 1])
      await waitFor(() => expect(attempts).toBe(i + 1))
    }
    expect(calls.filter((c) => c.method === 'POST' && c.path === '/api/v1/announcements')).toHaveLength(1)
  }, 15_000)

  it('không có quyền thì không có menu', async () => {
    mockApi(baseRoutes(session()))
    renderApp('/quan-tri/thong-bao')
    await screen.findAllByText('Bác sĩ Demo')
    expect(screen.queryByRole('button', { name: /Soạn thông báo/ })).not.toBeInTheDocument()
  })
})
