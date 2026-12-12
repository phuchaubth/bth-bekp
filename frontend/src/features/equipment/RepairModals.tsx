import { useMutation } from '@tanstack/react-query'
import { Alert, App, DatePicker, Form, Input, InputNumber, Modal, Radio, Rate, Select, Typography, type FormInstance } from 'antd'
import type { Dayjs } from 'dayjs'
import { useState } from 'react'
import {
  REPAIR_ACTION_LABELS,
  REPAIR_CAUSE_LABELS,
  REPAIR_METHOD_LABELS,
  REPAIR_PRIORITY_LABELS,
  equipmentApi,
  useTechnicians,
  type RepairAction,
  type RepairCause,
  type RepairDetail,
  type RepairMethod,
  type RepairPriority,
} from '../../api/equipment'
import { applyFieldErrors } from './equipmentAccess'
import { useRepairSaved } from './repairMutations'

const SHOW_DATE = 'DD/MM/YYYY'
const PRIORITIES = Object.keys(REPAIR_PRIORITY_LABELS) as RepairPriority[]
const text = (value: string | null | undefined) => (value?.trim() ? value.trim() : null)

function ErrorList({ errors }: { errors: string[] }) {
  return errors.length > 0 ? <Alert type="error" showIcon title={errors.join(' ')} style={{ marginBottom: 16 }} /> : null
}

function useRepairMutation<T>(
  form: FormInstance<T>,
  run: (values: T) => Promise<RepairDetail>,
  success: string,
  onDone: (saved: RepairDetail) => void,
) {
  const [errors, setErrors] = useState<string[]>([])
  const saved = useRepairSaved()
  const { message } = App.useApp()
  const mutation = useMutation({
    mutationFn: run,
    onMutate: () => setErrors([]),
    onSuccess: (repair) => {
      saved(repair)
      void message.success(success)
      onDone(repair)
    },
    onError: (error) => setErrors(applyFieldErrors(form, error)),
  })
  return { mutation, errors }
}

interface ReportValues {
  description: string
  priority: RepairPriority
  contactPhone?: string
}

/** Báo hỏng một thiết bị: mô tả sự cố, mức ưu tiên, số điện thoại liên hệ. */
export function ReportRepairModal({
  assetId,
  assetLabel,
  onClose,
  onReported,
}: {
  assetId: string
  assetLabel: string
  onClose: () => void
  onReported: (repair: RepairDetail) => void
}) {
  const [form] = Form.useForm<ReportValues>()
  const { mutation, errors } = useRepairMutation<ReportValues>(
    form,
    (values) =>
      equipmentApi.report({ assetId, description: values.description.trim(), priority: values.priority, contactPhone: text(values.contactPhone) }),
    'Đã báo hỏng. Phòng quản lý thiết bị sẽ tiếp nhận.',
    (saved) => {
      onClose()
      onReported(saved)
    },
  )
  return (
    <Modal open title={`Báo hỏng ${assetLabel}`} okText="Gửi báo hỏng" onOk={() => form.submit()} confirmLoading={mutation.isPending} onCancel={onClose} destroyOnHidden>
      <ErrorList errors={errors} />
      <Form form={form} layout="vertical" requiredMark={false} initialValues={{ priority: 'Medium' }} onFinish={(values) => mutation.mutate(values)}>
        <Form.Item name="description" label="Mô tả sự cố" rules={[{ required: true, whitespace: true, message: 'Nhập mô tả sự cố.' }]}>
          <Input.TextArea maxLength={2000} autoSize={{ minRows: 3, maxRows: 6 }} placeholder="Ví dụ: máy không lên màn hình, máy in kẹt giấy" />
        </Form.Item>
        <Form.Item
          name="priority"
          label="Mức ưu tiên"
          extra="Khẩn cấp: ảnh hưởng trực tiếp người bệnh hoặc cả khoa. Hạn xử lý tính theo mức và giờ làm việc."
        >
          <Radio.Group optionType="button" options={PRIORITIES.map((p) => ({ value: p, label: REPAIR_PRIORITY_LABELS[p] }))} />
        </Form.Item>
        <Form.Item name="contactPhone" label="Số điện thoại liên hệ">
          <Input maxLength={20} inputMode="tel" autoComplete="off" />
        </Form.Item>
      </Form>
    </Modal>
  )
}

