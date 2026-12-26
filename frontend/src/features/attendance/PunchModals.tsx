import { useMutation } from '@tanstack/react-query'
import { Alert, App, Form, Input, InputNumber, Modal, Select, TimePicker, Typography } from 'antd'
import dayjs, { type Dayjs } from 'dayjs'
import { useState } from 'react'
import {
  ATTENDANCE_EXPLANATION_KIND_LABELS,
  attendanceApi,
  useAttendanceStaff,
  type AttendanceCampus,
  type AttendanceDevice,
  type AttendanceExplanation,
  type AttendanceExplanationKind,
} from '../../api/attendance'
import { ApiError } from '../../api/http'
import { formatDate } from '../../utils/format'
import { applyServerFieldErrors, errorMessage } from '../../utils/formErrors'
import { useAttendanceSaved } from './attendanceHelpers'

/** Lỗi không thuộc ô nào của form (hiện ở đầu hộp thoại). */
function formError(form: Parameters<typeof applyServerFieldErrors>[0], error: unknown): string | null {
  return error instanceof ApiError && applyServerFieldErrors(form, error) ? null : errorMessage(error)
}

/** Nhân viên giải trình đi trễ hoặc về sớm của một ngày; người chấm công của khoa/phòng chính duyệt. */
export function ExplanationModal({
  date,
  kind,
  minutes,
  onClose,
}: {
  date: string
  kind: AttendanceExplanationKind
  minutes: number
  onClose: () => void
}) {
  const [form] = Form.useForm<{ reason: string }>()
  const [error, setError] = useState<string | null>(null)
  const saved = useAttendanceSaved()
  const { message } = App.useApp()
  const explain = useMutation({
    mutationFn: ({ reason }: { reason: string }) => attendanceApi.explain({ date, kind, reason }),
    onSuccess: () => {
      saved()
      void message.success('Đã gửi giải trình cho người chấm công của khoa/phòng.')
      onClose()
    },
    onError: (e) => setError(formError(form, e)),
  })

  return (
    <Modal
      open
      title={`Giải trình ${ATTENDANCE_EXPLANATION_KIND_LABELS[kind].toLocaleLowerCase('vi')}`}
      okText="Gửi giải trình"
      cancelText="Đóng"
      confirmLoading={explain.isPending}
      onOk={() => form.submit()}
      onCancel={onClose}
      destroyOnHidden
    >
      <Typography.Paragraph>
        Ngày {formatDate(date)}: {ATTENDANCE_EXPLANATION_KIND_LABELS[kind].toLocaleLowerCase('vi')} {minutes} phút. Vẫn tính công; người chấm công
        của khoa/phòng xem lý do và chấp nhận hoặc không.
      </Typography.Paragraph>
      {error ? <Alert type="error" showIcon title={error} style={{ marginBottom: 12 }} /> : null}
      <Form form={form} layout="vertical" onFinish={(values) => explain.mutate(values)}>
        <Form.Item name="reason" label="Lý do" rules={[{ required: true, whitespace: true, message: 'Nhập lý do.' }]}>
          <Input.TextArea rows={3} maxLength={500} showCount />
        </Form.Item>
      </Form>
    </Modal>
  )
}

/** Người chấm công chấp nhận (ghi chú không bắt buộc) hoặc không chấp nhận (phải ghi lý do) giải trình. */
export function ExplanationDecisionModal({
  explanation,
  accept,
  onClose,
}: {
  explanation: AttendanceExplanation
  accept: boolean
  onClose: () => void
}) {
  const [form] = Form.useForm<{ note: string }>()
  const [error, setError] = useState<string | null>(null)
  const saved = useAttendanceSaved()
  const { message } = App.useApp()
  const decide = useMutation({
    mutationFn: ({ note }: { note: string }) =>
      accept
        ? attendanceApi.acceptExplanation(explanation.id, note.trim() === '' ? null : note)
        : attendanceApi.rejectExplanation(explanation.id, note),
    onSuccess: () => {
      saved()
      void message.success(accept ? 'Đã chấp nhận giải trình.' : 'Đã không chấp nhận giải trình.')
      onClose()
    },
    onError: (e) => setError(formError(form, e)),
  })

  return (
    <Modal
      open
      title={accept ? 'Chấp nhận giải trình' : 'Không chấp nhận giải trình'}
      okText={accept ? 'Chấp nhận' : 'Không chấp nhận'}
      okButtonProps={{ danger: !accept }}
      cancelText="Đóng"
      confirmLoading={decide.isPending}
      onOk={() => form.submit()}
      onCancel={onClose}
      destroyOnHidden
    >
      <Typography.Paragraph>
        {explanation.requestedByName}, ngày {formatDate(explanation.date)}:{' '}
        {ATTENDANCE_EXPLANATION_KIND_LABELS[explanation.kind].toLocaleLowerCase('vi')} {explanation.minutes} phút. Lý do: {explanation.reason}
      </Typography.Paragraph>
      {error ? <Alert type="error" showIcon title={error} style={{ marginBottom: 12 }} /> : null}
      <Form form={form} layout="vertical" onFinish={(values) => decide.mutate({ note: values.note ?? '' })}>
        <Form.Item
          name="note"
          label={accept ? 'Ghi chú (không bắt buộc)' : 'Lý do không chấp nhận'}
          rules={accept ? [] : [{ required: true, whitespace: true, message: 'Nhập lý do không chấp nhận.' }]}
        >
          <Input.TextArea rows={3} maxLength={500} showCount />
        </Form.Item>
      </Form>
    </Modal>
  )
}

