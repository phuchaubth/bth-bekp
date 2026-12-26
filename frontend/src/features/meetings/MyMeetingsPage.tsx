import { CalendarOutlined, PlusOutlined } from '@ant-design/icons'
import { useMutation } from '@tanstack/react-query'
import { Alert, App, Button, Empty, Space, Table, Tabs, Typography, type TableColumnsType } from 'antd'
import dayjs from 'dayjs'
import { Link, useNavigate, useSearchParams } from 'react-router'
import { MEETING_KIND_LABELS, meetingsApi, useMeetingCounts, useMyMeetings, useOpenMeetings, type MeetingListItem } from '../../api/meetings'
import { useAuth } from '../../auth/authContext'
import { Permissions } from '../../auth/permissions'
import { PageHeader } from '../../components/PageHeader'
import { errorMessage } from '../../utils/formErrors'
import { afterMeetingNotes } from './meetingAfter'
import { API_DATE, attendanceText, meetingPath, meetingPlace, meetingWhen, myRoleText, NEW_MEETING_PATH } from './meetingHelpers'
import { useMeetingSaved } from './meetingMutations'
import { MeetingTags, MyResponse } from './MeetingParts'

type View = 'upcoming' | 'open' | 'past'

/** Cuộc họp sắp tới: hôm nay đến 60 ngày tới; đã qua: 60 ngày trước (máy chủ cho xem tối đa 400 ngày mỗi lần). */
const RANGE_DAYS = 60

/**
 * Cuộc họp của tôi (quyết định 85a): cuộc họp tôi tổ chức, chủ trì, làm thư ký hoặc được mời (sắp tới, đã qua), họp mở để đăng ký;
 * dải nhắc lời mời chưa trả lời, đề nghị cử người thay chờ tôi duyệt, phòng không được duyệt. Quyết định 85c: nhắc cuộc họp đã kết thúc
 * chưa chốt điểm danh (người tổ chức, thư ký), biên bản chờ chủ trì duyệt; danh sách có trạng thái biên bản.
 */
export function MyMeetingsPage() {
  const [params, setParams] = useSearchParams()
  const { hasPermission } = useAuth()
  // Quyết định 95: nhân viên chưa có quyền dùng phòng họp vẫn xem cuộc họp của mình, không tạo cuộc họp, không xem lịch phòng, họp mở.
  const booksRooms = hasPermission(Permissions.MeetingsUse) || hasPermission(Permissions.MeetingsManage)
  const view: View = params.get('xem') === 'hop-mo' && booksRooms ? 'open' : params.get('xem') === 'da-qua' ? 'past' : 'upcoming'
  const today = dayjs().startOf('day')
  const from = (view === 'past' ? today.subtract(RANGE_DAYS, 'day') : today).format(API_DATE)
  const to = (view === 'past' ? today : today.add(RANGE_DAYS, 'day')).format(API_DATE)
  const mine = useMyMeetings(from, to)
  const open = useOpenMeetings(view === 'open')
  const counts = useMeetingCounts(true).data
  const navigate = useNavigate()

  const rows =
    view === 'open'
      ? (open.data ?? [])
      : (mine.data ?? []).filter((m) => (view === 'past' ? m.ended : !m.ended)).sort((a, b) => (view === 'past' ? b.startsAtUtc.localeCompare(a.startsAtUtc) : 0))
  const query = view === 'open' ? open : mine

  const notices = [
    counts && counts.pendingInvitations > 0 ? `${counts.pendingInvitations} lời mời chưa trả lời` : null,
    counts && counts.substitutesToDecide > 0 ? `${counts.substitutesToDecide} đề nghị cử người thay chờ bạn duyệt` : null,
    counts && counts.roomsRejected > 0 ? `${counts.roomsRejected} cuộc họp không được duyệt phòng (đổi phòng, giờ hoặc nhập địa điểm khác)` : null,
    counts && counts.changed > 0 ? `${counts.changed} cuộc họp có thay đổi bạn chưa xem` : null,
    counts && counts.attendanceToLock > 0 ? `${counts.attendanceToLock} cuộc họp đã kết thúc chưa chốt điểm danh (tab Đã qua)` : null,
    counts && counts.minutesToApprove > 0 ? `${counts.minutesToApprove} biên bản chờ bạn duyệt` : null,
  ].filter(Boolean)

  return (
    <>
      <PageHeader
        title="Cuộc họp của tôi"
        extra={
          booksRooms ? (
            <Space wrap>
              <Link to="/phong-hop/lich-phong">
                <Button icon={<CalendarOutlined />}>Lịch phòng họp</Button>
              </Link>
              <Button type="primary" icon={<PlusOutlined />} onClick={() => void navigate(NEW_MEETING_PATH)}>
                Tạo cuộc họp
              </Button>
            </Space>
          ) : null
        }
      />
      {notices.length > 0 ? <Alert type="warning" showIcon title={`Cần chú ý: ${notices.join('; ')}.`} style={{ marginBottom: 16 }} /> : null}
      <Tabs
        activeKey={view}
        onChange={(key) => {
          const next = new URLSearchParams(params)
          if (key === 'upcoming') next.delete('xem')
          else next.set('xem', key === 'open' ? 'hop-mo' : 'da-qua')
          setParams(next, { replace: true })
        }}
        items={[
          { key: 'upcoming', label: `Sắp tới (${RANGE_DAYS} ngày)` },
          ...(booksRooms ? [{ key: 'open', label: 'Họp mở để đăng ký' }] : []),
          { key: 'past', label: `Đã qua (${RANGE_DAYS} ngày)` },
        ]}
      />
      {query.isError ? <Alert type="error" showIcon title={errorMessage(query.error)} style={{ marginBottom: 16 }} /> : null}
      <MeetingTable rows={rows} loading={query.isFetching} view={view} />
    </>
  )
}

