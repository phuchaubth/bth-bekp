import { useMutation } from '@tanstack/react-query'
import { Alert, App, DatePicker, Form, Input, InputNumber, Modal, Radio, Select, Typography, type FormInstance } from 'antd'
import dayjs, { type Dayjs } from 'dayjs'
import { useState, type ReactNode } from 'react'
import { useNavigate } from 'react-router'
import { ASSET_STATUS_LABELS, formatMoney, useAssets } from '../../api/equipment'
import {
  DISK_HANDLING_LABELS,
  DISPOSAL_METHOD_LABELS,
  disposalApi,
  type DiskHandling,
  type Disposal,
  type DisposalItem,
  type DisposalMethod,
} from '../../api/equipmentDisposals'
import { applyFieldErrors } from './equipmentAccess'
import { WAREHOUSE_LABEL } from './EquipmentParts'
import { useDisposalSaved } from './disposalMutations'

const SHOW_DATE = 'DD/MM/YYYY'
const ISO_DATE = 'YYYY-MM-DD'
const METHODS = Object.keys(DISPOSAL_METHOD_LABELS) as DisposalMethod[]
const text = (value: string | null | undefined) => (value?.trim() ? value.trim() : null)

function ErrorList({ errors }: { errors: string[] }) {
  return errors.length > 0 ? <Alert type="error" showIcon title={errors.join(' ')} style={{ marginBottom: 16 }} /> : null
}

function useDisposalMutation<T>(form: FormInstance<T>, run: (values: T) => Promise<Disposal>, success: string, onDone: (saved: Disposal) => void) {
  const [errors, setErrors] = useState<string[]>([])
  const saved = useDisposalSaved()
  const { message } = App.useApp()
  const mutation = useMutation({
    mutationFn: run,
    onMutate: () => setErrors([]),
    onSuccess: (disposal) => {
      saved(disposal)
      void message.success(success)
      onDone(disposal)
    },
    onError: (error) => setErrors(applyFieldErrors(form, error)),
  })
  return { mutation, errors }
}

interface CreateValues {
  assetIds: { value: string; label: ReactNode }[]
  reason: string
}

/** Lập hồ sơ thanh lý: tìm tài sản (mọi khoa và kho), lý do; tài sản chuyển Chờ thanh lý. Lập xong mở hồ sơ. */
export function CreateDisposalModal({ onClose }: { onClose: () => void }) {
  const [form] = Form.useForm<CreateValues>()
  const navigate = useNavigate()
  const [search, setSearch] = useState('')
  const assets = useAssets({ search: search.trim() || undefined, page: 1, pageSize: 50 })
  const options = (assets.data?.items ?? [])
    .filter((a) => a.status !== 'Disposed')
    .map((a) => ({
      value: a.id,
      label: `${a.code} · ${a.name} (${a.departmentName ?? WAREHOUSE_LABEL}, ${ASSET_STATUS_LABELS[a.status].toLowerCase()})`,
      disabled: a.status === 'PendingDisposal' || a.status === 'UnderRepair',
    }))
  const { mutation, errors } = useDisposalMutation<CreateValues>(
    form,
    (v) => disposalApi.create(v.assetIds.map((a) => a.value), v.reason.trim()),
    'Đã lập hồ sơ thanh lý: tài sản chuyển Chờ thanh lý.',
    (saved) => {
      onClose()
      void navigate(`/thiet-bi/thanh-ly/${saved.id}`)
    },
  )
  return (
    <Modal
      open
      title="Lập hồ sơ thanh lý"
      okText="Lập hồ sơ"
      width={640}
      onOk={() => form.submit()}
      confirmLoading={mutation.isPending}
      onCancel={onClose}
      destroyOnHidden
    >
      <ErrorList errors={errors} />
      <Typography.Paragraph type="secondary">
        Tài sản trong hồ sơ chuyển Chờ thanh lý (không điều chuyển, báo hỏng được). Thiết bị có ổ lưu trữ phải ghi nhận tháo ổ trước khi
        ghi giảm (QĐ-03). Tài sản đang sửa chữa, đang trong phiếu điều chuyển hoặc đợt kiểm kê đang mở thì chưa thanh lý được.
      </Typography.Paragraph>
      <Form form={form} layout="vertical" requiredMark={false} onFinish={(values) => mutation.mutate(values)}>
        <Form.Item name="assetIds" label="Tài sản" rules={[{ required: true, message: 'Chọn tài sản cần thanh lý.' }]}>
          <Select
            mode="multiple"
            labelInValue
            showSearch
            filterOption={false}
            onSearch={setSearch}
            options={options}
            loading={assets.isFetching}
            placeholder="Gõ mã hoặc tên để tìm"
            notFoundContent="Không có tài sản phù hợp."
            aria-label="Tài sản"
          />
        </Form.Item>
        <Form.Item name="reason" label="Lý do thanh lý" rules={[{ required: true, whitespace: true, message: 'Nhập lý do thanh lý.' }]}>
          <Input.TextArea maxLength={1000} autoSize={{ minRows: 2, maxRows: 4 }} placeholder="Ví dụ: hỏng không sửa được, hết thời gian sử dụng" />
        </Form.Item>
      </Form>
    </Modal>
  )
}

