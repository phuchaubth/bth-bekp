import { CheckOutlined, ClockCircleOutlined, CloseOutlined, EditOutlined, PlayCircleOutlined, PoweroffOutlined, StopOutlined, UserAddOutlined, UserSwitchOutlined } from '@ant-design/icons'
import { useMutation, useQueryClient } from '@tanstack/react-query'
import { Alert, App, Button, Card, Descriptions, Empty, Flex, Popconfirm, Result, Skeleton, Space, Table, Tag, Typography, type DescriptionsProps, type TableColumnsType } from 'antd'
import { useEffect, useRef, useState } from 'react'
import { Link, useNavigate, useParams } from 'react-router'
import {
  MEETING_KIND_LABELS,
  MEETING_ROOM_STATUS_LABELS,
  MEETING_SOURCE_LABELS,
  meetingKeys,
  meetingsApi,
  useMeeting,
  type Meeting,
  type MeetingInvitee,
} from '../../api/meetings'
import { PageHeader } from '../../components/PageHeader'
import { formatDateTime } from '../../utils/format'
import { errorMessage } from '../../utils/formErrors'
import { attendanceText, editMeetingPath, meetingPlace, meetingWhen, MEETINGS_PATH } from './meetingHelpers'
import { CheckInCard, CheckInCell, MarkAttendanceModal, ScanPersonalModal } from './MeetingCheckInParts'
import { MinutesCard } from './MeetingMinutesCard'
import { useMeetingSaved } from './meetingMutations'
import { InviteModal, ReasonModal, RescheduleModal, SubstituteModal } from './MeetingModals'
import { MeetingTags, MyResponse, ResponseTag, RoomStatusTag } from './MeetingParts'
import { TasksCard } from './MeetingTaskParts'

type Dialog =
  | { kind: 'decline' }
  | { kind: 'substitute' }
  | { kind: 'invite' }
  | { kind: 'cancel' }
  | { kind: 'cancelSeries' }
  | { kind: 'rejectRoom' }
  | { kind: 'revokeRoom' }
  | { kind: 'rejectSubstitute'; invitee: MeetingInvitee }
  | { kind: 'mark'; invitee: MeetingInvitee }
  | { kind: 'scan' }
  | { kind: 'reopenAttendance' }
  | { kind: 'reschedule' }

/**
 * Chi tiết cuộc họp (quyết định 85a): thông tin, đặt phòng, danh sách người có tên và câu trả lời; thao tác theo vai trò do máy chủ
 * cho biết (trả lời, cử người thay, đăng ký họp mở; người tổ chức, thư ký sửa, hủy, mời thêm, bỏ tên; chủ trì, thư ký duyệt người
 * dự thay; Phòng HCQT duyệt, không duyệt, thu hồi phòng). Điểm danh (quyết định 85b): người tổ chức, thư ký mở mã trên máy chiếu, quét
 * mã cá nhân, điểm danh từng người trên danh sách. Sau họp (quyết định 85c): chốt điểm danh, in, xuất danh sách dự họp, biên bản (thư ký
 * ghi, chủ trì duyệt) và file đính kèm, giao việc sau họp. Quyết định 95: thư ký (người tổ chức) bấm Bắt đầu, Kết thúc họp; đổi giờ họp
 * mọi lúc trước khi kết thúc, có lý do. Mở trang thì bỏ dấu "Có thay đổi".
 */
export function MeetingDetailPage() {
  const { id = '' } = useParams()
  const meeting = useMeeting(id)
  useMarkSeen(meeting.data)
  if (meeting.isPending) {
    return <Skeleton active />
  }
  if (meeting.isError) {
    return <Result status="warning" title={errorMessage(meeting.error)} extra={<Link to={MEETINGS_PATH}>Về Cuộc họp của tôi</Link>} />
  }
  return <MeetingView meeting={meeting.data} />
}