function MeetingTable({ rows, loading, view }: { rows: MeetingListItem[]; loading: boolean; view: View }) {
  const columns: TableColumnsType<MeetingListItem> = [
    {
      title: 'Thời gian',
      width: 190,
      render: (_, row) => <span style={{ whiteSpace: 'nowrap' }}>{meetingWhen(row.startsAtUtc, row.endsAtUtc)}</span>,
    },
    {
      title: 'Cuộc họp',
      render: (_, row) => (
        <Space orientation="vertical" size={2}>
          <Link to={meetingPath(row.id)} style={{ fontWeight: 500 }}>
            {row.title}
          </Link>
          <MeetingTags item={row} />
          {row.seriesRule ? (
            <Typography.Text type="secondary" style={{ fontSize: 12 }}>
              {row.seriesRule}
            </Typography.Text>
          ) : null}
        </Space>
      ),
    },
    { title: 'Địa điểm', width: 200, render: (_, row) => meetingPlace(row) },
    {
      title: 'Tổ chức',
      width: 200,
      render: (_, row) => (
        <>
          {row.departmentName ?? row.organizerName}
          <Typography.Text type="secondary" style={{ display: 'block', fontSize: 12 }}>
            {row.hidden ? MEETING_KIND_LABELS[row.kind] : `Chủ trì: ${row.chairName}`}
          </Typography.Text>
        </>
      ),
    },
    view === 'open'
      ? { title: 'Số người', width: 170, render: (_, row) => <OpenRegistration item={row} /> }
      : {
          title: 'Của tôi',
          width: 200,
          render: (_, row) => (
            <Space orientation="vertical" size={2}>
              <Typography.Text>{myRoleText(row)}</Typography.Text>
              <MyResponse item={row} />
              {row.pendingSubstitutes > 0 ? (
                <Typography.Text type="warning" style={{ fontSize: 12 }}>
                  {row.pendingSubstitutes} đề nghị cử người thay chờ duyệt
                </Typography.Text>
              ) : null}
              {afterMeetingNotes(row).map((note) => (
                <Typography.Text key={note} type="warning" style={{ fontSize: 12 }}>
                  {note}
                </Typography.Text>
              ))}
            </Space>
          ),
        },
  ]

  return (
    <Table
      rowKey="id"
      size="middle"
      columns={columns}
      dataSource={rows}
      loading={loading}
      pagination={rows.length > 20 ? { pageSize: 20, showSizeChanger: false } : false}
      scroll={{ x: 960 }}
      locale={{
        emptyText: (
          <Empty
            image={Empty.PRESENTED_IMAGE_SIMPLE}
            description={
              view === 'open' ? 'Chưa có họp mở nào sắp tới.' : view === 'past' ? 'Không có cuộc họp nào trong 60 ngày qua.' : 'Bạn chưa có cuộc họp nào sắp tới.'
            }
          />
        ),
      }}
    />
  )
}

/** Họp mở: số người, đăng ký hoặc hủy đăng ký ngay trên danh sách. */
function OpenRegistration({ item }: { item: MeetingListItem }) {
  const { message } = App.useApp()
  const saved = useMeetingSaved()
  const registered = item.me.invited && item.me.response !== 'Declined'
  const full = item.capacity !== null && item.attendingCount >= item.capacity
  const mutation = useMutation({
    mutationFn: () => (registered ? meetingsApi.unregister(item.id) : meetingsApi.register(item.id)),
    onSuccess: (meeting) => {
      saved(meeting)
      void message.success(registered ? 'Đã hủy đăng ký.' : 'Đã đăng ký dự họp.')
    },
    onError: (error) => void message.error(errorMessage(error)),
  })
  const lead = item.me.chair || item.me.secretary
  return (
    <Space orientation="vertical" size={4}>
      <Typography.Text>{attendanceText(item)}</Typography.Text>
      {lead ? null : registered ? (
        item.me.selfRegistered ? (
          <Button size="small" loading={mutation.isPending} onClick={() => mutation.mutate()}>
            Hủy đăng ký
          </Button>
        ) : (
          <Typography.Text type="secondary" style={{ fontSize: 12 }}>
            Bạn có tên trong cuộc họp
          </Typography.Text>
        )
      ) : (
        <Button size="small" type="primary" disabled={full} loading={mutation.isPending} onClick={() => mutation.mutate()}>
          {full ? 'Đã đủ chỗ' : 'Đăng ký dự họp'}
        </Button>
      )}
    </Space>
  )
}
