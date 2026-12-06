import { CalculatorOutlined, DeleteOutlined, FileExcelOutlined, FilePdfOutlined, LockOutlined, UnlockOutlined } from '@ant-design/icons'
import { useMutation } from '@tanstack/react-query'
import {
  Alert,
  App,
  Button,
  Card,
  Col,
  Flex,
  Input,
  Popconfirm,
  Row,
  Segmented,
  Select,
  Space,
  Spin,
  Statistic,
  Table,
  Tag,
  Tooltip,
  Typography,
  type TableColumnsType,
} from 'antd'
import { useState } from 'react'
import { Link } from 'react-router'
import { useDepartments } from '../../api/admin'
import type { EquipmentGroup } from '../../api/equipment'
import {
  BASES,
  BASIS_LABELS,
  depreciationApi,
  formatAmount,
  formatRate,
  useDepreciationLines,
  useDepreciationYear,
  type DepreciationBasis,
  type DepreciationLine,
  type DepreciationTotal,
  type DepreciationYear,
} from '../../api/equipmentDepreciation'
import { formatDateTime } from '../../utils/format'
import { errorMessage } from '../../utils/formErrors'
import { useDepreciationSaved, useFileDownload } from './depreciationHelpers'
import { BasisText } from './DepreciationParts'
import { ReopenModal } from './DepreciationModals'
import { GROUP_OPTIONS } from './equipmentGroups'
import { EquipmentGroupTag } from './EquipmentParts'

const PAGE_SIZE = 20
const money = (value: number) => <span style={{ whiteSpace: 'nowrap' }}>{formatAmount(value)}</span>

const totalColumns = (first: string): TableColumnsType<DepreciationTotal> => [
  { title: first, dataIndex: 'name' },
  { title: 'Số tài sản', dataIndex: 'count', align: 'right', width: 100 },
  { title: 'Nguyên giá', dataIndex: 'cost', align: 'right', render: money },
  { title: 'Hao mòn lũy kế đầu năm', dataIndex: 'openingAccumulated', align: 'right', render: money },
  { title: 'Hao mòn trong năm', dataIndex: 'amount', align: 'right', render: money },
  { title: 'Hao mòn lũy kế cuối năm', dataIndex: 'closingAccumulated', align: 'right', render: money },
  { title: 'Giá trị còn lại', dataIndex: 'remainingValue', align: 'right', render: money },
]

const lineColumns: TableColumnsType<DepreciationLine> = [
  {
    title: 'Tài sản',
    fixed: 'left',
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
    title: 'Loại tài sản cố định',
    render: (_, row) => (row.categoryCode ? `${row.categoryCode} · ${row.categoryName}` : <Typography.Text type="secondary">Chưa gắn</Typography.Text>),
  },
  { title: 'Năm bắt đầu', dataIndex: 'startYear', align: 'right', render: (v: number | null) => v ?? '—' },
  { title: 'Số năm sử dụng', dataIndex: 'lifeYears', align: 'right', render: (v: number | null) => v ?? '—' },
  { title: 'Tỷ lệ', dataIndex: 'ratePercent', align: 'right', render: (v: number | null) => formatRate(v) },
  { title: 'Nguyên giá', dataIndex: 'cost', align: 'right', render: money },
  { title: 'Lũy kế đầu năm', dataIndex: 'openingAccumulated', align: 'right', render: money },
  { title: 'Hao mòn năm', dataIndex: 'amount', align: 'right', render: (v: number) => <strong>{money(v)}</strong> },
  { title: 'Lũy kế cuối năm', dataIndex: 'closingAccumulated', align: 'right', render: money },
  { title: 'Giá trị còn lại', dataIndex: 'remainingValue', align: 'right', render: money },
  { title: 'Cách tính', render: (_, row) => <BasisText line={row} /> },
]

