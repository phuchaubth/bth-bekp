import { useMutation } from '@tanstack/react-query'
import { Alert, App, DatePicker, Form, Input, Modal, Select, Typography, type FormInstance } from 'antd'
import type { Dayjs } from 'dayjs'
import { useState, type ReactNode } from 'react'
import { useNavigate } from 'react-router'
import { useDepartments } from '../../api/admin'
import { accountDepartments } from '../../api/auth'
import { ASSET_STATUS_LABELS, formatMoney, useAssets } from '../../api/equipment'
import { TRANSFER_STEP_LABELS, transferApi, type Transfer } from '../../api/equipmentTransfers'
import { useAuth } from '../../auth/authContext'
import { applyFieldErrors, useEquipmentAccess } from './equipmentAccess'
import { WAREHOUSE_LABEL } from './EquipmentParts'
import { useTransferSaved } from './transferMutations'

/** Giá trị ô chọn nơi đi, nơi đến khi là kho Phòng CNTT. */
const WAREHOUSE = 'kho'
const SHOW_DATE = 'DD/MM/YYYY'
const text = (value: string | null | undefined) => (value?.trim() ? value.trim() : null)

function ErrorList({ errors }: { errors: string[] }) {
  return errors.length > 0 ? <Alert type="error" showIcon title={errors.join(' ')} style={{ marginBottom: 16 }} /> : null
}

function useTransferMutation<T>(form: FormInstance<T>, run: (values: T) => Promise<Transfer>, success: string, onDone: (saved: Transfer) => void) {
  const [errors, setErrors] = useState<string[]>([])
  const saved = useTransferSaved()
  const { message } = App.useApp()
  const mutation = useMutation({
    mutationFn: run,
    onMutate: () => setErrors([]),
    onSuccess: (transfer) => {
      saved(transfer)
      void message.success(success)
      onDone(transfer)
    },
    onError: (error) => setErrors(applyFieldErrors(form, error)),
  })
  return { mutation, errors }
}

interface CreateValues {
  source: string
  assetIds: { value: string; label: ReactNode }[]
  toDepartmentId: string
  toLocation?: string
  receiverName?: string
  reason: string
  expectedDate?: Dayjs | null
}

/**
 * Lập phiếu điều chuyển: chọn nơi đi (Phòng CNTT: mọi khoa và kho; trưởng khoa: khoa mình), các tài sản ở nơi đó (tìm theo mã, tên),
 * nơi đến, vị trí mới, người nhận, lý do, ngày dự kiến. Lập xong mở phiếu.
 */
