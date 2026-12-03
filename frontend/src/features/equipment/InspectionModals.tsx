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
import { ASSET_STATUS_LABELS, equipmentKeys, type AssetStatus } from '../../api/equipment'
import {
  INSPECTION_KIND_LABELS,
  INSPECTION_KINDS,
  inspectionApi,
  inspectionKeys,
  useMissingInspections,
  type InspectionKind,
  type InspectionResult,
  type InspectionScheduleItem,
} from '../../api/equipmentInspections'
import { applyFieldErrors } from './equipmentAccess'
import { WAREHOUSE_LABEL } from './EquipmentParts'
import { inspectionTerms } from './inspectionTerms'

const SHOW_DATE = 'DD/MM/YYYY'

/** Số thiết bị hiện trong ô chọn mỗi lần tìm. */
const PICKER_SIZE = 50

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
 * Thêm lịch kiểm định, bảo hiểm: cho một thiết bị (`asset`, chỉ các loại lịch `asset.kinds` mà loại thiết bị cần và thiết bị chưa
 * có), hoặc chọn loại lịch rồi chọn nhiều thiết bị cùng chu kỳ, hạn (ví dụ mọi máy X-quang cùng kỳ kiểm định, các xe cùng kỳ bảo
 * hiểm). Quyết định 82: ô chọn chỉ có thiết bị thuộc loại đã ghi cần lịch đó (Danh mục và tham số) mà chưa có lịch này. Hạn tiếp
 * theo là ngày hết hiệu lực trên giấy chứng nhận hoặc tem đang có.
 */
