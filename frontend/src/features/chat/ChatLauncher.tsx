import { AlertOutlined, ArrowLeftOutlined, BankOutlined, MessageOutlined, SearchOutlined, SettingOutlined, TeamOutlined, UserOutlined } from '@ant-design/icons'
import { useMutation } from '@tanstack/react-query'
import { Alert, App, Avatar, Badge, Button, Drawer, Empty, Flex, Spin, Tag, Typography } from 'antd'
import { useEffect, useState } from 'react'
import { useSearchParams } from 'react-router'
import { chatApi, useChatConversations, useChatStatus, useChatTeams, type ChatConversation, type ChatKind, type ChatPerson } from '../../api/chat'
import { useAuth } from '../../auth/authContext'
import { STAFF_ACCESS } from '../../auth/permissions'
import { PersonAvatar } from '../../components/PersonAvatar'
import { NewVersionBanner } from '../../components/layout/NewVersionBanner'
import { showAppBadge } from '../../utils/appBadge'
import { errorMessage } from '../../utils/formErrors'
import { playChime, useAlertChime } from '../critical/criticalUtils'
import { ChatPreferences } from './ChatPreferences'
import { EmergencyCall } from './EmergencyCall'
import { OnDutyList } from './OnDutyList'
import { GroupInfo, NewGroup } from './ChatGroupViews'
import { BusyTag, PeopleSearch, TeamsButton } from './ChatPeople'
import { ChatSearch } from './ChatSearch'
import { ChatThreadView } from './ChatThreadView'
import { chatWhen, type ChatJump } from './chatHelpers'
import './chat.css'

type View =
  | { name: 'list' }
  | { name: 'person' }
  | { name: 'group' }
  | { name: 'mine' }
  | { name: 'duty' }
  | { name: 'emergency' }
  | { name: 'thread'; id: string; kind: ChatKind; title: string; other?: ChatPerson | null; jumpTo?: ChatJump }
  | { name: 'info'; back: Extract<View, { name: 'thread' }> }
  | { name: 'search'; back: Extract<View, { name: 'thread' }> }

const TITLES = {
  list: 'Trao đổi nội bộ',
  person: 'Nhắn cho ai?',
  group: 'Tạo nhóm',
  mine: 'Tùy chọn của tôi',
  duty: 'Người đang trực',
  emergency: 'Gọi nhóm cấp cứu',
}

/** Chuông tin ưu tiên khi đang mở phần mềm: kêu ngay, nhắc lại mỗi 2 phút như trên điện thoại. */
const PRIORITY_REPEAT_S = 120

const ICONS = { Direct: <UserOutlined />, Group: <TeamOutlined />, Department: <BankOutlined /> }

function ConversationList({ items, onOpen }: { items: ChatConversation[]; onOpen: (c: ChatConversation) => void }) {
  // Có tin ưu tiên chưa đọc thì đứng đầu.
  const sorted = [...items.filter((c) => c.hasPriority), ...items.filter((c) => !c.hasPriority)]
  return (
    <div style={{ flex: 1, minHeight: 0, overflowY: 'auto' }}>
      {items.length === 0 && <Empty description="Chưa có cuộc trò chuyện nào" style={{ marginTop: 32 }} />}
      {sorted.map((c) => (
        <button key={c.id} type="button" className={c.hasPriority ? 'chat-row chat-row-priority' : 'chat-row'} onClick={() => onOpen(c)}>
          {c.other ? (
            <PersonAvatar userId={c.other.id} name={c.other.fullName} />
          ) : (
            <Avatar size={32} icon={c.isEmergency ? <AlertOutlined /> : ICONS[c.kind]} style={{ flex: 'none', background: c.isEmergency ? '#cf1322' : c.kind === 'Direct' ? undefined : '#0d7c74' }} />
          )}
          <span style={{ flex: 1, minWidth: 0 }}>
            <span className="chat-clip" style={{ display: 'block', fontWeight: 600 }}>
              {c.hasPriority && <Tag color="error">Ưu tiên</Tag>}
              {c.title}
            </span>
            <Typography.Text type="secondary" className="chat-clip" style={{ display: 'block', fontSize: 12, fontWeight: c.unread ? 600 : undefined }}>
              {c.lastText ?? (c.kind === 'Department' ? 'Nhóm của khoa/phòng' : 'Chưa có tin nhắn')}
            </Typography.Text>
          </span>
          <Flex vertical align="flex-end" gap={4}>
            {c.lastText && <Typography.Text type="secondary" style={{ fontSize: 11 }}>{chatWhen(c.lastActivityAtUtc)}</Typography.Text>}
            <Badge count={c.unread} title={`${c.unread} tin chưa đọc`} />
          </Flex>
        </button>
      ))}
    </div>
  )
}

