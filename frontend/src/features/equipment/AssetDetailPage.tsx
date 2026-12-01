import { ArrowLeftOutlined, EditOutlined, PrinterOutlined, SettingOutlined } from '@ant-design/icons'
import { Alert, Button, Card, Descriptions, Empty, Space, Spin, Tag, Timeline, Typography } from 'antd'
import { useState } from 'react'
import { Link, useNavigate, useParams } from 'react-router'
import {
  ASSET_EVENT_LABELS,
  ASSET_LABELS_PATH,
  CONFIGURATION_FIELDS,
  formatMoney,
  useAsset,
  type AssetDetail,
} from '../../api/equipment'
import { PageHeader } from '../../components/PageHeader'
import { formatDate, formatDateTime } from '../../utils/format'
import { errorMessage } from '../../utils/formErrors'
import { AssetFormModal, ConfigurationModal } from './AssetModals'
import { useEquipmentAccess } from './equipmentAccess'
import { AssetStatusTag, WAREHOUSE_LABEL, WarrantyText } from './EquipmentParts'

const orDash = (value: string | null | undefined) => (value ? value : '—')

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

/** Lý lịch thiết bị: hồ sơ, cấu hình máy, dòng thời gian (lập, sửa, đổi cấu hình; sau này sửa chữa, bảo trì, điều chuyển…). */
export function AssetDetailPage() {
  const { id = '' } = useParams()
  const asset = useAsset(id)
  const access = useEquipmentAccess()
  const navigate = useNavigate()
  const [editing, setEditing] = useState(false)
  const [configuring, setConfiguring] = useState(false)
  const data = asset.data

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

  return (
    <>
      <Link to="/thiet-bi/tai-san">
        <ArrowLeftOutlined /> Danh sách tài sản
      </Link>
      <PageHeader
        title={`${data.code} · ${data.name}`}
        extra={
          <Space wrap>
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
      <Card title="Thông tin tài sản" size="small" style={{ marginBottom: 16 }}>
        <Descriptions size="small" bordered column={{ xs: 1, sm: 2, lg: 3 }}>
          <Descriptions.Item label="Mã tài sản">{data.code}</Descriptions.Item>
          <Descriptions.Item label="Loại thiết bị">{data.typeName}</Descriptions.Item>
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
      <Card title="Cấu hình máy" size="small" style={{ marginBottom: 16 }}>
        {CONFIGURATION_FIELDS.some((f) => data.configuration[f.key]) ? (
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
    </>
  )
}
