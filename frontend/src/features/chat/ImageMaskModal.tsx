import { UndoOutlined } from '@ant-design/icons'
import { App, Button, Flex, Modal, Radio, Typography } from 'antd'
import { useCallback, useEffect, useRef, useState, type PointerEvent } from 'react'
import { errorMessage } from '../../utils/formErrors'
import { encodeCanvas } from '../announcements/imageFile'

interface Box {
  x: number
  y: number
  width: number
  height: number
}

/** Hình đã che và, khi người gửi cho mở phần che, hình gốc. */
export interface MaskedImage {
  image: string
  original: string | null
}

/** Gửi hai hình trong một yêu cầu (máy chủ nhận tối đa 2 MB, Base64 dài thêm một phần ba) nên mỗi hình nhỏ hơn. */
const PAIR_BYTES = 700 * 1024

/** Chạm nhẹ thì không tính là che. */
const MIN_SIDE = 4

/**
 * Bắt buộc xem lại hình trước khi gửi (quyết định 145): kéo để che kín tên, mã, mặt người bệnh. Vùng che là màu đặc vẽ thẳng vào hình
 * (không làm nhòe vì chữ nhòe có khi khôi phục được). Mặc định "Che hẳn": máy chủ chỉ nhận hình đã che. Quản trị đã cho phép và người gửi
 * chọn "Che, cho mở xem" thì mới gửi kèm hình gốc.
 */
export function ImageMaskModal({
  source,
  allowReveal,
  onDone,
  onCancel,
}: {
  source: HTMLCanvasElement
  allowReveal: boolean
  onDone: (result: MaskedImage) => void
  onCancel: () => void
}) {
  const { message } = App.useApp()
  const canvas = useRef<HTMLCanvasElement>(null)
  const start = useRef<{ x: number; y: number } | null>(null)
  const [boxes, setBoxes] = useState<Box[]>([])
  const [drawing, setDrawing] = useState<Box | null>(null)
  const [reveal, setReveal] = useState(false)
  const [saving, setSaving] = useState(false)

  const paint = useCallback(
    (target: HTMLCanvasElement, areas: Box[]) => {
      const context = target.getContext('2d')
      if (!context) return
      context.drawImage(source, 0, 0)
      context.fillStyle = '#000'
      for (const box of areas) context.fillRect(box.x, box.y, box.width, box.height)
    },
    [source],
  )
  useEffect(() => {
    if (canvas.current) paint(canvas.current, drawing ? [...boxes, drawing] : boxes)
  }, [paint, boxes, drawing])

  /** Vị trí con trỏ theo điểm ảnh của hình, không ra ngoài hình. */
  const at = (e: PointerEvent<HTMLCanvasElement>) => {
    const rect = e.currentTarget.getBoundingClientRect()
    return {
      x: Math.min(source.width, Math.max(0, ((e.clientX - rect.left) / rect.width) * source.width)),
      y: Math.min(source.height, Math.max(0, ((e.clientY - rect.top) / rect.height) * source.height)),
    }
  }
  const boxTo = (p: { x: number; y: number }): Box | null => {
    const s = start.current
    if (!s) return null
    const x = Math.floor(Math.min(s.x, p.x))
    const y = Math.floor(Math.min(s.y, p.y))
    return { x, y, width: Math.ceil(Math.max(s.x, p.x)) - x, height: Math.ceil(Math.max(s.y, p.y)) - y }
  }
  const finish = (e: PointerEvent<HTMLCanvasElement>) => {
    const box = boxTo(at(e))
    start.current = null
    setDrawing(null)
    if (box && box.width >= MIN_SIDE && box.height >= MIN_SIDE) setBoxes((all) => [...all, box])
  }

  const done = async () => {
    setSaving(true)
    try {
      const output = document.createElement('canvas')
      output.width = source.width
      output.height = source.height
      paint(output, boxes)
      const keep = allowReveal && reveal && boxes.length > 0
      onDone(
        keep
          ? { image: await encodeCanvas(output, PAIR_BYTES), original: await encodeCanvas(source, PAIR_BYTES) }
          : { image: await encodeCanvas(output), original: null },
      )
    } catch (error) {
      message.error(errorMessage(error))
      setSaving(false)
    }
  }

  return (
    <Modal
      open
      centered
      width={720}
      title="Xem lại hình trước khi gửi"
      mask={{ closable: false }}
      onCancel={onCancel}
      cancelText="Bỏ hình này"
      okText="Đã kiểm tra, dùng hình này"
      confirmLoading={saving}
      onOk={() => void done()}
    >
      <Typography.Paragraph>
        Kéo trên hình để che kín <strong>tên, ngày sinh, mã, số giấy tờ, mã vạch, khuôn mặt</strong> của người bệnh.
      </Typography.Paragraph>
      <div className="chat-mask">
        <canvas
          ref={canvas}
          width={source.width}
          height={source.height}
          aria-label="Hình sắp gửi, kéo để che"
          onPointerDown={(e) => {
            if (e.button !== 0 || !e.isPrimary) return
            e.currentTarget.setPointerCapture?.(e.pointerId)
            start.current = at(e)
          }}
          onPointerMove={(e) => {
            if (start.current && e.isPrimary) setDrawing(boxTo(at(e)))
          }}
          onPointerUp={finish}
          onPointerCancel={() => {
            start.current = null
            setDrawing(null)
          }}
        />
      </div>
      <Flex gap={8} align="center" wrap style={{ marginTop: 12 }}>
        <Button icon={<UndoOutlined />} disabled={boxes.length === 0} onClick={() => setBoxes((all) => all.slice(0, -1))}>
          Bỏ chỗ che vừa vẽ
        </Button>
        <Button disabled={boxes.length === 0} onClick={() => setBoxes([])}>
          Bỏ che hết
        </Button>
        <Typography.Text type="secondary">Đã che {boxes.length} chỗ</Typography.Text>
      </Flex>
      {allowReveal && boxes.length > 0 && (
        <Radio.Group
          vertical
          aria-label="Phần đã che"
          style={{ marginTop: 12 }}
          value={reveal}
          onChange={(e) => setReveal(e.target.value as boolean)}
          options={[
            { value: false, label: 'Che hẳn: không ai mở lại được' },
            { value: true, label: 'Che, cho mở xem: người trong cuộc trò chuyện nhập mật khẩu của họ thì xem được, trong 7 ngày. Hình gốc được lưu mã hóa trên máy chủ.' },
          ]}
        />
      )}
    </Modal>
  )
}
