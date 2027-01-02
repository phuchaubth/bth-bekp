import { useMutation } from '@tanstack/react-query'
import { Alert, App, DatePicker, Flex, Form, Input, InputNumber, Modal, Radio, Typography } from 'antd'
import dayjs, { type Dayjs } from 'dayjs'
import { useState } from 'react'
import { useNavigate } from 'react-router'
import {
  LEAVE_DECISION_LABELS,
  LEAVE_STEP_LABELS,
  LEAVE_TRACK_FLOWS,
  LEAVE_TRACK_LABELS,
  formatDays,
  leaveApi,
  leaveRequestPath,
  type LeaveBalance,
  type LeaveRequest,
  type LeaveTrack,
  type StaffLeaveRow,
} from '../../api/leave'
import { errorMessageWithDetails } from '../../utils/formErrors'
import { formatDaysInput, parseDaysInput, weekdaysBetween } from './leaveDays'
import { leaveFormErrors, useLeaveSaved } from './leaveMutations'

const SHOW_DATE = 'DD/MM/YYYY'
const TRACKS = Object.keys(LEAVE_TRACK_LABELS) as LeaveTrack[]
const text = (value: string | null | undefined) => (value?.trim() ? value.trim() : null)

function ErrorList({ errors }: { errors: string[] }) {
  return errors.length > 0 ? <Alert type="error" showIcon title={errors.join(' ')} style={{ marginBottom: 16 }} /> : null
}

interface CreateValues {
  fromDate: Dayjs | null
  toDate: Dayjs | null
  days: number | null
  reason: string
}

/**
 * Làm đơn nghỉ phép bằng tài khoản của mình: từ ngày, đến ngày, số ngày nghỉ (gợi ý số ngày thứ Hai đến thứ Sáu, sửa được, nửa ngày ghi
 * 0,5), lý do. Gửi xong mở đơn.
 */
