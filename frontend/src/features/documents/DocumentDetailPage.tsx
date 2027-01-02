import { ArrowLeftOutlined } from '@ant-design/icons'
import { useMutation } from '@tanstack/react-query'
import { Alert, App, Button, Card, Descriptions, Flex, Result, Skeleton, Space, Tag, Timeline, Typography } from 'antd'
import { useState } from 'react'
import { Link, useParams } from 'react-router'
import { ApiError } from '../../api/http'
import {
  DOC_EVENT_LABELS,
  DOC_STEP_STATUS_LABELS,
  DOC_TYPE_LABELS,
  documentsApi,
  useDoc,
  type DocDetail,
  type DocEventKind,
  type DocStep,
  type DocStepStatus,
} from '../../api/documents'
import { PageHeader } from '../../components/PageHeader'
import { formatDate, formatDateTime } from '../../utils/format'
import { errorMessage } from '../../utils/formErrors'
import { docWhere, formatDuration, newestFirst, stepsByRound, useDocSaved } from './documentHelpers'
import { DocFileList, DocFileUpload } from './DocumentFiles'
import { DocNoteModal, IssueDocModal, SaveDocModal, SubmitDocModal } from './DocumentModals'
import { DocStatusTag } from './DocumentsPage'

const STEP_COLORS: Record<DocStepStatus, string> = {
  Waiting: 'default',
  Current: 'processing',
  Approved: 'success',
  Returned: 'volcano',
  Skipped: 'default',
}

const EVENT_COLORS: Partial<Record<DocEventKind, string>> = {
  StepApproved: 'green',
  Completed: 'green',
  Issued: 'green',
  StepReturned: 'red',
  Cancelled: 'red',
  Withdrawn: 'orange',
  FileAdded: 'gray',
  FileRemoved: 'gray',
  Edited: 'gray',
}

type Action = 'edit' | 'submit' | 'approve' | 'return' | 'withdraw' | 'cancel' | 'issue'

/**
 * Chi tiết một hồ sơ trình ký: thông tin và các mốc thời gian, nút thao tác theo vai của người xem, tiến trình ký từng lần trình (ai nhận
 * lúc nào, giữ bao lâu, quyết định gì, ý kiến, bản đã ký), file (bản thảo theo lần trình, bản ban hành) và nhật ký mọi thao tác.
 */
