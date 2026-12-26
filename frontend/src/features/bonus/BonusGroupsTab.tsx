import { DeleteOutlined, EditOutlined, PlusOutlined } from '@ant-design/icons'
import { useMutation } from '@tanstack/react-query'
import { Alert, App, Button, Form, Input, InputNumber, Modal, Popconfirm, Radio, Select, Space, Switch, Table, Tag, Typography, type TableColumnsType } from 'antd'
import { useState } from 'react'
import { useDepartments } from '../../api/admin'
import {
  BONUS_GROUP_NAME_MAX_LENGTH,
  BONUS_GROUP_SORT_MAX,
  BONUS_PAGES,
  BONUS_PAGE_LABELS,
  bonusApi,
  useBonusGroups,
  type BonusGroup,
  type BonusGroupInput,
  type BonusPageCode,
} from '../../api/bonus'
import { ApiError } from '../../api/http'
import { applyServerFieldErrors, errorMessage } from '../../utils/formErrors'
import { useBonusSaved } from './bonusHelpers'

/**
 * Nhóm của bảng thu nhập tăng thêm: tên, trang (TH1 hoặc TH2), thứ tự, các khoa/phòng mặc định thuộc nhóm. Người có nhóm riêng (thẻ
 * Nhân viên) theo nhóm riêng; còn lại theo nhóm của khoa/phòng chính; khoa/phòng chưa xếp nhóm nằm ở "Chưa xếp nhóm" cuối trang TH1.
 * Bảng đã lập giữ nhóm lúc lập; lập lại thì theo nhóm mới.
 */
export function BonusGroupsTab({ canManage }: { canManage: boolean }) {
  const groups = useBonusGroups()
  const [editing, setEditing] = useState<BonusGroup | 'new' | null>(null)
  const saved = useBonusSaved()
  const { message } = App.useApp()
  const remove = useMutation({
    mutationFn: (id: string) => bonusApi.deleteGroup(id),
    onSuccess: () => {
      saved()
      void message.success('Đã xóa nhóm.')
    },
    onError: (e) => void message.error(errorMessage(e)),
  })
  const columns: TableColumnsType<BonusGroup> = [
    { title: 'Tên nhóm', dataIndex: 'name', width: 260 },
    { title: 'Trang', width: 80, render: (_, g) => BONUS_PAGE_LABELS[g.page] },
    { title: 'Thứ tự', dataIndex: 'sortOrder', width: 80, align: 'right' },
    {
      title: 'Khoa/phòng mặc định',
      render: (_, g) =>
        g.departments.length > 0 ? g.departments.map((d) => d.departmentName).join('; ') : <Typography.Text type="secondary">Chưa có</Typography.Text>,
    },
    { title: 'Người có nhóm riêng', dataIndex: 'peopleCount', width: 160, align: 'right' },
    { title: 'Trạng thái', width: 120, render: (_, g) => (g.isActive ? <Tag color="green">Đang dùng</Tag> : <Tag>Ngưng dùng</Tag>) },
    ...(canManage
      ? [
          {
            title: '',
            width: 170,
            render: (_: unknown, g: BonusGroup) => (
              <Space>
                <Button size="small" icon={<EditOutlined />} aria-label={`Sửa nhóm ${g.name}`} onClick={() => setEditing(g)}>
                  Sửa
                </Button>
                <Popconfirm
                  title={`Xóa nhóm ${g.name}?`}
                  description="Chỉ xóa được nhóm không còn ai chọn làm nhóm riêng. Khoa/phòng của nhóm trở về chưa xếp nhóm; bảng đã lập không đổi."
                  okText="Xóa"
                  cancelText="Không"
                  onConfirm={() => remove.mutate(g.id)}
                >
                  <Button size="small" danger icon={<DeleteOutlined />} aria-label={`Xóa nhóm ${g.name}`}>
                    Xóa
                  </Button>
                </Popconfirm>
              </Space>
            ),
          },
        ]
      : []),
  ]
  return (
    <>
      <Space style={{ marginBottom: 12 }} wrap>
        {canManage ? (
          <Button type="primary" icon={<PlusOutlined />} onClick={() => setEditing('new')}>
            Thêm nhóm
          </Button>
        ) : null}
        <Typography.Text type="secondary">
          Nhóm in theo trang rồi theo thứ tự. Khoa/phòng chưa xếp nhóm nằm ở "Chưa xếp nhóm" cuối trang TH1.
        </Typography.Text>
      </Space>
      {groups.isError ? <Alert type="error" showIcon title={errorMessage(groups.error)} style={{ marginBottom: 12 }} /> : null}
      <Table rowKey="id" size="small" columns={columns} dataSource={groups.data} loading={groups.isLoading} pagination={false} scroll={{ x: 1100 }} />
      {editing ? <GroupModal group={editing === 'new' ? null : editing} groups={groups.data ?? []} onClose={() => setEditing(null)} /> : null}
    </>
  )
}

