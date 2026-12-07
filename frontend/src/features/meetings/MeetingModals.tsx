import { useMutation } from '@tanstack/react-query'
import { Alert, App, DatePicker, Flex, Form, Input, Modal, TimePicker, Typography } from 'antd'
import dayjs, { type Dayjs } from 'dayjs'
import { useState } from 'react'
import { MEETING_LIMITS, meetingsApi, type Meeting, type MeetingInviteeSelection } from '../../api/meetings'
import { atTime, meetingWhen, SHOW_DATE } from './meetingHelpers'
import { meetingFormErrors, useMeetingSaved } from './meetingMutations'
import { InviteFields, PersonSelect } from './MeetingParts'

function ErrorList({ errors }: { errors: string[] }) {
  return errors.length > 0 ? <Alert type="error" showIcon title={errors.join(' ')} style={{ marginBottom: 16 }} /> : null
}

interface ReasonModalProps {
  title: string
  /** Nhãn ô ghi lý do; trùng đầu câu báo lỗi của máy chủ thì lỗi hiện ngay dưới ô. */
  label: string
  okText: string
  required?: boolean
  danger?: boolean
  description?: string
  /** Tên ô lỗi của máy chủ (`reason` hoặc `note`). */
  field?: 'reason' | 'note'
  /** Độ dài tối đa của lý do, ghi chú (mặc định 500 ký tự; ghi chú của việc sau họp 1.000 ký tự). */
  maxLength?: number
  success: string
  submit: (text: string | null) => Promise<unknown>
  onClose: () => void
}

/**
 * Hộp ghi lý do dùng chung: báo vắng, hủy cuộc họp, hủy các buổi họp định kỳ, không duyệt phòng, thu hồi phòng, không đồng ý người dự
 * thay; sau họp (quyết định 85c): mở lại điểm danh, trả lại, mở lại biên bản, ghi tiến độ, báo xong, xác nhận, trả lại, hủy việc. Lý do
 * bắt buộc thì phải nhập mới gửi được (máy chủ cũng kiểm tra).
 */
export function ReasonModal({
  title,
  label,
  okText,
  required = true,
  danger = false,
  description,
  field = 'note',
  maxLength = MEETING_LIMITS.note,
  success,
  submit,
  onClose,
}: ReasonModalProps) {
  const [form] = Form.useForm<Record<string, string>>()
  const [errors, setErrors] = useState<string[]>([])
  const saved = useMeetingSaved()
  const { message } = App.useApp()
  const mutation = useMutation({
    mutationFn: (values: Record<string, string>) => submit(values[field]?.trim() ? values[field].trim() : null),
    onMutate: () => setErrors([]),
    onSuccess: (result) => {
      saved(result && typeof result === 'object' && 'summary' in result ? (result as Meeting) : undefined)
      void message.success(success)
      onClose()
    },
    onError: (error) => setErrors(meetingFormErrors(form, error)),
  })
  return (
    <Modal
      open
      title={title}
      okText={okText}
      okButtonProps={{ danger }}
      cancelText="Đóng"
      onOk={() => form.submit()}
      confirmLoading={mutation.isPending}
      onCancel={onClose}
      destroyOnHidden
    >
      <ErrorList errors={errors} />
      {description ? <Typography.Paragraph type="secondary">{description}</Typography.Paragraph> : null}
      <Form form={form} layout="vertical" onFinish={(values) => mutation.mutate(values)} requiredMark={false}>
        <Form.Item name={field} label={label} rules={required ? [{ required: true, whitespace: true, message: `Nhập ${label.toLowerCase()}.` }] : []}>
          <Input.TextArea rows={3} maxLength={maxLength} showCount autoFocus />
        </Form.Item>
      </Form>
    </Modal>
  )
}

