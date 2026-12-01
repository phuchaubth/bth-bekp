import { useMutation, useQueryClient } from '@tanstack/react-query'
import {
  Alert,
  App,
  Button,
  Checkbox,
  DatePicker,
  Form,
  Input,
  InputNumber,
  Modal,
  Popconfirm,
  Radio,
  Select,
  Switch,
  Typography,
  type FormInstance,
} from 'antd'
import dayjs, { type Dayjs } from 'dayjs'
import { useState, type ReactNode } from 'react'
import { ASSET_STATUS_LABELS, equipmentKeys, useAssets, type AssetStatus } from '../../api/equipment'
import {
  INSPECTION_KIND_LABELS,
  INSPECTION_KINDS,
  inspectionApi,
  inspectionKeys,
  type InspectionKind,
  type InspectionResult,
  type InspectionScheduleItem,
} from '../../api/equipmentInspections'
import { applyFieldErrors } from './equipmentAccess'
import { WAREHOUSE_LABEL } from './EquipmentParts'

const SHOW_DATE = 'DD/MM/YYYY'
const KIND_OPTIONS = INSPECTION_KINDS.map((k) => ({ value: k, label: INSPECTION_KIND_LABELS[k] }))

function ErrorList({ errors }: { errors: string[] }) {
  return errors.length > 0 ? <Alert type="error" showIcon title={errors.join(' ')} style={{ marginBottom: 16 }} /> : null
}

/** Lưu thành công thì tải lại mọi dữ liệu kiểm định và hồ sơ tài sản (lý lịch có sự kiện mới, trạng thái có thể đổi). */
function useInspectionMutation<TValues, TResult>(
  form: FormInstance<TValues>,
  run: (values: TValues) => Promise<TResult>,
  success: (result: TResult) => string,
  onDone: () => void,
) {
  const queryClient = useQueryClient()
  const { message } = App.useApp()
  const [errors, setErrors] = useState<string[]>([])
  const mutation = useMutation({
    mutationFn: run,
    onMutate: () => setErrors([]),
    onSuccess: (result) => {
      void queryClient.invalidateQueries({ queryKey: inspectionKeys.all })
      void queryClient.invalidateQueries({ queryKey: equipmentKeys.assets })
      void message.success(success(result))
      onDone()
    },
    onError: (error) => setErrors(applyFieldErrors(form, error)),
  })
  return { mutation, errors }
}

interface AddValues {
  assetIds?: { value: string; label: ReactNode }[]
  kind: InspectionKind
  intervalMonths: number
  dueDate: Dayjs
  note?: string
}

/**
 * Thêm lịch kiểm định: cho thiết bị đang xem (<paramref name="asset"/>), hoặc chọn nhiều thiết bị cùng loại kiểm định, chu kỳ, hạn
 * (ví dụ mọi máy X-quang cùng kỳ). Hạn tiếp theo là ngày hết hiệu lực trên giấy chứng nhận hoặc tem đang có.
 */
export function AddInspectionModal({ asset, onClose }: { asset?: { id: string; label: string }; onClose: () => void }) {
  const [form] = Form.useForm<AddValues>()
  const [search, setSearch] = useState('')
  const assets = useAssets({ search: search.trim() || undefined, page: 1, pageSize: 50 }, asset === undefined)
  const options = (assets.data?.items ?? [])
    .filter((a) => a.status !== 'Disposed')
    .map((a) => ({ value: a.id, label: `${a.code} · ${a.name} (${a.departmentName ?? WAREHOUSE_LABEL})` }))
  const { mutation, errors } = useInspectionMutation<AddValues, { created: number }>(
    form,
    (v) =>
      inspectionApi.create({
        assetIds: asset ? [asset.id] : (v.assetIds ?? []).map((a) => a.value),
        kind: v.kind,
        intervalMonths: v.intervalMonths,
        dueDate: v.dueDate.format('YYYY-MM-DD'),
        note: v.note?.trim() || null,
      }),
    (result) => `Đã thêm ${result.created} lịch kiểm định.`,
    onClose,
  )
  return (
    <Modal
      open
      title="Thêm lịch kiểm định"
      okText="Thêm lịch"
      width={600}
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
        initialValues={{ kind: 'Verification', intervalMonths: 12 }}
        onFinish={(values) => mutation.mutate(values)}
      >
        {asset ? (
          <Typography.Paragraph>
            Thiết bị: <Typography.Text strong>{asset.label}</Typography.Text>
          </Typography.Paragraph>
        ) : (
          <Form.Item
            name="assetIds"
            label="Thiết bị"
            extra="Chọn được nhiều thiết bị cùng loại kiểm định, chu kỳ và hạn."
            rules={[{ required: true, message: 'Chọn thiết bị.' }]}
          >
            <Select
              mode="multiple"
              labelInValue
              showSearch
              filterOption={false}
              onSearch={setSearch}
              options={options}
              loading={assets.isFetching}
              placeholder="Gõ mã, tên hoặc serial để tìm"
              notFoundContent="Không có thiết bị phù hợp."
              aria-label="Thiết bị"
            />
          </Form.Item>
        )}
        <Form.Item name="kind" label="Loại">
          <Radio.Group options={KIND_OPTIONS} optionType="button" buttonStyle="solid" />
        </Form.Item>
        <Form.Item
          name="intervalMonths"
          label="Chu kỳ (tháng)"
          extra="Theo quy định của loại thiết bị; dùng để gợi ý ngày hiệu lực khi ghi kết quả."
          rules={[{ required: true, message: 'Nhập chu kỳ.' }]}
        >
          <InputNumber min={1} max={120} precision={0} />
        </Form.Item>
        <Form.Item
          name="dueDate"
          label="Hạn kiểm định tiếp theo"
          extra="Ngày hết hiệu lực ghi trên giấy chứng nhận hoặc tem đang có (thiết bị mới: ngày phải kiểm định lần đầu)."
          rules={[{ required: true, message: 'Chọn hạn kiểm định.' }]}
        >
          <DatePicker format={SHOW_DATE} />
        </Form.Item>
        <Form.Item name="note" label="Ghi chú">
          <Input.TextArea maxLength={500} autoSize={{ minRows: 1, maxRows: 3 }} placeholder="Ví dụ: kiểm định tại chỗ, liên hệ trung tâm trước 2 tuần" />
        </Form.Item>
      </Form>
    </Modal>
  )
}

