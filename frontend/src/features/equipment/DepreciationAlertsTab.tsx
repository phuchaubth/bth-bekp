import { FileExcelOutlined } from '@ant-design/icons'
import { Alert, Button, Flex, Segmented, Select, Space, Spin, Table, Tag, Typography, type TableColumnsType } from 'antd'
import { useState } from 'react'
import { Link } from 'react-router'
import type { EquipmentGroup } from '../../api/equipment'
import { depreciationApi, formatAmount, useDepreciationAlerts, type DepreciationAlert } from '../../api/equipmentDepreciation'
import { errorMessage } from '../../utils/formErrors'
import { useFileDownload } from './depreciationHelpers'
import { CategoryCell } from './DepreciationParts'
import { GROUP_OPTIONS } from './equipmentGroups'
import { EquipmentGroupTag } from './EquipmentParts'

type View = 'all' | 'full' | 'expiring'

const columns: TableColumnsType<DepreciationAlert> = [
  {
    title: 'Tài sản',
    render: (_, row) => (
      <>
        <Link to={`/thiet-bi/tai-san/${row.assetId}`}>{row.assetCode}</Link>
        <div>{row.assetName}</div>
      </>
    ),
  },
  {
    title: 'Khoa, loại thiết bị',
    render: (_, row) => (
      <>
        <div>{row.departmentName}</div>
        <Space size={4} wrap>
          <Typography.Text type="secondary">{row.typeName}</Typography.Text>
          <EquipmentGroupTag group={row.group} />
        </Space>
      </>
    ),
  },
  {
    title: 'Loại tài sản, thời gian sử dụng',
    render: (_, row) => (
      <>
        <div>
          <CategoryCell name={row.categoryName} />
        </div>
        <Typography.Text type="secondary">{`Từ ${row.startYear ?? '—'} · ${row.lifeYears ?? '—'} năm`}</Typography.Text>
      </>
    ),
  },
  { title: 'Năm hết thời gian', dataIndex: 'endYear', align: 'right', render: (v: number | null) => v ?? '—' },
  { title: 'Nguyên giá', dataIndex: 'cost', align: 'right', render: (v: number) => formatAmount(v) },
  { title: 'Giá trị còn lại', dataIndex: 'remainingValue', align: 'right', render: (v: number) => formatAmount(v) },
  {
    title: 'Tình trạng',
    render: (_, row) => (row.fullyDepreciated ? <Tag color="warning">Đã tính đủ hao mòn, còn dùng</Tag> : <Tag color="gold">Sắp hết thời gian sử dụng</Tag>),
  },
]

/**
 * Tài sản đã tính đủ hao mòn mà còn dùng và tài sản sắp hết thời gian sử dụng (quyết định 91), để lập kế hoạch thay thế, thanh lý;
 * lọc theo nhóm thiết bị, xuất Excel.
 */
export function DepreciationAlertsTab() {
  const [group, setGroup] = useState<EquipmentGroup | undefined>()
  const [view, setView] = useState<View>('all')
  const query = useDepreciationAlerts(group)
  const download = useFileDownload()
  const data = query.data
  if (!data) {
    return query.isError ? <Alert type="error" showIcon title={errorMessage(query.error)} /> : <Spin />
  }
  const rows = data.items.filter((a) => view === 'all' || (view === 'full') === a.fullyDepreciated)
  return (
    <>
      <Typography.Paragraph type="secondary">
        {`Tính theo số liệu năm ${data.year}. Tài sản đã tính đủ hao mòn vẫn theo dõi trên sổ đến khi thanh lý; thiết bị đã thanh lý không nằm ở đây.`}
      </Typography.Paragraph>
      <Flex justify="space-between" gap={8} wrap style={{ marginBottom: 12 }}>
        <Space wrap>
          <Segmented<View>
            value={view}
            onChange={(value) => setView(value)}
            options={[
              { value: 'all', label: `Tất cả (${data.items.length})` },
              { value: 'full', label: `Đã tính đủ hao mòn (${data.fullyDepreciatedCount})` },
              { value: 'expiring', label: `Sắp hết thời gian sử dụng (${data.expiringCount})` },
            ]}
          />
          <Select
            allowClear
            placeholder="Nhóm thiết bị"
            aria-label="Nhóm thiết bị"
            style={{ width: 150 }}
            options={GROUP_OPTIONS}
            value={group}
            onChange={setGroup}
          />
        </Space>
        <Button icon={<FileExcelOutlined />} loading={download.isPending} onClick={() => download.mutate(() => depreciationApi.alertsExcel(group))}>
          Xuất Excel
        </Button>
      </Flex>
      <Table
        rowKey="assetId"
        size="small"
        columns={columns}
        dataSource={rows}
        scroll={{ x: 'max-content' }}
        locale={{ emptyText: 'Không có tài sản nào.' }}
        pagination={{ pageSize: 20, showSizeChanger: false, hideOnSinglePage: true, showTotal: (total) => `${total} tài sản` }}
      />
    </>
  )
}
