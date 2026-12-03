import { ArrowLeftOutlined } from '@ant-design/icons'
import { Alert, Button, Card, Descriptions, Space, Spin, Tag, Timeline, Typography } from 'antd'
import { useState } from 'react'
import { Link, useParams } from 'react-router'
import {
  REPAIR_ACTION_LABELS,
  REPAIR_CAUSE_LABELS,
  REPAIR_METHOD_LABELS,
  equipmentApi,
  formatMoney,
  useRepair,
  type RepairDetail,
} from '../../api/equipment'
import { PageHeader } from '../../components/PageHeader'
import { formatDate, formatDateTime } from '../../utils/format'
import { errorMessage } from '../../utils/formErrors'
import { WAREHOUSE_LABEL } from './EquipmentParts'
import { DueText, RepairPriorityTag, RepairStatusTag } from './RepairParts'
import { AcceptModal, CompleteModal, PauseModal, ReasonModal, ReceiveModal } from './RepairModals'
import { useStartRepair } from './repairMutations'

type Dialog = 'receive' | 'assign' | 'pause' | 'complete' | 'accept' | 'return' | 'cancel' | null

const orDash = (value: string | null | undefined) => value || '—'

function Result({ repair }: { repair: RepairDetail }) {
  if (repair.fixed === null) {
    return <>—</>
  }
  return repair.fixed ? <Tag color="success">Sửa được</Tag> : <Tag color="error">Không sửa được (thiết bị chuyển Hỏng)</Tag>
}