/** Người có tên mở cuộc họp có thay đổi: báo máy chủ đã xem (một lần mỗi lần mở trang), cập nhật số trên menu. */
function useMarkSeen(meeting: Meeting | undefined) {
  const queryClient = useQueryClient()
  const sent = useRef<string | null>(null)
  const id = meeting?.summary.id
  const changed = meeting?.summary.changed ?? false
  useEffect(() => {
    if (!id || !changed || sent.current === id) return
    sent.current = id
    void meetingsApi
      .seen(id)
      .then(() => {
        queryClient.setQueryData<Meeting>(meetingKeys.detail(id), (old) => (old ? { ...old, summary: { ...old.summary, changed: false } } : old))
        void queryClient.invalidateQueries({ queryKey: meetingKeys.counts })
        void queryClient.invalidateQueries({ queryKey: ['meetings', 'mine'] })
      })
      .catch(() => undefined)
  }, [id, changed, queryClient])
}

function MeetingView({ meeting }: { meeting: Meeting }) {
  const { summary: s, actions } = meeting
  const [dialog, setDialog] = useState<Dialog | null>(null)
  const navigate = useNavigate()
  const { message } = App.useApp()
  const saved = useMeetingSaved()
  const close = () => setDialog(null)
  const run = useMutation({
    mutationFn: (action: () => Promise<Meeting>) => action(),
    onSuccess: (result) => saved(result),
    onError: (error) => void message.error(errorMessage(error)),
  })
  const act = (action: () => Promise<Meeting>, success: string) => run.mutate(action, { onSuccess: () => void message.success(success) })
  const seriesBatch = useMutation({
    mutationFn: (approve: boolean) => meetingsApi.decideSeriesRoom(s.seriesId!, approve, null),
    onSuccess: (result) => {
      saved()
      void message.success(`Đã duyệt phòng cho ${result.count} buổi họp.`)
    },
    onError: (error) => void message.error(errorMessage(error)),
  })

  const counts = {
    accepted: meeting.invitees.filter((i) => i.response === 'Accepted').length,
    declined: meeting.invitees.filter((i) => i.response === 'Declined').length,
    pending: meeting.invitees.filter((i) => i.response === 'Pending').length,
    replaced: meeting.invitees.filter((i) => i.response === 'Replaced').length,
  }
  const open = s.status === 'Scheduled' && !s.ended

  return (
    <>
      <PageHeader
        title={s.title}
        extra={
          <Space wrap>
            {actions.start ? (
              <Popconfirm
                title="Bắt đầu cuộc họp?"
                description="Người điểm danh sau giờ bắt đầu cộng số phút cho phép bị tính đi trễ."
                okText="Bắt đầu"
                cancelText="Không"
                onConfirm={() => act(() => meetingsApi.start(s.id), 'Đã bắt đầu cuộc họp.')}
              >
                <Button type="primary" icon={<PlayCircleOutlined />} loading={run.isPending}>
                  Bắt đầu họp
                </Button>
              </Popconfirm>
            ) : null}
            {actions.end ? (
              <Popconfirm
                title="Kết thúc cuộc họp?"
                description="Giờ kết thúc là lúc bấm; điểm danh bằng mã đóng lại."
                okText="Kết thúc"
                cancelText="Không"
                onConfirm={() => act(() => meetingsApi.end(s.id), 'Đã kết thúc cuộc họp.')}
              >
                <Button icon={<PoweroffOutlined />} loading={run.isPending}>
                  Kết thúc họp
                </Button>
              </Popconfirm>
            ) : null}
            {actions.reschedule ? (
              <Button icon={<ClockCircleOutlined />} onClick={() => setDialog({ kind: 'reschedule' })}>
                Đổi giờ họp
              </Button>
            ) : null}
            {actions.edit ? (
              <Button icon={<EditOutlined />} onClick={() => void navigate(editMeetingPath(s.id))}>
                Sửa
              </Button>
            ) : null}
            {actions.invite ? (
              <Button icon={<UserAddOutlined />} onClick={() => setDialog({ kind: 'invite' })}>
                Mời thêm
              </Button>
            ) : null}
            {actions.cancel ? (
              <Button danger icon={<StopOutlined />} onClick={() => setDialog({ kind: 'cancel' })}>
                Hủy cuộc họp
              </Button>
            ) : null}
            {actions.cancel && s.seriesId && (meeting.seriesIndex ?? 0) < (meeting.seriesTotal ?? 0) ? (
              <Button danger onClick={() => setDialog({ kind: 'cancelSeries' })}>
                Hủy từ buổi này trở đi
              </Button>
            ) : null}
          </Space>
        }
      />
      <Flex vertical gap={16}>
        <MeetingTags item={s} />
        {s.status === 'Cancelled' ? (
          <Alert
            type="error"
            showIcon
            title={`Cuộc họp đã hủy${meeting.cancelledByName ? ` (${meeting.cancelledByName}, ${formatDateTime(meeting.cancelledAtUtc)})` : ''}.`}
            description={meeting.cancelReason ? `Lý do: ${meeting.cancelReason}` : undefined}
          />
        ) : null}
        {s.status === 'Scheduled' && meeting.progress?.rescheduleNote ? (
          <Alert
            type="warning"
            showIcon
            title={`Giờ họp đã đổi${meeting.progress.rescheduledByName ? ` (${meeting.progress.rescheduledByName}, ${formatDateTime(meeting.progress.rescheduledAtUtc)})` : ''}: ${meetingWhen(s.startsAtUtc, s.endsAtUtc)}.`}
            description={`Lý do: ${meeting.progress.rescheduleNote}`}
          />
        ) : null}
        {open && s.roomStatus === 'Rejected' && (s.me.organizer || s.me.secretary) ? (
          <Alert
            type="warning"
            showIcon
            title="Phòng HCQT không duyệt đặt phòng."
            description={`${meeting.roomDecisionNote ? `Lý do: ${meeting.roomDecisionNote}. ` : ''}Bấm Sửa để chọn phòng, giờ khác hoặc nhập địa điểm khác.`}
          />
        ) : null}
        {open && actions.decideRoom ? (
          <Alert
            type="info"
            showIcon
            title="Đặt phòng chờ Phòng HCQT duyệt."
            action={
              <Space wrap>
                <Button size="small" type="primary" icon={<CheckOutlined />} loading={run.isPending} onClick={() => act(() => meetingsApi.decideRoom(s.id, true, null), 'Đã duyệt phòng.')}>
                  Duyệt phòng
                </Button>
                {s.seriesId ? (
                  <Popconfirm title="Duyệt phòng cho mọi buổi đang chờ của cuộc họp định kỳ này?" okText="Duyệt" cancelText="Không" onConfirm={() => seriesBatch.mutate(true)}>
                    <Button size="small" loading={seriesBatch.isPending}>
                      Duyệt cả chuỗi
                    </Button>
                  </Popconfirm>
                ) : null}
                <Button size="small" danger icon={<CloseOutlined />} onClick={() => setDialog({ kind: 'rejectRoom' })}>
                  Không duyệt
                </Button>
              </Space>
            }
          />
        ) : null}
        <RespondCard meeting={meeting} busy={run.isPending} act={act} onDecline={() => setDialog({ kind: 'decline' })} onSubstitute={() => setDialog({ kind: 'substitute' })} />
        <CheckInCard meeting={meeting} onScan={() => setDialog({ kind: 'scan' })} onReopen={() => setDialog({ kind: 'reopenAttendance' })} />
        <Card size="small" title="Thông tin cuộc họp">
          <Descriptions column={{ xs: 1, md: 2 }} size="small" items={detailItems(meeting, () => setDialog({ kind: 'revokeRoom' }))} />
        </Card>
        {s.hidden ? (
          <Alert type="info" showIcon title="Họp kín: chỉ người có tên trong cuộc họp xem được tên, nội dung và danh sách người dự." />
        ) : (
          <InviteeCard
            meeting={meeting}
            counts={counts}
            busy={run.isPending}
            act={act}
            onReject={(invitee) => setDialog({ kind: 'rejectSubstitute', invitee })}
            onMark={(invitee) => setDialog({ kind: 'mark', invitee })}
          />
        )}
        <MinutesCard meeting={meeting} />
        <TasksCard meeting={meeting} />
      </Flex>
      {dialog?.kind === 'decline' ? (
        <ReasonModal
          title="Báo vắng"
          label="Lý do vắng"
          okText="Báo vắng"
          success="Đã báo vắng."
          submit={(text) => meetingsApi.answer(s.id, 'Declined', text)}
          onClose={close}
        />
      ) : null}
      {dialog?.kind === 'substitute' ? <SubstituteModal meeting={meeting} onClose={close} /> : null}
      {dialog?.kind === 'invite' ? <InviteModal meeting={meeting} onClose={close} /> : null}
      {dialog?.kind === 'cancel' ? (
        <ReasonModal
          title="Hủy cuộc họp"
          label="Lý do hủy họp"
          field="reason"
          okText="Hủy cuộc họp"
          danger
          description="Người có tên trong cuộc họp thấy cuộc họp đã hủy kèm lý do; phòng họp được trả lại."
          success="Đã hủy cuộc họp."
          submit={(text) => meetingsApi.cancel(s.id, text ?? '')}
          onClose={close}
        />
      ) : null}
      {dialog?.kind === 'cancelSeries' ? (
        <ReasonModal
          title="Hủy các buổi họp định kỳ"
          label="Lý do hủy họp"
          field="reason"
          okText="Hủy các buổi"
          danger
          description={`Hủy buổi này và các buổi sau (buổi ${meeting.seriesIndex} đến ${meeting.seriesTotal}); các buổi đã qua giữ nguyên.`}
          success="Đã hủy các buổi họp."
          submit={(text) => meetingsApi.cancelSeries(s.seriesId!, s.id, text ?? '')}
          onClose={close}
        />
      ) : null}
      {dialog?.kind === 'rejectRoom' ? (
        <ReasonModal
          title="Không duyệt đặt phòng"
          label="Lý do không duyệt"
          okText="Không duyệt"
          danger
          description="Người tổ chức thấy lý do và đổi phòng, giờ hoặc địa điểm."
          success="Đã ghi không duyệt phòng."
          submit={(text) => meetingsApi.decideRoom(s.id, false, text)}
          onClose={close}
        />
      ) : null}
      {dialog?.kind === 'revokeRoom' ? (
        <ReasonModal
          title="Thu hồi phòng"
          label="Lý do thu hồi phòng"
          field="reason"
          okText="Thu hồi phòng"
          danger
          description="Phòng đã duyệt được trả lại; người có tên trong cuộc họp thấy dấu Có thay đổi."
          success="Đã thu hồi phòng."
          submit={(text) => meetingsApi.revokeRoom(s.id, text ?? '')}
          onClose={close}
        />
      ) : null}
      {dialog?.kind === 'reschedule' ? <RescheduleModal meeting={meeting} onClose={close} /> : null}
      {dialog?.kind === 'mark' ? <MarkAttendanceModal meeting={meeting} invitee={dialog.invitee} onClose={close} /> : null}
      {dialog?.kind === 'scan' ? <ScanPersonalModal meeting={meeting} onClose={close} /> : null}
      {dialog?.kind === 'reopenAttendance' ? (
        <ReasonModal
          title="Mở lại điểm danh"
          label="Lý do mở lại"
          okText="Mở lại"
          description="Người đã được ghi Vắng khi chốt vẫn là Vắng: thư ký sửa điểm danh từng người rồi chốt lại. Người tổ chức, chủ trì, thư ký thấy lý do mở lại."
          success="Đã mở lại điểm danh."
          submit={(text) => meetingsApi.reopenAttendance(s.id, text)}
          onClose={close}
        />
      ) : null}
      {dialog?.kind === 'rejectSubstitute' ? (
        <ReasonModal
          title={`Không đồng ý người dự thay ${dialog.invitee.substituteName ?? ''}`}
          label="Lý do không đồng ý"
          okText="Không đồng ý"
          danger
          success="Đã ghi không đồng ý người dự thay."
          submit={(text) => meetingsApi.decideSubstitute(s.id, dialog.invitee.id, false, text)}
          onClose={close}
        />
      ) : null}
    </>
  )
}