interface EditValues {
  intervalMonths: number
  dueDate: Dayjs
  isActive: boolean
  note?: string
}

/** Sửa chu kỳ, hạn, ghi chú; tạm ngưng theo dõi (thiết bị niêm cất…); xóa lịch lập nhầm khi chưa có kết quả. */
export function EditInspectionModal({ schedule, assetLabel, onClose }: { schedule: InspectionScheduleItem; assetLabel: string; onClose: () => void }) {
  const [form] = Form.useForm<EditValues>()
  const { mutation, errors } = useInspectionMutation<EditValues, unknown>(
    form,
    (v) =>
      inspectionApi.update(schedule.id, {
        intervalMonths: v.intervalMonths,
        dueDate: v.dueDate.format('YYYY-MM-DD'),
        isActive: v.isActive,
        note: v.note?.trim() || null,
      }),
    () => 'Đã lưu lịch kiểm định.',
    onClose,
  )
  const removal = useInspectionMutation<EditValues, unknown>(form, () => inspectionApi.remove(schedule.id), () => 'Đã xóa lịch kiểm định.', onClose)
  return (
    <Modal
      open
      title={`Sửa lịch ${INSPECTION_KIND_LABELS[schedule.kind].toLowerCase()}`}
      okText="Lưu"
      onOk={() => form.submit()}
      confirmLoading={mutation.isPending}
      onCancel={onClose}
      destroyOnHidden
      footer={(_, { OkBtn, CancelBtn }) => (
        <>
          {schedule.hasRecords ? null : (
            <Popconfirm
              title="Xóa lịch lập nhầm?"
              description="Lịch chưa có kết quả nào; xóa thì ghi vào lý lịch thiết bị."
              okText="Xóa"
              cancelText="Không"
              onConfirm={() => removal.mutation.mutate({} as EditValues)}
            >
              <Button danger loading={removal.mutation.isPending} style={{ float: 'left' }}>
                Xóa lịch
              </Button>
            </Popconfirm>
          )}
          <CancelBtn />
          <OkBtn />
        </>
      )}
    >
      <ErrorList errors={[...errors, ...removal.errors]} />
      <Typography.Paragraph type="secondary">{assetLabel}</Typography.Paragraph>
      <Form
        form={form}
        layout="vertical"
        requiredMark={false}
        initialValues={{ intervalMonths: schedule.intervalMonths, dueDate: dayjs(schedule.dueDate), isActive: schedule.isActive, note: schedule.note ?? '' }}
        onFinish={(values) => mutation.mutate(values)}
      >
        <Form.Item name="intervalMonths" label="Chu kỳ (tháng)" rules={[{ required: true, message: 'Nhập chu kỳ.' }]}>
          <InputNumber min={1} max={120} precision={0} />
        </Form.Item>
        <Form.Item name="dueDate" label="Hạn kiểm định tiếp theo" rules={[{ required: true, message: 'Chọn hạn kiểm định.' }]}>
          <DatePicker format={SHOW_DATE} />
        </Form.Item>
        <Form.Item name="isActive" label="Đang theo dõi" valuePropName="checked" extra="Tắt: tạm ngưng nhắc (thiết bị niêm cất, chờ thanh lý…).">
          <Switch />
        </Form.Item>
        <Form.Item name="note" label="Ghi chú">
          <Input.TextArea maxLength={500} autoSize={{ minRows: 1, maxRows: 3 }} />
        </Form.Item>
      </Form>
    </Modal>
  )
}

interface RecordValues {
  performedOn: Dayjs
  result: InspectionResult
  validUntil?: Dayjs | null
  organization: string
  certificateNumber?: string
  note?: string
  markBroken: boolean
}

