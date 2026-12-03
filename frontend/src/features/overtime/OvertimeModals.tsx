import { useMutation, useQuery } from '@tanstack/react-query'
import { Alert, App, Button, DatePicker, Flex, Form, Input, Modal, Radio, Select, Space, Spin, Tag, TimePicker, Typography } from 'antd'
import dayjs, { type Dayjs } from 'dayjs'
import { useState } from 'react'
import {
  OVERTIME_COMPENSATION_LABELS,
  OVERTIME_CONTENT_MAX_LENGTH,
  OVERTIME_MAX_DAYS_AHEAD,
  OVERTIME_MAX_PEOPLE,
  OVERTIME_NOTE_MAX_LENGTH,
  describeOvertimeDuty,
  describeOvertimeExcess,
  describeRegularOverlap,
  formatOvertimeDuration,
  formatOvertimeWindow,
  overtimeApi,
  overtimeKeys,
  useOvertimeStaff,
  type OvertimeCheck,
  type OvertimeCompensation,
  type OvertimeDepartment,
  type OvertimeInput,
  type OvertimeRequest,
} from '../../api/overtime'
import { errorMessageWithDetails } from '../../utils/formErrors'
import { OVERTIME_CHECK_DELAY_MS, formError, formatOvertimeDate, isOverLimit, useDebouncedValue, useOvertimeSaved } from './overtimeHelpers'

interface CreateValues {
  date: Dayjs
  startTime: Dayjs | null
  endTime: Dayjs | null
  userIds: string[]
  content: string
  compensation: OvertimeCompensation
}

type CheckLine = { key: string; text: string; tone: 'danger' | 'warning' | 'secondary' }

/** Cảnh báo của lần kiểm tra trước khi lập: đề nghị trùng giờ (không lập được), lịch trực (đỏ), vượt mức, trùng giờ hành chính, cấp duyệt. */
function CheckResult({ check }: { check: OvertimeCheck }) {
  const lines: CheckLine[] = [
    ...check.people.flatMap((p) => [
      ...(p.conflict ? [{ key: `c-${p.userId}`, text: `${p.fullName}: ${p.conflict}. Bỏ chọn người này hoặc đổi giờ.`, tone: 'danger' as const }] : []),
      ...p.duties.map((d) => ({ key: `d-${p.userId}-${d.date}-${d.code}`, text: `${p.fullName}: ${describeOvertimeDuty(d)}`, tone: 'danger' as const })),
      ...p.excesses.map((e) => ({ key: `e-${p.userId}-${e.kind}`, text: `${p.fullName}: ${describeOvertimeExcess(e)}`, tone: 'warning' as const })),
      ...(p.level === 'Director' ? [{ key: `l-${p.userId}`, text: `${p.fullName}: Ban Giám đốc duyệt.`, tone: 'secondary' as const }] : []),
    ]),
    ...(check.regularOverlap
      ? [{ key: 'r', text: `${describeRegularOverlap(check.regularOverlap)}: kiểm tra lại giờ làm thêm.`, tone: 'warning' as const }]
      : []),
  ]
  const conflicts = check.people.some((p) => p.conflict)
  const duties = check.people.some((p) => p.duties.length > 0)
  const alerts = lines.filter((l) => l.tone !== 'secondary')
  return (
    <div style={{ marginBottom: 16 }}>
      <Space wrap size={[8, 4]} style={{ marginBottom: 8 }}>
        <span>
          Dự kiến <strong>{formatOvertimeDuration(check.plannedMinutes)}</strong> mỗi người
        </span>
        {check.isLate ? <Tag color="orange">Lập sau</Tag> : null}
        {check.isLate ? <Typography.Text type="secondary">Giờ bắt đầu đã qua: đề nghị ghi là lập sau (việc đột xuất).</Typography.Text> : null}
      </Space>
      {alerts.length === 0 ? (
        <div>
          <Typography.Text type="success">Không trùng lịch trực, không vượt mức cảnh báo.</Typography.Text>
        </div>
      ) : (
        <Alert
          type={conflicts || duties ? 'error' : 'warning'}
          showIcon
          title={conflicts ? 'Có người đã có đề nghị trùng giờ: không lập được cho người này' : 'Cảnh báo (vẫn lập, duyệt được)'}
          description={
            <ul style={{ margin: 0, paddingLeft: 18 }}>
              {alerts.map((line) => (
                <li key={line.key}>
                  <Typography.Text type={line.tone}>{line.text}</Typography.Text>
                </li>
              ))}
            </ul>
          }
        />
      )}
      {lines
        .filter((l) => l.tone === 'secondary')
        .map((line) => (
          <div key={line.key}>
            <Typography.Text type="secondary">{line.text}</Typography.Text>
          </div>
        ))}
    </div>
  )
}

