import { ArrowLeftOutlined } from '@ant-design/icons'
import { Alert, Button, Card, Descriptions, Space, Spin, Steps, Timeline, Typography } from 'antd'
import { useState } from 'react'
import { Link, useParams } from 'react-router'
import {
  LEAVE_DECISION_LABELS,
  LEAVE_STATUS_LABELS,
  LEAVE_STEP_LABELS,
  LEAVE_TRACK_LABELS,
  formatDays,
  useLeaveRequest,
  type LeaveRequest,
  type LeaveStepInfo,
} from '../../api/leave'
import { useAuth } from '../../auth/authContext'
import { Permissions } from '../../auth/permissions'
import { PageHeader } from '../../components/PageHeader'
import { formatDate, formatDateRange, formatDateTime } from '../../utils/format'
import { errorMessage } from '../../utils/formErrors'
import { CancelLeaveModal, EscalateLeaveModal, LeaveDecisionModal } from './LeaveModals'
import { LeaveStatusTag } from './LeaveParts'

type Dialog = 'approve' | 'decline' | 'cancel' | 'escalate' | null

const STEP_STATUS = { Waiting: 'wait', Current: 'process', Approved: 'finish', Declined: 'error' } as const

function stepContent(step: LeaveStepInfo): string {
  switch (step.state) {
    case 'Approved':
    case 'Declined': {
      const decision = LEAVE_DECISION_LABELS[step.step][step.state === 'Approved' ? 'approve' : 'decline']
      const when = step.atUtc ? formatDateTime(step.atUtc) : ''
      return `${decision}: ${step.actorName ?? ''}, ${when}${step.note ? `. ${step.note}` : ''}`
    }
    case 'Current':
      return 'Đang chờ'
    default:
      return 'Chưa đến lượt'
  }
}

/** Câu tóm tắt trạng thái đơn cho người xem. */
function statusNote(leave: LeaveRequest): string | null {
  if (leave.currentStep && !leave.actions.canDecide) {
    return `Đơn đang chờ ${LEAVE_STEP_LABELS[leave.currentStep]}.`
  }
  if (leave.actions.canEscalate) {
    return 'Ban phụ trách khoa/phòng không đồng ý: nếu do yêu cầu công việc, bạn có thể trình Giám đốc duyệt.'
  }
  return null
}

