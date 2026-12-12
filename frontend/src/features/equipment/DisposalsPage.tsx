import { PlusOutlined } from '@ant-design/icons'
import { Alert, Button, Card, Checkbox, Flex, Input, Segmented, Space, Table, Tabs, Tag, Typography, type TableColumnsType } from 'antd'
import { useState } from 'react'
import { Link, useSearchParams } from 'react-router'
import { formatMoney } from '../../api/equipment'
import {
  DISK_HANDLING_LABELS,
  DISPOSAL_VIEW_LABELS,
  useDisposals,
  useRecoveredDisks,
  type DisposalListItem,
  type DisposalView,
  type RecoveredDisk,
} from '../../api/equipmentDisposals'
import { PageHeader } from '../../components/PageHeader'
import { formatDate, formatDateTime } from '../../utils/format'
import { errorMessage } from '../../utils/formErrors'
import { useEquipmentAccess } from './equipmentAccess'
import './equipment.css'
import { CreateDisposalModal } from './DisposalModals'
import { DisposalStatusTag } from './DisposalParts'

const PAGE_SIZE = 20
const VIEWS = Object.keys(DISPOSAL_VIEW_LABELS) as DisposalView[]

const columns: TableColumnsType<DisposalListItem> = [
  { title: 'Số hồ sơ', render: (_, row) => <Link to={`/thiet-bi/thanh-ly/${row.id}`}>{row.number}</Link> },
  {
    title: 'Tài sản',
    render: (_, row) => (
      <>
        <div>{row.assetSummary}</div>
        <Typography.Text type="secondary" style={{ fontSize: 12 }}>
          {row.assetCount} tài sản, {formatMoney(row.totalCost)}
        </Typography.Text>
      </>
    ),
  },
  {
    title: 'Lý do',
    render: (_, row) => (
      <Typography.Paragraph ellipsis={{ rows: 2 }} style={{ marginBottom: 0, maxWidth: 280 }}>
        {row.reason}
      </Typography.Paragraph>
    ),
  },
  {
    title: 'Trạng thái',
    render: (_, row) => (
      <Space size={4} wrap>
        <DisposalStatusTag status={row.status} />
        {row.missingDisks > 0 && (row.status === 'PendingApproval' || row.status === 'Approved') ? (
          <Tag color="warning">{`${row.missingDisks} thiết bị chưa tháo ổ`}</Tag>
        ) : null}
      </Space>
    ),
  },
  { title: 'Quyết định', render: (_, row) => row.decisionNumber ?? '—' },
  {
    title: 'Lập hồ sơ',
    render: (_, row) => (
      <>
        <div>{formatDateTime(row.createdAtUtc)}</div>
        <Typography.Text type="secondary" style={{ fontSize: 12 }}>
          {row.createdByName}
        </Typography.Text>
      </>
    ),
  },
]

const diskColumns: TableColumnsType<RecoveredDisk> = [
  { title: 'Serial ổ', dataIndex: 'serial' },
  {
    title: 'Tài sản',
    render: (_, row) => (
      <>
        <div>{row.assetCode}</div>
        <Typography.Text type="secondary" style={{ fontSize: 12 }}>
          {row.assetName}
        </Typography.Text>
      </>
    ),
  },
  { title: 'Hồ sơ', render: (_, row) => <Link to={`/thiet-bi/thanh-ly/${row.disposalId}`}>{row.disposalNumber}</Link> },
  { title: 'Tháo', render: (_, row) => `${formatDate(row.removedOn)}, ${row.removedBy}` },
  { title: 'Nơi lưu', dataIndex: 'storagePlace' },
  {
    title: 'Xử lý',
    render: (_, row) =>
      row.handling === 'Destroyed' ? (
        <span>{`${DISK_HANDLING_LABELS.Destroyed} ${row.destroyedOn ? formatDate(row.destroyedOn) : ''}, biên bản ${row.destructionMinutes ?? ''}`}</span>
      ) : (
        <Tag color="warning">{DISK_HANDLING_LABELS.Stored}</Tag>
      ),
  },
]

/** Ổ lưu trữ đã tháo khi thanh lý (QĐ-03): theo dõi ổ còn lưu kho đến khi hủy vật lý có biên bản. */
function DisksTab() {
  const [storedOnly, setStoredOnly] = useState(true)
  const disks = useRecoveredDisks(storedOnly)
  return (
    <>
      <Flex gap={12} wrap align="center" style={{ marginBottom: 16 }}>
        <Checkbox checked={storedOnly} onChange={(e) => setStoredOnly(e.target.checked)}>
          Chỉ ổ còn lưu kho
        </Checkbox>
        <Typography.Text type="secondary">Hủy ổ: mở hồ sơ thanh lý, bấm Tháo ổ ở dòng thiết bị, chọn Hủy vật lý.</Typography.Text>
      </Flex>
      {disks.isError ? <Alert type="error" showIcon title={errorMessage(disks.error)} style={{ marginBottom: 16 }} /> : null}
      <Table
        rowKey={(row) => `${row.disposalId}-${row.assetId}`}
        columns={diskColumns}
        dataSource={disks.data}
        loading={disks.isFetching}
        pagination={false}
        scroll={{ x: 'max-content' }}
        locale={{ emptyText: storedOnly ? 'Không có ổ nào đang lưu kho.' : 'Chưa có ổ nào được tháo.' }}
      />
    </>
  )
}

