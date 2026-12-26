import { DesktopOutlined } from '@ant-design/icons'
import { useMutation, useQueryClient } from '@tanstack/react-query'
import { Alert, App, Button, Col, Collapse, DatePicker, Flex, Form, Input, InputNumber, Modal, Row, Select, Typography } from 'antd'
import dayjs, { type Dayjs } from 'dayjs'
import { useState } from 'react'
import { useDepartments } from '../../api/admin'
import {
  ASSET_STATUS_LABELS,
  CONFIGURATION_FIELDS,
  MANUAL_ASSET_STATUSES,
  equipmentApi,
  equipmentKeys,
  useEquipmentSettings,
  useEquipmentTypes,
  type AssetConfiguration,
  type AssetDetail,
  type AssetStatus,
} from '../../api/equipment'
import { applyFieldErrors } from './equipmentAccess'
import { WAREHOUSE_LABEL } from './EquipmentParts'
import type { MachineReport } from './machineReport'
import { MachineReportModal } from './MachineReportModal'

const DATE = 'YYYY-MM-DD'
const SHOW_DATE = 'DD/MM/YYYY'

type ConfigurationValues = Partial<Record<keyof AssetConfiguration, string | null>>

interface AssetFormValues extends ConfigurationValues {
  code?: string
  name: string
  typeId: string
  manufacturer?: string | null
  model?: string | null
  serialNumber?: string | null
  departmentId?: string | null
  location?: string | null
  assignedTo?: string | null
  status: AssetStatus
  purchaseDate?: Dayjs | null
  inServiceDate?: Dayjs | null
  cost?: number | null
  supplier?: string | null
  warrantyUntil?: Dayjs | null
  contractNumber?: string | null
  notes?: string | null
}

/** Chữ trống thì gửi null (máy chủ lưu trống), còn lại bỏ khoảng trắng đầu cuối. */
const text = (value: string | null | undefined) => (value?.trim() ? value.trim() : null)
const date = (value: Dayjs | null | undefined) => (value ? value.format(DATE) : null)
const day = (value: string | null) => (value ? dayjs(value) : null)

function configurationOf(values: ConfigurationValues): AssetConfiguration {
  return Object.fromEntries(CONFIGURATION_FIELDS.map((f) => [f.key, text(values[f.key])])) as unknown as AssetConfiguration
}

/**
 * Các ô cấu hình máy, có nút Lấy cấu hình từ máy (quyết định 72): điền các ô cấu hình và Chi tiết cấu hình từ kết quả công cụ;
 * khi lập hồ sơ (`withAssetFields`) điền thêm hãng, model, số serial nếu ô đang trống.
 */
function ConfigurationFields({ withAssetFields = false }: { withAssetFields?: boolean }) {
  const form = Form.useFormInstance<AssetFormValues>()
  const { message } = App.useApp()
  const [reading, setReading] = useState(false)

  const apply = (report: MachineReport) => {
    const values: Partial<AssetFormValues> = { ...report.configuration }
    if (withAssetFields) {
      for (const [field, value] of Object.entries(report.asset) as [keyof MachineReport['asset'], string][]) {
        if (!text(form.getFieldValue(field) as string | null | undefined)) {
          values[field] = value
        }
      }
    }
    form.setFieldsValue(values)
    setReading(false)
    void message.success('Đã điền cấu hình từ kết quả của công cụ; xem lại rồi bấm Lưu.')
  }

  return (
    <>
      <Flex gap={8} align="center" justify="space-between" wrap style={{ marginBottom: 12 }}>
        <Typography.Text type="secondary">Nhập tay, hoặc lấy tự động bằng công cụ chạy trên chính máy đó.</Typography.Text>
        <Button icon={<DesktopOutlined />} onClick={() => setReading(true)}>
          Lấy cấu hình từ máy
        </Button>
      </Flex>
      <Row gutter={12}>
        {CONFIGURATION_FIELDS.map((f) => (
          <Col key={f.key} xs={24} sm={f.multiline ? 24 : 12}>
            <Form.Item
              name={f.key}
              label={f.label}
              extra={f.key === 'detail' ? 'Bo mạch chủ, khe RAM, ổ đĩa, card mạng…; tối đa 4.000 ký tự.' : undefined}
            >
              {f.multiline ? (
                <Input.TextArea maxLength={f.maxLength} autoSize={f.key === 'detail' ? { minRows: 4, maxRows: 14 } : { minRows: 2, maxRows: 5 }} />
              ) : (
                <Input
                  maxLength={f.maxLength}
                  placeholder={f.key === 'ipAddress' ? '10.20.2.21' : f.key === 'macAddress' ? 'AA:BB:CC:DD:EE:FF' : undefined}
                />
              )}
            </Form.Item>
          </Col>
        ))}
      </Row>
      {reading ? <MachineReportModal withAssetFields={withAssetFields} onApply={apply} onClose={() => setReading(false)} /> : null}
    </>
  )
}

