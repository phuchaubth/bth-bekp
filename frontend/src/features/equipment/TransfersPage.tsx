import { PlusOutlined } from '@ant-design/icons'
import { Alert, Button, Card, Col, Flex, Input, Row, Segmented, Select, Space, Table, Tag, Typography, type TableColumnsType } from 'antd'
import { useState } from 'react'
import { Link, useSearchParams } from 'react-router'
import { useDepartments } from '../../api/admin'
import { formatMoney } from '../../api/equipment'
import { TRANSFER_VIEW_LABELS, useTransferCounts, useTransfers, type TransferListItem, type TransferView } from '../../api/equipmentTransfers'
import { useAuth } from '../../auth/authContext'
import { Permissions } from '../../auth/permissions'
import { StatTile } from '../../components/DashboardCards'
import { PageHeader } from '../../components/PageHeader'
import { formatDate, formatDateTime } from '../../utils/format'
import { errorMessage } from '../../utils/formErrors'
import { useEquipmentAccess } from './equipmentAccess'
import './equipment.css'
import { BreakAtSpaces } from './EquipmentParts'
import { CreateTransferModal } from './TransferModals'
import { TransferStatusTag } from './TransferParts'

const PAGE_SIZE = 20
const VIEWS = Object.keys(TRANSFER_VIEW_LABELS) as TransferView[]

/**
 * Điều chuyển thiết bị CNTT (quyết định 70, phần 70d): Phòng CNTT, trưởng khoa lập phiếu; trưởng khoa đi, Phòng CNTT, lãnh đạo duyệt
 * theo cấp ("Chờ tôi duyệt"); kỹ thuật viên bàn giao. Khoa thấy phiếu có khoa mình là nơi đi hoặc nơi đến.
 */
