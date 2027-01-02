import { EditOutlined, PlusOutlined } from '@ant-design/icons'
import { useMutation } from '@tanstack/react-query'
import { Alert, App, Button, Checkbox, Empty, Form, Input, InputNumber, Modal, Select, Switch, Table, Tabs, Tag, Typography, type TableColumnsType } from 'antd'
import { useState } from 'react'
import { useSearchParams } from 'react-router'
import {
  MEETING_LIMITS,
  meetingsApi,
  useMeetingGroups,
  useMeetingRooms,
  useMeetingScreenAccounts,
  type MeetingGroup,
  type MeetingGroupInput,
  type MeetingRoom,
  type MeetingRoomInput,
} from '../../api/meetings'
import { PageHeader } from '../../components/PageHeader'
import { errorMessage } from '../../utils/formErrors'
import { personOption } from './meetingHelpers'
import { meetingFormErrors, useMeetingSaved } from './meetingMutations'
import { PersonSelect } from './MeetingParts'

const text = (value: string | null | undefined) => (value?.trim() ? value.trim() : null)

/**
 * Phòng họp và nhóm mời (Phòng HCQT, quyết định 85a): danh mục phòng họp (tên, vị trí, số chỗ, thiết bị; ngưng sử dụng thì không đặt
 * được nữa; tài khoản màn hình đặt tại phòng, quyết định 85b) và nhóm mời dự họp đặt sẵn (ví dụ Ban Giám đốc, Hội đồng thuốc và điều
 * trị) để mời cả nhóm một lần.
 */
export function MeetingCatalogPage() {
  const [params, setParams] = useSearchParams()
  const tab = params.get('tab') === 'nhom' ? 'groups' : 'rooms'
  return (
    <>
      <PageHeader title="Phòng họp và nhóm mời" />
      <Tabs
        activeKey={tab}
        onChange={(key) => setParams(key === 'groups' ? { tab: 'nhom' } : {}, { replace: true })}
        items={[
          { key: 'rooms', label: 'Phòng họp', children: <RoomsTab /> },
          { key: 'groups', label: 'Nhóm mời dự họp', children: <GroupsTab /> },
        ]}
      />
    </>
  )
}

function ActiveTag({ active }: { active: boolean }) {
  return active ? <Tag color="success">Đang sử dụng</Tag> : <Tag>Ngưng sử dụng</Tag>
}

function RoomsTab() {
  const rooms = useMeetingRooms(true)
  const screens = useMeetingScreenAccounts()
  const [editing, setEditing] = useState<MeetingRoom | 'new' | null>(null)
  const rows = rooms.data ?? []
  const screenNames = new Map((screens.data ?? []).map((a) => [a.userId, a.fullName]))
  const columns: TableColumnsType<MeetingRoom> = [
    { title: 'Tên phòng', dataIndex: 'name', width: 200 },
    { title: 'Vị trí', dataIndex: 'location', width: 200, render: (v: string | null) => v ?? '—' },
    { title: 'Số chỗ', dataIndex: 'capacity', width: 90, align: 'right', render: (v: number | null) => v ?? '—' },
    { title: 'Thiết bị', dataIndex: 'equipment', render: (v: string | null) => v ?? '—' },
    {
      title: 'Màn hình tại phòng',
      width: 200,
      render: (_, row) => (row.screenUserId ? (screenNames.get(row.screenUserId) ?? 'Có') : '—'),
    },
    { title: 'Trạng thái', width: 140, render: (_, row) => <ActiveTag active={row.isActive} /> },
    {
      title: '',
      width: 80,
      render: (_, row) => (
        <Button size="small" type="link" icon={<EditOutlined />} onClick={() => setEditing(row)}>
          Sửa
        </Button>
      ),
    },
  ]
  return (
    <>
      <Button type="primary" icon={<PlusOutlined />} onClick={() => setEditing('new')} style={{ marginBottom: 12 }}>
        Thêm phòng họp
      </Button>
      {rooms.isError ? <Alert type="error" showIcon title={errorMessage(rooms.error)} style={{ marginBottom: 12 }} /> : null}
      <Table
        rowKey="id"
        columns={columns}
        dataSource={rows}
        loading={rooms.isFetching}
        pagination={false}
        scroll={{ x: 900 }}
        locale={{ emptyText: <Empty image={Empty.PRESENTED_IMAGE_SIMPLE} description="Chưa có phòng họp nào." /> }}
      />
      {editing ? <RoomModal room={editing === 'new' ? null : editing} onClose={() => setEditing(null)} /> : null}
    </>
  )
}