/** Thông tin cuộc họp; mục cuối kéo hết hàng (số mục lẻ vẫn thẳng hàng). */
function detailItems(meeting: Meeting, onRevoke: () => void): NonNullable<DescriptionsProps['items']> {
  const { summary: s, actions } = meeting
  const items: NonNullable<DescriptionsProps['items']> = [
    { key: 'time', label: 'Thời gian', children: meetingWhen(s.startsAtUtc, s.endsAtUtc) },
    ...(meeting.progress?.startedAtUtc
      ? [
          {
            key: 'progress',
            label: 'Diễn biến',
            children: progressText(meeting.progress),
          },
        ]
      : []),
    { key: 'place', label: 'Địa điểm', children: meetingPlace(s) },
    {
      key: 'room',
      label: 'Đặt phòng',
      children: (
        <Space orientation="vertical" size={2}>
          {s.roomId ? <RoomStatusTag status={s.roomStatus} /> : MEETING_ROOM_STATUS_LABELS.None}
          {meeting.roomDecidedByName ? (
            <Typography.Text type="secondary" style={{ fontSize: 12 }}>
              {meeting.roomDecidedByName}, {formatDateTime(meeting.roomDecidedAtUtc)}
              {meeting.roomDecisionNote ? ` – ${meeting.roomDecisionNote}` : ''}
            </Typography.Text>
          ) : null}
          {actions.revokeRoom ? (
            <Button size="small" danger onClick={onRevoke}>
              Thu hồi phòng
            </Button>
          ) : null}
        </Space>
      ),
    },
    { key: 'kind', label: 'Loại cuộc họp', children: `${MEETING_KIND_LABELS[s.kind]}${s.isConfidential ? ' (họp kín)' : ''}` },
    { key: 'department', label: 'Đơn vị tổ chức', children: s.departmentName ?? '—' },
    { key: 'organizer', label: 'Người tổ chức', children: s.organizerName },
    ...(s.hidden
      ? []
      : [
          { key: 'chair', label: 'Chủ trì', children: s.chairName },
          { key: 'secretary', label: 'Thư ký', children: s.secretaryName },
        ]),
    { key: 'people', label: 'Số người', children: attendanceText(s) },
    ...(s.seriesId ? [{ key: 'series', label: 'Họp định kỳ', children: `Buổi ${meeting.seriesIndex}/${meeting.seriesTotal} – ${s.seriesRule ?? ''}` }] : []),
    ...(meeting.content
      ? [
          {
            key: 'content',
            label: 'Nội dung',
            children: <Typography.Paragraph style={{ whiteSpace: 'pre-line', margin: 0 }}>{meeting.content}</Typography.Paragraph>,
          },
        ]
      : []),
  ]
  items[items.length - 1] = { ...items[items.length - 1], span: 'filled' }
  return items
}

