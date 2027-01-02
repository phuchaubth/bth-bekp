import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import { Alert, Button, Form, Input, Modal, Popover, Typography } from 'antd'
import { useEffect, useState } from 'react'
import { chatApi, chatKeys } from '../../api/chat'
import { useAuth } from '../../auth/authContext'
import { errorMessage, fieldErrorMessage } from '../../utils/formErrors'
import { formatDateTime } from '../../utils/format'

/** Hình gốc hiện chừng này giây rồi tự che lại. */
const SHOW_SECONDS = 30

/** Vẽ hình gốc kèm tên người đang xem chìm trên hình: lưu hay chụp lại thì vẫn biết của ai. */
function drawMarked(canvas: HTMLCanvasElement, image: HTMLImageElement, viewer: string) {
  canvas.width = image.naturalWidth
  canvas.height = image.naturalHeight
  const context = canvas.getContext('2d')
  if (!context) return
  context.drawImage(image, 0, 0)
  const size = Math.max(14, Math.round(canvas.width / 32))
  const text = `${viewer} · ${formatDateTime(new Date().toISOString())}`
  context.font = `${size}px "Segoe UI", Arial, sans-serif`
  context.textAlign = 'center'
  context.lineWidth = size / 8
  context.strokeStyle = 'rgba(255,255,255,0.35)'
  context.fillStyle = 'rgba(200,0,0,0.3)'
  context.rotate(-Math.PI / 9)
  const step = size * 7
  for (let y = 0; y < canvas.height * 2 + canvas.width; y += step) {
    for (let x = -canvas.height; x < canvas.width + canvas.height; x += size * 26) {
      context.strokeText(text, x, y)
      context.fillText(text, x, y)
    }
  }
}

function Revealed({ source, viewer, onEnd }: { source: string; viewer: string; onEnd: () => void }) {
  const [left, setLeft] = useState(SHOW_SECONDS)
  const [canvas, setCanvas] = useState<HTMLCanvasElement | null>(null)
  useEffect(() => {
    const timer = window.setInterval(() => setLeft((s) => s - 1), 1000)
    return () => window.clearInterval(timer)
  }, [])
  // Hết giờ, hoặc chuyển sang cửa sổ khác thì che lại ngay.
  useEffect(() => {
    if (left <= 0) onEnd()
  }, [left, onEnd])
  useEffect(() => {
    const hide = () => {
      if (document.hidden) onEnd()
    }
    document.addEventListener('visibilitychange', hide)
    return () => document.removeEventListener('visibilitychange', hide)
  }, [onEnd])
  useEffect(() => {
    if (!canvas) return
    const image = new Image()
    image.onload = () => drawMarked(canvas, image, viewer)
    image.src = source
  }, [canvas, source, viewer])
  return (
    <>
      <canvas
        ref={setCanvas}
        role="img"
        aria-label="Hình gốc"
        onContextMenu={(e) => e.preventDefault()}
        style={{ display: 'block', maxWidth: '100%', maxHeight: '65vh', margin: '0 auto' }}
      />
      <Typography.Text type="secondary">Tự che lại sau {Math.max(0, left)} giây.</Typography.Text>
    </>
  )
}

/** Mở phần che của hình: nhập lại mật khẩu của chính mình, xem 30 giây. Hình gốc chỉ nằm trong bộ nhớ của hộp này. */
export function RevealModal({ conversationId, messageId, onClose }: { conversationId: string; messageId: string; onClose: () => void }) {
  const { user } = useAuth()
  const queryClient = useQueryClient()
  const [form] = Form.useForm<{ password: string }>()
  const open = useMutation({
    mutationFn: (password: string) => chatApi.reveal(conversationId, messageId, password),
    // Không để mật khẩu, hình gốc nằm lại trong bộ nhớ đệm sau khi đóng hộp.
    gcTime: 0,
    onSuccess: () => queryClient.invalidateQueries({ queryKey: chatKeys.reveals(messageId) }),
    onSettled: () => form.resetFields(),
  })

  return (
    <Modal open centered width={open.data ? 760 : 420} title="Mở phần che" footer={null} mask={{ closable: false }} onCancel={onClose}>
      {open.data ? (
        <Revealed source={open.data.image} viewer={`${user?.fullName ?? ''} (${user?.userName ?? ''})`} onEnd={onClose} />
      ) : (
        <Form form={form} layout="vertical" onFinish={({ password }) => open.mutate(password)}>
          <Typography.Paragraph>
            Chỉ mở khi cần cho công việc. Mỗi lần mở đều ghi <strong>tên bạn và giờ xem</strong>; người gửi cũng thấy.
          </Typography.Paragraph>
          {open.isError && <Alert type="error" showIcon title={fieldErrorMessage(open.error, 'password')} style={{ marginBottom: 12 }} />}
          <Form.Item name="password" label="Mật khẩu đăng nhập của bạn" rules={[{ required: true, message: 'Nhập mật khẩu của bạn.' }]}>
            <Input.Password autoFocus autoComplete="current-password" maxLength={200} />
          </Form.Item>
          <Button type="primary" htmlType="submit" block loading={open.isPending}>
            Mở xem 30 giây
          </Button>
        </Form>
      )}
    </Modal>
  )
}

function RevealList({ conversationId, messageId }: { conversationId: string; messageId: string }) {
  const { data, isError, error } = useQuery({
    queryKey: chatKeys.reveals(messageId),
    queryFn: ({ signal }) => chatApi.reveals(conversationId, messageId, signal),
    staleTime: 0,
  })
  if (isError) return <span>{errorMessage(error)}</span>
  if (!data) return <span>Đang tải…</span>
  if (data.length === 0) return <span>Chưa ai mở.</span>
  return (
    <div style={{ maxWidth: 300, maxHeight: 300, overflowY: 'auto' }}>
      {data.map((r) => (
        <div key={r.fullName + r.lastAtUtc}>
          {r.fullName}: {r.count} lần, lần cuối {formatDateTime(r.lastAtUtc)}
        </div>
      ))}
    </div>
  )
}

/** Cho người gửi: ai đã mở phần che của hình. */
export function RevealedBy({ conversationId, messageId }: { conversationId: string; messageId: string }) {
  return (
    <Popover trigger="click" destroyOnHidden content={<RevealList conversationId={conversationId} messageId={messageId} />}>
      <Button type="link" size="small" className="chat-action">
        Ai đã mở
      </Button>
    </Popover>
  )
}