/** Phòng TCCB không duyệt điện thoại (phải ghi lý do) hoặc gỡ điện thoại đã duyệt (lý do không bắt buộc). */
export function DeviceDecisionModal({ device, reject, onClose }: { device: AttendanceDevice; reject: boolean; onClose: () => void }) {
  const [form] = Form.useForm<{ note: string }>()
  const [error, setError] = useState<string | null>(null)
  const saved = useAttendanceSaved()
  const { message } = App.useApp()
  const decide = useMutation({
    mutationFn: ({ note }: { note: string }) =>
      reject ? attendanceApi.rejectDevice(device.id, note) : attendanceApi.revokeDevice(device.id, note.trim() === '' ? null : note),
    onSuccess: () => {
      saved()
      void message.success(reject ? 'Đã không duyệt điện thoại.' : 'Đã gỡ điện thoại: điện thoại này không điểm danh được nữa.')
      onClose()
    },
    onError: (e) => setError(formError(form, e)),
  })

  return (
    <Modal
      open
      title={reject ? 'Không duyệt điện thoại' : 'Gỡ điện thoại'}
      okText={reject ? 'Không duyệt' : 'Gỡ điện thoại'}
      okButtonProps={{ danger: true }}
      cancelText="Đóng"
      confirmLoading={decide.isPending}
      onOk={() => form.submit()}
      onCancel={onClose}
      destroyOnHidden
    >
      <Typography.Paragraph>
        {device.fullName}
        {device.departmentName ? ` (${device.departmentName})` : ''}: {device.name}.
      </Typography.Paragraph>
      {error ? <Alert type="error" showIcon title={error} style={{ marginBottom: 12 }} /> : null}
      <Form form={form} layout="vertical" onFinish={(values) => decide.mutate({ note: values.note ?? '' })}>
        <Form.Item
          name="note"
          label={reject ? 'Lý do không duyệt' : 'Lý do gỡ (không bắt buộc)'}
          rules={reject ? [{ required: true, whitespace: true, message: 'Nhập lý do không duyệt.' }] : []}
        >
          <Input.TextArea rows={3} maxLength={500} showCount />
        </Form.Item>
      </Form>
    </Modal>
  )
}

interface CampusValues {
  name: string
  morning: [Dayjs, Dayjs]
  afternoon: [Dayjs, Dayjs]
  graceMinutes: number
  sortOrder: number
}

const time = (value: string) => dayjs(`2000-01-01T${value}`)