interface GroupValues {
  name: string
  page: BonusPageCode
  sortOrder: number
  departmentIds: string[]
  isActive: boolean
}

function GroupModal({ group, groups, onClose }: { group: BonusGroup | null; groups: BonusGroup[]; onClose: () => void }) {
  const [form] = Form.useForm<GroupValues>()
  const [error, setError] = useState<string | null>(null)
  const departments = useDepartments(false)
  const saved = useBonusSaved()
  const { message } = App.useApp()
  const save = useMutation({
    mutationFn: (values: GroupValues) => {
      const input: BonusGroupInput = {
        name: values.name.trim(),
        page: values.page,
        sortOrder: values.sortOrder,
        departmentIds: values.departmentIds ?? [],
        isActive: values.isActive,
      }
      return group ? bonusApi.updateGroup(group.id, input) : bonusApi.createGroup(input)
    },
    onSuccess: () => {
      saved()
      void message.success(group ? 'Đã lưu nhóm.' : 'Đã thêm nhóm.')
      onClose()
    },
    onError: (e) => setError(e instanceof ApiError && applyServerFieldErrors(form, e) ? null : errorMessage(e)),
  })
  // Khoa/phòng đang thuộc nhóm khác: ghi rõ để người dùng bỏ khỏi nhóm đó trước.
  const owner = new Map(groups.filter((g) => g.id !== group?.id).flatMap((g) => g.departments.map((d) => [d.departmentId, g.name] as const)))
  const known = new Map([
    ...(group?.departments ?? []).map((d) => [d.departmentId, d.departmentName] as const),
    ...(departments.data ?? []).map((d) => [d.id, d.name] as const),
  ])
  const options = [...known.entries()].map(([value, name]) => ({
    value,
    label: owner.has(value) ? `${name} (đang thuộc nhóm ${owner.get(value)})` : name,
    disabled: owner.has(value),
  }))
  return (
    <Modal
      open
      title={group ? `Sửa nhóm ${group.name}` : 'Thêm nhóm'}
      okText="Lưu"
      cancelText="Đóng"
      confirmLoading={save.isPending}
      onOk={() => form.submit()}
      onCancel={onClose}
      destroyOnHidden
    >
      {error ? <Alert type="error" showIcon title={error} style={{ marginBottom: 12 }} /> : null}
      <Form
        form={form}
        layout="vertical"
        onFinish={(values) => {
          setError(null)
          save.mutate(values)
        }}
        initialValues={
          group
            ? { name: group.name, page: group.page, sortOrder: group.sortOrder, departmentIds: group.departments.map((d) => d.departmentId), isActive: group.isActive }
            : { page: 'Th1', sortOrder: (Math.max(0, ...groups.map((g) => g.sortOrder)) + 10) % (BONUS_GROUP_SORT_MAX + 1), departmentIds: [], isActive: true }
        }
      >
        <Form.Item name="name" label="Tên nhóm" rules={[{ required: true, whitespace: true, message: 'Nhập tên nhóm.' }]}>
          <Input maxLength={BONUS_GROUP_NAME_MAX_LENGTH} />
        </Form.Item>
        <Space align="start" wrap size="large">
          <Form.Item name="page" label="Trang" rules={[{ required: true, message: 'Chọn trang TH1 hoặc TH2.' }]}>
            <Radio.Group options={BONUS_PAGES.map((p) => ({ value: p, label: BONUS_PAGE_LABELS[p] }))} />
          </Form.Item>
          <Form.Item name="sortOrder" label="Thứ tự" rules={[{ required: true, message: 'Nhập thứ tự.' }]}>
            <InputNumber min={0} max={BONUS_GROUP_SORT_MAX} precision={0} style={{ width: 120 }} />
          </Form.Item>
        </Space>
        <Form.Item name="departmentIds" label="Khoa/phòng mặc định" extra="Nhân viên có khoa/phòng chính ở đây thuộc nhóm này, trừ người có nhóm riêng.">
          <Select mode="multiple" allowClear showSearch optionFilterProp="label" placeholder="Chọn khoa/phòng" loading={departments.isLoading} options={options} />
        </Form.Item>
        <Form.Item name="isActive" label="Đang dùng" valuePropName="checked">
          <Switch />
        </Form.Item>
      </Form>
    </Modal>
  )
}
