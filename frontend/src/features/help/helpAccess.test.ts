import { isValidElement, type ReactElement } from 'react'
import { Navigate, type RouteObject } from 'react-router'
import { describe, expect, it } from 'vitest'
import { markdown } from 'virtual:user-guide'
import { appRoutes } from '../../app/routes'
import { RequirePermission } from '../../auth/guards'
import { Permissions, STAFF_ACCESS, isStaffPermissions } from '../../auth/permissions'
import { allPermissions, doctorPermissions } from '../../test/fixtures'
import { INTRO_SECTION_ID, inlineText, locate, parseGuide, searchGuide, type Guide, type GuideBlock, type GuideInline } from './guideParser'
import { HELP_INTRO_ACCESS, HELP_SECTION_ACCESS, HELP_TOPIC_ACCESS, HOSPITAL_ACCOUNT_ACCESS, permittedGuide } from './helpAccess'
import { helpTopicFor, sampleUnitHelpTopicFor } from '../../test/pageHelpTopics'
import { HELP_PATH } from './helpTopics'

// Quyết định 122: trang Hỗ trợ chỉ hiện phần, mục hướng dẫn của tính năng tài khoản được cấp quyền.
const full = parseGuide(markdown)

/** Tài khoản có đúng các quyền này; nhân viên khi có quyền không phải của màn hình, đơn vị gửi mẫu (như AuthProvider). */
const account = (permissions: readonly string[]) => (permission: string) =>
  permission === STAFF_ACCESS ? isStaffPermissions(permissions) : permissions.includes(permission)

/** Tài khoản chỉ có một quyền; STAFF_ACCESS là nhân viên ít quyền nhất (một quyền bất kỳ không phải của màn hình). */
const only = (permission: string) => (permission === STAFF_ACCESS ? (p: string) => p === STAFF_ACCESS : account([permission]))

/** Tài khoản của bệnh viện chưa được gán vai trò công việc nào; tài khoản đơn vị gửi mẫu (người ngoài bệnh viện, quyết định 118). */
const noRole = account([])
const sampleUnit = account([Permissions.SamplesRegister, Permissions.AccessRemote])

const sectionNumbers = (guide: Guide) => guide.sections.map((section) => section.number ?? section.id)
const topicNumbers = (guide: Guide) => guide.headings.flatMap((heading) => (heading.number ? [heading.number] : []))

/** Phần, mục đọc được, gọn một dòng: phần đọc được kèm các mục bị bỏ trong phần (để xem cả ma trận quyền trong ảnh chụp). */
function readable(guide: Guide): string {
  return guide.sections
    .map((section) => {
      const shown = new Set(topicNumbers(guide))
      const hidden = full.headings.filter((h) => h.sectionId === section.id && h.level === 3 && h.number && !shown.has(h.number)).map((h) => h.number)
      const name = section.number ?? 'giới thiệu'
      return hidden.length > 0 ? `${name} (trừ ${hidden.join(' ')})` : name
    })
    .join(', ')
}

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

