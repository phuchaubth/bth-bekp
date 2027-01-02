import { Card, Col, Row } from 'antd'
import { Link } from 'react-router'
import { useFeatures } from '../../api/features'
import { filterNavItems, flattenNavItems, navItems } from '../../app/navigation'
import { useAuth } from '../../auth/authContext'
import { hasAnyPermission } from '../../auth/permissions'
import { OVERVIEW_SECTIONS } from './overviewSections'

/**
 * Số liệu các chức năng tài khoản được dùng (quyết định 143): mỗi chức năng một thẻ, không có quyền hoặc máy chủ chưa có tính năng thì
 * không có thẻ.
 */
export function ModuleOverview() {
  const { hasPermission } = useAuth()
  const features = useFeatures()
  const pages = flattenNavItems(filterNavItems(navItems, hasPermission, features))
  const sections = OVERVIEW_SECTIONS.filter(
    ({ permission, feature }) => (!feature || features[feature]) && hasAnyPermission(permission, hasPermission),
  )
  return (
    <Row gutter={[16, 16]}>
      {sections.map(({ navPath, links, Figures }) => {
        // Thẻ mang tên nhóm, hoặc tên một mục trong nhóm (biểu tượng của nhóm).
        const group = navItems.find((item) => item.path === navPath || item.children?.some((child) => child.path === navPath))!
        const nav = group.children?.find((child) => child.path === navPath) ?? group
        const page = links.map((path) => pages.find((item) => item.path === path)).find(Boolean)
        return (
          <Col key={navPath} xs={24} lg={12} xxl={8}>
            <Card
              size="small"
              role="group"
              aria-label={`Tổng quan ${nav.label}`}
              style={{ height: '100%' }}
              title={
                <span style={{ display: 'inline-flex', alignItems: 'center', gap: 8 }}>
                  <span aria-hidden style={{ display: 'inline-flex' }}>
                    {group.icon}
                  </span>
                  {nav.label}
                </span>
              }
              extra={
                page && (
                  <Link to={page.path} aria-label={page.label === nav.label ? `Xem ${nav.label}` : `Xem ${page.label} – ${nav.label}`} title={page.label}>
                    Xem
                  </Link>
                )
              }
            >
              <Figures />
            </Card>
          </Col>
        )
      })}
    </Row>
  )
}
