import { EditOutlined, PlusOutlined } from '@ant-design/icons'
import { useMutation, useQueryClient } from '@tanstack/react-query'
import { Alert, App, Button, Card, Form, Input, Modal, Switch, Table, Tag, Typography, type TableColumnsType } from 'antd'
import { useState } from 'react'
import { sampleApi, sampleKeys, useSampleUnits, type SampleUnit, type SampleUnitInput } from '../../api/sampleRegistrations'
import { useAuth } from '../../auth/authContext'
import { Permissions } from '../../auth/permissions'
import { PageHeader } from '../../components/PageHeader'
import { errorMessage } from '../../utils/formErrors'

/** Mã đơn vị như máy chủ: chữ không dấu, chữ số, dấu chấm, gạch ngang, gạch dưới; bắt đầu bằng chữ hoặc số; tối đa 20 ký tự. */
const CODE_PATTERN = /^[A-Za-z0-9][A-Za-z0-9._-]{0,19}$/

/**
 * Danh mục đơn vị gửi mẫu (quyết định 118): bộ phận nhận mẫu thêm, sửa, ngưng dùng đơn vị. Tài khoản của đơn vị do quản trị tạo ở
 * Quản trị → Người dùng (vai trò Đơn vị gửi mẫu CLS, chọn đơn vị). Đơn vị ngưng dùng thì tài khoản của đơn vị không lập phiếu mới được.
 */
export function SampleUnitsPage() {
  const { hasPermission } = useAuth()
  const canManage = hasPermission(Permissions.SamplesManage)
  const { data, isPending, isError, error } = useSampleUnits()
  // undefined: đóng; null: thêm mới; đơn vị: sửa.
  const [editing, setEditing] = useState<SampleUnit | null | undefined>(undefined)

  const columns: TableColumnsType<SampleUnit> = [
    { title: 'Mã', dataIndex: 'code', width: 100 },
    { title: 'Tên đơn vị', dataIndex: 'name', width: 240 },
    { title: 'Ghi chú', dataIndex: 'note', render: (note: string | null) => note ?? '—' },
    { title: 'Số tài khoản', dataIndex: 'accountCount', width: 110, align: 'right' },
    {
      title: 'Trạng thái',
      dataIndex: 'isActive',
      width: 115,
      render: (active: boolean) => (active ? <Tag color="green">Đang dùng</Tag> : <Tag>Ngưng dùng</Tag>),
    },
    ...(canManage
      ? [
          {
            title: '',
            key: 'actions',
            width: 90,
            render: (_: unknown, unit: SampleUnit) => (
              <Button size="small" icon={<EditOutlined />} onClick={() => setEditing(unit)}>
                Sửa
              </Button>
            ),
          },
        ]
      : []),
  ]

  return (
    <>
      <PageHeader
        title="Đơn vị gửi mẫu"
        extra={
          canManage && (
            <Button type="primary" icon={<PlusOutlined />} onClick={() => setEditing(null)}>
              Thêm đơn vị
            </Button>
          )
        }
      />
      <Typography.Paragraph type="secondary">
        Mỗi đơn vị gửi mẫu cần ít nhất một tài khoản: quản trị tạo ở Quản trị → Người dùng, chọn vai trò Đơn vị gửi mẫu CLS và đơn vị. Tài
        khoản của đơn vị chỉ thấy phiếu của đơn vị mình.
      </Typography.Paragraph>
      <Card>
        {isError && <Alert type="error" showIcon title={errorMessage(error)} style={{ marginBottom: 16 }} />}
        <Table<SampleUnit>
          rowKey="id"
          columns={columns}
          dataSource={data}
          loading={isPending}
          pagination={false}
          scroll={{ x: 840 }}
          locale={{ emptyText: 'Chưa có đơn vị gửi mẫu nào.' }}
        />
      </Card>
      {editing !== undefined && <UnitModal unit={editing} onClose={() => setEditing(undefined)} />}
    </>
  )
}

function UnitModal({ unit, onClose }: { unit: SampleUnit | null; onClose: () => void }) {
  const [form] = Form.useForm<SampleUnitInput>()
  const queryClient = useQueryClient()
  const { message } = App.useApp()
  const [saveError, setSaveError] = useState<string | null>(null)
  const save = useMutation({
    mutationFn: (values: SampleUnitInput) => {
      const input: SampleUnitInput = {
        code: values.code.trim().toUpperCase(),
        name: values.name.trim(),
        note: values.note?.trim() || null,
        isActive: values.isActive,
      }
      return unit ? sampleApi.updateUnit(unit.id, input) : sampleApi.createUnit(input)
    },
    onSuccess: async () => {
      await queryClient.invalidateQueries({ queryKey: sampleKeys.units })
      message.success(unit ? 'Đã cập nhật đơn vị gửi mẫu.' : 'Đã thêm đơn vị gửi mẫu.')
      onClose()
    },
    onError: (e) => setSaveError(errorMessage(e)),
  })

  return (
    <Modal
      open
      title={unit ? `Sửa đơn vị ${unit.code}` : 'Thêm đơn vị gửi mẫu'}
      okText="Lưu"
      cancelText="Hủy"
      confirmLoading={save.isPending}
      onOk={() => form.submit()}
      onCancel={onClose}
    >
      <Form<SampleUnitInput>
        form={form}
        layout="vertical"
        initialValues={unit ? { code: unit.code, name: unit.name, note: unit.note, isActive: unit.isActive } : { isActive: true }}
        onFinish={(values) => {
          setSaveError(null)
          save.mutate(values)
        }}
      >
        <Form.Item
          label="Mã đơn vị"
          name="code"
          normalize={(value?: string) => value?.toUpperCase()}
          extra="Ví dụ DV01. Dùng khi lọc, xuất danh sách theo đơn vị."
          rules={[
            { required: true, whitespace: true, message: 'Nhập mã đơn vị.' },
            {
              pattern: CODE_PATTERN,
              message: 'Mã tối đa 20 ký tự, gồm chữ không dấu, chữ số, dấu chấm, gạch ngang hoặc gạch dưới, bắt đầu bằng chữ hoặc số.',
            },
          ]}
        >
          <Input maxLength={20} autoComplete="off" />
        </Form.Item>
        <Form.Item
          label="Tên đơn vị"
          name="name"
          rules={[
            { required: true, whitespace: true, message: 'Nhập tên đơn vị.' },
            { max: 200, message: 'Tên đơn vị tối đa 200 ký tự.' },
          ]}
        >
          <Input autoComplete="off" />
        </Form.Item>
        <Form.Item label="Ghi chú" name="note" rules={[{ max: 500, message: 'Ghi chú tối đa 500 ký tự.' }]}>
          <Input.TextArea autoSize={{ minRows: 2, maxRows: 5 }} placeholder="Địa chỉ, người liên hệ, hợp đồng…" />
        </Form.Item>
        <Form.Item
          label="Đang dùng"
          name="isActive"
          valuePropName="checked"
          extra="Tắt khi đơn vị ngưng gửi mẫu: tài khoản của đơn vị không lập phiếu mới được, phiếu đã lập vẫn giữ."
        >
          <Switch />
        </Form.Item>
        {saveError && <Alert type="error" showIcon title={saveError} />}
      </Form>
    </Modal>
  )
}
