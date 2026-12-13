import { isValidElement, type ReactElement } from 'react'
import { Navigate, type RouteObject } from 'react-router'
import { describe, expect, it } from 'vitest'
import { markdown } from 'virtual:user-guide'
import { appRoutes } from '../../app/routes'
import { RequirePermission } from '../../auth/guards'
import { Permissions, STAFF_ACCESS, isStaffPermissions } from '../../auth/permissions'
import { allPermissions, doctorPermissions } from '../../test/fixtures'
import { INTRO_SECTION_ID, locate, parseGuide, type Guide, type GuideBlock, type GuideInline } from './guideParser'
import { HELP_INTRO_ACCESS, HELP_SECTION_ACCESS, HELP_TOPIC_ACCESS, permittedGuide } from './helpAccess'
import { HELP_PATH, helpTopicFor, sampleUnitHelpTopicFor } from './helpTopics'

// Quyết định 122: trang Hỗ trợ chỉ hiện phần, mục hướng dẫn của tính năng tài khoản được cấp quyền.
const full = parseGuide(markdown)

/** Tài khoản có đúng các quyền này; nhân viên khi có quyền không phải của màn hình, đơn vị gửi mẫu (như AuthProvider). */
const account = (permissions: readonly string[]) => (permission: string) =>
  permission === STAFF_ACCESS ? isStaffPermissions(permissions) : permissions.includes(permission)

/** Tài khoản chỉ có một quyền; STAFF_ACCESS là nhân viên ít quyền nhất (một quyền bất kỳ không phải của màn hình). */
const only = (permission: string) => (permission === STAFF_ACCESS ? (p: string) => p === STAFF_ACCESS : account([permission]))

const sectionNumbers = (guide: Guide) => guide.sections.map((section) => section.number ?? section.id)
const topicNumbers = (guide: Guide) => guide.headings.flatMap((heading) => (heading.number ? [heading.number] : []))

function links(blocks: GuideBlock[]): Extract<GuideInline, { kind: 'link' }>[] {
  const fromInlines = (inlines: GuideInline[]): Extract<GuideInline, { kind: 'link' }>[] =>
    inlines.flatMap((inline) =>
      inline.kind === 'link' ? [inline, ...fromInlines(inline.children)] : inline.kind === 'strong' || inline.kind === 'em' ? fromInlines(inline.children) : [],
    )
  return blocks.flatMap((block) => {
    switch (block.kind) {
      case 'heading':
      case 'paragraph':
        return fromInlines(block.inlines)
      case 'list':
        return block.items.flatMap((item) => links(item))
      case 'quote':
        return links(block.blocks)
      case 'table':
        return [...block.header, ...block.rows.flat()].flatMap((cell) => fromInlines(cell))
      default:
        return []
    }
  })
}

/** Trang trong khung chính (có menu) cùng quyền mở trang ghi ở routes.tsx; trang không ghi quyền thì ai đăng nhập cũng mở được. */
function pagesWithPermission(): { path: string; permission?: string | readonly string[] }[] {
  const layout = appRoutes[0].children!.find((route) => route.path === '/')!
  return (layout.children as RouteObject[])
    .filter((route) => route.path && route.path !== '*' && !(isValidElement(route.element) && route.element.type === Navigate))
    .map((route) => {
      const element = route.element as ReactElement<{ permission?: string | readonly string[] }> | undefined
      return {
        path: `/${route.path!.replace(/:\w+/g, 'x')}`,
        permission: isValidElement(element) && element.type === RequirePermission ? element.props.permission : undefined,
      }
    })
    .filter((page) => page.path !== HELP_PATH)
}