export function AddInspectionModal({
  asset,
  kind: initialKind,
  onClose,
}: {
  asset?: { id: string; label: string; kinds: InspectionKind[] }
  kind?: InspectionKind
  onClose: () => void
}) {
  const [form] = Form.useForm<AddValues>()
  const kinds = asset ? INSPECTION_KINDS.filter((k) => asset.kinds.includes(k)) : INSPECTION_KINDS
  const kind: InspectionKind = Form.useWatch('kind', form) ?? initialKind ?? kinds[0] ?? 'Verification'
  const terms = inspectionTerms(kind)
  const kindName = INSPECTION_KIND_LABELS[kind].toLowerCase()
  const [search, setSearch] = useState('')
  const assets = useMissingInspections({ search: search.trim() || undefined, kind, page: 1, pageSize: PICKER_SIZE }, asset === undefined)
  const options = (assets.data?.items ?? []).map((a) => ({
    value: a.assetId,
    label: `${a.assetCode} · ${a.assetName} (${a.departmentName ?? WAREHOUSE_LABEL})`,
  }))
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
    (result) => `Đã thêm ${result.created} lịch ${INSPECTION_KIND_LABELS[kind].toLowerCase()}.`,
    onClose,
  )
  return (
    <Modal
      open
      title="Thêm lịch kiểm định, bảo hiểm"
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
        initialValues={{ kind: initialKind ?? kinds[0] ?? 'Verification', intervalMonths: 12 }}
        // Đổi loại lịch thì danh sách thiết bị cần lịch đó đổi theo: bỏ các thiết bị đã chọn.
        onValuesChange={(changed: Partial<AddValues>) => {
          if ('kind' in changed && !asset) {
            form.setFieldValue('assetIds', undefined)
          }
        }}
        onFinish={(values) => mutation.mutate(values)}
      >
        {asset ? (
          <Typography.Paragraph>
            Thiết bị: <Typography.Text strong>{asset.label}</Typography.Text>
          </Typography.Paragraph>
        ) : null}
        <Form.Item
          name="kind"
          label="Loại"
          extra={
            terms.insurance
              ? 'Bảo hiểm bắt buộc: trách nhiệm dân sự của chủ xe máy, xe ô tô. Bảo hiểm tự nguyện: vật chất xe, tai nạn người ngồi trên xe…'
              : undefined
          }
        >
          {/* Năm loại: nút chọn thường (tự xuống dòng) thay cho kiểu nút bấm liền nhau. */}
          <Radio.Group options={kinds.map((k) => ({ value: k, label: INSPECTION_KIND_LABELS[k] }))} />
        </Form.Item>
        {asset ? null : (
          <Form.Item
            name="assetIds"
            label="Thiết bị"
            extra={`Chỉ có thiết bị thuộc loại đã ghi cần ${kindName} (Danh mục và tham số) mà chưa có lịch này. Chọn được nhiều thiết bị cùng chu kỳ và hạn.`}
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
              notFoundContent={`Không có thiết bị nào cần ${kindName} mà chưa có lịch.`}
              aria-label="Thiết bị"
            />
          </Form.Item>
        )}
        <Form.Item name="intervalMonths" label={terms.interval} extra={terms.intervalHint} rules={[{ required: true, message: 'Nhập chu kỳ.' }]}>
          <InputNumber min={1} max={120} precision={0} />
        </Form.Item>
        <Form.Item name="dueDate" label={terms.due} extra={terms.dueHint} rules={[{ required: true, message: `Chọn ${terms.due.toLowerCase()}.` }]}>
          <DatePicker format={SHOW_DATE} />
        </Form.Item>
        <Form.Item name="note" label="Ghi chú">
          <Input.TextArea
            maxLength={500}
            autoSize={{ minRows: 1, maxRows: 3 }}
            placeholder={terms.insurance ? 'Ví dụ: biển số xe, nơi mua bảo hiểm' : 'Ví dụ: kiểm định tại chỗ, liên hệ trung tâm trước 2 tuần'}
          />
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
  const terms = inspectionTerms(schedule.kind)
  const kindLabel = INSPECTION_KIND_LABELS[schedule.kind].toLowerCase()
  const { mutation, errors } = useInspectionMutation<EditValues, unknown>(
    form,
    (v) =>
      inspectionApi.update(schedule.id, {
        intervalMonths: v.intervalMonths,
        dueDate: v.dueDate.format('YYYY-MM-DD'),
        isActive: v.isActive,
        note: v.note?.trim() || null,
      }),
    () => `Đã lưu lịch ${kindLabel}.`,
    onClose,
  )
  const removal = useInspectionMutation<EditValues, unknown>(form, () => inspectionApi.remove(schedule.id), () => `Đã xóa lịch ${kindLabel}.`, onClose)
  return (
    <Modal
      open
      title={`Sửa lịch ${kindLabel}`}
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
        <Form.Item name="intervalMonths" label={terms.interval} rules={[{ required: true, message: 'Nhập chu kỳ.' }]}>
          <InputNumber min={1} max={120} precision={0} />
        </Form.Item>
        <Form.Item name="dueDate" label={terms.due} rules={[{ required: true, message: `Chọn ${terms.due.toLowerCase()}.` }]}>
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
 * thực hiện, số giấy chứng nhận/tem. Không đạt: mặc định chuyển thiết bị sang Hỏng để khoa ngừng sử dụng. Bảo hiểm xe (quyết định
 * 77): ghi gia hạn theo giấy chứng nhận bảo hiểm (ngày cấp, hiệu lực đến, công ty, số giấy), không có Đạt/Không đạt; mua gia hạn
 * trước khi hết hạn thì hiệu lực gợi ý nối tiếp hạn cũ.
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
  const terms = inspectionTerms(schedule.kind)
  const watched: InspectionResult = Form.useWatch('result', form) ?? 'Pass'
  const result: InspectionResult = terms.insurance ? 'Pass' : watched
  const today = dayjs().startOf('day')
  // Gợi ý hiệu lực: ngày ghi cộng chu kỳ; bảo hiểm mua gia hạn trước khi hết hạn thì nối tiếp hạn cũ.
  const suggest = (performedOn: Dayjs) =>
    (terms.insurance && dayjs(schedule.dueDate).isAfter(performedOn, 'day') ? dayjs(schedule.dueDate) : performedOn).add(schedule.intervalMonths, 'month')
  const { mutation, errors } = useInspectionMutation<RecordValues, unknown>(
    form,
    (v) => {
      const outcome: InspectionResult = terms.insurance ? 'Pass' : v.result
      return inspectionApi.record(schedule.id, {
        performedOn: v.performedOn.format('YYYY-MM-DD'),
        result: outcome,
        validUntil: outcome === 'Pass' && v.validUntil ? v.validUntil.format('YYYY-MM-DD') : null,
        organization: v.organization.trim(),
        certificateNumber: v.certificateNumber?.trim() || null,
        note: v.note?.trim() || null,
        markBroken: outcome === 'Fail' && v.markBroken,
      })
    },
    () => terms.recorded,
    onClose,
  )
  // Thiết bị đang sửa, chờ thanh lý thì giữ trạng thái (máy chủ cũng chỉ chuyển Hỏng thiết bị đang sử dụng hoặc trong kho).
  const canMarkBroken = assetStatus === 'InUse' || assetStatus === 'InStock'
  return (
    <Modal
      open
      title={`${terms.record} ${INSPECTION_KIND_LABELS[schedule.kind].toLowerCase()}`}
      okText={terms.record}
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
        initialValues={{ performedOn: today, result: 'Pass', validUntil: suggest(today), markBroken: canMarkBroken }}
        // Đổi ngày kiểm định (ngày cấp) thì gợi ý lại hiệu lực khi người dùng chưa tự sửa ô hiệu lực.
        onValuesChange={(changed: Partial<RecordValues>) => {
          if (changed.performedOn && !form.isFieldTouched('validUntil')) {
            form.setFieldValue('validUntil', suggest(changed.performedOn))
          }
        }}
        onFinish={(values) => mutation.mutate(values)}
      >
        <Form.Item name="performedOn" label={terms.performedOn} rules={[{ required: true, message: `Chọn ${terms.performedOn.toLowerCase()}.` }]}>
          <DatePicker format={SHOW_DATE} disabledDate={(d) => d.isAfter(today, 'day')} />
        </Form.Item>
        {terms.insurance ? null : (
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
        )}
        {result === 'Pass' ? (
          <Form.Item
            name="validUntil"
            label="Hiệu lực đến"
            extra={
              terms.insurance
                ? 'Theo giấy chứng nhận bảo hiểm; là hạn bảo hiểm tiếp theo (mua gia hạn sớm thì gợi ý nối tiếp hạn cũ).'
                : 'Theo giấy chứng nhận; là hạn kiểm định tiếp theo.'
            }
            rules={[{ required: true, message: 'Chọn ngày hiệu lực đến.' }]}
          >
            <DatePicker format={SHOW_DATE} />
          </Form.Item>
        ) : (
          <Form.Item name="markBroken" valuePropName="checked" extra={canMarkBroken ? undefined : `Thiết bị đang ${ASSET_STATUS_LABELS[assetStatus].toLowerCase()}: giữ nguyên trạng thái.`}>
            <Checkbox disabled={!canMarkBroken}>Chuyển thiết bị sang Hỏng (khoa ngừng sử dụng đến khi sửa và kiểm định lại)</Checkbox>
          </Form.Item>
        )}
        <Form.Item
          name="organization"
          label={terms.organization}
          rules={[{ required: true, whitespace: true, message: `Nhập ${terms.organization.toLowerCase()}.` }]}
        >
          <Input maxLength={200} placeholder={terms.organizationPlaceholder} />
        </Form.Item>
        <Form.Item name="certificateNumber" label={terms.certificate}>
          <Input maxLength={100} />
        </Form.Item>
        <Form.Item name="note" label="Ghi chú">
          <Input.TextArea maxLength={1000} autoSize={{ minRows: 1, maxRows: 4 }} placeholder={result === 'Fail' ? 'Nội dung không đạt' : undefined} />
        </Form.Item>
      </Form>
    </Modal>
  )
}
