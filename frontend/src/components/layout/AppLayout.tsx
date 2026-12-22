import { MenuFoldOutlined, MenuOutlined, MenuUnfoldOutlined, PlusOutlined, QuestionCircleOutlined } from '@ant-design/icons'
import { Breadcrumb, Button, Drawer, Grid, Layout, Tooltip, type BreadcrumbProps } from 'antd'
import { useMemo, useState, type CSSProperties } from 'react'
import { Link, Outlet, useHref, useLocation, useNavigate } from 'react-router'
import { useDocSummary } from '../../api/documents'
import { useDutyCounts } from '../../api/duty'
import { useMeetingCounts } from '../../api/meetings'
import { useOvertimePending } from '../../api/overtime'
import { useRemoteAccessPendingCount } from '../../api/settings'
import { DOCUMENT_PERMISSIONS, filterNavItems, navItems, navTrail, type NavItem } from '../../app/navigation'
import { APP_NAME } from '../../app/product'
import { BORDER, SIDEBAR_BG, TEXT_SECONDARY } from '../../app/theme'
import { useAuth } from '../../auth/authContext'
import { Permissions, STAFF_ACCESS, hasAnyPermission, isSampleUnitAccount } from '../../auth/permissions'
import { CriticalAlertBanner } from '../../features/critical/CriticalAlertBanner'
import { HELP_PATH, helpTopicFor, helpUrl, sampleUnitHelpTopicFor } from '../../features/help/helpTopics'
import { BrandMark } from './BrandMark'
import { MaintenanceBanner } from './MaintenanceBanner'
import { DictationButton } from '../dictation/DictationButton'
import { ScreenWatermark } from './ScreenWatermark'
import { Sidebar } from './Sidebar'
import { usePushMessages } from './usePushMessages'

const { Header, Sider, Content, Footer } = Layout

const SIDER_WIDTH = 248
const SIDER_COLLAPSED_WIDTH = 72
/** Lựa chọn thu gọn menu bên trái, nhớ theo trình duyệt của máy (không phải dữ liệu, mất cũng không sao). */
export const SIDER_COLLAPSED_KEY = 'menu-trai-thu-gon'
const CONSENT_LIST_PATH = '/phieu-dong-thuan'
const CREATE_FORM_PATH = '/phieu-dong-thuan/tao-moi'

/** Nội dung căn giữa, rộng tối đa 1280 px (giống nhau giữa nội dung và chân trang). */
const CONTAINER: CSSProperties = { maxWidth: 1280, margin: '0 auto', width: '100%', boxSizing: 'border-box' }

/**
 * Đường dẫn vị trí: Tổng quan → nhóm → mục menu; mục menu là liên kết khi đang ở trang con của nó (hồ sơ, phiếu…). Tài khoản không
 * có trang Tổng quan (đơn vị gửi mẫu, quyết định 118) thì đường dẫn bắt đầu từ nhóm.
 */
function trailItems(trail: NavItem[], pathname: string, withHome: boolean): NonNullable<BreadcrumbProps['items']> {
  const home = pathname === '/' ? { title: <span aria-current="page">Tổng quan</span> } : { title: <Link to="/">Tổng quan</Link> }
  return [
    ...(withHome ? [home] : []),
    ...trail
      .filter((item) => item.path !== '/')
      .map((item) => {
        if (item.children) {
          return { title: item.label }
        }
        return pathname === item.path
          ? { title: <span aria-current="page">{item.label}</span> }
          : { title: <Link to={item.path}>{item.label}</Link> }
      }),
  ]
}

function readCollapsed(): boolean {
  try {
    return localStorage.getItem(SIDER_COLLAPSED_KEY) === '1'
  } catch {
    return false
  }
}

function saveCollapsed(collapsed: boolean) {
  try {
    localStorage.setItem(SIDER_COLLAPSED_KEY, collapsed ? '1' : '0')
  } catch {
    // Trình duyệt chặn lưu: chỉ thu gọn trong lần mở trang này.
  }
}

/**
 * Bố cục chung (quyết định 73, phương án giao diện 3): menu bên trái nền xanh đậm (máy tính: cột cố định, thu gọn được còn cột
 * biểu tượng; điện thoại, máy tính bảng: nút ☰ mở ngăn kéo), thanh trên trắng có đường dẫn vị trí, nút Hướng dẫn (quyết định 79)
 * và nút Lập phiếu mới. Nội dung căn giữa, rộng tối đa 1280 px.
 */
