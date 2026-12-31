import { describe, expect, it } from 'vitest'
import { isSampleUnitAccount, isStaffPermissions, Permissions, STAFF_ACCESS } from '../auth/permissions'
import { safeRedirectPath } from '../auth/paths'
import { filterNavItems, flattenNavItems, matchesNavPath, navItems, navTrail, openNavKeys, selectedNavKey, type NavItem } from './navigation'
import { ASSESSMENT_LIST_PATH, ASSESSMENT_PERMISSIONS } from '../features/assessments/assessmentAccess'
import { SIGNING_TIME_PATH, SIGNING_TIME_PERMISSIONS } from '../features/signingTimes/signingTimeAccess'

/** Mọi khóa menu, kể cả khóa nhóm. */
function allKeys(items: NavItem[]): string[] {
  return items.flatMap((item) => [item.path, ...(item.children ? allKeys(item.children) : [])])
}

describe('navigation', () => {
  it('làm phẳng menu và bỏ các nhóm cha', () => {
    const paths = flattenNavItems().map((item) => item.path)

    expect(paths).toContain('/quan-tri/nguoi-dung')
    expect(paths).not.toContain('/quan-tri')
  })

  it('không có đường dẫn trùng nhau', () => {
    const paths = flattenNavItems(navItems).map((item) => item.path)

    expect(new Set(paths).size).toBe(paths.length)
  })

  it('khóa nhóm không trùng khóa mục nào (menu đánh dấu đúng mục đang mở)', () => {
    const keys = allKeys(navItems)

    expect(new Set(keys).size).toBe(keys.length)
  })

  it('lọc menu theo quyền và bỏ nhóm rỗng', () => {
    // STAFF_ACCESS: "quyền" giả mà phần mềm tự tính cho tài khoản nhân viên (có ít nhất một quyền của nhân viên).
    const granted = new Set<string>([Permissions.ConsentsRead, Permissions.UsersRead, STAFF_ACCESS])

    const visible = filterNavItems(navItems, (p) => granted.has(p))

    const labels = visible.map((i) => i.label)
    // Phòng họp: Cuộc họp của tôi mở cho mọi nhân viên (quyết định 95).
    expect(labels).toEqual(['Tổng quan', 'Ngoại trú', 'Phòng họp', 'Quản trị', 'Hỗ trợ'])
    expect(visible.find((i) => i.label === 'Ngoại trú')!.children!.map((c) => c.label)).toEqual(['Phiếu đăng ký khám bệnh ngoại trú'])
    expect(visible.find((i) => i.label === 'Quản trị')!.children!.map((c) => c.label)).toEqual(['Người dùng'])
    // Hỗ trợ (quyết định 79) không cần quyền riêng. Tổng quan là trang của nhân viên (quyết định 118): tài khoản không phải nhân
    // viên không có.
    expect(filterNavItems(navItems, () => false).map((i) => i.label)).toEqual(['Hỗ trợ'])
    expect(filterNavItems(navItems, (p) => p === STAFF_ACCESS).map((i) => i.label)).toContain('Tổng quan')
  })

  it('quyết định 196: mục Đẩy lên HIS cần quyền và chỉ hiện khi máy chủ đã nối HIS', () => {
    const shown = (permission: string, emrFiling?: boolean) =>
      flattenNavItems(filterNavItems(navItems, (p) => p === permission, { emrFiling })).some((i) => i.path === '/day-len-his')
    expect(shown(Permissions.EmrSend, true)).toBe(true)
    expect(shown(Permissions.EmrSend, false)).toBe(false)
    expect(shown(Permissions.EmrSend)).toBe(false)
    expect(shown(Permissions.ExportsRun, true)).toBe(false)
  })

  it('quyết định 202: nhóm Nội trú ngay sau Ngoại trú, chỉ có khi được xem phiếu và máy chủ có mẫu giấy cam kết nhập viện', () => {
    const visible = (permission: string, features?: { inpatientForms?: boolean }) =>
      filterNavItems(navItems, (p) => p === permission || p === STAFF_ACCESS, features)
    const inpatientForms = true

    const items = visible(Permissions.ConsentsRead, { inpatientForms })
    expect(items.map((i) => i.label)).toEqual(['Tổng quan', 'Ngoại trú', 'Nội trú', 'Phòng họp', 'Hỗ trợ'])
    expect(items[1].children!.map((c) => c.label)).toEqual(['Phiếu đăng ký khám bệnh ngoại trú'])
    expect(items[2].children!.map((c) => [c.label, c.path])).toEqual([['Giấy cam kết nhập viện nội trú', '/phieu-nhap-vien']])
    // Trang lập giấy, trang một giấy: sáng đúng mục, mở đúng nhóm, không lẫn với phiếu ngoại trú.
    for (const pathname of ['/phieu-nhap-vien', '/phieu-nhap-vien/tao-moi', '/phieu-nhap-vien/f-1']) {
      expect(selectedNavKey(items, pathname)).toBe('/phieu-nhap-vien')
      expect(openNavKeys(items, pathname)).toEqual(['/noi-tru'])
      expect(navTrail(items, pathname).map((i) => i.label)).toEqual(['Nội trú', 'Giấy cam kết nhập viện nội trú'])
    }

    // Không có tính năng (máy chủ bản cũ không gửi trường này) hoặc không được xem phiếu: menu y như trước.
    const before = navItems.filter((i) => i.path !== '/noi-tru')
    for (const features of [undefined, {}, { inpatientForms: false }]) {
      expect(filterNavItems(navItems, () => true, features)).toEqual(filterNavItems(before, () => true, features))
    }
    expect(visible(Permissions.ConsentsCreate, { inpatientForms }).map((i) => i.label)).toEqual(['Tổng quan', 'Phòng họp', 'Hỗ trợ'])
  })

  it('quyết định 62, 176: phiếu đăng ký khám bệnh, phiếu nhận định chung menu Ngoại trú, đường dẫn và quyền giữ nguyên', () => {
    const consent = navItems.find((i) => i.label === 'Ngoại trú')!

    expect(consent.children!.map((c) => [c.label, c.path, c.permission])).toEqual([
      ['Phiếu đăng ký khám bệnh ngoại trú', '/phieu-dong-thuan', Permissions.ConsentsRead],
      ['Nhận định ban đầu', ASSESSMENT_LIST_PATH, ASSESSMENT_PERMISSIONS],
      ['Duyệt thời gian ký', SIGNING_TIME_PATH, SIGNING_TIME_PERMISSIONS],
      ['Người bệnh', '/nguoi-benh', Permissions.PatientsRead],
      ['Mẫu phiếu', '/mau-phieu', Permissions.TemplatesRead],
      ['Xuất dữ liệu', '/xuat-du-lieu', Permissions.ExportsRun],
      // Quyết định 113: xuất PDF phiếu đã ký ra thư mục, cùng quyền xuất dữ liệu.
      ['Xuất PDF', '/xuat-pdf', Permissions.ExportsRun],
      ['Đẩy lên HIS', '/day-len-his', Permissions.EmrSend],
      ['Báo cáo thống kê', '/bao-cao', Permissions.ReportsRead],
    ])
    // Khóa nhóm không phải trang: không sinh route, không trùng trang danh sách phiếu.
    expect(flattenNavItems().map((item) => item.path)).not.toContain(consent.path)
    expect(consent.path).not.toBe('/phieu-dong-thuan')
    // Menu cấp trên cùng: Tổng quan, các phân hệ, rồi Nhật ký hệ thống (mọi phân hệ) cạnh Quản trị.
    expect(navItems.map((i) => i.label)).toEqual([
      'Tổng quan',
      'Ngoại trú',
      'Nội trú',
      'Gửi mẫu CLS',
      'Báo cáo điều dưỡng',
      'Nội kiểm đường huyết',
      'Kết quả nguy cấp',
      'Trang thiết bị',
      'Chấm công, nghỉ phép',
      'Phòng họp',
      'Trình ký văn bản',
      'Nhật ký hệ thống',
      'Quản trị',
      'Hỗ trợ',
    ])
    // Quyết định 78, 81a: chấm công và nghỉ phép chung một nhóm; đường dẫn nghỉ phép giữ nguyên. Nhân viên thấy Công của tôi, Đơn nghỉ
    // phép của tôi; người chấm công thấy Bảng chấm công; Phòng TCCB thấy thêm Tổng hợp, Danh mục chấm công; các cấp duyệt thấy Duyệt nghỉ
    // phép; Phòng TCCB nghỉ phép và Giám đốc thấy Phép năm.
    const group = navItems.find((i) => i.label === 'Chấm công, nghỉ phép')!
    expect(group.children!.map((c) => [c.label, c.path])).toEqual([
      ['Điểm danh', '/cham-cong/diem-danh'],
      ['Công của tôi', '/cham-cong/cua-toi'],
      ['Lịch trực', '/cham-cong/lich-truc'],
      ['Bảng chấm công', '/cham-cong/bang'],
      ['Theo dõi điểm danh', '/cham-cong/theo-doi-diem-danh'],
      ['Làm thêm giờ', '/cham-cong/lam-them-gio'],
      ['Tổng hợp chấm công', '/cham-cong/tong-hop'],
      ['Thu nhập tăng thêm', '/cham-cong/thu-nhap-tang-them'],
      ['Danh mục chấm công', '/cham-cong/danh-muc'],
      ['Cài đặt điểm danh', '/cham-cong/cai-dat-diem-danh'],
      ['Đơn nghỉ phép của tôi', '/nghi-phep/don-cua-toi'],
      ['Duyệt nghỉ phép', '/nghi-phep/duyet'],
      ['Phép năm', '/nghi-phep/phep-nam'],
    ])
    expect(flattenNavItems().map((item) => item.path)).not.toContain(group.path)
    const menu = (...permissions: string[]) =>
      filterNavItems(navItems, (p) => permissions.includes(p))
        .find((i) => i.label === 'Chấm công, nghỉ phép')!
        .children!.map((c) => c.label)
    expect(menu(Permissions.AttendanceSelf, Permissions.LeaveRequest)).toEqual(['Điểm danh', 'Công của tôi', 'Lịch trực', 'Đơn nghỉ phép của tôi'])
    expect(menu(Permissions.AttendanceSelf, Permissions.AttendanceDepartment, Permissions.LeaveRequest, Permissions.LeaveApprove)).toEqual([
      'Điểm danh',
      'Công của tôi',
      'Lịch trực',
      'Bảng chấm công',
      'Theo dõi điểm danh',
      'Làm thêm giờ',
      'Đơn nghỉ phép của tôi',
      'Duyệt nghỉ phép',
    ])
    expect(menu(Permissions.AttendanceSelf, Permissions.AttendanceManage, Permissions.LeaveRequest)).toEqual([
      'Điểm danh',
      'Công của tôi',
      'Lịch trực',
      'Bảng chấm công',
      'Theo dõi điểm danh',
      'Làm thêm giờ',
      'Tổng hợp chấm công',
      'Thu nhập tăng thêm',
      'Danh mục chấm công',
      'Cài đặt điểm danh',
      'Đơn nghỉ phép của tôi',
    ])
    // Quyết định 89: Ban Giám đốc (chấm công) thấy Theo dõi điểm danh để xem dashboard, không thấy Bảng chấm công.
    expect(menu(Permissions.AttendanceSelf, Permissions.AttendanceOverview, Permissions.LeaveRequest)).toEqual([
      'Điểm danh',
      'Công của tôi',
      'Lịch trực',
      'Theo dõi điểm danh',
      'Làm thêm giờ',
      'Thu nhập tăng thêm',
      'Đơn nghỉ phép của tôi',
    ])
    // Quyết định 81d: nhân viên xem làm thêm giờ của mình ở Công của tôi, không có mục Làm thêm giờ; Trưởng khoa (duyệt), Ban Giám đốc
    // (duyệt làm thêm giờ của Trưởng khoa) có mục Làm thêm giờ dù không có quyền chấm công khoa/phòng.
    expect(menu(Permissions.AttendanceSelf)).toEqual(['Điểm danh', 'Công của tôi', 'Lịch trực'])
    expect(menu(Permissions.AttendanceSelf, Permissions.OvertimeApprove)).toEqual(['Điểm danh', 'Công của tôi', 'Lịch trực', 'Làm thêm giờ'])
    expect(menu(Permissions.OvertimeDirector)).toEqual(['Làm thêm giờ'])
    // Quyết định 81b: tài khoản màn hình điểm danh không có mục nào trong menu.
    expect(filterNavItems(navItems, (p) => p === Permissions.AttendanceStation).find((i) => i.label === 'Chấm công, nghỉ phép')).toBeUndefined()
    expect(menu(Permissions.LeaveManage)).toEqual(['Duyệt nghỉ phép', 'Phép năm'])
    // Quyết định 81c: người lập lịch trực, Phòng KHTH thấy Lịch trực kể cả khi tài khoản không có quyền chấm công của mình.
    expect(menu(Permissions.DutyPlan)).toEqual(['Lịch trực'])
    expect(menu(Permissions.DutyApprove, Permissions.LeaveRequest)).toEqual(['Lịch trực', 'Đơn nghỉ phép của tôi'])
    // Quyết định 73: Nhật ký hệ thống, Quản trị là mục chung của hệ thống, đứng cuối menu dưới nhãn "Hệ thống"; quyết định 79:
    // Hỗ trợ đứng cuối cùng.
    expect(navItems.filter((i) => i.section === 'system').map((i) => i.label)).toEqual(['Nhật ký hệ thống', 'Quản trị', 'Hỗ trợ'])
    expect(navItems.slice(0, -3).some((i) => i.section === 'system')).toBe(false)
  })

  it('quyết định 93: Trình ký văn bản là một mục riêng; ai soạn, ký, giao, ban hành hoặc theo dõi đều thấy; trang hồ sơ nằm dưới mục này', () => {
    const visible = (...permissions: string[]) => filterNavItems(navItems, (p) => permissions.includes(p)).some((i) => i.path === '/trinh-ky')
    for (const permission of [Permissions.DocumentsUse, Permissions.DocumentsAssign, Permissions.DocumentsIssue, Permissions.DocumentsMonitor]) {
      expect(visible(permission)).toBe(true)
    }
    expect(visible(Permissions.MeetingsUse, Permissions.ConsentsRead)).toBe(false)
    expect(navTrail(navItems, '/trinh-ky/doc-1').map((i) => i.label)).toEqual(['Trình ký văn bản'])
  })

  it('quyết định 85a, 85b, 85c: nhóm Phòng họp; nhân viên thấy Cuộc họp của tôi, Việc sau họp, Lịch phòng họp, Điểm danh họp; Phòng HCQT thấy thêm Duyệt đặt phòng, danh mục', () => {
    const group = navItems.find((i) => i.label === 'Phòng họp')!
    expect(group.children!.map((c) => [c.label, c.path])).toEqual([
      ['Cuộc họp của tôi', '/phong-hop/cua-toi'],
      ['Việc sau họp', '/phong-hop/viec-sau-hop'],
      ['Lịch phòng họp', '/phong-hop/lich-phong'],
      ['Điểm danh họp', '/phong-hop/diem-danh'],
      ['Duyệt đặt phòng', '/phong-hop/duyet-phong'],
      ['Phòng họp và nhóm mời', '/phong-hop/danh-muc'],
    ])
    expect(flattenNavItems().map((item) => item.path)).not.toContain(group.path)
    const menu = (...permissions: string[]) =>
      filterNavItems(navItems, (p) => permissions.includes(p))
        .find((i) => i.label === 'Phòng họp')
        ?.children!.map((c) => c.label)
    expect(menu(Permissions.MeetingsUse)).toEqual(['Cuộc họp của tôi', 'Việc sau họp', 'Lịch phòng họp', 'Điểm danh họp'])
    expect(menu(Permissions.MeetingsManage)).toEqual(['Cuộc họp của tôi', 'Việc sau họp', 'Lịch phòng họp', 'Điểm danh họp', 'Duyệt đặt phòng', 'Phòng họp và nhóm mời'])
    expect(menu(Permissions.ConsentsRead)).toBeUndefined()
    // Tài khoản màn hình phòng họp (quyết định 85b) không có menu Phòng họp: chỉ dùng trang màn hình.
    expect(menu(Permissions.MeetingsScreen)).toBeUndefined()
    // Quyết định 95: nhân viên chưa có quyền dùng phòng họp vẫn có Cuộc họp của tôi, Việc sau họp, Điểm danh họp (không có Lịch phòng họp).
    expect(menu(Permissions.LeaveRequest, STAFF_ACCESS)).toEqual(['Cuộc họp của tôi', 'Việc sau họp', 'Điểm danh họp'])
    // Trang tạo, sửa, chi tiết cuộc họp nằm dưới Cuộc họp của tôi: menu và đường dẫn vị trí đúng chỗ.
    expect(navTrail(navItems, '/phong-hop/cua-toi/m-1').map((i) => i.label)).toEqual(['Phòng họp', 'Cuộc họp của tôi'])
    expect(navTrail(navItems, '/phong-hop/cua-toi/tao-moi').map((i) => i.label)).toEqual(['Phòng họp', 'Cuộc họp của tôi'])
  })

  it('đường dẫn vị trí: nhóm rồi mục menu; trang con thuộc mục menu của nó; trang ngoài menu thì rỗng (quyết định 73)', () => {
    const labels = (pathname: string, items = navItems) => navTrail(items, pathname).map((i) => i.label)

    expect(labels('/')).toEqual(['Tổng quan'])
    expect(labels('/mau-phieu')).toEqual(['Ngoại trú', 'Mẫu phiếu'])
    expect(labels('/mau-phieu/m-1/phien-ban')).toEqual(['Ngoại trú', 'Mẫu phiếu'])
    expect(labels('/thiet-bi/tai-san/a-1')).toEqual(['Trang thiết bị', 'Tài sản'])
    expect(labels('/nhat-ky')).toEqual(['Nhật ký hệ thống'])
    expect(labels('/tai-khoan')).toEqual([])
    expect(labels('/bao-cao-x')).toEqual([])
    // Theo menu đã lọc quyền: mục không được thấy thì không có trên đường dẫn vị trí.
    expect(labels('/mau-phieu', filterNavItems(navItems, () => false))).toEqual([])
  })

  it('quản lý mẫu phiếu chỉ thấy Mẫu phiếu trong nhóm; báo cáo thấy Báo cáo thống kê, Xuất dữ liệu, Xuất PDF', () => {
    const consent = (granted: string[]) =>
      filterNavItems(navItems, (p) => granted.includes(p)).find((i) => i.label === 'Ngoại trú')?.children?.map((c) => c.label)

    expect(consent([Permissions.TemplatesRead])).toEqual(['Mẫu phiếu'])
    expect(consent([Permissions.ReportsRead, Permissions.ExportsRun])).toEqual(['Xuất dữ liệu', 'Xuất PDF', 'Báo cáo thống kê'])
    expect(consent([Permissions.NursingReportsSubmit])).toBeUndefined()
  })

  it('trang đang mở: chọn đúng mục, mở đúng nhóm, không nhận nhầm đường dẫn có cùng phần đầu', () => {
    expect(matchesNavPath('/mau-phieu', '/mau-phieu')).toBe(true)
    expect(matchesNavPath('/mau-phieu', '/mau-phieu/m-1')).toBe(true)
    expect(matchesNavPath('/bao-cao', '/bao-cao-khac')).toBe(false)
    expect(matchesNavPath('/', '/mau-phieu')).toBe(false)
    expect(matchesNavPath('/', '/')).toBe(true)

    expect(selectedNavKey(navItems, '/mau-phieu/m-1')).toBe('/mau-phieu')
    expect(selectedNavKey(navItems, '/phieu-dong-thuan/tao-moi')).toBe('/phieu-dong-thuan')
    expect(selectedNavKey(navItems, '/nguoi-benh/tiep-nhan')).toBe('/nguoi-benh')
    expect(selectedNavKey(navItems, '/')).toBe('/')
    expect(selectedNavKey(navItems, '/tai-khoan')).toBe('/tai-khoan')

    expect(openNavKeys(navItems, '/nguoi-benh/tiep-nhan')).toEqual(['/dong-thuan'])
    expect(openNavKeys(navItems, '/bao-cao')).toEqual(['/dong-thuan'])
    expect(openNavKeys(navItems, '/dieu-duong/dashboard')).toEqual(['/dieu-duong'])
    expect(openNavKeys(navItems, '/bao-cao-khac')).toEqual([])
    expect(openNavKeys(navItems, '/nhat-ky')).toEqual([])
    expect(openNavKeys(navItems, '/')).toEqual([])
  })

  it('báo cáo điều dưỡng: điều dưỡng thấy báo cáo của khoa, Phòng Điều dưỡng thấy dashboard (có bảng tổng hợp); cả hai thấy ủy quyền', () => {
    const nursing = (granted: string[]) =>
      filterNavItems(navItems, (p) => granted.includes(p)).find((i) => i.label === 'Báo cáo điều dưỡng')?.children?.map((c) => c.label)

    expect(nursing([Permissions.NursingReportsSubmit])).toEqual(['Báo cáo của khoa', 'Ủy quyền báo cáo'])
    // Quyết định 58: không còn mục "Tổng hợp hằng ngày", bảng tổng hợp nằm trong Dashboard.
    expect(nursing([Permissions.NursingReportsRead, Permissions.NursingReportsManage])).toEqual(['Dashboard', 'Ủy quyền báo cáo'])
    expect(flattenNavItems().map((item) => item.path)).not.toContain('/dieu-duong/tong-hop')
    expect(nursing([Permissions.ConsentsRead])).toBeUndefined()
  })

  it('nội kiểm: khoa và Khoa HSH thấy sổ và dashboard; quyền chỉ xem dashboard chỉ thấy Dashboard (quyết định 59)', () => {
    const qc = (granted: string[]) =>
      filterNavItems(navItems, (p) => granted.includes(p)).find((i) => i.label === 'Nội kiểm đường huyết')?.children?.map((c) => c.label)

    expect(qc([Permissions.QcRecord])).toEqual(['Sổ nội kiểm', 'Dashboard'])
    expect(qc([Permissions.QcReview, Permissions.QcManage])).toEqual(['Sổ nội kiểm', 'Dashboard', 'Máy đo và lô vật tư'])
    expect(qc([Permissions.QcMonitor])).toEqual(['Dashboard'])
    expect(qc([Permissions.ConsentsRead])).toBeUndefined()
  })

  it('trang thiết bị: mọi quyền thiết bị thấy Dashboard, Tài sản, Sửa chữa, Bảo trì định kỳ, Kiểm định, Điều chuyển; phòng quản lý, kỹ thuật viên, lãnh đạo thấy Kiểm kê, Thanh lý; chỉ phòng quản lý thấy Danh mục và tham số (quyết định 70, 74, 75)', () => {
    const equipment = (granted: string[]) =>
      filterNavItems(navItems, (p) => granted.includes(p)).find((i) => i.label === 'Trang thiết bị')?.children?.map((c) => c.label)
    const everyone = ['Dashboard', 'Tài sản', 'Sửa chữa', 'Bảo trì định kỳ', 'Kiểm định, bảo hiểm', 'Điều chuyển']

    expect(equipment([Permissions.EquipmentReport])).toEqual(everyone)
    expect(equipment([Permissions.EquipmentApprove])).toEqual(everyone)
    expect(equipment([Permissions.EquipmentRepair])).toEqual([...everyone, 'Kiểm kê', 'Thanh lý'])
    // Quyết định 91: Phòng TCKT, phòng quản lý thiết bị, lãnh đạo thấy Hao mòn tài sản; khoa, kỹ thuật viên không thấy.
    expect(equipment([Permissions.EquipmentDirector])).toEqual([...everyone, 'Kiểm kê', 'Thanh lý', 'Hao mòn tài sản'])
    expect(equipment([Permissions.EquipmentManage])).toEqual([...everyone, 'Kiểm kê', 'Thanh lý', 'Hao mòn tài sản', 'Danh mục và tham số'])
    expect(equipment([Permissions.EquipmentFinance])).toEqual([...everyone, 'Hao mòn tài sản'])
    expect(openNavKeys(navItems, '/thiet-bi/hao-mon')).toEqual(['/thiet-bi'])
    expect(equipment([Permissions.ConsentsRead])).toBeUndefined()
    expect(openNavKeys(navItems, '/thiet-bi/tai-san/a-1')).toEqual(['/thiet-bi'])
    expect(openNavKeys(navItems, '/thiet-bi/sua-chua/r-1')).toEqual(['/thiet-bi'])
    expect(openNavKeys(navItems, '/thiet-bi/bao-tri/m-1')).toEqual(['/thiet-bi'])
    expect(openNavKeys(navItems, '/thiet-bi/kiem-ke/k-1')).toEqual(['/thiet-bi'])
    expect(openNavKeys(navItems, '/thiet-bi/dieu-chuyen/dc-1')).toEqual(['/thiet-bi'])
    expect(openNavKeys(navItems, '/thiet-bi/thanh-ly/tl-1')).toEqual(['/thiet-bi'])
    expect(openNavKeys(navItems, '/thiet-bi/kiem-dinh')).toEqual(['/thiet-bi'])
    expect(navTrail(navItems, '/thiet-bi/dashboard').map((i) => i.label)).toEqual(['Trang thiết bị', 'Dashboard'])
  })

  it('mục cần một trong nhiều quyền: có một quyền là thấy, không có quyền nào thì ẩn', () => {
    const items = [{ path: '/a', label: 'A', permission: ['x', 'y'] as const }, { path: '/b', label: 'B', permission: [] as const }]

    expect(filterNavItems(items, (p) => p === 'y').map((i) => i.label)).toEqual(['A'])
    expect(filterNavItems(items, () => false).map((i) => i.label)).toEqual([])
  })
})

