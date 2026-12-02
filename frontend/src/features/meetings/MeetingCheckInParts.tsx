import { CheckCircleOutlined, DesktopOutlined, ExclamationCircleOutlined, ScanOutlined } from '@ant-design/icons'
import { useMutation } from '@tanstack/react-query'
import { Alert, App, Button, Card, Flex, Form, Input, Modal, Radio, Space, Tag, TimePicker, Typography } from 'antd'
import dayjs, { type Dayjs } from 'dayjs'
import { lazy, Suspense, useState } from 'react'
import { Link, useNavigate } from 'react-router'
import {
  MEETING_ATTENDANCE_LABELS,
  MEETING_CHECKIN_METHOD_LABELS,
  MEETING_LIMITS,
  meetingsApi,
  type Meeting,
  type MeetingAttendance,
  type MeetingInvitee,
  type MeetingInviteeAttendance,
} from '../../api/meetings'
import { errorMessage } from '../../utils/formErrors'
import { checkInColor, checkInText, MEETING_CHECKIN_PATH, meetingCodePath, parsePersonalQr } from './meetingCheckIn'
import { meetingFormErrors, useMeetingSaved } from './meetingMutations'

const CameraScannerModal = lazy(() => import('../patients/CameraScannerModal'))

/** Thẻ điểm danh: có mặt (giờ đến), đi trễ, vắng, chưa điểm danh. */
export function CheckInTag({ attendance }: { attendance: Pick<MeetingInviteeAttendance, 'status' | 'checkedInAtUtc' | 'lateMinutes'> }) {
  return <Tag color={checkInColor(attendance.status, attendance.lateMinutes)}>{checkInText(attendance.status, attendance.checkedInAtUtc, attendance.lateMinutes)}</Tag>
}

/** Điểm danh một người trong danh sách: thẻ, cách điểm danh, người ghi, ghi chú. */
export function CheckInCell({ attendance }: { attendance: MeetingInviteeAttendance }) {
  const method = MEETING_CHECKIN_METHOD_LABELS[attendance.method]
  const by = attendance.byName && attendance.method !== 'RoomCode' ? attendance.byName : null
  return (
    <Space orientation="vertical" size={2}>
      <CheckInTag attendance={attendance} />
      {method || by ? (
        <Typography.Text type="secondary" style={{ fontSize: 12 }}>
          {[method, by].filter(Boolean).join(' – ')}
        </Typography.Text>
      ) : null}
      {attendance.note ? (
        <Typography.Text type="secondary" style={{ fontSize: 12 }}>
          {attendance.note}
        </Typography.Text>
      ) : null}
    </Space>
  )
}

/**
 * Điểm danh của cuộc họp (quyết định 85b): người tổ chức, chủ trì, thư ký thấy số người có mặt, đi trễ, vắng; người tổ chức, thư ký mở
 * mã điểm danh trên máy chiếu, quét mã cá nhân. Người dự thấy điểm danh của mình và đường dẫn tới trang Điểm danh họp.
 */
