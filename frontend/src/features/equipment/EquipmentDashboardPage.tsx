import { Alert, Card, Col, Flex, Row, Segmented, Table, Typography, type TableColumnsType } from 'antd'
import type { ReactNode } from 'react'
import { Link, useSearchParams } from 'react-router'
import { EQUIPMENT_GROUP_LABELS, EQUIPMENT_GROUPS, formatMoney, type EquipmentGroup } from '../../api/equipment'
import { useEquipmentDashboard } from '../../api/equipmentDashboard'
import { useDepreciationAlerts } from '../../api/equipmentDepreciation'
import { INSPECTION_KIND_LABELS, type InspectionListItem } from '../../api/equipmentInspections'
import { BarChart } from '../../components/BarChart'
import { Busy, StatTile } from '../../components/DashboardCards'
import { PageHeader } from '../../components/PageHeader'
import { errorMessage } from '../../utils/formErrors'
import { DEPRECIATION_PATH } from './depreciationHelpers'
import { useEquipmentAccess } from './equipmentAccess'
import { parseGroup } from './equipmentGroups'
import { WAREHOUSE_LABEL } from './EquipmentParts'
import { InspectionDue, InspectionStateTag } from './InspectionParts'
import { RankList } from './RepairParts'

/** Cùng màu với biểu đồ trang Tổng quan: số mới phát sinh xanh, số đã xong cam. */
const REPORTED_COLOR = '#2f6fd6'
const COMPLETED_COLOR = '#c2610f'

type GroupView = 'all' | EquipmentGroup

/** Đường dẫn kèm tham số lọc (bỏ tham số trống). */
function href(path: string, params: Record<string, string | undefined>): string {
  const query = new URLSearchParams()
  for (const [key, value] of Object.entries(params)) {
    if (value) query.set(key, value)
  }
  const text = query.toString()
  return text ? `${path}?${text}` : path
}

/** "2026-01" thành "01/2026". */
function monthLabel(month: string): string {
  const [year, value] = month.split('-')
  return `${value}/${year}`
}

interface AttentionRow {
  key: string
  label: string
  count: number
  to?: string
}

/** Việc cần làm: tên (bấm mở danh sách), số; số lớn hơn 0 tô đỏ (luôn có chữ, không dùng màu một mình). */
function AttentionList({ rows }: { rows: AttentionRow[] }) {
  return (
    <ul aria-label="Cần chú ý" style={{ listStyle: 'none', padding: 0, margin: 0 }}>
      {rows.map((row) => (
        <li
          key={row.key}
          style={{ display: 'flex', justifyContent: 'space-between', gap: 8, padding: '6px 0', borderBottom: '1px solid var(--ant-color-split, #f0f0f0)' }}
        >
          <span>{row.to && row.count > 0 ? <Link to={row.to}>{row.label}</Link> : row.label}</span>
          <Typography.Text strong type={row.count > 0 ? 'danger' : 'secondary'} style={{ fontVariantNumeric: 'tabular-nums' }}>
            {row.count}
          </Typography.Text>
        </li>
      ))}
    </ul>
  )
}

/**
 * Dashboard trang thiết bị (quyết định 75): số thiết bị, nguyên giá, phiếu sửa chữa đang mở, kiểm định cần xử lý, bảo trì chưa làm;
 * việc cần chú ý; lịch kiểm định sắp đến hạn; sửa chữa 12 tháng; thiết bị theo nhóm, trạng thái, loại, khoa. Lọc nhóm CNTT, y tế, HCQT;
 * khoa xem thiết bị của khoa mình. Bấm tên dòng để mở danh sách tương ứng.
 */
