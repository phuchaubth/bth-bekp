import { Alert, Card, Col, Flex, Input, Row, Segmented, Select, Space, Table, Tabs, Tag, Typography, type TableColumnsType } from 'antd'
import { Link, useSearchParams } from 'react-router'
import { useDepartments } from '../../api/admin'
import {
  MAINTENANCE_VIEW_LABELS,
  useMaintenanceOrders,
  useMaintenancePlans,
  useMaintenanceSummary,
  type MaintenanceListItem,
  type MaintenanceView,
} from '../../api/equipmentMaintenance'
import { StatTile } from '../../components/DashboardCards'
import { PageHeader } from '../../components/PageHeader'
import { formatDateTime } from '../../utils/format'
import { errorMessage } from '../../utils/formErrors'
import { useEquipmentAccess } from './equipmentAccess'
import './equipment.css'
import { WAREHOUSE_LABEL } from './EquipmentParts'
import { MaintenanceDue, MaintenanceStatusTag } from './MaintenanceParts'
import { MaintenancePlansTab } from './MaintenancePlans'

const PAGE_SIZE = 20
const VIEWS = Object.keys(MAINTENANCE_VIEW_LABELS) as MaintenanceView[]

function OrdersTab() {
  const [params, setParams] = useSearchParams()
  const access = useEquipmentAccess()
  const rawView = params.get('xem') as MaintenanceView | null
  const view: MaintenanceView = rawView && VIEWS.includes(rawView) ? rawView : 'Open'
  const search = params.get('q') ?? ''
  const departmentId = params.get('khoa') ?? undefined
  const planId = params.get('kehoach') ?? undefined
  const page = Math.max(1, Number(params.get('trang')) || 1)
  const orders = useMaintenanceOrders({ search, view, departmentId, planId, page, pageSize: PAGE_SIZE })
  const summary = useMaintenanceSummary()
  const departments = useDepartments(true)
  const plans = useMaintenancePlans(access.seesAll)

  const setParam = (changes: Record<string, string | undefined>) => {
    const next = new URLSearchParams(params)
    for (const [key, value] of Object.entries(changes)) {
      if (value) next.set(key, value)
      else next.delete(key)
    }
    if (!('trang' in changes)) next.delete('trang')
    setParams(next, { replace: true })
  }

  // Bảng vừa màn hình 1366 px có menu bên trái (quyết định 77): người làm, lúc làm ghi dưới trạng thái.
  const columns: TableColumnsType<MaintenanceListItem> = [
    {
      title: 'Số phiếu',
      render: (_, row) => (
        <Link to={`/thiet-bi/bao-tri/${row.id}`} style={{ whiteSpace: 'nowrap' }}>
          {row.number}
        </Link>
      ),
    },
    {
      title: 'Thiết bị',
      render: (_, row) => (
        <>
          <div style={{ whiteSpace: 'nowrap' }}>{row.assetCode}</div>
          <Typography.Text type="secondary" style={{ fontSize: 12 }}>
            {row.assetName}
          </Typography.Text>
        </>
      ),
    },
    { title: 'Khoa', render: (_, row) => row.departmentName ?? WAREHOUSE_LABEL },
    { title: 'Kế hoạch', dataIndex: 'planName' },
    { title: 'Hạn', render: (_, row) => <MaintenanceDue due={row.dueDate} overdue={row.overdue} /> },
    {
      title: 'Trạng thái, người làm',
      render: (_, row) => (
        <>
          <Space size={4} wrap>
            <MaintenanceStatusTag status={row.status} />
            {row.failedItems > 0 ? <Tag color="warning">{`${row.failedItems} mục không đạt`}</Tag> : null}
          </Space>
          {row.closedByName ? (
            <div>
              <Typography.Text type="secondary" style={{ fontSize: 12 }}>
                {`${row.closedByName}, `}
                <span style={{ whiteSpace: 'nowrap' }}>{formatDateTime(row.closedAtUtc)}</span>
              </Typography.Text>
            </div>
          ) : null}
        </>
      ),
    },
  ]

  const s = summary.data
  return (
    <>
      {summary.isError ? <Alert type="error" showIcon title={errorMessage(summary.error)} style={{ marginBottom: 16 }} /> : null}
      {s ? (
        <Row gutter={[12, 12]} style={{ marginBottom: 16 }}>
          <Col xs={12} md={6}>
            <StatTile label="Chưa làm" value={s.open}>
              Phiếu đến kỳ, chưa làm
            </StatTile>
          </Col>
          <Col xs={12} md={6}>
            <StatTile label="Quá hạn" value={<span style={{ color: s.overdue > 0 ? 'var(--ant-color-error, #cf1322)' : undefined }}>{s.overdue}</span>}>
              Chưa làm, đã qua ngày đến hạn
            </StatTile>
          </Col>
          <Col xs={12} md={6}>
            <StatTile label="Tuân thủ 90 ngày" value={s.complianceRate === null ? '—' : `${s.complianceRate.toLocaleString('vi-VN')}%`}>
              {s.due === 0 ? 'Chưa có phiếu đến hạn' : `Làm đúng hạn ${s.doneOnTime}/${s.due} phiếu đến hạn`}
            </StatTile>
          </Col>
          <Col xs={12} md={6}>
            <StatTile label="Đã làm 90 ngày" value={s.done}>
              {`Bỏ qua ${s.skipped}, ${s.failedItems} mục không đạt`}
            </StatTile>
          </Col>
        </Row>
      ) : null}
      <Flex gap={12} wrap style={{ marginBottom: 16 }} align="center">
        <Segmented
          className="equipment-views"
          value={view}
          options={VIEWS.map((v) => ({ value: v, label: MAINTENANCE_VIEW_LABELS[v] }))}
          onChange={(value) => setParam({ xem: value === 'Open' ? undefined : value })}
        />
        <Input.Search
          key={search}
          allowClear
          defaultValue={search}
          placeholder="Số phiếu, mã, tên thiết bị, kế hoạch"
          style={{ width: 300, maxWidth: '100%' }}
          onSearch={(value) => setParam({ q: value.trim() || undefined })}
          aria-label="Tìm phiếu bảo trì"
        />
        {access.seesAll ? (
          <>
            <Select
              allowClear
              showSearch
              optionFilterProp="label"
              placeholder="Mọi khoa"
              style={{ minWidth: 200 }}
              options={(departments.data ?? []).map((d) => ({ value: d.id, label: d.name }))}
              value={departmentId}
              onChange={(value: string | undefined) => setParam({ khoa: value })}
              aria-label="Khoa"
            />
            <Select
              allowClear
              showSearch
              optionFilterProp="label"
              placeholder="Mọi kế hoạch"
              style={{ minWidth: 220 }}
              options={(plans.data ?? []).map((p) => ({ value: p.id, label: p.name }))}
              value={planId}
              onChange={(value: string | undefined) => setParam({ kehoach: value })}
              aria-label="Kế hoạch"
            />
          </>
        ) : null}
      </Flex>
      {orders.isError ? <Alert type="error" showIcon title={errorMessage(orders.error)} style={{ marginBottom: 16 }} /> : null}
      <Table
        rowKey="id"
        columns={columns}
        dataSource={orders.data?.items}
        loading={orders.isFetching}
        // Chữ dài xuống dòng để bảng vừa màn hình 1366 px có menu bên trái; màn hình hẹp hơn 860 px mới cuộn ngang.
        scroll={{ x: 860 }}
        pagination={{
          current: page,
          pageSize: PAGE_SIZE,
          total: orders.data?.totalCount ?? 0,
          showSizeChanger: false,
          showTotal: (total) => `${total} phiếu`,
          onChange: (next) => setParam({ trang: next > 1 ? String(next) : undefined }),
        }}
        locale={{ emptyText: view === 'Open' ? 'Không có phiếu bảo trì đến kỳ.' : 'Không có phiếu nào.' }}
      />
    </>
  )
}