export function AppLayout() {
  usePushMessages()
  const screens = Grid.useBreakpoint()
  const isDesktop = screens.lg ?? true
  const [drawerOpen, setDrawerOpen] = useState(false)
  const [collapsed, setCollapsed] = useState(readCollapsed)
  const toggleCollapsed = () => {
    setCollapsed(!collapsed)
    saveCollapsed(!collapsed)
  }
  const navigate = useNavigate()
  const { pathname } = useLocation()
  const { user, hasPermission } = useAuth()

  const visibleItems = useMemo(() => filterNavItems(navItems, hasPermission), [hasPermission])
  // Quyết định 85a: số việc cần chú ý của phòng họp trên menu (lời mời chưa trả lời, người dự thay chờ duyệt, phòng không được duyệt,
  // cuộc họp có thay đổi chưa xem; Phòng HCQT: đặt phòng chờ duyệt). Quyết định 85c: biên bản chờ chủ trì duyệt, cuộc họp chưa chốt điểm
  // danh; việc sau họp mới giao, sắp đến hạn, quá hạn và việc đã báo xong chờ xác nhận.
  const usesMeetings = hasPermission(Permissions.MeetingsUse) || hasPermission(Permissions.MeetingsManage) || hasPermission(STAFF_ACCESS)
  const meetingCounts = useMeetingCounts(usesMeetings).data
  // Quyết định 81c: lịch trực có đề nghị đổi trực chờ tôi trả lời; Phòng KHTH: đổi trực chờ duyệt, lịch khoa chờ duyệt.
  const usesDuty =
    hasPermission(Permissions.AttendanceSelf) || hasPermission(Permissions.DutyPlan) || hasPermission(Permissions.DutyApprove)
  const dutyCounts = useDutyCounts(usesDuty).data
  // Quyết định 81d: đề nghị làm thêm giờ chờ tôi duyệt (Trưởng khoa/phòng, Ban Giám đốc).
  const approvesOvertime = hasPermission(Permissions.OvertimeApprove) || hasPermission(Permissions.OvertimeDirector)
  const overtimePending = useOvertimePending(approvesOvertime, true).data
  // Quyết định 92: yêu cầu dùng từ ngoài mạng bệnh viện chờ quản trị duyệt.
  const remotePending = useRemoteAccessPendingCount(hasPermission(Permissions.SettingsManage)).data
  // Quyết định 93: hồ sơ trình ký chờ tôi xử lý (nhận việc, soạn, sửa hồ sơ bị trả lại, ký, ban hành).
  const docSummary = useDocSummary(hasAnyPermission(DOCUMENT_PERMISSIONS, hasPermission)).data
  const badges = useMemo(
    () =>
      meetingCounts || dutyCounts || overtimePending || remotePending || docSummary
        ? {
            ...(meetingCounts
              ? {
                  '/phong-hop/cua-toi':
                    meetingCounts.pendingInvitations +
                    meetingCounts.substitutesToDecide +
                    meetingCounts.roomsRejected +
                    meetingCounts.changed +
                    meetingCounts.minutesToApprove +
                    meetingCounts.attendanceToLock,
                  '/phong-hop/viec-sau-hop': meetingCounts.tasksToDo + meetingCounts.tasksToConfirm,
                  '/phong-hop/duyet-phong': meetingCounts.roomRequests,
                }
              : {}),
            ...(dutyCounts
              ? { '/cham-cong/lich-truc': dutyCounts.swapsToAnswer + dutyCounts.swapsToApprove + dutyCounts.rostersToApprove }
              : {}),
            ...(overtimePending ? { '/cham-cong/lam-them-gio': overtimePending.length } : {}),
            ...(remotePending ? { '/quan-tri/cau-hinh': remotePending.count } : {}),
            ...(docSummary ? { '/trinh-ky': docSummary.todo } : {}),
          }
        : undefined,
    [meetingCounts, dutyCounts, overtimePending, remotePending, docSummary],
  )
  const trail = navTrail(visibleItems, pathname)
  // Lập phiếu là việc hằng ngày của khoa: nút luôn ở thanh trên với ai lập được phiếu (trang danh sách phiếu, trang lập phiếu
  // đã có nút riêng).
  const showCreate = hasPermission(Permissions.ConsentsCreate) && pathname !== CONSENT_LIST_PATH && pathname !== CREATE_FORM_PATH
  const compactCreate = screens.sm === false
  // Quyết định 79: nút Hướng dẫn mở đúng mục hướng dẫn của trang đang dùng, ở thẻ mới để không mất dữ liệu đang nhập.
  // Tài khoản đơn vị gửi mẫu (quyết định 118) chỉ đọc phần Gửi mẫu cận lâm sàng của hướng dẫn.
  const helpHref = useHref(helpUrl(isSampleUnitAccount(user?.permissions) ? sampleUnitHelpTopicFor(pathname) : helpTopicFor(pathname)))

  const onNavigate = (path: string) => {
    navigate(path)
    setDrawerOpen(false)
  }

  return (
    <Layout hasSider={isDesktop} style={{ minHeight: '100vh' }}>
      {isDesktop && (
        // Cột tối kéo hết chiều cao trang (cả khi trang dài, khi in); menu bên trong bám màn hình khi cuộn.
        <Sider width={SIDER_WIDTH} collapsedWidth={SIDER_COLLAPSED_WIDTH} collapsible collapsed={collapsed} trigger={null}>
          <div style={{ position: 'sticky', top: 0, height: '100vh' }}>
            <Sidebar items={visibleItems} pathname={pathname} onNavigate={onNavigate} collapsed={collapsed} badges={badges} />
          </div>
        </Sider>
      )}
      {!isDesktop && (
        <Drawer
          placement="left"
          open={drawerOpen}
          onClose={() => setDrawerOpen(false)}
          size={280}
          closable={false}
          styles={{ body: { padding: 0, background: SIDEBAR_BG } }}
        >
          <Sidebar items={visibleItems} pathname={pathname} onNavigate={onNavigate} onClose={() => setDrawerOpen(false)} badges={badges} />
        </Drawer>
      )}
      <Layout style={{ minWidth: 0 }}>
        <Header
          style={{
            position: 'sticky',
            top: 0,
            zIndex: 20,
            display: 'flex',
            alignItems: 'center',
            gap: isDesktop ? 16 : 8,
            paddingInline: isDesktop ? 24 : 12,
            lineHeight: 'normal',
            borderBottom: `1px solid ${BORDER}`,
          }}
        >
          {!isDesktop && (
            <>
              <Button type="text" icon={<MenuOutlined />} aria-label="Mở menu" onClick={() => setDrawerOpen(true)} />
              <Link to="/" style={{ minWidth: 0, display: 'flex', alignItems: 'center', gap: 8, color: 'inherit', textDecoration: 'none' }}>
                <BrandMark size={28} />
                <span style={{ fontSize: 15, fontWeight: 600, overflow: 'hidden', textOverflow: 'ellipsis', whiteSpace: 'nowrap' }}>{APP_NAME}</span>
              </Link>
            </>
          )}
          {isDesktop && (
            <Tooltip title={collapsed ? 'Mở rộng menu' : 'Thu gọn menu'} placement="bottomLeft">
              <Button
                type="text"
                icon={collapsed ? <MenuUnfoldOutlined /> : <MenuFoldOutlined />}
                aria-label={collapsed ? 'Mở rộng menu' : 'Thu gọn menu'}
                onClick={toggleCollapsed}
                style={{ marginInlineStart: -8 }}
              />
            </Tooltip>
          )}
          {isDesktop && trail.length > 0 && <Breadcrumb aria-label="Vị trí" items={trailItems(trail, pathname, hasPermission(STAFF_ACCESS))} />}
          <div style={{ flex: '1 1 auto' }} />
          {pathname !== HELP_PATH && (
            <Tooltip
              title={
                <>
                  Mở hướng dẫn của trang này
                  <br />ở thẻ mới
                </>
              }
              placement="bottomRight"
            >
              <Button
                icon={<QuestionCircleOutlined />}
                href={helpHref}
                target="_blank"
                rel="noopener"
                aria-label={compactCreate ? 'Hướng dẫn' : undefined}
              >
                {compactCreate ? null : 'Hướng dẫn'}
              </Button>
            </Tooltip>
          )}
          {showCreate && (
            <Button
              type="primary"
              icon={<PlusOutlined />}
              aria-label={compactCreate ? 'Lập phiếu mới' : undefined}
              onClick={() => navigate(CREATE_FORM_PATH)}
            >
              {compactCreate ? null : 'Lập phiếu mới'}
            </Button>
          )}
        </Header>
        {/* Quyết định 53: tài khoản có quyền bảo trì vẫn làm việc khi đang bảo trì, thấy dải báo này. */}
        <MaintenanceBanner />
        {/* Quyết định 60: kết quả nguy cấp gửi đến khoa (dải đỏ chớp tắt, chuông), hồ sơ quá hạn báo của khoa báo. */}
        <CriticalAlertBanner />
        {/* Content là thẻ <main> duy nhất của trang (trước đây có thêm một <main> lồng bên trong). */}
        <Content style={{ padding: isDesktop ? '20px 24px' : 16 }}>
          <div style={CONTAINER}>
            <Outlet />
          </div>
        </Content>
        <Footer style={{ padding: '12px 24px 20px', textAlign: 'center', color: TEXT_SECONDARY, fontSize: 12 }}>
          Dữ liệu minh họa là dữ liệu giả lập. Không nhập thông tin người bệnh thật trên môi trường thử nghiệm.
        </Footer>
      </Layout>
      {/* Quyết định 115: watermark người đang đăng nhập và giờ hiện tại trên mọi trang có menu. */}
      <ScreenWatermark />
      {/* Quyết định 136: nút micro nhập bằng giọng nói cho ô nhập chữ đang gõ (quản trị bật mới có). */}
      <DictationButton />
    </Layout>
  )
}
