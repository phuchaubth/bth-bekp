import { ArrowLeftOutlined, PrinterOutlined } from '@ant-design/icons'
import { Alert, Button, Card, Descriptions, Space, Spin, Table, Tag, Timeline, Typography, type TableColumnsType } from 'antd'
import { useState } from 'react'
import { Link, useNavigate, useParams } from 'react-router'
import { ASSET_STATUS_LABELS, formatMoney } from '../../api/equipment'
import { DISK_HANDLING_LABELS, DISPOSAL_METHOD_LABELS, disposalReportPath, useDisposal, type DisposalItem } from '../../api/equipmentDisposals'
import { useAuth } from '../../auth/authContext'
import { PageHeader } from '../../components/PageHeader'
import { formatDate, formatDateTime } from '../../utils/format'
import { errorMessage } from '../../utils/formErrors'
import { ApproveDisposalModal, CompleteDisposalModal, DiskModal, DisposalReasonModal } from './DisposalModals'
import { DisposalStatusTag } from './DisposalParts'

type Dialog = { kind: 'approve' | 'reject' | 'cancel' | 'complete' } | { kind: 'disk'; item: DisposalItem } | null

const orDash = (value: string | null | undefined) => value || '—'

/** Nút ở dòng thiết bị có ổ: chưa ghi thì tháo ổ; hồ sơ còn xử lý thì sửa; đã ghi giảm thì chỉ ghi hủy ổ đang lưu kho. */
const diskAction = (item: DisposalItem, active: boolean) => (item.diskSerial ? (active ? 'Sửa tháo ổ' : 'Ghi hủy ổ') : 'Tháo ổ')

function DiskCell({ item }: { item: DisposalItem }) {
  if (!item.hasStorage) {
    return <Typography.Text type="secondary">Không có ổ lưu trữ</Typography.Text>
  }
  if (!item.diskSerial) {
    return <Tag color="warning">Chưa ghi nhận tháo ổ</Tag>
  }
  // Mỗi ý một dòng ngắn: cột không dài ra đẩy nút Tháo ổ khuất khỏi khung (màn hình 1366px).
  return (
    <>
      <div style={{ whiteSpace: 'nowrap' }}>{`Serial ${item.diskSerial}`}</div>
      <Typography.Text type="secondary" style={{ display: 'block', fontSize: 12 }}>
        {`Tháo ${item.diskRemovedOn ? formatDate(item.diskRemovedOn) : ''}, ${item.diskRemovedBy ?? ''}`}
      </Typography.Text>
      <Typography.Text type="secondary" style={{ display: 'block', fontSize: 12 }}>
        {item.diskHandling === 'Destroyed'
          ? `${DISK_HANDLING_LABELS.Destroyed} ${item.destroyedOn ? formatDate(item.destroyedOn) : ''}, biên bản ${item.destructionMinutes ?? ''}`
          : `${DISK_HANDLING_LABELS.Stored}: ${item.diskStoragePlace ?? ''}`}
      </Typography.Text>
    </>
  )
}