export function CheckInCard({ meeting, onScan }: { meeting: Meeting; onScan: () => void }) {
  const navigate = useNavigate()
  const { summary: s, actions, checkIn } = meeting
  if (s.status === 'Cancelled' || s.hidden || (!s.me.invited && !s.me.organizer)) {
    return null
  }
  const opens = dayjs(checkIn.opensAtUtc).format('HH:mm')
  const lateAt = dayjs(s.startsAtUtc).add(checkIn.lateAfterMinutes, 'minute').format('HH:mm')
  const overseer = checkIn.present !== null
  const notChecked = overseer ? Math.max((checkIn.expected ?? 0) - (checkIn.present ?? 0) - (checkIn.absent ?? 0), 0) : 0
  return (
    <Card size="small" title="Điểm danh">
      <Flex align="center" justify="space-between" gap={12} wrap>
        <Space orientation="vertical" size={4}>
          <Typography.Text>
            Mở điểm danh lúc {opens} (15 phút trước giờ họp); đến sau {lateAt} là đi trễ ({checkIn.lateAfterMinutes} phút).
          </Typography.Text>
          {overseer ? (
            <Typography.Text strong>
              Có mặt {checkIn.present}/{checkIn.expected} người{checkIn.late ? ` (đi trễ ${checkIn.late})` : ''} · Vắng {checkIn.absent} · Chưa điểm
              danh {notChecked}
            </Typography.Text>
          ) : null}
          {s.me.invited && s.me.response !== 'Replaced' ? (
            <Space size={8} wrap>
              <Typography.Text>Điểm danh của tôi:</Typography.Text>
              <CheckInTag attendance={{ status: s.me.attendance ?? 'NotChecked', checkedInAtUtc: s.me.checkedInAtUtc, lateMinutes: s.me.lateMinutes }} />
              {checkIn.open && s.me.attendance !== 'Present' ? <Link to={MEETING_CHECKIN_PATH}>Điểm danh</Link> : null}
            </Space>
          ) : null}
        </Space>
        <Space wrap>
          {actions.checkInCode ? (
            <Button icon={<DesktopOutlined />} onClick={() => void navigate(meetingCodePath(s.id))}>
              Mở mã điểm danh (máy chiếu)
            </Button>
          ) : null}
          {actions.markAttendance ? (
            <Button type="primary" icon={<ScanOutlined />} onClick={onScan}>
              Quét mã cá nhân
            </Button>
          ) : null}
        </Space>
      </Flex>
    </Card>
  )
}

interface MarkValues {
  attendance: MeetingAttendance
  arrivedAt: Dayjs | null
  note?: string
}

/** Giờ đến gợi ý: giờ đã ghi; chưa ghi thì bây giờ (trong giờ điểm danh) hoặc giờ họp (ghi sau khi họp xong). */
function suggestedArrival(meeting: Meeting, invitee: MeetingInvitee): Dayjs {
  if (invitee.attendance?.checkedInAtUtc) {
    return dayjs(invitee.attendance.checkedInAtUtc)
  }
  const now = dayjs()
  const opens = dayjs(meeting.checkIn.opensAtUtc)
  const ends = dayjs(meeting.summary.endsAtUtc)
  return now.isBefore(ends) ? (now.isBefore(opens) ? opens : now) : dayjs(meeting.summary.startsAtUtc)
}

/** Thư ký (người tổ chức) điểm danh một người trên danh sách: có mặt (giờ đến), vắng (ghi chú, ví dụ có phép), chưa điểm danh. */
export function MarkAttendanceModal({ meeting, invitee, onClose }: { meeting: Meeting; invitee: MeetingInvitee; onClose: () => void }) {
  const [form] = Form.useForm<MarkValues>()
  const [errors, setErrors] = useState<string[]>([])
  const saved = useMeetingSaved()
  const { message } = App.useApp()
  const attendance = Form.useWatch('attendance', form) ?? 'Present'
  const day = dayjs(meeting.summary.startsAtUtc)
  const mutation = useMutation({
    mutationFn: (v: MarkValues) => {
      const time = v.arrivedAt
      const arrived = v.attendance === 'Present' && time ? day.hour(time.hour()).minute(time.minute()).second(0).millisecond(0).toISOString() : null
      return meetingsApi.markAttendance(meeting.summary.id, invitee.id, { attendance: v.attendance, arrivedAt: arrived, note: v.note?.trim() ? v.note.trim() : null })
    },
    onMutate: () => setErrors([]),
    onSuccess: (result) => {
      saved(result)
      void message.success(`Đã ghi điểm danh ${invitee.fullName}.`)
      onClose()
    },
    onError: (error) => setErrors(meetingFormErrors(form, error)),
  })
  return (
    <Modal
      open
      title={`Điểm danh: ${invitee.fullName}`}
      okText="Lưu"
      cancelText="Đóng"
      onOk={() => form.submit()}
      confirmLoading={mutation.isPending}
      onCancel={onClose}
      destroyOnHidden
    >
      {errors.length > 0 ? <Alert type="error" showIcon title={errors.join(' ')} style={{ marginBottom: 16 }} /> : null}
      <Form<MarkValues>
        form={form}
        layout="vertical"
        requiredMark={false}
        initialValues={{
          attendance: invitee.attendance && invitee.attendance.status !== 'NotChecked' ? invitee.attendance.status : 'Present',
          arrivedAt: suggestedArrival(meeting, invitee),
          note: invitee.attendance?.note ?? '',
        }}
        onFinish={(v) => mutation.mutate(v)}
      >
        <Form.Item name="attendance" label="Điểm danh">
          <Radio.Group
            optionType="button"
            options={(['Present', 'Absent', 'NotChecked'] as const).map((value) => ({ value, label: MEETING_ATTENDANCE_LABELS[value] }))}
          />
        </Form.Item>
        {attendance === 'Present' ? (
          <Form.Item
            name="arrivedAt"
            label="Giờ đến"
            rules={[{ required: true, message: 'Chọn giờ đến.' }]}
            extra={`Đến sau ${day.add(meeting.checkIn.lateAfterMinutes, 'minute').format('HH:mm')} là đi trễ.`}
          >
            <TimePicker format="HH:mm" minuteStep={1} needConfirm={false} style={{ width: 160 }} />
          </Form.Item>
        ) : null}
        <Form.Item name="note" label="Ghi chú">
          <Input.TextArea rows={2} maxLength={MEETING_LIMITS.note} placeholder={attendance === 'Absent' ? 'Ví dụ: Vắng có phép' : undefined} />
        </Form.Item>
      </Form>
    </Modal>
  )
}