export function CreateTransferModal({ onClose }: { onClose: () => void }) {
  const [form] = Form.useForm<CreateValues>()
  const access = useEquipmentAccess()
  const { user } = useAuth()
  const navigate = useNavigate()
  const departments = useDepartments(false)
  const [search, setSearch] = useState('')
  const source = Form.useWatch('source', form)
  const assets = useAssets(
    {
      search: search.trim() || undefined,
      departmentId: source && source !== WAREHOUSE ? source : undefined,
      warehouse: source === WAREHOUSE ? true : undefined,
      page: 1,
      pageSize: 50,
    },
    Boolean(source),
  )
  const active = (departments.data ?? []).map((d) => ({ value: d.id, label: d.name }))
  const own = new Set(accountDepartments(user).map((d) => d.id))
  const sources = access.manage ? [{ value: WAREHOUSE, label: WAREHOUSE_LABEL }, ...active] : active.filter((d) => own.has(d.value))
  const destinations = [{ value: WAREHOUSE, label: WAREHOUSE_LABEL }, ...active].filter((d) => d.value !== source)
  const options = (assets.data?.items ?? [])
    .filter((a) => a.status !== 'Disposed')
    .map((a) => ({
      value: a.id,
      label: `${a.code} · ${a.name}${a.status === 'InUse' || a.status === 'InStock' ? '' : ` (${ASSET_STATUS_LABELS[a.status].toLowerCase()})`}`,
      disabled: a.status === 'PendingDisposal',
    }))

  const { mutation, errors } = useTransferMutation<CreateValues>(
    form,
    (v) =>
      transferApi.create({
        assetIds: v.assetIds.map((a) => a.value),
        toDepartmentId: v.toDepartmentId === WAREHOUSE ? null : v.toDepartmentId,
        toWarehouse: v.toDepartmentId === WAREHOUSE,
        toLocation: text(v.toLocation),
        receiverName: text(v.receiverName),
        reason: v.reason.trim(),
        expectedDate: v.expectedDate ? v.expectedDate.format('YYYY-MM-DD') : null,
      }),
    'Đã lập phiếu điều chuyển.',
    (saved) => {
      onClose()
      void navigate(`/thiet-bi/dieu-chuyen/${saved.id}`)
    },
  )

  return (
    <Modal
      open
      title="Lập phiếu điều chuyển"
      okText="Lập phiếu"
      width={640}
      onOk={() => form.submit()}
      confirmLoading={mutation.isPending}
      onCancel={onClose}
      destroyOnHidden
    >
      <ErrorList errors={errors} />
      <Typography.Paragraph type="secondary">
        Các tài sản trong một phiếu phải cùng nơi đi. Phiếu duyệt lần lượt: trưởng khoa đi (khi tài sản ở khoa và người lập không phải
        trưởng khoa đó), phòng quản lý thiết bị, lãnh đạo (khi tổng nguyên giá từ ngưỡng tham số). Người lập không tự duyệt.
      </Typography.Paragraph>
      <Form
        form={form}
        layout="vertical"
        requiredMark={false}
        onFinish={(values) => mutation.mutate(values)}
        onValuesChange={(changed: Partial<CreateValues>) => {
          if ('source' in changed) {
            form.setFieldsValue({ assetIds: [] })
            setSearch('')
          }
        }}
      >
        <Form.Item name="source" label="Nơi đi" rules={[{ required: true, message: 'Chọn nơi đi.' }]}>
          <Select showSearch optionFilterProp="label" options={sources} placeholder="Khoa hoặc kho đang giữ tài sản" aria-label="Nơi đi" />
        </Form.Item>
        <Form.Item name="assetIds" label="Tài sản" rules={[{ required: true, message: 'Chọn tài sản cần điều chuyển.' }]}>
          <Select
            mode="multiple"
            labelInValue
            showSearch
            filterOption={false}
            onSearch={setSearch}
            options={options}
            loading={assets.isFetching}
            disabled={!source}
            placeholder={source ? 'Gõ mã hoặc tên để tìm' : 'Chọn nơi đi trước'}
            notFoundContent={source ? 'Không có tài sản phù hợp.' : null}
            aria-label="Tài sản"
          />
        </Form.Item>
        <Form.Item name="toDepartmentId" label="Nơi đến" rules={[{ required: true, message: 'Chọn khoa nhận (hoặc kho thiết bị).' }]}>
          <Select showSearch optionFilterProp="label" options={destinations} placeholder="Khoa nhận hoặc kho thiết bị" aria-label="Nơi đến" />
        </Form.Item>
        <Form.Item name="toLocation" label="Vị trí mới" extra="Phòng, quầy đặt máy ở nơi đến; để trống thì xóa vị trí cũ khi bàn giao.">
          <Input maxLength={200} />
        </Form.Item>
        <Form.Item name="receiverName" label="Người nhận" extra="Ghi làm người sử dụng của tài sản khi bàn giao.">
          <Input maxLength={100} />
        </Form.Item>
        <Form.Item name="reason" label="Lý do điều chuyển" rules={[{ required: true, whitespace: true, message: 'Nhập lý do điều chuyển.' }]}>
          <Input.TextArea maxLength={1000} autoSize={{ minRows: 2, maxRows: 4 }} />
        </Form.Item>
        <Form.Item name="expectedDate" label="Ngày dự kiến bàn giao">
          <DatePicker format={SHOW_DATE} />
        </Form.Item>
      </Form>
    </Modal>
  )
}