interface ReceiveValues {
  technicianUserId?: string
  method: RepairMethod
  priority: RepairPriority
}

/** Tiếp nhận phiếu (kỹ thuật viên nhận cho mình) hoặc Phòng CNTT giao kỹ thuật viên. */
export function ReceiveModal({ repair, assign, onClose }: { repair: RepairDetail; assign: boolean; onClose: () => void }) {
  const [form] = Form.useForm<ReceiveValues>()
  const technicians = useTechnicians(assign)
  const { mutation, errors } = useRepairMutation<ReceiveValues>(
    form,
    (values) =>
      equipmentApi.receive(repair.id, { technicianUserId: assign ? (values.technicianUserId ?? null) : null, method: values.method, priority: values.priority }),
    assign ? 'Đã giao kỹ thuật viên.' : 'Đã tiếp nhận phiếu.',
    onClose,
  )
  return (
    <Modal
      open
      title={assign ? `Giao phiếu ${repair.number}` : `Tiếp nhận phiếu ${repair.number}`}
      okText={assign ? 'Giao' : 'Tiếp nhận'}
      onOk={() => form.submit()}
      confirmLoading={mutation.isPending}
      onCancel={onClose}
      destroyOnHidden
    >
      <ErrorList errors={errors} />
      <Form
        form={form}
        layout="vertical"
        requiredMark={false}
        initialValues={{ technicianUserId: assign ? (repair.technicianUserId ?? undefined) : undefined, method: repair.method ?? 'InHouse', priority: repair.priority }}
        onFinish={(values) => mutation.mutate(values)}
      >
        {assign ? (
          <Form.Item name="technicianUserId" label="Kỹ thuật viên" rules={[{ required: true, message: 'Chọn kỹ thuật viên.' }]}>
            <Select
              showSearch
              optionFilterProp="label"
              loading={technicians.isPending}
              options={(technicians.data ?? []).map((t) => ({ value: t.id, label: t.fullName }))}
            />
          </Form.Item>
        ) : null}
        <Form.Item name="method" label="Hình thức xử lý">
          <Radio.Group options={(Object.keys(REPAIR_METHOD_LABELS) as RepairMethod[]).map((m) => ({ value: m, label: REPAIR_METHOD_LABELS[m] }))} />
        </Form.Item>
        <Form.Item name="priority" label="Mức ưu tiên" extra="Đổi mức ưu tiên thì hạn xử lý tính lại từ lúc báo.">
          <Select style={{ width: 200 }} options={PRIORITIES.map((p) => ({ value: p, label: REPAIR_PRIORITY_LABELS[p] }))} />
        </Form.Item>
      </Form>
    </Modal>
  )
}

interface PauseValues {
  reason: 'WaitingParts' | 'SentToVendor'
  vendorTicketNumber?: string
  vendorPromisedDate?: Dayjs | null
  note?: string
}