interface ScanLine {
  key: number
  ok: boolean
  text: string
}

/**
 * Thư ký quét mã cá nhân trên điện thoại của người dự bằng camera, liên tục nhiều người: mỗi lần quét được ghi có mặt (người chưa có
 * tên trong họp mời được thêm vào danh sách); kết quả hiện ngay dưới khung camera.
 */
export function ScanPersonalModal({ meeting, onClose }: { meeting: Meeting; onClose: () => void }) {
  const saved = useMeetingSaved()
  const [lines, setLines] = useState<ScanLine[]>([])
  const push = (ok: boolean, text: string) => setLines((old) => [{ key: Date.now() + Math.random(), ok, text }, ...old].slice(0, 8))
  const scan = useMutation({
    mutationFn: (raw: string) => {
      const qr = parsePersonalQr(raw)
      if (!qr) {
        return Promise.reject(new Error('Mã vừa quét không phải mã cá nhân điểm danh họp.'))
      }
      return meetingsApi.scanPersonal(meeting.summary.id, qr)
    },
    onSuccess: (result) => {
      saved(result.meeting)
      const time = dayjs(result.checkedInAtUtc).format('HH:mm')
      push(
        true,
        result.duplicate
          ? `${result.fullName}: đã điểm danh lúc ${time}.`
          : `${result.fullName}: có mặt ${time}${result.lateMinutes > 0 ? ` (đi trễ ${result.lateMinutes} phút)` : ''}${result.added ? ' – đã thêm vào danh sách' : ''}.`,
      )
    },
    onError: (error) => push(false, errorMessage(error)),
  })
  return (
    <Suspense fallback={null}>
      <CameraScannerModal
        title="Quét mã cá nhân của người dự"
        hint="Người dự mở trang Điểm danh họp → Hiện mã cá nhân. Đưa mã vào khung vuông, giữ yên 1–2 giây; quét tiếp người sau."
        continuous
        onDetected={(raw) => scan.mutate(raw)}
        onClose={onClose}
        footer={
          lines.length > 0 ? (
            <Flex vertical gap={4} style={{ marginTop: 12 }} aria-label="Kết quả quét">
              {lines.map((line) => (
                <Typography.Text key={line.key} type={line.ok ? undefined : 'danger'}>
                  {line.ok ? <CheckCircleOutlined style={{ color: '#389e0d' }} /> : <ExclamationCircleOutlined />} {line.text}
                </Typography.Text>
              ))}
            </Flex>
          ) : null
        }
      />
    </Suspense>
  )
}
