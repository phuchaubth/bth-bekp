import { CloseOutlined, ExperimentOutlined, LogoutOutlined, UserOutlined } from '@ant-design/icons'
import { Badge, Button, ConfigProvider, Dropdown, Menu, Tooltip, type MenuProps } from 'antd'
import { useState } from 'react'
import { Link } from 'react-router'
import { accountDepartments } from '../../api/auth'
import { useSampleContext } from '../../api/sampleRegistrations'
import { openNavKeys, selectedNavKey, type NavItem } from '../../app/navigation'
import { APP_NAME, APP_TAGLINE } from '../../app/product'
import { SIDEBAR_BG } from '../../app/theme'
import { useAuth } from '../../auth/authContext'
import { STAFF_ACCESS, isSampleUnitAccount } from '../../auth/permissions'
import { FestiveLine } from '../../features/festive/FestiveDecor'
import { useFestive } from '../../features/festive/festivePreview'
import type { FestiveTheme } from '../../features/festive/festiveThemes'
import { PersonAvatar } from '../PersonAvatar'
import { departmentSummary } from './accountLabels'
import { BrandMark } from './BrandMark'

/** Chữ phụ trên nền xanh đậm: đạt 7:1. */
const ON_DARK_SECONDARY = '#9fb3c8'
const ON_DARK_DIVIDER = '1px solid #1f3b5c'
/** Trên nền màu dịp lễ (quyết định 159). */
const FESTIVE_DIVIDER = '1px solid rgba(255, 255, 255, 0.18)'

const festiveMenu = (theme: FestiveTheme) => ({
  darkItemBg: theme.sidebar,
  darkPopupBg: theme.sidebar,
  darkSubMenuItemBg: theme.sidebarDeep,
  darkItemHoverBg: theme.selected,
  darkItemSelectedBg: theme.selected,
})

type MenuItem = NonNullable<MenuProps['items']>[number]

/** Số việc cần chú ý của mục menu; nhóm cộng số của các mục con (nhóm đang đóng vẫn thấy). */
function badgeOf(item: NavItem, badges: Record<string, number>): number {
  return item.children ? item.children.reduce((sum, child) => sum + badgeOf(child, badges), 0) : (badges[item.path] ?? 0)
}

/** Tên dài hơn chừng này không vừa một dòng của menu: cho xuống dòng thay vì cắt bớt chữ (quyết định 176). */
const ONE_LINE_LABEL = 26

const labelText = (label: string) =>
  label.length > ONE_LINE_LABEL ? (
    <span style={{ display: 'inline-block', whiteSpace: 'normal', lineHeight: 1.35, verticalAlign: 'middle' }}>{label}</span>
  ) : (
    label
  )

/** Nhãn mục menu kèm số việc cần chú ý (quyết định 85a: lời mời họp chưa trả lời, đặt phòng chờ duyệt…). */
function itemLabel(item: NavItem, count: number) {
  if (count <= 0) {
    return labelText(item.label)
  }
  return (
    <span style={{ display: 'inline-flex', alignItems: 'center', justifyContent: 'space-between', gap: 8, width: '100%' }}>
      <span style={{ overflow: 'hidden', textOverflow: 'ellipsis' }}>{labelText(item.label)}</span>
      {/* Nhóm có mũi tên mở nhóm ở mép phải: số đứng lùi vào để không đè mũi tên. */}
      <Badge count={count} size="small" overflowCount={99} title={`${count} việc cần chú ý`} style={item.children ? { marginInlineEnd: 30 } : undefined} />
    </span>
  )
}

/**
 * Mục menu; Nhật ký, Quản trị đứng cuối dưới nhãn "Hệ thống" (quyết định 73). Menu thu gọn chỉ có biểu tượng nên nhãn nhóm
 * thay bằng đường kẻ.
 */
function toMenuItems(items: NavItem[], collapsed: boolean, badges: Record<string, number> = {}): MenuItem[] {
  const toItem = (item: NavItem): MenuItem => ({
    key: item.path,
    icon: item.icon,
    label: itemLabel(item, badgeOf(item, badges)),
    children: item.children?.map(toItem),
  })
  const main = items.filter((item) => item.section !== 'system').map(toItem)
  const system = items.filter((item) => item.section === 'system').map(toItem)
  if (system.length === 0) {
    return main
  }
  if (collapsed) {
    return [...main, { type: 'divider' }, ...system]
  }
  return [
    ...main,
    {
      type: 'group',
      key: 'he-thong',
      label: <span style={{ fontSize: 11, fontWeight: 600, letterSpacing: '0.06em', textTransform: 'uppercase' }}>Hệ thống</span>,
      children: system,
    },
  ]
}

