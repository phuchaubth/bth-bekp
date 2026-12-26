import { EyeOutlined } from '@ant-design/icons'
import { useMutation, useQueryClient } from '@tanstack/react-query'
import { Alert, App, Button, Divider, Flex, Image, Popconfirm, Popover, Spin, Tag, Typography } from 'antd'
import { Fragment, useEffect, useMemo, useState } from 'react'
import { CHAT_PAGE, chatApi, chatKeys, useChatImage, useChatThread, type ChatKind, type ChatMessage, type ChatThread } from '../../api/chat'
import { errorMessage } from '../../utils/formErrors'
import { ChatComposer } from './ChatComposer'
import { chatDay, chatTime, readersOf } from './chatHelpers'
import { EscalationNote } from './EscalationNote'
import { ForwardModal } from './ForwardModal'
import { RevealedBy, RevealModal } from './RevealModal'

const MAX_TAKE = 1000

function MessageImage({ id }: { id: string }) {
  const { data, isError } = useChatImage(id)
  const url = useMemo(() => (data ? URL.createObjectURL(data) : null), [data])
  useEffect(
    () => () => {
      if (url) URL.revokeObjectURL(url)
    },
    [url],
  )
  if (isError) return <em>(Không tải được hình)</em>
  return url ? <Image src={url} alt="Hình trong tin nhắn" style={{ maxWidth: '100%', maxHeight: 260, borderRadius: 8 }} /> : <Spin />
}

/** Trạng thái tin của mình: nhắn riêng thì "Đã xem"; nhóm thì "2/5 đã đọc", bấm để xem tên. */
function SeenStatus({ thread, message, kind, latest }: { thread: ChatThread; message: ChatMessage; kind: ChatKind; latest: boolean }) {
  const { read, unread } = readersOf(thread, message)
  if (kind === 'Direct') return latest ? <span>· {read.length > 0 ? 'Đã xem' : 'Đã gửi'}</span> : null
  const total = read.length + unread.length
  if (total === 0) return null
  return (
    <Popover
      trigger="click"
      content={
        <div style={{ maxWidth: 280, maxHeight: 300, overflowY: 'auto' }}>
          <Typography.Text strong>Đã đọc ({read.length})</Typography.Text>
          <div>{read.join(', ') || 'Chưa có ai'}</div>
          <Typography.Text strong>Chưa đọc ({unread.length})</Typography.Text>
          <div>{unread.join(', ') || 'Không còn ai'}</div>
        </div>
      }
    >
      <Button type="link" size="small" className="chat-action" aria-label={`${read.length}/${total} đã đọc, bấm để xem tên`}>
        {read.length}/{total} đã đọc
      </Button>
    </Popover>
  )
}