export function TransfersPage() {
  const [params, setParams] = useSearchParams()
  const { hasPermission } = useAuth()
  const access = useEquipmentAccess()
  const [creating, setCreating] = useState(false)
  const canCreate = access.manage || hasPermission(Permissions.EquipmentApprove)

  const rawView = params.get('xem') as TransferView | null
  const view: TransferView = rawView && VIEWS.includes(rawView) ? rawView : 'Active'
  const search = params.get('q') ?? ''
  const departmentId = params.get('khoa') ?? undefined
  const page = Math.max(1, Number(params.get('trang')) || 1)
  const transfers = useTransfers({ view, search: search || undefined, departmentId, page, pageSize: PAGE_SIZE })
  const counts = useTransferCounts()
  const departments = useDepartments(true)
  const c = counts.data

  const setParam = (changes: Record<string, string | undefined>) => {
    const next = new URLSearchParams(params)
    for (const [key, value] of Object.entries(changes)) {
      if (value) next.set(key, value)
      else next.delete(key)
    }
    if (!('trang' in changes)) next.delete('trang')
    setParams(next, { replace: true })
  }

  // Bảng vừa màn hình 1366 px có menu bên trái (quyết định 77): lúc lập, người lập ghi dưới số phiếu; nơi đi, nơi đến chung một
  // cột; ngày dự kiến ghi dưới trạng thái.
  const columns: TableColumnsType<TransferListItem> = [
    {
      title: 'Số phiếu, lập phiếu',
      render: (_, row) => (
        <Space orientation="vertical" size={0}>
          <Link to={`/thiet-bi/dieu-chuyen/${row.id}`} style={{ whiteSpace: 'nowrap' }}>
            {row.number}
          </Link>
          {row.canDecide ? <Tag color="gold">Cần bạn duyệt</Tag> : null}
          <Typography.Text type="secondary" style={{ fontSize: 12, whiteSpace: 'nowrap' }}>
            {formatDateTime(row.createdAtUtc)}
          </Typography.Text>
          <Typography.Text type="secondary" style={{ fontSize: 12 }}>
            {row.createdByName}
          </Typography.Text>
        </Space>
      ),
    },
    {
      title: 'Tài sản',
      // Danh sách mã xuống dòng, không lấy bề ngang của cột nơi đi, nơi đến.
      width: 230,
      render: (_, row) => (
        <>
          <div>
            <BreakAtSpaces text={row.assetSummary} />
          </div>
          <Typography.Text type="secondary" style={{ fontSize: 12 }}>
            {row.assetCount} tài sản, {formatMoney(row.totalCost)}
          </Typography.Text>
        </>
      ),
    },
    {
      title: 'Nơi đi, nơi đến',
      render: (_, row) => (
        <>
          <div>{row.fromName}</div>
          <div>
            <span aria-hidden="true">→ </span>
            {row.toName}
          </div>
        </>
      ),
    },
    {
      title: 'Trạng thái',
      render: (_, row) => (
        <>
          <Space size={4} wrap>
            <TransferStatusTag status={row.status} />
            {row.needsDirector ? <Tag>Cần lãnh đạo duyệt</Tag> : null}
          </Space>
          {row.expectedDate ? (
            <div>
              <Typography.Text type="secondary" style={{ fontSize: 12 }}>
                {`Dự kiến ${formatDate(row.expectedDate)}`}
              </Typography.Text>
            </div>
          ) : null}
        </>
      ),
    },
  ]

  return (
    <>
      <PageHeader
        title="Điều chuyển thiết bị"
        extra={
          canCreate ? (
            <Button type="primary" icon={<PlusOutlined />} onClick={() => setCreating(true)}>
              Lập phiếu điều chuyển
            </Button>
          ) : null
        }
      />
      <Typography.Paragraph type="secondary">
        Phiếu duyệt lần lượt: trưởng khoa đi → phòng quản lý thiết bị → lãnh đạo (khi tổng nguyên giá từ ngưỡng tham số). Người lập không tự duyệt,
        mỗi người duyệt một cấp. Duyệt đủ thì kỹ thuật viên bàn giao, khoa và vị trí của tài sản tự cập nhật.
      </Typography.Paragraph>
      {counts.isError ? <Alert type="error" showIcon title={errorMessage(counts.error)} style={{ marginBottom: 16 }} /> : null}
      {c ? (
        <Row gutter={[12, 12]} style={{ marginBottom: 16 }}>
          <Col xs={24} sm={8}>
            <StatTile label="Chờ tôi duyệt" value={c.mine}>
              Phiếu đang chờ đúng cấp bạn duyệt
            </StatTile>
          </Col>
          <Col xs={12} sm={8}>
            <StatTile label="Chờ bàn giao" value={c.awaitingHandover}>
              Đã duyệt đủ, chờ kỹ thuật viên giao
            </StatTile>
          </Col>
          <Col xs={12} sm={8}>
            <StatTile label="Đang xử lý" value={c.active}>
              Chờ duyệt hoặc chờ bàn giao
            </StatTile>
          </Col>
        </Row>
      ) : null}
      <Card>
        <Flex gap={12} wrap style={{ marginBottom: 16 }} align="center">
          <Segmented
            className="equipment-views"
            value={view}
            options={VIEWS.map((v) => ({ value: v, label: v === 'Mine' && c && c.mine > 0 ? `${TRANSFER_VIEW_LABELS[v]} (${c.mine})` : TRANSFER_VIEW_LABELS[v] }))}
            onChange={(value) => setParam({ xem: value === 'Active' ? undefined : value })}
          />
          <Input.Search
            key={search}
            allowClear
            defaultValue={search}
            placeholder="Số phiếu, mã, tên tài sản"
            style={{ width: 280, maxWidth: '100%' }}
            onSearch={(value) => setParam({ q: value.trim() || undefined })}
            aria-label="Tìm phiếu"
          />
          {access.seesAll ? (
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
          ) : null}
        </Flex>
        {transfers.isError ? <Alert type="error" showIcon title={errorMessage(transfers.error)} style={{ marginBottom: 16 }} /> : null}
        <Table
          rowKey="id"
          columns={columns}
          dataSource={transfers.data?.items}
          loading={transfers.isFetching}
          // Chữ dài xuống dòng để bảng vừa màn hình 1366 px có menu bên trái; màn hình hẹp hơn 860 px mới cuộn ngang.
          scroll={{ x: 860 }}
          pagination={{
            current: page,
            pageSize: PAGE_SIZE,
            total: transfers.data?.totalCount ?? 0,
            showSizeChanger: false,
            showTotal: (total) => `${total} phiếu`,
            onChange: (next) => setParam({ trang: next > 1 ? String(next) : undefined }),
          }}
          locale={{ emptyText: view === 'Mine' ? 'Không có phiếu chờ bạn duyệt.' : 'Không có phiếu nào.' }}
        />
      </Card>
      {creating ? <CreateTransferModal onClose={() => setCreating(false)} /> : null}
    </>
  )
}