/**
 * Khoa/phòng (người chấm công, Trưởng khoa) lập đề nghị làm thêm giờ cho một hay nhiều người cùng một khoảng giờ. Chọn ngày, giờ, người
 * xong thì phần mềm kiểm tra ngay: lập sau, thời lượng, trùng giờ hành chính; từng người: lịch trực (chữ đỏ), vượt mức cảnh báo, đề nghị
 * trùng giờ (không lập được), cấp duyệt.
 */
export function CreateOvertimeModal({ department, earliest, onClose }: { department: OvertimeDepartment; earliest: Dayjs; onClose: () => void }) {
  const [form] = Form.useForm<CreateValues>()
  const [error, setError] = useState<string | null>(null)
  const saved = useOvertimeSaved()
  const { message } = App.useApp()
  const date = Form.useWatch('date', form) as Dayjs | null | undefined
  const startTime = Form.useWatch('startTime', form) as Dayjs | null | undefined
  const endTime = Form.useWatch('endTime', form) as Dayjs | null | undefined
  const userIds = Form.useWatch('userIds', form) as string[] | undefined
  const dateText = date ? date.format('YYYY-MM-DD') : null
  const staff = useOvertimeStaff(department.id, dateText)
  const people = staff.data ?? []
  // Kiểm tra không phụ thuộc nội dung, hình thức: chỉ gửi lại khi đổi ngày, giờ, người.
  const draft: OvertimeInput | null =
    dateText && startTime && endTime && userIds && userIds.length > 0
      ? {
          departmentId: department.id,
          date: dateText,
          startTime: startTime.format('HH:mm'),
          endTime: endTime.format('HH:mm'),
          userIds,
          content: '',
          compensation: 'Pay',
        }
      : null
  const draftKey = draft ? JSON.stringify(draft) : null
  const checkKey = useDebouncedValue(draftKey, OVERTIME_CHECK_DELAY_MS)
  const check = useQuery({
    queryKey: overtimeKeys.check(checkKey ?? ''),
    queryFn: ({ signal }) => overtimeApi.check(JSON.parse(checkKey!) as OvertimeInput, signal),
    enabled: checkKey !== null && checkKey === draftKey,
    retry: false,
  })
  const create = useMutation({
    mutationFn: (v: CreateValues) =>
      overtimeApi.create({
        departmentId: department.id,
        date: v.date.format('YYYY-MM-DD'),
        startTime: v.startTime!.format('HH:mm'),
        endTime: v.endTime!.format('HH:mm'),
        userIds: v.userIds,
        content: v.content.trim(),
        compensation: v.compensation,
      }),
    onMutate: () => setError(null),
    onSuccess: (created) => {
      saved()
      void message.success(
        `Đã lập ${created.length} đề nghị làm thêm giờ${created.some((r) => r.isLate) ? ' (lập sau)' : ''}: chờ duyệt.`,
      )
      onClose()
    },
    onError: (e) => setError(formError(form, e)),
  })
  const latest = draftKey !== null && checkKey === draftKey ? check : null

  return (
    <Modal
      open
      title={`Lập đề nghị làm thêm giờ: ${department.name}`}
      okText="Lập đề nghị"
      cancelText="Đóng"
      width={720}
      confirmLoading={create.isPending}
      onOk={() => form.submit()}
      onCancel={onClose}
      destroyOnHidden
    >
      <Typography.Paragraph type="secondary">
        Một đề nghị cho một hay nhiều người cùng khoảng giờ. Giờ được tính lấy từ điểm danh: phần trùng giữa khoảng giờ đề nghị và thời gian có
        mặt (lần điểm danh đầu đến lần cuối), làm tròn xuống 15 phút; không điểm danh thì không có giờ. Việc đột xuất lập sau được (lập bù) đến
        khi khoa gửi bảng chấm công cho Phòng TCCB.
      </Typography.Paragraph>
      {error ? <Alert type="error" showIcon title={error} style={{ marginBottom: 12 }} /> : null}
      <Form<CreateValues>
        form={form}
        layout="vertical"
        requiredMark={false}
        initialValues={{ date: dayjs(), startTime: null, endTime: null, userIds: [], content: '', compensation: 'Pay' }}
        onFinish={(v) => create.mutate(v)}
      >
        <Flex gap={12} wrap>
          <Form.Item name="date" label="Ngày làm thêm" rules={[{ required: true, message: 'Chọn ngày làm thêm.' }]} style={{ flex: 2, minWidth: 170 }}>
            <DatePicker
              format="DD/MM/YYYY"
              allowClear={false}
              style={{ width: '100%' }}
              disabledDate={(d) => d.isBefore(earliest, 'day') || d.isAfter(dayjs().add(OVERTIME_MAX_DAYS_AHEAD, 'day'), 'day')}
            />
          </Form.Item>
          <Form.Item name="startTime" label="Từ giờ" rules={[{ required: true, message: 'Chọn giờ bắt đầu.' }]} style={{ flex: 1, minWidth: 120 }}>
            <TimePicker format="HH:mm" minuteStep={5} needConfirm={false} style={{ width: '100%' }} />
          </Form.Item>
          <Form.Item name="endTime" label="Đến giờ" rules={[{ required: true, message: 'Chọn giờ kết thúc.' }]} style={{ flex: 1, minWidth: 120 }}>
            <TimePicker format="HH:mm" minuteStep={5} needConfirm={false} style={{ width: '100%' }} />
          </Form.Item>
        </Flex>
        {startTime && endTime ? (
          <Typography.Paragraph type="secondary" style={{ marginTop: -12 }}>
            Khoảng giờ: {formatOvertimeWindow(startTime.format('HH:mm'), endTime.format('HH:mm'))}. Đến giờ trước hoặc bằng từ giờ là làm qua đêm
            (đến hôm sau).
          </Typography.Paragraph>
        ) : null}
        <Form.Item
          name="userIds"
          label="Người làm thêm"
          rules={[{ required: true, type: 'array', min: 1, message: 'Chọn người làm thêm giờ.' }]}
          extra={
            <Space wrap size={[4, 0]}>
              <span>Nhân viên của khoa/phòng và người có trên bảng chấm công của khoa trong kỳ.</span>
              {people.length > 1 && people.length <= OVERTIME_MAX_PEOPLE ? (
                <Button type="link" size="small" onClick={() => form.setFieldValue('userIds', people.map((p) => p.userId))}>
                  Chọn tất cả ({people.length})
                </Button>
              ) : null}
            </Space>
          }
        >
          <Select
            mode="multiple"
            showSearch
            optionFilterProp="label"
            allowClear
            maxCount={OVERTIME_MAX_PEOPLE}
            loading={staff.isFetching}
            placeholder="Gõ họ tên để tìm"
            options={people.map((p) => ({
              value: p.userId,
              label: `${p.fullName}${p.title ? ` – ${p.title}` : ''}${p.level === 'Director' ? ' (Ban Giám đốc duyệt)' : ''}`,
            }))}
          />
        </Form.Item>
        {draft === null ? null : latest?.data ? (
          <CheckResult check={latest.data} />
        ) : latest?.isError ? (
          <Alert type="error" showIcon title={errorMessageWithDetails(latest.error)} style={{ marginBottom: 16 }} />
        ) : (
          <Typography.Paragraph type="secondary">
            <Spin size="small" /> Đang kiểm tra lịch trực, mức cảnh báo, đề nghị trùng giờ…
          </Typography.Paragraph>
        )}
        <Form.Item
          name="content"
          label="Nội dung công việc"
          rules={[{ required: true, whitespace: true, message: 'Nhập nội dung công việc làm thêm.' }]}
        >
          <Input.TextArea rows={2} maxLength={OVERTIME_CONTENT_MAX_LENGTH} showCount placeholder="Ví dụ: Hoàn thiện hồ sơ bệnh án cuối tháng" />
        </Form.Item>
        <Form.Item
          name="compensation"
          label="Hình thức"
          extra="Thanh toán: Phòng TCCB, Phòng TCKT tính tiền theo giờ được tính. Nghỉ bù: khoa/phòng xếp ngày nghỉ bù, ghi ký hiệu nghỉ bù trên bảng chấm công như hiện nay."
        >
          <Radio.Group
            options={(['Pay', 'Rest'] as const).map((value) => ({ value, label: OVERTIME_COMPENSATION_LABELS[value] }))}
          />
        </Form.Item>
      </Form>
    </Modal>
  )
}