export function ChatThreadView({ id, kind, userId, enterSends }: { id: string; kind: ChatKind; userId: string | undefined; enterSends: boolean }) {
  const { message } = App.useApp()
  const queryClient = useQueryClient()
  const [take, setTake] = useState(CHAT_PAGE)
  const thread = useChatThread(id, take)
  const [revealing, setRevealing] = useState<ChatMessage | null>(null)
  const [forwarding, setForwarding] = useState<ChatMessage | null>(null)
  const messages = thread.data?.messages ?? []
  const lastSequence = messages.at(-1)?.sequence ?? 0

  useEffect(() => {
    if (lastSequence === 0) return
    // Ghi nhận chạy nền: mất mạng thì lần mở sau ghi lại.
    chatApi.markRead(id, lastSequence).then(
      () => {
        void queryClient.invalidateQueries({ queryKey: chatKeys.status })
        void queryClient.invalidateQueries({ queryKey: chatKeys.conversations })
      },
      () => undefined,
    )
  }, [id, lastSequence, queryClient])

  const recall = useMutation({
    mutationFn: (messageId: string) => chatApi.recall(id, messageId),
    onSuccess: () => queryClient.invalidateQueries({ queryKey: chatKeys.thread(id) }),
    onError: (error) => message.error(errorMessage(error)),
  })

  const lastMine = messages.findLast((m) => m.senderId === userId && !m.recalled)

  return (
    <>
      <div className="chat-scroll" role="log" aria-label="Tin nhắn">
        <Flex vertical gap={8}>
          {thread.isPending && <Spin />}
          {thread.isError && <Alert type="error" showIcon title={errorMessage(thread.error)} />}
          {thread.data?.hasMore && (
            <Button size="small" loading={thread.isPlaceholderData} onClick={() => setTake((t) => Math.min(t * 2, MAX_TAKE))} style={{ alignSelf: 'center' }}>
              Xem tin cũ hơn
            </Button>
          )}
          {thread.data && messages.length === 0 && (
            <Typography.Text type="secondary" style={{ textAlign: 'center' }}>
              Chưa có tin nhắn.
            </Typography.Text>
          )}
          {messages.map((m, i) => {
            const mine = m.senderId === userId
            const newDay = i === 0 || chatDay(messages[i - 1].sentAtUtc) !== chatDay(m.sentAtUtc)
            const showName = !mine && kind !== 'Direct' && (newDay || messages[i - 1].senderId !== m.senderId)
            return (
              <Fragment key={m.id}>
                {newDay && (
                  <Divider plain style={{ margin: '4px 0', fontSize: 12 }}>
                    {chatDay(m.sentAtUtc)}
                  </Divider>
                )}
                <Flex vertical align={mine ? 'flex-end' : 'flex-start'} className={[mine && 'chat-mine', m.priority && !m.recalled && 'chat-priority'].filter(Boolean).join(' ')}>
                  {showName && <Typography.Text style={{ fontSize: 12, fontWeight: 600 }}>{m.senderName}</Typography.Text>}
                  <div className="chat-bubble">
                    {m.recalled ? (
                      <Typography.Text type="secondary" italic>
                        Tin nhắn đã thu hồi
                      </Typography.Text>
                    ) : (
                      <>
                        {m.priority && <Tag color="error">Ưu tiên</Tag>}
                        {m.escalated && (
                          <Typography.Text type="secondary" italic style={{ display: 'block', fontSize: 11 }}>
                            Tự chuyển cho bạn: người nhận trước chưa đọc
                          </Typography.Text>
                        )}
                        {m.forwarded && (
                          <Typography.Text type="secondary" italic style={{ display: 'block', fontSize: 11 }}>
                            Tin chuyển tiếp
                          </Typography.Text>
                        )}
                        {m.imageId && <MessageImage id={m.imageId} />}
                        {m.revealUntilUtc && (
                          <Flex gap={12} wrap>
                            <Button type="link" size="small" className="chat-action" icon={<EyeOutlined />} onClick={() => setRevealing(m)}>
                              Mở phần che
                            </Button>
                            {mine && <RevealedBy conversationId={id} messageId={m.id} />}
                          </Flex>
                        )}
                        {m.text && <div>{m.text}</div>}
                      </>
                    )}
                  </div>
                  <EscalationNote escalation={thread.data?.escalations.find((e) => e.messageId === m.id)} />
                  <Flex align="center" gap={8} className="chat-meta">
                    <span>{chatTime(m.sentAtUtc)}</span>
                    {mine && !m.recalled && thread.data && <SeenStatus thread={thread.data} message={m} kind={kind} latest={m === lastMine} />}
                    {!m.recalled && (
                      <Button type="link" size="small" className="chat-action" aria-label={`Chuyển tiếp tin lúc ${chatTime(m.sentAtUtc)}`} onClick={() => setForwarding(m)}>
                        Chuyển tiếp
                      </Button>
                    )}
                    {mine && !m.recalled && (
                      <Popconfirm
                        title="Thu hồi tin nhắn này?"
                        description="Nội dung và hình bị xóa hẳn, không lấy lại được."
                        okText="Thu hồi"
                        cancelText="Không"
                        onConfirm={() => recall.mutateAsync(m.id).catch(() => undefined)}
                      >
                        <Button type="link" size="small" className="chat-action" aria-label={`Thu hồi tin lúc ${chatTime(m.sentAtUtc)}`}>
                          Thu hồi
                        </Button>
                      </Popconfirm>
                    )}
                  </Flex>
                </Flex>
              </Fragment>
            )
          })}
        </Flex>
      </div>
      {revealing && <RevealModal conversationId={id} messageId={revealing.id} onClose={() => setRevealing(null)} />}
      {forwarding && <ForwardModal conversationId={id} message={forwarding} onClose={() => setForwarding(null)} />}
      <ChatComposer conversationId={id} direct={kind === 'Direct'} enterSends={enterSends} />
    </>
  )
}