function StatusLine({ data }: { data: DepreciationYear }) {
  const period = data.period
  if (!period) {
    return (
      <Space wrap size={[8, 4]}>
        <Tag color="default">Chưa tính: số ước tính</Tag>
        <Typography.Text type="secondary">
          {data.regulationName ? `Ước tính theo dữ liệu hiện tại, bộ quy định: ${data.regulationName}.` : 'Chưa có bộ quy định áp dụng cho năm này.'}
        </Typography.Text>
      </Space>
    )
  }
  return (
    <Space wrap size={[8, 4]}>
      {period.status === 'Closed' ? <Tag color="success">Đã chốt</Tag> : <Tag color="processing">Đã tính, chưa chốt</Tag>}
      <Typography.Text type="secondary">
        {`Bộ quy định: ${period.regulationName}. Tính lúc ${formatDateTime(period.computedAtUtc)} (${period.computedByName})`}
        {period.closedAtUtc ? `; chốt lúc ${formatDateTime(period.closedAtUtc)} (${period.closedByName})` : ''}
        {period.reopenedAtUtc ? `; mở chốt lúc ${formatDateTime(period.reopenedAtUtc)} (${period.reopenedByName}): ${period.reopenReason}` : ''}.
      </Typography.Text>
    </Space>
  )
}

/**
 * Bảng tính hao mòn của một năm (quyết định 91): chưa tính thì hiện số ước tính; Phòng TCKT bấm Tính hao mòn năm, xem lại, Chốt; mở chốt
 * phải ghi lý do. Tổng theo nhóm tài sản và theo khoa, danh sách từng tài sản có lọc; xuất Excel, in PDF có chỗ ký, sổ tài sản cố định.
 */
