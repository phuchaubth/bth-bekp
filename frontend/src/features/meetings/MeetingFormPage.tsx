import { useMutation } from '@tanstack/react-query'
import { Alert, App, Button, Card, Checkbox, Col, DatePicker, Divider, Flex, Form, Input, InputNumber, Radio, Result, Row, Select, Skeleton, Space, TimePicker, Typography } from 'antd'
import dayjs, { type Dayjs } from 'dayjs'
import { useState } from 'react'
import { Link, useNavigate, useParams, useSearchParams } from 'react-router'
import { accountDepartments } from '../../api/auth'
import {
  MEETING_KIND_HELP,
  MEETING_KIND_LABELS,
  MEETING_LIMITS,
  MEETING_REPEAT_LABELS,
  MEETING_ROOM_STATUS_LABELS,
  meetingsApi,
  useMeeting,
  useMeetingRooms,
  useRoomSchedule,
  type Meeting,
  type MeetingDetailsInput,
  type MeetingKind,
  type MeetingRepeat,
} from '../../api/meetings'
import { useAuth } from '../../auth/authContext'
import { PageHeader } from '../../components/PageHeader'
import { errorMessage } from '../../utils/formErrors'
import { API_DATE, atTime, describeRepeat, meetingPath, MEETINGS_PATH, repeatDates, SHOW_DATE, type PersonOption } from './meetingHelpers'
import { meetingFormErrors, useMeetingSaved } from './meetingMutations'
import { InviteFields, PersonSelect } from './MeetingParts'

interface FormValues {
  title: string
  content?: string
  kind: MeetingKind
  isConfidential: boolean
  date: Dayjs | null
  time: [Dayjs, Dayjs] | null
  roomId?: string | null
  location?: string
  capacity?: number | null
  lateAfterMinutes?: number | null
  departmentId?: string | null
  chairUserId: string | null
  secretaryUserId: string | null
  repeat: MeetingRepeat
  repeatInterval: number
  repeatUntil?: Dayjs | null
  userIds?: string[]
  departmentIds?: string[]
  groupIds?: string[]
  roleIds?: string[]
}

/** Lỗi giờ bắt đầu, giờ kết thúc của máy chủ hiện ở ô Giờ họp. */
const ALIASES = { startsAt: 'time', endsAt: 'time' }
const text = (value: string | null | undefined) => (value?.trim() ? value.trim() : null)

/** Giờ gợi ý: ngày đã chọn trên lịch phòng thì 08:00–09:00; không thì giờ chẵn kế tiếp (sau 17 giờ thì 08:00 sáng mai). */
function defaultTime(day: string | null): { date: Dayjs; time: [Dayjs, Dayjs] } {
  const picked = day && /^\d{4}-\d{2}-\d{2}$/.test(day) ? dayjs(day) : null
  if (picked?.isValid() && !picked.isBefore(dayjs(), 'day')) {
    const start = picked.hour(8).minute(0).second(0).millisecond(0)
    return { date: start, time: [start, start.add(1, 'hour')] }
  }
  const now = dayjs()
  const next = now.add(1, 'hour').startOf('hour')
  const start =
    next.isSame(now, 'day') && next.hour() >= 7 && next.hour() < 17
      ? next
      : (now.hour() < 7 ? now : now.add(1, 'day')).hour(8).minute(0).second(0).millisecond(0)
  return { date: start, time: [start, start.add(1, 'hour')] }
}

/** Tạo cuộc họp (đường dẫn …/tao-moi, có thể kèm ?phong=…&ngay=yyyy-MM-dd từ lịch phòng họp) hoặc sửa một cuộc họp (…/:id/sua). */
export function MeetingFormPage() {
  const { id } = useParams()
  return id ? <EditMeeting id={id} /> : <MeetingForm />
}

