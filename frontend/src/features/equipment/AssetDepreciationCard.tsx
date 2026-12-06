import { DeleteOutlined, EditOutlined, FilePdfOutlined, PlusOutlined } from '@ant-design/icons'
import { useMutation } from '@tanstack/react-query'
import { Alert, App, Button, Card, Descriptions, Popconfirm, Space, Spin, Table, Tag, Typography, type TableColumnsType } from 'antd'
import { useState } from 'react'
import { Link } from 'react-router'
import {
  COST_CHANGE_REASON_LABELS,
  depreciationApi,
  formatAmount,
  formatRate,
  useAssetDepreciation,
  type AssetCostChange,
  type AssetDepreciationYear,
} from '../../api/equipmentDepreciation'
import { formatDate } from '../../utils/format'
import { errorMessage } from '../../utils/formErrors'
import { DEPRECIATION_PATH, useDepreciationSaved, useFileDownload } from './depreciationHelpers'
import { BasisText, ClassificationTag } from './DepreciationParts'
import { AssetFinanceModal, CostChangeModal } from './DepreciationModals'

const dongText = (value: number | null | undefined) => (value === null || value === undefined ? '—' : `${formatAmount(value)} đ`)
const dong = (value: number | null | undefined) => <span style={{ whiteSpace: 'nowrap' }}>{dongText(value)}</span>

const yearColumns: TableColumnsType<AssetDepreciationYear> = [
  {
    title: 'Năm',
    render: (_, row) => (
      <Space size={4}>
        <Link to={`${DEPRECIATION_PATH}?nam=${row.year}`}>{row.year}</Link>
        {row.closed ? <Tag color="success">Đã chốt</Tag> : row.estimated ? <Tag>Ước tính</Tag> : <Tag color="processing">Chưa chốt</Tag>}
      </Space>
    ),
  },
  { title: 'Nguyên giá', align: 'right', render: (_, row) => formatAmount(row.line.cost) },
  { title: 'Lũy kế đầu năm', align: 'right', render: (_, row) => formatAmount(row.line.openingAccumulated) },
  { title: 'Hao mòn năm', align: 'right', render: (_, row) => <strong>{formatAmount(row.line.amount)}</strong> },
  { title: 'Lũy kế cuối năm', align: 'right', render: (_, row) => formatAmount(row.line.closingAccumulated) },
  { title: 'Giá trị còn lại', align: 'right', render: (_, row) => formatAmount(row.line.remainingValue) },
  { title: 'Cách tính', render: (_, row) => <BasisText line={row.line} /> },
]

/**
 * Thẻ Hao mòn trên hồ sơ tài sản (quyết định 91): phân loại tài sản cố định hay công cụ, dụng cụ theo bộ quy định năm nay, số hao mòn
 * năm nay, lũy kế, giá trị còn lại, các lần thay đổi nguyên giá, hao mòn từng năm. Phòng TCKT sửa thông tin kế toán, ghi thay đổi nguyên
 * giá; ai xem được thẻ cũng in được thẻ tài sản cố định (PDF).
 */
