import { PlusOutlined } from '@ant-design/icons'
import { useMutation, useQueryClient } from '@tanstack/react-query'
import {
  Alert,
  App,
  Button,
  Card,
  Checkbox,
  Form,
  Input,
  InputNumber,
  Modal,
  Radio,
  Switch,
  Table,
  Tabs,
  Tag,
  Typography,
  type TableColumnsType,
} from 'antd'
import dayjs from 'dayjs'
import { useState, type ReactNode } from 'react'
import {
  equipmentApi,
  equipmentKeys,
  useEquipmentSettings,
  useEquipmentTypes,
  type EquipmentGroup,
  type EquipmentSettings,
  type EquipmentSettingsValues,
  type EquipmentType,
} from '../../api/equipment'
import { INSPECTION_KIND_LABELS, INSPECTION_KINDS, type InspectionKind } from '../../api/equipmentInspections'
import { PageHeader } from '../../components/PageHeader'
import { formatDateTime } from '../../utils/format'
import { errorMessage } from '../../utils/formErrors'
import { applyFieldErrors, previewAssetCode } from './equipmentAccess'
import { GROUP_OPTIONS } from './equipmentGroups'
import { EquipmentGroupTag } from './EquipmentParts'
import { RepairSettingsTab } from './RepairSettings'

interface TypeFormValues {
  code: string
  name: string
  group: EquipmentGroup
  hasStorage: boolean
  lifespanYears: number
  isActive: boolean
  inspectionKinds: InspectionKind[]
}

const KIND_OPTIONS = INSPECTION_KINDS.map((k) => ({ value: k, label: INSPECTION_KIND_LABELS[k] }))

function TypeModal({ type, onClose }: { type: EquipmentType | null; onClose: () => void }) {
  const [form] = Form.useForm<TypeFormValues>()
  const [errors, setErrors] = useState<string[]>([])
  const queryClient = useQueryClient()
  const { message } = App.useApp()
  const save = useMutation({
    mutationFn: (values: TypeFormValues) => {
      // Ô "Đang dùng" chỉ có khi sửa: loại mới luôn đang dùng.
      const input = {
        code: values.code.trim().toUpperCase(),
        name: values.name.trim(),
        group: values.group,
        hasStorage: values.hasStorage ?? false,
        lifespanYears: values.lifespanYears,
        isActive: values.isActive ?? true,
        inspectionKinds: values.inspectionKinds ?? [],
      }
      return type ? equipmentApi.updateType(type.id, input) : equipmentApi.createType(input)
    },
    onMutate: () => setErrors([]),
    onSuccess: () => {
      void queryClient.invalidateQueries({ queryKey: equipmentKeys.all })
      void message.success(type ? 'Đã lưu loại thiết bị.' : 'Đã thêm loại thiết bị.')
      onClose()
    },
    onError: (error) => setErrors(applyFieldErrors(form, error)),
  })
  return (
    <Modal
      open
      title={type ? `Sửa loại ${type.code}` : 'Thêm loại thiết bị'}
      okText="Lưu"
      onOk={() => form.submit()}
      confirmLoading={save.isPending}
      onCancel={onClose}
      destroyOnHidden
    >
      {errors.length > 0 ? <Alert type="error" showIcon title={errors.join(' ')} style={{ marginBottom: 16 }} /> : null}
      <Form
        form={form}
        layout="vertical"
        requiredMark={false}
        initialValues={
          type
            ? {
                code: type.code,
                name: type.name,
                group: type.group,
                hasStorage: type.hasStorage,
                lifespanYears: type.lifespanYears,
                isActive: type.isActive,
                inspectionKinds: type.inspectionKinds,
              }
            : { group: 'It', hasStorage: false, lifespanYears: 5, isActive: true, inspectionKinds: [] }
        }
        onFinish={(values) => save.mutate(values)}
      >
        <Form.Item
          name="code"
          label="Mã loại"
          extra="Chữ in hoa không dấu và số, tối đa 10 ký tự; là phần {LOAI} của mã tài sản tự sinh (ví dụ PC, MIN, UPS)."
          rules={[
            { required: true, whitespace: true, message: 'Nhập mã loại.' },
            { pattern: /^[A-Za-z0-9]{1,10}$/, message: 'Chỉ chữ không dấu và số, tối đa 10 ký tự.' },
          ]}
        >
          <Input maxLength={10} style={{ textTransform: 'uppercase' }} />
        </Form.Item>
        <Form.Item name="name" label="Tên loại thiết bị" rules={[{ required: true, whitespace: true, message: 'Nhập tên loại.' }]}>
          <Input maxLength={100} />
        </Form.Item>
        <Form.Item
          name="group"
          label="Nhóm thiết bị"
          extra={
            type && type.assetCount > 0
              ? 'Đổi nhóm thì mọi tài sản của loại này chuyển theo nhóm mới.'
              : 'Thiết bị CNTT, thiết bị y tế hay tài sản, thiết bị do Phòng HCQT quản lý (điều hòa, máy phát điện, thang máy, xe, bàn ghế…).'
          }
        >
          <Radio.Group options={GROUP_OPTIONS} optionType="button" buttonStyle="solid" />
        </Form.Item>
        <Form.Item
          name="lifespanYears"
          label="Tuổi thọ (năm)"
          extra="Dùng để báo thiết bị đã hết thời gian sử dụng."
          rules={[{ required: true, message: 'Nhập tuổi thọ.' }]}
        >
          <InputNumber min={1} max={30} precision={0} />
        </Form.Item>
        <Form.Item
          name="inspectionKinds"
          label="Cần theo dõi (kiểm định, bảo hiểm)"
          extra={
            <>
              Chỉ thiết bị thuộc loại này mới lập được lịch đã chọn; thiết bị chưa có lịch hiện ở <strong>Kiểm định, bảo hiểm</strong> →{' '}
              <strong>Chưa lập lịch</strong>. Bỏ chọn: không lập thêm lịch đó, lịch đã lập vẫn theo dõi (không cần nữa thì tạm ngưng ở hồ
              sơ thiết bị).
            </>
          }
        >
          <Checkbox.Group options={KIND_OPTIONS} />
        </Form.Item>
        <Form.Item
          name="hasStorage"
          label="Có ổ lưu trữ dữ liệu"
          valuePropName="checked"
          extra="Thanh lý thiết bị loại này phải có biên bản tháo, hủy ổ cứng."
        >
          <Switch />
        </Form.Item>
        {type ? (
          <Form.Item name="isActive" label="Đang dùng" valuePropName="checked" extra="Ngưng dùng: không chọn được khi lập hồ sơ mới.">
            <Switch />
          </Form.Item>
        ) : null}
      </Form>
    </Modal>
  )
}