function RoomModal({ room, onClose }: { room: MeetingRoom | null; onClose: () => void }) {
  const [form] = Form.useForm<MeetingRoomInput>()
  const [errors, setErrors] = useState<string[]>([])
  const saved = useMeetingSaved()
  const { message } = App.useApp()
  const screens = useMeetingScreenAccounts()
  // Tài khoản đang gán cho phòng khác thì không chọn được (mỗi tài khoản màn hình một phòng).
  const screenOptions = (screens.data ?? []).map((a) => {
    const elsewhere = a.roomId !== null && a.roomId !== room?.id
    return {
      value: a.userId,
      label: `${a.fullName} (${a.userName})${elsewhere ? ` – đang gán ${a.roomName ?? 'phòng khác'}` : ''}`,
      disabled: elsewhere,
    }
  })
  const mutation = useMutation({
    mutationFn: (v: MeetingRoomInput) => {
      const input: MeetingRoomInput = {
        name: v.name.trim(),
        location: text(v.location),
        capacity: v.capacity ?? null,
        equipment: text(v.equipment),
        note: text(v.note),
        isActive: v.isActive,
        screenUserId: v.screenUserId ?? null,
      }
      return room ? meetingsApi.updateRoom(room.id, input) : meetingsApi.createRoom(input)
    },
    onMutate: () => setErrors([]),
    onSuccess: (result) => {
      saved()
      void message.success(room ? `Đã lưu ${result.name}.` : `Đã thêm ${result.name}.`)
      onClose()
    },
    onError: (error) => setErrors(meetingFormErrors(form, error)),
  })
  return (
    <Modal
      open
      title={room ? `Sửa ${room.name}` : 'Thêm phòng họp'}
      okText="Lưu"
      cancelText="Đóng"
      onOk={() => form.submit()}
      confirmLoading={mutation.isPending}
      onCancel={onClose}
      destroyOnHidden
    >
      {errors.length > 0 ? <Alert type="error" showIcon title={errors.join(' ')} style={{ marginBottom: 16 }} /> : null}
      <Form<MeetingRoomInput>
        form={form}
        layout="vertical"
        requiredMark={false}
        initialValues={
          room
            ? { ...room, location: room.location ?? '', equipment: room.equipment ?? '', note: room.note ?? '' }
            : { name: '', location: '', capacity: null, equipment: '', note: '', isActive: true, screenUserId: null }
        }
        onFinish={(v) => mutation.mutate(v)}
      >
        <Form.Item name="name" label="Tên phòng họp" rules={[{ required: true, whitespace: true, message: 'Nhập tên phòng họp.' }]}>
          <Input maxLength={MEETING_LIMITS.roomName} />
        </Form.Item>
        <Form.Item name="location" label="Vị trí">
          <Input maxLength={MEETING_LIMITS.roomLocation} placeholder="Ví dụ: Tầng 3, nhà A" />
        </Form.Item>
        <Form.Item name="capacity" label="Số chỗ ngồi">
          <InputNumber min={1} max={MEETING_LIMITS.roomCapacity} precision={0} style={{ width: 160 }} />
        </Form.Item>
        <Form.Item name="equipment" label="Thiết bị">
          <Input.TextArea rows={2} maxLength={MEETING_LIMITS.roomEquipment} placeholder="Ví dụ: máy chiếu, micro, màn hình họp trực tuyến" />
        </Form.Item>
        <Form.Item name="note" label="Ghi chú">
          <Input.TextArea rows={2} maxLength={MEETING_LIMITS.note} />
        </Form.Item>
        <Form.Item
          name="screenUserId"
          label="Tài khoản màn hình tại phòng"
          extra="Tài khoản có vai trò Màn hình phòng họp, mở trên máy tính bảng hoặc TV đặt tại phòng: hiện lịch trong ngày và mã QR điểm danh của cuộc họp đang diễn ra."
        >
          <Select allowClear showSearch optionFilterProp="label" placeholder="Không có màn hình" loading={screens.isPending} options={screenOptions} />
        </Form.Item>
        <Form.Item name="isActive" label="Đang sử dụng" valuePropName="checked" extra="Ngưng sử dụng thì không đặt được phòng này nữa; cuộc họp đã đặt giữ nguyên.">
          <Switch />
        </Form.Item>
      </Form>
    </Modal>
  )
}