function ErrorList({ errors }: { errors: string[] }) {
  return errors.length > 0 ? <Alert type="error" showIcon title={errors.join(' ')} style={{ marginBottom: 16 }} /> : null
}

/**
 * Lập hồ sơ tài sản (Phòng CNTT) hoặc sửa hồ sơ. Mã để trống thì máy chủ tự sinh theo mẫu trong tham số; khi sửa, mã không đổi.
 * Trạng thái chọn tay chỉ có Trong kho, Đang sử dụng, Hỏng; đang sửa chữa, chờ thanh lý do phiếu đang mở quyết định.
 */
export function AssetFormModal({
  asset,
  onClose,
  onSaved,
}: {
  asset: AssetDetail | null
  onClose: () => void
  onSaved?: (asset: AssetDetail) => void
}) {
  const [form] = Form.useForm<AssetFormValues>()
  const [errors, setErrors] = useState<string[]>([])
  const types = useEquipmentTypes()
  const settings = useEquipmentSettings()
  const departments = useDepartments(true)
  const queryClient = useQueryClient()
  const { message } = App.useApp()
  const statusLocked = asset !== null && !MANUAL_ASSET_STATUSES.includes(asset.status)
  const autoCode = settings.data?.values.autoAssetCode ?? true

  const save = useMutation({
    mutationFn: (values: AssetFormValues) => {
      const input = {
        code: asset ? null : text(values.code),
        name: values.name.trim(),
        typeId: values.typeId,
        manufacturer: text(values.manufacturer),
        model: text(values.model),
        serialNumber: text(values.serialNumber),
        departmentId: values.departmentId ?? null,
        location: text(values.location),
        assignedTo: text(values.assignedTo),
        status: values.status,
        purchaseDate: date(values.purchaseDate),
        inServiceDate: date(values.inServiceDate),
        cost: values.cost ?? null,
        supplier: text(values.supplier),
        warrantyUntil: date(values.warrantyUntil),
        contractNumber: text(values.contractNumber),
        notes: text(values.notes),
        configuration: asset ? null : configurationOf(values),
      }
      return asset ? equipmentApi.updateAsset(asset.id, input) : equipmentApi.createAsset(input)
    },
    onMutate: () => setErrors([]),
    onSuccess: (saved) => {
      queryClient.setQueryData(equipmentKeys.asset(saved.id), saved)
      void queryClient.invalidateQueries({ queryKey: equipmentKeys.lists })
      void queryClient.invalidateQueries({ queryKey: equipmentKeys.types })
      void message.success(asset ? 'Đã lưu hồ sơ tài sản.' : `Đã lập hồ sơ tài sản ${saved.code}.`)
      onSaved?.(saved)
      onClose()
    },
    onError: (error) => setErrors(applyFieldErrors(form, error)),
  })

  const typeOptions = (types.data ?? [])
    .filter((t) => t.isActive || t.id === asset?.typeId)
    .map((t) => ({ value: t.id, label: `${t.name} (${t.code})` }))
  const departmentOptions = (departments.data ?? [])
    .filter((d) => d.isActive || d.id === asset?.departmentId)
    .map((d) => ({ value: d.id, label: d.isActive ? d.name : `${d.name} (ngưng)` }))
  const statusOptions = (statusLocked ? [asset.status] : MANUAL_ASSET_STATUSES).map((s) => ({ value: s, label: ASSET_STATUS_LABELS[s] }))

  return (
    <Modal
      open
      width={760}
      title={asset ? `Sửa hồ sơ ${asset.code}` : 'Lập hồ sơ tài sản'}
      okText="Lưu"
      onOk={() => form.submit()}
      confirmLoading={save.isPending}
      onCancel={onClose}
      destroyOnHidden
    >
      <ErrorList errors={errors} />
      <Form
        form={form}
        layout="vertical"
        requiredMark={false}
        initialValues={
          asset
            ? {
                name: asset.name,
                typeId: asset.typeId,
                manufacturer: asset.manufacturer,
                model: asset.model,
                serialNumber: asset.serialNumber,
                departmentId: asset.departmentId,
                location: asset.location,
                assignedTo: asset.assignedTo,
                status: asset.status,
                purchaseDate: day(asset.purchaseDate),
                inServiceDate: day(asset.inServiceDate),
                cost: asset.cost,
                supplier: asset.supplier,
                warrantyUntil: day(asset.warrantyUntil),
                contractNumber: asset.contractNumber,
                notes: asset.notes,
              }
            : { status: 'InUse' }
        }
        onFinish={(values) => save.mutate(values)}
      >
        <Row gutter={12}>
          {asset ? null : (
            <Col xs={24} sm={12}>
              <Form.Item
                name="code"
                label="Mã tài sản"
                rules={autoCode ? [] : [{ required: true, whitespace: true, message: 'Nhập mã tài sản.' }]}
                extra={
                  autoCode
                    ? `Để trống: tự sinh theo mẫu ${settings.data?.values.assetCodePattern ?? ''}. Có mã sẵn (tem cũ) thì nhập.`
                    : 'Chữ in hoa không dấu, chữ số và - _ . /'
                }
              >
                <Input maxLength={40} style={{ textTransform: 'uppercase' }} />
              </Form.Item>
            </Col>
          )}
          <Col xs={24} sm={asset ? 24 : 12}>
            <Form.Item name="name" label="Tên tài sản" rules={[{ required: true, whitespace: true, message: 'Nhập tên tài sản.' }]}>
              <Input maxLength={250} />
            </Form.Item>
          </Col>
          <Col xs={24} sm={12}>
            <Form.Item name="typeId" label="Loại thiết bị" rules={[{ required: true, message: 'Chọn loại thiết bị.' }]}>
              <Select showSearch optionFilterProp="label" loading={types.isPending} options={typeOptions} />
            </Form.Item>
          </Col>
          <Col xs={24} sm={12}>
            <Form.Item
              name="status"
              label="Trạng thái"
              rules={[{ required: true, message: 'Chọn trạng thái.' }]}
              extra={statusLocked ? 'Trạng thái do phiếu đang mở quyết định, không chọn tay.' : undefined}
            >
              <Select disabled={statusLocked} options={statusOptions} />
            </Form.Item>
          </Col>
          <Col xs={24} sm={8}>
            <Form.Item name="manufacturer" label="Hãng sản xuất">
              <Input maxLength={100} />
            </Form.Item>
          </Col>
          <Col xs={24} sm={8}>
            <Form.Item name="model" label="Model">
              <Input maxLength={100} />
            </Form.Item>
          </Col>
          <Col xs={24} sm={8}>
            <Form.Item name="serialNumber" label="Số serial">
              <Input maxLength={100} />
            </Form.Item>
          </Col>
          <Col xs={24} sm={12}>
            <Form.Item
              name="departmentId"
              label="Khoa sử dụng"
              dependencies={['status']}
              extra="Để trống: tài sản trong kho thiết bị (chưa giao khoa nào)."
              rules={[
                ({ getFieldValue }) => ({
                  validator: (_, value) =>
                    getFieldValue('status') === 'InUse' && !value
                      ? Promise.reject(new Error('Thiết bị đang sử dụng: chọn khoa sử dụng.'))
                      : Promise.resolve(),
                }),
              ]}
            >
              <Select
                allowClear
                showSearch
                optionFilterProp="label"
                placeholder={WAREHOUSE_LABEL}
                loading={departments.isPending}
                options={departmentOptions}
              />
            </Form.Item>
          </Col>
          <Col xs={24} sm={12}>
            <Form.Item name="location" label="Vị trí đặt" extra="Ví dụ: Phòng hành chính khoa, quầy 2.">
              <Input maxLength={200} />
            </Form.Item>
          </Col>
          <Col xs={24} sm={12}>
            <Form.Item name="assignedTo" label="Người sử dụng">
              <Input maxLength={100} />
            </Form.Item>
          </Col>
          <Col xs={24} sm={12}>
            <Form.Item name="cost" label="Nguyên giá">
              <InputNumber<number>
                min={0}
                max={100_000_000_000}
                step={100_000}
                style={{ width: '100%' }}
                suffix="đ"
                formatter={(value) => `${value ?? ''}`.replace(/\B(?=(\d{3})+(?!\d))/g, '.')}
                parser={(value) => (value ?? '').replace(/\./g, '') as unknown as number}
              />
            </Form.Item>
          </Col>
          <Col xs={24} sm={8}>
            <Form.Item name="purchaseDate" label="Ngày mua">
              <DatePicker format={SHOW_DATE} placeholder="Chọn ngày" style={{ width: '100%' }} />
            </Form.Item>
          </Col>
          <Col xs={24} sm={8}>
            <Form.Item
              name="inServiceDate"
              label="Ngày đưa vào sử dụng"
              dependencies={['purchaseDate']}
              rules={[
                ({ getFieldValue }) => ({
                  validator: (_, value: Dayjs | null | undefined) => {
                    const bought = getFieldValue('purchaseDate') as Dayjs | null | undefined
                    return value && bought && value.isBefore(bought, 'day')
                      ? Promise.reject(new Error('Ngày đưa vào sử dụng không trước ngày mua.'))
                      : Promise.resolve()
                  },
                }),
              ]}
            >
              <DatePicker format={SHOW_DATE} placeholder="Chọn ngày" style={{ width: '100%' }} />
            </Form.Item>
          </Col>
          <Col xs={24} sm={8}>
            <Form.Item name="warrantyUntil" label="Bảo hành đến">
              <DatePicker format={SHOW_DATE} placeholder="Chọn ngày" style={{ width: '100%' }} />
            </Form.Item>
          </Col>
          <Col xs={24} sm={12}>
            <Form.Item name="supplier" label="Nhà cung cấp">
              <Input maxLength={200} />
            </Form.Item>
          </Col>
          <Col xs={24} sm={12}>
            <Form.Item name="contractNumber" label="Số hợp đồng">
              <Input maxLength={50} />
            </Form.Item>
          </Col>
          <Col span={24}>
            <Form.Item name="notes" label="Ghi chú">
              <Input.TextArea maxLength={1000} autoSize={{ minRows: 2, maxRows: 5 }} />
            </Form.Item>
          </Col>
        </Row>
        {asset ? (
          <Typography.Paragraph type="secondary" style={{ marginBottom: 0 }}>
            Cấu hình máy (tên máy, IP, RAM…) sửa bằng nút Cấu hình máy trên trang hồ sơ.
          </Typography.Paragraph>
        ) : (
          <Collapse
            size="small"
            items={[
              { key: 'configuration', label: 'Cấu hình máy (không bắt buộc)', forceRender: true, children: <ConfigurationFields withAssetFields /> },
            ]}
          />
        )}
      </Form>
    </Modal>
  )
}