export function DocumentDetailPage() {
  const { id = '' } = useParams()
  const query = useDoc(id)
  const [action, setAction] = useState<Action | null>(null)
  const saved = useDocSaved()
  const { message } = App.useApp()
  const accept = useMutation({
    mutationFn: () => documentsApi.accept(id),
    onSuccess: (result) => {
      saved(result)
      void message.success('Đã nhận việc soạn văn bản.')
    },
    onError: (error) => void message.error(errorMessage(error)),
  })

  if (query.isPending) {
    return <Skeleton active />
  }
  if (query.isError) {
    const missing = query.error instanceof ApiError && query.error.status === 404
    return (
      <Result
        status={missing ? '404' : 'error'}
        title={missing ? 'Không tìm thấy hồ sơ' : 'Không tải được hồ sơ'}
        subTitle={missing ? 'Hồ sơ không có hoặc bạn không có tên trong hồ sơ này.' : errorMessage(query.error)}
        extra={<Link to="/trinh-ky">Về danh sách hồ sơ</Link>}
      />
    )
  }

  const doc = query.data
  const { info, can } = doc
  const close = () => setAction(null)
  const drafts = doc.files.filter((f) => f.kind === 'Draft')
  const issued = doc.files.filter((f) => f.kind === 'Issued')
  const draftRounds = [...new Set(drafts.map((f) => f.round))].sort((a, b) => b - a)
  const hasActions = can.accept || can.edit || can.submit || can.withdraw || can.decide || can.issue || can.cancel

  return (
    <>
      <PageHeader
        title={`Hồ sơ ${info.code}`}
        extra={
          <Link to="/trinh-ky">
            <Button icon={<ArrowLeftOutlined />}>Danh sách hồ sơ</Button>
          </Link>
        }
      />
      {info.needsMe ? <Alert type="info" showIcon title={needsMeText(doc)} style={{ marginBottom: 16 }} /> : null}
      {info.status === 'Cancelled' ? (
        <Alert
          type="warning"
          showIcon
          title={`Hồ sơ đã hủy lúc ${formatDateTime(doc.cancelledAtUtc)} bởi ${doc.cancelledByName ?? '—'}. Lý do: ${doc.cancelReason ?? '—'}`}
          style={{ marginBottom: 16 }}
        />
      ) : null}
      <Card style={{ marginBottom: 16 }}>
        <Typography.Title level={4} style={{ marginTop: 0 }}>
          {info.title}
        </Typography.Title>
        <Descriptions
          size="small"
          column={{ xs: 1, md: 2 }}
          items={[
            { key: 'type', label: 'Loại văn bản', children: DOC_TYPE_LABELS[info.docType] },
            { key: 'status', label: 'Trạng thái', children: <DocStatusTag doc={info} /> },
            { key: 'drafter', label: 'Người soạn', children: [info.drafterName, info.departmentName].filter(Boolean).join(', ') },
            { key: 'by', label: 'Người giao', children: info.requestedByName ?? 'Tự lập hồ sơ' },
            {
              key: 'due',
              label: 'Hạn hoàn thành',
              children: info.dueDate ? (
                <Typography.Text type={info.isOverdue ? 'danger' : undefined}>
                  {formatDate(info.dueDate)}
                  {info.isOverdue ? ' (quá hạn)' : ''}
                </Typography.Text>
              ) : (
                'Không đặt hạn'
              ),
            },
            { key: 'where', label: 'Đang ở', children: docWhere(info) },
            ...(info.issuedNumber
              ? [
                  { key: 'number', label: 'Số, ký hiệu', children: info.issuedNumber },
                  { key: 'date', label: 'Ngày văn bản', children: formatDate(info.issuedDate) },
                ]
              : []),
            ...(doc.summary
              ? [{ key: 'summary', label: 'Nội dung', span: 'filled' as const, children: <span style={{ whiteSpace: 'pre-wrap' }}>{doc.summary}</span> }]
              : []),
          ]}
        />
        <Typography.Title level={5}>Các mốc thời gian</Typography.Title>
        <Descriptions
          size="small"
          column={{ xs: 1, md: 3 }}
          items={[
            { key: 'created', label: info.requestedByName ? 'Giao việc' : 'Lập hồ sơ', children: formatDateTime(info.createdAtUtc) },
            ...(info.requestedByName ? [{ key: 'accepted', label: 'Nhận việc', children: formatDateTime(doc.acceptedAtUtc) }] : []),
            { key: 'first', label: 'Trình lần đầu', children: formatDateTime(doc.firstSubmittedAtUtc) },
            ...(info.round > 1 ? [{ key: 'last', label: `Trình lần ${info.round}`, children: formatDateTime(info.submittedAtUtc) }] : []),
            { key: 'approved', label: 'Ký duyệt xong', children: formatDateTime(info.approvedAtUtc) },
            { key: 'issued', label: 'Ban hành', children: formatDateTime(info.issuedAtUtc) },
            ...(info.approvedAtUtc && doc.firstSubmittedAtUtc
              ? [
                  {
                    key: 'total',
                    label: 'Từ trình lần đầu tới ký xong',
                    children: formatDuration(doc.firstSubmittedAtUtc, info.approvedAtUtc),
                  },
                ]
              : []),
          ]}
        />
        {hasActions ? (
          <Space wrap style={{ marginTop: 16 }}>
            {can.accept ? (
              <Button type="primary" loading={accept.isPending} onClick={() => accept.mutate()}>
                Nhận việc
              </Button>
            ) : null}
            {can.decide ? (
              <>
                <Button type="primary" onClick={() => setAction('approve')}>
                  Đồng ý
                </Button>
                <Button danger onClick={() => setAction('return')}>
                  Trả lại
                </Button>
              </>
            ) : null}
            {can.submit ? (
              <Button type="primary" onClick={() => setAction('submit')}>
                {info.round > 0 ? 'Trình ký lại' : 'Trình ký'}
              </Button>
            ) : null}
            {can.issue ? (
              <Button type="primary" onClick={() => setAction('issue')}>
                Ghi số, ban hành
              </Button>
            ) : null}
            {can.edit ? <Button onClick={() => setAction('edit')}>Sửa hồ sơ</Button> : null}
            {can.withdraw ? <Button onClick={() => setAction('withdraw')}>Rút hồ sơ về sửa</Button> : null}
            {can.cancel ? (
              <Button danger type="text" onClick={() => setAction('cancel')}>
                Hủy hồ sơ
              </Button>
            ) : null}
          </Space>
        ) : null}
      </Card>

      <Card title="Tiến trình ký" style={{ marginBottom: 16 }}>
        {doc.steps.length === 0 ? (
          <Typography.Text type="secondary">Hồ sơ chưa trình ký.</Typography.Text>
        ) : (
          stepsByRound(doc.steps).map(({ round, steps }) => (
            <section key={round} aria-label={`Lần trình ${round}`} style={{ marginBottom: 16 }}>
              <Typography.Text strong>Lần trình {round}</Typography.Text>
              <Flex vertical gap={10} style={{ marginTop: 8 }}>
                {steps.map((step) => (
                  <StepRow key={step.id} step={step} doc={doc} />
                ))}
              </Flex>
            </section>
          ))
        )}
      </Card>

      <Card title="File của hồ sơ" style={{ marginBottom: 16 }}>
        <Typography.Text strong>Bản thảo</Typography.Text>
        <div style={{ margin: '8px 0 12px' }}>
          {drafts.length === 0 ? <Typography.Text type="secondary">Chưa có bản thảo.</Typography.Text> : null}
          {draftRounds.map((round) => (
            <div key={round} style={{ marginBottom: 8 }}>
              {draftRounds.length > 1 || round > 1 ? (
                <Typography.Text type="secondary" style={{ fontSize: 12 }}>
                  Bản của lần trình {round}
                </Typography.Text>
              ) : null}
              <DocFileList files={drafts.filter((f) => f.round === round)} />
            </div>
          ))}
          {can.addDraft ? <DocFileUpload docId={info.id} kind="Draft" label="Đính kèm bản thảo" count={doc.files.length} /> : null}
        </div>
        <Typography.Text strong>Bản đã ký</Typography.Text>
        <div style={{ margin: '8px 0 12px' }}>
          <Typography.Text type="secondary">
            {doc.files.some((f) => f.kind === 'Signed')
              ? 'Xem ở từng bước ký trong Tiến trình ký.'
              : 'Chưa có. Người ký đính kèm bản đã ký ở bước của mình trong Tiến trình ký.'}
          </Typography.Text>
        </div>
        <Typography.Text strong>Bản ban hành (đã ghi số, đóng dấu)</Typography.Text>
        <div style={{ marginTop: 8 }}>
          <DocFileList files={issued} empty={can.addIssued ? undefined : 'Chưa có.'} />
          {can.addIssued ? (
            <div style={{ marginTop: 8 }}>
              <DocFileUpload docId={info.id} kind="Issued" label="Đính kèm bản ban hành" count={doc.files.length} />
            </div>
          ) : null}
        </div>
      </Card>

      <Card title="Nhật ký trình ký" extra={<Typography.Text type="secondary">Mới nhất ở trên</Typography.Text>}>
        <Timeline
          items={newestFirst(doc.events).map(({ event, previousAtUtc }, index) => ({
            key: index,
            color: EVENT_COLORS[event.kind] ?? 'blue',
            content: (
              <>
                <Typography.Text strong>{DOC_EVENT_LABELS[event.kind]}</Typography.Text>
                {event.round > 0 && (event.kind === 'Submitted' || event.kind === 'StepApproved' || event.kind === 'StepReturned') ? (
                  <Typography.Text type="secondary"> · lần trình {event.round}</Typography.Text>
                ) : null}
                <br />
                <Typography.Text type="secondary" style={{ fontSize: 12 }}>
                  {formatDateTime(event.atUtc)} · {event.byName}
                  {previousAtUtc ? ` · sau mốc trước ${formatDuration(previousAtUtc, event.atUtc)}` : ''}
                </Typography.Text>
                {event.note ? <div style={{ whiteSpace: 'pre-wrap' }}>{event.note}</div> : null}
              </>
            ),
          }))}
        />
      </Card>

      {action === 'edit' ? <SaveDocModal mode="edit" doc={doc} onClose={close} /> : null}
      {action === 'submit' ? <SubmitDocModal doc={doc} onClose={close} /> : null}
      {action === 'issue' ? <IssueDocModal doc={doc} onClose={close} /> : null}
      {action === 'approve' ? (
        <DocNoteModal
          title="Đồng ý"
          label="Ý kiến (không bắt buộc)"
          okText="Đồng ý"
          required={false}
          description="Đồng ý thì hồ sơ chuyển tới người ký kế tiếp; bạn là người ký cuối thì hồ sơ chuyển văn thư ban hành. Bản đã ký đính kèm ở bước của bạn (trước hoặc sau khi bấm Đồng ý)."
          success="Đã đồng ý."
          submit={(note) => documentsApi.approve(info.id, note)}
          onClose={close}
        />
      ) : null}
      {action === 'return' ? (
        <DocNoteModal
          title="Trả lại hồ sơ"
          label="Ý kiến trả lại"
          okText="Trả lại"
          danger
          description="Hồ sơ về người soạn để sửa và trình lại; những người ký sau bạn chưa nhận hồ sơ."
          success="Đã trả lại hồ sơ cho người soạn."
          submit={(note) => documentsApi.return(info.id, note)}
          onClose={close}
        />
      ) : null}
      {action === 'withdraw' ? (
        <DocNoteModal
          title="Rút hồ sơ về sửa"
          label="Lý do rút"
          okText="Rút hồ sơ"
          description="Lần trình đang chạy dừng lại; sửa xong bạn trình lại từ đầu."
          success="Đã rút hồ sơ về."
          submit={(note) => documentsApi.withdraw(info.id, note)}
          onClose={close}
        />
      ) : null}
      {action === 'cancel' ? (
        <DocNoteModal
          title="Hủy hồ sơ"
          label="Lý do hủy"
          okText="Hủy hồ sơ"
          danger
          description="Hồ sơ đã hủy vẫn còn trong danh sách và nhật ký, không trình ký tiếp được."
          success="Đã hủy hồ sơ."
          submit={(note) => documentsApi.cancel(info.id, note)}
          onClose={close}
        />
      ) : null}
    </>
  )
}