/** Duyệt cấp đang chờ (ý kiến không bắt buộc), từ chối (lý do bắt buộc, kết thúc phiếu) hoặc hủy phiếu (lý do bắt buộc). */
export function DecideTransferModal({ transfer, mode, onClose }: { transfer: Transfer; mode: 'approve' | 'reject' | 'cancel'; onClose: () => void }) {
  const [form] = Form.useForm<{ comment?: string; reason?: string }>()
  const step = transfer.currentStep ? TRANSFER_STEP_LABELS[transfer.currentStep] : ''
  const config = {
    approve: {
      title: `Duyệt phiếu ${transfer.number}`,
      ok: `Duyệt (cấp ${step})`,
      success: 'Đã duyệt phiếu.',
      run: (v: { comment?: string }) => transferApi.approve(transfer.id, text(v.comment)),
    },
    reject: {
      title: `Từ chối phiếu ${transfer.number}`,
      ok: 'Từ chối',
      success: 'Đã từ chối phiếu.',
      run: (v: { reason?: string }) => transferApi.reject(transfer.id, (v.reason ?? '').trim()),
    },
    cancel: {
      title: `Hủy phiếu ${transfer.number}`,
      ok: 'Hủy phiếu',
      success: 'Đã hủy phiếu.',
      run: (v: { reason?: string }) => transferApi.cancel(transfer.id, (v.reason ?? '').trim()),
    },
  }[mode]
  const { mutation, errors } = useTransferMutation(form, config.run, config.success, onClose)
  const reasonLabel = mode === 'reject' ? 'Lý do từ chối' : 'Lý do hủy'
  return (
    <Modal
      open
      title={config.title}
      okText={config.ok}
      okButtonProps={{ danger: mode !== 'approve' }}
      onOk={() => form.submit()}
      confirmLoading={mutation.isPending}
      onCancel={onClose}
      destroyOnHidden
    >
      <ErrorList errors={errors} />
      {mode === 'approve' ? (
        <Typography.Paragraph>
          {transfer.items.length} tài sản, tổng nguyên giá {formatMoney(transfer.totalCost)}, từ {transfer.fromName} sang {transfer.toName}.
        </Typography.Paragraph>
      ) : null}
      {mode === 'reject' ? <Typography.Paragraph type="secondary">Từ chối là kết thúc phiếu; tài sản giữ nguyên nơi đang dùng.</Typography.Paragraph> : null}
      <Form form={form} layout="vertical" requiredMark={false} onFinish={(values) => mutation.mutate(values)}>
        {mode === 'approve' ? (
          <Form.Item name="comment" label="Ý kiến">
            <Input.TextArea maxLength={1000} autoSize={{ minRows: 2, maxRows: 4 }} />
          </Form.Item>
        ) : (
          <Form.Item name="reason" label={reasonLabel} rules={[{ required: true, whitespace: true, message: `Nhập ${reasonLabel.toLowerCase()}.` }]}>
            <Input.TextArea maxLength={1000} autoSize={{ minRows: 2, maxRows: 4 }} />
          </Form.Item>
        )}
      </Form>
    </Modal>
  )
}

/** Bàn giao phiếu đã duyệt đủ: tình trạng từng tài sản lúc giao (không bắt buộc), ghi chú; tài sản chuyển sang nơi đến. */
export function CompleteTransferModal({ transfer, onClose }: { transfer: Transfer; onClose: () => void }) {
  const [form] = Form.useForm<{ conditions?: Record<string, string | undefined>; note?: string }>()
  const { mutation, errors } = useTransferMutation(
    form,
    (v) =>
      transferApi.complete(transfer.id, {
        items: transfer.items.map((i) => ({ assetId: i.assetId, condition: text(v.conditions?.[i.assetId]) })),
        note: text(v.note),
      }),
    'Đã bàn giao: tài sản đã chuyển sang nơi đến.',
    onClose,
  )
  return (
    <Modal
      open
      title={`Bàn giao phiếu ${transfer.number}`}
      okText="Xác nhận bàn giao"
      width={640}
      onOk={() => form.submit()}
      confirmLoading={mutation.isPending}
      onCancel={onClose}
      destroyOnHidden
    >
      <ErrorList errors={errors} />
      <Typography.Paragraph>
        Tài sản chuyển từ {transfer.fromName} sang {transfer.toName}
        {transfer.toLocation ? `, vị trí ${transfer.toLocation}` : ''}
        {transfer.receiverName ? `, người nhận ${transfer.receiverName}` : ''}. Hai bên ký biên bản giấy sau khi in.
      </Typography.Paragraph>
      <Form form={form} layout="vertical" requiredMark={false} onFinish={(values) => mutation.mutate(values)}>
        {transfer.items.map((i) => (
          <Form.Item key={i.assetId} name={['conditions', i.assetId]} label={`${i.assetCode} · ${i.assetName}`}>
            <Input maxLength={500} placeholder="Tình trạng khi giao, ví dụ: tốt, đủ phụ kiện" aria-label={`Tình trạng ${i.assetCode}`} />
          </Form.Item>
        ))}
        <Form.Item name="note" label="Ghi chú bàn giao">
          <Input.TextArea maxLength={1000} autoSize={{ minRows: 2, maxRows: 4 }} />
        </Form.Item>
      </Form>
    </Modal>
  )
}