describe('safeRedirectPath', () => {
  it.each([
    [null, '/'],
    ['/quan-tri/nguoi-dung?page=2', '/quan-tri/nguoi-dung?page=2'],
    ['//trang-gia-mao.example', '/'],
    ['/\\trang-gia-mao.example', '/'],
    ['https://trang-gia-mao.example', '/'],
  ])('%s → %s', (input, expected) => {
    expect(safeRedirectPath(input)).toBe(expected)
  })

  it('quyết định 95: nhân viên là tài khoản có ít nhất một quyền không phải quyền màn hình', () => {
    expect(isStaffPermissions([])).toBe(false)
    expect(isStaffPermissions([Permissions.MeetingsScreen, Permissions.KioskUse, Permissions.CriticalDisplay, Permissions.AttendanceStation])).toBe(false)
    expect(isStaffPermissions([Permissions.LeaveRequest])).toBe(true)
    expect(isStaffPermissions([Permissions.AttendanceStation, Permissions.AttendanceSelf])).toBe(true)
  })

  it('quyết định 118: tài khoản đơn vị gửi mẫu không phải nhân viên, chỉ thấy Gửi mẫu CLS và Hỗ trợ', () => {
    const unit = [Permissions.SamplesRegister, Permissions.AccessRemote]
    // Quyền dùng từ ngoài mạng bệnh viện là nơi được dùng, không phải việc được làm: không làm tài khoản thành nhân viên.
    expect(isStaffPermissions(unit)).toBe(false)
    expect(isStaffPermissions([Permissions.AccessRemote])).toBe(false)
    expect(isStaffPermissions([Permissions.SamplesRead])).toBe(true)
    expect(isSampleUnitAccount(unit)).toBe(true)
    expect(isSampleUnitAccount([Permissions.SamplesRead, Permissions.SamplesManage])).toBe(false)
    expect(isSampleUnitAccount(undefined)).toBe(false)

    const menu = (...permissions: string[]) => filterNavItems(navItems, (p) => permissions.includes(p))
    const unitMenu = menu(...unit)
    expect(unitMenu.map((i) => i.label)).toEqual(['Gửi mẫu CLS', 'Hỗ trợ'])
    expect(unitMenu[0].children!.map((c) => [c.label, c.path])).toEqual([['Phiếu đăng ký', '/gui-mau-cls/phieu']])
    // Bệnh viện (bộ phận nhận mẫu) thấy thêm danh mục đơn vị gửi mẫu.
    const hospital = menu(Permissions.SamplesRead, Permissions.SamplesManage, STAFF_ACCESS).find((i) => i.label === 'Gửi mẫu CLS')!
    expect(hospital.children!.map((c) => [c.label, c.path])).toEqual([
      ['Phiếu đăng ký', '/gui-mau-cls/phieu'],
      ['Đơn vị gửi mẫu', '/gui-mau-cls/don-vi'],
    ])
    // Trang lập, sửa, chi tiết phiếu nằm dưới mục Phiếu đăng ký.
    expect(navTrail(navItems, '/gui-mau-cls/phieu/tao-moi').map((i) => i.label)).toEqual(['Gửi mẫu CLS', 'Phiếu đăng ký'])
    expect(selectedNavKey(navItems, '/gui-mau-cls/phieu/p-1/sua')).toBe('/gui-mau-cls/phieu')
  })
})
