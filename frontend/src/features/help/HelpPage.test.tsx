import { screen, waitFor, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { describe, expect, it, vi } from 'vitest'
import { imageSizes } from 'virtual:user-guide'
import { Permissions } from '../../auth/permissions'
import { adminSession, baseRoutes, session } from '../../test/fixtures'
import { mockApi } from '../../test/mockApi'
import { renderApp } from '../../test/renderApp'

// Quyết định 79: trang Hỗ trợ đọc hướng dẫn sử dụng đi kèm giao diện (docs/huong-dan-su-dung.md). Quyết định 122: chỉ phần, mục
// của tính năng tài khoản được cấp quyền; quản trị (toàn quyền) đọc được cả hướng dẫn.
const toc = () => screen.getByRole('navigation', { name: 'Mục lục hướng dẫn' })

describe('Trang Hỗ trợ', () => {
  it('mở phần giới thiệu và mục lục các phần; liên kết trong hướng dẫn mở đúng phần ngay trong trang', { timeout: 20_000 }, async () => {
    mockApi(baseRoutes(adminSession()))
    const user = userEvent.setup()
    const { router } = renderApp('/ho-tro')

    expect(await screen.findByRole('heading', { name: 'Hỗ trợ' })).toBeInTheDocument()
    expect(within(toc()).getByRole('link', { name: 'Giới thiệu, mục lục' })).toHaveAttribute('aria-current', 'page')
    expect(within(toc()).getByRole('link', { name: '8. Quản trị hệ thống' })).toHaveAttribute('href', '/ho-tro?muc=8')
    expect(within(toc()).getByRole('link', { name: '15. Chấm công' })).toHaveAttribute('href', '/ho-tro?muc=15')
    expect(within(toc()).getByRole('link', { name: '18. Gửi mẫu cận lâm sàng' })).toHaveAttribute('href', '/ho-tro?muc=18')
    expect(within(toc()).getByRole('link', { name: '20. Câu hỏi thường gặp' })).toHaveAttribute('href', '/ho-tro?muc=20')
    const article = screen.getByRole('article')
    expect(within(article).getByRole('heading', { name: 'Hướng dẫn sử dụng — BTH-DOP' })).toBeInTheDocument()
    expect(within(article).getByRole('heading', { name: 'Mục lục' })).toBeInTheDocument()
    // Phần giới thiệu không có phần trước.
    const pager = screen.getByRole('navigation', { name: 'Phần trước, phần sau' })
    expect(within(pager).getAllByRole('link')).toHaveLength(1)

    // Mục lục trong hướng dẫn dùng mốc (#phan-chung): mở phần 1 trong trang Hỗ trợ, không rời phần mềm.
    await user.click(within(article).getByRole('link', { name: 'Phần chung (mọi người)' }))
    expect(router.state.location.pathname).toBe('/ho-tro')
    expect(router.state.location.search).toBe('?muc=phan-chung')
    expect(await screen.findByRole('heading', { name: '1. Phần chung (mọi người)' })).toBeInTheDocument()
    expect(within(toc()).getByRole('link', { name: '1. Phần chung (mọi người)' })).toHaveAttribute('aria-current', 'page')
    expect(within(toc()).getByRole('link', { name: '1.1. Đăng nhập' })).toHaveAttribute('href', '/ho-tro?muc=1.1')
  })

  it('mở thẳng một mục (địa chỉ có số mục): hiện cả phần, đánh dấu mục; ảnh có sẵn kích thước, bấm để xem lớn', { timeout: 20_000 }, async () => {
    mockApi(baseRoutes(adminSession()))
    renderApp('/ho-tro?muc=8.8')

    const heading = await screen.findByRole('heading', { name: '8.8. Truy cập từ ngoài bệnh viện' })
    expect(heading).toHaveAttribute('id', 'muc-8-8')
    expect(screen.getByRole('heading', { name: '8.1. Người dùng' })).toBeInTheDocument()
    expect(within(toc()).getByRole('link', { name: '8. Quản trị hệ thống' })).toHaveAttribute('aria-current', 'page')
    expect(within(toc()).getByRole('link', { name: '8.8. Truy cập từ ngoài bệnh viện' })).toHaveAttribute('aria-current', 'location')
    expect(within(toc()).queryByRole('link', { name: '9.1. Lập và gửi báo cáo của khoa (điều dưỡng)' })).not.toBeInTheDocument()

    // Ảnh là file tĩnh đi kèm giao diện; rộng theo thẻ img, cao theo tỉ lệ thật của ảnh.
    const [width, height] = imageSizes['ta-01-cau-hinh-truy-cap.png']
    const image = screen.getByRole('img', { name: 'Thẻ Truy cập từ ngoài bệnh viện' })
    expect(image).toHaveAttribute('src', '/huong-dan-su-dung/ta-01-cau-hinh-truy-cap.png')
    expect(image).toHaveAttribute('width', '440')
    expect(image).toHaveAttribute('height', String(Math.round((440 * height) / width)))
    expect(screen.getByRole('button', { name: 'Thẻ Truy cập từ ngoài bệnh viện' })).toBeInTheDocument()

    const pager = screen.getByRole('navigation', { name: 'Phần trước, phần sau' })
    expect(within(pager).getByRole('link', { name: /Phần trước\s*7\. Kiểm tra/ })).toHaveAttribute('href', '/ho-tro?muc=7')
    expect(within(pager).getByRole('link', { name: /Phần sau\s*9\. Báo cáo điều dưỡng hằng ngày/ })).toHaveAttribute('href', '/ho-tro?muc=9')
  })

  it('tìm không cần gõ dấu: thay mục lục bằng các mục khớp kèm đoạn trích; bấm kết quả mở đúng mục', { timeout: 20_000 }, async () => {
    mockApi(baseRoutes(adminSession()))
    const user = userEvent.setup()
    const { router } = renderApp('/ho-tro')
    const search = await screen.findByRole('textbox', { name: 'Tìm trong hướng dẫn' })

    await user.type(search, 'nghi phep nam')
    const results = await screen.findByRole('navigation', { name: 'Kết quả tìm trong hướng dẫn' })
    expect(screen.queryByRole('navigation', { name: 'Mục lục hướng dẫn' })).not.toBeInTheDocument()
    await user.click(within(results).getByRole('link', { name: /^14\. Nghỉ phép năm/ }))
    expect(router.state.location.search).toBe('?muc=14')
    expect(await screen.findByRole('heading', { name: '14. Nghỉ phép năm' })).toBeInTheDocument()

    // Từ nằm trong nội dung (không có trong tiêu đề): có đoạn trích quanh chỗ khớp.
    await user.clear(search)
    await user.type(search, 'vneid')
    const vneidHit = within(await screen.findByRole('navigation', { name: 'Kết quả tìm trong hướng dẫn' })).getAllByRole('link')[0]
    expect(vneidHit.textContent).toMatch(/VNeID/)

    await user.clear(search)
    await user.type(search, 'khongcotunaytronghuongdan')
    expect(await screen.findByText(/Không thấy mục nào có các từ này/)).toBeInTheDocument()

    await user.clear(search)
    expect(await screen.findByRole('navigation', { name: 'Mục lục hướng dẫn' })).toBeInTheDocument()
  })

  it('tìm "chep thong tin" ra ngay mục hướng dẫn Chép thông tin, có đủ ba hình (quyết định 198)', { timeout: 20_000 }, async () => {
    mockApi(baseRoutes(session({ permissions: [Permissions.ConsentsRead] })))
    const user = userEvent.setup()
    const { router } = renderApp('/ho-tro')

    await user.type(await screen.findByRole('textbox', { name: 'Tìm trong hướng dẫn' }), 'chep thong tin')
    const results = await screen.findByRole('navigation', { name: 'Kết quả tìm trong hướng dẫn' })
    const first = within(results).getAllByRole('link')[0]
    expect(first).toHaveTextContent(/^2\.16\. Chép thông tin sang phần mềm khác/)
    await user.click(first)
    expect(router.state.location.search).toBe('?muc=2.16')

    expect(await screen.findByRole('heading', { name: '2.16. Chép thông tin sang phần mềm khác' })).toHaveAttribute('id', 'muc-2-16')
    for (const name of ['Danh sách phiếu và khung Chép thông tin', 'Cửa sổ nhỏ nổi trên màn hình tiếp nhận', 'Hộp Phím tắt của khung chép']) {
      expect(screen.getByRole('img', { name })).toHaveAttribute('height')
    }
  })

  it('bấm lại mục đang mở thì cuộn về đầu mục; mở tiêu đề con thì mục lục vẫn tô mục chứa nó (quyết định 198)', { timeout: 20_000 }, async () => {
    mockApi(baseRoutes(session()))
    const user = userEvent.setup()
    // Trình duyệt giả của test không có scrollIntoView.
    const scrolled: string[] = []
    const scrollIntoView = vi.fn(function (this: Element) {
      scrolled.push(this.id)
    })
    Object.defineProperty(Element.prototype, 'scrollIntoView', { configurable: true, value: scrollIntoView })
    try {
      const { router } = renderApp('/ho-tro?muc=2.16')
      await screen.findByRole('heading', { name: '2.16. Chép thông tin sang phần mềm khác' })
      await waitFor(() => expect(scrolled).toContain('muc-2-16'))

      scrolled.length = 0
      await user.click(within(toc()).getByRole('link', { name: '2.16. Chép thông tin sang phần mềm khác' }))
      expect(router.state.location.search).toBe('?muc=2.16')
      await waitFor(() => expect(scrolled).toEqual(['muc-2-16']))

      await router.navigate('/ho-tro?muc=muc-de-khong-nham-nguoi-benh')
      await waitFor(() => expect(scrolled).toEqual(['muc-2-16', 'muc-de-khong-nham-nguoi-benh']))
      expect(within(toc()).getByRole('link', { name: '2.16. Chép thông tin sang phần mềm khác' })).toHaveAttribute('aria-current', 'location')
      expect(within(toc()).getByRole('link', { name: '2.15. Phiếu người bệnh tự làm tại kiosk' })).not.toHaveAttribute('aria-current')
    } finally {
      Reflect.deleteProperty(Element.prototype, 'scrollIntoView')
    }
  })

  it('chỉ hiện phần, mục hướng dẫn của tính năng được cấp quyền; mở mục của tính năng khác thì báo chưa được cấp quyền (quyết định 122)', { timeout: 20_000 }, async () => {
    // Bác sĩ: người bệnh, phiếu đồng thuận, xem mẫu phiếu; không có quyền quản trị, chấm công, nghỉ phép.
    mockApi(baseRoutes(session()))
    const user = userEvent.setup()
    const { router } = renderApp('/ho-tro?muc=8.5')

    expect(await screen.findByText('Bạn chưa được cấp quyền xem mục “8.5”')).toBeInTheDocument()
    expect(screen.queryByText(/Không thấy mục/)).not.toBeInTheDocument()
    expect(screen.queryByRole('heading', { name: /^8\.5\./ })).not.toBeInTheDocument()
    expect(within(toc()).getByRole('link', { name: 'Giới thiệu, mục lục' })).toHaveAttribute('aria-current', 'page')

    // Mục lục cột trái: chỉ các phần được đọc.
    const sections = [
      '1. Phần chung (mọi người)',
      '2. Tiếp đón, Điều dưỡng, Bác sĩ',
      '3. Người bệnh',
      '4. Trưởng khoa',
      '5. Quản lý mẫu phiếu',
      '10. Kiểm thử tính năng mới',
      '16. Phòng họp',
      '20. Câu hỏi thường gặp',
    ]
    const numberedLinks = within(toc())
      .getAllByRole('link')
      .map((link) => link.textContent ?? '')
      .filter((name) => /^\d+\. /.test(name))
    expect(numberedLinks).toEqual(sections)
    for (const name of ['8. Quản trị hệ thống', '14. Nghỉ phép năm', '15. Chấm công', '18. Gửi mẫu cận lâm sàng']) {
      expect(within(toc()).queryByRole('link', { name }), name).not.toBeInTheDocument()
    }

    // Mục lục trong hướng dẫn: bỏ dòng của phần không được đọc, các dòng còn lại giữ đúng số phần.
    const article = screen.getByRole('article')
    expect(within(article).queryByRole('link', { name: 'Quản trị hệ thống' })).not.toBeInTheDocument()
    const testing = within(article).getByRole('link', { name: 'Kiểm thử tính năng mới' }).closest('li')!
    expect(testing).toHaveAttribute('value', '10')

    // Phần được đọc: mục quản lý (Phân công kiểm thử) bị bỏ, mục của người được phân công còn.
    await user.click(within(toc()).getByRole('link', { name: '10. Kiểm thử tính năng mới' }))
    expect(router.state.location.search).toBe('?muc=10')
    expect(await screen.findByRole('heading', { name: '10. Kiểm thử tính năng mới' })).toBeInTheDocument()
    expect(screen.queryByRole('heading', { name: /^10\.1\./ })).not.toBeInTheDocument()
    expect(screen.getByRole('heading', { name: /^10\.2\./ })).toBeInTheDocument()

    // Phần trước, phần sau: phần được đọc liền kề (không phải phần 9, 11 của cả hướng dẫn).
    const pager = screen.getByRole('navigation', { name: 'Phần trước, phần sau' })
    expect(within(pager).getByRole('link', { name: /Phần trước\s*5\. Quản lý mẫu phiếu/ })).toHaveAttribute('href', '/ho-tro?muc=5')
    expect(within(pager).getByRole('link', { name: /Phần sau\s*16\. Phòng họp/ })).toHaveAttribute('href', '/ho-tro?muc=16')

    // Tìm kiếm chỉ trong phần, mục được đọc.
    await user.type(screen.getByRole('textbox', { name: 'Tìm trong hướng dẫn' }), 'cham cong')
    await waitFor(() => expect(screen.queryByRole('navigation', { name: 'Mục lục hướng dẫn' })).not.toBeInTheDocument())
    expect(screen.queryByRole('link', { name: /^15\./ })).not.toBeInTheDocument()
  })

  it('tài khoản chưa được gán vai trò công việc: vẫn đọc phần chung và câu hỏi thường gặp (trang Tổng quan, Tài khoản của tôi)', async () => {
    // Chỉ có quyền truy cập từ ngoài bệnh viện: không dùng tính năng nào, vẫn mở được Tổng quan, Tài khoản của tôi, Hỗ trợ.
    mockApi(baseRoutes(session({ permissions: [Permissions.AccessRemote] })))
    renderApp('/ho-tro?muc=1.10')

    expect(await screen.findByRole('heading', { name: '1.10. Dùng phần mềm từ ngoài bệnh viện' })).toBeInTheDocument()
    const numberedLinks = within(toc())
      .getAllByRole('link')
      .map((link) => link.textContent ?? '')
      .filter((name) => /^\d+\. /.test(name))
    expect(numberedLinks).toEqual(['1. Phần chung (mọi người)', '20. Câu hỏi thường gặp'])
    expect(within(toc()).getByRole('link', { name: '1.5. Tài khoản của tôi và chữ ký mẫu' })).toHaveAttribute('href', '/ho-tro?muc=1.5')
  })

  it('mục không có trong hướng dẫn (đã đổi số mục): báo rõ, hiện phần giới thiệu', async () => {
    mockApi(baseRoutes(session()))
    renderApp('/ho-tro?muc=99.9')

    expect(await screen.findByText('Không thấy mục “99.9” trong hướng dẫn')).toBeInTheDocument()
    expect(within(toc()).getByRole('link', { name: 'Giới thiệu, mục lục' })).toHaveAttribute('aria-current', 'page')
  })
})