describe('Quyền đọc hướng dẫn (quyết định 122)', () => {
  it('mọi phần của hướng dẫn đều có quyền đọc; quyền của mục chỉ ghi cho mục có trong hướng dẫn', () => {
    const sections = full.sections.flatMap((section) => (section.number ? [section.number] : []))
    expect(sections.length).toBeGreaterThan(15)
    expect(Object.keys(HELP_SECTION_ACCESS).sort()).toEqual([...sections].sort())
    const topics = new Set(topicNumbers(full))
    for (const [topic, rule] of Object.entries(HELP_TOPIC_ACCESS)) {
      expect(topics.has(topic), `mục ${topic}`).toBe(true)
      expect(topic.split('.')).toHaveLength(2)
      // Quyền của mục nằm trong quyền của phần: ai đọc được mục thì đọc được phần chứa mục.
      for (const permission of rule) {
        expect(permittedGuide(full, only(permission)).sections.some((s) => s.number === topic.split('.')[0]), `mục ${topic}, quyền ${permission}`).toBe(true)
      }
    }
  })

  it('ai mở được trang nào thì đọc được mục hướng dẫn của trang đó (nút Hướng dẫn không dẫn tới mục bị chặn)', () => {
    const pages = pagesWithPermission()
    expect(pages.length).toBeGreaterThan(40)
    for (const page of pages) {
      const permissions = page.permission === undefined ? [STAFF_ACCESS] : typeof page.permission === 'string' ? [page.permission] : page.permission
      for (const permission of permissions) {
        // Tài khoản đơn vị gửi mẫu có nút Hướng dẫn riêng (chỉ mở trong phần Gửi mẫu cận lâm sàng).
        const topic = permission === Permissions.SamplesRegister ? sampleUnitHelpTopicFor(page.path) : helpTopicFor(page.path)
        expect(locate(permittedGuide(full, only(permission)), topic), `${page.path} → mục ${topic}, quyền ${permission}`).not.toBeNull()
      }
    }
  })

  it('toàn quyền: đọc được cả hướng dẫn, không đổi gì', () => {
    expect(permittedGuide(full, account([...allPermissions]))).toEqual(full)
  })

  it('bác sĩ: chỉ các phần của tính năng được dùng; mục quản lý bị bỏ; mục lục giữ đúng số phần; liên kết tới phần bị chặn thành chữ', () => {
    const guide = permittedGuide(full, account(doctorPermissions))

    expect(sectionNumbers(guide)).toEqual([INTRO_SECTION_ID, '1', '2', '3', '5', '10', '16', '19'])
    const topics = topicNumbers(guide)
    expect(topics).toEqual(expect.arrayContaining(['1.1', '1.8', '2.2', '2.4', '5.1', '5.2', '10.2', '16.1', '16.3']))
    for (const hidden of ['5.3', '5.7', '8.5', '10.1', '10.3', '16.2', '16.4', '16.6', '18.1']) {
      expect(topics, hidden).not.toContain(hidden)
      expect(locate(guide, hidden), hidden).toBeNull()
    }
    // Mốc của phần, mục không được đọc cũng không mở được.
    expect(locate(guide, 'truy-cap-ngoai')).toBeNull()
    expect(locate(guide, 'quan-tri')).toBeNull()
    expect(locate(guide, 'phan-chung')).not.toBeNull()

    // Mục lục ở phần giới thiệu: chỉ còn các phần được đọc, mỗi dòng giữ đúng số phần.
    const intro = guide.sections[0]
    const toc = intro.blocks.find((block): block is Extract<GuideBlock, { kind: 'list' }> => block.kind === 'list' && block.ordered)!
    expect(toc.numbers).toEqual([1, 2, 3, 5, 10, 16, 19])
    expect(toc.items).toHaveLength(7)

    // Liên kết còn lại đều mở được; liên kết tới phần, mục bị chặn thành chữ thường (vẫn giữ chữ).
    const all = guide.sections.flatMap((section) => links(section.blocks))
    for (const link of all) {
      if (link.target.kind === 'section') {
        expect(locate(guide, link.target.anchor), link.target.anchor).not.toBeNull()
      }
    }

    // Tìm kiếm, mục lục cột trái dùng các tiêu đề còn lại: không còn tiêu đề của phần bị chặn.
    expect(guide.headings.some((heading) => heading.title === 'Quản trị hệ thống')).toBe(false)
  })

  it('dòng mục lục của phần được đọc giữ nguyên; liên kết trong dòng tới mục không được đọc thành chữ thường', () => {
    // Người xem danh sách người dùng đọc được phần 8 nhưng không đọc được mục 8.8 (cần quyền cấu hình hệ thống).
    const viewer = permittedGuide(full, account([Permissions.UsersRead]))
    const named = (guide: Guide, text: string) =>
      links(guide.sections[0].blocks).find((link) => link.children.length === 1 && link.children[0].kind === 'text' && link.children[0].text === text)

    expect(named(full, 'truy cập từ ngoài bệnh viện')?.target).toEqual({ kind: 'section', anchor: 'truy-cap-ngoai' })
    expect(named(viewer, 'Quản trị hệ thống')?.target).toEqual({ kind: 'section', anchor: 'quan-tri' })
    expect(named(viewer, 'truy cập từ ngoài bệnh viện')?.target).toEqual({ kind: 'none' })
    expect(locate(viewer, '8.1')).not.toBeNull()
    expect(locate(viewer, '8.8')).toBeNull()
  })

  it('mục quản lý trong phần được đọc: người chấm công khoa thấy bảng chấm công, không thấy danh mục, cài đặt của Phòng TCCB', () => {
    const timekeeper = permittedGuide(full, account([Permissions.AttendanceSelf, Permissions.AttendanceDepartment, Permissions.LeaveRequest]))
    const staff = permittedGuide(full, account([Permissions.AttendanceSelf, Permissions.LeaveRequest]))
    const hr = permittedGuide(full, account([Permissions.AttendanceManage, Permissions.LeaveManage]))

    expect(topicNumbers(timekeeper)).toEqual(expect.arrayContaining(['15.1', '15.2', '15.5', '15.7', '15.9', '14.1', '14.2']))
    expect(topicNumbers(timekeeper)).not.toEqual(expect.arrayContaining(['15.4']))
    for (const hidden of ['15.2', '15.3', '15.4', '15.7', '15.8', '15.10', '15.11', '14.3']) {
      expect(topicNumbers(staff), hidden).not.toContain(hidden)
    }
    expect(topicNumbers(staff)).toEqual(expect.arrayContaining(['15.1', '15.5', '15.6', '15.9', '14.1', '14.2']))
    expect(topicNumbers(hr)).toEqual(expect.arrayContaining(['15.2', '15.3', '15.4', '15.8', '15.11', '14.3']))
    expect(topicNumbers(hr)).not.toContain('15.1')
  })

  it('tài khoản đơn vị gửi mẫu: chỉ phần Gửi mẫu cận lâm sàng, không có phần giới thiệu và các mục của bệnh viện', () => {
    const guide = permittedGuide(full, account([Permissions.SamplesRegister]))

    expect(HELP_INTRO_ACCESS).toEqual([STAFF_ACCESS])
    expect(sectionNumbers(guide)).toEqual(['18'])
    expect(topicNumbers(guide)).toEqual(['18', '18.1', '18.2', '18.3', '18.4', '18.5'])
    expect(locate(guide, 'gui-mau-cls')).toEqual({ sectionId: guide.sections[0].id })
    expect(locate(guide, 'phan-chung')).toBeNull()
    expect(locate(guide, '18.7')).toBeNull()

    // Bệnh viện nhận mẫu: thấy mục nhận mẫu, không thấy mục lập phiếu của đơn vị.
    const receiver = permittedGuide(full, account([Permissions.SamplesReceive]))
    expect(topicNumbers(receiver)).toEqual(expect.arrayContaining(['18.6', '18.7', '18.8']))
    expect(topicNumbers(receiver)).not.toContain('18.2')
  })
})
