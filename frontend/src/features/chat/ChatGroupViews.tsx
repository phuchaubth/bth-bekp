import { CheckCircleFilled, CloseOutlined } from '@ant-design/icons'
import { useMutation, useQueryClient } from '@tanstack/react-query'
import { Alert, App, Button, Flex, Input, Popconfirm, Space, Spin, Tag, Typography } from 'antd'
import { useState } from 'react'
import { CHAT_NAME_MAX, chatApi, chatKeys, useChatMembers, type ChatConversation, type ChatPerson } from '../../api/chat'
import { errorMessage } from '../../utils/formErrors'
import { PeopleSearch, PersonLine, TeamsButton } from './ChatPeople'

export function PickPeople({ chosen, onChange, taken }: { chosen: ChatPerson[]; onChange: (people: ChatPerson[]) => void; taken?: string[] }) {
  const has = (p: ChatPerson) => chosen.some((c) => c.id === p.id)
  return (
    <>
      {chosen.length > 0 && (
        <Flex wrap gap={6} style={{ padding: '8px 16px 0', maxHeight: 110, overflowY: 'auto' }}>
          {chosen.map((p) => (
            <Tag key={p.id} closable closeIcon={<CloseOutlined aria-label={`Bỏ ${p.fullName}`} />} onClose={() => onChange(chosen.filter((c) => c.id !== p.id))}>
              {p.fullName}
            </Tag>
          ))}
        </Flex>
      )}
      <PeopleSearch
        onPick={(p) => onChange(has(p) ? chosen.filter((c) => c.id !== p.id) : [...chosen, p])}
        disabled={(p) => taken?.includes(p.id) ?? false}
        mark={(p) => (taken?.includes(p.id) ? <Tag>Đã trong nhóm</Tag> : has(p) ? <CheckCircleFilled aria-label="Đã chọn" style={{ color: '#0d7c74' }} /> : null)}
      />
    </>
  )
}

export function NewGroup({ onCreated }: { onCreated: (id: string, name: string) => void }) {
  const { message } = App.useApp()
  const queryClient = useQueryClient()
  const [name, setName] = useState('')
  const [chosen, setChosen] = useState<ChatPerson[]>([])
  const create = useMutation({
    mutationFn: () => chatApi.createGroup({ name: name.trim(), memberIds: chosen.map((p) => p.id) }),
    onSuccess: ({ id }) => {
      void queryClient.invalidateQueries({ queryKey: chatKeys.conversations })
      onCreated(id, name.trim())
    },
    onError: (error) => message.error(errorMessage(error)),
  })
  return (
    <>
      <div style={{ padding: '12px 16px 0' }}>
        <Input value={name} maxLength={CHAT_NAME_MAX} onChange={(e) => setName(e.target.value)} placeholder="Tên nhóm" aria-label="Tên nhóm" />
      </div>
      <PickPeople chosen={chosen} onChange={setChosen} />
      <div className="chat-composer">
        <Button type="primary" block loading={create.isPending} disabled={!name.trim() || chosen.length === 0} onClick={() => create.mutate()}>
          Tạo nhóm ({chosen.length + 1} người)
        </Button>
      </div>
    </>
  )
}

/** Người trong nhóm. Người quản lý nhóm: đổi tên, thêm, bớt; ai cũng tự rời nhóm được. Nhóm khoa thì theo khoa/phòng của tài khoản. */
export function GroupInfo({ conversation, userId, onLeft }: { conversation: ChatConversation; userId: string | undefined; onLeft: () => void }) {
  const { message } = App.useApp()
  const queryClient = useQueryClient()
  const members = useChatMembers(conversation.id)
  const [name, setName] = useState(conversation.title)
  const [adding, setAdding] = useState<ChatPerson[] | null>(null)
  const isGroup = conversation.kind === 'Group'
  const manage = isGroup && conversation.canManage

  const act = useMutation({
    mutationFn: (work: { run: () => Promise<void>; done?: () => void }) => work.run(),
    onSuccess: (_, work) => {
      void queryClient.invalidateQueries({ queryKey: chatKeys.members(conversation.id) })
      void queryClient.invalidateQueries({ queryKey: chatKeys.conversations })
      work.done?.()
    },
    onError: (error) => message.error(errorMessage(error)),
  })

  if (adding) {
    return (
      <>
        <PickPeople chosen={adding} onChange={setAdding} taken={members.data?.map((m) => m.person.id)} />
        <Flex gap={8} className="chat-composer">
          <Button onClick={() => setAdding(null)}>Hủy</Button>
          <Button
            type="primary"
            style={{ flex: 1 }}
            loading={act.isPending}
            disabled={adding.length === 0}
            onClick={() => act.mutate({ run: () => chatApi.addMembers(conversation.id, adding.map((p) => p.id)), done: () => setAdding(null) })}
          >
            Thêm {adding.length} người
          </Button>
        </Flex>
      </>
    )
  }

  return (
    <div style={{ flex: 1, minHeight: 0, overflowY: 'auto' }}>
      <Flex vertical gap={10} style={{ padding: '12px 16px' }}>
        {manage && (
          <Space.Compact>
            <Input value={name} maxLength={CHAT_NAME_MAX} onChange={(e) => setName(e.target.value)} aria-label="Tên nhóm" />
            <Button
              disabled={!name.trim() || name.trim() === conversation.title}
              loading={act.isPending}
              onClick={() => act.mutate({ run: () => chatApi.rename(conversation.id, name.trim()), done: () => message.success('Đã đổi tên nhóm.') })}
            >
              Đổi tên
            </Button>
          </Space.Compact>
        )}
        {manage && <Button onClick={() => setAdding([])}>Thêm người</Button>}
        <Typography.Text type="secondary">
          {isGroup
            ? 'Người vào nhóm sau chỉ xem được tin từ lúc vào.'
            : 'Nhóm có sẵn của khoa/phòng: ai đang thuộc khoa/phòng này thì xem được tất cả tin còn lưu.'}
        </Typography.Text>
      </Flex>
      {members.isError && <Alert type="error" showIcon title={errorMessage(members.error)} />}
      {members.isPending && <Spin style={{ display: 'block', margin: 24 }} />}
      {members.data?.map(({ person, isAdmin }) => (
        <div key={person.id} className="chat-row" style={{ cursor: 'default' }}>
          <PersonLine
            person={person}
            extra={
              <Flex align="center" gap={4} wrap justify="flex-end">
                {isAdmin && <Tag color="cyan">Quản lý</Tag>}
                {person.id !== userId && <TeamsButton person={person} />}
                {manage && person.id !== userId && (
                  <Popconfirm
                    title={`Bớt ${person.fullName} khỏi nhóm?`}
                    okText="Bớt"
                    cancelText="Không"
                    onConfirm={() => act.mutate({ run: () => chatApi.removeMember(conversation.id, person.id) })}
                  >
                    <Button size="small" danger aria-label={`Bớt ${person.fullName}`}>
                      Bớt
                    </Button>
                  </Popconfirm>
                )}
              </Flex>
            }
          />
        </div>
      ))}
      {isGroup && userId && (
        <div style={{ padding: 16 }}>
          <Popconfirm
            title="Rời nhóm này?"
            description="Bạn sẽ không xem được tin của nhóm nữa."
            okText="Rời nhóm"
            cancelText="Không"
            onConfirm={() => act.mutate({ run: () => chatApi.removeMember(conversation.id, userId), done: onLeft })}
          >
            <Button danger block>
              Rời nhóm
            </Button>
          </Popconfirm>
        </div>
      )}
    </div>
  )
}
