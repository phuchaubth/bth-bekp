import { EyeOutlined } from '@ant-design/icons'
import { useMutation, useQueryClient } from '@tanstack/react-query'
import { Alert, App, Button, Divider, Flex, Image, Popconfirm, Popover, Spin, Tag, Typography } from 'antd'
import { Fragment, useEffect, useMemo, useRef, useState } from 'react'
import { CHAT_MAX_TAKE, CHAT_PAGE, chatApi, chatKeys, useChatImage, useChatThread, type ChatKind, type ChatMessage, type ChatThread } from '../../api/chat'
import { PersonAvatar } from '../../components/PersonAvatar'
import { errorMessage } from '../../utils/formErrors'
import { ChatComposer } from './ChatComposer'
import { chatDay, chatTime, readersOf, type ChatJump } from './chatHelpers'
import { CriticalNote } from './CriticalNote'
import { ExaminationNote } from './ExaminationNote'
import { SigningTimeNote } from './SigningTimeNote'
import { EscalationNote } from './EscalationNote'
import { ForwardModal } from './ForwardModal'
import { RevealedBy, RevealModal } from './RevealModal'

/** Tải dư mấy tin: có tin mới tới trong lúc tải thì tin cần tới vẫn còn, và thấy được mấy tin trước nó. */
const SPARE = 10

/** Tới một tin xong thì giữ tin đó trong khung ngần này, vì hình ở các tin gần đó tải xong sau sẽ đẩy nó đi. */
const HOLD_MS = 8_000

/** Cuộn tới dòng này và giữ nó ở giữa khung khi nội dung đổi chiều cao; người dùng chạm, cuộn, gõ phím thì thôi. Trả hàm dừng. */
function holdInView(scroller: HTMLElement, row: Element): () => void {
  const observer = new ResizeObserver(() => row.scrollIntoView({ block: 'center' }))
  const events = ['wheel', 'touchstart', 'pointerdown', 'keydown'] as const
  const stop = () => {
    observer.disconnect()
    window.clearTimeout(timer)
    for (const name of events) scroller.removeEventListener(name, stop)
  }
  const timer = window.setTimeout(stop, HOLD_MS)
  for (const name of events) scroller.addEventListener(name, stop, { passive: true })
  row.scrollIntoView({ block: 'center' })
  for (const child of scroller.children) observer.observe(child)
  return stop
}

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