function TypesTab() {
  const types = useEquipmentTypes()
  const [editing, setEditing] = useState<EquipmentType | null | undefined>(undefined)
  const columns: TableColumnsType<EquipmentType> = [
    { title: 'Mã', dataIndex: 'code' },
    { title: 'Tên loại thiết bị', dataIndex: 'name' },
    {
      title: 'Nhóm',
      render: (_, row) => <EquipmentGroupTag group={row.group} />,
      filters: GROUP_OPTIONS.map((g) => ({ text: g.label, value: g.value })),
      onFilter: (value, row) => row.group === value,
    },
    {
      title: 'Cần theo dõi',
      // Chữ thường, cột rộng cố định để xuống dòng: xe ô tô có ba loại lịch mà bảng vẫn vừa màn hình 1366 px.
      width: 180,
      render: (_, row) =>
        row.inspectionKinds.length > 0 ? (
          row.inspectionKinds.map((k) => INSPECTION_KIND_LABELS[k]).join(', ')
        ) : (
          <Typography.Text type="secondary">Không cần</Typography.Text>
        ),
      filters: [{ text: 'Có lịch cần theo dõi', value: 'yes' }, { text: 'Không cần', value: 'no' }],
      onFilter: (value, row) => (value === 'yes') === (row.inspectionKinds.length > 0),
    },
    { title: 'Tuổi thọ', align: 'right', render: (_, row) => `${row.lifespanYears} năm` },
    { title: 'Ổ lưu trữ', render: (_, row) => (row.hasStorage ? 'Có' : 'Không') },
    { title: 'Số tài sản', dataIndex: 'assetCount', align: 'right' },
    { title: 'Trạng thái', render: (_, row) => (row.isActive ? <Tag color="success">Đang dùng</Tag> : <Tag>Ngưng dùng</Tag>) },
    { title: '', render: (_, row) => <Button size="small" onClick={() => setEditing(row)}>Sửa</Button> },
  ]
  return (
    <>
      {types.isError ? <Alert type="error" showIcon title={errorMessage(types.error)} style={{ marginBottom: 16 }} /> : null}
      <Button type="primary" icon={<PlusOutlined />} style={{ marginBottom: 12 }} onClick={() => setEditing(null)}>
        Thêm loại thiết bị
      </Button>
      <Table
        rowKey="id"
        columns={columns}
        dataSource={types.data}
        loading={types.isPending}
        pagination={false}
        scroll={{ x: 'max-content' }}
      />
      {editing !== undefined ? <TypeModal type={editing} onClose={() => setEditing(undefined)} /> : null}
    </>
  )
}