export function AssetDepreciationCard({ assetId }: { assetId: string }) {
  const query = useAssetDepreciation(assetId)
  const saved = useDepreciationSaved()
  const download = useFileDownload()
  const { message } = App.useApp()
  const [editing, setEditing] = useState(false)
  const [changing, setChanging] = useState(false)
  const remove = useMutation({
    mutationFn: (changeId: string) => depreciationApi.deleteCostChange(assetId, changeId),
    onSuccess: () => {
      saved()
      void message.success('Đã xóa lần thay đổi nguyên giá.')
    },
    onError: (e) => void message.error(errorMessage(e)),
  })
  const data = query.data
  if (!data) {
    return (
      <Card title="Hao mòn tài sản" size="small" style={{ marginBottom: 16 }}>
        {query.isError ? <Alert type="error" showIcon title={errorMessage(query.error)} /> : <Spin />}
      </Card>
    )
  }
  const line = data.current
  const fixed = data.classification === 'FixedAsset' || data.classification === 'Special'

  const changeColumns: TableColumnsType<AssetCostChange> = [
    { title: 'Ngày', render: (_, row) => formatDate(row.changedOn) },
    { title: 'Lý do', render: (_, row) => COST_CHANGE_REASON_LABELS[row.reason] },
    {
      title: 'Tăng (+), giảm (−)',
      align: 'right',
      render: (_, row) => <span style={{ whiteSpace: 'nowrap' }}>{`${row.amount > 0 ? '+' : '−'}${formatAmount(Math.abs(row.amount))}`}</span>,
    },
    { title: 'Nguyên giá sau thay đổi', align: 'right', render: (_, row) => formatAmount(row.costAfter) },
    { title: 'Số chứng từ', render: (_, row) => row.documentNumber ?? '—' },
    { title: 'Ghi chú', render: (_, row) => row.note ?? '—' },
    { title: 'Người ghi', dataIndex: 'recordedByName' },
    ...(data.canManage
      ? ([
          {
            title: '',
            width: 80,
            render: (_, row) =>
              row.canDelete ? (
                <Popconfirm
                  title="Xóa lần thay đổi nguyên giá này?"
                  description="Nguyên giá trở về số trước thay đổi."
                  okText="Xóa"
                  cancelText="Không"
                  okButtonProps={{ danger: true }}
                  onConfirm={() => remove.mutate(row.id)}
                >
                  <Button type="link" size="small" danger icon={<DeleteOutlined />} aria-label={`Xóa thay đổi ngày ${formatDate(row.changedOn)}`}>
                    Xóa
                  </Button>
                </Popconfirm>
              ) : null,
          },
        ] satisfies TableColumnsType<AssetCostChange>)
      : []),
  ]

  return (
    <Card
      title="Hao mòn tài sản"
      size="small"
      style={{ marginBottom: 16 }}
      extra={
        <Space wrap>
          {fixed ? (
            <Button size="small" icon={<FilePdfOutlined />} loading={download.isPending} onClick={() => download.mutate(() => depreciationApi.assetCard(assetId))}>
              In thẻ tài sản cố định
            </Button>
          ) : null}
          {data.canManage ? (
            <>
              <Button size="small" icon={<PlusOutlined />} onClick={() => setChanging(true)}>
                Ghi thay đổi nguyên giá
              </Button>
              <Button size="small" type="primary" icon={<EditOutlined />} onClick={() => setEditing(true)}>
                Sửa thông tin kế toán
              </Button>
            </>
          ) : null}
        </Space>
      }
    >
      {data.classification === null ? (
        <Alert type="info" showIcon style={{ marginBottom: 12 }} title={`Năm ${data.year} chưa có bộ quy định hao mòn áp dụng.`} />
      ) : null}
      {data.classification === 'Tool' ? (
        <Alert
          type="info"
          showIcon
          style={{ marginBottom: 12 }}
          title="Thiết bị dưới tiêu chuẩn tài sản cố định: quản lý như công cụ, dụng cụ, không tính hao mòn. Thiết bị cần theo dõi như tài sản cố định thì Phòng TCKT đánh dấu Tài sản cố định đặc thù."
        />
      ) : null}
      <Descriptions size="small" bordered column={{ xs: 1, sm: 2, lg: 3 }}>
        <Descriptions.Item label="Phân loại">
          {data.classification ? <ClassificationTag value={data.classification} /> : '—'}
        </Descriptions.Item>
        <Descriptions.Item label="Bộ quy định">{data.regulationName ?? '—'}</Descriptions.Item>
        <Descriptions.Item label="Nguyên giá">{dong(data.cost)}</Descriptions.Item>
        {fixed && line ? (
          <>
            <Descriptions.Item label="Loại tài sản cố định" span="filled">
              {line.categoryCode ? `${line.categoryCode} · ${line.categoryName}` : 'Chưa gắn'}
              {data.finance.categoryCode ? <Tag style={{ marginLeft: 6 }}>Ghi riêng</Tag> : null}
            </Descriptions.Item>
            <Descriptions.Item label="Thời gian sử dụng, tỷ lệ">
              {line.lifeYears ? `${line.lifeYears} năm, ${formatRate(line.ratePercent)}/năm` : '—'}
            </Descriptions.Item>
            <Descriptions.Item label="Năm bắt đầu tính">{line.startYear ?? '—'}</Descriptions.Item>
            <Descriptions.Item label={`Hao mòn năm ${data.year}`}>{dong(line.amount)}</Descriptions.Item>
            <Descriptions.Item label="Hao mòn lũy kế cuối năm">{dong(line.closingAccumulated)}</Descriptions.Item>
            <Descriptions.Item label="Giá trị còn lại">{dong(line.remainingValue)}</Descriptions.Item>
            <Descriptions.Item label="Cách tính" span="filled">
              <BasisText line={line} />
            </Descriptions.Item>
          </>
        ) : null}
        {data.finance.openingAccumulated !== null ? (
          <Descriptions.Item label={`Số dư theo sổ kế toán đến 31/12/${data.finance.openingYear}`} span="filled">
            {`Hao mòn lũy kế ${dongText(data.finance.openingAccumulated)}`}
          </Descriptions.Item>
        ) : null}
        {data.finance.note ? (
          <Descriptions.Item label="Ghi chú kế toán" span="filled">
            <span style={{ whiteSpace: 'pre-line' }}>{data.finance.note}</span>
          </Descriptions.Item>
        ) : null}
      </Descriptions>
      {data.costChanges.length > 0 ? (
        <>
          <Typography.Title level={5} style={{ marginTop: 16 }}>
            Thay đổi nguyên giá
          </Typography.Title>
          <Table rowKey="id" size="small" columns={changeColumns} dataSource={data.costChanges} pagination={false} scroll={{ x: 'max-content' }} />
        </>
      ) : null}
      {data.years.length > 0 ? (
        <>
          <Typography.Title level={5} style={{ marginTop: 16 }}>
            Hao mòn từng năm
          </Typography.Title>
          <Table rowKey="year" size="small" columns={yearColumns} dataSource={data.years} pagination={false} scroll={{ x: 'max-content' }} />
        </>
      ) : null}
      {editing ? <AssetFinanceModal assetId={assetId} onClose={() => setEditing(false)} /> : null}
      {changing ? <CostChangeModal data={data} onClose={() => setChanging(false)} /> : null}
    </Card>
  )
}