export function CreateLeaveModal({ balance, onClose }: { balance: LeaveBalance; onClose: () => void }) {
  const [form] = Form.useForm<CreateValues>()
  const [errors, setErrors] = useState<string[]>([])
  const [daysEdited, setDaysEdited] = useState(false)
  const saved = useLeaveSaved()
  const navigate = useNavigate()
  const { message } = App.useApp()
  const days = Form.useWatch('days', form)
  const available = balance.remainingDays - balance.pendingDays
  const mutation = useMutation({
    mutationFn: (v: CreateValues) =>
      leaveApi.create({
        fromDate: v.fromDate!.format('YYYY-MM-DD'),
        toDate: v.toDate!.format('YYYY-MM-DD'),
        days: v.days!,
        reason: v.reason.trim(),
      }),
    onMutate: () => setErrors([]),
    onSuccess: (leave) => {
      saved(leave)
      void message.success(`Đã gửi đơn ${leave.number}.`)
      onClose()
      void navigate(leaveRequestPath(leave.id))
    },
    onError: (error) => setErrors(leaveFormErrors(form, error)),
  })

  // Chọn ngày thì gợi ý số ngày thứ Hai đến thứ Sáu; người dùng đã sửa tay thì giữ số đã sửa.
  const suggest = (from: Dayjs | null | undefined, to: Dayjs | null | undefined) => {
    if (!daysEdited && from && to && !to.isBefore(from, 'day')) {
      form.setFieldValue('days', weekdaysBetween(from, to))
    }
  }

  return (
    <Modal
      open
      title="Làm đơn nghỉ phép"
      okText="Gửi đơn"
      width={560}
      onOk={() => form.submit()}
      confirmLoading={mutation.isPending}
      onCancel={onClose}
      destroyOnHidden
    >
      <ErrorList errors={errors} />
      <Typography.Paragraph type="secondary">
        Tổng số ngày nghỉ không tính ngày nghỉ hằng tuần: phần mềm gợi ý số ngày thứ Hai đến thứ Sáu, người làm theo ca sửa lại theo lịch
        của mình; nghỉ nửa ngày ghi 0,5. Nghỉ qua năm mới thì làm hai đơn.
      </Typography.Paragraph>
      <Form<CreateValues> form={form} layout="vertical" requiredMark={false} onFinish={(v) => mutation.mutate(v)}>
        <Flex gap={12} wrap>
          <Form.Item name="fromDate" label="Từ ngày" rules={[{ required: true, message: 'Chọn ngày bắt đầu nghỉ.' }]} style={{ flex: 1, minWidth: 180 }}>
            <DatePicker
              format={SHOW_DATE}
              style={{ width: '100%' }}
              onChange={(value: Dayjs | null) => {
                const to = form.getFieldValue('toDate') as Dayjs | null | undefined
                const end = !to || (value && to.isBefore(value, 'day')) ? value : to
                form.setFieldValue('toDate', end)
                suggest(value, end)
              }}
            />
          </Form.Item>
          <Form.Item name="toDate" label="Đến ngày" rules={[{ required: true, message: 'Chọn ngày kết thúc nghỉ.' }]} style={{ flex: 1, minWidth: 180 }}>
            <DatePicker
              format={SHOW_DATE}
              style={{ width: '100%' }}
              onChange={(value: Dayjs | null) => suggest(form.getFieldValue('fromDate') as Dayjs | null, value)}
            />
          </Form.Item>
        </Flex>
        <Form.Item
          name="days"
          label="Tổng số ngày nghỉ"
          extra={`Số phép còn có thể xin năm ${balance.year}: ${formatDays(available)} ngày (còn lại ${formatDays(balance.remainingDays)}, đang chờ duyệt ${formatDays(balance.pendingDays)}).`}
          rules={[{ required: true, message: 'Nhập số ngày nghỉ.' }]}
        >
          <InputNumber
            min={0.5}
            max={366}
            step={0.5}
            formatter={formatDaysInput}
            parser={parseDaysInput}
            style={{ width: 160 }}
            onChange={() => setDaysEdited(true)}
          />
        </Form.Item>
        {typeof days === 'number' && days > available ? (
          <Alert
            type="warning"
            showIcon
            style={{ marginBottom: 16 }}
            title="Số ngày nghỉ vượt số phép còn có thể xin: đơn vẫn gửi được, Phòng TCCB xem xét khi xác nhận."
          />
        ) : null}
        <Form.Item name="reason" label="Lý do nghỉ phép" rules={[{ required: true, whitespace: true, message: 'Nhập lý do nghỉ phép.' }]}>
          <Input maxLength={200} showCount />
        </Form.Item>
      </Form>
    </Modal>
  )
}

/** Hướng dẫn ngắn theo cấp và quyết định (theo chú thích (*), (**) của mẫu). */
function decisionHint(leave: LeaveRequest, approve: boolean): string | null {
  switch (leave.currentStep) {
    case 'Department':
      return approve ? null : 'Không đồng ý do yêu cầu công việc thì người làm đơn có thể trình Giám đốc.'
    case 'Nursing':
      return approve ? null : 'Phòng Điều dưỡng không đồng ý: đơn chuyển Phòng TCCB tham mưu, trình Giám đốc quyết định.'
    case 'Hr':
      return leave.needsDirector ? 'Đơn trình Giám đốc: ý kiến của Phòng TCCB là ý kiến tham mưu, đơn chuyển Giám đốc quyết định.' : null
    default:
      return null
  }
}

