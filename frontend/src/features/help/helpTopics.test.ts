import { isValidElement } from 'react'
import { Navigate } from 'react-router'
import { describe, expect, it } from 'vitest'
import { markdown } from 'virtual:user-guide'
import { appRoutes } from '../../app/routes'
import { locate, parseGuide } from './guideParser'
import { DEFAULT_HELP_TOPIC, HELP_PATH, HELP_TOPICS, helpTopicFor, helpUrl } from './helpTopics'

// Quyết định 79: nút Hướng dẫn trên thanh trên mở đúng mục hướng dẫn của trang đang dùng.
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

  it('địa chỉ trang Hỗ trợ mở đúng mục', () => {
    expect(helpUrl('8.8')).toBe('/ho-tro?muc=8.8')
    expect(helpUrl('truy cập')).toBe('/ho-tro?muc=truy%20c%E1%BA%ADp')
  })
})
