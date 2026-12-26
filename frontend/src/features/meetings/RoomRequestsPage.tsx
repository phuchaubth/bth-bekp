import { useMutation } from '@tanstack/react-query'
import { Alert, App, Button, Empty, Popconfirm, Space, Table, Typography, type TableColumnsType } from 'antd'
import { useState } from 'react'
import { Link } from 'react-router'
import { meetingsApi, useRoomRequests, type MeetingRoomRequest } from '../../api/meetings'
import { PageHeader } from '../../components/PageHeader'
import { errorMessage } from '../../utils/formErrors'
import { attendanceText, meetingPath, meetingPlace, meetingWhen } from './meetingHelpers'
import { useMeetingSaved } from './meetingMutations'
import { ReasonModal } from './MeetingModals'
import { MeetingTags } from './MeetingParts'

type Rejecting = { request: MeetingRoomRequest; series: boolean }

/**
 * Duyệt đặt phòng (Phòng HCQT, quyết định 85a): đặt phòng đang chờ, sớm trước; duyệt hoặc không duyệt (ghi lý do) từng buổi, hoặc cả
 * các buổi đang chờ của một cuộc họp định kỳ. Họp kín chỉ hiện "Họp kín" và đơn vị tổ chức.
 */
export function RoomRequestsPage() {
  const requests = useRoomRequests()
  const saved = useMeetingSaved()
  const { message } = App.useApp()
  const [rejecting, setRejecting] = useState<Rejecting | null>(null)
  const approve = useMutation({
    mutationFn: ({ request, series }: { request: MeetingRoomRequest; series: boolean }) =>
      series ? meetingsApi.decideSeriesRoom(request.meeting.seriesId!, true, null).then((r) => r.count) : meetingsApi.decideRoom(request.meeting.id, true, null).then(() => 1),
    onSuccess: (count) => {
      saved()
      void message.success(count > 1 ? `Đã duyệt phòng cho ${count} buổi họp.` : 'Đã duyệt phòng.')
    },
    onError: (error) => void message.error(errorMessage(error)),
  })

  const rows = requests.data ?? []
  // Nút duyệt cả chuỗi chỉ ở buổi sớm nhất đang chờ của mỗi cuộc họp định kỳ (danh sách đã xếp sớm trước).
  const seriesLeads = new Set(
    rows.filter((row, index) => row.meeting.seriesId && rows.findIndex((r) => r.meeting.seriesId === row.meeting.seriesId) === index).map((row) => row.meeting.id),
  )
  const columns: TableColumnsType<MeetingRoomRequest> = [
    { title: 'Thời gian', width: 190, render: (_, row) => meetingWhen(row.meeting.startsAtUtc, row.meeting.endsAtUtc) },
    { title: 'Phòng', width: 170, render: (_, row) => meetingPlace(row.meeting) },
    {
      title: 'Cuộc họp',
      render: (_, row) => (
        <Space orientation="vertical" size={2}>
          <Link to={meetingPath(row.meeting.id)}>{row.meeting.title}</Link>
          <MeetingTags item={row.meeting} />
          {row.seriesPending > 1 ? (
            <Typography.Text type="secondary" style={{ fontSize: 12 }}>
              {row.meeting.seriesRule} – {row.seriesPending} buổi đang chờ duyệt
            </Typography.Text>
          ) : null}
        </Space>
      ),
    },
    {
      title: 'Đơn vị, người tổ chức',
      width: 210,
      render: (_, row) => (
        <>
          {row.meeting.departmentName ?? '—'}
          <Typography.Text type="secondary" style={{ display: 'block', fontSize: 12 }}>
            {row.meeting.organizerName}
          </Typography.Text>
        </>
      ),
    },
    { title: 'Số người', width: 150, render: (_, row) => attendanceText(row.meeting) },
    {
      title: 'Duyệt',
      width: 230,
      render: (_, row) => {
        const series = row.seriesPending > 1 && row.meeting.seriesId !== null && seriesLeads.has(row.meeting.id)
        return (
          <Space orientation="vertical" size={4}>
            <Space size={4} wrap>
              <Button size="small" type="primary" loading={approve.isPending} onClick={() => approve.mutate({ request: row, series: false })}>
                Duyệt
              </Button>
              <Button size="small" danger onClick={() => setRejecting({ request: row, series: false })}>
                Không duyệt
              </Button>
            </Space>
            {series ? (
              <Space size={4} wrap>
                <Popconfirm
                  title={`Duyệt phòng cho cả ${row.seriesPending} buổi đang chờ?`}
                  okText="Duyệt"
                  cancelText="Không"
                  onConfirm={() => approve.mutate({ request: row, series: true })}
                >
                  <Button size="small">Duyệt cả {row.seriesPending} buổi</Button>
                </Popconfirm>
                <Button size="small" type="link" danger onClick={() => setRejecting({ request: row, series: true })}>
                  Không duyệt cả chuỗi
                </Button>
              </Space>
            ) : null}
          </Space>
        )
      },
    },
  ]

  return (
    <>
      <PageHeader title="Duyệt đặt phòng" />
      <Typography.Paragraph type="secondary">
        Đặt phòng đang chờ Phòng HCQT duyệt, sớm trước. Phòng chỉ được giữ cho một cuộc họp trong cùng khoảng giờ; không duyệt thì người tổ
        chức thấy lý do để đổi phòng, giờ hoặc địa điểm.
      </Typography.Paragraph>
      {requests.isError ? <Alert type="error" showIcon title={errorMessage(requests.error)} style={{ marginBottom: 16 }} /> : null}
      <Table
        rowKey={(row) => row.meeting.id}
        columns={columns}
        dataSource={rows}
        loading={requests.isFetching}
        pagination={rows.length > 20 ? { pageSize: 20, showSizeChanger: false } : false}
        scroll={{ x: 1100 }}
        locale={{ emptyText: <Empty image={Empty.PRESENTED_IMAGE_SIMPLE} description="Không có đặt phòng nào chờ duyệt." /> }}
      />
      {rejecting ? (
        <ReasonModal
          title={rejecting.series ? `Không duyệt cả ${rejecting.request.seriesPending} buổi họp` : 'Không duyệt đặt phòng'}
          label="Lý do không duyệt"
          okText="Không duyệt"
          danger
          description={`${rejecting.request.meeting.title} – ${meetingWhen(rejecting.request.meeting.startsAtUtc, rejecting.request.meeting.endsAtUtc)}`}
          success="Đã ghi không duyệt phòng."
          submit={(text) =>
            rejecting.series
              ? meetingsApi.decideSeriesRoom(rejecting.request.meeting.seriesId!, false, text)
              : meetingsApi.decideRoom(rejecting.request.meeting.id, false, text)
          }
          onClose={() => setRejecting(null)}
        />
      ) : null}
    </>
  )
}
