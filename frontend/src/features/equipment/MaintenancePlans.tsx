import { DeleteOutlined, PlusOutlined } from '@ant-design/icons'
import { useMutation, useQueryClient } from '@tanstack/react-query'
import { Alert, App, Button, DatePicker, Flex, Form, Input, InputNumber, Modal, Select, Switch, Table, Tag, Typography, type TableColumnsType } from 'antd'
import dayjs, { type Dayjs } from 'dayjs'
import { useState } from 'react'
import { useDepartments } from '../../api/admin'
import { useEquipmentTypes } from '../../api/equipment'
import {
  intervalLabel,
  maintenanceApi,
  maintenanceKeys,
  useMaintenancePlans,
  type MaintenancePlan,
  type SaveMaintenancePlanInput,
} from '../../api/equipmentMaintenance'
import { formatDate } from '../../utils/format'
import { errorMessage } from '../../utils/formErrors'
import { applyFieldErrors } from './equipmentAccess'

const SHOW_DATE = 'DD/MM/YYYY'
const MAX_ITEMS = 30

interface PlanFormValues {
  name: string
  typeId: string
  departmentId?: string
  intervalMonths: number
  startDate: Dayjs
  endDate?: Dayjs | null
  leadDays: number
  items: string[]
  isActive?: boolean
}