/** Đoạn trích của tin được trả lời; bấm thì tới tin đó. */
function Quote({ reply, onOpen }: { reply: NonNullable<ChatMessage['replyTo']>; onOpen: (sequence: number) => void }) {
  const { sequence } = reply
  if (sequence === null) return <div className="chat-quote">{reply.text}</div>
  return (
    <button type="button" className="chat-quote" aria-label={`Tới tin được trả lời của ${reply.senderName}`} onClick={() => onOpen(sequence)}>
      <strong>{reply.senderName}</strong>
      <span className="chat-quote-text">{reply.text}</span>
    </button>
  )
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

/** `jumpTo`: mở ra là tới tin có số này (bấm từ kết quả tìm). */
export function ChatThreadView({
  id,
  kind,
  userId,
  enterSends,
  jumpTo,
  onLeave,
}: {
  id: string
  kind: ChatKind
  userId: string | undefined
  enterSends: boolean
  jumpTo?: ChatJump
  /** Mở trang khác từ một tin: điện thoại phải đóng khung này mới thấy trang. */
  onLeave: () => void
}) {
  const { message } = App.useApp()
  const queryClient = useQueryClient()
  const [take, setTake] = useState(() => Math.max(CHAT_PAGE, jumpTo ? Math.min(jumpTo.take + SPARE, CHAT_MAX_TAKE) : 0))
  const thread = useChatThread(id, take)
  const [revealing, setRevealing] = useState<ChatMessage | null>(null)
  const [forwarding, setForwarding] = useState<ChatMessage | null>(null)
  const messages = thread.data?.messages ?? []
  const lastSequence = messages.at(-1)?.sequence ?? 0
  const [replying, setReplying] = useState<ChatMessage | null>(null)
  /** Tin cần cuộn tới; `reached` để chỉ cuộn một lần, tin mới tới không kéo màn hình về lại. */
  const [target, setTarget] = useState<{ sequence: number } | null>(jumpTo ?? null)
  const reached = useRef<object | null>(null)
  const scroller = useRef<HTMLDivElement>(null)
  const release = useRef<() => void>(() => undefined)
  useEffect(() => () => release.current(), [])

  useEffect(() => {
    if (!target || reached.current === target) return
    const row = scroller.current?.querySelector(`[data-sequence="${target.sequence}"]`)
    if (scroller.current && row) {
      reached.current = target
      release.current()
      release.current = holdInView(scroller.current, row)
    }
  }, [target, thread.data])
  /** Gửi xong thì về tin mới nhất để thấy tin vừa gửi (khung xếp ngược nên 0 là cuối). */
  const backToLatest = () => {
    release.current()
    setTarget(null)
    if (scroller.current) scroller.current.scrollTop = 0
  }
  /** Tới tin được trích; cũ hơn phần đang hiện thì tải thêm vừa đủ, hiện ra rồi mới cuộn. */
  const openQuoted = (sequence: number) => {
    const needed = lastSequence - sequence + SPARE
    if (needed > CHAT_MAX_TAKE) {
      message.info('Tin này quá cũ nên không hiện được trong khung. Bấm nút tìm để xem.')
      return
    }
    setTake((t) => Math.max(t, needed))
    setTarget({ sequence })
  }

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
      <div ref={scroller} className="chat-scroll" role="log" aria-label="Tin nhắn">
        <Flex vertical gap={8}>
          {thread.isPending && <Spin />}
          {thread.isError && <Alert type="error" showIcon title={errorMessage(thread.error)} />}
          {thread.data?.hasMore && (
            <Button size="small" loading={thread.isPlaceholderData} onClick={() => setTake((t) => Math.min(t * 2, CHAT_MAX_TAKE))} style={{ alignSelf: 'center' }}>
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
                <Flex
                  vertical
                  align={mine ? 'flex-end' : 'flex-start'}
                  data-sequence={m.sequence}
                  className={[mine && 'chat-mine', m.priority && !m.recalled && 'chat-priority', m.sequence === target?.sequence && 'chat-target'].filter(Boolean).join(' ')}
                >
                  {showName && (
                    <Flex align="center" gap={6} style={{ marginBottom: 2 }}>
                      <PersonAvatar userId={m.senderId} name={m.senderName} size={24} />
                      <Typography.Text style={{ fontSize: 12, fontWeight: 600 }}>{m.senderName}</Typography.Text>
                    </Flex>
                  )}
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
                        {m.replyTo && <Quote reply={m.replyTo} onOpen={openQuoted} />}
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
                        {m.critical && <CriticalNote critical={m.critical} onLeave={onLeave} />}
                        {m.signingTime && <SigningTimeNote status={m.signingTime} mine={mine} onLeave={onLeave} />}
                        {m.examination && <ExaminationNote examination={m.examination} onLeave={onLeave} />}
                      </>
                    )}
                  </div>
                  <EscalationNote escalation={thread.data?.escalations.find((e) => e.messageId === m.id)} />
                  <Flex align="center" gap={8} className="chat-meta">
                    <span>{chatTime(m.sentAtUtc)}</span>
                    {mine && !m.recalled && thread.data && <SeenStatus thread={thread.data} message={m} kind={kind} latest={m === lastMine} />}
                    {!m.recalled && (
                      <Button type="link" size="small" className="chat-action" aria-label={`Trả lời tin lúc ${chatTime(m.sentAtUtc)}`} onClick={() => setReplying(m)}>
                        Trả lời
                      </Button>
                    )}
                    {!m.recalled && (
                      <Button type="link" size="small" className="chat-action" aria-label={`Chuyển tiếp tin lúc ${chatTime(m.sentAtUtc)}`} onClick={() => setForwarding(m)}>
                        Chuyển tiếp
                      </Button>
                    )}
                    {mine && !m.recalled && !m.critical && !m.examination && !m.signingTime && (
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
      <ChatComposer conversationId={id} direct={kind === 'Direct'} enterSends={enterSends} replyTo={replying} onReplyEnd={() => setReplying(null)} onSent={backToLatest} />
    </>
  )
}
