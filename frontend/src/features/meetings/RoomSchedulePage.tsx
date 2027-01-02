import { LeftOutlined, PlusOutlined, RightOutlined } from '@ant-design/icons'
import { Alert, Button, DatePicker, Empty, Flex, Space, Tag, Tooltip, Typography } from 'antd'
import dayjs, { type Dayjs } from 'dayjs'
import type { CSSProperties } from 'react'
import { Link, useNavigate, useSearchParams } from 'react-router'
import { MEETING_ROOM_STATUS_LABELS, useRoomSchedule, type MeetingRoomBooking } from '../../api/meetings'
import { BORDER, TEXT_SECONDARY } from '../../app/theme'
import { useAuth } from '../../auth/authContext'
import { Permissions } from '../../auth/permissions'
import { PageHeader } from '../../components/PageHeader'
import { errorMessage } from '../../utils/formErrors'
import { API_DATE, dayName, meetingPath, NEW_MEETING_PATH, SHOW_DATE, weekStart } from './meetingHelpers'

/** Ô lịch: đã duyệt nền xanh ngọc nhạt, chờ duyệt viền vàng nét đứt; của tôi viền đậm. Màu chữ giữ màu chữ thường (đủ tương phản). */
const BOOKING_STYLE: Record<'Approved' | 'Pending', CSSProperties> = {
  Approved: { background: '#e6f4f1', border: '1px solid #8cc9bd' },
  Pending: { background: '#fffbe6', border: '1px dashed #d4a017' },
}

/**
 * Lịch phòng họp theo tuần (quyết định 85a): mỗi dòng một phòng, mỗi cột một ngày; ô ghi giờ, tên cuộc họp, đơn vị (họp kín chỉ ghi
 * "Họp kín" với người không có tên trong cuộc họp), đặt phòng chờ duyệt hoặc đã duyệt. Bấm dấu + ở ô trống để đặt phòng ngày đó.
 */
export function RoomSchedulePage() {
  const [params, setParams] = useSearchParams()
  const navigate = useNavigate()
  const { hasPermission } = useAuth()
  const manages = hasPermission(Permissions.MeetingsManage)
  const requested = params.get('tuan')
  const monday = weekStart(requested && /^\d{4}-\d{2}-\d{2}$/.test(requested) ? dayjs(requested) : dayjs())
  const days = Array.from({ length: 7 }, (_, i) => monday.add(i, 'day'))
  const from = monday.format(API_DATE)
  const to = monday.add(6, 'day').format(API_DATE)
  const schedule = useRoomSchedule(from, to)
  const today = dayjs().startOf('day')

  const goTo = (date: Dayjs) => {
    const next = new URLSearchParams(params)
    next.set('tuan', weekStart(date).format(API_DATE))
    setParams(next, { replace: true })
  }

  const rooms = schedule.data?.rooms ?? []
  const bookings = schedule.data?.bookings ?? []
  const cellBookings = (roomId: string, day: Dayjs) =>
    bookings.filter((b) => b.roomId === roomId && dayjs(b.startsAtUtc).isBefore(day.endOf('day')) && dayjs(b.endsAtUtc).isAfter(day.startOf('day')))

  return (
    <>
      <PageHeader
        title="Lịch phòng họp"
        extra={
          <Button type="primary" icon={<PlusOutlined />} onClick={() => void navigate(NEW_MEETING_PATH)}>
            Tạo cuộc họp
          </Button>
        }
      />
      <Flex align="center" gap={8} wrap style={{ marginBottom: 12 }}>
        <Button icon={<LeftOutlined />} aria-label="Tuần trước" onClick={() => goTo(monday.subtract(7, 'day'))} />
        <DatePicker
          picker="week"
          allowClear={false}
          value={monday}
          format={(value) => `${weekStart(value).format('DD/MM')} – ${weekStart(value).add(6, 'day').format(SHOW_DATE)}`}
          onChange={(value) => value && goTo(value)}
          aria-label="Chọn tuần"
        />
        <Button icon={<RightOutlined />} aria-label="Tuần sau" onClick={() => goTo(monday.add(7, 'day'))} />
        <Button onClick={() => goTo(dayjs())}>Tuần này</Button>
        <Space size={4} wrap style={{ marginInlineStart: 'auto' }}>
          <Tag style={BOOKING_STYLE.Approved}>Đã duyệt</Tag>
          <Tag style={BOOKING_STYLE.Pending}>Chờ duyệt</Tag>
        </Space>
      </Flex>
      {schedule.isError ? <Alert type="error" showIcon title={errorMessage(schedule.error)} style={{ marginBottom: 12 }} /> : null}
      {schedule.data && rooms.length === 0 ? (
        <Empty description={manages ? 'Chưa có phòng họp: thêm phòng ở trang Phòng họp và nhóm mời.' : 'Chưa có phòng họp nào.'} />
      ) : (
        <div style={{ overflowX: 'auto', border: `1px solid ${BORDER}`, borderRadius: 8, background: '#ffffff' }}>
          <table aria-label="Lịch phòng họp trong tuần" style={{ width: '100%', minWidth: 1040, borderCollapse: 'collapse', tableLayout: 'fixed' }}>
            <thead>
              <tr>
                <th scope="col" style={{ ...headStyle, width: 160, textAlign: 'left' }}>
                  Phòng
                </th>
                {days.map((day) => (
                  <th
                    key={day.format(API_DATE)}
                    scope="col"
                    style={{ ...headStyle, background: day.isSame(today, 'day') ? '#e6f4f1' : headStyle.background }}
                  >
                    {dayName(day)}
                    <div style={{ fontWeight: 400, color: TEXT_SECONDARY }}>{day.format('DD/MM')}</div>
                  </th>
                ))}
              </tr>
            </thead>
            <tbody>
              {rooms.map((room) => (
                <tr key={room.id}>
                  <th scope="row" style={{ ...cellStyle, textAlign: 'left', fontWeight: 500 }}>
                    {room.name}
                    <div style={{ fontWeight: 400, fontSize: 12, color: TEXT_SECONDARY }}>
                      {[room.capacity ? `${room.capacity} chỗ` : null, room.location].filter(Boolean).join(' · ')}
                    </div>
                  </th>
                  {days.map((day) => {
                    const items = cellBookings(room.id, day)
                    const past = day.isBefore(today, 'day')
                    return (
                      <td key={day.format(API_DATE)} style={{ ...cellStyle, background: past ? '#fafafa' : undefined }}>
                        <Flex vertical gap={4}>
                          {items.map((b) => (
                            <BookingChip key={b.meetingId} booking={b} manages={manages} />
                          ))}
                          {!past ? (
                            <Tooltip title={`Đặt ${room.name} ngày ${day.format(SHOW_DATE)}`}>
                              <Button
                                size="small"
                                type="text"
                                icon={<PlusOutlined />}
                                aria-label={`Đặt ${room.name} ngày ${day.format(SHOW_DATE)}`}
                                onClick={() => void navigate(`${NEW_MEETING_PATH}?phong=${room.id}&ngay=${day.format(API_DATE)}`)}
                                style={{ alignSelf: 'flex-start', color: TEXT_SECONDARY }}
                              />
                            </Tooltip>
                          ) : null}
                        </Flex>
                      </td>
                    )
                  })}
                </tr>
              ))}
            </tbody>
          </table>
        </div>
      )}
      <Typography.Paragraph type="secondary" style={{ marginTop: 12 }}>
        Lịch chỉ hiện cuộc họp đang giữ phòng (chờ duyệt hoặc đã duyệt). Họp kín chỉ ghi “Họp kín” và đơn vị tổ chức với người không có tên
        trong cuộc họp.
      </Typography.Paragraph>
    </>
  )
}