function EditMeeting({ id }: { id: string }) {
  const meeting = useMeeting(id)
  if (meeting.isPending) {
    return <Skeleton active />
  }
  if (meeting.isError) {
    return <Result status="warning" title={errorMessage(meeting.error)} extra={<Link to={MEETINGS_PATH}>Về Cuộc họp của tôi</Link>} />
  }
  if (!meeting.data.actions.edit) {
    return (
      <Result
        status="info"
        title="Bạn không sửa được cuộc họp này."
        subTitle="Chỉ người tổ chức và thư ký sửa được cuộc họp chưa hủy, chưa kết thúc."
        extra={<Link to={meetingPath(id)}>Xem cuộc họp</Link>}
      />
    )
  }
  return <MeetingForm editing={meeting.data} />
}

function MeetingForm({ editing }: { editing?: Meeting }) {
  const [form] = Form.useForm<FormValues>()
  const [params] = useSearchParams()
  const navigate = useNavigate()
  const { message } = App.useApp()
  const { user } = useAuth()
  const saved = useMeetingSaved()
  const [errors, setErrors] = useState<string[]>([])
  const rooms = useMeetingRooms()
  const departments = accountDepartments(user)
  const summary = editing?.summary

  const [initialValues] = useState<FormValues>(() => {
    if (editing && summary) {
      const start = dayjs(summary.startsAtUtc)
      return {
        title: summary.title,
        content: editing.content ?? undefined,
        kind: summary.kind,
        isConfidential: summary.isConfidential,
        date: start,
        time: [start, dayjs(summary.endsAtUtc)],
        roomId: summary.roomId,
        location: summary.location ?? undefined,
        capacity: summary.capacity,
        lateAfterMinutes: editing.checkIn.lateAfterMinutes,
        chairUserId: editing.chairUserId,
        secretaryUserId: editing.secretaryUserId,
        repeat: 'None',
        repeatInterval: 1,
      }
    }
    const { date, time } = defaultTime(params.get('ngay'))
    return {
      title: '',
      kind: 'Invited',
      isConfidential: false,
      date,
      time,
      roomId: params.get('phong'),
      lateAfterMinutes: MEETING_LIMITS.defaultLateAfterMinutes,
      departmentId: departments[0]?.id ?? null,
      chairUserId: null,
      secretaryUserId: user?.id ?? null,
      repeat: 'None',
      repeatInterval: 1,
      repeatUntil: null,
      userIds: [],
      departmentIds: [],
      groupIds: [],
      roleIds: [],
    }
  })

  // Tên người đã biết để ô chủ trì, thư ký hiện tên trước khi tìm: tôi, chủ trì và thư ký đang có (khi sửa).
  const known: PersonOption[] = [
    ...(user ? [{ value: user.id, label: [user.fullName, user.title, user.departmentName].filter(Boolean).join(' – ') }] : []),
    ...(editing && summary
      ? [
          { value: editing.chairUserId, label: summary.chairName },
          { value: editing.secretaryUserId, label: summary.secretaryName },
        ]
      : []),
  ].filter((option, index, all) => all.findIndex((o) => o.value === option.value) === index)

  const kind = Form.useWatch('kind', form) ?? initialValues.kind
  const date = Form.useWatch('date', form) ?? null
  const time = Form.useWatch('time', form) ?? null
  const roomId = Form.useWatch('roomId', form) ?? null
  const repeat = Form.useWatch('repeat', form) ?? 'None'
  const repeatInterval = Form.useWatch('repeatInterval', form) ?? 1
  const repeatUntil = Form.useWatch('repeatUntil', form) ?? null
  const firstStart = date && time ? atTime(date, time[0]) : null
  const series = firstStart && repeat !== 'None' && repeatUntil ? repeatDates(firstStart, repeat, repeatInterval, repeatUntil) : null

  const mutation = useMutation({
    mutationFn: (v: FormValues) => {
      const start = atTime(v.date!, v.time![0])
      let end = atTime(v.date!, v.time![1])
      // Họp qua nửa đêm (giờ kết thúc nhỏ hơn giờ bắt đầu): kết thúc ngày hôm sau.
      if (!end.isAfter(start)) end = end.add(1, 'day')
      const details: MeetingDetailsInput = {
        title: v.title.trim(),
        content: text(v.content),
        kind: v.kind,
        isConfidential: v.kind === 'Open' ? false : v.isConfidential,
        capacity: v.capacity ?? null,
        startsAt: start.toISOString(),
        endsAt: end.toISOString(),
        roomId: v.roomId ?? null,
        location: text(v.location),
        chairUserId: v.chairUserId ?? '',
        secretaryUserId: v.secretaryUserId ?? '',
        lateAfterMinutes: v.lateAfterMinutes ?? MEETING_LIMITS.defaultLateAfterMinutes,
      }
      if (editing) {
        return meetingsApi.update(editing.summary.id, details)
      }
      return meetingsApi.create({
        ...details,
        departmentId: v.departmentId ?? departments[0]?.id ?? null,
        repeat: v.repeat,
        repeatInterval: v.repeat === 'None' ? 1 : v.repeatInterval,
        repeatUntil: v.repeat === 'None' || !v.repeatUntil ? null : v.repeatUntil.format(API_DATE),
        invitees: { userIds: v.userIds ?? [], departmentIds: v.departmentIds ?? [], groupIds: v.groupIds ?? [], roleIds: v.roleIds ?? [] },
      })
    },
    onMutate: () => setErrors([]),
    onSuccess: (meeting) => {
      saved(meeting)
      const total = meeting.seriesTotal ?? 1
      void message.success(editing ? 'Đã lưu cuộc họp.' : total > 1 ? `Đã tạo ${total} buổi họp.` : 'Đã tạo cuộc họp.')
      void navigate(meetingPath(meeting.summary.id))
    },
    onError: (error) => {
      const unmapped = meetingFormErrors(form, error, ALIASES)
      setErrors(unmapped)
      if (unmapped.length === 0) void message.error('Kiểm tra lại các ô đánh dấu đỏ.')
    },
  })

  const roomOptions = (rooms.data ?? []).map((r) => ({
    value: r.id,
    label: [r.name, r.capacity ? `${r.capacity} chỗ` : null, r.location].filter(Boolean).join(' – '),
  }))
  // Phòng ngưng sử dụng của cuộc họp đang sửa vẫn hiện tên.
  if (summary?.roomId && !roomOptions.some((o) => o.value === summary.roomId)) {
    roomOptions.push({ value: summary.roomId, label: `${summary.roomName ?? 'Phòng họp'} (ngưng sử dụng)` })
  }

  return (
    <>
      <PageHeader title={editing ? 'Sửa cuộc họp' : 'Tạo cuộc họp'} />
      {editing?.seriesTotal ? (
        <Alert
          type="info"
          showIcon
          style={{ marginBottom: 16 }}
          title={`Đang sửa buổi ${editing.seriesIndex}/${editing.seriesTotal} của cuộc họp định kỳ (${summary?.seriesRule ?? ''}). Các buổi khác giữ nguyên.`}
        />
      ) : null}
      {errors.length > 0 ? <Alert type="error" showIcon title={errors.join(' ')} style={{ marginBottom: 16 }} /> : null}
      <Form<FormValues> form={form} layout="vertical" requiredMark={false} initialValues={initialValues} onFinish={(v) => mutation.mutate(v)}>
        <Row gutter={16}>
          <Col xs={24} xl={14}>
            <Card title="Cuộc họp" size="small" style={{ marginBottom: 16 }}>
              <Form.Item name="title" label="Tên cuộc họp" rules={[{ required: true, whitespace: true, message: 'Nhập tên cuộc họp.' }]}>
                <Input maxLength={MEETING_LIMITS.title} showCount />
              </Form.Item>
              <Form.Item name="content" label="Nội dung, chương trình họp">
                <Input.TextArea rows={4} maxLength={MEETING_LIMITS.content} showCount />
              </Form.Item>
              <Form.Item name="kind" label="Loại cuộc họp" extra={MEETING_KIND_HELP[kind]}>
                <Radio.Group
                  optionType="button"
                  options={(['Invited', 'Open'] as const).map((k) => ({ value: k, label: MEETING_KIND_LABELS[k] }))}
                  onChange={(e) => {
                    if (e.target.value === 'Open') form.setFieldValue('isConfidential', false)
                  }}
                />
              </Form.Item>
              <Flex gap={16} wrap>
                <Form.Item name="isConfidential" valuePropName="checked" extra="Người không có tên trong cuộc họp chỉ thấy “Họp kín” trên lịch phòng.">
                  <Checkbox disabled={kind === 'Open'}>Họp kín</Checkbox>
                </Form.Item>
                <Form.Item
                  name="capacity"
                  label={kind === 'Open' ? 'Số chỗ đăng ký tối đa' : 'Số chỗ tối đa'}
                  extra="Bỏ trống nếu không giới hạn."
                  style={{ minWidth: 200 }}
                >
                  <InputNumber min={1} max={MEETING_LIMITS.capacity} precision={0} style={{ width: 160 }} />
                </Form.Item>
              </Flex>
              <Flex gap={16} wrap>
                <Form.Item name="chairUserId" label="Chủ trì" rules={[{ required: true, message: 'Chọn người chủ trì.' }]} style={{ flex: 1, minWidth: 240 }}>
                  <PersonSelect known={known} />
                </Form.Item>
                <Form.Item
                  name="secretaryUserId"
                  label="Thư ký"
                  rules={[{ required: true, message: 'Chọn thư ký.' }]}
                  extra="Thư ký sửa, mời thêm, duyệt người dự thay, điểm danh."
                  style={{ flex: 1, minWidth: 240 }}
                >
                  <PersonSelect known={known} />
                </Form.Item>
              </Flex>
              {!editing && departments.length > 1 ? (
                <Form.Item name="departmentId" label="Khoa/phòng tổ chức">
                  <Select options={departments.map((d) => ({ value: d.id, label: d.name }))} showSearch optionFilterProp="label" />
                </Form.Item>
              ) : null}
            </Card>
            {!editing ? (
              <Card title="Mời dự họp" size="small" style={{ marginBottom: 16 }}>
                <Typography.Paragraph type="secondary">
                  Chủ trì và thư ký tự có tên. Chọn một hoặc nhiều cách mời; người trùng chỉ được mời một lần. Mời thêm được sau khi tạo.
                </Typography.Paragraph>
                <InviteFields />
              </Card>
            ) : null}
          </Col>
          <Col xs={24} xl={10}>
            <Card title="Thời gian, địa điểm" size="small" style={{ marginBottom: 16 }}>
              <Flex gap={12} wrap>
                <Form.Item name="date" label="Ngày họp" rules={[{ required: true, message: 'Chọn ngày họp.' }]} style={{ flex: 1, minWidth: 160 }}>
                  <DatePicker format={SHOW_DATE} style={{ width: '100%' }} disabledDate={(d) => d.isBefore(dayjs(), 'day')} />
                </Form.Item>
                <Form.Item name="time" label="Giờ họp" rules={[{ required: true, message: 'Chọn giờ bắt đầu và kết thúc.' }]} style={{ flex: 1, minWidth: 200 }}>
                  <TimePicker.RangePicker format="HH:mm" minuteStep={5} needConfirm={false} order={false} style={{ width: '100%' }} />
                </Form.Item>
              </Flex>
              <Form.Item
                name="roomId"
                label="Phòng họp"
                extra="Đặt phòng chờ Phòng HCQT duyệt. Họp ở nơi khác thì bỏ trống và nhập địa điểm."
              >
                <Select allowClear showSearch optionFilterProp="label" placeholder="Không dùng phòng họp" loading={rooms.isPending} options={roomOptions} />
              </Form.Item>
              {roomId && date ? <RoomDay roomId={roomId} date={date} exceptId={summary?.id} /> : null}
              <Form.Item name="location" label={roomId ? 'Ghi thêm về địa điểm' : 'Địa điểm'}>
                <Input maxLength={MEETING_LIMITS.location} placeholder={roomId ? 'Không bắt buộc' : 'Ví dụ: Hội trường khoa, họp trực tuyến'} />
              </Form.Item>
              <Form.Item
                name="lateAfterMinutes"
                label="Tính đi trễ sau (phút)"
                extra={`Điểm danh mở ${MEETING_LIMITS.checkInOpensBefore} phút trước giờ họp; đến sau lúc thư ký bấm Bắt đầu họp quá số phút này là đi trễ.`}
              >
                <InputNumber min={0} max={MEETING_LIMITS.lateAfterMinutes} precision={0} style={{ width: 160 }} />
              </Form.Item>
              {!editing ? (
                <>
                  <Divider style={{ margin: '8px 0 16px' }} />
                  <Form.Item name="repeat" label="Lặp lại">
                    <Radio.Group
                      optionType="button"
                      options={(['None', 'Weekly', 'Monthly'] as const).map((r) => ({ value: r, label: MEETING_REPEAT_LABELS[r] }))}
                    />
                  </Form.Item>
                  {repeat !== 'None' ? (
                    <>
                      <Flex gap={12} wrap>
                        <Form.Item name="repeatInterval" label={repeat === 'Weekly' ? 'Mỗi (tuần)' : 'Mỗi (tháng)'} style={{ minWidth: 120 }}>
                          <InputNumber min={1} max={MEETING_LIMITS.repeatInterval} precision={0} style={{ width: 100 }} />
                        </Form.Item>
                        <Form.Item
                          name="repeatUntil"
                          label="Đến ngày"
                          rules={[{ required: true, message: 'Chọn ngày kết thúc lặp lại.' }]}
                          style={{ flex: 1, minWidth: 160 }}
                        >
                          <DatePicker format={SHOW_DATE} style={{ width: '100%' }} disabledDate={(d) => (date ? d.isBefore(date, 'day') : false)} />
                        </Form.Item>
                      </Flex>
                      {series && firstStart && repeatUntil ? (
                        typeof series === 'string' ? (
                          <Alert type="warning" showIcon title={series} />
                        ) : (
                          <Alert
                            type="info"
                            showIcon
                            title={`${describeRepeat(firstStart, repeat, repeatInterval, repeatUntil)}: ${series.length} buổi.`}
                            description="Mỗi buổi là một cuộc họp riêng (sửa, hủy từng buổi được); đặt phòng cả chuỗi do Phòng HCQT duyệt một lần."
                          />
                        )
                      ) : null}
                    </>
                  ) : null}
                </>
              ) : null}
            </Card>
          </Col>
        </Row>
        <Space>
          {/* Không dùng nút submit của form: gõ ngày rồi nhấn Enter trong ô chọn ngày không gửi cả biểu mẫu. */}
          <Button type="primary" loading={mutation.isPending} onClick={() => form.submit()}>
            {editing ? 'Lưu' : 'Tạo cuộc họp'}
          </Button>
          <Button onClick={() => void navigate(editing ? meetingPath(editing.summary.id) : MEETINGS_PATH)}>Hủy</Button>
        </Space>
      </Form>
    </>
  )
}