/** Đề nghị cử người dự thay: chọn người (không phải người đã có tên), ghi lý do; chủ trì hoặc thư ký duyệt. */
export function SubstituteModal({ meeting, onClose }: { meeting: Meeting; onClose: () => void }) {
  const [form] = Form.useForm<{ substituteUserId: string | null; note?: string }>()
  const [errors, setErrors] = useState<string[]>([])
  const saved = useMeetingSaved()
  const { message } = App.useApp()
  const mutation = useMutation({
    mutationFn: (v: { substituteUserId: string | null; note?: string }) =>
      meetingsApi.substitute(meeting.summary.id, v.substituteUserId ?? '', v.note?.trim() ? v.note.trim() : null),
    onMutate: () => setErrors([]),
    onSuccess: (result) => {
      saved(result)
      void message.success('Đã gửi đề nghị cử người thay, chờ chủ trì hoặc thư ký duyệt.')
      onClose()
    },
    onError: (error) => setErrors(meetingFormErrors(form, error)),
  })
  return (
    <Modal
      open
      title="Cử người dự thay"
      okText="Gửi đề nghị"
      cancelText="Đóng"
      onOk={() => form.submit()}
      confirmLoading={mutation.isPending}
      onCancel={onClose}
      destroyOnHidden
    >
      <ErrorList errors={errors} />
      <Typography.Paragraph type="secondary">
        Chủ trì hoặc thư ký đồng ý thì người dự thay có tên trong cuộc họp thay bạn; không đồng ý thì bạn vẫn có tên và trả lời lại.
      </Typography.Paragraph>
      <Form form={form} layout="vertical" onFinish={(v) => mutation.mutate(v)} requiredMark={false}>
        <Form.Item name="substituteUserId" label="Người dự thay" rules={[{ required: true, message: 'Chọn người dự thay.' }]}>
          <PersonSelect exclude={meeting.invitees.map((i) => i.userId)} />
        </Form.Item>
        <Form.Item name="note" label="Lý do cử người thay">
          <Input.TextArea rows={2} maxLength={MEETING_LIMITS.note} showCount />
        </Form.Item>
      </Form>
    </Modal>
  )
}

/** Mời thêm (người tổ chức, thư ký): bốn cách mời như khi tạo; người đã có tên được bỏ qua. */
export function InviteModal({ meeting, onClose }: { meeting: Meeting; onClose: () => void }) {
  const [form] = Form.useForm<MeetingInviteeSelection>()
  const [errors, setErrors] = useState<string[]>([])
  const saved = useMeetingSaved()
  const { message } = App.useApp()
  const before = meeting.invitees.length
  const mutation = useMutation({
    mutationFn: (v: Partial<MeetingInviteeSelection>) =>
      meetingsApi.invite(meeting.summary.id, { userIds: v.userIds ?? [], departmentIds: v.departmentIds ?? [], groupIds: v.groupIds ?? [], roleIds: v.roleIds ?? [] }),
    onMutate: () => setErrors([]),
    onSuccess: (result) => {
      saved(result)
      const added = result.invitees.length - before
      void message.success(added > 0 ? `Đã mời thêm ${added} người.` : 'Những người đã chọn đều đã có tên trong cuộc họp.')
      onClose()
    },
    onError: (error) => setErrors(meetingFormErrors(form, error)),
  })
  return (
    <Modal
      open
      title="Mời thêm"
      okText="Mời"
      cancelText="Đóng"
      width={640}
      onOk={() => form.submit()}
      confirmLoading={mutation.isPending}
      onCancel={onClose}
      destroyOnHidden
    >
      <ErrorList errors={errors} />
      <Form form={form} layout="vertical" onFinish={(v) => mutation.mutate(v)}>
        <InviteFields exclude={meeting.invitees.map((i) => i.userId)} />
      </Form>
    </Modal>
  )
}

interface RescheduleValues {
  date?: Dayjs | null
  time?: [Dayjs, Dayjs] | null
  end?: Dayjs | null
  reason?: string
}

/** Lỗi giờ bắt đầu, giờ kết thúc của máy chủ hiện ở ô giờ họp (chưa bắt đầu) hoặc ô giờ kết thúc (đang họp). */
const RESCHEDULE_ALIASES = { startsAt: 'time', endsAt: 'time' }
const RESCHEDULE_ALIASES_STARTED = { startsAt: 'end', endsAt: 'end' }