/** Quyết định ở cấp đang chờ: đồng ý (ý kiến không bắt buộc) hoặc không đồng ý (bắt buộc lý do). */
export function LeaveDecisionModal({ leave, approve, onClose }: { leave: LeaveRequest; approve: boolean; onClose: () => void }) {
  const [form] = Form.useForm<{ note?: string }>()
  const [errors, setErrors] = useState<string[]>([])
  const saved = useLeaveSaved()
  const { message } = App.useApp()
  const step = leave.currentStep ?? 'Department'
  const label = approve ? LEAVE_DECISION_LABELS[step].approve : LEAVE_DECISION_LABELS[step].decline
  const hint = decisionHint(leave, approve)
  const mutation = useMutation({
    mutationFn: (v: { note?: string }) => leaveApi.decide(leave.id, approve, text(v.note)),
    onMutate: () => setErrors([]),
    onSuccess: (updated) => {
      saved(updated)
      void message.success(`Đã ghi "${label}" cho đơn ${updated.number}.`)
      onClose()
    },
    onError: (error) => setErrors(leaveFormErrors(form, error)),
  })

  return (
    <Modal
      open
      title={`${LEAVE_STEP_LABELS[step]}: ${label}`}
      okText={label}
      okButtonProps={{ danger: !approve }}
      onOk={() => form.submit()}
      confirmLoading={mutation.isPending}
      onCancel={onClose}
      destroyOnHidden
    >
      <ErrorList errors={errors} />
      <Typography.Paragraph>
        Đơn {leave.number} của {leave.fullName}: nghỉ {formatDays(leave.days)} ngày, {dayjs(leave.fromDate).format(SHOW_DATE)} – {dayjs(leave.toDate).format(SHOW_DATE)}.
      </Typography.Paragraph>
      {hint ? <Alert type="info" showIcon title={hint} style={{ marginBottom: 16 }} /> : null}
      <Form form={form} layout="vertical" requiredMark={false} onFinish={(v) => mutation.mutate(v)}>
        <Form.Item
          name="note"
          label={approve ? 'Ý kiến (không bắt buộc)' : 'Lý do không đồng ý'}
          rules={approve ? [] : [{ required: true, whitespace: true, message: 'Nhập lý do không đồng ý.' }]}
        >
          <Input.TextArea rows={3} maxLength={500} showCount />
        </Form.Item>
      </Form>
    </Modal>
  )
}

/** Hủy đơn: người làm đơn rút đơn đang chờ (lý do không bắt buộc); hủy đơn đã duyệt hoặc Phòng TCCB hủy phải ghi lý do. */
export function CancelLeaveModal({ leave, requireReason, onClose }: { leave: LeaveRequest; requireReason: boolean; onClose: () => void }) {
  const [form] = Form.useForm<{ reason?: string }>()
  const [errors, setErrors] = useState<string[]>([])
  const saved = useLeaveSaved()
  const { message } = App.useApp()
  const mutation = useMutation({
    mutationFn: (v: { reason?: string }) => leaveApi.cancel(leave.id, text(v.reason)),
    onMutate: () => setErrors([]),
    onSuccess: (updated) => {
      saved(updated)
      void message.success(`Đã hủy đơn ${updated.number}.`)
      onClose()
    },
    onError: (error) => setErrors(leaveFormErrors(form, error)),
  })

  return (
    <Modal
      open
      title={`Hủy đơn ${leave.number}`}
      okText="Hủy đơn"
      okButtonProps={{ danger: true }}
      cancelText="Đóng"
      onOk={() => form.submit()}
      confirmLoading={mutation.isPending}
      onCancel={onClose}
      destroyOnHidden
    >
      <ErrorList errors={errors} />
      <Form form={form} layout="vertical" requiredMark={false} onFinish={(v) => mutation.mutate(v)}>
        <Form.Item
          name="reason"
          label={requireReason ? 'Lý do hủy' : 'Lý do hủy (không bắt buộc)'}
          rules={requireReason ? [{ required: true, whitespace: true, message: 'Nhập lý do hủy.' }] : []}
        >
          <Input.TextArea rows={3} maxLength={500} showCount />
        </Form.Item>
      </Form>
    </Modal>
  )
}