/**
 * Bảo trì định kỳ (quyết định 70, phần 70c): phiếu bảo trì đến kỳ (khoa thấy phiếu của khoa mình), số liệu tuân thủ 90 ngày; tab Kế
 * hoạch cho Phòng CNTT (lập, sửa), kỹ thuật viên, lãnh đạo (xem).
 */
export function MaintenancePage() {
  const [params, setParams] = useSearchParams()
  const access = useEquipmentAccess()
  const tab = access.seesAll && params.get('tab') === 'ke-hoach' ? 'plans' : 'orders'
  return (
    <>
      <PageHeader title="Bảo trì định kỳ" />
      <Typography.Paragraph type="secondary">
        Phiếu bảo trì tự sinh trước ngày đến hạn cho thiết bị đang sử dụng theo kế hoạch. Kỹ thuật viên mở phiếu (hoặc quét tem thiết bị),
        ghi Đạt, Không đạt cho từng mục rồi hoàn thành.
      </Typography.Paragraph>
      <Card>
        {access.seesAll ? (
          <Tabs
            activeKey={tab}
            onChange={(key) => setParams(key === 'plans' ? { tab: 'ke-hoach' } : {}, { replace: true })}
            items={[
              { key: 'orders', label: 'Phiếu bảo trì', children: <OrdersTab /> },
              { key: 'plans', label: 'Kế hoạch', children: <MaintenancePlansTab manage={access.manage} /> },
            ]}
          />
        ) : (
          <OrdersTab />
        )}
      </Card>
    </>
  )
}