/** Thêm, sửa cơ sở: tên, giờ vào/ra buổi sáng, buổi chiều, số phút cho phép đi trễ, về sớm. */
export function CampusModal({ campus, nextSortOrder, onClose }: { campus: AttendanceCampus | null; nextSortOrder: number; onClose: () => void }) {
  const [form] = Form.useForm<CampusValues>()
  const [error, setError] = useState<string | null>(null)
  const saved = useAttendanceSaved()
  const { message } = App.useApp()
  const save = useMutation({
    mutationFn: (values: CampusValues) => {
      const input = {
        name: values.name,
        morningStart: values.morning[0].format('HH:mm'),
        morningEnd: values.morning[1].format('HH:mm'),
        afternoonStart: values.afternoon[0].format('HH:mm'),
        afternoonEnd: values.afternoon[1].format('HH:mm'),
        graceMinutes: values.graceMinutes,
        sortOrder: values.sortOrder,
      }
      return campus ? attendanceApi.updateCampus(campus.id, input) : attendanceApi.createCampus(input)
    },
    onSuccess: () => {
      saved()
      void message.success(campus ? 'Đã lưu cơ sở.' : 'Đã thêm cơ sở.')
      onClose()
    },
    onError: (e) => {
      // Lỗi giờ của máy chủ ghi theo từng giờ; ô trên form là khoảng giờ của buổi.
      if (e instanceof ApiError && e.fieldErrors) {
        const fields: Record<string, keyof CampusValues> = {
          morningStart: 'morning',
          morningEnd: 'morning',
          afternoonStart: 'afternoon',
          afternoonEnd: 'afternoon',
        }
        const mapped = Object.entries(e.fieldErrors).map(([key, errors]) => ({ name: fields[key] ?? (key as keyof CampusValues), errors }))
        form.setFields(mapped)
        setError(null)
        return
      }
      setError(errorMessage(e))
    },
  })

  return (
    <Modal
      open
      title={campus ? `Sửa ${campus.name}` : 'Thêm cơ sở'}
      okText="Lưu"
      cancelText="Đóng"
      confirmLoading={save.isPending}
      onOk={() => form.submit()}
      onCancel={onClose}
      destroyOnHidden
    >
      {error ? <Alert type="error" showIcon title={error} style={{ marginBottom: 12 }} /> : null}
      <Form
        form={form}
        layout="vertical"
        initialValues={
          campus
            ? {
                name: campus.name,
                morning: [time(campus.morningStart), time(campus.morningEnd)],
                afternoon: [time(campus.afternoonStart), time(campus.afternoonEnd)],
                graceMinutes: campus.graceMinutes,
                sortOrder: campus.sortOrder,
              }
            : { morning: [time('07:30'), time('11:30')], afternoon: [time('13:30'), time('17:00')], graceMinutes: 5, sortOrder: nextSortOrder }
        }
        onFinish={(values) => save.mutate(values)}
      >
        <Form.Item name="name" label="Tên cơ sở" rules={[{ required: true, whitespace: true, message: 'Nhập tên cơ sở.' }]}>
          <Input maxLength={100} placeholder="Ví dụ: Cơ sở 2" />
        </Form.Item>
        <Form.Item name="morning" label="Buổi sáng (giờ vào – giờ ra)" rules={[{ required: true, message: 'Chọn giờ buổi sáng.' }]}>
          <TimePicker.RangePicker format="HH:mm" minuteStep={5} needConfirm={false} style={{ width: '100%' }} />
        </Form.Item>
        <Form.Item name="afternoon" label="Buổi chiều (giờ vào – giờ ra)" rules={[{ required: true, message: 'Chọn giờ buổi chiều.' }]}>
          <TimePicker.RangePicker format="HH:mm" minuteStep={5} needConfirm={false} style={{ width: '100%' }} />
        </Form.Item>
        <Form.Item
          name="graceMinutes"
          label="Số phút cho phép đi trễ, về sớm"
          extra="Trễ, sớm quá số phút này thì vẫn tính công nhưng nhân viên phải giải trình."
          rules={[{ required: true, message: 'Nhập số phút.' }]}
        >
          <InputNumber min={0} max={120} precision={0} suffix="phút" style={{ width: 160 }} />
        </Form.Item>
        <Form.Item name="sortOrder" label="Thứ tự" extra="Khoa/phòng chưa gán cơ sở dùng cơ sở có thứ tự nhỏ nhất.">
          <InputNumber min={0} max={999} precision={0} style={{ width: 160 }} />
        </Form.Item>
      </Form>
    </Modal>
  )
}

/** Phòng TCCB thêm người được miễn điểm danh (ngày làm việc của người này điền sẵn X). */
export function ExemptionModal({ existing, onClose }: { existing: string[]; onClose: () => void }) {
  const [search, setSearch] = useState('')
  const [userId, setUserId] = useState<string | null>(null)
  const [note, setNote] = useState('')
  const [error, setError] = useState<string | null>(null)
  const staff = useAttendanceStaff(search.trim(), search.trim().length >= 2)
  const saved = useAttendanceSaved()
  const { message } = App.useApp()
  const add = useMutation({
    mutationFn: (id: string) => attendanceApi.addExemption(id, note.trim() === '' ? null : note.trim()),
    onSuccess: () => {
      saved()
      void message.success('Đã thêm người được miễn điểm danh.')
      onClose()
    },
    onError: (e) => setError(errorMessage(e)),
  })
  const options = (staff.data ?? [])
    .filter((s) => !existing.includes(s.userId))
    .map((s) => ({ value: s.userId, label: [s.fullName, s.title, s.departmentName].filter(Boolean).join(' – ') }))

  return (
    <Modal
      open
      title="Thêm người được miễn điểm danh"
      okText="Thêm"
      cancelText="Đóng"
      okButtonProps={{ disabled: userId === null }}
      confirmLoading={add.isPending}
      onOk={() => userId && add.mutate(userId)}
      onCancel={onClose}
      destroyOnHidden
    >
      <Typography.Paragraph type="secondary">
        Người được miễn không cần điểm danh: ngày làm việc điền sẵn X như trước khi dùng điểm danh. Người chấm công vẫn ghi được ký hiệu khác.
      </Typography.Paragraph>
      {error ? <Alert type="error" showIcon title={error} style={{ marginBottom: 12 }} /> : null}
      <Select
        aria-label="Nhân viên"
        showSearch
        filterOption={false}
        style={{ width: '100%', marginBottom: 12 }}
        placeholder="Gõ ít nhất 2 ký tự của họ tên hoặc tên đăng nhập"
        onSearch={setSearch}
        value={userId ?? undefined}
        onChange={setUserId}
        loading={staff.isFetching}
        notFoundContent={search.trim().length >= 2 ? 'Không tìm thấy nhân viên.' : null}
        options={options}
      />
      <Input
        aria-label="Ghi chú"
        placeholder="Ghi chú (không bắt buộc), ví dụ: lãnh đạo khoa"
        maxLength={200}
        value={note}
        onChange={(event) => setNote(event.target.value)}
      />
    </Modal>
  )
}