/** Lập, sửa kế hoạch bảo trì: loại thiết bị, khoa (trống là mọi khoa), chu kỳ, kỳ đầu, sinh phiếu trước, các mục kiểm tra. */
function PlanModal({ plan, onClose }: { plan: MaintenancePlan | null; onClose: () => void }) {
  const [form] = Form.useForm<PlanFormValues>()
  const [errors, setErrors] = useState<string[]>([])
  const types = useEquipmentTypes()
  const departments = useDepartments(true)
  const queryClient = useQueryClient()
  const { message } = App.useApp()
  const save = useMutation({
    mutationFn: (values: PlanFormValues) => {
      const input: SaveMaintenancePlanInput = {
        name: values.name.trim(),
        typeId: values.typeId,
        departmentId: values.departmentId ?? null,
        intervalMonths: values.intervalMonths,
        startDate: values.startDate.format('YYYY-MM-DD'),
        endDate: values.endDate ? values.endDate.format('YYYY-MM-DD') : null,
        leadDays: values.leadDays,
        items: values.items.map((i) => i.trim()).filter((i) => i.length > 0),
        // Ô "Đang dùng" chỉ có khi sửa: kế hoạch mới luôn đang dùng.
        isActive: values.isActive ?? true,
      }
      return plan ? maintenanceApi.updatePlan(plan.id, input) : maintenanceApi.createPlan(input)
    },
    onMutate: () => setErrors([]),
    onSuccess: () => {
      void queryClient.invalidateQueries({ queryKey: maintenanceKeys.all })
      void message.success(plan ? 'Đã lưu kế hoạch.' : 'Đã thêm kế hoạch. Phiếu bảo trì sinh trước ngày đến hạn theo số ngày đã đặt.')
      onClose()
    },
    onError: (error) => setErrors(applyFieldErrors(form, error)),
  })
  const typeOptions = (types.data ?? [])
    .filter((t) => t.isActive || t.id === plan?.typeId)
    .map((t) => ({ value: t.id, label: `${t.name} (${t.code})` }))
  return (
    <Modal
      open
      width={640}
      title={plan ? `Sửa kế hoạch ${plan.name}` : 'Thêm kế hoạch bảo trì'}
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
          plan
            ? {
                name: plan.name,
                typeId: plan.typeId,
                departmentId: plan.departmentId ?? undefined,
                intervalMonths: plan.intervalMonths,
                startDate: dayjs(plan.startDate),
                endDate: plan.endDate ? dayjs(plan.endDate) : null,
                leadDays: plan.leadDays,
                items: plan.items,
                isActive: plan.isActive,
              }
            : { intervalMonths: 3, leadDays: 7, items: [''] }
        }
        onFinish={(values) => save.mutate(values)}
      >
        <Form.Item name="name" label="Tên kế hoạch" rules={[{ required: true, whitespace: true, message: 'Nhập tên kế hoạch.' }]}>
          <Input maxLength={200} placeholder="Ví dụ: Vệ sinh máy tính hằng quý" />
        </Form.Item>
        <Flex gap={16} wrap>
          <Form.Item name="typeId" label="Loại thiết bị" rules={[{ required: true, message: 'Chọn loại thiết bị.' }]} style={{ flex: '1 1 220px' }}>
            <Select showSearch optionFilterProp="label" options={typeOptions} loading={types.isPending} />
          </Form.Item>
          <Form.Item name="departmentId" label="Khoa" extra="Để trống: thiết bị đang sử dụng ở mọi khoa." style={{ flex: '1 1 220px' }}>
            <Select
              allowClear
              showSearch
              optionFilterProp="label"
              placeholder="Mọi khoa"
              options={(departments.data ?? []).map((d) => ({ value: d.id, label: d.isActive ? d.name : `${d.name} (ngưng)` }))}
            />
          </Form.Item>
        </Flex>
        <Flex gap={16} wrap>
          <Form.Item
            name="intervalMonths"
            label="Chu kỳ (tháng)"
            extra="1 hằng tháng, 3 hằng quý, 12 hằng năm."
            rules={[{ required: true, message: 'Nhập chu kỳ.' }]}
          >
            <InputNumber min={1} max={60} precision={0} style={{ width: 120 }} />
          </Form.Item>
          <Form.Item
            name="startDate"
            label="Kỳ đầu đến hạn"
            extra="Các kỳ sau cộng chu kỳ từ ngày này."
            rules={[{ required: true, message: 'Chọn ngày.' }]}
          >
            <DatePicker format={SHOW_DATE} placeholder="Chọn ngày" />
          </Form.Item>
          <Form.Item name="endDate" label="Ngày kết thúc" extra="Để trống: không kết thúc.">
            <DatePicker format={SHOW_DATE} placeholder="Không kết thúc" />
          </Form.Item>
          <Form.Item
            name="leadDays"
            label="Sinh phiếu trước (ngày)"
            extra="Phiếu hiện ra trước ngày đến hạn."
            rules={[{ required: true, message: 'Nhập số ngày.' }]}
          >
            <InputNumber min={0} max={60} precision={0} style={{ width: 120 }} />
          </Form.Item>
        </Flex>
        <Typography.Text strong>Mục kiểm tra</Typography.Text>
        <Typography.Paragraph type="secondary" style={{ marginBottom: 8 }}>
          Kỹ thuật viên ghi Đạt hoặc Không đạt cho từng mục. Ví dụ: vệ sinh bụi, kiểm tra quạt, cập nhật Windows, quét virus.
        </Typography.Paragraph>
        <Form.List
          name="items"
          rules={[
            {
              validator: async (_, items: string[] | undefined) => {
                if (!items?.some((i) => i?.trim())) {
                  throw new Error('Nhập ít nhất một mục kiểm tra.')
                }
              },
            },
          ]}
        >
          {(fields, { add, remove }, { errors: listErrors }) => (
            <>
              {fields.map((field, index) => (
                <Flex key={field.key} gap={8} align="start">
                  <Form.Item name={field.name} style={{ flex: 1, marginBottom: 8 }}>
                    <Input maxLength={200} aria-label={`Mục kiểm tra ${index + 1}`} placeholder={`Mục ${index + 1}`} />
                  </Form.Item>
                  <Button
                    icon={<DeleteOutlined />}
                    aria-label={`Xóa mục ${index + 1}`}
                    disabled={fields.length === 1}
                    onClick={() => remove(field.name)}
                  />
                </Flex>
              ))}
              <Form.ErrorList errors={listErrors} />
              <Button type="dashed" icon={<PlusOutlined />} disabled={fields.length >= MAX_ITEMS} onClick={() => add('')} style={{ marginBottom: 16 }}>
                Thêm mục
              </Button>
            </>
          )}
        </Form.List>
        {plan ? (
          <Form.Item name="isActive" label="Đang dùng" valuePropName="checked" extra="Ngưng: không sinh phiếu mới (phiếu đã sinh vẫn làm được).">
            <Switch />
          </Form.Item>
        ) : null}
      </Form>
    </Modal>
  )
}