export function DepreciationYearTab({ year }: { year: number }) {
  const query = useDepreciationYear(year)
  const departments = useDepartments(true)
  const saved = useDepreciationSaved()
  const download = useFileDownload()
  const { message } = App.useApp()
  const [totalsBy, setTotalsBy] = useState<'group' | 'department'>('group')
  const [reopening, setReopening] = useState(false)
  const [search, setSearch] = useState('')
  const [group, setGroup] = useState<EquipmentGroup | undefined>()
  const [departmentId, setDepartmentId] = useState<string | undefined>()
  const [categoryGroup, setCategoryGroup] = useState<string | undefined>()
  const [basis, setBasis] = useState<DepreciationBasis | undefined>()
  const [page, setPage] = useState(1)
  const lines = useDepreciationLines(year, { search: search || undefined, group, departmentId, categoryGroup, basis, page, pageSize: PAGE_SIZE })

  const act = (run: () => Promise<unknown>, done: string) => ({
    mutationFn: run,
    onSuccess: () => {
      saved()
      void message.success(done)
    },
    onError: (e: unknown) => void message.error(errorMessage(e)),
  })
  const compute = useMutation(act(() => depreciationApi.compute(year), `Đã tính hao mòn năm ${year}.`))
  const close = useMutation(act(() => depreciationApi.close(year), `Đã chốt hao mòn năm ${year}.`))
  const remove = useMutation(act(() => depreciationApi.deletePeriod(year), `Đã xóa kỳ tính hao mòn năm ${year}.`))

  const data = query.data?.year === year ? query.data : undefined
  if (!data) {
    return query.isError ? <Alert type="error" showIcon title={errorMessage(query.error)} /> : <Spin />
  }
  const period = data.period
  const closed = period?.status === 'Closed'
  const filter = <T,>(set: (value: T) => void) => (value: T) => {
    set(value)
    setPage(1)
  }
  const totals = totalsBy === 'group' ? data.byCategoryGroup : data.byDepartment
  const lineData = lines.data

  return (
    <>
      <Flex justify="space-between" gap={12} wrap style={{ marginBottom: 12 }}>
        <StatusLine data={data} />
        <Space wrap>
          {data.canManage && !closed ? (
            <Tooltip title={data.canCompute ? undefined : data.computeBlockedReason}>
              <Button
                type={period ? 'default' : 'primary'}
                icon={<CalculatorOutlined />}
                disabled={!data.canCompute}
                loading={compute.isPending}
                onClick={() => compute.mutate()}
              >
                {period ? 'Tính lại' : `Tính hao mòn năm ${year}`}
              </Button>
            </Tooltip>
          ) : null}
          {data.canManage && period && !closed ? (
            <>
              <Popconfirm
                title={`Chốt hao mòn năm ${year}?`}
                description="Sau khi chốt, số liệu năm này không đổi theo hồ sơ tài sản nữa; muốn sửa phải mở chốt và ghi lý do."
                okText="Chốt"
                cancelText="Không"
                onConfirm={() => close.mutate()}
              >
                <Button type="primary" icon={<LockOutlined />} loading={close.isPending}>
                  Chốt
                </Button>
              </Popconfirm>
              <Popconfirm
                title={`Xóa kỳ tính hao mòn năm ${year}?`}
                description="Trang trở lại số ước tính; tính lại lúc nào cũng được."
                okText="Xóa"
                cancelText="Không"
                okButtonProps={{ danger: true }}
                onConfirm={() => remove.mutate()}
              >
                <Button danger icon={<DeleteOutlined />} loading={remove.isPending}>
                  Xóa kỳ tính
                </Button>
              </Popconfirm>
            </>
          ) : null}
          {data.canManage && closed ? (
            <Button icon={<UnlockOutlined />} onClick={() => setReopening(true)}>
              Mở chốt
            </Button>
          ) : null}
          <Button icon={<FileExcelOutlined />} loading={download.isPending} onClick={() => download.mutate(() => depreciationApi.yearExcel(year))}>
            Xuất Excel
          </Button>
          <Button icon={<FilePdfOutlined />} loading={download.isPending} onClick={() => download.mutate(() => depreciationApi.yearPdf(year))}>
            In PDF
          </Button>
          <Button icon={<FileExcelOutlined />} loading={download.isPending} onClick={() => download.mutate(() => depreciationApi.ledger(year))}>
            Sổ tài sản cố định
          </Button>
        </Space>
      </Flex>
      {data.canManage && !closed && !data.canCompute && data.computeBlockedReason ? (
        <Alert type="info" showIcon title={data.computeBlockedReason} style={{ marginBottom: 12 }} />
      ) : null}
      {data.missingCount > 0 ? (
        <Alert
          type="warning"
          showIcon
          style={{ marginBottom: 12 }}
          title={`${data.missingCount} tài sản thiếu thông tin nên chưa tính được hao mòn (chưa gắn loại tài sản, chưa có năm bắt đầu hoặc thời gian sử dụng).`}
          action={
            <Button size="small" onClick={() => filter(setBasis)('Missing')}>
              Xem các tài sản này
            </Button>
          }
        />
      ) : null}
      <Row gutter={[16, 16]} style={{ marginBottom: 16 }}>
        {(
          [
            ['Tài sản cố định', data.total.count, ''],
            ['Nguyên giá', data.total.cost, 'đ'],
            [`Hao mòn năm ${year}`, data.total.amount, 'đ'],
            ['Hao mòn lũy kế cuối năm', data.total.closingAccumulated, 'đ'],
            ['Giá trị còn lại', data.total.remainingValue, 'đ'],
          ] as const
        ).map(([title, value, suffix]) => (
          <Col key={title} xs={12} md={8} xl={suffix ? 5 : 4}>
            <Card size="small">
              <Statistic title={title} value={value} suffix={suffix} groupSeparator="." decimalSeparator="," precision={0} />
            </Card>
          </Col>
        ))}
      </Row>
      <Typography.Paragraph type="secondary">
        {`${data.toolCount} thiết bị là công cụ, dụng cụ (dưới tiêu chuẩn tài sản cố định): vẫn quản lý ở trang Tài sản, không tính hao mòn và không vào sổ.`}
      </Typography.Paragraph>
      <Card
        size="small"
        style={{ marginBottom: 16 }}
        title="Tổng hợp"
        extra={
          <Segmented<'group' | 'department'>
            value={totalsBy}
            onChange={(value) => setTotalsBy(value)}
            options={[
              { value: 'group', label: 'Theo nhóm tài sản' },
              { value: 'department', label: 'Theo khoa/phòng' },
            ]}
          />
        }
      >
        <Table
          rowKey="name"
          size="small"
          columns={totalColumns(totalsBy === 'group' ? 'Nhóm tài sản' : 'Khoa/phòng')}
          dataSource={totals}
          pagination={false}
          scroll={{ x: 'max-content' }}
          locale={{ emptyText: 'Chưa có tài sản cố định.' }}
          summary={() =>
            totals.length > 0 ? (
              <Table.Summary.Row>
                <Table.Summary.Cell index={0}>
                  <strong>Tổng cộng</strong>
                </Table.Summary.Cell>
                {[data.total.count, data.total.cost, data.total.openingAccumulated, data.total.amount, data.total.closingAccumulated, data.total.remainingValue].map(
                  (value, index) => (
                    <Table.Summary.Cell key={index} index={index + 1} align="right">
                      <strong>{formatAmount(value)}</strong>
                    </Table.Summary.Cell>
                  ),
                )}
              </Table.Summary.Row>
            ) : null
          }
        />
      </Card>
      <Card size="small" title="Từng tài sản">
        <Flex gap={8} wrap style={{ marginBottom: 12 }}>
          <Input.Search
            allowClear
            placeholder="Tìm mã, tên tài sản"
            aria-label="Tìm tài sản"
            style={{ width: 240 }}
            onSearch={(value) => filter(setSearch)(value.trim())}
          />
          <Select
            allowClear
            placeholder="Nhóm thiết bị"
            aria-label="Nhóm thiết bị"
            style={{ width: 150 }}
            options={GROUP_OPTIONS}
            value={group}
            onChange={filter(setGroup)}
          />
          <Select
            allowClear
            showSearch
            optionFilterProp="label"
            placeholder="Khoa/phòng"
            aria-label="Khoa/phòng"
            style={{ width: 220 }}
            options={(departments.data ?? []).map((d) => ({ value: d.id, label: d.name }))}
            value={departmentId}
            onChange={filter(setDepartmentId)}
          />
          <Select
            allowClear
            showSearch
            optionFilterProp="label"
            placeholder="Nhóm tài sản"
            aria-label="Nhóm tài sản"
            style={{ width: 240 }}
            options={data.byCategoryGroup.map((g) => ({ value: g.name, label: g.name }))}
            value={categoryGroup}
            onChange={filter(setCategoryGroup)}
          />
          <Select
            allowClear
            showSearch
            optionFilterProp="label"
            placeholder="Cách tính"
            aria-label="Cách tính"
            style={{ width: 260 }}
            options={BASES.map((b) => ({ value: b, label: BASIS_LABELS[b] }))}
            value={basis}
            onChange={filter(setBasis)}
          />
        </Flex>
        {lines.isError ? (
          <Alert type="error" showIcon title={errorMessage(lines.error)} />
        ) : (
          <Table
            rowKey="assetId"
            size="small"
            columns={lineColumns}
            dataSource={lineData?.items}
            loading={lines.isPending || lines.isPlaceholderData}
            scroll={{ x: 'max-content' }}
            locale={{ emptyText: 'Không có tài sản phù hợp.' }}
            pagination={{
              current: page,
              pageSize: PAGE_SIZE,
              total: lineData?.totalCount ?? 0,
              showSizeChanger: false,
              hideOnSinglePage: true,
              showTotal: (total) => `${total} tài sản`,
              onChange: setPage,
            }}
          />
        )}
      </Card>
      {reopening ? <ReopenModal year={year} onClose={() => setReopening(false)} /> : null}
    </>
  )
}