/** Đơn nghỉ phép: thông tin, các cấp duyệt, số phép của người làm đơn, nhật ký; nút quyết định, hủy, trình Giám đốc theo quyền. */
export function LeaveRequestPage() {
  const { id = '' } = useParams()
  const leave = useLeaveRequest(id)
  const { user, hasPermission } = useAuth()
  const [dialog, setDialog] = useState<Dialog>(null)
  const data = leave.data
  const backPath = hasPermission(Permissions.LeaveRequest) && data?.userId === user?.id ? '/nghi-phep/don-cua-toi' : '/nghi-phep/duyet'

  if (leave.isError) {
    return (
      <>
        <PageHeader title="Đơn nghỉ phép" />
        <Alert type="error" showIcon title={errorMessage(leave.error)} />
      </>
    )
  }
  if (!data) {
    return <Spin style={{ display: 'block', padding: 48 }} />
  }

  const a = data.actions
  const step = data.currentStep
  const close = () => setDialog(null)
  const note = statusNote(data)
  const b = data.balance

  return (
    <>
      <Link to={backPath}>
        <ArrowLeftOutlined /> {backPath === '/nghi-phep/don-cua-toi' ? 'Đơn nghỉ phép của tôi' : 'Duyệt nghỉ phép'}
      </Link>
      <PageHeader
        title={`Đơn nghỉ phép ${data.number}`}
        extra={
          <Space wrap>
            {a.canDecide && step ? (
              <>
                <Button type="primary" onClick={() => setDialog('approve')}>
                  {LEAVE_DECISION_LABELS[step].approve}
                </Button>
                <Button danger onClick={() => setDialog('decline')}>
                  {LEAVE_DECISION_LABELS[step].decline}
                </Button>
              </>
            ) : null}
            {a.canEscalate ? (
              <Button type="primary" onClick={() => setDialog('escalate')}>
                Trình Giám đốc
              </Button>
            ) : null}
            {a.canCancel ? (
              <Button danger onClick={() => setDialog('cancel')}>
                Hủy đơn
              </Button>
            ) : null}
          </Space>
        }
      />
      {note ? <Alert type="info" showIcon style={{ marginBottom: 16 }} title={note} /> : null}
      <Card size="small" title="Thông tin đơn" style={{ marginBottom: 16 }}>
        <Descriptions size="small" bordered column={{ xs: 1, sm: 2, lg: 3 }}>
          <Descriptions.Item label="Người làm đơn">{data.fullName}</Descriptions.Item>
          <Descriptions.Item label="Khoa/Phòng">{data.departmentName ?? '—'}</Descriptions.Item>
          <Descriptions.Item label="Trạng thái">
            <LeaveStatusTag status={data.status} />
          </Descriptions.Item>
          <Descriptions.Item label="Thời gian nghỉ">{formatDateRange(data.fromDate, data.toDate)}</Descriptions.Item>
          <Descriptions.Item label="Số ngày nghỉ">{formatDays(data.days)}</Descriptions.Item>
          <Descriptions.Item label="Ngày làm đơn">{formatDate(data.requestedOn)}</Descriptions.Item>
          <Descriptions.Item label="Đối tượng">{LEAVE_TRACK_LABELS[data.track]}</Descriptions.Item>
          <Descriptions.Item label="Số phép năm">
            {`${formatDays(b.entitlement)} ngày, đã nghỉ ${formatDays(b.usedDays)}, còn lại ${formatDays(b.remainingDays)}`}
            {b.pendingDays > 0 ? `, đang chờ ${formatDays(b.pendingDays)}` : ''}
          </Descriptions.Item>
          <Descriptions.Item label="Lý do nghỉ phép" span="filled">
            {data.reason}
          </Descriptions.Item>
        </Descriptions>
        {data.currentStep && b.remainingDays - b.pendingDays < 0 ? (
          <Alert
            type="warning"
            showIcon
            style={{ marginTop: 12 }}
            title="Các đơn đang chờ vượt số phép còn lại của năm: Phòng TCCB xem xét trước khi xác nhận."
          />
        ) : null}
      </Card>
      <Card size="small" title="Các cấp duyệt" style={{ marginBottom: 16 }}>
        <Steps
          size="small"
          aria-label="Các cấp duyệt"
          items={data.steps.map((s) => ({ title: LEAVE_STEP_LABELS[s.step], content: stepContent(s), status: STEP_STATUS[s.state] }))}
        />
        {data.status === 'Approved' || data.status === 'Cancelled' || data.status === 'Rejected' ? (
          <Typography.Paragraph type="secondary" style={{ marginTop: 12, marginBottom: 0 }}>
            {LEAVE_STATUS_LABELS[data.status]}
            {data.closedAtUtc ? ` lúc ${formatDateTime(data.closedAtUtc)}` : ''}.
          </Typography.Paragraph>
        ) : null}
      </Card>
      <Card size="small" title="Nhật ký đơn">
        <Timeline
          items={data.entries.map((e) => ({
            key: e.id,
            title: formatDateTime(e.atUtc),
            content: (
              <>
                <div style={{ whiteSpace: 'pre-line' }}>{e.step ? `${LEAVE_STEP_LABELS[e.step]}: ${e.text}` : e.text}</div>
                <Typography.Text type="secondary" style={{ fontSize: 12 }}>
                  {e.actorName}
                </Typography.Text>
              </>
            ),
          }))}
        />
      </Card>
      {dialog === 'approve' || dialog === 'decline' ? <LeaveDecisionModal leave={data} approve={dialog === 'approve'} onClose={close} /> : null}
      {dialog === 'cancel' ? <CancelLeaveModal leave={data} requireReason={data.status === 'Approved' || data.userId !== user?.id} onClose={close} /> : null}
      {dialog === 'escalate' ? <EscalateLeaveModal leave={data} onClose={close} /> : null}
    </>
  )
}