/** Hồ sơ thanh lý: thông tin, tài sản và ghi nhận tháo ổ, quyết định, kết quả, nhật ký; nút theo quyền (máy chủ quyết định). */
export function DisposalDetailPage() {
  const { id = '' } = useParams()
  const disposal = useDisposal(id)
  const navigate = useNavigate()
  const { user } = useAuth()
  const [dialog, setDialog] = useState<Dialog>(null)
  const data = disposal.data

  if (disposal.isError) {
    return (
      <>
        <PageHeader title="Hồ sơ thanh lý" />
        <Alert type="error" showIcon title={errorMessage(disposal.error)} />
      </>
    )
  }
  if (!data) {
    return <Spin style={{ display: 'block', padding: 48 }} />
  }

  const a = data.actions
  const close = () => setDialog(null)
  const active = data.status === 'PendingApproval' || data.status === 'Approved'
  const columns: TableColumnsType<DisposalItem> = [
    {
      title: 'Mã',
      render: (_, i) => (
        <Link to={`/thiet-bi/tai-san/${i.assetId}`} style={{ whiteSpace: 'nowrap' }}>
          {i.assetCode}
        </Link>
      ),
    },
    { title: 'Tên tài sản', dataIndex: 'assetName' },
    { title: 'Khoa', render: (_, i) => orDash(i.departmentName) },
    { title: 'Nguyên giá', align: 'right', render: (_, i) => <span style={{ whiteSpace: 'nowrap' }}>{formatMoney(i.cost)}</span> },
    {
      title: (
        <>
          <span style={{ whiteSpace: 'nowrap' }}>Trạng thái</span> trước
        </>
      ),
      render: (_, i) => ASSET_STATUS_LABELS[i.previousStatus],
    },
    { title: 'Ổ lưu trữ (QĐ-03)', render: (_, i) => <DiskCell item={i} /> },
    {
      title: '',
      // Ghim mép phải: bảng cuộn ngang (tên dài, màn hình hẹp) vẫn thấy nút.
      fixed: 'right',
      render: (_, i) =>
        a.recordDisk && i.hasStorage && i.diskHandling !== 'Destroyed' && (active || i.diskHandling === 'Stored') ? (
          <Button size="small" onClick={() => setDialog({ kind: 'disk', item: i })} aria-label={`${diskAction(i, active)} ${i.assetCode}`}>
            {diskAction(i, active)}
          </Button>
        ) : null,
    },
  ]

  return (
    <>
      <Link to="/thiet-bi/thanh-ly">
        <ArrowLeftOutlined /> Thanh lý
      </Link>
      <PageHeader
        title={`Hồ sơ ${data.number}`}
        extra={
          <Space wrap>
            {a.decide ? (
              <>
                <Button type="primary" onClick={() => setDialog({ kind: 'approve' })}>
                  Duyệt
                </Button>
                <Button danger onClick={() => setDialog({ kind: 'reject' })}>
                  Không duyệt
                </Button>
              </>
            ) : null}
            {a.complete ? (
              <Button type="primary" disabled={data.missingDisks > 0} onClick={() => setDialog({ kind: 'complete' })}>
                Ghi giảm
              </Button>
            ) : null}
            <Button icon={<PrinterOutlined />} onClick={() => void navigate(disposalReportPath(data.id))}>
              In hồ sơ
            </Button>
            {a.cancel ? (
              <Button danger onClick={() => setDialog({ kind: 'cancel' })}>
                Hủy hồ sơ
              </Button>
            ) : null}
          </Space>
        }
      />
      {active && data.missingDisks > 0 ? (
        <Alert
          type="warning"
          showIcon
          style={{ marginBottom: 16 }}
          title={`Còn ${data.missingDisks} thiết bị có ổ lưu trữ chưa ghi nhận tháo ổ: chưa ghi giảm được (QĐ-03).`}
        />
      ) : null}
      <Card size="small" title="Thông tin hồ sơ" style={{ marginBottom: 16 }}>
        <Descriptions size="small" bordered column={{ xs: 1, sm: 2, lg: 3 }}>
          <Descriptions.Item label="Trạng thái">
            <DisposalStatusTag status={data.status} />
          </Descriptions.Item>
          <Descriptions.Item label="Tổng nguyên giá">{formatMoney(data.totalCost)}</Descriptions.Item>
          <Descriptions.Item label="Lập hồ sơ">{`${data.createdByName}, ${formatDateTime(data.createdAtUtc)}`}</Descriptions.Item>
          <Descriptions.Item label="Quyết định">
            {data.decisionNumber ? `Số ${data.decisionNumber} ngày ${data.decisionDate ? formatDate(data.decisionDate) : ''}` : '—'}
          </Descriptions.Item>
          <Descriptions.Item label="Lãnh đạo duyệt">
            {data.approvedByName ? `${data.approvedByName}, ${data.approvedAtUtc ? formatDateTime(data.approvedAtUtc) : ''}` : '—'}
          </Descriptions.Item>
          <Descriptions.Item label="Ghi giảm">
            {data.completedByName ? `${data.completedByName}, ${data.completedAtUtc ? formatDateTime(data.completedAtUtc) : ''}` : '—'}
          </Descriptions.Item>
          {data.method ? (
            <Descriptions.Item label="Kết quả" span="filled">
              {`${DISPOSAL_METHOD_LABELS[data.method]} ngày ${data.disposedOn ? formatDate(data.disposedOn) : ''}`}
              {data.recipient ? `, ${data.recipient}` : ''}
              {`, thu về ${formatMoney(data.proceeds)}`}
              {data.completionNote ? `. ${data.completionNote}` : ''}
            </Descriptions.Item>
          ) : null}
          <Descriptions.Item label="Lý do thanh lý" span="filled">
            <span style={{ whiteSpace: 'pre-line' }}>{data.reason}</span>
          </Descriptions.Item>
          {data.closeReason ? (
            <Descriptions.Item label={data.status === 'Rejected' ? 'Lý do không duyệt' : 'Lý do hủy'} span="filled">
              <span style={{ whiteSpace: 'pre-line' }}>{data.closeReason}</span>
            </Descriptions.Item>
          ) : null}
        </Descriptions>
      </Card>
      <Card size="small" title={`Tài sản (${data.items.length})`} style={{ marginBottom: 16 }}>
        {/* Chữ dài xuống dòng để bảng vừa màn hình 1366 px có menu bên trái (quyết định 77); hẹp hơn 760 px mới cuộn ngang. Có cột
            ghim mép phải nên phải ghi rõ tableLayout auto (mặc định là fixed: các cột chia đều, không theo nội dung). */}
        <Table
          rowKey="assetId"
          size="small"
          columns={columns}
          dataSource={data.items}
          pagination={false}
          scroll={{ x: 760 }}
          tableLayout="auto"
        />
      </Card>
      <Card size="small" title="Nhật ký hồ sơ">
        <Timeline
          items={data.entries.map((e) => ({
            key: e.id,
            title: formatDateTime(e.atUtc),
            content: (
              <>
                <div style={{ whiteSpace: 'pre-line' }}>{e.text}</div>
                <Typography.Text type="secondary" style={{ fontSize: 12 }}>
                  {e.actorName}
                </Typography.Text>
              </>
            ),
          }))}
        />
      </Card>
      {dialog?.kind === 'disk' ? <DiskModal disposal={data} item={dialog.item} defaultRemover={user?.fullName ?? ''} onClose={close} /> : null}
      {dialog?.kind === 'approve' ? <ApproveDisposalModal disposal={data} onClose={close} /> : null}
      {dialog?.kind === 'reject' || dialog?.kind === 'cancel' ? <DisposalReasonModal disposal={data} mode={dialog.kind} onClose={close} /> : null}
      {dialog?.kind === 'complete' ? <CompleteDisposalModal disposal={data} onClose={close} /> : null}
    </>
  )
}