interface DiskValues {
  serial: string
  removedBy: string
  removedOn: Dayjs
  storagePlace?: string
  handling: DiskHandling
  destroyedOn?: Dayjs | null
  destructionMinutes?: string
}

/** Ghi nhận tháo ổ lưu trữ của một tài sản (QĐ-03): serial, người tháo, ngày, nơi lưu; hủy vật lý thì có ngày hủy và số biên bản. */
export function DiskModal({ disposal, item, defaultRemover, onClose }: { disposal: Disposal; item: DisposalItem; defaultRemover: string; onClose: () => void }) {
  const [form] = Form.useForm<DiskValues>()
  const handling = Form.useWatch('handling', form) ?? item.diskHandling ?? 'Stored'
  const { mutation, errors } = useDisposalMutation<DiskValues>(
    form,
    (v) =>
      disposalApi.recordDisk(disposal.id, item.assetId, {
        serial: v.serial.trim(),
        removedBy: v.removedBy.trim(),
        removedOn: v.removedOn.format(ISO_DATE),
        storagePlace: text(v.storagePlace),
        handling: v.handling,
        destroyedOn: v.handling === 'Destroyed' && v.destroyedOn ? v.destroyedOn.format(ISO_DATE) : null,
        destructionMinutes: v.handling === 'Destroyed' ? text(v.destructionMinutes) : null,
      }),
    'Đã ghi nhận tháo ổ lưu trữ.',
    onClose,
  )
  return (
    <Modal
      open
      title={`Tháo ổ lưu trữ: ${item.assetCode}`}
      okText="Ghi nhận"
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
        initialValues={{
          serial: item.diskSerial ?? '',
          removedBy: item.diskRemovedBy ?? defaultRemover,
          removedOn: item.diskRemovedOn ? dayjs(item.diskRemovedOn) : dayjs(),
          storagePlace: item.diskStoragePlace ?? '',
          handling: item.diskHandling ?? 'Stored',
          destroyedOn: item.destroyedOn ? dayjs(item.destroyedOn) : null,
          destructionMinutes: item.destructionMinutes ?? '',
        }}
        onFinish={(values) => mutation.mutate(values)}
      >
        <Form.Item name="serial" label="Serial ổ lưu trữ" rules={[{ required: true, whitespace: true, message: 'Nhập serial ổ lưu trữ.' }]}>
          <Input maxLength={100} />
        </Form.Item>
        <Form.Item name="removedBy" label="Người tháo ổ" rules={[{ required: true, whitespace: true, message: 'Nhập người tháo ổ.' }]}>
          <Input maxLength={200} />
        </Form.Item>
        <Form.Item name="removedOn" label="Ngày tháo ổ" rules={[{ required: true, message: 'Nhập ngày tháo ổ.' }]}>
          <DatePicker format={SHOW_DATE} />
        </Form.Item>
        <Form.Item name="storagePlace" label="Nơi lưu ổ" extra="Để trống là Kho Phòng CNTT.">
          <Input maxLength={200} />
        </Form.Item>
        <Form.Item name="handling" label="Xử lý ổ">
          <Radio.Group
            aria-label="Xử lý ổ"
            options={(Object.keys(DISK_HANDLING_LABELS) as DiskHandling[]).map((h) => ({ value: h, label: DISK_HANDLING_LABELS[h] }))}
          />
        </Form.Item>
        {handling === 'Destroyed' ? (
          <>
            <Form.Item name="destroyedOn" label="Ngày hủy ổ" rules={[{ required: true, message: 'Nhập ngày hủy ổ.' }]}>
              <DatePicker format={SHOW_DATE} />
            </Form.Item>
            <Form.Item
              name="destructionMinutes"
              label="Số biên bản hủy ổ"
              rules={[{ required: true, whitespace: true, message: 'Nhập số biên bản hủy ổ.' }]}
            >
              <Input maxLength={50} />
            </Form.Item>
          </>
        ) : null}
      </Form>
    </Modal>
  )
}