interface SidebarProps {
  /** Mục menu tài khoản được thấy (đã lọc theo quyền). */
  items: NavItem[]
  pathname: string
  onNavigate: (path: string) => void
  /** Menu thu gọn (máy tính): chỉ còn biểu tượng, di chuột hiện tên, nhóm mở thành danh sách bên cạnh. */
  collapsed?: boolean
  /** Có khi menu nằm trong ngăn kéo (điện thoại, máy tính bảng): nút đóng ở góc trên. */
  onClose?: () => void
  /** Số việc cần chú ý theo đường dẫn mục menu (ví dụ lời mời họp chưa trả lời). */
  badges?: Record<string, number>
}

/**
 * Menu bên trái nền xanh đậm (quyết định 73, phương án giao diện 3): tên phần mềm và khoa, menu theo nhóm (nhóm chứa trang đang
 * xem tự mở, mục đang xem nền xanh ngọc), cuối cùng là tài khoản (menu tài khoản) và nút Đăng xuất. Dùng chung cho máy tính
 * (cột cố định bên trái, thu gọn được) và điện thoại (ngăn kéo).
 */
export function Sidebar({ items, pathname, onNavigate, collapsed = false, onClose, badges }: SidebarProps) {
  const { user, logout, hasPermission } = useAuth()
  const departmentNames = accountDepartments(user).map((d) => d.name)
  // Tài khoản đơn vị gửi mẫu (quyết định 118) không thuộc khoa/phòng nào: dòng dưới tên phần mềm ghi tên đơn vị gửi mẫu.
  const isSampleUnit = isSampleUnitAccount(user?.permissions)
  const sampleUnitName = useSampleContext(isSampleUnit).data?.unit?.name
  const scopeNames = isSampleUnit ? (sampleUnitName ? [sampleUnitName] : []) : departmentNames
  const scopeLabel = isSampleUnit ? (sampleUnitName ?? 'Đơn vị gửi mẫu') : departmentSummary(departmentNames)
  const roleNames = (user?.roles ?? []).map((r) => r.name).join(', ')

  // Nhóm đang mở do người dùng chọn; khi sang trang thuộc nhóm khác (bấm liên kết trong trang) thì mở thêm nhóm đó. Tải lại trang thì
  // nhóm của mục chỉ có khi máy chủ có tính năng hiện ra sau, lúc đó mới mở (quyết định 202: nhóm Nội trú).
  const pageGroups = openNavKeys(items, pathname)
  const page = [pathname, ...pageGroups].join(' ')
  const [open, setOpen] = useState({ page, keys: pageGroups })
  let openKeys = open.keys
  if (open.page !== page) {
    openKeys = [...new Set([...open.keys, ...pageGroups])]
    setOpen({ page, keys: openKeys })
  }
  // Menu thu gọn: nhóm mở thành danh sách bên cạnh, giữ riêng để mở rộng lại thì các nhóm đang mở vẫn như trước.
  const [popupKeys, setPopupKeys] = useState<string[]>([])

  const accountMenu: MenuProps = {
    items: [
      { key: 'account', icon: <UserOutlined />, label: 'Tài khoản của tôi' },
      // Việc kiểm thử của tôi (quyết định 49) là việc của nhân viên: tài khoản đơn vị gửi mẫu không có.
      ...(hasPermission(STAFF_ACCESS) ? [{ key: 'testing', icon: <ExperimentOutlined />, label: 'Việc kiểm thử của tôi' }] : []),
      { type: 'divider' },
      { key: 'logout', icon: <LogoutOutlined />, label: 'Đăng xuất', danger: true },
    ],
    onClick: ({ key }) => {
      if (key === 'account') {
        onNavigate('/tai-khoan')
      } else if (key === 'testing') {
        onNavigate('/kiem-thu')
      } else if (key === 'logout') {
        void logout()
      }
    },
  }

  const festive = useFestive()?.theme
  const divider = festive ? FESTIVE_DIVIDER : ON_DARK_DIVIDER
  const avatar = <PersonAvatar userId={user?.id} name={user?.fullName} background="#24476f" />

  return (
    <div style={{ display: 'flex', flexDirection: 'column', height: '100%', background: festive?.sidebar ?? SIDEBAR_BG }}>
      <div
        style={{
          display: 'flex',
          alignItems: 'center',
          justifyContent: collapsed ? 'center' : undefined,
          gap: 4,
          minHeight: 64,
          padding: collapsed ? '10px 0' : '10px 8px 10px 16px',
          borderBottom: divider,
        }}
      >
        <Link
          to="/"
          aria-label={collapsed ? `${APP_NAME} – ${isSampleUnit ? 'Phiếu đăng ký gửi mẫu' : 'Tổng quan'}` : undefined}
          onClick={(e) => {
            e.preventDefault()
            onNavigate('/')
          }}
          style={{ flex: collapsed ? 'none' : '1 1 auto', minWidth: 0, display: 'flex', alignItems: 'center', gap: 10, color: '#ffffff', textDecoration: 'none' }}
        >
          <BrandMark size={32} onDark />
          {!collapsed && (
            <span style={{ minWidth: 0, display: 'flex', flexDirection: 'column', lineHeight: 1.25 }}>
              <span title={`${APP_NAME} – ${APP_TAGLINE}`} style={{ fontSize: 15, fontWeight: 600 }}>
                {APP_NAME}
              </span>
              <span
                title={scopeNames.join(', ') || undefined}
                style={{ fontSize: 12, color: ON_DARK_SECONDARY, overflow: 'hidden', textOverflow: 'ellipsis', whiteSpace: 'nowrap' }}
              >
                {scopeLabel}
              </span>
            </span>
          )}
        </Link>
        {onClose && <Button type="text" className="sidebar-button" icon={<CloseOutlined />} aria-label="Đóng menu" onClick={onClose} />}
      </div>
      <nav
        aria-label="Điều hướng chính"
        style={{ flex: '1 1 auto', minHeight: 0, overflowY: 'auto', overflowX: 'hidden', padding: '8px 0 12px', scrollbarColor: '#2c4a6b transparent' }}
      >
        {/* Quyết định 159: dịp lễ đổi màu menu; ngoài dịp thì theo giao diện chung. */}
        <ConfigProvider theme={festive && { components: { Menu: festiveMenu(festive) } }}>
          <Menu
            mode="inline"
            theme="dark"
            selectedKeys={[selectedNavKey(items, pathname)]}
            openKeys={collapsed ? popupKeys : openKeys}
            onOpenChange={(keys) => (collapsed ? setPopupKeys(keys) : setOpen({ page, keys }))}
            items={toMenuItems(items, collapsed, badges)}
            onClick={({ key }) => onNavigate(key)}
            style={{ borderInlineEnd: 0 }}
          />
        </ConfigProvider>
      </nav>
      <FestiveLine collapsed={collapsed} />
      <div
        style={{
          display: 'flex',
          flexDirection: collapsed ? 'column' : 'row',
          alignItems: 'center',
          gap: 4,
          padding: collapsed ? '10px 0 12px' : '10px 8px 12px',
          borderTop: divider,
        }}
      >
        <Dropdown menu={accountMenu} trigger={['click']} placement="topLeft">
          <Button
            type="text"
            className="sidebar-button"
            aria-label="Tài khoản"
            title={collapsed ? user?.fullName : undefined}
            style={{
              flex: collapsed ? 'none' : '1 1 auto',
              minWidth: 0,
              height: 'auto',
              padding: collapsed ? 4 : '6px 8px',
              justifyContent: 'flex-start',
              gap: 10,
            }}
          >
            {avatar}
            {!collapsed && (
              <span style={{ minWidth: 0, display: 'flex', flexDirection: 'column', alignItems: 'flex-start', lineHeight: 1.3 }}>
                <span style={{ maxWidth: '100%', color: '#ffffff', fontWeight: 500, overflow: 'hidden', textOverflow: 'ellipsis', whiteSpace: 'nowrap' }}>
                  {user?.fullName}
                </span>
                {roleNames && (
                  <span style={{ maxWidth: '100%', fontSize: 12, color: ON_DARK_SECONDARY, overflow: 'hidden', textOverflow: 'ellipsis', whiteSpace: 'nowrap' }}>
                    {roleNames}
                  </span>
                )}
              </span>
            )}
          </Button>
        </Dropdown>
        <Tooltip title="Đăng xuất" placement={collapsed ? 'right' : 'top'}>
          <Button type="text" className="sidebar-button" icon={<LogoutOutlined />} aria-label="Đăng xuất" onClick={() => void logout()} />
        </Tooltip>
      </div>
    </div>
  )
}