/**
 * Ghi kết quả một lần kiểm định theo giấy chứng nhận: ngày, Đạt/Không đạt, hiệu lực đến (gợi ý ngày kiểm định cộng chu kỳ), đơn vị
 * thực hiện, số giấy chứng nhận/tem. Không đạt: mặc định chuyển thiết bị sang Hỏng để khoa ngừng sử dụng.
 */
export function RecordInspectionModal({
  schedule,
  assetLabel,
  assetStatus,
  onClose,
}: {
  schedule: InspectionScheduleItem
  assetLabel: string
  assetStatus: AssetStatus
  onClose: () => void
}) {
  const [form] = Form.useForm<RecordValues>()
  const result = Form.useWatch('result', form) ?? 'Pass'
  const today = dayjs().startOf('day')
  const { mutation, errors } = useInspectionMutation<RecordValues, unknown>(
    form,
    (v) =>
      inspectionApi.record(schedule.id, {
        performedOn: v.performedOn.format('YYYY-MM-DD'),
        result: v.result,
        validUntil: v.result === 'Pass' && v.validUntil ? v.validUntil.format('YYYY-MM-DD') : null,
        organization: v.organization.trim(),
        certificateNumber: v.certificateNumber?.trim() || null,
        note: v.note?.trim() || null,
        markBroken: v.result === 'Fail' && v.markBroken,
      }),
    () => 'Đã ghi kết quả kiểm định.',
    onClose,
  )
  // Thiết bị đang sửa, chờ thanh lý thì giữ trạng thái (máy chủ cũng chỉ chuyển Hỏng thiết bị đang sử dụng hoặc trong kho).
  const canMarkBroken = assetStatus === 'InUse' || assetStatus === 'InStock'
  return (
    <Modal
      open
      title={`Ghi kết quả ${INSPECTION_KIND_LABELS[schedule.kind].toLowerCase()}`}
      okText="Ghi kết quả"
      width={560}
      onOk={() => form.submit()}
      confirmLoading={mutation.isPending}
      onCancel={onClose}
      destroyOnHidden
    >
      <ErrorList errors={errors} />
      <Typography.Paragraph type="secondary">{assetLabel}</Typography.Paragraph>
      <Form
        form={form}
        layout="vertical"
        requiredMark={false}
        initialValues={{ performedOn: today, result: 'Pass', validUntil: today.add(schedule.intervalMonths, 'month'), markBroken: canMarkBroken }}
        // Đổi ngày kiểm định thì gợi ý lại hiệu lực (ngày kiểm định cộng chu kỳ) khi người dùng chưa tự sửa ô hiệu lực.
        onValuesChange={(changed: Partial<RecordValues>) => {
          if (changed.performedOn && !form.isFieldTouched('validUntil')) {
            form.setFieldValue('validUntil', changed.performedOn.add(schedule.intervalMonths, 'month'))
          }
        }}
        onFinish={(values) => mutation.mutate(values)}
      >
        <Form.Item name="performedOn" label="Ngày kiểm định" rules={[{ required: true, message: 'Chọn ngày kiểm định.' }]}>
          <DatePicker format={SHOW_DATE} disabledDate={(d) => d.isAfter(today, 'day')} />
        </Form.Item>
        <Form.Item name="result" label="Kết quả">
          <Radio.Group
            options={[
              { value: 'Pass', label: 'Đạt' },
              { value: 'Fail', label: 'Không đạt' },
            ]}
            optionType="button"
            buttonStyle="solid"
          />
        </Form.Item>
        {result === 'Pass' ? (
          <Form.Item
            name="validUntil"
            label="Hiệu lực đến"
            extra="Theo giấy chứng nhận; là hạn kiểm định tiếp theo."
            rules={[{ required: true, message: 'Chọn ngày hiệu lực đến.' }]}
          >
            <DatePicker format={SHOW_DATE} />
          </Form.Item>
        ) : (
          <Form.Item name="markBroken" valuePropName="checked" extra={canMarkBroken ? undefined : `Thiết bị đang ${ASSET_STATUS_LABELS[assetStatus].toLowerCase()}: giữ nguyên trạng thái.`}>
            <Checkbox disabled={!canMarkBroken}>Chuyển thiết bị sang Hỏng (khoa ngừng sử dụng đến khi sửa và kiểm định lại)</Checkbox>
          </Form.Item>
        )}
        <Form.Item name="organization" label="Đơn vị thực hiện" rules={[{ required: true, whitespace: true, message: 'Nhập đơn vị thực hiện.' }]}>
          <Input maxLength={200} placeholder="Tên tổ chức kiểm định, hiệu chuẩn" />
        </Form.Item>
        <Form.Item name="certificateNumber" label="Số giấy chứng nhận / tem">
          <Input maxLength={100} />
        </Form.Item>
        <Form.Item name="note" label="Ghi chú">
          <Input.TextArea maxLength={1000} autoSize={{ minRows: 1, maxRows: 4 }} placeholder={result === 'Fail' ? 'Nội dung không đạt' : undefined} />
        </Form.Item>
      </Form>
    </Modal>
  )
}