function ChatPanel({ isDesktop, onClose }: { isDesktop: boolean; onClose: () => void }) {
  const { user } = useAuth()
  const { message } = App.useApp()
  const [view, setView] = useState<View>({ name: 'list' })
  const conversations = useChatConversations()
  const teams = useChatTeams().data ?? []
  const openDirect = useMutation({
    mutationFn: (person: ChatPerson) => chatApi.openDirect(person.id),
    onSuccess: ({ id }, person) => setView({ name: 'thread', id, kind: 'Direct', title: person.fullName, other: person }),
    onError: (error) => message.error(errorMessage(error)),
  })

  const currentId = view.name === 'thread' ? view.id : 'back' in view ? view.back.id : null
  const current = conversations.data?.find((c) => c.id === currentId)
  const other = view.name === 'thread' ? (current?.other ?? view.other) : null
  const title =
    view.name === 'thread' ? (current?.title ?? view.title) : 'back' in view ? (current?.title ?? view.back.title) : TITLES[view.name]
  const back = () => setView('back' in view ? view.back : { name: 'list' })

  return (
    <Drawer
      open
      placement="right"
      onClose={onClose}
      size={isDesktop ? 420 : '100%'}
      // Máy tính: vẫn làm việc được ở trang bên cạnh khi đang mở Chat.
      mask={!isDesktop}
      title={
        <Flex align="center" gap={8}>
          {view.name !== 'list' && <Button type="text" size="small" icon={<ArrowLeftOutlined />} aria-label="Quay lại" onClick={back} />}
          <span className="chat-clip">{title}</span>
        </Flex>
      }
      extra={
        view.name === 'thread' && (
          <Flex gap={4} align="center">
            <Button type="text" size="small" icon={<SearchOutlined />} aria-label="Tìm tin trong cuộc trò chuyện" onClick={() => setView({ name: 'search', back: { ...view, jumpTo: undefined } })} />
            {view.kind === 'Direct'
              ? other && <TeamsButton person={other} />
              : current && (
                  <Button size="small" onClick={() => setView({ name: 'info', back: { ...view, jumpTo: undefined } })}>
                    Thành viên
                  </Button>
                )}
          </Flex>
        )
      }
      styles={{ title: { minWidth: 0 }, body: { padding: 0, display: 'flex', flexDirection: 'column' }, header: { padding: '10px 16px' } }}
    >
      {/* Khung này che mất dải báo của trang: điện thoại che hết, máy tính che nút Tải lại. */}
      <NewVersionBanner />
      <Alert type="warning" banner showIcon={false} title="Không gửi tên, mã hay hình hồ sơ của người bệnh." style={{ padding: '6px 16px', fontSize: 12 }} />
      {view.name === 'list' && (
        <>
          <Flex wrap gap={8} style={{ padding: '12px 16px', borderBottom: '1px solid #e1e6ec' }}>
            {teams.length > 0 && (
              <Button danger type="primary" block icon={<AlertOutlined />} onClick={() => setView({ name: 'emergency' })}>
                Gọi nhóm cấp cứu
              </Button>
            )}
            <Button block onClick={() => setView({ name: 'duty' })}>
              Nhắn người đang trực
            </Button>
            <Button type="primary" style={{ flex: 1 }} onClick={() => setView({ name: 'person' })}>
              Nhắn tin mới
            </Button>
            <Button style={{ flex: 1 }} onClick={() => setView({ name: 'group' })}>
              Tạo nhóm
            </Button>
            <Button icon={<SettingOutlined />} aria-label="Không làm phiền, câu trả lời nhanh" onClick={() => setView({ name: 'mine' })} />
          </Flex>
          {conversations.isPending && <Spin style={{ display: 'block', margin: 24 }} />}
          {conversations.isError && <Alert type="error" showIcon title={errorMessage(conversations.error)} />}
          {conversations.data && (
            <ConversationList
              items={conversations.data}
              onOpen={(c) => setView({ name: 'thread', id: c.id, kind: c.kind, title: c.title, other: c.other })}
            />
          )}
        </>
      )}
      {view.name === 'mine' && <ChatPreferences />}
      {view.name === 'duty' && <OnDutyList userId={user?.id} busy={openDirect.isPending} onPick={(p) => openDirect.mutate(p)} />}
      {view.name === 'emergency' && <EmergencyCall teams={teams} onCalled={(id, name) => setView({ name: 'thread', id, kind: 'Group', title: name })} />}
      {other?.busyUntilUtc && (
        <div style={{ padding: '6px 16px' }}>
          <BusyTag until={other.busyUntilUtc} />
        </div>
      )}
      {view.name === 'person' && <PeopleSearch onPick={(p) => openDirect.mutate(p)} disabled={() => openDirect.isPending} />}
      {view.name === 'group' && <NewGroup onCreated={(id, name) => setView({ name: 'thread', id, kind: 'Group', title: name })} />}
      {view.name === 'thread' && <ChatThreadView key={view.id} id={view.id} kind={view.kind} userId={user?.id} enterSends={isDesktop} jumpTo={view.jumpTo} onLeave={isDesktop ? () => undefined : onClose} />}
      {view.name === 'search' && <ChatSearch conversationId={view.back.id} onPick={(jumpTo) => setView({ ...view.back, jumpTo })} />}
      {view.name === 'info' && current && <GroupInfo conversation={current} userId={user?.id} onLeft={() => setView({ name: 'list' })} />}
      {view.name === 'info' && !current && conversations.data && <Empty description="Bạn không còn ở trong nhóm này" style={{ marginTop: 32 }} />}
    </Drawer>
  )
}