/**
 * Thanh lý thiết bị CNTT (quyết định 70, phần 70d; QĐ-03): Phòng CNTT lập hồ sơ, kỹ thuật viên ghi nhận tháo ổ lưu trữ, lãnh đạo duyệt
 * theo quyết định, Phòng CNTT ghi giảm; danh sách ổ thu hồi. Phòng CNTT, kỹ thuật viên, lãnh đạo xem.
 */
export function DisposalsPage() {
  const [params, setParams] = useSearchParams()
  const access = useEquipmentAccess()
  const [creating, setCreating] = useState(false)
  const rawView = params.get('xem') as DisposalView | null
  const view: DisposalView = rawView && VIEWS.includes(rawView) ? rawView : 'Active'
  const search = params.get('q') ?? ''
  const page = Math.max(1, Number(params.get('trang')) || 1)
  const tab = params.get('tab') === 'o-cung' ? 'disks' : 'files'
  const disposals = useDisposals({ view, search: search || undefined, page, pageSize: PAGE_SIZE })

  const setParam = (changes: Record<string, string | undefined>) => {
    const next = new URLSearchParams(params)
    for (const [key, value] of Object.entries(changes)) {
      if (value) next.set(key, value)
      else next.delete(key)
    }
    if (!('trang' in changes)) next.delete('trang')
    setParams(next, { replace: true })
  }

  const files = (
    <>
      <Flex gap={12} wrap style={{ marginBottom: 16 }} align="center">
        <Segmented
          className="equipment-views"
          value={view}
          options={VIEWS.map((v) => ({ value: v, label: DISPOSAL_VIEW_LABELS[v] }))}
          onChange={(value) => setParam({ xem: value === 'Active' ? undefined : value })}
        />
        <Input.Search
          key={search}
          allowClear
          defaultValue={search}
          placeholder="Số hồ sơ, mã, tên tài sản"
          style={{ width: 280, maxWidth: '100%' }}
          onSearch={(value) => setParam({ q: value.trim() || undefined })}
          aria-label="Tìm hồ sơ"
        />
      </Flex>
      {disposals.isError ? <Alert type="error" showIcon title={errorMessage(disposals.error)} style={{ marginBottom: 16 }} /> : null}
      <Table
        rowKey="id"
        columns={columns}
        dataSource={disposals.data?.items}
        loading={disposals.isFetching}
        scroll={{ x: 'max-content' }}
        pagination={{
          current: page,
          pageSize: PAGE_SIZE,
          total: disposals.data?.totalCount ?? 0,
          showSizeChanger: false,
          showTotal: (total) => `${total} hồ sơ`,
          onChange: (next) => setParam({ trang: next > 1 ? String(next) : undefined }),
        }}
        locale={{ emptyText: view === 'Active' ? 'Không có hồ sơ đang xử lý.' : 'Không có hồ sơ nào.' }}
      />
    </>
  )

  return (
    <>
      <PageHeader
        title="Thanh lý thiết bị"
        extra={
          access.manage ? (
            <Button type="primary" icon={<PlusOutlined />} onClick={() => setCreating(true)}>
              Lập hồ sơ thanh lý
            </Button>
          ) : null
        }
      />
      <Typography.Paragraph type="secondary">
        Quy trình: phòng quản lý thiết bị lập hồ sơ (tài sản chuyển Chờ thanh lý) → kỹ thuật viên tháo ổ lưu trữ của thiết bị có ổ, ghi nhận serial,
        nơi lưu → lãnh đạo duyệt theo quyết định → phòng quản lý thiết bị ghi kết quả và ghi giảm (tài sản Đã thanh lý).
      </Typography.Paragraph>
      <Card>
        <Tabs
          activeKey={tab}
          onChange={(key) => setParam({ tab: key === 'disks' ? 'o-cung' : undefined })}
          items={[
            { key: 'files', label: 'Hồ sơ thanh lý', children: files },
            { key: 'disks', label: 'Ổ lưu trữ thu hồi', children: tab === 'disks' ? <DisksTab /> : null },
          ]}
        />
      </Card>
      {creating ? <CreateDisposalModal onClose={() => setCreating(false)} /> : null}
    </>
  )
}