const headStyle: CSSProperties = {
  padding: '8px 10px',
  borderBottom: `1px solid ${BORDER}`,
  borderInlineEnd: `1px solid ${BORDER}`,
  background: '#f5f7fa',
  fontWeight: 600,
  textAlign: 'center',
}

const cellStyle: CSSProperties = {
  padding: 6,
  verticalAlign: 'top',
  borderBottom: `1px solid ${BORDER}`,
  borderInlineEnd: `1px solid ${BORDER}`,
}

function BookingChip({ booking, manages }: { booking: MeetingRoomBooking; manages: boolean }) {
  const status = booking.roomStatus === 'Approved' ? 'Approved' : 'Pending'
  const time = `${dayjs(booking.startsAtUtc).format('HH:mm')}–${dayjs(booking.endsAtUtc).format('HH:mm')}`
  const body = (
    <div
      style={{
        ...BOOKING_STYLE[status],
        borderRadius: 6,
        padding: '4px 6px',
        fontSize: 12,
        lineHeight: 1.35,
        boxShadow: booking.mine ? 'inset 3px 0 0 #0f766e' : undefined,
        wordBreak: 'break-word',
      }}
    >
      <div style={{ fontWeight: 600 }}>{time}</div>
      <div>{booking.title}</div>
      {booking.departmentName ? <div style={{ color: TEXT_SECONDARY }}>{booking.departmentName}</div> : null}
      <span style={{ position: 'absolute', width: 1, height: 1, overflow: 'hidden', clip: 'rect(0 0 0 0)' }}>
        {MEETING_ROOM_STATUS_LABELS[booking.roomStatus]}
      </span>
    </div>
  )
  // Người có tên trong cuộc họp, Phòng HCQT mở được chi tiết; người khác chỉ xem ô trên lịch.
  return booking.mine || manages ? (
    <Link to={meetingPath(booking.meetingId)} style={{ color: 'inherit' }} title={`${booking.title} – ${MEETING_ROOM_STATUS_LABELS[booking.roomStatus]}`}>
      {body}
    </Link>
  ) : (
    <div title={`${booking.title} – ${MEETING_ROOM_STATUS_LABELS[booking.roomStatus]}`}>{body}</div>
  )
}