/**
 * Đổi giờ họp (quyết định 95c): người tổ chức, thư ký đổi mọi lúc trước khi cuộc họp kết thúc, phải ghi lý do. Chưa bắt đầu: đổi ngày,
 * giờ bắt đầu, giờ kết thúc; đã bấm Bắt đầu: chỉ đổi giờ kết thúc (kéo dài hoặc rút ngắn). Máy chủ kiểm tra trùng phòng; người có tên
 * trong cuộc họp thấy dấu Có thay đổi và lý do.
 */
export function RescheduleModal({ meeting, onClose }: { meeting: Meeting; onClose: () => void }) {
  const { summary: s } = meeting
  const started = s.startedAtUtc != null
  const start = dayjs(s.startsAtUtc)
  const end = dayjs(s.endsAtUtc)
  const [form] = Form.useForm<RescheduleValues>()
  const [errors, setErrors] = useState<string[]>([])
  const saved = useMeetingSaved()
  const { message } = App.useApp()
  const mutation = useMutation({
    mutationFn: (v: RescheduleValues) => {
      let from = start
      let to: Dayjs
      if (started) {
        to = atTime(start, v.end!)
      } else {
        from = atTime(v.date!, v.time![0])
        to = atTime(v.date!, v.time![1])
      }
      // Họp qua nửa đêm (giờ kết thúc nhỏ hơn giờ bắt đầu): kết thúc ngày hôm sau.
      if (!to.isAfter(from)) to = to.add(1, 'day')
      return meetingsApi.reschedule(s.id, { startsAt: from.toISOString(), endsAt: to.toISOString(), reason: v.reason?.trim() ?? '' })
    },
    onMutate: () => setErrors([]),
    onSuccess: (result) => {
      saved(result)
      void message.success('Đã đổi giờ họp.')
      onClose()
    },
    onError: (error) => setErrors(meetingFormErrors(form, error, started ? RESCHEDULE_ALIASES_STARTED : RESCHEDULE_ALIASES)),
  })
  return (
    <Modal
      open
      title="Đổi giờ họp"
      okText="Đổi giờ"
      cancelText="Đóng"
      onOk={() => form.submit()}
      confirmLoading={mutation.isPending}
      onCancel={onClose}
      destroyOnHidden
    >
      <ErrorList errors={errors} />
      <Typography.Paragraph type="secondary">
        Giờ hiện tại: {meetingWhen(s.startsAtUtc, s.endsAtUtc)}.{' '}
        {started
          ? 'Cuộc họp đã bắt đầu: chỉ đổi được giờ kết thúc. Muốn kết thúc ngay thì bấm Kết thúc họp.'
          : 'Người có tên trong cuộc họp thấy dấu Có thay đổi và lý do đổi giờ.'}
      </Typography.Paragraph>
      <Form
        form={form}
        layout="vertical"
        requiredMark={false}
        initialValues={started ? { end } : { date: start, time: [start, end] }}
        onFinish={(values) => mutation.mutate(values)}
      >
        {started ? (
          <Form.Item name="end" label="Giờ kết thúc mới" rules={[{ required: true, message: 'Chọn giờ kết thúc.' }]}>
            <TimePicker format="HH:mm" minuteStep={5} needConfirm={false} style={{ width: '100%' }} />
          </Form.Item>
        ) : (
          <Flex gap={12} wrap>
            <Form.Item name="date" label="Ngày họp" rules={[{ required: true, message: 'Chọn ngày họp.' }]} style={{ flex: 1, minWidth: 160 }}>
              <DatePicker format={SHOW_DATE} style={{ width: '100%' }} disabledDate={(d) => d.isBefore(dayjs(), 'day')} />
            </Form.Item>
            <Form.Item name="time" label="Giờ họp" rules={[{ required: true, message: 'Chọn giờ bắt đầu và kết thúc.' }]} style={{ flex: 1, minWidth: 200 }}>
              <TimePicker.RangePicker format="HH:mm" minuteStep={5} needConfirm={false} order={false} style={{ width: '100%' }} />
            </Form.Item>
          </Flex>
        )}
        <Form.Item name="reason" label="Lý do đổi giờ" rules={[{ required: true, whitespace: true, message: 'Nhập lý do đổi giờ.' }]}>
          <Input.TextArea rows={3} maxLength={MEETING_LIMITS.note} showCount />
        </Form.Item>
      </Form>
    </Modal>
  )
}
