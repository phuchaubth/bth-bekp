import { ArrowLeftOutlined, PrinterOutlined } from '@ant-design/icons'
import { Alert, Button, Card, Descriptions, Space, Spin, Steps, Table, Timeline, Typography, type TableColumnsType } from 'antd'
import { useState } from 'react'
import { Link, useNavigate, useParams } from 'react-router'
import { formatMoney } from '../../api/equipment'
import {
  TRANSFER_STATUS_LABELS,
  TRANSFER_STEP_LABELS,
  transferReportPath,
  useTransfer,
  type Transfer,
  type TransferItem,
  type TransferStepInfo,
} from '../../api/equipmentTransfers'
import { PageHeader } from '../../components/PageHeader'
import { formatDate, formatDateTime } from '../../utils/format'
import { errorMessage } from '../../utils/formErrors'
import { CompleteTransferModal, DecideTransferModal } from './TransferModals'
import { TransferStatusTag } from './TransferParts'

type Dialog = 'approve' | 'reject' | 'cancel' | 'complete' | null

const orDash = (value: string | null | undefined) => value || '—'

const STEP_STATUS = { Waiting: 'wait', Current: 'process', Approved: 'finish', Rejected: 'error' } as const

function stepContent(step: TransferStepInfo): string {
  switch (step.state) {
    case 'Approved':
      return `${step.actorName ?? ''}, ${step.atUtc ? formatDateTime(step.atUtc) : ''}`
    case 'Rejected':
      return `Từ chối: ${step.actorName ?? ''}, ${step.atUtc ? formatDateTime(step.atUtc) : ''}`
    case 'Current':
      return 'Đang chờ duyệt'
    default:
      return 'Chưa đến lượt'
  }
}

/** Lý do cấp lãnh đạo có hay không trong phiếu (theo ngưỡng lúc lập phiếu). */
function directorNote(t: Transfer): string {
  return t.needsDirector
    ? `từ ngưỡng ${formatMoney(t.directorThreshold)}: cần lãnh đạo duyệt`
    : `dưới ngưỡng ${formatMoney(t.directorThreshold)}: không cần lãnh đạo duyệt`
}

const itemColumns: TableColumnsType<TransferItem> = [
  {
    title: 'Mã',
    render: (_, i) => (
      <Link to={`/thiet-bi/tai-san/${i.assetId}`} style={{ whiteSpace: 'nowrap' }}>
        {i.assetCode}
      </Link>
    ),
  },
  { title: 'Tên tài sản', dataIndex: 'assetName' },
  { title: 'Số serial', render: (_, i) => <span style={{ whiteSpace: 'nowrap' }}>{orDash(i.serialNumber)}</span> },
  { title: 'Vị trí cũ', render: (_, i) => orDash(i.fromLocation) },
  { title: 'Nguyên giá', align: 'right', render: (_, i) => <span style={{ whiteSpace: 'nowrap' }}>{formatMoney(i.cost)}</span> },
  { title: 'Tình trạng khi giao', render: (_, i) => orDash(i.condition) },
]

