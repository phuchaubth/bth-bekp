import { isValidElement } from 'react'
import { Navigate } from 'react-router'
import { describe, expect, it } from 'vitest'
import { markdown } from 'virtual:user-guide'
import { appRoutes } from '../../app/routes'
import { Permissions } from '../../auth/permissions'
import { locate, parseGuide } from './guideParser'
import { permittedGuide } from './helpAccess'
import { DEFAULT_HELP_TOPIC, HELP_TOPICS, SAMPLE_HELP_SECTION, helpTopicFor, sampleUnitHelpTopicFor } from '../../test/pageHelpTopics'
import { HELP_PATH, helpUrl } from './helpTopics'

// Quyết định 79: trang nào cũng có mục hướng dẫn riêng (quyết định 140 bỏ nút Hướng dẫn, vẫn giữ yêu cầu này).
describe('Trang → mục hướng dẫn', () => {
  it('mọi mục trong bảng đều có trong hướng dẫn sử dụng', () => {
    const guide = parseGuide(markdown)
    for (const entry of HELP_TOPICS) {
      for (const topic of [entry.topic, entry.child].filter((t) => t !== undefined)) {
        const heading = guide.headings.find((h) => h.number === topic)
        expect(heading, `${entry.path} → mục ${topic}`).toBeDefined()
        expect(locate(guide, topic), `${entry.path} → mục ${topic}`).not.toBeNull()
      }
    }
    expect(locate(guide, DEFAULT_HELP_TOPIC)).not.toBeNull()
  })

  it('mọi trang có thanh trên đều có mục hướng dẫn riêng (thêm trang mới thì thêm mục)', () => {
    const layout = appRoutes[0].children!.find((route) => route.path === '/')!
    const pages = layout.children!
      .filter((route) => route.path && route.path !== '*')
      // Đường dẫn cũ chỉ chuyển sang trang khác.
      .filter((route) => !(isValidElement(route.element) && route.element.type === Navigate))
      .map((route) => `/${route.path!.replace(/:\w+/g, 'x')}`)
      .filter((path) => path !== HELP_PATH)

    expect(pages.length).toBeGreaterThan(40)
    const missing = pages.filter((path) => helpTopicFor(path) === DEFAULT_HELP_TOPIC)
    expect(missing).toEqual([])
  })

  it('chọn mục của đường dẫn dài nhất khớp; trang con dùng mục riêng nếu có', () => {
    expect(helpTopicFor('/')).toBe('1.4')
    expect(helpTopicFor('/mau-phieu')).toBe('5.1')
    expect(helpTopicFor('/mau-phieu/m-1')).toBe('5.2')
    // Trang lập phiếu có mục riêng, không lấy mục của trang con phiếu (/phieu-dong-thuan/:id).
    expect(helpTopicFor('/phieu-dong-thuan/tao-moi')).toBe('2.4')
    expect(helpTopicFor('/phieu-dong-thuan/p-1')).toBe('2.6')
    expect(helpTopicFor('/nguoi-benh/tiep-nhan')).toBe('2.2')
    expect(helpTopicFor('/nguoi-benh/n-1')).toBe('2.3')
    expect(helpTopicFor('/ket-qua-nguy-cap/ho-so/h-1')).toBe('12.5')
    expect(helpTopicFor('/thiet-bi/tai-san/a-1')).toBe('13.1')
    expect(helpTopicFor('/nghi-phep/don/d-1')).toBe('14.2')
    // Không nhận nhầm đường dẫn có cùng phần đầu; trang không có mục riêng mở phần chung.
    expect(helpTopicFor('/bao-cao-khac')).toBe(DEFAULT_HELP_TOPIC)
    expect(helpTopicFor('/khong-ton-tai')).toBe(DEFAULT_HELP_TOPIC)
  })

  // Quyết định 118: tài khoản đơn vị gửi mẫu (người ngoài bệnh viện) chỉ đọc phần Gửi mẫu cận lâm sàng (quyết định 122: lọc theo quyền).
  it('tài khoản đơn vị gửi mẫu: hướng dẫn chỉ có phần Gửi mẫu; mục của mọi trang nằm trong phần này', () => {
    const full = parseGuide(markdown)
    const guide = permittedGuide(full, (permission) => permission === Permissions.SamplesRegister)

    expect(guide.sections.map((section) => section.title)).toEqual(['Gửi mẫu cận lâm sàng'])
    expect(guide.headings.length).toBeGreaterThan(5)
    expect(guide.headings.every((heading) => heading.number === SAMPLE_HELP_SECTION || heading.number?.startsWith(`${SAMPLE_HELP_SECTION}.`))).toBe(true)
    // Mốc của phần (#gui-mau-cls) còn dùng được; mốc, mục của phần khác thì không.
    expect(locate(guide, 'gui-mau-cls')).toEqual({ sectionId: guide.sections[0].id })
    expect(locate(guide, 'phan-chung')).toBeNull()
    expect(locate(guide, '8.1')).toBeNull()

    expect(sampleUnitHelpTopicFor('/gui-mau-cls/phieu')).toBe('18.3')
    expect(sampleUnitHelpTopicFor('/gui-mau-cls/phieu/tao-moi')).toBe('18.2')
    expect(sampleUnitHelpTopicFor('/gui-mau-cls/phieu/p-1')).toBe('18.4')
    expect(sampleUnitHelpTopicFor('/gui-mau-cls/phieu/p-1/sua')).toBe('18.4')
    // Trang Tài khoản của tôi mở mục đăng nhập, đổi mật khẩu của phần Gửi mẫu; trang khác mở đầu phần.
    expect(sampleUnitHelpTopicFor('/tai-khoan')).toBe('18.1')
    expect(sampleUnitHelpTopicFor('/')).toBe(SAMPLE_HELP_SECTION)
    expect(sampleUnitHelpTopicFor('/phieu-dong-thuan')).toBe(SAMPLE_HELP_SECTION)
    for (const path of ['/gui-mau-cls/phieu', '/gui-mau-cls/phieu/tao-moi', '/gui-mau-cls/phieu/p-1', '/tai-khoan', '/']) {
      expect(locate(guide, sampleUnitHelpTopicFor(path)), path).not.toBeNull()
    }
    // Nhân viên bệnh viện: trang nhận mẫu, trang danh mục đơn vị gửi mẫu có mục riêng.
    expect(helpTopicFor('/gui-mau-cls/nhan-mau')).toBe('18.7')
    expect(helpTopicFor('/gui-mau-cls/don-vi')).toBe('18.8')
    const titles = Object.fromEntries(full.headings.map((heading) => [heading.number, heading.title]))
    expect(titles['18.7']).toContain('nhận mẫu')
    expect(titles['18.8']).toContain('đơn vị gửi mẫu')
  })

  it('địa chỉ trang Hỗ trợ mở đúng mục', () => {
    expect(helpUrl('8.8')).toBe('/ho-tro?muc=8.8')
    expect(helpUrl('truy cập')).toBe('/ho-tro?muc=truy%20c%E1%BA%ADp')
  })
})