/** Ai bấm Bắt đầu, Kết thúc họp, lúc nào. */
function progressText(p: NonNullable<Meeting['progress']>): string {
  const parts = [`Bắt đầu ${formatDateTime(p.startedAtUtc)}${p.startedByName ? ` (${p.startedByName})` : ''}`]
  if (p.endedAtUtc) {
    parts.push(`kết thúc ${formatDateTime(p.endedAtUtc)}${p.endedByName ? ` (${p.endedByName})` : ''}`)
  }
  return parts.join(', ')
}

interface ActProps {
  busy: boolean
  act: (action: () => Promise<Meeting>, success: string) => void
}

/** Lời mời của tôi: trả lời tham dự, vắng, cử người thay; họp mở: đăng ký, hủy đăng ký. */
function RespondCard({ meeting, busy, act, onDecline, onSubstitute }: ActProps & { meeting: Meeting; onDecline: () => void; onSubstitute: () => void }) {
  const { summary: s, actions } = meeting
  if (!actions.respond && !actions.register && !actions.unregister) {
    return null
  }
  const answered = s.me.response === 'Accepted' || s.me.response === 'Declined'
  return (
    <Card size="small" title={s.me.invited ? 'Lời mời của tôi' : 'Đăng ký dự họp'}>
      <Flex align="center" justify="space-between" gap={12} wrap>
        <Space orientation="vertical" size={4}>
          {s.me.invited ? <MyResponse item={s} /> : <Typography.Text>Họp mở: bạn có thể đăng ký dự họp ({attendanceText(s)}).</Typography.Text>}
          {s.me.invited && !answered && s.me.substituteStatus !== 'Pending' ? (
            <Typography.Text type="secondary">Bạn chưa trả lời lời mời.</Typography.Text>
          ) : null}
        </Space>
        <Space wrap>
          {actions.respond ? (
            <>
              <Button
                type={s.me.response === 'Accepted' ? 'default' : 'primary'}
                icon={<CheckOutlined />}
                loading={busy}
                disabled={s.me.response === 'Accepted'}
                onClick={() => act(() => meetingsApi.answer(s.id, 'Accepted', null), 'Đã báo tham dự.')}
              >
                Tham dự
              </Button>
              <Button icon={<CloseOutlined />} disabled={s.me.response === 'Declined'} onClick={onDecline}>
                Vắng
              </Button>
              {s.me.substituteStatus !== 'Pending' ? (
                <Button icon={<UserSwitchOutlined />} onClick={onSubstitute}>
                  Cử người thay
                </Button>
              ) : null}
            </>
          ) : null}
          {actions.register ? (
            <Button type="primary" loading={busy} onClick={() => act(() => meetingsApi.register(s.id), 'Đã đăng ký dự họp.')}>
              Đăng ký dự họp
            </Button>
          ) : null}
          {actions.unregister ? (
            <Popconfirm title="Hủy đăng ký dự họp?" okText="Hủy đăng ký" cancelText="Không" onConfirm={() => act(() => meetingsApi.unregister(s.id), 'Đã hủy đăng ký.')}>
              <Button loading={busy}>Hủy đăng ký</Button>
            </Popconfirm>
          ) : null}
        </Space>
      </Flex>
    </Card>
  )
}