type AssetSettingsValues = Pick<
  EquipmentSettingsValues,
  'assetCodePattern' | 'autoAssetCode' | 'warrantyWarnDays' | 'transferDirectorThreshold' | 'inspectionWarnDays' | 'inspectionDueDays'
>

function SettingsForm({ settings }: { settings: EquipmentSettings }) {
  const [form] = Form.useForm<AssetSettingsValues>()
  const [errors, setErrors] = useState<string[]>([])
  const pattern = Form.useWatch('assetCodePattern', form) ?? settings.values.assetCodePattern
  const queryClient = useQueryClient()
  const { message } = App.useApp()
  const save = useMutation({
    // Chỉ gửi tham số của tab này: tham số sửa chữa (tab Sửa chữa) giữ nguyên.
    mutationFn: (values: AssetSettingsValues) =>
      equipmentApi.updateSettings({
        assetCodePattern: values.assetCodePattern.trim(),
        autoAssetCode: values.autoAssetCode,
        warrantyWarnDays: values.warrantyWarnDays,
        transferDirectorThreshold: values.transferDirectorThreshold,
        inspectionWarnDays: values.inspectionWarnDays,
        inspectionDueDays: values.inspectionDueDays,
      }),
    onMutate: () => setErrors([]),
    onSuccess: (saved) => {
      queryClient.setQueryData(equipmentKeys.settings, saved)
      void message.success('Đã lưu tham số.')
    },
    onError: (error) => setErrors(applyFieldErrors(form, error)),
  })
  const year = dayjs().year()
  return (
    <Form
      form={form}
      layout="vertical"
      requiredMark={false}
      style={{ maxWidth: 640 }}
      initialValues={{
        assetCodePattern: settings.values.assetCodePattern,
        autoAssetCode: settings.values.autoAssetCode,
        warrantyWarnDays: settings.values.warrantyWarnDays,
        transferDirectorThreshold: settings.values.transferDirectorThreshold,
        inspectionWarnDays: settings.values.inspectionWarnDays,
        inspectionDueDays: settings.values.inspectionDueDays,
      }}
      onFinish={(values) => save.mutate(values)}
    >
      {errors.length > 0 ? <Alert type="error" showIcon title={errors.join(' ')} style={{ marginBottom: 16 }} /> : null}
      <Form.Item
        name="assetCodePattern"
        label="Mẫu mã tài sản tự sinh"
        rules={[{ required: true, whitespace: true, message: 'Nhập mẫu mã.' }]}
        extra={
          <>
            {'{LOAI}'} mã loại, {'{KHOA}'} tên viết tắt (hoặc mã) khoa, trong kho là KHO, {'{NAM}'} năm 4 số, {'{NAM2}'} năm 2 số,{' '}
            {'{STT:n}'} số thứ tự n chữ số (bắt buộc, 3–8). Ví dụ:{' '}
            <Typography.Text code>{previewAssetCode(pattern, 'PC', 'NOI', year, 12)}</Typography.Text>
          </>
        }
      >
        <Input maxLength={60} />
      </Form.Item>
      <Form.Item
        name="autoAssetCode"
        label="Tự sinh mã khi để trống"
        valuePropName="checked"
        extra="Tắt: phòng quản lý thiết bị phải nhập mã khi lập hồ sơ (ví dụ dùng mã của kế toán)."
      >
        <Switch />
      </Form.Item>
      <Form.Item
        name="warrantyWarnDays"
        label="Báo sắp hết bảo hành trước (ngày)"
        extra="0 là không báo."
        rules={[{ required: true, message: 'Nhập số ngày.' }]}
      >
        <InputNumber min={0} max={365} precision={0} />
      </Form.Item>
      <Form.Item
        name="inspectionWarnDays"
        label="Nhắc kiểm định, bảo hiểm trước (ngày)"
        extra="Lịch có hạn trong bấy nhiêu ngày tới là Gần hạn: hiện ở mục Cần xử lý và được nhắc ở trang Tổng quan; 0 là chỉ nhắc từ ngày đến hạn."
        rules={[{ required: true, message: 'Nhập số ngày.' }]}
      >
        <InputNumber min={0} max={365} precision={0} />
      </Form.Item>
      <Form.Item
        name="inspectionDueDays"
        label="Báo đến hạn trước (ngày)"
        extra="Lịch có hạn trong bấy nhiêu ngày tới (kể cả hôm nay) là Đến hạn, mức nhắc cao hơn Gần hạn; không nhiều hơn số ngày nhắc trước; 0 là chỉ ngày hết hạn."
        dependencies={['inspectionWarnDays']}
        rules={[
          { required: true, message: 'Nhập số ngày.' },
          ({ getFieldValue }) => ({
            validator: (_, value: number | null) =>
              value == null || value <= (getFieldValue('inspectionWarnDays') as number)
                ? Promise.resolve()
                : Promise.reject(new Error('Không được nhiều ngày hơn số ngày nhắc trước.')),
          }),
        ]}
      >
        <InputNumber min={0} max={365} precision={0} />
      </Form.Item>
      <Form.Item
        name="transferDirectorThreshold"
        label="Điều chuyển cần lãnh đạo duyệt từ tổng nguyên giá (đồng)"
        extra="QĐ-02: phiếu điều chuyển có tổng nguyên giá từ mức này thêm cấp lãnh đạo duyệt sau phòng quản lý thiết bị; 0 là phiếu nào cũng cần."
        rules={[{ required: true, message: 'Nhập ngưỡng.' }]}
      >
        <InputNumber<number>
          min={0}
          max={100_000_000_000}
          precision={0}
          step={1_000_000}
          style={{ width: 220 }}
          formatter={(value) => `${value ?? ''}`.replace(/\B(?=(\d{3})+(?!\d))/g, '.')}
          parser={(value) => (value ?? '').replace(/\./g, '') as unknown as number}
        />
      </Form.Item>
      <Button type="primary" htmlType="submit" loading={save.isPending}>
        Lưu tham số
      </Button>
      {settings.updatedAtUtc ? (
        <Typography.Paragraph type="secondary" style={{ marginTop: 12, marginBottom: 0 }}>
          Sửa lần cuối {formatDateTime(settings.updatedAtUtc)}
          {settings.updatedBy ? ` · ${settings.updatedBy}` : ''}
        </Typography.Paragraph>
      ) : null}
    </Form>
  )
}