/** Người làm đơn trình Giám đốc khi Ban phụ trách khoa/phòng không đồng ý (chú thích (**)(3) của mẫu). */
export function EscalateLeaveModal({ leave, onClose }: { leave: LeaveRequest; onClose: () => void }) {
  const [errors, setErrors] = useState<string[]>([])
  const saved = useLeaveSaved()
  const { message } = App.useApp()
  const mutation = useMutation({
    mutationFn: () => leaveApi.escalate(leave.id),
    onMutate: () => setErrors([]),
    onSuccess: (updated) => {
      saved(updated)
      void message.success(`Đã trình Giám đốc đơn ${updated.number}.`)
      onClose()
    },
    onError: (error) => setErrors([errorMessageWithDetails(error)]),
  })

  return (
    <Modal
      open
      title={`Trình Giám đốc đơn ${leave.number}`}
      okText="Trình Giám đốc"
      onOk={() => mutation.mutate()}
      confirmLoading={mutation.isPending}
      onCancel={onClose}
      destroyOnHidden
    >
      <ErrorList errors={errors} />
      <Typography.Paragraph>
        Ban phụ trách khoa/phòng không đồng ý đơn này. Trình Giám đốc thì Phòng TCCB ghi ý kiến tham mưu, Giám đốc quyết định. Mỗi đơn
        trình Giám đốc một lần.
      </Typography.Paragraph>
    </Modal>
  )
}

interface ProfileValues {
  employeeCode?: string
  position?: string
  jobTitle?: string
  hireDate?: Dayjs | null
  annualLeaveDays: number
  leaveTrack: LeaveTrack
}

/** Phòng TCCB ghi hồ sơ nhân viên: mã nhân viên, vị trí, chức vụ, ngày vào làm (in lên đơn), số ngày phép cơ bản, đối tượng duyệt. */
export function EmployeeProfileModal({ row, year, onClose }: { row: StaffLeaveRow; year: number; onClose: () => void }) {
  const [form] = Form.useForm<ProfileValues>()
  const [errors, setErrors] = useState<string[]>([])
  const saved = useLeaveSaved()
  const { message } = App.useApp()
  const p = row.profile
  const mutation = useMutation({
    mutationFn: (v: ProfileValues) =>
      leaveApi.updateProfile(p.userId, year, {
        employeeCode: text(v.employeeCode),
        position: text(v.position),
        jobTitle: text(v.jobTitle),
        hireDate: v.hireDate ? v.hireDate.format('YYYY-MM-DD') : null,
        annualLeaveDays: v.annualLeaveDays,
        leaveTrack: v.leaveTrack,
      }),
    onMutate: () => setErrors([]),
    onSuccess: () => {
      saved()
      void message.success(`Đã lưu hồ sơ của ${p.fullName}.`)
      onClose()
    },
    onError: (error) => setErrors(leaveFormErrors(form, error)),
  })

  return (
    <Modal
      open
      title={`Hồ sơ nhân viên: ${p.fullName}`}
      okText="Lưu"
      width={600}
      onOk={() => form.submit()}
      confirmLoading={mutation.isPending}
      onCancel={onClose}
      destroyOnHidden
    >
      <ErrorList errors={errors} />
      <Form<ProfileValues>
        form={form}
        layout="vertical"
        requiredMark={false}
        initialValues={{
          employeeCode: p.employeeCode ?? undefined,
          position: p.position ?? p.title ?? undefined,
          jobTitle: p.jobTitle ?? undefined,
          hireDate: p.hireDate ? dayjs(p.hireDate) : null,
          annualLeaveDays: p.annualLeaveDays,
          leaveTrack: p.leaveTrack,
        }}
        onFinish={(v) => mutation.mutate(v)}
      >
        <Flex gap={12} wrap>
          <Form.Item name="employeeCode" label="Mã nhân viên" style={{ flex: 1, minWidth: 160 }}>
            <Input maxLength={20} />
          </Form.Item>
          <Form.Item name="hireDate" label="Ngày vào làm" style={{ flex: 1, minWidth: 160 }}>
            <DatePicker format={SHOW_DATE} style={{ width: '100%' }} />
          </Form.Item>
        </Flex>
        <Flex gap={12} wrap>
          <Form.Item name="position" label="Vị trí" style={{ flex: 1, minWidth: 200 }}>
            <Input maxLength={100} />
          </Form.Item>
          <Form.Item name="jobTitle" label="Chức vụ" style={{ flex: 1, minWidth: 200 }}>
            <Input maxLength={100} />
          </Form.Item>
        </Flex>
        <Form.Item
          name="annualLeaveDays"
          label="Số ngày phép năm cơ bản"
          extra="12 ngày (điều kiện bình thường), 14 hoặc 16 ngày (nặng nhọc, độc hại, nguy hiểm); phần mềm tự cộng 1 ngày cho mỗi đủ 5 năm làm việc."
          rules={[{ required: true, message: 'Nhập số ngày phép năm.' }]}
        >
          <InputNumber min={1} max={30} precision={0} style={{ width: 120 }} />
        </Form.Item>
        <Form.Item name="leaveTrack" label="Đối tượng duyệt nghỉ phép" rules={[{ required: true, message: 'Chọn đối tượng duyệt nghỉ phép.' }]}>
          <Radio.Group>
            <Flex vertical gap={6}>
              {TRACKS.map((track) => (
                <Radio key={track} value={track}>
                  {LEAVE_TRACK_LABELS[track]}
                  <Typography.Text type="secondary" style={{ display: 'block', fontSize: 12 }}>
                    {LEAVE_TRACK_FLOWS[track]}
                  </Typography.Text>
                </Radio>
              ))}
            </Flex>
          </Radio.Group>
        </Form.Item>
      </Form>
    </Modal>
  )
}