/**
 * Nút Trao đổi nội bộ ở góc trên bên phải mọi trang có menu (quyết định 145): số tin chưa đọc, bấm thì mở khung Chat. Chỉ nhân viên và khi
 * quản trị đã bật. `?chat=1` (bấm từ thông báo đẩy) mở khung ngay.
 */
export function ChatLauncher({ isDesktop }: { isDesktop: boolean }) {
  const { hasPermission } = useAuth()
  const { data, dataUpdatedAt } = useChatStatus(hasPermission(STAFF_ACCESS))
  const [clicked, setClicked] = useState(false)
  const [params, setParams] = useSearchParams()
  const linked = params.has('chat')

  const urgent = data?.enabled ? data.priority : 0
  useAlertChime(Array.from({ length: urgent }, (_, i) => String(i)), urgent > 0, PRIORITY_REPEAT_S, playChime)

  // Mỗi lần hỏi xong đều đặt lại: lúc phần mềm ẩn, thông báo đẩy có thể đã đổi số trên biểu tượng.
  const unread = data && (data.enabled ? data.unread : 0)
  useEffect(() => {
    if (unread !== undefined) showAppBadge(unread)
  }, [unread, dataUpdatedAt])

  if (!data?.enabled) return null
  const close = () => {
    setClicked(false)
    if (linked) {
      setParams(
        (p) => {
          p.delete('chat')
          return p
        },
        { replace: true },
      )
    }
  }
  const open = clicked || linked
  return (
    <>
      <Badge count={data.unread} size="small" style={{ pointerEvents: 'none' }}>
        <Button
          // Nền tím để không lẫn với các nút xanh của trang; có tin ưu tiên thì đỏ (quyết định 158).
          color={urgent > 0 ? 'danger' : 'purple'}
          variant="solid"
          icon={<MessageOutlined />}
          aria-label={data.unread > 0 ? `Trao đổi nội bộ, ${data.unread} tin chưa đọc` : 'Trao đổi nội bộ'}
          aria-expanded={open}
          onClick={() => (open ? close() : setClicked(true))}
        >
          {isDesktop ? 'Trao đổi nội bộ' : 'Trao đổi'}
        </Button>
      </Badge>
      {open && <ChatPanel isDesktop={isDesktop} onClose={close} />}
    </>
  )
}