/**
 * Danh mục và tham số thiết bị (phòng quản lý thiết bị, quyết định 70): loại thiết bị (nhóm CNTT, y tế theo quyết định 74, HCQT theo quyết định 76, mã
 * loại dùng trong mã tài sản, tuổi thọ, có ổ lưu trữ), tham số tài sản (mẫu mã tự sinh, báo sắp hết bảo hành) và tham số sửa chữa (hạn xử lý, giờ làm việc, khoa trọng yếu, ngày
 * nghỉ, tự nghiệm thu). Không xóa loại đã dùng: hết dùng thì ngưng.
 */
export function EquipmentCatalogPage() {
  const settings = useEquipmentSettings()
  const settingsTab = (render: (value: EquipmentSettings) => ReactNode) =>
    settings.isError ? <Alert type="error" showIcon title={errorMessage(settings.error)} /> : settings.data ? render(settings.data) : null
  return (
    <>
      <PageHeader title="Danh mục và tham số thiết bị" />
      <Card>
        <Tabs
          items={[
            { key: 'types', label: 'Loại thiết bị', children: <TypesTab /> },
            { key: 'settings', label: 'Tham số tài sản', children: settingsTab((value) => <SettingsForm settings={value} />) },
            { key: 'repairs', label: 'Sửa chữa', children: settingsTab((value) => <RepairSettingsTab settings={value} />) },
          ]}
        />
      </Card>
    </>
  )
}
