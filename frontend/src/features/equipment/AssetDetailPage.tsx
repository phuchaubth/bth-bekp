import { ArrowLeftOutlined, EditOutlined, PrinterOutlined, SettingOutlined, ToolOutlined } from '@ant-design/icons'
import { Alert, Button, Card, Descriptions, Empty, Space, Spin, Table, Tag, Timeline, Typography, type TableColumnsType } from 'antd'
import { useState } from 'react'
import { Link, useNavigate, useParams, useSearchParams } from 'react-router'
import {
  ASSET_EVENT_LABELS,
  ASSET_LABELS_PATH,
  ASSET_STATUS_LABELS,
  CONFIGURATION_FIELDS,
  MANUAL_ASSET_STATUSES,
  formatMoney,
  useAsset,
  useRepairs,
  type AssetDetail,
  type RepairListItem,
} from '../../api/equipment'
import { useMaintenanceOrders, type MaintenanceListItem } from '../../api/equipmentMaintenance'
import { useTransfers, type TransferListItem } from '../../api/equipmentTransfers'
import { PageHeader } from '../../components/PageHeader'
import { formatDate, formatDateTime } from '../../utils/format'
import { errorMessage } from '../../utils/formErrors'
import { AssetDepreciationCard } from './AssetDepreciationCard'
import { AssetInspectionsCard } from './AssetInspectionsCard'
import { AssetFormModal, ConfigurationModal } from './AssetModals'
import { useEquipmentAccess } from './equipmentAccess'
import { AssetStatusTag, EquipmentGroupTag, WAREHOUSE_LABEL, WarrantyText } from './EquipmentParts'
import { MaintenanceDue, MaintenanceStatusTag } from './MaintenanceParts'
import { RepairStatusTag } from './RepairParts'
import { ReportRepairModal } from './RepairModals'
import { TransferStatusTag } from './TransferParts'

const orDash = (value: string | null | undefined) => (value ? value : '—')
const REPAIRS_SHOWN = 10
const isOpen = (repair: RepairListItem) => repair.status !== 'Accepted' && repair.status !== 'Cancelled'

const repairColumns: TableColumnsType<RepairListItem> = [
  { title: 'Số phiếu', render: (_, row) => <Link to={`/thiet-bi/sua-chua/${row.id}`}>{row.number}</Link> },
  { title: 'Báo lúc', render: (_, row) => formatDateTime(row.reportedAtUtc) },
  {
    title: 'Sự cố',
    render: (_, row) => (
      <Typography.Paragraph ellipsis={{ rows: 2 }} style={{ marginBottom: 0, maxWidth: 360 }}>
        {row.description}
      </Typography.Paragraph>
    ),
  },
  { title: 'Trạng thái', render: (_, row) => <RepairStatusTag status={row.status} /> },
]

const maintenanceColumns: TableColumnsType<MaintenanceListItem> = [
  { title: 'Số phiếu', render: (_, row) => <Link to={`/thiet-bi/bao-tri/${row.id}`}>{row.number}</Link> },
  { title: 'Kế hoạch', dataIndex: 'planName' },
  { title: 'Hạn', render: (_, row) => <MaintenanceDue due={row.dueDate} overdue={row.overdue} /> },
  {
    title: 'Kết quả',
    render: (_, row) => (
      <Space size={4} wrap>
        <MaintenanceStatusTag status={row.status} />
        {row.failedItems > 0 ? <Tag color="warning">{`${row.failedItems} mục không đạt`}</Tag> : null}
      </Space>
    ),
  },
]

const transferColumns: TableColumnsType<TransferListItem> = [
  { title: 'Số phiếu', render: (_, row) => <Link to={`/thiet-bi/dieu-chuyen/${row.id}`}>{row.number}</Link> },
  { title: 'Lập phiếu', render: (_, row) => formatDateTime(row.createdAtUtc) },
  { title: 'Từ', dataIndex: 'fromName' },
  { title: 'Đến', dataIndex: 'toName' },
  { title: 'Trạng thái', render: (_, row) => <TransferStatusTag status={row.status} /> },
]

