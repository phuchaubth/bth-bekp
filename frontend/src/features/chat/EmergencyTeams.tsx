import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import { Alert, App, Button, Divider, Flex, Input, Modal, Popconfirm, Typography } from 'antd'
import { useState } from 'react'
import { chatApi, chatKeys, TEAM_NAME_MAX, type ChatEmergencyTeamDetail, type ChatPerson } from '../../api/chat'
import { errorMessage } from '../../utils/formErrors'
import { PickPeople } from './ChatGroupViews'
import './chat.css'

function TeamModal({ team, onClose }: { team: ChatEmergencyTeamDetail | null; onClose: () => void }) {
  const { message } = App.useApp()
  const queryClient = useQueryClient()
  const [name, setName] = useState(team?.name ?? '')
  const [members, setMembers] = useState<ChatPerson[]>(team?.members ?? [])
  const save = useMutation({
    mutationFn: () => chatApi.saveTeam(team?.id ?? null, { name: name.trim(), memberIds: members.map((m) => m.id) }),
    onSuccess: () => {
      void queryClient.invalidateQueries({ queryKey: chatKeys.teams })
      message.success('Đã lưu nhóm cấp cứu.')
      onClose()
    },
    onError: (error) => message.error(errorMessage(error)),
  })
  return (
    <Modal
      open
      title={team ? 'Sửa nhóm cấp cứu' : 'Thêm nhóm cấp cứu'}
      okText={`Lưu (${members.length} người)`}
      cancelText="Hủy"
      confirmLoading={save.isPending}
      okButtonProps={{ disabled: !name.trim() || members.length === 0 }}
      onOk={() => save.mutate()}
      onCancel={onClose}
    >
      <Input value={name} maxLength={TEAM_NAME_MAX} placeholder="Tên nhóm, ví dụ: Cấp cứu nội viện" aria-label="Tên nhóm cấp cứu" onChange={(e) => setName(e.target.value)} />
      <Flex vertical style={{ height: 380 }}>
        <PickPeople chosen={members} onChange={setMembers} />
      </Flex>
    </Modal>
  )
}

/** Cấu hình hệ thống: quản trị lập các nhóm cấp cứu để nhân viên gọi (quyết định 152). */
export function EmergencyTeams() {
  const { message } = App.useApp()
  const queryClient = useQueryClient()
  const teams = useQuery({ queryKey: chatKeys.manageTeams, queryFn: ({ signal }) => chatApi.manageTeams(signal) })
  const [editing, setEditing] = useState<ChatEmergencyTeamDetail | 'new' | null>(null)
  const remove = useMutation({
    mutationFn: chatApi.deleteTeam,
    onSuccess: () => queryClient.invalidateQueries({ queryKey: chatKeys.teams }),
    onError: (error) => message.error(errorMessage(error)),
  })
  return (
    <>
      <Divider titlePlacement="start">Nhóm cấp cứu</Divider>
      <Typography.Paragraph type="secondary">
        Mọi nhân viên bấm gọi được. Chưa có nhóm nào thì nút Gọi nhóm cấp cứu không hiện. Người trong nhóm cần bật thông báo trên điện thoại.
      </Typography.Paragraph>
      {teams.isError && <Alert type="error" showIcon title={errorMessage(teams.error)} />}
      {teams.data?.map((t) => (
        <Flex key={t.id} align="center" gap={8} wrap style={{ marginBottom: 12 }}>
          <div style={{ flex: 1, minWidth: 200 }}>
            <Typography.Text strong>{t.name}</Typography.Text>
            <div>
              {t.members
                .map((m) => (m.canChat ? m.fullName : `${m.fullName} (đã ngưng sử dụng)`))
                .join(', ')}
            </div>
          </div>
          <Button size="small" aria-label={`Sửa nhóm ${t.name}`} onClick={() => setEditing(t)}>
            Sửa
          </Button>
          <Popconfirm title={`Xóa nhóm ${t.name}?`} okText="Xóa" cancelText="Không" onConfirm={() => remove.mutateAsync(t.id).catch(() => undefined)}>
            <Button size="small" danger aria-label={`Xóa nhóm ${t.name}`}>
              Xóa
            </Button>
          </Popconfirm>
        </Flex>
      ))}
      <Button onClick={() => setEditing('new')}>Thêm nhóm cấp cứu</Button>
      {editing && <TeamModal team={editing === 'new' ? null : editing} onClose={() => setEditing(null)} />}
    </>
  )
}
