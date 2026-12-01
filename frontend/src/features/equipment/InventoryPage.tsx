import { PlusOutlined } from '@ant-design/icons'
import { useMutation, useQueryClient } from '@tanstack/react-query'
import { Alert, App, Button, Card, Checkbox, Form, Input, Modal, Progress, Select, Table, Tag, Typography, type TableColumnsType } from 'antd'
import { useState } from 'react'
import { Link, useNavigate } from 'react-router'
import { useDepartments } from '../../api/admin'
import { inventoryApi, inventoryKeys, useInventories, type InventoryAuditListItem } from '../../api/equipmentInventory'
import { PageHeader } from '../../components/PageHeader'
import { formatDateTime } from '../../utils/format'
import { errorMessage } from '../../utils/formErrors'
import { applyFieldErrors, useEquipmentAccess } from './equipmentAccess'

interface OpenValues {
  name: string
  departmentIds?: string[]
  includeWarehouse?: boolean
  note?: string
}

/** Lập đợt kiểm kê: chọn khoa (và/hoặc kho Phòng CNTT); không chọn gì là toàn viện. Lúc lập chốt danh sách tài sản trên sổ. */
function OpenModal({ onClose }: { onClose: () => void }) {
  const [form] = Form.useForm<OpenValues>()
  const [errors, setErrors] = useState<string[]>([])
  const departments = useDepartments(true)
  const queryClient = useQueryClient()
  const navigate = useNavigate()
  const { message } = App.useApp()
  const chosen = Form.useWatch('departmentIds', form) ?? []
  const warehouse = Form.useWatch('includeWarehouse', form) ?? false
  const open = useMutation({
    mutationFn: (values: OpenValues) =>
      inventoryApi.open({
        name: values.name.trim(),
        departmentIds: values.departmentIds ?? [],
        includeWarehouse: values.includeWarehouse ?? false,
        note: values.note?.trim() || null,
      }),
    onMutate: () => setErrors([]),
    onSuccess: (audit) => {
      queryClient.setQueryData(inventoryKeys.audit(audit.id), audit)
      void queryClient.invalidateQueries({ queryKey: inventoryKeys.list })
      void message.success(`Đã lập đợt kiểm kê: ${audit.lines.length} tài sản trên sổ.`)
      onClose()
      void navigate(`/thiet-bi/kiem-ke/${audit.id}`)
    },
    onError: (error) => setErrors(applyFieldErrors(form, error)),
  })
  return (
    <Modal open title="Lập đợt kiểm kê" okText="Lập đợt" onOk={() => form.submit()} confirmLoading={open.isPending} onCancel={onClose} destroyOnHidden>
      {errors.length > 0 ? <Alert type="error" showIcon title={errors.join(' ')} style={{ marginBottom: 16 }} /> : null}
      <Form form={form} layout="vertical" requiredMark={false} onFinish={(values) => open.mutate(values)}>
        <Form.Item name="name" label="Tên đợt" rules={[{ required: true, whitespace: true, message: 'Nhập tên đợt kiểm kê.' }]}>
          <Input maxLength={200} placeholder="Ví dụ: Kiểm kê cuối năm 2026" />
        </Form.Item>
        <Form.Item name="departmentIds" label="Khoa">
          <Select
            mode="multiple"
            allowClear
            optionFilterProp="label"
            placeholder="Toàn viện"
            options={(departments.data ?? []).map((d) => ({ value: d.id, label: d.isActive ? d.name : `${d.name} (ngưng)` }))}
          />
        </Form.Item>
        <Form.Item name="includeWarehouse" valuePropName="checked">
          <Checkbox>Gồm kho thiết bị</Checkbox>
        </Form.Item>
        <Typography.Paragraph type="secondary">
          {chosen.length === 0 && !warehouse
            ? 'Phạm vi: toàn viện (mọi khoa và kho thiết bị).'
            : 'Phạm vi: các khoa đã chọn' + (warehouse ? ' và kho thiết bị.' : '.')}{' '}
          Lúc lập đợt, phần mềm chốt danh sách tài sản trên sổ để đối chiếu.
        </Typography.Paragraph>
        <Form.Item name="note" label="Ghi chú" extra="Ví dụ: số quyết định thành lập tổ kiểm kê.">
          <Input.TextArea maxLength={1000} autoSize={{ minRows: 2, maxRows: 4 }} />
        </Form.Item>
      </Form>
    </Modal>
  )
}