function GroupsTab() {
  const groups = useMeetingGroups(true)
  const [editing, setEditing] = useState<MeetingGroup | 'new' | null>(null)
  const rows = groups.data ?? []
  const columns: TableColumnsType<MeetingGroup> = [
    { title: 'Tên nhóm', dataIndex: 'name', width: 240 },
    {
      title: 'Thành viên',
      render: (_, row) => (
        <Typography.Paragraph ellipsis={{ rows: 2, tooltip: row.members.map((m) => m.fullName).join(', ') }} style={{ margin: 0 }}>
          {row.members.length} người: {row.members.map((m) => m.fullName).join(', ')}
        </Typography.Paragraph>
      ),
    },
    { title: 'Ghi chú', dataIndex: 'note', width: 200, render: (v: string | null) => v ?? '—' },
    { title: 'Trạng thái', width: 140, render: (_, row) => <ActiveTag active={row.isActive} /> },
    {
      title: '',
      width: 80,
      render: (_, row) => (
        <Button size="small" type="link" icon={<EditOutlined />} onClick={() => setEditing(row)}>
          Sửa
        </Button>
      ),
    },
  ]
  return (
    <>
      <Button type="primary" icon={<PlusOutlined />} onClick={() => setEditing('new')} style={{ marginBottom: 12 }}>
        Thêm nhóm
      </Button>
      {groups.isError ? <Alert type="error" showIcon title={errorMessage(groups.error)} style={{ marginBottom: 12 }} /> : null}
      <Table
        rowKey="id"
        columns={columns}
        dataSource={rows}
        loading={groups.isFetching}
        pagination={false}
        scroll={{ x: 900 }}
        locale={{ emptyText: <Empty image={Empty.PRESENTED_IMAGE_SIMPLE} description="Chưa có nhóm mời nào." /> }}
      />
      {editing ? <GroupModal group={editing === 'new' ? null : editing} onClose={() => setEditing(null)} /> : null}
    </>
  )
}

function GroupModal({ group, onClose }: { group: MeetingGroup | null; onClose: () => void }) {
  const [form] = Form.useForm<MeetingGroupInput>()
  const [errors, setErrors] = useState<string[]>([])
  const saved = useMeetingSaved()
  const { message } = App.useApp()
  const mutation = useMutation({
    mutationFn: (v: MeetingGroupInput) => {
      const input: MeetingGroupInput = { name: v.name.trim(), note: text(v.note), memberIds: v.memberIds ?? [], isActive: v.isActive }
      return group ? meetingsApi.updateGroup(group.id, input) : meetingsApi.createGroup(input)
    },
    onMutate: () => setErrors([]),
    onSuccess: (result) => {
      saved()
      void message.success(group ? `Đã lưu nhóm ${result.name}.` : `Đã thêm nhóm ${result.name}.`)
      onClose()
    },
    onError: (error) => setErrors(meetingFormErrors(form, error)),
  })
  return (
    <Modal
      open
      title={group ? `Sửa nhóm ${group.name}` : 'Thêm nhóm mời dự họp'}
      okText="Lưu"
      cancelText="Đóng"
      width={640}
      onOk={() => form.submit()}
      confirmLoading={mutation.isPending}
      onCancel={onClose}
      destroyOnHidden
    >
      {errors.length > 0 ? <Alert type="error" showIcon title={errors.join(' ')} style={{ marginBottom: 16 }} /> : null}
      <Form<MeetingGroupInput>
        form={form}
        layout="vertical"
        requiredMark={false}
        initialValues={
          group
            ? { name: group.name, note: group.note ?? '', memberIds: group.members.map((m) => m.userId), isActive: group.isActive }
            : { name: '', note: '', memberIds: [], isActive: true }
        }
        onFinish={(v) => mutation.mutate(v)}
      >
        <Form.Item name="name" label="Tên nhóm" rules={[{ required: true, whitespace: true, message: 'Nhập tên nhóm.' }]}>
          <Input maxLength={MEETING_LIMITS.groupName} placeholder="Ví dụ: Ban Giám đốc, Hội đồng thuốc và điều trị" />
        </Form.Item>
        <Form.Item
          name="memberIds"
          label="Thành viên"
          rules={[{ required: true, type: 'array', min: 1, message: 'Chọn thành viên của nhóm.' }]}
          extra={`Tối đa ${MEETING_LIMITS.groupMembers} người. Mời theo nhóm là mời những người đang trong nhóm lúc mời.`}
        >
          <PersonSelect multiple known={(group?.members ?? []).map(personOption)} />
        </Form.Item>
        <Form.Item name="note" label="Ghi chú">
          <Input.TextArea rows={2} maxLength={MEETING_LIMITS.note} />
        </Form.Item>
        <Form.Item name="isActive" valuePropName="checked">
          <Checkbox>Đang sử dụng (ngưng sử dụng thì không chọn được khi mời)</Checkbox>
        </Form.Item>
      </Form>
    </Modal>
  )
}