/** Chờ linh kiện hoặc gửi hãng, bảo hành: đồng hồ SLA dừng (theo tham số), làm tiếp thì hạn dời theo phần còn lại. */
export function PauseModal({ repair, onClose }: { repair: RepairDetail; onClose: () => void }) {
  const [form] = Form.useForm<PauseValues>()
  const reason = Form.useWatch('reason', form) ?? 'WaitingParts'
  const { mutation, errors } = useRepairMutation<PauseValues>(
    form,
    (values) =>
      equipmentApi.pause(repair.id, {
        reason: values.reason,
        vendorTicketNumber: values.reason === 'SentToVendor' ? text(values.vendorTicketNumber) : null,
        vendorPromisedDate: values.reason === 'SentToVendor' && values.vendorPromisedDate ? values.vendorPromisedDate.format('YYYY-MM-DD') : null,
        note: text(values.note),
      }),
    'Đã ghi tạm dừng.',
    onClose,
  )
  const options = [
    { value: 'WaitingParts', label: 'Chờ linh kiện', disabled: repair.status === 'WaitingParts' },
    { value: 'SentToVendor', label: 'Gửi hãng, bảo hành', disabled: repair.status === 'SentToVendor' },
  ]
  return (
    <Modal open title={`Tạm dừng phiếu ${repair.number}`} okText="Lưu" onOk={() => form.submit()} confirmLoading={mutation.isPending} onCancel={onClose} destroyOnHidden>
      <ErrorList errors={errors} />
      <Typography.Paragraph type="secondary">
        Trong thời gian chờ, đồng hồ hạn xử lý dừng (theo tham số); bấm Làm tiếp khi có linh kiện hoặc nhận thiết bị về.
      </Typography.Paragraph>
      <Form
        form={form}
        layout="vertical"
        requiredMark={false}
        initialValues={{ reason: repair.status === 'WaitingParts' ? 'SentToVendor' : 'WaitingParts' }}
        onFinish={(values) => mutation.mutate(values)}
      >
        <Form.Item name="reason" label="Lý do">
          <Radio.Group optionType="button" options={options} />
        </Form.Item>
        {reason === 'SentToVendor' ? (
          <>
            <Form.Item name="vendorTicketNumber" label="Số phiếu của hãng (RMA)">
              <Input maxLength={50} />
            </Form.Item>
            <Form.Item name="vendorPromisedDate" label="Ngày hãng hẹn trả">
              <DatePicker format={SHOW_DATE} placeholder="Chọn ngày" />
            </Form.Item>
          </>
        ) : null}
        <Form.Item name="note" label="Ghi chú">
          <Input.TextArea maxLength={1000} autoSize={{ minRows: 2, maxRows: 4 }} />
        </Form.Item>
      </Form>
    </Modal>
  )
}

interface CompleteValues {
  fixed: boolean
  cause?: RepairCause
  causeNote?: string
  resolution: string
  action?: RepairAction
  laborHours?: number | null
  externalCost?: number | null
}

/** Báo hoàn thành: sửa được (thiết bị về như trước) hoặc không (thiết bị chuyển Hỏng), nguyên nhân, biện pháp, giờ công, chi phí. */
export function CompleteModal({ repair, onClose }: { repair: RepairDetail; onClose: () => void }) {
  const [form] = Form.useForm<CompleteValues>()
  const { mutation, errors } = useRepairMutation<CompleteValues>(
    form,
    (values) =>
      equipmentApi.complete(repair.id, {
        fixed: values.fixed,
        cause: values.cause ?? null,
        causeNote: text(values.causeNote),
        resolution: values.resolution.trim(),
        action: values.action ?? null,
        laborHours: values.laborHours ?? null,
        externalCost: values.externalCost ?? null,
      }),
    'Đã báo hoàn thành. Khoa sẽ nghiệm thu.',
    onClose,
  )
  return (
    <Modal open width={640} title={`Hoàn thành phiếu ${repair.number}`} okText="Hoàn thành" onOk={() => form.submit()} confirmLoading={mutation.isPending} onCancel={onClose} destroyOnHidden>
      <ErrorList errors={errors} />
      <Form
        form={form}
        layout="vertical"
        requiredMark={false}
        initialValues={{ cause: repair.cause ?? undefined, action: repair.action ?? undefined, resolution: repair.resolution ?? undefined }}
        onFinish={(values) => mutation.mutate(values)}
      >
        <Form.Item name="fixed" label="Kết quả" rules={[{ required: true, message: 'Chọn sửa được hay không sửa được.' }]}>
          <Radio.Group
            options={[
              { value: true, label: 'Sửa được' },
              { value: false, label: 'Không sửa được (thiết bị chuyển Hỏng)' },
            ]}
          />
        </Form.Item>
        <Form.Item name="cause" label="Nhóm nguyên nhân">
          <Select allowClear options={(Object.keys(REPAIR_CAUSE_LABELS) as RepairCause[]).map((c) => ({ value: c, label: REPAIR_CAUSE_LABELS[c] }))} />
        </Form.Item>
        <Form.Item name="causeNote" label="Nguyên nhân cụ thể">
          <Input.TextArea maxLength={1000} autoSize={{ minRows: 2, maxRows: 4 }} />
        </Form.Item>
        <Form.Item name="resolution" label="Biện pháp khắc phục" rules={[{ required: true, whitespace: true, message: 'Nhập biện pháp khắc phục.' }]}>
          <Input.TextArea maxLength={2000} autoSize={{ minRows: 2, maxRows: 5 }} />
        </Form.Item>
        <Form.Item name="action" label="Hành động khắc phục chính">
          <Select allowClear options={(Object.keys(REPAIR_ACTION_LABELS) as RepairAction[]).map((a) => ({ value: a, label: REPAIR_ACTION_LABELS[a] }))} />
        </Form.Item>
        <Form.Item name="laborHours" label="Giờ công">
          <InputNumber min={0} max={1000} step={0.5} precision={2} style={{ width: 160 }} />
        </Form.Item>
        <Form.Item name="externalCost" label="Chi phí thuê ngoài (đồng)">
          <InputNumber<number>
            min={0}
            max={10_000_000_000}
            step={100_000}
            style={{ width: 220 }}
            formatter={(value) => `${value ?? ''}`.replace(/\B(?=(\d{3})+(?!\d))/g, '.')}
            parser={(value) => (value ?? '').replace(/\./g, '') as unknown as number}
          />
        </Form.Item>
      </Form>
    </Modal>
  )
}