/** Trang trong khung chính (có menu, kể cả trang Tổng quan) cùng quyền mở trang ghi ở routes.tsx; trang không ghi quyền thì ai đăng nhập cũng mở được. */
function pagesWithPermission(): { path: string; permission?: string | readonly string[] }[] {
  const layout = appRoutes[0].children!.find((route) => route.path === '/')!
  return (layout.children as RouteObject[])
    .filter((route) => (route.index || (route.path && route.path !== '*')) && !(isValidElement(route.element) && route.element.type === Navigate))
    .map((route) => {
      const element = route.element as ReactElement<{ permission?: string | readonly string[] }> | undefined
      return {
        path: route.index ? '/' : `/${route.path!.replace(/:\w+/g, 'x')}`,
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

  it('ai mở được trang nào thì đọc được mục hướng dẫn của trang đó', () => {
    const pages = pagesWithPermission()
    expect(pages.length).toBeGreaterThan(40)
    expect(pages.map((page) => page.path)).toEqual(expect.arrayContaining(['/', '/tai-khoan']))
    for (const page of pages) {
      // Trang không ghi quyền: mọi tài khoản mở được, kể cả tài khoản chưa có vai trò công việc và tài khoản đơn vị gửi mẫu.
      const accounts: [string, (permission: string) => boolean][] =
        page.permission === undefined
          ? [
              ['chưa có vai trò', noRole],
              ['chỉ dùng từ ngoài', account([Permissions.AccessRemote])],
              [Permissions.SamplesRegister, sampleUnit],
            ]
          : (typeof page.permission === 'string' ? [page.permission] : page.permission).map((permission) => [permission, only(permission)])
      for (const [who, hasPermission] of accounts) {
        // Tài khoản đơn vị gửi mẫu chỉ đọc phần Gửi mẫu cận lâm sàng.
        const topic = who === Permissions.SamplesRegister ? sampleUnitHelpTopicFor(page.path) : helpTopicFor(page.path)
        expect(locate(permittedGuide(full, hasPermission), topic), `${page.path} → mục ${topic}, ${who}`).not.toBeNull()
      }
    }
  })

  it('mỗi số phần, số mục ghi quyền đúng tên phần, mục trong hướng dẫn (đổi số mục thì xem lại quyền)', () => {
    const title = (number: string) => full.headings.find((heading) => heading.number === number)?.title
    const named = (rules: Readonly<Record<string, unknown>>) => Object.keys(rules).map((number) => `${number}. ${title(number)}`)
    expect({ phan: named(HELP_SECTION_ACCESS), muc: named(HELP_TOPIC_ACCESS) }).toMatchSnapshot()
  })

  it('ma trận quyền đọc: phần, mục đọc được với từng quyền (đổi quyền đọc thì xem lại ảnh chụp)', () => {
    const matrix: Record<string, string> = {
      'chưa có vai trò': readable(permittedGuide(full, noRole)),
      'đơn vị gửi mẫu': readable(permittedGuide(full, sampleUnit)),
      [STAFF_ACCESS]: readable(permittedGuide(full, only(STAFF_ACCESS))),
    }
    for (const permission of Object.values(Permissions)) {
      matrix[permission] = readable(permittedGuide(full, only(permission)))
    }
    expect(matrix).toMatchSnapshot()
  })

  it('toàn quyền: đọc được cả hướng dẫn, không đổi gì', () => {
    expect(permittedGuide(full, account([...allPermissions]))).toEqual(full)
  })

  it('bác sĩ: chỉ các phần của tính năng được dùng; mục quản lý bị bỏ; mục lục giữ đúng số phần; liên kết tới phần bị chặn thành chữ', () => {
    const guide = permittedGuide(full, account(doctorPermissions))

    expect(sectionNumbers(guide)).toEqual([INTRO_SECTION_ID, '1', '2', '3', '4', '5', '10', '16', '20'])
    const topics = topicNumbers(guide)
    // Người lập phiếu: lập phiếu thay thế (4.2); người tổ chức, thư ký cuộc họp: sửa, mời thêm như khi tạo (16.2); dùng từ ngoài (1.10).
    expect(topics).toEqual(expect.arrayContaining(['1.1', '1.8', '1.10', '2.2', '2.4', '4.2', '5.1', '5.2', '10.2', '16.1', '16.2', '16.3']))
    for (const hidden of ['4.1', '4.3', '5.3', '5.7', '8.5', '10.1', '10.3', '16.4', '16.6', '18.1']) {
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
    expect(toc.numbers).toEqual([1, 2, 3, 4, 5, 10, 16, 20])
    expect(toc.items).toHaveLength(8)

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

  it('mục Chép thông tin (quyết định 198): người xem được phiếu đọc được, mở từ mục lục và mục Danh sách phiếu; tài khoản chỉ xem người bệnh thì không', () => {
    const pointers = (guide: Guide) =>
      guide.sections.flatMap((section) => links(section.blocks)).filter((link) => link.target.kind === 'section' && link.target.anchor === 'chep-thong-tin')
    const topic = full.headings.find((heading) => heading.number === '2.16')!
    expect(topic.title).toBe('Chép thông tin sang phần mềm khác')

    const reception = permittedGuide(full, account([Permissions.ConsentsRead]))
    expect(locate(reception, 'chep-thong-tin')).toEqual({ sectionId: topic.sectionId, headingId: topic.id })
    expect(pointers(reception).map((link) => inlineText(link.children))).toEqual(['chép thông tin sang phần mềm khác', `mục ${topic.number}`])

    const patientsOnly = permittedGuide(full, account([Permissions.PatientsRead]))
    expect(locate(patientsOnly, '2.14')).not.toBeNull()
    expect(locate(patientsOnly, 'chep-thong-tin')).toBeNull()
    expect(pointers(patientsOnly)).toEqual([])
    // Tiêu đề con của mục cũng không còn trong kết quả tìm.
    const found = (guide: Guide) => searchGuide(guide, 'cửa sổ nhỏ nổi trên HIS').map((hit) => hit.heading.title)
    expect(found(reception)[0]).toBe('Cửa sổ nhỏ nổi trên HIS, không cần Alt+Tab')
    expect(found(patientsOnly)).not.toContain('Cửa sổ nhỏ nổi trên HIS, không cần Alt+Tab')
  })

  it('mục quản lý trong phần được đọc: người chấm công khoa thấy bảng chấm công, không thấy danh mục, cài đặt của Phòng TCCB', () => {
    const timekeeper = permittedGuide(full, account([Permissions.AttendanceSelf, Permissions.AttendanceDepartment, Permissions.LeaveRequest]))
    const staff = permittedGuide(full, account([Permissions.AttendanceSelf, Permissions.LeaveRequest]))
    const hr = permittedGuide(full, account([Permissions.AttendanceManage, Permissions.LeaveManage]))

    expect(topicNumbers(timekeeper)).toEqual(expect.arrayContaining(['15.1', '15.2', '15.5', '15.7', '15.9', '14.1', '14.2']))
    expect(topicNumbers(timekeeper)).not.toEqual(expect.arrayContaining(['15.4']))
    for (const hidden of ['15.2', '15.3', '15.4', '15.7', '15.8', '15.11', '14.3']) {
      expect(topicNumbers(staff), hidden).not.toContain(hidden)
    }
    // Nhân viên xem làm thêm giờ của mình ở trang Công của tôi (thẻ Làm thêm giờ của tôi).
    expect(topicNumbers(staff)).toEqual(expect.arrayContaining(['15.1', '15.5', '15.6', '15.9', '15.10', '14.1', '14.2']))
    expect(topicNumbers(hr)).toEqual(expect.arrayContaining(['15.2', '15.3', '15.4', '15.8', '15.11', '14.3']))
    expect(topicNumbers(hr)).not.toContain('15.1')
  })

  it('tài khoản đơn vị gửi mẫu: chỉ phần Gửi mẫu cận lâm sàng, không có phần giới thiệu và các mục của bệnh viện', () => {
    const guide = permittedGuide(full, sampleUnit)

    expect(HELP_INTRO_ACCESS).toEqual([HOSPITAL_ACCOUNT_ACCESS])
    expect(sectionNumbers(guide)).toEqual(['18'])
    expect(topicNumbers(guide)).toEqual(['18', '18.1', '18.2', '18.3', '18.4', '18.5'])
    expect(locate(guide, 'gui-mau-cls')).toEqual({ sectionId: guide.sections[0].id })
    expect(locate(guide, 'phan-chung')).toBeNull()
    expect(locate(guide, '18.7')).toBeNull()

    // Bệnh viện nhận mẫu: thấy mục nhận mẫu, không thấy mục lập phiếu của đơn vị.
    const receiver = permittedGuide(full, account([Permissions.SamplesReceive]))
    expect(topicNumbers(receiver)).toEqual(expect.arrayContaining(['18.6', '18.7', '18.8']))
    expect(topicNumbers(receiver)).not.toContain('18.2')

    // Quản trị người dùng tạo tài khoản cho đơn vị (mục 8.1 dẫn tới mục 18.8): đọc phần đầu và mục 18.8, không đọc mục của tính năng.
    const userAdmin = permittedGuide(full, account([Permissions.UsersManage]))
    expect(topicNumbers(userAdmin).filter((topic) => topic.split('.')[0] === '18')).toEqual(['18', '18.8'])
  })

  it('tài khoản của bệnh viện chưa có vai trò công việc: đọc phần giới thiệu, phần chung, câu hỏi thường gặp', () => {
    for (const guide of [permittedGuide(full, noRole), permittedGuide(full, account([Permissions.AccessRemote]))]) {
      expect(sectionNumbers(guide)).toEqual([INTRO_SECTION_ID, '1', '20'])
      expect(locate(guide, '1.5')).not.toBeNull()
      expect(locate(guide, '1.10')).not.toBeNull()
    }
  })
})