/** Danh sách kế hoạch bảo trì (Phòng CNTT thêm, sửa; kỹ thuật viên, lãnh đạo xem). */
export function MaintenancePlansTab({ manage }: { manage: boolean }) {
  const plans = useMaintenancePlans()
  const [editing, setEditing] = useState<MaintenancePlan | null | undefined>(undefined)
  const columns: TableColumnsType<MaintenancePlan> = [
    {
      title: 'Kế hoạch',
      render: (_, row) => (
        <>
          <div>{row.name}</div>
          <Typography.Text type="secondary" style={{ fontSize: 12 }}>
            {`${row.items.length} mục kiểm tra`}
          </Typography.Text>
        </>
      ),
    },
    // Bảng vừa màn hình 1366 px có menu bên trái (quyết định 77): khoa ghi dưới loại thiết bị; thời gian, số ngày sinh phiếu trước
    // ghi dưới chu kỳ.
    {
      title: 'Loại thiết bị, khoa',
      render: (_, row) => (
        <>
          <div>{row.typeName}</div>
          <Typography.Text type="secondary" style={{ fontSize: 12 }}>
            {row.departmentName ?? 'Mọi khoa'}
          </Typography.Text>
        </>
      ),
    },
    {
      title: 'Chu kỳ, thời gian',
      render: (_, row) => {
        const period = row.endDate ? `${formatDate(row.startDate)} – ${formatDate(row.endDate)}` : `Từ ${formatDate(row.startDate)}`
        return (
          <>
            <div>{intervalLabel(row.intervalMonths)}</div>
            <Typography.Text type="secondary" style={{ fontSize: 12 }}>
              {`${period}, sinh phiếu trước ${row.leadDays} ngày`}
            </Typography.Text>
          </>
        )
      },
    },
    { title: <span style={{ whiteSpace: 'nowrap' }}>Thiết bị</span>, dataIndex: 'assetCount', align: 'right' },
    { title: 'Phiếu chưa làm', dataIndex: 'openOrders', align: 'right' },
    { title: 'Trạng thái', render: (_, row) => (row.isActive ? <Tag color="success">Đang dùng</Tag> : <Tag>Ngưng</Tag>) },
    ...(manage
      ? [
          {
            title: '',
            render: (_: unknown, row: MaintenancePlan) => (
              <Button size="small" onClick={() => setEditing(row)}>
                Sửa
              </Button>
            ),
          },
        ]
      : []),
  ]
  return (
    <>
      {plans.isError ? <Alert type="error" showIcon title={errorMessage(plans.error)} style={{ marginBottom: 16 }} /> : null}
      {manage ? (
        <Button type="primary" icon={<PlusOutlined />} style={{ marginBottom: 12 }} onClick={() => setEditing(null)}>
          Thêm kế hoạch
        </Button>
      ) : null}
      <Table
        rowKey="id"
        columns={columns}
        dataSource={plans.data}
        loading={plans.isPending}
        pagination={false}
        // Chữ dài xuống dòng để bảng vừa màn hình 1366 px có menu bên trái; màn hình hẹp hơn 860 px mới cuộn ngang.
        scroll={{ x: 860 }}
        locale={{ emptyText: 'Chưa có kế hoạch bảo trì.' }}
      />
      {editing !== undefined ? <PlanModal plan={editing} onClose={() => setEditing(undefined)} /> : null}
    </>
  )
}