interface AcceptValues {
  rating?: number
  feedback?: string
}

/** Nghiệm thu (người báo hoặc trưởng khoa, QĐ-01): đánh giá 1–5 sao, ý kiến. */
export function AcceptModal({ repair, onClose }: { repair: RepairDetail; onClose: () => void }) {
  const [form] = Form.useForm<AcceptValues>()
  const { mutation, errors } = useRepairMutation<AcceptValues>(
    form,
    (values) => equipmentApi.accept(repair.id, { rating: values.rating || null, feedback: text(values.feedback) }),
    'Đã nghiệm thu.',
    onClose,
  )
  return (
    <Modal open title={`Nghiệm thu phiếu ${repair.number}`} okText="Nghiệm thu" onOk={() => form.submit()} confirmLoading={mutation.isPending} onCancel={onClose} destroyOnHidden>
      <ErrorList errors={errors} />
      <Form form={form} layout="vertical" requiredMark={false} onFinish={(values) => mutation.mutate(values)}>
        <Form.Item name="rating" label="Đánh giá">
          <Rate />
        </Form.Item>
        <Form.Item name="feedback" label="Ý kiến">
          <Input.TextArea maxLength={1000} autoSize={{ minRows: 2, maxRows: 4 }} />
        </Form.Item>
      </Form>
    </Modal>
  )
}

/** Hộp nhập lý do: khoa không đồng ý nghiệm thu (trả lại kỹ thuật viên) hoặc hủy phiếu. */
export function ReasonModal({
  title,
  okText,
  label,
  success,
  submit,
  onClose,
}: {
  title: string
  okText: string
  label: string
  success: string
  submit: (reason: string) => Promise<RepairDetail>
  onClose: () => void
}) {
  const [form] = Form.useForm<{ reason: string }>()
  const { mutation, errors } = useRepairMutation<{ reason: string }>(form, (values) => submit(values.reason.trim()), success, onClose)
  return (
    <Modal open title={title} okText={okText} onOk={() => form.submit()} confirmLoading={mutation.isPending} onCancel={onClose} destroyOnHidden>
      <ErrorList errors={errors} />
      <Form form={form} layout="vertical" requiredMark={false} onFinish={(values) => mutation.mutate(values)}>
        <Form.Item name="reason" label={label} rules={[{ required: true, whitespace: true, message: `Nhập ${label.toLowerCase()}.` }]}>
          <Input.TextArea maxLength={1000} autoSize={{ minRows: 2, maxRows: 4 }} />
        </Form.Item>
      </Form>
    </Modal>
  )
}