export function EquipmentDashboardPage() {
  const [params, setParams] = useSearchParams()
  const access = useEquipmentAccess()
  const group = parseGroup(params.get('nhom'))
  const dashboard = useEquipmentDashboard(group)
  // Quyết định 91: Phòng TCKT, phòng quản lý thiết bị, lãnh đạo thấy số tài sản đã tính đủ hao mòn, sắp hết thời gian sử dụng.
  const depreciation = useDepreciationAlerts(group, access.depreciation).data
  const d = dashboard.data

  const setGroup = (value: GroupView) => {
    const next = new URLSearchParams(params)
    if (value === 'all') next.delete('nhom')
    else next.set('nhom', value)
    setParams(next, { replace: true })
  }

  const header = (
    <PageHeader
      title="Dashboard trang thiết bị"
      extra={
        <Segmented<GroupView>
          aria-label="Nhóm thiết bị"
          options={[{ value: 'all', label: 'Tất cả' }, ...EQUIPMENT_GROUPS.map((g) => ({ value: g, label: EQUIPMENT_GROUP_LABELS[g] }))]}
          value={group ?? 'all'}
          onChange={setGroup}
        />
      }
    />
  )

  if (!d) {
    return (
      <>
        {header}
        {dashboard.isError ? <Alert type="error" showIcon title={errorMessage(dashboard.error)} /> : <Card loading />}
      </>
    )
  }

  const inspections = d.inspections
  const status = (key: string) => d.byStatus.find((s) => s.key === key)?.count ?? 0
  const attention: AttentionRow[] = [
    { key: 'repairs-overdue', label: 'Phiếu sửa chữa quá hạn', count: d.repairsOverdue, to: href('/thiet-bi/sua-chua', { xem: 'Overdue', nhom: group }) },
    {
      key: 'repairs-acceptance',
      label: 'Sửa xong, chờ khoa nghiệm thu',
      count: d.repairsAwaitingAcceptance,
      to: href('/thiet-bi/sua-chua', { xem: 'AwaitingAcceptance', nhom: group }),
    },
    // Quyết định 77: lịch gồm cả hạn bảo hiểm xe (bảo hiểm không có Không đạt). Quyết định 82: hết hạn, đến hạn, chưa lập lịch.
    { key: 'inspections-overdue', label: 'Kiểm định, bảo hiểm hết hạn', count: inspections.overdue, to: href('/thiet-bi/kiem-dinh', { nhom: group }) },
    { key: 'inspections-due', label: 'Kiểm định, bảo hiểm đến hạn', count: inspections.due, to: href('/thiet-bi/kiem-dinh', { nhom: group }) },
    { key: 'inspections-failed', label: 'Kiểm định không đạt', count: inspections.failed, to: href('/thiet-bi/kiem-dinh', { nhom: group }) },
    {
      key: 'inspections-missing',
      label: 'Thiết bị cần kiểm định, bảo hiểm chưa lập lịch',
      count: inspections.missing,
      to: href('/thiet-bi/kiem-dinh', { xem: 'Missing', nhom: group }),
    },
    { key: 'maintenance-overdue', label: 'Bảo trì quá hạn', count: d.maintenanceOverdue, to: href('/thiet-bi/bao-tri', { xem: 'Overdue' }) },
    { key: 'broken', label: 'Thiết bị hỏng, chưa sửa', count: status('Broken'), to: href('/thiet-bi/tai-san', { tt: 'Broken', nhom: group }) },
    ...(d.warrantyWarnDays > 0
      ? [{ key: 'warranty', label: `Hết bảo hành trong ${d.warrantyWarnDays} ngày tới`, count: d.warrantyExpiringSoon }]
      : []),
    { key: 'lifespan', label: 'Đã quá tuổi thọ dự kiến', count: d.overLifespan },
    {
      key: 'disposal',
      label: 'Chờ thanh lý',
      count: status('PendingDisposal'),
      to: href('/thiet-bi/tai-san', { tt: 'PendingDisposal', nhom: group }),
    },
    ...(depreciation
      ? [
          {
            key: 'fully-depreciated',
            label: 'Đã tính đủ hao mòn, còn dùng',
            count: depreciation.fullyDepreciatedCount,
            to: href(DEPRECIATION_PATH, { tab: 'canh-bao' }),
          },
          {
            key: 'depreciation-expiring',
            label: 'Sắp hết thời gian sử dụng (hao mòn)',
            count: depreciation.expiringCount,
            to: href(DEPRECIATION_PATH, { tab: 'canh-bao' }),
          },
        ]
      : []),
  ]

  const columns: TableColumnsType<InspectionListItem> = [
    {
      title: 'Thiết bị',
      render: (_, row) => (
        <>
          <Link to={`/thiet-bi/tai-san/${row.assetId}`}>{row.assetCode}</Link>
          <div>{row.assetName}</div>
        </>
      ),
    },
    { title: 'Khoa', render: (_, row) => row.departmentName ?? WAREHOUSE_LABEL },
    { title: 'Loại', render: (_, row) => <span style={{ whiteSpace: 'nowrap' }}>{INSPECTION_KIND_LABELS[row.kind]}</span> },
    {
      title: 'Hạn, tình trạng',
      render: (_, row) => (
        <Flex vertical gap={4} align="start">
          <InspectionStateTag state={row.state} />
          <InspectionDue dueDate={row.dueDate} daysLeft={row.daysLeft} state={row.state} />
        </Flex>
      ),
    },
  ]

  const ranks: { title: string; items: { key: string; label: string; count: number; to?: string }[]; empty: string }[] = [
    ...(group
      ? []
      : [
          {
            title: 'Theo nhóm',
            items: d.byGroup.map((c) => ({ ...c, to: href('/thiet-bi/tai-san', { nhom: c.key }) })),
            empty: 'Chưa có thiết bị.',
          },
        ]),
    {
      title: 'Theo trạng thái',
      items: d.byStatus.map((c) => ({ ...c, to: href('/thiet-bi/tai-san', { tt: c.key, nhom: group }) })),
      empty: 'Chưa có thiết bị.',
    },
    {
      title: 'Theo loại (nhiều nhất)',
      items: d.byType.map((c) => ({ ...c, to: href('/thiet-bi/tai-san', { loai: c.key, nhom: group }) })),
      empty: 'Chưa có thiết bị.',
    },
    {
      title: access.seesAll ? 'Theo khoa (nhiều nhất)' : 'Theo khoa',
      items: d.byDepartment.map((c) => ({ ...c, to: href('/thiet-bi/tai-san', { khoa: c.key, nhom: group }) })),
      empty: 'Chưa có thiết bị.',
    },
  ]

  const tile = (label: string, value: ReactNode, note: string) => (
    <Col xs={12} lg={6}>
      <StatTile label={label} value={value}>
        {note}
      </StatTile>
    </Col>
  )

  return (
    <>
      {header}
      <Typography.Paragraph type="secondary">
        {access.seesAll ? 'Số liệu toàn bệnh viện' : 'Số liệu thiết bị của khoa bạn'}
        {group ? `, nhóm ${EQUIPMENT_GROUP_LABELS[group]}` : ''}; không tính thiết bị đã thanh lý. Bấm tên dòng để mở danh sách tương ứng.
      </Typography.Paragraph>
      {dashboard.isError ? <Alert type="error" showIcon title={errorMessage(dashboard.error)} style={{ marginBottom: 16 }} /> : null}
      <Busy busy={dashboard.isFetching}>
        <Row gutter={[16, 16]} style={{ marginBottom: 16 }}>
          {tile('Thiết bị', d.assets, `Nguyên giá ${formatMoney(d.totalCost)}`)}
          {tile('Sửa chữa đang mở', d.repairsOpen, `${d.repairsOverdue} quá hạn, ${d.repairsAwaitingAcceptance} chờ nghiệm thu`)}
          {tile(
            'Kiểm định, bảo hiểm cần xử lý',
            inspections.overdue + inspections.due + inspections.dueSoon + inspections.failed,
            `${inspections.overdue} hết hạn, ${inspections.due} đến hạn, ${inspections.dueSoon} gần hạn, ${inspections.failed} không đạt` +
              (inspections.missing > 0 ? `; ${inspections.missing} chưa lập lịch` : ''),
          )}
          {tile('Bảo trì chưa làm', d.maintenanceOpen, `${d.maintenanceOverdue} quá hạn`)}
        </Row>
        <Row gutter={[16, 16]} style={{ marginBottom: 16 }}>
          <Col xs={24} xl={16}>
            <Card
              title="Kiểm định, bảo hiểm cần xử lý"
              size="small"
              extra={<Link to={href('/thiet-bi/kiem-dinh', { nhom: group })}>Xem tất cả</Link>}
              style={{ height: '100%' }}
            >
              <Table
                rowKey="id"
                size="small"
                columns={columns}
                dataSource={d.inspectionAttention}
                pagination={false}
                // Chữ dài xuống dòng để bảng vừa thẻ hai phần ba bề ngang (màn hình 1366 px); hẹp hơn 520 px mới cuộn ngang.
                scroll={{ x: 520 }}
                locale={{ emptyText: 'Không có lịch nào hết hạn, đến hạn, gần hạn hay không đạt.' }}
              />
            </Card>
          </Col>
          <Col xs={24} xl={8}>
            <Card title="Cần chú ý" size="small" style={{ height: '100%' }}>
              <AttentionList rows={attention} />
            </Card>
          </Col>
        </Row>
        <Card title="Sửa chữa 12 tháng gần đây" size="small" style={{ marginBottom: 16 }}>
          <Flex vertical gap={4}>
            <Typography.Text type="secondary" style={{ fontSize: 12 }}>
              Phiếu báo hỏng theo tháng báo; phiếu hoàn thành theo tháng kỹ thuật viên báo hoàn thành.
            </Typography.Text>
            <BarChart
              title="Phiếu sửa chữa báo hỏng và hoàn thành theo tháng"
              labels={d.repairsByMonth.map((m) => monthLabel(m.month))}
              series={[
                { name: 'Báo hỏng', color: REPORTED_COLOR, values: d.repairsByMonth.map((m) => m.reported) },
                { name: 'Hoàn thành', color: COMPLETED_COLOR, values: d.repairsByMonth.map((m) => m.completed) },
              ]}
              maxLabels={12}
            />
          </Flex>
        </Card>
        <Card title="Thiết bị" size="small">
          <Row gutter={[24, 16]}>
            {ranks.map((rank) => (
              <Col key={rank.title} xs={24} md={12} xl={24 / ranks.length}>
                <RankList title={rank.title} items={rank.items} empty={rank.empty} />
              </Col>
            ))}
          </Row>
        </Card>
      </Busy>
    </>
  )
}