/** Phiếu điều chuyển: thông tin, các cấp duyệt, tài sản, nhật ký; nút duyệt, từ chối, bàn giao, hủy theo quyền (máy chủ quyết định). */
export function TransferDetailPage() {
  const { id = '' } = useParams()
  const transfer = useTransfer(id)
  const navigate = useNavigate()
  const [dialog, setDialog] = useState<Dialog>(null)
  const data = transfer.data

  if (transfer.isError) {
    return (
      <>
        <PageHeader title="Phiếu điều chuyển" />
        <Alert type="error" showIcon title={errorMessage(transfer.error)} />
      </>
    )
  }
  if (!data) {
    return <Spin style={{ display: 'block', padding: 48 }} />
  }

  const a = data.actions
  const close = () => setDialog(null)
  const waiting = data.currentStep && !a.decide

  return (
    <>
      <Link to="/thiet-bi/dieu-chuyen">
        <ArrowLeftOutlined /> Điều chuyển
      </Link>
      <PageHeader
        title={`Phiếu ${data.number}`}
        extra={
          <Space wrap>
            {a.decide ? (
              <>
                <Button type="primary" onClick={() => setDialog('approve')}>
                  Duyệt
                </Button>
                <Button danger onClick={() => setDialog('reject')}>
                  Từ chối
                </Button>
              </>
            ) : null}
            {a.complete ? (
              <Button type="primary" onClick={() => setDialog('complete')}>
                Bàn giao
              </Button>
            ) : null}
            <Button icon={<PrinterOutlined />} onClick={() => void navigate(transferReportPath(data.id))}>
              {data.status === 'Completed' ? 'In biên bản bàn giao' : 'In phiếu'}
            </Button>
            {a.cancel ? (
              <Button danger onClick={() => setDialog('cancel')}>
                Hủy phiếu
              </Button>
            ) : null}
          </Space>
        }
      />
      {waiting && data.currentStep ? (
        <Alert
          type="info"
          showIcon
          style={{ marginBottom: 16 }}
          title={`Phiếu đang chờ cấp ${TRANSFER_STEP_LABELS[data.currentStep]} duyệt. Người lập phiếu không tự duyệt; mỗi người chỉ duyệt một cấp.`}
        />
      ) : null}
      <Card size="small" title="Thông tin phiếu" style={{ marginBottom: 16 }}>
        <Descriptions size="small" bordered column={{ xs: 1, sm: 2, lg: 3 }}>
          <Descriptions.Item label="Từ">{data.fromName}</Descriptions.Item>
          <Descriptions.Item label="Đến">{data.toName}</Descriptions.Item>
          <Descriptions.Item label="Trạng thái">
            <TransferStatusTag status={data.status} />
          </Descriptions.Item>
          <Descriptions.Item label="Vị trí mới">{orDash(data.toLocation)}</Descriptions.Item>
          <Descriptions.Item label="Người nhận">{orDash(data.receiverName)}</Descriptions.Item>
          <Descriptions.Item label="Ngày dự kiến">{data.expectedDate ? formatDate(data.expectedDate) : '—'}</Descriptions.Item>
          <Descriptions.Item label="Tổng nguyên giá">
            {formatMoney(data.totalCost)} ({directorNote(data)})
          </Descriptions.Item>
          <Descriptions.Item label="Lập phiếu">{`${data.createdByName}, ${formatDateTime(data.createdAtUtc)}`}</Descriptions.Item>
          <Descriptions.Item label="Bàn giao">
            {data.completedAtUtc ? `${data.completedByName ?? ''}, ${formatDateTime(data.completedAtUtc)}` : '—'}
          </Descriptions.Item>
          <Descriptions.Item label="Lý do điều chuyển" span="filled">
            <span style={{ whiteSpace: 'pre-line' }}>{data.reason}</span>
          </Descriptions.Item>
          {data.handoverNote ? (
            <Descriptions.Item label="Ghi chú bàn giao" span="filled">
              <span style={{ whiteSpace: 'pre-line' }}>{data.handoverNote}</span>
            </Descriptions.Item>
          ) : null}
          {data.closeReason ? (
            <Descriptions.Item label={data.status === 'Rejected' ? 'Lý do từ chối' : 'Lý do hủy'} span="filled">
              <span style={{ whiteSpace: 'pre-line' }}>{data.closeReason}</span>
            </Descriptions.Item>
          ) : null}
        </Descriptions>
      </Card>
      <Card size="small" title="Các cấp duyệt" style={{ marginBottom: 16 }}>
        <Steps
          size="small"
          aria-label="Các cấp duyệt"
          items={data.steps.map((s) => ({ title: TRANSFER_STEP_LABELS[s.step], content: stepContent(s), status: STEP_STATUS[s.state] }))}
        />
        {data.status === 'Approved' || data.status === 'Completed' ? (
          <Typography.Paragraph type="secondary" style={{ marginTop: 12, marginBottom: 0 }}>
            {data.status === 'Approved' ? 'Đã duyệt đủ các cấp: chờ kỹ thuật viên bàn giao.' : TRANSFER_STATUS_LABELS[data.status] + '.'}
          </Typography.Paragraph>
        ) : null}
      </Card>
      <Card size="small" title={`Tài sản (${data.items.length})`} style={{ marginBottom: 16 }}>
        {/* Chữ dài xuống dòng để bảng vừa màn hình 1366 px có menu bên trái (quyết định 77); hẹp hơn 720 px mới cuộn ngang. */}
        <Table rowKey="assetId" size="small" columns={itemColumns} dataSource={data.items} pagination={false} scroll={{ x: 720 }} />
      </Card>
      <Card size="small" title="Nhật ký phiếu">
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
      {dialog === 'approve' || dialog === 'reject' || dialog === 'cancel' ? <DecideTransferModal transfer={data} mode={dialog} onClose={close} /> : null}
      {dialog === 'complete' ? <CompleteTransferModal transfer={data} onClose={close} /> : null}
    </>
  )
}