interface InviteeCardProps extends ActProps {
  meeting: Meeting
  counts: { accepted: number; declined: number; pending: number; replaced: number }
  onReject: (invitee: MeetingInvitee) => void
  onMark: (invitee: MeetingInvitee) => void
}

/**
 * Danh sách người có tên: trả lời, người dự thay; chủ trì, thư ký duyệt người dự thay; người tổ chức, thư ký bỏ tên. Điểm danh của
 * mọi người (người tổ chức, chủ trì, thư ký) hoặc của mình; người tổ chức, thư ký điểm danh từng người.
 */
function InviteeCard({ meeting, counts, busy, act, onReject, onMark }: InviteeCardProps) {
  const { summary: s, actions } = meeting
  const showsAttendance = meeting.invitees.some((i) => i.attendance !== null)
  const columns: TableColumnsType<MeetingInvitee> = [
    {
      title: 'Họ tên',
      width: 190,
      render: (_, row) => (
        <Space size={4} wrap>
          <span>{row.fullName}</span>
          {row.isChair ? <Tag color="geekblue">Chủ trì</Tag> : null}
          {row.isSecretary ? <Tag color="geekblue">Thư ký</Tag> : null}
        </Space>
      ),
    },
    { title: 'Khoa/phòng', width: 150, render: (_, row) => row.departmentName ?? '—' },
    {
      title: 'Mời theo',
      width: 160,
      render: (_, row) => (row.sourceName ? `${MEETING_SOURCE_LABELS[row.source]}: ${row.sourceName}` : MEETING_SOURCE_LABELS[row.source]),
    },
    {
      title: 'Trả lời',
      width: 140,
      // Chủ trì, thư ký có tên sẵn và coi như tham dự (máy chủ ghi Tham dự).
      render: (_, row) => (
        <Space orientation="vertical" size={2}>
          <ResponseTag response={row.response} />
          {row.responseNote ? (
            <Typography.Text type="secondary" style={{ fontSize: 12 }}>
              {row.responseNote}
            </Typography.Text>
          ) : null}
        </Space>
      ),
    },
    {
      title: 'Người dự thay',
      width: 200,
      render: (_, row) =>
        row.substituteStatus === 'None' ? null : (
          <Space orientation="vertical" size={4}>
            <span>
              {row.substituteName}{' '}
              {row.substituteStatus === 'Pending' ? <Tag color="gold">Chờ duyệt</Tag> : row.substituteStatus === 'Approved' ? <Tag color="success">Đã đồng ý</Tag> : <Tag color="error">Không đồng ý</Tag>}
            </span>
            {row.substituteDecidedByName ? (
              <Typography.Text type="secondary" style={{ fontSize: 12 }}>
                {row.substituteDecidedByName}
                {row.substituteDecisionNote ? `: ${row.substituteDecisionNote}` : ''}
              </Typography.Text>
            ) : null}
            {row.substituteStatus === 'Pending' && actions.decideSubstitutes ? (
              <Space size={4}>
                <Button
                  size="small"
                  type="primary"
                  loading={busy}
                  onClick={() => act(() => meetingsApi.decideSubstitute(s.id, row.id, true, null), `Đã đồng ý ${row.substituteName} dự thay.`)}
                >
                  Đồng ý
                </Button>
                <Button size="small" danger onClick={() => onReject(row)}>
                  Không đồng ý
                </Button>
              </Space>
            ) : null}
          </Space>
        ),
    },
    ...(showsAttendance
      ? [
          {
            title: 'Điểm danh',
            width: 190,
            render: (_: unknown, row: MeetingInvitee) => (
              <Space orientation="vertical" size={4}>
                {row.attendance ? <CheckInCell attendance={row.attendance} /> : null}
                {actions.markAttendance && row.response !== 'Replaced' ? (
                  <Button size="small" onClick={() => onMark(row)}>
                    Điểm danh
                  </Button>
                ) : null}
              </Space>
            ),
          },
        ]
      : []),
    ...(actions.invite
      ? [
          {
            title: '',
            width: 70,
            render: (_: unknown, row: MeetingInvitee) =>
              row.isChair || row.isSecretary ? null : (
                <Popconfirm
                  title={`Bỏ tên ${row.fullName} khỏi cuộc họp?`}
                  okText="Bỏ tên"
                  cancelText="Không"
                  onConfirm={() => act(() => meetingsApi.removeInvitee(s.id, row.id), `Đã bỏ tên ${row.fullName}.`)}
                >
                  <Button size="small" type="link" danger>
                    Bỏ tên
                  </Button>
                </Popconfirm>
              ),
          },
        ]
      : []),
  ]
  return (
    <Card
      size="small"
      title={`Người có tên (${meeting.invitees.length})`}
      extra={
        <Typography.Text type="secondary">
          {counts.accepted} tham dự · {counts.declined} vắng · {counts.pending} chưa trả lời{counts.replaced > 0 ? ` · ${counts.replaced} cử người thay` : ''}
        </Typography.Text>
      }
      styles={{ body: { padding: 0 } }}
    >
      <Table
        rowKey="id"
        size="small"
        columns={columns}
        dataSource={meeting.invitees}
        pagination={meeting.invitees.length > 50 ? { pageSize: 50, showSizeChanger: false } : false}
        // Cột nào cũng có độ rộng: bảng không ép cột Họ tên còn vài chữ một dòng; màn hình hẹp thì cuộn ngang.
        scroll={{ x: columns.reduce((sum, column) => sum + (typeof column.width === 'number' ? column.width : 0), 0) }}
        locale={{ emptyText: <Empty image={Empty.PRESENTED_IMAGE_SIMPLE} description="Chưa có ai trong danh sách." /> }}
      />
    </Card>
  )
}