/** Phiếu sửa chữa: thông tin, kết quả xử lý, nghiệm thu, nhật ký; nút thao tác theo quyền của người xem (máy chủ quyết định). */
export function RepairDetailPage() {
  const { id = '' } = useParams()
  const repair = useRepair(id)
  const start = useStartRepair()
  const [dialog, setDialog] = useState<Dialog>(null)
  const data = repair.data

  if (repair.isError) {
    return (
      <>
        <PageHeader title="Phiếu sửa chữa" />
        <Alert type="error" showIcon title={errorMessage(repair.error)} />
      </>
    )
  }
  if (!data) {
    return <Spin style={{ display: 'block', padding: 48 }} />
  }

  const a = data.actions
  const closed = data.status === 'Accepted' || data.status === 'Cancelled' || data.status === 'Completed'
  const close = () => setDialog(null)

  return (
    <>
      <Link to="/thiet-bi/sua-chua">
        <ArrowLeftOutlined /> Phiếu sửa chữa
      </Link>
      <PageHeader
        title={`Phiếu ${data.number}`}
        extra={
          <Space wrap>
            {a.receive ? (
              <Button type="primary" onClick={() => setDialog('receive')}>
                Tiếp nhận
              </Button>
            ) : null}
            {a.assign ? <Button onClick={() => setDialog('assign')}>Giao kỹ thuật viên</Button> : null}
            {a.start ? (
              <Button type="primary" loading={start.isPending} onClick={() => start.mutate(data.id)}>
                {data.status === 'Received' ? 'Bắt đầu xử lý' : 'Làm tiếp'}
              </Button>
            ) : null}
            {a.pause ? <Button onClick={() => setDialog('pause')}>Chờ linh kiện / gửi hãng</Button> : null}
            {a.complete ? (
              <Button type="primary" onClick={() => setDialog('complete')}>
                Hoàn thành
              </Button>
            ) : null}
            {a.accept ? (
              <Button type="primary" onClick={() => setDialog('accept')}>
                Nghiệm thu
              </Button>
            ) : null}
            {a.return ? (
              <Button danger onClick={() => setDialog('return')}>
                Không đồng ý nghiệm thu
              </Button>
            ) : null}
            {a.cancel ? (
              <Button danger onClick={() => setDialog('cancel')}>
                Hủy phiếu
              </Button>
            ) : null}
          </Space>
        }
      />
      <Card size="small" title="Thông tin phiếu" style={{ marginBottom: 16 }}>
        <Descriptions size="small" bordered column={{ xs: 1, sm: 2, lg: 3 }}>
          <Descriptions.Item label="Thiết bị">
            <Link to={`/thiet-bi/tai-san/${data.assetId}`}>{data.assetCode}</Link> · {data.assetName}
          </Descriptions.Item>
          <Descriptions.Item label="Khoa">
            <Space size={4} wrap>
              <span>{data.departmentName ?? WAREHOUSE_LABEL}</span>
              {data.critical ? <Tag color="red">Khoa trọng yếu</Tag> : null}
            </Space>
          </Descriptions.Item>
          <Descriptions.Item label="Trạng thái">
            <RepairStatusTag status={data.status} />
          </Descriptions.Item>
          <Descriptions.Item label="Người báo">{data.reporterName}</Descriptions.Item>
          <Descriptions.Item label="Số điện thoại">{orDash(data.contactPhone)}</Descriptions.Item>
          <Descriptions.Item label="Mức ưu tiên">
            <RepairPriorityTag priority={data.priority} />
          </Descriptions.Item>
          <Descriptions.Item label="Báo lúc">{formatDateTime(data.reportedAtUtc)}</Descriptions.Item>
          <Descriptions.Item label="Hạn xử lý">
            <DueText due={data.dueAtUtc} overdue={data.overdue} paused={data.paused} closed={closed} />
          </Descriptions.Item>
          <Descriptions.Item label="Kỹ thuật viên">{orDash(data.technicianName)}</Descriptions.Item>
          <Descriptions.Item label="Mô tả sự cố" span="filled">
            <span style={{ whiteSpace: 'pre-line' }}>{data.description}</span>
          </Descriptions.Item>
        </Descriptions>
      </Card>
      <Card size="small" title="Xử lý" style={{ marginBottom: 16 }}>
        <Descriptions size="small" bordered column={{ xs: 1, sm: 2, lg: 3 }}>
          <Descriptions.Item label="Hình thức">{data.method ? REPAIR_METHOD_LABELS[data.method] : '—'}</Descriptions.Item>
          <Descriptions.Item label="Phiếu của hãng">
            <Space size={4} wrap>
              <span>{orDash(data.vendorTicketNumber)}</span>
              {data.vendorPromisedDate ? <span>hẹn trả {formatDate(data.vendorPromisedDate)}</span> : null}
              {data.vendorLate ? <Tag color="error">Hãng trễ hẹn</Tag> : null}
            </Space>
          </Descriptions.Item>
          <Descriptions.Item label="Kết quả">
            <Result repair={data} />
          </Descriptions.Item>
          <Descriptions.Item label="Nhóm nguyên nhân">{data.cause ? REPAIR_CAUSE_LABELS[data.cause] : '—'}</Descriptions.Item>
          <Descriptions.Item label="Hành động khắc phục">{data.action ? REPAIR_ACTION_LABELS[data.action] : '—'}</Descriptions.Item>
          <Descriptions.Item label="Thời gian xử lý">
            {data.resolutionHours === null ? '—' : `${data.resolutionHours.toLocaleString('vi-VN')} giờ (trừ thời gian chờ)`}
          </Descriptions.Item>
          <Descriptions.Item label="Giờ công">{data.laborHours ? data.laborHours.toLocaleString('vi-VN') : '—'}</Descriptions.Item>
          <Descriptions.Item label="Chi phí thuê ngoài">{data.externalCost ? formatMoney(data.externalCost) : '—'}</Descriptions.Item>
          <Descriptions.Item label="Nghiệm thu">
            {data.acceptedByName ? `${data.acceptedByName}${data.rating ? `, ${data.rating}/5 sao` : ''}` : '—'}
            {data.feedback ? <div style={{ whiteSpace: 'pre-line' }}>{data.feedback}</div> : null}
          </Descriptions.Item>
          <Descriptions.Item label="Nguyên nhân cụ thể" span="filled">
            <span style={{ whiteSpace: 'pre-line' }}>{orDash(data.causeNote)}</span>
          </Descriptions.Item>
          <Descriptions.Item label="Biện pháp khắc phục" span="filled">
            <span style={{ whiteSpace: 'pre-line' }}>{orDash(data.resolution)}</span>
          </Descriptions.Item>
        </Descriptions>
        {data.returnCount > 0 ? (
          <Typography.Paragraph type="warning" style={{ marginTop: 12, marginBottom: 0 }}>
            Khoa đã không đồng ý nghiệm thu {data.returnCount} lần (xem nhật ký).
          </Typography.Paragraph>
        ) : null}
        {data.cancelReason ? (
          <Typography.Paragraph type="secondary" style={{ marginTop: 12, marginBottom: 0 }}>
            Lý do hủy: {data.cancelReason}
          </Typography.Paragraph>
        ) : null}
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
      {dialog === 'receive' || dialog === 'assign' ? <ReceiveModal repair={data} assign={dialog === 'assign'} onClose={close} /> : null}
      {dialog === 'pause' ? <PauseModal repair={data} onClose={close} /> : null}
      {dialog === 'complete' ? <CompleteModal repair={data} onClose={close} /> : null}
      {dialog === 'accept' ? <AcceptModal repair={data} onClose={close} /> : null}
      {dialog === 'return' ? (
        <ReasonModal
          title={`Không đồng ý nghiệm thu ${data.number}`}
          okText="Trả lại kỹ thuật viên"
          label="Lý do không đồng ý"
          success="Đã trả lại kỹ thuật viên."
          submit={(reason) => equipmentApi.returnRepair(data.id, reason)}
          onClose={close}
        />
      ) : null}
      {dialog === 'cancel' ? (
        <ReasonModal
          title={`Hủy phiếu ${data.number}`}
          okText="Hủy phiếu"
          label="Lý do hủy"
          success="Đã hủy phiếu."
          submit={(reason) => equipmentApi.cancel(data.id, reason)}
          onClose={close}
        />
      ) : null}
    </>
  )
}
