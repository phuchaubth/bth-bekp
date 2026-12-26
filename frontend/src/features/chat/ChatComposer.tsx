import { CloseCircleFilled, ExclamationOutlined, PictureOutlined, SendOutlined, SmileOutlined } from '@ant-design/icons'
import { useMutation, useQueryClient } from '@tanstack/react-query'
import { App, Button, Flex, Input, Popover, Tooltip, Typography } from 'antd'
import type { TextAreaRef } from 'antd/es/input/TextArea'
import { useRef, useState } from 'react'
import { CHAT_TEXT_MAX, chatApi, chatKeys, useChatPreference, useChatStatus } from '../../api/chat'
import { errorMessage } from '../../utils/formErrors'
import { EmojiPicker } from '../announcements/EmojiPicker'
import { IMAGE_ACCEPT, openImage } from '../announcements/imageFile'
import { newClientId } from './chatHelpers'
import { ImageMaskModal, type MaskedImage } from './ImageMaskModal'

/** Ô soạn tin: câu trả lời nhanh, chữ, biểu tượng, một hình (chọn hoặc dán, phải xem lại và che trước), tin ưu tiên. Máy tính: Enter gửi, Shift+Enter xuống dòng; điện thoại: bấm Gửi. */
export function ChatComposer({ conversationId, direct, enterSends }: { conversationId: string; direct: boolean; enterSends: boolean }) {
  const { message } = App.useApp()
  const queryClient = useQueryClient()
  const [text, setText] = useState('')
  const [image, setImage] = useState<MaskedImage | null>(null)
  const [reviewing, setReviewing] = useState<HTMLCanvasElement | null>(null)
  const [priority, setPriority] = useState(false)
  const [picking, setPicking] = useState(false)
  const status = useChatStatus(true).data
  const allowReveal = status?.allowReveal ?? false
  const escalateMinutes = direct ? (status?.escalateMinutes ?? 0) : 0
  const quickReplies = useChatPreference().data?.quickReplies ?? []
  const clientId = useRef(newClientId())
  const input = useRef<TextAreaRef>(null)
  const file = useRef<HTMLInputElement>(null)

  const refresh = () => {
    void queryClient.invalidateQueries({ queryKey: chatKeys.thread(conversationId) })
    void queryClient.invalidateQueries({ queryKey: chatKeys.conversations })
  }
  // Câu trả lời nhanh là một tin riêng, không đụng tới phần đang soạn.
  const quick = useMutation({
    mutationFn: (reply: string) => chatApi.send(conversationId, { clientId: newClientId(), text: reply, image: null, original: null, priority: false }),
    onSuccess: refresh,
    onError: (error) => message.error(errorMessage(error)),
  })
  const send = useMutation({
    mutationFn: () => chatApi.send(conversationId, { clientId: clientId.current, text: text.trim() || null, image: image?.image ?? null, original: image?.original ?? null, priority }),
    onSuccess: () => {
      clientId.current = newClientId()
      setText('')
      setImage(null)
      setPriority(false)
      refresh()
    },
    onError: (error) => message.error(errorMessage(error)),
    onSettled: () => window.setTimeout(() => input.current?.focus()),
  })
  const ready = (text.trim() !== '' || image !== null) && !send.isPending
  const submit = () => {
    if (ready) send.mutate()
  }

  const attach = async (chosen: File | undefined) => {
    if (!chosen) return
    try {
      setReviewing(await openImage(chosen))
    } catch (error) {
      message.error(errorMessage(error))
    }
  }

  const insert = (emoji: string) => {
    const area = input.current?.resizableTextArea?.textArea
    const start = area?.selectionStart ?? text.length
    const end = area?.selectionEnd ?? text.length
    const next = text.slice(0, start) + emoji + text.slice(end)
    if (next.length > CHAT_TEXT_MAX) return
    setText(next)
    window.setTimeout(() => area?.setSelectionRange(start + emoji.length, start + emoji.length))
  }

  return (
    <div className="chat-composer">
      {reviewing && (
        <ImageMaskModal
          source={reviewing}
          allowReveal={allowReveal}
          onCancel={() => setReviewing(null)}
          onDone={(masked) => {
            setImage(masked)
            setReviewing(null)
          }}
        />
      )}
      {quickReplies.length > 0 && (
        <div className="chat-quick" role="group" aria-label="Trả lời nhanh">
          {quickReplies.map((reply) => (
            <Button key={reply} size="small" shape="round" disabled={quick.isPending} onClick={() => quick.mutate(reply)}>
              {reply}
            </Button>
          ))}
        </div>
      )}
      {image && (
        <div style={{ position: 'relative', display: 'inline-block', marginBottom: 8 }}>
          <img src={image.image} alt="Hình sắp gửi" style={{ maxHeight: 96, maxWidth: '100%', borderRadius: 8 }} />
          {image.original && <div style={{ fontSize: 12 }}>Cho mở phần che trong 7 ngày</div>}
          <Button
            type="text"
            size="small"
            icon={<CloseCircleFilled />}
            aria-label="Bỏ hình"
            disabled={send.isPending}
            onClick={() => setImage(null)}
            style={{ position: 'absolute', top: 0, insetInlineEnd: 0, background: 'rgba(255,255,255,0.85)' }}
          />
        </div>
      )}
      {priority && escalateMinutes > 0 && (
        <Typography.Paragraph type="secondary" style={{ margin: '0 0 6px', fontSize: 12 }}>
          Sau {escalateMinutes} phút chưa đọc, tin tự chuyển cho người trực còn lại, rồi Trưởng khoa.
        </Typography.Paragraph>
      )}
      <Input.TextArea
        ref={input}
        autoFocus={enterSends}
        value={text}
        maxLength={CHAT_TEXT_MAX}
        autoSize={{ minRows: 1, maxRows: 5 }}
        disabled={send.isPending}
        placeholder="Nhập tin nhắn"
        aria-label="Nhập tin nhắn"
        onChange={(e) => setText(e.target.value)}
        onPaste={(e) => {
          const pasted = [...e.clipboardData.files].find((f) => f.type.startsWith('image/'))
          if (pasted) {
            e.preventDefault()
            void attach(pasted)
          }
        }}
        onKeyDown={(e) => {
          // Bộ gõ tiếng Việt đang ghép dấu thì Enter là của bộ gõ.
          if (e.key === 'Enter' && enterSends && !e.shiftKey && !e.nativeEvent.isComposing) {
            e.preventDefault()
            submit()
          }
        }}
      />
      <Flex align="center" gap={4} style={{ marginTop: 6 }}>
        <Popover trigger="click" open={picking} onOpenChange={setPicking} content={<EmojiPicker onPick={insert} />}>
          <Button type="text" icon={<SmileOutlined />} aria-label="Biểu tượng cảm xúc" />
        </Popover>
        <Button type="text" icon={<PictureOutlined />} aria-label="Gửi hình" onClick={() => file.current?.click()} />
        <input
          ref={file}
          type="file"
          accept={IMAGE_ACCEPT}
          aria-label="Chọn hình để gửi"
          style={{ display: 'none' }}
          onChange={(e) => {
            void attach(e.target.files?.[0])
            e.target.value = ''
          }}
        />
        <Tooltip title="Tin ưu tiên: tô đỏ, nhắc lại mỗi 2 phút trong 20 phút tới khi đọc">
          <Button
            type={priority ? 'primary' : 'text'}
            danger
            icon={<ExclamationOutlined />}
            aria-label="Tin ưu tiên"
            aria-pressed={priority}
            onClick={() => setPriority((on) => !on)}
          />
        </Tooltip>
        <Button type="primary" danger={priority} icon={<SendOutlined />} loading={send.isPending} disabled={!ready} onClick={submit} style={{ marginInlineStart: 'auto' }}>
          {priority ? 'Gửi ưu tiên' : 'Gửi'}
        </Button>
      </Flex>
    </div>
  )
}