/** Lịch của phòng trong ngày đã chọn, để chọn giờ còn trống. */
function RoomDay({ roomId, date, exceptId }: { roomId: string; date: Dayjs; exceptId?: string }) {
  const day = date.format(API_DATE)
  const schedule = useRoomSchedule(day, day)
  const bookings = (schedule.data?.bookings ?? []).filter((b) => b.roomId === roomId && b.meetingId !== exceptId)
  if (!schedule.data) {
    return null
  }
  return (
    <Alert
      type={bookings.length > 0 ? 'warning' : 'success'}
      showIcon
      style={{ marginBottom: 16 }}
      title={bookings.length > 0 ? `Phòng đã có lịch ngày ${date.format(SHOW_DATE)}:` : `Phòng còn trống cả ngày ${date.format(SHOW_DATE)}.`}
      description={
        bookings.length > 0 ? (
          <ul style={{ margin: 0, paddingInlineStart: 18 }}>
            {bookings.map((b) => (
              <li key={b.meetingId}>
                {dayjs(b.startsAtUtc).format('HH:mm')}–{dayjs(b.endsAtUtc).format('HH:mm')} {b.title}
                {b.departmentName ? ` (${b.departmentName})` : ''} – {MEETING_ROOM_STATUS_LABELS[b.roomStatus]}
              </li>
            ))}
          </ul>
        ) : undefined
      }
    />
  )
}