/** Phòng TCCB chốt số phép năm của một người (cộng phép năm trước, trừ nghỉ không lương…); để trống thì dùng số tạm tính. */
export function LeaveEntitlementModal({ row, year, onClose }: { row: StaffLeaveRow; year: number; onClose: () => void }) {
  const [form] = Form.useForm<{ days?: number | null; note?: string }>()
  const [errors, setErrors] = useState<string[]>([])
  const saved = useLeaveSaved()
  const { message } = App.useApp()
  const b = row.balance
  const mutation = useMutation({
    mutationFn: (v: { days?: number | null; note?: string }) =>
      leaveApi.setEntitlement(row.profile.userId, year, v.days ?? null, v.days == null ? null : text(v.note)),
    onMutate: () => setErrors([]),
    onSuccess: (result) => {
      saved()
      void message.success(
        result.balance.overridden
          ? `Đã chốt ${formatDays(result.balance.entitlement)} ngày phép năm ${year} cho ${row.profile.fullName}.`
          : `Đã dùng số tạm tính ${formatDays(result.balance.entitlement)} ngày cho ${row.profile.fullName}.`,
      )
      onClose()
    },
    onError: (error) => setErrors(leaveFormErrors(form, error)),
  })

  return (
    <Modal
      open
      title={`Số phép năm ${year}: ${row.profile.fullName}`}
      okText="Lưu"
      onOk={() => form.submit()}
      confirmLoading={mutation.isPending}
      onCancel={onClose}
      destroyOnHidden
    >
      <ErrorList errors={errors} />
      <Typography.Paragraph type="secondary">
        Số tạm tính theo hồ sơ: {formatDays(b.suggestedDays)} ngày. Chốt số khác khi cộng phép năm trước chuyển sang, trừ ngày nghỉ không lương
        dài…; để trống ô số ngày thì dùng lại số tạm tính.
      </Typography.Paragraph>
      <Form
        form={form}
        layout="vertical"
        requiredMark={false}
        initialValues={{ days: b.overridden ? b.entitlement : null, note: b.entitlementNote ?? undefined }}
        onFinish={(v) => mutation.mutate(v)}
      >
        <Form.Item name="days" label="Số phép năm (ngày)">
          <InputNumber min={0} max={99.5} step={0.5} formatter={formatDaysInput} parser={parseDaysInput} style={{ width: 160 }} />
        </Form.Item>
        <Form.Item name="note" label="Ghi chú">
          <Input maxLength={200} />
        </Form.Item>
      </Form>
    </Modal>
  )
}