/** Lãnh đạo duyệt hồ sơ theo quyết định thanh lý (số, ngày). */
export function ApproveDisposalModal({ disposal, onClose }: { disposal: Disposal; onClose: () => void }) {
  const [form] = Form.useForm<{ decisionNumber: string; decisionDate: Dayjs }>()
  const { mutation, errors } = useDisposalMutation(
    form,
    (v) => disposalApi.approve(disposal.id, v.decisionNumber.trim(), v.decisionDate.format(ISO_DATE)),
    'Đã duyệt hồ sơ thanh lý.',
    onClose,
  )
  return (
    <Modal
      open
      title={`Duyệt hồ sơ ${disposal.number}`}
      okText="Duyệt thanh lý"
      onOk={() => form.submit()}
      confirmLoading={mutation.isPending}
      onCancel={onClose}
      destroyOnHidden
    >
      <ErrorList errors={errors} />
      <Typography.Paragraph>
        {disposal.items.length} tài sản, tổng nguyên giá {formatMoney(disposal.totalCost)}.
      </Typography.Paragraph>
      <Form form={form} layout="vertical" requiredMark={false} initialValues={{ decisionDate: dayjs() }} onFinish={(values) => mutation.mutate(values)}>
        <Form.Item name="decisionNumber" label="Số quyết định" rules={[{ required: true, whitespace: true, message: 'Nhập số quyết định.' }]}>
          <Input maxLength={50} />
        </Form.Item>
        <Form.Item name="decisionDate" label="Ngày quyết định" rules={[{ required: true, message: 'Nhập ngày quyết định.' }]}>
          <DatePicker format={SHOW_DATE} />
        </Form.Item>
      </Form>
    </Modal>
  )
}

interface CompleteValues {
  method: DisposalMethod
  disposedOn: Dayjs
  recipient?: string
  proceeds?: number | null
  note?: string
}