/** Kiểm kê thiết bị CNTT (quyết định 70, phần 70c): danh sách đợt, tiến độ; Phòng CNTT lập đợt. */
export function InventoryPage() {
  const inventories = useInventories()
  const access = useEquipmentAccess()
  const [opening, setOpening] = useState(false)
  const columns: TableColumnsType<InventoryAuditListItem> = [
    { title: 'Đợt kiểm kê', render: (_, row) => <Link to={`/thiet-bi/kiem-ke/${row.id}`}>{row.name}</Link> },
    { title: 'Phạm vi', dataIndex: 'scopeLabel' },
    {
      title: 'Lập',
      render: (_, row) => (
        <>
          <div style={{ whiteSpace: 'nowrap' }}>{formatDateTime(row.createdAtUtc)}</div>
          <Typography.Text type="secondary" style={{ fontSize: 12 }}>
            {row.createdByName}
          </Typography.Text>
        </>
      ),
    },
    {
      title: 'Trạng thái',
      render: (_, row) =>
        row.status === 'Open' ? (
          <Tag color="processing">Đang kiểm kê</Tag>
        ) : (
          // Giờ khóa sổ ghi dưới nhãn (nhãn không xuống dòng, để cả giờ trong nhãn thì cột quá rộng).
          <>
            <Tag>Đã khóa sổ</Tag>
            <div style={{ whiteSpace: 'nowrap' }}>
              <Typography.Text type="secondary" style={{ fontSize: 12 }}>
                {formatDateTime(row.closedAtUtc)}
              </Typography.Text>
            </div>
          </>
        ),
    },
    {
      title: 'Đã kiểm',
      render: (_, row) => (
        <div style={{ minWidth: 160 }}>
          <Progress percent={row.listed === 0 ? 0 : Math.round((row.found * 100) / row.listed)} size="small" />
          <Typography.Text type="secondary" style={{ fontSize: 12 }}>{`${row.found}/${row.listed} tài sản`}</Typography.Text>
        </div>
      ),
    },
    { title: 'Thừa', dataIndex: 'extra', align: 'right' },
  ]
  return (
    <>
      <PageHeader
        title="Kiểm kê thiết bị"
        extra={
          access.manage ? (
            <Button type="primary" icon={<PlusOutlined />} onClick={() => setOpening(true)}>
              Lập đợt kiểm kê
            </Button>
          ) : null
        }
      />
      <Typography.Paragraph type="secondary">
        Tổ kiểm kê mở đợt, quét tem QR trên thiết bị bằng camera điện thoại, máy tính bảng hoặc máy quét 2D. Kết quả không tự sửa hồ sơ
        tài sản: phòng quản lý thiết bị xử lý chênh lệch sau khi khóa sổ.
      </Typography.Paragraph>
      <Card>
        {inventories.isError ? <Alert type="error" showIcon title={errorMessage(inventories.error)} style={{ marginBottom: 16 }} /> : null}
        <Table
          rowKey="id"
          columns={columns}
          dataSource={inventories.data}
          loading={inventories.isPending}
          pagination={{ pageSize: 20, hideOnSinglePage: true, showSizeChanger: false }}
          // Chữ dài xuống dòng để bảng vừa màn hình 1366 px có menu bên trái; màn hình hẹp hơn 800 px mới cuộn ngang.
          scroll={{ x: 800 }}
          locale={{ emptyText: 'Chưa có đợt kiểm kê.' }}
        />
      </Card>
      {opening ? <OpenModal onClose={() => setOpening(false)} /> : null}
    </>
  )
}