/**
 * Duyệt hoặc không duyệt một hay nhiều đề nghị (tất cả hoặc không đề nghị nào). Không duyệt phải ghi lý do; duyệt đề nghị đang vượt mức
 * cảnh báo phải ghi lý do duyệt (một lý do cho cả lần duyệt). Lịch trực trùng ngày hiện chữ đỏ, vẫn duyệt được.
 */
export function OvertimeDecisionModal({
  requests,
  approve,
  onClose,
  onDone,
}: {
  requests: OvertimeRequest[]
  approve: boolean
  onClose: () => void
  onDone?: () => void
}) {
  const [form] = Form.useForm<{ note?: string }>()
  const [error, setError] = useState<string | null>(null)
  const saved = useOvertimeSaved()
  const { message } = App.useApp()
  const overLimit = approve ? requests.filter(isOverLimit) : []
  const onDuty = requests.filter((r) => (r.warnings?.duties.length ?? 0) > 0)
  const noteRequired = !approve || overLimit.length > 0
  const label = approve ? 'Duyệt' : 'Không duyệt'
  const decide = useMutation({
    mutationFn: (v: { note?: string }) =>
      overtimeApi.decide(
        requests.map((r) => r.id),
        approve,
        v.note?.trim() ? v.note.trim() : null,
      ),
    onMutate: () => setError(null),
    onSuccess: (result) => {
      saved()
      void message.success(
        approve ? `Đã duyệt ${result.length} đề nghị làm thêm giờ.` : `Đã ghi không duyệt ${result.length} đề nghị làm thêm giờ.`,
      )
      onDone?.()
      onClose()
    },
    onError: (e) => setError(formError(form, e)),
  })
  const shown = requests.slice(0, 8)

  return (
    <Modal
      open
      title={`${label} ${requests.length} đề nghị làm thêm giờ`}
      okText={label}
      okButtonProps={{ danger: !approve }}
      cancelText="Đóng"
      confirmLoading={decide.isPending}
      onOk={() => form.submit()}
      onCancel={onClose}
      destroyOnHidden
    >
      {error ? <Alert type="error" showIcon title={error} style={{ marginBottom: 12 }} /> : null}
      <ul style={{ paddingLeft: 20, marginTop: 0 }}>
        {shown.map((r) => (
          <li key={r.id}>
            {r.fullName}: {formatOvertimeDate(r.date)}, {formatOvertimeWindow(r.startTime, r.endTime)} ({OVERTIME_COMPENSATION_LABELS[r.compensation]})
          </li>
        ))}
        {requests.length > shown.length ? <li>… và {requests.length - shown.length} đề nghị khác</li> : null}
      </ul>
      {onDuty.length > 0 ? (
        <Alert
          type="error"
          showIcon
          style={{ marginBottom: 12 }}
          title="Có lịch trực trùng ngày làm thêm (vẫn duyệt được)"
          description={
            <ul style={{ margin: 0, paddingLeft: 18 }}>
              {onDuty.map((r) => (
                <li key={r.id}>
                  {r.fullName}: {(r.warnings?.duties ?? []).map(describeOvertimeDuty).join('; ')}
                </li>
              ))}
            </ul>
          }
        />
      ) : null}
      {overLimit.length > 0 ? (
        <Alert
          type="warning"
          showIcon
          style={{ marginBottom: 12 }}
          title={`${overLimit.length} đề nghị vượt mức cảnh báo: ghi lý do duyệt`}
          description={
            <ul style={{ margin: 0, paddingLeft: 18 }}>
              {overLimit.map((r) => (
                <li key={r.id}>
                  {r.fullName}: {(r.warnings?.excesses ?? []).map(describeOvertimeExcess).join('; ')}
                </li>
              ))}
            </ul>
          }
        />
      ) : null}
      <Form form={form} layout="vertical" requiredMark={false} onFinish={(v) => decide.mutate(v)}>
        <Form.Item
          name="note"
          label={!approve ? 'Lý do không duyệt' : overLimit.length > 0 ? 'Lý do duyệt vượt mức cảnh báo' : 'Ý kiến (không bắt buộc)'}
          rules={
            noteRequired
              ? [{ required: true, whitespace: true, message: approve ? 'Nhập lý do duyệt vượt mức cảnh báo.' : 'Nhập lý do không duyệt.' }]
              : []
          }
        >
          <Input.TextArea rows={3} maxLength={OVERTIME_NOTE_MAX_LENGTH} showCount />
        </Form.Item>
      </Form>
    </Modal>
  )
}