/** Ghi kết quả thực hiện và ghi giảm: hình thức, ngày, đơn vị mua hoặc tiếp nhận, giá trị thu về, ghi chú. */
export function CompleteDisposalModal({ disposal, onClose }: { disposal: Disposal; onClose: () => void }) {
  const [form] = Form.useForm<CompleteValues>()
  const { mutation, errors } = useDisposalMutation<CompleteValues>(
    form,
    (v) =>
      disposalApi.complete(disposal.id, {
        method: v.method,
        disposedOn: v.disposedOn.format(ISO_DATE),
        recipient: text(v.recipient),
        proceeds: v.proceeds ?? null,
        note: text(v.note),
      }),
    'Đã ghi giảm: tài sản chuyển Đã thanh lý.',
    onClose,
  )
  return (
    <Modal
      open
      title={`Ghi giảm hồ sơ ${disposal.number}`}
      okText="Ghi giảm"
      onOk={() => form.submit()}
      confirmLoading={mutation.isPending}
      onCancel={onClose}
      destroyOnHidden
    >
      <ErrorList errors={errors} />
      <Typography.Paragraph type="secondary">Tài sản chuyển Đã thanh lý, phiếu bảo trì chưa làm của tài sản tự bỏ qua. Không hoàn tác được.</Typography.Paragraph>
      <Form form={form} layout="vertical" requiredMark={false} initialValues={{ disposedOn: dayjs() }} onFinish={(values) => mutation.mutate(values)}>
        <Form.Item name="method" label="Hình thức thanh lý" rules={[{ required: true, message: 'Chọn hình thức thanh lý.' }]}>
          <Select aria-label="Hình thức thanh lý" options={METHODS.map((m) => ({ value: m, label: DISPOSAL_METHOD_LABELS[m] }))} />
        </Form.Item>
        <Form.Item name="disposedOn" label="Ngày thực hiện" rules={[{ required: true, message: 'Nhập ngày thực hiện.' }]}>
          <DatePicker format={SHOW_DATE} />
        </Form.Item>
        <Form.Item name="recipient" label="Đơn vị mua, tiếp nhận">
          <Input maxLength={200} />
        </Form.Item>
        <Form.Item name="proceeds" label="Giá trị thu về (đồng)">
          <InputNumber<number>
            min={0}
            max={100_000_000_000}
            precision={0}
            style={{ width: 220 }}
            formatter={(value) => `${value ?? ''}`.replace(/\B(?=(\d{3})+(?!\d))/g, '.')}
            parser={(value) => (value ?? '').replace(/\./g, '') as unknown as number}
          />
        </Form.Item>
        <Form.Item name="note" label="Ghi chú">
          <Input.TextArea maxLength={1000} autoSize={{ minRows: 2, maxRows: 4 }} />
        </Form.Item>
      </Form>
    </Modal>
  )
}

/** Lãnh đạo không duyệt hoặc Phòng CNTT hủy hồ sơ: lý do bắt buộc; tài sản về trạng thái trước. */
export function DisposalReasonModal({ disposal, mode, onClose }: { disposal: Disposal; mode: 'reject' | 'cancel'; onClose: () => void }) {
  const [form] = Form.useForm<{ reason: string }>()
  const label = mode === 'reject' ? 'Lý do không duyệt' : 'Lý do hủy'
  const { mutation, errors } = useDisposalMutation(
    form,
    (v) => (mode === 'reject' ? disposalApi.reject(disposal.id, v.reason.trim()) : disposalApi.cancel(disposal.id, v.reason.trim())),
    mode === 'reject' ? 'Đã không duyệt hồ sơ: tài sản về trạng thái trước.' : 'Đã hủy hồ sơ: tài sản về trạng thái trước.',
    onClose,
  )
  return (
    <Modal
      open
      title={`${mode === 'reject' ? 'Không duyệt' : 'Hủy'} hồ sơ ${disposal.number}`}
      okText={mode === 'reject' ? 'Không duyệt' : 'Hủy hồ sơ'}
      okButtonProps={{ danger: true }}
      onOk={() => form.submit()}
      confirmLoading={mutation.isPending}
      onCancel={onClose}
      destroyOnHidden
    >
      <ErrorList errors={errors} />
      <Form form={form} layout="vertical" requiredMark={false} onFinish={(values) => mutation.mutate(values)}>
        <Form.Item name="reason" label={label} rules={[{ required: true, whitespace: true, message: `Nhập ${label.toLowerCase()}.` }]}>
          <Input.TextArea maxLength={1000} autoSize={{ minRows: 2, maxRows: 4 }} />
        </Form.Item>
      </Form>
    </Modal>
  )
}