/** Sửa cấu hình máy (Phòng CNTT, kỹ thuật viên); các trường đổi được ghi vào lý lịch thiết bị. */
export function ConfigurationModal({ asset, onClose }: { asset: AssetDetail; onClose: () => void }) {
  const [form] = Form.useForm<ConfigurationValues>()
  const [errors, setErrors] = useState<string[]>([])
  const queryClient = useQueryClient()
  const { message } = App.useApp()
  const save = useMutation({
    mutationFn: (values: ConfigurationValues) => equipmentApi.updateConfiguration(asset.id, configurationOf(values)),
    onMutate: () => setErrors([]),
    onSuccess: (saved) => {
      queryClient.setQueryData(equipmentKeys.asset(saved.id), saved)
      void queryClient.invalidateQueries({ queryKey: equipmentKeys.lists })
      void message.success('Đã lưu cấu hình máy.')
      onClose()
    },
    onError: (error) => setErrors(applyFieldErrors(form, error)),
  })
  return (
    <Modal
      open
      width={760}
      title={`Cấu hình máy ${asset.code}`}
      okText="Lưu"
      onOk={() => form.submit()}
      confirmLoading={save.isPending}
      onCancel={onClose}
      destroyOnHidden
    >
      <ErrorList errors={errors} />
      <Form form={form} layout="vertical" initialValues={asset.configuration} onFinish={(values) => save.mutate(values)}>
        <ConfigurationFields />
      </Form>
    </Modal>
  )
}