function needsMeText(doc: DocDetail): string {
  const { can, info } = doc
  if (can.accept) return 'Bạn được giao soạn văn bản này: bấm Nhận việc để bắt đầu.'
  if (can.decide) return 'Hồ sơ đang chờ bạn ký: xem bản thảo, rồi Đồng ý hoặc Trả lại.'
  if (can.issue) return 'Hồ sơ đã ký duyệt đủ: đính kèm bản ban hành, rồi ghi số và ban hành.'
  if (info.status === 'Returned') return 'Hồ sơ bị trả lại: xem ý kiến, sửa bản thảo rồi trình ký lại.'
  return 'Hồ sơ đang ở bạn: đính kèm bản thảo rồi trình ký.'
}

/** Một bước ký: người ký, nhận lúc nào, quyết định lúc nào, giữ hồ sơ bao lâu, ý kiến, bản đã ký. */
function StepRow({ step, doc }: { step: DocStep; doc: DocDetail }) {
  const files = doc.files.filter((f) => f.stepId === step.id)
  return (
    <div role="group" aria-label={`Bước ${step.order}: ${step.signerName}`} style={{ borderInlineStart: '3px solid #d9d9d9', paddingInlineStart: 12 }}>
      <Flex align="center" gap={8} wrap>
        <Typography.Text strong>
          {step.order}. {step.signerName}
        </Typography.Text>
        {step.signerTitle ? <Typography.Text type="secondary">{step.signerTitle}</Typography.Text> : null}
        <Tag color={STEP_COLORS[step.status]}>{DOC_STEP_STATUS_LABELS[step.status]}</Tag>
      </Flex>
      {step.receivedAtUtc ? (
        <Typography.Text type="secondary" style={{ fontSize: 12 }}>
          Nhận {formatDateTime(step.receivedAtUtc)}
          {step.decidedAtUtc
            ? ` · ${step.status === 'Returned' ? 'trả lại' : 'đồng ý'} ${formatDateTime(step.decidedAtUtc)} · giữ ${formatDuration(step.receivedAtUtc, step.decidedAtUtc)}`
            : step.status === 'Current'
              ? ` · đã chờ ${formatDuration(step.receivedAtUtc)}`
              : ''}
        </Typography.Text>
      ) : null}
      {step.comment ? <div style={{ whiteSpace: 'pre-wrap' }}>Ý kiến: {step.comment}</div> : null}
      {files.length > 0 ? (
        <div style={{ marginTop: 4 }}>
          <DocFileList files={files} />
        </div>
      ) : null}
      {step.canAttach ? (
        <div style={{ marginTop: 6 }}>
          <DocFileUpload docId={doc.info.id} kind="Signed" stepId={step.id} label="Đính kèm bản đã ký" count={doc.files.length} size="small" />
        </div>
      ) : null}
    </div>
  )
}