function UsageText({ asset }: { asset: AssetDetail }) {
  if (asset.ageYears === null) {
    return <>{`— / ${asset.lifespanYears} năm`}</>
  }
  return (
    <Space size={4} wrap>
      <span>{`${asset.ageYears} / ${asset.lifespanYears} năm`}</span>
      {asset.ageYears >= asset.lifespanYears ? <Tag color="warning">Hết thời gian sử dụng</Tag> : null}
    </Space>
  )
}

/**
 * Lý lịch thiết bị: hồ sơ, cấu hình máy, kiểm định (quyết định 74), phiếu sửa chữa, bảo trì, điều chuyển, dòng thời gian (lập, sửa, đổi cấu hình, báo hỏng, sửa xong…). Mở từ tem
 * QR với ?baohong=1 (nút Báo hỏng ở trang Phiếu sửa chữa) thì mở ngay hộp báo hỏng.
 */
export function AssetDetailPage() {
  const { id = '' } = useParams()
  const [params, setParams] = useSearchParams()
  const asset = useAsset(id)
  const repairs = useRepairs({ assetId: id, view: 'All', page: 1, pageSize: REPAIRS_SHOWN }, id !== '')
  const maintenance = useMaintenanceOrders({ assetId: id, view: 'All', page: 1, pageSize: REPAIRS_SHOWN }, id !== '')
  const transfers = useTransfers({ assetId: id, view: 'All', page: 1, pageSize: REPAIRS_SHOWN }, id !== '')
  const access = useEquipmentAccess()
  const navigate = useNavigate()
  const [editing, setEditing] = useState(false)
  const [configuring, setConfiguring] = useState(false)
  const [reporting, setReporting] = useState(false)
  const data = asset.data
  const repairList = repairs.isPlaceholderData ? undefined : repairs.data
  const openRepair = repairList?.items.find(isOpen)
  const wantsReport = params.get('baohong') === '1'

  if (asset.isError) {
    return (
      <>
        <PageHeader title="Hồ sơ tài sản" />
        <Alert type="error" showIcon title={errorMessage(asset.error)} />
      </>
    )
  }
  if (!data) {
    return <Spin style={{ display: 'block', padding: 48 }} />
  }

  const hasConfiguration = CONFIGURATION_FIELDS.some((f) => data.configuration[f.key])
  // Báo hỏng khi thiết bị ở trạng thái nhập tay (trong kho, đang dùng, hỏng) và không có phiếu chưa xong (máy chủ cũng kiểm tra).
  const canReport = repairList !== undefined && MANUAL_ASSET_STATUSES.includes(data.status) && openRepair === undefined
  const closeReport = () => {
    setReporting(false)
    if (wantsReport) {
      setParams({}, { replace: true })
    }
  }

  return (
    <>
      <Link to="/thiet-bi/tai-san">
        <ArrowLeftOutlined /> Danh sách tài sản
      </Link>
      <PageHeader
        title={`${data.code} · ${data.name}`}
        extra={
          <Space wrap>
            {canReport ? (
              <Button danger icon={<ToolOutlined />} onClick={() => setReporting(true)}>
                Báo hỏng
              </Button>
            ) : null}
            {access.manage ? (
              <Button icon={<PrinterOutlined />} onClick={() => void navigate(ASSET_LABELS_PATH, { state: { ids: [data.id] } })}>
                In tem QR
              </Button>
            ) : null}
            {data.canEditConfiguration ? (
              <Button icon={<SettingOutlined />} onClick={() => setConfiguring(true)}>
                Cấu hình máy
              </Button>
            ) : null}
            {data.canEdit ? (
              <Button type="primary" icon={<EditOutlined />} onClick={() => setEditing(true)}>
                Sửa hồ sơ
              </Button>
            ) : null}
          </Space>
        }
      />
      {wantsReport && repairList !== undefined && !canReport ? (
        <Alert
          type="info"
          showIcon
          style={{ marginBottom: 16 }}
          title={
            openRepair ? (
              <>
                Thiết bị đang có phiếu <Link to={`/thiet-bi/sua-chua/${openRepair.id}`}>{openRepair.number}</Link> chưa xong
                {openRepair.status === 'Completed' ? ' (đã sửa, chờ nghiệm thu: vẫn hỏng thì mở phiếu, bấm Không đồng ý nghiệm thu).' : '.'}
              </>
            ) : (
              `Thiết bị đang ${ASSET_STATUS_LABELS[data.status].toLowerCase()}, không báo hỏng được.`
            )
          }
        />
      ) : null}
      <Card title="Thông tin tài sản" size="small" style={{ marginBottom: 16 }}>
        <Descriptions size="small" bordered column={{ xs: 1, sm: 2, lg: 3 }}>
          <Descriptions.Item label="Mã tài sản">{data.code}</Descriptions.Item>
          <Descriptions.Item label="Loại thiết bị">
            <Space size={4} wrap>
              <span>{data.typeName}</span>
              <EquipmentGroupTag group={data.group} />
            </Space>
          </Descriptions.Item>
          <Descriptions.Item label="Trạng thái">
            <AssetStatusTag status={data.status} />
          </Descriptions.Item>
          <Descriptions.Item label="Hãng sản xuất">{orDash(data.manufacturer)}</Descriptions.Item>
          <Descriptions.Item label="Model">{orDash(data.model)}</Descriptions.Item>
          <Descriptions.Item label="Số serial">{orDash(data.serialNumber)}</Descriptions.Item>
          <Descriptions.Item label="Khoa sử dụng">{data.departmentName ?? WAREHOUSE_LABEL}</Descriptions.Item>
          <Descriptions.Item label="Vị trí đặt">{orDash(data.location)}</Descriptions.Item>
          <Descriptions.Item label="Người sử dụng">{orDash(data.assignedTo)}</Descriptions.Item>
          <Descriptions.Item label="Ngày mua">{formatDate(data.purchaseDate)}</Descriptions.Item>
          <Descriptions.Item label="Ngày đưa vào sử dụng">{formatDate(data.inServiceDate)}</Descriptions.Item>
          <Descriptions.Item label="Thời gian đã dùng / tuổi thọ">
            <UsageText asset={data} />
          </Descriptions.Item>
          <Descriptions.Item label="Nguyên giá">{formatMoney(data.cost)}</Descriptions.Item>
          <Descriptions.Item label="Nhà cung cấp">{orDash(data.supplier)}</Descriptions.Item>
          <Descriptions.Item label="Số hợp đồng">{orDash(data.contractNumber)}</Descriptions.Item>
          <Descriptions.Item label="Bảo hành đến">
            <WarrantyText until={data.warrantyUntil} expiringSoon={data.warrantyExpiringSoon} />
          </Descriptions.Item>
          <Descriptions.Item label="Ghi chú" span="filled">
            <span style={{ whiteSpace: 'pre-line' }}>{orDash(data.notes)}</span>
          </Descriptions.Item>
        </Descriptions>
      </Card>
      {/* Thiết bị y tế thường không có cấu hình máy tính: chỉ hiện thẻ khi đã ghi (ví dụ IP của máy nối mạng). */}
      {data.group === 'It' || hasConfiguration ? (
      <Card title="Cấu hình máy" size="small" style={{ marginBottom: 16 }}>
        {hasConfiguration ? (
          <Descriptions size="small" bordered column={{ xs: 1, sm: 2, lg: 3 }}>
            {CONFIGURATION_FIELDS.map((f) => (
              <Descriptions.Item key={f.key} label={f.label} span={f.multiline ? 'filled' : undefined}>
                <span style={{ whiteSpace: 'pre-line' }}>{orDash(data.configuration[f.key])}</span>
              </Descriptions.Item>
            ))}
          </Descriptions>
        ) : (
          <Typography.Text type="secondary">Chưa ghi cấu hình máy.</Typography.Text>
        )}
      </Card>
      ) : null}
      {/* Quyết định 91: Phòng TCKT, phòng quản lý thiết bị, lãnh đạo thấy hao mòn của tài sản. */}
      {access.depreciation ? <AssetDepreciationCard assetId={data.id} /> : null}
      <AssetInspectionsCard assetId={data.id} assetLabel={`${data.code} · ${data.name}`} assetStatus={data.status} />
      <Card
        title="Phiếu sửa chữa"
        size="small"
        style={{ marginBottom: 16 }}
        extra={
          (repairList?.totalCount ?? 0) > REPAIRS_SHOWN ? (
            <Link to={`/thiet-bi/sua-chua?xem=All&q=${encodeURIComponent(data.code)}`}>{`Xem cả ${repairList?.totalCount} phiếu`}</Link>
          ) : null
        }
      >
        {repairs.isError ? (
          <Alert type="error" showIcon title={errorMessage(repairs.error)} />
        ) : (
          <Table
            rowKey="id"
            size="small"
            columns={repairColumns}
            dataSource={repairList?.items}
            loading={repairList === undefined}
            pagination={false}
            scroll={{ x: 'max-content' }}
            locale={{ emptyText: 'Chưa có phiếu sửa chữa.' }}
          />
        )}
      </Card>
      <Card title="Bảo trì định kỳ" size="small" style={{ marginBottom: 16 }}>
        {maintenance.isError ? (
          <Alert type="error" showIcon title={errorMessage(maintenance.error)} />
        ) : (
          <Table
            rowKey="id"
            size="small"
            columns={maintenanceColumns}
            dataSource={maintenance.isPlaceholderData ? undefined : maintenance.data?.items}
            loading={maintenance.isPending || maintenance.isPlaceholderData}
            pagination={false}
            scroll={{ x: 'max-content' }}
            locale={{ emptyText: 'Chưa có phiếu bảo trì.' }}
          />
        )}
      </Card>
      <Card title="Điều chuyển" size="small" style={{ marginBottom: 16 }}>
        {transfers.isError ? (
          <Alert type="error" showIcon title={errorMessage(transfers.error)} />
        ) : (
          <Table
            rowKey="id"
            size="small"
            columns={transferColumns}
            dataSource={transfers.isPlaceholderData ? undefined : transfers.data?.items}
            loading={transfers.isPending || transfers.isPlaceholderData}
            pagination={false}
            scroll={{ x: 'max-content' }}
            locale={{ emptyText: 'Chưa có phiếu điều chuyển.' }}
          />
        )}
      </Card>
      <Card title="Lý lịch thiết bị" size="small">
        {data.events.length === 0 ? (
          <Empty description="Chưa có sự kiện." />
        ) : (
          <Timeline
            items={data.events.map((e) => ({
              key: e.id,
              title: formatDateTime(e.atUtc),
              content: (
                <>
                  <Typography.Text strong>{ASSET_EVENT_LABELS[e.kind]}</Typography.Text>
                  {e.referenceNumber ? <Typography.Text type="secondary">{` · ${e.referenceNumber}`}</Typography.Text> : null}
                  <div style={{ whiteSpace: 'pre-line' }}>{e.description}</div>
                  <Typography.Text type="secondary" style={{ fontSize: 12 }}>
                    {e.actorName}
                  </Typography.Text>
                </>
              ),
            }))}
          />
        )}
      </Card>
      {editing ? <AssetFormModal asset={data} onClose={() => setEditing(false)} /> : null}
      {configuring ? <ConfigurationModal asset={data} onClose={() => setConfiguring(false)} /> : null}
      {reporting || (wantsReport && canReport) ? (
        <ReportRepairModal
          assetId={data.id}
          assetLabel={`${data.code} · ${data.name}`}
          onClose={closeReport}
          onReported={(repair) => void navigate(`/thiet-bi/sua-chua/${repair.id}`)}
        />
      ) : null}
    </>
  )
}
